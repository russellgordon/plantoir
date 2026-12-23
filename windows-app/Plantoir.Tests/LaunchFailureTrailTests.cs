using System.ComponentModel;
using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #930: any run that cannot be launched leaves why on the trail, once
/// (<c>contracts/shared-rules.json</c> → <c>activityTrail.mustRecord</c>,
/// "run could not be launched"), and leaves nothing open behind it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class LaunchFailureTrailTests : IDisposable
{
    // MARK: - Stored properties

    /// <summary>Longer than Windows lets a command line be, so the launch is refused for real.</summary>
    private static readonly string TooLongForWindows = new('x', 40_000);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-tests", "launch-failure-" + Guid.NewGuid().ToString("N"));
    private readonly string _trail;

    // MARK: - Initializer
    public LaunchFailureTrailTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "trail"));
        _trail = Path.Combine(_folder, "trail", "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    // MARK: - Functions
    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private string OnlyLine()
    {
        string text = File.Exists(_trail) ? File.ReadAllText(_trail) : "";
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.True(lines.Length == 1, $"{lines.Length} lines on the trail: {text}");
        return lines[0];
    }

    private void WriteTheDeployScript() => File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "exit 0\r\n");

    [Fact]
    public void ADeployTheSystemRefusesLeavesItsReasonAndNoneOfItsArguments()
    {
        WriteTheDeployScript();
        var runner = new ScriptRunner();
        runner.Run("deploy.ps1", new[] { "ICS3U", "1", TooLongForWindows }, _folder);
        Assert.False(runner.IsRunning);
        Assert.Equal(ScriptRunner.CouldNotGetStarted, runner.LaunchProblem);
        string line = OnlyLine();
        Assert.Contains("deploy.ps1 could not be launched: the system said: ", line);
        Assert.DoesNotContain("xxxxxxxx", line);
        Assert.DoesNotContain("powershell", line);
        Assert.EndsWith(new Win32Exception(206).Message, line);   // ERROR_FILENAME_EXCED_RANGE, the command line's too
    }

    [Fact]
    public void AMissingLauncherLeavesItsReasonOnce()
    {
        new ScriptRunner().Run("deploy.ps1", new[] { "ICS3U", "1" }, _folder);
        Assert.EndsWith("deploy.ps1 could not be launched: the working folder has no deploy.ps1", OnlyLine());
    }

    /// <summary>The outside assistant's deploy or build, through <c>plantoir-mcp.exe</c>.</summary>
    [Fact]
    public async Task AnAssistantsRunTheSystemRefusesLeavesItsReason()
    {
        WriteTheDeployScript();
        var outcome = await new LauncherRunner().Run("deploy", new[] { "ICS3U", "1", TooLongForWindows }, _folder, null, CancellationToken.None);
        Assert.False(outcome.Succeeded);
        string line = OnlyLine();
        Assert.Contains(ActivityTrail.Place("ICS3U", 1) + "deploy.ps1 could not be launched: the system said: ", line);
        Assert.DoesNotContain("xxxxxxxx", line);
    }

    /// <summary>A deploy set for later whose wrapper Windows will not start: its folder is not there.</summary>
    [Fact]
    public void AScheduledRunTheSystemRefusesLeavesItsReason()
    {
        string wrapper = Path.Combine(_folder, "not-there", "scheduled-deploy.ps1");
        Assert.Equal(1, ScheduledRun.RunWrapperForReal(wrapper));
        Assert.Contains("scheduled-deploy.ps1 could not be launched: the system said: ", OnlyLine());
    }

    /// <summary>
    /// A refused launch closes its pseudo console and both pipes. No garbage
    /// collection may close them for it, so the count is taken under a
    /// no-collection region.
    /// </summary>
    [Fact]
    public void ARefusedLaunchLeavesNothingOpen()
    {
        const int launches = 60;
        void Refused() => Assert.Throws<Win32Exception>(() => ConPtyProcess.Start("no-such-program-for-this-test.exe", _folder));
        Refused();   // whatever the first call loads is not counted
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.True(GC.TryStartNoGCRegion(16 * 1024 * 1024));
        int opened;
        try
        {
            int before = OpenHandles();
            for (int launch = 0; launch < launches; launch++) Refused();
            opened = OpenHandles() - before;
        }
        finally { try { GC.EndNoGCRegion(); } catch (InvalidOperationException) { } }
        Assert.True(opened < launches / 2, $"{launches} refused launches left {opened} handles open");
    }

    private static int OpenHandles()
    {
        using var self = Process.GetCurrentProcess();
        return self.HandleCount;
    }
}
