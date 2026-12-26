using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The course page's Planning tab (#801, the mac's <c>PlanningTabView</c>): the
/// course's unit plans, read from <c>courses/&lt;CODE&gt;/.internal/planning</c>
/// and shown through <see cref="GuardedSite"/>, with the list of units, Back,
/// Forward, Reload and Open in Browser above the plan; or, while there are
/// none, the empty tab with a Plan a Unit button for each assistant installed;
/// or, when the guarded view cannot be made, a sentence saying so and nothing
/// loaded. What is listed, chosen and shown is Core's
/// (<see cref="PlanningTab"/>), every word the contract's
/// (<see cref="PlanningTabWording"/>).
/// </summary>
/// <remarks>
/// <para><b>When it looks again</b> (<c>whenItLooksAgain</c>): when the tab is
/// chosen, when the window comes to the front, when a unit is chosen, on
/// Reload, and after an Undo. Each look first makes the plan's look the app's
/// own (<see cref="PlanningAssets"/>), then reads the folder, then loads or
/// reads again the page. No watcher and no timer.</para>
///
/// <para><b>The list is a drop-down button with a menu</b>, not a ComboBox: a
/// ComboBox says nothing when the entry it already names is chosen again, and
/// choosing an entry always loads its page (<c>followsThePage</c>).</para>
///
/// <para><b>The web view lasts as long as the page of the course does</b>, so
/// its page and its history are there after a look at Settings. It is closed
/// when the course's page leaves the window (<see cref="LetGo"/>).</para>
/// </remarks>
public sealed class PlanningTabView : UserControl
{
    private readonly Course _course;

    /// <summary>The working folder, for the doors.</summary>
    private readonly string _workingFolder;

    private readonly string _planningFolder;

    /// <summary>Which files the plan's pages may read: the planning folder's, and no other.</summary>
    private readonly LocalSiteGuard _guard;

    /// <summary>This view's own, so that another window's list can never take the tick from this one's.</summary>
    private readonly string _unitGroup = "planningUnits-" + Guid.NewGuid().ToString("N");

    private PlanningTab.Look _look = new(Array.Empty<UnitPlans.Plan>(), Array.Empty<PlanningTab.Choice>());
    private bool _hasLooked;

    /// <summary>The entry the list names.</summary>
    private PlanningTab.Choice? _chosen;

    /// <summary>The teacher chose that entry in the list, and its page has not been asked for yet.</summary>
    private bool _justChosen;

    /// <summary>The page the view is on, or on its way to, as a path; null before one was asked for.</summary>
    private string? _pageOnScreen;

    /// <summary>A page was asked for and its navigation has not begun yet.</summary>
    private bool _askedForAPage;

    /// <summary>Reload was pressed and no look has done it yet: a later look that overtakes the press's own does it.</summary>
    private bool _reloadPressed;

    /// <summary>The navigation under way in the view, until it has ended.</summary>
    private ulong? _navigation;

    /// <summary>The page to go on with: the one an earlier view of the same course was on.</summary>
    private string? _goOnWith;

    /// <summary>How many looks have begun: only the newest is shown.</summary>
    private int _looks;

    /// <summary>This appearance's one trail line is still to be written.</summary>
    private bool _appearanceToTell;

    /// <summary>This appearance has said that the plan's look could not be brought up to date.</summary>
    private bool _lookFailureTold;

    /// <summary>This view goes on for one that was showing, so its first look is not an appearance.</summary>
    private bool _goesOn;

    private WebView2? _web;
    private GuardedSite? _site;
    private Task? _making;
    private bool _couldNotShow;

    /// <summary>A look is done but this view is not in the window yet, where a web view can be made.</summary>
    private bool _waitsForTheWindow;

    /// <summary>The course's page has left the window.</summary>
    private bool _hasLetGo;

