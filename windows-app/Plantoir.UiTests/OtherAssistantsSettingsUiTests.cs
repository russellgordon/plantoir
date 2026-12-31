using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.UiTests;

/// <summary>
/// Revise With ▸ Set Up an Assistant… and Settings ▸ Other Assistants (#903),
/// with real presses, against the real engine in a pretend world: nothing is
/// downloaded, no program is run, and the home folder is this run's own
/// (<c>--assistant-set-ups-pretend-in-for-tests</c>). Every wait is on a condition.
/// </summary>
[Collection("drives the real app")]
public class OtherAssistantsSettingsUiTests : IDisposable
{
    private const string Code = "OAS3U";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private static readonly AssistantSetUpAgent Claude = AssistantSetUp.Claude;
    /// <summary><c>SettingsWindow.HelpButtonId</c>, under every pane.</summary>
    private const string SettingsHelpButton = "settingsHelpButton";

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-pretend-set-ups-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
        GC.SuppressFinalize(this);
    }

    private DrivenApp Launch() => new(
        courses => EndToEnd.WriteCourse(courses, Code, "Set Up Assistant Course", new[] { "Concepts" }),
        extraArguments: new[] { "--assistant-set-ups-pretend-in-for-tests", _folder });

    private static AutomationElement Wait(AutomationElement within, string id)
    {
        var found = Retry.WhileNull(() => within.FindFirstDescendant(cf => cf.ByAutomationId(id)), Patience).Result;
        Assert.True(found is not null, $"there is no {id}");
        return found!;
    }

    private static void WaitForLine(AutomationElement settings, string template) => WaitForLine(settings, template, Claude);

    private static void WaitForLine(AutomationElement settings, string template, AssistantSetUpAgent agent)
    {
        string wanted = AssistantSetUpWording.Filled(template, agent), last = "";
        Assert.True(Retry.WhileFalse(() => (last = Wait(settings, $"otherAssistantLine-{agent.Key}").Name) == wanted, Patience).Result,
                    $"the row says \"{last}\", not \"{wanted}\"");
    }

    /// <summary>A real press, once the button can be pressed and stands still: a pane slides in as it opens.</summary>
    private static void Press(DrivenApp app, AutomationElement settings, string id)
    {
        Assert.True(Retry.WhileFalse(() => Wait(settings, id).IsEnabled, Patience).Result, $"{id} stayed grey");
        System.Drawing.Rectangle last = default;
        Assert.True(Retry.WhileFalse(() =>
        {
            System.Drawing.Rectangle now = Wait(settings, id).BoundingRectangle;
            bool isStill = now == last;
            last = now;
            return isStill;
        }, Patience, TimeSpan.FromMilliseconds(150)).Result, $"{id} never stood still");
        app.ClickMiddleOf(Wait(settings, id), settings);
    }

    /// <summary>Presses a button that asks a question; says where the press went when none opens.</summary>
    private static void PressToAsk(DrivenApp app, AutomationElement settings, string id, string shown)
    {
        System.Drawing.Rectangle before = Wait(settings, id).BoundingRectangle;
        Press(app, settings, id);
        System.Drawing.Point at = Mouse.Position;
        if (Retry.WhileNull(() => settings.FindFirstDescendant(cf => cf.ByAutomationId(shown)), Patience).Result is not null) return;
        var focused = app.Desktop.Automation.FocusedElement();
        Assert.Fail($"{id} opened no question: it was at {before}, was pressed at {at}, and is now at {Wait(settings, id).BoundingRectangle}; "
                    + $"the keyboard is in \"{focused?.Properties.AutomationId.ValueOrDefault}\" ({focused?.Properties.ClassName.ValueOrDefault})");
    }

    private static AutomationElement OpenFromReviseWith(DrivenApp app, bool withARealClick = false)
    {
        app.SelectCourse(Code);
        // Opened through its own pattern: a real click puts the pointer on it first, which
        // opens it by itself, and the press may then close it again (VM B, 2026-12-26).
        // The real click is AClickOnReviseWithLeavesItsMenuOpen's to make.
        AutomationElement revise = MenuBar.Open(app, "Course", "courseReviseWith")["courseReviseWith"];
        if (withARealClick) Mouse.Click(DrivenApp.MiddleOf(revise));
        else revise.Patterns.ExpandCollapse.Pattern.Expand();
        var item = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("courseReviseWithSetUpAnAssistant")), Patience).Result;
        Assert.True(item is not null, "Revise With has no Set Up an Assistant…");
        Assert.Equal(AssistantSetUpWording.MenuItem, item!.Name);
        DrivenApp.PressMenuItem(item);
        return app.FindTopLevel("otherAssistantsIntro", "Settings on Other Assistants");
    }

    [UiFact]
    public void ReviseWithOpensThePane_AndASetUpIsStoppedMadeSignedInAndRemoved()
    {
        using var app = Launch();
        AutomationElement settings = OpenFromReviseWith(app);
        Assert.Equal(AssistantSetUpWording.PaneIntro, Wait(settings, "otherAssistantsIntro").Name);
        WaitForLine(settings, AssistantSetUpWording.NotSetUp);
        Assert.Equal(AssistantSetUpWording.NotSetUp, Wait(settings, "otherAssistantLine-copilot").Name);

        // Escape on the confirmation sets nothing up.
        PressToAsk(app, settings, "otherAssistantSetUp-claude", "assistantSetUpMessage");
        Assert.Equal(AssistantSetUpWording.Filled(AssistantSetUpWording.ConfirmBody, Claude), Wait(settings, "assistantSetUpMessage").Name);
        WindowPicture.IfAsked(settings, "set-up-confirmation");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => settings.FindFirstDescendant(cf => cf.ByAutomationId("assistantSetUpMessage")) is null, Patience).Result,
                    "Escape left the confirmation up");
        WaitForLine(settings, AssistantSetUpWording.NotSetUp);

        // Going ahead, with the other assistant waiting greyed; then Stop.
        PressToAsk(app, settings, "otherAssistantSetUp-claude", "assistantSetUpMessage");
        Press(app, settings, "PrimaryButton");
        WaitForLine(settings, AssistantSetUpWording.Downloading);
        Wait(settings, "otherAssistantProgress-claude");
        Assert.False(Wait(settings, "otherAssistantSetUp-codex").IsEnabled, "a second set-up could be started");
        Assert.Equal(AssistantSetUpWording.OneAtATime.Replace("{other}", Claude.DisplayName), Wait(settings, "otherAssistantWaiting-codex").Name);
        WindowPicture.IfAsked(settings, "set-up-downloading");
        Press(app, settings, "otherAssistantStop-claude");
        WaitForLine(settings, AssistantSetUpWording.Stopped);

        // Try Again asks the same question, and this one is let finish.
        PressToAsk(app, settings, "otherAssistantTryAgain-claude", "assistantSetUpMessage");
        Press(app, settings, "PrimaryButton");
        WaitForLine(settings, AssistantSetUpWording.Downloading);
        File.WriteAllText(Path.Combine(_folder, "release"), "");
        WaitForLine(settings, AssistantSetUpWording.InstalledSignedOut);
        Press(app, settings, "otherAssistantSignIn-claude");
        WaitForLine(settings, AssistantSetUpWording.SigningIn);
        Press(app, settings, "otherAssistantCheckAgain-claude");
        WaitForLine(settings, AssistantSetUpWording.ReadySignedIn);
        WindowPicture.IfAsked(settings, "set-up-ready");

        // Remove: Escape keeps it, Remove takes it away.
        string program = Path.Combine(_folder, "home", ".local", "bin", "claude.exe");
        Assert.True(File.Exists(program));
        PressToAsk(app, settings, "otherAssistantRemove-claude", "otherAssistantRemoveQuestionRow0");
        Wait(settings, "otherAssistantRemoveQuestionRow0");
        Assert.Equal(AssistantSetUpPane.RemoveQuestion(Claude).Rows.Select(row => row.Spoken),
                     WholeCourseRestoreUiTests.FactsOf(settings, "otherAssistantRemoveQuestion"));
        WindowPicture.IfAsked(settings, "set-up-remove");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => settings.FindFirstDescendant(cf => cf.ByAutomationId("otherAssistantRemoveQuestionRow0")) is null, Patience).Result,
                    "Escape left the question up");
        Assert.True(File.Exists(program), "Escape removed it");
        PressToAsk(app, settings, "otherAssistantRemove-claude", "otherAssistantRemoveQuestionRow0");
        DialogHelpUiTests.OpensItsPage(app, settings, "set-up-assistant", settings);
        Press(app, settings, "PrimaryButton");
        WaitForLine(settings, AssistantSetUpWording.NotSetUp);
        Assert.False(File.Exists(program), "Remove left the program");

        string trail = MenuBar.Trail(app);
        Assert.Contains(AssistantSetUpPane.OpenedLine(fromReviseWith: true).Text, trail);
        Assert.Contains("started setting up Claude Code", trail);
        Assert.Contains("removed the copy of Claude Code Plantoir set up", trail);
    }

    /// <summary>As a teacher does it: Revise With is clicked, and Set Up an Assistant… is there to press.</summary>
    [UiFact]
    public void AClickOnReviseWithLeavesItsMenuOpen()
    {
        using var app = Launch();
        Wait(OpenFromReviseWith(app, withARealClick: true), "otherAssistantsIntro");
    }

    /// <summary>
    /// Ruling 340, 8a: with Claude Code and Codex both waiting for a sign-in,
    /// every button of Codex's shows at the size the window opens at, with
    /// nothing to scroll. Needs a display about 820 effective pixels tall.
    /// </summary>
    [UiFact]
    public void EveryButtonShowsWhileTwoAssistantsWaitForASignIn()
    {
        using var app = Launch();
        AutomationElement settings = OpenFromReviseWith(app);
        File.WriteAllText(Path.Combine(_folder, "release"), "");
        AssistantSetUpAgent[] both = [Claude, AssistantSetUp.Codex];
        foreach (AssistantSetUpAgent agent in both)
        {
            PressToAsk(app, settings, $"otherAssistantSetUp-{agent.Key}", "assistantSetUpMessage");
            Press(app, settings, "PrimaryButton");
            WaitForLine(settings, AssistantSetUpWording.InstalledSignedOut, agent);
        }
        foreach (AssistantSetUpAgent agent in both)
        {
            Press(app, settings, $"otherAssistantSignIn-{agent.Key}");
            WaitForLine(settings, AssistantSetUpWording.SigningIn, agent);
        }
        WaitForLine(settings, AssistantSetUpWording.SigningIn, Claude);
        WindowPicture.IfAsked(settings, "set-up-two-sign-ins");
        int bottom = Wait(settings, SettingsHelpButton).BoundingRectangle.Top;
        foreach (string button in new[] { "CheckAgain", "SignInAgain", "Remove" })
        {
            System.Drawing.Rectangle at = Wait(settings, $"otherAssistant{button}-codex").BoundingRectangle;
            Assert.True(at.Height > 0 && at.Bottom <= bottom, $"{button} is cut off: {at}, and the pane ends above {bottom}");
        }
        Assert.False(Wait(settings, "otherAssistantsSettings").Patterns.Scroll.Pattern.VerticallyScrollable.Value, "the pane has to be scrolled");
    }

    /// <summary>A set-up goes on when Settings is closed, and the pane opened again shows it under way.</summary>
    [UiFact]
    public void ASetUpUnderWayIsShownWhenThePaneOpensAgain()
    {
        using var app = Launch();
        AutomationElement settings = OpenFromReviseWith(app);
        PressToAsk(app, settings, "otherAssistantSetUp-claude", "assistantSetUpMessage");
        Press(app, settings, "PrimaryButton");
        WaitForLine(settings, AssistantSetUpWording.Downloading);
        settings.AsWindow().Close();
        settings = OpenFromReviseWith(app);
        WaitForLine(settings, AssistantSetUpWording.Downloading);
        Press(app, settings, "otherAssistantStop-claude");
        WaitForLine(settings, AssistantSetUpWording.Stopped);
    }
}
