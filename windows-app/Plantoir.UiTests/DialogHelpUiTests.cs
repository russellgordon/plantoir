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
        Retry.WhileNull(() => DrivenApp.Once(id, () => dialog.FindFirstDescendant(cf => cf.ByAutomationId(id))), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {id}");

    /// <summary>
    /// The dialog's Help is seen, left of every other button and level with
    /// them, and a press opens <paramref name="page"/> with the dialog still
    /// up. The window it is in comes back to the front afterwards.
    /// </summary>
    /// <param name="its">The Settings window, for a dialog of its own; null for the main window.</param>
    internal static void OpensItsPage(DrivenApp app, AutomationElement dialog, string page, AutomationElement? its = null)
    {
        AutomationElement help = Part(dialog, "dialogHelpButton");
        Assert.Equal(PlantoirHelp.HelpButtonName, help.Name);
        DrivenApp.Until(() => !help.IsOffscreen && !help.BoundingRectangle.IsEmpty, "the Help button is not on the screen");
        var place = help.BoundingRectangle;
        foreach (string id in new[] { "PrimaryButton", "SecondaryButton", "CloseButton" })
        {
            // "Not there" is an answer, and passes the button over; a look the tree refuses is none, and is made again.
            System.Drawing.Rectangle? seen = null;
            DrivenApp.Until(() =>
            {
                seen = dialog.FindFirstDescendant(cf => cf.ByAutomationId(id)) is { IsOffscreen: false } other ? other.BoundingRectangle : null;
                return true;
            }, $"whether the dialog shows {id} could not be read");
            if (seen is not { } beside) continue;
            Assert.True(place.Right <= beside.Left, $"Help ({place}) is not left of {id} ({beside})");
            Assert.InRange(place.Top + place.Height / 2, beside.Top, beside.Bottom);
        }

        help.AsButton().Invoke();

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), $"/Help/{page}.html");
        Part(dialog, "dialogHelpButton");   // the dialog is still up
        app.BringToFront(its);
    }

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

    private const string Code = "HELPKEYS";

    /// <summary>
    /// What says a dialog is up while it works: its other buttons are gone then,
    /// and <see cref="DrivenApp.OpenDialog"/> knows a dialog by those.
    /// </summary>
    private const string DialogHelpButton = "dialogHelpButton";

    private static void WriteOneHiddenClass(string courses)
    {
        EndToEnd.WriteCourse(courses, Code, "Help Keys Course", new[] { "Concepts" });
        EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 1.md"),
                           "title: Unit 1, Day 1\npublish: false\ncreated: 2026-09-08T07:00:00.000-0400", "A class.");
    }

    private static AutomationElement WaitFor(DrivenApp app, string id) =>
        Retry.WhileNull(() => DrivenApp.Once(id, () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(id))),
                        TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"{id} never appeared");

    /// <summary>Publish Pages…, with its one class ticked and Continue pressed.</summary>
    private static void ContinueToThePlan(DrivenApp app)
    {
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        WaitFor(app, "sectionVerbPage0").AsCheckBox().Toggle();
        Part(MenuBar.Dialog(app, "Publish Pages…"), "PrimaryButton").AsButton().Invoke();
    }

    /// <summary>
    /// A run whose section commands are held, their wheel turning, by
    /// <c>--section-command-holds-for-tests</c> (DEBUG only) until the test lets go.
    /// </summary>
    private static void WhileHeld(Action<string> run)
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir-ui-command-held-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string release = Path.Combine(folder, "release");
        try { run(release); }
        finally
        {
            if (!File.Exists(release)) File.WriteAllText(release, "");
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    /// <summary>Help is the window in front, and stays there while the dialog's next step comes.</summary>
    private static void HelpStaysInFrontAs(DrivenApp app, string release, string step)
    {
        Assert.True(Retry.WhileFalse(() => !app.IsInFront, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result, "Help did not come in front");
        File.WriteAllText(release, "");
        WaitFor(app, step);
        Assert.False(Retry.WhileFalse(() => app.IsInFront, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(100)).Result,
                     "Plantoir came in front of the Help window being read");
    }

    /// <summary>
    /// While the plan is read the dialog's other buttons are gone, and F1 still
    /// opens its page and not Help's contents. The plan's table then leaves Help in front.
    /// </summary>
    [UiFact]
    public void F1WhileADialogWorksOpensThatDialogsPage() => WhileHeld(release =>
    {
        using var app = new DrivenApp(WriteOneHiddenClass, extraArguments: new[] { "--section-command-holds-for-tests", release });
        ContinueToThePlan(app);
        WaitFor(app, "sectionVerbWorking");
        CopyAPageEscapeUiTests.Front(app);

        Keyboard.Type(VirtualKeyShort.F1);

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/publish-pages.html");
        WaitFor(app, DialogHelpButton);
        HelpStaysInFrontAs(app, release, "sectionVerbPlanTable");
        app.BringToFront();
        MenuBar.CloseDialog(app);
    });

    /// <summary>
    /// The answer comes while the teacher reads Help: Help stays in front, and
    /// back in Plantoir the keyboard is on the answer's button, so Enter presses it.
    /// </summary>
    [UiFact]
    public void AnAnswerLeavesHelpInFront_AndTheKeyboardIsOnItAfterwards() => WhileHeld(release =>
    {
        using var app = new DrivenApp(WriteOneHiddenClass, extraArguments: new[] { "--section-command-holds-for-tests", release });
        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 14) };
        Assert.True(Plantoir.Core.Assist.TimetableMemory.Write(app.WorkspacePath, Code, 1, dates, "test", new DateOnly(2026, 9, 1)));
        app.SelectSection(Code, 1);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesAddClass");
        WaitFor(app, "sectionVerbAddClassWay-nextInThisUnit");
        Part(MenuBar.Dialog(app, "Add Class…"), "PrimaryButton").AsButton().Invoke();
        WaitFor(app, "sectionVerbWorking");
        WaitFor(app, DialogHelpButton).AsButton().Invoke();
        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/add-next-class.html");

        HelpStaysInFrontAs(app, release, "sectionVerbResult");

        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    "back in Plantoir, Enter did not press Done");
    });

    /// <summary>Enter goes through the plan and then presses Done; were the focus on Help, the dialog would stay and Help open.</summary>
    [UiFact]
    public void EnterAtTheAnswerPressesItsButton()
    {
        using var app = new DrivenApp(WriteOneHiddenClass);
        ContinueToThePlan(app);
        WaitFor(app, "sectionVerbPlan");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RETURN);
        WaitFor(app, "sectionVerbResult");

        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(VirtualKeyShort.RETURN);

        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                    "Enter at the answer did not press Done");
    }
}
