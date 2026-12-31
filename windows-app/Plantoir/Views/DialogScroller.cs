using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;

namespace Plantoir.Views;

/// <summary>
/// A <c>ContentDialog</c> does not scroll: content taller than it is cut off,
/// where no scroll bar can reach it (documentation/12-windows-app.md, "Height:
/// what fits the window"). A dialog whose words are long puts them in one
/// scroller, and this gives that scroller what the window leaves once
/// everything else in the dialog is shown whole.
/// </summary>
internal static class DialogScroller
{
    /// <summary>The template's own lines: the border above and below, and the one over the buttons.</summary>
    private const double Lines = 3;

    /// <summary>
    /// The dialog's title, padding, lines and buttons as they are laid out now.
    /// Counted, not assumed: beside a Help button (#886) "Remember These Dates"
    /// takes two lines, and what that adds was cut off the end of the plan.
    /// </summary>
    private static double TitleAndButtons(ContentDialog dialog)
    {
        double title = DialogButtons.TemplatePart(dialog, "Title")?.DesiredSize.Height ?? 0;
        double buttons = DialogButtons.TemplatePart(dialog, "CommandSpace")?.DesiredSize.Height ?? 0;
        return title + buttons + 2 * PageTableLayout.DialogPadding + Lines;
    }

    /// <summary>
    /// Sizes <paramref name="scrolled"/>, a child of <paramref name="body"/>,
    /// as the dialog is laid out, as anything beside it changes height, and as
    /// the window changes size while the dialog is up.
    /// </summary>
    /// <param name="mostTall">The most the scroller may be even when the window leaves more, asked at each fit; null for no such limit.</param>
    public static void KeepTheRestOnScreen(ContentDialog dialog, StackPanel body, ScrollViewer scrolled, Func<double>? mostTall = null)
    {
        void Fit()
        {
            if (dialog.XamlRoot is not { Size.Height: > 0 } root) return;
            double taken = 0;
            foreach (UIElement part in body.Children)
            {
                if (ReferenceEquals(part, scrolled) || part.Visibility == Visibility.Collapsed) continue;
                taken += part.DesiredSize.Height + body.Spacing;
            }
            double most = PlanTableLayout.LeftToScroll(root.Size.Height, taken, TitleAndButtons(dialog));
            if (mostTall is not null) most = Math.Min(most, mostTall());
            if (scrolled.MaxHeight != most) scrolled.MaxHeight = most;
        }

        // Each part's own change as well as the whole's: a part that grows by
        // what the scroller gives up leaves the whole the same size.
        body.Loaded += (_, _) => Fit();
        body.SizeChanged += (_, _) => Fit();
        foreach (UIElement part in body.Children)
            if (part is FrameworkElement element && !ReferenceEquals(element, scrolled)) element.SizeChanged += (_, _) => Fit();

        Windows.Foundation.TypedEventHandler<XamlRoot, XamlRootChangedEventArgs> refit = (_, _) => Fit();
        // The title and the buttons too: their labels change, and wrap, while it is up.
        SizeChangedEventHandler outsideTheBody = (_, _) => Fit();
        var outside = new List<FrameworkElement>();
        void FollowTheTitleAndTheButtons()
        {
            foreach (string name in new[] { "Title", "CommandSpace" })
            {
                if (DialogButtons.TemplatePart(dialog, name) is not { } part) continue;
                part.SizeChanged += outsideTheBody;
                outside.Add(part);
            }
        }
        dialog.Opened += (_, _) => { if (dialog.XamlRoot is { } root) { root.Changed += refit; FollowTheTitleAndTheButtons(); Fit(); } };
        // A body made while the dialog is already up has missed its opening.
        if (dialog.IsLoaded && dialog.XamlRoot is { } shownIn) { shownIn.Changed += refit; FollowTheTitleAndTheButtons(); }
        dialog.Closed += (_, _) =>
        {
            if (dialog.XamlRoot is { } root) root.Changed -= refit;
            foreach (FrameworkElement part in outside) part.SizeChanged -= outsideTheBody;
            outside.Clear();
        };
    }
}
