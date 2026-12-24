using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Windows.Foundation;

namespace Plantoir.Views;

/// <summary>
/// A row of controls that goes on to more lines when a narrow window or
/// Windows' larger text leaves too little room for one (#838): WinUI ships no
/// panel that does, and a horizontal StackPanel or an Auto column lets what
/// does not fit run out of the window. Where each control goes is Core's
/// (<see cref="WrappedRow"/>). The Tab order is the order on screen.
/// </summary>
public sealed class WrapRow : Panel
{
    private const double LineSpacing = 8;

    private readonly int _leading;
    private readonly double _spacing;
    private readonly bool _isCentred;

    /// <summary>The width the row was last measured for; its lines were broken by it.</summary>
    private double _measuredFor = double.PositiveInfinity;

    /// <param name="leading">From the left.</param>
    /// <param name="trailing">At the right end, or on lines of their own under the others.</param>
    /// <param name="spacing">Between two controls of a line.</param>
    /// <param name="isCentred">Each line in the middle.</param>
    public WrapRow(IReadOnlyCollection<UIElement> leading, IReadOnlyCollection<UIElement> trailing, double spacing, bool isCentred = false)
    {
        _leading = leading.Count;
        _spacing = spacing;
        _isCentred = isCentred;
        foreach (UIElement control in leading.Concat(trailing)) Children.Add(control);
    }

    /// <summary>
    /// Words that wrap inside a control, which a plain string does not in a
    /// Button. The control is given them as its name too, so that Narrator and
    /// a test read the control as before.
    /// </summary>
    public static T Saying<T>(T control, string words, TextAlignment alignment) where T : ContentControl
    {
        control.Content = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, TextAlignment = alignment };
        AutomationProperties.SetName(control, words);
        return control;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _measuredFor = availableSize.Width;
        foreach (UIElement control in Children) control.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        WrappedRow.Laid laid = Lay(availableSize.Width, out _);
        return new Size(laid.Width, laid.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Rounding to whole pixels must not break the lines anew.
        double width = Math.Abs(finalSize.Width - _measuredFor) < 1 ? _measuredFor : finalSize.Width;
        WrappedRow.Laid laid = Lay(width, out List<UIElement> shown);
        for (int index = 0; index < shown.Count; index++)
        {
            WrappedRow.Place place = laid.Places[index];
            shown[index].Arrange(new Rect(place.X, place.Y, place.Width, place.Height));
        }
        return finalSize;
    }

    /// <summary>One that is collapsed takes no place and no space beside it.</summary>
    private WrappedRow.Laid Lay(double width, out List<UIElement> shown)
    {
        List<UIElement> leading = Children.Take(_leading).Where(IsShown).ToList();
        List<UIElement> trailing = Children.Skip(_leading).Where(IsShown).ToList();
        shown = leading.Concat(trailing).ToList();
        return WrappedRow.Lay(leading.Select(Asked).ToList(), trailing.Select(Asked).ToList(), width, _spacing, LineSpacing, _isCentred);
    }

    private static bool IsShown(UIElement control) => control.Visibility == Visibility.Visible;

    private static WrappedRow.Extent Asked(UIElement control) => new(control.DesiredSize.Width, control.DesiredSize.Height);
}
