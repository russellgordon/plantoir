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

    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    // MARK: - Functions

    private static bool Comes(Func<bool> what) => Retry.WhileFalse(what, Patience, TimeSpan.FromMilliseconds(150)).Result;

    /// <summary>Asked for less than the smallest, the window is given its smallest: 900 x 600 epx (#542).</summary>
    private static void AtItsSmallest(DrivenApp app)
    {
        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);
        // A window that stayed large would show every dialog whole and prove nothing.
        WindowMinimumUiTests.IsAtItsSmallest(app.Window);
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

    /// <summary>The part's height once the dialog has finished moving: the same box at three looks, one after another.</summary>
    private static int HeightStandingStill(AutomationElement part, string describedAs)
    {
        var last = System.Drawing.Rectangle.Empty;
        int same = 0;
        Assert.True(Comes(() =>
        {
            var now = part.BoundingRectangle;
            same = now == last && now.Height > 0 ? same + 1 : 0;
            last = now;
            return same >= 2;
        }), $"{describedAs} never stood still ({last})");
        return last.Height;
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
        Assert.Null(LineMark.Before(app, reason));   // it only waits (ruling 287.2)

        // The time takes a real press: its choices open, and Escape puts them away.
        app.ClickMiddleOf(time);
        Assert.True(Comes(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("AcceptButton")) is not null), "a press on the time opened nothing");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Comes(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("AcceptButton")) is null), "Escape did not put the times away");

        // The facts can be read to their end, and none says class in a club.
        var facts = Part(dialog, "scheduleDeployFacts");
        Assert.True(IsInReach(app, dialog, facts), $"the facts ({facts.BoundingRectangle}) are cut off");
        if (facts.Patterns.Scroll.PatternOrDefault is { } scroll && scroll.VerticallyScrollable.Value) scroll.SetScrollPercent(-1, 100);
        var last = Part(dialog, "scheduleDeployRow5");
        Assert.True(Comes(() => IsInReach(app, dialog, last)), $"the last fact ({last.BoundingRectangle}) cannot be reached");
        List<string> said = DrivenApp.TextsUnder(dialog);
        Assert.Contains("If the build fails, Nothing is deployed, and the site stays as it is", said);
        Assert.DoesNotContain(said, text => text.Contains("class", StringComparison.OrdinalIgnoreCase));
        MenuBar.CloseDialog(app);
    }

    /// <summary>With dates remembered already and a full box of new ones, the plan is whole: its last row says what is replaced.</summary>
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
        // Not a click at a place: the box grows as it fills and the button moves down
        // from where it was read, and it is grey until the box's change is told.
        var read = Part(dialog, "SecondaryButton");
        Assert.True(Comes(() => read.IsEnabled), "Read the Dates stayed grey with dates typed");
        read.AsButton().Invoke();

        var plan = Part(dialog, "sectionSchedulePlanRow2");
        Assert.Equal($"Replaces, 3 dates remembered on {DateText.Invariant(today, "d MMMM yyyy")}, from timetable.xlsx, block H", plan.Name);
        Assert.True(Comes(() => IsInReach(app, dialog, plan)), $"the plan's last row ({plan.BoundingRectangle}) is cut off");
        Assert.False(Part(dialog, "sectionSchedulePlanScroller").Patterns.Scroll.PatternOrDefault is { } scroll && scroll.VerticallyScrollable.Value,
                     "the end of the plan has to be scrolled to");
        int height = HeightStandingStill(plan, "the plan's last row at the smallest window");

        // The form above it scrolls, so its first and last boxes can both be reached.
        Assert.True(Part(dialog, "sectionScheduleForm").Patterns.Scroll.Pattern.VerticallyScrollable.Value,
                    "the form does not scroll, so it is cut off or the window is not at its smallest");

        // UI Automation may give only the part of a text that is seen: the row is as tall in a large window.
        WindowMinimumUiTests.ShowWindow(app.Window.Properties.NativeWindowHandle.Value, 3 /* SW_MAXIMIZE */);
        WindowMinimumUiTests.Settle(app.Window);
        int whole = HeightStandingStill(plan, "the plan's last row in a large window");
        Assert.True(Math.Abs(whole - height) <= 2, $"the plan's last row is cut off at the smallest window: {height} of its {whole} pixels are seen");
        MenuBar.CloseDialog(app);
        Assert.Equal(before, TimetableMemory.Read(app.WorkspacePath, CourseFixtures.Renamed, 1)?.Dates);
    }
}
