using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.UiTests;

/// <summary>
/// A dialog's Help button (#886): in its bottom-left corner, level with its
/// buttons, and a click and F1 both open the dialog's own page of Help with
/// the dialog still up.
/// </summary>
[Collection("drives the real app")]
public class DialogHelpUiTests
{
    // MARK: - Functions

    private static AutomationElement Part(AutomationElement dialog, string id) =>
        Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId(id)), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {id}");

    /// <summary>Class Dates, on its own page and not on Help's contents, which is what F1 opens with no dialog up.</summary>
    [UiFact]
    public void F1InADialogOpensThatDialogsPage()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectSection(CourseFixtures.Renamed, 1);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesClassDates");
        AutomationElement dialog = MenuBar.Dialog(app, "Classes > Class Dates…");
        Part(dialog, "dialogHelpButton");
        Part(dialog, "sectionScheduleTypedField").Focus();

        Keyboard.Type(VirtualKeyShort.F1);

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/class-dates.html");
        Assert.NotNull(app.OpenDialog());
        app.BringToFront();
        MenuBar.CloseDialog(app);
    }

    [UiFact]
    public void TheButtonIsAtTheBottomLeftAndOpensTheDialogsPage()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectSection(CourseFixtures.Renamed, 1);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesClassDates");
        AutomationElement dialog = MenuBar.Dialog(app, "Classes > Class Dates…");

        AutomationElement help = Part(dialog, "dialogHelpButton");
        AutomationElement first = Part(dialog, "PrimaryButton");
        Assert.Equal(PlantoirHelp.HelpButtonName, help.Name);
        Assert.False(help.IsOffscreen, "the Help button is not on the screen");
        Assert.True(help.BoundingRectangle.Right < first.BoundingRectangle.Left,
                    $"Help ({help.BoundingRectangle}) is not left of the first button ({first.BoundingRectangle})");
        Assert.InRange(help.BoundingRectangle.Top + help.BoundingRectangle.Height / 2,
                       first.BoundingRectangle.Top, first.BoundingRectangle.Bottom);
        WindowPicture.IfAsked(app.Window, "dialog-help-button");

        help.AsButton().Invoke();

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/class-dates.html");
        app.BringToFront();
        MenuBar.CloseDialog(app);
    }
}