    private readonly Grid _bar = new() { Padding = new Thickness(16, 4, 16, 4), ColumnSpacing = 8, Visibility = Visibility.Collapsed };
    private readonly DropDownButton _unitButton = new() { MaxWidth = 460, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _unitTitle = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly MenuFlyout _unitMenu = new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
    private readonly Button _back = IconButton("\uE72B", PlanningTabWording.Back, "planningBack");
    private readonly Button _forward = IconButton("\uE72A", PlanningTabWording.Forward, "planningForward");
    private readonly Button _reload = IconButton("\uE72C", PlanningTabWording.Reload, "planningReload");
    private readonly Button _browser = IconButton("\uE774", PlanningTabWording.OpenInBrowser, "planningOpenInBrowser");
    /// <summary>Round <see cref="_browser"/>: a greyed button opens no tooltip (#1017), and this one has to say why it is grey.</summary>
    private readonly Border _browserFrame = new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly Button _planWithClaude = Door(FixWithAssistant.Assistant.Claude, "planAUnitWithClaude");
    private readonly Button _planWithCodex = Door(FixWithAssistant.Assistant.Codex, "planAUnitWithCodex");
    private readonly Button _planWithCopilot = Door(FixWithAssistant.Assistant.Copilot, "planAUnitWithCopilot");
    private readonly StackPanel _empty = Words(PlanningTabWording.EmptyTitle, PlanningTabWording.EmptyDescription, "planningEmpty");
    private readonly StackPanel _cannotShow = Words(PlanningTabWording.CannotShowTitle, PlanningTabWording.CannotShowDescription, "planningCannotShow");

    /// <summary>Where the chosen plan's page is shown.</summary>
    internal Grid PlanArea { get; } = new() { MinHeight = 0 };

    /// <summary>
    /// Where the bar that shares the plans is (#824): the tab's last row, as
    /// tall as what is in it and never more than
    /// <see cref="PlanningTab.ShareBarAtMost"/>. There only while a plan is
    /// shown, as on the mac.
    /// </summary>
    internal Border ShareBarSlot { get; } = new() { Visibility = Visibility.Collapsed };

    private readonly PlanShareBarView _shareBar;

    /// <summary>
    /// What is shown in place of a plan, the empty tab or the sentence, in one
    /// scroller: at Windows' largest text the words and buttons can be taller
    /// than a small window.
    /// </summary>
    private readonly ScrollViewer _instead = new()
    {
        Padding = new Thickness(16), Visibility = Visibility.Collapsed,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    /// <param name="course">The course whose plans these are.</param>
    /// <param name="workingFolder">The working folder, for the doors and the share bar.</param>
    public PlanningTabView(Course course, string workingFolder)
    {
        _course = course;
        _workingFolder = workingFolder;
        _planningFolder = UnitPlans.PlanningFolder(course.DirectoryPath);
        _guard = new LocalSiteGuard(_planningFolder, LocalSiteGuard.PlansHost, LocalSiteGuard.PlanContentTypes);

        BuildTheBar();
        BuildTheDoors();
        _shareBar = new PlanShareBarView(course, workingFolder);
        ShareBarSlot.Child = _shareBar;
        var instead = new Grid();
        instead.Children.Add(_empty);
        instead.Children.Add(_cannotShow);
        _instead.Content = instead;
        AutomationProperties.SetAutomationId(_instead, "planningInstead");

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 0 });
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(PlanArea, 1);
        Grid.SetRow(_instead, 1);
        Grid.SetRow(ShareBarSlot, 2);
        rows.Children.Add(_bar);
        rows.Children.Add(PlanArea);
        rows.Children.Add(_instead);
        rows.Children.Add(ShareBarSlot);
        rows.GotFocus += (_, focus) => BringIntoSight(focus.OriginalSource as Control);
        Content = rows;

        Loaded += (_, _) => IsInTheWindow();
        SizeChanged += (_, args) => ShareBarSlot.MaxHeight = PlanningTab.ShareBarAtMost(args.NewSize.Height);
        ActualThemeChanged += (_, _) => FollowTheTheme();
    }

    /// <summary>
    /// What takes the keyboard comes into sight (#838, #1203): the share bar and
    /// the empty tab scroll at a large text size, and WinUI was measured not to
    /// scroll to a control that assistive technology had put the keyboard on. Not
    /// for a press, which must not move what is under the pointer.
    /// </summary>
    private static void BringIntoSight(Control? control)
    {
        if (control is null || control.FocusState == FocusState.Pointer) return;
        control.StartBringIntoView();
    }

