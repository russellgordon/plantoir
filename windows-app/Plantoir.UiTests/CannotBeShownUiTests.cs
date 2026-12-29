using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// "Unit Plans Can't Be Shown" and "The Map Can't Be Shown" wear the red circle
/// above their title, and an empty Coverage tab does not (#1229, ruling 288.5),
/// in the real window: Microsoft's own variable sends WebView2 to a folder with
/// no browser in it. Help's is <see cref="HelpCannotBeShownUiTests"/>', the
/// light, dark and contrast looks <see cref="LightAndDarkUiTests"/>'.
/// </summary>
[Collection("drives the real app")]
public sealed class CannotBeShownUiTests
{
    // MARK: - Stored properties

    private const string Code = "SNC2D";
    private const string BrowserFolder = "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER";

    // MARK: - Functions

    /// <summary>Runs <paramref name="drive"/> with no browser for a web view to use, and puts the PC's own back.</summary>
    private static void WithNoBrowser(Action drive)
    {
        string? before = Environment.GetEnvironmentVariable(BrowserFolder);
        string empty = Directory.CreateTempSubdirectory("plantoir-no-browser-").FullName;
        Environment.SetEnvironmentVariable(BrowserFolder, empty);
        try { drive(); }
        finally
        {
            Environment.SetEnvironmentVariable(BrowserFolder, before);
            try { Directory.Delete(empty, recursive: true); } catch (IOException) { }
        }
    }

    private static AutomationElement Titled(DrivenApp app, string id, string title)
    {
        Assert.True(Retry.WhileFalse(() => app.FindOrNull(id, TimeSpan.FromMilliseconds(200)) is { IsOffscreen: false } found && found.Name == title,
                                     DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200), ignoreException: true).Result, $"\"{title}\" never showed");
        return app.Find(id, title);
    }

    private static int RedAbove(AutomationElement window, AutomationElement title) =>
        WindowPicture.PixelsJustAbove(window, title, LightAndDarkUiTests.RedInLight) + WindowPicture.PixelsJustAbove(window, title, LightAndDarkUiTests.RedInDark);

    /// <summary>Whether the red circle comes to be drawn above <paramref name="title"/>, in light or in dark.</summary>
    internal static bool HasTheCircleAbove(AutomationElement window, AutomationElement title) =>
        Retry.WhileFalse(() => RedAbove(window, title) > 0, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(300)).Result;

    /// <summary>
    /// Whether the circle is among the parts that <paramref name="title"/> stands
    /// with, drawn yet or not: one put away is in no view. Narrator passes over
    /// it, so it is found in the raw view alone.
    /// </summary>
    private static bool TheCircleIsWith(DrivenApp app, AutomationElement title)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        AutomationElement around = walker.GetParent(title) ?? throw new Xunit.Sdk.XunitException("the title stands in nothing");
        return Look(around);

        bool Look(AutomationElement part)
        {
            for (var child = walker.GetFirstChild(part); child is not null; child = walker.GetNextSibling(child))
                if (child.Properties.AutomationId.ValueOrDefault == "cannotBeShownMark" || Look(child)) return true;
            return false;
        }
    }

    /// <summary>The Planning tab of a course with one unit plan, on a PC that cannot show it.</summary>
    internal static void WithUnitPlansThatCannotBeShown(Action<DrivenApp, AutomationElement> look) =>
        WithNoBrowser(() => PlanningTabUiTests.WithAnAssistant(() =>
        {
            using var app = new DrivenApp(courses =>
            {
                string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Concepts" });
                PlanningTabUiTests.WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
                File.WriteAllText(Path.Combine(UnitPlans.PlanningFolder(course), PlanningTab.PageName), "<!doctype html><title>All</title>");
            });
            app.SelectCourse(Code);
            PlanningTabUiTests.WaitToShow(app, "courseTabPlanning");
            app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
            look(app, Titled(app, "planningCannotShowTitle", PlanningTabWording.CannotShowTitle));
        }));

    /// <summary>Section 1's Coverage tab, its title as <paramref name="title"/> says.</summary>
    private static void OnTheCoverageTab(Action<string>? beforeLaunch, string title, Action<DrivenApp, AutomationElement> look)
    {
        using var app = new DrivenApp(CoverageTabUiTests.WithACurriculum, beforeLaunch: beforeLaunch);
        app.SelectSection(CoverageTabUiTests.Code, 1);
        PlanningTabUiTests.WaitToShow(app, "sectionTabCoverage");
        app.ClickMiddleOf(app.Find("sectionTabCoverage", "the Coverage tab"));
        look(app, Titled(app, "coverageInsteadTitle", title));
    }

    [UiFact]
    public void UnitPlansCannotBeShownWearsTheRedCircle() => WithUnitPlansThatCannotBeShown((app, title) =>
    {
        Assert.True(HasTheCircleAbove(app.Window, title), "no red circle above the title");
        WindowPicture.IfAsked(app.Window, "unit-plans-cannot-be-shown");
    });

    [UiFact]
    public void TheMapCannotBeShownWearsTheRedCircle() => WithNoBrowser(() =>
        OnTheCoverageTab(CoverageTabUiTests.SeedAMap, CoverageTabWording.Sentence("cannotShowTitle"), (app, title) =>
        {
            Assert.True(HasTheCircleAbove(app.Window, title), "no red circle above the title");
            // What the empty tab is asked, answered the other way.
            Assert.True(TheCircleIsWith(app, title), "the circle is not found by its name");
            WindowPicture.IfAsked(app.Window, "the-map-cannot-be-shown");
        }));

    /// <summary>The title and the circle are shown or put away in one go, so once the title is there the answer is settled, painted or not.</summary>
    [UiFact]
    public void AnEmptyCoverageTabHasNoCircle() =>
        OnTheCoverageTab(null, CoverageTabWording.Sentence("emptyTitle"),
                         (app, title) => Assert.False(TheCircleIsWith(app, title), "an empty tab wears the circle"));
}
