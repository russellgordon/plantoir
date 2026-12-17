namespace Plantoir.Core.Models;

/// <summary>
/// One Rename folder started from a Rename folder sheet (#899 W8b-20a2; the
/// mac's <c>FolderRenameRun</c>): its claim, the token its plan walks with,
/// and THE rule for halting it. Until a rename's swap begins it has written
/// nothing, so nothing waits for it: the sheet's Cancel and the Course
/// Settings page going away each end a rename that is only planning at once,
/// through <see cref="HaltIfStillPlanning"/>, and the course is given back.
/// A rename whose swap has begun is never halted; the sheet stays up, its
/// Cancel disabled, until it ends, so a failure and the Put It Back offer are
/// seen (as on the mac). One run per press of Rename.
/// </summary>
public sealed class FolderRenameRun
{
    // MARK: - Stored properties

    private static readonly object _registryGate = new();

    /// <summary>Every run whose rename has not yet ended, in any window: what a close halts when they are only planning (20b1; the mac's <c>runsUnderWay</c>).</summary>
    private static readonly List<FolderRenameRun> _runsUnderWay = new();

    /// <summary>The claim while the rename holds the course; null before it starts and once it has ended.</summary>
    private volatile CourseActivity.FolderRenameClaim? _claim;

    /// <summary>The plan's token (20a1's): cancelled by the halt, inside the activity lock.</summary>
    private readonly CancellationTokenSource _halting = new();

    /// <summary>Completed by a halt that succeeded: the rename returns at once on it, without waiting for the walk.</summary>
    private readonly TaskCompletionSource _halted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // MARK: - Computed properties

    /// <summary>
    /// Whether the sheet's Cancel may be pressed: true before Rename is
    /// pressed, while the rename only plans, and once it has ended; false
    /// from the moment its swap begins until it ends (the mac's
    /// <c>canBeHalted</c>).
    /// </summary>
    public bool CancelIsEnabled => CourseActivity.FolderRenameCanBeHalted(_claim);

    /// <summary>True once this run was halted while it planned.</summary>
    public bool WasHalted => _halted.Task.IsCompleted;

    // MARK: - Functions

    /// <summary>
    /// Whether a Rename folder sheet's Rename may be pressed (#899 W8b-20b2;
    /// the mac's <c>canStart</c>): nothing is running from it, and no quit is
    /// going ahead (THE flag, <see cref="QuitGoingAhead.HasGoneAhead"/>). The
    /// sheet's Rename is disabled, in its standard disabled state, whenever
    /// this is false, and the press starts nothing then too.
    /// </summary>
    public static bool RenameCanStart(bool renaming, QuitGoingAhead quit) => !renaming && !quit.HasGoneAhead;

    /// <summary>Every run under way, in any window (a copy).</summary>
    public static IReadOnlyList<FolderRenameRun> RunsUnderWay()
    {
        lock (_registryGate) return _runsUnderWay.ToList();
    }

    /// <summary>
    /// The press of Rename: takes the course's ONE claim
    /// (<see cref="CourseActivity.BeginFolderRename"/>), refused with
    /// <c>renameFolderUnderWay</c> when another rename holds it, and runs
    /// <paramref name="rename"/> with the claim and the plan's token. Returns
    /// the rename's outcome, or null when it was halted while planning: then
    /// it returns at the halt, never waiting for the walk, and whatever the
    /// walk delivers later is dropped (its exception observed, nothing
    /// written, since the swap is refused to an ended claim).
    /// </summary>
    public async Task<RenameOutcome?> Start(
        string workingFolder, string courseCode,
        Func<CourseActivity.FolderRenameClaim, CancellationToken, Task<RenameOutcome>> rename)
    {
        // Refused in the words of the change that holds the course: a Rename Course's own (#899 Win-37).
        using var claim = CourseActivity.BeginFolderRename(workingFolder, courseCode)
            ?? throw new SpecialFolderRenamer.RenameException(CourseActivity.FolderRenameRefusal(workingFolder, courseCode)
                                                              ?? CourseActivity.FolderRenameIsUnderWay(courseCode));
        _claim = claim;
        lock (_registryGate) _runsUnderWay.Add(this);
        try
        {
            Task<RenameOutcome> work = rename(claim, _halting.Token);
            await Task.WhenAny(work, _halted.Task);
            if (_halted.Task.IsCompleted)
            {
                DropTheLateResult(work);
                return null;
            }
            return await work;
        }
        finally
        {
            _claim = null;
            lock (_registryGate) _runsUnderWay.Remove(this);
        }
    }

    /// <summary>
    /// THE halt (the mac's <c>haltIfStillPlanning</c>): Cancel and the Course
    /// Settings page going away both come here, and so do a window's close and
    /// the last window's close that goes ahead (20b1).
    /// In one entry of the activity lock with the swap's one moment
    /// (<see cref="CourseActivity.RenameSwapBegins"/>), it refuses once the
    /// swap has begun, and otherwise ends the claim and cancels the plan's
    /// token; the rename then returns at once. Returns whether it could be
    /// halted (true when nothing is running), so the sheet knows whether it
    /// may close.
    /// </summary>
    public bool HaltIfStillPlanning()
    {
        CourseActivity.FolderRenameClaim? claim = _claim;
        if (claim is null) return true;
        if (!CourseActivity.EndFolderRenameIfStillPlanning(claim, _halting)) return false;
        _halted.TrySetResult();
        return true;
    }

    /// <summary>
    /// THE close's decision (#899 W8b-20b1; the mac's
    /// <c>AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans</c>), called by the
    /// last window's close in the same step as <c>pass.GoAhead()</c>. Only
    /// when the quit has gone ahead (THE flag,
    /// <see cref="QuitGoingAhead.HasGoneAhead"/>; a close called off never
    /// sets it): every Rename folder still planning is halted through the
    /// one halt, <see cref="HaltIfStillPlanning"/>, so the course is given
    /// back and nothing waits for it; then answers whether the close must
    /// wait, asking nothing, for a rename whose swap has begun
    /// (<see cref="CourseActivity.WhenEveryFolderRenameSwapEnds"/>). Not
    /// while Windows ends the session, the tools copy's rule
    /// (<c>ToolchainReadiness.ClosingWaitsForTheCopy</c>): Windows ends the
    /// process at sign-out whatever the window does.
    /// </summary>
    public static bool CloseWaitsAfterHaltingWhatOnlyPlans(QuitGoingAhead quit, bool sessionIsEnding)
    {
        if (!quit.HasGoneAhead) return false;
        foreach (FolderRenameRun run in RunsUnderWay())
        {
            run.HaltIfStillPlanning();
        }
        return CourseActivity.AnyFolderRenameSwapIsUnderWay() && !sessionIsEnding;
    }

    /// <summary>Forgets every run (tests only, beside <see cref="CourseActivity.Reset"/>).</summary>
    internal static void ForgetEveryRunForTests()
    {
        lock (_registryGate) _runsUnderWay.Clear();
    }

    /// <summary>The walk's late answer after a halt: its exception observed, its result unread.</summary>
    private static void DropTheLateResult(Task<RenameOutcome> work) =>
        work.ContinueWith(static ended => _ = ended.Exception, CancellationToken.None,
                          TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}
