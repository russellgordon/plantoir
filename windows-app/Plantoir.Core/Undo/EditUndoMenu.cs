using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>What a choice of Edit ▸ Undo or Redo did: the outcome and the step it moved (null: nothing moved).</summary>
internal sealed record EditUndoChoice(UndoOutcome Outcome, UndoMenuJudged? Moved, string? WorkingFolder, bool ActedOnTheTextBox = false)
{
    internal bool MovedTheStep => Moved is not null;
}

/// <summary>
/// The text box that had focus when the menu opened or the key was pressed
/// (#949 E1b): Edit ▸ Undo and Redo act on it, with its own undo, plain
/// "Undo" and "Redo" enabled by its <c>CanUndo</c> and <c>CanRedo</c>.
/// </summary>
public sealed record EditUndoTextBox(bool CanUndo, bool CanRedo, Action Undo, Action Redo);

/// <summary>
/// #949 E1: Edit ▸ Undo and Edit ▸ Redo for one window, its model in Core so
/// it is tested without a window (the mac's <c>UndoMenuState</c> and
/// <c>EditUndoCommandsModel</c>). The list read is the front window's working
/// folder's (<see cref="FrontWorkingFolder"/>, the app's
/// <c>FrontmostWorkingFolder</c>: with Settings in front, the folder window
/// behind it; with no folder window, the no-folder list), judged off the UI
/// thread at the refresh points; the last answer is shown until the next is
/// ready, so the menu never waits. A choice moves exactly the step it named.
/// </summary>
internal sealed class EditUndoMenu(Func<string?> frontWorkingFolder, Func<string?, UndoForThisProcess> listFor)
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly object _guard = new();

    private UndoMenuJudgedAnswers _last = UndoMenuJudgedAnswers.BothGreyed;

    private string? _judgedFolder;

    private long _refreshes;

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The folder the front window shows now (null: none).</summary>
    internal string? FrontWorkingFolder => frontWorkingFolder();

    /// <summary>The last answer judged, read without waiting.</summary>
    internal UndoMenuJudgedAnswers Last
    {
        get { lock (_guard) return _last; }
    }

    /// <summary>The folder whose list the last answer read (null: the no-folder list).</summary>
    internal string? JudgedFolder
    {
        get { lock (_guard) return _judgedFolder; }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The app's lists, by the front window's folder.</summary>
    internal static EditUndoMenu ForTheApp(Func<string?> frontWorkingFolder) =>
        new(frontWorkingFolder, folder => UndoLists.Current.ForWorkingFolder(folder));

    /// <summary>
    /// A refresh point (a change to the list made here, a window activated or
    /// closed): the front folder's list judged on the thread pool. A refresh
    /// overtaken by a newer one is not kept.
    /// </summary>
    internal async Task Refresh()
    {
        long number;
        lock (_guard) number = ++_refreshes;
        string? folder = frontWorkingFolder();
        UndoMenuJudgedAnswers answers;
        try
        {
            // The list opened off this thread too: opening it reads the
            // folder's identity file, which a cloud folder may have to fetch
            // (E1a's review, MEDIUM 1).
            answers = await UndoMenuReading.JudgeOffTheUiThread(() => listFor(folder).Door());
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            answers = UndoMenuJudgedAnswers.BothGreyed;
        }
        lock (_guard)
        {
            if (number != _refreshes) return;
            _last = answers;
            _judgedFolder = folder;
        }
    }

    /// <summary>Both items as the menu shows them as it opens, the course in brackets decided from the front window now.</summary>
    internal (UndoMenuItem Undo, UndoMenuItem Redo) Shown(UndoMenuFront front)
    {
        UndoMenuJudgedAnswers answers = Last;
        return (answers.Undo.Shown(front), answers.Redo.Shown(front));
    }

    /// <summary>Both items with a text box in focus: its own undo, plain words; without one, the step's (<see cref="Shown(UndoMenuFront)"/>).</summary>
    internal (UndoMenuItem Undo, UndoMenuItem Redo) Shown(UndoMenuFront front, EditUndoTextBox? focused)
    {
        if (focused is null) return Shown(front);
        return (new UndoMenuItem(UndoMenuTitles.Word(true), focused.CanUndo, null),
                new UndoMenuItem(UndoMenuTitles.Word(false), focused.CanRedo, null));
    }

    /// <summary>The item chosen with a text box in focus: the box's own undo runs and the list is not touched; without one, <see cref="Choose(bool, UndoMenuItem, Action{UndoTrailLine}?)"/>.</summary>
    internal Task<EditUndoChoice> Choose(bool backward, UndoMenuItem shown, EditUndoTextBox? focused, Action<UndoTrailLine>? trail)
    {
        if (focused is null) return Choose(backward, shown, trail);
        bool can = backward ? focused.CanUndo : focused.CanRedo;
        if (can)
        {
            if (backward) focused.Undo();
            else focused.Redo();
        }
        return Task.FromResult(new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, JudgedFolder, ActedOnTheTextBox: can));
    }

    /// <summary>
    /// The item chosen: the step it named moved, off the UI thread, in the
    /// list the answer was judged from; another step newest now is refused
    /// before anything moves. One trail line "undid or redid a change" on a
    /// move, none on a refusal. The menu is judged again either way.
    /// </summary>
    internal async Task<EditUndoChoice> Choose(bool backward, UndoMenuItem shown, Action<UndoTrailLine>? trail)
    {
        UndoMenuJudged judged = backward ? Last.Undo : Last.Redo;
        string? folder = JudgedFolder;
        if (shown.Seq is not { } seq || !shown.IsEnabled || judged.Seq != seq)
        {
            // Overtaken or greyed: nothing moves, and the menu is judged again (E1a's review, LOW 2).
            await Refresh();
            return new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, folder);
        }
        UndoOutcome outcome;
        try
        {
            outcome = await Task.Run(() =>
            {
                UndoForThisProcess list = listFor(folder);
                return backward ? list.Door().Undo(seq) : list.Door().Redo(seq);
            });
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            outcome = new UndoOutcome(UndoOutcomeKind.ListUnavailable);
        }
        bool moved = outcome.Kind is UndoOutcomeKind.Undone or UndoOutcomeKind.Redone;
        if (moved)
        {
            trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndidOrRedidAChange, judged.Course, judged.Section, shown.Title));
        }
        await Refresh();
        return new EditUndoChoice(outcome, moved ? judged : null, folder);
    }
}
