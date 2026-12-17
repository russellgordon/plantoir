namespace Plantoir.Core.Models;

/// <summary>
/// The listeners of one notice, each with the thread it listened from
/// (#949 E4, the review of Win-32, LOW): a notice given on another thread,
/// as an Undo of a Settings step gives it, reaches each listener on its own
/// interface thread; one given on the listener's own thread is heard at once,
/// as before.
/// </summary>
public sealed class ListenersOnTheirThreads<THandler> where THandler : Delegate
{
    private readonly object _gate = new();
    private readonly List<(THandler Handler, SynchronizationContext? Thread, int ThreadId)> _listeners = new();

    /// <summary>Adds a listener, with the thread it listens from.</summary>
    public void Add(THandler? handler)
    {
        if (handler is null) return;
        lock (_gate) _listeners.Add((handler, SynchronizationContext.Current, Environment.CurrentManagedThreadId));
    }

    /// <summary>Removes the last listener added with this handler.</summary>
    public void Remove(THandler? handler)
    {
        if (handler is null) return;
        lock (_gate)
        {
            for (int i = _listeners.Count - 1; i >= 0; i--)
            {
                if (!_listeners[i].Handler.Equals(handler)) continue;
                _listeners.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>Gives the notice to each listener: at once on its own thread, otherwise posted to its thread.</summary>
    public void Raise(Action<THandler> notice)
    {
        List<(THandler Handler, SynchronizationContext? Thread, int ThreadId)> now;
        lock (_gate) now = _listeners.ToList();
        int here = Environment.CurrentManagedThreadId;
        SynchronizationContext? hereContext = SynchronizationContext.Current;
        foreach ((THandler handler, SynchronizationContext? thread, int threadId) in now)
        {
            if (thread is null || threadId == here || ReferenceEquals(thread, hereContext)) notice(handler);
            else thread.Post(_ => notice(handler), null);
        }
    }
}
