using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1100 (the mac's #1099): a run finishes only after the script's output has
/// been read to its end, so the last line a script prints is never lost. When
/// it is deploy.ps1's <c>PLANTOIR_DEPLOY_REPLACED:</c> line, losing it records
/// the deploy's Undo step without its website.
/// </summary>
[Trait("Kind", "Process")]
public sealed class ScriptRunnerLastLineTests : IDisposable
{
    private const string MarkerLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"6750a1\",\"after\":\"6751b2\"}";

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-1100-last-line-");

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private void WriteTheDeploy(string lines) => File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), lines);

    private static async Task Finishes(Task<bool> finished) =>
        Assert.True(await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(60))) == finished, "the run never finished");

    /// <summary>
    /// The reader is held back well past the script's exit, for longer than the
    /// three seconds the finish once waited: the run is not over until what the
    /// script said has been read.
    /// </summary>
    [Fact]
    public async Task TheLastLineIsKeptWhenTheReaderIsHeldBackPastTheExit()
    {
        WriteTheDeploy($"Write-Output 'Copying the pages.'\r\nWrite-Output '{MarkerLine}'\r\nexit 0\r\n");
        using var letGo = new ManualResetEventSlim();
        // The last resort at its shortest: a held reader is slow, not at an
        // empty pipe, so it is never taken for one.
        var runner = new ScriptRunner { BeforeEachOutputReadForTests = letGo.Wait, QuietSecondsBeforeTheLastResort = 3 };
        runner.Run("deploy.ps1", Array.Empty<string>(), _folder);
        Assert.Null(runner.LaunchProblem);
        Task<bool> finished = runner.WaitUntilFinished();

        // Nothing can say "it will not finish", so this is a look at a clock:
        // PowerShell's own few seconds, then more than the old three.
        await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(12)));
        bool finishedUnread = finished.IsCompleted;
        letGo.Set();
        await Finishes(finished);

        Assert.False(finishedUnread, "the run finished before its output was read");
        Assert.Equal(new[] { MarkerLine }, runner.DeployReplacedLines);
        Assert.Equal(0, runner.LastExitCode);
    }

    [Fact]
    public async Task TheLineAScriptPrintsLastIsKeptOnEveryRun()
    {
        WriteTheDeploy($"Write-Output 'Copying the pages.'\r\nWrite-Output '{MarkerLine}'\r\nexit 0\r\n");
        int lost = 0;
        for (int run = 0; run < 20; run++)
        {
            var runner = new ScriptRunner();
            runner.Run("deploy.ps1", Array.Empty<string>(), _folder);
            await Finishes(runner.WaitUntilFinished());
            if (!runner.DeployReplacedLines.SequenceEqual(new[] { MarkerLine })) lost++;
        }
        Assert.Equal(0, lost);
    }

    /// <summary>
    /// A program the script left running keeps the console open after the
    /// script has gone (WSL did): the run still finishes, with its own exit
    /// code and its last line.
    /// </summary>
    [Fact]
    public async Task ARunThatLeavesAProgramOnItsConsoleStillFinishes()
    {
        WriteTheDeploy("Start-Process -NoNewWindow -FilePath ping.exe -ArgumentList '-n','300','127.0.0.1'\r\n"
            + $"Write-Output '{MarkerLine}'\r\nexit 7\r\n");
        var runner = new ScriptRunner();
        runner.Run("deploy.ps1", Array.Empty<string>(), _folder);
        await Finishes(runner.WaitUntilFinished());

        Assert.Equal(7, runner.LastExitCode);
        Assert.Contains(MarkerLine, runner.DeployReplacedLines);
    }

    // ---- A stream whose end never comes ---------------------------------

    /// <summary>
    /// Another program holds the output pipe's writing end, so the reader never
    /// comes to the end: the run finishes all the same, with the script's own
    /// exit code and everything it said.
    /// </summary>
    [Fact]
    public async Task ARunWhoseOutputAnotherProgramHoldsOpenStillFinishes()
    {
        WriteTheDeploy($"Write-Output 'Copying the pages.'\r\nWrite-Output '{MarkerLine}'\r\nexit 7\r\n");
        var runner = new ScriptRunner { KeepsTheOutputPipeOpenForTests = true, QuietSecondsBeforeTheLastResort = 3 };
        runner.Run("deploy.ps1", Array.Empty<string>(), _folder);
        Assert.Null(runner.LaunchProblem);
        ConPtyProcess process = runner.ProcessForTests!;
        try
        {
            await Finishes(runner.WaitUntilFinished());
            Assert.Equal(7, runner.LastExitCode);
            Assert.Contains(MarkerLine, runner.DeployReplacedLines);
        }
        finally { process.LetGoOfTheWritingEndForTests(); }
    }

    /// <summary>
    /// The same, and the teacher presses Cancel once the script has gone: the
    /// press does not fail, and the run ends without the long quiet time.
    /// </summary>
    [Fact]
    public async Task CancelEndsARunWhoseOutputAnotherProgramHoldsOpen()
    {
        WriteTheDeploy($"Write-Output '{MarkerLine}'\r\nexit 0\r\n");
        var runner = new ScriptRunner { KeepsTheOutputPipeOpenForTests = true, QuietSecondsBeforeTheLastResort = 3600 };
        runner.Run("deploy.ps1", Array.Empty<string>(), _folder);
        Assert.Null(runner.LaunchProblem);
        ConPtyProcess process = runner.ProcessForTests!;
        try
        {
            Assert.True(await Task.Run(() => process.WaitForExit(60_000)), "the script never ended");
            Assert.True(runner.IsRunning, "the run finished with its output still held open");
            await runner.CancelByUser();
            await Finishes(runner.WaitUntilFinished());
            Assert.True(runner.WasStoppedByUser);
        }
        finally { process.LetGoOfTheWritingEndForTests(); }
    }
}
