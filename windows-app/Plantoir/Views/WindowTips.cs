using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// Draws a window's tips (#851) as WinUI's TeachingTip. It decides nothing:
/// <see cref="TipsModel"/> says which come, asked only while this window is in
/// front with no dialog up, and which are showing.
/// </summary>
/// <remarks>
/// <para>A tip here goes for one of five reasons: its close button, Escape
/// while the keyboard is in it (F6 takes it there), its own button, tips turned off, or the control it points at gone from the screen.
/// Not for a click elsewhere: a TeachingTip that closes so has no close button.</para>
///
/// <para>The first tip an earlier teacher sees comes with a second, at the same
/// control. The second opens under the first, without an arrow, and moves up
/// to the control when the first is closed. Where they are is read from the
/// first one's popup once it has been laid out.</para>
/// </remarks>
internal sealed class WindowTips
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly MainWindow _window;
    private readonly Grid _root;
    private readonly Func<IReadOnlyList<TipPlace>> _places;
    private readonly RedrawOnce _look;

    /// <summary>What is drawn, by the tip's id.</summary>
    private readonly Dictionary<string, TeachingTip> _drawn = new();

    /// <summary>Where the tips showing point; null while none is.</summary>
    private TipPlace? _at;

    /// <summary>The tip the second was last put under; null while there is no pair.</summary>
    private TeachingTip? _above;

    private bool _isInFront;
    private bool _waitsForADialog;

    // ---- Initializer -----------------------------------------------------------------

    public WindowTips(MainWindow window, Grid root, Func<IReadOnlyList<TipPlace>> places)
    {
        _window = window;
        _root = root;
        _places = places;
        // Low: after the layout that puts a new page's controls on the screen.
        _look = new RedrawOnce(work => window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => work()), Look);
        App.Tips.Changed += LookSoon;
        window.Activated += (_, args) =>
        {
            _isInFront = args.WindowActivationState != WindowActivationState.Deactivated;
            if (_isInFront) LookSoon();
        };
        window.Closed += (_, _) =>
        {
            App.Tips.Changed -= LookSoon;
            foreach (Tip tip in App.Tips.ShowingIn(window)) App.Tips.Close(tip, withItsButton: false);
        };
    }

    // ---- Functions -------------------------------------------------------------------

    public void LookSoon() => _look.Ask();

    private void Look()
    {
        if (_window.IsClosed) return;
        IReadOnlyList<TipPlace> places = _places();
        IReadOnlyList<Tip> showing = App.Tips.ShowingIn(_window);
        if (showing.Count > 0)
        {
            bool stillThere = _at is { } at && places.Any(place => place.Id == at.Id && ReferenceEquals(place.Control, at.Control) && place.Stands);
            if (!stillThere)
                foreach (Tip tip in showing) App.Tips.Close(tip, withItsButton: false);
        }
        else if (_isInFront)
        {
            if (DialogGate.IsOpen(_window.Content?.XamlRoot)) _ = LookWhenTheDialogHasGone();
            else if (App.Tips.ShowWhatIsDue(_window, places.Where(place => place.IsReady).Select(place => place.Id).ToList()))
                _at = places.First(place => place.Id == App.Tips.ShowingIn(_window)[0].Id);
        }
        Draw(App.Tips.ShowingIn(_window));
    }

    private async Task LookWhenTheDialogHasGone()
    {
        if (_waitsForADialog) return;
        _waitsForADialog = true;
        try { await DialogGate.WhenFreeAsync(() => _window.IsClosed ? null : _window.Content?.XamlRoot); }
        finally { _waitsForADialog = false; }
        LookSoon();
    }

    /// <summary>The screen as <paramref name="showing"/> has it: at most two, the second under the first.</summary>
    private void Draw(IReadOnlyList<Tip> showing)
    {
        foreach (string id in _drawn.Keys.Where(id => showing.All(tip => tip.Id != id)).ToList()) TakeAway(id);
        if (showing.Count == 0 || _at is not { } at)
        {
            _at = null;
            _above = null;
            return;
        }
        TeachingTip first = Drawn(showing[0]);
        PointAt(first, at, under: 0);
        if (showing.Count == 1)
        {
            _above = null;
            OpenOnceLoaded(first, () => { });
            return;
        }
        if (ReferenceEquals(_above, first)) return;
        _above = first;
        TeachingTip second = Drawn(showing[1]);
        // Low: after the first has been laid out.
        OpenOnceLoaded(first, () => _window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => OpenUnder(first, second, at)));
    }

    /// <summary>Whether <paramref name="second"/> still belongs under <paramref name="first"/>: both showing, the first not closed.</summary>
    private bool ArePaired(TeachingTip first, TeachingTip second) =>
        !_window.IsClosed && ReferenceEquals(_above, first) && _drawn.ContainsValue(first) && _drawn.ContainsValue(second);

    /// <summary>The TeachingTip for <paramref name="tip"/>, made and in the window's tree, where it takes no room.</summary>
    private TeachingTip Drawn(Tip tip)
    {
        if (_drawn.TryGetValue(tip.Id, out TeachingTip? made)) return made;
        var drawn = new TeachingTip { Title = tip.Title, Subtitle = tip.Text, IsLightDismissEnabled = false };
        AutomationProperties.SetAutomationId(drawn, "tip-" + tip.Id);
        AutomationProperties.SetName(drawn, tip.Spoken);   // what WinUI has Narrator say as it opens
        if (tip.Button is { } button)
        {
            drawn.ActionButtonContent = button;
            drawn.ActionButtonClick += (_, _) => Press(tip);
        }
        drawn.Closed += (_, _) =>
        {
            _root.Children.Remove(drawn);
            // Not taken away here, so the teacher closed it, or the control it pointed at went.
            if (_drawn.TryGetValue(tip.Id, out TeachingTip? now) && ReferenceEquals(now, drawn))
            {
                _drawn.Remove(tip.Id);
                App.Tips.Close(tip, withItsButton: false);
            }
        };
        _drawn[tip.Id] = drawn;
        _root.Children.Add(drawn);
        return drawn;
    }

    private void TakeAway(string id)
    {
        if (!_drawn.Remove(id, out TeachingTip? drawn)) return;
        if (drawn.IsOpen) drawn.IsOpen = false;   // Closed then takes it out of the tree
        else _root.Children.Remove(drawn);
    }

    /// <summary>The tip's own button: the tip goes, then what it names opens.</summary>
    private void Press(Tip tip)
    {
        App.Tips.Close(tip, withItsButton: true);
        if (tip.ButtonOpensSettings) SettingsWindow.Show(SettingsSection.General);
        else if (tip.ButtonOpensHelpPage is { } page && ExternalLinks.Open(new Uri(PlantoirHelp.PageAddress(page))))
        {
            ActivityTrail.Note(ActivityTrail.Event.PlantoirHelpOpened, PlantoirHelp.PageTrailLine(page));
            if (page == PlantoirHelp.QuickStartPageId) App.Tips.Used("newToPlantoir");
        }
    }

    // ---- Where they are --------------------------------------------------------------

    /// <summary>At the control, or <paramref name="under"/> a tip of that height, which has the arrow.</summary>
    private static void PointAt(TeachingTip drawn, TipPlace at, double under)
    {
        drawn.Target = at.Control;
        drawn.PreferredPlacement = at.Placement;
        // WinUI uses only the side it puts the tip on: below its control the Bottom, above it the Top.
        drawn.PlacementMargin = new Thickness(0, under, 0, under);
        drawn.TailVisibility = under > 0 ? TeachingTipTailVisibility.Collapsed : TeachingTipTailVisibility.Auto;
    }

    private void OpenOnceLoaded(TeachingTip drawn, Action opened)
    {
        if (drawn.IsLoaded)
        {
            Open(drawn);
            opened();
            return;
        }
        void Loaded(object sender, RoutedEventArgs args)
        {
            drawn.Loaded -= Loaded;
            Open(drawn);
            opened();
        }
        drawn.Loaded += Loaded;
    }

    private void Open(TeachingTip drawn)
    {
        if (drawn.IsOpen) return;
        drawn.IsOpen = true;
        _window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => CloseOnEscape(drawn));
    }

    /// <summary>
    /// Escape closes a tip the keyboard is in, as it closes the mac's popover:
    /// a TeachingTip itself knows F6 and no other key. Heard on what the tip
    /// draws, so nowhere else in the window.
    /// </summary>
    private void CloseOnEscape(TeachingTip drawn)
    {
        if (_window.IsClosed || !drawn.IsOpen || BodyOf(drawn) is not { } body) return;
        body.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Escape) return;
            args.Handled = true;
            drawn.IsOpen = false;   // its Closed then tells the model
        };
    }

    /// <summary>
    /// Opens <paramref name="second"/> under <paramref name="first"/> once the
    /// first has been laid out, and moves it when the first's height changes
    /// (larger text). A first whose popup cannot be found leaves the second
    /// with no control to point at: WinUI puts it at the window's foot, clear
    /// of the first.
    /// </summary>
    private void OpenUnder(TeachingTip first, TeachingTip second, TipPlace at)
    {
        if (!ArePaired(first, second)) return;
        if (BodyOf(first) is not { } body)
        {
            OpenOnceLoaded(second, () => { });
            return;
        }
        void Settle()
        {
            if (body.ActualHeight <= 0 || !ArePaired(first, second)) return;
            PointAt(second, at, under: body.ActualHeight);
            OpenOnceLoaded(second, () => { });
        }
        body.SizeChanged += (_, _) => Settle();
        Settle();
    }

    /// <summary>What an open tip draws: the child of the popup that holds its title.</summary>
    private FrameworkElement? BodyOf(TeachingTip tip)
    {
        if (_root.XamlRoot is not { } root) return null;
        foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
            if (popup.Child is FrameworkElement body && Says(body, tip.Title)) return body;
        return null;
    }

    private static bool Says(DependencyObject element, string words)
    {
        if (element is TextBlock text && text.Text == words) return true;
        for (int child = 0; child < VisualTreeHelper.GetChildrenCount(element); child++)
            if (Says(VisualTreeHelper.GetChild(element, child), words)) return true;
        return false;
    }
}
