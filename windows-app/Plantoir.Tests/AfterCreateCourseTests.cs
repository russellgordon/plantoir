using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1165, ruling 211.13 (<c>course-management.json</c> →
/// <c>afterCreateCourse</c>): once New Course has made something, the sidebar
/// opens it and selects its Section 1; a course kept for reference is selected
/// itself. The mac's <c>AfterCreateCourseTests.swift</c>.
/// </summary>
public sealed class AfterCreateCourseTests
{
    // ---- Functions -------------------------------------------------------------------

    private static JsonArray Cases => ContractLoader.LoadJson("course-management.json")["afterCreateCourse"]!["cases"]!.AsArray();

    private static Course ACourse(string code, JsonNode sections, bool keptForReference)
    {
        var values = new JsonObject
        {
            ["course_code"] = code,
            ["course_name"] = "A Course",
            ["section_numbers"] = sections.DeepClone(),
        };
        if (keptForReference) values["kept_for_reference"] = true;
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(values.ToJsonString());
        return new Course(code, Path.Combine(Path.GetTempPath(), code), CourseConfiguration.FromBytes(bytes));
    }

    [Fact]
    public void EveryCaseSelectsWhatTheContractSays()
    {
        Assert.NotEmpty(Cases);
        foreach (JsonNode? entry in Cases)
        {
            string name = entry!["name"]!.GetValue<string>();
            Course other = ACourse("SNC2D", new JsonArray(1), keptForReference: false);
            Course made = ACourse("ICS3U", entry["sections"]!, entry["keptForReference"]!.GetValue<bool>());
            SidebarSelection expected = entry["selectsSection"] is { } section
                ? new SidebarSelection.SectionItem("ICS3U", section.GetValue<int>())
                : new SidebarSelection.CourseItem("ICS3U");
            Assert.True(expected.Equals(AfterCreateCourse.Selects("ICS3U", [other, made])), name);
            // The sidebar opens the groups a selected row sits in: the course is opened only by a selected section.
            Assert.Equal(entry["opensTheCourse"]!.GetValue<bool>(), expected is SidebarSelection.SectionItem);
        }
    }

    [Fact]
    public void ACourseThatIsNotThereSelectsNothing()
    {
        Assert.Null(AfterCreateCourse.Selects("ICS3U", [ACourse("SNC2D", new JsonArray(1), keptForReference: false)]));
    }

    /// <summary>The wizard's one way out selects it and opens the groups its row sits in.</summary>
    [Fact]
    public void TheSidebarSelectsItAndBringsItsRowOnScreen()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        int start = source.IndexOf("public async Task OpenNewCourseWizard(", StringComparison.Ordinal);
        int end = source.IndexOf("public async Task OpenAddSectionDialog(", start, StringComparison.Ordinal);
        string body = source[start..end];
        int reload = body.IndexOf("Workspace.Reload();", StringComparison.Ordinal);
        int chosen = body.IndexOf("AfterCreateCourse.Selects(code, Workspace.Courses)", StringComparison.Ordinal);
        int selected = body.IndexOf("Workspace.Selection = made;", StringComparison.Ordinal);
        int revealed = body.IndexOf("RevealTheSelection();", StringComparison.Ordinal);
        Assert.True(reload > 0 && reload < chosen && chosen < selected && selected < revealed);
    }
}
