using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-20b1 (documentation 12, "What W8 owes from U4b2-7" and "-8"; the
/// mac's <c>AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans</c>): when the
/// last window's close goes ahead (<c>pass.GoAhead()</c>, THE flag
/// <see cref="QuitGoingAhead.HasGoneAhead"/>), every Rename folder still
/// planning is halted through 20a2's one halt, and the close waits, asking
/// nothing, only for renames whose swap has begun, on an event raised as the
/// last such swap ends. A close called off halts nothing; a second close
/// while waiting asks nothing and refuses nothing; a rename never joins the
/// quit question's counts.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameCloseTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-rename-close-");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Lets a held plan or swap go; set in Dispose too, so a failed test leaves no thread waiting.</summary>
    private readonly ManualResetEventSlim _letGo = new(false);

    /// <summary>A pass of the app's own record that set THE flag (20b2's tests); taken back in Dispose however the test ends.</summary>
    private QuitGoingAhead.Pass? _sharedPass;

    private const string Settings =
        "{\"course_code\":\"ICS3U\",\"num_sections\":2,\"section_numbers\":[1,2],\"per_section_folders\":[\"All Classes\",\"Tasks\"],"
        + "\"shared_folders\":[\"Concepts\"],\"hidden\":[],\"expandable\":[\"Concepts\",\"Tasks\"]}";

    // MARK: - Computed properties

    private string Folder => Path.Combine(_root, "wf");
    private string CourseFolder => Path.Combine(Folder, "courses", "ICS3U");

    // MARK: - Initializer

    public FolderRenameCloseTests()
    {
        CourseActivity.Reset();
        FolderRenameRun.ForgetEveryRunForTests();
        Directory.CreateDirectory(CourseFolder);
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), Settings);
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section1", "Tasks"));
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "Tasks", "Quiz 1.md"), "Quiz one.\n");
        Directory.CreateDirectory(Path.Combine(CourseFolder, "section2", "Tasks"));
        File.WriteAllText(Path.Combine(CourseFolder, "section2", "Tasks", "Quiz 2.md"), "Quiz two, see [[Tasks/Quiz 1]].\n");
    }

    // MARK: - Functions

    public void Dispose()
    {
        SpecialFolderRenamer.PlanReadAPage = null;
        _letGo.Set();
        TakeTheSharedQuitBack();
        CourseActivity.Reset();
        FolderRenameRun.ForgetEveryRunForTests();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>The rename as the sheet runs it: on its own thread, through its own list and door.</summary>
    private Task<RenameOutcome> RenameOnItsOwnThread(CourseActivity.FolderRenameClaim claim, CancellationToken cancellation, Func<bool>? swapBegins = null)
    {
        string listFolder = Path.Combine(_root, "list");
        return SpecialFolderRenamer.OnItsOwnThread(() =>
        {
            var list = new UndoForThisProcess(listFolder, UndoMode.Shadow, null);
            var door = new UndoDoor(list.Journal, list.Mode, list.Maintainers, null, trail: list.Trail);
            return SpecialFolderRenamer.Rename("Tasks", "Assessments", FolderScope.PerSection, CourseFolder, new[] { 1, 2 },
                                               null, false, list, door, swapBegins ?? (() => CourseActivity.RenameSwapBegins(claim)), cancellation);
        });
    }

    /// <summary>A rename held while it plans (19a4a's hook): returns once the plan has read a page.</summary>
    private (FolderRenameRun run, Task<RenameOutcome?> rename) StartAPlanHeld()
    {
        var reached = new ManualResetEventSlim(false);
        var letGo = _letGo;
        SpecialFolderRenamer.PlanReadAPage = page =>
        {
            reached.Set();
            letGo.Wait();
        };
        var run = new FolderRenameRun();
        Task<RenameOutcome?> rename = run.Start(Folder, "ICS3U", (claim, cancellation) => RenameOnItsOwnThread(claim, cancellation));
        Assert.True(reached.Wait(Patience), "the plan never read a page");
        return (run, rename);
    }

    /// <summary>A rename held once its swap has begun (the swap question's hook): returns once the swap is marked.</summary>
    private (FolderRenameRun run, Task<RenameOutcome?> rename) StartASwapHeld()
    {
        var swapping = new ManualResetEventSlim(false);
        var letGo = _letGo;
        var run = new FolderRenameRun();
        Task<RenameOutcome?> rename = run.Start(Folder, "ICS3U", (claim, cancellation) =>
            RenameOnItsOwnThread(claim, cancellation, () =>
            {
                bool began = CourseActivity.RenameSwapBegins(claim);
                swapping.Set();
                letGo.Wait();
                return began;
            }));
        Assert.True(swapping.Wait(Patience), "the swap never began");
        return (run, rename);
    }

    private static QuitGoingAhead AQuitGoneAhead()
    {
        var quit = new QuitGoingAhead(new PreviewAgainPresses());
        var pass = quit.BeginPass(whenTakenBack: () => { });
        pass.GoAhead();
        pass.TheCloseGoesThrough();
        pass.Dispose();
        Assert.True(quit.HasGoneAhead);
        return quit;
    }

    /// <summary>The app's own record (what <c>RenameSwapBegins</c> reads): the quit goes ahead, the pass still open.</summary>
    private void LetTheSharedQuitGoAhead()
    {
        _sharedPass = QuitGoingAhead.Shared.BeginPass(whenTakenBack: () => { });
        _sharedPass.GoAhead();
        Assert.True(QuitGoingAhead.Shared.HasGoneAhead);
    }

    /// <summary>The pass ends taken back (a window opened while the close waited, #928): the flag clears.</summary>
    private void TakeTheSharedQuitBack()
    {
        _sharedPass?.TakeBack();
        _sharedPass?.Dispose();
        _sharedPass = null;
    }

    private static List<string> TreeOf(string folder)
    {
        var tree = new List<string>();
        foreach (string directory in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories))
            tree.Add("folder " + Path.GetRelativePath(folder, directory));
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            tree.Add("file " + Path.GetRelativePath(folder, file) + " " + Convert.ToBase64String(File.ReadAllBytes(file)));
        tree.Sort(StringComparer.Ordinal);
        return tree;
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));

    /// <summary>The text of the member that starts with <paramref name="signature"/>, up to its closing brace at four spaces.</summary>
    private static string MemberBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} is not in the source");
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        Assert.True(end > start, $"{signature} has no end");
        return source.Substring(start, end - start);
    }

    // (a) A rename only planning: halted, and the close does not wait.

    [Fact]
    public async Task AClosethatGoesAheadHaltsARenameStillPlanningAndDoesNotWaitForIt()
    {
        var before = TreeOf(Folder);
        var (run, rename) = StartAPlanHeld();

        bool waits = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(AQuitGoneAhead(), sessionIsEnding: false);

        Assert.False(waits, "the close waits for a rename that only plans");
        Assert.True(run.WasHalted, "the close did not halt the rename still planning");
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"), "the halted rename still holds the course");
        Assert.Null(await rename.WaitAsync(Patience));
        Assert.True(CourseActivity.WhenEveryFolderRenameSwapEnds().IsCompleted, "a wait for swaps with none begun did not complete at once");

        SpecialFolderRenamer.PlanReadAPage = null;
        _letGo.Set();
        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a halted rename left a rename record");
    }

    // (b) A swap begun: the close waits, on an event raised as the swap ends.

    [Fact]
    public async Task AClosethatGoesAheadWaitsForASwapBegunAndTheWaitEndsWhenAndOnlyWhenTheSwapEnds()
    {
        var (run, rename) = StartASwapHeld();

        bool waits = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(AQuitGoneAhead(), sessionIsEnding: false);
        Task swapsEnd = CourseActivity.WhenEveryFolderRenameSwapEnds();

        Assert.True(waits, "the close does not wait for a rename whose swap has begun");
        Assert.True(CourseActivity.AnyFolderRenameSwapIsUnderWay());
        Assert.False(run.WasHalted, "the close halted a rename whose swap had begun");
        Assert.False(swapsEnd.IsCompleted, "the wait ended before the swap ended");
        Assert.False(rename.IsCompleted);

        _letGo.Set();
        RenameOutcome? outcome = await rename.WaitAsync(Patience);
        await swapsEnd.WaitAsync(Patience);
        Assert.NotNull(outcome);
        Assert.Equal(2, outcome!.FoldersMoved);
        Assert.False(CourseActivity.AnyFolderRenameSwapIsUnderWay());
        Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")), "the rename waited for did not finish whole");
    }

    // (c) A close called off halts nothing.

    [Fact]
    public async Task AClosethatIsCalledOffHaltsNothingAndThePlanningRenameFinishesWhole()
    {
        var (run, rename) = StartAPlanHeld();

        // Keep Working: the pass ends taken back, the flag never set.
        var quit = new QuitGoingAhead(new PreviewAgainPresses());
        using (quit.BeginPass(whenTakenBack: () => { })) { }
        bool waits = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(quit, sessionIsEnding: false);

        // A window opened while the close waited (#928): gone ahead, then taken back.
        var takenBack = new QuitGoingAhead(new PreviewAgainPresses());
        using (var pass = takenBack.BeginPass(whenTakenBack: () => { })) { pass.GoAhead(); pass.TakeBack(); }
        Assert.False(takenBack.HasGoneAhead);
        bool waitsAfterTakingBack = FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(takenBack, sessionIsEnding: false);

        Assert.False(waits);
        Assert.False(waitsAfterTakingBack);
        Assert.False(run.WasHalted, "a close called off halted the rename still planning");
        Assert.True(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"));

        SpecialFolderRenamer.PlanReadAPage = null;
        _letGo.Set();
        RenameOutcome? outcome = await rename.WaitAsync(Patience);
        Assert.NotNull(outcome);
        Assert.Equal(2, outcome!.FoldersMoved);
    }

    // (d) A second close request while the first waits.

    [Fact]
    public async Task ASecondCloseWhileTheFirstWaitsAsksNothingAndHaltsNothing()
    {
        var (run, rename) = StartASwapHeld();
        QuitGoingAhead quit = AQuitGoneAhead();
        Assert.True(FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(quit, sessionIsEnding: false));
        Task firstWait = CourseActivity.WhenEveryFolderRenameSwapEnds();

        // The second request: the quit question would not be asked, the swap is not halted.
        Assert.False(QuitConfirmation.ShouldAsk(CourseActivity.UnderWay(), QuitConfirmation.Reason.TheTeacherAskedToQuit),
                     "a second close during the swap's wait would ask the quit question");
        Assert.True(FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(quit, sessionIsEnding: false));
        Assert.False(run.WasHalted);

        _letGo.Set();
        Assert.NotNull(await rename.WaitAsync(Patience));
        await firstWait.WaitAsync(Patience);
    }

    [Fact]
    public void TheHandlersSecondCloseBranchAsksNothingAndRefusesNothingWhileEitherWaitIsUnderWay()
    {
        string handler = MemberBody(Source("Plantoir", "MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        int branch = handler.IndexOf("if (_waitingForCopies || _waitingForSwaps) { args.Cancel = true; pass.NotAQuit(); return; }", StringComparison.Ordinal);
        Assert.True(branch >= 0, "the second close's branch does not cover the wait for a swap");
        int question = handler.IndexOf("QuitConfirmation.ShouldAsk(", StringComparison.Ordinal);
        Assert.True(branch < question, "the second close's branch comes after the question");
    }

    // (e) A rename never joins the quit question's counts.

    [Fact]
    public async Task ARenamePlanningOrSwappingLeavesTheQuitQuestionsCountsAlone()
    {
        QuitConfirmation.UnderWay before = CourseActivity.UnderWay();
        var (planning, planned) = StartAPlanHeld();
        Assert.Equal(before, CourseActivity.UnderWay());
        Assert.True(planning.HaltIfStillPlanning());
        await planned.WaitAsync(Patience);
        SpecialFolderRenamer.PlanReadAPage = null;
        _letGo.Set();
        _letGo.Reset();

        var (swapping, swapped) = StartASwapHeld();
        Assert.Equal(before, CourseActivity.UnderWay());
        _letGo.Set();
        Assert.NotNull(await swapped.WaitAsync(Patience));
        Assert.False(swapping.WasHalted);
    }

    // (f) The handler: the decision right after GoAhead, the wait on the event.

    [Fact]
    public void TheCloseHandlerDecidesRightAfterGoAheadAndWaitsOnTheSwapsEvent()
    {
        string handler = MemberBody(Source("Plantoir", "MainWindow.xaml.cs"), "private async void AskBeforeQuittingThroughWork(");
        int goAhead = handler.IndexOf("pass.GoAhead();", StringComparison.Ordinal);
        Assert.True(goAhead >= 0, "the handler has no pass.GoAhead()");
        int decide = handler.IndexOf("FolderRenameRun.CloseWaitsAfterHaltingWhatOnlyPlans(Plantoir.Core.Models.QuitGoingAhead.Shared, Services.SessionEnding.IsEnding)", StringComparison.Ordinal);
        Assert.True(decide > goAhead, "the close does not decide through the one Core function after pass.GoAhead()");
        string between = handler.Substring(goAhead + "pass.GoAhead();".Length, decide - goAhead - "pass.GoAhead();".Length);
        Assert.DoesNotContain(";", between.Replace("bool waitsForSwaps = ", ""));
        Assert.DoesNotContain("await", between);

        int waitStart = handler.IndexOf("_waitingForSwaps = true;", StringComparison.Ordinal);
        int waitEnd = handler.IndexOf("_waitingForSwaps = false;", waitStart + 1, StringComparison.Ordinal);
        Assert.True(waitStart > decide && waitEnd > waitStart, "the handler has no wait for swaps after the decision");
        string wait = handler.Substring(waitStart, waitEnd - waitStart);
        Assert.Contains("await CourseActivity.WhenEveryFolderRenameSwapEnds()", wait);
        Assert.DoesNotContain("Task.Delay", wait);
        Assert.DoesNotContain("Thread.Sleep", wait);

        string whenEnds = MemberBody(Source("Plantoir.Core", "Models", "CourseActivity.cs"), "public static Task WhenEveryFolderRenameSwapEnds(");
        Assert.Contains("TaskCompletionSource", whenEnds);
        Assert.DoesNotContain("Task.Delay", whenEnds);
        Assert.DoesNotContain("Timer", whenEnds);
    }

    // (g) A window that closes, last or not, halts its own page's rename still planning.

    [Fact]
    public void AWindowThatClosesHaltsItsCourseSettingsRenameStillPlanningThroughTheOneHalt()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        int closed = window.IndexOf("Closed += (_, _) =>", StringComparison.Ordinal);
        Assert.True(closed >= 0);
        int end = window.IndexOf("\n        };", closed, StringComparison.Ordinal);
        string closedBody = window.Substring(closed, end - closed);
        Assert.Contains("(DetailHost.Content as CourseSettingsView)?.HaltTheRenameStillPlanningAsTheWindowCloses()", closedBody);

        string view = Source("Plantoir", "Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("_renameRun?.HaltIfStillPlanning()", MemberBody(view, "internal void HaltTheRenameStillPlanningAsTheWindowCloses()"));
    }

    // 20b2: once the close goes ahead, no Rename folder starts and none begins its swap.

    [Fact]
    public async Task WithTheQuitGoneAheadASwapIsRefusedMarksNothingAndTheRenameWritesNothing()
    {
        var before = TreeOf(Folder);
        LetTheSharedQuitGoAhead();

        // The swap's one moment, asked directly: refused, nothing marked.
        var claim = CourseActivity.BeginFolderRename(Folder, "ICS3U");
        Assert.NotNull(claim);
        Assert.False(CourseActivity.RenameSwapBegins(claim!), "a swap began after the close went ahead");
        Assert.False(CourseActivity.AnyFolderRenameSwapIsUnderWay(), "the refused swap was marked");
        Assert.True(CourseActivity.FolderRenameCanBeHalted(claim), "the refused swap was marked");
        claim!.Dispose();

        // A whole rename that reaches its swap: refused there, nothing written.
        var run = new FolderRenameRun();
        await Assert.ThrowsAsync<SpecialFolderRenamer.RenameException>(() =>
            run.Start(Folder, "ICS3U", (held, cancellation) => RenameOnItsOwnThread(held, cancellation)).WaitAsync(Patience));
        Assert.Equal(before, TreeOf(Folder));
        Assert.False(File.Exists(SpecialFolderRenamer.RenameRecordPath(CourseFolder)), "a refused rename left a rename record");
        Assert.False(CourseActivity.CourseIsRenamingAFolder(Folder, "ICS3U"), "the refused rename kept the course");
    }

    [Fact]
    public async Task WithTheQuitTakenBackANewRenamesSwapBeginsAndFinishes()
    {
        LetTheSharedQuitGoAhead();
        TakeTheSharedQuitBack();
        Assert.False(QuitGoingAhead.Shared.HasGoneAhead);

        var run = new FolderRenameRun();
        RenameOutcome? outcome = await run.Start(Folder, "ICS3U", (claim, cancellation) => RenameOnItsOwnThread(claim, cancellation)).WaitAsync(Patience);

        Assert.NotNull(outcome);
        Assert.True(Directory.Exists(Path.Combine(CourseFolder, "section1", "Assessments")), "the rename after the quit was taken back did not swap");
        Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section1", "Tasks")));
    }

    [Fact]
    public void TheSheetsRenameMayBePressedOnlyWhileNothingRunsAndNoQuitIsGoingAhead()
    {
        var quit = new QuitGoingAhead(new PreviewAgainPresses());
        Assert.True(FolderRenameRun.RenameCanStart(renaming: false, quit));
        Assert.False(FolderRenameRun.RenameCanStart(renaming: true, quit));

        var pass = quit.BeginPass(whenTakenBack: () => { });
        pass.GoAhead();
        Assert.False(FolderRenameRun.RenameCanStart(renaming: false, quit), "Rename may be pressed while the quit goes ahead");

        pass.Dispose();   // taken back
        Assert.True(FolderRenameRun.RenameCanStart(renaming: false, quit), "Rename stayed disabled after the quit was taken back");
    }

    [Fact]
    public void TheQuitRaisesItsNoticeWhenTheFlagChangesAndOnlyThen()
    {
        var quit = new QuitGoingAhead(new PreviewAgainPresses());
        var seen = new List<bool>();
        quit.HasGoneAheadChanged += () => seen.Add(quit.HasGoneAhead);

        var pass = quit.BeginPass(whenTakenBack: () => { });
        pass.GoAhead();
        pass.GoAhead();   // already set: no change, no notice
        pass.Dispose();   // taken back

        using (var through = quit.BeginPass(whenTakenBack: () => { })) { through.GoAhead(); through.TheCloseGoesThrough(); }

        Assert.Equal(new List<bool> { true, false, true }, seen);
    }

    [Fact]
    public void RenameSwapBeginsReadsTheFlagInsideItsOneLockEntry()
    {
        string body = MemberBody(Source("Plantoir.Core", "Models", "CourseActivity.cs"), "public static bool RenameSwapBegins(");
        int lockAt = body.IndexOf("lock (_gate)", StringComparison.Ordinal);
        Assert.True(lockAt >= 0, "RenameSwapBegins takes no lock");
        Assert.Equal(lockAt, body.LastIndexOf("lock (_gate)", StringComparison.Ordinal));
        int flagAt = body.IndexOf("QuitGoingAhead.Shared.HasGoneAhead", StringComparison.Ordinal);
        int markAt = body.IndexOf("MarkSwappingLocked(", StringComparison.Ordinal);
        Assert.True(flagAt > lockAt, "RenameSwapBegins does not read THE flag inside its lock entry");
        Assert.True(markAt > flagAt, "the swap is marked before THE flag is read");
        int closesAt = body.IndexOf("\n        }", lockAt, StringComparison.Ordinal);
        Assert.True(closesAt > markAt, "THE flag and the mark are not in the same lock entry");
    }

    [Fact]
    public void TheSheetsRenameFollowsTheQuitsNoticeAndThePressStartsNothingWhileItGoesAhead()
    {
        string sheet = MemberBody(Source("Plantoir", "Views", "CourseSettingsView.xaml.cs"), "private async Task OpenRenameFolderDialog(");
        Assert.Contains("QuitGoingAhead.Shared.HasGoneAheadChanged += ", sheet);
        Assert.Contains("QuitGoingAhead.Shared.HasGoneAheadChanged -= ", sheet);
        Assert.Contains("FolderRenameRun.RenameCanStart(renaming, QuitGoingAhead.Shared)", sheet);

        int press = sheet.IndexOf("dialog.PrimaryButtonClick += ", StringComparison.Ordinal);
        Assert.True(press >= 0);
        int refused = sheet.IndexOf("FolderRenameRun.RenameCanStart(", press, StringComparison.Ordinal);
        int starts = sheet.IndexOf("new FolderRenameRun()", press, StringComparison.Ordinal);
        Assert.True(refused > press && refused < starts, "the press starts a rename without asking whether Rename may be pressed");
    }
}
