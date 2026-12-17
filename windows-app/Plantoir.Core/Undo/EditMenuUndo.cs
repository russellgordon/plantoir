namespace Plantoir.Core.Undo;

/// <summary>An Edit menu item as drawn: its title and greyed state, the step it names kept inside.</summary>
public sealed class EditMenuItemShown
{
    // ---- Stored properties ---------------------------------------------------------

    internal UndoMenuItem Item { get; }

    // ---- Computed properties ---------------------------------------------------------

    public string Title => Item.Title;

    public bool IsEnabled => Item.IsEnabled;

    // ---- Initializer -----------------------------------------------------------------

    internal EditMenuItemShown(UndoMenuItem item)
    {
        Item = item;
    }
}

/// <summary>What a choice of Edit ▸ Undo or Redo did, for the window: whether the step moved, and its folder, course and section.</summary>
public sealed record EditMenuChoice(bool MovedTheStep, bool ActedOnTheTextBox, string? WorkingFolder, string? Course, long? Section);

/// <summary>
/// #949 E1b: the window's door to Edit ▸ Undo and Redo (<see cref="EditUndoMenu"/>
/// behind it stays internal). The window draws <see cref="Shown"/> when a
/// menu opens and after each <see cref="Refresh"/>, and hands the item it drew
/// back to <see cref="Choose"/>, so the step moved is the one the title named.
/// </summary>
public sealed class EditMenuUndo
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly EditUndoMenu _menu;

    private readonly Action<UndoTrailLine>? _trail;

    /// <summary>
    /// A list's lock given back in this process (a step, an Undo, a Redo, a
    /// recovery, made or refused): the menu is judged again, on this event and
    /// never on a timer. Raised on the thread that gave the lock back.
    /// </summary>
    public static event Action? ListGivenBack;

    // ---- Initializer -----------------------------------------------------------------

    static EditMenuUndo()
    {
        UndoJournal.LockGivenBack += journal => ListGivenBack?.Invoke();
    }

    internal EditMenuUndo(EditUndoMenu menu, Action<UndoTrailLine>? trail)
    {
        _menu = menu;
        _trail = trail;
    }

    /// <summary>The app's lists, by the front window's working folder (<c>App.FrontmostWorkingFolder</c>).</summary>
    public EditMenuUndo(Func<string?> frontWorkingFolder)
        : this(EditUndoMenu.ForTheApp(frontWorkingFolder), UndoTrail.ToTheActivityTrail)
    {
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The front folder's list judged again, off the UI thread.</summary>
    public Task Refresh() => _menu.Refresh();

    /// <summary>Both items as drawn now: the front window's folder and course decide " (CODE)"; a focused text box gives its own plain items.</summary>
    public (EditMenuItemShown Undo, EditMenuItemShown Redo) Shown(string? frontFolder, string? frontCourse, EditUndoTextBox? focused)
    {
        (UndoMenuItem undo, UndoMenuItem redo) = _menu.Shown(new UndoMenuFront(frontFolder, frontCourse), focused);
        return (new EditMenuItemShown(undo), new EditMenuItemShown(redo));
    }

    /// <summary>The item drawn, chosen: the step it named moved (or the focused box's own undo run), then the menu judged again.</summary>
    public async Task<EditMenuChoice> Choose(bool backward, EditMenuItemShown shown, EditUndoTextBox? focused)
    {
        EditUndoChoice choice = await _menu.Choose(backward, shown.Item, focused, _trail);
        UndoMenuJudged? moved = choice.Moved;
        return new EditMenuChoice(choice.MovedTheStep, choice.ActedOnTheTextBox, choice.WorkingFolder, moved?.Course, moved?.Section);
    }
}
