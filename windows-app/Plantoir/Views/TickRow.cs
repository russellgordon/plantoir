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
/// was heard on arrival and not on a change (Russell, 2026-11-12). Microsoft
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
        box.Checked += (_, _) => TellOfTheChange(ToggleState.Off, ToggleState.On);
        box.Unchecked += (_, _) => TellOfTheChange(ToggleState.On, ToggleState.Off);
    }

    /// <summary>Tells UI Automation, if anything is listening: with no screen reader there is no peer, and nothing happens.</summary>
    private void TellOfTheChange(ToggleState before, ToggleState now) =>
        FrameworkElementAutomationPeer.FromElement(this)?
            .RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, before, now);

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer : ListViewItemAutomationPeer, IToggleProvider
    {
        private readonly TickRow _row;

        public Peer(TickRow row) : base(row) => _row = row;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Toggle ? this : base.GetPatternCore(patternInterface);

        public ToggleState ToggleState => _row._box.IsChecked == true ? ToggleState.On : ToggleState.Off;

        /// <summary>A tick asked for by a screen reader: the same change Space makes.</summary>
        public void Toggle() => _row._box.IsChecked = _row._box.IsChecked != true;
    }
}
