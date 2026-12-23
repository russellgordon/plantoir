using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #1002 in the real window: Remove Section and Restore from Archive ask
/// nothing, and a section restored into a FOLDED course is unfolded into view
/// and selected (Round 42 numbers 3, 4 and 24).
/// </summary>
[Collection("drives the real app")]
public class RemoveAndRestoreAskNothingUiTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private const string Section = "sidebar-ICS3U-section2";

    private static void TwoSections(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, "ICS3U");
        foreach (int section in new[] { 1, 2 })
        {
            Directory.CreateDirectory(Path.Combine(dir, "section" + section));
            File.WriteAllText(Path.Combine(dir, "section" + section, "index.md"), "# Section\n", new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            """{ "course_code": "ICS3U", "course_name": "Computer Science", "num_sections": 2, "section_numbers": [1, 2], "shared_folders": [], "per_section_folders": [], "shared_files": [], "per_section_files": [] }""",
            new UTF8Encoding(false));
    }

    private static void Press(DrivenApp app, VirtualKeyShort key)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(key);
    }

    private static bool Gone(DrivenApp app, string id) =>
        Retry.WhileFalse(() => app.FindOrNull(id, TimeSpan.Zero) is null, Patience, TimeSpan.FromMilliseconds(200)).Result;

    [UiFact]
    public void ASectionGoesAtOnce_AndComesBackSelectedInAFoldedCourse()
    {
        using var app = new DrivenApp(TwoSections);
        app.SelectSection("ICS3U", 2);
        Press(app, VirtualKeyShort.DELETE);
        Assert.True(Gone(app, Section), $"Delete left Section 2 there; on screen: {app.OpenDialog()?.Name ?? "no question"}");
        Assert.True(app.OpenDialog() is null, "Remove Section asked a question");

        // Folded with the keyboard, as a teacher does: a fold with no input on the tree is undone by the sidebar.
        app.SelectCourse("ICS3U");
        Press(app, VirtualKeyShort.LEFT);
        Assert.True(Gone(app, "sidebar-ICS3U-section1"), "the course did not fold");

        var archived = app.Find("archivedGroup", "the Archived group");
        if (archived.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            archived.Patterns.ExpandCollapse.Pattern.Expand();
        var row = Retry.WhileNull(() => app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem))
                                              .FirstOrDefault(item => (item.Properties.AutomationId.ValueOrDefault ?? "").StartsWith("archived-", StringComparison.Ordinal)),
                                  Patience).Result;
        Assert.True(row is not null, "the removed section is not listed under Archived");
        app.ClickMiddleOf(row!);
        DrivenApp.PressMenuItem(MenuBar.Open(app, "File", "fileRestoreFromArchive")["fileRestoreFromArchive"]);

        var back = Retry.WhileNull(() => app.FindOrNull(Section, TimeSpan.Zero) is { } found
                                         && !found.IsOffscreen && found.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault ? found : null,
                                   Patience, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(app.OpenDialog() is null, "Restore from Archive asked a question");
        Assert.True(back is not null, "the restored section is not selected in view");
    }
}
