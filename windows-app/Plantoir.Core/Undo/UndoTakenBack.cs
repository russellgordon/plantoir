namespace Plantoir.Core.Undo;

/// <summary>
/// The classes unticked at Deploy, published again as Cancel is chosen over a
/// front page that could not follow (#1068, ruling 227.2; <c>class-planning.json</c>
/// → <c>sectionIndexPointer.whenItCannotFollow.atDeploy</c>): the hide is undone
/// through the door every Undo goes through, and its step is off the list.
/// </summary>
public static class UndoTakenBack
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The hide a window made, on its working folder's own list. Never throws for
    /// a file or for the list. Callable on any thread.
    /// </summary>
    /// <returns>Null when the pages are as they were; otherwise why not, for the diagnostics, never for a teacher.</returns>
    public static string? TakeBackTheHide(string workingFolder, string courseCode, int section, long step)
    {
        try
        {
            UndoOutcome outcome = TakeBack(UndoLists.Current.ForWorkingFolder(workingFolder), workingFolder, courseCode, section, step);
            return outcome.Kind == UndoOutcomeKind.Undone ? null : outcome.Kind.ToString();
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return error.GetType().Name;
        }
    }

    /// <summary>
    /// Takes back the step <paramref name="seq"/> and no other: with a later
    /// change on the list nothing moves. On the calling thread, with the
    /// section held as a move holds it, whoever asked for the deploy: the
    /// assistant's own turn is what waits for this.
    /// </summary>
    /// <returns>How the undo went; <see cref="UndoOutcomeKind.Undone"/> when the pages are as they were.</returns>
    internal static UndoOutcome TakeBack(UndoForThisProcess list, string workingFolder, string courseCode, int section, long seq)
    {
        using UndoHeldLeases held = UndoHeldLeases.Take([new UndoStepLease(workingFolder, courseCode.ToUpperInvariant(), section)]);
        UndoOutcome outcome = list.Door().Undo(seq);
        if (outcome.Kind == UndoOutcomeKind.Undone) list.Journal.WithLock(writer => writer.DropTheUndoneStep(seq));
        return outcome;
    }
}
