using System.Diagnostics;

namespace Plantoir.Tests;

/// <summary>
/// #921, #923 and #926: <c>contracts/shared-rules.json</c> →
/// <c>deployTokens</c> run through the REAL <c>deploy.ps1</c> by
/// <c>windows-app/test_deploy_tokens.ps1</c>, which reaches no host and no
/// saved credential of this PC's. The mac runs the same cases through
/// <c>deploy.sh</c> with <c>scripts/test_deploy_tokens.py</c>.
/// </summary>
public class DeployTokenLauncherContractTests
{
    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher()
    {
        var info = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = ContractLoader.RepositoryRoot,
        };
        string script = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "test_deploy_tokens.ps1");
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script })
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info)!;
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(600_000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            Assert.Fail("the token runner did not finish within 600 s");
        }
        string output = standardOutput.GetAwaiter().GetResult() + standardError.GetAwaiter().GetResult();
        Assert.True(output.Contains(" 0 failed", StringComparison.Ordinal) && !output.Contains("FAIL", StringComparison.Ordinal), output);
        Assert.Matches(@"\d{3,} passed", output);
        Assert.Equal(0, process.ExitCode);
    }
}
