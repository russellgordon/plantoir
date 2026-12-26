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

    /// <summary>
    /// #770: Delete pressed while the disk is still being asked about the folder
    /// (Reload Courses has just asked), and the highlight moved on at once: the course
    /// Delete was pressed on goes, and no other. True however soon the disk answers.
    /// </summary>
    [UiFact]
    public void DeleteActsOnTheCourseItWasPressedOnThoughAnotherRowIsSelectedAtOnce()
    {
        using var app = new DrivenApp(ReferenceCourseUiTests.WriteCourses);
        string courses = Path.Combine(app.WorkspacePath, "courses");
        app.SelectCourse("ICS3U");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_R);
        Keyboard.Type(VirtualKeyShort.DELETE);
        Keyboard.Type(VirtualKeyShort.DOWN);
        Assert.True(Retry.WhileFalse(() => !Directory.Exists(Path.Combine(courses, "ICS3U")),
                                     TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(250)).Result,
                    "the course Delete was pressed on is still there");
        Assert.True(Directory.Exists(Path.Combine(courses, "ICS3U-2025")), "a course Delete was not pressed on went");
    }

    /// <summary>
    /// Ruling 213.10 (#1164): a selected course the Filter box hides keeps its
    /// page, and Course ▸ Remove Course stays live, but − is grey until the
    /// course's row is in the list again.
    /// </summary>
    [UiFact]
    public void ACourseTheFilterHidesStaysOpenAndTheMinusButtonWaitsForItsRow()
    {
        using var app = new DrivenApp(ReferenceCourseUiTests.WriteCourses);
        bool MinusBecomes(bool enabled) => Retry.WhileFalse(() => app.Find("removeSelectedButton", "the − button").IsEnabled == enabled,
                                                            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;

        app.SelectCourse("ICS3U");
        app.Find("courseSettingsForm", "the Course Settings form");
        Assert.True(MinusBecomes(true), "− is grey on a course in the list");

        var filter = app.Find("courseFilterField", "the sidebar's filter");
        filter.Patterns.Value.Pattern.SetValue("2025");   // the reference course's folder only
        Assert.True(MinusBecomes(false), "− still acts on a course the filter hides");
        Assert.NotNull(app.FindOrNull("courseSettingsForm", TimeSpan.FromSeconds(2)));   // the page is still open

        // Delete, with the keyboard in the list, does nothing to the hidden course.
        // Through the one course row left in it: WinUI gives the list itself its own
        // part name, so "coursesSidebar" is never in the automation tree (DrivenApp).
        var rowInTheList = app.Find("sidebar-ICS3U-2025", "the course row the filter leaves");
        rowInTheList.Focus();
        Assert.True(Retry.WhileFalse(() => rowInTheList.Properties.HasKeyboardFocus.ValueOrDefault,
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result, "the list never had the keyboard");
        PressDelete(app);

        filter.Patterns.Value.Pattern.SetValue("");
        Assert.True(MinusBecomes(true), "− did not come back with the course's row: Delete acted on a course the filter hides");
        Assert.True(Retry.WhileFalse(() => app.Find("sidebar-ICS3U", "the course's row").Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault,
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result, "the course's row came back without its highlight");

        // Rename clears the filter, so the course's row is in the list behind the dialog.
        filter.Patterns.Value.Pattern.SetValue("2025");
        Assert.True(MinusBecomes(false), "− still acts on a course the filter hides");
        EndToEnd.PressMenuBarItem(app, "Course", "courseRename");
        Assert.Equal("ICS3U", app.Find("renameField", "the course code field").Patterns.Value.Pattern.Value.Value);
        Assert.True(Retry.WhileFalse(() => filter.Patterns.Value.Pattern.Value.Value == "",
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result, "Rename left the filter hiding the course");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result,
                    "Escape left the rename dialog open");

        // The menu acts on the open course whether its row is in the list or not.
        filter.Patterns.Value.Pattern.SetValue("2025");
        Assert.True(MinusBecomes(false), "− still acts on a course the filter hides");
        EndToEnd.PressMenuBarItem(app, "Course", "courseRemoveCourse");
        string course = Path.Combine(app.WorkspacePath, "courses", "ICS3U");
        Assert.True(Retry.WhileFalse(() => !Directory.Exists(course), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(250)).Result,
                    "Course ▸ Remove Course did not act on the open course");
    }
}
