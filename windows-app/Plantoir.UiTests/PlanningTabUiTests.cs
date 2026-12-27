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
/// a link in it, and a link out of the planning folder goes nowhere; an Undo keeps the tab;
/// Open in Browser and Plan a Unit. The doors are pointed at stubs: no assistant
/// and no browser is ever started here. The rules are <c>PlanningTabTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class PlanningTabUiTests
{
    private const string Code = "SNC2D", WithNone = "SPH3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    internal static void WithAnAssistant(Action drive) => WithAssistants(codexToo: false, drive);

    private static void WithAssistants(bool codexToo, Action drive)
    {
        string stubs = Directory.CreateTempSubdirectory("plantoir-plan-stubs").FullName;
        string? path = Environment.GetEnvironmentVariable("PATH");
        string where = Path.Combine(Environment.SystemDirectory, "where.exe");
        File.Copy(where, Path.Combine(stubs, "claude.exe"));
        if (codexToo)
        {
            File.Copy(where, Path.Combine(stubs, "node.exe"));
            File.WriteAllText(Path.Combine(stubs, "cli.js"), "");
            File.WriteAllText(Path.Combine(stubs, "codex.cmd"), "@\"%~dp0node.exe\" \"%~dp0cli.js\" %*\r\n@exit\r\n");
        }
        Environment.SetEnvironmentVariable("PATH", stubs + Path.PathSeparator + path);
        try { drive(); }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            try { Directory.Delete(stubs, recursive: true); } catch { }
        }
    }

    internal static void WriteAPlan(string course, string slug, string unit, string title, string first, string last)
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

    internal static void WaitToShow(DrivenApp app, string id) =>
        Assert.True(Retry.WhileFalse(() => Showing(app, id), Patience).Result, $"{id} never showed");

    /// <summary>
    /// A real click on a control once it is on screen itself (#1203): one tab
    /// can show a moment before the tab beside it. A click that would miss is
    /// never made, so there is nothing to undo before trying again.
    /// </summary>
    private static void ClickOnceShown(DrivenApp app, string id, string describedAs)
    {
        string missed = "";
        Assert.True(Retry.WhileFalse(() =>
        {
            try { app.ClickMiddleOf(app.Find(id, describedAs)); return true; }
            catch (ClickWouldMissException miss) { missed = miss.Message; return false; }
        }, Patience).Result, missed);
    }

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

    internal static string Listed(DrivenApp app) => app.Find("planningUnitPopup", "the list of unit plans").Properties.ItemStatus.ValueOrDefault ?? "";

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
        ClickOnceShown(app, "courseTabSettings", "the Settings tab");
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
        ClickOnceShown(app, "courseTabSettings", "the Settings tab");
        Assert.True(Retry.WhileFalse(() => FocusedAndAbove(app).Contains("courseTabSettings"), Patience).Result, "the tabs never took the keyboard");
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
        ClickOnceShown(app, "courseTabSettings", "the Settings tab");
        WaitToShow(app, "courseSettingsForm");
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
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
            ClickOnceShown(app, "planningUnitPopup", "the list");
            bool there = InTheOpenList(app).Contains("Unit 3: Light");
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            Wait.UntilInputIsProcessed();
            return there;
        }, Patience).Result, "the new unit was never listed");
    });

    /// <summary>A page that is one link, as large as the view, so a click in its middle follows it.</summary>
    internal static string LinkTo(string href) =>
        "<!doctype html><title>plan</title><body style='margin:0'><a href='" + href
        + "' style='display:block;width:100vw;height:100vh;background:#ddd'>next</a></body>";

    /// <summary>The address the plan's view is on, which a test run says on Reload.</summary>
    private static string OnScreen(DrivenApp app) =>
        app.FindOrNull("planningReload", TimeSpan.FromMilliseconds(300))?.Properties.ItemStatus.ValueOrDefault ?? "";

    internal static void WaitForPage(DrivenApp app, string ending) =>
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
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitToShow(app, "planningWebView");
        WaitForPage(app, "planning/index.html");
        Assert.Equal(PlanningTabWording.AllPlans, Listed(app));
        Assert.Equal(new[] { PlanningTabWording.Back, PlanningTabWording.Forward, PlanningTabWording.Reload },
                     new[] { "planningBack", "planningForward", "planningReload" }.Select(id => app.Find(id, id).Name));
        Assert.False(Enabled(app, "planningBack"), "Back is live with nowhere to go");
        Assert.False(Enabled(app, "planningForward"), "Forward is live with nowhere to go");
        Assert.True(Enabled(app, "planningReload"));

        // A link to a unit: the list names it. A link out of the folder: the page stays.
        ClickOnceShown(app, "planningWebView", "the plan");
        WaitForPage(app, "unit-1-cells/index.html");
        Assert.True(Retry.WhileFalse(() => Listed(app) == "Unit 1: Cells", Patience).Result, $"the list says \"{Listed(app)}\"");
        ClickOnceShown(app, "planningWebView", "the plan");
        Thread.Sleep(2000);
        Assert.EndsWith("unit-1-cells/index.html", OnScreen(app));

        ClickOnceShown(app, "planningBack", "Back");
        WaitForPage(app, "planning/index.html");
        Assert.True(Retry.WhileFalse(() => Listed(app) == PlanningTabWording.AllPlans, Patience).Result, "the list did not follow Back");
        Assert.True(Retry.WhileFalse(() => Enabled(app, "planningForward"), Patience).Result, "Forward stayed grey after Back");
        ClickOnceShown(app, "planningForward", "Forward");
        WaitForPage(app, "unit-1-cells/index.html");

        // Settings and back: the same page, and its history.
        ClickOnceShown(app, "courseTabSettings", "the Settings tab");
        WaitToShow(app, "courseSettingsForm");
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitToShow(app, "planningWebView");
        Assert.EndsWith("unit-1-cells/index.html", OnScreen(app));
        Assert.True(Enabled(app, "planningBack"), "the history was lost on Settings");

        // The unit gone from the disk: Reload lands where the tab starts, and the list says so.
        Directory.Delete(Path.Combine(UnitPlans.PlanningFolder(Path.Combine(app.WorkspacePath, "courses", Code)), "unit-1-cells"), recursive: true);
        ClickOnceShown(app, "planningReload", "Reload");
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
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitToShow(app, "planningEmptyTitle");
        Assert.Equal(PlanningTabWording.EmptyTitle, app.Find("planningEmptyTitle", "the empty tab's title").Name);
        Assert.Equal(PlanningTabWording.EmptyDescription, app.Find("planningEmptyDescription", "the empty tab's sentence").Name);
        Assert.False(Showing(app, "planningUnitPopup"));
        Assert.False(Directory.Exists(UnitPlans.PlanningFolder(Path.Combine(app.WorkspacePath, "courses", WithNone))), "looking made a planning folder");

        // Another course's page opens on Settings.
        app.SelectCourse(Code);
        WaitToShow(app, "courseSettingsForm");
    });

    /// <summary>
    /// Any Undo reads the course again and makes its page anew: Planning goes
    /// on showing, on the same page of the same unit, and it is one appearance.
    /// </summary>
    [UiFact]
    public void AnUndoOnPlanningGoesOnWithTheSamePage() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourses);
        app.SelectCourse(Code);
        WaitToShow(app, "courseTabPlanning");
        string? before = Settings(app)?.ToJsonString();
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Settings(app)?.ToJsonString() is { } now && now != before && now.Contains("class_number"), Patience).Result,
                    "the switch never reached the file");

        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitForPage(app, "planning/index.html");
        ClickOnceShown(app, "planningUnitPopup", "the list");
        InTheOpenList(app);
        DrivenApp.PressMenuItem(app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("planningUnit-unit:unit-2-forces"))!);
        WaitForPage(app, "unit-2-forces/index.html");
        app.Find("planShareProtect", "Protect").AsCheckBox().Toggle();

        EndToEnd.PressMenuBarItem(app, "Edit", "editUndo");
        Assert.True(Retry.WhileFalse(() => Settings(app)?.ToJsonString() is { } now && !now.Contains("class_number"), Patience).Result, "Undo never reached the file");
        Thread.Sleep(2000);   // the page is made anew after the file is put back
        WaitToShow(app, "planningWebView");
        WaitForPage(app, "unit-2-forces/index.html");
        Assert.Equal("Unit 2: Forces", Listed(app));
        Assert.True(app.Find("courseTabPlanning", "the Planning tab").Patterns.SelectionItem.Pattern.IsSelected.Value, "the tab changed");
        Assert.False(app.Find("courseTabSettings", "the Settings tab").Patterns.SelectionItem.Pattern.IsSelected.Value, "two tabs are marked");
        Assert.False(Showing(app, "courseSettingsForm"), "Settings is drawn under Planning");
        Assert.True(app.Find("planShareProtect", "Protect").AsCheckBox().IsChecked, "the tick for a password came off by itself");
        string trail = File.ReadAllText(Path.Combine(app.StateDirectory, "Logs", "activity.txt"));
        Assert.Single(trail.Split('\n'), line => line.Contains(Code + UnitPlans.TrailSeparator + "opened the Planning tab: "));
    });

    /// <summary>
    /// #1203: with the plan's page in the accessibility tree, the sharing
    /// controls after it are found, and are never taken for absent. When the web
    /// view takes that page as its own, UI Automation's search of the window
    /// ends with it. That comes in its own time (in some runs at once, in
    /// others not in five minutes), so this test cannot wait for it; the search
    /// that goes on past it is proved by <see cref="PastWebViewsRuleTests"/>.
    /// </summary>
    [UiFact]
    public void TheSharingControlsAreFoundWithThePlansPageInTheTree() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(WriteTheCourses);
        ShowPlanning(app, Code, "planShareBar");
        app.Find("RootWebArea", "the plan's page");
        foreach (string id in new[] { "planShareBar", "planShareProtect", "planShareAnswerKeys", "planShareButton" })
            Assert.False(app.Find(id, id).IsOffscreen, $"{id} is not on screen");
        Assert.Throws<Xunit.Sdk.XunitException>(() => app.AssertAbsent("planShareProtect", "Protect"));
    });

    /// <summary>
    /// The page on screen, and not the list's, is what the browser is handed. A
    /// driven run writes what it would have opened and starts no browser.
    /// </summary>
    [UiFact]
    public void OpenInBrowserHandsOverThePageOnScreen() => WithAnAssistant(() =>
    {
        using var app = new DrivenApp(courses =>
        {
            WriteTheCourses(courses);
            string plans = UnitPlans.PlanningFolder(Path.Combine(courses, Code));
            File.WriteAllText(Path.Combine(plans, PlanningTab.PageName), LinkTo("unit-1-cells/correlation.html"));
            File.WriteAllText(Path.Combine(plans, "unit-1-cells", "correlation.html"), "<!doctype html><title>correlation</title>");
        });
        string page = Path.Combine(UnitPlans.PlanningFolder(Path.Combine(app.WorkspacePath, "courses", Code)), "unit-1-cells", "correlation.html");
        app.SelectCourse(Code);
        WaitToShow(app, "courseTabPlanning");
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitForPage(app, "planning/index.html");
        var button = app.Find("planningOpenInBrowser", "Open in Browser");
        Assert.Equal(PlanningTabWording.OpenInBrowser, button.Name);
        Assert.Equal(PlanningTabWording.OpenInBrowserHelp, button.HelpText);
        Assert.True(button.IsEnabled);

        ClickOnceShown(app, "planningWebView", "the plan");
        WaitForPage(app, "unit-1-cells/correlation.html");
        ClickOnceShown(app, "planningOpenInBrowser", "Open in Browser");
        string opened = Path.Combine(app.StateDirectory, WindowsDefaultBrowser.OpenedFileName);
        Assert.True(Retry.WhileFalse(() => File.Exists(opened), Patience).Result, "nothing was handed to a browser");
        Assert.EndsWith(" | " + new Uri(page).AbsoluteUri, Assert.Single(File.ReadAllLines(opened)));

        // The press is over before the page goes: the app's own thread answers this once the press has judged
        // the button again. A page gone while it was still at it greys the button at once, and rightly.
        Assert.True(Enabled(app, "planningOpenInBrowser"));

        // The page gone since the button was drawn: said, nothing opened, and then greyed with the reason.
        File.Delete(page);
        ClickOnceShown(app, "planningOpenInBrowser", "Open in Browser");
        var alert = Retry.WhileNull(() => app.OpenDialog(), Patience).Result;
        Assert.NotNull(alert);
        Assert.Equal(PlanningTabWording.OpenInBrowserCouldNotOpenTitle, alert!.Name);
        Assert.Contains(PlanningTabWording.OpenInBrowserPageIsGone, DrivenApp.TextsUnder(alert!));
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "the alert never closed");
        Assert.False(Enabled(app, "planningOpenInBrowser"));
        Assert.Equal(PlanningTabWording.OpenInBrowserPageIsGone, app.Find("planningOpenInBrowser", "Open in Browser").HelpText);
        Assert.Single(File.ReadAllLines(opened));

        string trail = File.ReadAllText(Path.Combine(app.StateDirectory, "Logs", "activity.txt"));
        Assert.Single(trail.Split('\n'), line => line.Contains(PlanInTheBrowser.TrailText(Code, PlanInTheBrowser.Kind.Correlation)));
    });

    /// <summary>
    /// Plan a Unit from the empty tab, and Revise With on a course with plans,
    /// through the real doors to stub assistants that write down what they were handed.
    /// </summary>
    [UiFact]
    public void PlanAUnitAndReviseWithHandOverTheContractsWords()
    {
        string stubs = Directory.CreateTempSubdirectory("plantoir-plan-doors").FullName;
        string output = Path.Combine(stubs, "argv.txt"), probe = FixWithButtonsUiTests.Probe(stubs);
        File.Copy(probe, Path.Combine(stubs, "claude.exe"));
        File.Copy(probe, Path.Combine(stubs, "node.exe"));
        File.WriteAllText(Path.Combine(stubs, "cli.js"), "");
        File.WriteAllText(Path.Combine(stubs, "codex.cmd"), "@\"%~dp0node.exe\" \"%~dp0cli.js\" %*\r\n@exit\r\n");
        // npm's own shape: its text names the package, which is how the door knows it for GitHub's (CopilotIdentity).
        string package = Directory.CreateDirectory(Path.Combine(stubs, "node_modules", "@github", "copilot")).FullName;
        File.WriteAllText(Path.Combine(package, "cli.js"), "");
        File.WriteAllText(Path.Combine(stubs, "copilot.cmd"), "@\"%~dp0node.exe\" \"%~dp0node_modules\\@github\\copilot\\cli.js\" %*\r\n@exit\r\n");
        string? path = Environment.GetEnvironmentVariable("PATH"), told = Environment.GetEnvironmentVariable("PLANTOIR_PROBE_OUTPUT");
        Environment.SetEnvironmentVariable("PATH", stubs + Path.PathSeparator + path);
        Environment.SetEnvironmentVariable("PLANTOIR_PROBE_OUTPUT", output);
        try
        {
            using var app = new DrivenApp(WriteTheCourses);
            string course = Path.Combine(app.WorkspacePath, "courses", WithNone);
            app.SelectCourse(WithNone);
            WaitToShow(app, "courseTabPlanning");
            ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
            WaitToShow(app, "planAUnitWithClaude");
            var claude = app.Find("planAUnitWithClaude", "Plan a Unit with Claude");
            var codex = app.Find("planAUnitWithCodex", "Plan a Unit with Codex");
            Assert.Equal(PlanAUnit.ClaudeButtonTitle, claude.Name);
            Assert.Equal(PlanAUnit.CodexButtonTitle, codex.Name);
            Assert.True(claude.BoundingRectangle.Left < codex.BoundingRectangle.Left, "Claude's first");
            Assert.True(claude.BoundingRectangle.Top > app.Find("planningEmptyDescription", "the sentence").BoundingRectangle.Bottom - 1, "under the sentence");

            app.ClickMiddleOf(claude);
            Assert.Equal(PlanAUnit.OpeningMessage(WithNone, "Physics"), FixWithButtonsUiTests.Arrived(output)[^1]);
            app.BringToFront();
            ClickOnceShown(app, "planAUnitWithCodex", "Plan a Unit with Codex");
            Assert.Equal(PlanAUnit.OpeningMessage(WithNone, "Physics"), FixWithButtonsUiTests.Arrived(output)[^1]);
            app.BringToFront();
            Assert.Equal(PlanAUnit.CopilotButtonTitle, app.Find("planAUnitWithCopilot", "Plan a Unit with GitHub Copilot").Name);
            ClickOnceShown(app, "planAUnitWithCopilot", "Plan a Unit with GitHub Copilot");
            Assert.Equal(PlanAUnit.OpeningMessage(WithNone, "Physics"), FixWithButtonsUiTests.Arrived(output)[^1]);
            // What is planned there, the assistant makes: Plantoir makes no planning folder.
            Assert.False(Directory.Exists(UnitPlans.PlanningFolder(course)), "the door made a planning folder");

            app.BringToFront();
            app.SelectCourse(Code);
            WaitToShow(app, "courseSettingsForm");
            // Through its own pattern: the pointer on it opens it, and a click may then close it again (OtherAssistantsSettingsUiTests).
            MenuBar.Open(app, "Course", "courseReviseWith")["courseReviseWith"].Patterns.ExpandCollapse.Pattern.Expand();
            var revise = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("courseReviseWithClaude")), Patience).Result;
            Assert.NotNull(revise);
            DrivenApp.PressMenuItem(revise!);
            var plans = UnitPlans.Read(Path.Combine(app.WorkspacePath, "courses", Code)).Plans;
            Assert.EndsWith(UnitPlans.GreetingSentence(plans), FixWithButtonsUiTests.Arrived(output)[^1]);
            app.BringToFront();
            MenuBar.Open(app, "Course", "courseReviseWith")["courseReviseWith"].Patterns.ExpandCollapse.Pattern.Expand();
            var withCopilot = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId("courseReviseWithCopilot")), Patience).Result;
            Assert.NotNull(withCopilot);
            DrivenApp.PressMenuItem(withCopilot!);
            Assert.EndsWith(UnitPlans.GreetingSentence(plans), FixWithButtonsUiTests.Arrived(output)[^1]);

            string trail = File.ReadAllText(Path.Combine(app.StateDirectory, "Logs", "activity.txt"));
            Assert.Contains(PlanAUnit.TrailText(WithNone, FixWithAssistant.Assistant.Claude), trail);
            Assert.Contains(PlanAUnit.TrailText(WithNone, FixWithAssistant.Assistant.Codex), trail);
            Assert.Contains(" · reminded of 2 unit plans", trail);
            Assert.DoesNotContain("Cells", trail);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            Environment.SetEnvironmentVariable("PLANTOIR_PROBE_OUTPUT", told);
            try { Directory.Delete(stubs, recursive: true); } catch { }
        }
    }

    // ---- The sizes (slice 6, #838) -------------------------------------------

    private const string Shared = "ENG2D";

    /// <summary>A plan taller than any window, the bar at its longest before a share and after one, and a course with no plans.</summary>
    private static void WriteTheTallCourses(string courses)
    {
        WriteTheCourses(courses);
        string shared = EndToEnd.WriteCourse(courses, Shared, "English", new[] { "Concepts" });
        WriteAPlan(shared, "unit-1-voices", "Unit 1", "Voices from many places and what each of them says about home", "2001-02-05", "2001-02-16");
        foreach (string code in new[] { Code, Shared })
            File.WriteAllText(Path.Combine(UnitPlans.PlanningFolder(Path.Combine(courses, code)), PlanningTab.PageName),
                "<!doctype html><title>All</title>" + string.Concat(Enumerable.Range(1, 80).Select(row => $"<div style='height:44px'>Lesson {row}</div>")));
        int year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
        foreach (int shownYear in new[] { year, year - 1 })
        {
            string marker = PlanSharing.MarkerPath(shared, shownYear);
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            // No "name", so nothing here is ever looked up on the web.
            File.WriteAllText(marker, "{\"address\": \"https://english-unit-plans-with-a-long-name-" + PlanSharing.YearLabel(shownYear)
                + ".invalid/\", \"state\": \"shared\", \"asked\": \"protected\", \"protected\": true, \"failClosed\": false}");
        }
    }

    [UiFact]
    public void InTheSmallestWindowNothingOnTheTabIsCutOff() => WithAssistants(codexToo: true, () => CheckTheSizes(percent: 100));

    /// <summary>
    /// Windows' "Text size" at its largest, 225%, for the length of the test.
    /// It is the whole computer's setting, so this runs in a virtual machine
    /// only, and a run killed half way is put right by the next
    /// (<see cref="WindowsTextSize"/>).
    /// </summary>
    [TextSizeFact]
    public void AtTheLargestTextNothingOnTheTabIsCutOff() =>
        WithAssistants(codexToo: true, () => WindowsTextSize.Real.During(225, () => CheckTheSizes(percent: 225)));

    private static void CheckTheSizes(int percent)
    {
        using var app = new DrivenApp(WriteTheTallCourses);
        ShowPlanning(app, Code, "planShareBar");
        // What makes the larger text a test of anything: the words grew, and the icons beside them did not.
        double grown = app.Find("planShareButton", "Share Unit Plans").BoundingRectangle.Height
                       / (double)app.Find("planningReload", "Reload").BoundingRectangle.Height;
        Assert.True(percent > 100 ? grown > 1.35 : grown < 1.35, $"at {percent}% text the button is {grown:0.00} times as high as an icon's");

        CheckTheTab(app, "planShareBar", "planShareProtect", "planShareAnswerKeys", "planShareButton");
        ShowPlanning(app, Shared, "planShareAddress");
        CheckTheTab(app, "planShareBar", "planShareAddress", "planShareCopyLink", "planShareAgain", "planShareChangePassword",
                    "planShareRemovePassword", "planShareStop");
        ShowPlanning(app, WithNone, "planningEmptyTitle");
        CheckTheTab(app, "planningInstead", "planAUnitWithClaude", "planAUnitWithCodex");
    }

    private static void ShowPlanning(DrivenApp app, string code, string shows)
    {
        app.SelectCourse(code);
        WaitToShow(app, "courseTabPlanning");
        ClickOnceShown(app, "courseTabPlanning", "the Planning tab");
        WaitToShow(app, shows);
    }

    /// <summary>
    /// The window as large as the screen, then as small as it goes. In the small
    /// one every control is inside its area, over no other, at its whole width
    /// or with its words on more lines, and comes into sight when Tab reaches it.
    /// </summary>
    private static void CheckTheTab(DrivenApp app, string area, params string[] controls)
    {
        IntPtr handle = app.Window.Properties.NativeWindowHandle.Value;
        WindowMinimumUiTests.ShowWindow(handle, 3 /* SW_MAXIMIZE */);
        WindowMinimumUiTests.Settle(app.Window);
        var whole = app.Find(area, area).BoundingRectangle;
        KeyboardOnTheSecond();
        var wide = controls.ToDictionary(id => id, id => Reached(id, whole));
        WindowMinimumUiTests.ShowWindow(handle, 9 /* SW_RESTORE */);
        WindowMinimumUiTests.Settle(app.Window);
        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);

        var window = app.Window.BoundingRectangle;
        var room = app.Find(area, area).BoundingRectangle;
        var tab = app.Find("courseTabPlanning", "the Planning tab").BoundingRectangle;
        Assert.True(window.Contains(tab), $"the tabs {tab} are outside the window {window}");
        Assert.True(window.Contains(room) && room.Top >= tab.Bottom - 1, $"{area} {room} is not under the tabs {tab} and inside the window {window}");
        if (area == "planShareBar")
        {
            var list = app.Find("planningUnitPopup", "the list").BoundingRectangle;
            var plan = app.Find("planningWebView", "the plan").BoundingRectangle;
            var last = app.Find("planningOpenInBrowser", "Open in Browser").BoundingRectangle;
            Assert.True(list.Top >= tab.Bottom - 1 && list.Right <= app.Find("planningBack", "Back").BoundingRectangle.Left, $"the list {list} is over something");
            Assert.True(last.Right <= room.Right + 1 && last.Width > 0, $"Open in Browser {last} runs out of {room}");
            Assert.True(plan.Top >= list.Bottom - 1 && plan.Bottom <= room.Top + 1 && plan.Height >= 40, $"the plan {plan} is not between {list} and {room}");
        }

        // One at a time: what is scrolled out of sight has no box to measure.
        KeyboardOnTheSecond();
        foreach (string id in controls)
        {
            var small = Reached(id, room);
            Assert.True(small.Left >= room.Left && small.Right <= room.Right + 1, $"{id} {small} runs out of {room}");
            Assert.True(small.Width >= wide[id].Width - 2 || small.Height > wide[id].Height + 4, $"{id} was cut from {wide[id]} to {small}");
            foreach (string other in controls)
            {
                var beside = app.Find(other, other).BoundingRectangle;
                Assert.False(id != other && System.Drawing.Rectangle.Intersect(small, beside) is { Width: > 1, Height: > 1 },
                             $"{id} {small} is over {other} {beside}");
            }
        }
        foreach (var words in app.Find(area, area).FindAllDescendants(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Text)))
            Assert.True(words.BoundingRectangle.IsEmpty || words.BoundingRectangle.Right <= room.Right + 1, $"\"{words.Name}\" {words.BoundingRectangle} runs out of {room}");

        bool HasTheKeyboard(string id) => app.Find(id, id).Properties.HasKeyboardFocus.ValueOrDefault;

        // The controls are in Tab's own order, so Tab goes from each to the next. UI Automation's Focus only
        // starts the walk: it is no key, and WinUI scrolls to what a key reaches (#1203).
        void KeyboardOnTheSecond()
        {
            app.Find(controls[1], controls[1]).Focus();
            Assert.True(Retry.WhileFalse(() => HasTheKeyboard(controls[1]), Patience).Result, $"{controls[1]} never took the keyboard: {WhereTheKeyboardIs(app)}");
        }

        // The control a real key reaches: Shift+Tab for the first, Tab for each after it. Its box, once it is
        // in sight and has stopped moving.
        System.Drawing.Rectangle Reached(string id, System.Drawing.Rectangle inside)
        {
            string key = id == controls[0] ? "Shift+Tab" : "Tab";
            if (id == controls[0]) Keyboard.TypeSimultaneously(VirtualKeyShort.SHIFT, VirtualKeyShort.TAB);
            else Keyboard.Type(VirtualKeyShort.TAB);
            Assert.True(Retry.WhileFalse(() => HasTheKeyboard(id), Patience).Result, $"{key} never reached {id}: {WhereTheKeyboardIs(app)}");
            var box = System.Drawing.Rectangle.Empty;
            Assert.True(Retry.WhileFalse(() =>
            {
                var found = app.Find(id, id);
                var before = box;
                box = found.BoundingRectangle;
                return box == before && !found.IsOffscreen && !box.IsEmpty && box.Top >= inside.Top - 1 && box.Bottom <= inside.Bottom + 1;
            }, Patience).Result, $"{id} {box} does not come into sight in {inside} when {key} reaches it: {WhereTheKeyboardIs(app)}");
            return box;
        }
    }

    /// <summary>For a failure's message: the element with the keyboard, and whether Plantoir's window is the one in front.</summary>
    internal static string WhereTheKeyboardIs(DrivenApp app)
    {
        IntPtr front = GetForegroundWindow();
        string inFront = front == app.Window.Properties.NativeWindowHandle.Value ? "Plantoir's window is in front" : $"window {front} is in front, not Plantoir's";
        return $"the keyboard is on {string.Join(" < ", FocusedAndAbove(app).Where(id => id.Length > 0).Take(4))}, and {inFront}";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>The tabs are there exactly when this computer has an assistant.</summary>
    [UiFact]
    public void WithNoAssistantThePageIsItsSettingsAlone()
    {
        bool hasOne = ClaudeCodeLauncher.FindClaude() is not null || CodexLauncher.FindCodex() is not null
                      || CopilotLauncher.FindCopilot() is not null;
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
