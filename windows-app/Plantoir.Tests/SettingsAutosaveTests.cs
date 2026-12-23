using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #986: a finished change in Course Settings is in the file as one Undo step
/// with no Save pressed (<c>shared-rules.json</c> →
/// <c>savingSettings.whenAChangeIsWritten</c>). The real autosave over the
/// real write, on a course of the test's own and a list of its own, on one
/// thread as a window has.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SettingsAutosaveTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-settings-autosave-");
    private readonly OneThreadContext _window = new();
    private readonly List<Exception> _alerts = new();
    private readonly List<CourseConfiguration.SaveReport> _reports = new();
    private readonly Queue<Exception> _failures = new();
    private readonly UndoForThisProcess _list;
    private Course _course = null!;
    private SettingsAutosave _autosave = null!;
    private Func<SettingsAutosave.Change, Task>? _beforeTheWrite;
    private TaskCompletionSource _pause = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");
    private string ConfigPath => Path.Combine(CourseFolder, "course_config.json");
    private JObject Values => _course.Configuration.Values;
    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["savingSettings"]!["whenAChangeIsWritten"]!;

    // ---- Initializer ---------------------------------------------------------------

    public SettingsAutosaveTests()
    {
        _list = new UndoForThisProcess(ListFolder, null);
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        Open(new JObject());
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        _window.Dispose();
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoDoor Door() => new(_list.Journal, _list.Maintainers, trail: _list.Trail);

    /// <summary>The course with <paramref name="more"/> in its file, opened as a page opens it.</summary>
    private void Open(JObject more)
    {
        var shape = JObject.Parse("""
            {"course_code": "ICS3U", "course_name": "Computer Science", "section_numbers": [1], "num_sections": 1,
             "shared_folders": ["Tasks"], "per_section_folders": ["All Classes"], "locale": "en-US", "show_reading_time": false}
            """);
        foreach (var property in more.Properties()) shape[property.Name] = property.Value;
        // Each setting on a line of its own, its value spelled as the member
        // rule spells it (undo-json-cases.json): Undo puts a member back in that spelling.
        var lines = new List<string>();
        foreach (var property in shape.Properties())
            lines.Add($"  \"{property.Name}\": {property.Value.ToString(Newtonsoft.Json.Formatting.None)}");
        File.WriteAllText(ConfigPath, "{\n" + string.Join(",\n", lines) + "\n}\n");
        _course = new Course("ICS3U", CourseFolder, CourseConfiguration.Load(ConfigPath));
        Course course = _course;
        _autosave = new SettingsAutosave(() => course.Configuration.Values, () => course.Configuration.LastReadOrWritten(),
            change => Write(course, change), _alerts.Add,
            () => CourseActivity.UntilNothingElseChangesTheCourse(Folder, "ICS3U"), _ => _pause.Task);
    }

    private async Task<SettingsAutosave.Attempt> Write(Course course, SettingsAutosave.Change change)
    {
        if (_beforeTheWrite is { } before) await before(change);
        if (_failures.TryDequeue(out Exception? failure)) return new(SettingsAutosave.Outcome.Failed, failure);
        try
        {
            _reports.Add(await CourseConfiguration.WriteOneChangeAsync(course, change, _list, Door()));
            return new(SettingsAutosave.Outcome.Done);
        }
        catch (Exception error) { return new(SettingsAutosave.Outcome.Failed, error); }
    }

    /// <summary>Does something on the window's thread and waits until everything is written.</summary>
    private Task InTheWindow(Action act) => InTheWindow(() => { act(); return Task.CompletedTask; });

    private Task InTheWindow(Func<Task> act) => _window.Start(async () =>
    {
        await act();
        await _autosave.WhenEverythingIsWritten();
        return true;
    }).WaitAsync(TimeSpan.FromSeconds(30));

    private JObject OnDisk() => JObject.Parse(File.ReadAllText(ConfigPath));

    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        foreach (JsonObject begin in WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder)) steps.Add(begin["step"]!.AsObject());
        return steps;
    }

    private static JToken Token(JsonNode? node) => JToken.Parse(node!.ToJsonString());

    private void Set(string key, JToken value)
    {
        Values[key] = value;
        _autosave.ValuesChanged();
    }

    // ---- When a change is written ----------------------------------------------------

    [Fact]
    public async Task EveryKindOfControlIsWrittenWhenTheContractSaysAndUndoGivesTheFileBackByteForByte()
    {
        var cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 9);
        foreach (JsonNode? one in cases)
        {
            string control = one!["control"]!.ToString(), key = one["key"]!.ToString();
            Open(one["before"] is { } before ? new JObject { [key] = Token(before) } : new JObject());
            byte[] bytesBefore = File.ReadAllBytes(ConfigPath);
            int stepsBefore = Steps().Count;
            JToken after = Token(one["after"]);
            string writtenWhen = one["writtenWhen"]!.ToString();
            _pause = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            await InTheWindow(() =>
            {
                if (writtenWhen != "changed") _autosave.EditBegan("field", key);
                Set(key, after);
                _autosave.TypedInto("field");
            });

            if (writtenWhen != "changed")
            {
                Assert.True(bytesBefore.AsSpan().SequenceEqual(File.ReadAllBytes(ConfigPath)), $"{control}: written at a keystroke");
                await InTheWindow(() => _autosave.EditEnded("field"));
            }
            Assert.True(JToken.DeepEquals(after, OnDisk()[key]), $"{control}: not in the file");
            Assert.Equal(stepsBefore + 1, Steps().Count);
            Assert.Equal("saveCourseSettings", (string?)Steps()[^1]["action"]!["key"]);

            Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
            Assert.True(bytesBefore.AsSpan().SequenceEqual(File.ReadAllBytes(ConfigPath)), $"{control}: Undo did not give the file back");
        }
    }

    [Fact]
    public async Task LeavingTheFieldWritesItAndTheFooterIsWrittenAfterThePause()
    {
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Left");
            _autosave.FieldWasLeft("name");
        });
        Assert.Equal("Left", (string?)OnDisk()["course_name"]);

        await InTheWindow(() =>
        {
            _autosave.EditBegan("footer", "footer_html");
            Set("footer_html", "<p>CC</p>");
            _autosave.TypedInto("footer");
        });
        Assert.Null(OnDisk()["footer_html"]);
        Assert.Equal(2, (int)Rule["footerPauseSeconds"]!);
        Assert.Equal((int)Rule["footerPauseSeconds"]!, SettingsAutosave.FooterPauseSeconds);
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _beforeTheWrite = _ => { begun.SetResult(); return Task.CompletedTask; };
        await InTheWindow(() => { _pause.SetResult(); return begun.Task; });
        Assert.Equal("<p>CC</p>", (string?)OnDisk()["footer_html"]);
    }

    [Fact]
    public async Task OnlyTheValueBeingTypedWaits()
    {
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Half ty");
            Set("locale", "en-CA");
        });

        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);
        Assert.Equal("Half ty", (string?)Values["course_name"]);
        Assert.Equal(new[] { "locale" }, _reports[^1].SettingsWritten);
    }

    [Fact]
    public async Task ChangesMadeDuringAWriteAreWrittenAfterItInOrderEachItsOwnStep()
    {
        await InTheWindow(() =>
        {
            Set("locale", "en-CA");   // under way
            Set("show_reading_time", true);
            Set("locale", "fr-FR");
            Set("locale", "en-US");   // back to where it began
        });

        Assert.Equal(4, Steps().Count);
        Assert.Equal("en-US", (string?)OnDisk()["locale"]);
        Assert.Equal("en-US", (string?)Values["locale"]);
        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.False(_course.Configuration.HasUnsavedChanges);
    }

    [Fact]
    public async Task NothingChangedIsNoStep()
    {
        await InTheWindow(() =>
        {
            _autosave.ValuesChanged();
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            Set("course_name", "Computer Science");
            _autosave.FieldWasLeft("name");
        });
        Assert.Empty(Steps());
        Assert.Empty(_reports);
    }

    [Fact]
    public async Task OneActionThatChangesSeveralSettingsIsOneStepNamedInTheTrailByKeyOnly()
    {
        await InTheWindow(() =>
        {
            Values["shared_folders"] = new JArray();
            Values["excluded_items"] = JObject.Parse("""{"shared": ["Tasks"]}""");
            _autosave.ValuesChanged();
        });
        Assert.Single(Steps());
        var none = SettingsSavedLine.PrintingSnapshot.Defaults;
        Assert.Equal("saved the settings for ICS3U; changed: excluded_items, shared_folders",
            SettingsSavedLine.Compose("ICS3U", _reports[^1], none, none));
    }

    // ---- After an Undo (the Mac review's H1) -------------------------------------------

    [Fact]
    public async Task AfterAnUndoWithThePageOpenALaterChangeIsStillWrittenTheSameValueToo()
    {
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.False((bool)OnDisk()["show_reading_time"]!);
        // As every window's copy follows the file, with nothing said to the page.
        await InTheWindow(() => { Assert.True(_course.Configuration.RereadIfNothingUnsaved(ConfigPath)); });

        await InTheWindow(() => Set("show_reading_time", true));

        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.Equal(2, _reports.Count);
        Assert.All(_reports, report => Assert.Equal(new[] { "show_reading_time" }, report.SettingsWritten));
    }

    /// <summary>A course read again whole after an Undo is a new object: the page is made again for it, never left on the old one.</summary>
    [Fact]
    public void ThePageIsNeverLeftOnACourseThatWasReadAgain()
    {
        string menu = AppSource("MainWindow.EditMenu.cs");
        Assert.Matches(@"ReferenceEquals\(listed, settings\.Course\)\) settings\.ShowTheUndoResult\(\);\s*else\s*\{\s*DetailHost\.Content = null;\s*ShowDetailForSelection\(\);", menu);
        Assert.Contains("private readonly SettingsAutosave _autosave;", View);
    }

    // ---- Adding a folder (M1) ----------------------------------------------------------

    [Fact]
    public async Task AddingAFolderIsOneStepAndOneUndoTakesBothBack()
    {
        byte[] before = File.ReadAllBytes(ConfigPath);
        await InTheWindow(() =>
        {
            _autosave.AlsoMakes(new SettingsAutosave.FolderToMake("Labs", FolderScope.PerSection, "---\ntitle: T\n---\n"));
            Set("per_section_folders", new JArray("All Classes", "Labs"));
        });

        string labs = Path.Combine(CourseFolder, "section1", "Labs");
        Assert.True(File.Exists(Path.Combine(labs, "index.md")));
        Assert.Contains("Labs", OnDisk()["per_section_folders"]!.Values<string>());
        Assert.Equal("addFolder", (string?)Assert.Single(Steps())["action"]!["key"]);
        Assert.Equal(1, Assert.Single(_reports[^1].FoldersMade).Made.FoldersCreated);

        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.False(Directory.Exists(labs));
        Assert.Equal(before, File.ReadAllBytes(ConfigPath));
    }

    // ---- A course that is gone (M2) ------------------------------------------------------

    [Fact]
    public async Task AFieldLeftAfterTheCourseWasRemovedBringsNothingBack()
    {
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed as it went");
            Directory.Delete(CourseFolder, recursive: true);
            _autosave.EveryFieldWasLeft();
        });
        Assert.False(Directory.Exists(CourseFolder));
        Assert.Empty(Steps());
        Assert.Single(_alerts);
    }

    // ---- A write that fails -----------------------------------------------------------------

    [Fact]
    public async Task AWriteThatFailsOnceIsTriedAgainAndSaysNothing()
    {
        _failures.Enqueue(new IOException("once"));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.Empty(_alerts);
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
    }

    [Fact]
    public async Task AWriteThatFailsTwiceSaysSoOnceAndTheNextWriteCarriesTheChange()
    {
        _failures.Enqueue(new IOException("once"));
        _failures.Enqueue(new IOException("twice"));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.Equal("twice", Assert.Single(_alerts).Message);
        Assert.Equal("en-CA", (string?)Values["locale"]);
        Assert.Equal("en-US", (string?)OnDisk()["locale"]);

        // Nothing new: not tried again, not said again.
        await InTheWindow(() => _autosave.ValuesChanged());
        Assert.Empty(Steps());

        await InTheWindow(() => Set("show_reading_time", true));
        Assert.Single(Steps());
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.Single(_alerts);

        var wording = ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!;
        Assert.Equal(wording["couldNotBeSavedTitle"]!.ToString(), CourseSettingsWording.CouldNotBeSavedTitleTemplate);
        Assert.Equal(wording["couldNotBeSavedMessage"]!.ToString(), CourseSettingsWording.CouldNotBeSavedMessage);
    }

    // ---- Another action, closing and quitting ------------------------------------------------

    [Fact]
    public async Task AChangeMadeWhileTheCourseIsRestoredIsWrittenOnceThatEnds()
    {
        var restore = CourseActivity.BeginRestore(Folder, "ICS3U");
        int begun = 0;
        _beforeTheWrite = _ => { Interlocked.Increment(ref begun); return Task.CompletedTask; };
        await _window.Start(() => { Set("locale", "en-CA"); return Task.FromResult(true); });
        Assert.Equal("en-US", (string?)OnDisk()["locale"]);
        Assert.Equal(0, Volatile.Read(ref begun));
        Assert.True(SettingsAutosave.AnyIsWriting);

        restore!.Dispose();
        await SettingsAutosave.WhenEveryWriteEnds().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
    }

    [Fact]
    public async Task AQuitWaitsForTheFieldStillBeingTypedInAndACancelledOneLeavesItWorking()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _beforeTheWrite = _ => held.Task;
        await _window.Start(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            Assert.False(SettingsAutosave.AnyIsWriting);
            _autosave.EveryEditEnded();
            return Task.FromResult(true);
        });
        Task quit = SettingsAutosave.WhenEveryWriteEnds();
        Assert.True(SettingsAutosave.AnyIsWriting);
        Assert.False(quit.IsCompleted);
        held.SetResult();
        await quit.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("Typed", (string?)OnDisk()["course_name"]);

        // The quit was cancelled: the field still has the keyboard, and what is typed waits again.
        await InTheWindow(() => Set("course_name", "Typed on"));
        Assert.Equal("Typed", (string?)OnDisk()["course_name"]);
        await InTheWindow(() => _autosave.FieldWasLeft("name"));
        Assert.Equal("Typed on", (string?)OnDisk()["course_name"]);
    }

    // ---- The page ------------------------------------------------------------------------------

    private static string AppSource(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    private static string View => AppSource("Views", "CourseSettingsView.xaml.cs");

    /// <summary>Every typed setting's field is followed, so none is written at a keystroke; the footer alone has the pause.</summary>
    [Fact]
    public void EveryTypedFieldOnTheFormIsFollowed()
    {
        int form = View.IndexOf("private void BuildForm()", StringComparison.Ordinal);
        string built = View[form..];
        foreach (Match box in Regex.Matches(built, @"var (\w+) = new TextBox\b"))
            Assert.Contains($"FollowTypedField({box.Groups[1].Value},", built);
        Assert.Equal(5, Regex.Matches(built, @"new TextBox\b").Count);
        Assert.Single(Regex.Matches(built, "orAfterAPause: true"));
        Assert.Contains("FollowTypedField(footerBox, \"footer_html\"", built);
        Assert.Contains("_publishingChoice.FollowTypedFolders(", built);
        string choice = AppSource("Views", "PublishingChoiceView.cs");
        Assert.Contains("follow(_pathBox, \"deploy_folder_path\");", choice);
        Assert.Contains("_followTypedFolder?.Invoke(folderBox, \"additional_deploy_targets\");", choice);
    }

    [Fact]
    public void ThePageWritesWhatIsTypedAsItGoesAsPlantoirLeavesTheFrontAndAsTheWindowCloses()
    {
        Assert.Contains("if (!IsLoaded) TheFieldsAreGone();", View);
        Assert.Contains("if (args.WindowActivationState == WindowActivationState.Deactivated) WriteWhatIsBeingTyped();", View);
        string window = AppSource("MainWindow.xaml.cs");
        int closing = window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal);
        int typed = window.IndexOf("(DetailHost.Content as CourseSettingsView)?.WriteWhatIsBeingTyped();", closing, StringComparison.Ordinal);
        int asks = window.IndexOf("if (!App.ClosingThisQuits(this))", closing, StringComparison.Ordinal);
        Assert.True(typed > closing && typed < asks);
        Assert.Contains("App.Settings.AChangeIsInHand || SettingsAutosave.AnyIsWriting;", window);
        Assert.Contains("await SettingsAutosave.WhenEveryWriteEnds();", window);
    }
}
