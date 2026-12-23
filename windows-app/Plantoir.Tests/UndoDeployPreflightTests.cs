using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D2c (the mac's <c>UndoDeployPreflightTests</c>, D3b): the build
/// before a deploy from the Deploy button or the assistant window passes
/// <c>--report-preflight-changes</c> and writes nothing itself; its report
/// is held and planned LAST into the deploy's one step. A page or the
/// settings changed since the build drops the report's part (one
/// <c>action met an error</c> line) and the deploy is still a step. No leg
/// succeeded: nothing lands. An outside assistant's build passes no report.
/// No test reaches a host: the legs are records, their lines written here.
/// </summary>
// Process-wide: the activity trail's path (SharedActivityState, CLAUDE.md "Tests").
[Collection(SharedActivityState.Name)]
public sealed class UndoDeployPreflightTests : IDisposable
{
    // MARK: - Stored properties

    private const string ConfigBefore = "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"section_numbers\":[1],\"num_sections\":1,\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}";
    private const string ClassPageBefore = "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n";
    private const string NetlifyLine = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"d-old\",\"beforeCreated\":\"2026-12-01T10:00:00Z\",\"after\":\"d-new\"}";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-d2c-");
    private readonly List<string> _errors = new();

    // MARK: - Computed properties

    private string CourseFolder => Path.Combine(_root, "courses", "ICS3U");
    private string ConfigFile => Path.Combine(CourseFolder, "course_config.json");
    private string ClassPage => Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md");
    private string ListFolder => Path.Combine(_root, "list");

    // MARK: - Initializer

    public UndoDeployPreflightTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
    }

    // MARK: - Functions

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private Course MakeCourse()
    {
        Course course = SectionAdderTests.MakeCourse(_root, "ICS3U", ConfigBefore);
        Directory.CreateDirectory(Path.GetDirectoryName(ClassPage)!);
        File.WriteAllBytes(ClassPage, Encoding.UTF8.GetBytes(ClassPageBefore));
        return course;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The build's report: the class page gains a date, and <c>expandable</c> is added to the settings.</summary>
    private byte[] ReportBytes()
    {
        byte[] page = File.ReadAllBytes(ClassPage);
        int pageAt = Encoding.UTF8.GetByteCount("---\ntitle: Unit 1, Day 1\n");
        var report = new JsonObject
        {
            ["config"] = new JsonObject
            {
                ["readSha"] = Sha(File.ReadAllBytes(ConfigFile)),
                ["members"] = new JsonObject
                {
                    ["expandable"] = new JsonObject { ["absentBefore"] = true, ["after"] = new JsonArray("Concepts") },
                },
            },
            ["pages"] = new JsonArray(new JsonObject
            {
                ["path"] = "section1/All Classes/Unit 1, Day 1.md",
                ["readSha"] = Sha(page),
                ["from"] = pageAt,
                ["remove"] = 0,
                ["insert"] = "date: 2026-09-08\n",
            }),
            ["console"] = new JsonArray("📆 Gave 1 class its date."),
        };
        return Encoding.UTF8.GetBytes(report.ToJsonString());
    }

    /// <summary>The report as the build's run hands it over: a file in the builds folder and its line, held.</summary>
    private PreflightReport HeldReport(Course course)
    {
        PreflightReport report = PreflightReport.ForADeploy(_root, course);
        byte[] bytes = ReportBytes();
        Directory.CreateDirectory(Path.GetDirectoryName(report.FilePath)!);
        File.WriteAllBytes(report.FilePath, bytes);
        report.Hold(PreviewReportStep.MarkerPrefix + " {\"sha256\": \"" + Sha(bytes) + "\"}");
        report.Finish();
        return report;
    }

    private UndoDeployStepAnswer Record(Course course, UndoForThisProcess list, PreviewReportStep.Report? held,
                                        bool succeeded, out bool landed)
    {
        var step = new UndoActionStep(new UndoStepMaker("sheet", UndoDeployOffer.DeployActionKey), _root, "ICS3U", 1, undo: list);
        var legs = new List<UndoDeployLeg> { new("netlify", "Netlify", succeeded, succeeded ? NetlifyLine : null) };
        return UndoDeployRecord.RecordTheDeploysStep(step, "ICS3U", CourseFolder, 1, legs, new HashSet<string>(), "fp-1",
                                                     held, course, out landed, _errors.Add);
    }

    private static List<UndoFoldedStep> Steps(UndoForThisProcess list)
    {
        var steps = new List<UndoFoldedStep>();
        foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values) steps.Add(step);
        return steps;
    }

    private static List<string> WrittenPaths(UndoFoldedStep step)
    {
        var paths = new List<string>();
        foreach (UndoOp op in step.Step.Ops)
        {
            // Every op that names a file, whatever its kind (a page's write is planned from its read).
            if (op.Path is { } path) paths.Add(path);
        }
        return paths;
    }

    private static string Source(string relative) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>(1) A deploy's build carries the flag and its report file, as a preview's does, when the folder's launcher takes it.</summary>
    [Fact]
    public void TheDeploysBuildCarriesTheFlag()
    {
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), "switch ($a) { '--for-deploy' {} '--report-preflight-changes' {} }");
        string[] arguments = PreviewCommand.BuildOnlyArguments(_root, "ICS3U", 1, forADeploy: true, nonInteractive: false,
                                                               reportFile: "report.json");
        int at = Array.IndexOf(arguments, PreflightReport.Flag);
        Assert.True(at > 0, string.Join(" ", arguments));
        Assert.Equal("report.json", arguments[at + 1]);
    }

    /// <summary>(2) The Deploy button's runner names a held report for its build and passes it (row 1: the flag left off).</summary>
    [Fact]
    public void TheButtonsBuildNamesAHeldReport()
    {
        string runner = Source("Plantoir.Core/Scripting/MultiDestinationDeployRunner.cs");
        Assert.Contains("deployPreflight = PreflightReport.ForADeploy(workingDirectory, course);", runner, StringComparison.Ordinal);
        Assert.Contains("reportFile: deployPreflight.FilePath", runner, StringComparison.Ordinal);
        Assert.Contains("preflightReport: deployPreflight", runner, StringComparison.Ordinal);
    }

    /// <summary>(3) Holding the build's line writes nothing: the page and the settings are as they were; the file is removed.</summary>
    [Fact]
    public void TheBuildWritesNothing()
    {
        Course course = MakeCourse();
        PreflightReport report = HeldReport(course);
        Assert.Equal(ClassPageBefore, File.ReadAllText(ClassPage));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.False(File.Exists(report.FilePath));
        Assert.NotNull(report.TakeHeld().Report);
        Assert.Null(report.TakeHeld().Report);
    }

    /// <summary>(4) The report lands in the deploy's ONE step: the page and the settings changed, with the website op.</summary>
    [Fact]
    public void TheReportLandsInTheDeploysStep()
    {
        Course course = MakeCourse();
        var held = HeldReport(course).TakeHeld();
        UndoForThisProcess list = new(ListFolder, null);
        Assert.Equal(UndoDeployStepAnswer.Made, Record(course, list, held.Report, succeeded: true, out bool landed));
        Assert.True(landed);
        UndoFoldedStep step = Assert.Single(Steps(list));
        Assert.Equal(UndoDeployOffer.DeployActionKey, step.Step.ActionKey);
        Assert.Contains("date: 2026-09-08", File.ReadAllText(ClassPage), StringComparison.Ordinal);
        Assert.Contains("expandable", File.ReadAllText(ConfigFile), StringComparison.Ordinal);
        Assert.Empty(_errors);
    }

    /// <summary>(5) The report is planned LAST: its writes come after the stamp's (row 2: the report planned first).</summary>
    [Fact]
    public void TheReportIsPlannedLast()
    {
        Course course = MakeCourse();
        var held = HeldReport(course).TakeHeld();
        UndoForThisProcess list = new(ListFolder, null);
        Record(course, list, held.Report, succeeded: true, out _);
        List<string> paths = WrittenPaths(Assert.Single(Steps(list)));
        int stampAt = paths.FindIndex(path => path.EndsWith("section1.json", StringComparison.Ordinal));
        int pageAt = paths.FindIndex(path => path.EndsWith("Unit 1, Day 1.md", StringComparison.Ordinal));
        Assert.True(stampAt >= 0 && pageAt > stampAt, string.Join(" | ", paths));
    }

    /// <summary>(6) A page changed since the build: the report's part is dropped, the deploy is still a step, one trail line (row 3).</summary>
    [Fact]
    public void AChangedPageDropsTheReportsPart()
    {
        Course course = MakeCourse();
        var held = HeldReport(course).TakeHeld();
        File.WriteAllText(ClassPage, ClassPageBefore + "Typed during the upload.\n");
        UndoForThisProcess list = new(ListFolder, null);
        Assert.Equal(UndoDeployStepAnswer.Made, Record(course, list, held.Report, succeeded: true, out bool landed));
        Assert.False(landed);
        Assert.Single(Steps(list));
        Assert.DoesNotContain("date: 2026-09-08", File.ReadAllText(ClassPage), StringComparison.Ordinal);
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        string line = Assert.Single(_errors);
        Assert.Contains(UndoDeployRecord.RecordingWhatTheBuildFound, line, StringComparison.Ordinal);
        Assert.Contains(UndoDeployRecord.TheReportWasDroppedNext, line, StringComparison.Ordinal);
    }

    /// <summary>(7) No leg succeeded: nothing lands, no step, no line (row 5).</summary>
    [Fact]
    public void NoLegSucceededNothingLands()
    {
        Course course = MakeCourse();
        var held = HeldReport(course).TakeHeld();
        UndoForThisProcess list = new(ListFolder, null);
        Assert.Equal(UndoDeployStepAnswer.NoStep, Record(course, list, held.Report, succeeded: false, out bool landed));
        Assert.False(landed);
        Assert.Empty(Steps(list));
        Assert.Equal(ClassPageBefore, File.ReadAllText(ClassPage));
        Assert.Equal(ConfigBefore, File.ReadAllText(ConfigFile));
        Assert.Empty(_errors);
    }

    /// <summary>The build's report with another console sentence, so one report can be told from another.</summary>
    private byte[] ReportBytes(string sentence)
    {
        JsonObject report = JsonNode.Parse(ReportBytes())!.AsObject();
        report["console"] = new JsonArray(sentence);
        return Encoding.UTF8.GetBytes(report.ToJsonString());
    }

    private static string LineOf(byte[] bytes) => PreviewReportStep.MarkerPrefix + " {\"sha256\": \"" + Sha(bytes) + "\"}";

    private static void WriteTheReport(PreflightReport report, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(report.FilePath)!);
        File.WriteAllBytes(report.FilePath, bytes);
    }

    /// <summary>
    /// (9, #1097) A run that builds twice on one console hands over two
    /// reports: the newest is held, with its own trail lines in place of the
    /// first build's, not after them.
    /// </summary>
    [Fact]
    public void TheNewestReportOfARunIsHeldWithItsOwnTrailLines()
    {
        Course course = MakeCourse();
        PreflightReport report = PreflightReport.ForADeploy(_root, course);
        byte[] first = ReportBytes("the first build");
        WriteTheReport(report, first);
        report.HoldTrailLine("dated by the first build");
        report.Hold(LineOf(first));
        byte[] second = ReportBytes("the second build");
        WriteTheReport(report, second);
        report.HoldTrailLine("dated by the second build");
        report.Hold(LineOf(second));
        report.Finish();

        var held = report.TakeHeld();
        Assert.Equal(["the second build"], held.Report!.Console);
        Assert.Equal(["dated by the second build"], held.TrailLines);
    }

    /// <summary>(10, #1097) A newer report that does not read leaves the older one held, with the older one's trail lines.</summary>
    [Fact]
    public void AReportThatDoesNotReadLeavesTheOneBefore()
    {
        Course course = MakeCourse();
        PreflightReport report = PreflightReport.ForADeploy(_root, course);
        byte[] first = ReportBytes("the first build");
        WriteTheReport(report, first);
        report.HoldTrailLine("dated by the first build");
        report.Hold(LineOf(first));
        report.HoldTrailLine("dated by the second build");
        report.Hold(LineOf(ReportBytes("never written")));
        report.Finish();

        var held = report.TakeHeld();
        Assert.Equal(["the first build"], held.Report!.Console);
        Assert.Equal(["dated by the first build"], held.TrailLines);
    }

    /// <summary>(11, #1097) plantoir-mcp's capture hands over the newest report line of a run, with that build's own lines.</summary>
    [Fact]
    public void TheMcpCaptureHandsOverTheNewestReportLine()
    {
        const string firstDated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"class_pages\": 1}";
        const string secondDated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"class_pages\": 2}";
        string first = LineOf(Encoding.UTF8.GetBytes("one"));
        string second = LineOf(Encoding.UTF8.GetBytes("two"));
        var capture = new Plantoir.Mcp.LauncherRunner.OutputCapture(null, holdsTheStepsTrailLines: true);
        capture.Take(firstDated);
        capture.Take(first);
        capture.Take(secondDated);
        capture.Take(second);
        Assert.Equal(second, capture.PreflightChangesLine);
        Assert.Equal([secondDated], capture.HeldStepTrailLines);
    }

    // MARK: - deploy.ps1 (#1097)

    /// <summary>A path with a space, as a user's folder can have: it must stay one argument.</summary>
    private string AReportPath => Path.Combine(_root, "App Data", ".preflight-changes-1.json");

    private static string DeployPs1 =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1")).Replace("\r\n", "\n");

    private static string PartOfDeployPs1(string start, string end)
    {
        string script = DeployPs1;
        int from = script.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, "deploy.ps1 no longer holds: " + start);
        int to = script.IndexOf(end, from, StringComparison.Ordinal);
        Assert.True(to > from, "deploy.ps1 no longer holds: " + end);
        return script[from..(to + end.Length)];
    }

    private static string Quoted(string value) => "'" + value.Replace("'", "''") + "'";

    /// <summary>Runs a PowerShell file as the launchers are run, and answers its exit code and what it printed.</summary>
    private static (int ExitCode, string Output) RunPowerShell(string file, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
        };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", file })
            info.ArgumentList.Add(argument);
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(info)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.GetAwaiter().GetResult());
    }

    /// <summary>A stand-in that notes each argument it is given on a line of its own.</summary>
    private string ARecorder(string name, string received, int exitCode)
    {
        string script = Path.Combine(_root, name);
        File.WriteAllText(script, $"Set-Content -LiteralPath {Quoted(received)} -Value $args -Encoding utf8\r\nexit {exitCode}\r\n", new UTF8Encoding(true));
        return script;
    }

    private static void AssertFollowsTheFlag(string received, string path)
    {
        string[] words = File.ReadAllLines(received);
        int at = Array.IndexOf(words, PreflightReport.Flag);
        Assert.True(at >= 0 && at + 1 < words.Length, string.Join(" | ", words));
        Assert.Equal(path, words[at + 1]);
    }

    /// <summary>(12) The flag with no value is refused, exit 1, in both forms.</summary>
    [Theory]
    [InlineData("--report-preflight-changes")]
    [InlineData("--report-preflight-changes=")]
    public void DeployPs1RefusesTheFlagWithNoValue(string typed)
    {
        var (exitCode, output) = RunPowerShell(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"), "ICS3U", "1", typed);
        Assert.Equal(1, exitCode);
        Assert.Contains("Missing value for --report-preflight-changes", output, StringComparison.Ordinal);
    }

    /// <summary>(13) The rebuild deploy.ps1 makes itself, through the real preview.bat, is given the file as one argument; with no file it is as before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeployPs1HandsTheFileToItsOwnRebuild(bool given)
    {
        string received = Path.Combine(_root, "preview-args.txt");
        ARecorder("preview.ps1", received, exitCode: 7);
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.bat"), Path.Combine(_root, "preview.bat"));
        string harness = Path.Combine(_root, "harness.ps1");
        File.WriteAllText(harness,
            "$COURSE_CODE = 'ICS3U'; $SECTION_NUM = '1'; $NON_INTERACTIVE = $true\n"
            + $"$REPORT_PREFLIGHT_CHANGES = {Quoted(given ? AReportPath : "")}\n"
            + "function Get-WhyBuildBeforeDeploying { return 'toolchain' }\n"
            + PartOfDeployPs1("function Invoke-BuildFirstWhenAsked", "\n}\n")
            + $"Set-Location -LiteralPath {Quoted(_root)}\nInvoke-BuildFirstWhenAsked 'python'\n", new UTF8Encoding(true));

        var (exitCode, output) = RunPowerShell(harness);

        Assert.Equal(1, exitCode);
        Assert.True(File.Exists(received), output);
        if (given) AssertFollowsTheFlag(received, AReportPath);
        else Assert.DoesNotContain(PreflightReport.Flag, File.ReadAllLines(received));
    }

    /// <summary>(14) deploy.py, which rebuilds for the website's address, is given the file as one argument.</summary>
    [Fact]
    public void DeployPs1HandsTheFileToDeployPy()
    {
        string received = Path.Combine(_root, "deploy-args.txt");
        string recorder = ARecorder("record.ps1", received, exitCode: 0);
        string python = Path.Combine(_root, "python.cmd");
        File.WriteAllText(python, $"@powershell -NoProfile -ExecutionPolicy Bypass -File \"{recorder}\" %*\r\n");
        string harness = Path.Combine(_root, "harness.ps1");
        File.WriteAllText(harness,
            "$COURSE_CODE = 'ICS3U'; $SECTION_NUM = '1'; $TARGET = 'netlify'; $TOKEN = 'none'\n"
            + $"$REPORT_PREFLIGHT_CHANGES = {Quoted(AReportPath)}\n$py = {Quoted(python)}\n$env:PLANTOIR_SCRIPTS_DIR = {Quoted(_root)}\n"
            + PartOfDeployPs1("  $deployArgs = @('--host-os','windows')", "$nativeExit = $LASTEXITCODE\n"), new UTF8Encoding(true));

        var (_, output) = RunPowerShell(harness);

        Assert.True(File.Exists(received), output);
        AssertFollowsTheFlag(received, AReportPath);
    }

    /// <summary>(8) Only the assistant window's deploy names a report; an outside assistant's build passes none and writes as before (row 4).</summary>
    [Fact]
    public void AnOutsideAssistantsBuildPassesNoReport()
    {
        string workspace = Source("Plantoir.Core/Assist/AssistWorkspace.cs");
        Assert.Contains("deployPreflight = IsOutside ? null : PreflightReport.ForADeploy(_folder, course);", workspace, StringComparison.Ordinal);
        Assert.Contains("reportFile: deployPreflight?.FilePath", workspace, StringComparison.Ordinal);
        // Without a report file the deploy's build carries no flag at all.
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), "switch ($a) { '--for-deploy' {} '--report-preflight-changes' {} }");
        string[] arguments = PreviewCommand.BuildOnlyArguments(_root, "ICS3U", 1, forADeploy: true, nonInteractive: true);
        Assert.DoesNotContain(PreflightReport.Flag, arguments);
    }
}
