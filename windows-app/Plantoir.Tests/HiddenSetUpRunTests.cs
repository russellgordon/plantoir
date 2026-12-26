using System.Diagnostics;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.Tests;

/// <summary>
/// The hidden run itself (#903, <see cref="LiveSetUpWorld.RunAsync"/>), with the
/// command a real set-up gets and lines of the test's own in the maker's place:
/// nothing is downloaded or set up, and the folder's name holds a space.
/// </summary>
public class HiddenSetUpRunTests : IDisposable
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(5);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-hidden-run-");
    private readonly string _work;

    public HiddenSetUpRunTests()
    {
        _work = Path.Combine(_root, "a work folder");
        Directory.CreateDirectory(_work);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private Task<SetUpExit> Run(string lines, TimeSpan longest, CancellationToken stop = default)
    {
        File.WriteAllText(Path.Combine(_work, "set-up.ps1"), lines);
        var places = new SetUpPlaces(_root, _root, "teacher", _root, _root);
        return new LiveSetUpWorld().RunAsync(SetUpRunner.CommandFor(AssistantSetUp.Codex.Recipe!, places, _work), longest, stop);
    }

    [Fact]
    public async Task ItsExitCodeIsItsOwnAndItSeesOnlyWhatItIsGiven()
    {
        SetUpExit exit = await Run("""
            Write-Output ('said ' * 50000)
            [IO.File]::WriteAllText("$PWD\seen.txt", "$env:CODEX_NON_INTERACTIVE|$env:USERPROFILE|$env:NUMBER_OF_PROCESSORS")
            exit 7
            """, Long);
        Assert.Equal(new SetUpExit(SetUpRunEnding.Exited, 7), exit);
        // NUMBER_OF_PROCESSORS is in every account's environment, and not in the one Plantoir builds.
        Assert.Equal($"1|{_root}|", File.ReadAllText(Path.Combine(_work, "seen.txt")));
        Assert.Equal(new SetUpExit(SetUpRunEnding.Exited), await Run("'done'", Long));
    }

    [Fact]
    public async Task AStopEndsItAndWhatItStarted()
    {
        using var stop = new CancellationTokenSource();
        var written = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(_work, "started.txt");
        watcher.Renamed += (_, _) => written.TrySetResult();
        watcher.EnableRaisingEvents = true;
        Task<SetUpExit> running = Run("""
            $child = Start-Process "$PSHOME\powershell.exe" '-NoProfile', '-Command', 'Start-Sleep 600' -NoNewWindow -PassThru
            [IO.File]::WriteAllText("$PWD\starting.txt", $child.Id)
            Rename-Item starting.txt started.txt
            Start-Sleep 600
            """, Long, stop.Token);
        Assert.Same(written.Task, await Task.WhenAny(written.Task, running));
        int child = int.Parse(File.ReadAllText(Path.Combine(_work, "started.txt")));
        using Process started = Process.GetProcessById(child);
        Assert.False(started.HasExited);
        stop.Cancel();
        await running;
        Assert.True(started.HasExited);
    }

    [Fact]
    public async Task TheTimeLimitEndsIt() =>
        Assert.Equal(new SetUpExit(SetUpRunEnding.TimedOut), await Run("Start-Sleep 600", TimeSpan.FromSeconds(1)));

    [Fact]
    public async Task AProgramThatIsNotThereCouldNotStart() =>
        Assert.Equal(new SetUpExit(SetUpRunEnding.CouldNotStart), await new LiveSetUpWorld().RunAsync(
            new SetUpCommand(Path.Combine(_work, "nothing.exe"), [], new Dictionary<string, string>(), _work), Long, default));
}
