using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// A ContentDialog cuts off what does not fit, where no scroll bar reaches it.
/// At the window's smallest, 900 x 600 epx, Schedule a deploy still shows the
/// time and the reason Schedule is grey, and Class Dates the whole plan.
/// </summary>
[Collection("drives the real app")]
public sealed class DialogsAtTheSmallestWindowUiTests
{
    // MARK: - Stored properties

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    // MARK: - Functions

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, Patience, TimeSpan.FromMilliseconds(150)).Result;

    /// <summary>Asked for less than the smallest, the window is given its smallest: 900 x 600 epx (#542).</summary>
    private static void AtItsSmallest(DrivenApp app)
    {
        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);
    }

    private static AutomationElement Part(AutomationElement dialog, string automationId) =>
        Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), Patience).Result
        ?? throw new Xunit.Sdk.XunitException($"the dialog has no {automationId}");

    /// <summary>Whole and in reach: on screen, inside the window, and above the dialog's buttons.</summary>
    private static bool IsInReach(DrivenApp app, AutomationElement dialog, AutomationElement part)
    {
        var box = part.BoundingRectangle;
        return !part.IsOffscreen && box.Height > 0 && box.Top >= app.Window.BoundingRectangle.Top
               && box.Bottom <= Part(dialog, "CloseButton").BoundingRectangle.Top;
    }

    /// <summary>A Netlify club never deployed, so there is a note, and a reason Schedule is grey.</summary>
    [UiFact]
    public void ScheduleADeployShowsTheTimeAndTheReason()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBothAndAClub);
        app.SelectSection(CourseFixtures.Club, 1);
        AtItsSmallest(app);
        EndToEnd.PressMenuBarItem(app, "Section", "sectionScheduleDeploy");
        var dialog = MenuBar.Dialog(app, "Section > Schedule Deploy…");

        var time = Part(dialog, "scheduleDeployTime");
        var reason = Part(dialog, "scheduleDeployWarning");
        Assert.True(Comes(() => IsInReach(app, dialog, time)), $"the time ({time.BoundingRectangle}) is cut off");
        Assert.True(Comes(() => IsInReach(app, dialog, reason)), $"the reason ({reason.BoundingRectangle}) is cut off");
        Assert.Contains("has never been deployed to Netlify", reason.Name);
        Assert.False(Part(dialog, "PrimaryButton").IsEnabled, "Schedule is live for a section never deployed");

        // The time takes a real press: its choices open, and Escape puts them away.
        app.ClickMiddleOf(time);
        Assert.True(Comes(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("AcceptButton")) is not null), "a press on the time opened nothing");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Comes(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("AcceptButton")) is null), "Escape did not put the times away");

        // The words scroll to their end, and say meeting in a club.
        var words = Part(dialog, "scheduleDeployWords");
        Assert.True(IsInReach(app, dialog, words), $"the words ({words.BoundingRectangle}) are cut off");
        var scroll = words.Patterns.Scroll.Pattern;
        Assert.True(scroll.VerticallyScrollable.Value, "the words do not scroll, so they are cut off or the window is not at its smallest");
        scroll.SetScrollPercent(-1, 100);
        var end = words.FindFirstDescendant(cf => cf.ByName(ScheduledDeploy.WhatYouWriteGoesOutWithIt))
                  ?? throw new Xunit.Sdk.XunitException("the words do not say what goes out");
        Assert.True(Comes(() => !end.IsOffscreen), "the last of the words cannot be scrolled to");
        List<string> said = DrivenApp.TextsUnder(dialog);
        Assert.Contains(ScheduledDeploy.WhenAsleepAtThatTime(CourseConfiguration.DefaultMayRunLateDays, ClassNoun.Meeting), said);
        Assert.DoesNotContain(said, text => text.Contains("class", StringComparison.OrdinalIgnoreCase));
        MenuBar.CloseDialog(app);
    }
}