    // ---- Building -----------------------------------------------------------

    private void BuildTheBar()
    {
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FollowTheThemeInTheBar();
        _bar.BorderThickness = new Thickness(0, 0, 0, 1);

        var label = new TextBlock { Text = PlanningTabWording.UnitPopup, VerticalAlignment = VerticalAlignment.Center };
        _unitButton.Content = _unitTitle;
        _unitButton.Flyout = _unitMenu;
        _unitTitle.IsTextTrimmedChanged += (_, _) => TellATrimmedTitle();
        AutomationProperties.SetAutomationId(_unitButton, "planningUnitPopup");
        AutomationProperties.SetName(_unitButton, PlanningTabWording.UnitPopup);
        Grid.SetColumn(_unitButton, 1);
        _bar.Children.Add(label);
        _bar.Children.Add(_unitButton);

        _back.Click += (_, _) => GoOrComeBack(core => { if (core.CanGoBack) core.GoBack(); });
        _forward.Click += (_, _) => GoOrComeBack(core => { if (core.CanGoForward) core.GoForward(); });
        _reload.Click += (_, _) => LookAgain(pressed: true);
        _browser.Click += async (_, _) =>
        {
            // The page of the press: another unit may be chosen while the disk is asked (#770).
            string? onScreen = AddressOnScreen(), chosen = ChosenAddress;
            if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) await OpenInTheBrowser(onScreen, chosen);
        };
        ToolTipService.SetToolTip(_browser, null);   // the frame's, whether or not the button can be pressed
        _browserFrame.Child = _browser;
        foreach (FrameworkElement button in new FrameworkElement[] { _back, _forward, _reload, _browserFrame })
        {
            _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(button, _bar.ColumnDefinitions.Count - 1);
            _bar.Children.Add(button);
        }
    }

    /// <summary>Drawn as the section page's own Back, Forward and Reload are; greyed until it can act.</summary>
    private static Button IconButton(string glyph, string name, string automationId)
    {
        var button = new Button
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0),
            MinWidth = 34, MinHeight = 30, IsEnabled = false,
            Content = new FontIcon { Glyph = glyph, FontSize = 14, IsTextScaleFactorEnabled = false },
        };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, automationId);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    /// <summary>Under the empty tab's sentence, side by side while there is room and one under the other when there is not, Claude's first (<c>planAUnit.shownWhen</c>).</summary>
    private void BuildTheDoors()
    {
        _planWithClaude.Click += async (_, _) => { if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) await PlanAUnitWith(FixWithAssistant.Assistant.Claude); };
        _planWithCodex.Click += async (_, _) => { if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) await PlanAUnitWith(FixWithAssistant.Assistant.Codex); };
        _planWithCopilot.Click += async (_, _) => { if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) await PlanAUnitWith(FixWithAssistant.Assistant.Copilot); };
        _empty.Children.Add(new WrapRow(new UIElement[] { _planWithClaude, _planWithCodex, _planWithCopilot }, Array.Empty<UIElement>(), spacing: 8, isCentred: true)
        {
            Margin = new Thickness(0, 8, 0, 0),
        });
        ShowTheDoors();
    }

    private static Button Door(FixWithAssistant.Assistant assistant, string automationId)
    {
        Button button = WrapRow.Saying(new Button(), PlanAUnit.ButtonTitle(assistant), TextAlignment.Center);
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    /// <summary>One button for each assistant installed: hidden, never greyed, for one that is not. Asked again when what is installed changes.</summary>
    internal void ShowTheDoors()
    {
        _planWithClaude.Visibility = OutsideAssistantPresence.ClaudeIsInstalled ? Visibility.Visible : Visibility.Collapsed;
        _planWithCodex.Visibility = OutsideAssistantPresence.CodexIsInstalled ? Visibility.Visible : Visibility.Collapsed;
        _planWithCopilot.Visibility = OutsideAssistantPresence.CopilotIsInstalled ? Visibility.Visible : Visibility.Collapsed;
        bool isThere = !WorkingFolderDrive.IsAway(_workingFolder);
        _planWithClaude.IsEnabled = isThere;
        _planWithCodex.IsEnabled = isThere;
        _planWithCopilot.IsEnabled = isThere;
    }

    /// <summary>Plan a Unit with…, the five controls over the plan and what shares a plan need the folder: greyed while its drive is not connected (#1068, rulings 225.5 and 228.1). The course's page says when that changes.</summary>
    internal void ShowWhetherTheFolderIsThere()
    {
        ShowTheDoors();
        ShowWhatTheButtonsCanDo();
        _shareBar.LookAgain();
    }

    /// <summary>A title and a sentence in place of the plan, drawn as the window's other empty panes are (<c>MainWindow.EmptyState</c>).</summary>
    private static StackPanel Words(string title, string description, string automationId)
    {
        var titleBlock = new TextBlock
        {
            Text = title, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
        };
        AutomationProperties.SetAutomationId(titleBlock, automationId + "Title");
        AutomationProperties.SetHeadingLevel(titleBlock, AutomationHeadingLevel.Level1);
        var descriptionBlock = new TextBlock
        {
            Text = description, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7,
        };
        AutomationProperties.SetAutomationId(descriptionBlock, automationId + "Description");
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8, MaxWidth = 460, Visibility = Visibility.Collapsed,
        };
        panel.Children.Add(titleBlock);
        panel.Children.Add(descriptionBlock);
        return panel;
    }

    /// <summary>The plan with its bars, the empty tab, or the sentence saying the plans cannot be shown.</summary>
    private void ShowTheRightPart()
    {
        bool hasPlans = _look.Choices.Count > 0;
        _bar.Visibility = PlanArea.Visibility = ShareBarSlot.Visibility =
            hasPlans && !_couldNotShow ? Visibility.Visible : Visibility.Collapsed;
        _instead.Visibility = hasPlans && !_couldNotShow ? Visibility.Collapsed : Visibility.Visible;
        _cannotShow.Visibility = hasPlans && _couldNotShow ? Visibility.Visible : Visibility.Collapsed;
        _empty.Visibility = hasPlans ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- Looking ------------------------------------------------------------

    /// <summary>The tab was chosen. One trail line for each appearance, whatever looks follow it.</summary>
    internal void Appear()
    {
        if (_goesOn) _goesOn = false;
        else
        {
            _appearanceToTell = true;
            _lookFailureTold = false;
        }
        LookAgain();
    }

    /// <summary>
    /// Brings the plan's look up to date, reads the planning folder again and
    /// shows what <see cref="PlanningTab.AfterALook"/> says. The disk is read
    /// off the window's thread; a look overtaken by a later one is dropped,
    /// and what it was asked for is done by the later one. A folder whose drive
    /// is not connected is not read (#1068): it would say that the course has no
    /// plans. The course's page asks for a look once the drive is back.
    /// </summary>
    /// <param name="pressed">Reload was pressed: the page is read again whatever is under way.</param>
    /// <param name="cameBack">This look follows one whose browser had stopped, so it is not tried a third time.</param>
    internal async void LookAgain(bool pressed = false, bool cameBack = false)
    {
        if (WorkingFolderDrive.IsAway(_workingFolder)) return;
        // Pressed: said when the folder is not there (#1068, ruling 225.5). A look of its own says nothing.
        if (pressed && !await MainWindow.TheFolderIsThereAsync(XamlRoot)) return;
        int thisLook = ++_looks;
        if (pressed) _reloadPressed = true;
        string planning = _planningFolder, course = _course.DirectoryPath;
        string template = PlanningAssets.BundledTemplateAssets(BundledToolchain.Root);
        var (refreshed, look) = await Task.Run(() => (PlanningAssets.Refresh(planning, template), PlanningTab.LookIn(planning, course)));
        if (thisLook != _looks) return;
        _look = look;
        _hasLooked = true;
        TellOfALookThatFailed(refreshed);
        PlanningTab.Showing showing = PlanningTab.AfterALook(_chosen, _justChosen, _pageOnScreen, _goOnWith, look, planning,
                                                            DateOnly.FromDateTime(DateTime.Now));
        _chosen = showing.Choice;
        DrawTheList();
        ShowTheRightPart();
        _shareBar.LookAgain();
        if (_chosen is null || _hasLetGo)
        {
            TellOfTheAppearance();
            return;
        }
        if (!IsLoaded)
        {
            _waitsForTheWindow = true;
            return;
        }
        await MakeTheView();
        if (_hasLetGo || thisLook < _looks) return;
        ShowTheRightPart();
        TellOfTheAppearance();
        if (_site is not { } site) return;
        _justChosen = false;
        _goOnWith = null;
        // A page on its way is being read from the disk now: asking the view to
        // read "again" would drop it and bring back the page being left.
        bool isOnItsWay = _askedForAPage || _navigation is not null;
        if (showing.Page is null && isOnItsWay && !_reloadPressed) return;
        _reloadPressed = false;
        string? page = showing.Page ?? _pageOnScreen;
        bool answered = InTheView(() =>
        {
            if (showing.Page is { } toShow) AskFor(toShow, site);
            else if (isOnItsWay && page is not null) AskFor(page, site);   // Reload pressed meanwhile: the page coming, not the one being left
            else site.Reload();
        });
        if (!answered && !cameBack)
        {
            _goOnWith = page;
            LookAgain(cameBack: true);
            return;
        }
        ShowWhatTheButtonsCanDo();
    }

    /// <summary>This view is in the window: the first time, or put back after it had left.</summary>
    private void IsInTheWindow()
    {
        bool looks = _waitsForTheWindow || _hasLetGo;
        _waitsForTheWindow = _hasLetGo = false;
        if (looks && Visibility == Visibility.Visible) LookAgain();
    }

    /// <summary>The course's page has left the window, or the window is closing: the web view is closed with it. Safe twice.</summary>
    internal void LetGo()
    {
        _hasLetGo = true;
        if (_hasLooked) TellOfTheAppearance();
        _goOnWith = _pageOnScreen ?? _goOnWith;
        _shareBar.LetGo();
        CloseTheView();
    }

    /// <summary>
    /// The page that takes this tab's page's place goes on with the unit and
    /// the page of it that were on screen here.
    /// </summary>
    /// <param name="earlier">The view this one takes the place of.</param>
    /// <param name="goesOn">Whether it was showing and this one will be: not a new appearance.</param>
    internal void TakeOverFrom(PlanningTabView earlier, bool goesOn)
    {
        _chosen = earlier._chosen;
        _goOnWith = earlier._pageOnScreen ?? earlier._goOnWith;
        _goesOn = goesOn;
        _shareBar.TakeOverFrom(earlier._shareBar);
    }

    // ---- The trail ("looked at a course's unit plans") ----------------------

    private void TellOfTheAppearance()
    {
        if (!_appearanceToTell) return;
        _appearanceToTell = false;
        ActivityTrail.Note(ActivityTrail.Event.UnitPlansLookedAt,
            PlanningTab.AppearanceTrailText(_course.Code, _look.Choices, couldShow: !_couldNotShow));
    }

    private void TellOfALookThatFailed(PlanningAssets.Outcome? refreshed)
    {
        if (_lookFailureTold || refreshed is not { Failed: > 0 } outcome) return;
        _lookFailureTold = true;
        ActivityTrail.Note(ActivityTrail.Event.UnitPlansLookedAt,
            PlanningTab.CouldNotRefreshTheLookTrailText(_course.Code, outcome.Failed));
    }

    // ---- The plan -----------------------------------------------------------

    /// <summary>Makes the guarded view, the first time a plan is to be shown; afterwards <see cref="_site"/> says whether there is one.</summary>
    private Task MakeTheView()
    {
        if (_couldNotShow) return Task.CompletedTask;
        return _making ??= MakeAsync();
    }

    private async Task MakeAsync()
    {
        var web = new WebView2 { MinHeight = 0 };
        AutomationProperties.SetAutomationId(web, "planningWebView");
        AutomationProperties.SetName(web, PlanningTabWording.TabPlanning);
        _web = web;
        PlanArea.Children.Add(web);
        try
        {
            if (_guard.RootAddress is null) throw new InvalidOperationException("the planning folder has no address the guard can serve");
            CoreWebView2Environment environment = await LocalPagesEnvironment.GetAsync();
            await web.EnsureCoreWebView2Async(environment,
                LocalPagesEnvironment.ControllerOptions(environment, LocalPagesEnvironment.PlansProfile));
            if (!ReferenceEquals(web, _web)) return;   // let go of meanwhile
            CoreWebView2 core = web.CoreWebView2;
            GuardedSite site = GuardedSite.Attach(core, environment, _guard, new GuardedSite.Options(
                                   (address, newWindow, clicked) => PlanNavigation.Decide(address, newWindow, clicked, _guard),
                                   address => ExternalLinks.Open(address),
                                   HandToTheApp: null,
                                   GuardedSite.PlansContentSecurityPolicy,
                                   AllowPrint: true), App.LogDiagnostic)
                               ?? throw new InvalidOperationException("the guards could not be put in place");
            core.NavigationStarting += (_, e) => ANavigationBegins(web, e);
            core.NavigationCompleted += (_, e) => { if (_navigation == e.NavigationId) _navigation = null; };
            core.SourceChanged += (_, e) =>
            {
                if (!e.IsNewDocument) _navigation = null;   // a place in the same page: nothing is loading
                FollowThePage(web);
            };
            core.HistoryChanged += (_, _) => ShowWhatTheButtonsCanDo();
            _site = site;
            FollowTheTheme();
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(web, _web)) return;
            App.LogDiagnostic($"Planning tab for {_course.Code}: the guarded view could not be made: {error.Message}");
            _couldNotShow = true;
            CloseTheView();
        }
    }

    private void CloseTheView()
    {
        WebView2? web = _web;
        _web = null;
        _site = null;
        _making = null;
        _pageOnScreen = null;
        _askedForAPage = false;
        _navigation = null;
        ShowWhatTheButtonsCanDo();
        if (web is null) return;
        PlanArea.Children.Remove(web);
        try { web.Close(); }
        catch (Exception error) { App.LogDiagnostic($"Planning tab for {_course.Code}: the web view could not be closed: {error.Message}"); }
    }

    /// <summary>
    /// Asks something of the web view. One whose browser has stopped answers
    /// with an exception: it is let go of, the answer is false, and the next
    /// look makes another.
    /// </summary>
    private bool InTheView(Action ask)
    {
        try
        {
            ask();
            return true;
        }
        catch (Exception error)
        {
            App.LogDiagnostic($"Planning tab for {_course.Code}: the web view did not answer: {error.Message}");
            LocalPagesEnvironment.ItsBrowserHasStopped();
            CloseTheView();
            return false;
        }
    }

    /// <summary>Back or Forward; when the browser has stopped, the page that was on screen comes back in a new one.</summary>
    private void GoOrComeBack(Action<CoreWebView2> go)
    {
        string? page = _pageOnScreen;
        // The control lets go of a stopped browser's CoreWebView2 by itself.
        if (InTheView(() => go(_web?.CoreWebView2 ?? throw new InvalidOperationException("its browser has stopped")))) return;
        _goOnWith = page;
        LookAgain(cameBack: true);
    }

    private void AskFor(string page, GuardedSite site)
    {
        _askedForAPage = true;
        _pageOnScreen = page;
        if (!site.Show(page)) _askedForAPage = false;
    }

    /// <summary>After the guard has decided: the page on its way is the one a look leaves alone.</summary>
    private void ANavigationBegins(WebView2 web, CoreWebView2NavigationStartingEventArgs navigation)
    {
        if (!ReferenceEquals(web, _web)) return;
        _askedForAPage = false;
        if (navigation.Cancel)
        {
            _pageOnScreen = _guard.PathOf(web.CoreWebView2.Source);
            return;
        }
        _navigation = navigation.NavigationId;
        if (_guard.PathOf(navigation.Uri) is { } page) _pageOnScreen = page;
    }

    /// <summary>The list follows the page on screen (<c>followsThePage</c>), unless the teacher has just chosen another entry.</summary>
    private void FollowThePage(WebView2 web)
    {
        if (!ReferenceEquals(web, _web) || _guard.PathOf(web.CoreWebView2.Source) is not { } page) return;
        _pageOnScreen = page;
        ShowWhatTheButtonsCanDo();
        if (_justChosen) return;
        if (PlanningTab.ChoiceForPage(page, _planningFolder, _look.Choices) is not { } followed || followed == _chosen) return;
        _chosen = followed;
        DrawTheList();
    }

    private void ShowWhatTheButtonsCanDo()
    {
        CoreWebView2? core = _site is null ? null : _web?.CoreWebView2;
        // The five go grey together and come back together (ruling 228.1): a plan is read from the drive that has gone.
        bool isThere = !WorkingFolderDrive.IsAway(_workingFolder);
        _unitButton.IsEnabled = isThere;
        _back.IsEnabled = core?.CanGoBack == true && isThere;
        _forward.IsEnabled = core?.CanGoForward == true && isThere;
        _reload.IsEnabled = core is not null && isThere;
        PlanInTheBrowser.Answer answer = PlanInTheBrowser.PageToOpen(AddressOnScreen(), ChosenAddress, _guard);
        // While the drive is not connected the page is not gone from the plans, so its ordinary help stays (#1068).
        string help = isThere ? PlanInTheBrowser.HelpText(answer) : PlanningTabWording.OpenInBrowserHelp;
        _browser.IsEnabled = answer.Refusal is null && isThere;
        ToolTipService.SetToolTip(_browserFrame, help);
        AutomationProperties.SetHelpText(_browser, help);
        // For a test run ONLY (--state-dir): the page the view is on, on a
        // neighbour of the web view, whose own peer was measured to say
        // nothing (SectionDetailView). Never in a teacher's run.
        if (AppDataRoot.IsRedirected) AutomationProperties.SetItemStatus(_reload, core?.Source ?? "");
    }

    // ---- Open in Browser (#820) ---------------------------------------------

    /// <summary>The address the view is on at this moment; null before a page has loaded.</summary>
    private string? AddressOnScreen()
    {
        try
        {
            if (_web?.CoreWebView2 is { } core) return core.Source is { Length: > 0 } source && source != "about:blank" ? source : null;
        }
        catch (Exception error) { App.LogDiagnostic($"Planning tab for {_course.Code}: the web view did not say where it is: {error.Message}"); }
        return _pageOnScreen is null ? null : _guard.AddressOf(_pageOnScreen);
    }

    private string? ChosenAddress => _chosen is null ? null : _guard.AddressOf(PlanningTab.PageFor(_chosen, _planningFolder));

    /// <summary>
    /// Hands the page on screen to the teacher's own browser as a <c>file:</c>
    /// address: nothing is served, so nothing but this computer can read it.
    /// The rule is asked again at the click; a refusal, or a browser that did
    /// not take the page, is an alert, never a click that does nothing.
    /// </summary>
    private async Task OpenInTheBrowser(string? onScreen, string? chosen)
    {
        PlanInTheBrowser.Pressed pressed =
            PlanInTheBrowser.Press(onScreen, chosen, _guard, WindowsDefaultBrowser.Instance, _course.Code);
        ShowWhatTheButtonsCanDo();
        if (pressed.Alert is { } sentence) await Say(PlanningTabWording.OpenInBrowserCouldNotOpenTitle, sentence);
    }

    // ---- Plan a Unit (#801) -------------------------------------------------

    /// <summary>
    /// Revise With's refusal at the click, then the assistant's door with the
    /// planning message in place of the greeting (<c>planAUnit.atTheClick</c>).
    /// The trail's line is written once the door has opened. Nothing is written
    /// in the teacher's folder here: what is planned there, the assistant makes.
    /// </summary>
    private async Task PlanAUnitWith(FixWithAssistant.Assistant assistant)
    {
        if (OutsideDoorWording.RefusedWhileRevised(_workingFolder, _course.Code) is { } refusal)
        {
            await Say(refusal.Title, refusal.Message);
            return;
        }
        string name = _course.Configuration.ShownCourseName;
        string message = PlanAUnit.OpeningMessage(_course.Code, name);
        OutsideDoor.Opening opening = assistant switch
        {
            FixWithAssistant.Assistant.Claude => OutsideDoor.Opening.Of(ClaudeCodeLauncher.Open(_workingFolder, _course.Code, name, message)),
            FixWithAssistant.Assistant.Codex => OutsideDoor.Opening.Of(CodexLauncher.Open(_workingFolder, _course.Code, name, message)),
            _ => await CopilotLauncher.OpenAsync(_workingFolder, _course.Code, name, message),
        };
        if (opening.Opened) PlanAUnit.NoteOnTheTrail(_course.Code, assistant);
        else await Say(OutsideDoorWording.DidNotOpenTitle(assistant), OutsideDoorWording.CouldNotStart(assistant, _course.Code));
        if (await opening.StoppedAtOnce) await Say(OutsideDoorWording.DidNotOpenTitle(assistant), OutsideDoorWording.CopilotStoppedAtOnce);
    }

    private async Task Say(string title, string sentence)
    {
        if (XamlRoot is not { } root) return;
        var alert = new ContentDialog { Title = title, Content = sentence, CloseButtonText = "OK", XamlRoot = root };
        try { await alert.ShowAsync(); }
        catch (Exception error) { App.LogDiagnostic($"Planning tab for {_course.Code}: an alert could not be shown: {error.Message}"); }
    }

    private void FollowTheTheme()
    {
        FollowTheThemeInTheBar();
        _site?.FollowTheme(ActualTheme == ElementTheme.Dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light);
    }

    private void FollowTheThemeInTheBar() => _bar.BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];

    // ---- The list -----------------------------------------------------------

    /// <summary>What the menu was last drawn from.</summary>
    private string? _drawn;

    /// <summary>Draws the list when what it says has changed; otherwise it is left alone, since a teacher may have it open.</summary>
    private void DrawTheList()
    {
        var says = new StringBuilder(_chosen?.Written);
        foreach (PlanningTab.Choice offered in _look.Choices)
            says.Append('\n').Append(offered.Written).Append('\t').Append(PlanningTab.TitleFor(offered, _look.Plans));
        if (says.ToString() == _drawn) return;
        _drawn = says.ToString();
        _unitMenu.Items.Clear();
        foreach (PlanningTab.Choice choice in _look.Choices)
        {
            var item = new RadioMenuFlyoutItem
            {
                Text = PlanningTab.TitleFor(choice, _look.Plans), GroupName = _unitGroup, IsChecked = choice == _chosen,
            };
            AutomationProperties.SetAutomationId(item, "planningUnit-" + choice.Written);
            item.Click += (_, _) => Choose(choice);
            _unitMenu.Items.Add(item);
        }
        string title = _chosen is null ? "" : PlanningTab.TitleFor(_chosen, _look.Plans);
        _unitTitle.Text = title;
        AutomationProperties.SetItemStatus(_unitButton, title);
        TellATrimmedTitle();
    }

    /// <summary>A unit's name too long for the button is whole in its tooltip.</summary>
    private void TellATrimmedTitle() =>
        ToolTipService.SetToolTip(_unitButton, _unitTitle.IsTextTrimmed ? _unitTitle.Text : null);

    /// <summary>
    /// Always loads, even the entry the list already names: a link may have led elsewhere.
    /// From a list still open as the drive went, nothing is chosen: the plan stays, and the list names its unit.
    /// </summary>
    private void Choose(PlanningTab.Choice choice)
    {
        if (WorkingFolderDrive.IsAway(_workingFolder))
        {
            _drawn = null;   // the press moved the menu's own mark
            DrawTheList();
            return;
        }
        _chosen = choice;
        _justChosen = true;
        _drawn = null;   // the press moved the menu's own mark
        LookAgain();
    }
}
