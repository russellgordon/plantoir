using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Windows.Graphics;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// Plantoir's own Help (#886, the owner's ruling of 2026-11-13): the pages
/// installed with the app (<see cref="HelpBook"/>), in one window of the app,
/// with Back, Forward and a search box above them, as Help Viewer has on the
/// mac. Nothing is fetched: the pages are read through <see cref="GuardedSite"/>
/// in the local pages' environment, which has no route to the network.
/// </summary>
/// <remarks>
/// <para><b>One at a time</b>, as <see cref="SettingsWindow"/> is: asking again
/// shows the page asked for in the window already open and brings it forward.
/// It never keeps the app running.</para>
///
/// <para><b>Keys.</b> Alt+Left, Alt+Right and Ctrl+F belong to the row's own
/// buttons and box. While the keyboard is in the page none of the app's keys
/// arrive (measured, <c>MenuAccessKeyUiTests</c>), so the web view keeps its
/// own there: Alt+Left and Alt+Right again, find on the page, zoom and print
/// (<see cref="GuardedSite.Options"/>). Tab goes from the row into the page and
/// out of it.</para>
///
/// <para><b>When Help cannot be shown</b> (ruling 274.1) the window stays and
/// says so in the page's place, with Open in Browser for the page asked for.
/// The trail, and the new teacher's tip, wait until it is known what happened
/// (<see cref="ItIsShown"/>, <see cref="SayThatItCannotBeShown"/>).</para>
///
/// <para><b>No Contents button</b>: every page's first line is a link to the
/// contents page.</para>
/// </remarks>
public sealed class HelpWindow : Window
{
    // MARK: - Stored properties

    private static HelpWindow? _open;

    private readonly HelpBook _book = new(HelpBook.InstalledFolder);

    private readonly Grid _bar = new() { Padding = new Thickness(16, 4, 16, 4), ColumnSpacing = 8, BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly Button _back = PlanningTabView.IconButton("\uE72B", PlanningTabWording.Back, "helpBack");
    private readonly Button _forward = PlanningTabView.IconButton("\uE72A", PlanningTabWording.Forward, "helpForward");
    private readonly AutoSuggestBox _search = new()
    {
        PlaceholderText = PlantoirHelp.SearchPrompt, QueryIcon = new SymbolIcon(Symbol.Find),
        Width = 320, HorizontalAlignment = HorizontalAlignment.Right,
    };

    /// <summary>Where the page is shown.</summary>
    private readonly Grid _page = new() { MinHeight = 0 };

    /// <summary>What the window says in the page's place when it cannot be shown, and its one button.</summary>
    private readonly ScrollViewer _cannotShow = new() { Visibility = Visibility.Collapsed, Padding = new Thickness(24) };
    private readonly StackPanel _cannotShowWords = PlanningTabView.CannotBeShown(PlantoirHelp.CannotShowTitle, PlantoirHelp.CannotShowDescription, "helpCannotShow");
    /// <summary>The sentence in it, which a screen reader is told as it appears: after the red circle and the title.</summary>
    private UIElement CannotShowSentence => _cannotShowWords.Children[2];
    private readonly Button _openInBrowser = new()
    {
        Content = PlantoirHelp.OpenInBrowser, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0),
    };

    private WebView2? _web;
    private GuardedSite? _site;

    /// <summary>The page last asked for: the one a view being made goes to when it is ready.</summary>
    private string _wanted = "";

    /// <summary>That page's id in the outline; the contents page's for a search.</summary>
    private string _wantedId = PlantoirHelp.ContentsId;

    /// <summary>The page the app asked for while the trail has not said yet what came of it; a search typed meanwhile does not change it.</summary>
    private string? _askedForId;

    /// <summary>The view has been asked for <see cref="_wanted"/> and what came of it is not known.</summary>
    private bool _isAskingTheView;

    /// <summary>That load, once it has begun.</summary>
    private ulong? _navigation;

