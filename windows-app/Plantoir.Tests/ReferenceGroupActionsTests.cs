using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// What a teacher sees of the groups on the Reference Courses shelf (#827),
/// from <c>shared-rules.json → referenceCourses.groups</c>: the rows drawn,
/// Move to Group's choices, what Set School Year… asks, and when Remove Group
/// and Redo Remove Group are greyed.
/// </summary>
public sealed class ReferenceGroupActionsTests
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly DateOnly Today = new(2026, 9, 20);
    private static readonly ReferenceShelf.Place Colleagues = new ReferenceShelf.Place.Made("g-1");

    private static JsonNode Groups => ContractLoader.LoadJson("shared-rules.json")["referenceCourses"]!["groups"]!;

    // ---- Helpers -------------------------------------------------------------------

    private static Course Shelved(string folder, string code, int? year) =>
        new(folder, Path.Combine(Path.GetTempPath(), "shelf", "courses", folder), CourseConfiguration.FromDictionary(new JObject
        {
            ["course_code"] = code, ["kept_for_reference"] = true, ["reference_school_year"] = year, ["section_numbers"] = new JArray(1),
        }));

    private static ReferenceShelf.Arrangement Arrangement(string placements = "", string? noYearName = null) =>
        ReferenceShelf.Read(System.Text.Encoding.UTF8.GetBytes(
            "{\"version\": 1, " + (noYearName is null ? "" : $"\"noYearGroupName\": \"{noYearName}\", ") +
            "\"groups\": [{\"id\": \"g-2\", \"name\": \"Zeta\"}, {\"id\": \"g-1\", \"name\": \"From colleagues\"}], \"placements\": {" + placements + "}}")).Arrangement;

    private static List<string> Titles(IEnumerable<ReferenceShelf.Group> groups) => groups.Select(group => group.Title).ToList();

    // ---- What is drawn -------------------------------------------------------------

    [Fact]
    public void EveryOrderCaseOfTheContractIsDrawn()
    {
        JsonArray cases = Groups["orderCases"]!.AsArray();
        Assert.True(cases.Count >= 2);
        foreach (JsonNode? one in cases)
        {
            var courses = one!["courses"]!.AsArray().Select(course =>
                Shelved((string)course!["folder"]!, (string)course["code"]!, (int?)course["year"])).ToList();
            byte[]? file = one["file"] is { } written ? System.Text.Encoding.UTF8.GetBytes(written.ToJsonString()) : null;
            string? filter = (bool?)one["drawsEmptyMadeGroups"] == false ? "x" : null;
            var drawn = Titles(ReferenceGroupActions.GroupsToDraw(courses, ReferenceShelf.Read(file).Arrangement, filter, Today));
            Assert.True(one["expect"]!.AsArray().Select(title => title!.ToString()).SequenceEqual(drawn), $"{one["name"]}: {string.Join(", ", drawn)}");
        }
    }

    [Fact]
    public void AnEmptyGroupIsDrawnUntilTheFilterNarrowsTheListAndNoGroupDrawsNoHeading()
    {
        Assert.Equal(["From colleagues", "Zeta"], Titles(ReferenceGroupActions.GroupsToDraw([], Arrangement(), "", Today)));
        Assert.Empty(ReferenceGroupActions.GroupsToDraw([], Arrangement(), "ICS", Today));
        Assert.Empty(ReferenceGroupActions.GroupsToDraw([], ReferenceShelf.Read(null).Arrangement, "", Today));
    }

    [Fact]
    public void AYearsFoldIsRememberedAsBeforeGroupsAndAMadeGroupsByItsId()
    {
        Assert.Equal("|reference|2025", ReferenceGroupActions.FoldKey(new ReferenceShelf.Place.Year(2025)));
        Assert.Equal("|reference|other", ReferenceGroupActions.FoldKey(new ReferenceShelf.Place.NoYear()));
        Assert.Equal("|reference|group|g-1", ReferenceGroupActions.FoldKey(Colleagues));
        Assert.False(ReferenceGroupActions.MayBeRenamed(new ReferenceShelf.Place.Year(2025)));
        Assert.True(ReferenceGroupActions.MayBeRenamed(new ReferenceShelf.Place.NoYear()));
        Assert.True(ReferenceGroupActions.MayBeRenamed(Colleagues));
    }

    [Fact]
    public void TheSummaryNamesOnlyAGroupTheTeacherMade()
    {
        Course course = Shelved("ICS3U-2025", "ICS3U", 2025);
        Assert.Null(ReferenceGroupActions.MadeGroupNameOf(course, Arrangement(), Today));
        Assert.Equal("From colleagues", ReferenceGroupActions.MadeGroupNameOf(course, Arrangement("\"ICS3U-2025\": \"g-1\""), Today));
    }

    // ---- Move to Group -------------------------------------------------------------

    [Fact]
    public void MoveToGroupOffersItsYearFirstThenTheGroupsAToZWithItsOwnMarked()
    {
        Course course = Shelved("ICS3U-2025", "ICS3U", 2025);
        var targets = ReferenceGroupActions.MoveTargets(course, Arrangement("\"ICS3U-2025\": \"g-1\""), Today);
        Assert.Equal(["2025–26", "From colleagues", "Zeta"], targets.Select(target => target.Title));
        Assert.Equal([false, true, false], targets.Select(target => target.IsCurrent));

        // A course with no school year goes back to the group for those, by the name the teacher gave it.
        var noYear = ReferenceGroupActions.MoveTargets(Shelved("ADA1O-REF", "ADA1O", null), Arrangement(noYearName: "Example courses"), Today);
        Assert.Equal(("Example courses", true), (noYear[0].Title, noYear[0].IsCurrent));
    }

    // ---- Set School Year -----------------------------------------------------------

    [Fact]
    public void ACourseInAMadeGroupIsAskedNoYearRuleAndOneInTheYearIs()
    {
        Course last = Shelved("ICS3U-2025", "ICS3U", 2025), older = Shelved("ICS3U-2024", "ICS3U", 2024);
        Course[] all = [last, older];
        Assert.NotNull(ReferenceGroupActions.YearTrouble(older, 2025, all, Arrangement(), Today));
        Assert.Null(ReferenceGroupActions.YearTrouble(older, 2025, all, Arrangement("\"ICS3U-2024\": \"g-1\""), Today));
        // The one in the way has left the year for a group: the year is free.
        Assert.Null(ReferenceGroupActions.YearTrouble(older, 2025, all, Arrangement("\"ICS3U-2025\": \"g-1\""), Today));
    }

    // ---- Remove Group --------------------------------------------------------------

    [Fact]
    public void RemoveGroupIsGreyedWhileACourseIsBusyOrOpenInObsidianOrTheGroupsCannotBeChanged()
    {
        Course course = Shelved("ICS3U-2025", "ICS3U", 2025);
        ReferenceShelf.Reading readable = new(ReferenceShelf.ReadingKind.Read, Arrangement());
        bool May(ReferenceShelf.Reading? reading = null, bool removing = false, bool busy = false, string? vault = null) =>
            ReferenceGroupActions.MayRemove(reading ?? readable, removing, [course], _ => busy, vault is null ? [] : [vault]);

        Assert.True(May());
        Assert.True(May(vault: Path.Combine(Path.GetTempPath(), "another")));
        Assert.False(May(busy: true));
        Assert.False(May(removing: true));
        Assert.False(May(vault: course.DirectoryPath));
        Assert.False(May(vault: Path.Combine(course.DirectoryPath, "section1")));
        Assert.False(May(new ReferenceShelf.Reading(ReferenceShelf.ReadingKind.Newer, Arrangement())));
        Assert.True(ReferenceGroupActions.MayRemove(readable, false, [], _ => true, []));   // an empty group just goes
    }

    [Fact]
    public void RedoRemoveGroupIsGreyedStillNamedWhileACourseIsOpenInObsidian()
    {
        string folder = Path.Combine(Path.GetTempPath(), "shelf");
        var redo = new UndoMenuJudged
        {
            Backward = false, IsEnabled = true, Name = "Remove Group", Seq = 4, WorkingFolder = folder, CoursesRemoved = ["ICS3U-2025"],
        };
        string open = Path.Combine(folder, "courses", "ICS3U-2025");
        Assert.True(EditUndoObsidian.WithTheGroupsCoursesOpen(redo, () => []).IsEnabled);
        UndoMenuJudged greyed = EditUndoObsidian.WithTheGroupsCoursesOpen(redo, () => [open]);
        Assert.False(greyed.IsEnabled);
        Assert.Equal("Remove Group", greyed.Name);
        // Only a step that takes courses out with no course of its own is asked about.
        Assert.True(EditUndoObsidian.WithTheGroupsCoursesOpen(redo with { CoursesRemoved = [] }, () => throw new InvalidOperationException()).IsEnabled);
    }

    [Theory]
    [InlineData("ICS3U-2025", "Plantoir deploy ICS3U-2025 section 1 0a1b2c3d", true)]
    [InlineData("CS Club-2025", "Plantoir deploy CS-CLUB-2025 section 2 0a1b2c3d", true)]
    [InlineData("ICS3U", "Plantoir deploy ICS3U-2025 section 1 0a1b2c3d", false)]
    public void ABandsDeployIsToldByItsWholeCourseName(string course, string task, bool isItsOwn) =>
        Assert.Equal(isItsOwn, RemovalBannerMove.IsADeployOf(course, "scheduledDeploy:" + task));
}
