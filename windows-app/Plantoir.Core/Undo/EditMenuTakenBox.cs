namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E3c (the review of E3b, MEDIUM 1): the text box an Edit item (Undo,
/// Cut, Copy, Paste) acts on. It is the box that had the keyboard at the moment
/// the menus took it, learnt from the focus move itself (its old element), or
/// none; never a box remembered from an earlier pass over the menu titles.
/// Forgotten when the keyboard leaves the menus, and acted on only while it is
/// still here (loaded, in this window). Plain facts in, so the rule is tested
/// without WinUI.
/// </summary>
public sealed class EditMenuTakenBox<TBox> where TBox : class
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The box the menus took the keyboard from (null: none, or not in the menus).</summary>
    private TBox? _taken;

    /// <summary>Whether the keyboard last went into the menus (a move to nothing changes nothing).</summary>
    private bool _inTheMenus;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The keyboard moving in this window. Into the menus from outside them:
    /// the box it left, or none. Within the menus: kept. Out of the menus to
    /// anything else (the menu closed, a click elsewhere): forgotten.
    /// </summary>
    public void KeyboardMoves(bool fromTheMenus, bool intoTheMenus, TBox? leftBox)
    {
        _inTheMenus = intoTheMenus;
        if (intoTheMenus)
        {
            if (!fromTheMenus) _taken = leftBox;
            return;
        }
        _taken = null;
    }

    /// <summary>
    /// The keyboard coming back from nothing (no element had it). Seen in the
    /// VM: an item chosen passes the keyboard from the item to nothing and
    /// back within the menu, so it counts as coming from where it last was.
    /// A move TO nothing is not reported: it changes nothing.
    /// </summary>
    public void KeyboardComesBack(bool intoTheMenus) => KeyboardMoves(_inTheMenus, intoTheMenus, null);

    /// <summary>
    /// The box an item acts on now: with the keyboard in the menus, the box
    /// they took; otherwise the box with the keyboard. Null when there is none
    /// or it is no longer here.
    /// </summary>
    public TBox? ToActOn(bool keyboardInTheMenus, TBox? focused, Func<TBox, bool> stillHere)
    {
        TBox? box = keyboardInTheMenus ? _taken : focused;
        if (box is null || !stillHere(box)) return null;
        return box;
    }
}
