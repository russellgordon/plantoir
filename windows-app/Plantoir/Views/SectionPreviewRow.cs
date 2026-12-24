using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Windows.UI.Text;

namespace Plantoir.Views;

/// <summary>
/// A small preview of every section's website, side by side (#986;
/// <c>shared-rules.json</c> → <c>sectionPreviewLook.row</c>). Each is a button
/// that chooses its section, as the "Settings for" combo box does. When they
/// do not all fit, the row scrolls sideways by itself.
/// </summary>
internal sealed class SectionPreviewRow
{
    /// <summary>How much of what is in view one turn of the wheel moves a page in WinUI, as measured beside the row.</summary>
    private const double PartOfTheViewPerTurn = 0.15;

    private readonly ScrollViewer _scroller;
    private readonly List<SectionPreviewButton> _previews = new();
    private readonly ScrollViewer _page;
    /// <summary>Where the page is on its way to, while it moves: a second turn goes on from there.</summary>
    private double? _pageIsGoingTo;
    private bool _hasBeenLaidOut;

    public SectionPreviewRow(IReadOnlyList<int> sections, Action<int> choose, ScrollViewer page)
    {
        _page = page;
        // Room below for the scroll bar, which is drawn over the content. The
        // background is what makes the gaps feel the wheel.
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, Padding = new Thickness(0, 0, 0, 14),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        row.PointerWheelChanged += GiveThePageItsWheel;
        foreach (int section in sections)
        {
            var preview = new SectionPreviewButton(section, choose);
            _previews.Add(preview);
            row.Children.Add(preview);
        }
        _scroller = new ScrollViewer
        {
            Content = row,
            // The likenesses, not the room for the frame round them, line up with the heading.
            Margin = new Thickness(-5, 0, 0, 0),
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        AutomationProperties.SetAutomationId(_scroller, "sectionPreviews");
        // The page outlives the row, which is made anew whenever the form is.
        _scroller.Loaded += (_, _) => { _page.ViewChanged -= PageMoved; _page.ViewChanged += PageMoved; };
        _scroller.Unloaded += (_, _) =>
        {
            // WinUI can raise a late Unloaded for a view still on screen.
            if (_scroller.IsLoaded) return;
            _page.ViewChanged -= PageMoved;
            _pageIsGoingTo = null;
        };
        _scroller.SizeChanged += (_, _) =>
        {
            if (_hasBeenLaidOut) return;
            _hasBeenLaidOut = true;
            BringTheChosenIntoView();
        };
    }

    public FrameworkElement Root => _scroller;

    /// <summary>
    /// A scroller that can move only sideways takes a plain turn of the wheel
    /// too, and the page would stop with the pointer over the row. So a plain
    /// turn moves the page, before the row's scroller sees it; a sideways
    /// wheel and Shift with the wheel are the row's.
    /// </summary>
    private void GiveThePageItsWheel(object sender, PointerRoutedEventArgs args)
    {
        PointerPointProperties wheel = args.GetCurrentPoint(null).Properties;
        if (wheel.IsHorizontalMouseWheel || args.KeyModifiers != Windows.System.VirtualKeyModifiers.None) return;
        args.Handled = true;
        double from = _pageIsGoingTo ?? _page.VerticalOffset;
        double to = Math.Clamp(from - wheel.MouseWheelDelta / 120.0 * PartOfTheViewPerTurn * _page.ViewportHeight, 0, _page.ScrollableHeight);
        if (to == from) return;
        _pageIsGoingTo = to;
        if (!_page.ChangeView(null, to, null)) _pageIsGoingTo = null;
    }

    private void PageMoved(object? sender, ScrollViewerViewChangedEventArgs args)
    {
        if (!args.IsIntermediate) _pageIsGoingTo = null;
    }

    /// <summary>Draws each section's look; one that has not changed is left as it is.</summary>
    public void Show(Func<int, SectionPreviewLook> lookOf)
    {
        foreach (SectionPreviewButton preview in _previews) preview.Show(lookOf(preview.Section));
    }

    public void MarkChosen(int section)
    {
        foreach (SectionPreviewButton preview in _previews) preview.IsChosen = preview.Section == section;
        BringTheChosenIntoView();
    }

    /// <summary>Moves the row, and only the row, as far as it must.</summary>
    private void BringTheChosenIntoView()
    {
        if (_scroller.ViewportWidth <= 0 || _previews.FirstOrDefault(p => p.IsChosen) is not { } chosen) return;
        double left = chosen.ActualOffset.X;
        double right = left + chosen.ActualWidth;
        double offset = _scroller.HorizontalOffset;
        if (left < offset) offset = left;
        else if (right > offset + _scroller.ViewportWidth) offset = right - _scroller.ViewportWidth;
        else return;
        _scroller.ChangeView(offset, null, null, disableAnimation: true);
    }
}

/// <summary>
/// One section's preview with its name under it: a button Narrator calls
/// "Section 2", and says is selected when it is the chosen one, which a plain
/// button cannot say.
/// </summary>
internal sealed partial class SectionPreviewButton : Button
{
    private readonly Action<int> _choose;
    private readonly Border _likeness = new() { Margin = new Thickness(3) };
    private readonly Border _frame;
    private readonly Border _nameBack;
    private readonly TextBlock _name;
    private SectionPreviewLook? _shown;
    private bool _isChosen;

