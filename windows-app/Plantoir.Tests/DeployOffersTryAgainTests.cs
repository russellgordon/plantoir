using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// The classes unticked at Deploy could not be hidden (#1068, rulings 225.10
/// and 226.1; the mac's <c>DeployOffersTryAgainTests</c>): the deploy waits,
/// Try Again hides the same classes and goes on, Cancel ends both, and nothing
/// said calls them the pages ticked. The rule is <c>shared-rules.json</c> →
/// <c>classesDatedLater.answers</c>, the words <c>undo.savesOfSeveralPages</c>'s.
/// Real pages, through the menus' own call; a hide is asked for as the
/// window's <c>HideClassesForTheDeploy</c> asks for it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class DeployOffersTryAgainTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private static readonly string[] TwoOfThree = ["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"];

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-225l").FullName;

    /// <summary>For each time the hide was asked for, how it was a Try Again, null when it was none.</summary>
    private readonly List<string?> _hides = [];

    /// <summary>Each question asked, in turn.</summary>
    private readonly List<FactsQuestion> _asked = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", Code);
    private string Trail => Path.Combine(_root, "trail.txt");

    // ---- Initializer ---------------------------------------------------------------

    public DeployOffersTryAgainTests()
    {
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Trail);
        Directory.CreateDirectory(Path.GetDirectoryName(PageOf(1))!);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        WriteTheSettings("class");
        for (int day = 1; day <= 3; day++)
            File.WriteAllText(PageOf(day), $"---\npublish: true\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- Functions: Try Again and Cancel ---------------------------------------------

    /// <summary>
    /// A page in use stops the hide with nothing changed. Try Again, the page
    /// let go, hides the same classes from the copy already saved, and the
    /// deploy may go on. MUST FAIL with the stop not waited for, or with Try
    /// Again not told to the menus' server.
    /// </summary>
    [Fact]
    public async Task APageInUseWaitsAndTryAgainHidesTheSameClasses()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using FileStream held = Held(PageOf(2));
        (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            stopped =>
            {
                _asked.Add(stopped);
                Assert.Equal([1, 2, 3], PublishedDays());
                held.Dispose();
                return Task.FromResult(true);
            });

        Assert.False(cancelled);
        Assert.Null(answer!.SaveStopped);
        Assert.Equal([3], PublishedDays());
        FactsQuestion question = Assert.Single(_asked);
        Assert.Equal("The classes you unticked were not hidden.", question.Title);
        Assert.Equal(("Try Again", "Cancel"), (question.Action, question.Cancel));
        Assert.Equal("Unit 1, Day 2", Assert.Single(question.Rows).Value);
        Assert.Equal([null, AssistWorkspace.TryingAgainWithItsCopy], _hides);
        Assert.Single(Copies());
    }

    /// <summary>
    /// The copy saved before the hide could not be made: the message of ruling
    /// 223.1, and Try Again saves a copy, since the stopped try has none. MUST
    /// FAIL with a stopped backup not waited for.
    /// </summary>
    [Fact]
    public async Task ABackupThatStoppedWaitsTheSameWay()
    {
        string handout = Path.Combine(CourseFolder, "Handout.docx");
        File.WriteAllText(handout, "A handout.");
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using IDisposable noPause = HeldFiles.PausingWith(_ => { });
        using var held = new FileStream(handout, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            stopped =>
            {
                _asked.Add(stopped);
                Assert.Empty(Copies());
                held.Dispose();
                return Task.FromResult(true);
            });

        Assert.False(cancelled);
        Assert.Null(answer!.BackupStopped);
        Assert.Equal([3], PublishedDays());
        Assert.StartsWith($"{Code} could not be backed up, so ", Assert.Single(_asked).Title);
        Assert.Equal([null, null], _hides);
        Assert.Single(Copies());
    }

    /// <summary>Cancel: the hide is not made again, and every class is as it was. MUST FAIL with Cancel tried again or not said.</summary>
    [Fact]
    public async Task CancelHidesNothingAndIsNotTriedAgain()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using FileStream held = Held(PageOf(2));
        (_, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            stopped => { _asked.Add(stopped); return Task.FromResult(false); });

        Assert.True(cancelled);
        Assert.Single(_asked);
        Assert.Equal([null], _hides);
        Assert.Equal([1, 2, 3], PublishedDays());
    }

    /// <summary>Stopped twice, it asks twice; the second Cancel still ends it.</summary>
    [Fact]
    public async Task StoppedAgainItAsksAgain()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using FileStream held = Held(PageOf(2));
        (_, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            stopped => { _asked.Add(stopped); return Task.FromResult(_asked.Count == 1); });

        Assert.True(cancelled);
        Assert.Equal([null, AssistWorkspace.TryingAgainWithItsCopy], _hides);
        Assert.Equal(_asked[0].Title, _asked[1].Title);
        Assert.Single(Copies());
        Assert.Equal([1, 2, 3], PublishedDays());
    }

    /// <summary>No answer at all, and an answer that worked, ask nothing here.</summary>
    [Fact]
    public async Task NoAnswerAndAHideThatWorkedAskNothing()
    {
        Func<FactsQuestion, Task<bool>> neverAsked = _ => throw new Xunit.Sdk.XunitException("asked");
        (AssistToolAnswer? none, bool givenUp) = await ClassesDatedLater.HideUntilAnswered(_ => Task.FromResult<AssistToolAnswer?>(null), neverAsked);
        Assert.Null(none);
        Assert.False(givenUp);

        await using SectionVerbs verbs = Verbs(TheWorkspace());
        (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain), neverAsked);
        Assert.NotNull(answer);
        Assert.False(cancelled);
        Assert.Equal([3], PublishedDays());
    }

    /// <summary>Another change still being made waits too, and is said of the classes unticked.</summary>
    [Fact]
    public async Task AnotherChangeStillBeingMadeWaitsToo()
    {
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null);
        await using SectionVerbs verbs = Verbs(TheWorkspace(list: list));
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            (_, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
                tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
                stopped => { _asked.Add(stopped); return Task.FromResult(false); });
            Assert.True(cancelled);
        }
        Assert.Equal("The classes you unticked could not be hidden because another change is still being made.", Assert.Single(_asked).Title);
        Assert.Equal([1, 2, 3], PublishedDays());
    }

    /// <summary>
    /// Another change stops the hide twice, then the new copy cannot be saved,
    /// then it works: one copy of the course, the newest, however often it was
    /// tried (<c>theCopyOfTheCourse</c>). MUST FAIL with the stopped attempt's
    /// copy used again, and with it left beside the new one.
    /// </summary>
    [Fact]
    public async Task OneCopyBelongsToTheHideHoweverOftenAnotherChangeStopsIt()
    {
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null);
        await using SectionVerbs verbs = Verbs(TheWorkspace(list: list));
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        UndoLock? theOtherChange = UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory());
        var copies = new List<string>();
        try
        {
            (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
                tryingAgain =>
                {
                    CourseArchiver.StoreForTesting.Value = null;
                    if (_hides.Count == 2) CourseArchiver.StoreForTesting.Value = _ => throw new IOException("no room");
                    return HideAtDeploy(verbs, TwoOfThree, tryingAgain);
                },
                stopped =>
                {
                    _asked.Add(stopped);
                    copies.Add(Assert.Single(Copies()));
                    if (_asked.Count == 2)
                    {
                        theOtherChange?.Dispose();
                        theOtherChange = null;
                    }
                    return Task.FromResult(true);
                });
            Assert.False(cancelled);
            Assert.Null(answer!.SaveStopped);
            Assert.Null(answer.BackupStopped);
        }
        finally
        {
            CourseArchiver.StoreForTesting.Value = null;
            theOtherChange?.Dispose();
        }

        Assert.Equal([null, AssistWorkspace.TryingAgainWithANewCopy, AssistWorkspace.TryingAgainWithANewCopy, AssistWorkspace.TryingAgainWithANewCopy], _hides);
        Assert.Equal(3, _asked.Count);
        Assert.StartsWith($"{Code} could not be backed up, so ", _asked[2].Title);
        Assert.NotEqual(copies[0], copies[1]);
        Assert.Equal(copies[1], copies[2]);
        Assert.NotEqual(copies[2], Assert.Single(Copies()));
        Assert.Equal([3], PublishedDays());
    }

    /// <summary>
    /// Another change stops the hide, Try Again hides the class, and the front
    /// page is read-only (#1175): the message is there for the window to keep,
    /// and the front page's own Try Again saves no copy and leaves the change's
    /// (<c>theCopyOfTheCourse</c>). MUST FAIL with a copy saved for the front
    /// page alone.
    /// </summary>
    [Fact]
    public async Task TryAgainOnTheFrontPageAfterTheHideSavesNoCopy()
    {
        string frontPage = Path.Combine(CourseFolder, "section1", "index.md");
        File.WriteAllText(frontPage, "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-12T07:00:00.000-0400\n---\n# Most Recent Class\n![[Unit 1, Day 3]]\n");
        File.SetAttributes(frontPage, FileAttributes.ReadOnly);
        var list = new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null);
        await using SectionVerbs verbs = Verbs(TheWorkspace(list: list));
        Directory.CreateDirectory(Path.GetDirectoryName(list.Journal.LockPath)!);
        UndoLock? theOtherChange = UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory());
        string firstCopy = "";
        try
        {
            (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
                tryingAgain => HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain),
                _ =>
                {
                    firstCopy = Assert.Single(Copies());
                    theOtherChange?.Dispose();
                    theOtherChange = null;
                    return Task.FromResult(true);
                });
            Assert.False(cancelled);
            Assert.Equal([1, 2], PublishedDays());
            FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer!.FrontPageStillShows);
            Assert.Equal("Unit 1, Day 3", behind.StillShows);
            string theChanges = Assert.Single(Copies());
            Assert.NotEqual(firstCopy, theChanges);

            Assert.NotNull((await verbs.TryTheFrontPageAgain(behind, "Section ▸ Hide Pages…")).StillBehind);
            File.SetAttributes(frontPage, FileAttributes.Normal);
            Assert.Null((await verbs.TryTheFrontPageAgain(behind, "Section ▸ Hide Pages…")).StillBehind);
            Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(frontPage));
            Assert.Equal(theChanges, Assert.Single(Copies()));
        }
        finally
        {
            theOtherChange?.Dispose();
            File.SetAttributes(frontPage, FileAttributes.Normal);
        }
    }

    // ---- Functions: the words (ruling 226.1) ------------------------------------------

    /// <summary>
    /// A club says meetings, and Hide Pages straight afterwards, on the same
    /// server, still says ticked. MUST FAIL with the noun not passed, or with
    /// every hide from the menus called unticked.
    /// </summary>
    [Fact]
    public async Task AClubSaysMeetingsAndHidePagesStillSaysTicked()
    {
        WriteTheSettings("meeting");
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using FileStream held = Held(PageOf(2));

        AssistToolAnswer? atDeploy = await HideAtDeploy(verbs, TwoOfThree, tryingAgain: null);
        Assert.Equal("The meetings you unticked were not hidden.", atDeploy?.SaveStopped?.Title);
        AssistToolAnswer fromTheMenu = await Hide(verbs, TwoOfThree);
        Assert.Equal("The pages you ticked were not hidden.", fromTheMenu.SaveStopped?.Title);
    }

    /// <summary>A whole unit and one class are named, as from Hide Pages.</summary>
    [Fact]
    public async Task AWholeUnitAndOneClassAreNamed()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        using FileStream held = Held(PageOf(2));

        AssistToolAnswer? unit = await HideAtDeploy(verbs, [.. TwoOfThree, "section1/All Classes/Unit 1, Day 3"], tryingAgain: null);
        Assert.Equal("Unit 1 was not hidden.", unit?.SaveStopped?.Title);
        AssistToolAnswer? one = await HideAtDeploy(verbs, [TwoOfThree[1]], tryingAgain: null);
        Assert.Equal("Unit 1, Day 2 was not hidden.", one?.SaveStopped?.Title);
    }

    /// <summary>
    /// Only some of them hidden: the table's title says unticked, across to the
    /// window, and it is never a Try Again, since pages were changed. MUST FAIL
    /// with the table's title left as Hide Pages says it.
    /// </summary>
    [Fact]
    public async Task OnlySomeHiddenIsTheTableUnderItsOwnTitle()
    {
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        AssistWorkspace workspace = TheWorkspace(door, new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null));
        await using SectionVerbs verbs = Verbs(workspace);

        (AssistToolAnswer? answer, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            _ => throw new Xunit.Sdk.XunitException("a hide left part way was offered as nothing changed"));

        Assert.False(cancelled);
        Assert.Equal("Only some of the classes you unticked were hidden.", answer!.LeftPartWay?.Title);
        Assert.Equal(answer.LeftPartWay!.Title, ChangeLeftPartWay.FromJson(JsonNode.Parse(answer.LeftPartWay.ToJson().ToJsonString()))?.Title);
    }

    /// <summary>
    /// One class unticked, and the page only it links to: the class is named
    /// over the table of both, since there is no "some" of one class. MUST
    /// FAIL with one class called "the classes you unticked".
    /// </summary>
    [Fact]
    public async Task OneClassWithItsLinkedPageIsNamedOverTheTable()
    {
        File.AppendAllText(PageOf(2), "See [[Loops]].\n");
        string loops = Path.Combine(CourseFolder, "Concepts", "Loops.md");
        Directory.CreateDirectory(Path.GetDirectoryName(loops)!);
        File.WriteAllText(loops, "---\npublishForSection1: true\n---\nLoops.\n");
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        await using SectionVerbs verbs = Verbs(TheWorkspace(door, new UndoForThisProcess(Path.Combine(_root, "state", "undo"), null)));

        AssistToolAnswer? answer = await HideAtDeploy(verbs, [TwoOfThree[1]], tryingAgain: null);

        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(answer?.LeftPartWay);
        Assert.Equal("Plantoir could not finish hiding “Unit 1, Day 2”.", left.Title);
        Assert.True(left.IsSaidInATable);
        Assert.Equal(["Loops", "Unit 1, Day 2"], left.PageRows.Select(row => row.Page));
    }

    // ---- Functions: the Undo list ---------------------------------------------------------

    /// <summary>
    /// Undo takes back the keeping first, and then the hide: Help says so
    /// (<c>help/pages/later-classes.md</c>). In the window's order, which
    /// <see cref="TheWindowKeepsNothingUntilTheHideHasWorked"/> reads.
    /// </summary>
    [Fact]
    public async Task TheKeepingIsAboveTheHideOnTheUndoList()
    {
        string listFolder = Path.Combine(_root, "state", "undo");
        var list = new UndoForThisProcess(listFolder, null);
        await using SectionVerbs verbs = Verbs(TheWorkspace(list: list));
        (_, bool cancelled) = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            _ => throw new Xunit.Sdk.XunitException("a hide that worked asked something"));
        Assert.False(cancelled);
        var dayThree = new ClassesDatedLater.Page("section1/All Classes/Unit 1, Day 3", "Unit 1, Day 3", new DateOnly(2026, 9, 12), true);
        Assert.True(LaterClassesKept.KeepAtDeploy(Folder, Code, CourseFolder, 1, [dayThree], new DateTime(2026, 9, 8, 11, 0, 0, DateTimeKind.Utc),
                                                  new UndoStepMaker("sheet", "keepClassesDatedLater"), list, door: null));

        Assert.Equal(["hidePages", "keepClassesDatedLater"], WindowsActionsOnTheMacFixture.BeginKeys(listFolder));
    }

    // ---- Functions: the window, read from source -----------------------------------------

    /// <summary>
    /// The window hides the same places at each try, and after Cancel nothing
    /// is kept and nothing is deployed; the ticked are kept only once the hide
    /// has worked. MUST FAIL with the kept record written before the hide, or
    /// with the deploy going on after Cancel.
    /// </summary>
    [Fact]
    public void TheWindowKeepsNothingUntilTheHideHasWorked()
    {
        string view = AppSource("Views", "SectionDetailView.xaml.cs");
        int hide = view.IndexOf("await ClassesDatedLater.HideUntilAnswered(", StringComparison.Ordinal);
        int cancelled = view.IndexOf("if (givenUp)", StringComparison.Ordinal);
        int partWay = view.IndexOf("if (hid?.LeftPartWay is { } left)", StringComparison.Ordinal);
        int keep = view.IndexOf("LaterClassesKept.KeepAtDeploy(", StringComparison.Ordinal);
        Assert.True(hide > 0 && cancelled > hide && partWay > cancelled && keep > partWay, $"hide {hide}, cancelled {cancelled}, part way {partWay}, keep {keep}");
        Assert.Contains("tryingAgain => _window.HideClassesForTheDeploy(_course.Code, _sectionNumber, places, tryingAgain),", view[hide..cancelled]);
        Assert.Contains("stopped => HideStoppedAtDeployDialog.AskInTurn(_window, stopped)", view[hide..cancelled]);
        Assert.Contains("ClassesDatedLater.CancelledLine(", view[cancelled..partWay]);
        Assert.Contains("return LaterClassesAnswer.Cancelled;", view[cancelled..partWay]);
        Assert.DoesNotContain("LaterClassesAnswer.GoAhead", view[cancelled..partWay]);
        // Only a hide that was made says anything of the front page (#1175).
        Assert.Contains("_deployRun.FrontPageLeftBehind = hid?.FrontPageStillShows;", view[cancelled..partWay]);
    }

    /// <summary>
    /// The table at Deploy, its pages put back by another window: Try Again
    /// there hides the classes unticked, so a second stop never says ticked, and
    /// goes on with the copy the hide at Deploy saved, so none is left over.
    /// </summary>
    [Fact]
    public void TryAgainAfterTheTableStillSaysUnticked()
    {
        string dialog = AppSource("Views", "SectionVerbDialog.cs");
        int atDeploy = dialog.IndexOf("internal static async Task ShowTheHideLeftPartWay(", StringComparison.Ordinal);
        int marked = dialog.IndexOf("{ _hidesWhatWasUntickedAtDeploy = true };", StringComparison.Ordinal);
        int next = dialog.IndexOf("private void TheWindowWent(", StringComparison.Ordinal);
        Assert.True(atDeploy > 0 && marked > atDeploy && next > marked, $"at Deploy {atDeploy}, marked {marked}, next {next}");
        Assert.Contains("view._hasSavedACopy = true;", dialog[marked..next]);
        Assert.Contains("tryingAgain: tryingAgain, untickedAtDeploy: _hidesWhatWasUntickedAtDeploy);", dialog);
    }

    /// <summary>
    /// The dialog waits its turn, Try Again first and Return's, Cancel
    /// Escape's; anything but Try Again is Cancel, a closed window among them.
    /// </summary>
    [Fact]
    public void TheDialogWaitsItsTurnAndOnlyTryAgainGoesOn()
    {
        string dialog = AppSource("Views", "HideStoppedAtDeployDialog.cs");
        Assert.Contains("DialogGate.ShowInTurnAsync(() => Make(stopped), () => window.IsClosed ? null : window.Content?.XamlRoot, () => !window.IsClosed)", dialog);
        Assert.Contains("== ContentDialogResult.Primary;", dialog);
        Assert.Contains("PrimaryButtonText = stopped.Action,", dialog);
        Assert.Contains("CloseButtonText = stopped.Cancel,", dialog);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", dialog);
    }

    /// <summary>
    /// The window's server is a program of its own: "unticked at Deploy" and
    /// Try Again travel in the call, and the server forgets them after it.
    /// </summary>
    [Fact]
    public void UntickedAtDeployIsToldToTheMenusServer()
    {
        Assert.Contains("previewFollows: false, tryingAgain: tryingAgain, untickedAtDeploy: true);", AppSource("MainWindow.Verbs.cs"));
        Assert.Contains("meta[Plantoir.Core.Assist.AssistWorkspace.UntickedAtDeployMetaKey] = \"yes\";", AppSource("Services", "McpClient.cs"));
        string server = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Mcp", "Program.cs"));
        Assert.Contains("AssistWorkspace.UntickedAtDeployMetaKey) == \"yes\";", server);
        Assert.Contains("workspace.HidesWhatWasUntickedAtDeploy = false;", server);
    }

    // ---- Helpers ---------------------------------------------------------------------

    private static string AppSource(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts]));

    private void WriteTheSettings(string noun) => File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), $$"""
        {"course_code": "{{Code}}", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
         "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit", "class_noun": "{{noun}}",
         "deploy_target": "netlify", "deploy_folder_path": ""}
        """);

    private string PageOf(int day) => Path.Combine(CourseFolder, "section1", "All Classes", $"Unit 1, Day {day}.md");

    private List<int> PublishedDays() => [.. Enumerable.Range(1, 3).Where(day => !PageFrontmatter.IsDraft(File.ReadAllText(PageOf(day)), 1))];

    /// <summary>A page a program has open: it can be read and never replaced.</summary>
    private static FileStream Held(string page) => new(page, FileMode.Open, FileAccess.Read, FileShare.Read);

    private List<string> Copies()
    {
        string backups = CourseArchiver.BackupsDirectory(Path.Combine(Folder, "courses"), Code);
        return Directory.Exists(backups) ? [.. Directory.EnumerateFiles(backups, "*.zip")] : [];
    }

    private AssistWorkspace TheWorkspace(EverythingStaysInUse? door = null, UndoForThisProcess? list = null) => new(Folder, new FakeLauncher())
    {
        Surface = AssistSurface.Menu, Patience = EverythingStaysInUse.Brief, ProgramsOfATest = new NamesNoProgram(), UndoList = list, UndoSeams = door?.Seams,
    };

    private static SectionVerbs Verbs(AssistWorkspace workspace)
    {
        var server = new TheMenusServer(workspace);
        return new SectionVerbs(workspace.FolderPath, _ => Task.FromResult<IToolServer?>(server),
            (course, section, toolServer) => new AssistToolRunner(toolServer, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
    }

    /// <summary>The hide as the window's <c>HideClassesForTheDeploy</c> makes it.</summary>
    private async Task<AssistToolAnswer?> HideAtDeploy(SectionVerbs verbs, IReadOnlyList<string> places, string? tryingAgain)
    {
        _hides.Add(tryingAgain);
        return await verbs.Perform(SectionVerbs.HidePages(Code, 1, places, plan: false), "Section ▸ Hide Pages…", Code, 1,
                                   SubjectMenuLayout.Menu.Section, ClassesDatedLater.UntickedAtDeployCounts(places.Count),
                                   previewFollows: false, tryingAgain: tryingAgain, untickedAtDeploy: true);
    }

    private static Task<AssistToolAnswer> Hide(SectionVerbs verbs, IReadOnlyList<string> places) =>
        verbs.Perform(SectionVerbs.HidePages(Code, 1, places, plan: false), "Section ▸ Hide Pages…", Code, 1, SubjectMenuLayout.Menu.Section, previewFollows: false);

    /// <summary>The menus' own server: each call says what the window told it, as <c>Plantoir.Mcp/Program.cs</c> reads it from the call.</summary>
    private sealed class TheMenusServer(AssistWorkspace workspace) : IToolServer, IHearsTheMenu
    {
        private readonly AssistScenarioTests.RealTools _tools = new(workspace);

        public string? MenuOfTheNextCalls { get; set; }
        public string? CourseOfTheNextCalls { get; set; }
        public string? TheNextCallsTryAgain { get; set; }
        public bool TheNextCallsHideWhatWasUnticked { get; set; }
        public void TheFrontPageWasPutRight(string courseCode, int section) =>
            workspace.HearOfFrontPagesPutRight(new JsonArray(AssistWorkspace.FrontPagePutRight(courseCode, section)));
        public void TheFrontPageWasRefused(string courseCode, int section, string stillShows) =>
            workspace.HearOfFrontPagesPutRight(new JsonArray(AssistWorkspace.FrontPageRefused(courseCode, section, stillShows)));

        public async Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null, CancellationToken cancellation = default)
        {
            workspace.MenuOfTheChange = AssistWorkspace.MenuNamed(MenuOfTheNextCalls);
            workspace.MenuCourseOfTheCall = CourseOfTheNextCalls;
            workspace.IsTryingAgain = TheNextCallsTryAgain is AssistWorkspace.TryingAgainWithItsCopy or AssistWorkspace.TryingAgainWithANewCopy;
            if (TheNextCallsTryAgain == AssistWorkspace.TryingAgainWithANewCopy) workspace.TheStoppedCopyMissesAChange();
            workspace.HidesWhatWasUntickedAtDeploy = TheNextCallsHideWhatWasUnticked;
            return await _tools.CallTool(name, arguments, progress, cancellation);
        }
    }

    private sealed class NamesNoProgram : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) => FileHolders.NoneOrCannotTell;
    }
}
