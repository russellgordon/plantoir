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
    /// The hide a window made, on its working folder's own list. Never throws:
    /// it is the last thing a cancelled deploy does. Callable on any thread.
    /// </summary>
    /// <returns>Null when the pages are as they were; otherwise why not, for the diagnostics, never for a teacher.</returns>
    public static string? TakeBackTheHide(string workingFolder, string courseCode, int section, long step)
    {
        try
        {
            UndoOutcome outcome = TakeBack(UndoLists.Current.ForWorkingFolder(workingFolder), workingFolder, courseCode, section, step);
            return outcome.Kind == UndoOutcomeKind.Undone ? null : outcome.Kind.ToString();
        }
        catch (Exception error) { return error.GetType().Name; }
    }

    /// <summary>
    /// Takes back the step <paramref name="seq"/> and no other, and the later
    /// ones stay as they are (<see cref="Answer"/>). On the calling thread, with the
    /// section held as a move holds it, whoever asked for the deploy: the
    /// assistant's own turn is what waits for this.
    /// </summary>
    /// <returns>How the undo went; <see cref="UndoOutcomeKind.Undone"/> when the pages are as they were.</returns>
    internal static UndoOutcome TakeBack(UndoForThisProcess list, string workingFolder, string courseCode, int section, long seq)
    {
        using UndoHeldLeases held = UndoHeldLeases.Take([new UndoStepLease(workingFolder, courseCode.ToUpperInvariant(), section)]);
        UndoOutcome outcome = list.Door().TakeBack(seq);
        if (outcome.Kind == UndoOutcomeKind.Undone) list.Journal.WithLock(writer => writer.DropTheUndoneStep(seq));
        return outcome;
    }

    /// <summary>
    /// The step to take back: <paramref name="seq"/>, the newest or under later
    /// steps none of which writes a file of its own, as a deploy of another
    /// section that ended meanwhile does not. Otherwise what Undo has, another
    /// step, and nothing moves. A later step or line that cannot be read may
    /// have written anything. Asked twice in one move, inside the lock.
    /// </summary>
    internal static UndoAnswer Answer(long seq, UndoOffered offered, UndoJournalWriter writer)
    {
        if (offered.Undo.Seq == seq) return offered.Undo;
        UndoFoldedStep? named = offered.Offered.FirstOrDefault(step => step.Seq == seq);
        if (named is not { State: UndoStepState.Done, Readable: true } || !writer.Journal.CanReach(named.Step)) return offered.Undo;
        // A line with no number stands after the highest before it.
        if (writer.Folded.Barriers.Any(line => !line.Cleared && (line.Seq ?? line.HighestBefore + 1) > seq)) return offered.Undo;
        bool isWrittenSince = writer.Folded.OnTheList.Any(
            later => later.Seq > seq && (!later.Readable || UndoLaterChange.WritesAFileOf(named.Step, later.Step)));
        return isWrittenSince ? offered.Undo : new UndoAnswer(UndoAnswerKind.Step, named);
    }
}
