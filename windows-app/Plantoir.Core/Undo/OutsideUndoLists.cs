using System.Text.Json.Nodes;

namespace Plantoir.Core.Undo;

/// <summary>
/// The lists of whole-course changes made outside Undo (#1070, ruling 231; the
/// mac's <c>OutsideUndoLists</c>; <c>file-formats.json</c> →
/// <c>undoJournal.directory</c>): one ordinary list for each change, holding
/// that one change, at <c>undo\outside-undo\&lt;folder id&gt;\&lt;change id&gt;\</c>.
/// It is how a change killed part way is put back or finished, and it goes as
/// soon as the change has ended. Never one of <see cref="UndoLists.EveryList"/>,
/// so no Undo, Redo, clearing or limit ever meets it.
///
/// <para><b>Made once.</b> The folder and its <c>.lock</c> are made by
/// <see cref="NewList"/> and never again
/// (<see cref="UndoJournal.IsMadeOnce"/>). This is the one list whose
/// <c>.lock</c> is deleted: last of its files, under the lock itself, so
/// whoever waited for it finds it gone and works on nothing.</para>
///
/// <para>One for each <see cref="UndoLists"/>: the process's, or a test's own.</para>
/// </summary>
internal sealed class OutsideUndoLists
{
    // ---- Stored properties ----------------------------------------------------------

    /// <summary>How long a folder in which no change ever began is left: its maker may be about to begin.</summary>
    internal static readonly TimeSpan LeftWithNoChangeInIt = TimeSpan.FromDays(1);

    private readonly UndoLists _lists;
    private readonly TimeProvider _clock;

    /// <summary>One for all of them, keyed by each list's own folder, since a list is read through a new object each time.</summary>
    private readonly UndoProcessMemory _memory = new();

    private readonly object _guard = new();

    /// <summary>The lists this process is making a change on now: nothing else of it touches them.</summary>
    private readonly HashSet<string> _beingMadeHere = new(StringComparer.Ordinal);

    /// <summary>The working folders, by id, in which this process has settled a change.</summary>
    private readonly HashSet<string> _settledIn = new(StringComparer.Ordinal);

    /// <summary>One settling at a time in each working folder, never one for all: a second folder opened settles its own.</summary>
    private readonly Dictionary<string, object> _gates = new(StringComparer.Ordinal);

    // ---- Computed properties --------------------------------------------------------

    /// <summary>
    /// A test's seams, for a change's own door, for every settling, and for
    /// the kill points of a list's removal: <c>beforeAnOutsideUndoListGoes</c>,
    /// and <c>whileAnOutsideUndoListGoes</c> before each of its parts, by how
    /// many have gone, the empty folder being the last.
    /// </summary>
    internal UndoSeams? Seams { get; set; }

    /// <summary>A test's: the process a change is written down as made by; this one when null.</summary>
    internal JsonObject? ActingProcess { get; set; }

    // ---- Initializer ----------------------------------------------------------------

    internal OutsideUndoLists(UndoLists lists, TimeProvider clock)
    {
        _lists = lists;
        _clock = clock;
    }

    // ---- Functions: the places ------------------------------------------------------

