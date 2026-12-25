using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>Where the files of a step left part way stand, each by its path inside the working folder: a page with a new name once, by that name.</summary>
internal sealed record UndoStanding(IReadOnlyList<string> Done, IReadOnlyList<string> StillToDo);

/// <summary>
/// A step of several pages left part way (#1068, page four, drawings 25b and
/// 26b; the mac's <c>UndoLeftPartWay</c>): a page could not be saved, and a
/// page already changed could not be put back. It is still in flight on its
/// list, so what every page held is kept there: Put Everything Back and Finish
/// both work from that, in this program or in the window whose server made it.
/// <c>shared-rules.json</c> → <c>undo.savesOfSeveralPages.whenPuttingBackFails</c>.
/// </summary>
internal sealed record UndoLeftPartWay(long Seq, long Process, string Folder, string Course, long? Section)
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>An outside assistant's change: its list is gone by the time anyone reads this, so nothing can be put back or finished later.</summary>
    internal bool IsOnAListOfItsOwn { get; init; }

    /// <summary>
    /// Whether nothing but what a page held before is kept beside a page: no
    /// other program changed one, so putting everything back loses nothing and
    /// needs no telling (<c>mayPutBackSilently</c>).
    /// </summary>
    internal bool MayBePutBackSilently { get; init; }

    /// <summary>The hidden names of what could not be put back.</summary>
    internal IReadOnlyList<string> KeptOriginals { get; init; } = [];

    /// <summary>
    /// Each page the step gives a new name to: its old place, which the step
    /// takes away, with its new one, both inside the working folder. Said by
    /// the planner (<see cref="UndoActionStep.Remove(string, string)"/>), since
    /// the list has only a file made and a file taken away.
    /// </summary>
    internal IReadOnlyDictionary<string, string> NewNames { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where the files stood when the step stopped.</summary>
    internal UndoStanding StandingAtTheStop { get; init; } = new([], []);

    /// <summary>The list the step is on: a test's own, or an outside assistant's; otherwise the working folder's in this process.</summary>
    internal UndoDoor? GivenDoor { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The same step of the same folder's list.</summary>
    internal string Key => Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant() + "#" + Process + "#" + Seq;

    private UndoDoor Door => GivenDoor ?? UndoLists.Current.ForWorkingFolder(Folder).Door();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The teacher is told of it: from now on only its buttons and Plantoir's
    /// own tries settle it here, and a later change of its pages goes in
    /// (<see cref="UndoRecovery.MaySettle"/>).
    /// </summary>
    internal void IsToldToTheTeacher()
    {
        if (IsOnAListOfItsOwn) return;
        try { Door.TheTeacherIsTold(Seq, Process); }
        // The list cannot be had: the step keeps recovery's own rule.
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Puts everything back, or finishes the step, and closes it on its list.
    /// True when the step is settled, by this or by anything else since; false
    /// when it stands as it did and can be tried again. Waits for the list's
    /// lock, so never on the window's thread.
    /// </summary>
    internal bool Settle(UndoSettleWish wish)
    {
        try { return Door.SettleTheOneLeft(Seq, Process, wish, Folder); }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Where the files stand now; as at the stop when the list cannot be read.</summary>
    internal UndoStanding StandingNow()
    {
        try { return Door.StandingOf(Seq, Folder, KeptOriginals, NewNames) ?? StandingAtTheStop; }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return StandingAtTheStop;
        }
    }

    /// <summary>
    /// Whether every page's hidden neighbour is Plantoir's own: what the page
    /// held before, or what the step wrote.
    /// </summary>
    /// <param name="keptOriginals">Each kept file, whole path.</param>
    /// <param name="changed">Each page's bytes before and after the step, by its whole path.</param>
    internal static bool HoldsNothingElse(IReadOnlyList<string> keptOriginals, IReadOnlyDictionary<string, (byte[]? Before, byte[]? After)> changed)
    {
        foreach (string kept in keptOriginals)
        {
            if (UndoSwap.PlaceOfStagedName(Path.GetFileName(kept)) is not { } name) return false;
            if (UndoCurrent.ReadWithoutFollowingALink(kept) is not UndoCurrent.Bytes bytes) continue;
            if (!changed.TryGetValue(Path.Combine(Path.GetDirectoryName(kept)!, name), out (byte[]? Before, byte[]? After) page)) return false;
            bool isPlantoirs = page.Before is { } before && bytes.Content.AsSpan().SequenceEqual(before)
                               || page.After is { } after && bytes.Content.AsSpan().SequenceEqual(after);
            if (!isPlantoirs) return false;
        }
        return true;
    }
}

internal sealed partial class UndoDoor
{
    /// <summary><see cref="UndoLeftPartWay.IsToldToTheTeacher"/>, in this process's memory of the list.</summary>
    internal void TheTeacherIsTold(long seq, long process) =>
        _journal.Memory.NoteLeftToTheTeacher(UndoRecovery.AbandonedKeyOf(_journal, seq, UndoStepState.Begun, process));

    /// <summary>
    /// The teacher's answer, or Plantoir's own try, on step
    /// <paramref name="seq"/> (the mac's <c>UndoLeftPartWay.settle</c>): what a
    /// later change was asked for set aside first, then recovery's own settle
    /// with <paramref name="wish"/>, under the lock; then, with the lock let
    /// go, the front page made true again as after every recovery.
    /// </summary>
    /// <param name="root">The working folder, for a list of its own that no folder names.</param>
    internal bool SettleTheOneLeft(long seq, long process, UndoSettleWish wish, string root)
    {
        UndoStep? step = null;
        string stepsRoot = root;
        bool isSettled = _journal.WithLock(writer =>
        {
            UndoLaterChange.SetAsideWhatLaterStepsWrote(writer, _trail);
            if (!writer.Folded.Steps.TryGetValue(seq, out UndoFoldedStep? record)) return true;
            step = record.Step;
            if (!record.IsInFlight) return true;
            if (!record.Readable || UndoLaterChange.IsUnderWay(record, writer)) return false;
            stepsRoot = RootOf(record.Step) ?? root;
            if (UndoRecovery.SettleAtOnce(record, stepsRoot, writer, _journal, _trail, _seams, _places, wish) is null) return false;
            NameWhatAnotherProgramWrote(record.Step, stepsRoot);
            return true;
        }, wait: _finishWait);
        if (!isSettled) return false;
        _journal.Memory.ForgetLeftToTheTeacher(UndoRecovery.AbandonedKeyOf(_journal, seq, UndoStepState.Begun, process));
        if (step is not null) Rederive(step.Ops, stepsRoot);
        return true;
    }

    /// <summary>
    /// Another program's version of a page, still hidden beside it once the
    /// step is settled, gets a name the teacher can see (<c>undo.rule.aRaceOnOneFile</c>).
    /// </summary>
    private void NameWhatAnotherProgramWrote(UndoStep step, string root)
    {
        foreach (string path in step.Paths)
        {
            string page = FullPath(root, path);
            int slash = path.LastIndexOf('/');
            string folder = slash < 0 ? "" : path[..(slash + 1)];
            foreach (string kept in UndoRecovery.KeptOriginalFiles(step, page))
            {
                if (UndoSwap.IsACopyOfItsPlace(kept, page)) continue;
                UndoSwap.RenameToAVisibleName(kept, page, isAPage: path.EndsWith(".md", StringComparison.OrdinalIgnoreCase), keptAs =>
                    _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoKeptAPageUnderAVisibleName, step.Course, step.Section,
                                                     UndoTrail.KeptAPageWords(path, folder + Path.GetFileName(keptAs)))));
            }
        }
    }

    /// <summary>
    /// Where the files of step <paramref name="seq"/> stand: done when a file
    /// holds what the step wrote, judged as recovery judges it. One that cannot
    /// be read just now, its drive gone, is done when what it held before is
    /// among <paramref name="keptOriginals"/>. A page with a new name is one
    /// page, the one under that name, and is done when its old name is no
    /// longer there as well (<c>rows.note</c>, <c>countCases</c>). Null when the
    /// list has no such step.
    /// </summary>
    internal UndoStanding? StandingOf(long seq, string root, IReadOnlyList<string> keptOriginals, IReadOnlyDictionary<string, string> newNames)
    {
        if (!_journal.Read().Folded.Steps.TryGetValue(seq, out UndoFoldedStep? record) || !record.Readable) return null;
        var keptBeside = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string kept in keptOriginals)
        {
            if (UndoSwap.PlaceOfStagedName(Path.GetFileName(kept)) is { } name) keptBeside.Add(Path.Combine(Path.GetDirectoryName(kept) ?? "", name));
        }
        var files = new List<(string Path, bool IsDone)>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The new names of the pages still standing under their old ones too.
        var underBothNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, UndoOpState state) in UndoRecovery.FileStates(record.Step, root, blob: _journal.Blob))
        {
            string full = FullPath(root, path);
            // With its folder gone, its drive say, a page is neither made nor taken away: it cannot be read.
            bool cannotBeReadNow = state is UndoOpState.CannotTell or UndoOpState.InUse or UndoOpState.NotReadable
                                   || (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(Path.GetDirectoryName(full)));
            bool isDone = cannotBeReadNow ? keptBeside.Contains(full) : state == UndoOpState.After;
            files.Add((path, isDone));
            paths.Add(path);
            if (!isDone && newNames.TryGetValue(path, out string? newPlace)) underBothNames.Add(newPlace);
        }
        var done = new List<string>();
        var stillToDo = new List<string>();
        foreach ((string path, bool isDone) in files)
        {
            // Counted by its new name.
            if (newNames.TryGetValue(path, out string? newPlace) && paths.Contains(newPlace)) continue;
            (isDone && !underBothNames.Contains(path) ? done : stillToDo).Add(path);
        }
        return new UndoStanding(done, stillToDo);
    }
}
