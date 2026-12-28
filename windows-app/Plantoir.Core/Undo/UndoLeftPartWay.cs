using Plantoir.Core.Assist;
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

    /// <summary>
    /// Another program's version of a page seen beside it, at the stop or by
    /// one of Plantoir's own tries, and still to be told (ruling 223.9). While
    /// there is one, no try of Plantoir's own puts anything back.
    /// </summary>
    internal IReadOnlyList<UndoVersionSeen> VersionsSeen { get; init; } = [];

    /// <summary>What Plantoir itself read or wrote at each page of the step (<see cref="UndoVersionsKept.OwnKey"/>).</summary>
    internal IReadOnlyList<string> PlantoirsOwn { get; init; } = [];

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

    /// <summary>A whole-course change outside Undo (#1070): its list is taken away once the step is settled. Null for every other step.</summary>
    internal Action? OnceSettled { get; init; }

    /// <summary>The folder of the change's own list, outside Undo (#1070); empty for a step on the working folder's list. Each such list numbers from 1.</summary>
    internal string OwnListFolder { get; init; } = "";

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The same step of the same list.</summary>
    internal string Key => Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant() + "#" + Process + "#" + Seq
        + (OwnListFolder.Length == 0 ? "" : "#" + OwnListFolder.ToUpperInvariant());

    /// <summary>
    /// The pages the step changes, as Obsidian shows them: a page with a new
    /// name once, by that name. The section's front page is not one, and nor
    /// is a file that is no page (the mac's <c>pagesChanged</c>).
    /// </summary>
    internal IReadOnlyList<string> PagesChanged
    {
        get
        {
            var pages = new List<string>();
            foreach (string path in StandingAtTheStop.Done.Concat(StandingAtTheStop.StillToDo))
            {
                if (!SaveThatStopped.IsTheFrontPage(path) && SaveThatStopped.PageName(path) is { } page) pages.Add(page);
            }
            return pages;
        }
    }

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
        try { Door.TheTeacherIsTold(Seq, Process, PlantoirsOwn); }
        // The list cannot be had: the step keeps recovery's own rule.
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Puts everything back, or finishes the step, and closes it on its list.
    /// Once the step is settled, by this or by anything else since: each version
    /// another program wrote of a page, now under a name the teacher can see,
    /// and none when no other program did. Null when it stands as it did and can
    /// be tried again. Waits for the list's lock, so never on the window's thread.
    /// </summary>
    /// <param name="silently">Plantoir's own try, which tells nobody: it leaves the step while such a version is beside a page
    /// (<c>mayPutBackSilently</c>, looked at again at each try). A version it answers all the same was written during the try, and is still to be told.</param>
    internal IReadOnlyList<UndoKeptVersion>? Settle(UndoSettleWish wish, bool silently = false)
    {
        try
        {
            IReadOnlyList<UndoKeptVersion>? versions = Door.SettleTheOneLeft(this, wish, silently);
            if (versions is not null) OnceSettled?.Invoke();
            return versions;
        }
        // Settled since by an opening or the course's next change, which took its list away.
        catch (UndoJournalException gone) when (gone.Failure == UndoJournalFailure.ListIsGone) { return []; }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The same step with <paramref name="versions"/> to be told as well.</summary>
    internal UndoLeftPartWay ToTellOf(IReadOnlyList<UndoKeptVersion> versions) =>
        this with { VersionsSeen = [.. VersionsSeen, .. UndoVersionsKept.Seen(versions)] };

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
    internal void TheTeacherIsTold(long seq, long process, IReadOnlyList<string> plantoirsOwn)
    {
        _journal.Memory.NoteWhatIsPlantoirsOwn(UndoVersionsKept.KeyOf(_journal, seq), plantoirsOwn);
        _journal.Memory.NoteLeftToTheTeacher(UndoRecovery.AbandonedKeyOf(_journal, seq, UndoStepState.Begun, process));
    }

    /// <summary>
    /// The teacher's answer, or Plantoir's own try, on the step
    /// <paramref name="left"/> (the mac's <c>UndoLeftPartWay.settle</c>): what a
    /// later change was asked for set aside first, then recovery's own settle
    /// with <paramref name="wish"/>, under the lock; then, with the lock let
    /// go, the front page made true again as after every recovery. The answer
    /// is <see cref="UndoLeftPartWay.Settle"/>'s.
    /// </summary>
    internal IReadOnlyList<UndoKeptVersion>? SettleTheOneLeft(UndoLeftPartWay left, UndoSettleWish wish, bool silently)
    {
        long seq = left.Seq;
        _journal.Memory.NoteWhatIsPlantoirsOwn(UndoVersionsKept.KeyOf(_journal, seq), left.PlantoirsOwn);
        UndoStep? step = null;
        string stepsRoot = left.Folder;
        var seen = new List<UndoVersionSeen>(left.VersionsSeen);
        IReadOnlyList<UndoKeptVersion> named = [];
        bool isClosed = false;
        bool isSettled = _journal.WithLock(writer =>
        {
            UndoLaterChange.SetAsideWhatLaterStepsWrote(writer, _trail);
            // Closed since, by a recovery or a later change: what it named is told all the same.
            if (!writer.Folded.Steps.TryGetValue(seq, out UndoFoldedStep? record)) return !IsStillToBeTold();
            step = record.Step;
            stepsRoot = RootOf(record.Step) ?? left.Folder;
            if (!record.IsInFlight)
            {
                if (IsStillToBeTold()) return false;
                // What closed it could not give a version its visible name, another program holding the file then: a button does now.
                if (!silently) named = UndoVersionsKept.NameEach(record.Step, [], stepsRoot, _journal, _trail);
                return NothingIsStillHidden(record.Step);
            }
            if (!record.Readable || UndoLaterChange.IsUnderWay(record, writer)) return false;
            foreach ((string path, _, string kept) in UndoVersionsKept.Hidden(record.Step, [], stepsRoot, _journal))
            {
                if (silently) return false;
                if (UndoCurrent.ReadWithoutFollowingALink(kept) is not UndoCurrent.Bytes bytes) continue;
                var version = new UndoVersionSeen(path, UndoCheck.Sha(bytes.Content));
                if (!seen.Contains(version)) seen.Add(version);
            }
            if (IsStillToBeTold()) return false;
            if (UndoRecovery.SettleAtOnce(record, stepsRoot, writer, _journal, _trail, _seams, _places, wish) is not { } result) return false;
            named = result.VersionsNamed;
            NameWhatIsNoPage(record.Step, stepsRoot);
            isClosed = true;
            return NothingIsStillHidden(record.Step);
        }, wait: _finishWait);
        if (!isSettled && !isClosed) return null;   // closed by this very work: its rules are kept true below, whatever is still to be told
        _journal.Memory.ForgetLeftToTheTeacher(UndoRecovery.AbandonedKeyOf(_journal, seq, UndoStepState.Begun, left.Process));
        if (step is not null) Rederive(step.Ops, stepsRoot);
        if (!isSettled) return null;
        var versions = new List<UndoKeptVersion>(UndoVersionsKept.Told(seen, stepsRoot));
        foreach (UndoKeptVersion version in named)
        {
            if (!versions.Any(other => string.Equals(other.KeptFile, version.KeptFile, StringComparison.OrdinalIgnoreCase))) versions.Add(version);
        }
        return versions;

        // Something else has named a version, and only a button may tell of it.
        bool IsStillToBeTold() => silently && UndoVersionsKept.Told(seen, stepsRoot).Count > 0;

        // A version another program holds open cannot be named now: the change stands, and the next press names it and tells of it.
        bool NothingIsStillHidden(UndoStep closed) => UndoVersionsKept.Hidden(closed, [], stepsRoot, _journal).Count == 0;
    }

    /// <summary>
    /// Another program's version of a file that is no page, still hidden
    /// beside it once a button has settled the step, gets a name the teacher
    /// can see (<c>undo.rule.aRaceOnOneFile</c>). A page's has its name already
    /// (<see cref="UndoVersionsKept.NameEach"/>).
    /// </summary>
    private void NameWhatIsNoPage(UndoStep step, string root)
    {
        foreach (string path in step.Paths)
        {
            if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
            string file = FullPath(root, path);
            int slash = path.LastIndexOf('/');
            string folder = slash < 0 ? "" : path[..(slash + 1)];
            foreach (string kept in UndoRecovery.KeptOriginalFiles(step, file))
            {
                if (UndoSwap.IsACopyOfItsPlace(kept, file)) continue;
                UndoSwap.RenameToAVisibleName(kept, file, isAPage: false, keptAs =>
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
