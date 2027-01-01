using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The question dialogs' keys, pressed for real (#979, the Windows half of
/// the mac's #973 and #987). On a question where a teacher could lose work no
/// button is the default, so Enter must never go ahead; Escape is the
/// cancelling button; and the New Course wizard's Create Course is the default
/// once the form is complete, except while the code list is drawn, and
/// Escape does nothing while the course is being made (Russell, 2026-11-18).
/// </summary>
/// <remarks>
/// WinUI's ContentDialog gives its first focus to the first focusable control
/// in its content, then the default button, then the first focusable button
/// in its row, which is the go-ahead (Primary) one; a focused button takes
/// Enter. So a question with no default and nothing focusable in it opened
/// with the focus on Quit Anyway or Remove, and Enter pressed it.
/// <c>DialogButtons.AskWithNoDefault</c> puts the focus on Cancel instead.
/// Each press brings the app to the front first (see CopyAPageEscapeUiTests).
/// </remarks>
[Collection("drives the real app")]
public class QuestionDialogKeysUiTests
{
    private const string Code = "QKY2O";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    /// <summary>One key, and nothing waited for: the caller waits for what it should do, or watches that it does nothing.</summary>
    private static void Press(DrivenApp app, VirtualKeyShort key)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(key);
    }

    private static AutomationElement CloseButtonOf(AutomationElement dialog) =>
        dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))
        ?? throw new Xunit.Sdk.XunitException("the question has no Close button");

    internal static void AssertTheFocusStartsOnCancel(AutomationElement dialog, string question)
    {
        // Found anew each time: a look the tree refuses while the question is still being drawn is "not yet".
        bool focused = Retry.WhileFalse(() =>
        {
            try { return CloseButtonOf(dialog).Properties.HasKeyboardFocus.ValueOrDefault; }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
        string where = "";
        try { where = dialog.Automation.FocusedElement()?.Properties.AutomationId.ValueOrDefault ?? ""; } catch { }
        Assert.True(focused, $"{question} opened with the focus on \"{where}\", not on its Cancel");
    }

    /// <summary>
    /// Only the first focus is kept off the go-ahead
    /// (<c>DialogButtons.ShowAsync</c>); after that Tab, pressed for real,
    /// reaches it. Leaves the focus there, so press no Enter next.
    /// </summary>
    internal static void AssertTabReachesTheGoAhead(AutomationElement dialog, string question)
    {
        var goAhead = dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        Assert.True(goAhead is not null, $"{question} has no go-ahead button");
        // At most one Tab for each of a question's three buttons. The question
        // is in front already, and bringing the window forward could move the focus.
        for (int press = 1; press <= 3; press++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            if (Retry.WhileFalse(() => goAhead!.Properties.HasKeyboardFocus.ValueOrDefault,
                                 TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(100)).Result) return;
        }
        Assert.Fail($"Tab never reached the go-ahead of {question}");
    }

    // ---- The quit question (quittingWhileWorkIsUnderWay.buttons: default null, escape keepWorking) ----

    private static AutomationElement? QuitQuestion(DrivenApp app)
    {
        var dialog = app.OpenDialog();
        if (dialog is null) return null;
        var keep = dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        return keep?.Name == QuitConfirmation.KeepWorking ? dialog : null;
    }

    private static AutomationElement AskToQuit(DrivenApp app)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.TypeSimultaneously(VirtualKeyShort.ALT, VirtualKeyShort.F4);
        var quit = Retry.WhileNull(() => QuitQuestion(app), Patience).Result;
        Assert.True(quit is not null, "closing the window with a preview under way asked nothing");
        return quit!;
    }

    [UiFact]
    public void TheQuitQuestionOpensOnCancel_EnterAndEscapeBothKeepWorking()
    {
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Question Keys Course", new[] { "Concepts" }));
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.Find("previewButton", "the Preview button").Name == "Stop Preview",
                                     DrivenApp.LongEnough).Result, "the preview never started");

        var quit = AskToQuit(app);
        AssertTheFocusStartsOnCancel(quit, "the quit question");
        Press(app, VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => QuitQuestion(app) is null, Patience).Result,
                    "Enter left the quit question up");
        Thread.Sleep(2100);   // a look that Plantoir did NOT quit
        Assert.True(app.Window.IsAvailable, "Enter on the quit question quit the app");

        quit = AskToQuit(app);
        AssertTheFocusStartsOnCancel(quit, "the quit question");
        AssertTabReachesTheGoAhead(quit, "the quit question");
        Press(app, VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => QuitQuestion(app) is null, Patience).Result,
                    "Escape left the quit question up");
        Thread.Sleep(2100);   // a look that Plantoir did NOT quit
        Assert.True(app.Window.IsAvailable, "Escape on the quit question quit the app");

        string trail = MenuBar.Trail(app);
        int keptWorking = trail.Split("the teacher " + QuitConfirmation.ChoseToKeepWorking).Length - 1;
        Assert.True(keptWorking >= 2, $"the trail says the teacher kept working {keptWorking} times, not 2");
    }

    // ---- The New Course wizard (the mac's D32, the #987 review, and Russell's 2026-11-18 ruling) ----

    private const string FreshCode = "MFM2P";

    [UiFact]
    public void EnterWithTheCodeListDrawnMakesNothing_AndOnACompleteFormCreatesTheCourse()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        var box = app.Find("newCourseCodeBox", "the course-code picker");
        var edit = Retry.WhileNull(() => box.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit)),
                                   Patience, TimeSpan.FromMilliseconds(200)).Result!;
        Assert.True(Retry.WhileFalse(() => edit.Properties.HasKeyboardFocus.ValueOrDefault, DrivenApp.LongEnough,
                                     TimeSpan.FromMilliseconds(200)).Result,
                    "the wizard did not open with the cursor in Course code");
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(FreshCode);
        Assert.True(Retry.WhileFalse(() => CopyAPageEscapeUiTests.ListIsDrawn(app), DrivenApp.LongEnough,
                                     TimeSpan.FromMilliseconds(200)).Result, "typing a code drew no list");
        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result,
                    $"Create never became available for {FreshCode}");
        var name = app.Find("newCourseNameBox", "the course name box");
        // A known code needs no name typed (Round 43 ruling 84): the box stays empty.
        CourseSettingsAutosaveUiTests.IsEmptyAndHints(app, "newCourseNameBox", "Foundations of Math", "with " + FreshCode + " typed");

        // The list is drawn: Enter belongs to the field, never to Create Course.
        Assert.True(CopyAPageEscapeUiTests.ListIsDrawn(app), "the code list was put away before Enter was pressed");
        Press(app, VirtualKeyShort.RETURN);
        Thread.Sleep(2100);   // a look that nothing was made
        Assert.True(app.FindOrNull("taskPhaseLabel", TimeSpan.FromMilliseconds(500)) is null,
                    "Enter with the code list drawn created the course");
        Assert.NotNull(app.FindOrNull("newCourseDialog", DrivenApp.LongEnough));

        // The form is complete and no list is drawn: Enter in the name box is Create Course.
        if (CopyAPageEscapeUiTests.ListIsDrawn(app)) Press(app, VirtualKeyShort.ESCAPE);
        DrivenApp.Until(() => !CopyAPageEscapeUiTests.ListIsDrawn(app), "the code list stayed drawn");
        name.Focus();
        Assert.True(Retry.WhileFalse(() => name.Properties.HasKeyboardFocus.ValueOrDefault, DrivenApp.LongEnough,
                                     TimeSpan.FromMilliseconds(200)).Result, "the name box never took the focus");
        Press(app, VirtualKeyShort.RETURN);
        NewCourseWizardUiTests.WaitForTheWorkToFinish(app);
        Assert.True(File.Exists(Path.Combine(app.WorkspacePath, "courses", FreshCode, "course_config.json")),
                    "Enter on the complete form made no course");
    }

    [UiFact]
    public void EscapeWhileTheCourseIsBeingMadeDoesNothing_AndClosesTheWizardOnceItIsMade()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, FreshCode);
        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result,
                    $"Create never became available for {FreshCode}");
        create.AsButton().Invoke();
        Assert.True(Retry.WhileNull(() => app.FindOrNull("taskPhaseLabel", TimeSpan.FromMilliseconds(300)),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result is not null,
                    "Create was pressed but the wizard never started work");

        bool stillMaking = !app.Find("PrimaryButton", "the wizard's closing button").IsEnabled;
        // While the work runs Cancel is the Secondary button (the #979
        // review's route): no Close button, so nothing for Escape to press.
        Assert.Equal("Cancel", app.Find("SecondaryButton", "the wizard's Cancel while the course is being made").Name);
        app.AssertAbsent("CloseButton", "a Close button while the course is being made");
        Press(app, VirtualKeyShort.ESCAPE);
        Assert.True(stillMaking, "the course was made before Escape could be pressed, so this run proves nothing");
        DrivenApp.StaysSo(() => app.IsThere("newCourseDialog"),
                          "Escape while the course was being made closed the wizard");
        NewCourseWizardUiTests.WaitForTheWorkToFinish(app);
        Assert.True(File.Exists(Path.Combine(app.WorkspacePath, "courses", FreshCode, "section1", "index.md")),
                    "Escape while the course was being made stopped it");

        Press(app, VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("newCourseDialog", TimeSpan.FromMilliseconds(300)) is null,
                                     Patience, TimeSpan.FromMilliseconds(200)).Result,
                    "Escape once the course was made did not close the wizard");
    }

    /// <summary>
    /// A click on the visible Cancel still stops the work and closes the
    /// wizard while the course is being made (Russell, 2026-11-18), now that
    /// Cancel is the Secondary button then and a close with no answer is
    /// refused (the #979 review).
    /// </summary>
    [UiFact]
    public void ClickingCancelWhileTheCourseIsBeingMadeStopsItAndClosesTheWizard()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, FreshCode);
        var create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Retry.WhileFalse(() => create.IsEnabled, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result,
                    $"Create never became available for {FreshCode}");
        create.AsButton().Invoke();
        Assert.True(Retry.WhileNull(() => app.FindOrNull("taskPhaseLabel", TimeSpan.FromMilliseconds(300)),
                                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100)).Result is not null,
                    "Create was pressed but the wizard never started work");

        var cancel = app.Find("SecondaryButton", "the wizard's Cancel while the course is being made");
        bool stillMaking = !app.Find("PrimaryButton", "the wizard's closing button").IsEnabled;
        cancel.AsButton().Invoke();
        Assert.True(stillMaking, "the course was made before Cancel could be clicked, so this run proves nothing");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("newCourseDialog", TimeSpan.FromMilliseconds(300)) is null,
                                     Patience, TimeSpan.FromMilliseconds(200)).Result,
                    "a click on Cancel while the course was being made left the wizard up");
        // Stopped, not left running behind a closed window: long past the
        // moment the work would have gone on to write the front page.
        Thread.Sleep(TimeSpan.FromSeconds(45));
        Assert.False(File.Exists(Path.Combine(app.WorkspacePath, "courses", FreshCode, "section1", "index.md")),
                     "the course was still made after Cancel was clicked");
        Assert.True(app.Window.IsAvailable, "the app went away");
    }
}
