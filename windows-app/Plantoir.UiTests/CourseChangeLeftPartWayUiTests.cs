using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #1070, ruling 240.1, through the real window: a change of the Curriculum
/// connections left part way is said with Finish, Put Everything Back and Not
/// Now, and after Not Now its line stands at the top of the course's page,
/// above the tabs, whichever is shown. The change is made to stop so by the
/// Debug build's <c>--connections-change-stops-part-way-for-tests</c>, which
/// holds two pages until a button is pressed. The rules are
/// <c>CurriculumConnectionChangeTests</c>'. Every wait is on a condition.
/// </summary>
[Collection("drives the real app")]
public class CourseChangeLeftPartWayUiTests
{
    private const string Code = "SNC2D", Listed = "curriculumConnections-listed", Folded = "curriculumConnections-folded";
    private const string Line = "changeLeftPartWayNotice", Finish = "changeLeftPartWayFinish", PutBack = "changeLeftPartWayPutBack";
    private static readonly string[] Pages = { "Conductivity", "Reflection" };
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static void WriteTheCourse(string courses)
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Tasks", "Ontario Curriculum" });
        foreach (string page in Pages) File.WriteAllText(Path.Combine(course, "Tasks", page + ".md"), "Words.\n\n## Curriculum connection\n\n![[A1.1]]\n");
        File.WriteAllText(Path.Combine(course, "Ontario Curriculum", "A1.1.md"), "plan an investigation of circuits\n");
    }

    private static DrivenApp Launch() => new(WriteTheCourse, extraArguments: new[] { "--connections-change-stops-part-way-for-tests" });

    private static bool Becomes(Func<bool> so) => Retry.WhileFalse(so, Patience, ignoreException: true).Result;

    private static bool IsChosen(AutomationElement item) => item.Patterns.SelectionItem.Pattern.IsSelected.Value;

    /// <summary>How many pages are in the box, and what the course has recorded.</summary>
    private static (int Folded, string Setting) OnDisk(DrivenApp app)
    {
        string course = Path.Combine(app.WorkspacePath, "courses", Code);
        int folded = Pages.Count(page => File.ReadAllText(Path.Combine(course, "Tasks", page + ".md")).Contains("> [!INFO]- Curriculum connection", StringComparison.Ordinal));
        return (folded, JsonNode.Parse(File.ReadAllText(Path.Combine(course, "course_config.json")))?["curriculum_connections"]?.ToString() ?? "absent");
    }

    /// <summary>Presses Folded into a box, waits for the message, and presses Escape: Not Now.</summary>
    private static void StopPartWayAndSayNotNow(DrivenApp app)
    {
        app.SelectCourse(Code);
        app.ClickMiddleOf(app.ShowInCourseSettings(Folded, "the second button"));
        AutomationElement? dialog = Retry.WhileNull(app.OpenDialog, Patience).Result;
        Assert.True(dialog is not null, "nothing was said of a change left part way");
        Assert.Equal(ChangeLeftPartWay.OnlySomeConnectionsFolded, dialog!.Name);
        string Button(string id) => dialog.FindFirstDescendant(cf => cf.ByAutomationId(id))?.Name ?? "none";
        Assert.Equal((ChangeLeftPartWay.FinishButton, ChangeLeftPartWay.PutEverythingBackButton, ChangeLeftPartWay.NotNowButton),
                     (Button("PrimaryButton"), Button("SecondaryButton"), Button("CloseButton")));
        Assert.Null(app.FindOrNull(Line, TimeSpan.Zero));
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Becomes(() => app.OpenDialog() is null), "Escape left the message up");
        Assert.True(Becomes(() => app.FindOrNull(Line, TimeSpan.Zero)?.Name == ChangeLeftPartWay.OnlySomeConnectionsFolded), "no line after Not Now");
        Assert.Equal((1, "absent"), OnDisk(app));
    }

    /// <summary>Above the tabs with Settings and with Planning shown, Finish before Put Everything Back; Put Everything Back there gives every page back.</summary>
    [UiFact]
    public void TheLineIsAboveTheTabsOnEitherAndPutsEverythingBack() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = Launch();
        StopPartWayAndSayNotNow(app);
        foreach (string tab in new[] { "courseTabSettings", "courseTabPlanning" })
        {
            Assert.True(Becomes(() => app.FindOrNull(tab, TimeSpan.Zero) is { IsOffscreen: false }), tab + " never showed");
            app.Find(tab, tab).Patterns.SelectionItem.Pattern.Select();
            Assert.True(Becomes(() => IsChosen(app.Find(tab, tab))), tab + " was not chosen");
            System.Drawing.Rectangle line = app.Find(Line, "the line").BoundingRectangle, finish = app.Find(Finish, "Finish").BoundingRectangle,
                                     back = app.Find(PutBack, "Put Everything Back").BoundingRectangle, tabs = app.Find(tab, tab).BoundingRectangle;
            Assert.True(line.Bottom <= tabs.Top && finish.Bottom <= tabs.Top, $"the line is not above the tabs with {tab} chosen");
            Assert.True(line.Right <= finish.Left && finish.Right <= back.Left, "not the words, Finish, Put Everything Back");
        }
        app.Find(PutBack, "Put Everything Back").AsButton().Invoke();
        Assert.True(Becomes(() => OnDisk(app) == (0, "absent")), "not every page was put back: " + OnDisk(app));
        app.AssertAbsent(Line, "the line", Patience);
    });

    /// <summary>
    /// Finish on the line makes the rest, and the settings, read again, show
    /// the form the course now has. Pressed by the keyboard, which is in this
    /// window and on something that can be pressed or typed in afterwards.
    /// </summary>
    [UiFact]
    public void FinishOnTheLineMakesTheRestAndTheSettingsShowIt()
    {
        using var app = Launch();
        StopPartWayAndSayNotNow(app);
        Assert.True(IsChosen(app.Find(Listed, "the first button")), "the button chosen is not the form the course has");
        CopyAPageEscapeUiTests.Front(app);
        app.Find(Finish, "Finish").Focus();
        Assert.True(Becomes(() => app.Find(Finish, "Finish").Properties.HasKeyboardFocus.ValueOrDefault), "Finish never had the keyboard");
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.True(Becomes(() => OnDisk(app) == (2, "folded")), "the rest was not made: " + OnDisk(app));
        app.AssertAbsent(Line, "the line", Patience);
        Assert.True(Becomes(() => app.Find("courseNameField", "the course's name").Properties.HasKeyboardFocus.ValueOrDefault), "the keyboard is not on the course's name, the first box under the line");
        Assert.True(Becomes(() => IsChosen(app.Find(Folded, "the second button"))), "the new form is not shown as chosen");
    }
}
