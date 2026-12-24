using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The course page's Settings | Planning tabs (#801) through the real window:
/// what no unit test can see. Choosing Planning writes what was being typed and
/// leaves no setting within reach of a key; the list holds the course's unit
/// plans and works from the keyboard; coming back to the window looks again; a
/// course with none shows the empty tab; the plan is on screen, the list follows
/// a link in it, and a link out of the planning folder goes nowhere. The doors are pointed at a stub
/// <c>claude.exe</c>, never started here. The rules are <c>PlanningTabTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class PlanningTabUiTests
{
    private const string Code = "SNC2D", WithNone = "SPH3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static void WithAnAssistant(Action drive)
    {
        string stubs = Directory.CreateTempSubdirectory("plantoir-plan-stubs").FullName;
        string? path = Environment.GetEnvironmentVariable("PATH");
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(stubs, "claude.exe"));
        Environment.SetEnvironmentVariable("PATH", stubs + Path.PathSeparator + path);
        try { drive(); }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            try { Directory.Delete(stubs, recursive: true); } catch { }
        }
    }

    private static void WriteAPlan(string course, string slug, string unit, string title, string first, string last)
    {
        string folder = Path.Combine(UnitPlans.PlanningFolder(course), slug);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, UnitPlans.PlanFileName),
            new JsonObject { ["unit"] = unit, ["title"] = title, ["firstClass"] = first, ["lastClass"] = last }.ToJsonString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, PlanningTab.PageName), "<!doctype html><title>" + title + "</title>");
    }

    /// <summary>Two units long past, so none covers today and the list starts on All Plans.</summary>
    private static void WriteTheCourses(string courses)
    {
        string course = EndToEnd.WriteCourse(courses, Code, "Grade 10 Science", new[] { "Concepts" });
        EndToEnd.WriteCourse(courses, WithNone, "Physics", new[] { "Concepts" });
        WriteAPlan(course, "unit-2-forces", "Unit 2", "Forces", "2001-03-05", "2001-03-16");
        WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
        File.WriteAllText(Path.Combine(UnitPlans.PlanningFolder(course), PlanningTab.PageName), "<!doctype html><title>All</title>");
    }

    private static bool Showing(DrivenApp app, string id)
    {
        try { return app.FindOrNull(id, TimeSpan.FromMilliseconds(200)) is { } found && !found.IsOffscreen; }
        catch { return false; }
    }

    private static void WaitToShow(DrivenApp app, string id) =>
        Assert.True(Retry.WhileFalse(() => Showing(app, id), Patience).Result, $"{id} never showed");

    /// <summary>The ids of the element with the keyboard and of everything around it.</summary>
    private static List<string> FocusedAndAbove(DrivenApp app)
    {
        var ids = new List<string>();
        try
        {
            var walker = app.Window.Automation.TreeWalkerFactory.GetControlViewWalker();
            for (var at = app.Window.Automation.FocusedElement(); at is not null && ids.Count < 40; at = walker.GetParent(at))
                ids.Add(at.Properties.AutomationId.ValueOrDefault ?? "");
        }
        catch { }
        return ids;
    }

    private static JsonNode? Settings(DrivenApp app)
    {
        try { return JsonNode.Parse(File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", Code, "course_config.json"))); }
        catch { return null; }
    }

    private static string Listed(DrivenApp app) => app.Find("planningUnitPopup", "the list of unit plans").Properties.ItemStatus.ValueOrDefault ?? "";

    private static List<string> InTheOpenList(DrivenApp app)
    {
        Assert.NotNull(Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("planningUnit-allPlans")), Patience).Result);
        return app.Desktop.FindAllDescendants().Where(e => (e.Properties.AutomationId.ValueOrDefault ?? "").StartsWith("planningUnit-", StringComparison.Ordinal))
            .Select(e => e.Name).ToList();
    }

    [UiFact]
    public void ChoosingPlanningWritesWhatWasTypedAndLeavesNoSettingInReach() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourses);
        app.SelectCourse(Code);
        WaitToShow(app, "courseTabPlanning");
        Assert.Equal(PlanningTabWording.TabSettings, app.Find("courseTabSettings", "the Settings tab").Name);
        Assert.Equal(PlanningTabWording.TabPlanning, app.Find("courseTabPlanning", "the Planning tab").Name);
        Assert.True(app.Find("courseTabSettings", "the Settings tab").Patterns.SelectionItem.Pattern.IsSelected.Value, "the page opens on Settings");

        // The multi-line box, holding the keyboard, and the tab chosen with no click to move it (the mac's fault, #708).
        app.Find("footerEditor", "the footer box").Focus();
        Assert.True(Retry.WhileFalse(() => FocusedAndAbove(app).Contains("footerEditor"), Patience).Result, "the footer box never took the keyboard");
        Keyboard.Type("typed");
        Wait.UntilInputIsProcessed();
        app.Find("courseTabPlanning", "the Planning tab").Patterns.SelectionItem.Pattern.Select();
        WaitToShow(app, "planningUnitPopup");
        Assert.False(Showing(app, "courseSettingsForm"), "the settings are drawn under Planning");
        Assert.True(Retry.WhileFalse(() => (string?)Settings(app)?["footer_html"] == "typed", Patience).Result, "what was typed was not written as the tab changed");

        Keyboard.Type("x");
        bool reachedTheList = false;
        for (int press = 0; press < 30; press++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            Wait.UntilInputIsProcessed();
            var focused = FocusedAndAbove(app);
            Assert.DoesNotContain("courseSettingsForm", focused);
            reachedTheList |= focused.Contains("planningUnitPopup");
        }
        Assert.True(reachedTheList, "Tab never reached the list");

        // Back on Settings: all as it was, and one Undo takes back what the switch wrote.
        app.ClickMiddleOf(app.Find("courseTabSettings", "the Settings tab"));
        WaitToShow(app, "courseSettingsForm");
        Assert.False(Showing(app, "planningUnitPopup"));
        Assert.Equal("typed", app.Find("footerEditor", "the footer box").AsTextBox().Text);
        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Settings(app) is { } now && string.IsNullOrEmpty((string?)now["footer_html"]), Patience).Result, "one Undo did not take it back");
    });

    [UiFact]
    public void TheListHoldsTheCoursesUnitPlansAndWorksFromTheKeyboard() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourses);
        app.SelectCourse(Code);
        WaitToShow(app, "courseTabPlanning");

        // The arrow keys on the bar choose, and the keyboard stays on it.
        app.ClickMiddleOf(app.Find("courseTabSettings", "the Settings tab"));
        Keyboard.Type(VirtualKeyShort.RIGHT);
        WaitToShow(app, "planningUnitPopup");
        Assert.Contains("courseTabPlanning", FocusedAndAbove(app));
        Assert.Equal(PlanningTabWording.UnitPopup, app.Find("planningUnitPopup", "the list").Name);
        Assert.Equal(PlanningTabWording.AllPlans, Listed(app));

        for (int press = 0; press < 5 && !FocusedAndAbove(app).Contains("planningUnitPopup"); press++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            Wait.UntilInputIsProcessed();
        }
        Assert.Contains("planningUnitPopup", FocusedAndAbove(app));
        Keyboard.Type(VirtualKeyShort.SPACE);
        Assert.Equal(new[] { PlanningTabWording.AllPlans, "Unit 1: Cells", "Unit 2: Forces" }, InTheOpenList(app));
        var forces = app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("planningUnit-unit:unit-2-forces"));
        for (int press = 0; press < 5 && !forces.Properties.HasKeyboardFocus.ValueOrDefault; press++)
        {
            Keyboard.Type(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed();
        }
        Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => Listed(app) == "Unit 2: Forces", Patience).Result, $"the list says \"{Listed(app)}\"");

        // Settings and back: the same unit.
        app.ClickMiddleOf(app.Find("courseTabSettings", "the Settings tab"));
        WaitToShow(app, "courseSettingsForm");
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        WaitToShow(app, "planningUnitPopup");
        Assert.Equal("Unit 2: Forces", Listed(app));

        // A unit planned meanwhile is listed once the window comes back.
        string course = Path.Combine(app.WorkspacePath, "courses", Code);
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Minimized);
        WriteAPlan(course, "unit-3-light", "Unit 3", "Light", "2001-04-05", "2001-04-16");
        app.Window.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Normal);
        app.BringToFront();
        Assert.True(Retry.WhileFalse(() =>
        {
            app.ClickMiddleOf(app.Find("planningUnitPopup", "the list"));
            bool there = InTheOpenList(app).Contains("Unit 3: Light");
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            Wait.UntilInputIsProcessed();
            return there;
        }, Patience).Result, "the new unit was never listed");
    });

    /// <summary>A page that is one link, as large as the view, so a click in its middle follows it.</summary>
    private static string LinkTo(string href) =>
        "<!doctype html><title>plan</title><body style='margin:0'><a href='" + href
        + "' style='display:block;width:100vw;height:100vh;background:#ddd'>next</a></body>";

    /// <summary>The address the plan's view is on, which a test run says on Reload.</summary>
    private static string OnScreen(DrivenApp app) =>
        app.FindOrNull("planningReload", TimeSpan.FromMilliseconds(300))?.Properties.ItemStatus.ValueOrDefault ?? "";

    private static void WaitForPage(DrivenApp app, string ending) =>
        Assert.True(Retry.WhileFalse(() => OnScreen(app).EndsWith(ending, StringComparison.OrdinalIgnoreCase), Patience).Result,
                    $"the plan never showed {ending}; it is on {OnScreen(app)}");

    private static bool Enabled(DrivenApp app, string id) => app.Find(id, id).IsEnabled;

    [UiFact]
    public void ThePlanIsOnScreenAndTheListFollowsIt() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(courses =>
        {
            WriteTheCourses(courses);
            string plans = UnitPlans.PlanningFolder(Path.Combine(courses, Code));
            File.WriteAllText(Path.Combine(plans, PlanningTab.PageName), LinkTo("unit-1-cells/index.html"));
            File.WriteAllText(Path.Combine(plans, "unit-1-cells", PlanningTab.PageName), LinkTo("../../../course_config.json"));
        });
        app.SelectCourse(Code);
        WaitToShow(app, "courseTabPlanning");
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        WaitToShow(app, "planningWebView");
        WaitForPage(app, "planning/index.html");
        Assert.Equal(PlanningTabWording.AllPlans, Listed(app));
        Assert.Equal(new[] { PlanningTabWording.Back, PlanningTabWording.Forward, PlanningTabWording.Reload },
                     new[] { "planningBack", "planningForward", "planningReload" }.Select(id => app.Find(id, id).Name));
        Assert.False(Enabled(app, "planningBack"), "Back is live with nowhere to go");
        Assert.False(Enabled(app, "planningForward"), "Forward is live with nowhere to go");
        Assert.True(Enabled(app, "planningReload"));

        // A link to a unit: the list names it. A link out of the folder: the page stays.
        app.ClickMiddleOf(app.Find("planningWebView", "the plan"));
        WaitForPage(app, "unit-1-cells/index.html");
        Assert.True(Retry.WhileFalse(() => Listed(app) == "Unit 1: Cells", Patience).Result, $"the list says \"{Listed(app)}\"");
        app.ClickMiddleOf(app.Find("planningWebView", "the plan"));
        Thread.Sleep(2000);
        Assert.EndsWith("unit-1-cells/index.html", OnScreen(app));

        app.ClickMiddleOf(app.Find("planningBack", "Back"));
        WaitForPage(app, "planning/index.html");
        Assert.True(Retry.WhileFalse(() => Listed(app) == PlanningTabWording.AllPlans, Patience).Result, "the list did not follow Back");
        Assert.True(Retry.WhileFalse(() => Enabled(app, "planningForward"), Patience).Result, "Forward stayed grey after Back");
        app.ClickMiddleOf(app.Find("planningForward", "Forward"));
        WaitForPage(app, "unit-1-cells/index.html");

        // Settings and back: the same page, and its history.
        app.ClickMiddleOf(app.Find("courseTabSettings", "the Settings tab"));
        WaitToShow(app, "courseSettingsForm");
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        WaitToShow(app, "planningWebView");
        Assert.EndsWith("unit-1-cells/index.html", OnScreen(app));
        Assert.True(Enabled(app, "planningBack"), "the history was lost on Settings");

        // The unit gone from the disk: Reload lands where the tab starts, and the list says so.
        Directory.Delete(Path.Combine(UnitPlans.PlanningFolder(Path.Combine(app.WorkspacePath, "courses", Code)), "unit-1-cells"), recursive: true);
        app.ClickMiddleOf(app.Find("planningReload", "Reload"));
        WaitForPage(app, "planning/index.html");
        Assert.Equal(PlanningTabWording.AllPlans, Listed(app));

        // One line for each of the two appearances, however many looks there were; no unit is named.
        string trail = File.ReadAllText(Path.Combine(app.StateDirectory, "Logs", "activity.txt"));
        Assert.Equal(2, trail.Split('\n').Count(line => line.Contains(Code + UnitPlans.TrailSeparator + "opened the Planning tab: ")));
        Assert.Contains(PlanningTrail.UnitPlans.Replace("{n}", "2"), trail);
        Assert.DoesNotContain("Cells", trail);
    });

    [UiFact]
    public void ACourseWithNoUnitPlansShowsTheEmptyTab() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourses);
        app.SelectCourse(WithNone);
        WaitToShow(app, "courseTabPlanning");
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        WaitToShow(app, "planningEmptyTitle");
        Assert.Equal(PlanningTabWording.EmptyTitle, app.Find("planningEmptyTitle", "the empty tab's title").Name);
        Assert.Equal(PlanningTabWording.EmptyDescription, app.Find("planningEmptyDescription", "the empty tab's sentence").Name);
        Assert.False(Showing(app, "planningUnitPopup"));
        Assert.False(Directory.Exists(UnitPlans.PlanningFolder(Path.Combine(app.WorkspacePath, "courses", WithNone))), "looking made a planning folder");

        // Another course's page opens on Settings.
        app.SelectCourse(Code);
        WaitToShow(app, "courseSettingsForm");
    });

    /// <summary>The tabs are there exactly when this computer has an assistant.</summary>
    [UiFact]
    public void WithNoAssistantThePageIsItsSettingsAlone()
    {
        bool hasOne = ClaudeCodeLauncher.FindClaude() is not null || CodexLauncher.FindCodex() is not null;
        using var app = new DrivenApp(WriteTheCourses);
        app.SelectCourse(Code);
        WaitToShow(app, "courseSettingsForm");
        if (hasOne) WaitToShow(app, "courseTabPlanning");
        else
        {
            Thread.Sleep(2000);
            Assert.False(Showing(app, "courseTabPlanning"), "a Planning tab with no assistant installed");
        }
    }
}
