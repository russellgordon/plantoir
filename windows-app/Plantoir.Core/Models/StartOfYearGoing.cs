namespace Plantoir.Core.Models;

/// <summary>
/// The start of the year's Go under way from the Get Ready sheet (#912 C,
/// Russell's ruling of 2026-12-12: "Wait for Go to finish, then close, as
/// Rename Folder does."). The sheet marks Go with <see cref="Begin"/> for
/// exactly the time it runs; the last window's close, once the quit goes
/// ahead, awaits <see cref="WhenEveryGoEnds"/> and then closes, as it awaits
/// <c>CourseActivity.WhenEveryFolderRenameSwapEnds</c> for a rename's swap.
/// Kept out of <c>CourseActivity</c> so #1067's edits there do not collide.
/// An event, never a poll or a timed wait.
/// </summary>
public static class StartOfYearGoing
{
    // MARK: - Stored properties

    private static readonly object _gate = new();

    /// <summary>How many Gos are running now, under <c>_gate</c>.</summary>
    private static int _running;

    /// <summary>Waiters for the end of the last Go, completed outside <c>_gate</c>.</summary>
    private static readonly List<TaskCompletionSource> _goEndWaiters = new();

#if DEBUG
    /// <summary>
    /// A UI test's (#912 C): when set, every Go holds after its mark has begun
    /// and before it changes anything, until this release file exists. Set
    /// only by the app's <c>--start-of-year-go-holds-for-tests</c>, in
    /// <c>App.xaml.cs</c>'s Debug block; a Debug build only.
    /// </summary>
    public static string? HoldsForTestsUntil { get; set; }
#endif

    // MARK: - Computed properties

    /// <summary>Whether any Go is running now.</summary>
    public static bool AnyIsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running > 0;
            }
        }
    }

    // MARK: - Functions

    /// <summary>Marks a Go as running until the returned mark is disposed; disposing it twice is harmless.</summary>
    public static IDisposable Begin()
    {
        lock (_gate)
        {
            _running++;
        }
        return new Mark();
    }

    /// <summary>
    /// The tool the built-in assistant gets a section ready with (#912 n9w,
    /// round 7 Q8: "Quit waits for the whole of Go, the copy included, asking
    /// nothing. (The "still saving a copy" question on Quit goes for Go and
    /// for the assistant's run.)"). Its call is marked like the sheet's Go.
    /// </summary>
    public const string AssistantsRunTool = "prepare_for_start_of_year";

    /// <summary>
    /// The mark for one of the built-in assistant's tool calls: a run of
    /// <see cref="AssistantsRunTool"/> is marked as a Go for exactly the time
    /// of its call, from before it is sent (so before its copy) until its
    /// answer is back (its write and trail line done; the tool rebuilds no
    /// preview); any other tool, its plan included, is not marked (null).
    /// </summary>
    public static IDisposable? BeginForTool(string toolName)
    {
        if (toolName != AssistantsRunTool) return null;
        return Begin();
    }

    /// <summary>
    /// Completes once no Go runs: already complete when none runs, otherwise
    /// completed by the end of the last Go running (the copy of
    /// <c>CourseActivity.WhenEveryFolderRenameSwapEnds</c>).
    /// </summary>
    public static Task WhenEveryGoEnds()
    {
        lock (_gate)
        {
            if (_running == 0) return Task.CompletedTask;
            var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _goEndWaiters.Add(waiter);
            return waiter.Task;
        }
    }

    /// <summary>One Go has ended; once none runs, every waiter is completed outside the gate.</summary>
    private static void End()
    {
        var waiters = new List<TaskCompletionSource>();
        lock (_gate)
        {
            if (_running > 0) _running--;
            if (_running == 0)
            {
                waiters.AddRange(_goEndWaiters);
                _goEndWaiters.Clear();
            }
        }
        foreach (TaskCompletionSource waiter in waiters)
        {
            waiter.TrySetResult();
        }
    }

#if DEBUG
    /// <summary>The UI test's hold: waits on the release file's creation, never a sleep or a poll.</summary>
    public static void HoldForTests()
    {
        string? release = HoldsForTestsUntil;
        if (release is null) return;
        using var released = new ManualResetEventSlim(false);
        using var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(release))!, Path.GetFileName(release));
        watcher.Created += (_, _) => released.Set();
        watcher.Renamed += (_, _) => released.Set();
        // Watching first, then looking once: a file made in between is seen by one or the other.
        watcher.EnableRaisingEvents = true;
        if (!File.Exists(release)) released.Wait();
    }
#endif

    /// <summary>One Go's mark; its first <c>Dispose</c> ends that Go, any later one does nothing.</summary>
    private sealed class Mark : IDisposable
    {
        // MARK: - Stored properties

        private int _ended;

        // MARK: - Functions

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 1) return;
            End();
        }
    }
}
