using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Runs the GENERATED wrapper, rather than reading it.
///
/// <para>Everything else about the scheduled path is asserted against the
/// script's text, and text assertions cannot see the failure that matters:
/// <c>preview.ps1</c> sets <c>$ErrorActionPreference = 'Stop'</c>, and in
/// Windows PowerShell 5.1 merging a native command's stderr into the pipeline
/// turns the first stderr LINE into a terminating error that propagates out of
/// the callee and kills its caller. A wrapper that captured output through a
/// pipeline therefore died at the first byte of npm's noise: no exit code, no
/// scan, no deploy, nothing said — and every text assertion still passed.</para>
///
/// <para>These tests are skipped where PowerShell is not present, so the suite
/// still runs on a machine without it.</para>
///
/// <para><b>Serialised with the rest of the process-wide and machine-wide
/// state, for two reasons rather than one.</b> The record these tests write and
/// read lives in the real
/// <c>%LOCALAPPDATA%\Plantoir\scheduled\folder-problems</c> under ICS3U section
/// 1 — <c>$healthDir</c> resolves <c>$env:LOCALAPPDATA</c> inside the wrapper at
/// RUN time, so no substitution can move it — and
/// <see cref="ScheduledPublishOutcomeTests"/> runs wrappers for the same course
/// and section whose stub build finds nothing, which DELETES that record. That
/// is the flake seen on 2026-09-18: <c>Assert.Single</c> on an empty list in
/// <c>AWorkingFolderWithSpacesInItsNameStillBuilds</c>, green alone and on
/// re-run. And <c>Take</c> leaves <c>folder problem found</c> on the activity
/// trail, whose path is process-wide: the classes that REDIRECT it are all in
/// this collection, so a class writing trail lines from outside it can land
/// them in another class's scratch trail while that class is asserting on what
/// is in it.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public class ScheduledWrapperRunTests : IDisposable
{
    private readonly string _root;

    public ScheduledWrapperRunTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"plantoir-wraprun-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        // The FOLDER-PROBLEM record, which the wrapper writes into the real
        // %LOCALAPPDATA% and this class cannot substitute away.
        //
        // The outcome record is redirected (see RunWrapper), but $healthDir and
        // $pendingDir resolve $env:LOCALAPPDATA at RUN time rather than being
        // baked, so the stub launcher's PLANTOIR_HEALTH: line really does land
        // in the teacher's own scheduled\folder-problems. It came out empty
        // only because one test in this class happens to call Take afterwards
        // and two others do not — so whether the machine is left clean depended
        // on which tests ran and in what order, which is not something to leave
        // to luck. Found by review 2026-09-09.
        try { ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder()); } catch { }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static bool PowerShellIsAvailable =>
        OperatingSystem.IsWindows() && File.Exists(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe"));

    /// <summary>
    /// A stand-in for <c>preview.ps1</c> that behaves the way the real one
    /// does where it matters: the same error preference, a native command
    /// writing to stderr (npm and node both do), a finding on stdout, and a
    /// non-zero exit — the missing-front-page case.
    /// </summary>
    private const string LauncherStub = """
        $ErrorActionPreference = 'Stop'
        Write-Host "building..."
        & cmd.exe /c "echo npm noise on stderr 1>&2"
        Write-Host "PLANTOIR_HEALTH: {""name"": ""sectionIndexMissing"", ""sentence"": ""S"", ""detail"": ""D"", ""fixable"": true, ""course"": ""ICS3U"", ""section"": 1}"
        Write-Host "Nothing to publish."
        exit 1
        """;

    /// <summary>The task name of the most recent <see cref="RunWrapper"/>, which the capture files are named after.</summary>
    private string _lastTaskName = "";

    /// <summary>The file the most recent <see cref="RunWrapper"/> handed its legs to the run in (#1071 D6a2).</summary>
    private string _lastLegsPath = "";

    /// <summary>The legs file's lines without the fingerprint's (the VM may or may not have a runtime to take it with).</summary>
    private List<string> LegLines()
    {
        var lines = new List<string>();
        foreach (string line in File.ReadAllLines(_lastLegsPath))
        {
            if (!line.StartsWith(ScheduledRunLegs.FingerprintKey + "\t", StringComparison.Ordinal)) lines.Add(line);
        }
        return lines;
    }

    /// <summary>The working folder a run is given — its records are filed under its id (#309).</summary>
    private string WorkFolder(string? name = null) => Path.Combine(_root, name ?? "work with spaces");

    private (int ExitCode, string Output) RunWrapper(string launcherBody, string? workFolderName = null,
                                                     string deployBody = "Write-Host 'DEPLOY RAN'\nexit 0",
                                                     string destinationType = "local_folder",
                                                     IReadOnlyDictionary<string, string>? environment = null,
                                                     string? destinationPath = null,
                                                     IReadOnlyList<string?>? keptPlaces = null,
                                                     string? buildReportPath = null,
                                                     string? taskName = null)
    {
        // "work with spaces" by DEFAULT, deliberately. Every fixture here used
        // a space-free temp path at first, and that hid a real defect: the
        // launcher was handed to Start-Process as an argument ARRAY, which
        // quotes nothing, so a path with a space in it was split and the build
        // never ran. Russell's own working folder is called "scheduled deploy
        // test". A fixture that cannot reproduce the machine is not a fixture.
        string work = Path.Combine(_root, workFolderName ?? "work with spaces");
        Directory.CreateDirectory(work);
        File.WriteAllText(Path.Combine(work, "preview.ps1"), launcherBody);
        File.WriteAllText(Path.Combine(work, "deploy.ps1"), deployBody);

        _lastTaskName = taskName ?? $"Plantoir-wraprun-{Guid.NewGuid():N}";
        _lastLegsPath = Path.Combine(_root, _lastTaskName + ".legs");
        string? script = TaskScheduling.WriteWrapperScript(
            _lastTaskName, work, Path.Combine(work, "deploy.ps1"),
            "ICS3U", 1, Path.Combine(work, "courses", "ICS3U"),
            Array.Empty<string>(),
            new[] { new CourseConfiguration.DeployDestination(destinationType, destinationPath ?? _root) },
            "", _lastLegsPath, keptPlaces ?? [], buildReportPath);
        Assert.NotNull(script);
        // The file the PRODUCT wrote carries the byte order mark (#1112; the
        // review's L1): the copy below is written again, so it cannot show it.
        byte[] written = File.ReadAllBytes(script!);
        Assert.True(written.Length >= 3 && written[0] == 0xEF && written[1] == 0xBB && written[2] == 0xBF,
                    "the wrapper the product wrote starts with a UTF-8 byte order mark");

        string runnable = Path.Combine(_root, Path.GetFileName(script!));

        // Started the way the product starts it (#702): ScheduledRun's own
        // start info, environment included, with only the output captured.
        var info = environment is null
            ? ScheduledRun.WrapperStartInfo(runnable)
            : ScheduledRun.WrapperStartInfo(runnable, environment);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        // #179: the wrapper's $healthDir and $pendingDir follow this in the CHILD only.
        info.Environment[TaskScheduling.TestStateDirVariable] = AppDataRoot.Current;
        // The wrapper is RUN, so it writes wherever it was told to write — and
        // WriteWrapperScript bakes AppDataRoot's real path in, which in a test
        // process is the teacher's own %LOCALAPPDATA%\Plantoir. Before the
        // scheduled outcome record existed this was harmless here, because the
        // wrapper only wrote one on exit 3 and nothing in this class produces
        // one. It now writes a record on EVERY path, so an unsubstituted run
        // leaves "succeeded / <a temp folder> / ICS3U / 1" in the teacher's
        // state — and the next time Plantoir opens, the startup sweep puts a
        // trail line about a publish that never happened in front of them and
        // ICS3U section 1 shows a green notice saying last night went out.
        //
        // Substituting the one baked literal is what ScheduledPublishOutcomeTests
        // does and for the same reason. AppDataRoot.RedirectTo is NOT the
        // answer: it is process-wide with no way back, so it would point every
        // later test in this process at a scratch folder.
        File.WriteAllText(runnable,
            File.ReadAllText(script!).Replace(ScheduledPublishOutcome.Directory(), _root), TaskScheduling.WrapperEncoding);

        using var process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(120_000);
        try { File.Delete(script!); } catch { }
        return (process.ExitCode, output);
    }

    /// <summary>
    /// #860 (the #786 ruling: "The point of a log is to be able to see what
    /// happened after something occurred"): what a scheduled deploy's build and
    /// deploy printed, both streams, is kept in one log for the schedule, and
    /// the next run is added after it. The text is the launchers' own bytes.
    /// </summary>
    [Fact]
    public void WhatEachRunPrintedIsKeptInTheSchedulesLog()
    {
        if (!PowerShellIsAvailable) return;
        string task = $"Plantoir-wraprun-{Guid.NewGuid():N}";
        string log = Path.Combine(AppDataRoot.Current, "Logs", task + ".log");
        try
        {
            var (first, output) = RunWrapper("Write-Host 'SITE BUILT'\nexit 0", taskName: task,
                deployBody: "[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)\nWrite-Host ('CAF' + [char]0xE9 + ' WENT OUT')\nexit 0");
            Assert.True(first == 0, output);
            Assert.True(File.Exists(log), "no log was kept at " + log);
            var (second, _) = RunWrapper(LauncherStub, taskName: task);
            Assert.Equal(1, second);

            string kept = File.ReadAllText(log, new System.Text.UTF8Encoding(false));
            int built = kept.IndexOf("SITE BUILT", StringComparison.Ordinal);
            int deployed = kept.IndexOf("CAF\u00e9 WENT OUT", StringComparison.Ordinal);
            int stopped = kept.IndexOf("Nothing to publish.", StringComparison.Ordinal);
            int complained = kept.IndexOf("npm noise on stderr", StringComparison.Ordinal);
            Assert.True(built >= 0 && deployed > built && stopped > deployed && complained > stopped, kept);
            Assert.Contains("ICS3U/1, build, exit 0 ====", kept);
            Assert.Contains("ICS3U/1, build, exit 1 ====", kept);
        }
        finally { try { File.Delete(log); } catch { } }
    }

    [Fact]
    public void ABuildThatWritesToStderrDoesNotKillTheWrapper()
    {
        if (!PowerShellIsAvailable) return;

        var (_, output) = RunWrapper(LauncherStub);

        // The wrapper's own words, printed AFTER the build and its scan. If a
        // terminating NativeCommandError propagated out of the launcher, the
        // wrapper never reaches this line and the overnight run publishes
        // nothing while saying nothing.
        Assert.Contains("Could not build this section", output);
        Assert.DoesNotContain("NativeCommandError", output);
    }

    [Fact]
    public void AFailingBuildStillLeavesItsFindingsBehind()
    {
        if (!PowerShellIsAvailable) return;

        // The record for the stub's course lives in the real per-user
        // location, so take it the way the app does and put nothing back.
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());

        RunWrapper(LauncherStub);
        var found = ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());

        // The whole point of scanning before the failure guard: this build
        // FAILED, and the finding is the reason it failed.
        Assert.Single(found);
        Assert.Equal("sectionIndexMissing", found[0].Name);
    }

    [Fact]
    public void AFolderTheBuildCouldNotOpenIsTheRecordsFifthLineAndIsSaid()
    {
        if (!PowerShellIsAvailable) return;
        // The accent is made in the script, so the file's own encoding plays no part.
        const string stub = """
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()
            Write-Host "building..."
            Write-Host ('PLANTOIR_FOLDER_NOT_OPENED: {"for": "deploy", "course": "ICS3U", "section": 1, "folder": "Handouts/M' + [char]0xE9 + 'dias"}')
            exit 1
            """;

        var (exitCode, output) = RunWrapper(stub);

        Assert.NotEqual(0, exitCode);
        Assert.DoesNotContain("DEPLOY RAN", output);
        ScheduledPublishOutcome.Result? result = ScheduledPublishOutcome.ReadFrom(_root, "ICS3U", 1, WorkFolder());
        Assert.Equal(ScheduledPublishOutcome.Kind.BuildDidNotFinish, result?.Outcome);
        Assert.Equal("Handouts/Médias", result!.FolderNotOpened?.Folder);
        Assert.StartsWith("ICS3U Section 1 was not deployed. Plantoir could not open the folder “Médias”, so the website was left as it was. ",
            ScheduledPublishOutcome.Sentence("ICS3U", 1, result));

        // A later run that fails another way does not keep the folder.
        RunWrapper("Write-Host 'broken'\nexit 1");
        result = ScheduledPublishOutcome.ReadFrom(_root, "ICS3U", 1, WorkFolder());
        Assert.Equal(ScheduledPublishOutcome.Kind.BuildDidNotFinish, result?.Outcome);
        Assert.Null(result!.FolderNotOpened);
    }

    [Fact]
    public void AFailedBuildPublishesNothing()
    {
        if (!PowerShellIsAvailable) return;

        var (exitCode, output) = RunWrapper(LauncherStub);

        Assert.Equal(1, exitCode);
        Assert.DoesNotContain("DEPLOY RAN", output);
    }

    /// <summary>
    /// #395: an overnight Cloudflare publish whose project had to be made
    /// again leaves 'cloudflare project made again' on the trail, read from
    /// the captured deploy leg into the section's record. The exit code still
    /// decides the outcome (the leg runs captured, not plainly).
    /// </summary>
    [Fact]
    public void ACloudflareProjectRemadeOvernightReachesTheTrail()
    {
        if (!PowerShellIsAvailable) return;
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
        string trail = Path.Combine(_root, "trail.txt");
        Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            var (exitCode, output) = RunWrapper("Write-Host 'Static build complete.'\nexit 0",
                deployBody: "Write-Host 'Made the project again.'\n" +
                            "Write-Host 'PLANTOIR_CLOUDFLARE_REMADE: ICS3U/1 ics3u-s1-2026 ics3u-s1-2026-x7.pages.dev'\n" +
                            "Write-Host 'DEPLOY RAN'\nexit 0",
                destinationType: "cloudflare_pages");
            Assert.Equal(0, exitCode);
            ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
            Assert.Contains("ICS3U/1 \u00b7 the Cloudflare project ics3u-s1-2026 was not in this Cloudflare account, so it was made again; " +
                            "the website is now at ics3u-s1-2026-x7.pages.dev", File.ReadAllText(trail));
        }
        finally { Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
    }

    /// <summary>#921: the end date a deploy that ran by itself read reaches the app the next time it looks.</summary>
    [Theory]
    [InlineData("cloudflare", "cloudflare_pages")]
    [InlineData("github", "github_pages")]   // #1275
    public void ALegsTokenEndDateIsKept(string service, string destinationType)
    {
        if (!PowerShellIsAvailable) return;
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
        var settingsBefore = Plantoir.Core.Models.AppSettings.Current;
        string? pathBefore = Plantoir.Core.Models.AppSettings.PathOverride;
        Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "trail.txt"));
        try
        {
            Plantoir.Core.Models.AppSettings.PathOverride = Path.Combine(_root, "settings.json");
            Plantoir.Core.Models.AppSettings.Current = new Plantoir.Core.Models.AppSettings();
            var (exitCode, _) = RunWrapper("Write-Host 'Static build complete.'\nexit 0",
                deployBody: $"Write-Host 'PLANTOIR_TOKEN_ENDS: {service} 2027-07-01T00:00:00Z'\nWrite-Host 'DEPLOY RAN'\nexit 0",
                destinationType: destinationType);
            Assert.Equal(0, exitCode);
            ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
            var kept = Plantoir.Core.Models.AppSettings.Current;
            Assert.Equal("2027-07-01T00:00:00Z", service == "github" ? kept.GitHubTokenEndsOn : kept.CloudflareTokenEndsOn);
        }
        finally
        {
            Plantoir.Core.Models.AppSettings.Current = settingsBefore;
            Plantoir.Core.Models.AppSettings.PathOverride = pathBefore;
            Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        }
    }

    [Fact]
    public void ACloudflareLegThatFailsIsStillRecordedAsAFailure()
    {
        if (!PowerShellIsAvailable) return;
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
        RunWrapper("Write-Host 'Static build complete.'\nexit 0",
            deployBody: "Write-Host 'nope'\nexit 1", destinationType: "cloudflare_pages");

        var outcome = ScheduledPublishOutcome.ReadFrom(_root, "ICS3U", 1, WorkFolder());
        Assert.NotNull(outcome);
        Assert.Equal(ScheduledPublishOutcome.Kind.DidNotFinish, outcome!.Outcome);
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    [Fact]
    public void AGoodBuildDeploysAndLeavesNoRecord()
    {
        if (!PowerShellIsAvailable) return;

        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());

        var (exitCode, output) = RunWrapper("""
            $ErrorActionPreference = 'Stop'
            Write-Host "building..."
            & cmd.exe /c "echo npm noise on stderr 1>&2"
            Write-Host "Static build complete."
            exit 0
            """);

        Assert.True(exitCode == 0, output);
        // The leg is captured now (#1071 D6a2): its exit code reaches the run's file.
        Assert.Equal(new[] { "leg\t0\t0" }, LegLines());
        // A clean run clears anything an earlier one left.
        Assert.Empty(ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder()));
    }

    /// <summary>
    /// #1071 D6a2: a Netlify leg is captured as the Cloudflare leg is, and
    /// the line it printed about what it replaced reaches the run's file
    /// after its leg line, so the run can make the step's website op.
    /// </summary>
    [Fact]
    public void ANetlifyLegsReplacedLineReachesTheRunsFile()
    {
        if (!PowerShellIsAvailable) return;
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
        const string replaced = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\",\"before\":\"d-old\",\"after\":\"d-new\"}";

        var (exitCode, output) = RunWrapper("Write-Host 'Static build complete.'\nexit 0",
            deployBody: "Write-Host 'DEPLOY RAN'\nWrite-Host '" + replaced + "'\nexit 0",
            destinationType: "netlify");

        Assert.True(exitCode == 0, output);
        Assert.Equal(new[] { "leg\t0\t0", replaced }, LegLines());
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    /// <summary>
    /// A folder leg's path reaches deploy.ps1 exactly as it was saved (#1071,
    /// the review of D6a2, M1). Each leg's arguments used to be wrapped in
    /// quotes with nothing escaped, so a path ending in a backslash (a drive
    /// root such as <c>E:\</c>, or <c>C:\Sites\pub one\</c>) escaped its own
    /// closing quote and the leg failed every night: the #749 fault that
    /// <see cref="ScriptRunner.QuotedArgument"/> already answers.
    /// </summary>
    [Theory]
    [InlineData("pub\\")]
    [InlineData("pub one")]
    [InlineData("pub one\\")]
    [InlineData("Mr O’Brien’s ‘pub’ it's café `$x; a&b\\")]
    public void AFolderLegsPathReachesTheLauncherAsItWasSaved(string folderName)
    {
        if (!PowerShellIsAvailable) return;
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
        string saved = Path.Combine(_root, folderName);
        string received = Path.Combine(_root, "received-" + Guid.NewGuid().ToString("N") + ".txt");
        string deployBody =
            "$at = [array]::IndexOf($args, '--to-folder')\n" +
            "Set-Content -LiteralPath '" + received.Replace("'", "''") + "' -Value @($args.Count, $args[$at + 1]) -Encoding utf8\n" +
            "exit 0";

        var (exitCode, output) = RunWrapper("Write-Host 'Static build complete.'\nexit 0",
            deployBody: deployBody, destinationPath: saved);

        Assert.True(exitCode == 0, output);
        string[] lines = File.ReadAllLines(received);
        Assert.Equal(new[] { "5", saved }, lines);
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    /// <summary>
    /// A working folder whose name holds a curly apostrophe still builds and
    /// deploys overnight (#1112). PowerShell reads ’ and ‘ as single-quote
    /// marks, so a name quoted by doubling only the plain apostrophe ended
    /// its string early and the wrapper did not parse.
    /// </summary>
    [Fact]
    public void AWorkingFolderNamedWithACurlyApostropheStillDeploys()
    {
        if (!PowerShellIsAvailable) return;
        const string name = "Mr O’Brien’s ‘work’ it's café `$x; a&b";
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder(name));

        var (exitCode, output) = RunWrapper("Write-Host 'Static build complete.'\nexit 0", name);

        Assert.True(exitCode == 0, output);
        Assert.Equal(new[] { "leg\t0\t0" }, LegLines());
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder(name));
    }

    /// <summary>
    /// (The D6b review's L2) A kept place and a report file, both under the
    /// working folder "work with spaces", reach the deploy and the build of a
    /// real run of the wrapper as themselves.
    /// </summary>
    [Fact]
    public void AKeptPlaceAndAReportFileReachTheDeployAndTheBuild()
    {
        if (!PowerShellIsAvailable) return;
        string work = WorkFolder();
        string kept = Path.Combine(work, ".plantoir-undo-held", "deploy-k");
        string reportFile = Path.Combine(work, "builds", "run.report.json");
        string buildReceived = Path.Combine(_root, "build-args.txt");
        string deployReceived = Path.Combine(_root, "deploy-args.txt");
        string SaveArgs(string place) =>
            "Set-Content -LiteralPath '" + place.Replace("'", "''") + "' -Value $args -Encoding utf8\n";

        var (exitCode, output) = RunWrapper(SaveArgs(buildReceived) + "Write-Host 'Static build complete.'\nexit 0",
            deployBody: SaveArgs(deployReceived) + "Write-Host 'DEPLOY RAN'\nexit 0",
            keptPlaces: [kept], buildReportPath: reportFile);

        Assert.True(exitCode == 0, output);
        string[] buildArgs = File.ReadAllLines(buildReceived);
        int reportAt = Array.IndexOf(buildArgs, "--report-preflight-changes");
        Assert.True(reportAt >= 0 && reportAt + 1 < buildArgs.Length, string.Join(" | ", buildArgs));
        Assert.Equal(reportFile, buildArgs[reportAt + 1]);
        string[] deployArgs = File.ReadAllLines(deployReceived);
        int keptAt = Array.IndexOf(deployArgs, "--keep-replaced-in");
        Assert.True(keptAt >= 0 && keptAt + 1 < deployArgs.Length, string.Join(" | ", deployArgs));
        Assert.Equal(kept, deployArgs[keptAt + 1]);
        // #1097: the leg is given the run's one report file too, for a rebuild it makes for itself.
        int legsReportAt = Array.IndexOf(deployArgs, "--report-preflight-changes");
        Assert.True(legsReportAt >= 0 && legsReportAt + 1 < deployArgs.Length, string.Join(" | ", deployArgs));
        Assert.Equal(reportFile, deployArgs[legsReportAt + 1]);
        ScheduledHealthFindings.Take("ICS3U", 1, work);
    }

    /// <summary>
    /// (#1097) A leg that builds the site again for itself prints a report
    /// line of its own: it is handed to the run after the build's, so the
    /// newest stands, and the leg's replaced line is still the leg's. Its
    /// dated line joins the section's record only when the build has not
    /// already put the same line there.
    /// </summary>
    [Fact]
    public void ALegsOwnReportLineIsHandedOverAfterTheBuilds()
    {
        if (!PowerShellIsAvailable) return;
        const string sameDated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"class_pages\": 1}";
        const string newDated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"class_pages\": 2}";
        const string siteFiles = "PLANTOIR_SITE_FILES: {\"course\":\"ICS3U\",\"section\":1,\"mode\":\"deploy\",\"leftOff\":3,\"changed\":true}";
        const string downloaded = "PLANTOIR_DOWNLOADED: {\"kind\":\"phet\",\"course\":\"ICS3U\",\"section\":1,\"downloaded\":1,\"bytes\":3170537,\"seconds\":0.4}";
        const string keptByUndo = "PLANTOIR_KEPT_BY_UNDO: {\"course\": \"ICS3U\", \"section\": 1, \"count\": 2}";
        const string diagrams = "PLANTOIR_DIAGRAMS: {\"course\": \"ICS3U\", \"section\": 1, \"what\": \"notCopied\", \"reason\": \"No space left on device\"}";
        string buildsLine = "PLANTOIR_PREFLIGHT_CHANGES: {\"sha256\": \"" + new string('a', 64) + "\"}";
        string legsLine = "PLANTOIR_PREFLIGHT_CHANGES: {\"sha256\": \"" + new string('b', 64) + "\"}";
        const string replaced = "PLANTOIR_DEPLOY_REPLACED: {\"destination\": \"netlify\", \"site\": \"s\", \"version\": \"v2\", \"before\": \"v1\"}";

        var (exitCode, output) = RunWrapper($"Write-Host '{sameDated}'\nWrite-Host '{buildsLine}'\nexit 0",
            deployBody: $"Write-Host '{sameDated}'\nWrite-Host '{newDated}'\nWrite-Host '{downloaded}'\nWrite-Host '{siteFiles}'\nWrite-Host '{keptByUndo}'\nWrite-Host '{diagrams}'\nWrite-Host '{legsLine}'\nWrite-Host '{replaced}'\nexit 0",
            destinationType: "netlify", destinationPath: "", buildReportPath: Path.Combine(_root, "run.report.json"));

        Assert.True(exitCode == 0, output);
        ScheduledRunLegs.HandedOver read = ScheduledRunLegs.Read(_lastLegsPath,
            new[] { new CourseConfiguration.DeployDestination("netlify", "") }, [null], WorkFolder(), 1);
        Assert.Equal(legsLine, read.ReportLine);
        Assert.Equal(replaced, Assert.Single(read.Legs).ReplacedLine);
        string record = File.ReadAllText(Path.Combine(AppDataRoot.Current, "scheduled", "folder-problems",
            TaskScheduling.HealthRecordName("ICS3U", 1, WorkFolder())));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(record, System.Text.RegularExpressions.Regex.Escape(sameDated)));
        Assert.Contains(newDated, record, StringComparison.Ordinal);
        Assert.Contains(siteFiles, record, StringComparison.Ordinal);   // #1157
        Assert.Contains(downloaded, record, StringComparison.Ordinal);   // #936
        Assert.Contains(keptByUndo, record, StringComparison.Ordinal);   // #1068
        Assert.Contains(diagrams, record, StringComparison.Ordinal);   // #566
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    /// <summary>
    /// Every character a name can hold reaches the script as itself and is
    /// never run as code (#1112): the value is read back from a script that
    /// <see cref="TaskScheduling.PsQuote"/> quoted, written the way the
    /// wrapper is written.
    /// </summary>
    [Theory]
    [InlineData("O’Brien")]
    [InlineData("‘pub’")]
    [InlineData("‚a‛b")]
    [InlineData("it's")]
    [InlineData("say \"hi\" `$x $(exit 7); a&b | c")]
    [InlineData("café à l’école\\")]
    [InlineData("’; exit 7; ’")]
    public void AQuotedValueReachesTheScriptAsTheSameCharacters(string value)
    {
        if (!PowerShellIsAvailable) return;
        string received = Path.Combine(_root, "received-" + Guid.NewGuid().ToString("N") + ".txt");
        string probe = Path.Combine(_root, "probe-" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(probe,
            "[IO.File]::WriteAllText(" + TaskScheduling.PsQuote(received) + ", " + TaskScheduling.PsQuote(value) + ", [Text.UTF8Encoding]::new($false))\r\nexit 0\r\n",
            TaskScheduling.WrapperEncoding);

        var info = ScheduledRun.WrapperStartInfo(probe);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        using var process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(60_000);

        Assert.True(process.ExitCode == 0, output);
        Assert.Equal(value, File.ReadAllText(received, new System.Text.UTF8Encoding(false)));
    }

    [Fact]
    public void AWorkingFolderWithSpacesInItsNameStillBuilds()
    {
        if (!PowerShellIsAvailable) return;

        // The defect this was written for: Start-Process joins an argument
        // ARRAY with spaces and quotes nothing, so the launcher's path was
        // split and powershell.exe answered "Processing -File 'C:\...\work'
        // failed because the file does not have a '.ps1' extension" — exit
        // -196608, no build, no findings, no deploy, every night, silently.
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder("a folder with spaces"));

        var (exitCode, output) = RunWrapper(LauncherStub, "a folder with spaces");

        Assert.DoesNotContain("does not have a '.ps1' extension", output);
        Assert.Equal(1, exitCode);                       // the stub's own code, not a launch failure
        Assert.Single(ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder("a folder with spaces")));
    }

    [Fact]
    public void TheCaptureFilesAreNotLeftBehind()
    {
        if (!PowerShellIsAvailable) return;

        RunWrapper(LauncherStub);

        // Scoped to THIS run's own capture files, by the task name they are
        // named after. The directory is a real per-user one shared with every
        // other scheduled task on the machine, and asserting it is empty
        // wholesale fails on somebody else's litter — which it did, on debris
        // from a hand-run diagnostic.
        string dir = ScheduledHealthFindings.Directory();
        Assert.Empty(Directory.Exists(dir)
            ? Directory.GetFiles(dir, _lastTaskName + "*")
            : Array.Empty<string>());
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    // ---- #702: the launchers run on the registering app's runtime -----------

    /// <summary>
    /// Run for real: the build and the deploy leg the wrapper starts with
    /// <c>Start-Process</c> both see the <c>PLANTOIR_RUNTIME</c> the wrapper
    /// was started with, not the installed copy's fallback. The runtime is a
    /// folder name no machine has, so the value cannot have come from
    /// anywhere else; it carries no <c>python.exe</c>, so the fingerprint step
    /// is skipped and nothing real runs.
    /// </summary>
    [Fact]
    public void TheBuildAndTheDeployRunOnTheRuntimeTheWrapperWasHanded()
    {
        if (!PowerShellIsAvailable) return;
        string seen = Path.Combine(_root, "seen runtime.txt");
        string runtime = Path.Combine(_root, $"the registering app {Guid.NewGuid():N}", "runtime");
        string record = $"Add-Content -LiteralPath '{seen}' -Value";

        var (exitCode, output) = RunWrapper(
            $"{record} ('build ' + $env:PLANTOIR_RUNTIME)\nWrite-Host 'Static build complete.'\nexit 0",
            deployBody: $"{record} ('deploy ' + $env:PLANTOIR_RUNTIME)\nWrite-Host 'DEPLOY RAN'\nexit 0",
            environment: Plantoir.Core.Scripting.LauncherEnvironment.Variables(
                runtime, Plantoir.Core.Scripting.ActivityTrail.CurrentLogDirectory));

        Assert.True(exitCode == 0, output);
        Assert.Equal(new[] { "build " + runtime, "deploy " + runtime }, File.ReadAllLines(seen));
        ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder());
    }

    // ---- #179: the wrapper's run-time folders stay out of the real state ---

    /// <summary>What a TEACHER's wrapper runs when the test variable is absent:
    /// the same LOCALAPPDATA folder as before #179.</summary>
    [Fact]
    public void WithoutTheTestVariableTheWrapperWritesWhereItAlwaysDid()
    {
        string expression = TaskScheduling.StateDirExpression(Path.Combine("scheduled", "folder-problems"));
        Assert.Contains("else { Join-Path $env:LOCALAPPDATA 'Plantoir" + Path.DirectorySeparatorChar + "scheduled" + Path.DirectorySeparatorChar + "folder-problems' }", expression);
        Assert.Contains("$env:TEMP", expression);
    }

    /// <summary>Run for real with the variable set: the run's folder-problem
    /// record lands in this test's scratch folder, and the teacher's real
    /// scheduled\folder-problems gains nothing named after this task.</summary>
    [Fact]
    public void ARunUnderTheSuiteLeavesTheRealFolderProblemsFolderAlone()
    {
        if (!PowerShellIsAvailable) return;
        string real = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "scheduled", "folder-problems");

        string record = TaskScheduling.HealthRecordName("ICS3U", 1, WorkFolder());
        var before = Directory.Exists(real) ? Directory.GetFiles(real).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>();

        RunWrapper(LauncherStub);

        string[] leaked = (Directory.Exists(real) ? Directory.GetFiles(real) : Array.Empty<string>())
            .Where(f => !before.Contains(f))
            .Where(f => Path.GetFileName(f).Contains(record, StringComparison.OrdinalIgnoreCase)
                     || Path.GetFileName(f).StartsWith(_lastTaskName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.True(leaked.Length == 0, "The wrapper wrote into the teacher's real folder: " + string.Join(", ", leaked));
        Assert.True(ScheduledHealthFindings.Take("ICS3U", 1, WorkFolder()).Count > 0,
            "The run left no finding where the app (redirected) reads it, so this test proved nothing.");
    }
}
