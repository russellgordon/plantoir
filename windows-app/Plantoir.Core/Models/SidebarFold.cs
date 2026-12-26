namespace Plantoir.Core.Models;

/// <summary>
/// Whether a sidebar row that folded was folded by the teacher. WinUI folds rows
/// by itself when the list is made again, a moment later, and such a fold is
/// undone. The teacher's own is a click in the list or the Left arrow, just
/// before. Any other key folds nothing: Delete, or an arrow up or down, pressed
/// just before the Filter box was cleared must not make WinUI's fold the
/// teacher's, which hid every course and greyed the − button (#1164).
/// </summary>
public sealed class SidebarFold
{
    // MARK: - Stored properties

    private static readonly TimeSpan JustBefore = TimeSpan.FromSeconds(1);
    private DateTime _lastFoldingInput = DateTime.MinValue;

    // MARK: - Functions

    /// <summary>A click in the list, on a row or on its arrow.</summary>
    public void NoteAClick(DateTime now) => _lastFoldingInput = now;

    /// <summary>A key pressed in the list; only the Left arrow folds a row.</summary>
    public void NoteAKey(bool isLeftArrow, DateTime now)
    {
        if (isLeftArrow) _lastFoldingInput = now;
    }

    /// <summary>True for a fold the teacher made, asked once the input that made it has been noted.</summary>
    public bool IsTheTeachers(DateTime now) => now - _lastFoldingInput < JustBefore;
}
