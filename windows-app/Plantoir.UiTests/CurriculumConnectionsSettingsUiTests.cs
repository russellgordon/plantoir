using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Course Settings' Curriculum connections (#1070) through the real window: the
/// two buttons side by side, the line right under them while they are greyed,
/// and a change that stops said while Planning is showing. The rules are
/// <c>CurriculumConnectionChangeTests</c>' and
/// <c>CurriculumConnectionExampleTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class CurriculumConnectionsSettingsUiTests
{
    private const string Code = "SNC2D", Page = "Testing Conductivity", Expectation = "plan an investigation of circuits";
    private const string Listed = "curriculumConnections-listed", Folded = "curriculumConnections-folded", Line = "curriculumConnectionsWait";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static void WriteTheCourse(string courses)
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Tasks", "Ontario Curriculum" });
        File.WriteAllText(Path.Combine(course, "Tasks", Page + ".md"), "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n");
        File.WriteAllText(Path.Combine(course, "Ontario Curriculum", "A1.1.md"), Expectation + "\n");
        PlanningTabUiTests.WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
    }

    private static string TheSetting(DrivenApp app)
    {
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json")))?["curriculum_connections"]?.ToString() ?? "absent"; }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException) { return "not readable now"; }
    }

    private static bool Becomes(Func<bool> so) => Retry.WhileFalse(so, Patience).Result;

    private static bool IsChosen(AutomationElement button) => button.Patterns.SelectionItem.Pattern.IsSelected.Value;

    /// <summary>
    /// One group of two, named with its label, side by side; greyed with the
    /// one line right under them while another program previews the course, and
    /// back with nothing pressed. The pictures are not handed to a screen reader.
    /// </summary>
    [UiFact]
    public void TheButtonsGreyWithTheLineRightUnderThem()
    {
        using var app = new DrivenApp(WriteTheCourse);
        app.SelectCourse(Code);
        AutomationElement folded = app.ShowInCourseSettings(Folded, "the second button"), listed = app.Find(Listed, "the first button");
        Assert.Equal((CourseSettingsWording.ConnectionsListed, CourseSettingsWording.ConnectionsFolded), (listed.Name, folded.Name));
        Assert.Equal(CourseSettingsWording.ConnectionsLabel, app.Find("curriculumConnections", "the two buttons' group").Name);
        Assert.True(IsChosen(listed) && !IsChosen(folded), "a course that has recorded nothing is listed in full");
        Assert.Equal(listed.BoundingRectangle.Top, folded.BoundingRectangle.Top);
        Assert.True(folded.BoundingRectangle.Left >= listed.BoundingRectangle.Right, "the buttons are not side by side");
        Assert.InRange(folded.BoundingRectangle.Width, listed.BoundingRectangle.Width - 2, listed.BoundingRectangle.Width + 2);
        Assert.Null(app.FindOrNull(Line, TimeSpan.Zero));
        Assert.DoesNotContain(Expectation, DrivenApp.TextsUnder(app.Find("courseSettingsForm", "the form")));

        using (WorkLease.Take(app.WorkspacePath, Code, WorkLease.Previewing, 1))
        {
            Assert.True(Becomes(() => app.FindOrNull(Line, TimeSpan.Zero)?.Name == CourseActivity.AvailableOncePreviewCompleted), "the line never showed");
            Assert.False(app.Find(Listed, "the first button").IsEnabled || app.Find(Folded, "the second button").IsEnabled, "the buttons are not greyed");
            System.Drawing.Rectangle button = app.Find(Listed, "the first button").BoundingRectangle, line = app.Find(Line, "the line").BoundingRectangle;
            Assert.InRange(line.Top, button.Bottom - 2, button.Bottom + button.Height);
        }
        Assert.True(Becomes(() => app.FindOrNull(Line, TimeSpan.Zero) is null && app.Find(Folded, "the second button").IsEnabled), "the buttons never came back");
        // Again, now that the pictures have long been read.
        Assert.DoesNotContain(Expectation, DrivenApp.TextsUnder(app.Find("courseSettingsForm", "the form")));
    }

    /// <summary>
    /// #1215: the keyboard is never on a greyed button. Another program's
    /// preview sends it to the information button beside the label; an arrow
    /// key's own change gives it back to the button it chose.
    /// </summary>
    [UiFact]
    public void TheKeyboardIsNeverOnAGreyedButton()
    {
        using var app = new DrivenApp(WriteTheCourse);
        app.SelectCourse(Code);
        AutomationElement listed = app.ShowInCourseSettings(Listed, "the first button");
        bool HasTheKeyboard(string id) => Becomes(() => app.Find(id, id) is { IsEnabled: true } it && it.Properties.HasKeyboardFocus.ValueOrDefault);
        CopyAPageEscapeUiTests.Front(app);
        listed.Focus();
        Assert.True(HasTheKeyboard(Listed), "the first button never had the keyboard");
        using (WorkLease.Take(app.WorkspacePath, Code, WorkLease.Previewing, 1))
        {
            Assert.True(Becomes(() => !app.Find(Listed, "the first button").IsEnabled), "the buttons never greyed");
            Assert.True(HasTheKeyboard("curriculumConnectionsInformation"), "the keyboard is not on the information button");
        }
        Assert.True(Becomes(() => app.Find(Listed, "the first button").IsEnabled), "the buttons never came back");

        CopyAPageEscapeUiTests.Front(app);
        app.Find(Listed, "the first button").Focus();
        Assert.True(HasTheKeyboard(Listed), "the first button did not take the keyboard again");
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.RIGHT);
        Assert.True(Becomes(() => TheSetting(app) == "folded"), "the arrow key did not change the course: the setting is " + TheSetting(app));
        Assert.True(HasTheKeyboard(Folded), "the keyboard did not come back to the button chosen");
        Assert.True(IsChosen(app.Find(Folded, "the second button")), "the button with the keyboard is not the one chosen");
    }

    /// <summary>
    /// A press that a held page stops, with Planning chosen meanwhile: the
    /// dialog is over Planning, and its Try Again changes the whole course.
    /// </summary>
    [UiFact]
    public void AStopIsSaidWhilePlanningIsShowing() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourse);
        app.SelectCourse(Code);
        AutomationElement? planning = null;
        Assert.True(Becomes(() => (planning = app.FindOrNull("courseTabPlanning", TimeSpan.Zero)) is { IsOffscreen: false }), "Planning never showed");
        string page = Path.Combine(app.WorkspacePath, "courses", Code, "Tasks", Page + ".md");
        string before = File.ReadAllText(page);
        AutomationElement folded = app.ShowInCourseSettings(Folded, "the second button");

        AutomationElement? dialog;
        using (new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            app.ClickMiddleOf(folded);
            planning!.Patterns.SelectionItem.Pattern.Select();
            Assert.True(app.OpenDialog() is null, "the dialog came before Planning was chosen, so this has shown nothing");
            Assert.True(planning.Patterns.SelectionItem.Pattern.IsSelected.Value, "Planning is not showing");
            dialog = Retry.WhileNull(app.OpenDialog, Patience).Result;
        }
        Assert.True(dialog is not null, "nothing was said over Planning");
        Assert.Equal(SaveThatStopped.ConnectionsNotFolded, dialog!.Name);
        Assert.Contains(DrivenApp.TextsUnder(dialog), text => text.Contains(Page, StringComparison.Ordinal));
        Assert.Equal(before, File.ReadAllText(page));
        Assert.Equal("absent", TheSetting(app));

        AutomationElement tryAgain = dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        Assert.Equal(SaveThatStopped.TryAgainButton, tryAgain.Name);
        app.ClickMiddleOf(tryAgain);
        Assert.True(Becomes(() => TheSetting(app) == "folded"), "Try Again did not change the course: the setting is " + TheSetting(app));
        Assert.Contains("> [!INFO]- Curriculum connection", File.ReadAllText(page));
        Assert.True(Becomes(() => app.OpenDialog() is null), "the dialog is still there");
        app.Find("courseTabSettings", "the Settings tab").Patterns.SelectionItem.Pattern.Select();
        Assert.True(Becomes(() => app.FindOrNull(Folded, TimeSpan.Zero) is { } now && IsChosen(now)), "the new form is not shown as chosen");
    });
}
