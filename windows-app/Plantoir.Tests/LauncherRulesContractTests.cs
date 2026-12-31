using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The shared contract's launcher cases, run against the REAL functions in
/// <c>preview.ps1</c> and <c>deploy.ps1</c> by
/// <c>windows-app/test_launcher_rules.ps1</c>: the forty-block port walk
/// (#286, <c>previewPorts.hostBlockCases</c>), the refusal to preview a
/// section being deployed (#386, <c>previewWhileItsSectionDeploys.launcherCases</c>,
/// translated row by row to the Windows shape of the same evidence),
/// <c>Test-CarriesLiveReload</c> (#272, <c>buildFreshness.previewBuild.cases</c>),
/// and the refusal to deploy a section still being deployed (#467,
/// <c>deployWhileItsSectionDeploys.launcherCases</c>, against each launcher's
/// copy of the shared block).
/// The runner deserialises every list; nothing is retyped here.
/// </summary>
public class LauncherRulesContractTests
{
    private const int LongestMilliseconds = 900_000;

    [Fact]
    public void TheContractCasesPassAgainstTheLaunchers()
    {
        string script = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "test_launcher_rules.ps1");
        var info = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = ContractLoader.RepositoryRoot,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script })
            info.ArgumentList.Add(argument);

        // The rows NamedGapLedger holds open, handed to the runner (step 0 of
        // v2.0.0): each must name a row the contract still has, expanded the
        // way the runner expands it, before the runner is asked to hold it.
        var held = NamedGapLedger.All.Where(entry => entry.Area == NamedGapLedger.LauncherRunnerRows).Select(entry => entry.Key).ToList();
        NamedGapLedger.StillNamed(NamedGapLedger.LauncherRunnerRows, RowsTheRunnerReportsFromTheContract());
        info.Environment["PLANTOIR_LEDGERED_LAUNCHER_CASES"] = string.Join("\n", held);

        var took = Stopwatch.StartNew();
        using var process = Process.Start(info);
        Assert.NotNull(process);
        // Both pipes read asynchronously and the PROCESS waited on (see
        // ReclaimedProcessesTests for why a sequential read can hang).
        var standardOutput = process!.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        // The limit is only for a runner that has stopped; it says nothing
        // about how fast one should be. The runner took 121 s alone on the
        // Lenovo 20QES70500 (2026-11-13), and sections 10 and 11, each row a
        // real launcher, have grown since: 300 s was passed many times in the
        // virtual machines, and inside the Lenovo's whole suite on 2026-12-31.
        if (!process.WaitForExit(LongestMilliseconds))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            string soFar = standardOutput.Wait(TimeSpan.FromSeconds(30)) ? standardOutput.Result : "";
            Assert.Fail($"the launcher rules runner did not finish within {LongestMilliseconds / 1000} s\n" + WhatTheRunnerSaid(soFar, took.Elapsed));
        }
        string everything = string.Concat(standardOutput.GetAwaiter().GetResult(), standardError.GetAwaiter().GetResult());
        took.Stop();
        // The rows' times are for a failure to show; no check below reads them.
        string output = string.Join("\n", everything.Split('\n').Where(line => !line.StartsWith(RowTime, StringComparison.Ordinal)));

        // A held row that now passes: the gap has closed, and the entry goes.
        var closed = output.Split('\n').Where(line => line.StartsWith("CLOSED [", StringComparison.Ordinal)).ToList();
        Assert.True(closed.Count == 0,
            "A launcher row held open in NamedGapLedger now passes, which is the gap closing: delete its entry " +
            "(windows-app/Plantoir.Tests/NamedGapLedger.cs, area LauncherRunnerRows) and say so on its issue.\n" +
            string.Join("\n", closed));
        // The runner read every held row, and reported each one as held: a
        // variable it did not read would hold nothing (plan review H3).
        Assert.Contains($"ledger: {held.Count} held pairs read", output);
        Assert.Equal(held.Count, output.Split('\n').Count(line => line.StartsWith("ledgered [", StringComparison.Ordinal)));

        // Say WHICH rows failed: the output's head is the port walk's skips,
        // so a Contains failure would show nothing useful.
        Assert.True(output.Contains(" 0 failed", StringComparison.Ordinal),
            WhatTheRunnerSaid(everything, took.Elapsed));
        Assert.DoesNotContain("FAIL", output);
        // A runner that skipped everything would also say "0 failed".
        Assert.Matches(@"(\d{2,}) passed", output);
        Assert.Equal(0, process.ExitCode);
    }

    /// <summary>How the runner's line of a row's time begins; it comes after everything the row said.</summary>
    private const string RowTime = "time [";

    /// <summary>
    /// A failed run in the runner's own words: its last lines and how long it
    /// took, each failed row with the last lines its launcher said, then the
    /// time of every row.
    /// </summary>
    private static string WhatTheRunnerSaid(string output, TimeSpan took)
    {
        string[] lines = output.Replace("\r", "").Split('\n');
        var said = new List<string> { $"the runner took {took.TotalSeconds:0} s; its last lines were:" };
        said.AddRange(lines.Where(line => line.Length > 0 && !line.StartsWith(RowTime, StringComparison.Ordinal)).TakeLast(5));
        for (int index = 0; index < lines.Length; index++)
        {
            if (!lines[index].StartsWith("FAIL [", StringComparison.Ordinal)) continue;
            said.Add("");
            said.Add(lines[index]);
            var launcherSaid = lines.Skip(index + 1).TakeWhile(line => !line.StartsWith(RowTime, StringComparison.Ordinal)).ToList();
            said.AddRange(launcherSaid.TakeLast(20));
        }
        said.Add("");
        said.Add("the rows' times:");
        said.AddRange(lines.Where(line => line.StartsWith(RowTime, StringComparison.Ordinal)));
        return string.Join("\n", said);
    }

    /// <summary>
    /// The runner's own ledger, proved on made-up rows with its REAL
    /// <c>Report</c>, <c>Read-LedgeredRows</c> and
    /// <c>Write-UnreportedLedgerRows</c> (taken from the file by its syntax
    /// tree, as the runner takes the launchers' functions): a held row that
    /// passes is CLOSED and counted failed; one that fails in its held shape
    /// is ledgered; one that fails in another shape, or a held row never
    /// reported, is a failure; an unset variable holds nothing. A second or
    /// so, rather than the runner's two and a half minutes.
    /// </summary>
    [Fact]
    public void TheRunnersLedgerHoldsClosesAndCatchesWhatItShould()
    {
        string runner = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "test_launcher_rules.ps1");
        string probe = Path.Combine(Path.GetTempPath(), "plantoir-ledger-probe-" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(probe, string.Join("\n",
            "$ErrorActionPreference = 'Stop'",
            "$tokens = $null; $errors = $null",
            "$ast = [System.Management.Automation.Language.Parser]::ParseFile($args[0], [ref]$tokens, [ref]$errors)",
            "foreach ($name in 'Report', 'Write-RowVerdict', 'Read-LedgeredRows', 'Write-UnreportedLedgerRows') {",
            "    $found = $ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name }, $true)",
            "    . ([scriptblock]::Create($found[0].Extent.Text))",
            "}",
            "$passed = 0; $failed = 0; $ledgered = 0",
            "$ledgerHeld = Read-LedgeredRows (\"L`tpasses`nL`tfails`r`nL`twrong shape`nL`tnever reported\")",
            "$ledgerSeen = @{}",
            "$rowClock = [Diagnostics.Stopwatch]::StartNew()",
            "Report 'L' 'passes' $true 'detail'",
            "Report 'L' 'fails' $false 'expected refused, got allowed'",
            "Report 'L' 'wrong shape' $false 'refused by the wrong who' $false",
            "Report 'L' 'not held' $false 'an ordinary failure'",
            "Report 'L' 'not held, passes' $true ''",
            "Write-UnreportedLedgerRows",
            "Write-Host \"counts $passed passed $failed failed $ledgered ledgered\"",
            "Write-Host (\"unset holds {0}\" -f (Read-LedgeredRows $null).Count)"));
        try
        {
            var info = new ProcessStartInfo { FileName = "powershell.exe", RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", probe, runner })
                info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!;
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(60_000), "the probe did not finish within 60 s");
            string output = standardOutput.GetAwaiter().GetResult() + standardError.GetAwaiter().GetResult();
            var lines = output.Replace("\r", "").Split('\n');
            Assert.Contains("CLOSED [L] passes - ledgered as not built, and it passes: delete its NamedGapLedger entry", lines);
            Assert.Contains("ledgered [L] fails - expected refused, got allowed", lines);
            Assert.Contains("FAIL [L] wrong shape: refused by the wrong who (ledgered, but not in the shape its entry holds)", lines);
            Assert.Contains("FAIL [L] not held: an ordinary failure", lines);
            Assert.Contains("FAIL [L] never reported: ledgered, and this runner has no such row", lines);
            Assert.Contains("counts 1 passed 4 failed 1 ledgered", lines);
            Assert.Contains("unset holds 0", lines);
            // Neither held line may read as a failure to the suite's own check.
            Assert.DoesNotContain("FAIL", lines.Single(line => line.StartsWith("ledgered [", StringComparison.Ordinal)));
            Assert.DoesNotContain("FAIL", lines.Single(line => line.StartsWith("CLOSED [", StringComparison.Ordinal)));
        }
        finally { try { File.Delete(probe); } catch { } }
    }

    /// <summary>
    /// The rows the runner reports from the lists a ledger entry may hold,
    /// keyed <c>"&lt;list&gt;\t&lt;name&gt;"</c> with the list spelled as the
    /// runner's <c>Report</c> spells it (plan review H3): the preview guard's
    /// cases; the deploy guard's cases on each launcher; each launcher's
    /// refusal sentences, first and second line; and each launcher's two
    /// trail lines for the deploy guard. A row the runner adds of its own
    /// (a Windows-only case) is not here, so an entry for it is withdrawn.
    /// </summary>
    internal static IEnumerable<string> RowsTheRunnerReportsFromTheContract()
    {
        var shared = ContractLoader.LoadJson("shared-rules.json");
        static string Row(string list, string name) => list + "\t" + name;
        foreach (var c in shared["previewWhileItsSectionDeploys"]!["launcherCases"]!.AsArray())
            yield return Row("previewWhileItsSectionDeploys", c!["name"]!.ToString());
        var guard = shared["deployWhileItsSectionDeploys"]!;
        var declined = shared["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(e => e!["event"]!.ToString() == "build declined, course busy elsewhere")!;
        foreach (string launcher in new[] { "deploy.ps1", "preview.ps1" })
        {
            foreach (var c in guard["launcherCases"]!.AsArray())
                yield return Row("deployWhileItsSectionDeploys/" + launcher, c!["name"]!.ToString());
            foreach (var (key, _) in guard["sentences"]!["launcher"]!.AsObject())
            {
                yield return Row("deployWhileItsSectionDeploys.sentences/" + launcher, key);
                yield return Row("deployWhileItsSectionDeploys.sentences/" + launcher, key + " (second line)");
            }
            foreach (string field in new[] { "launcherLineWhenALaterDeployIsStillWorking", "launcherLineWhenItsSectionIsAlreadyBeingDeployed", "launcherLineWhenItsSectionIsAlreadyBeingBuilt" })
                if (declined[field] is not null)
                    yield return Row("activityTrail/" + launcher, field);
        }
    }

    /// <summary>
    /// #438 (the mac's #407): the two lines a deploy prints when it has to
    /// rebuild a preview's site say what deploy.sh says, word for word — "before
    /// it is deployed" and "Nothing was deployed", because publishing marks a
    /// page for the website and this step is the deploy. Read from deploy.sh
    /// rather than retyped. Only the ellipsis character may differ (deploy.ps1
    /// prints ASCII only, so it says "..."), and deploy.sh's leading "❌ ",
    /// which deploy.ps1 leaves off. Since #441 (v1.4.4) the other three
    /// rebuild lines are pinned the same way; every other line in deploy.ps1
    /// that meant a deploy moved to "deploy" with them, and
    /// scripts/test_deploy_words.py now reads deploy.ps1 for the old phrases.
    ///
    /// <para>Since #749 (mac #746) deploy.sh prints each failure line TWICE —
    /// once after its toolchain rebuild and once after its preview rebuild —
    /// while deploy.ps1 has ONE rebuild block that says whichever reason
    /// applied, so each line once. deploy.sh's copies are therefore taken
    /// <c>Distinct().Single()</c> (it still fails if they ever differ), and
    /// deploy.ps1's stay <c>Single()</c>. The start of each line is lifted by
    /// the mac's <c>liftedSentence</c> rule (everything before the first ASCII
    /// letter or digit goes), so deploy.sh's 🔁 goes as its ❌ always did.</para>
    ///
    /// <para>Since #799 (mac #768) the pages and clock pairs are pinned too,
    /// and every line is printed from ONE function, Invoke-BuildFirstWhenAsked,
    /// called before every destination.</para>
    /// </summary>
    [Theory]
    [InlineData("Rebuilding it before it is deployed")]
    [InlineData("Nothing was deployed, rather than deploying pages")]
    [InlineData("before deploying it: it needed an answer")]
    [InlineData("Could not rebuild this site before deploying it.")]
    [InlineData("The rebuilt site has not appeared")]
    [InlineData("has been updated since this site was built")]
    [InlineData("building it again before it is deployed")]
    [InlineData("Something in this course has changed since its site was last built")]
    [InlineData("so the site is being built again before it is deployed")]
    [InlineData("This site's last build is dated later than now")]
    [InlineData("has changed since and the site is being built again")]
    public void TheRebuildLinesAreDeploySHsWordForWord(string anchor)
    {
        IEnumerable<string> Echoed(string file, string prefix) =>
            File.ReadAllLines(Path.Combine(ContractLoader.RepositoryRoot, file))
                .Select(line => line.Trim())
                .Where(line => line.StartsWith(prefix, StringComparison.Ordinal) && line.Contains(anchor, StringComparison.Ordinal))
                .Select(line => Lifted(line[(line.IndexOf('"') + 1)..line.LastIndexOf('"')]).Replace("…", "..."));
        string shLine = Echoed("deploy.sh", "echo ").Distinct().Single();
        string psLine = Echoed("deploy.ps1", "Write-Host ").Single();
        Assert.Equal(shLine, psLine);
    }

    private static string Lifted(string line)
    {
        int start = 0;
        while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
        return line[start..].Trim();
    }

    // ---- #467: the block both launchers carry ---------------------------------

    private const string BlockStart = "# >>> DEPLOY WHILE ITS SECTION DEPLOYS BLOCK >>>";
    private const string BlockEnd = "# <<< DEPLOY WHILE ITS SECTION DEPLOYS BLOCK <<<";

    private static string Launcher(string name) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, name)).Replace("\r\n", "\n");

    private static string BlockOf(string source)
    {
        int start = source.IndexOf(BlockStart, StringComparison.Ordinal);
        int end = source.IndexOf(BlockEnd, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the launcher no longer carries the marked block");
        Assert.Equal(start, source.LastIndexOf(BlockStart, StringComparison.Ordinal));
        return source[start..(end + BlockEnd.Length)];
    }

    /// <summary>
    /// One reader of the process table, two copies: <c>deploy.ps1</c> and
    /// <c>preview.ps1</c> must carry the SAME block, byte for byte once line
    /// endings are set aside (the mac's <c>scripts/test_port_blocks.py</c>
    /// precedent). A dot-sourced module was rejected: the app mirrors named
    /// launchers into each working folder, and a launcher typed in a folder
    /// missing the module would break.
    /// </summary>
    [Fact]
    public void TheDeployGuardBlockIsTheSameInBothLaunchers()
    {
        Assert.Equal(BlockOf(Launcher("deploy.ps1")), BlockOf(Launcher("preview.ps1")));
    }

    /// <summary>
    /// The look trusts nothing left on disk: no lease, no outcome record, no
    /// job file, no remembered process id - so nothing a crash leaves behind
    /// can refuse a deploy for ever (the mac's
    /// <c>test_the_look_trusts_no_remembered_process_id</c>). And it cannot
    /// hang: a wedged WMI service is "cannot be read", which lets it through.
    /// </summary>
    [Fact]
    public void TheDeployGuardReadsOnlyTheLiveProcessTable()
    {
        string block = BlockOf(Launcher("deploy.ps1"));
        foreach (string forbidden in new[] { ".lease", "unanswered", ".job.json", ".pid", "Get-Content" })
            Assert.DoesNotContain(forbidden, block, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Get-CimInstance Win32_Process -OperationTimeoutSec 30 -ErrorAction Stop", block);
    }

    /// <summary>
    /// Where each launcher asks: deploy.ps1 once, for every run that deploys
    /// (not --reset-token or --logout), AFTER the Open-code question and the
    /// reference-course refusal and BEFORE anything is changed; preview.ps1
    /// once, for a --build-only run that is not --stop, before the section is
    /// checked against the course.
    /// </summary>
    [Fact]
    public void EachLauncherAsksOnceAndBeforeAnythingChanges()
    {
        string deploy = Launcher("deploy.ps1");
        const string deployCall = "if (-not $RESET_TOKEN) { Stop-WhileThisSectionDeploys $COURSE_CODE ([string]$SECTION_NUM) 'deploy' }";
        Assert.Single(Occurrences(deploy, "Stop-WhileThisSectionDeploys $"));
        int at = deploy.IndexOf(deployCall, StringComparison.Ordinal);
        Assert.True(at > 0, "deploy.ps1 no longer asks for every run that deploys");
        Assert.True(at > deploy.IndexOf("$REFERENCE_COURSE_REFUSAL)", StringComparison.Ordinal), "asked before the reference-course refusal");
        Assert.True(at > deploy.IndexOf("$COURSE_CODE = $suggested", StringComparison.Ordinal), "asked before the Open-code question");
        Assert.True(at < deploy.IndexOf("function Resolve-PublishFolder", StringComparison.Ordinal), "asked after the publish folder is worked out");
        Assert.True(at < deploy.IndexOf("$py = Enter-NativeRuntime", StringComparison.Ordinal), "asked after the runtime is entered");

        string preview = Launcher("preview.ps1");
        // A deploy's own build leg (--for-deploy, #828 / mac #729) asks as 'deploy-build'.
        const string previewCall = "if ($BUILD_ONLY -and -not $STOP_MODE) {\n    $guardLeg = 'build'; if ($FOR_DEPLOY) { $guardLeg = 'deploy-build' }\n    Stop-WhileThisSectionDeploys $COURSE ([string]$SECTION) $guardLeg\n}";
        Assert.Single(Occurrences(preview, "Stop-WhileThisSectionDeploys $"));
        int build = preview.IndexOf(previewCall, StringComparison.Ordinal);
        Assert.True(build > 0, "preview.ps1 no longer asks on a --build-only run");
        Assert.True(build > preview.IndexOf("if ($NATIVE_RUNTIME -and $STOP_MODE) {", StringComparison.Ordinal), "asked before --stop has gone its own way");
        Assert.True(build < preview.IndexOf("# ---- Validate SECTION against course_config.json ----", StringComparison.Ordinal), "asked after the section is checked");
    }

    private static List<int> Occurrences(string text, string needle)
    {
        var found = new List<int>();
        for (int i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + 1, StringComparison.Ordinal))
            found.Add(i);
        return found;
    }

    /// <summary>
    /// #467's first finding: the launchers built the wrapper's name the way
    /// the app built it BEFORE #309, so no current wrapper ever matched and
    /// #386's "a deploy set for later" half was dead - and the runner, which
    /// built its expected name with the launcher's own function, could not
    /// see it. So the names are checked here against the APP's
    /// (<see cref="TaskScheduling.NameFor"/>, <c>OldNameFor</c>,
    /// <c>WrapperScriptPath</c>), and the launcher's <c>$WORKDIR_ID</c>,
    /// computed by its own lines in a real folder, against
    /// <see cref="FolderContainers.FolderIdentifier"/>: no third copy of
    /// either is kept anywhere.
    /// </summary>
    [Fact]
    public void TheWrapperNamesAndTheFolderIdAreTheAppsOwn()
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir 467 " + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(folder);
        string probe = Path.Combine(Path.GetTempPath(), "plantoir-467-names-" + Guid.NewGuid().ToString("N") + ".ps1");
        try
        {
            File.WriteAllText(probe, ProbeScript);
            var info = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", probe, "-Repo", ContractLoader.RepositoryRoot, "-Folder", folder })
                info.ArgumentList.Add(argument);
            using var process = Process.Start(info);
            Assert.NotNull(process);
            var standardOutput = process!.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(60_000), "the name probe did not finish within 60 s");
            string output = standardOutput.GetAwaiter().GetResult();
            Assert.True(process.ExitCode == 0, output + standardError.GetAwaiter().GetResult());

            string id = FolderContainers.FolderIdentifier(folder);
            string[] tasks = { TaskScheduling.NameFor("ap calc", 2, folder), TaskScheduling.OldNameFor("ap calc", 2) };
            foreach (string launcher in new[] { "deploy.ps1", "preview.ps1" })
            {
                string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(line => line.StartsWith(launcher + "|", StringComparison.Ordinal)).ToArray();
                Assert.Equal(new[] { $"{launcher}|id|{id}" }, lines.Where(l => l.Contains("|id|")).ToArray());
                Assert.Equal(tasks.Select(t => $"{launcher}|task|{t}").ToArray(), lines.Where(l => l.Contains("|task|")).ToArray());
                Assert.Equal(tasks.Select(t => $"{launcher}|script|{Path.GetFileName(TaskScheduling.WrapperScriptPath(t))}").ToArray(),
                             lines.Where(l => l.Contains("|script|")).ToArray());
            }
        }
        finally
        {
            try { File.Delete(probe); } catch { }
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    // Runs each launcher's OWN lines - the Add-Type for the physical path, the
    // path and id assignments, the two name functions - lifted out with the
    // parser (never dot-sourcing the launcher, which would run it).
    private const string ProbeScript = """
        param([string]$Repo, [string]$Folder)
        $ErrorActionPreference = 'Stop'
        foreach ($launcher in @('deploy.ps1', 'preview.ps1')) {
            $tokens = $null; $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $Repo $launcher), [ref]$tokens, [ref]$errors)
            $wanted = $ast.EndBlock.Statements | Where-Object {
                ($_ -is [System.Management.Automation.Language.IfStatementAst] -and $_.Extent.Text.Contains("PSTypeName]'Plantoir.PathApi'")) -or
                ($_ -is [System.Management.Automation.Language.FunctionDefinitionAst] -and @('Get-PhysicalPath', 'Get-ScheduledDeployTaskNames', 'Get-ScheduledDeployScriptNames') -contains $_.Name) -or
                ($_ -is [System.Management.Automation.Language.AssignmentStatementAst] -and @('$WORKDIR_PHYSICAL', '$WORKDIR_ID') -contains $_.Left.Extent.Text)
            }
            Set-Location -LiteralPath $Folder
            . ([scriptblock]::Create((@($wanted | ForEach-Object { $_.Extent.Text }) -join [Environment]::NewLine)))
            "$launcher|id|$WORKDIR_ID"
            foreach ($n in @(Get-ScheduledDeployTaskNames 'ap calc' '2' $WORKDIR_ID)) { "$launcher|task|$n" }
            foreach ($n in @(Get-ScheduledDeployScriptNames 'ap calc' '2' $WORKDIR_ID)) { "$launcher|script|$n" }
        }
        """;
}
