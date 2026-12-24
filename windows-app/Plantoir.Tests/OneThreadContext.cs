namespace Plantoir.Tests;

/// <summary>One thread that runs everything posted to it, in order, as the window's interface thread does.</summary>
internal sealed class OneThreadContext : SynchronizationContext, IDisposable
{
    private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _work = new();
    private readonly Thread _thread;

    public OneThreadContext()
    {
        _thread = new Thread(Pump) { IsBackground = true, Name = "the test's window thread" };
        _thread.Start();
    }

    public int ThreadId => _thread.ManagedThreadId;

    /// <summary>
    /// Once the test is over nothing more is run, as a closed window's queue
    /// takes nothing: a program still ending posts from a thread of its own,
    /// where an exception would end the whole test run.
    /// </summary>
    public override void Post(SendOrPostCallback d, object? state)
    {
        try { _work.Add((d, state)); }
        catch (InvalidOperationException) when (_work.IsAddingCompleted) { }
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException("the window's thread is never waited on");

    public Task<T> Start<T>(Func<Task<T>> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Run()
        {
            try { done.SetResult(await work()); }
            catch (Exception error) { done.SetException(error); }
        }
        Post(_ => _ = Run(), null);
        return done.Task;
    }

    public void Dispose() => _work.CompleteAdding();

    private void Pump()
    {
        SetSynchronizationContext(this);
        foreach (var (callback, state) in _work.GetConsumingEnumerable())
            callback(state);
    }
}
