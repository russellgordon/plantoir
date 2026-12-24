using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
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
        foreach (string code in new[] { "ICS3U", "MPM2D" })
        {
            string directory = Path.Combine(courses, code + "-2025");
            Directory.CreateDirectory(Path.Combine(directory, "section1"));
            File.WriteAllText(Path.Combine(directory, "section1", "index.md"), "# Section 1\n");
            File.WriteAllText(Path.Combine(directory, "course_config.json"),
                $"{{\"course_code\": \"{code}\", \"course_name\": \"{code}\", \"num_sections\": 1, \"section_numbers\": [1], " +
                "\"shared_folders\": [], \"per_section_folders\": [], \"shared_files\": [], \"per_section_files\": [], " +
                "\"kept_for_reference\": true, \"reference_school_year\": 2025}");
        }
    }

    private static bool Becomes(Func<bool> question, int seconds = 15) =>
        Retry.WhileFalse(question, TimeSpan.FromSeconds(seconds), TimeSpan.FromMilliseconds(250)).Result;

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
        Retry.WhileNull(() => MenuItemNamed(app, name), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250)).Result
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

    [UiFact]
    public void ACourseIsMovedIntoAGroupAndTheGroupRemovedAndBroughtBack()
    {
        using var app = new DrivenApp(WriteCourses);
        string id = MakeAGroup(app, "From colleagues");
        app.RightClickMiddleOf(app.Find("sidebar-ICS3U-2025", "the course's row"));
        AutomationElement move = OpenItem(app, Said("moveToGroupMenuItem"));
        move.Patterns.ExpandCollapse.Pattern.Expand();
        FlaUI.Core.Input.Mouse.Click(DrivenApp.MiddleOf(OpenItem(app, "From colleagues")));
        Assert.True(Becomes(() => (string?)Shelf(app)["placements"]?["ICS3U-2025"] == id), "the course was never moved");
        Assert.True(Becomes(() => app.Find("referenceGroup-" + id, "the group").FindFirstDescendant(cf => cf.ByAutomationId("sidebar-ICS3U-2025")) is not null),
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
}
