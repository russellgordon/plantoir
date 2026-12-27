using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// <c>undo.rule.oneLock</c> on Windows (#899 W2a): <c>LockFileEx</c> on
/// <c>undo\.lock</c>, queued by the system, bounded, never left held. The one
/// number the rule carries (2 seconds) is
/// read from the contract's sentence, never retyped. Timing is asserted only
/// from below (a refused wait lasted at least the wait), never with a tight
/// upper bound, so a busy PC cannot turn these red.
/// </summary>
public sealed class UndoLockTests : IDisposable
{
    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-undo-lock-");

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string LockPath => Path.Combine(_folder, ".lock");

    private static string OneLock => UndoContract.Undo.GetProperty("rule").GetProperty("oneLock").GetString()!;

    private UndoJournal Journal(UndoProcessMemory? memory = null) =>
        new(_folder, TimeProvider.System, _ => true, _ => true, readRetry: TimeSpan.Zero,
            memory: memory ?? new UndoProcessMemory());   // each journal a process of its own unless the test shares one

    private static UndoJournalFailure FailureOf(Action action) =>
        Assert.IsType<UndoJournalException>(Record.Exception(action)).Failure;

    [Fact]
    public void TheWaitsAreTheContractsNumbers()
    {
        Match live = Regex.Match(OneLock, @"waits a bounded time \((\d+) seconds\)");
        Assert.True(live.Success, "the rule no longer says its wait in the words this test reads");
        Assert.Equal(TimeSpan.FromSeconds(int.Parse(live.Groups[1].Value, CultureInfo.InvariantCulture)), UndoJournal.LiveWait);
        Assert.Contains("LockFileEx on undo\\.lock without LOCKFILE_FAIL_IMMEDIATELY", OneLock);
    }

    /// <summary>Two journals in ONE process exclude each other: the lock is the handle's, not the process's.</summary>
    [Fact]
    public void TwoJournalsInOneProcessExcludeEachOther()
    {
        UndoJournal first = Journal();
        UndoJournal second = Journal();
        first.WithLock(_ =>
        {
            Assert.Equal(UndoJournalFailure.LockBusy,
                FailureOf(() => second.WithLock(_ => { }, wait: TimeSpan.FromMilliseconds(100))));
        });
        second.WithLock(_ => { });   // free again once the first lets go
    }

    [Fact]
    public void AWaitThatRunsOutRefusesAfterTheWaitAndLeavesNothingHeld()
    {
        var memory = new UndoProcessMemory();
        using (UndoLock.Take(LockPath, UndoJournal.LiveWait, memory))
        {
            TimeSpan wait = TimeSpan.FromMilliseconds(300);
            var clock = Stopwatch.StartNew();
            Assert.Equal(UndoJournalFailure.LockBusy, FailureOf(() => UndoLock.Take(LockPath, wait, memory)));
            Assert.True(clock.Elapsed >= wait - TimeSpan.FromMilliseconds(20), $"refused after {clock.ElapsedMilliseconds} ms");
            Assert.True(clock.Elapsed < wait * 10 + TimeSpan.FromSeconds(5), $"refused after {clock.ElapsedMilliseconds} ms");
        }
        // The refused take holds nothing: a third take is granted at once.
        var third = Stopwatch.StartNew();
        using (UndoLock.Take(LockPath, UndoJournal.LiveWait, memory))
            Assert.True(third.Elapsed < UndoJournal.LiveWait, "the refused take left the lock held");
    }

    /// <summary>
    /// A waiter is QUEUED and woken by the release, not refused at once
    /// (<c>LOCKFILE_FAIL_IMMEDIATELY</c> would refuse it: the must-fail proof).
    /// </summary>
    [Fact]
    public void AWaiterIsWokenByTheRelease() => TheWaiterIsQueuedThenWokenByTheRelease(refuseAtOnce: null);

    /// <summary>
    /// #1077: a take that may wait, whose request the system refuses at once
    /// (<c>ERROR_LOCK_VIOLATION</c> on a request without
    /// <c>LOCKFILE_FAIL_IMMEDIATELY</c>), asks again and is queued and woken by
    /// the release, never answered "busy" while its wait runs.
    /// </summary>
    [Fact]
    public void AWaitingTakeRefusedAtOnceAsksAgainAndIsWokenByTheRelease() =>
        TheWaiterIsQueuedThenWokenByTheRelease(refuseAtOnce: request => request == 1);

