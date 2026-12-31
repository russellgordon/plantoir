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

    /// <summary>What deploy.ps1 prints after a leg to Netlify.</summary>
    private const string NetlifyLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"d-old\",\"beforeCreated\":\"2026-12-01T10:00:00Z\",\"after\":\"d-new\"}";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-225l").FullName;

    /// <summary>For each time the hide was asked for, how it was a Try Again, null when it was none.</summary>
    private readonly List<string?> _hides = [];

    /// <summary>Each question asked, in turn.</summary>
    private readonly List<FactsQuestion> _asked = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", Code);
    private string Trail => Path.Combine(_root, "trail.txt");
    private string FrontPage => Path.Combine(CourseFolder, "section1", "index.md");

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
        if (File.Exists(FrontPage)) File.SetAttributes(FrontPage, FileAttributes.Normal);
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

    // ---- Functions: a hide left part way (ruling 228.2) ------------------------------------

    /// <summary><c>classesDatedLater.leftPartWay.cases</c>: the button, and whether it works.</summary>
    public static TheoryData<string, bool> LeftPartWayCases()
    {
        var cases = new TheoryData<string, bool>();
        foreach (JsonNode? each in LeftPartWayRule) cases.Add(each!["button"]!.ToString(), each["works"]!.GetValue<bool>());
        return cases;
    }

    private static JsonArray LeftPartWayRule => ContractLoader.LoadJson("shared-rules.json")["classesDatedLater"]!["leftPartWay"]!["cases"]!.AsArray();

    /// <summary>
    /// Every case of the contract, with the button's own work on the real
    /// pages: what the classes unticked are afterwards, whether the deploy goes
    /// on, and whether the ticked are kept. One that did not work leaves the
    /// deploy waiting, and Not Now then ends it. MUST FAIL with a Finish that
    /// worked deploying nothing.
    /// </summary>
    [Theory]
    [MemberData(nameof(LeftPartWayCases))]
    public async Task EachButtonOfTheTableDoesWhatTheContractSays(string button, bool works)
    {
        JsonNode rule = Assert.Single(LeftPartWayRule, each => each!["button"]!.ToString() == button && each["works"]!.GetValue<bool>() == works)!;
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        await using SectionVerbs verbs = Verbs(TheWorkspace(door));
        var registry = new ChangesLeftPartWay();
        List<int>? asItIsLeft = null;
        var waits = new DeployThatWaits(() => { });
        try
        {
            ClassesDatedLater.HideAtDeploy hid = await ClassesDatedLater.HideUntilAnswered(
                tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
                _ => throw new Xunit.Sdk.XunitException("asked as if nothing had been hidden"),
                askAboutTheRest: async left =>
                {
                    if (works) door.LetGo();
                    ChangeLeftPartWay? now = button switch
                    {
                        "finishButton" => await registry.Finish(left, previewFollows: false),
                        "putEverythingBackButton" => await registry.PutEverythingBack(left),
                        "notNowButton" => left,
                        string other => throw new Xunit.Sdk.XunitException("a button this test does not know: " + other),
                    };
                    asItIsLeft = PublishedDays();
                    if (button == "notNowButton") return default;
                    Assert.Equal(works, now is null);   // not null: the same message again
                    return new TheRestAtDeploy(IsFinished: works && button == "finishButton");
                });
            Assert.Equal(rule["deploys"]!.GetValue<bool>(), !hid.Cancelled && hid.WasDone);
            if (hid.Cancelled) waits.Cancel();
            Assert.Equal(rule["tickedAreKept"]!.GetValue<bool>(), waits.GoesOn());
            List<int> published = rule["unticked"]!.ToString() switch
            {
                "hidden" => [3],
                "published" => [1, 2, 3],
                "some of them hidden" => [2, 3],
                string other => throw new Xunit.Sdk.XunitException("a state this test does not know: " + other),
            };
            Assert.Equal(published.Count, asItIsLeft!.Count);
            Assert.Contains(3, asItIsLeft);   // ticked
            Assert.Single(_hides);
        }
        finally { registry.ForgetAll(); }
    }

    /// <summary>
    /// Finish finds that another window put every page back: the deploy says so
    /// with Try Again, which hides the same classes again with the copy already
    /// saved, still called unticked, and goes on; Cancel ends it. MUST FAIL with the deploy dropped there.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PagesPutBackByAnotherWindowAreHiddenAgain(bool triesAgain)
    {
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        await using SectionVerbs verbs = Verbs(TheWorkspace(door));
        ClassesDatedLater.HideAtDeploy hid = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, TwoOfThree, tryingAgain),
            stopped => { _asked.Add(stopped); return Task.FromResult(triesAgain); },
            askAboutTheRest: async left =>
            {
                door.LetGo();
                Assert.Null(await new ChangesLeftPartWay().PutEverythingBack(left));   // the other window
                ChangeLeftPartWay now = Assert.IsType<ChangeLeftPartWay>(await new ChangesLeftPartWay().Finish(left, previewFollows: false));
                Assert.True(now.WasPutBackElsewhere);
                return new TheRestAtDeploy(IsFinished: false, PutBackElsewhere: now.NotMade);
            });
        Assert.Equal("The classes you unticked were not hidden.", Assert.Single(_asked).Title);
        Assert.Equal(!triesAgain, hid.Cancelled);
        List<int> published = triesAgain ? [3] : [1, 2, 3];
        Assert.Equal(published, PublishedDays());
        List<string?> hides = triesAgain ? [null, AssistWorkspace.TryingAgainWithItsCopy] : [null];
        Assert.Equal(hides, _hides);
        Assert.Single(Copies());
    }

    // ---- Functions: the front page left behind (ruling 227.2) --------------------------------

    /// <summary>
    /// Trap one: Cancel publishes the classes again and the step is off the
    /// Undo list, for Undo and for Redo, with the change before it on top once
    /// more. Not Now at the table takes nothing back
    /// (<see cref="EachButtonOfTheTableDoesWhatTheContractSays"/>). MUST FAIL
    /// with the hide left as it is, or with Redo offering it.
    /// </summary>
    [Fact]
    public async Task CancelAtTheFrontPagePublishesTheClassesAgainAndTheStepIsOffTheList()
    {
        TheFrontPageShows(day: 3, isReadOnly: true);
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        AssistToolAnswer before = await Hide(verbs, ["section1/All Classes/Unit 1, Day 1"]);
        Assert.NotNull(before.StepMade);
        ClassesDatedLater.HideAtDeploy hid = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain),
            _ => throw new Xunit.Sdk.XunitException("a hide that worked asked something"));
        Assert.Equal([2], PublishedDays());
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(hid.Answer!.FrontPageStillShows);
        long step = Assert.IsType<long>(hid.Step);
        Assert.NotEqual(before.StepMade, hid.Step);
        string frontPage = File.ReadAllText(FrontPage);

        int cancelled = 0;
        var waits = new DeployThatWaits(() => cancelled++);
        waits.TakesBackTheHide(() => Assert.Null(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step)));
        Assert.False(await ClassesDatedLater.TheFrontPageFollows(new FrontPageAtDeploy(behind), _ => Task.FromResult(false),
            _ => throw new Xunit.Sdk.XunitException("Cancel tried the front page")));
        waits.Cancel();

        Assert.Equal([2, 3], PublishedDays());
        Assert.Equal(frontPage, File.ReadAllText(FrontPage));
        Assert.Equal((1, false), (cancelled, waits.GoesOn()));
        UndoOffered offered = Offered();
        Assert.Equal(before.StepMade, offered.Undo.Step?.Seq);
        Assert.Null(offered.Redo.Step);
    }

    /// <summary>
    /// Another section's deploy ends while the message is up and adds its step
    /// (the review's H2): Cancel still publishes the class again, that step is
    /// still what Undo has, and neither Undo nor Redo offers the hide. MUST FAIL
    /// with only the newest step taken back.
    /// </summary>
    [Fact]
    public async Task ADeployThatEndsMeanwhileDoesNotStopTheTakingBack()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        long step = Assert.IsType<long>((await HideAtDeploy(verbs, [TwoOfThree[0]], tryingAgain: null))?.StepMade);
        var deploys = new UndoActionStep(new UndoStepMaker("sheet", UndoDeployOffer.DeployActionKey), Folder, Code, 2, undo: TheList);
        Assert.Equal(UndoDeployStepAnswer.Made, UndoDeployRecord.RecordTheDeploysStep(deploys, Code, CourseFolder, 2,
            [new UndoDeployLeg("netlify", "Netlify", true, NetlifyLine)], new HashSet<string>(), "fp-1"));
        long deploy = Assert.IsType<long>(Offered().Undo.Seq);
        Assert.NotEqual(step, deploy);

        Assert.Null(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step));

        Assert.Equal([1, 2, 3], PublishedDays());
        UndoOffered offered = Offered();
        Assert.Equal(deploy, offered.Undo.Seq);
        Assert.Null(offered.Redo.Step);
        Assert.DoesNotContain(offered.Offered, each => each.Seq == step);
    }

    /// <summary>Only the hide is taken back, under a later change of another page: that one stays, and stays what Undo has.</summary>
    [Fact]
    public async Task OnlyTheHideIsTakenBackUnderAChangeMadeSince()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        long step = Assert.IsType<long>((await HideAtDeploy(verbs, [TwoOfThree[0]], tryingAgain: null))?.StepMade);
        long since = Assert.IsType<long>((await Hide(verbs, [TwoOfThree[1]])).StepMade);
        Assert.Null(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step));
        Assert.Equal([1, 3], PublishedDays());
        UndoOffered offered = Offered();
        Assert.Equal(since, offered.Undo.Seq);
        Assert.Null(offered.Redo.Step);
    }

    /// <summary>
    /// A later change wrote the same page: nothing moves, and both steps stay
    /// on the list. MUST FAIL with a later step's own page not looked at.
    /// </summary>
    [Fact]
    public async Task ALaterChangeOfTheSamePageLeavesEverythingAsItIs()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        long step = Assert.IsType<long>((await HideAtDeploy(verbs, [TwoOfThree[0]], tryingAgain: null))?.StepMade);
        string since = File.ReadAllText(PageOf(1)) + "Saved since.\n";
        var save = new UndoActionStep(new UndoStepMaker("sheet", "savePage"), Folder, Code, 1, undo: TheList);
        save.Write(PageOf(1), since);
        save.Make();
        long later = Assert.IsType<long>(Offered().Undo.Seq);
        Assert.NotEqual(step, later);

        Assert.NotNull(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step));

        Assert.Equal(since, File.ReadAllText(PageOf(1)));
        Assert.Equal([2, 3], PublishedDays());
        UndoOffered offered = Offered();
        Assert.Equal(later, offered.Undo.Seq);
        Assert.Contains(offered.Offered, each => each.Seq == step);
    }

    /// <summary>
    /// The page was rewritten by hand while the message was up: it is not taken
    /// back, and the Undo list is as it was, since nothing would say that it had
    /// been cleared (the review's L3). MUST FAIL with the Edit menu's clearing.
    /// </summary>
    [Fact]
    public async Task ATakingBackThatIsRefusedLeavesTheUndoList()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        long before = Assert.IsType<long>((await Hide(verbs, [TwoOfThree[1]])).StepMade);
        long step = Assert.IsType<long>((await HideAtDeploy(verbs, [TwoOfThree[0]], tryingAgain: null))?.StepMade);
        File.WriteAllText(PageOf(1), "Rewritten by hand.\n");

        Assert.NotNull(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step));

        Assert.Equal("Rewritten by hand.\n", File.ReadAllText(PageOf(1)));
        UndoOffered offered = Offered();
        Assert.Equal(step, offered.Undo.Seq);
        Assert.Contains(offered.Offered, each => each.Seq == before);
    }

    // ---- Functions: the trail after Cancel (ruling 240.3) ---------------------------------

    /// <summary>Every case of <c>unticked classes after Cancel at Deploy</c>, word for word.</summary>
    [Fact]
    public void EveryCaseOfTheLineAfterCancel()
    {
        JsonNode entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(each => each!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.UntickedClassesAfterCancel))!;
        JsonArray cases = entry["cases"]!.AsArray();
        Assert.Equal(9, cases.Count);
        foreach (JsonNode? each in cases)
        {
            var hidden = new List<string>();
            foreach (JsonNode? place in each!["stillHidden"]!.AsArray()) hidden.Add(place!.ToString());
            var unticked = new List<ClassesDatedLater.Page>();
            var pagesNow = new List<ClassesDatedLater.Page>();
            foreach (JsonNode? place in each["unticked"]!.AsArray())
            {
                var page = new ClassesDatedLater.Page(place!.ToString(), "a title", new DateOnly(2026, 9, 14), true);
                unticked.Add(page);
                pagesNow.Add(page with { Visible = !hidden.Contains(page.Place) });
            }
            Assert.Equal(each["expect"]!.ToString(), ClassesDatedLater.AfterCancelLine(
                unticked, ClassesDatedLater.StillHidden(unticked, pagesNow), each["isTakenBack"]!.GetValue<bool>(),
                ClassPageSchemes.NounReading(each["noun"]?.ToString())));
        }
    }

    /// <summary>
    /// The window's own two calls, on real pages: published again, how many;
    /// refused under a later change that published one of them, the other alone is
    /// still hidden. MUST FAIL with the publishing
    /// said whatever came of it, or with the pages not read again.
    /// </summary>
    [Fact]
    public async Task CancelSaysOnTheTrailWhatBecameOfTheClasses()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        Course course = new Course(Code, CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));
        IReadOnlyList<ClassesDatedLater.Page> unticked = [.. ClassesDatedLater.ClassPages(course, 1).Where(page => TwoOfThree.Contains(page.Place))];
        Assert.Equal(2, unticked.Count);
        string published = File.ReadAllText(PageOf(1));

        long step = Assert.IsType<long>((await HideAtDeploy(verbs, TwoOfThree, tryingAgain: null))?.StepMade);
        ClassesDatedLater.NoteAfterCancel(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step) is null, unticked, course, 1);
        Assert.Equal(["after Cancel at Deploy, published 2 classes again"], LinesAfterCancel());

        step = Assert.IsType<long>((await HideAtDeploy(verbs, TwoOfThree, tryingAgain: null))?.StepMade);
        var since = new UndoActionStep(new UndoStepMaker("sheet", "savePage"), Folder, Code, 1, undo: TheList);
        since.Write(PageOf(1), published);
        since.Make();
        ClassesDatedLater.NoteAfterCancel(UndoTakenBack.TakeBackTheHide(Folder, Code, 1, step) is null, unticked, course, 1);
        Assert.Equal([1, 3], PublishedDays());
        Assert.Equal("after Cancel at Deploy, could not publish 1 class again, so it is still hidden: " + TwoOfThree[1], LinesAfterCancel().Last());
        Assert.Equal(2, LinesAfterCancel().Count);
    }

    private List<string> LinesAfterCancel()
    {
        var lines = new List<string>();
        foreach (string line in File.ReadAllLines(Trail))
        {
            int start = line.IndexOf("after Cancel at Deploy", StringComparison.Ordinal);
            if (start >= 0) lines.Add(line[start..]);
        }
        return lines;
    }

    /// <summary>
    /// A front page that cannot be read has not followed (the review's H1): Try
    /// Again while another program lets nobody read it asks again, with the
    /// cause it has now, and only once it can be read and written does the
    /// deploy go on. MUST FAIL with a page that could not be read taken for one
    /// put right.
    /// </summary>
    [Fact]
    public async Task AMessageIsKeptWhileTheFrontPageCannotBeRead()
    {
        TheFrontPageShows(day: 3, isReadOnly: true);
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        AssistToolAnswer? hid = await HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain: null);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(hid?.FrontPageStillShows);
        using IDisposable noPause = HeldFiles.PausingWith(_ => { });
        FileStream? held = null;
        var asked = new List<FrontPageStillShows>();
        try
        {
            Assert.True(await ClassesDatedLater.TheFrontPageFollows(new FrontPageAtDeploy(behind),
                still =>
                {
                    asked.Add(still);
                    if (asked.Count == 1)
                    {
                        File.SetAttributes(FrontPage, FileAttributes.Normal);
                        held = new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.None);
                    }
                    else held?.Dispose();
                    return Task.FromResult(asked.Count < 4);
                },
                async still => (await verbs.TryTheFrontPageAgain(still, "Section ▸ Hide Pages…", previewFollows: false)).StillBehind));
        }
        finally { held?.Dispose(); }
        Assert.Equal(2, asked.Count);
        Assert.Equal((true, false), (asked[0].IsReadOnly, asked[1].IsReadOnly));
        Assert.Equal("Unit 1, Day 3", asked[1].StillShows);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// It cannot be read just after the hide: what it showed before is what it
    /// shows, and the same message holds the deploy. Never read at all, which
    /// class it shows is not known: nothing is asked and nothing is deployed.
    /// One that showed the right class before has nothing to follow. MUST FAIL
    /// with a page that could not be read taken for one that followed.
    /// </summary>
    [Fact]
    public async Task AFrontPageThatCannotBeReadAfterTheHideHoldsTheDeploy()
    {
        TheFrontPageShows(day: 3, isReadOnly: false);
        string? before = await SectionVerbs.TheFrontPageBeforeTheHide(Folder, Code, 1);
        Assert.Equal(File.ReadAllText(FrontPage), before);
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        await HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain: null);
        string followed = File.ReadAllText(FrontPage);
        Assert.Contains("![[Unit 1, Day 2]]", followed);
        File.WriteAllText(FrontPage, before);
        using IDisposable noPause = HeldFiles.PausingWith(_ => { });
        using (new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            FrontPageAtDeploy known = await SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, 1, before);
            Assert.False(known.HasFollowed);
            Assert.Equal(("Unit 1, Day 3", false), (known.Behind!.StillShows, known.Behind.IsReadOnly));

            FrontPageAtDeploy unknown = await SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, 1, before: null);
            Assert.Equal((false, true), (unknown.HasFollowed, unknown.CannotTell));
            Assert.False(await ClassesDatedLater.TheFrontPageFollows(unknown, _ => throw new Xunit.Sdk.XunitException("asked with no class to name"),
                _ => throw new Xunit.Sdk.XunitException("tried")));

            Assert.True((await SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, 1, followed)).HasFollowed);
        }
        Assert.True((await SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, 1, before)).HasFollowed);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// Trap five: Finish works and the front page is read-only, so its message
    /// comes next, before anything is deployed; refused once more it is asked
    /// again, and once it can be written the deploy goes on. MUST FAIL with the
    /// front page not looked at after Finish.
    /// </summary>
    [Fact]
    public async Task AFinishThatWorkedMayMeetTheReadOnlyFrontPageNext()
    {
        TheFrontPageShows(day: 3, isReadOnly: true);
        string[] lastTwo = ["section1/All Classes/Unit 1, Day 2", "section1/All Classes/Unit 1, Day 3"];
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        await using SectionVerbs verbs = Verbs(TheWorkspace(door));
        ClassesDatedLater.HideAtDeploy hid = await ClassesDatedLater.HideUntilAnswered(
            tryingAgain => HideAtDeploy(verbs, lastTwo, tryingAgain), _ => Task.FromResult(false),
            askAboutTheRest: async left =>
            {
                door.LetGo();
                Assert.Null(await new ChangesLeftPartWay().Finish(left, previewFollows: false));
                return new TheRestAtDeploy(IsFinished: true);
            });
        Assert.Equal([1], PublishedDays());
        Assert.True(hid.WasDone);
        Assert.Equal(hid.Finished!.Left.Seq, hid.Step);

        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>((await SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, hid.PagesHidden, before: null)).Behind);
        Assert.Equal(("Unit 1, Day 3", true), (behind.StillShows, behind.IsReadOnly));
        int asked = 0;
        Assert.True(await ClassesDatedLater.TheFrontPageFollows(new FrontPageAtDeploy(behind),
            still =>
            {
                _asked.Add(still.AsQuestionAtDeploy);
                if (++asked == 2) File.SetAttributes(FrontPage, FileAttributes.Normal);
                return Task.FromResult(true);
            },
            async still => (await verbs.TryTheFrontPageAgain(still, "Section ▸ Hide Pages…", previewFollows: false)).StillBehind));
        Assert.Equal(2, asked);
        Assert.Equal(_asked[0].Message, _asked[1].Message);
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// One class unticked, and the page only it links to hidden with it: the
    /// front page's message counts both (<c>whenItCannotFollow.sentencesFill</c>),
    /// as the hide's own does. One page alone is "The page". MUST FAIL with the
    /// linked page not counted.
    /// </summary>
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task APageHiddenWithItsClassIsCounted(bool isLinked, int pages)
    {
        if (isLinked)
        {
            File.AppendAllText(PageOf(3), "See [[Loops]].\n");
            string loops = Path.Combine(CourseFolder, "Concepts", "Loops.md");
            Directory.CreateDirectory(Path.GetDirectoryName(loops)!);
            File.WriteAllText(loops, "---\npublishForSection1: true\n---\nLoops.\n");
        }
        TheFrontPageShows(day: 3, isReadOnly: false);
        string? before = await SectionVerbs.TheFrontPageBeforeTheHide(Folder, Code, 1);
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        var hid = new ClassesDatedLater.HideAtDeploy(await HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain: null), false);
        Assert.Equal(pages, hid.PagesHidden);

        File.WriteAllText(FrontPage, before);
        using IDisposable noPause = HeldFiles.PausingWith(_ => { });
        using var held = new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.None);
        FrontPageAtDeploy atDeploy = await ClassesDatedLater.TheFrontPageAfterTheHide(hid,
            count => SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, count, before), () => throw new Xunit.Sdk.XunitException("the folder is there"));
        Assert.StartsWith(isLinked ? FrontPageStillShows.SeveralHiddenAnyOther : FrontPageStillShows.OneHiddenAnyOther, atDeploy.Behind!.AsQuestionAtDeploy.Message);
    }

    /// <summary>
    /// Another window had hidden the class already, so the hide moved nothing:
    /// the front page is left as the teacher has it, and the deploy goes on.
    /// MUST FAIL with it looked at, and written, all the same.
    /// </summary>
    [Fact]
    public async Task AHideThatMovedNothingLeavesTheFrontPageAlone()
    {
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        await Hide(verbs, [TwoOfThree[1]]);
        TheFrontPageShows(day: 1, isReadOnly: false);   // an older class, chosen by hand
        string chosen = File.ReadAllText(FrontPage);
        var hid = new ClassesDatedLater.HideAtDeploy(await HideAtDeploy(verbs, [TwoOfThree[1]], tryingAgain: null), false);
        Assert.Null(hid.Step);

        FrontPageAtDeploy atDeploy = await ClassesDatedLater.TheFrontPageAfterTheHide(hid,
            count => SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, count, chosen), () => Task.FromResult(WhereTheFolderIs.Here));

        Assert.True(atDeploy.HasFollowed);
        Assert.Equal(chosen, File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// The drive goes just after the hide: the working folder's own message is
    /// asked for (ruling 225.5). Back again, the front page is looked at once
    /// more and the deploy may go on; still away, nothing is deployed. MUST FAIL
    /// with the deploy ended and nothing said.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFolderThatGoesAfterTheHideIsSaid(bool comesBack)
    {
        TheFrontPageShows(day: 3, isReadOnly: false);
        string? before = await SectionVerbs.TheFrontPageBeforeTheHide(Folder, Code, 1);
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        var hid = new ClassesDatedLater.HideAtDeploy(await HideAtDeploy(verbs, ["section1/All Classes/Unit 1, Day 3"], tryingAgain: null), false);
        int looked = 0, asked = 0;
        FrontPageAtDeploy atDeploy = await ClassesDatedLater.TheFrontPageAfterTheHide(hid,
            count => SectionVerbs.TheFrontPageAfterTheHide(++looked == 1 ? Path.Combine(_root, "gone") : Folder, Code, 1, count, before),
            () =>
            {
                asked++;
                return Task.FromResult(comesBack ? WhereTheFolderIs.BackAgain : WhereTheFolderIs.Away);
            });
        Assert.Equal(1, asked);
        Assert.Equal(comesBack ? 2 : 1, looked);
        Assert.Equal(comesBack, atDeploy.HasFollowed);
    }

    /// <summary>
    /// The class is published again by hand while the front page's message is
    /// up. The front page showing it is then right, so Try Again has nothing to
    /// change, and the class is found when it is looked for again, which
    /// <see cref="AClassSeenAgainIsSaidAndTryAgainHidesIt"/> asks about. Its
    /// Cancel leaves the pages as they are. MUST FAIL
    /// with the hide taken back over what was done since.
    /// </summary>
    [Fact]
    public async Task AClassPublishedAgainUnderTheMessageIsNotDeployed()
    {
        TheFrontPageShows(day: 3, isReadOnly: true);
        ClassesDatedLater.Page dayThree = new("section1/All Classes/Unit 1, Day 3", "Unit 1, Day 3", new DateOnly(2026, 9, 12), true);
        string published = File.ReadAllText(PageOf(3));
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        var hid = new ClassesDatedLater.HideAtDeploy(await HideAtDeploy(verbs, [dayThree.Place], tryingAgain: null), false);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(hid.Answer!.FrontPageStillShows);
        Course course = Assert.Single(Workspace.DiscoverCourses(Folder));
        int Seen() => ClassesDatedLater.StillSeen([dayThree], ClassesDatedLater.ClassPages(course, 1));
        Assert.Equal(0, Seen());

        Assert.True(await ClassesDatedLater.TheFrontPageFollows(new FrontPageAtDeploy(behind),
            _ =>
            {
                File.WriteAllText(PageOf(3), published);
                return Task.FromResult(true);
            },
            async still => (await verbs.TryTheFrontPageAgain(still, "Section ▸ Hide Pages…", previewFollows: false)).StillBehind));
        Assert.Equal(1, Seen());

        int takenBack = 0;
        var waits = new DeployThatWaits(() => { });
        waits.TakesBackTheHide(() => takenBack++);
        waits.LeavesTheHide();
        waits.Cancel();
        Assert.Equal(0, takenBack);
        Assert.False(waits.GoesOn());
    }

    // ---- Functions: a class seen again, and which message comes first ------------------------

    /// <summary>Every case of <c>seenAgain</c>, with Try Again first. MUST FAIL with the title of all of them for only some.</summary>
    [Fact]
    public void EveryCaseOfSeenAgainHasItsTitle()
    {
        JsonNode rule = ContractLoader.LoadJson("shared-rules.json")["classesDatedLater"]!["seenAgain"]!;
        Assert.Equal(["tryAgainButton", "cancelButton"], rule["buttonOrder"]!["windows"]!.AsArray().Select(name => name!.ToString()));
        var section = new List<ClassesDatedLater.Page>();
        foreach (string title in new[] { "Unit 3, Day 1", "Unit 3, Day 2", "Unit 3, Day 3", "Unit 4, Day 1" }) section.Add(APage(title));
        JsonArray cases = rule["cases"]!.AsArray();
        Assert.Equal(7, cases.Count);
        foreach (JsonNode? each in cases)
        {
            var unticked = new List<ClassesDatedLater.Page>();
            foreach (JsonNode? title in each!["unticked"]!.AsArray()) unticked.Add(APage(title!.ToString()));
            FactsQuestion asked = ClassesDatedLater.AskWhenSeenAgain(unticked, each["seen"]!.AsArray().Count, section,
                new ClassPageNaming("Unit", ClassPageScheme.UnitDay), "Unit", ClassPageSchemes.NounReading(each["noun"]?.ToString()));
            Assert.Equal((each["expect"]!.ToString(), "", "Try Again", "Cancel"), (asked.Title, asked.Message, asked.Action, asked.Cancel));
            Assert.Empty(asked.Rows);
        }

        static ClassesDatedLater.Page APage(string title) => new("section1/All Classes/" + title, title, new DateOnly(2026, 9, 14), true);
    }

    /// <summary>
    /// A class published again while the front page's message is up: asked
    /// about, and Try Again hides it once more and goes on; Cancel deploys
    /// nothing and leaves the page as it is. MUST FAIL with the hide's own
    /// words shown and no Try Again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClassSeenAgainIsSaidAndTryAgainHidesIt(bool triesAgain)
    {
        TheFrontPageShows(day: 3, isReadOnly: true);
        string published = File.ReadAllText(PageOf(3));
        await using SectionVerbs verbs = Verbs(TheWorkspace());
        var said = new List<string>();
        AfterTheHide next = await HideAndSay(verbs, said, asTheFrontPageIsAsked: () => File.WriteAllText(PageOf(3), published), triesAgain);
        Assert.Equal(["frontPage", "Unit 1, Day 3 was not hidden."], said);
        Assert.Equal(triesAgain ? AfterTheHide.HidesAgain : AfterTheHide.IsCancelled, next);
        Assert.Equal([1, 2, 3], PublishedDays());
        if (!triesAgain) return;

        said.Clear();
        Assert.Equal(AfterTheHide.GoesOn, await HideAndSay(verbs, said, asTheFrontPageIsAsked: () => { }, triesAgain));
        Assert.Empty(said);
        Assert.Equal([1, 2], PublishedDays());
    }

    /// <summary>Every case of <c>messagesInOrder</c>, on real pages, each said once. MUST FAIL with the front page first.</summary>
    [Fact]
    public async Task EveryCaseOfMessagesInOrder()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["classesDatedLater"]!["messagesInOrder"]!["cases"]!.AsArray();
        Assert.Equal(3, cases.Count);
        string published = File.ReadAllText(PageOf(3));
        foreach (JsonNode? each in cases)
        {
            if (File.Exists(FrontPage)) File.SetAttributes(FrontPage, FileAttributes.Normal);
            File.WriteAllText(PageOf(3), published);
            TheFrontPageShows(day: 3, isReadOnly: each!["frontPageIsLocked"]!.GetValue<bool>());
            bool isRaced = each["anotherProgramSavedThePage"]!.GetValue<bool>();
            // The other program's version is hidden too, so nothing is seen again.
            using EverythingStaysInUse? door = !isRaced ? null : new(fileInUseAtSwap: null, putBackFailsAt: 0, everythingStaysInUse: false,
                anotherProgramSaves: (index, page) =>
                {
                    if (index != 0) return;
                    using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    inPlace.Seek(0, SeekOrigin.End);
                    inPlace.Write("\nSaved in Obsidian.\n"u8);
                });
            await using SectionVerbs verbs = Verbs(TheWorkspace(door));
            var said = new List<string>();
            Assert.Equal(AfterTheHide.GoesOn, await HideAndSay(verbs, said, asTheFrontPageIsAsked: () => { }, triesAgain: false));
            Assert.Equal(each["says"]!.AsArray().Select(message => message!.ToString()), said);
            Assert.Equal([1, 2], PublishedDays());
        }
    }

    /// <summary>Unit 1, Day 3 hidden, and everything said after it, in turn; the front page can be written once it has been asked about.</summary>
    private async Task<AfterTheHide> HideAndSay(SectionVerbs verbs, List<string> said, Action asTheFrontPageIsAsked, bool triesAgain)
    {
        ClassesDatedLater.Page dayThree = new("section1/All Classes/Unit 1, Day 3", "Unit 1, Day 3", new DateOnly(2026, 9, 12), true);
        Course course = Assert.Single(Workspace.DiscoverCourses(Folder));
        string? before = await SectionVerbs.TheFrontPageBeforeTheHide(Folder, Code, 1);
        var hid = new ClassesDatedLater.HideAtDeploy(await HideAtDeploy(verbs, [dayThree.Place], tryingAgain: null), false);
        return await ClassesDatedLater.WhatComesAfterTheHide(hid, new MessagesAtDeploy(
            _ => { said.Add("anotherProgram"); return Task.CompletedTask; },
            () => ClassesDatedLater.StillSeen([dayThree], ClassesDatedLater.ClassPages(course, 1)),
            seen =>
            {
                said.Add(ClassesDatedLater.AskWhenSeenAgain([dayThree], seen, ClassesDatedLater.ClassPages(course, 1),
                                                            course.Configuration.Naming, course.Configuration.UnitWord, course.Configuration.ClassNoun).Title);
                return Task.FromResult(triesAgain);
            },
            () => { said.Add("the hide's own words"); return Task.CompletedTask; },
            async () => await ClassesDatedLater.TheFrontPageFollows(
                await ClassesDatedLater.TheFrontPageAfterTheHide(hid, count => SectionVerbs.TheFrontPageAfterTheHide(Folder, Code, 1, count, before),
                                                                 () => Task.FromResult(WhereTheFolderIs.Here)),
                _ =>
                {
                    said.Add("frontPage");
                    File.SetAttributes(FrontPage, FileAttributes.Normal);
                    asTheFrontPageIsAsked();
                    return Task.FromResult(true);
                },
                async still => (await verbs.TryTheFrontPageAgain(still, "Section ▸ Hide Pages…", previewFollows: false)).StillBehind)));
    }

    // ---- Functions: answered once ------------------------------------------------------------

    /// <summary>
    /// Trap three: the teacher's Cancel and the window closing come together, on
    /// two threads: one line, one taking back, and whoever comes second waits
    /// until the pages are as they were. MUST FAIL with either done twice.
    /// </summary>
    [Fact]
    public async Task CancelAndTheWindowClosingTogetherAreOneAnswer()
    {
        int lines = 0, takenBack = 0;
        using var isAtWork = new ManualResetEventSlim();
        using var mayEnd = new ManualResetEventSlim();
        var waits = new DeployThatWaits(() => Interlocked.Increment(ref lines));
        waits.TakesBackTheHide(() =>
        {
            isAtWork.Set();
            mayEnd.Wait(TimeSpan.FromSeconds(30));
            Interlocked.Increment(ref takenBack);
        });
        Task first = Task.Run(waits.Cancel);
        Assert.True(isAtWork.Wait(TimeSpan.FromSeconds(30)));
        Task<int> second = Task.Run(() => { waits.Cancel(); return Volatile.Read(ref takenBack); });
        mayEnd.Set();
        Assert.Equal(1, await second);
        await first;
        Assert.Equal((1, 1), (lines, takenBack));
        Assert.False(waits.GoesOn());
    }

    /// <summary>Once the deploy goes on, the end of the question cancels nothing and takes nothing back.</summary>
    [Fact]
    public void ADeployThatGoesOnIsNotCancelledAfterwards()
    {
        int changed = 0;
        var waits = new DeployThatWaits(() => changed++);
        waits.TakesBackTheHide(() => changed++);
        Assert.True(waits.GoesOn());
        waits.Cancel();
        Assert.Equal(0, changed);
        Assert.False(waits.GoesOn());
    }

    /// <summary>
    /// Two sections of one window wait at once: the first one's answer leaves
    /// the other waiting, and the window closing cancels every one that is
    /// left, after one that failed too. MUST FAIL with one place for both.
    /// </summary>
    [Fact]
    public void EachDeployThatWaitsInAWindowIsCancelledAsItCloses()
    {
        var cancelled = new List<int>();
        var waiting = new DeploysThatWait();
        var first = new DeployThatWaits(() => cancelled.Add(1));
        var second = new DeployThatWaits(() => throw new InvalidOperationException("could not"));
        var third = new DeployThatWaits(() => cancelled.Add(3));
        waiting.Add(first);
        waiting.Add(second);
        waiting.Add(third);
        waiting.Remove(first);
        var failures = new List<Exception>();
        waiting.CancelAll(failures.Add);
        Assert.Equal([3], cancelled);
        Assert.Equal("could not", Assert.Single(failures).Message);
        Assert.False(third.GoesOn());
        Assert.True(first.GoesOn());
    }

    // ---- Functions: the Undo list ---------------------------------------------------------

    /// <summary>
    /// Undo takes back the keeping first, and then the hide: Help says so
    /// (<c>help/pages/later-classes.md</c>). In the window's order, which
    /// <see cref="TheWindowKeepsNothingUntilTheDeployGoesOn"/> reads.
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
    /// The window hides the same places at each try, and every way out before
    /// the deploy goes on is a cancel; the ticked are kept only once it goes on.
    /// MUST FAIL with the kept record written before that, or with a front page
    /// left behind not asked about.
    /// </summary>
    [Fact]
    public void TheWindowKeepsNothingUntilTheDeployGoesOn()
    {
        string question = TheQuestion();
        int hide = question.IndexOf("await ClassesDatedLater.HideUntilAnswered(", StringComparison.Ordinal);
        int cancelled = question.IndexOf("if (hid.Cancelled) return LaterClassesAnswer.Cancelled;", StringComparison.Ordinal);
        int after = question.IndexOf("next = await ClassesDatedLater.WhatComesAfterTheHide(hid, new MessagesAtDeploy(", StringComparison.Ordinal);
        int stops = question.IndexOf("if (next == AfterTheHide.IsCancelled) return LaterClassesAnswer.Cancelled;", StringComparison.Ordinal);
        int goesOn = question.IndexOf("if (!waits.GoesOn()) return LaterClassesAnswer.Cancelled;", StringComparison.Ordinal);
        int keep = question.IndexOf("LaterClassesKept.KeepAtDeploy(", StringComparison.Ordinal);
        Assert.True(hide > 0 && cancelled > hide && after > cancelled && stops > after && goesOn > stops && keep > goesOn,
                    $"hide {hide}, cancelled {cancelled}, after {after}, stops {stops}, goes on {goesOn}, keep {keep}");
        // Try Again on a class seen again hides them all once more.
        Assert.Contains("while (next == AfterTheHide.HidesAgain);", question[after..stops]);
        string seenAgain = question[question.IndexOf("Task<bool> AsksAboutThoseSeenAgainAsync(int seen)", StringComparison.Ordinal)..goesOn];
        Assert.InRange(seenAgain.IndexOf("waits.LeavesTheHide();", StringComparison.Ordinal), 1,
                       seenAgain.IndexOf("return HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, ClassesDatedLater.AskWhenSeenAgain(", StringComparison.Ordinal));
        string frontPage = question[question.IndexOf("async Task<bool> TheFrontPageFollowsAsync(", StringComparison.Ordinal)..];
        Assert.Contains("tryingAgain => _window.HideClassesForTheDeploy(_course.Code, _sectionNumber, places, tryingAgain),", question[hide..cancelled]);
        Assert.Contains("stopped => HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, stopped), AsksForTheFolderAsync,", question[hide..cancelled]);
        Assert.Contains("left => _window.ShowTheHideLeftPartWay(_course, _sectionNumber, title, places, left));", question[hide..cancelled]);
        // Read before the hide; and looked at now unless the hide itself said something of it, after a Finish too.
        int before = question.IndexOf("await SectionVerbs.TheFrontPageBeforeTheHide(folder, _course.Code, _sectionNumber);", StringComparison.Ordinal);
        Assert.True(before > 0 && before < hide, $"before {before}, hide {hide}");
        Assert.Contains("() => TheFrontPageFollowsAsync(hid, frontPageBefore, hiding)", question[after..stops]);
        Assert.Contains("await ClassesDatedLater.TheFrontPageAfterTheHide(hid,", frontPage);
        Assert.Contains("count => SectionVerbs.TheFrontPageAfterTheHide(folder, _course.Code, _sectionNumber, count, before), AsksForTheFolderAsync);", frontPage);
        Assert.Contains("if (frontPage.HasFollowed) return true;", frontPage);
        Assert.Contains("waits.LeavesTheHide();\n                    waits.Cancel();", question[stops..goesOn]);
        int takesBack = frontPage.IndexOf("waits.TakesBackTheHide(() =>", StringComparison.Ordinal);
        // The hide first, and then its line on the trail (ruling 240.3).
        Assert.Contains("isTakenBack = MainWindow.TakeBackTheHide(folder, course.Code, section, step);\n"
            + "                    ClassesDatedLater.NoteAfterCancel(isTakenBack, unticked, course, section);", frontPage);
        Assert.InRange(takesBack, 1, frontPage.IndexOf("await ClassesDatedLater.TheFrontPageFollows(frontPage,", StringComparison.Ordinal));
        Assert.DoesNotContain("LaterClassesAnswer.GoAhead", question[..keep]);
    }

    /// <summary>
    /// One line and one answer on every way out: whatever leaves the question
    /// without going on is cancelled at its end, and so it is by the window
    /// closing, before Plantoir can quit with it. MUST FAIL with the window's
    /// close not told, or the question waiting on a dialog alone.
    /// </summary>
    [Fact]
    public void EveryWayOutAnswersTheDeployOnce()
    {
        string question = TheQuestion();
        Assert.Contains("_window.DeploysThatWait.Add(waits);", question);
        string atItsEnd = question[question.IndexOf("\n        finally\n", StringComparison.Ordinal)..];
        Assert.Contains("await Task.Run(waits.Cancel);", atItsEnd);
        // The menu's server forgets the front page only once the hide is really taken back.
        Assert.Contains("if (isTakenBack) await _window.TheHideWasTakenBack(_course.Code, _sectionNumber);", atItsEnd);
        // Whatever went wrong there, Deploy can be pressed again.
        string whatever = atItsEnd[atItsEnd.IndexOf("\n            finally\n", StringComparison.Ordinal)..];
        Assert.Contains("_window.DeploysThatWait.Remove(waits);", whatever);
        Assert.Contains("_deployRun.IsAsking = false;", whatever);
        Assert.Contains("await _window.UnlessItCloses(ShowDialogSafelyAsync(dialog), ContentDialogResult.None);", question);
        Assert.Contains("_window.UnlessItCloses(_window.AskForTheFolderAsync(), WhereTheFolderIs.Away);", question);
        Assert.Equal(1, question.Split("ClassesDatedLater.CancelledLine(").Length - 1);

        string window = AppSource("MainWindow.xaml.cs").Replace("\r\n", "\n");
        int closed = window.IndexOf("            IsClosed = true;", StringComparison.Ordinal);
        int told = window.IndexOf("            AnswerTheDeployThatWaitsAsTheWindowCloses();", StringComparison.Ordinal);
        Assert.True(closed > 0 && told > closed, $"closed {closed}, told {told}");
        string verbs = AppSource("MainWindow.Verbs.cs");
        Assert.Contains("DeploysThatWait.CancelAll(", verbs);
        Assert.Contains("await Task.WhenAny(answer, UntilItCloses);", verbs);
        Assert.Contains("return IsClosed ? otherwise : await answer;", verbs);
        Assert.DoesNotContain("Task.Delay", question);

        // The in-app assistant's deploy waits for this answer and no other. Cancel, or no way to ask, drops the
        // website's address given just before it (#1019), and the answer is handed on as it came.
        Assert.Contains("        LaterClassesAnswer answer = await AskAboutClassesDatedLaterAsync(TheInAppAssistantsDeploy);\n"
            + "        if (answer is LaterClassesAnswer.Cancelled or LaterClassesAnswer.CannotAsk) _deployRun.GivenAtDeploy = null;\n"
            + "        return answer;\n", AppSource("Views", "SectionDetailView.xaml.cs").Replace("\r\n", "\n"));
        // Nothing is said of the front page after the deploy: this page keeps nothing of it to say. One left
        // refused earlier is changed before the build (#1175, piece F), and that says nothing either.
        string page = AppSource("Views", "SectionDetailView.xaml.cs").Replace("\r\n", "\n");
        int changesIt = page.IndexOf("private async Task<bool> AFrontPageLeftBehindIsChangedAsync(", StringComparison.Ordinal);
        Assert.True(changesIt > 0);
        string change = page[changesIt..page.IndexOf("\n    }\n", changesIt, StringComparison.Ordinal)];
        Assert.DoesNotContain("Dialog", change);
        Assert.DoesNotContain("_deployRun", change);
        foreach (string itsOwn in new[] { "AFrontPageLeftBehindIsChangedAsync", "FrontPageLeftBehind.IsRemembered(", "SectionVerbs.ChangeTheFrontPageLeftBehind(" })
            page = page.Replace(itsOwn, "", StringComparison.Ordinal);
        Assert.DoesNotContain("FrontPageLeftBehind", page);
    }

    /// <summary>
    /// The table at Deploy: a Finish that worked, a version another program had
    /// kept among it, goes on; pages another window put back are said by the
    /// deploy's own message, never by a second question of this dialog; and no
    /// preview is built beside the deploy. MUST FAIL with Finish closing the
    /// dialog as Not Now does.
    /// </summary>
    [Fact]
    public void TheTableTellsTheDeployHowItWasLeft()
    {
        string dialog = AppSource("Views", "SectionVerbDialog.cs");
        Assert.Contains("internal static async Task<TheRestAtDeploy> ShowTheHideLeftPartWay(", dialog);
        Assert.Contains("{ _isAtDeploy = true };", dialog);
        Assert.Contains("return window.IsClosed ? default : view._restAtDeploy;", dialog);
        Assert.Contains("Finish(left, previewFollows: !_isAtDeploy)", dialog);
        int gone = dialog.IndexOf("if (_windowHasGone)", dialog.IndexOf("private async Task SettleWhatIsLeft(", StringComparison.Ordinal), StringComparison.Ordinal);
        int finished = dialog.IndexOf("if (_isAtDeploy && finishing && now is null or { AnotherProgramsVersion: not null }) _restAtDeploy = new(IsFinished: true);", StringComparison.Ordinal);
        int elsewhere = dialog.IndexOf("_restAtDeploy = new(IsFinished: false, PutBackElsewhere: now.NotMade);", StringComparison.Ordinal);
        Assert.True(gone > 0 && finished > gone && elsewhere > finished, $"gone {gone}, finished {finished}, elsewhere {elsewhere}");
        Assert.Contains("TryTheFrontPageAgain(folder, behind, Item.HidePages, previewFollows: false);", AppSource("MainWindow.Verbs.cs"));
    }

    /// <summary>
    /// The dialog waits its turn, Try Again first and Return's, Cancel
    /// Escape's; anything but Try Again is Cancel, a closed window among them.
    /// </summary>
    [Fact]
    public void TheDialogWaitsItsTurnAndOnlyTryAgainGoesOn()
    {
        string dialog = AppSource("Views", "HideStoppedAtDeployDialog.cs");
        Assert.Contains("window.AsksToTryAgain(showsTheSection, () => Make(stopped));", dialog);
        // The front page's message goes the same way; its line on the trail is written at its turn, just before it is made.
        string frontPage = AppSource("Views", "FrontPageStillShowsDialog.cs").Replace("\r\n", "\n");
        string asksInTurn = frontPage[frontPage.IndexOf("    internal static Task<bool> AskInTurn(", StringComparison.Ordinal)..];
        Assert.Contains("FrontPageStillShows behind) =>\n        window.AsksToTryAgain(showsTheSection, () =>\n        {\n", asksInTurn);
        Assert.Contains("            return Make(behind);\n        });\n", asksInTurn);
        string window = AppSource("MainWindow.Verbs.cs");
        Assert.Contains("await UnlessItCloses(DialogGate.ShowInTurnAsync(() =>", window);
        Assert.Contains("}, Root, () => !IsClosed), null);", window);
        Assert.Contains("if (pressed != ContentDialogResult.Primary) return false;", window);
        Assert.Contains("PrimaryButtonText = stopped.Action,", dialog);
        Assert.Contains("CloseButtonText = stopped.Cancel,", dialog);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", dialog);
    }

    /// <summary>
    /// Whatever the deploy says while it waits comes up over its own section,
    /// shown at the message's turn (the review's M1; #1175's W1): over another,
    /// "the section" and "index" are the wrong ones. One method for all of
    /// them, and for the in-app assistant's question. MUST FAIL with a message
    /// over whatever section shows.
    /// </summary>
    [Fact]
    public void TheSectionsOwnPageSaysIt()
    {
        string question = TheQuestion();
        Assert.Contains("void ShowsThisSection() => _window.ShowTheSection(folder, _course.Code, _sectionNumber);", question);
        Assert.Contains("HideStoppedAtDeployDialog.AskInTurn(_window, ShowsThisSection, stopped)", question);
        Assert.Contains("FrontPageStillShowsDialog.AskInTurn(_window, ShowsThisSection, still)", question);
        int shown = question.IndexOf("                    ShowsThisSection();\n", StringComparison.Ordinal);
        Assert.True(shown > 0 && shown < question.IndexOf("Text = hid.Said,", StringComparison.Ordinal), $"shown {shown}");

        string verbs = AppSource("MainWindow.Verbs.cs").Replace("\r\n", "\n");
        Assert.Contains("            showsTheSection();\n            return make();\n", verbs);
        string dialog = AppSource("Views", "SectionVerbDialog.cs").Replace("\r\n", "\n");
        Assert.Contains("            window.ShowTheSection(left.Folder, left.CourseCode, left.Section);\n            return view._dialog;\n", dialog);

        string window = AppSource("MainWindow.xaml.cs");
        Assert.Contains("if (ShowTheSection(folder, courseCode, section) is not { } detail)", window);
        string shows = window[window.IndexOf("internal SectionDetailView? ShowTheSection(", StringComparison.Ordinal)..];
        Assert.InRange(shows.IndexOf("Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);", StringComparison.Ordinal), 1, 700);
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

    /// <summary>The window's question about classes dated later, from its first line to its last.</summary>
    private static string TheQuestion()
    {
        string view = AppSource("Views", "SectionDetailView.xaml.cs").Replace("\r\n", "\n");
        int start = view.IndexOf("    internal async Task<LaterClassesAnswer> AskAboutClassesDatedLaterAsync(string route)", StringComparison.Ordinal);
        Assert.True(start > 0, "no question");
        return view[start..view.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    private UndoForThisProcess TheList => UndoLists.Current.ForWorkingFolder(Folder);

    private UndoOffered Offered()
    {
        UndoJournal journal = TheList.Journal;
        return journal.WithLock(writer => journal.Offer(writer.Folded));
    }

    private void TheFrontPageShows(int day, bool isReadOnly)
    {
        File.WriteAllText(FrontPage, $"---\ntitle: Section 1\npublish: true\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\n# Most Recent Class\n![[Unit 1, Day {day}]]\n");
        if (isReadOnly) File.SetAttributes(FrontPage, FileAttributes.ReadOnly);
    }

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
        public void TheFrontPageWasRefused(string courseCode, int section, string stillShows, bool isWrittenDown) =>
            workspace.HearOfFrontPagesPutRight(new JsonArray(AssistWorkspace.FrontPageRefused(courseCode, section, stillShows, isWrittenDown)));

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
