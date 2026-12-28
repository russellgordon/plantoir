using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.UiTests;

/// <summary>
/// The Help button of a pane of Settings (#886, rulings 274.2 and 271): at the
/// lower right, and a click and F1 both open that pane's page.
/// </summary>
[Collection("drives the real app")]
public class SettingsHelpUiTests
{
    // MARK: - Functions

    private static AutomationElement? HelpButton(AutomationElement settings) =>
        settings.FindFirstDescendant(cf => cf.ByAutomationId("settingsHelpButton"));

    private static AutomationElement WaitForTheButton(AutomationElement settings) =>
        Retry.WhileNull(() => HelpButton(settings), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
        ?? throw new Xunit.Sdk.XunitException("the pane has no Help button");

    [UiFact]
    public void EachPanesButtonOpensItsPageFromTheLowerRight()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        AutomationElement settings = app.FindTopLevel("settingsWindow", "the Settings window");

        foreach ((string item, string page) in new[]
                 {
                     ("settingsAssistant", "local-assistant"), ("settingsPreview", "preview"), ("settingsObsidian", "obsidian-addons"),
                     ("settingsDeploying", "deploy-tokens"), ("settingsBackups", "backups"), ("settingsOtherAssistants", "set-up-assistant"),
                     ("settingsGeneral", "tips"),
                 })
        {
            SettingsUiTests.ChooseSection(settings, item);
            AutomationElement help = WaitForTheButton(settings);
            Assert.Equal(PlantoirHelp.HelpButtonName, help.Name);
            Assert.False(help.IsOffscreen, $"{item}: the Help button is not on the screen");
            System.Drawing.Rectangle window = settings.BoundingRectangle, button = help.BoundingRectangle;
            Assert.True(window.Right - button.Right < button.Width * 2 && window.Bottom - button.Bottom < button.Height * 2,
                        $"{item}: Help ({button}) is not at the lower right of {window}");
            WindowPicture.IfAsked(settings, "settings-help-" + page);

            help.AsButton().Invoke();
            PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), $"/Help/{page}.html");
        }
    }

    /// <summary>F1 opens the page of the pane showing, not the last one's and not Help's contents.</summary>
    [UiFact]
    public void F1OpensThePageOfThePaneShowing()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        AutomationElement settings = app.FindTopLevel("settingsWindow", "the Settings window");
        SettingsUiTests.ChooseSection(settings, "settingsBackups");
        WaitForTheButton(settings);
        SettingsUiTests.ChooseSection(settings, "settingsPreview");
        WaitForTheButton(settings);
        app.BringToFront(settings);

        Keyboard.Type(VirtualKeyShort.F1);

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/preview.html");
    }

    /// <summary>General, chosen after another pane, has its own button, and F1 opens the page about tips.</summary>
    [UiFact]
    public void F1InGeneralOpensThePageAboutTips()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        AutomationElement settings = app.FindTopLevel("settingsWindow", "the Settings window");
        SettingsUiTests.ChooseSection(settings, "settingsPreview");
        WaitForTheButton(settings);
        SettingsUiTests.ChooseSection(settings, "settingsGeneral");
        WaitForTheButton(settings);
        app.BringToFront(settings);

        Keyboard.Type(VirtualKeyShort.F1);

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/tips.html");
    }
}