    /// <summary>
    /// A new change's list, its folder and its lock made, for the working
    /// folder at <paramref name="workingFolder"/>. End it with
    /// <see cref="TheChangeHasEnded"/> on every exit. One that throws leaves nothing.
    /// </summary>
    internal UndoForThisProcess NewList(string workingFolder)
    {
        string id = _lists.IdentityMadeFor(workingFolder);
        UndoForThisProcess list = At(Path.Combine(UndoJournalLocation.OutsideUndoFor(_lists.Root, id), Guid.NewGuid().ToString("D")), workingFolder);
        // Before anything of it is on the disk, so no settling of this process ever meets it half made.
        lock (_guard) _beingMadeHere.Add(KeyOf(list));
        try
        {
            Directory.CreateDirectory(list.Folder);
            using var made = new FileStream(list.Journal.LockPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        }
        catch
        {
            TheChangeHasEnded(list);
            throw;
        }
        return list;
    }

    /// <summary>The changes of one working folder on the disk now.</summary>
    /// <param name="lookedForAt">Where the folder is open now, or null to look as a launch does (its own path, then Open Recent).</param>
    internal IReadOnlyList<UndoForThisProcess> ListsFor(string folderId, string? lookedForAt = null) =>
        FoldersIn(UndoJournalLocation.OutsideUndoFor(_lists.Root, folderId)).Select(folder => At(folder, lookedForAt)).ToList();

    /// <summary>Every change of every working folder on the disk now, as a launch looks for them.</summary>
    internal IReadOnlyList<UndoForThisProcess> EveryList() =>
        FoldersIn(UndoJournalLocation.OutsideUndo(_lists.Root)).SelectMany(folder => ListsFor(Path.GetFileName(folder))).ToList();

    private static IReadOnlyList<string> FoldersIn(string folder)
    {
        try { return Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal).ToList(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private UndoForThisProcess At(string folder, string? lookedForAt) =>
        new(folder, _lists.Trail, _clock, _lists.Maintainers, _memory, isMadeOnce: true, lookedForAt: lookedForAt) { Seams = Seams };

    private static string KeyOf(UndoForThisProcess list) => UndoProcessMemory.KeyOf(list.Folder);

    /// <summary>The id of the working folder a change's list belongs to: the name of the folder it is in.</summary>
    private static string FolderIdOf(UndoForThisProcess list) =>
        Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(list.Folder)))!.ToLowerInvariant();

    private bool IsBeingMadeHere(UndoForThisProcess list)
    {
        lock (_guard) return _beingMadeHere.Contains(KeyOf(list));
    }

    private object GateOf(string folderId)
    {
        lock (_guard)
        {
            if (!_gates.TryGetValue(folderId, out object? gate)) _gates[folderId] = gate = new object();
            return gate;
        }
    }

    // ---- Functions: when a change ends ----------------------------------------------

    /// <summary>
    /// The change on <paramref name="list"/> has ended, however it ended: its
    /// list goes, unless something on it is still in flight, which keeps its
    /// way back for the next opening, launch or change of the course.
    /// </summary>
    internal void TheChangeHasEnded(UndoForThisProcess list)
    {
        try
        {
            if (Seams?.Stops("beforeAnOutsideUndoListGoes", -1) != true) RemoveIfItHasEnded(list, itsMakerIsDone: true);
        }
        finally
        {
            lock (_guard) _beingMadeHere.Remove(KeyOf(list));
        }
    }

    /// <summary>
    /// Takes the list away when its change has ended, judged under its lock.
    /// Never throws: one held by another process, or that cannot be read or
    /// deleted now, is left for the next launch and nothing is shown.
    /// </summary>
    /// <param name="itsMakerIsDone">The change's own process asks, its work over: a folder no change began in goes at once.</param>
    internal void RemoveIfItHasEnded(UndoForThisProcess list, bool itsMakerIsDone = false)
    {
        bool onlyTheFolderIsLeft = false;
        try
        {
            list.Journal.WithLock(writer =>
            {
                if (HasEnded(writer.Folded, list, itsMakerIsDone)) onlyTheFolderIsLeft = TakeTheFilesAway(list);
            });
        }
        catch (UndoJournalException gone) when (gone.Failure == UndoJournalFailure.ListIsGone)
        {
            // Gone already, or a removal cut short once the lock had gone.
            onlyTheFolderIsLeft = itsMakerIsDone || IsLongUnused(list);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        if (!onlyTheFolderIsLeft) return;
        // After the hold, since the lock's own handle is open until it ends. Only ever an empty folder.
        try { Directory.Delete(list.Folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Nothing in flight or unreadable, and the process that made it gone or this one; a folder with no change in it only once long unused.</summary>
    private bool HasEnded(UndoFolded folded, UndoForThisProcess list, bool itsMakerIsDone)
    {
        if (folded.Barriers.Count > 0 || folded.Steps.Values.Any(step => step.IsInFlight)) return false;
        if (itsMakerIsDone) return true;
        // Between "made" and its removal the list is its maker's to take away.
        if (folded.Steps.Values.Any(step => step.Process is { } maker && !IsThisProcess(maker) && list.Journal.IsAlive(maker))) return false;
        return folded.Steps.Count > 0 || IsLongUnused(list);
    }

    private static bool IsThisProcess(UndoProcess process) => process.Pid == Environment.ProcessId;

    private bool IsLongUnused(UndoForThisProcess list)
    {
        try
        {
            DateTime newest = Directory.GetLastWriteTimeUtc(list.Folder);
            foreach (string item in Directory.EnumerateFileSystemEntries(list.Folder, "*", SearchOption.AllDirectories))
            {
                DateTime written = File.GetLastWriteTimeUtc(item);
                if (written > newest) newest = written;
            }
            return _clock.GetUtcNow().UtcDateTime - newest > LeftWithNoChangeInIt;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Everything in the list's folder, under its lock and in this order: the
    /// content and <c>computer-id</c>; the segments, oldest first; the lock.
    /// Cut short anywhere, what is left reads as a change that ended or as no
    /// change at all, never as one in flight. False when a file would not go:
    /// one line on the activity record, and the rest is left for the next launch.
    /// </summary>
    private bool TakeTheFilesAway(UndoForThisProcess list)
    {
        try
        {
            IReadOnlyList<string> segments = list.Journal.Segments().Select(segment => segment.Path).ToList();
            List<string> parts = Directory.EnumerateFileSystemEntries(list.Folder)
                .Where(part => !IsSameName(part, list.Journal.LockPath) && !segments.Any(segment => IsSameName(part, segment)))
                .Order(StringComparer.Ordinal).ToList();
            parts.AddRange(segments);
            parts.Add(list.Journal.LockPath);
            int gone = 0;
            foreach (string part in parts)
            {
                if (Seams?.Stops("whileAnOutsideUndoListGoes", gone) == true) return false;
                if (Directory.Exists(part)) Directory.Delete(part, recursive: true);
                else File.Delete(part);
                gone++;
            }
            return Seams?.Stops("whileAnOutsideUndoListGoes", gone) != true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UndoRecovery.SayAnError(list.Trail, list.Memory, KeyOf(list) + "#" + UndoRecovery.RemovingAnUnusedList,
                                    null, null, UndoRecovery.RemovingAnUnusedList, null, error, UndoRecovery.ListLeftAsItWas);
            return false;
        }
    }

    private static bool IsSameName(string one, string other) =>
        string.Equals(Path.GetFileName(one), Path.GetFileName(other), StringComparison.OrdinalIgnoreCase);

    // ---- Functions: settling what was left --------------------------------------------

    /// <summary>At launch: every change on this computer. Never throws.</summary>
    internal void SettleEveryList(Action<string>? diagnostic = null)
    {
        try
        {
            foreach (UndoForThisProcess list in EveryList()) Settle(list, diagnostic);
        }
        catch (Exception error)
        {
            diagnostic?.Invoke($"undo outside changes were not settled at launch: {error.GetType().Name}: {error.Message}");
        }
    }

    /// <summary>
    /// A window has just opened the folder: its changes, looked for there.
    /// Waits for a settling of the same folder already running, and for no
    /// other folder's. Never throws.
    /// </summary>
    /// <returns>Whether this process has settled a change of the folder, now or at its launch.</returns>
    internal bool SettleAtOpening(string workingFolder)
    {
        try
        {
            if (_lists.ExistingIdentityOf(workingFolder) is not { } id) return false;
            foreach (UndoForThisProcess list in ListsFor(id, workingFolder)) Settle(list);
            // After any settling of this folder that was running: its change may have been the one.
            lock (GateOf(id.ToLowerInvariant()))
            {
                lock (_guard) return _settledIn.Contains(id.ToLowerInvariant());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Before a course's next change outside Undo: what was left of an earlier
    /// one of it is settled first. Throws
    /// <see cref="ChangeOutsideUndoNotPutBackException"/> when that one stopped
    /// for good and still cannot be put back, and
    /// <see cref="UndoStepAnotherChangeException"/> when it is a running
    /// program's, or its list cannot be had now.
    /// </summary>
    internal void SettleBeforeTheNextChange(string workingFolder, string courseCode)
    {
        if (_lists.ExistingIdentityOf(workingFolder) is not { } id) return;
        foreach (UndoForThisProcess list in ListsFor(id, workingFolder))
        {
            // The course is claimed, so one being made here is another course's.
            if (IsBeingMadeHere(list) || !HoldsAChangeOf(list, courseCode)) continue;
            UndoRecoveryRun? run = Settle(list);
            if (!HoldsAChangeOf(list, courseCode)) continue;
            if (run is { NotRun: null } && TheChangeLeftOn(list, courseCode) is { } left && UndoRecovery.MaySettle(left, list.Journal))
                throw new ChangeOutsideUndoNotPutBackException(run.Left?.GetValueOrDefault(left.Seq), workingFolder, courseCode);
            throw new UndoStepAnotherChangeException(false);
        }
    }

    /// <summary>
    /// One list's change settled by content, as every recovery settles
    /// (whole when every file went in, else put back), then the list taken
    /// away once nothing on it is in flight. A change still being made, here
    /// or by another running program, is left to it.
    /// </summary>
    private UndoRecoveryRun? Settle(UndoForThisProcess list, Action<string>? diagnostic = null)
    {
        string id = FolderIdOf(list);
        lock (GateOf(id))
        {
            if (IsBeingMadeHere(list)) return null;
            NoteWhatThisProcessLeft(list);
            UndoRecoveryRun? run = list.RecoverAtLaunch(diagnostic);
            if (run?.StoppedByATest == true) return run;
            if (run is { Settled.Count: > 0 })
            {
                lock (_guard) _settledIn.Add(id);
            }
            RemoveIfItHasEnded(list);
            return run;
        }
    }

    /// <summary>This process is not making it any more, so what it left in flight is anyone's to settle.</summary>
    private static void NoteWhatThisProcessLeft(UndoForThisProcess list)
    {
        if (ReadNow(list) is not { } folded) return;
        foreach (UndoFoldedStep step in folded.Steps.Values.Where(step => step.IsInFlight && step.Process is { } maker && IsThisProcess(maker)))
        {
            string key = UndoRecovery.AbandonedKeyOf(list.Journal, step.Seq, step.State, step.Process!.Pid);
            list.Memory.ForgetLeftToTheTeacher(key);
            list.Memory.NoteAbandoned(key);
        }
    }

    /// <summary>The list as it is now, or null when it cannot be read.</summary>
    private static UndoFolded? ReadNow(UndoForThisProcess list)
    {
        try
        {
            UndoReading reading = list.Journal.Read();
            return reading.IsFresh ? reading.Folded : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether a change of the course may still be in flight on the list: one that cannot be read, or names no course, counts.</summary>
    private static bool HoldsAChangeOf(UndoForThisProcess list, string courseCode) =>
        ReadNow(list) is not { } folded || folded.Barriers.Count > 0 || InFlightOn(folded, courseCode).Any();

    private static UndoFoldedStep? TheChangeLeftOn(UndoForThisProcess list, string courseCode) =>
        ReadNow(list) is { Barriers.Count: 0 } folded ? InFlightOn(folded, courseCode).FirstOrDefault() : null;

    private static IEnumerable<UndoFoldedStep> InFlightOn(UndoFolded folded, string courseCode) =>
        folded.Steps.Values.Where(step => step.IsInFlight
            && (step.Step.Course is not { } course || string.Equals(course, courseCode, StringComparison.OrdinalIgnoreCase)));
}
