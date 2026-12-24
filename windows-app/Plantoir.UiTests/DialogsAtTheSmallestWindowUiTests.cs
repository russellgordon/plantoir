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
        // Never deployed there, or, on a computer with no Netlify token, that one is needed.
        Assert.Contains("Netlify", reason.Name);
        Assert.False(Part(dialog, "PrimaryButton").IsEnabled, "Schedule is live though a reason is shown");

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

    /// <summary>With dates remembered already and a full box of new ones, the plan is whole: its last line says what is replaced.</summary>
    [UiFact]
    public void ClassDatesShowsTheWholePlanWithWhatItReplaces()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var before = Enumerable.Range(1, 3).Select(week => today.AddDays(7 * week)).ToList();
        Assert.True(TimetableMemory.Write(app.WorkspacePath, CourseFixtures.Renamed, 1, before, "timetable.xlsx, block H", today));
        app.SelectSection(CourseFixtures.Renamed, 1);
        AtItsSmallest(app);
        EndToEnd.PressMenuBarItem(app, "Classes", "classesClassDates");
        var dialog = MenuBar.Dialog(app, "Classes > Class Dates…");
        Part(dialog, "sectionScheduleTypedField").Patterns.Value.Pattern
            .SetValue(string.Join("\r\n", Enumerable.Range(1, 12).Select(week => DateText.Iso(today.AddDays(7 * week + 1)))));
        app.ClickMiddleOf(Part(dialog, "SecondaryButton"));

        var plan = Part(dialog, "sectionSchedulePlan");
        Assert.True(Comes(() => plan.Name.Contains("This replaces the 3 dates already remembered, recorded ", StringComparison.Ordinal)), $"the plan says \"{plan.Name}\"");
        Assert.EndsWith(" — from timetable.xlsx, block H.", plan.Name);
        Assert.True(Comes(() => IsInReach(app, dialog, plan)), $"the plan ({plan.BoundingRectangle}) is cut off");
        Assert.False(Part(dialog, "sectionSchedulePlanScroller").Patterns.Scroll.PatternOrDefault is { } scroll && scroll.VerticallyScrollable.Value,
                     "the end of the plan has to be scrolled to");
        int height = plan.BoundingRectangle.Height;

        // The form above it scrolls, so its first and last boxes can both be reached.
        Assert.True(Part(dialog, "sectionScheduleForm").Patterns.Scroll.Pattern.VerticallyScrollable.Value,
                    "the form does not scroll, so it is cut off or the window is not at its smallest");

        // UI Automation may give only the part of a text that is seen: the plan is as tall in a large window.
        WindowMinimumUiTests.ShowWindow(app.Window.Properties.NativeWindowHandle.Value, 3 /* SW_MAXIMIZE */);
        WindowMinimumUiTests.Settle(app.Window);
        Assert.InRange(plan.BoundingRectangle.Height, height - 2, height + 2);
        MenuBar.CloseDialog(app);
        Assert.Equal(before, TimetableMemory.Read(app.WorkspacePath, CourseFixtures.Renamed, 1)?.Dates);
    }
}
