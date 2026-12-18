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
