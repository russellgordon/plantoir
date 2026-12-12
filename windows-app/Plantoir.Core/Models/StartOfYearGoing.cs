namespace Plantoir.Core.Models;

/// <summary>
/// #912 C: a record of the start of the year's Go under way. A stub in the
/// tests-first commit (it marks nothing and its wait never ends), so the
/// tests compile and are red.
/// </summary>
public static class StartOfYearGoing
{
    // MARK: - Computed properties

    /// <summary>Whether any Go is running (the stub: never).</summary>
    public static bool AnyIsRunning => false;

    // MARK: - Functions

    /// <summary>Marks a Go as running until the mark is disposed (the stub: marks nothing).</summary>
    public static IDisposable Begin() => new NoMark();

    /// <summary>Completes once no Go runs (the stub: never completes).</summary>
    public static Task WhenEveryGoEnds() => new TaskCompletionSource().Task;

    private sealed class NoMark : IDisposable
    {
        // MARK: - Functions

        public void Dispose() { }
    }
}
