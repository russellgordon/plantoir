using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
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
                                     TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(200)).Result,
                    $"Delete left ICS3U there; on screen: {app.OpenDialog()?.Name ?? "no question"}; its folder is {(Directory.Exists(Path.Combine(app.WorkspacePath, "courses", "ICS3U")) ? "still there" : "gone")}; "
                    + $"the keyboard is in {app.Window.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault ?? "nothing"}");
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
        // A press in the list is answered by the time the filter's next letter is: nothing was removed by it.
        filter.Patterns.Value.Pattern.SetValue("U-2025");
        Assert.NotNull(app.FindOrNull("sidebar-ICS3U-2025", TimeSpan.FromSeconds(5)));
        Assert.True(Directory.Exists(Path.Combine(app.WorkspacePath, "courses", "ICS3U"))
                    && app.FindOrNull("courseSettingsForm", TimeSpan.FromSeconds(2)) is not null, "Delete acted on a course the filter hides");

        filter.Patterns.Value.Pattern.SetValue("");
        Assert.True(MinusBecomes(true), "− did not come back with the course's row");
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

    /// <summary>
    /// #1164: with a SECTION open that the filter hides, its page stays and the
    /// rows come back with the filter. Its row is clicked just before the first
    /// letter: Windows then folds "Courses &amp; Clubs", emptied by the filter,
    /// and that fold is not the teacher's.
    /// </summary>
    [UiFact]
    public void ASectionTheFilterHidesStaysOpenAndItsRowComesBack()
    {
        using var app = new DrivenApp(ReferenceCourseUiTests.WriteCourses);
        bool MinusBecomes(bool enabled) => Retry.WhileFalse(() => app.Find("removeSelectedButton", "the − button").IsEnabled == enabled,
                                                            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
        app.SelectSection("ICS3U", 1);
        Assert.True(MinusBecomes(true), "− is grey on a section in the list");
        var filter = app.Find("courseFilterField", "the sidebar's filter");
        for (int time = 1; time <= 3; time++)
        {
            app.ClickMiddleOf(app.Find("sidebar-ICS3U-section1", "the section's row"));
            filter.Patterns.Value.Pattern.SetValue("2025");
            Assert.True(MinusBecomes(false), $"time {time}: − still acts on a section the filter hides");
            Assert.StartsWith("ICS3U-S1", app.Find("SectionTitle", "the section's title").Name);
            filter.Patterns.Value.Pattern.SetValue("");
            Assert.True(MinusBecomes(true), $"time {time}: the section's row did not come back: its group stayed folded");
            Assert.NotNull(app.FindOrNull("sidebar-ICS3U-section1", TimeSpan.FromSeconds(5)));
        }
    }

    /// <summary>
    /// #1164: a group the teacher folds, by its arrow or with the Left arrow
    /// key, stays folded, a change of the filter included.
    /// </summary>
    [UiFact]
    public void AGroupTheTeacherFoldsStaysFolded()
    {
        using var app = new DrivenApp(ReferenceCourseUiTests.WriteCourses);
        AutomationElement Group() => Retry.WhileNull(
            () => app.Window.FindFirstDescendant(cf => cf.ByName("Courses & Clubs").And(cf.ByControlType(ControlType.TreeItem))),
            TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result ?? throw new InvalidOperationException("no Courses & Clubs heading");
        bool RowIsThere(bool there) => Retry.WhileFalse(() => app.FindOrNull("sidebar-ICS3U", TimeSpan.Zero) is not null == there,
                                                        TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
        void StaysFolded(string how)
        {
            Assert.True(RowIsThere(false), how + " did not fold the group");
            Assert.Equal(ExpandCollapseState.Collapsed, Group().Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value);
            var filter = app.Find("courseFilterField", "the sidebar's filter");
            foreach (string typed in new[] { "2025", "" })
            {
                filter.Patterns.Value.Pattern.SetValue(typed);
                Assert.True(Retry.WhileFalse(() => app.FindOrNull("sidebar-ICS3U-2025", TimeSpan.Zero) is not null,
                                             TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result, "the reference course's row is gone");
            }
            Assert.True(app.FindOrNull("sidebar-ICS3U", TimeSpan.FromSeconds(1)) is null, how + ": the group the teacher folded was opened again");
        }

        app.SelectCourse("ICS3U");
        CopyAPageEscapeUiTests.Front(app);
        var row = Group().BoundingRectangle;
        // The arrow is the first thing in the row, as wide as two thirds of the row is high.
        Mouse.Click(new System.Drawing.Point(row.Left + row.Height * 2 / 3, row.Top + row.Height / 2));
        StaysFolded("a press on the arrow");

        Group().Focus();
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RIGHT);
        Assert.True(RowIsThere(true), "the Right arrow did not open the group");
        // Opened, the group gives the keyboard to the selected course's row; then it is the heading's again.
        bool HasTheKeyboard(Func<AutomationElement> element) => Retry.WhileFalse(() => element().Properties.HasKeyboardFocus.ValueOrDefault,
                                                                                TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(100)).Result;
        Assert.True(HasTheKeyboard(() => app.Find("sidebar-ICS3U", "the course's row")), "the selected course's row did not take the keyboard");
        Group().Focus();
        Assert.True(HasTheKeyboard(Group), "the heading did not take the keyboard");
        Keyboard.Type(VirtualKeyShort.LEFT);
        StaysFolded("the Left arrow");
    }
}
