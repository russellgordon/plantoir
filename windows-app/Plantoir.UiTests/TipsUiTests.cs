using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #851: tips through the real window. The rules are <c>TipsContractTests</c>'
/// and the wiring <c>TipsViewsWiringTests</c>'; here, that a TeachingTip comes,
/// that its close button takes it away for good, that the second an
/// earlier teacher sees opens where the first was, that using a feature takes
/// its tip away, and that the keyboard stays where it was.
/// </summary>
[Collection("drives the real app")]
public class TipsUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private static readonly string[] AskingForTips = [TipRules.ShowTipsArgument];

    private static Tip TipOf(string id) => TipRules.All.Single(tip => tip.Id == id);

    /// <summary>A teacher whose last launch was an earlier version, and who has seen these tips.</summary>
    private static void UsedAnEarlierVersion(string workspace, params string[] seen) =>
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(workspace)!, "state", "settings.json"), new JsonObject
        {
            ["LastLaunchedVersion"] = "1.9.3",
            [nameof(AppSettings.TipsKept)] = new JsonObject
            {
                [nameof(TipsKept.FirstRelease)] = "1.9.3",
                [nameof(TipsKept.Seen)] = new JsonArray(seen.Select(id => (JsonNode)id).ToArray()),
            },
        }.ToJsonString(), new UTF8Encoding(false));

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

    /// <summary>Not on the screen, watched for three seconds.</summary>
    private static void NeverShows(DrivenApp app, Tip tip) =>
        DrivenApp.AssertAbsentWith(() => app.Window.FindAllDescendants(cf => cf.ByName(tip.Title)).FirstOrDefault(found => !found.IsOffscreen),
                                   tip.Title, $"the tip “{tip.Title}”", within: TimeSpan.FromSeconds(2), settle: TimeSpan.FromSeconds(3));

    /// <summary>How far down the screen the tip's title is, once its opening animation has ended.</summary>
    private static int TopOf(DrivenApp app, Tip tip)
    {
        int? last = null;
        Assert.True(Retry.WhileFalse(() =>
        {
            int? now = TitleOf(app, tip)?.BoundingRectangle.Top;
            bool still = now is not null && now == last;
            last = now;
            return still;
        }, Patience, TimeSpan.FromMilliseconds(250)).Result, $"the tip “{tip.Title}” never stood still");
        return last!.Value;
    }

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
        WaitForTheLine(app, TipTrail.Shown(tip));
        var walker = app.Window.Automation.TreeWalkerFactory.GetControlViewWalker();
        for (var at = app.Window.Automation.FocusedElement(); at is not null; at = walker.GetParent(at))
            Assert.NotEqual("tip-" + tip.Id, at.Properties.AutomationId.ValueOrDefault);

        TopOf(app, tip);   // WinUI undoes a close made during its opening animation
        Assert.Single(CloseButtons(app)).AsButton().Invoke();
        WaitUntilGone(app, tip);
        WaitForTheLine(app, TipTrail.Closed(tip, withItsButton: false));

        // Away and back: the window asks again, and there is none today.
        EndToEnd.PressMenuBarItem(app, "File", "fileSettings");
        app.FindTopLevel("settingsWindow", "the Settings window").AsWindow().Close();
        CopyAPageEscapeUiTests.Front(app);
        NeverShows(app, tip);
    }

    /// <summary>With the keyboard in it, Escape closes a tip as its close button does; and its name, which Narrator says, holds its text.</summary>
    [UiFact]
    public void EscapeClosesATipTheKeyboardIsIn()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, extraArguments: AskingForTips);
        Tip tip = TipOf("newToPlantoir");
        WaitForTip(app, tip);
        Assert.NotEmpty(app.Window.FindAllDescendants(cf => cf.ByName(tip.Spoken)));

        TopOf(app, tip);   // as for the close button
        CopyAPageEscapeUiTests.Front(app);
        CloseButtons(app)[0].Focus();
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);

        WaitUntilGone(app, tip);
        WaitForTheLine(app, TipTrail.Closed(tip, withItsButton: false));
    }

    /// <summary>
    /// An earlier teacher's first two, at the Help menu (237.1): the first by
    /// itself; closed, the second opens where it was, and its own button opens
    /// Settings at General.
    /// </summary>
    [UiFact]
    public void TheSecondOpensWhereTheFirstWas()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, beforeLaunch: workspace => UsedAnEarlierVersion(workspace), extraArguments: AskingForTips);
        Tip off = TipOf("tipsCanBeTurnedOff");
        TheFirstGoesAndTheSecondComes(app, () => Assert.Single(CloseButtons(app)).AsButton().Invoke());
        AClickElsewhereLeavesIt(app, off, CourseFixtures.NeverAsked);

        app.Window.FindAllDescendants(cf => cf.ByName(off.Button!)).First(found => !found.IsOffscreen).AsButton().Invoke();
        WaitUntilGone(app, off);
        WaitForTheLine(app, TipTrail.Closed(off, withItsButton: true));
        var settings = app.FindTopLevel("settingsWindow", "the Settings window");
        Assert.NotNull(settings.FindFirstDescendant(cf => cf.ByAutomationId("showTipsSwitch")));
    }

    /// <summary>Escape is the teacher closing the tip too, so the second follows it.</summary>
    [UiFact]
    public void TheSecondFollowsAFirstClosedWithEscape()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth, beforeLaunch: workspace => UsedAnEarlierVersion(workspace), extraArguments: AskingForTips);
        TheFirstGoesAndTheSecondComes(app, () =>
        {
            CopyAPageEscapeUiTests.Front(app);
            Assert.Single(CloseButtons(app)).Focus();
            FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
        });
    }

    private static void TheFirstGoesAndTheSecondComes(DrivenApp app, Action close)
    {
        Tip first = TipOf("findAnswersInHelp"), second = TipOf("tipsCanBeTurnedOff");
        int top = TopOf(app, first);
        Assert.DoesNotContain(second.Title, MenuBar.Trail(app));
        AClickElsewhereLeavesIt(app, first, CourseFixtures.Renamed);

        close();

        WaitForTip(app, second);
        Assert.Null(TitleOf(app, first));
        Assert.InRange(TopOf(app, second), top - 4, top + 4);   // where the first was
        WaitForTheLine(app, TipTrail.Closed(first, withItsButton: false));
        WaitForTheLine(app, TipTrail.Shown(second));
    }

    /// <summary>A real click outside the tip, one that does something a teacher sees, and the tip stands where it was (237.2). MUST FAIL with a TeachingTip that a click elsewhere closes.</summary>
    private static void AClickElsewhereLeavesIt(DrivenApp app, Tip tip, string courseToChoose)
    {
        int top = TopOf(app, tip);
        app.SelectCourse(courseToChoose);
        Assert.InRange(TopOf(app, tip), top - 4, top + 4);
        Assert.DoesNotContain(TipTrail.Closed(tip, withItsButton: false), MenuBar.Trail(app));
    }

    /// <summary>Choosing Coverage, by a click that lands outside the tip, takes away the tip about it (237.3), and the second follows in its place.</summary>
    [UiFact]
    public void ChoosingCoverageTakesItsTipAway()
    {
        using DrivenApp app = WithACoverageTab();
        Tip covers = TipOf("seeWhatYourCourseCovers");
        app.SelectSection(CoverageTabUiTests.Code, 1);
        WaitForTip(app, covers);

        app.ClickMiddleOf(app.Find("sectionTabCoverage", "the Coverage tab"));

        WaitUntilGone(app, covers);
        WaitForTip(app, TipOf("tipsCanBeTurnedOff"));
        Assert.Null(TitleOf(app, covers));
        WaitForTheLine(app, TipTrail.Closed(covers, withItsButton: false));
    }

    /// <summary>
    /// A teacher who came for Coverage chooses it as its tip opens (237.3):
    /// WinUI undoes a close made during the opening animation, and says nothing
    /// of a tip taken away before its first frame. So once as soon as the model
    /// has shown it, which is before anything is drawn, and once as soon as its
    /// title is there, again and again: a tip lost in one round is missed in the
    /// next. MUST FAIL with a tip taken away by closing it and nothing more.
    /// </summary>
    [UiFact]
    public void ChoosingCoverageAsItsTipOpensTakesTheTipAway()
    {
        using DrivenApp app = WithACoverageTab();
        Tip covers = TipOf("seeWhatYourCourseCovers"), off = TipOf("tipsCanBeTurnedOff");
        app.SelectSection(CoverageTabUiTests.Code, 1);
        WaitForTip(app, covers);
        var website = app.Find("sectionTabWebsite", "the Website tab").Patterns.SelectionItem.Pattern;
        var coverage = app.Find("sectionTabCoverage", "the Coverage tab").Patterns.SelectionItem.Pattern;
        int TimesShown() => MenuBar.Trail(app).Split(TipTrail.Shown(covers)).Length - 1;

        for (int round = 1; round <= 6; round++)
        {
            website.Select();
            int before = TimesShown();
            bool atItsTitle = round % 2 == 0;
            // Watched from another thread: the menu's own press returns only after a while.
            Task<bool> chosen = Task.Run(() =>
            {
                bool opens = Retry.WhileFalse(() => TimesShown() > before && (!atItsTitle || TitleOf(app, covers) is not null),
                                              Patience, TimeSpan.FromMilliseconds(5)).Result;
                if (opens) coverage.Select();
                return opens;
            });
            EndToEnd.PressMenuBarItem(app, "Help", "helpShowTipsAgain");
            Assert.True(chosen.GetAwaiter().GetResult(), $"round {round}: the tip never came");

            WaitForTip(app, off);
            Assert.Null(TitleOf(app, covers));
        }
    }

    /// <summary>
    /// An Undo that reads the course again makes its page anew, and the tip at
    /// the Planning tab stays, at the new page's tab, as on the mac; using the
    /// tab then takes it away. MUST FAIL with the new page's tab not given to the tip.
    /// </summary>
    [UiFact]
    public void AnUndoLeavesThePlanningTip() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        const string code = "SNC2D";
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, code, "Grade 10 Science", new[] { "Concepts" }),
                                      beforeLaunch: workspace => UsedAnEarlierVersion(workspace, "findAnswersInHelp"), extraArguments: AskingForTips);
        Tip units = TipOf("planYourUnits");
        app.SelectCourse(code);
        int top = TopOf(app, units);
        string Written()
        {
            try { return File.ReadAllText(Path.Combine(app.WorkspacePath, "courses", code, "course_config.json")); }
            catch (IOException) { return ""; }   // being written
        }
        string before = Written();
        app.Find("printBlank_class_number", "the Class # switch").AsToggleButton().Toggle();
        Assert.True(Retry.WhileFalse(() => Written() is var now && now != before && now.Contains("class_number"), Patience).Result,
                    "the switch never reached the file");
        int[] tabBefore = app.Find("courseTabPlanning", "the Planning tab").Properties.RuntimeId.Value;

        EndToEnd.PressEditItemOnceLit(app, "editUndo", "Undo");   // the file is written before the step is finished
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("courseTabPlanning") is { } tab && tab.Properties.RuntimeId.ValueOrDefault is { } id && !id.SequenceEqual(tabBefore), Patience).Result,
                    "the page was never made anew");

        Assert.InRange(TopOf(app, units), top - 4, top + 4);
        Assert.DoesNotContain(TipTrail.Closed(units, withItsButton: false), MenuBar.Trail(app));
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        WaitUntilGone(app, units);
        WaitForTip(app, TipOf("tipsCanBeTurnedOff"));
    });

    private static DrivenApp WithACoverageTab() => new(CoverageTabUiTests.WithACurriculum, beforeLaunch: workspace =>
    {
        CoverageTabUiTests.SeedAMap(workspace);
        // The others a section's page has a place for are seen, so whichever control is drawn first, this one comes.
        UsedAnEarlierVersion(workspace, "planYourUnits", "findAnswersInHelp", "printAPageAsAHandout", "seeTheWebsiteInYourFolder");
    }, extraArguments: AskingForTips);

    /// <summary>
    /// A French course's tip at Language and region in its settings (#1194).
    /// Choosing French there is its use, so it goes, and the one about turning
    /// tips off opens where it was.
    /// </summary>
    [UiFact]
    public void TheFrenchTipIsAtLanguageAndRegionAndGoesWhenFrenchIsChosen()
    {
        const string code = "FSF1D";
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBoth(courses);
            Directory.Move(Path.Combine(courses, CourseFixtures.NeverAsked), Path.Combine(courses, code));
            string config = Path.Combine(courses, code, "course_config.json");
            JsonNode settings = JsonNode.Parse(File.ReadAllText(config))!;
            settings["course_code"] = code;
            File.WriteAllText(config, settings.ToJsonString(), new UTF8Encoding(false));
        }, beforeLaunch: workspace => UsedAnEarlierVersion(workspace, "planYourUnits", "findAnswersInHelp"), extraArguments: AskingForTips);
        Tip french = SubjectTips.All.Single(tip => tip.Id == "showDatesInFrench");
        app.SelectCourse(code);
        WaitForTip(app, french);
        TopOf(app, french);
        app.Find("localePicker", "Language and region").AsComboBox().Select(Plantoir.Core.Catalogs.LocaleCatalog.DisplayName("fr-FR"));
        WaitUntilGone(app, french);
        WaitForTip(app, TipOf("tipsCanBeTurnedOff"));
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
        NeverShows(app, TipOf("newToPlantoir"));
        Assert.DoesNotContain("showed the tip", MenuBar.Trail(app));
    }
}
