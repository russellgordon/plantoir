namespace Plantoir.Core.Scripting;

/// <summary>
/// The stops of previews still going, and which section each belongs to, so
/// that a build of the section can wait for them (<c>PreviewStopper</c>). The
/// wait is on the stops themselves, never a look every so often (#1022).
/// </summary>
public sealed class StopSweeps
{
    // MARK: - Stored properties

    private sealed record Sweep(string CourseCode, int SectionNumber, Task Finished);

    private readonly object _gate = new();

    /// <summary>Read and written under <see cref="_gate"/>.</summary>
    private readonly List<Sweep> _underWay = [];

    // MARK: - Functions

    /// <summary>A stop has begun; <paramref name="finished"/> completes when it has ended.</summary>
    public void Add(string courseCode, int sectionNumber, Task finished)
    {
        lock (_gate)
        {
            _underWay.RemoveAll(sweep => sweep.Finished.IsCompleted);
            _underWay.Add(new Sweep(courseCode, sectionNumber, finished));
        }
    }

    /// <summary>
    /// Completes when the section has no stop still going, one begun during
    /// the wait included; false when <paramref name="longest"/> came first.
    /// </summary>
    public async Task<bool> UntilNoneIsLeftAsync(string courseCode, int sectionNumber, TimeSpan longest)
    {
        using var over = new CancellationTokenSource();
        Task tooLong = Task.Delay(longest, over.Token);   // timed: only the bound; the stops' own ends end the wait
        try
        {
            while (true)
            {
                Task[] stillGoing = StillGoing(courseCode, sectionNumber);
                if (stillGoing.Length == 0) return true;
                if (await Task.WhenAny(Task.WhenAll(stillGoing), tooLong) == tooLong) return false;
            }
        }
        finally { over.Cancel(); }
    }

    private Task[] StillGoing(string courseCode, int sectionNumber)
    {
        lock (_gate)
        {
            _underWay.RemoveAll(sweep => sweep.Finished.IsCompleted);
            return _underWay.Where(sweep => string.Equals(sweep.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase)
                                            && sweep.SectionNumber == sectionNumber)
                            .Select(sweep => sweep.Finished).ToArray();
        }
    }
}
