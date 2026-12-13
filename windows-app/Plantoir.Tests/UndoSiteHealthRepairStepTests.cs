using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-22 (the Windows copy of the mac's U4d-10a,
/// <c>UndoSiteHealthRepairStepTests.swift</c>): one press of a Site Health
/// repair decides each repairable finding first, reading only, in the order
/// given and against what this press has already planned, then writes
/// nothing until ONE step is made (action <c>repairSiteHealth</c>, made by
/// the sheet, holding the course; its section the front page's when that is
/// the press's only repair): a missing <c>Media</c> a <c>createTree</c> of an
/// empty folder; a missing front page a <c>writeFile</c> with no before, or
/// one <c>createTree</c> of the section's folder holding only
/// <c>index.md</c> when that folder is missing too. A press that repairs
/// nothing makes no step; a refused step writes nothing and every repair it
/// planned is failed; the repaired trail lines come after the step, only for
/// what landed.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoSiteHealthRepairStepTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string ConfigJson =
        "{\"course_code\": \"ICS3U\", \"course_name\": \"Introduction to Computer Science\", " +
        "\"section_numbers\": [1, 2], \"num_sections\": 2}";

    /// <summary>Today's front page, as <c>File.WriteAllText</c> wrote it: UTF-8, no BOM.</summary>
    private const string FrontPageText = "---\ntitle: Introduction to Computer Science\n---\n";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-site-health").FullName;
    private readonly string _activityTrail;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties ---------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string CourseFolder => Path.Combine(_root, "courses", "ICS3U");
    private string Media => Path.Combine(CourseFolder, "Media");
    private string Section(int number) => Path.Combine(CourseFolder, "section" + number);
    private string FrontPage(int number) => Path.Combine(Section(number), "index.md");

    // ---- Initializer -----------------------------------------------------------------

    public UndoSiteHealthRepairStepTests()
    {
        _activityTrail = Path.Combine(_root, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(_activityTrail);
        Directory.CreateDirectory(Section(1));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        SiteHealthRepair.AfterThePressHasDecided = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private Course MakeCourse(string config = ConfigJson)
    {
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), config);
        return new Course("ICS3U", CourseFolder, CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(config)));
    }

    private static SiteHealthFinding Finding(string name, int section = 1) =>
        new(name, "A sentence.", "Some detail.", true, "ICS3U", section);

    private IReadOnlyList<(SiteHealthFinding Finding, SiteHealthRepair.Result Result)> Repair(
        IReadOnlyList<SiteHealthFinding> findings, Course course, UndoForThisProcess list) =>
        SiteHealthRepair.Repair(findings, course, list, list.Door());

    private static List<SiteHealthRepair.Result> ResultsOf(IReadOnlyList<(SiteHealthFinding Finding, SiteHealthRepair.Result Result)> results)
    {
        var answers = new List<SiteHealthRepair.Result>();
        foreach (var (_, result) in results) answers.Add(result);
        return answers;
    }

    private string ActivityText() => File.Exists(_activityTrail) ? File.ReadAllText(_activityTrail) : "";

    /// <summary>Every op of the newest step as "kind path", sorted.</summary>
    private List<string> NewestStepOps()
    {
        var ops = new List<string>();
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
            ops.Add((string)op!["kind"]! + " " + (string)op["path"]!);
        ops.Sort(StringComparer.Ordinal);
        return ops;
    }

    private JsonObject NewestStep() => WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();

    /// <summary>
    /// 1. Media and a front page in one press are ONE step,
    /// <c>repairSiteHealth</c> made by the sheet, holding the course, no
    /// section: an empty folder made and a new file. The front page's bytes
    /// are today's text, UTF-8 with no BOM. MUST FAIL before Win-22.
    /// </summary>
    [Fact]
    public void MediaAndAFrontPageAreOneStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        var results = Repair(new[] { Finding("mediaFolderMissing"), Finding("sectionIndexMissing") }, course, list);

        Assert.Equal(new[] { SiteHealthRepair.Result.Restored, SiteHealthRepair.Result.Restored }, ResultsOf(results));
        Assert.Equal(new[] { "repairSiteHealth" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject step = NewestStep();
        Assert.Equal("sheet", ((string)step["madeBy"]!).Split(':')[0]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Null(step["section"]);
        Assert.Equal(new[]
        {
            "createTree courses/ICS3U/Media",
            "writeFile courses/ICS3U/section1/index.md",
        }, NewestStepOps());
        Assert.True(Directory.Exists(Media), "Media was not made");
        Assert.Empty(Directory.GetFileSystemEntries(Media));
        Assert.Equal(new UTF8Encoding(false).GetBytes(FrontPageText), File.ReadAllBytes(FrontPage(1)));
    }

    /// <summary>
    /// 2. A front page whose section folder is missing too is ONE made folder
    /// holding only <c>index.md</c>, and the step's section is that section.
    /// MUST FAIL before Win-22.
    /// </summary>
    [Fact]
    public void AMissingSectionFolderIsOneMadeFolderHoldingOnlyTheFrontPage()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        var results = Repair(new[] { Finding("sectionIndexMissing", section: 2) }, course, list);

        Assert.Equal(new[] { SiteHealthRepair.Result.Restored }, ResultsOf(results));
        Assert.Equal(new[] { "createTree courses/ICS3U/section2" }, NewestStepOps());
        Assert.Equal(2L, (long?)NewestStep()["section"]);
        Assert.Equal(new[] { "index.md" }, Directory.GetFileSystemEntries(Section(2)).Select(Path.GetFileName).ToArray());
        Assert.Equal(new UTF8Encoding(false).GetBytes(FrontPageText), File.ReadAllBytes(FrontPage(2)));
    }

    /// <summary>
    /// 3. Nothing is on disk, and no repaired line is in the trail, once the
    /// press has decided and before its step is made; the repaired lines
    /// come after it. MUST FAIL before Win-22 (must-fail rows 1, 2 and 3).
    /// </summary>
    [Fact]
    public void NothingIsOnDiskOrInTheTrailBeforeTheStep()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        bool seen = false;
        bool mediaThen = true;
        bool frontPageThen = true;
        string trailThen = "not read";
        SiteHealthRepair.AfterThePressHasDecided = () =>
        {
            seen = true;
            mediaThen = Directory.Exists(Media);
            frontPageThen = File.Exists(FrontPage(1));
            trailThen = ActivityText();
        };

        Repair(new[] { Finding("mediaFolderMissing"), Finding("sectionIndexMissing") }, course, list);

        Assert.True(seen, "the press never reached its step");
        Assert.False(mediaThen, "Media was made before the step");
        Assert.False(frontPageThen, "the front page was written before the step");
        Assert.DoesNotContain("put the", trailThen);
        string trail = ActivityText();
        Assert.Contains("ICS3U · put the Media folder back", trail);
        Assert.Contains("put the front page back", trail);
    }

    /// <summary>
    /// 4. The section is set only when the front page is the press's only
    /// repair: Media alone holds none. (Both in one press: test 1.) MUST
    /// FAIL before Win-22 (must-fail row 4 with test 1).
    /// </summary>
    [Fact]
    public void TheSectionIsSetOnlyWhenTheFrontPageIsTheOnlyRepair()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        Repair(new[] { Finding("sectionIndexMissing") }, course, list);
        Assert.Equal(1L, (long?)NewestStep()["section"]);

        Repair(new[] { Finding("mediaFolderMissing") }, course, list);
        Assert.Null(NewestStep()["section"]);
        Assert.Equal(new[] { "repairSiteHealth", "repairSiteHealth" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>
    /// 5. What is already fine, an unlisted section, a second finding for a
    /// front page this press already plans, and a folder called index.md
    /// plan nothing; a press that repairs nothing makes no step. The folder
    /// called index.md is refused with today's not-repaired line.
    /// </summary>
    [Fact]
    public void WhatIsFineOrUnlistedOrInTheWayPlansNothing()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        Directory.CreateDirectory(Media);
        File.WriteAllText(FrontPage(1), "MINE");
        Directory.CreateDirectory(Path.Combine(Section(2), "index.md"));

        var results = Repair(new[]
        {
            Finding("mediaFolderMissing"), Finding("sectionIndexMissing"),
            Finding("sectionIndexMissing", section: 7), Finding("sectionIndexMissing", section: 2),
        }, course, list);

        Assert.Equal(new[]
        {
            SiteHealthRepair.Result.AlreadyFine, SiteHealthRepair.Result.AlreadyFine,
            SiteHealthRepair.Result.Failed, SiteHealthRepair.Result.Refused,
        }, ResultsOf(results));
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal("MINE", File.ReadAllText(FrontPage(1)));
        Assert.False(Directory.Exists(Section(7)), "an unlisted section was made");
        Assert.Contains("found a folder called index.md where the front page belongs", ActivityText());
    }

    /// <summary>
    /// 6. Two findings for one front page in one press: the second reads as
    /// already fine, and the one step writes the page once. MUST FAIL before
    /// Win-22.
    /// </summary>
    [Fact]
    public void ASecondFindingForAPlannedFrontPageIsAlreadyFine()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();

        var results = Repair(new[] { Finding("sectionIndexMissing"), Finding("sectionIndexMissing") }, course, list);

        Assert.Equal(new[] { SiteHealthRepair.Result.Restored, SiteHealthRepair.Result.AlreadyFine }, ResultsOf(results));
        Assert.Equal(new[] { "writeFile courses/ICS3U/section1/index.md" }, NewestStepOps());
    }

    /// <summary>
    /// 7. A place taken by the time the step is made (a front page saved
    /// there after the press decided) refuses the step: nothing is written,
    /// Media included, every repair is failed, the saved page stays, and no
    /// repaired line is written. MUST FAIL before Win-22.
    /// </summary>
    [Fact]
    public void APlaceTakenByTheTimeTheStepIsMadeFailsEveryRepair()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        SiteHealthRepair.AfterThePressHasDecided = () => File.WriteAllText(FrontPage(1), "THEIRS");

        var results = Repair(new[] { Finding("mediaFolderMissing"), Finding("sectionIndexMissing") }, course, list);

        Assert.Equal(new[] { SiteHealthRepair.Result.Failed, SiteHealthRepair.Result.Failed }, ResultsOf(results));
        Assert.False(Directory.Exists(Media), "Media was made outside the step");
        Assert.Equal("THEIRS", File.ReadAllText(FrontPage(1)));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.DoesNotContain("put the", ActivityText());
    }

    /// <summary>
    /// 8. A refused step reaches the Site Health sheet through today's failed
    /// outcome and its could-not sentence, never silence. MUST FAIL before
    /// Win-22.
    /// </summary>
    [Fact]
    public void ARefusedStepReachesTheSheetAsTodaysCouldNotSentence()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        SiteHealthRepair.AfterThePressHasDecided = () => File.WriteAllText(FrontPage(1), "THEIRS");

        SiteHealthRepair.Outcome? outcome = SiteHealthRepair.OutcomeOfRepairing(
            new[] { Finding("mediaFolderMissing"), Finding("sectionIndexMissing") }, course,
            SiteHealthRepair.Occasion.Building, list, list.Door());

        Assert.NotNull(outcome);
        Assert.Equal("Plantoir could not put that back.", outcome!.Headline);
        Assert.Contains(SiteHealthRepair.CouldNotExplanation, outcome.Detail);
        Assert.False(outcome.CanRebuild);
    }

    /// <summary>9. A course kept for reference: nothing is offered, nothing planned, nothing written.</summary>
    [Fact]
    public void ACourseKeptForReferencePlansNothing()
    {
        Course course = MakeCourse(ConfigJson.Replace("\"num_sections\": 2", "\"num_sections\": 2, \"kept_for_reference\": true"));
        UndoForThisProcess list = List();

        SiteHealthRepair.Outcome? outcome = SiteHealthRepair.OutcomeOfRepairing(
            new[] { Finding("mediaFolderMissing") }, course, SiteHealthRepair.Occasion.Building, list, list.Door());

        Assert.Null(outcome);
        Assert.False(Directory.Exists(Media), "Media was made in a reference course");
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>10. Undo takes back what the press made; Redo puts it again. MUST FAIL before Win-22.</summary>
    [Fact]
    public void UndoTakesTheRepairsBackAndRedoPutsThemAgain()
    {
        Course course = MakeCourse();
        UndoForThisProcess list = List();
        Repair(new[] { Finding("mediaFolderMissing"), Finding("sectionIndexMissing") }, course, list);

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.False(Directory.Exists(Media), "Media is still there");
        Assert.False(File.Exists(FrontPage(1)), "the front page is still there");

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.True(Directory.Exists(Media), "Media was not made again");
        Assert.Equal(FrontPageText, File.ReadAllText(FrontPage(1)));
    }
}
