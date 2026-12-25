using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Plantoir.Tests;

/// <summary>
/// #824 and #1153: <c>deploy.ps1 &lt;CODE&gt; --plans</c>, its own blocks run as
/// written through powershell.exe. The runtime's Python is a .cmd stand-in, the
/// saved password a file, and the answers are given: Cloudflare, Credential
/// Manager and the network are never reached. deploy.sh's half is
/// <c>scripts/test_deploy_sh_plans.py</c>.
/// </summary>
public sealed class PlanShareLauncherTests : IDisposable
{
    // MARK: - Stored properties

    // A space in every path, as a teacher's folders may hold.
    private readonly string _root = Path.Combine(Directory.CreateTempSubdirectory("plantoir-824").FullName, "My plans");
    private readonly string _sites;
    private readonly string _marker;
    private readonly string _before;
    private readonly string _secret;
    private readonly string _arguments;

    // MARK: - Initializer

    public PlanShareLauncherTests()
    {
        _sites = Path.Combine(_root, "course", ".cloudflare_sites");
        _marker = Path.Combine(_sites, "plans-2026.json");
        _before = Path.Combine(_sites, "plans-2026.before");
        _secret = Path.Combine(_root, "secret.txt");
        _arguments = Path.Combine(_root, "arguments.txt");
        Directory.CreateDirectory(_sites);
        Directory.CreateDirectory(Path.Combine(_root, "Plantoir"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    // MARK: - Functions

    private static string Block(string name)
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        int start = launcher.IndexOf("# BEGIN " + name, StringComparison.Ordinal);
        int end = launcher.IndexOf("# END " + name, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "deploy.ps1 has no " + name + " between its markers.");
        return launcher[start..end];
    }

    private static string Quoted(string text) => "'" + text.Replace("'", "''") + "'";

    private (int Exit, string Output) Run(string body, string arguments)
    {
        string script = Path.Combine(_root, "run.ps1");
        File.WriteAllText(script, "$ErrorActionPreference = 'Stop'\n[Console]::OutputEncoding = [Text.UTF8Encoding]::new()\n" + body, new UTF8Encoding(true));
        var info = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" {arguments}")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(info)!;
        process.StandardInput.Close();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(120_000);
        Assert.True(errors.Result.Trim().Length == 0, "powershell.exe wrote errors: " + errors.Result);
        return (process.ExitCode, output.Replace("\r", ""));
    }

    private (int Exit, string Output) RunFlags(string arguments) =>
        Run("function Show-Help { Write-Host 'HELP' }\n" + Block("Deploy flags") + "\nWrite-Output \"PARSED $TARGET $PLAN_YEAR\"\n", arguments);

    /// <summary>
    /// The flags, the credential and the share as deploy.ps1 runs them.
    /// <paramref name="python"/> is what the stand-in does after noting its
    /// arguments; <paramref name="answers"/> are what is typed.
    /// </summary>
    private (int Exit, string Output) RunShare(string flags, string python, string[]? answers = null, bool canSave = true)
    {
        string stub = Path.Combine(_root, "python.cmd");
        File.WriteAllText(stub, "@echo off\r\n>>\"" + _arguments + "\" echo %*\r\n" + python.Replace("\n", "\r\n") + "\r\n");
        string typed = string.Join(", ", (answers ?? Array.Empty<string>()).Select(Quoted));
        string prelude =
            "function Show-Help { Write-Host 'HELP' }\n" +
            "$script:typed = New-Object Collections.Queue (,[object[]]@(" + typed + "))\n" +
            "function Read-Host([switch]$AsSecureString, [string]$Prompt) {\n" +
            "  if ($script:typed.Count -eq 0) { throw \"asked: $Prompt\" }\n" +
            "  Write-Host ($Prompt + ': '); $secure = New-Object Security.SecureString\n" +
            "  foreach ($c in ([string]$script:typed.Dequeue()).ToCharArray()) { $secure.AppendChar($c) }\n" +
            "  return $secure\n}\n" +
            "Add-Type -TypeDefinition @'\nusing System.IO;\npublic static class CredApi {\n" +
            "  static readonly string At = @\"" + _secret + "\";\n" +
            "  public static string ReadSecret(string target) { return File.Exists(At) ? File.ReadAllText(At) : null; }\n" +
            "  public static bool WriteSecret(string target, string user, string secret) { " +
            (canSave ? "File.WriteAllText(At, secret); return true;" : "return false;") + " }\n" +
            "  public static bool DeleteSecret(string target) { File.Delete(At); return true; }\n}\n'@\n" +
            "$COURSE_CODE = 'SNC2D'\n$WORKDIR_ID = 'abcd1234'\n$HOST_TZ_OFFSET = '-0500'\n" +
            "$COURSE_DIR_HOST = " + Quoted(Path.Combine(_root, "course")) + "\n" +
            "$CF_TOKEN = 't'\n$CF_ACCOUNT = 'a'\n" +
            "$env:LOCALAPPDATA = " + Quoted(_root) + "\n" +
            "$env:PLANTOIR_SCRIPTS_DIR = " + Quoted(_root) + "\n" +
            "function Enter-NativeRuntime { return " + Quoted(stub) + " }\n" +
            "function Assert-CanAsk($id, $question, $what, $facts) { if ($NON_INTERACTIVE) { exit 3 } }\n";
        return Run(prelude + Block("Deploy flags") + "\n" + Block("Plan credential") + "\n" + Block("Plan share run"),
                   "SNC2D --plans --year 2026 " + flags);
    }

    private const string PasswordSavedLine = "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting";
    private static readonly string[] NewAnswers = { "planner", " two spaces " };

    /// <summary>As the real one: the line is printed for the call that writes the note, never for the one that takes it back.</summary>
    private const string SaysItIsSavedWhenAsked =
        "echo %*| findstr /c:\"--new-password-waiting\" >nul && echo " + PasswordSavedLine;

    private string WritesTheRecord(string phase) => ">\"" + _before + "\" echo {\"phase\": \"" + phase + "\"}\n";

    // MARK: - What --plans may be given

    [Fact]
    public void AFolderAndNetlifyAreRefusedInTheContractsWords()
    {
        JsonNode refusals = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["refusals"]!;
        var folder = RunFlags("SNC2D --plans --to-folder out");
        Assert.Equal((1, refusals["notToAFolder"]!.ToString()), (folder.Exit, folder.Output.Trim()));
        var netlify = RunFlags("SNC2D --plans --target netlify");
        Assert.Equal((1, refusals["netlifyNever"]!.ToString()), (netlify.Exit, netlify.Output.Trim()));
        Assert.Contains("These unit plans are already being shared", File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1")));
        Assert.Contains(refusals["stillSharing"]!.ToString(), File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1")));
    }

    [Theory]
    [InlineData("SNC2D 1 --put-back", "--put-back is for sharing unit plans: use it with --plans.")]
    [InlineData("SNC2D --plans --put-back --stop-sharing", "--put-back cannot be given with a flag that shares or stops sharing.")]
    [InlineData("SNC2D --plans --cancelled", "--cancelled and --do-not-wait go with --put-back.")]
    [InlineData("SNC2D --plans --stop-sharing --protect", "--stop-sharing cannot be given with a flag that shares.")]
    [InlineData("SNC2D --plans --year 26", "--year takes the year a school year began in, such as 2026.")]
    [InlineData("SNC2D --plans --password-only", "--password-only goes with --change-password, and with no flag that shares or stops sharing.")]
    [InlineData("SNC2D 1 --plans", "--plans goes straight after the course code, in place of the section number.")]
    public void AMistypedShareIsRefusedInDeployShsWords(string arguments, string sentence)
    {
        var (exit, output) = RunFlags(arguments);
        Assert.Equal((1, sentence), (exit, output.Trim()));
        Assert.Contains(sentence.Replace(arguments.StartsWith("SNC2D 1 --put", StringComparison.Ordinal) ? "--put-back is" : "\0", "${PLAN_FLAG_SEEN} is"),
                        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.sh")));
    }

    [Fact]
    public void AShareAlwaysGoesToCloudflare()
    {
        var (exit, output) = RunFlags("SNC2D --plans --year 2026");
        Assert.Equal((0, "PARSED cloudflare 2026"), (exit, output.Trim()));
    }

    // MARK: - Change Password (#1153)

    [Fact]
    public void ANewPasswordIsSavedLastAndTheRecordGoesAfterIt()
    {
        var (exit, output) = RunShare("--protect --change-password --password-only",
            "if exist \"" + _secret + "\" echo TOO SOON\n" + WritesTheRecord("asking") + "echo " + PasswordSavedLine + "\nexit /b 0", NewAnswers);

        Assert.Equal(0, exit);
        Assert.DoesNotContain("TOO SOON", output);
        Assert.Equal("planner: two spaces ", File.ReadAllText(_secret));
        Assert.False(File.Exists(_before), "the record that would take the marker back is still there");
        int handedOver = output.IndexOf("PLANTOIR_PLAN_STEP: SNC2D handedOver", StringComparison.Ordinal);
        Assert.True(handedOver >= 0 && output.IndexOf(PasswordSavedLine, StringComparison.Ordinal) > handedOver, output);
        Assert.DoesNotContain("two spaces", output);
        Assert.DoesNotContain("two spaces", File.ReadAllText(_arguments));
        Assert.Contains("--new-password-waiting", File.ReadAllText(_arguments));
    }

    [Fact]
    public void ANewPasswordThatCouldNotBeNotedIsNotSaved()
    {
        File.WriteAllText(_secret, "planner:the old one");
        var (exit, output) = RunShare("--protect --change-password --password-only", "echo " + PasswordSavedLine + "\nexit /b 7", NewAnswers);

        Assert.Equal(7, exit);
        Assert.Equal("planner:the old one", File.ReadAllText(_secret));
        Assert.DoesNotContain("PLANTOIR_PLAN_PASSWORD_SAVED:", output);
    }

    [Fact]
    public void APasswordThatCannotBeSavedTakesTheNoteBack()
    {
        var (exit, output) = RunShare("--protect --change-password --password-only",
            WritesTheRecord("asking") + SaysItIsSavedWhenAsked + "\nexit /b 0", NewAnswers, canSave: false);

        Assert.Equal(1, exit);
        string[] calls = File.ReadAllLines(_arguments);
        Assert.Equal(2, calls.Length);
        Assert.Contains("--year 2026 --new-password-not-saved", calls[1]);
        Assert.True(File.Exists(_before), "share_plan.py needs the record to take the note back");
        Assert.DoesNotContain("PLANTOIR_PLAN_PASSWORD_SAVED:", output);
    }

    [Fact]
    public void ARecordAnEarlierShareLeftComesBackAsItWas()
    {
        const string earlier = "{\"phase\": \"sending\", \"marker\": null}\r\n\r\n";
        File.WriteAllText(_before + "-kept", earlier);
        var (exit, _) = RunShare("--protect --change-password --password-only", WritesTheRecord("asking") + "exit /b 0", NewAnswers);

        Assert.Equal(0, exit);
        Assert.Equal(earlier, File.ReadAllText(_before));
        Assert.False(File.Exists(_before + "-kept"));
    }

    // MARK: - Stop Sharing and putting back

    [Fact]
    public void AStopSharingSaysItIsHandedOverAndForgetsThePasswordWithTheLastYear()
    {
        File.WriteAllText(_secret, "planner:password");
        File.WriteAllText(Path.Combine(_sites, "plans-2025.json"), "{\"address\": \"https://x.pages.dev/\"}");
        var (exit, output) = RunShare("--stop-sharing", "exit /b 0");
        Assert.Equal(0, exit);
        Assert.Contains("PLANTOIR_PLAN_STEP: SNC2D handedOver", output);
        Assert.True(File.Exists(_secret), "another year is still shared with this password");

        File.WriteAllText(Path.Combine(_sites, "plans-2025.json"), "{\"documents\": {}}");
        Assert.Equal(0, RunShare("--stop-sharing", "exit /b 0").Exit);
        Assert.False(File.Exists(_secret));
    }

    [Theory]
    [InlineData("stopping", false)]
    [InlineData("asking", true)]
    [InlineData("sending", true)]
    public void APuttingBackAsksNothingAndForgetsThePasswordOnlyWhenItFinishesAStop(string phase, bool passwordKept)
    {
        File.WriteAllText(_secret, "planner:password");
        File.WriteAllText(_before, "{\"phase\": \"" + phase + "\"}");
        var (exit, output) = RunShare("--put-back --cancelled --do-not-wait --non-interactive", "del \"" + _before + "\"\nexit /b 0");

        Assert.Equal(0, exit);
        Assert.Equal(passwordKept, File.Exists(_secret));
        Assert.DoesNotContain("handedOver", output);
        Assert.EndsWith("--year 2026 --put-back --cancelled --do-not-wait --non-interactive", File.ReadAllText(_arguments).Trim());
    }

    // MARK: - A share's password

    [Fact]
    public void ThePasswordIsHandedOverInAFileThatIsGoneAfterwards()
    {
        string copy = Path.Combine(_root, "copy.txt");
        // The stand-in reads the file the arguments name, as share_plan.py does.
        var (exit, output) = RunShare("--protect", "for /d %%d in (\"" + Path.Combine(_root, "Plantoir") + "\\plan_cred.*\") do copy \"%%d\\cred\" \"" + copy + "\" >nul\nexit /b 0", NewAnswers);

        Assert.Equal(0, exit);
        Assert.Equal("planner: two spaces ", File.ReadAllText(copy));
        Assert.Empty(Directory.GetDirectories(Path.Combine(_root, "Plantoir"), "plan_cred.*"));
        Assert.DoesNotContain("two spaces", File.ReadAllText(_arguments));
        Assert.DoesNotContain("two spaces", output);
        Assert.Equal("planner: two spaces ", File.ReadAllText(_secret));
    }

    [Fact]
    public void APasswordFileAnEarlierRunLeftIsCleared()
    {
        string left = Path.Combine(_root, "Plantoir", "plan_cred.abc123");
        string newer = Path.Combine(_root, "Plantoir", "plan_cred.def456");
        Directory.CreateDirectory(left);
        Directory.CreateDirectory(newer);
        Directory.SetLastWriteTimeUtc(left, DateTime.UtcNow.AddMinutes(-20));
        File.WriteAllText(_secret, "planner:password");
        Assert.Equal(0, RunShare("--protect", "exit /b 0").Exit);
        Assert.False(Directory.Exists(left));
        Assert.True(Directory.Exists(newer), "a share still running may be reading it");
    }

    /// <summary>What stops --put-back starting beside a share that is still ending.</summary>
    [Fact]
    public void APlansRunStopsWhileAnotherShareOfTheCourseIsEnding()
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        Assert.Matches(@"(?m)^if \(\$PLANS_MODE\) \{ Stop-WhileThesePlansShare \$COURSE_CODE \}\r?$", launcher);
    }

    [Theory]
    [InlineData("{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}", "", false)]
    [InlineData("{\"address\": \"https://x.pages.dev/\", \"state\": \"sending\"}", "sending", false)]
    [InlineData("{\"address\": \"https://x.pages.dev/\", \"state\": \"sending\"}", "closing", true)]
    public void AFailedShareKeepsItsPasswordOnlyWhenTheAddressMayUseIt(string markerAfter, string phase, bool passwordKept)
    {
        // The first: put back byte for byte, so the marker is as it was.
        File.WriteAllText(_marker, "{\"address\": \"https://x.pages.dev/\", \"state\": \"shared\"}");
        string after = Path.Combine(_root, "after.json");
        File.WriteAllText(after, markerAfter);
        var (exit, _) = RunShare("--protect",
            "copy /y \"" + after + "\" \"" + _marker + "\" >nul\n" + (phase.Length > 0 ? WritesTheRecord(phase) : "") + "exit /b 1", NewAnswers);

        Assert.Equal(1, exit);
        Assert.Equal(passwordKept, File.Exists(_secret));
    }

    /// <summary>
    /// <c>modeCases</c>: whether a share is protected, from what the year's
    /// marker asked for and the flag given, read from what deploy.ps1 hands to
    /// share_plan.py. A password is saved throughout, so none is asked for.
    /// </summary>
    [Fact]
    public void AShareIsProtectedWhenTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["modeCases"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} cases");
        foreach (JsonNode? row in cases)
        {
            string name = row!.ToJsonString();
            File.Delete(_arguments);
            File.Delete(_marker);
            File.WriteAllText(_secret, "planner:password");
            if (row["marker"] is { } asked)
            {
                // "protected" stays false: what was asked for decides, proved or not.
                var marker = new JsonObject
                {
                    ["address"] = "https://x.pages.dev/", ["asked"] = asked.GetValue<bool>() ? "protected" : "open", ["protected"] = false,
                };
                File.WriteAllText(_marker, marker.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }

            var (exit, output) = RunShare(row["flag"]?.ToString() ?? "", "exit /b 0");

            Assert.True(exit == 0, name + ": " + output);
            string[] handedOver = Assert.Single(File.ReadAllLines(_arguments)).Split(' ');
            bool isProtected = row["protected"]!.GetValue<bool>();
            Assert.True(isProtected == handedOver.Contains("--protect"), name + ": " + string.Join(' ', handedOver));
            Assert.True(isProtected == handedOver.Contains("--credential-file"), name + ": " + string.Join(' ', handedOver));
        }
    }

    [Fact]
    public void AShareWithNoFlagKeepsTheProtectionTheMarkerAskedFor()
    {
        File.WriteAllText(_marker, "{\n  \"asked\": \"protected\",\n  \"protected\": false\n}");
        File.WriteAllText(_secret, "planner:password");
        Assert.Equal(0, RunShare("", "exit /b 0").Exit);
        Assert.EndsWith("--protect", File.ReadAllText(_arguments).Trim());
    }
}
