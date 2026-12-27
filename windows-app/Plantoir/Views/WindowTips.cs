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
/// <para>A tip this window takes away leaves the tree, and has left the screen
/// at its Unloaded, when WinUI closes its popup. Its Closed is not enough: WinUI
/// opens a tip again that is closed during its opening animation, and says
/// nothing of one closed before its first frame. The next opens only then.</para>
/// </remarks>
internal sealed class WindowTips
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly MainWindow _window;
    private readonly Grid _root;
    private readonly Func<IReadOnlyList<TipPlace>> _places;
    private readonly Func<string?> _workingFolder;
    private readonly RedrawOnce _look;
    private readonly TipOnScreen<TeachingTip> _screen;

    /// <summary>The one Escape closed: a TeachingTip gives the same reason for that as for its control going.</summary>
    private TeachingTip? _closedByEscape;

    /// <summary>Where the tip showing points; null while none is.</summary>
    private TipPlace? _at;

    /// <summary>The control the tip points at, when its page was made anew and is not in the window yet.</summary>
    private Control? _onItsWay;

    private bool _isInFront;
    private bool _waitsForADialog;

    /// <summary>Asking for a tip, which may read the pages; and whether there was cause to ask again meanwhile.</summary>
    private bool _isAsking, _askAgain;

    // ---- Initializer -----------------------------------------------------------------

    public WindowTips(MainWindow window, Grid root, Func<IReadOnlyList<TipPlace>> places, Func<string?> workingFolder)
    {
        _workingFolder = workingFolder;
        _window = window;
        _root = root;
        _places = places;
        _screen = new TipOnScreen<TeachingTip>(Make, TakeAway);
        // Low: after the layout that puts a new page's controls on the screen.
        _look = new RedrawOnce(work => window.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => work()), Look);
        App.Tips.Changed += LookSoon;
        window.Activated += (_, args) =>
        {
            bool wasInFront = _isInFront;
            _isInFront = args.WindowActivationState != WindowActivationState.Deactivated;
            if (!_isInFront) return;
            LookSoon();
            if (!wasInFront) _ = App.Tips.ReadThePagesAgainAsync(window, _workingFolder());
        };
        window.Closed += (_, _) =>
        {
            App.Tips.Changed -= LookSoon;
            if (App.Tips.ShowingIn(window) is { } tip) App.Tips.Close(tip, TipWentBy.ItsPlaceWent);
        };
    }

    // ---- Functions -------------------------------------------------------------------

    public void LookSoon() => _look.Ask();

    /// <summary>
    /// A page was made anew, showing what it showed: the control
    /// <paramref name="now"/> stands for <paramref name="before"/>, and a tip
    /// that pointed there points here once the page is in the window.
    /// </summary>
    public void ThePlaceIsNow(Control before, Control now)
    {
        if (_at is not { } at || !ReferenceEquals(at.Control, before)) return;
        _screen.Show(null, null);   // before WinUI closes it because its control went
        _at = at with { Control = now };
        _onItsWay = now;
        void Loaded(object sender, RoutedEventArgs args)
        {
            now.Loaded -= Loaded;
            if (ReferenceEquals(_onItsWay, now)) _onItsWay = null;
            LookSoon();
        }
        now.Loaded += Loaded;
    }

    private void Look()
    {
        if (_window.IsClosed) return;
        IReadOnlyList<TipPlace> places = _places();
        if (App.Tips.ShowingIn(_window) is { } showing)
        {
            _at ??= places.FirstOrDefault(place => place.Id == showing.Id);   // it came a moment ago
            TipPlace? now = _at is null ? null : places.FirstOrDefault(place => place.Id == _at.Id && ReferenceEquals(place.Control, _at.Control));
            if (now is not null && ReferenceEquals(now.Control, _onItsWay)) return;   // its Loaded looks again
            if (now is not { Stands: true }) App.Tips.Close(showing, TipWentBy.ItsPlaceWent);
        }
        else if (_isInFront)
        {
            if (DialogGate.IsOpen(_window.Content?.XamlRoot)) _ = LookWhenTheDialogHasGone();
            else _ = AskAsync();
        }
        Tip? shown = App.Tips.ShowingIn(_window);
        if (shown is null) _at = null;
        _screen.Show(shown, _at?.Control);   // one that follows another keeps its place
    }

    /// <summary>Asks for the tip due, one asking at a time, and looks once it has come.</summary>
    private async Task AskAsync()
    {
        if (_isAsking)
        {
            _askAgain = true;
            return;
        }
        _isAsking = true;
        _askAgain = false;
        bool came;
        try { came = await App.Tips.ShowWhatIsDueAsync(_window, Now); }
        finally { _isAsking = false; }
        if (_window.IsClosed) return;
        // A dialog that opened while the pages were read: the look waits for it to go.
        if (came || _askAgain || DialogGate.IsOpen(_window.Content?.XamlRoot)) LookSoon();
    }

    /// <summary>What a tip coming at this moment would have: nothing unless this window is still in front with no dialog up.</summary>
    private TipsWindowNow? Now()
    {
        if (_window.IsClosed || !_isInFront || DialogGate.IsOpen(_window.Content?.XamlRoot)) return null;
        return new TipsWindowNow(_places().Where(place => place.IsReady).Select(place => place.Id).ToList(), _workingFolder());
    }

    private async Task LookWhenTheDialogHasGone()
    {
        if (_waitsForADialog) return;
        _waitsForADialog = true;
        try { await DialogGate.WhenFreeAsync(() => _window.IsClosed ? null : _window.Content?.XamlRoot); }
        finally { _waitsForADialog = false; }
        LookSoon();
    }

    /// <summary>The TeachingTip for <paramref name="tip"/>, made and in the window's tree, where it takes no room.</summary>
    private TeachingTip Make(Tip tip)
    {
        var drawn = new TeachingTip
        {
            Title = tip.Title, Subtitle = tip.Text, IsLightDismissEnabled = false,
            Target = _at?.Control, PreferredPlacement = _at?.Placement ?? TeachingTipPlacementMode.Auto,
        };
        AutomationProperties.SetAutomationId(drawn, "tip-" + tip.Id);
        AutomationProperties.SetName(drawn, tip.Spoken);   // what WinUI has Narrator say as it opens
        if (tip.Button is { } button)
        {
            drawn.ActionButtonContent = button;
            drawn.ActionButtonClick += (_, _) => Press(tip);
        }
        drawn.Loaded += (_, _) =>
        {
            // Taken away before it was ever in the window: nothing to open.
            if (_screen.IsDrawn(drawn)) Open(drawn);
        };
        drawn.Unloaded += (_, _) =>
        {
            if (_screen.HasLeft(drawn)) LookSoon();
        };
        drawn.Closed += (_, args) =>
        {
            _root.Children.Remove(drawn);
            // Not taken away here, so the teacher closed it, or WinUI did as the control it points at went.
            if (!_screen.WentByItself(drawn)) return;
            bool byTheTeacher = args.Reason == TeachingTipCloseReason.CloseButton || ReferenceEquals(_closedByEscape, drawn);
            App.Tips.Close(tip, byTheTeacher ? TipWentBy.Closed : TipWentBy.ItsPlaceWent);
        };
        _root.Children.Add(drawn);
        return drawn;
    }

    /// <summary>Off the screen, whatever its animation is doing. Answers whether its Unloaded will tell.</summary>
    private bool TakeAway(TeachingTip drawn)
    {
        bool tells = drawn.IsLoaded;
        if (drawn.IsOpen) drawn.IsOpen = false;
        _root.Children.Remove(drawn);
        return tells;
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
            if (drawn.IsOpen) _closedByEscape = null;   // still opening, and WinUI kept it open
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
