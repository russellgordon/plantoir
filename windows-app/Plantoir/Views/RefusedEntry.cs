using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The one mark a box wears when what was typed in it is refused (#1154,
/// rulings 206 and 207; <c>shared-rules.json</c> →
/// <c>savingSettings.refusedEntry</c>): a red outline, a red exclamation mark
/// in a circle at its trailing end, and under it the sentence that says why,
/// in the same red with no sign of its own. This is the only place it is
/// drawn: a box is put in one of these, and told <see cref="Show"/>; a line
/// that says something failed asks for the circle alone (<see cref="Mark"/>,
/// rulings 222.8 and 282.2), through <see cref="StatusColour"/>.
/// </summary>
/// <remarks>
/// <para>The circle and the mark are the two glyphs WinUI's own InfoBar is
/// drawn with, in InfoBar's own two colours. They are laid over the box, so the box keeps its keyboard, its
/// states and its automation; its text is kept clear of them while they show,
/// and they stand before a control the box already has at its end (its ✕,
/// the steps of a number box).</para>
///
/// <para>Trouble that no change to the box would put right is not a refused
/// entry, and marks none.</para>
/// </remarks>
public sealed class RefusedEntry : Grid
{
    // ---- Stored properties -------------------------------------------------------------

    /// <summary>The solid circle and the exclamation mark, as WinUI's InfoBar has them.</summary>
    public const string CircleGlyph = "\uF136";
    public const string ExclamationGlyph = "\uF13C";

    private const double MarkSize = 16;
    private const double MarkGap = 6;

    /// <summary>The box: a TextBox, an AutoSuggestBox, a NumberBox or a PasswordBox.</summary>
    public Control Box { get; }

    /// <summary>Under the box, or wherever its maker puts it: null when several boxes share the place for sentences.</summary>
    public TextBlock? Sentence { get; }

    /// <summary>Why what is in the box is refused, or null.</summary>
    public string? Problem { get; private set; }

    private readonly Canvas _overTheBox;
    private readonly Border _outline;
    private readonly Grid _mark;
    private FrameworkElement? _border;
    private FrameworkElement? _content;
    private Control? _typedIn;
    private readonly RoomForTheMark _room = new(MarkSize + MarkGap);

    // ---- Initializer -------------------------------------------------------------------

    /// <param name="box">The box, not yet in any panel.</param>
    /// <param name="sentenceId">The sentence's automation id; null when the sentence is shown elsewhere.</param>
    public RefusedEntry(Control box, string? sentenceId)
    {
        Box = box;
        HorizontalAlignment = box.HorizontalAlignment;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(box);

        _outline = StatusColour.Wear(new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) }, StatusKind.Blocking);
        _mark = Mark(MarkSize, "refusedEntryMark");
        // A Canvas asks for no room, so the box is as big marked as not.
        _overTheBox = new Canvas { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Children = { _outline, _mark } };
        Children.Add(_overTheBox);

        if (sentenceId is not null)
        {
            Sentence = NewSentence(sentenceId);
            Sentence.Margin = new Thickness(0, 4, 0, 0);
            SetRow(Sentence, 2);
            Children.Add(Sentence);
        }

        // The parts of a box exist once it has been drawn, and move as it does.
        box.Loaded += (_, _) => Place();
        box.SizeChanged += (_, _) => Place();
        SizeChanged += (_, _) => Place();
    }

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>Marks the box while <paramref name="problem"/> says why what is in it is refused; null takes the mark away.</summary>
    public void Show(string? problem)
    {
        if (Problem == problem) return;
        Problem = problem;
        AutomationProperties.SetHelpText(Box, problem ?? "");
        TellTheBoxTypedIn();
        _overTheBox.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        Place();
        if (Sentence is not null) Say(Sentence, problem);
    }

    /// <summary>The mark itself: a filled red circle with an exclamation mark. A screen reader is given the words beside it, not the mark.</summary>
    public static Grid Mark(double size, string? automationId = null)
    {
        // InfoBar's pair, the one red (App.xaml) and its inverse in light and dark. In High
        // Contrast those two are one colour, and InfoBar's pair is not.
        const string circleColour = "InfoBarErrorSeverityIconBackground";
        const string exclamationColour = "InfoBarErrorSeverityIconForeground";
        var mark = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        mark.Children.Add(Glyph(CircleGlyph, circleColour, size));
        TextBlock exclamation = Glyph(ExclamationGlyph, exclamationColour, size);
        if (automationId is not null) AutomationProperties.SetAutomationId(exclamation, automationId);
        mark.Children.Add(exclamation);
        return mark;
    }

    /// <summary>Puts <paramref name="part"/> directly under the box, above the sentence that says why it is refused.</summary>
    public void PutUnderTheBox(FrameworkElement part)
    {
        SetRow(part, 1);
        // Before the sentence, so a screen reader and Tab meet it first too.
        Children.Insert(Sentence is null ? Children.Count : Children.IndexOf(Sentence), part);
    }

    /// <summary>A sentence under a marked box: red, with no sign. A screen reader hears it when it appears or changes.</summary>
    public static TextBlock NewSentence(string automationId)
    {
        var sentence = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        StatusColour.Wear(sentence, StatusKind.Blocking);
        AutomationProperties.SetAutomationId(sentence, automationId);
        AutomationProperties.SetLiveSetting(sentence, AutomationLiveSetting.Assertive);
        return sentence;
    }

    /// <summary>Shows the sentence, or puts it away when there is nothing to say.</summary>
    public static void Say(TextBlock sentence, string? words)
    {
        if (sentence.Text == (words ?? "")) return;
        sentence.Text = words ?? "";
        sentence.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
        if (words is null || !sentence.IsLoaded) return;
        FrameworkElementAutomationPeer.CreatePeerForElement(sentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    /// Lays the outline over the box's own border, which leaves out a header
    /// above it, and the mark at the end of the room its text has.
    /// </summary>
    private void Place()
    {
        FindTheParts();
        KeepTheTextClear();
        if (Problem is null) return;
        FrameworkElement border = _border ?? Box;
        if (border.ActualWidth <= 0 || border.ActualHeight <= 0) return;
        Windows.Foundation.Rect around = PlaceOf(border);
        Canvas.SetLeft(_outline, around.X);
        Canvas.SetTop(_outline, around.Y);
        _outline.Width = around.Width;
        _outline.Height = around.Height;
        double end = _content is { ActualWidth: > 0 } content ? PlaceOf(content).Right : around.Right;
        Canvas.SetLeft(_mark, Math.Max(around.X, Math.Min(end, around.Right) - MarkGap - MarkSize));
        Canvas.SetTop(_mark, around.Y + (around.Height - MarkSize) / 2);
    }

    private Windows.Foundation.Rect PlaceOf(FrameworkElement part) =>
        part.TransformToVisual(this).TransformBounds(new Windows.Foundation.Rect(0, 0, part.ActualWidth, part.ActualHeight));

    /// <summary>The parts of the box typed in, which an AutoSuggestBox and a NumberBox have inside them.</summary>
    private void FindTheParts()
    {
        if (_content is not null) return;
        Control? typedIn = (Box is TextBox or PasswordBox) ? Box : Part<TextBox>(Box, null);
        // Until they all exist nothing is touched: a box not yet on the screen
        // has not been given its standard spacing.
        if (typedIn is null || Part<FrameworkElement>(typedIn, "ContentElement") is not { } content) return;
        _typedIn = typedIn;
        _content = content;
        _border = Part<FrameworkElement>(typedIn, "BorderElement");
        _room.PartsWereFound(typedIn.Padding.Right);
        TellTheBoxTypedIn();
        // The ✕ coming and going takes room from the text, not from the box.
        content.SizeChanged += (_, _) => Place();
    }

    /// <summary>The box inside an AutoSuggestBox or a NumberBox is the one with the keyboard, and is not told what the outer one is.</summary>
    private void TellTheBoxTypedIn()
    {
        if (_typedIn is not null && _typedIn != Box) AutomationProperties.SetHelpText(_typedIn, Problem ?? "");
    }

    private void KeepTheTextClear()
    {
        if (_typedIn is null || _room.Wanted(isMarked: Problem is not null) is not { } room) return;
        Thickness wanted = _typedIn.Padding;
        if (wanted.Right == room) return;
        wanted.Right = room;
        _typedIn.Padding = wanted;
    }

    /// <summary>The first part of a drawn control of this kind, and of this name when one is given; null when there is none.</summary>
    internal static T? Part<T>(DependencyObject parent, string? name) where T : FrameworkElement
    {
        for (int at = 0; at < VisualTreeHelper.GetChildrenCount(parent); at++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, at);
            if (child is T part && (name is null || part.Name == name)) return part;
            if (Part<T>(child, name) is { } deeper) return deeper;
        }
        return null;
    }

    private static TextBlock Glyph(string glyph, string colour, double size)
    {
        var drawn = new TextBlock
        {
            Text = glyph,
            FontFamily = (FontFamily)Application.Current.Resources["SymbolThemeFontFamily"],
            FontSize = size,
            // Of its own size at every size of Windows' text, or the square it is drawn in would cut it off.
            IsTextScaleFactorEnabled = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        StatusColour.FollowTheTheme(drawn, () => drawn.Foreground = (Brush)Application.Current.Resources[colour]);
        // The sentence says it.
        AutomationProperties.SetAccessibilityView(drawn, AccessibilityView.Raw);
        return drawn;
    }

}
