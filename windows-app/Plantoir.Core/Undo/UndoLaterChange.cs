namespace Plantoir.Core.Undo;

/// <summary>
/// A later change of the same pages as a step left part way (#1068, the mac's
/// <c>UndoLaterChange</c>): the unit only some of which was published,
/// published again after Not Now, say. It is the teacher's newer wish, so
/// neither Plantoir's own tries, nor Put Everything Back, nor a recovery may
/// take it back. Recovery judges by content alone and cannot see the
/// difference, so what the later step wrote is set aside from the earlier one,
/// as a restore sets aside what it replaced (<see cref="UndoRestoreSetAside"/>).
/// So is a page the later command was asked for and found right already, which
/// is in no op: the later step names it (<see cref="UndoStep.FoundRight"/>),
/// and a command with nothing to change says so here
/// (<see cref="SetAsideWhatIsRightAlready"/>).
///
/// <para>Looked for by every recovery, the one in the lock that writes the
/// later step's <c>applied</c> included, and before the teacher's own answer
/// settles the step (<see cref="UndoDoor.SettleTheOneLeft"/>), so nothing is
/// judged in between. <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenPuttingBackFails.aLaterChange</c>.</para>
/// </summary>
internal static class UndoLaterChange
{
    /// <summary>The reason word on the lines (<c>file-formats.json</c> → <c>undoJournal.lineKeys.reason</c>).</summary>
    internal const string Reason = "setAsideByALaterChange";

    /// <summary>Sets aside, from each step left part way, the files a later step on the list was asked for: those it wrote, and those it found right.</summary>
    internal static void SetAsideWhatLaterStepsWrote(UndoJournalWriter writer, Action<UndoTrailLine>? trail)
    {
        foreach (UndoFoldedStep record in LeftPartWay(writer))
        {
            var askedFor = new List<string>();
            foreach (UndoFoldedStep later in StepsAfter(record, writer))
            {
                if (later.State == UndoStepState.Done) askedFor.AddRange(FilesAskedFor(later.Step));
            }
            SetAside(askedFor, record, writer, trail);
        }
    }

