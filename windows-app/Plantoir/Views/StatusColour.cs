using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Plantoir.Views;

/// <summary>What a sentence about trouble is: one the teacher can go past, or one that stops them.</summary>
public enum StatusKind
{
    /// <summary>Orange: a caution the teacher can go past.</summary>
    Warning,

    /// <summary>Red: a problem that stops the teacher going ahead, or something that failed.</summary>
    Blocking,
}

/// <summary>
/// The one orange and the one red (#1029, the mac's <c>StatusColour</c>, #994).
/// Red blocks, orange warns (Russell, 2026-11-18). A caution always carries its
/// triangle. A problem that stops carries the red circle: beside a row of a list,
/// on a status line, and before a line that says something failed in a sheet
/// still being filled in (ruling 282.2; <c>shared-rules.json</c> →
/// <c>savingSettings.refusedEntry.notMarked</c>). What a box refuses has it in the
/// box, and none before its sentence (<see cref="RefusedEntry"/>).
///
/// <para>The values are App.xaml's, for light and dark, and the system's own
/// text colour in a contrast theme. No view names a system caution or critical
/// brush of its own, and each goes through <see cref="Wear"/>, which colours it
/// again when the PC changes between light and dark: <c>StatusColourTests</c>.</para>
/// </summary>
public static class StatusColour
{
    // ---- Stored properties -------------------------------------------------------------

    public const string WarningKey = "StatusWarningBrush";
    public const string BlockingKey = "StatusBlockingBrush";

    private const double MarkSize = 14;

    /// <summary>The circle above a title that fills a tab or a window (page thirty-seven, drawing 3b).</summary>
    private const double MarkAboveATitleSize = 40;

    /// <summary>The size of an InfoBar's sign (WinUI's <c>InfoBarIconFontSize</c>).</summary>
    private const double BarSignSize = 16;

    /// <summary>What an element wears now, kept on the element: null until the first time, which is when it begins to follow the theme.</summary>
    private static readonly DependencyProperty WornProperty = DependencyProperty.RegisterAttached(
        "Worn", typeof(string), typeof(StatusColour), new PropertyMetadata(null));

    private const string Nothing = "nothing";
    private const string WhyItWaits = "why it waits";
    private const string ItFailed = "it failed";
    private const string WarningOnARow = "warning on a row";
    private const string BlockingOnARow = "blocking on a row";

    // ---- Functions ---------------------------------------------------------------------

    private static Brush Blocking() => (Brush)Application.Current.Resources[BlockingKey];

    private static Brush Warning() => (Brush)Application.Current.Resources[WarningKey];

    /// <summary>
    /// Colours <paramref name="element"/> (a line's or a sign's text, a border's
    /// edge) and keeps it right as the PC changes between light and dark. Gives
    /// it back, so that it can be made and coloured in one line.
    /// </summary>
    public static T Wear<T>(T element, StatusKind kind) where T : FrameworkElement
    {
        Wear(element, kind.ToString());
        return element;
    }

    /// <summary>
    /// Draws now, whenever the theme of <paramref name="element"/> changes, and
    /// when it comes back on screen, since it may have changed in between.
    /// </summary>
    public static void FollowTheTheme(FrameworkElement element, Action draw)
    {
        element.ActualThemeChanged += (_, _) => draw();
        element.Loaded += (_, _) => draw();
        draw();
    }

    private static void Wear(FrameworkElement element, string worn)
    {
        bool follows = element.GetValue(WornProperty) is string;
        element.SetValue(WornProperty, worn);
        if (follows) Draw(element);
        else FollowTheTheme(element, () => Draw(element));
    }

    private static void Draw(FrameworkElement element)
    {
        string? worn = element.GetValue(WornProperty) as string;
        if (worn is null or Nothing) return;
        if (worn is WarningOnARow or BlockingOnARow && new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast)
        {
            element.ClearValue(IconElement.ForegroundProperty);
            return;
        }
        if (worn is WhyItWaits && element is TextBlock quiet)
        {
            quiet.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            return;
        }
        Brush colour = worn is nameof(StatusKind.Blocking) or BlockingOnARow or ItFailed ? Blocking() : Warning();
        if (element is TextBlock line) line.Foreground = colour;
        else if (element is IconElement sign) sign.Foreground = colour;
        else if (element is Border border) border.BorderBrush = colour;
        else throw new ArgumentException($"{element.GetType().Name} has no colour to wear");
    }

