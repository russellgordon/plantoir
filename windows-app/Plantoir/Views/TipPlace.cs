using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The control one tip points at, in one window, as it is now
/// (<c>tips.facts.placesReady</c>).
/// </summary>
/// <param name="Id">The tip's id.</param>
/// <param name="Control">What its arrow points at.</param>
/// <param name="Stands">On the screen. A tip that is showing stays while this holds, greyed or not.</param>
/// <param name="IsReady">On the screen and usable: only then may the tip come.</param>
/// <param name="Placement">Which side of it the tip opens on when there is room.</param>
internal sealed record TipPlace(string Id, Control Control, bool Stands, bool IsReady, TeachingTipPlacementMode Placement)
{
    /// <param name="stands">What the place needs besides being on the screen.</param>
    /// <param name="canBeUsed">What a tip needs, besides the control being enabled, to come.</param>
    public static TipPlace At(string id, Control control, bool stands = true, bool canBeUsed = true,
                              TeachingTipPlacementMode placement = TeachingTipPlacementMode.Bottom)
    {
        bool standsNow = stands && IsOnScreen(control);
        return new TipPlace(id, control, standsNow, standsNow && control.IsEnabled && canBeUsed, placement);
    }

    /// <summary>
    /// The place at <paramref name="control"/> of the tip that suits the course
    /// selected (#1194, <c>tips.subjectTips.place</c>); none where no tip suits it.
    /// </summary>
    public static IEnumerable<TipPlace> OfTheSubject(SubjectTipPlace course, Control control)
    {
        if (SubjectTips.WithItsControlHere(course) is { } id)
            yield return At(id, control, canBeUsed: SubjectTips.PlaceReady(course) == id);
    }

    /// <summary>In its window, drawn, and under nothing that is collapsed.</summary>
    private static bool IsOnScreen(FrameworkElement element)
    {
        if (!element.IsLoaded || element.ActualWidth <= 0 || element.ActualHeight <= 0) return false;
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is UIElement { Visibility: Visibility.Collapsed }) return false;
        return true;
    }
}