    /// <summary>
    /// For a command that found every page it was asked for right already, and
    /// so makes no step: the same, in a lock of its own. Waits for the list's
    /// lock, so never on the window's thread. A folder with nothing left part
    /// way on its list has nothing to set aside.
    /// </summary>
    internal static void SetAsideWhatIsRightAlready(IReadOnlyList<string> paths, UndoJournal journal, Action<UndoTrailLine>? trail)
    {
        if (paths.Count == 0) return;
        try
        {
            if (!journal.Read().Folded.Steps.Values.Any(step => step.IsInFlight)) return;
            journal.WithLock(writer =>
            {
                // What later steps wrote first, so each page is judged as it is.
                SetAsideWhatLaterStepsWrote(writer, trail);
                foreach (UndoFoldedStep record in LeftPartWay(writer)) SetAside(paths, record, writer, trail);
            }, wait: UndoDoor.FinishWait);
        }
        // The command has already said its pages are right, and they are: the
        // step stays where it is, and its banner with it.
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>What a step's begin says it found right: nothing when no earlier step is in flight, since nothing could then take those pages back.</summary>
    internal static IReadOnlyList<string>? WorthRecording(IReadOnlyList<string>? foundRight, UndoJournalWriter writer) =>
        foundRight is { Count: > 0 } && writer.Folded.Steps.Values.Any(step => step.IsInFlight) ? foundRight : null;

    /// <summary>
    /// Whether a later step of the same files is being made at this moment, or
    /// stands part way itself: it is settled first.
    /// </summary>
    internal static bool IsUnderWay(UndoFoldedStep record, UndoJournalWriter writer)
    {
        foreach (UndoFoldedStep later in StepsAfter(record, writer))
        {
            if (later.IsInFlight && UndoRestoreSetAside.PathsInside(record.Step, FilesAskedFor(later.Step)).Inside.Count > 0) return true;
        }
        return false;
    }

    /// <summary>
    /// Takes away the copies kept beside its pages of a step set aside, where a
    /// copy differs from its page only by lines the step itself names. Any
    /// other is kept, as for a restore.
    /// </summary>
    internal static void TidyWhatOnlyDiffersByALine(UndoStep step, string root, UndoJournal journal)
    {
        UndoStep itsLineEdits = step with { Ops = step.Ops.Where(op => op.Kind == UndoOp.EditLine).ToList() };
        try
        {
            UndoSwap.TidyLeftovers(step.Seq, itsLineEdits.PathsToTidy, root, keepingOnlyCopies: true,
                                   unlessTheListHolds: UndoRecovery.ListHolds(itsLineEdits, root, journal));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Sets the files aside from one step left part way. When every file of it
    /// then stands where it was going, or every one where it began, or is set
    /// aside, nothing is part way any more and the whole step is closed.
    /// </summary>
    private static void SetAside(IReadOnlyList<string> files, UndoFoldedStep record, UndoJournalWriter writer, Action<UndoTrailLine>? trail)
    {
        if (UndoRestoreSetAside.PathsInside(record.Step, files).Inside.Count == 0) return;
        if (UndoRecovery.RootOf(record.Step, writer.Journal) is not { } root) return;
        IReadOnlyList<string> places = files;
        if (NothingIsPartWay(record.Step, [.. files, .. record.SetAsidePaths], root, writer.Journal)) places = record.Step.Paths.ToList();
        // A line the list would not take is written at the next lock.
        try { UndoRestoreSetAside.SetAside(record, places, Reason, root, writer, trail); }
        catch (UndoJournalException) { }
    }

    private static List<UndoFoldedStep> LeftPartWay(UndoJournalWriter writer)
    {
        var left = new List<UndoFoldedStep>();
        foreach (UndoFoldedStep record in writer.Folded.Steps.Values)
        {
            if (record.State == UndoStepState.Begun && record.Readable && IsLeftPartWay(record, writer.Journal)) left.Add(record);
        }
        return left;
    }

    /// <summary>Told to the teacher, given up on by this process, or left by one that is gone: never a step being made.</summary>
    private static bool IsLeftPartWay(UndoFoldedStep record, UndoJournal journal) =>
        journal.Memory.IsLeftToTheTeacher(UndoRecovery.AbandonedKeyOf(journal, record.Seq, record.State, record.Process?.Pid ?? 0))
        || UndoRecovery.MaySettle(record, journal);

    /// <summary>The later steps of the same working folder on the list.</summary>
    private static List<UndoFoldedStep> StepsAfter(UndoFoldedStep record, UndoJournalWriter writer)
    {
        var later = new List<UndoFoldedStep>();
        if (record.Step.WorkingFolder is not { } folder) return later;
        foreach (UndoFoldedStep other in writer.Folded.OnTheList)
        {
            if (other.Seq > record.Seq && UndoRestoreSetAside.IsMade(other.Step, folder)) later.Add(other);
        }
        return later;
    }

    /// <summary>Every file the step itself writes: not one it keeps true by a rule, the section's front page.</summary>
    private static List<string> FilesWritten(UndoStep step) =>
        (step with { Ops = step.Ops.Where(op => op.Kind != UndoOp.Recompute).ToList() }).Paths.ToList();

    /// <summary>Every page the step's command was asked for: written, or right already.</summary>
    private static List<string> FilesAskedFor(UndoStep step) => [.. FilesWritten(step), .. step.FoundRight];

    /// <summary>Whether <paramref name="later"/> writes a file of <paramref name="earlier"/>'s, or moves the folder it is in; the front page it keeps true by a rule counts as one of <paramref name="earlier"/>'s.</summary>
    internal static bool WritesAFileOf(UndoStep earlier, UndoStep later) =>
        UndoRestoreSetAside.PathsInside(earlier, FilesWritten(later)).Inside.Count > 0;

    private static bool NothingIsPartWay(UndoStep step, IReadOnlyList<string> setAside, string root, UndoJournal journal)
    {
        if (FilesWritten(step).All(path => UndoRestoreSetAside.IsInsideAny(path, setAside))) return true;
        IReadOnlyList<(string Path, UndoOpState State)> files = UndoRecovery.FileStates(step, root, blob: journal.Blob);
        return files.All(file => file.State == UndoOpState.Before) || files.All(file => file.State == UndoOpState.After);
    }
}
