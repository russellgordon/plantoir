using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-19 (the Windows copy of the mac's U4d-P1/P2 wiring and U4d-Q's
/// sweep rule): every preview the app starts names a new hidden report file
/// in the builds folder and passes <c>--report-preflight-changes &lt;file&gt;</c>;
/// a deploy's build never does; on the run's one report line the file is read
/// once, removed, and landed as the one preview step; only then are its
/// <c>console</c> sentences shown, each its own line; a changed file lands
/// and shows nothing; a file never read is removed at the run's end; the
/// sweep keeps a report file only while a run names it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PreviewReportFileTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string ConfigBefore = "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"section_numbers\":[1],\"num_sections\":1,\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}";
    private const string Sentence = "📆 Gave 1 class its date.";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-preview-report-file").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string BuildsRoot => Path.Combine(_root, "builds");
    private string ConfigFile => Path.Combine(_root, "courses", "ICS3U", "course_config.json");
    private static UndoStepMaker Maker => new("sheet", PreviewReportStep.ActionKey);

    // ---- Initializer -----------------------------------------------------------------

    public PreviewReportFileTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        Directory.CreateDirectory(BuildsRoot);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    private Course MakeCourse() => SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A report that adds a folder to <c>shared_folders</c>, with one console sentence.</summary>
    private byte[] AReport() => Encoding.UTF8.GetBytes(new JsonObject
    {
        ["config"] = new JsonObject
        {
            ["readSha"] = Sha(File.ReadAllBytes(ConfigFile)),
            ["members"] = new JsonObject
            {
                ["shared_folders"] = new JsonObject { ["before"] = new JsonArray("Concepts"), ["after"] = new JsonArray("Concepts", "Notes") },
            },
        },
        ["console"] = new JsonArray(Sentence),
    }.ToJsonString());

    private static string Line(byte[] report) => "PLANTOIR_PREFLIGHT_CHANGES: {\"sha256\": \"" + Sha(report) + "\"}";

    private PreflightReport NewReport(Course course, UndoForThisProcess list) =>
        PreflightReport.InBuildsFolder(BuildsRoot, course, Maker, list, list.Door());

    private int Steps() => WindowsActionsOnTheMacFixture.BeginKeys(ListFolder).Count;

    private static async Task EndTheRun(ScriptRunner runner, int run)
    {
        runner.FinishRunNumber(run, 0);
        await runner.WaitUntilFinished();
    }

    /// <summary>1. The app's previews carry the flag and a fresh path, as two arguments; a deploy's build never, its arguments as before.</summary>
    [Fact]
    public void TheAppsPreviewsCarryTheFlagAndADeploysBuildNever()
    {
        string folder = Path.Combine(_root, "folder");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"), Path.Combine(folder, "preview.ps1"));
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport first = NewReport(course, list);
        PreflightReport second = NewReport(course, list);
        try
        {
            Assert.NotEqual(first.FilePath, second.FilePath);
            string name = Path.GetFileName(first.FilePath);
            Assert.StartsWith(".preflight-changes-", name);
            Assert.EndsWith(".json", name);
            Assert.Equal(BuildsRoot, Path.GetDirectoryName(first.FilePath));

            Assert.Equal(new[] { "ICS3U", "1", "--port", "8081", "--report-preflight-changes", first.FilePath },
                         PreviewCommand.PreviewArguments("ICS3U", 1, 8081, first.FilePath));
            Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive", "--report-preflight-changes", first.FilePath },
                         PreviewCommand.BuildOnlyArguments(folder, "ICS3U", 1, forADeploy: false, nonInteractive: true, reportFile: first.FilePath));
            // A deploy's build: byte for byte as before, whatever it is handed.
            Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--non-interactive", "--for-deploy" },
                         PreviewCommand.BuildOnlyArguments(folder, "ICS3U", 1, forADeploy: true, nonInteractive: true, reportFile: first.FilePath));
            Assert.Equal(new[] { "ICS3U", "1", "--build-only", "--for-deploy" },
                         PreviewCommand.BuildOnlyArguments(folder, "ICS3U", 1, forADeploy: true, nonInteractive: false));
        }
        finally
        {
            first.Finish();
            second.Finish();
        }

        // The callers: the section window's two previews and the assistant's
        // three rebuilds pass it; the deploys never.
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        string window = File.ReadAllText(Path.Combine(root, "Plantoir", "Views", "SectionDetailView.xaml.cs"));
        int runs = 0;
        int at = window.IndexOf("_previewRunner.Run(\"preview.ps1\"", StringComparison.Ordinal);
        while (at >= 0)
        {
            int end = window.IndexOf(';', at);
            string call = window[at..end];
            Assert.Contains("PreviewCommand.PreviewArguments(", call);
            Assert.Contains("preflightReport: preflightReport", call);
            runs++;
            at = window.IndexOf("_previewRunner.Run(\"preview.ps1\"", end, StringComparison.Ordinal);
        }
        Assert.Equal(2, runs);
        string assistant = File.ReadAllText(Path.Combine(root, "Plantoir.Core", "Assist", "AssistWorkspace.cs"));
        Assert.Equal(3, CountOf(assistant, "await RunAPreviewBuild(course, section, progress, cancellation)"));
        Assert.Contains("forADeploy: false, nonInteractive: true,\n                                                  reportFile: report.FilePath", assistant.Replace("\r\n", "\n"));
        foreach (string file in new[] { Path.Combine(root, "Plantoir.Core", "Assist", "AssistWorkspace.cs"), Path.Combine(root, "Plantoir.Core", "Scripting", "MultiDestinationDeployRunner.cs") })
        {
            foreach (string line in File.ReadLines(file))
            {
                if (line.Contains("forADeploy: true", StringComparison.Ordinal))
                    Assert.DoesNotContain("report", line, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        int at = text.IndexOf(part, StringComparison.Ordinal);
        while (at >= 0)
        {
            count++;
            at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal);
        }
        return count;
    }

    /// <summary>2. preview.ps1 refuses the flag with no value (P1's sentence, exit 1) and hands both words to the build.</summary>
    [Fact]
    public void ThePreviewLauncherRefusesTheFlagWithNoValueAndPassesBothWords()
    {
        string launcher = Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1");
        var info = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = _root,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                     "[Console]::OutputEncoding = [Text.Encoding]::UTF8; & '" + launcher.Replace("'", "''") + "' ICS3U 1 --report-preflight-changes; exit $LASTEXITCODE" })
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(120_000), "preview.ps1 did not end");
        string said = output.Result + errors.Result;
        Assert.Equal(1, process.ExitCode);
        Assert.Contains("❌ --report-preflight-changes requires a value", said);

        string source = File.ReadAllText(launcher).Replace("\r\n", "\n");
        Assert.Contains("$argList += @(\"--report-preflight-changes\", $REPORT_PREFLIGHT_CHANGES)", source);
    }

    /// <summary>3. The line lands one step, the file is gone, and the sentence is shown after it, its own line, never inside the line still arriving.</summary>
    [Fact]
    public async Task TheLineLandsOneStepAndTheFileIsGoneAndTheSentenceIsItsOwnLine()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        byte[] bytes = AReport();
        File.WriteAllBytes(report.FilePath, bytes);
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput("Building ICS3U Section 1\r\n" + Line(bytes) + "\r\nServing on");

        Assert.Equal(1, Steps());
        Assert.False(File.Exists(report.FilePath), "read once and removed");
        Assert.Contains("\"Notes\"", File.ReadAllText(ConfigFile));
        runner.ReceiveOutput(" port 8081\r\n");
        Assert.Equal(new[] { "Building ICS3U Section 1", Sentence, "Serving on port 8081" }, runner.Transcript.Lines.ToArray());
        Assert.DoesNotContain("PLANTOIR_PREFLIGHT_CHANGES", runner.Transcript.DisplayText);
        await EndTheRun(runner, run);
        Assert.DoesNotContain(Path.GetFileName(report.FilePath), PreflightReport.NamesInUse());
    }

    /// <summary>4. A changed file lands nothing and shows nothing, and is removed.</summary>
    [Fact]
    public async Task AChangedFileLandsNothingAndShowsNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        byte[] bytes = AReport();
        File.WriteAllBytes(report.FilePath, bytes);
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput(Line(Encoding.UTF8.GetBytes("{}")) + "\r\nDone\r\n");

        Assert.Equal(0, Steps());
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.False(File.Exists(report.FilePath));
        Assert.Equal(new[] { "Done" }, runner.Transcript.Lines.ToArray());
        await EndTheRun(runner, run);
    }

    /// <summary>5. The line is handed once per run: a second line reads nothing, even a right one.</summary>
    [Fact]
    public async Task TheLineIsHandedOncePerRun()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        byte[] bytes = AReport();
        File.WriteAllBytes(report.FilePath, bytes);
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput(Line(Encoding.UTF8.GetBytes("{}")) + "\r\n");
        File.WriteAllBytes(report.FilePath, bytes);
        runner.ReceiveOutput(Line(bytes) + "\r\n");

        Assert.Equal(0, Steps());
        Assert.True(File.Exists(report.FilePath), "not read a second time");
        Assert.DoesNotContain(Sentence, runner.Transcript.DisplayText);
        await EndTheRun(runner, run);
    }

    /// <summary>6. A file never read is removed at the run's end, and its name is no longer in use.</summary>
    [Fact]
    public async Task AFileNeverReadIsRemovedAtTheRunsEnd()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        File.WriteAllBytes(report.FilePath, AReport());
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);
        runner.ReceiveOutput("Building\r\n");
        Assert.Contains(Path.GetFileName(report.FilePath), PreflightReport.NamesInUse());

        await EndTheRun(runner, run);

        Assert.False(File.Exists(report.FilePath));
        Assert.DoesNotContain(Path.GetFileName(report.FilePath), PreflightReport.NamesInUse());
        Assert.Equal(0, Steps());
    }

    /// <summary>
    /// 7. The sweep, by the contract's report-file cases
    /// (<c>keptDownloadsSurviveTheSweep</c>, those with
    /// <c>reportFilesInUse</c>): a named report file and its <c>.tmp-&lt;pid&gt;</c>
    /// stay, any other report file goes, and nothing else is touched (Windows
    /// has no sweep for missing courses, so the other entries are only
    /// checked to be left alone).
    /// </summary>
    [Fact]
    public void TheSweepKeepsANamedReportFileAndItsTemporaryAndRemovesAnyOther()
    {
        JsonNode rule = ContractLoader.LoadJson("shared-rules.json")["buildOutputLocation"]!["keptDownloadsSurviveTheSweep"]!;
        int read = 0;
        foreach (JsonNode? c in rule["cases"]!.AsArray())
        {
            if (c!["reportFilesInUse"] is not JsonArray inUseArray) continue;
            read++;
            string folder = Directory.CreateTempSubdirectory("plantoir-sweep-case").FullName;
            try
            {
                var entries = new List<string>();
                foreach (JsonNode? entry in c["entries"]!.AsArray()) entries.Add(entry!.GetValue<string>());
                var inUse = new List<string>();
                foreach (JsonNode? name in inUseArray) inUse.Add(name!.GetValue<string>());
                var kept = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonNode? name in c["kept"]!.AsArray()) kept.Add(name!.GetValue<string>());
                foreach (string entry in entries)
                {
                    if (entry.StartsWith(".preflight-changes-", StringComparison.Ordinal) || entry.EndsWith(".txt", StringComparison.Ordinal))
                        File.WriteAllText(Path.Combine(folder, entry), "{}");
                    else
                        Directory.CreateDirectory(Path.Combine(folder, entry));
                }

                BuildOutputLocation.DiscardLeftoverReportFiles(folder, inUse);

                foreach (string entry in entries)
                {
                    bool there = File.Exists(Path.Combine(folder, entry)) || Directory.Exists(Path.Combine(folder, entry));
                    bool isAReport = entry.StartsWith(".preflight-changes-", StringComparison.Ordinal);
                    Assert.True(isAReport ? there == kept.Contains(entry) : there, $"{c["name"]}: {entry}");
                }
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        Assert.Equal(2, read);
    }

    /// <summary>8. Naming a new report sweeps: a leftover goes, a report a run still names stays.</summary>
    [Fact]
    public void NamingANewReportSweepsTheLeftoversAndKeepsTheOnesInUse()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport running = NewReport(course, list);
        File.WriteAllBytes(running.FilePath, AReport());
        File.WriteAllBytes(running.FilePath + ".tmp-12", AReport());
        string leftover = Path.Combine(BuildsRoot, ".preflight-changes-left.json");
        File.WriteAllText(leftover, "{}");
        File.WriteAllText(leftover + ".tmp-34", "{}");
        string other = Path.Combine(BuildsRoot, "working-folder.txt");
        File.WriteAllText(other, "x");

        PreflightReport next = NewReport(course, list);
        try
        {
            Assert.True(File.Exists(running.FilePath));
            Assert.True(File.Exists(running.FilePath + ".tmp-12"));
            Assert.False(File.Exists(leftover));
            Assert.False(File.Exists(leftover + ".tmp-34"));
            Assert.True(File.Exists(other));
        }
        finally
        {
            running.Finish();
            next.Finish();
        }
    }

    /// <summary>9. An assistant's rebuild passes its report file and lands what the build reported as one step; the file is gone.</summary>
    [Fact]
    public async Task AnAssistantsRebuildLandsTheReportAsOneStep()
    {
        MakeCourse();
        // A working folder: its launcher, which takes the flag.
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"), Path.Combine(_root, "preview.ps1"));
        UndoForThisProcess list = List();
        var launcher = new ReportingLauncher(this);
        var workspace = new AssistWorkspace(_root, launcher) { Surface = AssistSurface.LocalWindow, UndoList = list };

        AssistResult result;
        try
        {
            result = await workspace.RebuildPreview("ICS3U", 1);
        }
        finally
        {
            // The real builds folder of this temporary working folder.
            try { Directory.Delete(BuildOutputLocation.BuildsRootFor(_root), recursive: true); } catch { }
        }

        Assert.True(result.Succeeded, result.Message);
        Assert.NotNull(launcher.ReportFile);
        Assert.False(File.Exists(launcher.ReportFile));
        Assert.Equal(1, Steps());
        Assert.Contains("\"Notes\"", File.ReadAllText(ConfigFile));
    }

    /// <summary>A build that writes the report file the arguments name and prints its line.</summary>
    private sealed class ReportingLauncher(PreviewReportFileTests owner) : ILauncherRunner
    {
        public string? ReportFile { get; private set; }

        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation)
        {
            int at = -1;
            for (int i = 0; i < arguments.Count; i++)
            {
                if (arguments[i] == "--report-preflight-changes") at = i;
            }
            if (at < 0) return Task.FromResult(new LaunchOutcome(true, "Done."));
            ReportFile = arguments[at + 1];
            byte[] bytes = owner.AReport();
            Directory.CreateDirectory(Path.GetDirectoryName(ReportFile)!);
            File.WriteAllBytes(ReportFile, bytes);
            return Task.FromResult(new LaunchOutcome(true, "Done.", PreflightChangesLine: Line(bytes)));
        }
    }
}
