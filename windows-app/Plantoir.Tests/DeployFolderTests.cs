using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #986: a deploy folder is chosen, never typed; its row; and Deploy greyed
/// while it cannot be used. The cases are <c>app-rules.json</c> →
/// <c>configurationRules.deployFolderRow</c> (the mac's <c>DeployFolderTests</c>).
/// </summary>
public sealed class DeployFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-deploy-folder").FullName;
    private readonly string _folder;
    private readonly string _missing;
    private readonly string _file;
    private readonly string _locked;

    public DeployFolderTests()
    {
        _folder = Directory.CreateDirectory(Path.Combine(_root, "site")).FullName;
        _missing = Path.Combine(_root, "gone");
        _file = Path.Combine(_root, "a-file.txt");
        File.WriteAllText(_file, "x");
        _locked = Directory.CreateDirectory(Path.Combine(_root, "locked")).FullName;
        SetLock(_locked, locked: true);
    }

    public void Dispose()
    {
        SetLock(_locked, locked: false);
        Directory.Delete(_root, recursive: true);
    }

    private static void SetLock(string folder, bool locked)
    {
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var info = new DirectoryInfo(folder);
        DirectorySecurity security = info.GetAccessControl();
        if (locked) security.AddAccessRule(rule); else security.RemoveAccessRule(rule);
        info.SetAccessControl(security);
    }

    private static JsonNode Rules => ContractLoader.LoadJson("app-rules.json")["configurationRules"]!;
    private static string Gone => ContractLoader.LoadJson("shared-rules.json")["courseSettingsWording"]!["deployFolderGone"]!.ToString();

    private static CourseConfiguration Course(string target, string path, params CourseConfiguration.AdditionalDeployTarget[] additional)
    {
        var config = CourseConfiguration.FromDictionary(new JObject());
        config.DeployTarget = target;
        config.DeployFolderPath = path;
        config.AdditionalDeployTargets = additional.ToList();
        return CourseConfiguration.FromDictionary(config.Values);
    }

    private static CourseConfiguration.AdditionalDeployTarget FolderCopy(string path) => new("local_folder", path);

    // ---- The row ---------------------------------------------------------------------

    [Fact]
    public async Task EveryContractCaseHoldsForThePrimaryFolderAndTheAdditionalOne()
    {
        var cases = Rules["deployFolderRow"]!["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        foreach (var c in cases)
        {
            string input = c!["input"]!.ToString();
            string path = input.Replace("@FOLDER@", _folder).Replace("@MISSING@", _missing)
                               .Replace("@FILE@", _file).Replace("@LOCKED@", _locked);
            string? line = c["line"]?.ToString() switch
            {
                null => null,
                "deployFolderGone" => Gone,
                "expectProblem" => Rules["deployFolder"]!.AsArray()
                    .Single(problem => problem!["input"]!.ToString() == input)!["expectProblem"]!.ToString(),
                var other => throw new Xunit.Sdk.XunitException($"a line nobody knows: {other}"),
            };
            var looks = new FolderLooks(DeployFolders.TakesFiles);
            DeployFolders.LookAt(path, looks);
            if (CourseConfiguration.DeployFolderLocationProblem(path) is null) await looks.Look(path);

            DeployFolderRow row = DeployFolders.Row(path, looks);
            Assert.True(line == row.Line, $"{input}: said \"{row.Line}\"");
            Assert.True(c["trail"]!.ToString() == row.Shown.ToString().ToLowerInvariant(), $"{input}: the trail is {row.Shown}");
            bool available = c["deployAvailable"]!.GetValue<bool>();
            foreach (var course in new[] { Course("local_folder", path), Course("netlify", "", FolderCopy(path)) })
                Assert.True(available == DeployFolders.AllUsable(course.SavedDeployDestinations, looks), $"{input}: Deploy");
        }
    }

    [Fact]
    public void TheSentenceIsTheContractsAndTheGreyedButtonsHelp()
    {
        Assert.Equal("Select a new folder to make it possible to deploy your site.", Gone);
        Assert.Equal(Gone, CourseSettingsWording.DeployFolderGone);
        var greyed = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: null, renamingAFolder: false,
                                           copying: false, courseCode: "ICS3U", deployFoldersAreUsable: false);
        Assert.Equal(new SectionButtons.Look(false, Gone, Gone), greyed);
        var usable = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: null, renamingAFolder: false,
                                           copying: false, courseCode: "ICS3U", deployFoldersAreUsable: true);
        Assert.Equal(new SectionButtons.Look(true, SectionButtons.DeployOrdinaryHelp, ""), usable);
        // The folder's readiness is said first, as on the mac.
        var notReady = SectionButtons.Deploy(deployUnderWay: false, heldElsewhere: DeployHold.Nothing, notReady: "not ready", renamingAFolder: false,
                                             copying: false, courseCode: "ICS3U", deployFoldersAreUsable: false);
        Assert.Equal("not ready", notReady.Tip);
    }

    [Fact]
    public void OnlyAFolderDestinationHoldsDeployAndOnlyByTheSavedSettings()
    {
        var looks = new FolderLooks(_ => false);
        var course = Course("cloudflare_pages", "", new CourseConfiguration.AdditionalDeployTarget("netlify", ""));
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        course.DeployTarget = "local_folder";   // edited, not saved
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        Assert.False(DeployFolders.AllUsable(course.AllDeployDestinations, looks));
    }

    [Fact]
    public void LookingAtAFolderWritesNothingInIt()
    {
        var before = new DateTime(2026, 1, 5, 8, 0, 0, DateTimeKind.Utc);
        Directory.SetLastWriteTimeUtc(_folder, before);
        Assert.True(DeployFolders.TakesFiles(_folder));
        Assert.Equal(before, Directory.GetLastWriteTimeUtc(_folder));
        Assert.Empty(Directory.GetFileSystemEntries(_folder));
    }

    // ---- Looking off the window's thread ------------------------------------------------

    [Fact]
    public async Task AFolderThatNeverAnswersHoldsNothingUpAndTheLastAnswerStands()
    {
        using var mayAnswer = new ManualResetEventSlim(true);
        int asked = 0, atOnce = 0, mostAtOnce = 0;
        bool answer = false;
        var looks = new FolderLooks(_ =>
        {
            int now = Interlocked.Increment(ref atOnce);
            mostAtOnce = Math.Max(mostAtOnce, now);
            Interlocked.Increment(ref asked);
            mayAnswer.Wait();
            Interlocked.Decrement(ref atOnce);
            return Volatile.Read(ref answer);
        });
        Assert.Null(looks.Answer(_folder));
        Assert.Equal(DeployFolderRow.Trail.Plain, DeployFolders.Row(_folder, looks).Shown);   // nothing found wrong yet
        Assert.False(await looks.Look(_folder));
        Assert.Equal(DeployFolderRow.Trail.Questioned, DeployFolders.Row(_folder, looks).Shown);

        int news = 0;
        looks.Changed += () => Interlocked.Increment(ref news);
        mayAnswer.Reset();
        Volatile.Write(ref answer, true);
        Task<bool> first = looks.Look(_folder);
        Task<bool> second = looks.Look(_folder);   // the window came to the front again meanwhile
        Assert.False(first.IsCompleted);
        Assert.False(looks.Answer(_folder));       // the last answer stands
        mayAnswer.Set();
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(looks.Answer(_folder));
        Assert.Equal(1, mostAtOnce);
        Assert.InRange(asked, 2, 3);
        Assert.Equal(1, news);
    }

    [Fact]
    public async Task AskedAgainDuringALookLooksOnceMore()
    {
        using var asking = new ManualResetEventSlim();
        using var mayAnswer = new ManualResetEventSlim();
        int asked = 0;
        var looks = new FolderLooks(_ =>
        {
            int turn = Interlocked.Increment(ref asked);
            asking.Set();
            mayAnswer.Wait();
            return turn == 2;   // the drive came back during the first look
        });
        Task<bool> look = looks.Look(_folder);
        asking.Wait();
        _ = looks.Look(_folder);
        mayAnswer.Set();
        Assert.True(await look);
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task DeployComesBackWithTheFolder()
    {
        var course = Course("local_folder", _missing);
        var looks = new FolderLooks(DeployFolders.TakesFiles);
        await looks.Look(_missing);
        Assert.False(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
        Directory.CreateDirectory(_missing);
        await looks.Look(_missing);
        Assert.True(DeployFolders.AllUsable(course.SavedDeployDestinations, looks));
    }

    // ---- Choosing ----------------------------------------------------------------------

    [Fact]
    public async Task CancelPutsTheControlsBackAndChangesNothing()
    {
        var course = Course("netlify", "");
        string before = course.Values.ToString();
        int putBack = 0;
        var choice = new DeployFolderChoice(() => Task.FromResult<string?>(null));
        foreach (var slot in new[] { DeployFolderSlot.Primary, DeployFolderSlot.Additional })
            await choice.Choose(slot, (_, path) => course.DeployFolderPath = path, () => putBack++);
        Assert.Equal(2, putBack);
        Assert.Null(choice.Asking);
        Assert.Equal(before, course.Values.ToString());
        Assert.False(course.HasUnsavedChanges);
    }

    [Fact]
    public async Task OnlyOnePickerIsOpenAtATime()
    {
        var answer = new TaskCompletionSource<string?>();
        int opened = 0, putBack = 0;
        var taken = new List<(DeployFolderSlot, string)>();
        var choice = new DeployFolderChoice(() => { opened++; return answer.Task; });
        Task first = choice.Choose(DeployFolderSlot.Primary, (slot, path) => taken.Add((slot, path)), () => Assert.Fail("a folder was chosen"));
        Task second = choice.Choose(DeployFolderSlot.Additional, (_, _) => { }, () => putBack++);
        Assert.Equal((1, 1), (opened, putBack));
        answer.SetResult(_folder);
        await Task.WhenAll(first, second);
        Assert.Equal(new[] { (DeployFolderSlot.Primary, _folder) }, taken);
        Assert.Null(choice.Asking);
    }

    [Fact]
    public void AFolderIsAskedForOnlyWhenNoneIsKept()
    {
        Assert.True(DeployFolderChoice.NeedsAFolder("local_folder", "  "));
        Assert.False(DeployFolderChoice.NeedsAFolder("local_folder", _folder));
        Assert.False(DeployFolderChoice.NeedsAFolder("netlify", ""));
    }

    [Fact]
    public void TheAdditionalCopyIsSwitchedOnWithItsFolderAndChosenAgain()
    {
        var netlify = new CourseConfiguration.AdditionalDeployTarget("netlify", "");
        var on = DeployFolderChoice.WithFolder(new[] { netlify }, _folder);
        Assert.Equal(new[] { netlify, FolderCopy(_folder) }, on);
        Assert.Equal(new[] { netlify, FolderCopy(_root) }, DeployFolderChoice.WithFolder(on, _root));
    }

    // ---- What a view cannot be built here to show ---------------------------------------

    private static string App(params string[] path) => File.ReadAllText(Path.Combine(
        new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(path).ToArray())).Replace("\r\n", "\n");

    [Fact]
    public void NoTextBoxTakesAFolderAndNothingElseChoosesOne()
    {
        string view = App("Views", "PublishingChoiceView.cs");
        Assert.DoesNotContain("TextBox", view);
        Assert.DoesNotContain("Pickers.FolderPicker", view);
        Assert.Contains("Services.DeployFolderPicker.Ask(", view);
        foreach (string file in new[] { "CourseSettingsView.xaml.cs", "NewCourseDialog.cs" })
            Assert.DoesNotContain("Pickers.FolderPicker", App("Views", file));
    }

    [Fact]
    public void ThereIsOneTrailInTheApp()
    {
        string app = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        var trails = new List<string>();
        foreach (string file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            string inside = Path.GetRelativePath(app, file);
            if (inside.StartsWith("bin") || inside.StartsWith("obj") || !(file.EndsWith(".xaml") || file.EndsWith(".cs"))) continue;
            string text = File.ReadAllText(file);
            if (text.Contains("<BreadcrumbBar ") || text.Contains("new BreadcrumbBar")) trails.Add(inside);
        }
        Assert.Equal(new[] { Path.Combine("Views", "FolderTrail.xaml") }, trails);
        Assert.Contains("<views:FolderTrail x:Name=\"WorkingFolderTrail\"", App("MainWindow.xaml"));
        Assert.Contains("new FolderTrail {", App("Views", "ChosenFolderRow.cs"));
    }

    [Fact]
    public void TheFolderAndItsDestinationAreOneChange()
    {
        string view = App("Views", "PublishingChoiceView.cs");
        int start = view.IndexOf("private void Take(DeployFolderSlot slot, string path)", StringComparison.Ordinal);
        Assert.True(start >= 0, "nothing takes the folder chosen");
        string take = view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        Assert.Equal(2, take.Split("Changed?.Invoke()").Length);
        Assert.True(take.IndexOf("_setPath(path)", StringComparison.Ordinal) < take.IndexOf("Changed?.Invoke()", StringComparison.Ordinal));
        Assert.True(take.IndexOf("_setTarget(\"local_folder\")", StringComparison.Ordinal) < take.IndexOf("Changed?.Invoke()", StringComparison.Ordinal));
        Assert.Contains("_onScreen()?.Take(", view);
    }

    /// <summary>An Undo may read the course again while the picker is open: the folder goes to the settings page on screen when the picker answers.</summary>
    [Fact]
    public void TheFolderChosenGoesToTheSettingsPageOnScreen()
    {
        Assert.Contains("_choice.Choose(slot, (chosenSlot, path) => _onScreen()?.Take(chosenSlot, path)", App("Views", "PublishingChoiceView.cs"));
        Assert.Contains("onScreen: () => _window.CourseSettingsOnScreen(_course)?._publishingChoice,", App("Views", "CourseSettingsView.xaml.cs"));
        Assert.Contains("!IsClosed && DetailHost.Content is CourseSettingsView page\n        && string.Equals(page.Course.DirectoryPath, course.DirectoryPath",
                        App("MainWindow.xaml.cs"));
    }

    /// <summary>A disabled button opens no tooltip (#1017), so the greyed Deploy's is its frame's; the words stay on the button for Narrator.</summary>
    [Fact]
    public void TheDeployTooltipIsOnTheButtonsFrameAndTheHelpTextOnTheButton()
    {
        string page = App("Views", "SectionDetailView.xaml.cs"), markup = App("Views", "SectionDetailView.xaml");
        Assert.Contains("SetTheTip(DeployFrame, deploy.Tip);", page);
        Assert.DoesNotContain("SetToolTip(DeployButton", page);
        Assert.DoesNotContain("SetTheTip(DeployButton", page);
        Assert.Contains("AutomationProperties.SetHelpText(DeployButton, deploy.HelpText);", page);
        int frame = markup.IndexOf("<Border x:Name=\"DeployFrame\" Grid.Column=\"7\" Background=\"Transparent\"", StringComparison.Ordinal);
        Assert.True(frame >= 0, "Deploy has no frame the pointer can rest on");
        string inside = markup[frame..markup.IndexOf("</Border>", frame, StringComparison.Ordinal)];
        int button = inside.IndexOf("<Button x:Name=\"DeployButton\"", StringComparison.Ordinal);
        Assert.True(button > 0, "Deploy is not in its frame");
        Assert.DoesNotContain("ToolTip", inside[button..]);
    }

    /// <summary>
    /// The pointer reaching Deploy has the leases looked at again (#828), and
    /// each look draws the page again: a tooltip whose words are the same is
    /// left alone, or the pointer resting there is told nothing (seen twice in
    /// a VM, 2026-12-24: <c>DeployFolderUiTests</c>).
    /// </summary>
    [Fact]
    public void ATooltipWithTheSameWordsIsNotGivenAgainUnderThePointer()
    {
        string page = App("Views", "SectionDetailView.xaml.cs");
        int start = page.IndexOf("private static void SetTheTip(FrameworkElement element, string? words)", StringComparison.Ordinal);
        Assert.True(start >= 0, "SetTheTip is gone");
        string body = page[start..page.IndexOf("\n    }", start, StringComparison.Ordinal)];
        int same = body.IndexOf("if (Equals(ToolTipService.GetToolTip(element), words)) return;", StringComparison.Ordinal);
        Assert.True(same >= 0 && same < body.IndexOf("ToolTipService.SetToolTip(element, words);", StringComparison.Ordinal), "the same words are given again");
        Assert.DoesNotContain("SetToolTip(DeployFrame", page);
        Assert.DoesNotContain("SetToolTip(PreviewButton", page);
        Assert.DoesNotContain("SetToolTip(Browser", page);
    }

    /// <summary>
    /// Open in Browser says why it is greyed the same way: its tooltip is its
    /// frame's, given only when its words change, and the pointer reaching the
    /// frame has the offer read again. By its source: no window is drawn here.
    /// </summary>
    [Fact]
    public void AGreyedOpenInBrowserSaysWhyUnderThePointer()
    {
        string page = App("Views", "SectionDetailView.xaml.cs"), markup = App("Views", "SectionDetailView.xaml");
        Assert.Contains("SetTheTip(BrowserFrame, help);", page);
        Assert.DoesNotContain("SetTheTip(BrowserButton", page);
        Assert.Contains("AutomationProperties.SetHelpText(BrowserButton, help);", page);
        Assert.Contains("BrowserFrame.PointerEntered += (_, _) => ReadTheOfferAgain();", page);
        int frame = markup.IndexOf("<Border x:Name=\"BrowserFrame\" Grid.Column=\"8\" Background=\"Transparent\"", StringComparison.Ordinal);
        Assert.True(frame >= 0, "Open in Browser has no frame the pointer can rest on");
        string inside = markup[frame..markup.IndexOf("</Border>", frame, StringComparison.Ordinal)];
        int button = inside.IndexOf("x:Name=\"BrowserButton\"", StringComparison.Ordinal);
        Assert.True(button > 0, "Open in Browser is not in its frame");
        Assert.DoesNotContain("ToolTip", inside[button..]);
    }

    /// <summary>A trail asked to show the folder it shows looks at each crumb again, and is not drawn again.</summary>
    [Fact]
    public void TheTrailLooksAgainAtTheSameFolder()
    {
        string trail = App("Views", "FolderTrail.xaml.cs");
        int same = trail.IndexOf("if (_shown == (path, lastIsQuestioned))", StringComparison.Ordinal);
        int drawn = trail.IndexOf("Crumbs.ItemsSource = ", StringComparison.Ordinal);
        Assert.True(same >= 0 && same < drawn, "the same folder is drawn again");
        Assert.Contains("LookAgain();\n            return;", trail[same..drawn]);
        Assert.Contains("Services.DriveChanges.Changed += LookAgain;", trail);
        Assert.Contains("Services.DriveChanges.Changed -= LookAgain;", trail);
        // As a window comes to the front: the main window's trail, and the deploy folder's.
        string window = App("MainWindow.xaml.cs");
        int front = window.IndexOf("InFrontAt = App.NextActivation();", StringComparison.Ordinal);
        Assert.Contains("RefreshPathBar();", window[front..window.IndexOf("ApplyMenuEnablement();", front, StringComparison.Ordinal)]);
        string choice = App("Views", "PublishingChoiceView.cs");
        int activated = choice.IndexOf("private void OnWindowActivated(", StringComparison.Ordinal);
        string body = choice[activated..choice.IndexOf("\n    }\n", activated, StringComparison.Ordinal)];
        Assert.Contains("_folder.LookAgain();", body);
        Assert.Contains("_additionalFolder?.LookAgain();", body);
    }

    [Fact]
    public void TheSectionPageLooksWhenItShowsWhenItsWindowComesForwardWhenADriveChangesAndAfterAnUndo()
    {
        string page = App("Views", "SectionDetailView.xaml.cs");
        foreach (string method in new[] { "private void OnLoaded(", "private void OnWindowActivated(", "internal void ShowTheUndoResult(" })
        {
            int start = page.IndexOf(method, StringComparison.Ordinal);
            string body = page[start..page.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
            Assert.True(body.Contains("LookAtTheDeployFolders();"), $"{method} does not look");
        }
        Assert.Contains("Services.DriveChanges.Changed += LookAtTheDeployFolders;", page);
        // The button, and the greying the offer after an Undo reads.
        Assert.Equal(3, page.Split("DeployFolders.AllUsable(").Length);
        Assert.DoesNotContain("DeployFolderProblem(", page);
        Assert.DoesNotContain("DeployFolderProblem(", App("Views", "PublishingChoiceView.cs"));
    }

    [Fact]
    public void ThePickerRefusesWithTheFoldersOwnSentenceAndStaysOpen()
    {
        string picker = App("Services", "DeployFolderPicker.cs");
        Assert.Contains("Ask(IntPtr owner) => Ask(owner, CourseConfiguration.DeployFolderProblem, startingFolder: null);", picker);
        Assert.Contains("problemWith(PathOf(dialog)) is not { } problem) return Accept;", picker);
        Assert.Contains("private const int Refuse = 1;", picker);
        Assert.Contains("return Refuse;", picker);
    }
}
