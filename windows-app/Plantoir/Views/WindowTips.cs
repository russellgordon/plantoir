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
/// Draws a window's tip (#851) as WinUI's TeachingTip, one at a time. It
/// decides nothing: <see cref="TipsModel"/> says which comes, asked only while
/// this window is in front with no dialog up, and which is showing.
/// </summary>
/// <remarks>
/// <para>A tip goes by its close button, Escape while the keyboard is in it (F6
/// takes it there), its own button, its feature being used, tips turned off, or
/// the control it points at gone from the screen. Not for a click elsewhere: a
/// TeachingTip that closes so has no close button.</para>
///
/// <para>The one that follows a tip opens at the same control, once the tip
/// before it has left the screen: a TeachingTip says Closed only when its
/// closing animation has ended.</para>
/// </remarks>
internal sealed class WindowTips
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly MainWindow _window;
    private readonly Grid _root;
    private readonly Func<IReadOnlyList<TipPlace>> _places;
    private readonly RedrawOnce _look;

    /// <summary>The tip drawn, and what draws it; null while none is.</summary>
    private (Tip Tip, TeachingTip Drawing)? _drawn;

    /// <summary>Taken away and still closing; the next waits for them.</summary>
    private readonly HashSet<TeachingTip> _leaving = new();

    /// <summary>The one Escape closed: a TeachingTip gives the same reason for that as for its control going.</summary>
    private TeachingTip? _closedByEscape;

    /// <summary>Where the tip showing points; null while none is.</summary>
    private TipPlace? _at;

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
            if (App.Tips.ShowingIn(window) is { } tip) App.Tips.Close(tip, TipWentBy.ItsPlaceWent);
        };
    }

    // ---- Functions -------------------------------------------------------------------

    public void LookSoon() => _look.Ask();

    private void Look()
    {
        if (_window.IsClosed) return;
        IReadOnlyList<TipPlace> places = _places();
        if (App.Tips.ShowingIn(_window) is { } showing)
        {
            bool stillThere = _at is { } at && places.Any(place => place.Id == at.Id && ReferenceEquals(place.Control, at.Control) && place.Stands);
            if (!stillThere) App.Tips.Close(showing, TipWentBy.ItsPlaceWent);
        }
        else if (_isInFront)
        {
            if (DialogGate.IsOpen(_window.Content?.XamlRoot)) _ = LookWhenTheDialogHasGone();
            else if (App.Tips.ShowWhatIsDue(_window, places.Where(place => place.IsReady).Select(place => place.Id).ToList()))
                _at = App.Tips.ShowingIn(_window) is { } came ? places.First(place => place.Id == came.Id) : null;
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

    /// <summary>The screen as <paramref name="showing"/> has it. One that follows another keeps its place.</summary>
    private void Draw(Tip? showing)
    {
        if (_drawn is { } drawn && drawn.Tip != showing) TakeAway(drawn.Drawing);
        if (showing is null || _at is not { } at)
        {
            _at = null;
            return;
        }
        // Drawn already, even if it is closing now; or the one before it is still leaving, and its Closed looks again.
        if (_drawn is not null || _leaving.Count > 0) return;
        TeachingTip tip = Make(showing);
        tip.Target = at.Control;
        tip.PreferredPlacement = at.Placement;
        OpenOnceLoaded(tip);
    }

    /// <summary>The TeachingTip for <paramref name="tip"/>, made and in the window's tree, where it takes no room.</summary>
    private TeachingTip Make(Tip tip)
    {
        var drawn = new TeachingTip { Title = tip.Title, Subtitle = tip.Text, IsLightDismissEnabled = false };
        AutomationProperties.SetAutomationId(drawn, "tip-" + tip.Id);
        AutomationProperties.SetName(drawn, tip.Spoken);   // what WinUI has Narrator say as it opens
        if (tip.Button is { } button)
        {
            drawn.ActionButtonContent = button;
            drawn.ActionButtonClick += (_, _) => Press(tip);
        }
        drawn.Closed += (_, args) =>
        {
            _root.Children.Remove(drawn);
            if (_leaving.Remove(drawn))
            {
                LookSoon();
                return;
            }
            if (_drawn is not { } now || !ReferenceEquals(now.Drawing, drawn)) return;
            // Not taken away here, so the teacher closed it, or WinUI did as the control it points at went.
            _drawn = null;
            bool byTheTeacher = args.Reason == TeachingTipCloseReason.CloseButton || ReferenceEquals(_closedByEscape, drawn);
            App.Tips.Close(tip, byTheTeacher ? TipWentBy.Closed : TipWentBy.ItsPlaceWent);
        };
        _drawn = (tip, drawn);
        _root.Children.Add(drawn);
        return drawn;
    }

    private void TakeAway(TeachingTip drawn)
    {
        _drawn = null;
        if (!drawn.IsOpen)
        {
            _root.Children.Remove(drawn);
            return;
        }
        _leaving.Add(drawn);
        drawn.IsOpen = false;   // its Closed then takes it out of the tree
    }

    /// <summary>
    /// The tip's own button: the tip goes, then what it names opens. It has gone
    /// by the time the quick start is told as used, so that closes nothing more.
    /// </summary>
    private void Press(Tip tip)
    {
        App.Tips.Close(tip, TipWentBy.ItsButton);
        if (tip.ButtonOpensSettings) SettingsWindow.Show(SettingsSection.General);
        else if (tip.ButtonOpensHelpPage is { } page && ExternalLinks.Open(new Uri(PlantoirHelp.PageAddress(page))))
        {
            ActivityTrail.Note(ActivityTrail.Event.PlantoirHelpOpened, PlantoirHelp.PageTrailLine(page));
            if (page == PlantoirHelp.QuickStartPageId) App.Tips.Used("newToPlantoir");
        }
    }

    // ---- Opening, and Escape ---------------------------------------------------------

    private void OpenOnceLoaded(TeachingTip drawn)
    {
        if (drawn.IsLoaded)
        {
            Open(drawn);
            return;
        }
        void Loaded(object sender, RoutedEventArgs args)
        {
            drawn.Loaded -= Loaded;
            // Taken away before it was ever on the screen: nothing to open.
            if (_drawn is { } now && ReferenceEquals(now.Drawing, drawn)) Open(drawn);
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
            _closedByEscape = drawn;
            drawn.IsOpen = false;   // its Closed then tells the model
        };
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
