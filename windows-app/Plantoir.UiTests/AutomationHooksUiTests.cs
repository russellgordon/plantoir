namespace Plantoir.UiTests;

/// <summary>
/// The app's own command-line hooks (<c>MainWindow.RunAutomationHooks</c>) act
/// once the window is on screen, not after a guessed time (#1126): the wizard
/// has a window to be shown in, and a section is selected. That the details
/// are open is not checked here, only that asking for them ends nothing.
/// </summary>
[Collection("drives the real app")]
public class AutomationHooksUiTests
{
    private const string Code = "HOOK1";

    private static void WriteCourse(string courses) =>
        EndToEnd.WriteCourse(courses, Code, "Hooks", new[] { "Concepts" });

    [UiFact]
    public void TheWizardIsOpenedOnceTheWindowIsUp()
    {
        using var app = new DrivenApp(WriteCourse, extraArguments: new[] { "--auto-wizard" });
        DrivenApp.Until(() => app.FindOrNull("newCourseDialog", TimeSpan.Zero) is not null, "--auto-wizard opened no wizard");
    }

    [UiFact]
    public void TheSectionIsSelected_AndAskingForItsDetailsEndsNothing()
    {
        using var app = new DrivenApp(WriteCourse, extraArguments: new[] { "--auto-select", Code, "1", "--details" });
        _ = app.Find("previewButton", "the section's Preview button");
        Assert.False(app.HasExited);
    }
}
