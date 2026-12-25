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
            double most = PlanTableLayout.LeftToScroll(root.Size.Height, taken);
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
        dialog.Opened += (_, _) => { if (dialog.XamlRoot is { } root) { root.Changed += refit; Fit(); } };
        // A body made while the dialog is already up has missed its opening.
        if (dialog.IsLoaded && dialog.XamlRoot is { } shownIn) shownIn.Changed += refit;
        dialog.Closed += (_, _) => { if (dialog.XamlRoot is { } root) root.Changed -= refit; };
    }
}
