namespace Plantoir.Core.SharedMedia;

/// <summary>
/// Starts the shared Media store's sweep after every door that removes a backup's zip
/// (#912 W14, the mac's <c>SharedMediaSweeping</c>, 785b-8), so a picture leaves the disk
/// only by <see cref="SharedMediaStore.Sweep"/>, which decides everything by the contract's
/// rule (<c>backups.sharedMedia.sweepRule</c>; when it runs is
/// <c>backups.sharedMedia.sweepRunsWhen</c>).
///
/// <para>Four doors, each starting exactly ONE sweep: <c>BackupDeleter.Delete</c> after
/// its removals (one backup or several: Delete Backup and the delete-several share it),
/// <c>CourseArchiver.PruneBackups</c> after both groups are pruned (every saved copy, in
/// the app, the assistant and the MCP server), <c>BackupSpaceKeeper</c> when a pass, or the
/// pruning at a folder's opening, removed something (#1063, #1145), and <c>WorkspaceViewModel.PointAtFolder</c>
/// when a window opens a working folder (which catches a backup removed in File Explorer,
/// and gives the later sweeps that the rule's day of waiting needs). Nothing else on
/// Windows deletes anything under <c>_backups\.shared-media\</c>
/// (<c>SharedMediaSweepDoorTests.NothingElseDeletesInTheStore</c>).</para>
///
/// <para>Nothing in the product awaits the task: a delete or a saved copy never waits for
/// a sweep, and the sweep never waits for the store's lock (a busy store deletes nothing).
/// The sweep is never a step on the Undo list: Plantoir's tidying is not something a
/// teacher undoes, and it never removes a picture an Undo step's list still names.</para>
/// </summary>
public static class SharedMediaSweeping
{
    // ---- Types ---------------------------------------------------------------------

#if DEBUG
    /// <summary>
    /// The test seams, the mac's four (<c>startCount</c>, <c>lastStarted</c>,
    /// <c>whenStarting</c>, and the store a test gives the sweep in place of the mac's
    /// main-thread flag), held for one test's own flow through <see cref="Watching"/> so
    /// a door in another test class, run at the same time, is never counted. Only in a
    /// Debug build (785b-8 review 1, L3). Nothing in the product sets them.
    /// </summary>
    internal sealed class Watch
    {
        /// <summary>How many sweeps were started in the watching flow.</summary>
        public int StartCount;

        /// <summary>The sweep started last, so a test can await it.</summary>
        public Task<SharedMediaStore.SweepResult>? LastStarted;

        /// <summary>Called at the moment a sweep is started, before it runs, with the courses folder.</summary>
        public Action<string>? WhenStarting;

        /// <summary>The store the sweep runs on, so a test gives it its clock and computer.</summary>
        public Func<string, SharedMediaStore>? MakeStore;
    }
#endif

    // ---- Stored properties ---------------------------------------------------------

#if DEBUG
    /// <summary>The watch of the test that set it, flowing with its calls; null in the product.</summary>
    internal static readonly AsyncLocal<Watch?> Watching = new();

    /// <summary>
    /// Set by the test assembly's module initializer, never by the product: a door run by a
    /// test that is not watching starts no sweep, so no sweep outlives a test that never
    /// awaits it (one did, holding a scratch folder's files while the next test removed it).
    /// </summary>
    internal static bool OnlyWhenWatched;
#endif

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// Starts one sweep of the store in <paramref name="coursesDirectory"/> on a thread-pool
    /// thread and returns its task at once.
    /// </summary>
    public static Task<SharedMediaStore.SweepResult> Start(string coursesDirectory)
    {
#if DEBUG
        Watch? watch = Watching.Value;
        if (OnlyWhenWatched && watch is null)
        {
            return Task.FromResult(new SharedMediaStore.SweepResult(null, 0, 0, 0, 0));
        }
        watch?.WhenStarting?.Invoke(coursesDirectory);
#endif
        Task<SharedMediaStore.SweepResult> sweep = Task.Run(() => MakeStore(coursesDirectory).Sweep());
#if DEBUG
        if (watch is not null)
        {
            Interlocked.Increment(ref watch.StartCount);
            watch.LastStarted = sweep;
        }
#endif
        return sweep;
    }

    /// <summary>The store the sweep runs on: the real one, or in a Debug build the watching test's.</summary>
    private static SharedMediaStore MakeStore(string coursesDirectory)
    {
#if DEBUG
        if (Watching.Value?.MakeStore is { } make)
        {
            return make(coursesDirectory);
        }
#endif
        return new SharedMediaStore(coursesDirectory);
    }
}
