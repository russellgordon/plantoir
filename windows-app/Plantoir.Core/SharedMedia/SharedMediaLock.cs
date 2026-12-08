namespace Plantoir.Core.SharedMedia;

/// <summary>The store's lock (#912 W4, stub for the tests-first commit).</summary>
public sealed class SharedMediaLock : IDisposable
{
    public bool IsHeld => false;

    public static SharedMediaLock Shared(string lockPath, bool creatingFolder = true) => throw new NotImplementedException();

    internal static SharedMediaLock Shared(string lockPath, Action? whenQueued, bool creatingFolder = true) =>
        throw new NotImplementedException();

    public static SharedMediaLock? ExclusiveIfFree(string lockPath) => throw new NotImplementedException();

    public void Dispose() { }
}
