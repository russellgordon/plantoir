using System.Diagnostics;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #289 (mac #156): plantoir-mcp stops the launcher it started, and then the
/// section's own processes, before it gives its leases back — or the course
/// reads as free while a build it started is still writing the section.
/// </summary>
public class McpLeavingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-tests",
        "mcp-leaving-" + Guid.NewGuid().ToString("N"));

    public McpLeavingTests()
    {
        Directory.CreateDirectory(_folder);
        // A stand-in preview.ps1: a build that would run for a minute, and a
        // --stop mode that leaves a mark saying it was asked for.
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"),
            "if ($args -contains '--stop') { Set-Content -LiteralPath (Join-Path $PSScriptRoot ('stopped-' + $args[0] + '-' + $args[1] + '.txt')) -Value 'stopped'; exit 0 }\n" +
            "Start-Sleep -Seconds 60\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch { }
    }

    [Fact]
    public async Task LeavingMidBuildStopsTheLauncherAndThenTheSection()
    {
        if (!OperatingSystem.IsWindows()) return;
        string preview = Path.Combine(_folder, "preview.ps1");
        File.WriteAllText(preview, File.ReadAllText(preview).Replace("Start-Sleep", "Write-Output 'Building'\nStart-Sleep"));
        var runner = new LauncherRunner();
        var words = new FirstWords();
        var build = runner.Run("preview", new[] { "ICS3U", "1", "--build-only" }, _folder, words, CancellationToken.None);

        // The launcher is running: it has said its first word.
        await words.Said.WaitAsync(TimeSpan.FromSeconds(60));
        var clock = Stopwatch.StartNew();
        LauncherRunner.StopEverythingItStarted();

        var outcome = await build.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(outcome.Succeeded);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(45), $"the build was not stopped: {clock.Elapsed}");
        Assert.True(File.Exists(Path.Combine(_folder, "stopped-ICS3U-1.txt")),
            "preview.ps1 --stop was never asked to end the section's processes");
    }

    /// <summary>Says when a launcher has said something, on the thread it was said on.</summary>
    private sealed class FirstWords : IProgress<string>
    {
        private readonly TaskCompletionSource _said = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task Said => _said.Task;
        public void Report(string value) => _said.TrySetResult();
    }

    /// <summary>#1096: a launcher is ended with the list of runs held, so its own run cannot let the program go meanwhile.</summary>
    [Fact]
    public async Task ALauncherIsEndedWhileItsRunCannotLetItGo()
    {
        if (!OperatingSystem.IsWindows()) return;
        string preview = Path.Combine(_folder, "preview.ps1");
        File.WriteAllText(preview, File.ReadAllText(preview).Replace("Start-Sleep", "Write-Output 'Building'\nStart-Sleep"));
        var words = new FirstWords();
        var build = new LauncherRunner().Run("preview", new[] { "ICS3U", "1", "--build-only" }, _folder, words, CancellationToken.None);
        await words.Said.WaitAsync(TimeSpan.FromSeconds(30));
        bool? held = null;
        LauncherRunner.StopEverythingItStarted(() => held = LauncherRunner.IsHoldingTheRuns);
        await build.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(held);
    }
}