    /// <summary>
    /// Puts <paramref name="words"/> in <paramref name="line"/>: a caution in
    /// orange after its triangle, a problem that stops in red, and with no
    /// <paramref name="kind"/> as the line would be anyway. A screen reader is
    /// given the words alone.
    /// </summary>
    public static void Say(TextBlock line, string words, StatusKind? kind)
    {
        line.Text = words;
        line.ClearValue(AutomationProperties.NameProperty);
        if (kind is null) line.ClearValue(TextBlock.ForegroundProperty);
        Wear(line, kind?.ToString() ?? Nothing);
        if (kind != StatusKind.Warning || words.Length == 0) return;
        // One text, so the words wrap under the triangle as a sentence does.
        line.Inlines.Clear();
        line.Inlines.Add(new Run { Text = Glyphs.Warning, FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"] });
        line.Inlines.Add(new Run { Text = "  " + words });
        AutomationProperties.SetName(line, words);
    }

    /// <summary>The same, put away while there is nothing to say.</summary>
    public static void SayOrHide(TextBlock line, string? words, StatusKind kind)
    {
        Say(line, words ?? "", kind);
        line.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Puts <paramref name="words"/> in <paramref name="line"/> as the line that
    /// only says why the button is greyed: the grey of the quiet text beside it,
    /// with no sign, since nothing is wrong (ruling 281.3; <c>shared-rules.json</c>
    /// → <c>savingSettings.refusedEntry.waitingLine</c>).
    /// </summary>
    public static void SayWhyItWaits(TextBlock line, string words)
    {
        line.Text = words;
        line.ClearValue(AutomationProperties.NameProperty);
        Wear(line, WhyItWaits);
    }

    /// <summary>
    /// A note in the quiet grey a waiting line is in too, so that the two match
    /// where they stand together (Import Courses for Reference, ruling 284).
    /// </summary>
    public static TextBlock WearQuietly(TextBlock note)
    {
        Wear(note, WhyItWaits);
        return note;
    }

    /// <summary>
    /// Puts <paramref name="words"/> in <paramref name="line"/> as what failed:
    /// in red, after the circle that <see cref="WithItsMarkWhenItFailed"/> put
    /// before the line (ruling 282.2).
    /// </summary>
    public static void SayItFailed(TextBlock line, string words)
    {
        line.Text = words;
        line.ClearValue(AutomationProperties.NameProperty);
        WearThatItFailed(line);
    }

    /// <summary>The same, for a line that is given its words another way.</summary>
    public static void WearThatItFailed(TextBlock line) => Wear(line, ItFailed);

    /// <summary>
    /// For a line that says what failed at one time and something else at
    /// another: the circle is before it only while it says what failed, and
    /// otherwise takes no room. <paramref name="line"/> is not yet in any panel.
    /// </summary>
    public static Grid WithItsMarkWhenItFailed(TextBlock line)
    {
        Grid row = WithItsMark(line);
        var mark = (FrameworkElement)row.Children[0];
        // The gap goes with the circle.
        row.ColumnSpacing = 0;
        mark.Margin = new Thickness(0, 2, 8, 0);
        void ShowOrHide() => mark.Visibility = line.GetValue(WornProperty) is ItFailed ? Visibility.Visible : Visibility.Collapsed;
        line.RegisterPropertyChangedCallback(WornProperty, (_, _) => ShowOrHide());
        ShowOrHide();
        return row;
    }

    /// <summary>
    /// A problem beside a row of a list, on a status line, or in a sheet where
    /// something failed: the red circle before <paramref name="line"/>, there
    /// exactly while the line is. <paramref name="line"/> is not yet in any panel.
    /// </summary>
    public static Grid WithItsMark(TextBlock line)
    {
        var row = new Grid();
        row.Children.Add(line);
        PutItsMarkBefore(row, line);
        return row;
    }

    /// <summary>
    /// The same for a line already on a page: <paramref name="row"/> is the
    /// grid it stands in alone. The caller names the grid, because
    /// <paramref name="line"/>'s own <c>Parent</c> is null until the page is on
    /// screen, and this is called as the page is made.
    /// </summary>
    public static void PutItsMarkBefore(Grid row, TextBlock line)
    {
        row.ColumnSpacing = 8;
        row.HorizontalAlignment = line.HorizontalAlignment;
        row.Visibility = line.Visibility;
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid mark = RefusedEntry.Mark(MarkSize, "lineMark");
        mark.VerticalAlignment = VerticalAlignment.Top;
        mark.Margin = new Thickness(0, 2, 0, 0);
        Grid.SetColumn(line, 1);
        row.Children.Insert(0, mark);
        line.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => row.Visibility = line.Visibility);
    }

    /// <summary>
    /// The red circle above the title of a message that says a whole part of
    /// Plantoir cannot be shown: Unit Plans, The Map and Help (ruling 288.5;
    /// <c>shared-rules.json</c> → <c>problemMarks.kinds</c>). The same mark as
    /// everywhere else, larger, and not read by a screen reader.
    /// </summary>
    public static Grid MarkAboveATitle()
    {
        Grid mark = RefusedEntry.Mark(MarkAboveATitleSize, "cannotBeShownMark");
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        return mark;
    }

    /// <summary>
    /// A sign on a row that can be selected: a warning's triangle, or the red
    /// circle. In a contrast theme it keeps the row's own text colour, which
    /// changes as the row is selected, so there the shape alone tells the two
    /// apart: the sign is one shape in one colour.
    /// </summary>
    public static void WearOnARow(IconElement sign, StatusKind kind) =>
        Wear(sign, kind == StatusKind.Blocking ? BlockingOnARow : WarningOnARow);

    /// <summary>
    /// A bar across the window wears the same two signs as everything else
    /// (ruling 257.4): the triangle while it warns, the red circle with an
    /// exclamation mark while it says what stops the teacher, and otherwise
    /// InfoBar's own. The sign follows the bar's <c>Severity</c>. Every InfoBar
    /// that can warn or stop is given to this once, as it is made.
    /// </summary>
    public static void WearItsSign(InfoBar bar)
    {
        bar.TemplateSettings.RegisterPropertyChangedCallback(InfoBarTemplateSettings.IconElementProperty, (_, _) => KeepItsPictureFromScreenReaders(bar));
        bar.RegisterPropertyChangedCallback(InfoBar.SeverityProperty, (_, _) => DrawItsSign(bar));
        FollowTheTheme(bar, () => DrawItsSign(bar));
    }

    private static void DrawItsSign(InfoBar bar)
    {
        if (bar.Severity == InfoBarSeverity.Warning) bar.IconSource = Triangle();
        else if (bar.Severity == InfoBarSeverity.Error) bar.IconSource = RedCircle();
        else bar.IconSource = null;
    }

    /// <summary>
    /// A screen reader is given the bar's words, not its sign. WinUI hides a
    /// glyph itself, but a <see cref="BitmapIcon"/> holds an <see cref="Image"/>
    /// that it does not hide, and that is there once the icon has a size. Asked
    /// for each icon, since an InfoBar makes a new one whenever it likes.
    /// </summary>
    private static void KeepItsPictureFromScreenReaders(InfoBar bar)
    {
        if (bar.TemplateSettings.IconElement is not BitmapIcon icon) return;
        icon.SizeChanged += (_, _) => HidePictures(icon);
    }

    private static void HidePictures(DependencyObject parent)
    {
        for (int at = 0; at < VisualTreeHelper.GetChildrenCount(parent); at++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, at);
            if (child is Image picture) AutomationProperties.SetAccessibilityView(picture, AccessibilityView.Raw);
            else HidePictures(child);
        }
    }

    // The brushes are InfoBar's own pair, as the red circle beside a box has:
    // App.xaml's orange and red, and the system's colours in a contrast theme.
    private static IconSource Triangle() => new FontIconSource
    {
        Glyph = Glyphs.Warning,
        FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"],
        FontSize = BarSignSize,
        Foreground = (Brush)Application.Current.Resources["InfoBarWarningSeverityIconBackground"],
    };

    /// <summary>
    /// <see cref="RefusedEntry.Mark"/> as one picture, because an InfoBar takes a
    /// sign of one colour: the exclamation mark is cut out of the circle, and
    /// the bar shows through it. Its proportions are measured from a picture of
    /// that mark. Only the picture's shape is used; the colour is the brush's.
    /// </summary>
    /// <remarks>
    /// Not a <c>PathIconSource</c>, whose shape can belong to one icon only: an
    /// InfoBar makes an icon as its sign is set and another as it is first drawn,
    /// and the second one throws, so no section could be opened
    /// (microsoft-ui-xaml #827).
    /// </remarks>
    private static IconSource RedCircle() => new BitmapIconSource
    {
        UriSource = new Uri("ms-appx:///Assets/BarRedCircle.png"),
        ShowAsMonochrome = true,
        Foreground = (Brush)Application.Current.Resources["InfoBarErrorSeverityIconBackground"],
    };
}