    /// <summary>
    /// A second take while the lock is held, and what became of it. It runs on
    /// a thread of its own and says it is queued through an event of the
    /// system's, and this thread waits on that event itself (#1210). A task's
    /// completion source would not do: what follows it is run by the thread
    /// pool, and under the whole suite the pool can be so far behind that the
    /// waiter's 20 seconds run out first, with the lock still held; a queued
    /// waiter then reads as one refused without being queued. Nothing here has
    /// a time limit of its own: the waiter always ends, granted or refused. A
    /// red says how long the waiter waited: about its 20 seconds is a release
    /// that never reached it, much less is an early answer from the system.
    /// </summary>
    private void TheWaiterIsQueuedThenWokenByTheRelease(Func<int, bool>? refuseAtOnce)
    {
        var memory = new UndoProcessMemory();
        var queued = new ManualResetEvent(false);
        var waited = new Stopwatch();   // the waiter's own until it has ended, and only read after that
        using UndoLock held = UndoLock.Take(LockPath, UndoJournal.LiveWait, memory);
        Task waiter = Task.Factory.StartNew(() =>
        {
            waited.Start();
            try
            {
                using UndoLock granted = UndoLock.Take(LockPath, TimeSpan.FromSeconds(20), memory,
                                                       whenQueued: () => queued.Set(), refuseAtOnce: refuseAtOnce);
            }
            finally { waited.Stop(); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        string Answer()
        {
            if (!waiter.IsCompleted) return "no answer yet";
            string answer = waiter.IsCompletedSuccessfully ? "it was granted" : waiter.Exception?.InnerException?.Message ?? "it was stopped";
            return $"{answer} (after {waited.ElapsedMilliseconds} ms of its 20,000)";
        }

        WaitHandle.WaitAny([queued, ((IAsyncResult)waiter).AsyncWaitHandle]);
        Assert.True(queued.WaitOne(TimeSpan.Zero), "the waiter was answered without being queued: " + Answer());
        Assert.False(waiter.IsCompleted, "the waiter was answered while the lock was held: " + Answer());

        held.Dispose();
        ((IAsyncResult)waiter).AsyncWaitHandle.WaitOne();
        Assert.True(waiter.IsCompletedSuccessfully, "the waiter was not woken by the release: " + Answer());
    }

    /// <summary>#1077: a waiting take refused at once every time it asks is answered busy only once its wait is over.</summary>
    [Fact]
    public void AWaitingTakeRefusedAtOnceEveryTimeIsBusyOnlyAfterItsWait()
    {
        var memory = new UndoProcessMemory();
        TimeSpan wait = TimeSpan.FromMilliseconds(300);
        var clock = Stopwatch.StartNew();
        Assert.Equal(UndoJournalFailure.LockBusy,
            FailureOf(() => UndoLock.Take(LockPath, wait, memory, refuseAtOnce: _ => true)));
        Assert.True(clock.Elapsed >= wait - TimeSpan.FromMilliseconds(20), $"refused after {clock.ElapsedMilliseconds} ms");
        using (UndoLock.Take(LockPath, UndoJournal.LiveWait, memory)) { }
    }

    /// <summary>The lock belongs to the handle, not the thread: let go on another thread, it is free.</summary>
    [Fact]
    public async Task ALockTakenOnOneThreadIsLetGoOnAnother()
    {
        var memory = new UndoProcessMemory();
        UndoLock held = UndoLock.Take(LockPath, UndoJournal.LiveWait, memory);
        await Task.Run(held.Dispose);
        using UndoLock again = UndoLock.Take(LockPath, TimeSpan.FromMilliseconds(500), memory);
        held.Dispose();   // twice is harmless
    }

    /// <summary>A lock file past 259 characters is opened (the <c>\\?\</c> form).</summary>
    [Fact]
    public void ALockFilePastTheOldPathLimitIsTaken()
    {
        string deep = _folder;
        while (deep.Length < 270) deep = Path.Combine(deep, "a-folder-name-that-is-long");
        Directory.CreateDirectory(deep);
        string lockPath = Path.Combine(deep, ".lock");
        Assert.True(Path.GetFullPath(lockPath).Length >= 260);
        var memory = new UndoProcessMemory();
        using (UndoLock.Take(lockPath, UndoJournal.LiveWait, memory))
            Assert.Equal(UndoJournalFailure.LockBusy, FailureOf(() => UndoLock.Take(lockPath, TimeSpan.FromMilliseconds(50), memory)));
        Assert.True(File.Exists(UndoLock.LongPath(lockPath)));
    }

    /// <summary>The lock file is made by whoever takes it first and never deleted (<c>undoJournal.files</c> → <c>.lock</c>).</summary>
    [Fact]
    public void TheLockFileIsMadeOnceAndKept()
    {
        Assert.Contains("never deleted", UndoContract.Journal.GetProperty("files").GetProperty(".lock").GetString());
        UndoJournal journal = Journal();
        journal.WithLock(_ => { });
        Assert.True(File.Exists(LockPath));
        Assert.Equal(0, new FileInfo(LockPath).Length);
        journal.WithLock(writer => new UndoDoor(journal).RecoverThenPrune(writer));
        Assert.True(File.Exists(LockPath));
    }
}
