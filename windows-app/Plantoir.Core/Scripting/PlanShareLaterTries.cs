using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The later tries at a stopped share of unit plans (#992, rulings 191 and
/// 197; <c>unitPlanning.share.stopPutsBack.laterTries</c>, the mac's
/// <c>PlanShareLaterTries</c>): as a working folder opens, and again three
/// minutes after each round ends, a share still to be put back is put back and
/// one past its point of no return is finished. Nobody asked for these, so
/// nothing opens and nothing is said, by a quit either, which leaves one to the
/// next opening (ruling 209.11). Used from the window's thread.
/// </summary>
public sealed class PlanShareLaterTries
{
    // MARK: - Stored properties

    public static PlanShareLaterTries Shared { get; } = new();

    /// <summary><c>laterTries.everyMinutes</c>.</summary>
    public const int EveryMinutes = 3;

    /// <summary>The folder of the course a try runs for now, whose share bar is grey meanwhile; null for none.</summary>
    public string? CourseFolder { get; private set; }

    /// <summary>Raised when <see cref="CourseFolder"/> changes: as a try begins and as it ends, when whatever shows the year reads its files again.</summary>
    public event Action? Changed;

    private readonly object _gate = new();

    /// <summary>The records whose last try failed: until one succeeds, the tries after it are not on the trail.</summary>
    private readonly HashSet<string> _failedLastTime = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The latest round, which the next one waits for: never two at once, whichever windows are open.</summary>
    private Task _latestRound = Task.CompletedTask;

    // MARK: - Functions

    /// <summary>
    /// A round now, and another after each <paramref name="rest"/>, until the
    /// window's folder closes. <paramref name="look"/>, #1087's look at
    /// addresses still open (<see cref="PlanShareWatcher"/>), goes after each round.
    /// Whatever goes wrong in one round is told to <paramref name="wentWrong"/>
    /// and ends that round alone: the bar goes on saying that Plantoir tries again.
    /// </summary>
    public async Task Watch(string workingFolder, Func<IReadOnlyList<Course>> courses, Func<string> cloudflareAccountID,
                            CancellationToken closed, Func<CancellationToken, Task>? rest = null,
                            Func<IReadOnlyList<Course>, Task>? look = null, Action<Exception>? wentWrong = null)
    {
        bool isTheOpening = true;
        while (!closed.IsCancellationRequested)
        {
            try
            {
                await Round(workingFolder, courses(), cloudflareAccountID(), isTheOpening, closed, wentWrong);
                if (look is not null) await look(courses());
            }
            catch (Exception problem) when (!closed.IsCancellationRequested)
            {
                wentWrong?.Invoke(problem);   // the next round still comes
            }
            isTheOpening = false;
            try
            {
                await (rest ?? RestBetweenRounds)(closed);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>The genuine interval between two rounds, which waits for nothing.</summary>
    private static Task RestBetweenRounds(CancellationToken closed) => Task.Delay(TimeSpan.FromMinutes(EveryMinutes), closed);   // timed: the ruled pace between rounds of tries

    /// <summary>
    /// One round over a folder's courses, after any other has ended. A try that
    /// has begun is let finish when the window closes: stopped part way it
    /// would only be due again. A course whose try goes wrong keeps none of the
    /// others from theirs.
    /// </summary>
    public async Task Round(string workingFolder, IReadOnlyList<Course> courses, string cloudflareAccountID, bool isTheOpening,
                            CancellationToken closed, Action<Exception>? wentWrong = null)
    {
        var thisRound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task before;
        lock (_gate)
        {
            before = _latestRound;
            _latestRound = thisRound.Task;
        }
        try
        {
            await before;
            foreach (Course course in courses)
            {
                try
                {
                    foreach (int year in YearsDue(course, isTheOpening))
                    {
                        if (closed.IsCancellationRequested || QuitGoingAhead.Shared.HasGoneAhead) return;
                        await TryOnce(new PlanShareWork(workingFolder, course, year, cloudflareAccountID));
                    }
                }
                catch (Exception problem)
                {
                    wentWrong?.Invoke(problem);   // the next course still has its try
                }
            }
        }
        finally
        {
            thisRound.SetResult();
        }
    }

    /// <summary>
    /// The school years of a course a try has something to do for, newest
    /// first. A reference course has none (<c>laterTries.referenceCourses</c>,
    /// #1181): the launcher refuses one, so a try could never succeed.
    /// </summary>
    public static IReadOnlyList<int> YearsDue(Course course, bool isTheOpening)
    {
        var due = new List<int>();
        if (course.Configuration.KeptForReference) return due;
        foreach (var (year, before) in PlanShareBefore.All(course.DirectoryPath))
        {
            if (before.IsDue(isTheOpening)) due.Add(year);
        }
        due.Sort((one, other) => other.CompareTo(one));
        return due;
    }

    /// <summary>
    /// One try. While a share or a deploy of the course runs anywhere, it waits
    /// for the next round: a share under way has the same file beside its marker.
    /// </summary>
    private async Task TryOnce(PlanShareWork work)
    {
        if (CourseActivity.IsBeingDeployed(work.WorkingFolder, work.CourseCode)) return;
        if (ToolchainReadiness.Refusal(work.WorkingFolder) is not null) return;
        string record = PlanShareBefore.PathFor(work.CourseFolder, work.Year);
        bool failedBefore;
        lock (_gate) failedBefore = _failedLastTime.Contains(record);
        var share = new PlanShareRunner(SynchronizationContext.Current);
        share.Runner.IsRecordedOnlyIfItSucceeds = failedBefore;
        try
        {
            CourseFolder = work.CourseFolder;
            Changed?.Invoke();
            share.PutBack(work, isALaterTry: true);
            await share.Settled;
            if (share.CourseWasBusy) return;
            lock (_gate)
            {
                if (share.Ending is PlanShareEnding.PutBack or PlanShareEnding.FinishedInstead) _failedLastTime.Remove(record);
                else _failedLastTime.Add(record);
            }
        }
        finally
        {
            CourseFolder = null;
            Changed?.Invoke();
        }
    }
}
