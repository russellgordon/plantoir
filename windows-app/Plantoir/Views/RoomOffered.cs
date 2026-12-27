using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Plantoir.Views;

/// <summary>
/// Asks for all the height it is offered, and all the width too unless told
/// not to, so that a part which can scroll is given what is left after the
/// words around it (#992). In the star row of a Grid that is the rest of the
/// dialog, whatever the window's size and Windows' text size: nobody has to
/// know how tall the words are. A <c>MaxHeight</c> is kept to.
/// </summary>
public sealed class RoomOffered : Panel
{
    private readonly bool _takesTheWidth;

    public RoomOffered(UIElement content, bool takesTheWidth = true)
    {
        _takesTheWidth = takesTheWidth;
        Children.Add(content);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        UIElement content = Children[0];
        content.Measure(availableSize);
        // Offered no end of room, it asks for what its content does.
        return new Size(
            _takesTheWidth && double.IsFinite(availableSize.Width) ? availableSize.Width : content.DesiredSize.Width,
            double.IsFinite(availableSize.Height) ? availableSize.Height : content.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Children[0].Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
        return finalSize;
    }
}
