using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The groups on the Reference Courses shelf in the running app (#827): the
/// heading's button, a group made, filled, renamed and removed, and each taken
/// back by Edit ▸ Undo.
/// </summary>
[Collection("drives the real app")]
public class ReferenceGroupsUiTests
{
    // ---- Functions -------------------------------------------------------------------

    private static string Said(string key) => EndToEnd.Contract()["referenceCourses"]!["groups"]!["wording"]![key]!.ToString();

    private static void WriteCourses(string courses)
    {
        foreach (string code in new[] { "ICS3U", "MPM2D" }) WriteCourse(courses, code);
    }

    private static void WriteCourse(string courses, string code)
    {
        string directory = Path.Combine(courses, code + "-2025");
        Directory.CreateDirectory(Path.Combine(directory, "section1"));
        File.WriteAllText(Path.Combine(directory, "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $"{{\"course_code\": \"{code}\", \"course_name\": \"{code}\", \"num_sections\": 1, \"section_numbers\": [1], " +
            "\"shared_folders\": [], \"per_section_folders\": [], \"shared_files\": [], \"per_section_files\": [], " +
            "\"kept_for_reference\": true, \"reference_school_year\": 2025}");
    }

    private static bool Becomes(Func<bool> question, int? seconds = null) =>
        Retry.WhileFalse(question, seconds is { } given ? TimeSpan.FromSeconds(given) : DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;

    private static JsonObject Shelf(DrivenApp app)
    {
        string path = Path.Combine(app.WorkspacePath, "courses", ".internal", "reference-shelf.json");
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))!.AsObject() : new JsonObject(); }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { return new JsonObject(); }
    }

    private static JsonArray GroupsOf(DrivenApp app) => Shelf(app)["groups"] as JsonArray ?? new JsonArray();

    private static AutomationElement? MenuItemNamed(DrivenApp app, string name) =>
        app.Window.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)))
        ?? app.Desktop.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)).And(cf.ByProcessId(app.ProcessId)));

    private static AutomationElement OpenItem(DrivenApp app, string name) =>
        Retry.WhileNull(() => MenuItemNamed(app, name), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"no menu offered \"{name}\"");

    /// <summary>New Group… from the heading's own button, and the name typed.</summary>
    private static string MakeAGroup(DrivenApp app, string name)
    {
        AutomationElement heading = app.Find("referenceShelfHeadingMenu", "the heading's button");
        Assert.Equal(Said("headingMenuLabel"), heading.Name);
        heading.AsButton().Invoke();
        DrivenApp.PressMenuItem(OpenItem(app, Said("newGroupMenuItem")));
        NameIt(app, name);
        Assert.True(Becomes(() => GroupsOf(app).Any(group => (string?)group!["name"] == name)), "the group was never made");
        return (string)GroupsOf(app).First(group => (string?)group!["name"] == name)!["id"]!;
    }

    private static void NameIt(DrivenApp app, string name)
    {
        app.Find("referenceGroupName", "the group's name").Patterns.Value.Pattern.SetValue(name);
        AutomationElement act = app.Find("PrimaryButton", "the dialog's button");
        Assert.True(Becomes(() => act.IsEnabled), "the name was not accepted");
        act.AsButton().Invoke();
        Assert.True(Becomes(() => app.OpenDialog() is null), "the dialog never closed");
    }

    /// <summary>Which of <paramref name="ids"/> are live in the Course menu now; the menu is closed again.</summary>
    private static List<string> LiveInTheCourseMenu(DrivenApp app, params string[] ids)
    {
        app.BringToFront();
        AutomationElement top = app.Window.FindFirstDescendant(cf => cf.ByName("Course").And(cf.ByControlType(ControlType.MenuItem)))!;
        top.Patterns.ExpandCollapse.Pattern.Expand();
        var live = new List<string>();
        foreach (string id in ids)
        {
            AutomationElement? item = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(id)), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
            Assert.True(item is not null, "the Course menu has no " + id);
            if (item!.IsEnabled) live.Add(id);
        }
        top.Patterns.ExpandCollapse.Pattern.Collapse();
        Assert.True(Becomes(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(ids[0])) is null), "the Course menu did not close");
        return live;
    }

    private static readonly string[] GroupAndCourseItems = ["courseRenameGroup", "courseRemoveGroup", "courseSetSchoolYear", "courseMoveToGroup", "courseBackUpNow", "courseRemoveCourse"];

    /// <summary>
    /// A real click on the shelf heading's triangle, which only folds or opens it (ruling 211.1).
    /// The triangle is no element of its own; it is drawn before the row's icon and title, so a
    /// third of the way from the row's edge to the title is inside it at every display scale.
    /// </summary>
    private static void ClickTheTriangle(DrivenApp app, ExpandCollapseState becomes)
    {
        AutomationElement heading = app.Find("referenceGroup", "the shelf's heading");
        AutomationElement title = heading.FindFirstDescendant(cf => cf.ByName(ReferenceCourse.GroupTitle).And(cf.ByControlType(ControlType.Text)))
                                  ?? throw new Xunit.Sdk.XunitException("the shelf's heading has no title");
        var row = heading.BoundingRectangle;
        var words = title.BoundingRectangle;
        app.BringToFront();
        Mouse.Click(new System.Drawing.Point(row.Left + (words.Left - row.Left) / 3, words.Top + words.Height / 2));
        Assert.True(Becomes(() => app.Find("referenceGroup", "the shelf's heading").Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault == becomes),
                    $"a click on the heading's triangle did not make it {becomes}");
    }

    private static bool ShowsNothingSelected(DrivenApp app) =>
        app.Window.FindFirstDescendant(cf => cf.ByName("Select a Course or Section")) is not null;

    /// <summary>
    /// A real click on a row that is not the selected one, and what it does: the row is selected
    /// and has the keyboard. A key typed before that goes to the row that had it, and the click
    /// then lands after the key (the pointer and the keyboard reach the window by different ways).
    /// </summary>
    private static void SelectTheRow(DrivenApp app, string automationId, string what)
    {
        app.ClickMiddleOf(app.Find(automationId, what));
        Assert.True(Becomes(() => app.FindOrNull(automationId, TimeSpan.Zero)?.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true),
                    $"a click on {what} did not select it");
        Assert.True(Becomes(() => app.FindOrNull(automationId, TimeSpan.Zero)?.Properties.HasKeyboardFocus.ValueOrDefault == true),
                    $"{what} was clicked and selected but does not have the keyboard");
    }

    /// <summary>Whether the course's row is drawn under the group's: the rows of the sidebar are one flat list to UI Automation, never one inside another.</summary>
    private static bool IsDrawnUnder(DrivenApp app, string course, string group)
    {
        AutomationElement? above = app.FindOrNull(group, TimeSpan.Zero), below = app.FindOrNull(course, TimeSpan.Zero);
        return above is not null && below is not null
               && below.Properties.BoundingRectangle.ValueOrDefault.Top > above.Properties.BoundingRectangle.ValueOrDefault.Top;
    }

    private static void Undo(DrivenApp app) => EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");

    [UiFact]
    public void AGroupIsMadeEmptyRenamedAndTakenBack()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id) is not null), "an empty group was not drawn");

        app.PressRowMenuItem("referenceGroup-" + id, Said("renameGroupMenuItem"));
        AutomationElement field = app.Find("referenceGroupName", "the group's name");
        field.Patterns.Value.Pattern.SetValue("2025-26");
        Assert.True(Becomes(() => app.FindOrNull("referenceGroupNameProblem", TimeSpan.FromMilliseconds(400))?.Name == Said("nameIsAYear")), "a school year was not refused as a name");
        Assert.False(app.Find("PrimaryButton", "Rename").IsEnabled);
        NameIt(app, "Shared with me");
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id)?.Name == "Shared with me"), "the row kept its old name");

        Undo(app);
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id)?.Name == "From colleagues"), "Undo did not put the name back");
        Undo(app);
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromMilliseconds(400)) is null), "Undo did not take the group away");
    }

    /// <summary>
    /// Rulings 210 and 211.1: a group's row is selected like any other, by a
    /// click or the arrow keys; the Course menu acts on the row selected and
    /// dims what cannot; the window shows what it shows with nothing selected;
    /// and a group folded out of sight is acted on by nothing.
    /// </summary>
    [UiFact]
    public void AGroupsRowIsSelectedAndTheCourseMenuActsOnIt()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        string course = "sidebar-MPM2D-2025", group = "referenceGroup-" + id;

        // A click: the group's own two items are live, a course's are not.
        app.ClickMiddleOf(app.Find(course, "a course's row"));
        Assert.True(Becomes(() => !ShowsNothingSelected(app)), "the course was never selected");
        app.ClickMiddleOf(app.Find(group, "the group's row"));
        Assert.True(Becomes(() => ShowsNothingSelected(app)), "a selected group does not show \"Select a Course or Section\"");
        Assert.Equal(["courseRenameGroup", "courseRemoveGroup"], LiveInTheCourseMenu(app, GroupAndCourseItems));

        // The arrow keys: up from the group is a course (or its section), never the group still.
        // The course first, so that the click on the group is seen to land before the key is typed.
        SelectTheRow(app, course, "the course's row");
        SelectTheRow(app, group, "the group's row");
        Keyboard.Type(VirtualKeyShort.UP);
        Assert.True(Becomes(() => !ShowsNothingSelected(app)), "the arrow key moved the highlight and not the selection");
        Assert.DoesNotContain("courseRemoveGroup", LiveInTheCourseMenu(app, GroupAndCourseItems));

        // A right-click on the group while a course is selected acts on the group.
        SelectTheRow(app, group, "the group's row");
        SelectTheRow(app, course, "the course's row");
        Assert.Equal(["courseSetSchoolYear", "courseMoveToGroup", "courseBackUpNow", "courseRemoveCourse"], LiveInTheCourseMenu(app, GroupAndCourseItems));
        app.PressRowMenuItem(group, Said("renameGroupMenuItem"));
        NameIt(app, "Shared with me");
        Assert.True(Becomes(() => app.FindOrNull(group)?.Name == "Shared with me"), "the row kept its old name");
        // Its row was made again, and is the selected one still.
        Assert.Equal(["courseRenameGroup", "courseRemoveGroup"], LiveInTheCourseMenu(app, GroupAndCourseItems));
        Assert.True(Becomes(() => app.Find(group, "the group's row").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault), "the renamed group's row lost its highlight");

        // Folded out of sight: no command acts on it. Open again: they do. By a real click
        // on the triangle: a fold with no pointer or key behind it is opened again (Tree_Collapsed).
        ClickTheTriangle(app, ExpandCollapseState.Collapsed);
        Assert.True(Becomes(() => LiveInTheCourseMenu(app, GroupAndCourseItems).Count == 0), "a group under a folded heading can still be acted on");
        ClickTheTriangle(app, ExpandCollapseState.Expanded);
        Assert.True(Becomes(() => LiveInTheCourseMenu(app, GroupAndCourseItems).Count == 2), "the group's items did not come back with its row");

        // The Course menu's Remove Group removes that group and no course.
        EndToEnd.PressMenuBarItem(app, "Course", "courseRemoveGroup");
        Assert.True(Becomes(() => app.FindOrNull(group, TimeSpan.FromMilliseconds(400)) is null, seconds: 60), "Remove Group did not remove the selected group");
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(app.WorkspacePath, "courses"), "*-2025").Length);
    }

    /// <summary>
    /// A heading is not a selection, as on the mac: a click on its words leaves the open page
    /// and the highlight where they were, and the arrow keys on one leave the page, while the
    /// Course menu acts on nothing.
    /// </summary>
    [UiFact]
    public void AHeadingClickedOrPassedLeavesTheOpenPage()
    {
        using var app = new DrivenApp(WriteCourses);
        string[] aCourses = ["courseSetSchoolYear", "courseMoveToGroup", "courseBackUpNow", "courseRemoveCourse"];
        app.ClickMiddleOf(app.Find("sidebar-ICS3U-2025", "a course's row"));
        Assert.True(Becomes(() => !ShowsNothingSelected(app)), "the course was never selected");

        app.ClickMiddleOf(app.Find("referenceGroup", "the shelf's heading"));
        Assert.True(Becomes(() => app.Find("sidebar-ICS3U-2025", "a course's row").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault),
                    "a click on a heading took the highlight from the selected course");
        Assert.False(ShowsNothingSelected(app), "a click on a heading closed the open page");
        Assert.Equal(aCourses, LiveInTheCourseMenu(app, GroupAndCourseItems));

        // Home is the first heading, "Courses & Clubs".
        // From the other course's row, so that the click is seen to land before the key is typed.
        SelectTheRow(app, "sidebar-MPM2D-2025", "the other course's row");
        Keyboard.Type(VirtualKeyShort.HOME);
        Assert.True(Becomes(() => !app.Find("sidebar-MPM2D-2025", "the other course's row").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault),
                    "Home did not move the highlight to the first heading");
        Assert.False(ShowsNothingSelected(app), "a heading reached with the keyboard closed the open page");
        Assert.Empty(LiveInTheCourseMenu(app, GroupAndCourseItems));
    }

    /// <summary>The Delete key on a group's row is Remove Group (<c>sidebarDeleteKey</c>), asked nothing.</summary>
    [UiFact]
    public void TheDeleteKeyRemovesTheSelectedGroup()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        SelectTheRow(app, "referenceGroup-" + id, "the group's row");
        Keyboard.Type(VirtualKeyShort.DELETE);
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromMilliseconds(400)) is null, seconds: 60), "Delete did not remove the group");
        Assert.Null(app.OpenDialog());
        Undo(app);
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromSeconds(1)) is not null, seconds: 60), "Undo did not bring the group back");
    }

    /// <summary>Rulings 213.8 and 213.9: F2 opens Rename Group on the selected group, and the − button removes it; a school year's own group answers neither.</summary>
    [UiFact]
    public void F2RenamesAndTheMinusButtonRemovesTheSelectedGroup()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        bool MinusIs(bool enabled) => Becomes(() => app.Find("removeSelectedButton", "the − button").IsEnabled == enabled);

        app.ClickMiddleOf(app.Find("referenceYear-2025", "the school year's row"));
        // The click has landed first: − may be grey already.
        Assert.True(Becomes(() => app.Find("referenceYear-2025", "the school year's row").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault),
                    "the school year's row was not selected");
        Assert.True(MinusIs(false), "− is offered on a school year's own group");
        Keyboard.Type(VirtualKeyShort.F2);

        app.ClickMiddleOf(app.Find("referenceGroup-" + id, "the group's row"));
        Assert.True(app.OpenDialog() is null, "F2 opened a dialog on a school year's own group");
        Assert.True(MinusIs(true), "− is grey on a group the teacher made");
        Keyboard.Type(VirtualKeyShort.F2);
        Assert.Equal("From colleagues", app.Find("referenceGroupName", "the group's name").Patterns.Value.Pattern.Value.Value);
        NameIt(app, "Shared with me");
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id)?.Name == "Shared with me"), "F2 did not rename the group");

        Assert.True(MinusIs(true), "− went grey after the rename");
        app.Find("removeSelectedButton", "the − button").AsButton().Invoke();
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromMilliseconds(400)) is null, seconds: 60), "− did not remove the group");
        Assert.Null(app.OpenDialog());
        Undo(app);
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromSeconds(1)) is not null, seconds: 60), "Undo did not bring the group back");
    }

    [UiFact]
    public void ACourseIsMovedIntoAGroupAndTheGroupRemovedAndBroughtBack()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.Zero) is not null), "the group was not drawn");
        Assert.False(IsDrawnUnder(app, "sidebar-ICS3U-2025", "referenceGroup-" + id), "the course is under the group before it is moved");
        app.RightClickMiddleOf(app.Find("sidebar-ICS3U-2025", "the course's row"));
        AutomationElement move = OpenItem(app, Said("moveToGroupMenuItem"));
        move.Patterns.ExpandCollapse.Pattern.Expand();
        // Pressed through its own pattern: a click by the mouse can land while the submenu is still opening.
        AutomationElement toTheGroup = OpenItem(app, "From colleagues");
        if (toTheGroup.Patterns.Toggle.IsSupported) toTheGroup.Patterns.Toggle.Pattern.Toggle();
        else DrivenApp.PressMenuItem(toTheGroup);
        Assert.True(Becomes(() => (string?)Shelf(app)["placements"]?["ICS3U-2025"] == id), "the course was never moved");
        Assert.True(Becomes(() => IsDrawnUnder(app, "sidebar-ICS3U-2025", "referenceGroup-" + id)),
            "the course is not drawn in its group");

        app.PressRowMenuItem("referenceGroup-" + id, Said("removeGroupMenuItem"));
        string course = Path.Combine(app.WorkspacePath, "courses", "ICS3U-2025");
        Assert.True(Becomes(() => !Directory.Exists(course), seconds: 60), "the course never went to Archived");
        Assert.Null(app.OpenDialog());   // nothing is asked
        Assert.True(Becomes(() => app.FindOrNull("referenceGroup-" + id, TimeSpan.FromMilliseconds(400)) is null), "the group is still drawn");

        Undo(app);
        Assert.True(Becomes(() => Directory.Exists(course) && app.FindOrNull("referenceGroup-" + id, TimeSpan.FromSeconds(1)) is not null, seconds: 60),
            "Undo did not bring the group and its course back");
    }

    /// <summary>#1002, rulings 23 and 79: a removed group is in Archived, folded, holding its course; Restore on its page brings both back with nothing asked, and Undo puts them in Archived again.</summary>
    [UiFact]
    public void ARemovedGroupIsInArchivedAndRestoreBringsItBack()
    {
        string id = "g-0000a1c0";
        using var app = new DrivenApp(courses =>
        {
            WriteCourses(courses);
            Directory.CreateDirectory(Path.Combine(courses, ".internal"));
            File.WriteAllText(Path.Combine(courses, ".internal", "reference-shelf.json"),
                $"{{\"version\": 1, \"groups\": [{{\"id\": \"{id}\", \"name\": \"From colleagues\"}}], \"placements\": {{\"ICS3U-2025\": \"{id}\"}}}}");
        });
        string course = Path.Combine(app.WorkspacePath, "courses", "ICS3U-2025");
        string archivedRow = "archivedGroup-" + id, shelfRow = "referenceGroup-" + id;
        app.PressRowMenuItem(shelfRow, Said("removeGroupMenuItem"));
        Assert.True(Becomes(() => !Directory.Exists(course), seconds: 60), "the course never went to Archived");

        AutomationElement archived = app.Find("archivedGroup", "Archived");
        if (archived.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            archived.Patterns.ExpandCollapse.Pattern.Expand();
        SelectTheRow(app, archivedRow, "the group's row in Archived");
        Assert.True(app.FindOrNull("archived-ICS3U-2025", TimeSpan.Zero) is null, "the group in Archived is not folded");
        app.Find(archivedRow, "the group's row in Archived").Patterns.ExpandCollapse.Pattern.Expand();
        Assert.True(Becomes(() => IsDrawnUnder(app, "archived-ICS3U-2025", archivedRow)), "the group does not hold its course");

        AutomationElement restore = Retry.WhileNull(
            () => app.Window.FindFirstDescendant(cf => cf.ByName("Restore").And(cf.ByControlType(ControlType.Button))),
            DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result
            ?? throw new Xunit.Sdk.XunitException("the group's page has no Restore");
        // A group of one course says it as that course's own page does (ruling 269.2).
        Assert.True(app.Window.FindFirstDescendant(cf => cf.ByName("Delete Archive").And(cf.ByControlType(ControlType.Button))) is not null,
            "the group's page has no Delete Archive");
        restore.AsButton().Invoke();
        Assert.True(Becomes(() => Directory.Exists(course) && (string?)Shelf(app)["placements"]?["ICS3U-2025"] == id, seconds: 60), "Restore did not bring the group back");
        Assert.Null(app.OpenDialog());
        Assert.True(Becomes(() => app.FindOrNull(shelfRow, TimeSpan.Zero)?.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true),
            "the restored group is not selected");
        Assert.True(Becomes(() => IsDrawnUnder(app, "sidebar-ICS3U-2025", shelfRow)), "the restored group is not open on its course");
        Assert.True(app.FindOrNull(archivedRow, TimeSpan.Zero) is null, "the group is still in Archived");

        Undo(app);
        Assert.True(Becomes(() => !Directory.Exists(course) && app.FindOrNull(archivedRow, TimeSpan.FromSeconds(1)) is not null, seconds: 60),
            "Undo did not put the group back in Archived");
    }

    /// <summary>
    /// #1002, ruling 269.2: a group in Archived is deleted whole by each of its
    /// doors (its page, the Delete key, its row's menu, the Course menu), named
    /// with its number, with nothing asked and nothing left selected; and one
    /// Undo brings the group back with both archives.
    /// </summary>
    [UiFact]
    public void AGroupInArchivedIsDeletedWholeByEveryDoorAndOneUndoBringsItBack()
    {
        const string id = "g-0000a1c1", archivedRow = "archivedGroup-" + id, title = "Delete 2 Archives";
        using var app = new DrivenApp(courses =>
        {
            WriteCourses(courses);
            WriteCourse(courses, "ICS4U");   // stays, so nothing selected says "Select a Course or Section"
            Directory.CreateDirectory(Path.Combine(courses, ".internal"));
            File.WriteAllText(Path.Combine(courses, ".internal", "reference-shelf.json"),
                $"{{\"version\": 1, \"groups\": [{{\"id\": \"{id}\", \"name\": \"From colleagues\"}}], \"placements\": {{\"ICS3U-2025\": \"{id}\", \"MPM2D-2025\": \"{id}\"}}}}");
        });
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups");
        int Archives() => Directory.Exists(backups) ? Directory.GetFiles(backups, "*.zip", SearchOption.AllDirectories).Length : 0;
        app.PressRowMenuItem("referenceGroup-" + id, Said("removeGroupMenuItem"));
        Assert.True(Becomes(() => Archives() == 2, seconds: 60), "the two courses never went to Archived");
        AutomationElement archived = app.Find("archivedGroup", "Archived");
        if (archived.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            archived.Patterns.ExpandCollapse.Pattern.Expand();

        AutomationElement? OnThePage(string name) => app.Window.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.Button)));
        (string Door, Action Press)[] doors =
        [
            ("its page", () =>
            {
                Assert.True(Becomes(() => OnThePage(title) is not null && OnThePage("Restore") is not null), "the group's page has not both buttons");
                OnThePage(title)!.AsButton().Invoke();
            }),
            ("the Delete key", () => Keyboard.Type(VirtualKeyShort.DELETE)),
            ("its row's menu", () => app.PressRowMenuItem(archivedRow, title)),
            ("the Course menu", () =>
            {
                AutomationElement item = MenuBar.Open(app, "Course", "courseDeleteArchive")["courseDeleteArchive"];
                Assert.Equal(title, item.Name);
                DrivenApp.PressMenuItem(item);
            }),
        ];
        foreach ((string door, Action press) in doors)
        {
            SelectTheRow(app, archivedRow, "the group's row in Archived");
            press();
            Assert.True(Becomes(() => Archives() == 0 && app.FindOrNull(archivedRow, TimeSpan.Zero) is null, seconds: 60), door + " did not delete the whole group");
            Assert.Null(app.OpenDialog());   // nothing is asked
            Assert.True(Becomes(() => ShowsNothingSelected(app)), door + " left a page of a group that is gone");
            EndToEnd.PressEditItemOnceLit(app, "editUndo", "Undo Delete Archive");
            Assert.True(Becomes(() => Archives() == 2 && app.FindOrNull(archivedRow, TimeSpan.FromSeconds(1)) is not null, seconds: 60),
                "one Undo did not bring the group back whole after " + door);
        }
    }

    /// <summary>#1002 d, ruling 79: a course in Archived opens on the sections its zip holds; a section there has a page and no command.</summary>
    [UiFact]
    public void AnArchivedCourseOpensOnItsSectionsWhichHaveNoCommand()
    {
        using var app = new DrivenApp(courses =>
        {
            WriteCourses(courses);
            string archives = Path.Combine(courses, "_backups", "ICS3U");
            Directory.CreateDirectory(archives);
            using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.Open(
                Path.Combine(archives, "ICS3U_2026-08-10_101500.zip"), System.IO.Compression.ZipArchiveMode.Create);
            using var settings = new StreamWriter(zip.CreateEntry("ICS3U/course_config.json").Open());
            settings.Write("{\"course_code\": \"ICS3U\", \"num_sections\": 2, \"section_numbers\": [1, 2]}");
        });
        const string course = "archived-ICS3U", first = "archived-ICS3U-section1", second = "archived-ICS3U-section2";
        AutomationElement archived = app.Find("archivedGroup", "Archived");
        if (archived.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            archived.Patterns.ExpandCollapse.Pattern.Expand();
        SelectTheRow(app, course, "the archived course");
        Assert.True(app.FindOrNull(second, TimeSpan.Zero) is null, "the archived course is not folded");
        // What the section's row is judged against: the course's own menu does open.
        app.RightClickMiddleOf(app.Find(course, "the archived course"));
        OpenItem(app, "Restore");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Becomes(() => MenuItemNamed(app, "Restore") is null), "the course's menu did not close");

        // Opened as a teacher does, never by the pattern's Expand, which opens a row with no chevron too:
        // a row WinUI thinks has nothing under it is a leaf, and the Right arrow does nothing on it.
        ExpandCollapseState StateOf(string row) => app.Find(row, row).Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault;
        Assert.Equal(ExpandCollapseState.Collapsed, StateOf(course));
        SelectTheRow(app, course, "the archived course");
        Keyboard.Type(VirtualKeyShort.RIGHT);
        Assert.True(Becomes(() => IsDrawnUnder(app, first, course) && IsDrawnUnder(app, second, first)), "the course does not open on its sections");

        Assert.Equal(ExpandCollapseState.LeafNode, StateOf(second));

        SelectTheRow(app, second, "the section in Archived");
        Assert.True(Becomes(() => app.Window.FindFirstDescendant(cf => cf.ByName("ICS3U — Section 2").And(cf.ByControlType(ControlType.Text))) is not null),
            "the section has no page");
        foreach (string button in new[] { "Restore", "Delete Archive" })
            Assert.True(app.Window.FindFirstDescendant(cf => cf.ByName(button).And(cf.ByControlType(ControlType.Button))) is null, "the section's page offers " + button);
        Assert.False(app.Find("removeSelectedButton", "the − button").IsEnabled, "− is offered on a section in Archived");
        app.RightClickMiddleOf(app.Find(second, "the section in Archived"));
        Assert.False(Becomes(() => MenuItemNamed(app, "Restore") is not null, seconds: 2), "a section in Archived has a menu");
    }
}
