using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// New Course is built in its claimed staged folder and lands as ONE Undo
/// step (#899 Win-6; the mac's U4c-7, <c>UndoNewCourseStepTests</c>): nothing
/// is written under <c>courses/&lt;CODE&gt;</c> while setup runs; setup is run
/// with <c>-- --staging-folder &lt;staged name&gt;</c>; a run that succeeded
/// lands the course as one <c>createTree</c> made by the wizard; a failed run
/// leaves nothing; something at the place refuses with the wizard's sentence;
/// the claim is given back on every path; the <c>course created</c> line is
/// written only once the course has landed. The setup launcher is a stand-in
/// script, as <see cref="NewCourseClaimTests"/> uses.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoNewCourseStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-new-course-step").FullName;

    // ---- Computed properties ---------------------------------------------------------

    private string Workspace => Path.Combine(_root, "work");
    private string Courses => Path.Combine(Workspace, "courses");
    private string ListFolder => Path.Combine(_root, "list");
    private string TrailPath => Path.Combine(_root, "activity.txt");
    private string Staged => Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U"));
    private string SeenBySetup => Path.Combine(_root, "seen.txt");

    // ---- Initializer -----------------------------------------------------------------

    public UndoNewCourseStepTests()
    {
        Directory.CreateDirectory(Courses);
        ActivityTrail.SetCustomLogPathForTesting(TrailPath);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        ReferenceFixtures.Remove(_root);
    }

    /// <summary>A stand-in setup.ps1: writes what it saw into <see cref="SeenBySetup"/>, adds a page to the staged folder, then exits with <paramref name="exitCode"/>.</summary>
    private void Setup(int exitCode)
    {
        string seen = SeenBySetup.Replace("'", "''");
        string staged = Staged.Replace("'", "''");
        string place = Path.Combine(Courses, "ICS3U").Replace("'", "''");
        string body =
            $"$line = ($args -join '|') + ' place=' + (Test-Path -LiteralPath '{place}') + ' config=' + (Test-Path -LiteralPath (Join-Path '{staged}' 'course_config.json'))\n" +
            $"Set-Content -LiteralPath '{seen}' -Value $line\n" +
            $"if (Test-Path -LiteralPath '{staged}') {{ New-Item -ItemType Directory -Path (Join-Path '{staged}' 'section1') -Force | Out-Null; Set-Content -LiteralPath (Join-Path '{staged}' 'section1\\index.md') -Value '# Section 1' }}\n" +
            $"exit {exitCode}\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
    }

    private NewCourseCreator Creator() =>
        new(new ScriptRunner(new SynchronizationContext())) { Undo = new UndoForThisProcess(ListFolder, UndoMode.Shadow, null) };

    private static JObject Configuration() => new() { ["course_code"] = "ICS3U", ["course_name"] = "Introduction to Computer Science" };

    private List<JsonObject> AppliedSteps()
    {
        var steps = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return steps;
        foreach (JsonObject begin in WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder)) steps.Add(begin["step"]!.AsObject());
        return steps;
    }

    private bool NameIsFree(string name)
    {
        var claim = ReferenceStaging.TryClaim(Courses, name, refusalSentence: "taken");
        if (claim.Outcome == ReferenceStaging.Outcome.Claimed)
        {
            ReferenceStaging.Remove(Path.Combine(Courses, ReferenceStaging.StagingName(name)));
            ReferenceStaging.GiveBack(Courses, name);
            return true;
        }
        return false;
    }

    private string Trail() => File.Exists(TrailPath) ? File.ReadAllText(TrailPath) : "";

    [Fact]
    public async Task ACourseMadeInItsStagedFolderLandsAsOneStep()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Null(creator.PreparationProblem);
        string place = Path.Combine(Courses, "ICS3U");
        Assert.True(File.Exists(Path.Combine(place, "course_config.json")));
        Assert.True(File.Exists(Path.Combine(place, "section1", "index.md")));
        Assert.False(Directory.Exists(Staged));
        List<JsonObject> steps = AppliedSteps();
        Assert.Single(steps);
        JsonObject step = steps[0];
        Assert.Equal("newCourse", (string)step["action"]!["key"]!);
        Assert.Equal("wizard", ((string)step["madeBy"]!).Split(':')[0]);
        Assert.Equal("course", (string)step["holds"]!);
        Assert.Equal("ICS3U", (string)step["course"]!);
        Assert.Null(step["section"]);
        JsonArray ops = step["ops"]!.AsArray();
        Assert.Single(ops);
        Assert.Equal(UndoOp.CreateTree, (string)ops[0]!["kind"]!);
        Assert.Equal("courses/ICS3U", (string)ops[0]!["path"]!);
    }

    [Fact]
    public async Task SetupRunsInTheStagedFolderAndNothingIsUnderTheCourseCodeMeanwhile()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        string seen = File.ReadAllText(SeenBySetup).Trim();
        Assert.Contains("--staging-folder|" + ReferenceStaging.StagingName("ICS3U"), seen, StringComparison.Ordinal);
        Assert.Contains("place=False", seen, StringComparison.Ordinal);
        Assert.Contains("config=True", seen, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRunLeavesNothingAndNoStagedFolderAndGivesTheClaimBack()
    {
        Setup(1);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.False(creator.Runner.LastRunSucceeded);
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
        Assert.True(NameIsFree("ICS3U"));
        Assert.DoesNotContain("created ICS3U", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRunLandsNoCourseForTheWindowToSelect()
    {
        Setup(1);
        var failed = Creator();
        await failed.CreateCourse(Configuration(), Workspace);
        Assert.Null(failed.LandedCourseCode);

        Setup(0);
        var made = Creator();
        await made.CreateCourse(Configuration(), Workspace);
        Assert.Equal("ICS3U", made.LandedCourseCode);
    }

    [Fact]
    public async Task SomethingAtThePlaceRefusesWithTheWizardsSentenceAndLeavesNothing()
    {
        // Something comes to stand at courses/ICS3U while setup runs: the
        // stand-in makes it, as another program would.
        string place = Path.Combine(Courses, "ICS3U");
        string body =
            $"New-Item -ItemType Directory -Path '{place.Replace("'", "''")}' -Force | Out-Null\n" +
            $"Set-Content -LiteralPath (Join-Path '{place.Replace("'", "''")}' 'mine.md') -Value 'mine'\n" +
            "exit 0\n";
        File.WriteAllText(Path.Combine(Workspace, "setup.ps1"), body);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Equal(
            "A course named ICS3U already exists. If that's last year's, keep a copy of it for reference and then remove it.",
            creator.PreparationProblem);
        Assert.Equal(new[] { Path.Combine(place, "mine.md") }, Directory.GetFiles(place, "*", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
        Assert.True(NameIsFree("ICS3U"));
        Assert.DoesNotContain("created ICS3U", Trail(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheClaimIsGivenBackAfterTheCourseLanded()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.True(NameIsFree("ICS3U"));
    }

    [Fact]
    public async Task ACourseLandingAsICS3U2NeverSaysItGotTheReadyMadePages()
    {
        // Win-5 review LOW 1 (the mac's f0c883264): setup finds the ready-made
        // pages by the exact code, so "ICS3U 2" got none.
        Setup(0);
        ReferenceStaging.ClaimInThisAppForTesting(Courses, "ICS3U");
        try
        {
            var creator = Creator();
            var configuration = Configuration();
            configuration["prepopulate_example_content"] = true;
            configuration["include_curriculum_pages"] = true;

            await creator.CreateCourse(configuration, Workspace);

            Assert.Equal("ICS3U 2", creator.CourseCode);
            Assert.Contains("created ICS3U 2 with empty folders", Trail(), StringComparison.Ordinal);
            Assert.DoesNotContain("ready-made", Trail(), StringComparison.Ordinal);
        }
        finally
        {
            ReferenceStaging.Remove(Staged);
            ReferenceStaging.GiveBack(Courses, "ICS3U");
        }
    }

    [Fact]
    public async Task TheCourseCreatedLineIsWrittenOnlyOnceTheCourseLanded()
    {
        Setup(0);
        var creator = Creator();

        await creator.CreateCourse(Configuration(), Workspace);

        Assert.Contains("created ICS3U with empty folders", Trail(), StringComparison.Ordinal);
        Assert.Single(AppliedSteps());
    }
}
