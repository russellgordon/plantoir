using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1152 (the mac's <c>LeaseWatcherTests</c>): what another program's deploy
/// greys is told of its beginning and its end while the window stays in
/// front. The real watch on a real folder, the other program a real process.
/// Each wait is for the notice itself; the thirty seconds only end a test
/// that would otherwise wait for ever.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LeaseWatcherTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-lease-watcher-");
    private readonly Process _other = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true })!;

    // ---- Computed properties -------------------------------------------------------

    private string Internal => Path.Combine(_folder, "courses", ".internal");
    private string LeasePath => Path.Combine(Internal, "activity", $"ICS3U.{WorkLease.Publishing}.{_other.Id}.lease");
    private bool IsBeingDeployed => CourseActivity.IsBeingDeployed(_folder, "ICS3U");

    // ---- Initializer ---------------------------------------------------------------

    public LeaseWatcherTests()
    {
        CourseActivity.Reset();
        Directory.CreateDirectory(Path.Combine(_folder, "courses", "ICS3U"));
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        try { _other.Kill(entireProcessTree: true); } catch { }
        _other.Dispose();
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private void TakeTheLease()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LeasePath)!);
        File.WriteAllText(LeasePath, $"{_other.Id}\n{_other.ProcessName}\n2026-12-24T00:00:00.0000000Z\n");
    }

    /// <summary>
    /// Does <paramref name="act"/> and waits to be TOLD of the answer: only what
    /// a notice's own reading finds counts, as a window reads.
    /// </summary>
    private async Task ToldAfter(Action act, bool deploying, string what)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Heard()
        {
            if (IsBeingDeployed == deploying) told.TrySetResult();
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
        Assert.False(Directory.Exists(Internal), "the watch made the folder it watches");

        await ToldAfter(TakeTheLease, deploying: true, "nothing was said when the deploy began");
        await ToldAfter(() => File.Delete(LeasePath), deploying: false, "nothing was said when the deploy ended");
        await ToldAfter(TakeTheLease, deploying: true, "nothing was said when a second deploy began");
    }

    /// <summary>One change alone, the lease taken away, is told: no earlier one is still being looked at.</summary>
    [Fact]
    public async Task ADeployBegunBeforeTheWatchIsToldAsItEnds()
    {
        TakeTheLease();
        using IDisposable watch = await Watching();
        Assert.True(IsBeingDeployed);
        await ToldAfter(() => File.Delete(LeasePath), deploying: false, "nothing was said when the deploy ended");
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

    /// <summary>A folder with no courses yet cannot be watched; a window coming to the front begins the watch once it can be.</summary>
    [Fact]
    public async Task AFolderThatCouldNotBeWatchedIsTriedAgainWhenAWindowComesToTheFront()
    {
        Directory.Delete(Path.Combine(_folder, "courses"), recursive: true);
        using IDisposable watch = await Watching();
        Directory.CreateDirectory(Path.Combine(_folder, "courses"));

        await ToldAfter(LeaseWatcher.LookAgain, deploying: false, "coming to the front looked at nothing");
        await ToldAfter(TakeTheLease, deploying: true, "the folder was not watched after coming to the front");
    }
}
