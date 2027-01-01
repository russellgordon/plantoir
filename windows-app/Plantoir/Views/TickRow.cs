using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace Plantoir.Views;

/// <summary>
/// A list row with a box to tick (#777): to UI Automation the row itself is a
/// toggle, showing its box's state, so Narrator speaks a tick or its removal
/// when it happens, with the keyboard on the row. It looks and behaves as any
/// other <see cref="ListViewItem"/>.
/// </summary>
/// <remarks>
/// <para><b>Why the Toggle pattern.</b> The focus sits on the ROW when Space
/// ticks it (<see cref="TickTable.TickWithSpace"/>), so the box's own event
/// comes from an element Narrator is not on, and the row's <c>ItemStatus</c>
/// was heard on arrival and not on a change (Russell, 2026-11-12), and in
/// #1217's listens (to 2027-01-01) not on arrival either. Microsoft
/// Learn, "ListItem Control Type": "If the list item is checkable and the
/// action does not perform a selection state change, the Toggle control
/// pattern must be implemented", and with it the toggle state's
/// property-changed event. A live region or <c>RaiseNotificationEvent</c> is
/// for news no control's state carries; beside a toggle it would speak the
/// same change twice.</para>
///
/// <para>The list's own peer for an item asks this peer for its patterns
/// (WinUI's <c>ItemAutomationPeer.GetPatternCore</c>), so the toggle is on the
/// element Narrator meets.</para>
/// </remarks>
internal sealed partial class TickRow : ListViewItem
{
    private readonly CheckBox _box;

    public TickRow(CheckBox box)
    {
        _box = box;
        // An implicit style is not taken by a derived control: ask for the
        // ListViewItem's own, so the row looks exactly as it did.
        if (Application.Current.Resources.TryGetValue("DefaultListViewItemStyle", out var found) && found is Style style)
            Style = style;
        _told = StateSaid(box.IsChecked);
        box.Checked += (_, _) => TellOfTheChange();
        box.Unchecked += (_, _) => TellOfTheChange();
        // A unit's or a folder's box, with only some of its pages ticked (#900).
        box.Indeterminate += (_, _) => TellOfTheChange();
    }

    /// <summary>The box's state before its next change: a group's can go from any of the three to any other.</summary>
    private ToggleState _told;

    private Action? _press;
    private Action<bool>? _setOpen;
    private bool _open;

    /// <summary>
    /// Makes this the row of a unit or a folder (#900): what its box does when
    /// pressed, in place of flipping it, and what opens or closes it. To UI
    /// Automation the row then opens and closes as well.
    /// </summary>
    public void MakeAGroup(Action press, Action<bool> setOpen)
    {
        _press = press;
        _setOpen = setOpen;
    }

    /// <summary>Whether a group's rows are showing; a change is told to a screen reader.</summary>
    public bool IsOpen
    {
        get => _open;
        set
        {
            if (_open == value) return;
            _open = value;
            FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(
                ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, GroupChevron.StateSaid(!value), GroupChevron.StateSaid(value));
        }
    }

    /// <summary>Tells UI Automation, if anything is listening: with no screen reader there is no peer, and nothing happens.</summary>
    private void TellOfTheChange()
    {
        var before = _told;
        var now = StateSaid(_box.IsChecked);
        _told = now;
        FrameworkElementAutomationPeer.FromElement(this)?
            .RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, before, now);
    }

    /// <summary>A box's state as UI Automation says it.</summary>
    private static ToggleState StateSaid(bool? ticked) => ticked switch
    {
        true => ToggleState.On,
        false => ToggleState.Off,
        null => ToggleState.Indeterminate,
    };

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer : ListViewItemAutomationPeer, IToggleProvider, IExpandCollapseProvider
    {
        private readonly TickRow _row;

        public Peer(TickRow row) : base(row) => _row = row;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse && _row._setOpen is not null ? this :
            patternInterface == PatternInterface.Toggle ? this : base.GetPatternCore(patternInterface);

        public ToggleState ToggleState => StateSaid(_row._box.IsChecked);

        /// <summary>A tick asked for by a screen reader: the same change Space makes.</summary>
        public void Toggle()
        {
            if (_row._press is { } press) press();
            else _row._box.IsChecked = _row._box.IsChecked != true;
        }

        public ExpandCollapseState ExpandCollapseState => GroupChevron.StateSaid(_row.IsOpen);
        public void Expand() { if (!_row.IsOpen) _row._setOpen?.Invoke(true); }
        public void Collapse() { if (_row.IsOpen) _row._setOpen?.Invoke(false); }
    }
}
