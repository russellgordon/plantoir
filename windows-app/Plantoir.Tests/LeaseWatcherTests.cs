using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1152 (the mac's <c>LeaseWatcherTests</c>): what another program's deploy
/// greys is told of its beginning and its end while the window stays in
/// front. The real notice and a real folder, the other program a real process.
/// Each wait is for the notice itself; the thirty seconds only end a test
/// that would otherwise wait for ever.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LeaseWatcherTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _above = RunOwnedTempFolders.Create("plantoir-lease-watcher-");
    private readonly string _folder;
    private readonly Process _other = StrangerProcess.Start();

    // ---- Computed properties -------------------------------------------------------

    private string Internal => Path.Combine(_folder, "courses", ".internal");
    private string LeasePath => Path.Combine(Internal, "activity", $"ICS3U.{WorkLease.Publishing}.{_other.Id}.lease");
    private bool IsBeingDeployed => CourseActivity.IsBeingDeployed(_folder, "ICS3U");

    // ---- Initializer ---------------------------------------------------------------

    public LeaseWatcherTests()
    {
        CourseActivity.Reset();
        _folder = Path.Combine(_above, "Teaching");
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "ICS3U"));
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        try { _other.Kill(entireProcessTree: true); } catch { }
        _other.Dispose();
        CourseActivity.Reset();
        LeaseFiles.OfATest.Value = null;
        foreach (string folder in new[] { _above, Renamed(_above) })
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    /// <summary>The other program's lease, written as every program writes one, so the notice is the one it gives.</summary>
    private void TakeTheLease()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LeasePath)!);
        LeaseFiles.Write(LeasePath, () => File.WriteAllText(LeasePath, $"{_other.Id}\n{_other.ProcessName}\n2026-12-24T00:00:00.0000000Z\n"));
    }

    private void GiveTheLeaseBack() => LeaseFiles.Remove(LeasePath);

    private static string Renamed(string folder) => folder + " (renamed)";

    /// <summary>
    /// Does <paramref name="act"/> and waits to be TOLD of the answer: only what
    /// a notice's own reading finds counts, as a window reads.
    /// </summary>
    private Task ToldAfter(Action act, bool deploying, string what) => ToldAfter(act, () => IsBeingDeployed == deploying, what);

    private static async Task ToldAfter(Action act, Func<bool> isSo, string what)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Heard()
        {
            if (isSo()) told.TrySetResult();
        }
        LeaseWatcher.Changed += Heard;
        try
        {
            act();
            try { await told.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (TimeoutException) { Assert.Fail(what); }
        }
        finally { LeaseWatcher.Changed -= Heard; }
    }

    /// <summary>A watch whose first look has been made.</summary>
    private async Task<IDisposable> Watching()
    {
        IDisposable? watch = null;
        await ToldAfter(() => watch = LeaseWatcher.Watch(_folder), IsBeingDeployed, "the first look said nothing");
        return watch!;
    }

    /// <summary>The folder the leases are in does not exist when the watch begins, and is not made by it.</summary>
    [Fact]
    public async Task ADeployByAnotherProgramIsToldAsItBeginsAndAsItEnds()
    {
        using IDisposable watch = await Watching();
        Assert.False(Directory.Exists(Internal), "the watch made a folder in the teacher's");

        await ToldAfter(TakeTheLease, deploying: true, "nothing was said when the deploy began");
        await ToldAfter(GiveTheLeaseBack, deploying: false, "nothing was said when the deploy ended");
        await ToldAfter(TakeTheLease, deploying: true, "nothing was said when a second deploy began");
    }

    /// <summary>
    /// #828: what greys Deploy is there to be drawn when the notice comes, for a
    /// lease taken, given back, and left by a program that was ended.
    /// </summary>
    [Fact]
    public async Task WhatGreysDeployFollowsTheOtherProgram()
    {
        DeployHold Hold() => LeaseWatcher.HoldOn(_folder, "ICS3U");
        using IDisposable watch = await Watching();
        Assert.Equal(DeployHold.Nothing, Hold());

        await ToldAfter(TakeTheLease, () => Hold() == DeployHold.AnotherProgram, "Deploy was not greyed when the other program began");
        Assert.Equal(DeployHold.Nothing, LeaseWatcher.HoldOn(_folder, "ICS4U"));
        Assert.Equal(DeployHold.AnotherProgram, LeaseWatcher.HoldOn(_folder + Path.DirectorySeparatorChar, "ICS3U"));
        await ToldAfter(GiveTheLeaseBack, () => Hold() == DeployHold.Nothing, "Deploy stayed greyed when the other program finished");
        await ToldAfter(TakeTheLease, () => Hold() == DeployHold.AnotherProgram, "Deploy was not greyed the second time");
        await ToldAfter(() => _other.Kill(entireProcessTree: true), () => Hold() == DeployHold.Nothing, "Deploy stayed greyed when the other program was ended");
    }

    /// <summary>#828: whoever draws Deploy is answered from the last look, and reads no lease itself.</summary>
    [Fact]
    public async Task AskingWhatGreysDeployReadsNoLease()
    {
        TakeTheLease();
        using IDisposable watch = await Watching();
        int read = 0;
        // Goes with this test alone: a look begun by anyone else does not carry it.
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseIsOpen = _ => Interlocked.Increment(ref read) };
        try { Assert.Equal(DeployHold.AnotherProgram, LeaseWatcher.HoldOn(_folder, "ICS3U")); }
        finally { LeaseFiles.OfATest.Value = null; }
        Assert.Equal(0, read);
    }

    /// <summary>One change alone, the lease taken away, is told: no earlier one is still being looked at.</summary>
    [Fact]
    public async Task ADeployBegunBeforeTheWatchIsToldAsItEnds()
    {
        TakeTheLease();
        using IDisposable watch = await Watching();
        Assert.True(IsBeingDeployed);
        await ToldAfter(GiveTheLeaseBack, deploying: false, "nothing was said when the deploy ended");
    }

    /// <summary>
    /// The teacher may rename the folder a window shows, and the one above it:
    /// nothing in them is held open, whether or not a deploy is going on.
    /// Windows refuses either rename for one open handle anywhere below.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFolderShownAndTheOneAboveItCanBeRenamed(bool whileADeployRuns)
    {
        if (whileADeployRuns) TakeTheLease();
        using IDisposable watch = await Watching();

        Directory.Move(_folder, Renamed(_folder));
        Directory.Move(Renamed(_folder), _folder);
        Directory.Move(_above, Renamed(_above));
        Directory.Move(Renamed(_above), _above);

        // And it is still the watched one, back under its name.
        await ToldAfter(whileADeployRuns ? GiveTheLeaseBack : TakeTheLease, deploying: !whileADeployRuns, "the folder was not followed after the renames");
    }

    /// <summary>However many notices come during one look, they are one more look, so one more redraw.</summary>
    [Fact]
    public async Task ABurstOfNoticesIsOneMoreLook()
    {
        using IDisposable watch = await Watching();
        int told = 0;
        using var firstMayEnd = new ManualResetEventSlim(false);
        using var heard = new SemaphoreSlim(0);
        void Heard()
        {
            int which = Interlocked.Increment(ref told);
            heard.Release();
            if (which == 1) firstMayEnd.Wait(TimeSpan.FromSeconds(30));
        }
        LeaseWatcher.Changed += Heard;
        try
        {
            LeaseWatcher.LookAgain();
            Assert.True(await heard.WaitAsync(TimeSpan.FromSeconds(30)), "the first look said nothing");
            for (int notice = 0; notice < 50; notice++) LeaseWatcher.LookAgain();
            firstMayEnd.Set();
            Assert.True(await heard.WaitAsync(TimeSpan.FromSeconds(30)), "the burst was not looked at");
            // One look for each of these, asked for after the one before it spoke: any left over from the burst would be counted among them.
            for (int asked = 0; asked < 10; asked++)
            {
                LeaseWatcher.LookAgain();
                Assert.True(await heard.WaitAsync(TimeSpan.FromSeconds(30)), "a later look said nothing");
            }
            Assert.Equal(12, Volatile.Read(ref told));
        }
        finally
        {
            firstMayEnd.Set();
            LeaseWatcher.Changed -= Heard;
        }
    }

    /// <summary>A window closing on a drive that is slow to answer does not wait for the look under way.</summary>
    [Fact]
    public async Task LettingGoDoesNotWaitForALookUnderWay()
    {
        TakeTheLease();
        using var reading = new SemaphoreSlim(0);
        using var driveAnswers = new ManualResetEventSlim(false);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Goes with the look onto its pool thread, and with nothing else.
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseIsOpen = _ =>
        {
            reading.Release();
            driveAnswers.Wait(TimeSpan.FromSeconds(60));
            ended.TrySetResult();
        } };
        IDisposable watch = LeaseWatcher.Watch(_folder);
        LeaseFiles.OfATest.Value = null;
        try
        {
            Assert.True(await reading.WaitAsync(TimeSpan.FromSeconds(30)), "the look never read the lease");
            Task lettingGo = Task.Run(watch.Dispose);
            Assert.True(await Task.WhenAny(lettingGo, Task.Delay(TimeSpan.FromSeconds(10))) == lettingGo, "letting go waited for the drive");
            await lettingGo;
        }
        finally
        {
            driveAnswers.Set();
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>A program that is ended leaves its lease behind: no file changes, and its end is what is told. So for a lease older than the watch.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeployWhoseProgramIsEndedIsOver(bool begunBeforeTheWatch)
    {
        if (begunBeforeTheWatch) TakeTheLease();
        using IDisposable watch = await Watching();
        if (!begunBeforeTheWatch) await ToldAfter(TakeTheLease, deploying: true, "nothing was said when the deploy began");
        Assert.True(IsBeingDeployed);

        await ToldAfter(() => _other.Kill(entireProcessTree: true), deploying: false, "nothing was said when the program holding the lease was ended");
        Assert.True(File.Exists(LeasePath), "the lease went, so this did not prove what it says");
    }

    /// <summary>Two windows on one folder: the first to close does not take the other's watch.</summary>
    [Fact]
    public async Task AFolderIsWatchedUntilItsLastWindowLetsGo()
    {
        IDisposable first = await Watching();
        using IDisposable second = await Watching();
        first.Dispose();
        first.Dispose();   // twice is once

        await ToldAfter(TakeTheLease, deploying: true, "the second window's watch went with the first's");
    }

    /// <summary>A look that fails in a way nobody foresaw is one look lost: the folder is still looked at afterwards.</summary>
    [Fact]
    public async Task ALookThatFailsDoesNotEndTheLooking()
    {
        using var failing = new SemaphoreSlim(0);
        int looks = 0;
        LeaseFiles.OfATest.Value = new LeaseFiles.Seams { ALookBegins = () =>
        {
            if (Interlocked.Increment(ref looks) > 1) return;
            failing.Release();
            throw new InvalidOperationException("a fault for the test");
        } };
        // The first look of all, so it is sure to carry the fault.
        using IDisposable watch = LeaseWatcher.Watch(_folder);
        LeaseFiles.OfATest.Value = null;
        Assert.True(await failing.WaitAsync(TimeSpan.FromSeconds(30)), "the look was never begun");

        TakeTheLease();
        await ToldAfter(LeaseWatcher.LookAgain, deploying: true, "the folder was not looked at again after a look failed");
    }

    /// <summary>
    /// .NET raises Exited holding the Process's lock, which disposing of it
    /// takes too: a handler that waited for the watch's own lock could stop
    /// both for good, and the window with them. Too short an overlap to be met
    /// on purpose, so the wiring is what is read.
    /// </summary>
    [Fact]
    public void AProgramsEndIsLookedAtOnAnotherThread()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "LeaseWatcher.cs"));
        Assert.Contains("holder.Exited += (_, _) => Task.Run(LookSoon);", source);
        Assert.True(source.Split(".Exited +=").Length == 2, "a program's end is heard in a second place");
    }

    /// <summary>A lease whose notice was not heard is seen as a window comes to the front, and the next notice is heard again.</summary>
    [Fact]
    public async Task AWindowComingToTheFrontLooksAgainAndListensAgain()
    {
        using IDisposable watch = await Watching();
        File.Delete(LeaseNotice.FilePath);
        TakeTheLease();

        await ToldAfter(LeaseWatcher.LookAgain, deploying: true, "coming to the front looked at nothing");
        Assert.True(File.Exists(LeaseNotice.FilePath), "the next notice has no file to touch");
        await ToldAfter(GiveTheLeaseBack, deploying: false, "the next notice was not heard");
    }
}
