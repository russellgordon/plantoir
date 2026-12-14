using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-24 (the Windows copy of the mac's U4d-6x,
/// <c>UndoCourseFolderMoveListingTests.swift</c>): a folder move whose
/// <c>from</c> AND <c>to</c> are both a course's own folder
/// (<c>courses/&lt;name&gt;</c>) is listed at both places by the course-folder
/// rule (<c>UndoListingRules.ForMove</c>), decided from the op's two
/// paths alone: by the plan's <c>listingSha</c>, the pair's judgement (with
/// its carried edits), the swap's re-check and recovery. A move with only one
/// side a course's own folder, and any move deeper down, lists every item as
/// before.
///
/// <para>Every step is made through the door (shadow, as the folder-move
/// tests); Undo and Redo through the door, LIVE judgement.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoCourseFolderMoveListingTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-course-folder-move-");
    private readonly List<UndoTrailLine> _trail = [];

    private const string OldCourse = "courses/ICS3U";
    private const string NewCourse = "courses/ICS3C";
    private const string Page = "section1/index.md";
    private const string BuiltSite = ".merged_output/index.html";
    private const string Checklist = ".publish_state/section1.links-checklist.json";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public UndoCourseFolderMoveListingTests()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "courses"));
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "");
        Write(OldCourse + "/course_config.json", "{\"course_code\":\"ICS3U\"}");
        Write(OldCourse + "/" + Page, "# Section 1\n");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Full(string relative) => UndoDoor.FullPath(Folder, relative);

    private void Write(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllText(Full(relative), text);
    }

    private UndoForThisProcess List(TimeProvider? clock = null) =>
        clock is null ? new(ListFolder, UndoMode.Shadow, _trail.Add) : new(ListFolder, UndoMode.Shadow, _trail.Add, clock);

    /// <summary>The course's folder moved from <paramref name="from"/> to <paramref name="to"/>, its page edited at the new place, as one step.</summary>
    private UndoForThisProcess MoveTheFolder(string from, string to, UndoForThisProcess? given = null)
    {
        UndoForThisProcess list = given ?? List();
        UndoActionStep step = new(new UndoStepMaker("menu", "renameCourse"), Folder, "ICS3U", null, holds: "course", undo: list);
        step.MoveFolder(Full(from), Full(to));
        step.Write(Full(to + "/" + Page), "# Section 1, renamed\n");
        step.Make();
        return list;
    }

    /// <summary>The only step's ops, as recorded.</summary>
    private JsonArray RecordedOps()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!["ops"]!.AsArray();
    }

    /// <summary>The only step, as the list folds it (what recovery reads).</summary>
    private UndoStep RecordedStep()
    {
        var lines = new List<UndoLine>();
        int place = 0;
        foreach (string segment in Directory.EnumerateFiles(ListFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                lines.Add(UndoFormat.Parse(line, 1, place));
                place += 1;
            }
        }
        UndoFolded folded = UndoFold.Fold(lines);
        return Assert.Single(folded.Steps.Values).Step;
    }

    /// <summary>
    /// 1. The plan's listing of a course's own folder moved to another course
    /// folder leaves out the built site at its top. MUST FAIL before Win-24.
    /// </summary>
    [Fact]
    public void ACoursesMoveIsListedByTheCourseFolderRule()
    {
        Write(OldCourse + "/" + BuiltSite, "<html></html>\n");
        string byTheCourseFolderRule = UndoTreeReading.Read(Full(OldCourse), UndoListingRule.CourseFolder).ListingSha!;
        string byEveryItem = UndoTreeReading.Read(Full(OldCourse), UndoListingRule.EveryItem).ListingSha!;
        Assert.NotEqual(byTheCourseFolderRule, byEveryItem);

        MoveTheFolder(OldCourse, NewCourse);

        JsonNode move = RecordedOps()[0]!;
        Assert.Equal(OldCourse, (string?)move["from"]);
        Assert.Equal(NewCourse, (string?)move["to"]);
        Assert.Equal(byTheCourseFolderRule, (string?)move["listingSha"]);
        Assert.Equal(UndoOutcomeKind.Undone, List().Door().Undo().Kind);
        Assert.True(File.Exists(Full(OldCourse + "/" + BuiltSite)), "Undo did not take the built site back with the course");
    }

    /// <summary>
    /// 2. A built site made since at the new place is not a change: Undo puts
    /// the course back with it, and Redo renames it again. MUST FAIL before
    /// Win-24 (changed since).
    /// </summary>
    [Fact]
    public void ABuiltSiteMadeSinceIsNotAChange()
    {
        UndoForThisProcess list = MoveTheFolder(OldCourse, NewCourse);
        Write(NewCourse + "/" + BuiltSite, "<html></html>\n");

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal("# Section 1\n", File.ReadAllText(Full(OldCourse + "/" + Page)));
        Assert.False(Directory.Exists(Full(NewCourse)), "Undo left the new name");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal("# Section 1, renamed\n", File.ReadAllText(Full(NewCourse + "/" + Page)));
    }

    /// <summary>3. A built site and a links checklist made since at the new place are not a change. MUST FAIL before Win-24.</summary>
    [Fact]
    public void ABuiltSiteAndALinksChecklistMadeSinceAreNotAChange()
    {
        UndoForThisProcess list = MoveTheFolder(OldCourse, NewCourse);
        Write(NewCourse + "/" + BuiltSite, "<html></html>\n");
        Write(NewCourse + "/" + Checklist, "{\"version\": 1}\n");

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(File.Exists(Full(OldCourse + "/" + Checklist)), "the checklist did not go back with the course");
    }

    /// <summary>4. After an Undo, a built site back at the old name is not a change: Redo renames again. MUST FAIL before Win-24.</summary>
    [Fact]
    public void AfterAnUndoABuiltSiteAtTheOldNameIsNotAChange()
    {
        UndoForThisProcess list = MoveTheFolder(OldCourse, NewCourse);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Write(OldCourse + "/" + BuiltSite, "<html></html>\n");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(File.Exists(Full(NewCourse + "/" + BuiltSite)), "Redo did not take the built site with the course");
    }

    /// <summary>
    /// 5. A move with only one side a course's own folder lists every item:
    /// the plan's listing names the built site, and one made since is a
    /// change. Passes before Win-24 too.
    /// </summary>
    [Fact]
    public void AMoveWithOnlyOneSideACourseFolderListsEveryItem()
    {
        const string Elsewhere = "courses/ICS3U-old/kept";
        Write(OldCourse + "/" + BuiltSite, "<html></html>\n");
        string byEveryItem = UndoTreeReading.Read(Full(OldCourse), UndoListingRule.EveryItem).ListingSha!;
        Directory.CreateDirectory(Path.GetDirectoryName(Full(Elsewhere))!);

        UndoForThisProcess list = MoveTheFolder(OldCourse, Elsewhere);

        Assert.Equal(byEveryItem, (string?)RecordedOps()[0]!["listingSha"]);
        Write(Elsewhere + "/.merged_output/other.html", "<html></html>\n");
        UndoOutcome refused = list.Door().Undo();
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal!.Kind);
    }

    /// <summary>6. A move deeper down in a course lists every item: a built site's name inside it, made since, is a change. Passes before Win-24 too.</summary>
    [Fact]
    public void AMoveInsideACourseListsEveryItem()
    {
        UndoForThisProcess list = MoveTheFolder(OldCourse + "/section1", OldCourse + "/section2");
        Write(OldCourse + "/section2/.merged_output/index.html", "<html></html>\n");

        UndoOutcome refused = list.Door().Undo();
        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal!.Kind);
    }

    /// <summary>
    /// 7. Recovery of a course-folder move reads both places by the rule: with
    /// a built site made since, the course at its new place is the step made,
    /// and the course put back at its old place by hand is the step not made.
    /// MUST FAIL before Win-24 (neither).
    /// </summary>
    [Fact]
    public void RecoveryReadsBothPlacesByTheRule()
    {
        MoveTheFolder(OldCourse, NewCourse);
        Write(NewCourse + "/" + BuiltSite, "<html></html>\n");
        UndoStep step = RecordedStep();

        Assert.Equal(UndoOpState.After, StateOfTheMove(step));

        Directory.Move(Full(NewCourse), Full(OldCourse));
        Assert.Equal(UndoOpState.Before, StateOfTheMove(step));
    }

    private UndoOpState StateOfTheMove(UndoStep step)
    {
        foreach ((string path, UndoOpState state) in UndoRecovery.FileStates(step, Folder, blob: List().Journal.Blob))
        {
            if (path == step.Ops[0].PlaceName) return state;
        }
        throw new InvalidOperationException("recovery did not judge the move");
    }

    /// <summary>
    /// 8. A course-folder move the list cannot record (its clock fails) is
    /// made plainly, its swap reading the folder by the rule it was planned
    /// with: a built site there at planning moves with the course. Passes
    /// before Win-24 too (both read every item then).
    /// </summary>
    [Fact]
    public void AnUnrecordedCoursesMoveIsMadePlainlyWithItsBuiltSite()
    {
        Write(OldCourse + "/" + BuiltSite, "<html></html>\n");

        MoveTheFolder(OldCourse, NewCourse, List(new AClockThatFails()));

        Assert.False(Directory.Exists(Full(OldCourse)), "the course was not moved");
        Assert.True(File.Exists(Full(NewCourse + "/" + BuiltSite)), "the built site did not move with the course");
        Assert.Equal("# Section 1, renamed\n", File.ReadAllText(Full(NewCourse + "/" + Page)));
    }

    private sealed class AClockThatFails : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("No clock today.");
    }
}
