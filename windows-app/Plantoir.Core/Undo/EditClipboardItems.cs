namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E3b (Round 34 number 4): Edit ▸ Cut, Copy and Paste on Windows, after
/// Undo and Redo. They act on the text box that had the keyboard when the menu
/// opened, or, for Copy, on the chosen problem; each is greyed when it can do nothing there. Judged from plain facts
/// about that box so the rule can be tested without WinUI.
/// </summary>
public static class EditClipboardItems
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Which of Cut, Copy and Paste can act: none with no text box; Cut needs
    /// a selection in a box that can be changed; Copy a selection; Paste text
    /// on the clipboard and a box that can be changed. With no text box, Copy
    /// copies the problem chosen on a section's Problems tab, if one is
    /// (#1235, ruling 306.4).
    /// </summary>
    public static (bool Cut, bool Copy, bool Paste) Enabled(EditClipboardBox? box, bool aProblemIsChosen)
    {
        if (box is null) return (false, aProblemIsChosen, false);
        bool hasSelection = box.SelectionLength > 0;
        bool canChange = !box.IsReadOnly;
        bool cut = hasSelection && canChange;
        bool copy = hasSelection;
        bool paste = canChange && box.ClipboardHasText;
        return (cut, copy, paste);
    }
}

/// <summary>What the clipboard items need to know about the text box that has the keyboard.</summary>
public sealed record EditClipboardBox(int SelectionLength, bool IsReadOnly, bool ClipboardHasText);
