using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #921, #923 and #926: <c>contracts/shared-rules.json</c> →
/// <c>deployTokens</c> run through the REAL <c>deploy.ps1</c> by
/// <c>windows-app/test_deploy_tokens.ps1</c>, which reaches no host and no
/// saved credential of this PC's. The mac runs the same cases through
/// <c>deploy.sh</c> with <c>scripts/test_deploy_tokens.py</c>.
/// <para>One test for each part of the runner: each case starts the launcher
/// afresh, and all of them in one test pass the two minutes after which a
/// test run stops a test that is silent.</para>
/// </summary>
public class DeployTokenLauncherContractTests
{
    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_Words() => RunThePart("Words", 80);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_SettingsNetlify() => RunThePart("SettingsNetlify", 13);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_SettingsOtherHosts() => RunThePart("SettingsOtherHosts", 9);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_DeploysNetlify() => RunThePart("DeploysNetlify", 11);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_DeploysOtherHosts() => RunThePart("DeploysOtherHosts", 13);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_OldTokensFile() => RunThePart("OldTokensFile", 12);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_StoreAndEndDates() => RunThePart("StoreAndEndDates", 12);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_SavedTokens() => RunThePart("SavedTokens", 14);

    [Fact]
    public void TheTokenCasesPassAgainstTheLauncher_PartWayAndGitHub() => RunThePart("PartWayAndGitHub", 14);

    /// <summary>Runs one part, which must report no failure and at least <paramref name="fewestCases"/> passes.</summary>
    private static void RunThePart(string part, int fewestCases)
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
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, "-Part", part })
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
        Match passes = Regex.Match(output, @"(\d+) passed");
        Assert.True(passes.Success, output);
        Assert.True(int.Parse(passes.Groups[1].Value, CultureInfo.InvariantCulture) >= fewestCases,
            $"the part {part} ran too few cases (at least {fewestCases} expected): {output}");
        Assert.Equal(0, process.ExitCode);
    }
}
