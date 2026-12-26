namespace Plantoir.Core.Models;

/// <summary>
/// Whether a sidebar row that folded was folded by the teacher. WinUI folds rows
/// by itself after the list is made again, and such a fold is undone. The
/// teacher's own is the direct result of an input on THAT row: a press on it
/// (its arrow), or the Left arrow or the number pad's minus while it has the
/// keyboard. WinUI folds the row inside that very event, so the row's fold is
/// told first and the input reaches the list next, before anything else runs:
/// an input marks only a fold already told, and is never remembered for a later
/// one. A click or a key just before WinUI's own fold therefore changes
/// nothing, however close, and no clock is read (#1164).
/// </summary>
/// <remarks>Used on the window's thread only.</remarks>
public sealed class SidebarFold
{
    // MARK: - Stored properties

    /// <summary>Rows that folded and are not judged yet.</summary>
    private readonly HashSet<object> _notJudged = new(ReferenceEqualityComparer.Instance);

    /// <summary>Those of them an input on the row itself folded.</summary>
    private readonly HashSet<object> _byTheTeacher = new(ReferenceEqualityComparer.Instance);

    // MARK: - Functions

    /// <summary>A row folded, whoever folded it.</summary>
    public void Folded(object row) => _notJudged.Add(row);

    /// <summary>A press of the mouse, a finger or a pen in the list, on this row; null when it was on none.</summary>
    public void Pressed(object? row)
    {
        if (row is not null && _notJudged.Contains(row)) _byTheTeacher.Add(row);
    }

    /// <summary>A key pressed while this row had the keyboard; only the Left arrow and the number pad's minus fold.</summary>
    public void KeyPressed(object? row, bool isAKeyThatFolds)
    {
        if (isAKeyThatFolds) Pressed(row);
    }

    /// <summary>True from a row's fold until it is judged: nothing else may open the row meanwhile, for it may be the teacher's.</summary>
    public bool IsNotJudgedYet(object row) => _notJudged.Contains(row);

    /// <summary>True for a fold the teacher made. Asked once for each fold, when the input that made it has been told.</summary>
    public bool WasTheTeachers(object row)
    {
        _notJudged.Remove(row);
        return _byTheTeacher.Remove(row);
    }
}