    public SectionPreviewButton(int section, Action<int> choose)
    {
        Section = section;
        _choose = choose;
        string name = CourseSettingsWording.SectionName(section);
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetAutomationId(this, $"sectionPreview-section{section}");
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        BorderThickness = new Thickness(0);
        Padding = new Thickness(2);

        var outline = new Border
        {
            Margin = new Thickness(3),
            CornerRadius = new CornerRadius(SectionPreviewThumbnail.Corner),
            BorderThickness = new Thickness(1),
            BorderBrush = Resource("ControlStrokeColorDefaultBrush"),
        };
        _frame = new Border
        {
            CornerRadius = new CornerRadius(SectionPreviewThumbnail.Corner + 3),
            BorderThickness = new Thickness(3),
            BorderBrush = Resource("AccentFillColorDefaultBrush"),
        };
        var picture = new Grid();
        picture.Children.Add(_likeness);
        picture.Children.Add(outline);
        picture.Children.Add(_frame);

        _name = new TextBlock { Text = name };
        AutomationProperties.SetAccessibilityView(_name, AccessibilityView.Raw);
        _nameBack = new Border
        {
            Child = _name,
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(11, 1, 11, 2),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var content = new StackPanel { Spacing = 5 };
        content.Children.Add(picture);
        content.Children.Add(_nameBack);
        Content = content;
        DrawTheMark();
        Click += (_, _) => _choose(Section);
    }

    public int Section { get; }

    public bool IsChosen
    {
        get => _isChosen;
        set
        {
            if (_isChosen == value) return;
            _isChosen = value;
            DrawTheMark();
            if (FrameworkElementAutomationPeer.FromElement(this) is not { } peer) return;
            peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !value, value);
            if (value) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
        }
    }

    public void Show(SectionPreviewLook look)
    {
        if (look == _shown) return;
        _shown = look;
        _likeness.Child = SectionPreviewThumbnail.Draw(look);
    }

