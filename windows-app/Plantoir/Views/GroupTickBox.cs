using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace Plantoir.Views;

/// <summary>
/// The box of a unit or a folder in Publish Pages… and Hide Pages… (#900): a
/// three-state check box whose state is only ever SET, from
/// <c>PageTickTree</c>, and whose press runs that tree's rule.
/// </summary>
/// <remarks>
/// Every press, by the pointer, by the keyboard or by a screen reader, comes to
/// <c>OnToggle</c> once, before <c>Click</c> is raised. Replacing it means
/// WinUI's own off, on, mixed cycle never runs. Rejected: a <c>Click</c> handler
/// that puts the state right afterwards, since the cycle has by then changed the
/// box, and a screen reader has been told of a state the tree never gave it.
/// Microsoft's guidance for a check box over a group agrees: a person never sets
/// the indeterminate state directly.
/// </remarks>
internal sealed partial class GroupTickBox : CheckBox
{
    private readonly Action _press;

    public GroupTickBox(Action press)
    {
        _press = press;
        IsThreeState = true;
        // A derived control is not given the implicit style: ask for the check box's own.
        if (Application.Current.Resources.TryGetValue("DefaultCheckBoxStyle", out var found) && found is Style style)
            Style = style;
    }

    protected override void OnToggle() => _press();
}

/// <summary>
/// The chevron that opens and closes a group (#900): to the right while closed
/// and down while open, as Windows' tree view draws it. A screen reader hears
/// whether it is open. Not a stop for Tab, since Right and Left on the row do
/// the same, and pressing it leaves the keyboard where it was.
/// </summary>
internal sealed partial class GroupChevron : Button
{
    private readonly Action _press;
    private bool _open;

    public GroupChevron(Action press)
    {
        _press = press;
        Content = new FontIcon { Glyph = Glyphs.ChevronRight, FontSize = 10 };
        Width = 24;
        Height = 24;
        MinWidth = 0;
        MinHeight = 0;
        Padding = new Thickness(0);
        BorderThickness = new Thickness(0);
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        VerticalAlignment = VerticalAlignment.Center;
        IsTabStop = false;
        AllowFocusOnInteraction = false;
        if (Application.Current.Resources.TryGetValue("DefaultButtonStyle", out var found) && found is Style style)
            Style = style;
        Click += (_, _) => _press();
    }

    public bool IsOpen
    {
        get => _open;
        set
        {
            if (_open == value) return;
            _open = value;
            ((FontIcon)Content).Glyph = value ? Glyphs.ChevronDown : Glyphs.ChevronRight;
            FrameworkElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(
                ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, StateSaid(!value), StateSaid(value));
        }
    }

    /// <summary>A group's open or closed as UI Automation says it.</summary>
    internal static ExpandCollapseState StateSaid(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer : ButtonAutomationPeer, IExpandCollapseProvider
    {
        private readonly GroupChevron _chevron;

        public Peer(GroupChevron chevron) : base(chevron) => _chevron = chevron;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);

        public ExpandCollapseState ExpandCollapseState => StateSaid(_chevron.IsOpen);
        public void Expand() { if (!_chevron.IsOpen) _chevron._press(); }
        public void Collapse() { if (_chevron.IsOpen) _chevron._press(); }
    }
}