    /// <summary>Takes this window's own listeners off the view.</summary>
    private Action? _stopListening;

    /// <summary>The keyboard is in this window.</summary>
    private bool _isInFront;

    /// <summary>The content is in the window, where a web view can be made.</summary>
    private bool _isInTheWindow;

    private bool _isMakingTheView;

    // MARK: - Initializer

    private HelpWindow()
    {
        Title = PlantoirHelp.Title;
        try { SystemBackdrop = new MicaBackdrop(); } catch { }

        BuildTheBar();
        BuildWhatIsSaidInstead();
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 0 });
        Grid.SetRow(_page, 1);
        root.Children.Add(_bar);
        root.Children.Add(_page);

        // Content BEFORE WindowTheme.Apply: it hooks the root's theme changes
        // only when Content is already a FrameworkElement.
        Content = root;
        WindowTheme.Apply(this);   // the title bar follows dark/light mode
        root.ActualThemeChanged += (_, _) => FollowTheTheme();
        root.Loaded += (_, _) =>
        {
            _isInTheWindow = true;
            FollowTheTheme();
            GoTo(_wanted, _wantedId);
        };
        Activated += (_, args) => _isInFront = args.WindowActivationState != WindowActivationState.Deactivated;

        SizeAndPlace();
        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Plantoir.ico")); }
        catch { /* a missing icon must never stop the window */ }

        Closed += (_, _) =>
        {
            if (ReferenceEquals(_open, this)) _open = null;
            LetGoOfTheView();
        };
    }

    // MARK: - Functions

    /// <summary>Help ▸ Plantoir Help and F1: the contents page.</summary>
    public static void ShowContents() => Show(book => book.ContentsAddress, PlantoirHelp.ContentsId);

    /// <summary>The page with this id in <c>help/outline.json</c>: the one door for every link of the app's into Help.</summary>
    public static void ShowPage(string id)
    {
        Show(book => book.PageAddress(id), id);
    }

    private static void Show(Func<HelpBook, string?> address, string id)
    {
        if (_open is not { } window)
        {
            window = new HelpWindow();
            _open = window;
        }
        window._askedForId = id;
        window.GoTo(address(window._book) ?? "", id);
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } minimized) minimized.Restore();
        window.Activate();
    }

    // ---- The row above the page ---------------------------------------------

    private void BuildTheBar()
    {
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _back.Click += (_, _) => GoBack();
        _back.KeyboardAccelerators.Add(Key(VirtualKey.Left, VirtualKeyModifiers.Menu, GoBack));
        _forward.Click += (_, _) => GoForward();
        _forward.KeyboardAccelerators.Add(Key(VirtualKey.Right, VirtualKeyModifiers.Menu, GoForward));

        AutomationProperties.SetName(_search, PlantoirHelp.SearchPrompt);
        AutomationProperties.SetAutomationId(_search, "helpSearch");
        _search.KeyboardAccelerators.Add(Key(VirtualKey.F, VirtualKeyModifiers.Control, () => _search.Focus(FocusState.Keyboard)));
        _search.QuerySubmitted += (_, asked) => Search(asked.QueryText);
        _search.KeyDown += (_, pressed) =>
        {
            if (pressed.Key != VirtualKey.Escape || _search.Text.Length == 0) return;
            _search.Text = "";
            pressed.Handled = true;
        };

        Grid.SetColumn(_forward, 1);
        Grid.SetColumn(_search, 2);
        _bar.Children.Add(_back);
        _bar.Children.Add(_forward);
        _bar.Children.Add(_search);
    }

    /// <summary>Handled, always: an accelerator left unhandled goes on to press the control it is on as well.</summary>
    private static KeyboardAccelerator Key(VirtualKey key, VirtualKeyModifiers modifiers, Action run)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, pressed) =>
        {
            pressed.Handled = true;
            run();
        };
        return accelerator;
    }

    private void Search(string words)
    {
        if (string.IsNullOrWhiteSpace(words)) return;
        GoTo(_book.SearchAddress(words.Trim()) ?? "", PlantoirHelp.ContentsId);
        // The results are what was asked for, so the keyboard goes to them.
        _web?.Focus(FocusState.Programmatic);
    }

    private void GoBack() => GoOrComeBack(core => { if (core.CanGoBack) core.GoBack(); });

    private void GoForward() => GoOrComeBack(core => { if (core.CanGoForward) core.GoForward(); });

    /// <summary>Back or Forward; when the browser has stopped, the page last asked for comes back in a new one, as the Planning tab's does.</summary>
    private void GoOrComeBack(Action<CoreWebView2> go)
    {
        if (!InTheView(go)) GoTo(_wanted, _wantedId);
    }

    private void ShowWhatTheButtonsCanDo()
    {
        CoreWebView2? core = _site is null ? null : _web?.CoreWebView2;
        _back.IsEnabled = core?.CanGoBack == true;
        _forward.IsEnabled = core?.CanGoForward == true;
        SayWhereItIs(core);
    }

    /// <summary>
    /// For a test run ONLY (<c>--state-dir</c>): the page the view is on, on a
    /// neighbour of the web view, as the Planning tab does. Never in a teacher's run.
    /// </summary>
    private void SayWhereItIs(CoreWebView2? core)
    {
        if (AppDataRoot.IsRedirected) AutomationProperties.SetItemStatus(_back, core?.Source ?? "");
    }

    // ---- The page -----------------------------------------------------------

    /// <summary>Shows <paramref name="address"/>, now or as soon as there is a view to show it in.</summary>
    private void GoTo(string address, string id)
    {
        _wanted = address;
        _wantedId = id;
        if (!_isInTheWindow || _isMakingTheView) return;
        if (!InTheView(AskForThePage)) _ = MakeTheViewAsync();
    }

    /// <summary>Only begins a load: <see cref="ALoadEnded"/> hears what came of it.</summary>
    private void AskForThePage(CoreWebView2 core)
    {
        _navigation = null;
        _isAskingTheView = true;
        core.Navigate(_wanted);
    }

    /// <summary>
    /// The load that answers <see cref="AskForThePage"/> is the newest one of
    /// the page asked for. One the guard has stopped, as a link to the web, is
    /// nothing, and a link to another page is not the answer.
    /// </summary>
    /// <remarks>
    /// Told by its page and not by who began it: to WebView2 the app's own
    /// Navigate counts as the teacher's (Microsoft: "Navigations initiated via
    /// WebView2 APIs are considered as user initiated").
    /// </remarks>
    private void ALoadBegins(WebView2 web, CoreWebView2NavigationStartingEventArgs load)
    {
        if (!ReferenceEquals(web, _web) || load.Cancel || !_isAskingTheView) return;
        bool isThePageAskedFor = _book.Guard.PathOf(load.Uri) is { } page && page == _book.Guard.PathOf(_wanted);
        _navigation = isThePageAskedFor ? load.NavigationId : null;
    }

    /// <summary>
    /// Whether the page asked for is there: a page that is missing or did not
    /// load ends in the words, as a view that could not be made does. A load
    /// dropped for a newer one says nothing; the newer one does.
    /// </summary>
    private void ALoadEnded(WebView2 web, CoreWebView2NavigationCompletedEventArgs load)
    {
        if (!ReferenceEquals(web, _web) || load.NavigationId != _navigation) return;
        if (load.IsSuccess)
        {
            _isAskingTheView = false;
            _navigation = null;
            ItIsShown();
            return;
        }
        if (load.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
        App.LogDiagnostic($"Help: the page did not load: {load.WebErrorStatus} {load.HttpStatusCode}");
        ulong failed = load.NavigationId;
        // After the view's own event, since the view is closed: not while it is speaking.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!ReferenceEquals(web, _web) || _navigation != failed) return;   // another page was asked for meanwhile
            LetGoOfTheView();
            SayThatItCannotBeShown();
        });
    }

    /// <summary>The page asked for is in the window: the trail says so, once for each time the app asked, never for a search or for Back.</summary>
    private void ItIsShown()
    {
        _cannotShow.Visibility = Visibility.Collapsed;
        if (_askedForId is not { } id) return;
        _askedForId = null;
        ActivityTrail.Note(ActivityTrail.Event.PlantoirHelpOpened, PlantoirHelp.TrailLineFor(id));
        TheTipIsUsed(id);
    }

    /// <summary>Opening a new teacher's first page is using that tip's feature, in the window or in the browser.</summary>
    private static void TheTipIsUsed(string id)
    {
        if (id == PlantoirHelp.QuickStartPageId) App.Tips.Used("newToPlantoir");
    }

    // ---- When it cannot be shown (rulings 274.1 and 288.5) -------------------

    private void BuildWhatIsSaidInstead()
    {
        AutomationProperties.SetAutomationId(_openInBrowser, "helpOpenInBrowser");
        _openInBrowser.Click += async (_, _) => await OpenInTheBrowserAsync();
        AutomationProperties.SetLiveSetting(CannotShowSentence, AutomationLiveSetting.Assertive);
        _cannotShowWords.Children.Add(_openInBrowser);
        _cannotShowWords.Visibility = Visibility.Visible;
        _cannotShow.Content = _cannotShowWords;
        _page.Children.Add(_cannotShow);
    }

    /// <summary>
    /// The words and the button in the page's place, and the trail's line. The
    /// keyboard goes to the button, the one thing left to press, but only while
    /// it is in this window: WinUI's focus would bring the window in front.
    /// </summary>
    private void SayThatItCannotBeShown()
    {
        string id = _askedForId ?? _wantedId;
        _askedForId = null;
        _cannotShow.Visibility = Visibility.Visible;
        ActivityTrail.Note(ActivityTrail.Event.PlantoirHelpOpened, PlantoirHelp.CouldNotShowTrailLineFor(id));
        _cannotShow.UpdateLayout();
        FrameworkElementAutomationPeer.CreatePeerForElement(CannotShowSentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (_isInFront) _openInBrowser.Focus(FocusState.Programmatic);
    }

    /// <summary>The installed page, in the teacher's own browser; one that did not take it is an alert, never a press that does nothing.</summary>
    private async Task OpenInTheBrowserAsync()
    {
        PlanInTheBrowser.Opening opening = _book.OpenInTheBrowser(_wantedId, WindowsDefaultBrowser.Instance);
        if (PlantoirHelp.BrowserAlertFor(opening) is not { } sentence)
        {
            TheTipIsUsed(_wantedId);
            return;
        }
        if (Content?.XamlRoot is not { } root) return;
        var alert = new ContentDialog { Title = PlanningTabWording.OpenInBrowserCouldNotOpenTitle, Content = sentence, CloseButtonText = "OK", XamlRoot = root };
        try { await alert.ShowAsync(); }
        catch (Exception error) { App.LogDiagnostic($"Help: an alert could not be shown: {error.Message}"); }
    }

    /// <summary>
    /// Asks something of the web view; false when there is none, or its browser
    /// has stopped: that one is let go of, and the next page asked for makes another.
    /// </summary>
    private bool InTheView(Action<CoreWebView2> ask)
    {
        if (_site is null) return false;
        try
        {
            // The control lets go of a stopped browser's CoreWebView2 by itself.
            ask(_web?.CoreWebView2 ?? throw new InvalidOperationException("its browser has stopped"));
            return true;
        }
        catch (Exception error)
        {
            App.LogDiagnostic($"Help: the web view did not answer: {error.Message}");
            LocalPagesEnvironment.ItsBrowserHasStopped();
            LetGoOfTheView();
            return false;
        }
    }

    private async Task MakeTheViewAsync()
    {
        _isMakingTheView = true;
        WebView2? made = null;
        try
        {
            var web = new WebView2 { MinHeight = 0 };
            _web = made = web;
            AutomationProperties.SetAutomationId(web, "helpPage");
            AutomationProperties.SetName(web, PlantoirHelp.Title);
            _page.Children.Add(web);
            CoreWebView2Environment environment = await LocalPagesEnvironment.GetAsync();
            await web.EnsureCoreWebView2Async(environment,
                LocalPagesEnvironment.ControllerOptions(environment, LocalPagesEnvironment.HelpProfile));
            if (!ReferenceEquals(web, _web)) return;   // the window was closed meanwhile
            CoreWebView2 core = web.CoreWebView2;
            GuardedSite site = GuardedSite.Attach(core, environment, _book.Guard, new GuardedSite.Options(
                                   _book.Decide,
                                   address => ExternalLinks.Open(address),
                                   HandToTheApp: null,
                                   HelpBook.ContentSecurityPolicy,
                                   AllowPrint: true,
                                   PagesArePlantoirsOwn: true), App.LogDiagnostic)
                               ?? throw new InvalidOperationException("the guards could not be put in place");
            core.HistoryChanged += (_, _) => ShowWhatTheButtonsCanDo();
            core.SourceChanged += (_, _) => SayWhereItIs(core);
            ListenToTheLoads(web, core);
            _site = site;
            FollowTheTheme();
            AskForThePage(core);
            web.Focus(FocusState.Programmatic);
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(made, _web)) return;
            App.LogDiagnostic($"Help: the page could not be shown: {error.Message}");
            LetGoOfTheView();
            SayThatItCannotBeShown();
        }
        finally { _isMakingTheView = false; }
    }

    /// <summary>After the guards' own listeners, so <see cref="ALoadBegins"/> sees what they stopped.</summary>
    private void ListenToTheLoads(WebView2 web, CoreWebView2 core)
    {
        void Begins(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs load) => ALoadBegins(web, load);
        void Ended(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs load) => ALoadEnded(web, load);
        core.NavigationStarting += Begins;
        core.NavigationCompleted += Ended;
        _stopListening = () =>
        {
            core.NavigationStarting -= Begins;
            core.NavigationCompleted -= Ended;
        };
    }

    private void LetGoOfTheView()
    {
        WebView2? web = _web;
        Action? stopListening = _stopListening;
        _web = null;
        _site = null;
        _stopListening = null;
        _isAskingTheView = false;
        _navigation = null;
        try { stopListening?.Invoke(); }
        catch (Exception error) { App.LogDiagnostic($"Help: the listeners could not be taken off a stopped view: {error.Message}"); }
        ShowWhatTheButtonsCanDo();
        if (web is null) return;
        _page.Children.Remove(web);
        try { web.Close(); }
        catch (Exception error) { App.LogDiagnostic($"Help: the web view could not be closed: {error.Message}"); }
    }

    // ---- The window ---------------------------------------------------------

    private void FollowTheTheme()
    {
        _bar.BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];
        bool isDark = Content is FrameworkElement { ActualTheme: ElementTheme.Dark };
        _site?.FollowTheme(isDark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    /// <summary>About 860 × 720 effective pixels, centred on the display's work area; AppWindow speaks raw pixels.</summary>
    private void SizeAndPlace()
    {
        double scale = 1.0;
        try { scale = Math.Max(1.0, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0); }
        catch { }
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(860 * scale), workArea.Width);
        int height = Math.Min((int)(720 * scale), workArea.Height);
        AppWindow.Resize(new SizeInt32(width, height));
        AppWindow.Move(new PointInt32(workArea.X + (workArea.Width - width) / 2,
                                      workArea.Y + (workArea.Height - height) / 2));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // Effective pixels, unlike the sizes above: the presenter scales them itself (#542).
            presenter.PreferredMinimumWidth = 480;
            presenter.PreferredMinimumHeight = 360;
        }
    }
}
