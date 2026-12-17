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
/// #899 Win-20 (the Windows copy of the mac's U4d-5b2 and P2's held lines):
/// on a run whose report goes to the preview step, every
/// <c>PLANTOIR_DATED:</c> and <c>PLANTOIR_REPAIRED:</c> line is held, and
/// written in the order printed, through today's readers and in today's
/// words, only once the step was made; none when the step is refused or no
/// report line arrives; a run with no step (a deploy's build) records them at
/// once, as before; and what one run held is forgotten when the next starts.
/// Driven with lines and ended with the run's own number: no timed waits.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PreviewHeldActivityLinesTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string ConfigBefore = "{\"course_code\":\"ICS3U\",\"course_name\":\"Introduction to Computer Science\",\"section_numbers\":[1],\"num_sections\":1,\"shared_folders\":[\"Concepts\"],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}";
    private const string Dated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"pages\": [\"section1/lesson-one\"]}";
    private const string DatedSentence = "the build gave 1 page the date of their class: section1/lesson-one";
    private const string OtherDated = "PLANTOIR_DATED: {\"course\": \"ICS3U\", \"section\": 1, \"pages\": [\"section1/held-before\"]}";
    private const string OtherDatedSentence = "section1/held-before";
    private const string Repaired = "PLANTOIR_REPAIRED: {\"course\": \"ICS3U\", \"section\": 1, \"repair\": \"frontPageTitleQuoted\", \"page\": \"section1/index\"}";
    private const string RepairedSentence = "the build put quotes around the title of the front page (section1/index) so it could be read";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-held-lines").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string BuildsRoot => Path.Combine(_root, "builds");
    private string TrailFile => Path.Combine(_root, "activity.txt");
    private string ConfigFile => Path.Combine(_root, "courses", "ICS3U", "course_config.json");
    private static UndoStepMaker Maker => new("sheet", PreviewReportStep.ActionKey);

    // ---- Initializer -----------------------------------------------------------------

    public PreviewHeldActivityLinesTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailFile);
        Directory.CreateDirectory(BuildsRoot);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Trail() => File.Exists(TrailFile) ? File.ReadAllText(TrailFile) : "";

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
        ["console"] = new JsonArray("📆 Gave 1 class its date."),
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

    /// <summary>1. Held while the step is unmade, then written after it, in the order the build printed them.</summary>
    [Fact]
    public async Task TheHeldLinesAreWrittenAfterTheStepInPrintOrder()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        byte[] bytes = AReport();
        File.WriteAllBytes(report.FilePath, bytes);
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput("Building ICS3U Section 1\r\n" + Repaired + "\r\n" + Dated + "\r\n");
        Assert.DoesNotContain(DatedSentence, Trail());
        Assert.DoesNotContain(RepairedSentence, Trail());

        runner.ReceiveOutput(Line(bytes) + "\r\n");

        Assert.Equal(1, Steps());
        string written = Trail();
        int repairedAt = written.IndexOf(RepairedSentence, StringComparison.Ordinal);
        int datedAt = written.IndexOf(DatedSentence, StringComparison.Ordinal);
        Assert.True(repairedAt >= 0, "the repair line was not written after the step");
        Assert.True(datedAt >= 0, "the dated line was not written after the step");
        Assert.True(repairedAt < datedAt, "written out of the order printed");
        Assert.DoesNotContain("PLANTOIR_DATED", runner.Transcript.DisplayText);
        Assert.DoesNotContain("PLANTOIR_REPAIRED", runner.Transcript.DisplayText);
        await EndTheRun(runner, run);
        Assert.Equal(1, CountOf(Trail(), DatedSentence));
    }

    /// <summary>2. A step refused (the file changed since the line was printed): the held lines are dropped, silently.</summary>
    [Fact]
    public async Task NoneAreWrittenWhenTheStepIsRefused()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        File.WriteAllBytes(report.FilePath, AReport());
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput(Dated + "\r\n" + Repaired + "\r\n" + Line(Encoding.UTF8.GetBytes("{}")) + "\r\nDone\r\n");
        await EndTheRun(runner, run);

        Assert.Equal(0, Steps());
        Assert.DoesNotContain(DatedSentence, Trail());
        Assert.DoesNotContain(RepairedSentence, Trail());
        Assert.Equal(new[] { "Done" }, runner.Transcript.Lines.ToArray());
    }

    /// <summary>3. No report line before the run ends: nothing is written.</summary>
    [Fact]
    public async Task NoneAreWrittenWhenNoReportLineArrives()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        PreflightReport report = NewReport(course, list);
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(report);

        runner.ReceiveOutput(Dated + "\r\n" + Repaired + "\r\n");
        await EndTheRun(runner, run);

        Assert.DoesNotContain(DatedSentence, Trail());
        Assert.DoesNotContain(RepairedSentence, Trail());
    }

    /// <summary>4. A run with no step (a deploy's build, a scheduled run, setup) records them at once, as before.</summary>
    [Fact]
    public async Task ARunWithNoStepRecordsThemAtOnce()
    {
        var runner = new ScriptRunner();
        int run = runner.StageARunForTests(null);

        runner.ReceiveOutput(Dated + "\r\n");
        Assert.Contains(DatedSentence, Trail());
        runner.ReceiveOutput(Repaired + "\r\n");
        Assert.Contains("ICS3U/1 · " + RepairedSentence, Trail());
        await EndTheRun(runner, run);
    }

    /// <summary>5. What one run held is forgotten when the next run starts: the next step writes only its own lines.</summary>
    [Fact]
    public async Task TheHeldLinesAreForgottenAtTheNextRun()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        var runner = new ScriptRunner();
        PreflightReport first = NewReport(course, list);
        int firstRun = runner.StageARunForTests(first);
        runner.ReceiveOutput(OtherDated + "\r\n");
        await EndTheRun(runner, firstRun);

        PreflightReport second = NewReport(course, list);
        byte[] bytes = AReport();
        File.WriteAllBytes(second.FilePath, bytes);
        int secondRun = runner.StageARunForTests(second);
        runner.ReceiveOutput(Dated + "\r\n" + Line(bytes) + "\r\n");
        await EndTheRun(runner, secondRun);

        Assert.Equal(1, Steps());
        Assert.Contains(DatedSentence, Trail());
        Assert.DoesNotContain(OtherDatedSentence, Trail());
    }

    /// <summary>6. plantoir-mcp's capture, for a run that names a report file, holds the lines and hands them on; for any other run, records them at once.</summary>
    [Fact]
    public void TheMcpCaptureHoldsTheLinesOnlyForARunWithAReport()
    {
        var held = new Plantoir.Mcp.LauncherRunner.OutputCapture(null, holdsTheStepsTrailLines: true);
        held.Take(Repaired);
        held.Take("Building");
        held.Take(Dated);
        Assert.DoesNotContain(DatedSentence, Trail());
        Assert.DoesNotContain(RepairedSentence, Trail());
        Assert.Equal(new[] { Repaired, Dated }, held.HeldStepTrailLines.ToArray());

        var atOnce = new Plantoir.Mcp.LauncherRunner.OutputCapture(null);
        atOnce.Take(Dated);
        Assert.Contains(DatedSentence, Trail());
        Assert.Empty(atOnce.HeldStepTrailLines);
    }

    /// <summary>7. An assistant's rebuild writes the held lines once its step is made, in order; a refused step writes none.</summary>
    [Fact]
    public async Task AnAssistantsRebuildWritesTheHeldLinesOnlyWhenItsStepIsMade()
    {
        MakeCourse();
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"), Path.Combine(_root, "preview.ps1"));
        UndoForThisProcess list = List();

        var refusing = new HoldingLauncher(this, rightLine: false);
        // The built-in assistant's rebuild: an outside assistant's change makes
        // no step since W1 (Round 27 number 3), and the step is this test's subject.
        var refusedWorkspace = new AssistWorkspace(_root, refusing) { UndoList = list, Surface = AssistSurface.LocalWindow };
        var made = new HoldingLauncher(this, rightLine: true);
        var madeWorkspace = new AssistWorkspace(_root, made) { UndoList = list, Surface = AssistSurface.LocalWindow };
        try
        {
            AssistResult refused = await refusedWorkspace.RebuildPreview("ICS3U", 1);
            Assert.True(refused.Succeeded, refused.Message);
            Assert.Equal(0, Steps());
            Assert.DoesNotContain(DatedSentence, Trail());
            Assert.DoesNotContain(RepairedSentence, Trail());

            AssistResult result = await madeWorkspace.RebuildPreview("ICS3U", 1);
            Assert.True(result.Succeeded, result.Message);
        }
        finally
        {
            try { Directory.Delete(BuildOutputLocation.BuildsRootFor(_root), recursive: true); } catch { }
        }

        Assert.Equal(1, Steps());
        string written = Trail();
        int repairedAt = written.IndexOf(RepairedSentence, StringComparison.Ordinal);
        int datedAt = written.IndexOf(DatedSentence, StringComparison.Ordinal);
        Assert.True(repairedAt >= 0 && datedAt >= 0, "the held lines were not written after the step");
        Assert.True(repairedAt < datedAt, "written out of the order printed");
    }

    /// <summary>
    /// 7b. W10's review, MEDIUM 1: an outside assistant's rebuild (the default
    /// surface) makes no step (Round 27 number 3) and still writes the held
    /// lines to the trail, in the order printed (Round 30).
    /// </summary>
    [Fact]
    public async Task AnOutsideAssistantsRebuildMakesNoStepAndStillWritesTheHeldLinesInOrder()
    {
        MakeCourse();
        File.Copy(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"), Path.Combine(_root, "preview.ps1"));
        UndoForThisProcess list = List();
        var launcher = new HoldingLauncher(this, rightLine: true);
        var workspace = new AssistWorkspace(_root, launcher) { UndoList = list };
        try
        {
            AssistResult result = await workspace.RebuildPreview("ICS3U", 1);
            Assert.True(result.Succeeded, result.Message);
        }
        finally
        {
            try { Directory.Delete(BuildOutputLocation.BuildsRootFor(_root), recursive: true); } catch { }
        }

        Assert.Equal(0, Steps());
        string written = Trail();
        int repairedAt = written.IndexOf(RepairedSentence, StringComparison.Ordinal);
        int datedAt = written.IndexOf(DatedSentence, StringComparison.Ordinal);
        Assert.True(repairedAt >= 0 && datedAt >= 0, "an outside assistant's rebuild did not write the held lines");
        Assert.True(repairedAt < datedAt, "written out of the order printed");
    }

    /// <summary>8. plantoir-mcp's real launcher run, given the report flag, holds a printed dated line and hands it back instead of writing it.</summary>
    [Fact]
    public async Task TheMcpLauncherRunHoldsTheLinesWhenItNamesAReport()
    {
        File.WriteAllText(Path.Combine(_root, "preview.ps1"), $"Write-Output '{Dated}'\r\nexit 0\r\n");
        string reportFile = Path.Combine(_root, "report.json");
        string[] arguments = ["ICS3U", "1", "--build-only", PreflightReport.Flag, reportFile];

        LaunchOutcome outcome = await new Plantoir.Mcp.LauncherRunner().Run("preview", arguments, _root, null, CancellationToken.None);

        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.DoesNotContain(DatedSentence, Trail());
        Assert.NotNull(outcome.HeldStepTrailLines);
        Assert.Equal(new[] { Dated }, outcome.HeldStepTrailLines!.ToArray());
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        int at = text.IndexOf(part, StringComparison.Ordinal);
        while (at >= 0)
        {
            count += 1;
            at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal);
        }
        return count;
    }

    /// <summary>A build that writes the named report file and hands back its line and the lines it held, as plantoir-mcp does.</summary>
    private sealed class HoldingLauncher(PreviewHeldActivityLinesTests owner, bool rightLine) : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation)
        {
            int at = -1;
            for (int i = 0; i < arguments.Count; i++)
            {
                if (arguments[i] == PreflightReport.Flag) at = i;
            }
            if (at < 0) return Task.FromResult(new LaunchOutcome(true, "Done."));
            string reportFile = arguments[at + 1];
            byte[] bytes = owner.AReport();
            Directory.CreateDirectory(Path.GetDirectoryName(reportFile)!);
            File.WriteAllBytes(reportFile, bytes);
            string line = rightLine ? Line(bytes) : Line(Encoding.UTF8.GetBytes("{}"));
            return Task.FromResult(new LaunchOutcome(true, "Done.", PreflightChangesLine: line,
                                                     HeldStepTrailLines: new[] { Repaired, Dated }));
        }
    }
}
