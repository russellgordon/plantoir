using System.Drawing;
using FlaUI.Core.AutomationElements;

namespace Plantoir.UiTests;

/// <summary>
/// The red circle before a line that says something failed (ruling 282.2).
/// Narrator passes over it, so it is found in the raw view alone.
/// </summary>
internal static class LineMark
{
    /// <summary>Where the circle before <paramref name="line"/> is drawn, or null when none is.</summary>
    public static Rectangle? Before(DrivenApp app, AutomationElement line)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        Rectangle words = line.BoundingRectangle;
        if (walker.GetParent(line) is not { } parent) return null;
        return Look(parent);

        Rectangle? Look(AutomationElement around)
        {
            for (var child = walker.GetFirstChild(around); child is not null; child = walker.GetNextSibling(child))
            {
                if (child.Properties.AutomationId.ValueOrDefault == "lineMark")
                {
                    Rectangle place = child.BoundingRectangle;
                    // On the first line of these words, and before them.
                    if (place.Width > 0 && place.Right <= words.Left && place.Top >= words.Top - 4 && place.Top < words.Bottom) return place;
                }
                if (Look(child) is { } deeper) return deeper;
            }
            return null;
        }
    }
}
