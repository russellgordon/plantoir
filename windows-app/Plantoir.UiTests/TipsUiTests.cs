using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #851: tips through the real window. The rules are <c>TipsContractTests</c>'
/// and the wiring <c>TipsViewsWiringTests</c>'; here, that a TeachingTip comes,
/// that its close button takes it away for good, that the first two an
/// earlier teacher sees stand clear of each other, and that the keyboard
/// stays where it was. Written with no machine: UNPROVEN until their first run.
/// </summary>
[Collection("drives the real app")]
public class TipsUiTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string[] AskingForTips = [TipRules.ShowTipsArgument];

    private static Tip TipOf(string id) => TipRules.All.Single(tip => tip.Id == id);

    /// <summary>A teacher whose last launch was an earlier version.</summary>
    private static void UsedAnEarlierVersion(string workspace) =>
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(workspace)!, "state", "settings.json"),
                          new JsonObject { ["LastLaunchedVersion"] = "1.9.3" }.ToJsonString(), new UTF8Encoding(false));

    /// <summary>The words on the screen that are the tip's title, or null.</summary>
    private static AutomationElement? TitleOf(DrivenApp app, Tip tip) =>
        DrivenApp.Once(tip.Title, () => app.Window.FindAllDescendants(cf => cf.ByName(tip.Title))
            .FirstOrDefault(found => !found.IsOffscreen && found.BoundingRectangle.Height > 0));

    private static AutomationElement WaitForTip(DrivenApp app, Tip tip) =>
        Retry.WhileNull(() => TitleOf(app, tip), Patience, TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"the tip “{tip.Title}” never showed");

    private static void WaitUntilGone(DrivenApp app, Tip tip) =>
        Assert.True(Retry.WhileFalse(() => TitleOf(app, tip) is null, Patience, TimeSpan.FromMilliseconds(250)).Result,
                    $"the tip “{tip.Title}” stayed");

    /// <summary>The close buttons of the tips on the screen, the highest first.</summary>
    private static List<AutomationElement> CloseButtons(DrivenApp app) =>
        app.Window.FindAllDescendants(cf => cf.ByAutomationId("AlternateCloseButton"))
            .Where(button => !button.IsOffscreen).OrderBy(button => button.BoundingRectangle.Top).ToList();

    private static void WaitForTheLine(DrivenApp app, string line) =>
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(line), Patience, TimeSpan.FromMilliseconds(250)).Result,
                    $"the trail never said \"{line}\"");

    /// <summary>The new teacher's tip comes at the button that adds a course, says itself, leaves the keyboard alone, and once closed is gone for good.</summary>
    [UiFact]
    public void ANewTeachersTipComesOnceAndItsCloseButtonTakesItAway()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, extraArguments: AskingForTips);
        Tip tip = TipOf("newToPlantoir");

        var title = WaitForTip(app, tip);
        Assert.True(title.BoundingRectangle.Bottom <= app.Find("addCourseButton", "the + button").BoundingRectangle.Top, "the tip is not above the + button");
        Assert.NotEmpty(app.Window.FindAllDescendants(cf => cf.ByName(tip.Text)));
        WaitForTheLine(app, TipTrail.Shown([tip]));
        var walker = app.Window.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var at = app.Window.Automation.FocusedElement(); at is not null; at = walker.GetParent(at))
            Assert.NotEqual("tip-" + tip.Id, at.Properties.AutomationId.ValueOrDefault);

        Assert.Single(CloseButtons(app)).AsButton().Invoke();
        WaitUntilGone(app, tip);
        WaitForTheLine(app, TipTrail.Closed(tip, withItsButton: false));

        // Away and back: the window asks again, and there is none today.
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        app.FindTopLevel("settingsWindow", "the Settings window").AsWindow().Close();
        CopyAPageEscapeUiTests.Front(app);
        Thread.Sleep(2000);
        Assert.Null(TitleOf(app, tip));
    }

    /// <summary>With the keyboard in it, Escape closes a tip as its close button does; and its name, which Narrator says, holds its text.</summary>
    [UiFact]
    public void EscapeClosesATipTheKeyboardIsIn()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, extraArguments: AskingForTips);
        Tip tip = TipOf("newToPlantoir");
        WaitForTip(app, tip);
        Assert.NotEmpty(app.Window.FindAllDescendants(cf => cf.ByName(tip.Spoken)));

        CopyAPageEscapeUiTests.Front(app);
        CloseButtons(app)[0].Focus();
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);

        WaitUntilGone(app, tip);
        WaitForTheLine(app, TipTrail.Closed(tip, withItsButton: false));
    }

    /// <summary>
    /// An earlier teacher's first two: at the Help menu, the second wholly under
    /// the first; closing the first leaves the second, whose own button opens
    /// Settings at General.
    /// </summary>
    [UiFact]
    public void TheFirstTwoStandApartAndCloseOneAtATime()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, beforeLaunch: UsedAnEarlierVersion, extraArguments: AskingForTips);
        Tip help = TipOf("findAnswersInHelp"), off = TipOf("tipsCanBeTurnedOff");
        WaitForTip(app, help);
        WaitForTip(app, off);
        Assert.True(Retry.WhileFalse(() =>
        {
            var words = app.Window.FindAllDescendants(cf => cf.ByName(help.Text)).FirstOrDefault(found => !found.IsOffscreen);
            return words is not null && TitleOf(app, off) is { } second && second.BoundingRectangle.Top >= words.BoundingRectangle.Bottom;
        }, Patience, TimeSpan.FromMilliseconds(250)).Result, "the second tip covers the first");

        CloseButtons(app)[0].AsButton().Invoke();
        WaitUntilGone(app, help);
        WaitForTip(app, off);

        app.Window.FindAllDescendants(cf => cf.ByName(off.Button!)).First(found => !found.IsOffscreen).AsButton().Invoke();
        WaitUntilGone(app, off);
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        Assert.NotNull(settings.FindFirstDescendant(cf => cf.ByAutomationId("showTipsSwitch")));
    }

    /// <summary>
    /// Off in Settings takes the tip away and Help ▸ Show Tips Again brings it
    /// back at once, with the switch in the open Settings window on again.
    /// </summary>
    [UiFact]
    public void TheSwitchTakesATipAwayAndShowTipsAgainBringsItBack()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, extraArguments: AskingForTips);
        Tip tip = TipOf("newToPlantoir");
        WaitForTip(app, tip);

        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        SettingsUiTests.ChooseSection(settings, "settingsGeneral");
        var shows = settings.FindFirstDescendant(cf => cf.ByAutomationId("showTipsSwitch"));
        Assert.Equal(TipsWording.SwitchLabel, shows.Name);
        bool IsOn() => shows.Patterns.Toggle.Pattern.ToggleState.Value == FlaUI.Core.Definitions.ToggleState.On;
        Assert.True(IsOn(), "tips are on until turned off");
        shows.Patterns.Toggle.Pattern.Toggle();
        WaitForTheLine(app, TipTrail.Turned(false));
        WaitUntilGone(app, tip);

        CopyAPageEscapeUiTests.Front(app);
        EndToEnd.PressMenuBarItem(app, "Help", "helpShowTipsAgain");
        WaitForTheLine(app, TipTrail.ShownAgain);
        WaitForTip(app, tip);
        Assert.True(Retry.WhileFalse(IsOn, Patience, TimeSpan.FromMilliseconds(250)).Result, "the switch in Settings never followed");
    }

    /// <summary>Every other test's run: a run with a state folder shows no tip.</summary>
    [UiFact]
    public void ARunThatDoesNotAskShowsNone()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        Thread.Sleep(3000);
        Assert.Null(TitleOf(app, TipOf("newToPlantoir")));
        Assert.DoesNotContain("showed the tip", MenuBar.Trail(app));
    }
}
