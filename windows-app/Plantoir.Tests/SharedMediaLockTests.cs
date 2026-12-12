using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// The store's lock on Windows (#912 W4): <c>LockFileEx</c> on byte 0 of
/// <c>.shared-media\.lock</c>, SHARED and waiting for a backup or a restore,
/// EXCLUSIVE and without waiting for a sweep (<c>file-formats.json</c> →
/// <c>sharedMediaStore.layout[".lock"]</c>). The lock half of the mac's
/// <c>testTheSweepNeverRunsWhileARestoreOrABackupHoldsTheStore</c>. Every wait
/// is on an event the code under test sets; a bounded wait is only the test's
/// guard against hanging.
/// </summary>
public sealed class SharedMediaLockTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-912-lock-");

    // ---- Computed properties -------------------------------------------------------

    private string LockPath => Path.Combine(_folder, SharedMediaNames.StoreFolder, SharedMediaNames.Lock);

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void ASweepCannotHaveTheLockWhileABackupHoldsIt()
    {
        SharedMediaLock backup = SharedMediaLock.Shared(LockPath);

        Assert.Null(SharedMediaLock.ExclusiveIfFree(LockPath));

        backup.Dispose();
        using SharedMediaLock? sweep = SharedMediaLock.ExclusiveIfFree(LockPath);
        Assert.NotNull(sweep);
    }

    [Fact]
    public void TwoSharedHoldersShareIt()
    {
        using SharedMediaLock first = SharedMediaLock.Shared(LockPath);
        using var returned = new ManualResetEventSlim(false);
        SharedMediaLock? second = null;
        var thread = new Thread(() =>
        {
            second = SharedMediaLock.Shared(LockPath);
            returned.Set();
        });
        thread.Start();

        Assert.True(returned.Wait(Guard), "a second shared hold waited for the first");
        Assert.True(second!.IsHeld);
        Assert.True(first.IsHeld);
        second.Dispose();
        thread.Join();
    }

    [Fact]
    public void ASharedHolderWaitsForTheSweep()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LockPath)!);   // a sweep never makes the store's folder
        SharedMediaLock sweep = SharedMediaLock.ExclusiveIfFree(LockPath)!;
        Assert.NotNull(sweep);
        using var queued = new ManualResetEventSlim(false);
        using var returned = new ManualResetEventSlim(false);
        SharedMediaLock? backup = null;
        var thread = new Thread(() =>
        {
            backup = SharedMediaLock.Shared(LockPath, whenQueued: queued.Set);
            returned.Set();
        });
        thread.Start();

        Assert.True(queued.Wait(Guard), "the shared hold was never queued behind the sweep");
        Assert.False(returned.IsSet);

        sweep.Dispose();
        Assert.True(returned.Wait(Guard), "the shared hold was not granted after the sweep let go");
        Assert.True(backup!.IsHeld);
        backup.Dispose();
        thread.Join();
    }

    /// <summary>
    /// The record turn (#912 W7b) is byte 1 of the same file: a backup's shared hold and a
    /// sweep's exclusive one (byte 0) never keep it waiting, and two turns take turns.
    /// </summary>
    [Fact]
    public void TheRecordTurnNeverMeetsTheStoresLock()
    {
        using (SharedMediaLock backup = SharedMediaLock.Shared(LockPath))
        {
            Assert.True(backup.IsHeld);
            Assert.True(RecordTurnIsGrantedOnAnotherThread(), "a backup's shared hold kept the record turn waiting");
        }
        using (SharedMediaLock? sweep = SharedMediaLock.ExclusiveIfFree(LockPath))
        {
            Assert.NotNull(sweep);
            Assert.True(RecordTurnIsGrantedOnAnotherThread(), "a sweep's exclusive hold kept the record turn waiting");
        }

        SharedMediaLock first = SharedMediaLock.RecordTurn(LockPath);
        Assert.True(first.IsHeld);
        using var queued = new ManualResetEventSlim(false);
        using var granted = new ManualResetEventSlim(false);
        SharedMediaLock? second = null;
        var thread = new Thread(() =>
        {
            second = SharedMediaLock.RecordTurn(LockPath, whenQueued: queued.Set);
            granted.Set();
        }) { IsBackground = true };
        thread.Start();
        Assert.True(queued.Wait(Guard), "the second record turn was never queued behind the first");
        Assert.False(granted.IsSet, "a second record turn was granted while the first was held");

        first.Dispose();
        Assert.True(granted.Wait(Guard), "the second record turn was not granted after the first let go");
        Assert.True(second!.IsHeld);
        second.Dispose();
        thread.Join();
    }

    [Fact]
    public void ALockThatCannotBeOpenedLetsABackupGoAheadAndNeverASweep()
    {
        string notAFile = Path.Combine(_folder, "a folder");
        Directory.CreateDirectory(notAFile);

        using SharedMediaLock backup = SharedMediaLock.Shared(notAFile, creatingFolder: false);

        Assert.False(backup.IsHeld);
        Assert.Null(SharedMediaLock.ExclusiveIfFree(notAFile));
    }

    /// <summary>Takes a record turn on its own thread; true when it was granted within the guard, and lets it go.</summary>
    private bool RecordTurnIsGrantedOnAnotherThread()
    {
        using var granted = new ManualResetEventSlim(false);
        SharedMediaLock? turn = null;
        var thread = new Thread(() =>
        {
            turn = SharedMediaLock.RecordTurn(LockPath);
            granted.Set();
        }) { IsBackground = true };
        thread.Start();
        bool wasGranted = granted.Wait(Guard) && turn!.IsHeld;
        turn?.Dispose();
        return wasGranted;
    }
}
