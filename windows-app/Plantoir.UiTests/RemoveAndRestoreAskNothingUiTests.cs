using System.Runtime.InteropServices;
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

    /// <summary>A look that times out has not answered: "not yet", as <see cref="DrivenApp.FindOrNull"/> has it.</summary>
    private static T? Look<T>(Func<T?> look) where T : class
    {
        try { return look(); }
        catch (COMException) { return null; }
    }

    private static AutomationElement? ArchivedRow(DrivenApp app) =>
        app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem))
                  .FirstOrDefault(item => (item.Properties.AutomationId.ValueOrDefault ?? "").StartsWith("archived-", StringComparison.Ordinal));

    /// <summary>
    /// Clicks the archived row until its pane shows Restore, which is what
    /// says the row is selected: File ▸ Restore from Archive is grey until
    /// then. A click can miss while the group is still opening, so it is
    /// checked and made again, as <see cref="DrivenApp.SelectCourse"/> does.
    /// </summary>
    private static void SelectTheArchivedRow(DrivenApp app)
    {
        const int Tries = 3;
        for (int attempt = 1; attempt <= Tries; attempt++)
        {
            var row = Retry.WhileNull(() => Look(() => ArchivedRow(app)), Patience, TimeSpan.FromMilliseconds(200)).Result;
            Assert.True(row is not null, "the removed section is not listed under Archived");
            try { app.ClickMiddleOf(row!); }
            catch (Exception missed) when (attempt < Tries && missed is (ClickWouldMissException or COMException)) { }
            var restore = Retry.WhileNull(
                () => Look(() => app.Window.FindFirstDescendant(cf => cf.ByName("Restore").And(cf.ByControlType(ControlType.Button)))),
                TimeSpan.FromSeconds(6), TimeSpan.FromMilliseconds(250)).Result;
            if (restore is not null) return;
        }
        Assert.Fail($"the archived section's pane showed no Restore button after {Tries} clicks on its row");
    }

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
        SelectTheArchivedRow(app);
        DrivenApp.PressMenuItem(MenuBar.Open(app, "File", "fileRestoreFromArchive")["fileRestoreFromArchive"]);

        var back = Retry.WhileNull(() => Look(() => app.FindOrNull(Section, TimeSpan.Zero) is { } found
                                                    && !found.IsOffscreen && found.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault ? found : null),
                                   Patience, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(app.OpenDialog() is null, "Restore from Archive asked a question");
        Assert.True(back is not null, "the restored section is not selected in view");
    }
}