    private void DrawTheMark()
    {
        _frame.Visibility = _isChosen ? Visibility.Visible : Visibility.Collapsed;
        _nameBack.Background = _isChosen ? Resource("AccentFillColorDefaultBrush") : null;
        _name.Foreground = Resource(_isChosen ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush");
        _name.FontWeight = _isChosen ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed partial class Peer : ButtonAutomationPeer, ISelectionItemProvider
    {
        private readonly SectionPreviewButton _preview;

        public Peer(SectionPreviewButton preview) : base(preview) => _preview = preview;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.SelectionItem ? this : base.GetPatternCore(patternInterface);

        public bool IsSelected => _preview.IsChosen;
        public IRawElementProviderSimple? SelectionContainer => null;
        public void Select() => _preview._choose(_preview.Section);
        public void AddToSelection() => Select();
        public void RemoveFromSelection() { }   // one section is always chosen
    }
}

/// <summary>
/// A small likeness of the top-left corner of one section's website (#986): a
/// picture drawn from a value. It keeps the scheme's light colours in the dark
/// theme and under a contrast theme, as a photograph would, and its words are
/// sizes of a drawing, so they do not follow the text size; the section's name
/// under it does.
/// </summary>
internal static class SectionPreviewThumbnail
{
    /// <summary>The words run past the right edge, as they do in the corner of a page.</summary>
    public const double Width = 283, Height = 150, Corner = 7;
    private const double SidebarWidth = 88, PageWidth = 300;

    public static FrameworkElement Draw(SectionPreviewLook look)
    {
        var text = new SolidColorBrush(FormBuilders.ColorFromCss(look.Text));
        var link = new SolidColorBrush(FormBuilders.ColorFromCss(look.Link));
        FontFamily header = FormBuilders.BundledFontFamily(look.HeaderFont);
        FontFamily body = FormBuilders.BundledFontFamily(look.BodyFont);

        TextBlock Words(string words, FontFamily font, double size, Brush colour, bool bold = false)
        {
            var block = new TextBlock
            {
                Text = words, FontFamily = font, FontSize = size, Foreground = colour,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                IsTextScaleFactorEnabled = false, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            AutomationProperties.SetAccessibilityView(block, AccessibilityView.Raw);
            return block;
        }

        TextBlock Line(string words, string linked)
        {
            TextBlock block = Words("", body, 11, text);
            block.TextWrapping = TextWrapping.Wrap;
            int at = words.IndexOf(linked, StringComparison.Ordinal);
            block.Inlines.Clear();
            block.Inlines.Add(new Run { Text = words[..at] });
            block.Inlines.Add(new Run { Text = linked, Foreground = link, TextDecorations = TextDecorations.Underline });
            block.Inlines.Add(new Run { Text = words[(at + linked.Length)..] });
            return block;
        }

        var sidebar = new StackPanel { Width = SidebarWidth, Spacing = 5 };
        // A long title is drawn smaller, down to three quarters, then cut.
        TextBlock siteTitle = Words(look.SiteTitle, header, 12, link, bold: true);
        siteTitle.MaxWidth = SidebarWidth / 0.75;
        sidebar.Children.Add(new Viewbox { Child = siteTitle, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        TextBlock search = Words(CourseSettingsWording.SectionPreviewSearch, body, 10, text);
        search.Opacity = 0.75;
        sidebar.Children.Add(new Border
        {
            Child = search, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Padding = new Thickness(5, 0, 5, 1),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(51, 0, 0, 0)),
        });
        foreach (string name in look.Noun == ClassNoun.Meeting ? CourseSettingsWording.SectionPreviewSidebarForAMeeting : CourseSettingsWording.SectionPreviewSidebar)
            sidebar.Children.Add(Words(name, body, 10, text));

        var page = new StackPanel { Width = PageWidth, Spacing = 7 };
        TextBlock title = Words(look.PageTitle, header, 17, text, bold: true);
        title.TextWrapping = TextWrapping.Wrap;
        page.Children.Add(title);
        page.Children.Add(Line(ClassPageSchemes.Say(look.Noun, CourseSettingsWording.SectionPreviewWelcome, CourseSettingsWording.SectionPreviewWelcomeForAMeeting),
                               ClassPageSchemes.Say(look.Noun, CourseSettingsWording.SectionPreviewWelcomeLink, CourseSettingsWording.SectionPreviewWelcomeLinkForAMeeting)));
        page.Children.Add(Line(CourseSettingsWording.SectionPreviewStart(look.UnitWord), CourseSettingsWording.SectionPreviewStartLink(look.UnitWord)));

        // On a canvas, so that what is past the edge is drawn and then cut there.
        var corner = new Canvas { Width = Width, Height = Height, Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, Width, Height) } };
        Canvas.SetLeft(sidebar, 11);
        Canvas.SetTop(sidebar, 13);
        Canvas.SetLeft(page, 11 + SidebarWidth + 12);
        Canvas.SetTop(page, 13);
        corner.Children.Add(sidebar);
        corner.Children.Add(page);
        return new Border
        {
            Child = corner, Width = Width, Height = Height, CornerRadius = new CornerRadius(Corner),
            Background = new SolidColorBrush(FormBuilders.ColorFromCss(look.Background)),
            HighContrastAdjustment = ElementHighContrastAdjustment.None,
        };
    }
}
