using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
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

    /// <summary>
    /// The button of the pane showing, once it is drawn. Each pane is given a
    /// new one, which is in the tree before it has a place on the screen.
    /// </summary>
    private static AutomationElement WaitForTheButton(AutomationElement settings, string item)
    {
        AutomationElement? help = null;
        DrivenApp.Until(() => (help = HelpButton(settings)) is { IsOffscreen: false } drawn && !drawn.BoundingRectangle.IsEmpty,
                        $"{item}: the Help button is not on the screen");
        return help!;
    }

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
            AutomationElement help = WaitForTheButton(settings, item);
            Assert.Equal(PlantoirHelp.HelpButtonName, help.Name);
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
        WaitForTheButton(settings, "settingsBackups");
        SettingsUiTests.ChooseSection(settings, "settingsPreview");
        WaitForTheButton(settings, "settingsPreview");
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
        WaitForTheButton(settings, "settingsPreview");
        SettingsUiTests.ChooseSection(settings, "settingsGeneral");
        WaitForTheButton(settings, "settingsGeneral");
        app.BringToFront(settings);

        Keyboard.Type(VirtualKeyShort.F1);

        PlantoirHelpUiTests.IsAt(app.FindTopLevel("helpSearch", "the Help window"), "/Help/tips.html");
    }
}
