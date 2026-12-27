using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Plantoir.Views;

/// <summary>
/// Moves the keyboard off a control before it greys, and gives it back when
/// the control's own press has ended (#1208, #1215). A greyed control never
/// keeps the keyboard: Windows takes a disabled control out of the Tab order
/// and draws no focus ring on it, so a teacher using the keyboard could not
/// see where they were (#811). Used on one thread, the window's.
/// </summary>
internal sealed class KeyboardWhileGreyed
{
    // ---- Stored properties -------------------------------------------------------------

    /// <summary>What has the keyboard meanwhile; null when nothing is to be given back.</summary>
    private Control? _standIn;

    /// <summary>How the keyboard was held, so that a focus ring that showed goes on showing.</summary>
    private FocusState _held;

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>
    /// Called BEFORE <paramref name="greying"/> greys: after, Windows has
    /// already sent the keyboard to whatever is next. Does nothing when the
    /// keyboard is elsewhere.
    /// </summary>
    /// <param name="standIn">A control near it, best one on which a second press or an arrow key changes nothing.</param>
    /// <param name="comesBack">It greys by its own press, so the keyboard returns to it with <see cref="GiveBackTo"/>.</param>
    public void MoveOff(Control greying, Control standIn, bool comesBack)
    {
        FocusState held = greying.FocusState;
        if (held == FocusState.Unfocused || !standIn.Focus(held)) return;
        _standIn = comesBack ? standIn : null;
        _held = held;
    }

    /// <summary>
    /// <paramref name="control"/> can be pressed again: the keyboard returns to
    /// it, unless the teacher has moved it somewhere else meanwhile.
    /// </summary>
    public void GiveBackTo(Control control)
    {
        if (_standIn is not { } standIn || !control.IsEnabled || control.XamlRoot is not { } root) return;
        _standIn = null;
        object? now = FocusManager.GetFocusedElement(root);
        // A stand-in no longer on the page went with a form drawn again, not by the teacher's hand.
        if (now is null || ReferenceEquals(now, standIn) || !standIn.IsLoaded) control.Focus(_held);
    }
}
