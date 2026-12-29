using System.Xml.Linq;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The course page's Settings | Planning tabs (#801), read from the source: no
/// unit test can mount the page. What the window does is
/// <c>PlanningTabUiTests</c>; which plans are listed is <see cref="PlanningTabTests"/>.
/// </summary>
public class CoursePageTabsTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    private static string Tabs => Source("CourseSettingsView.Planning.cs");

    private static string Page => Source("CourseSettingsView.xaml.cs");

    private static string Planning => Source("PlanningTabView.cs");

    private static string ShareBar => Source("PlanShareBarView.cs");

    private static XElement Named(string name) =>
        XDocument.Parse(Source("CourseSettingsView.xaml")).Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

    /// <summary>Everything a teacher used to see under the header is inside the settings' own area, in the order it was, and nothing else is.</summary>
    [Fact]
    public void SettingsHoldsEverythingThePageShowed()
    {
        Assert.Equal(new[] { "FolderNotice", "FormScroll", "Strip", "NotWritten" },
                     Named("SettingsArea").Elements().Select(e => (string?)e.Attribute(X + "Name")).OfType<string>());
        Assert.Equal(new[] { "0", "1", "2", "3" },
                     Named("SettingsArea").Elements().Where(e => e.Attribute(X + "Name") is not null).Select(e => (string?)e.Attribute("Grid.Row")));
        Assert.Equal("SettingsArea", (string?)Assert.Single(Named("TabArea").Elements()).Attribute(X + "Name"));
        // The header is the page's, on both tabs.
        Assert.DoesNotContain(Named("TabArea").Descendants(), e => (string?)e.Attribute(X + "Name") is "HeaderCode" or "HeaderName" or "ObsidianButton");
    }

    /// <summary>
    /// #1070, ruling 240.1: a change of the course left part way has its line
    /// under the header and above the tabs, outside what a tab shows, with
    /// Finish first; it is drawn again when the changes that wait, or what
    /// greys its buttons, may have changed, and let go of with the page.
    /// </summary>
    [Fact]
    public void TheLineOfAChangeLeftPartWayIsAboveTheTabs()
    {
        XElement line = Named("ChangeLeftPartWayNotice");
        Assert.Equal(new[] { "1", "2", "3" }, new[] { line, Named("CourseTabs"), Named("TabArea") }.Select(e => (string?)e.Attribute("Grid.Row")));
        Assert.Equal("Collapsed", (string?)line.Attribute("Visibility"));
        // Beside the tabs, in the same grid. Named reads the file anew each time, so two elements it gives never share a parent object.
        Assert.Contains(line.ElementsAfterSelf(), e => (string?)e.Attribute(X + "Name") == "CourseTabs");
        Assert.True(int.Parse((string)Named("ChangeLeftPartWayFinish").Attribute("Grid.Column")!) < int.Parse((string)Named("ChangeLeftPartWayPutBack").Attribute("Grid.Column")!));
        string connections = Source("CourseSettingsView.Connections.cs"), shown = Source("CourseSettingsView.LeftPartWay.cs");
        Assert.Contains("ChangesLeftPartWay.Current.Changed += OnWhatTheConnectionsWaitForChanged;", connections);
        Assert.Contains("ChangesLeftPartWay.Current.Changed -= OnWhatTheConnectionsWaitForChanged;", connections);
        Assert.Contains("CanBeSettledNow(now) && !TheFolderIsAway;", shown);
        Assert.Contains("        _planning?.ShowWhetherTheFolderIsThere();\n        ShowTheChangeLeftPartWay();", Page);
        // The keyboard leaves a button before it greys.
        int moved = shown.IndexOf("if (!canBe) TakeTheKeyboardOffTheLine();", StringComparison.Ordinal);
        Assert.True(moved > 0 && moved < shown.IndexOf("ChangeLeftPartWayFinish.IsEnabled = canBe;", StringComparison.Ordinal));
        Assert.Contains("_lineKeyboard.MoveOff(button, nearest, comesBack: true);", shown);
    }

    /// <summary>The section page's bar, not there until an assistant is, opening on Settings; its words are the contract's.</summary>
    [Fact]
    public void TheBarIsASelectorBarThatOpensOnSettings()
    {
        var bar = Named("CourseTabs");
        Assert.Equal("SelectorBar", bar.Name.LocalName);
        Assert.Equal("Collapsed", (string?)bar.Attribute("Visibility"));
        Assert.Equal(new[] { "SettingsTabItem", "PlanningTabItem" }, bar.Elements().Select(e => (string?)e.Attribute(X + "Name")));
        Assert.Equal("True", (string?)Named("SettingsTabItem").Attribute("IsSelected"));
        Assert.Null(Named("PlanningTabItem").Attribute("IsSelected"));
        Assert.All(bar.Elements(), item => Assert.Null(item.Attribute("Text")));
        Assert.Contains("SettingsTabItem.Text = PlanningTabWording.TabSettings;", Tabs);
        Assert.Contains("PlanningTabItem.Text = PlanningTabWording.TabPlanning;", Tabs);
    }

    /// <summary><c>tabCases</c> through the one rule; absent, never disabled; asked again when what is installed changes.</summary>
    [Fact]
    public void TheBarFollowsTheContractsRule()
    {
        Assert.Contains("PlanningTab.IsShown(OutsideAssistantPresence.ClaudeIsInstalled, OutsideAssistantPresence.CodexIsInstalled,", Tabs);
        Assert.Contains("ReferenceCourse.IsKeptForReference(_course));", Tabs);
        Assert.Contains("OutsideAssistantPresence.Changed += AssistantsChanged;", Tabs);
        Assert.Contains("OutsideAssistantPresence.Changed -= AssistantsChanged;", Tabs);
        Assert.Contains("_window.Activated -= LookAgainAsTheWindowComesBack;", Tabs);
        Assert.Contains("FollowWhatThePlanningTabNeeds(true);", Page);
        int letGo = Page.IndexOf("internal void LetGo()", StringComparison.Ordinal);
        Assert.True(letGo > 0 && Page.IndexOf("FollowWhatThePlanningTabNeeds(false);", letGo, StringComparison.Ordinal) > letGo);
        Assert.DoesNotContain("PlanningTabItem.IsEnabled", Tabs);
    }

    /// <summary>The keyboard is on the tab before the settings are collapsed, so a box being typed in is left and written.</summary>
    [Fact]
    public void TheKeyboardLeavesSettingsBeforeTheyGo()
    {
        int focus = Tabs.IndexOf("PlanningTabItem.Focus(FocusState.Programmatic);", StringComparison.Ordinal);
        int gone = Tabs.IndexOf("SettingsArea.Visibility = Visibility.Collapsed;", StringComparison.Ordinal);
        Assert.True(focus > 0 && gone > focus);
    }

    /// <summary>What an Undo shows: a page made anew keeps the tab and the unit, and either way the plans are looked at again.</summary>
    [Fact]
    public void AnUndoKeepsTheTabAndLooksAgain()
    {
        Assert.Contains("        _autosave.SettingsWereReadAgain();\n        LookAtThePlansAgain();\n", Page);
        Assert.Contains("        TakeOverThePlanningTab(earlier);\n", Page);
        Assert.Contains("tab.TakeOverFrom(before, goesOn);", Tabs);
        Assert.Contains("        _chosen = earlier._chosen;\n        _goOnWith = earlier._pageOnScreen ?? earlier._goOnWith;\n        _goesOn = goesOn;\n", Planning);
    }

    /// <summary>The list is Core's, off the window's thread; its words and the empty tab's are the contract's.</summary>
    [Fact]
    public void ThePlanningTabShowsWhatCoreReads()
    {
        Assert.Contains("await Task.Run(() => (PlanningAssets.Refresh(planning, template), PlanningTab.LookIn(planning, course)));", Planning);
        Assert.Contains("if (thisLook != _looks) return;", Planning);
        Assert.Contains("PlanningTab.AfterALook(_chosen, _justChosen, _pageOnScreen, _goOnWith, look, planning,", Planning);
        Assert.Contains("foreach (PlanningTab.Choice choice in _look.Choices)", Planning);
        Assert.Contains("PlanningTab.TitleFor(choice, _look.Plans)", Planning);
        Assert.Contains("_empty = Words(PlanningTabWording.EmptyTitle, PlanningTabWording.EmptyDescription, \"planningEmpty\")", Planning);
        Assert.Contains("_cannotShow = CannotBeShown(PlanningTabWording.CannotShowTitle, PlanningTabWording.CannotShowDescription, \"planningCannotShow\")", Planning);
        // Two windows' lists never share a group, so neither takes the other's tick.
        Assert.Contains("\"planningUnits-\" + Guid.NewGuid()", Planning);
        Assert.DoesNotContain("DispatcherTimer", Planning);
        Assert.DoesNotContain("FileSystemWatcher", Planning);
    }

    /// <summary>#824's bar is in its row: the last, half the tab at most, and gone with the plan when none is shown.</summary>
    [Fact]
    public void TheShareBarHasItsPlace()
    {
        Assert.Contains("internal Border ShareBarSlot { get; }", Planning);
        Assert.Contains("public PlanningTabView(Course course, string workingFolder)", Planning);
        Assert.Contains("Grid.SetRow(ShareBarSlot, 2);", Planning);
        Assert.Contains("        _shareBar = new PlanShareBarView(course, workingFolder);\n        ShareBarSlot.Child = _shareBar;\n", Planning);
        Assert.Contains("SizeChanged += (_, args) => ShareBarSlot.MaxHeight = PlanningTab.ShareBarAtMost(args.NewSize.Height);", Planning);
        Assert.Contains("_bar.Visibility = PlanArea.Visibility = ShareBarSlot.Visibility =\n            hasPlans && !_couldNotShow ?", Planning);
    }

    /// <summary>
    /// The bar reads the markers again at every look of the tab, goes on over a
    /// page an Undo made anew with its ticks and its run, and lets go with the
    /// tab, since WinUI need not raise Unloaded as a window closes.
    /// </summary>
    [Fact]
    public void TheShareBarLivesAsTheTabDoes()
    {
        Assert.Contains("        ShowTheRightPart();\n        _shareBar.LookAgain();\n", Planning);
        Assert.Contains("        _shareBar.TakeOverFrom(earlier._shareBar);\n", Planning);
        int letGo = Planning.IndexOf("internal void LetGo()", StringComparison.Ordinal);
        Assert.True(letGo > 0 && Planning.IndexOf("        _shareBar.LetGo();\n", letGo, StringComparison.Ordinal) is var there && there > letGo && there - letGo < 400);
        Assert.Contains("        _share = earlier._share;\n        _protects = earlier._protects;\n        _includesAnswerKeys = earlier._includesAnswerKeys;\n", ShareBar);
        Assert.Contains("Unloaded += (_, _) => { if (!IsLoaded) Follow(false); };", ShareBar);
        // One place follows and one lets go, so neither is ever done twice.
        Assert.Equal(1, ShareBar.Split("PlanShareWatcher.Shared.Changed += FilesChanged;").Length - 1);
        Assert.Contains("        if (follows == _follows) return;\n", ShareBar);
        // Drawn again only when it says something else: a redraw takes the keyboard from its buttons.
        Assert.Contains("        if (says == _drawn) return;\n", ShareBar);
        // A drawing that throws is not taken for one that was made: the next look draws again.
        Assert.Contains("        _drawn = null;\n        Draw();\n        _drawn = says;\n", ShareBar);
        Assert.Contains("_course.Configuration.DeployTarget", ShareBar);
        Assert.Contains("            _drawn = null;   // its colours were taken from the other theme\n", ShareBar);
    }

    /// <summary>
    /// Nothing in the bar or the empty tab is laid out by a panel that lets
    /// what does not fit run out of it (#838): what a teacher sees is
    /// <c>PlanningTabUiTests</c>', the arithmetic <see cref="WrappedRowTests"/>'.
    /// </summary>
    [Fact]
    public void NoRowOfTheTabRunsOutOfTheWindow()
    {
        Assert.DoesNotContain("Orientation.Horizontal", ShareBar + Planning);
        Assert.DoesNotContain("new Button { Content", ShareBar + Planning);
        Assert.DoesNotContain("Content = PlanSharingWording", ShareBar);
        Assert.Contains("private static WrapRow Row(", ShareBar);
        Assert.DoesNotContain("HorizontalScrollBarVisibility = ScrollBarVisibility.Auto", ShareBar + Planning);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", Source("WrapRow.cs"));
        // The empty tab's words and buttons scroll when a small window cannot hold them.
        Assert.Contains("        instead.Children.Add(_empty);\n        instead.Children.Add(_cannotShow);\n        _instead.Content = instead;\n", Planning);
        // The four icons stay as they are when the text grows; a trimmed name is whole in the tooltip.
        Assert.Contains("FontSize = 14, IsTextScaleFactorEnabled = false }", Planning);
        Assert.Contains("ToolTipService.SetToolTip(_unitButton, _unitTitle.IsTextTrimmed ? _unitTitle.Text : null);", Planning);
    }

    /// <summary>
    /// The plan's web view is made on the local pages' own environment, and is
    /// asked for nothing until every guard is in place; when one cannot be, the
    /// tab says so and no page is ever loaded.
    /// </summary>
    [Fact]
    public void NoPageIsAskedForWithoutTheGuards()
    {
        Assert.Contains("CoreWebView2Environment environment = await LocalPagesEnvironment.GetAsync();", Planning);
        Assert.Contains("PlanNavigation.Decide(address, newWindow, clicked, _guard)", Planning);
        Assert.Contains("?? throw new InvalidOperationException(\"the guards could not be put in place\");", Planning);
        Assert.Contains("            _couldNotShow = true;\n            CloseTheView();\n", Planning);
        Assert.Contains("        if (_site is not { } site) return;\n", Planning);
        // The view's own doors to an address: none is used beside the guarded one.
        Assert.DoesNotContain(".Navigate(", Planning);
        Assert.DoesNotContain("NavigateToString", Planning);
        Assert.DoesNotContain(".Source =", Planning);
        Assert.DoesNotContain("SetVirtualHostNameToFolderMapping", Planning + Source("GuardedSite.cs"));
    }

    /// <summary>Back, Forward and Reload are buttons that are drawn, named by the contract, and greyed until they can act.</summary>
    [Fact]
    public void BackForwardAndReloadAreGreyedUntilTheyCanAct()
    {
        Assert.Contains("IconButton(\"\\uE72B\", PlanningTabWording.Back, \"planningBack\")", Planning);
        Assert.Contains("IconButton(\"\\uE72A\", PlanningTabWording.Forward, \"planningForward\")", Planning);
        Assert.Contains("IconButton(\"\\uE72C\", PlanningTabWording.Reload, \"planningReload\")", Planning);
        Assert.Contains("MinWidth = 34, MinHeight = 30, IsEnabled = false,", Planning);
        Assert.Contains("_back.IsEnabled = core?.CanGoBack == true && isThere;", Planning);
        Assert.Contains("_forward.IsEnabled = core?.CanGoForward == true && isThere;", Planning);
        Assert.Contains("_reload.Click += (_, _) => LookAgain(pressed: true);", Planning);
        Assert.Contains("ToolTipService.SetToolTip(button, name);", Planning);
    }

    /// <summary>One trail line for each time the tab is chosen: the looks that follow write none, nor does a page put in its place by an Undo.</summary>
    [Fact]
    public void EachAppearanceIsToldOnce()
    {
        Assert.Contains("        tab.Appear();\n", Tabs);
        Assert.Contains("        if (!_appearanceToTell) return;\n        _appearanceToTell = false;\n", Planning);
        Assert.Equal(2, Planning.Split("_appearanceToTell = ").Length - 1);
        Assert.Contains("PlanningTab.AppearanceTrailText(_course.Code, _look.Choices, couldShow: !_couldNotShow)", Planning);
    }

    /// <summary>A page put in its place by an Undo has one tab marked, never two, and a bar with none chosen for a moment shows nothing else.</summary>
    [Fact]
    public void AnUndoLeavesOneTabMarked()
    {
        Assert.Contains("        SettingsTabItem.IsSelected = false;\n        PlanningTabItem.IsSelected = true;\n", Tabs);
        Assert.Contains("if (sender.SelectedItem is { } chosen) ShowTheTab(planning: ReferenceEquals(chosen, PlanningTabItem));", Tabs);
    }

    /// <summary>A look that ends while a page is on its way leaves it alone; a press of Reload does not. The open list is redrawn only when it says something else.</summary>
    [Fact]
    public void ALookLeavesAPageOnItsWayAlone()
    {
        Assert.Contains("        if (showing.Page is null && isOnItsWay && !_reloadPressed) return;\n", Planning);
        Assert.Contains("else if (isOnItsWay && page is not null) AskFor(page, site);", Planning);
        Assert.Contains("        _askedForAPage = true;\n        _pageOnScreen = page;\n", Planning);
        Assert.Contains("core.NavigationStarting += (_, e) => ANavigationBegins(web, e);", Planning);
        Assert.Contains("if (_navigation == e.NavigationId) _navigation = null;", Planning);
        Assert.Contains("        if (says.ToString() == _drawn) return;\n", Planning);
        // The guard decides first: what it refuses is not a page on its way.
        Assert.True(Planning.IndexOf("GuardedSite.Attach(core", StringComparison.Ordinal)
                    < Planning.IndexOf("core.NavigationStarting +=", StringComparison.Ordinal));
    }

    /// <summary>Reload, Back and Forward each bring the page back when its browser has stopped, trying once.</summary>
    [Fact]
    public void AStoppedBrowserIsMadeAgain()
    {
        Assert.Contains("        if (!answered && !cameBack)\n        {\n            _goOnWith = page;\n            LookAgain(cameBack: true);\n", Planning);
        Assert.Contains("        _goOnWith = page;\n        LookAgain(cameBack: true);\n    }\n", Planning);
        Assert.Contains("            LocalPagesEnvironment.ItsBrowserHasStopped();\n            CloseTheView();\n", Planning);
        Assert.Contains("ItsBrowserHasStopped() => _creating = null;", Source("LocalPagesEnvironment.cs"));
    }

    /// <summary>
    /// Open in Browser (#820): greyed with its reason where the pointer finds
    /// it, the rule asked again at the press with the address the view is on
    /// then, and nothing but <c>PlanInTheBrowser.Press</c> hands a page on.
    /// </summary>
    [Fact]
    public void OpenInBrowserFollowsThePageOnScreen()
    {
        Assert.Contains("PlanningTabWording.OpenInBrowser, \"planningOpenInBrowser\")", Planning);
        Assert.Contains("PlanInTheBrowser.PageToOpen(AddressOnScreen(), ChosenAddress, _guard);", Planning);
        Assert.Contains("_browser.IsEnabled = answer.Refusal is null && isThere;", Planning);
        Assert.Contains("ToolTipService.SetToolTip(_browserFrame, help);", Planning);
        Assert.Contains("AutomationProperties.SetHelpText(_browser, help);", Planning);
        Assert.Contains("string? onScreen = AddressOnScreen(), chosen = ChosenAddress;", Planning);   // at the press, before the disk is asked (#770)
        Assert.Contains("PlanInTheBrowser.Press(onScreen, chosen, _guard, WindowsDefaultBrowser.Instance, _course.Code);", Planning);
        Assert.Contains("if (pressed.Alert is { } sentence) await Say(PlanningTabWording.OpenInBrowserCouldNotOpenTitle, sentence);", Planning);
        Assert.DoesNotContain("Process.Start", Planning);
    }

    /// <summary>
    /// The empty tab's doors (<c>planAUnit.shownWhen</c>, <c>atTheClick</c>):
    /// Claude's first, each hidden without its assistant and asked again when
    /// that changes; the refusal first; the line only once the door has opened.
    /// </summary>
    [Fact]
    public void TheEmptyTabOffersADoorForEachAssistantInstalled()
    {
        Assert.Contains("_empty.Children.Add(new WrapRow(new UIElement[] { _planWithClaude, _planWithCodex, _planWithCopilot }, Array.Empty<UIElement>(), spacing: 8, isCentred: true)", Planning);
        Assert.Contains("_planWithClaude.Visibility = OutsideAssistantPresence.ClaudeIsInstalled ?", Planning);
        Assert.Contains("_planWithCodex.Visibility = OutsideAssistantPresence.CodexIsInstalled ?", Planning);
        Assert.Contains("_planWithCopilot.Visibility = OutsideAssistantPresence.CopilotIsInstalled ?", Planning);
        Assert.Contains("await CopilotLauncher.OpenAsync(_workingFolder, _course.Code, name, message)", Planning);
        Assert.Contains("        _planning?.ShowTheDoors();\n", Tabs);
        int refusal = Planning.IndexOf("OutsideDoorWording.RefusedWhileRevised(_workingFolder, _course.Code)", StringComparison.Ordinal);
        int door = Planning.IndexOf("ClaudeCodeLauncher.Open(_workingFolder, _course.Code, name, message)", StringComparison.Ordinal);
        Assert.True(refusal > 0 && door > refusal);
        Assert.Contains("CodexLauncher.Open(_workingFolder, _course.Code, name, message)", Planning);
        Assert.Contains("string message = PlanAUnit.OpeningMessage(_course.Code, name);", Planning);
        Assert.Contains("if (opening.Opened) PlanAUnit.NoteOnTheTrail(_course.Code, assistant);", Planning);
    }

    /// <summary>Every Revise door is told of the course's unit plans (#790, <c>greetingUnitPlans.where</c>); what they then say is <c>UnitPlansGreetingTests</c>'.</summary>
    [Fact]
    public void TheReviseDoorsAreToldOfTheUnitPlans()
    {
        string sidebar = Source("SidebarPane.xaml.cs");
        Assert.Contains("ClaudeCodeLauncher.Open(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course))", sidebar);
        Assert.Contains("CodexLauncher.Open(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course))", sidebar);
        Assert.Contains("await CopilotLauncher.OpenAsync(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course))", Source("SidebarPane.Copilot.cs"));
        Assert.Contains("UnitPlans.ToMention(course.DirectoryPath, ReferenceCourse.IsKeptForReference(course),", sidebar);
    }

    /// <summary>The web view is closed as the course's page leaves the window, and a look still under way makes no other.</summary>
    [Fact]
    public void TheWebViewGoesWithThePage()
    {
        Assert.Contains("_planning?.LetGo();", Tabs);
        Assert.Contains("        try { web.Close(); }\n", Planning);
        Assert.Contains("if (_chosen is null || _hasLetGo)", Planning);
        Assert.Contains("if (_hasLetGo || thisLook < _looks) return;", Planning);
    }
}
