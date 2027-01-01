using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/shared-rules.json</c> → <c>aCommandWhileTheFolderIsAway</c>
/// (#1068, ruling 225.5; the mac's class of the same name): what a command says
/// when the working folder is away, through the one door
/// (<see cref="WorkingFolderDoor"/>); what a call that found an empty folder may
/// not say; that Deploy stops when nothing could be hidden; and that no backup
/// makes a folder that has gone anew. The windows' own presses are
/// <c>FolderMovedAwayUiTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public class CommandWhileTheFolderIsAwayTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Code = "ICS3U";
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-folder-away").FullName;
    private readonly string _folder;
    private readonly string _trail;

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["aCommandWhileTheFolderIsAway"]!;
    private string Moved => Path.Combine(_root, "Moved");
    private string CourseFolder => Path.Combine(_folder, "courses", Code);
    private string Trail => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    // ---- Initializer -----------------------------------------------------------------

    public CommandWhileTheFolderIsAwayTests()
    {
        SectionMenuActivity.Reset();
        _folder = Path.Combine(_root, "Teaching");
        _trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        Directory.CreateDirectory(Path.GetDirectoryName(Page(1))!);
        for (int day = 1; day <= 2; day++)
            File.WriteAllText(Page(day), $"---\npublish: true\ncreated: 2026-09-{day + 7:00}T07:00:00.000-0400\n---\nBody.\n");
    }

    public void Dispose()
    {
        SectionMenuActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions -------------------------------------------------------------------

    private string Page(int day) => Path.Combine(CourseFolder, "section1", "All Classes", $"Unit 1, Day {day}.md");

    private static string Place(int day) => $"section1/All Classes/Unit 1, Day {day}";

    private void MoveTheFolder() => Directory.Move(_folder, Moved);

    private void PutTheFolderBack() => Directory.Move(Moved, _folder);

    private SectionVerbs Verbs()
    {
        var tools = new AssistScenarioTests.RealTools(new AssistWorkspace(_folder, new FakeLauncher(), undo: new UndoHistory()) { Surface = AssistSurface.Menu });
        return new SectionVerbs(_folder, _ => Task.FromResult<IToolServer?>(tools),
            (course, section, server) => new AssistToolRunner(server, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
    }

    private static Task<AssistToolAnswer> Hide(SectionVerbs verbs, bool plan) =>
        verbs.Perform(SectionVerbs.HidePages(Code, 1, [Place(1)], plan), "Section ▸ Hide Pages…", Code, 1,
                      SubjectMenuLayout.Menu.Section, previewFollows: false);

    /// <summary>A window's door with a stand-in for its message: each time it is said, <paramref name="answer"/> is the button pressed.</summary>
    private WorkingFolderDoor Door(List<FolderThatIsAway> said, Func<bool> answer, List<string>? lookedAgain = null, Func<string?>? folderNow = null) =>
        new(folderNow ?? (() => _folder), FolderThatIsAway.LookAsync,
            away =>
            {
                said.Add(away);
                return Task.FromResult(answer());
            },
            folder =>
            {
                lookedAgain?.Add(folder);
                return Task.CompletedTask;
            });

    private static Task<bool> NothingElseStopsIt(FactsQuestion stopped) => throw new Xunit.Sdk.XunitException("said: " + stopped.Title);

    private static string App(params string[] path)
    {
        return File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. path])).Replace("\r\n", "\n");
    }

    // ---- The words ---------------------------------------------------------------------

    [Theory]
    [InlineData(LastWorkingFolder.DriveNotConnected)]
    [InlineData(LastWorkingFolder.Gone)]
    public void TheMessageIsTheContracts(string reason)
    {
        var away = new FolderThatIsAway(reason, @"E:\Teaching");
        Assert.Equal(OpenRecentWording.Title(@"E:\Teaching"), away.Title);
        JsonNode words = Rule["wording"]![reason]!;
        Assert.Equal(new[] { words["what"]!.ToString(), words["whatToDo"]!.ToString() }, away.Paragraphs);
        JsonNode buttons = Rule["buttons"]![reason]!;
        Assert.Equal(buttons["windows"]!.AsArray().Select(button => button!.ToString()), away.Buttons);
        Assert.Equal(buttons["default"]!.ToString(), away.Buttons[0]);
    }

    [Fact]
    public void EachCaseSaysWhatTheContractSays()
    {
        int seen = 0;
        foreach (JsonNode? one in Rule["cases"]!.AsArray())
        {
            bool driveIsThere = one!["driveIsConnected"]!.GetValue<bool>();
            string at = Path.Combine(_root, "case " + seen++);
            string? why;
            switch (one["folder"]!.ToString())
            {
                case "there":
                    Directory.CreateDirectory(at);
                    why = FolderThatIsAway.Look(at)?.Reason;
                    break;
                case "a file":
                    File.WriteAllText(at, "");
                    why = FolderThatIsAway.Look(at)?.Reason;
                    break;
                case "missing" when driveIsThere:
                    why = FolderThatIsAway.Look(at)?.Reason;
                    break;
                case "missing":
                    char free = Enumerable.Range('G', 20).Select(letter => (char)letter).Last(letter => !Directory.Exists(letter + @":\"));
                    why = FolderThatIsAway.Look(free + @":\Teaching")?.Reason;
                    break;
                case "not allowed":
                    why = FolderThatIsAway.For(LastWorkingFolder.Unreadable, at)?.Reason;
                    break;
                default:
                    throw new Xunit.Sdk.XunitException($"a case this test does not know: {one}");
            }
            Assert.True(one["says"]?.ToString() == why, $"{one["why"]}: {why ?? "nothing"}");
        }
        Assert.Equal(5, seen);
    }

    [Fact]
    public void OneTrailLineEachTimeItIsSaid()
    {
        new FolderThatIsAway(LastWorkingFolder.Gone, _folder).NoteThatItWasSaid();
        // The trail never holds the name of the teacher's own home folder (problemReportRedaction).
        Assert.Contains(LogRedactor.Redacting($"working folder not reopened (gone) — a command that needs it, {_folder}"), Trail);
    }

    /// <summary>The Edit menu reads the folder's Undo list each time a window comes to the front: an empty folder made there would hide that the real one was moved.</summary>
    [Fact]
    public void ReadingTheUndoListDoesNotMakeAFolderThatHasGoneAnew()
    {
        var lists = new UndoLists(Path.Combine(_root, "undo"), trail: null);
        Assert.NotNull(lists.ForWorkingFolder(_folder));
        MoveTheFolder();
        Assert.Throws<UndoJournalException>(() => lists.ForWorkingFolder(_folder));
        Assert.False(Directory.Exists(_folder), "the folder was made anew");
        Assert.Equal(LastWorkingFolder.Gone, FolderThatIsAway.Look(_folder)?.Reason);
    }

    /// <summary>What never asks: the contract's <c>staysLive</c>, and the two that say it in their own words.</summary>
    [Fact]
    public void OnlyTheContractsCommandsNeverAsk()
    {
        Assert.Equal(new[] { "backUpNow", "preview" }, Rule["keepTheirOwn"]!.AsObject().Select(pair => pair.Key).Order());
        foreach (Item item in new[] { Item.BackUpNow, Item.Preview, Item.OpenWorkingFolder, Item.OpenRecent, Item.OpenInBrowser })
            Assert.False(SubjectMenuRules.AsksForTheFolder(item), $"{item} asks");
        foreach (Item item in new[] { Item.PublishPages, Item.HidePages, Item.AddClass, Item.RebuildPreview, Item.ClassDates })
            Assert.True(SubjectMenuRules.AsksForTheFolder(item), $"{item} does not ask");
    }

    // ---- The door ----------------------------------------------------------------------

    [Fact]
    public async Task AFolderThatIsThereSaysNothing()
    {
        List<FolderThatIsAway> said = [];
        List<string> lookedAgain = [];
        Assert.Equal(WhereTheFolderIs.Here, await Door(said, () => false, lookedAgain).AskAsync());
        Assert.Empty(said);
        Assert.Equal(_folder, Assert.Single(lookedAgain));   // or the greying would hold back the command that follows
    }

    [Fact]
    public async Task OkOrCancelIsTheEndOfIt()
    {
        MoveTheFolder();
        List<FolderThatIsAway> said = [];
        Assert.Equal(WhereTheFolderIs.Away, await Door(said, () => false).AskAsync());
        Assert.Equal(LastWorkingFolder.Gone, Assert.Single(said).Reason);
    }

    /// <summary>Try Again asks the disk again: said again while it is away, and the command goes on once it is there.</summary>
    [Fact]
    public async Task TryAgainAsksAgainUntilTheFolderIsThere()
    {
        MoveTheFolder();
        List<FolderThatIsAway> said = [];
        WhereTheFolderIs asked = await Door(said, () =>
        {
            if (said.Count == 2) PutTheFolderBack();
            return true;
        }).AskAsync();
        Assert.Equal(WhereTheFolderIs.BackAgain, asked);
        Assert.Equal(2, said.Count);
    }

    /// <summary>A window that shows another folder by now, or has closed, says nothing and does nothing.</summary>
    [Fact]
    public async Task NothingIsSaidOnceTheWindowShowsAnotherFolder()
    {
        MoveTheFolder();
        List<FolderThatIsAway> said = [];
        int asked = 0;
        Assert.Equal(WhereTheFolderIs.Away, await Door(said, () => false, folderNow: () => asked++ == 0 ? _folder : null).AskAsync());
        Assert.Empty(said);
    }

    // ---- When the folder goes under a command --------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhatAnEmptyFolderMadeACallSayIsNotSaid(bool plan)
    {
        SectionVerbs verbs = Verbs();
        MoveTheFolder();
        AssistToolAnswer answer = await Hide(verbs, plan);
        Assert.Equal(LastWorkingFolder.Gone, answer.FolderAway?.Reason);
        PutTheFolderBack();
        AssistToolAnswer again = await Hide(verbs, plan);
        Assert.Null(again.FolderAway);
    }

    /// <summary>The review's M1: with the folder gone every class reads as hidden, so Deploy must stop on the hide's own answer.</summary>
    [Fact]
    public async Task DeployStopsWhenTheFolderWentBeforeTheHide()
    {
        SectionVerbs verbs = Verbs();
        MoveTheFolder();
        List<FolderThatIsAway> said = [];
        (AssistToolAnswer? hid, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(async _ => await Hide(verbs, plan: false), NothingElseStopsIt, Door(said, () => false).AskAsync);
        Assert.True(cancelled);
        Assert.Single(said);
        Assert.NotNull(hid?.FolderAway);
        Assert.False(ClassesDatedLater.TheHideWasDone(hid));
        PutTheFolderBack();
        Assert.Contains("publish: true", File.ReadAllText(Page(1)));
    }

    /// <summary>Try Again hides the classes that were unticked, and only then may the deploy go on.</summary>
    [Fact]
    public async Task TryAgainAtDeployHidesWhatWasUnticked()
    {
        SectionVerbs verbs = Verbs();
        MoveTheFolder();
        List<FolderThatIsAway> said = [];
        (AssistToolAnswer? hid, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(async _ => await Hide(verbs, plan: false), NothingElseStopsIt, Door(said, () =>
        {
            PutTheFolderBack();
            return true;
        }).AskAsync);
        Assert.False(cancelled);
        Assert.Single(said);
        Assert.True(ClassesDatedLater.TheHideWasDone(hid), hid?.Summary);
        Assert.Contains("publish: false", File.ReadAllText(Page(1)));
        Assert.Contains("publish: true", File.ReadAllText(Page(2)));
    }

    /// <summary>
    /// The classes left ticked are kept only once the deploy goes ahead (the
    /// Windows review's W1): kept before the hide, they would stay kept after a
    /// hide that stopped or a Cancel, and the next Deploy would not ask again.
    /// With nothing to hide, the folder is asked for by itself. Read from the
    /// source; <c>FolderMovedAwayUiTests</c> presses it.
    /// </summary>
    [Fact]
    public void TheTickedClassesAreKeptOnlyOnceTheDeployGoesAhead()
    {
        string view = App("Views", "SectionDetailView.xaml.cs");
        string question = view[view.IndexOf("    internal async Task<LaterClassesAnswer> AskAboutClassesDatedLaterAsync(string route)", StringComparison.Ordinal)..];
        question = question[..question.IndexOf("\n    }\n", StringComparison.Ordinal)];
        int asked = question.IndexOf("if (hiding.Count == 0 && await AsksForTheFolderAsync() == WhereTheFolderIs.Away)", StringComparison.Ordinal);
        int kept = question.IndexOf("LaterClassesKept.KeepAtDeploy(", StringComparison.Ordinal);
        int lastStop = question.LastIndexOf("return LaterClassesAnswer.Cancelled;", StringComparison.Ordinal);
        int goesAhead = question.IndexOf("return LaterClassesAnswer.GoAhead;", StringComparison.Ordinal);
        Assert.True(asked > 0 && kept > lastStop && lastStop > asked && goesAhead > kept,
                    $"asked {asked}, last stop {lastStop}, kept {kept}, goes ahead {goesAhead}");
    }

    /// <summary>
    /// The folder went while the copy was being saved, or while the pages were:
    /// the answer keeps its own message, and nothing is deployed even though the
    /// folder, read then, shows no class at all.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeployStopsWhenTheBackupOrTheSavingStoppedTheHide(bool atTheBackup)
    {
        AssistToolAnswer plain = AssistToolAnswer.Same("Not done.");
        AssistToolAnswer hid = atTheBackup
            ? plain with { BackupStopped = new BackupStopped("Title", "Sentence", []) }
            : plain with { SaveStopped = new SaveThatStopped("Title", null) };
        // No class can be seen, as in a folder that has gone.
        Task<AfterTheHide> After(AssistToolAnswer answer) => ClassesDatedLater.WhatComesAfterTheHide(new(answer, false), new MessagesAtDeploy(
            _ => Task.CompletedTask, () => 0, _ => Task.FromResult(true), () => Task.CompletedTask, () => Task.FromResult(true)));
        Assert.Equal(AfterTheHide.IsCancelled, await After(hid));
        Assert.Equal(AfterTheHide.GoesOn, await After(plain));
    }

    /// <summary>
    /// The backup, or a page, could not be saved at Deploy: its own message with
    /// Try Again, as on the Mac (the Windows review's W4). Only the one after a
    /// page uses the backup already made. Cancel leaves the answer as it was,
    /// and the deploy stops on it.
    /// </summary>
    [Fact]
    public async Task TryAgainAtDeployAfterABackupOrASavingThatStopped()
    {
        AssistToolAnswer plain = AssistToolAnswer.Same("Hidden.");
        AssistToolAnswer noBackup = plain with { BackupStopped = new BackupStopped("No backup", "Sentence", []) };
        AssistToolAnswer notSaved = plain with { SaveStopped = new SaveThatStopped("Not saved", null), ConversationBackupPath = "copy.zip" };
        AssistToolAnswer folderAway = plain with { FolderAway = new FolderThatIsAway(LastWorkingFolder.DriveNotConnected, _folder) };
        List<string> said = [];
        List<string?> triedAgain = [];
        var answers = new Queue<AssistToolAnswer>([noBackup, notSaved, folderAway, plain]);
        (AssistToolAnswer? hid, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(tryingAgain =>
        {
            triedAgain.Add(tryingAgain);
            return Task.FromResult<AssistToolAnswer?>(answers.Dequeue());
        }, stopped =>
        {
            said.Add(stopped.Title);
            return Task.FromResult(true);
        }, () => Task.FromResult(WhereTheFolderIs.BackAgain));
        Assert.Equal(new[] { "No backup", "Not saved" }, said);
        // The folder going meanwhile does not lose the copy that is there to be used.
        Assert.Equal(new[] { null, null, AssistWorkspace.TryingAgainWithItsCopy, AssistWorkspace.TryingAgainWithItsCopy }, triedAgain);
        Assert.False(cancelled);
        Assert.True(ClassesDatedLater.TheHideWasDone(hid));

        (hid, cancelled) = await ClassesDatedLater.HideUntilAnswered(_ => Task.FromResult<AssistToolAnswer?>(noBackup), _ => Task.FromResult(false),
                                                                     Door([], () => false).AskAsync);
        Assert.True(cancelled);
        Assert.True(ClassesDatedLater.WasStoppedWithNothingHidden(hid));
    }

    // ---- A backup makes no folder anew ---------------------------------------------------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABackupOfAFolderThatHasGoneDoesNotMakeItAnew(bool whole)
    {
        string courses = Path.Combine(_folder, "courses");
        Course course = Workspace.DiscoverCourses(_folder).Single(one => one.Code == Code);
        MoveTheFolder();
        BackupOccasion occasion = whole ? new BackupOccasion.TeacherPressedBackUp() : new BackupOccasion.Assistant(1);
        Exception stopped = Assert.ThrowsAny<Exception>(() => CourseArchiver.BackUpCourse(course, courses, occasion));
        Assert.True(CourseArchiver.IsAPlainBackUpFailure(stopped), stopped.ToString());
        Assert.False(Directory.Exists(_folder), "the backup made the working folder anew, empty");
    }

    // ---- Commands chosen while the disk is being asked (#770) -------------------------------

    /// <summary>F2 soon after Reload Courses: the disk had not answered yet, and F2 was dropped with nothing to show for it.</summary>
    [Fact]
    public async Task ACommandChosenWhileTheDiskIsAskedRunsInItsTurnAndOnce()
    {
        var answer = new TaskCompletionSource<bool>();
        int asked = 0;
        var ran = new List<string>();
        var commands = new CommandsWaitingForTheFolder(() => { asked++; return answer.Task; }, () => false, problem => throw problem);
        Task reload = commands.ChooseAsync("reload", _ => ran.Add("reload"));
        Task rename = commands.ChooseAsync("rename", _ => ran.Add("rename"));
        Task again = commands.ChooseAsync("rename", _ => ran.Add("rename again"));
        Assert.Empty(ran);
        answer.SetResult(true);
        await Task.WhenAll(reload, rename, again);
        Assert.Equal(["reload", "rename"], ran);
        Assert.Equal(1, asked);

        await commands.ChooseAsync("rename", _ => ran.Add("rename later"));   // the wait is over: chosen again, it runs again
        Assert.Equal(["reload", "rename", "rename later"], ran);
    }

    [Fact]
    public async Task AFolderThatIsAwayStopsEveryCommandThatWaited()
    {
        var answer = new TaskCompletionSource<bool>();
        var ran = new List<string>();
        var commands = new CommandsWaitingForTheFolder(() => answer.Task, () => false, problem => throw problem);
        Task first = commands.ChooseAsync("reload", _ => ran.Add("reload"));
        Task second = commands.ChooseAsync("rename", _ => ran.Add("rename"));
        answer.SetResult(false);
        await Task.WhenAll(first, second);
        Assert.Empty(ran);
    }

    [Fact]
    public async Task ACommandThatWaitedDoesNothingUnderTheDialogTheOneBeforeItOpened()
    {
        var answer = new TaskCompletionSource<bool>();
        bool dialogIsUp = false;
        var ran = new List<string>();
        var commands = new CommandsWaitingForTheFolder(() => answer.Task, () => dialogIsUp, problem => throw problem);
        Task first = commands.ChooseAsync("rename", _ => { ran.Add("rename"); dialogIsUp = true; });
        Task second = commands.ChooseAsync("new course", _ => ran.Add("new course"));
        answer.SetResult(true);
        await Task.WhenAll(first, second);
        Assert.Equal(["rename"], ran);

        await commands.ChooseAsync("deploy", _ => ran.Add("deploy"));   // alone, with the dialog still up
        Assert.Equal(["rename"], ran);
    }

    private static readonly SidebarSelection CourseA = new SidebarSelection.CourseItem("ICS3U"), CourseB = new SidebarSelection.CourseItem("MPM2D");

    /// <summary>Delete on A, then a click on B before the disk answers: A goes, and B is untouched.</summary>
    [Fact]
    public async Task ACommandActsOnTheRowItWasChosenForWhateverIsSelectedWhenTheDiskAnswers()
    {
        var answer = new TaskCompletionSource<bool>();
        SidebarSelection selected = CourseA;
        var removed = new List<SidebarSelection?>();
        var commands = new CommandsWaitingForTheFolder(() => answer.Task, () => false, problem => throw problem);
        Task press = commands.ChooseAsync(ChosenCommand.Of(Item.RemoveCourse, selected), chosen => removed.Add(chosen.Row));
        selected = CourseB;
        answer.SetResult(true);
        await press;
        Assert.Equal([CourseA], removed);
        Assert.Equal(CourseB, selected);
    }

    /// <summary>The same command is the same only for the same thing: Delete on A and then on B loses neither.</summary>
    [Fact]
    public async Task OneCommandChosenForTwoThingsRunsForBothAndTwiceForOneRunsOnce()
    {
        var answer = new TaskCompletionSource<bool>();
        var ran = new List<ChosenCommand>();
        var commands = new CommandsWaitingForTheFolder(() => answer.Task, () => false, problem => throw problem);
        ChosenCommand[] chosen =
        [
            ChosenCommand.Of(Item.RemoveCourse, CourseA), ChosenCommand.Of(Item.RemoveCourse, CourseB),
            ChosenCommand.Of(Item.RemoveCourse, CourseA),                                                    // again
            ChosenCommand.Of(Item.MoveToGroup, CourseA, "Algebra"), ChosenCommand.Of(Item.MoveToGroup, CourseA, "Older"),
            ChosenCommand.Of(Item.ReloadCourses, CourseA), ChosenCommand.Of(Item.ReloadCourses, CourseB),    // acts on no row: again
        ];
        var presses = new List<Task>();
        foreach (var one in chosen) presses.Add(commands.ChooseAsync(one, ran.Add));
        answer.SetResult(true);
        await Task.WhenAll(presses);
        Assert.Equal([chosen[0], chosen[1], chosen[3], chosen[4], chosen[5]], ran);
    }

    /// <summary>The row is taken as the command is chosen, and nothing after the disk's answer reads the selection.</summary>
    [Fact]
    public void TheMenuBarCarriesTheRowPastTheDisksAnswer()
    {
        string menus = App("MainWindow.Menus.cs");
        Assert.Contains("Invoke(item, run, keyName, RowToActOn);", menus);
        Assert.Contains("WhenTheFolderIsThere(ChosenCommand.Of(needs, row, detail), chosen =>", menus);
        Assert.Contains("if (SubjectMenuRules.Enabled(SituationFor(chosen.Row)).Contains(chosen.Item)) RunNow(chosen.Item, chosen.Row, run, keyName);", menus);
        string sidebar = App("Views", "SidebarPane.Menus.cs");
        string perform = sidebar[sidebar.IndexOf("internal bool Perform(Item item, SidebarSelection? row)", StringComparison.Ordinal)..];
        Assert.DoesNotMatch(new Regex(@"Workspace\.Select"), perform);
        string verbs = App("MainWindow.Verbs.cs");
        int verb = verbs.IndexOf("private async Task RunSectionVerb(Item item, SidebarSelection? row)", StringComparison.Ordinal);
        Assert.True(verb > 0);
        Assert.DoesNotMatch(new Regex(@"Workspace\.Select"), verbs[verb..verbs.IndexOf("catch (Exception ex)", verb, StringComparison.Ordinal)]);
    }

    /// <summary>Acts made by one line of code say what they act on, or the second would be taken for the first again.</summary>
    [Theory]
    [InlineData("Views/SectionDetailView.xaml.cs", "RepairFromTheProblemsTabAsync(row), chosen: (this, row.Id))")]
    [InlineData("Views/SectionDetailView.xaml.cs", "FixWithAsync(press), chosen: (this, press))")]
    [InlineData("Views/SectionDetailView.Coverage.cs", "OpenTheCodeNow(link), chosen: (this, link))")]
    [InlineData("Views/CourseSettingsView.xaml.cs", "OpenRenameFolderDialog(name, FolderScope.Shared), chosen: (this, name, FolderScope.Shared))")]
    [InlineData("Views/CourseSettingsView.xaml.cs", "OpenRenameFolderDialog(name, FolderScope.PerSection), chosen: (this, name, FolderScope.PerSection))")]
    [InlineData("Views/SidebarPane.Menus.cs", "chosen: (selection, detail ?? action.Method));")]
    [InlineData("Views/SidebarPane.ReferenceGroups.cs", "Selecting(row, act, (course.Code, group))()")]
    public void EachActSaysWhatItActsOn(string file, string says) => Assert.Contains(says, App(file.Split('/')));

    /// <summary>A problem unticked, and another ticked, before the disk answers: the list handed over is the one of the press.</summary>
    [Fact]
    public async Task FixWithHandsOverTheProblemsTickedAtThePress()
    {
        static SectionProblemRow Problem(string id) => new() { Id = id, Kind = "figuresCouldNotBeDrawn", Page = $"Unit 1/{id}" };
        SectionProblemsRecord Built(params SectionProblemRow[] rows) => new()
        {
            Course = Code, Section = 1, BuildId = "1", BuiltAt = DateTimeOffset.Parse("2026-11-01T10:00:00Z"),
            Rows = rows, PagesShown = [], SiteSaidComplete = true,
        };
        var shown = Built(Problem("a"), Problem("b"), Problem("c"));
        var ticked = new HashSet<string> { "a", "b" };
        var answer = new TaskCompletionSource<bool>();
        var handed = new List<FixWithAssistant.Handover>();
        var commands = new CommandsWaitingForTheFolder(() => answer.Task, () => false, problem => throw problem);
        Task Press() => commands.ChooseAsync(FixWithAssistant.PressOf(FixWithAssistant.Assistant.Claude, shown, ticked.Contains),
                                             press => handed.Add(FixWithAssistant.HandoverOf(shown, [], press)));
        Task first = Press(), twice = Press();
        ticked.Remove("a");
        ticked.Add("c");
        shown = Built(Problem("a"), Problem("c"));   // built again meanwhile: b is no longer a problem
        answer.SetResult(true);
        await Task.WhenAll(first, twice);
        FixWithAssistant.Handover only = Assert.Single(handed);   // pressed twice for the same problems
        Assert.Equal("a", Assert.Single(only.Rows).Id);
        Assert.Equal(1, only.Unticked);
    }

    /// <summary>
    /// What a press reads from its page, a tick or the unit chosen, it reads
    /// BEFORE the disk is asked, and acts on that.
    /// </summary>
    [Theory]
    [InlineData("Views/SectionProblemsView.cs", "button.Click += (_, _) => fix(FixWithAssistant.PressOf(assistant, _shownRecord, IsTicked));")]
    [InlineData("Views/SectionDetailView.xaml.cs", "_problemsView.HandoverOf(press) is not { HasRows: true } handover")]
    [InlineData("Views/PlanShareBarView.cs", "var ticks = new Ticks(_protects, _includesAnswerKeys); if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) press(ticks);")]
    [InlineData("Views/PlanShareBarView.cs", "ticks => Choose(ticks.Protects ? PlanShareChoice.ShareProtected : PlanShareChoice.ShareOpen, ticks)")]
    [InlineData("Views/PlanShareBarView.cs", "share.Press(Work(ThisYear), choice, ticks.IncludesAnswerKeys)")]
    [InlineData("Views/PlanningTabView.cs", "string? onScreen = AddressOnScreen(), chosen = ChosenAddress; if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) await OpenInTheBrowser(onScreen, chosen);")]
    [InlineData("Views/PlanningTabView.cs", "PlanInTheBrowser.Press(onScreen, chosen, _guard,")]
    public void WhatThePageShowsIsReadAtThePress(string file, string says) =>
        Assert.Contains(says, Regex.Replace(App(file.Split('/')), @"\s+", " "));

    /// <summary>The window test's hold on the disk's answer is in no teacher's copy.</summary>
    [Fact]
    public void TheHoldOnTheDisksAnswerExistsOnlyInADebugBuild()
    {
        RenameFolderHeldForTestsTests.OnlyInsideDebug(App("App.xaml.cs"), "--folder-check-holds" + "-for-tests", "App.xaml.cs");
        RenameFolderHeldForTestsTests.OnlyInsideDebug(App("MainWindow.TheFolderIsAway.cs"), "TheDisksAnswerHoldsForTestsUntil", "MainWindow.TheFolderIsAway.cs");
    }

    // ---- What only a window can press, read from the source --------------------------------

    /// <summary>
    /// Every way in asks: the menu bar and its keys, a row's menu, and each
    /// button that needs the folder. Preview and Back Up Now keep their own words.
    /// </summary>
    [Theory]
    [InlineData("MainWindow.Menus.cs", "if (item is { } needs && SubjectMenuRules.AsksForTheFolder(needs))")]
    [InlineData("MainWindow.EditMenu.cs", "while (!IsClosed && box is null && item.IsEnabled && !choice.MovedTheStep && !choice.ChoseCancel)")]
    [InlineData("MainWindow.xaml.cs", "button.Click += (_, _) => WhenTheFolderIsThere(action);")]
    [InlineData("Views/SidebarPane.Menus.cs", "_window.WhenTheFolderIsThere(action, chosen: (selection, detail ?? action.Method));")]
    [InlineData("Views/SidebarPane.xaml.cs", "_window.WhenTheFolderIsThere(() => _ = OpenNewCourseWizard());")]
    [InlineData("Views/SidebarPane.xaml.cs", "askForTheFolder: _window.AskForTheFolderAsync")]
    [InlineData("Views/SectionDetailView.xaml.cs", "_window.WhenTheFolderIsThere(() => _ = DeployAsync());")]
    [InlineData("Views/SectionDetailView.xaml.cs", "stopped => HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, stopped), AsksForTheFolderAsync,")]
    [InlineData("Views/SectionDetailView.Coverage.cs", "if (!await _window.TheFolderIsThereAsync() || _isTornDown || !IsLoaded) return;")]
    [InlineData("Views/CourseSettingsView.xaml.cs", "if (!await _window.TheFolderIsThereAsync()) return;")]
    [InlineData("Views/PlanningTabView.cs", "if (pressed && !await MainWindow.TheFolderIsThereAsync(XamlRoot)) return;")]
    [InlineData("Views/PlanShareBarView.cs", "if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) press(ticks);")]
    [InlineData("Views/ReferenceSummaryView.cs", "window.WhenTheFolderIsThere(() => _ = window.SidebarPane.SetSchoolYear(course));")]
    [InlineData("Views/WorkspacePickerView.xaml.cs", "if (!await _window.TheFolderIsThereAsync() || _isSettingUp) return;")]
    public void EachWayInAsksForTheFolder(string file, string asks) => Assert.Contains(asks, App(file.Split('/')));

    /// <summary>
    /// The message waits its turn for the window's one place, and the command
    /// goes on only once it has left it: under a closing dialog most commands
    /// do nothing (the review's M2).
    /// </summary>
    [Fact]
    public void TheMessageWaitsItsTurnAndTheCommandForItsClosing()
    {
        string door = App("MainWindow.TheFolderIsAway.cs");
        int shown = door.IndexOf("await DialogGate.ShowInTurnAsync(() =>", StringComparison.Ordinal);
        int gone = door.IndexOf("await DialogGate.WhenFreeAsync(Root);", StringComparison.Ordinal);
        int goesOn = door.IndexOf("return !IsClosed;", StringComparison.Ordinal);
        Assert.True(shown > 0 && gone > shown && goesOn > gone, $"shown {shown}, gone {gone}, goes on {goesOn}");
        Assert.DoesNotMatch(new Regex(@"\.ShowAsync\("), door);
    }

    /// <summary>
    /// Edit ▸ Undo moves first and asks for the folder only when nothing moved,
    /// since a step in Settings needs none; Try Again judges the step again
    /// before it moves it, or it still reads as greyed.
    /// </summary>
    [Fact]
    public void UndoMovesFirstAndTryAgainJudgesItAfresh()
    {
        string menu = App("MainWindow.EditMenu.cs");
        string chosen = menu[menu.IndexOf("    private async void ChooseEditItem(bool backward)", StringComparison.Ordinal)..];
        int moved = chosen.IndexOf("choice = await _editUndo.Choose(backward, item, box);", StringComparison.Ordinal);
        int asked = chosen.IndexOf("await AskForTheFolderAsync();", StringComparison.Ordinal);
        int judged = chosen.IndexOf("await _editUndo.Refresh();", StringComparison.Ordinal);
        int movedAgain = chosen.IndexOf("choice = await _editUndo.Choose(backward, item, null);", StringComparison.Ordinal);
        Assert.True(moved > 0 && asked > moved && judged > asked && movedAgain > judged,
                    $"moved {moved}, asked {asked}, judged {judged}, moved again {movedAgain}");
    }

    /// <summary>Get Ready asks before its workspace is made, which refuses a folder that is gone in words of another case.</summary>
    [Fact]
    public void GetReadyAsksBeforeItsWorkspaceIsMade()
    {
        string ready = App("Views", "StartOfYearDialog.cs");
        int asked = ready.IndexOf("if (await askForTheFolder() == WhereTheFolderIs.Away) return null;", StringComparison.Ordinal);
        Assert.InRange(asked, 1, ready.IndexOf("new AssistWorkspace(", StringComparison.Ordinal));
    }

    /// <summary>
    /// The folder is asked for again at the last button of Get Ready and of
    /// Pages Hidden from Students (<c>whenItGoesBetween</c>; the Windows
    /// review's W2): before the copy, or a moved folder reads as a backup that
    /// could not be saved. Said in the dialog that is up.
    /// </summary>
    [Theory]
    [InlineData("StartOfYearDialog.cs", "dialog.PrimaryButtonClick +=", "away = await FolderThatIsAway.LookAsync(folder);",
                "Task.Run(() => GoAndSayWhereItStopped(", "if (away is not null) ShowThatTheFolderIsAway(dialog, away);")]
    [InlineData("LinksChecklistDialog.cs", "ui._dialog.PrimaryButtonClick +=", "away = await FolderThatIsAway.LookAsync(workspacePath);",
                "if (away is null) (said, stopped, notBackedUp, left) = await PressPublish(", "ui.ShowThatTheFolderIsAway(away);")]
    public void TheLastButtonAsksBeforeTheCopy(string file, string press, string asks, string copies, string says)
    {
        string dialog = App("Views", file);
        dialog = dialog[dialog.IndexOf(press, StringComparison.Ordinal)..];
        int asked = dialog.IndexOf(asks, StringComparison.Ordinal);
        int copied = dialog.IndexOf(copies, StringComparison.Ordinal);
        int said = dialog.IndexOf(says, StringComparison.Ordinal);
        Assert.True(asked > 0 && copied > asked && said > copied, $"asked {asked}, copied {copied}, said {said}");
    }

    /// <summary>A Dismiss that could not be kept, and a Review… of a folder that has gone, leave the hidden pages' line where it is.</summary>
    [Fact]
    public void TheHiddenPagesLineStaysWhenTheFolderHasGone()
    {
        string view = App("Views", "SectionDetailView.xaml.cs");
        string dismiss = view[view.IndexOf("    private async void HiddenPagesDismiss_Click(", StringComparison.Ordinal)..];
        int away = dismiss.IndexOf("if (asked == WhereTheFolderIs.Away) return;", StringComparison.Ordinal);
        Assert.InRange(away, 1, dismiss.IndexOf("ReadTheHiddenPages();", StringComparison.Ordinal));
        string review = view[view.IndexOf("    private async void HiddenPagesReview_Click(", StringComparison.Ordinal)..];
        review = review[..review.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Contains("            if (!isAway)\n                ReadTheHiddenPages();", review);
    }

    /// <summary>The empty list's sentence, "no hidden pages", only once the folder is known to be there.</summary>
    [Fact]
    public void AnEmptyListIsBelievedOnlyOnceTheFolderIsThere()
    {
        string dialog = App("Views", "SectionVerbDialog.cs");
        string pages = dialog[dialog.IndexOf("public static async Task ChoosePages(", StringComparison.Ordinal)..];
        int asked = pages.IndexOf("switch (await askForTheFolder())", StringComparison.Ordinal);
        Assert.InRange(asked, 1, pages.IndexOf("AssistWording.MenuNoHiddenPages(", StringComparison.Ordinal));
        string rows = dialog[dialog.IndexOf("public static async Task ChooseWhereToMakeRoom(", StringComparison.Ordinal)..];
        Assert.InRange(rows.IndexOf("switch (await askForTheFolder())", StringComparison.Ordinal), 1, rows.IndexOf("await view.Show();", StringComparison.Ordinal));
    }
}
