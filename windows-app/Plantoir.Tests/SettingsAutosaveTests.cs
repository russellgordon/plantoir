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
public sealed partial class SettingsAutosaveTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-settings-autosave-");
    private readonly OneThreadContext _window = new();
    private readonly List<Exception> _alerts = new();
    private readonly List<CourseConfiguration.SaveReport> _reports = new();
    private readonly Queue<Exception> _failures = new();
    /// <summary>What the page was told of Try Again: true, a change still waits after Not Now; false, everything is written.</summary>
    private readonly List<bool> _tryAgain = new();
    /// <summary>What a write answers instead of being made, one each, first first.</summary>
    private readonly Queue<Func<Task<SettingsAutosave.Attempt>>> _answers = new();
    /// <summary>Every change handed to a write, in order.</summary>
    private readonly List<SettingsAutosave.Change> _asked = new();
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
        OpenThePage();
    }

    /// <summary>A page over the course as it is now, its unwritten changes included.</summary>
    private void OpenThePage()
    {
        Course course = _course;
        _autosave = new SettingsAutosave(() => course.Configuration.Values, () => course.Configuration.LastReadOrWritten(),
            change => Write(course, change), _alerts.Add,
            () => CourseActivity.UntilNothingElseChangesTheCourse(Folder, "ICS3U"), _ => _pause.Task,
            stillWaits: () => _tryAgain.Add(true), everythingIsWritten: () => _tryAgain.Add(false),
            putRight: (key, lastGood) => course.Configuration.PutRightAtTheEndOfAnEdit(key, lastGood));
    }

    private async Task<SettingsAutosave.Attempt> Write(Course course, SettingsAutosave.Change change)
    {
        _asked.Add(change);
        if (_beforeTheWrite is { } before) await before(change);
        if (_answers.TryDequeue(out var answer)) return await answer();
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
        // Each write is handed its own setting alone: what is being written
        // and what waits count as made already.
        Assert.Equal(new[] { "locale", "show_reading_time", "locale", "locale" }, _asked.Select(change => string.Join(",", change.Keys)));
        Assert.Equal("en-US", (string?)OnDisk()["locale"]);
        Assert.Equal("en-US", (string?)Values["locale"]);
        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.False(_course.Configuration.HasUnsavedChanges);
    }

    /// <summary>
    /// #1147, the Mac's fault, which Windows does not have: a setting put back
    /// while its first change is still being written, and the page then left
    /// or its window closed at once, is put back in the file. Every control
    /// says its change in its own event, and what is being written counts as
    /// made, so nothing is left for a later look to find.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASettingPutBackWhileItIsBeingWrittenIsPutBackThoughThePageGoesAtOnce(bool theWindowCloses)
    {
        var thePageHasGone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _beforeTheWrite = _ => thePageHasGone.Task;
        await InTheWindow(() =>
        {
            Set("show_reading_time", true);
            Assert.Single(_asked);   // the first change is being written
            Set("show_reading_time", false);
            if (theWindowCloses) _autosave.EveryEditEnded();
            else _autosave.EveryFieldWasLeft();
            thePageHasGone.SetResult();
        });
        Assert.False((bool)OnDisk()["show_reading_time"]!);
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
        Assert.Matches(@"ReferenceEquals\(listed, settings\.Course\)\) settings\.ShowTheSettingsReadAgain\(\);\s*else\s*\{\s*DetailHost\.Content = null;\s*ShowDetailForSelection\(\);\s*CourseSettingsOnScreen\(settings\.Course\)\?\.TakeOverFrom\(settings\);", menu);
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

    // ---- The same choice again, after a write that did not end well (the review's H1) -------

    private static Func<Task<SettingsAutosave.Attempt>> Ends(SettingsAutosave.Outcome outcome) =>
        () => Task.FromResult(new SettingsAutosave.Attempt(outcome, new IOException(outcome.ToString())));

    [Theory]
    [InlineData(SettingsAutosave.Outcome.Failed, 2, 1)]
    [InlineData(SettingsAutosave.Outcome.Refused, 1, 0)]
    public async Task AfterAFailedOrRefusedWriteTheSameChoiceMadeAgainIsWritten(SettingsAutosave.Outcome outcome, int times, int alerts)
    {
        for (int i = 0; i < times; i++) _answers.Enqueue(Ends(outcome));
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.False((bool)OnDisk()["show_reading_time"]!);
        Assert.Equal(times, _asked.Count);
        Assert.Equal(alerts, _alerts.Count);

        await InTheWindow(() => Set("show_reading_time", false));
        await InTheWindow(() => Set("show_reading_time", true));

        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.Single(Steps());
        Assert.Equal(alerts, _alerts.Count);
    }

    [Fact]
    public async Task ARefusedChangeIsCarriedByTheNextWrite()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.Single(Steps());
    }

    [Fact]
    public async Task AfterPutItBackTheSameChoiceIsWrittenWhileThePageIsOpen()
    {
        _answers.Enqueue(() =>
        {
            Values["show_reading_time"] = false;   // Put It Back: the page reads the file again
            return Task.FromResult(new SettingsAutosave.Attempt(SettingsAutosave.Outcome.StoppedPartWay));
        });
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.Empty(Steps());

        await InTheWindow(() => Set("show_reading_time", true));

        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.Single(Steps());
    }

    [Fact]
    public async Task AfterNotNowTheStoppedChoiceIsNotCarriedButIsWrittenWhenMadeAgain()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.StoppedPartWay));
        await InTheWindow(() => Set("show_reading_time", true));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.False((bool)OnDisk()["show_reading_time"]!);

        await InTheWindow(() => Set("show_reading_time", false));
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.True((bool)OnDisk()["show_reading_time"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // all of it while the first write is still failing
    public async Task AFailedAddFolderTriedAgainPlansTheFolderOnce(bool duringTheWrite)
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!duringTheWrite) held.SetResult();
        for (int i = 0; i < 2; i++)
            _answers.Enqueue(async () => { await held.Task; return new(SettingsAutosave.Outcome.Failed, new IOException()); });
        void Add()
        {
            _autosave.AlsoMakes(new SettingsAutosave.FolderToMake("Labs", FolderScope.PerSection, "---\ntitle: T\n---\n"));
            Set("per_section_folders", new JArray("All Classes", "Labs"));
        }
        void TakeAway() => Set("per_section_folders", new JArray("All Classes"));

        if (duringTheWrite)
        {
            await InTheWindow(() => { Add(); TakeAway(); Add(); held.SetResult(); });
            await InTheWindow(() => Set("locale", "en-CA"));
        }
        else
        {
            await InTheWindow(Add);
            await InTheWindow(TakeAway);
            await InTheWindow(Add);
        }

        Assert.Single(_asked[^1].Folders);
        Assert.Equal("addFolder", (string?)Assert.Single(Steps())["action"]!["key"]);
        Assert.True(File.Exists(Path.Combine(CourseFolder, "section1", "Labs", "index.md")));
        Assert.Contains("Labs", OnDisk()["per_section_folders"]!.Values<string>());
    }

    [Fact]
    public async Task AFolderTakenOffTheListAfterAFailedAddIsForgotten()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() =>
        {
            _autosave.AlsoMakes(new SettingsAutosave.FolderToMake("Labs", FolderScope.PerSection));
            Set("per_section_folders", new JArray("All Classes", "Labs"));
        });
        await InTheWindow(() => Set("per_section_folders", new JArray("All Classes")));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.Empty(_asked[^1].Folders);
    }

    [Fact]
    public async Task AddingAFolderAlreadyOnDiskIsStillAnAddFolderStep()
    {
        string labs = Path.Combine(CourseFolder, "section1", "Labs");
        Directory.CreateDirectory(labs);
        await InTheWindow(() =>
        {
            _autosave.AlsoMakes(new SettingsAutosave.FolderToMake("Labs", FolderScope.PerSection));
            Set("per_section_folders", new JArray("All Classes", "Labs"));
        });
        Assert.Equal("addFolder", (string?)Assert.Single(Steps())["action"]!["key"]);
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        Assert.True(Directory.Exists(labs));
    }

    // ---- While the Put It Back question is up (the review's M1) --------------------------------

    [Fact]
    public async Task NothingIsWrittenBehindTheQuestionAndWhatWasTypedIsWrittenOnceItIsAnswered()
    {
        var asking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers.Enqueue(async () =>
        {
            asking.SetResult();
            await answered.Task;
            Values["show_reading_time"] = false;   // Put It Back
            return new(SettingsAutosave.Outcome.StoppedPartWay);
        });
        await InTheWindow(async () =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("show_reading_time", true);
            Set("course_name", "Typed meanwhile");
            await asking.Task;
            _autosave.FieldWasLeft("name");   // the alert took the keyboard
            Assert.Single(_asked);
            answered.SetResult();
        });
        Assert.Equal("Typed meanwhile", (string?)Values["course_name"]);
        Assert.Equal("Typed meanwhile", (string?)OnDisk()["course_name"]);
        Assert.False((bool)OnDisk()["show_reading_time"]!);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public void ThePageAsksBeforeTheWriteEndsAndPutsBackOnlyTheStoppedChange()
    {
        Assert.Contains("Attempt(await OfferToPutItBack(couldNotFinish, change));", View);
        Assert.Contains("SettingPutBack.AnswerForAChange(answer, couldNotFinish.Offer, _course, change)", View);
        // A question whose window closed never holds a quit.
        Assert.Contains("_window.Closed += WindowGone;", View);
    }

    // ---- Try Again (986-b) ----------------------------------------------------------------------

    [Fact]
    public async Task ARefusedChangeWaitsForTryAgainWithNothingElseChanged()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.True(_autosave.HasSomethingToTryAgain);
        Assert.Empty(_tryAgain);

        await InTheWindow(() => _autosave.WriteWhatWasNotWritten());

        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.Single(Steps());
        Assert.False(_autosave.HasSomethingToTryAgain);
        Assert.Contains(false, _tryAgain);
        Assert.Empty(_alerts);
    }

    [Fact]
    public async Task AFailedChangeWaitsForTryAgainThoughAnotherIsWrittenAndItsFieldHasTheKeyboard()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            _autosave.EditEnded("name");   // Return: the field keeps the keyboard
        });
        Assert.Single(_alerts);
        _tryAgain.Clear();   // said as the field was typed in, before anything failed

        await InTheWindow(() => Set("show_reading_time", true));
        Assert.True((bool)OnDisk()["show_reading_time"]!);
        Assert.True(_autosave.HasSomethingToTryAgain);
        Assert.Empty(_tryAgain);

        await InTheWindow(() => { Set("course_name", "Typed on"); _autosave.WriteWhatWasNotWritten(); });
        Assert.Equal("Typed on", (string?)OnDisk()["course_name"]);
        Assert.False(_autosave.HasSomethingToTryAgain);
        Assert.Single(_alerts);
    }

    [Fact]
    public async Task TryAgainThatFailsAgainSaysSoAgainAndStillWaits()
    {
        for (int i = 0; i < 4; i++) _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() => Set("locale", "en-CA"));
        await InTheWindow(() => _autosave.WriteWhatWasNotWritten());
        Assert.Equal(2, _alerts.Count);
        Assert.True(_autosave.HasSomethingToTryAgain);
        Assert.Empty(_tryAgain);
    }

    [Fact]
    public async Task AControlPutBackToWhatTheFileHoldsLeavesNothingToTryAgain()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.True(_autosave.HasSomethingToTryAgain);
        await InTheWindow(() => Set("locale", "en-US"));
        Assert.False(_autosave.HasSomethingToTryAgain);
        Assert.Equal(false, _tryAgain.LastOrDefault(true));
        Assert.Empty(Steps());
    }

    [Theory]
    [InlineData(SettingsAutosave.Outcome.StoppedPartWay)]    // Put It Back
    [InlineData(SettingsAutosave.Outcome.LeftAsItStopped)]   // Not Now
    public async Task WhatWaitedBehindAStopIsWrittenAfterPutItBackAndByTryAgainAfterNotNow(SettingsAutosave.Outcome answer)
    {
        _answers.Enqueue(() =>
        {
            Set("locale", "en-CA");   // finished while the question is up
            if (answer == SettingsAutosave.Outcome.StoppedPartWay) Values["show_reading_time"] = false;
            return Task.FromResult(new SettingsAutosave.Attempt(answer));
        });
        await InTheWindow(() => Set("show_reading_time", true));

        bool notNow = answer == SettingsAutosave.Outcome.LeftAsItStopped;
        Assert.Equal(notNow ? "en-US" : "en-CA", (string?)OnDisk()["locale"]);
        Assert.Equal(notNow, _autosave.HasSomethingToTryAgain);
        Assert.Equal(notNow, _tryAgain.Contains(true));

        await InTheWindow(() => _autosave.WriteWhatWasNotWritten());
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.False((bool)OnDisk()["show_reading_time"]!);   // the stopped change is the teacher's to make again
        Assert.False(_autosave.HasSomethingToTryAgain);
    }

    [Fact]
    public async Task AfterAnUndoOfAnotherChangeAChangeNotWrittenStillWaitsForTryAgain()
    {
        await InTheWindow(() => Set("show_reading_time", true));
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        Assert.Equal(UndoOutcomeKind.Undone, Door().Undo().Kind);
        // The course is read again, its unwritten change kept, as Undo keeps it.
        _course = Assert.Single(CourseRereading.KeepingUnsavedEdits([new Course("ICS3U", CourseFolder, CourseConfiguration.Load(ConfigPath))], [_course]));
        await InTheWindow(() => _autosave.SettingsWereReadAgain());
        Assert.True(_autosave.HasSomethingToTryAgain);

        await InTheWindow(() => _autosave.WriteWhatWasNotWritten());
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.False((bool)OnDisk()["show_reading_time"]!);
    }

    [Fact]
    public async Task ThePageThatTookAnothersPlaceTriesItsChangeAgain()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        OpenThePage();
        Assert.False(_autosave.HasSomethingToTryAgain);
        await InTheWindow(() => _autosave.AnEarlierPageCouldNotWrite());
        Assert.True(_autosave.HasSomethingToTryAgain);
        await InTheWindow(() => _autosave.WriteWhatWasNotWritten());
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
    }

    /// <summary>
    /// The review's M1: a change of this course was not written, and its page
    /// is opened again while ANOTHER course's change is being written. It
    /// looks once that write has ended, if it is still the page shown.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APageOpenedWhileAnotherCourseIsWrittenLooksOnceThatWriteEnds(bool stillShown)
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Refused));
        await InTheWindow(() => Set("locale", "en-CA"));
        OpenThePage();

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var otherForm = new JObject { ["course_name"] = "Functions" };
        var otherFile = (JObject)otherForm.DeepClone();
        var other = new SettingsAutosave(() => otherForm, () => otherFile, async _ =>
        {
            await held.Task;
            otherFile = (JObject)otherForm.DeepClone();
            return new(SettingsAutosave.Outcome.Done);
        }, _alerts.Add);

        string? whileItIsWritten = null;
        await InTheWindow(async () =>
        {
            otherForm["course_name"] = "Relations";
            other.ValuesChanged();
            Task look = _autosave.WriteWhatAnEarlierPageLeft(() => stillShown);
            whileItIsWritten = (string?)OnDisk()["locale"];
            held.SetResult();
            await look;
            await other.WhenEverythingIsWritten();
        });

        Assert.Equal("en-US", whileItIsWritten);
        Assert.Equal("Relations", (string?)otherFile["course_name"]);
        Assert.Equal(stillShown ? "en-CA" : "en-US", (string?)OnDisk()["locale"]);
    }

    /// <summary>An earlier page of the SAME course still writing: its failure is said to the new page, which does not try it a second time by itself.</summary>
    [Fact]
    public async Task AnEarlierPagesChangeThatFailsWhileTheNewPageWaitsToLookIsNotTriedTwice()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SettingsAutosave earlier = _autosave;
        _answers.Enqueue(async () =>
        {
            await held.Task;
            _autosave.AnEarlierPageCouldNotWrite();   // the page's OfferTryAgain, before the write ends
            return new(SettingsAutosave.Outcome.Refused);
        });
        await InTheWindow(async () =>
        {
            Set("locale", "en-CA");
            OpenThePage();
            Task look = _autosave.WriteWhatAnEarlierPageLeft(() => true);
            held.SetResult();
            await look;
            await earlier.WhenEverythingIsWritten();
        });
        Assert.Single(_asked);
        Assert.True(_autosave.HasSomethingToTryAgain);
    }

    [Fact]
    public async Task TheRowComesBackAfterPutItBackWhenAnEarlierChangeStillWaits()
    {
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            _autosave.EditEnded("name");   // Return: the field keeps the keyboard
        });
        _tryAgain.Clear();

        _answers.Enqueue(() =>
        {
            Values["show_reading_time"] = false;   // Put It Back, which took the row away
            return Task.FromResult(new SettingsAutosave.Attempt(SettingsAutosave.Outcome.StoppedPartWay));
        });
        await InTheWindow(() => Set("show_reading_time", true));

        Assert.True(_autosave.HasSomethingToTryAgain);
        Assert.True(Assert.Single(_tryAgain), "the page was not told that a change still waits");
    }

    /// <summary>The sentence about a preview and its button follow the previews themselves, in every window (Round 43 ruling 72).</summary>
    [Fact]
    public void TheSentenceAboutAPreviewGoesWhenTheLastOlderOneDoes()
    {
        Assert.Contains("CourseActivity.PreviewChanged += OnPreviewChanged;", View);
        Assert.Contains("CourseActivity.PreviewChanged -= OnPreviewChanged;", View);
        Assert.Contains("private void OnPreviewChanged() => DispatcherQueue?.TryEnqueue(SayNothingOfAPreviewThatHasGone);", View);
        Assert.Contains("private void SayNothingOfAPreviewThatHasGone() => Show(_strip.WhileOlderPreviewsAreUp(OpenPreviewsOfThisCourse()));", View);
        Assert.Contains("var open = _strip.OlderAmong(OpenPreviewsOfThisCourse());", View);
        // Taken before the wait for the deploys set for later, and looked at again after it.
        int taken = View.IndexOf("olderPreviews = OpenPreviewsOfThisCourse()", StringComparison.Ordinal);
        int waited = View.IndexOf("ScheduledRun.StillToCome(workingFolder, course.Code)", StringComparison.Ordinal);
        Assert.True(taken > 0 && waited > taken, "the previews up at the write are read after the wait");
        Assert.True(View.IndexOf(".WhileOlderPreviewsAreUp(OpenPreviewsOfThisCourse()));", waited, StringComparison.Ordinal) > waited);
        // The button goes with its sentence; it is greyed only for the folder's drive (#1068).
        Assert.Equal(View.Split("PreviewAgainButton.IsEnabled").Length, View.Split("PreviewAgainButton.IsEnabled = !TheFolderIsAway;").Length);
    }

    /// <summary>What no model test sees: the row, its button, the alerts on the course's page, and no trace of Save or Revert.</summary>
    [Fact]
    public void ThePageOffersTryAgainAndHasNoSaveAndNoRevert()
    {
        string page = AppSource("Views", "CourseSettingsView.xaml");
        Assert.DoesNotContain("saveButton", page);
        Assert.DoesNotContain("revertButton", page);
        Assert.Contains("settingsTryAgainButton", page);
        Assert.Contains("TryAgainButton.Content = RestoreWholeCourseWording.TryAgainButton;", View);
        Assert.Contains("PreviewAgainButton.Content = SavedSettings.PreviewButton;", View);
        Assert.Contains("stillWaits: SayAChangeStillWaits,", View);
        Assert.Contains("everythingIsWritten: NothingToTryAgain,", View);
        Assert.Contains("(PageOnScreen ?? this).XamlRoot", View);
        Assert.DoesNotContain("CourseSettings,", AppSource("MainWindow.Menus.cs"));
        Assert.DoesNotMatch(@"Add\(new MenuFlyoutSeparator\(\)\);\s*\w+\.Add\(new MenuFlyoutSeparator", AppSource("MainWindow.Menus.cs"));
        // Nothing here asks the disk about the deploy folder.
        Assert.DoesNotContain("DeployFolderProblem", View);
    }

    // ---- Two windows on one course (the review's M2) -------------------------------------------

    [Fact]
    public async Task AFieldNobodyTypedInWritesNothingWhenItIsLeftAfterAnotherWindowChangedTheSetting()
    {
        const string box = "Computer Science";   // what this window's field still shows
        var field = new TypedText(box);
        Assert.Equal(box, (string?)Values["course_name"]);
        File.WriteAllText(ConfigPath, File.ReadAllText(ConfigPath).Replace(box, "Changed in the other window", StringComparison.Ordinal));
        byte[] theirs = File.ReadAllBytes(ConfigPath);

        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Assert.True(_course.Configuration.RereadIfNothingUnsaved(ConfigPath));
            if (field.IsNewlyTyped(box, _course.Configuration.CourseName)) Set("course_name", box);
            _autosave.FieldWasLeft("name");
        });

        Assert.Equal(theirs, File.ReadAllBytes(ConfigPath));
        Assert.Empty(_asked);
    }

    [Fact]
    public void OnlyWhatIsTypedSinceTheFormPutTextThereCounts()
    {
        var field = new TypedText("Old\nline");
        Assert.False(field.IsNewlyTyped("Old\rline", "New"));
        Assert.True(field.IsNewlyTyped("Older", "New"));
        Assert.False(field.IsNewlyTyped("Older", "Newer"));    // taken once; the setting moved since
        Assert.True(field.IsNewlyTyped("Old\nline", "Newer")); // typed back again
        field.Put("Newer");
        Assert.False(field.IsNewlyTyped("Newer", "Newest"));
        Assert.False(field.IsNewlyTyped("Newest", "Newest"));  // what the setting holds already
    }

    [Fact]
    public void EveryFieldOnTheFormIsAskedThatWay()
    {
        Assert.Contains("if (!shown.IsNewlyTyped(box.Text, get())) return false;", View);
        Assert.Contains("field.Shown.Put(", View);
        string emoji = AppSource("Views", "FormBuilders.cs");
        Assert.Contains("shown.IsNewlyTyped(field.Text, get())", emoji);
        Assert.Contains("foreach (var (box, settle) in _emojiFields.ToList())", View);
    }

    // ---- What ends the writing ----------------------------------------------------------------

    [Fact]
    public async Task AnAlertThatCannotBeShownDoesNotEndTheWritingOfWhatWaits()
    {
        Course course = _course;
        _autosave = new SettingsAutosave(() => course.Configuration.Values, () => course.Configuration.LastReadOrWritten(),
            change => Write(course, change), _ =>
            {
                Set("locale", "en-CA");
                throw new InvalidOperationException("no alert");
            });
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() => Set("show_reading_time", true));
        Assert.Equal("en-CA", (string?)OnDisk()["locale"]);
        Assert.False(SettingsAutosave.AnyIsWriting);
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

    /// <summary>What else changes the course, held until disposed.</summary>
    private IDisposable BeginAnotherAction(string which) => which switch
    {
        "restore" => CourseActivity.BeginRestore(Folder, "ICS3U"),
        "rename" => CourseActivity.BeginFolderRename(Folder, "ICS3U")!,
        _ => CourseActivity.BeginUnitWordRename(Folder, "ICS3U"),
    };

    /// <summary>
    /// #986 c, the review's MEDIUM: the change waits for the other action, its
    /// field still with the keyboard, and after a close there is no later end
    /// of that edit to write it.
    /// </summary>
    [Theory]
    [InlineData("restore")]
    [InlineData("rename")]
    [InlineData("unit word")]
    public async Task WhatIsTypedAsTheWindowClosesDuringAnotherActionIsWrittenOnceThatEnds(string which)
    {
        IDisposable other = BeginAnotherAction(which);
        await _window.Start(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            _autosave.EveryEditEnded();
            return Task.FromResult(true);
        });
        Task quit = SettingsAutosave.WhenEveryWriteEnds();
        Assert.False(quit.IsCompleted);
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);

        other.Dispose();
        await quit.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal("Typed", (string?)OnDisk()["course_name"]);
        Assert.Single(Steps());
    }

    /// <summary>Typed into again while the other action goes on: that is an edit of its own, written once, when it ends.</summary>
    [Fact]
    public async Task WhatIsTypedOnAfterTheEditEndedDuringARestoreWaitsForItsOwnEnd()
    {
        IDisposable restore = BeginAnotherAction("restore");
        await _window.Start(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            _autosave.EveryEditEnded();
            Set("course_name", "Typed on");
            return Task.FromResult(true);
        });
        restore.Dispose();
        await SettingsAutosave.WhenEveryWriteEnds().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("Computer Science", (string?)OnDisk()["course_name"]);

        await InTheWindow(() => _autosave.EveryEditEnded());
        Assert.Equal("Typed on", (string?)OnDisk()["course_name"]);
        Assert.Single(Steps());
    }

    /// <summary>
    /// #986 c: the close that waited for a write comes back to the same field.
    /// A write that failed is not begun again by it, or the quit would never
    /// end; what has been typed since is.
    /// </summary>
    [Fact]
    public async Task TheCloseThatWaitedDoesNotBeginAFailedWriteAgain()
    {
        for (int i = 0; i < 4; i++) _answers.Enqueue(Ends(SettingsAutosave.Outcome.Failed));
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
            _autosave.EveryEditEnded();
        });
        Assert.Equal(2, _asked.Count);   // tried twice, then said
        Assert.Single(_alerts);

        await InTheWindow(() => _autosave.EveryEditEnded(afterTheWait: true));
        Assert.Equal(2, _asked.Count);
        Assert.Single(_alerts);

        _answers.Clear();
        await InTheWindow(() =>
        {
            Set("course_name", "Typed on");
            _autosave.EveryEditEnded(afterTheWait: true);
        });
        Assert.Equal("Typed on", (string?)OnDisk()["course_name"]);
    }

    /// <summary>
    /// #986 c: the courses are read again under half-typed text. The page keeps
    /// it, and it is written once, for the course it was typed in; a course
    /// with the same code in another working folder never takes it.
    /// </summary>
    [Fact]
    public async Task WhatIsTypedOutlivesTheCoursesReadAgainAndNeverGoesToAnotherFoldersCourse()
    {
        string elsewhere = Path.Combine(_root, "other", "courses", "ICS3U");
        Directory.CreateDirectory(elsewhere);
        string otherPath = Path.Combine(elsewhere, "course_config.json");
        File.Copy(ConfigPath, otherPath);
        string otherBefore = File.ReadAllText(otherPath);
        await InTheWindow(() =>
        {
            _autosave.EditBegan("name", "course_name");
            Set("course_name", "Typed");
        });

        var readAgain = new Course("ICS3U", CourseFolder, CourseConfiguration.Load(ConfigPath));
        var other = new Course("ICS3U", elsewhere, CourseConfiguration.Load(otherPath));
        Assert.Same(_course, Assert.Single(CourseRereading.KeepingUnsavedEdits([readAgain], [_course])));
        Assert.Same(other, Assert.Single(CourseRereading.KeepingUnsavedEdits([other], [_course])));

        await InTheWindow(() => _autosave.EveryFieldWasLeft());
        Assert.Equal("Typed", (string?)OnDisk()["course_name"]);
        Assert.Single(Steps());
        Assert.Equal(otherBefore, File.ReadAllText(otherPath));
    }

    /// <summary>#986 c: a quit to install an update raises no window's Closing, so it finishes what is typed itself, and before the installer starts.</summary>
    [Fact]
    public void AQuitToInstallAnUpdateFinishesWhatIsTypedBeforeTheInstallerStarts()
    {
        string prompts = AppSource("Services", "UpdatePrompts.cs");
        int finishes = prompts.IndexOf("await App.FinishWhatIsTypedInEveryWindow();", StringComparison.Ordinal);
        int starts = prompts.IndexOf("Process.Start(new ProcessStartInfo(installerPath", StringComparison.Ordinal);
        Assert.True(finishes > 0 && finishes < starts, "the installer starts with settings still typed and not written");
    }

    /// <summary>The review of #986 c, LOW 1: the Settings window's own change (an Account ID typed) is committed on the windows' thread and waited for, as a close waits for it.</summary>
    [Fact]
    public void AQuitToInstallAnUpdateWaitsForTheSettingsWindowsOwnChange()
    {
        string app = AppSource("App.xaml.cs");
        int from = app.IndexOf("public static async Task FinishWhatIsTypedInEveryWindow()", StringComparison.Ordinal);
        string finishing = app[from..app.IndexOf("\n    }\n", from, StringComparison.Ordinal)];
        int commits = finishing.IndexOf("Views.SettingsWindow.CommitWhatIsTyped();", StringComparison.Ordinal);
        int handedOver = finishing.IndexOf("finished.SetResult();", StringComparison.Ordinal);
        int waits = finishing.IndexOf("await Settings.WhenTheChangesInHandEnd();", StringComparison.Ordinal);
        Assert.True(commits > 0 && commits < handedOver, "an Account ID typed is not committed before the installer starts");
        Assert.True(waits > finishing.IndexOf("await finished.Task;", StringComparison.Ordinal), "the Account ID's write is not waited for");
    }

    /// <summary>The review of #986 c, LOW 2: every section's address is one setting, so a re-read keeps only the address typed here and takes the file's for the rest.</summary>
    [Fact]
    public void AReReadKeepsOnlyTheAddressTypedHere()
    {
        var start = CourseConfiguration.Load(ConfigPath);
        start.SetCustomDomain(1, "cloudflare_pages", "one.example.com");
        start.SetCustomDomain(2, "cloudflare_pages", "two.example.com");
        start.SetCustomDomain(3, "cloudflare_pages", "three.example.com");
        start.Write(ConfigPath);
        var typedHere = CourseConfiguration.Load(ConfigPath);
        typedHere.SetCustomDomain(1, "cloudflare_pages", "typed.example.com");
        typedHere.SetCustomDomain(3, "cloudflare_pages", "");
        var elsewhere = CourseConfiguration.Load(ConfigPath);
        elsewhere.SetCustomDomain(2, "cloudflare_pages", "changed.example.com");
        elsewhere.SetCustomDomain(2, "netlify", "added.example.com");
        elsewhere.Write(ConfigPath);

        typedHere.RebaseOn(CourseConfiguration.Load(ConfigPath));

        Assert.Equal("typed.example.com", typedHere.CustomDomain(1, "cloudflare_pages"));
        Assert.Equal("changed.example.com", typedHere.CustomDomain(2, "cloudflare_pages"));
        Assert.Equal("added.example.com", typedHere.CustomDomain(2, "netlify"));
        Assert.Equal("", typedHere.CustomDomain(3, "cloudflare_pages"));
        Assert.True(typedHere.HasUnsavedChanges);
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
        Assert.Equal(4, Regex.Matches(built, @"new TextBox\b").Count);
        Assert.Contains("TextBox shortBox = FormBuilders.ClubShortLabelBox(", built);
        Assert.Contains("FollowTypedField(shortBox, \"custom_short_name\"", built);
        Assert.Single(Regex.Matches(built, "orAfterAPause: true"));
        Assert.Contains("FollowTypedField(footerBox, \"footer_html\"", built);
    }

    [Fact]
    public void ThePageWritesWhatIsTypedAsItGoesAsPlantoirLeavesTheFrontAndAsTheWindowCloses()
    {
        Assert.Contains("if (!IsLoaded) TheFieldsAreGone();", View);
        // As the window comes to the front it leaves; past that it writes (#1070 reads the pictures again there).
        Assert.Matches(@"if \(args\.WindowActivationState != WindowActivationState\.Deactivated\)\n        \{\n[^}]*            return;\n        \}\n        WriteWhatIsBeingTyped\(\);", View);
        string window = AppSource("MainWindow.xaml.cs");
        int closing = window.IndexOf("private async void AskBeforeQuittingThroughWork(", StringComparison.Ordinal);
        int typed = window.IndexOf("FinishWhatIsTypedInCourseSettings(afterTheWait);", closing, StringComparison.Ordinal);
        int asks = window.IndexOf("if (!App.ClosingThisQuits(this))", closing, StringComparison.Ordinal);
        Assert.True(typed > closing && typed < asks);
        Assert.Contains("App.Settings.AChangeIsInHand || SettingsAutosave.AnyIsWriting;", window);
        Assert.Contains("await SettingsAutosave.WhenEveryWriteEnds();", window);
    }
}
