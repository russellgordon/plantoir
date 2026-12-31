using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #851: what the window does for tips, read from its source, since no unit
/// test opens a window. The rules are <see cref="TipsContractTests"/>'; the
/// real window is <c>TipsUiTests</c>.
/// </summary>
public sealed class TipsViewsWiringTests
{
    private static readonly string AppFolder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");

    private static JsonNode Contract => ContractLoader.LoadJson("shared-rules.json")["tips"]!;

    private static string Source(params string[] path) => File.ReadAllText(Path.Combine([AppFolder, .. path])).Replace("\r\n", "\n");

    /// <summary>Every source file of the app, comments left out.</summary>
    private static string EverySource()
    {
        var files = Directory.EnumerateFiles(AppFolder, "*.cs", SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(AppFolder, path).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));
        return string.Join("\n", files.SelectMany(File.ReadLines).Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }

    /// <summary>Every tip has its one place, but the one that comes where the first was. MUST FAIL with a place taken away.</summary>
    [Fact]
    public void EveryTipHasOnePlaceInTheWindow()
    {
        var placed = Regex.Matches(EverySource(), @"TipPlace\.At\(""(\w+)""").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal);
        Assert.Equal(TipRules.All.Where(tip => tip.Audience != TipAudience.AfterTheFirst).Select(tip => tip.Id).Order(StringComparer.Ordinal), placed);
    }

    /// <summary>
    /// Every tip with a <c>usedWhen</c> has the one line that notices it, but
    /// the one whose use is read from the pages (<c>subjectTips.usedInPages</c>,
    /// #1194's to build): no control says a page was marked printable. MUST
    /// FAIL with a use not noticed.
    /// </summary>
    [Fact]
    public void EveryUseAControlTellsIsNoticedInOnePlace()
    {
        var noticed = Regex.Matches(EverySource(), @"App\.Tips\.Used\(""(\w+)""\)").Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal);
        const string readFromThePages = "printAPageAsAHandout";
        Assert.Contains(readFromThePages, (string)Contract["subjectTips"]!["usedInPages"]!["rule"]!);
        var told = Contract["tips"]!.AsArray()
            .Where(tip => tip!["usedWhen"] is not null && (string?)tip["id"] != readFromThePages)
            .Select(tip => (string)tip!["id"]!).Order(StringComparer.Ordinal);
        Assert.Equal(told, noticed.Where(id => id != French));
    }

    /// <summary>The one subject tip whose use a control tells (<c>frenchIsNotReadFromPages</c>).</summary>
    private const string French = "showDatesInFrench";

    /// <summary>
    /// French chosen in the course's settings and French chosen for a new
    /// course are each noticed (#1194), the first only as the teacher's own
    /// choice: the box is listened to after its first choice is set. MUST FAIL
    /// with either gone.
    /// </summary>
    [Fact]
    public void ChoosingFrenchIsNoticedInSettingsAndForANewCourse()
    {
        Assert.Equal(2, Regex.Matches(EverySource(), $@"App\.Tips\.Used\(""{French}""\)").Count);
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("if (SubjectTips.IsFrench(Config.Locale)) App.Tips.Used(\"showDatesInFrench\");", settings);
        int set = settings.IndexOf("localeBox.SelectedIndex = ", StringComparison.Ordinal);
        int listened = settings.IndexOf("localeBox.SelectionChanged += ", StringComparison.Ordinal);
        Assert.True(set > 0 && set < listened, "the box is listened to before its choice is set");
        Assert.Equal(3, Regex.Matches(Source("Views", "NewCourseDialog.cs"), @"\bNoteFrenchWasChosen\(\)").Count);
    }

    /// <summary>
    /// The subject tips' two places (#1194): Open in Obsidian while a section is
    /// selected, and Language and region in a course's settings, whose box the
    /// tip follows when the form is drawn again. MUST FAIL with either gone.
    /// </summary>
    [Fact]
    public void TheSubjectTipsHaveTheirTwoPlaces()
    {
        string section = Source("Views", "SectionDetailView.Coverage.cs");
        Assert.Contains("PlaceOf(_course, SubjectTipSelection.Section, FolderActions.ObsidianIsInstalled)", section);
        Assert.Contains("TipPlace.OfTheSubject(course, ObsidianButton)", section);
        string planning = Source("Views", "CourseSettingsView.Planning.cs");
        Assert.Contains("PlanningIsShowing ? SubjectTipSelection.CoursePlanning : SubjectTipSelection.CourseSettings", planning);
        Assert.Contains("TipPlace.OfTheSubject(course, localeBox)", planning);
        Assert.Equal(2, Regex.Matches(EverySource(), @"TipPlace\.OfTheSubject\(").Count);
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("if (_localeBox is { } before) _window.TheTipsPlaceIsNow(before, localeBox);", settings);
        Assert.Contains("earlier._localeBox is { } before && _localeBox is { } now) _window.TheTipsPlaceIsNow(before, now);", settings);
    }

    /// <summary>The switch is alone in General, and General is first. MUST FAIL with Assistant first again.</summary>
    [Fact]
    public void GeneralIsFirstInSettingsAndHoldsTheSwitchAlone()
    {
        Assert.Equal((string?)Contract["settingsSwitch"]!["pane"], TipsWording.PaneTitle);
        Assert.Equal((string?)Contract["settingsSwitch"]!["label"], TipsWording.SwitchLabel);

        string window = Source("Views", "SettingsWindow.cs");
        Assert.Equal("_generalItem", Regex.Match(window, @"_navigation\.MenuItems\.Add\((\w+)\)").Groups[1].Value);
        Assert.Contains("_ => SettingsSection.General,", window);

        string pane = Source("Views", "GeneralSettingsPane.cs");
        Assert.Equal(new[] { "label", "_showTips" }, Regex.Matches(pane, @"\.Children\.Add\((\w+)\)").Select(match => match.Groups[1].Value));
        Assert.Contains("_putBack.ChooseAsync(on, _tips.TurnAsync)", pane);
    }

    /// <summary>In the Help menu in the contract's words, and never greyed: no rule stands over it. MUST FAIL with the item gone.</summary>
    [Fact]
    public void ShowTipsAgainIsInHelpAndNeverGreyed()
    {
        string words = (string)Contract["helpMenu"]!["item"]!;
        Assert.Contains($"Add(help, \"{words}\", \"helpShowTipsAgain\", null, null, ShowTipsAgain);", Source("MainWindow.Menus.cs"));
    }

    /// <summary>The Help menu, item by item and line by line (235.6): Show Tips Again in a group of its own, About Plantoir last. MUST FAIL with it moved.</summary>
    [Fact]
    public void TheHelpMenuIsInTheContractsOrder()
    {
        string source = Source("MainWindow.Menus.cs");
        string help = source[source.IndexOf("var help = HelpMenu.Items;", StringComparison.Ordinal)..];
        var items = Regex.Matches(help, @"\bAdd\(help, (?:""([^""]+)""|AssistWording\.(PublishingAndDeployingTitle))|\bhelp\.Add\(new (MenuFlyoutSeparator)\(\)\)")
            .Select(match => match.Groups[3].Success ? "-" : match.Groups[2].Success ? AssistWording.PublishingAndDeployingTitle : match.Groups[1].Value);
        Assert.Equal(Contract["helpMenu"]!["orderOnWindows"]!.AsArray().Select(item => (string)item!), items);
    }

    /// <summary>
    /// The window draws what the model says shows, and asks for a tip in one
    /// line only, in front and with no dialog up, also after the pages were
    /// read (#1194). MUST FAIL with a tip asked for while a dialog is up.
    /// </summary>
    [Fact]
    public void AWindowAsksForATipOnlyInFrontWithNoDialogUp()
    {
        string source = Regex.Replace(Source("Views", "WindowTips.cs"), @"\s+", " ");
        Assert.Contains("else if (_isInFront) { if (DialogGate.IsOpen(_window.Content?.XamlRoot)) _ = LookWhenTheDialogHasGone(); "
                        + "else _ = AskAsync(); }", source);
        Assert.Contains("App.Tips.ShowWhatIsDueAsync(_window, Now)", source);
        Assert.Contains("if (_window.IsClosed || !_isInFront || DialogGate.IsOpen(_window.Content?.XamlRoot)) return null;", source);
        Assert.Single(Regex.Matches(EverySource(), @"\.ShowWhatIsDueAsync\("));
        Assert.Contains("TipPlaces, () => Workspace.WorkspacePath)", Source("MainWindow.Tips.cs"));
    }

    /// <summary>
    /// The pages are read again as the window comes to the front, not at every
    /// activation while it is there, and never on a clock (237.3). MUST FAIL
    /// with that line gone.
    /// </summary>
    [Fact]
    public void ThePagesAreReadAgainWhenTheWindowComesToTheFront()
    {
        string source = Source("Views", "WindowTips.cs");
        Assert.Contains("if (!wasInFront) _ = App.Tips.ReadThePagesAgainAsync(window, _workingFolder());", source);
        Assert.Single(Regex.Matches(EverySource(), @"\.ReadThePagesAgainAsync\("));
    }

    /// <summary>A tip has the system's close button, which a TeachingTip closed by a click elsewhere has not, and waits on no clock.</summary>
    [Fact]
    public void ATipHasItsCloseButtonAndNoTimer()
    {
        string source = Source("Views", "WindowTips.cs");
        Assert.Contains("IsLightDismissEnabled = false", source);
        Assert.DoesNotContain("Task.Delay", source);
        Assert.DoesNotContain("Timer", source);
    }

    /// <summary>A tip goes with its place: the window closes it when the place no longer stands. MUST FAIL with that line gone.</summary>
    [Fact]
    public void ATipGoesWhenItsPlaceGoes()
    {
        string source = Regex.Replace(Source("Views", "WindowTips.cs"), @"\s+", " ");
        Assert.Contains("if (now is not { Stands: true }) App.Tips.Close(showing, TipWentBy.ItsPlaceWent);", source);
        Assert.Contains("ReferenceEquals(place.Control, _at.Control)", source);
    }

    /// <summary>
    /// The deployed folder's tip goes when a preview starts: Open in Browser
    /// then opens the preview, and the tip's words are untrue. MUST FAIL with
    /// the preview asked about only as the tip comes.
    /// </summary>
    [Fact]
    public void TheDeployedFoldersTipGoesWhenAPreviewStarts() =>
        Assert.Contains("BrowserButton,\n                                 stands: _previewUrl is null, canBeUsed: _offer?.Decision.Kind",
                        Source("Views", "SectionDetailView.Coverage.cs"));

    /// <summary>Narrator is given a tip's text with its title. MUST FAIL with the title alone as the name.</summary>
    [Fact]
    public void NarratorHearsTheTextWithTheTitle()
    {
        Assert.Contains("AutomationProperties.SetName(drawn, tip.Spoken);", Source("Views", "WindowTips.cs"));
        Assert.Equal("Tips can be turned off. Use the switch in Settings.", TipRules.All.Single(tip => tip.ButtonOpensSettings).Spoken);
        Assert.StartsWith("New to Plantoir? Start with", TipRules.All[0].Spoken);
    }

    /// <summary>
    /// The tip about Revise With names an item Windows does not have until
    /// #903, so it waits for that very item. MUST FAIL with the tip ready without it.
    /// </summary>
    [Fact]
    public void TheReviseWithTipWaitsForTheItemItNames()
    {
        string source = Source("MainWindow.Tips.cs");
        string title = Regex.Match(source, "SetUpAnAssistantTitle = \"([^\"]+)\"").Groups[1].Value;
        Assert.Contains(title + " adds one.", TipRules.All.Single(tip => tip.Id == "revisePagesWithAnAssistant").Text);
        Assert.Contains("canBeUsed: TheMenuOffersToSetUpAnAssistant", source);
        Assert.Contains("stands: Workspace.Selection is SidebarSelection.SectionItem", source);
        Assert.Contains("AutomationProperties.SetAutomationId(sub, prefix + \"ReviseWith\")", Source("MainWindow.Menus.cs"));
    }

    /// <summary>The pages the tips' buttons open are Help's.</summary>
    [Fact]
    public void TheButtonsOpenPagesHelpHas()
    {
        string outline = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "help", "outline.json"));
        var pages = TipRules.All.Select(tip => tip.ButtonOpensHelpPage).OfType<string>().ToList();
        Assert.Contains(PlantoirHelp.QuickStartPageId, pages);
        foreach (string page in pages) Assert.Contains($"\"{page}\"", outline);
    }

    /// <summary>One model for the run, held when the run is a test's or for pictures. MUST FAIL with a run never held.</summary>
    [Fact]
    public void TheAppMakesOneModelAndSaysWhichRunsAreHeld()
    {
        string source = EverySource();
        Assert.Single(Regex.Matches(source, @"new Plantoir\.Core\.Models\.TipsModel\(|new TipsModel\("));
        Assert.Contains("TipRules.IsHeld(AppDataRoot.IsRedirected, Environment.GetCommandLineArgs().Contains(\"--stage-scene\"), Environment.GetCommandLineArgs())", source);
    }
}
