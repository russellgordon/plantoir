using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// Settings, Assistant: Remove… beside a downloaded assistant asks the app's
/// own question (#1002 f), and its buttons are pressed here: Enter on the
/// Cancel it opens on and Escape keep the download, Remove deletes it. The
/// download is an empty file of the size Plantoir expects, in this run's own
/// state folder. Every wait is on a condition, and a look the tree refuses
/// (E_UNEXPECTED, while the window draws the question or takes it away) says
/// neither "there" nor "gone": it is looked at again.
/// </summary>
[Collection("drives the real app")]
public class AssistantRemoveQuestionUiTests
{
    private const string Code = "ARQ3U";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static AutomationElement? QuestionIn(AutomationElement settings) =>
        settings.FindAllDescendants(cf => cf.ByClassName("Popup"))
            .FirstOrDefault(popup => popup.Name == AssistModelRemovalWording.Question(AssistModelTier.Small));

    private static AutomationElement Ask(AutomationElement settings)
    {
        AutomationElement? remove = null, question = null;
        DrivenApp.Until(() => (remove = settings.FindFirstDescendant(cf => cf.ByAutomationId("assistantRemoveSmall"))) is not null,
                        "the small assistant's row has no Remove…");
        remove!.AsButton().Invoke();
        DrivenApp.Until(() => (question = QuestionIn(settings)) is not null, "Remove… asked nothing");
        return question!;
    }

    private static void WaitUntilItHasGone(AutomationElement settings, string key) =>
        DrivenApp.Until(() => QuestionIn(settings) is null, $"{key} left the question up");

    [UiFact]
    public void RemoveDeletesTheDownloadAskedAbout_EnterAndEscapeKeepIt()
    {
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Remove Assistant Course", new[] { "Concepts" }));
        // DrivenApp points this process at the run's state folder, where the app looks for downloads.
        string models = Path.Combine(app.StateDirectory, "models");
        Directory.CreateDirectory(models);
        string download = Path.Combine(models, AssistModelTier.Small.FileName());
        using (var file = File.Create(download)) file.SetLength(AssistModelTier.Small.DownloadBytes());

        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        SettingsUiTests.ChooseSection(settings, "settingsAssistant");

        var question = Ask(settings);
        string? message = null;
        DrivenApp.Until(() => (message = question.FindFirstDescendant(cf => cf.ByAutomationId("assistantRemoveQuestionMessage"))?.Name) is not null,
                        "the remove question has no message");
        Assert.Equal(AssistModelRemovalWording.Message, message);
        var facts = new List<string>();
        DrivenApp.Until(() => (facts = WholeCourseRestoreUiTests.FactsOf(question, "assistantRemoveQuestion")).Count >= 2,
                        "the remove question does not show its two facts");
        Assert.Equal(2, facts.Count);
        Assert.Matches("^Size, [0-9.]+ GB$", facts[0]);
        Assert.Equal("To use it again, Download it again here", facts[1]);

        QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question, "the remove question");
        WindowPicture.IfAsked(settings, "remove-assistant");
        Keyboard.Type(VirtualKeyShort.RETURN);
        WaitUntilItHasGone(settings, "Enter");
        Assert.True(File.Exists(download), "Enter on the question deleted the download");

        question = Ask(settings);
        QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question, "the remove question");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        WaitUntilItHasGone(settings, "Escape");
        Assert.True(File.Exists(download), "Escape on the question deleted the download");

        question = Ask(settings);
        DialogHelpUiTests.OpensItsPage(app, question, "local-assistant", settings);
        AutomationElement? remove = null;
        DrivenApp.Until(() => (remove = question.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))) is not null,
                        "the remove question has no Remove");
        remove!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => !File.Exists(download), Patience).Result, "Remove did not delete the download");
    }
}
