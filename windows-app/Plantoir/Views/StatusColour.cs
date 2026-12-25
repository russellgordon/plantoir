using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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
/// triangle. A problem that stops carries the red circle beside a row of a list
/// and on a status line, and no sign in a sheet still being filled in
/// (<c>shared-rules.json</c> → <c>savingSettings.refusedEntry.notMarked</c>).
///
/// <para>The values are App.xaml's, for light and dark, and the system's own
/// text colour in a contrast theme. No view names a system caution or critical
/// brush of its own: <c>StatusColourTests</c>.</para>
/// </summary>
public static class StatusColour
{
    // ---- Stored properties -------------------------------------------------------------

    public const string WarningKey = "StatusWarningBrush";
    public const string BlockingKey = "StatusBlockingBrush";

    private const double MarkSize = 14;

    // ---- Functions ---------------------------------------------------------------------

    public static Brush Warning() => (Brush)Application.Current.Resources[WarningKey];

    public static Brush Blocking() => (Brush)Application.Current.Resources[BlockingKey];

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
        else line.Foreground = kind == StatusKind.Warning ? Warning() : Blocking();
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
    /// A problem beside a row of a list or on a status line: the red circle
    /// before <paramref name="line"/>, there exactly while the line is.
    /// <paramref name="line"/> is not yet in any panel.
    /// </summary>
    public static Grid WithItsMark(TextBlock line)
    {
        var row = new Grid { ColumnSpacing = 8, HorizontalAlignment = line.HorizontalAlignment };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var place = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        Grid.SetColumn(line, 1);
        row.Children.Add(place);
        row.Children.Add(line);
        // Made afresh each time, so it is in the colours of the theme it is shown in.
        void Draw()
        {
            row.Visibility = line.Visibility;
            place.Children.Clear();
            place.Children.Add(RefusedEntry.Mark(MarkSize));
        }
        line.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Draw());
        row.ActualThemeChanged += (_, _) => Draw();
        Draw();
        return row;
    }

    /// <summary>The same for a line a page's own XAML holds: the row takes the line's place.</summary>
    public static void PutItsMarkBefore(TextBlock line)
    {
        var panel = (Panel)line.Parent;
        int at = panel.Children.IndexOf(line);
        panel.Children.RemoveAt(at);
        panel.Children.Insert(at, WithItsMark(line));
    }

    /// <summary>
    /// A warning's triangle on a row that can be selected. In a contrast theme
    /// it keeps the row's own text colour, which changes as the row is selected.
    /// </summary>
    public static void WearOnARow(IconElement triangle)
    {
        if (new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast) triangle.ClearValue(IconElement.ForegroundProperty);
        else triangle.Foreground = Warning();
    }
}
