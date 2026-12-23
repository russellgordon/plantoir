using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// Delete on a selected sidebar row (#491 item 5; <c>sidebarDeleteKey</c>):
/// it runs the menu item, so a course goes to Archived at once, as from the menu
/// bar and the − button (#1002: Edit ▸ Undo takes it back) — and where the item is greyed (a section of a course
/// kept for reference) it does nothing at all, and the − button is greyed
/// with it. Before #491, − on a reference section removed the whole course.
/// Delete is real input: see CopyAPageEscapeUiTests for why each press brings
/// the app to the front first.
/// </summary>
[Collection("drives the real app")]
public class SidebarDeleteKeyUiTests
{
    private static void PressDelete(DrivenApp app)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.DELETE);
    }

    [UiFact]
    public void DeleteOnACourseRemovesItAtOnce_AndOnAReferenceSectionDoesNothing()
    {
        using var app = new DrivenApp(ReferenceCourseUiTests.WriteCourses);

        // A course row, clicked (a real click gives the row keyboard focus): Delete removes it, asking nothing.
        app.SelectCourse("ICS3U");
        PressDelete(app);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("sidebar-ICS3U", TimeSpan.Zero) is null,
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"Delete left ICS3U there; on screen: {app.OpenDialog()?.Name ?? "no question"}");
        Assert.True(app.OpenDialog() is null, "Delete on a course row asked a question");

        // A section of the course kept for reference: Remove Section is
        // withheld there, so the key does nothing and − is greyed.
        app.SelectSection("ICS3U-2025", 1, shownCode: "ICS3U");
        Assert.True(Retry.WhileFalse(() => !app.Find("removeSelectedButton", "the − button").IsEnabled,
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result,
                    "− is offered on a section of a course kept for reference");
        PressDelete(app);
        Thread.Sleep(2000);
        Assert.True(app.OpenDialog() is null, $"Delete on a reference section opened \"{app.OpenDialog()?.Name}\"");
        Assert.NotNull(app.FindOrNull("sidebar-ICS3U-2025", TimeSpan.FromSeconds(2)));
    }
}
