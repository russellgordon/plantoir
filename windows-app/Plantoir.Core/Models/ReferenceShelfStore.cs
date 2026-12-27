using System.Text;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The Reference Courses shelf's file, read and written (#827; the mac's
/// <c>ReferenceShelfStore</c>; <c>file-formats.json → referenceShelf</c>).
///
/// <para><b>The one rule here: the file is changed by one process at a time,
/// whole or not at all, and one that cannot be read is never written.</b>
/// Every change takes <see cref="HeldLock"/> first, reads the file fresh
/// inside it, decides, and is made through the Undo door while the lock is
/// still held: always this lock, then the list's.</para>
/// </summary>
public static class ReferenceShelfStore
{
    // ---- The shapes ----------------------------------------------------------------

    public enum OutcomeKind { Refused, Unchanged, Changed }

    /// <summary>How a change ended; <see cref="Sentence"/> is a refusal's, for the teacher.</summary>
    public sealed record Outcome(OutcomeKind Kind, string? Sentence = null);

    /// <summary>A group made: its id, or the sentence refusing it; and the sentence refusing the move asked for with it.</summary>
    public sealed record MadeOutcome(string? GroupId, string? Refusal, string? MoveRefusal = null);

    /// <summary>A course to move into a group as it is made, and the shelf it is moved on.</summary>
    public sealed record Moving(ReferenceShelf.Entry Entry, IReadOnlyList<ReferenceShelf.Entry> Entries);

    /// <summary>Start the Groups Again's end: the name the old file was kept under (null when there was nothing to do), or the refusal.</summary>
    public sealed record StartedAgain(string? KeptAs, string? Refusal);

    /// <summary>
    /// The shelf's own lock, held until it is disposed. The mac locks the
    /// folder <c>courses/.internal</c>, which <c>LockFileEx</c> refuses on
    /// Windows (<see cref="SharedMediaLock.RecordTurn(string)"/>), so it is a
    /// file in that folder, <see cref="LockFileName"/>: waited for, granted by
    /// the system, let go when the process holding it ends, and the same for
    /// the app, the scheduled deploys and <c>plantoir-mcp.exe</c>.
    /// </summary>
    internal sealed class HeldLock : IDisposable
    {
        private readonly SharedMediaLock _held;

        private HeldLock(SharedMediaLock held) => _held = held;

        /// <summary>False when the lock could not be had at all (no folder to keep it in, or a disk that refuses it).</summary>
        internal bool IsHeld => _held.IsHeld;

        /// <summary>Waits for any other change to the shelf, then holds it. Never makes a folder.</summary>
        internal static HeldLock Take(string coursesDirectory, Action? whenQueued = null) =>
            new(SharedMediaLock.RecordTurn(Path.Combine(coursesDirectory, ".internal", LockFileName), whenQueued));

        public void Dispose() => _held.Dispose();
    }

    /// <summary>What a change comes to, decided inside the lock and before anything is written.</summary>
    internal sealed record Decision(string? Refusal, byte[]? NewBytes, byte[]? Over)
    {
        internal static readonly Decision Unchanged = new(null, null, null);
        internal static Decision Refused(string sentence) => new(sentence, null, null);
        internal static Decision Write(byte[] newBytes, byte[]? over) => new(null, newBytes, over);

        internal bool Writes => NewBytes is not null;
    }

    // ---- Stored properties ---------------------------------------------------------

    public const string FileName = "reference-shelf.json";
    public const string LockFileName = "reference-shelf.lock";

    public const string NewGroupAction = "newReferenceGroup";
    public const string RenameGroupAction = "renameReferenceGroup";
    public const string MoveToGroupAction = "moveToReferenceGroup";
    public const string RemoveGroupAction = "removeReferenceGroup";
    public const string StartAgainAction = "startReferenceGroupsAgain";

    /// <summary>The hidden folder a replaced course waits in; one there keeps its placement (<c>referenceShelf.writing.folderIsThere</c>).</summary>
    internal const string ReplacingPrefix = ".plantoir-replacing-";

    /// <summary>Raised with the courses folder's path once a change is written, so every window on that folder draws its shelf again. On the thread that wrote.</summary>
    public static event Action<string>? Changed;

    // ---- Reading -------------------------------------------------------------------

    public static string FilePath(string coursesDirectory) => Path.Combine(coursesDirectory, ".internal", FileName);

    /// <summary>The file as it is now. A folder at its place, or one the system will not hand over, is there and cannot be read.</summary>
    public static ReferenceShelf.Reading Read(string coursesDirectory) => ReadWithBytes(coursesDirectory).Reading;

    private static (ReferenceShelf.Reading Reading, byte[]? Bytes) ReadWithBytes(string coursesDirectory)
    {
        string path = FilePath(coursesDirectory);
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            return (ReferenceShelf.Read(bytes), bytes);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return (ReferenceShelf.Reading.Of(ReferenceShelf.ReadingKind.Absent), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (ReferenceShelf.Reading.Of(ReferenceShelf.ReadingKind.Unreadable), null);
        }
    }

    // ---- One change ----------------------------------------------------------------

    /// <summary>
    /// The one door every teacher's change goes through: locked, read,
    /// decided by <paramref name="apply"/> (which returns a refusal or null),
    /// and made as one step with no course.
    /// </summary>
    internal static Outcome Change(string coursesDirectory, string action, UndoForThisProcess? undo, UndoDoor? door,
                                   Func<ReferenceShelf.Arrangement, string?> apply)
    {
        try { Directory.CreateDirectory(Path.Combine(coursesDirectory, ".internal")); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Outcome(OutcomeKind.Refused, ReferenceGroupWording.CouldNotSaveGroups);
        }
        using HeldLock held = HeldLock.Take(coursesDirectory);
        if (!held.IsHeld) return new Outcome(OutcomeKind.Refused, ReferenceGroupWording.CouldNotSaveGroups);

        Decision decision = Decide(coursesDirectory, apply);
        if (decision.Refusal is { } sentence) return new Outcome(OutcomeKind.Refused, sentence);
        if (!decision.Writes) return new Outcome(OutcomeKind.Unchanged);
        try
        {
            UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("menu", action), WorkingFolderOf(coursesDirectory), undo, door);
            PlanWrite(step, coursesDirectory, decision);
            step.Make();
        }
        catch (Exception error) when (IsARefusedWrite(error))
        {
            return new Outcome(OutcomeKind.Refused, ReferenceGroupWording.CouldNotSaveGroups);
        }
        return new Outcome(OutcomeKind.Changed);
    }

    /// <summary>
    /// What <paramref name="apply"/> comes to on the file as it is now: call
    /// it only inside the lock. A placement or an archive's entry whose own
    /// thing has gone is left out of whatever is written.
    /// </summary>
    internal static Decision Decide(string coursesDirectory, Func<ReferenceShelf.Arrangement, string?> apply)
    {
        (ReferenceShelf.Reading reading, byte[]? onDisk) = ReadWithBytes(coursesDirectory);
        if (reading.Refusal is { } refusal) return Decision.Refused(refusal);
        ReferenceShelf.Arrangement arrangement = reading.Arrangement.Copy();
        if (apply(arrangement) is { } refused) return Decision.Refused(refused);

        // Listed once for the change, not once for each entry.
        HashSet<string>? archives = arrangement.ArchivedGroups.Count == 0 ? [] : ArchiveNames(coursesDirectory);
        ReferenceShelf.Prune(arrangement, folder => FolderIsThere(folder, coursesDirectory),
            archive => archives is null || archives.Contains(archive));

        if (onDisk is null && arrangement.IsEmpty) return Decision.Unchanged;
        UndoJson.Members wanted = ReferenceShelf.Written(arrangement);
        // Nothing moved: the file stays exactly as it is, a layout written by hand included.
        if (onDisk is not null && UndoJson.Same(ReferenceShelf.Written(reading.Arrangement), wanted)) return Decision.Unchanged;
        byte[]? bytes = ReferenceShelf.Encoded(wanted);
        return bytes is null ? Decision.Refused(ReferenceGroupWording.CouldNotSaveGroups) : Decision.Write(bytes, onDisk);
    }

    /// <summary>The shelf file with nothing on it yet, which a new file is spelled from (<c>referenceShelf.writing.newFile.start</c>, #1143).</summary>
    internal const string NewFileStart = "{\n  \"version\": 1,\n  \"groups\": [],\n  \"placements\": {}\n}";

    /// <summary>
    /// The bytes of a NEW shelf file that says what <paramref name="newBytes"/>
    /// says (#1143, the mac's <c>newFileBytes</c>): <see cref="NewFileStart"/>
    /// with each member put in by the member rule. An Undo takes a made file
    /// back only while its bytes are exactly these, and the Undo of every later
    /// change puts members back in the member rule's own spelling: a file
    /// spelled any other way would not come back to its bytes, and the Undo of
    /// the change that made it would be refused.
    /// </summary>
    internal static byte[] NewFileBytes(byte[] newBytes) =>
        MembersMoved(System.Text.Encoding.UTF8.GetBytes(NewFileStart), newBytes)?.Bytes ?? newBytes;

    /// <summary>
    /// Plans a decided change into <paramref name="step"/>: a file made whole
    /// where there was none, spelled by <see cref="NewFileBytes"/>, else one <c>editJSON</c> for each member that
    /// changes, a placement or an archive's entry each its own, so an Undo of
    /// one course's move never takes back another's.
    /// </summary>
    internal static void PlanWrite(UndoActionStep step, string coursesDirectory, Decision decision)
    {
        string path = FilePath(coursesDirectory);
        if (decision.NewBytes is not { } newBytes) return;
        if (decision.Over is not { } read)
        {
            step.WriteNewFile(path, NewFileBytes(newBytes));
            return;
        }
        if (MembersMoved(read, newBytes) is { } moved) step.EditJson(path, read, moved.Changes, moved.Bytes);
        else step.EditJson(path, read, [], newBytes);
    }

    /// <summary>Each member that differs, in key order, and the bytes with each moved in turn; null when the member rule cannot move one.</summary>
    internal static (List<UndoMemberChange> Changes, byte[] Bytes)? MembersMoved(byte[] read, byte[] wantedBytes)
    {
        if (UndoJsonMember.TopLevel(read) is not { } onDisk || UndoJsonMember.TopLevel(wantedBytes) is not { } wanted) return null;
        var changes = new List<UndoMemberChange>();
        foreach (string key in KeysOfBoth(onDisk, wanted))
        {
            UndoJson? before = onDisk.Items.GetValueOrDefault(key);
            UndoJson? after = wanted.Items.GetValueOrDefault(key);
            if (UndoJson.Same(before, after)) continue;
            if (key is "placements" or "archivedGroups" && before is UndoJson.Members beforeMap && after is UndoJson.Members afterMap)
            {
                foreach (string name in KeysOfBoth(beforeMap, afterMap))
                {
                    UndoJson? one = beforeMap.Items.GetValueOrDefault(name);
                    UndoJson? other = afterMap.Items.GetValueOrDefault(name);
                    if (!UndoJson.Same(one, other)) changes.Add(new UndoMemberChange([key, name], one, other));
                }
                continue;
            }
            changes.Add(new UndoMemberChange([key], before, after));
        }
        if (changes.Count == 0) return null;
        byte[] bytes = read;
        foreach (UndoMemberChange change in changes)
        {
            if (change.Before is not null && change.Before.Spelled() is null) return null;
            if (change.After is not null && change.After.Spelled() is null) return null;
            UndoOp op = UndoLineOps.Read(change.Op("courses/.internal/" + FileName));
            if (UndoJsonMember.Moved(op, bytes, backward: false) is not { } moved) return null;
            bytes = moved;
        }
        return UndoJson.Same(UndoJsonMember.TopLevel(bytes), wanted) ? (changes, bytes) : null;
    }

    private static List<string> KeysOfBoth(UndoJson.Members first, UndoJson.Members second)
    {
        var keys = new SortedSet<string>(first.Items.Keys, StringComparer.Ordinal);
        keys.UnionWith(second.Items.Keys);
        return new List<string>(keys);
    }

    /// <summary>Whether a course of that folder name is there, or part way through a replace or an import of that name.</summary>
    internal static bool FolderIsThere(string folderName, string coursesDirectory)
    {
        if (folderName.Length == 0 || folderName.IndexOfAny(['/', '\\', ':']) >= 0 || folderName is "." or "..") return false;
        foreach (string name in new[] { folderName, ReplacingPrefix + folderName, ReferenceStaging.StagingName(folderName) })
        {
            string path = Path.Combine(coursesDirectory, name);
            if (Directory.Exists(path) || File.Exists(path)) return true;
        }
        return false;
    }

    /// <summary>Every name in the folders of <c>courses/_backups</c>, the place held for an Undo among them; null when it could not all be listed, so nothing is taken for gone.</summary>
    private static HashSet<string>? ArchiveNames(string coursesDirectory)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string backups = Path.Combine(coursesDirectory, "_backups");
        if (!Directory.Exists(backups)) return names;
        try
        {
            foreach (string folder in Directory.GetDirectories(backups))
            {
                foreach (string item in Directory.GetFileSystemEntries(folder)) names.Add(Path.GetFileName(item));
            }
            return names;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- What the teacher does -----------------------------------------------------

    /// <summary>New Group: made empty, or holding the course it was asked for beside (<paramref name="moving"/>), in one step.</summary>
    public static MadeOutcome MakeGroup(string typed, string coursesDirectory, Moving? moving = null) =>
        MakeGroup(typed, coursesDirectory, moving, undo: null, door: null, newId: null);

    internal static MadeOutcome MakeGroup(string typed, string coursesDirectory, Moving? moving, UndoForThisProcess? undo, UndoDoor? door = null,
                                          string? newId = null)
    {
        string name = ReferenceShelf.NormalizedName(typed);
        string madeId = "";
        MoveResult? moved = null;
        Outcome outcome = Change(coursesDirectory, NewGroupAction, undo, door, arrangement =>
        {
            if (ReferenceShelf.NameProblemFor(typed, renaming: null, arrangement) is { } problem) return problem.Sentence;
            madeId = newId ?? ReferenceShelf.NewGroupId(arrangement);
            arrangement.Groups.Add(new ReferenceShelf.MadeGroup(madeId, name));
            if (moving is not null) moved = ApplyMove(moving.Entry, new ReferenceShelf.Place.Made(madeId), moving.Entries, arrangement);
            return null;
        });
        if (outcome.Sentence is { } refusal)
        {
            NoteNotChanged($"make the group \"{name}\"", refusal);
            return new MadeOutcome(null, refusal);
        }
        ActivityTrail.Note(ActivityTrail.Event.ReferenceGroupMade, $"made the group \"{name}\" on the Reference Courses shelf");
        if (moving is not null && moved is { } result)
        {
            if (result.Refusal is { } moveRefusal) NoteNotChanged($"move {Named(moving.Entry)} to \"{result.To}\"", moveRefusal);
            else if (result.Moved) NoteMoved(moving.Entry, result);
        }
        Changed?.Invoke(coursesDirectory);
        return new MadeOutcome(madeId, null, moved?.Refusal);
    }

    /// <summary>Rename Group, for a made group or the one of courses with no school year. Null when done, or nothing to do; else the sentence.</summary>
    public static string? RenameGroup(ReferenceShelf.Place place, string typed, string coursesDirectory) =>
        RenameGroup(place, typed, coursesDirectory, undo: null);

    internal static string? RenameGroup(ReferenceShelf.Place place, string typed, string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door = null)
    {
        string name = ReferenceShelf.NormalizedName(typed);
        string oldName = "";
        Outcome outcome = Change(coursesDirectory, RenameGroupAction, undo, door, arrangement =>
        {
            if (ReferenceShelf.NameProblemFor(typed, renaming: place, arrangement) is { } problem) return problem.Sentence;
            switch (place)
            {
                case ReferenceShelf.Place.NoYear:
                    oldName = arrangement.NoYearTitle;
                    // "Other" typed back is the default, and is kept as no name.
                    arrangement.NoYearGroupName = name == SchoolYear.OtherGroupName ? null : name;
                    return null;
                case ReferenceShelf.Place.Made made:
                    int at = arrangement.Groups.FindIndex(group => group.Id == made.Id);
                    if (at < 0) return ReferenceGroupWording.CouldNotSaveGroups;
                    oldName = arrangement.Groups[at].Name;
                    arrangement.Groups[at] = new ReferenceShelf.MadeGroup(made.Id, name);
                    return null;
                default:
                    return ReferenceGroupWording.CouldNotSaveGroups;
            }
        });
        if (outcome.Sentence is { } refusal)
        {
            NoteNotChanged($"rename a group to \"{name}\"", refusal);
            return refusal;
        }
        if (outcome.Kind == OutcomeKind.Changed)
        {
            string which = place is ReferenceShelf.Place.NoYear ? " (the group for courses with no school year)" : "";
            ActivityTrail.Note(ActivityTrail.Event.ReferenceGroupRenamed, $"renamed the group \"{oldName}\" to \"{name}\"{which}");
            Changed?.Invoke(coursesDirectory);
        }
        return null;
    }

    /// <summary>Move to Group: into a made group, or back where the course's own school year puts it. Null when done, or already there; else the sentence.</summary>
    public static string? Move(ReferenceShelf.Entry entry, ReferenceShelf.Place target, IReadOnlyList<ReferenceShelf.Entry> entries, string coursesDirectory) =>
        Move(entry, target, entries, coursesDirectory, undo: null);

    internal static string? Move(ReferenceShelf.Entry entry, ReferenceShelf.Place target, IReadOnlyList<ReferenceShelf.Entry> entries,
                                 string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door = null)
    {
        MoveResult moved = new("", "", false, null);
        Outcome outcome = Change(coursesDirectory, MoveToGroupAction, undo, door, arrangement =>
        {
            moved = ApplyMove(entry, target, entries, arrangement);
            return moved.Refusal;
        });
        if (outcome.Sentence is { } refusal)
        {
            NoteNotChanged($"move {Named(entry)} to \"{moved.To}\"", refusal);
            return refusal;
        }
        if (outcome.Kind == OutcomeKind.Changed)
        {
            if (moved.Moved) NoteMoved(entry, moved);
            Changed?.Invoke(coursesDirectory);
        }
        return null;
    }

    private sealed record MoveResult(string From, string To, bool Moved, string? Refusal);

    private static MoveResult ApplyMove(ReferenceShelf.Entry entry, ReferenceShelf.Place target, IReadOnlyList<ReferenceShelf.Entry> entries,
                                        ReferenceShelf.Arrangement arrangement)
    {
        ReferenceShelf.Place from = ReferenceShelf.PlaceOf(entry.FolderName, entry.SchoolYear, arrangement);
        string fromTitle = ReferenceShelf.TitleOf(from, arrangement);
        bool targetIsThere = target is ReferenceShelf.Place.Made wanted
            ? arrangement.GroupWithId(wanted.Id) is not null
            // Another year is Set School Year's, never a move.
            : target == ReferenceShelf.Place.ForYear(entry.SchoolYear);
        if (!targetIsThere) return new MoveResult(fromTitle, "", false, ReferenceGroupWording.CouldNotSaveGroups);
        string toTitle = ReferenceShelf.TitleOf(target, arrangement);
        if (from == target) return new MoveResult(fromTitle, toTitle, false, null);
        if (ReferenceCourse.ShelfTrouble(entry.ShownCode, target, toTitle, Shelved(entries, arrangement), entry.FolderName) is { } trouble)
            return new MoveResult(fromTitle, toTitle, false, trouble);
        if (target is ReferenceShelf.Place.Made made) arrangement.Placements[entry.FolderName] = made.Id;
        else arrangement.Placements.Remove(entry.FolderName);
        return new MoveResult(fromTitle, toTitle, true, null);
    }

    /// <summary>The shelf as the uniqueness rule sees it, each course with the made group it is in.</summary>
    public static List<ReferenceCourse.Shelved> Shelved(IEnumerable<ReferenceShelf.Entry> entries, ReferenceShelf.Arrangement arrangement)
    {
        var result = new List<ReferenceCourse.Shelved>();
        foreach (ReferenceShelf.Entry entry in entries)
        {
            string? madeGroup = (ReferenceShelf.PlaceOf(entry.FolderName, entry.SchoolYear, arrangement) as ReferenceShelf.Place.Made)?.Id;
            result.Add(new ReferenceCourse.Shelved(entry.ShownCode, entry.SchoolYear, entry.FolderName, madeGroup));
        }
        return result;
    }

    /// <summary>
    /// Start the Groups Again: a file that cannot be read is moved aside,
    /// never deleted and never over an earlier one; anything else is left alone.
    /// </summary>
    public static StartedAgain StartAgain(string coursesDirectory) => StartAgain(coursesDirectory, DateTime.Now, undo: null);

    internal static StartedAgain StartAgain(string coursesDirectory, DateTime moment, UndoForThisProcess? undo, UndoDoor? door = null)
    {
        using HeldLock held = HeldLock.Take(coursesDirectory);
        ReferenceShelf.Reading reading = Read(coursesDirectory);
        if (reading.Kind is ReferenceShelf.ReadingKind.Absent or ReferenceShelf.ReadingKind.Read) return new StartedAgain(null, null);
        string refusal = reading.Kind == ReferenceShelf.ReadingKind.Newer
            ? ReferenceGroupWording.ArrangedByANewerPlantoir : ReferenceGroupWording.CouldNotSaveGroups;
        if (reading.Kind == ReferenceShelf.ReadingKind.Unreadable && held.IsHeld)
        {
            string path = FilePath(coursesDirectory);
            string keptName = NameToKeepItUnder(Path.GetDirectoryName(path)!, moment);
            string keptPath = Path.Combine(Path.GetDirectoryName(path)!, keptName);
            try
            {
                UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("menu", StartAgainAction), WorkingFolderOf(coursesDirectory), undo, door);
                if (Directory.Exists(path)) step.MoveFolder(path, keptPath);
                else step.MoveAFile(path, keptPath);
                step.Make();
                ActivityTrail.Note(ActivityTrail.Event.ReferenceGroupsStartedAgain,
                    "started the groups on the Reference Courses shelf again; the arrangement that could not be read "
                    + $"was kept beside it as {keptName}");
                Changed?.Invoke(coursesDirectory);
                return new StartedAgain(keptName, null);
            }
            catch (Exception error) when (IsARefusedWrite(error)) { }
        }
        NoteNotChanged("start the groups again", refusal);
        return new StartedAgain(null, refusal);
    }

    private static string NameToKeepItUnder(string folder, DateTime moment)
    {
        string stem = "reference-shelf.unreadable-" + DateText.Invariant(moment, ArchivedItem.StampFormat);
        string name = stem + ".json";
        for (int attempt = 2; File.Exists(Path.Combine(folder, name)) || Directory.Exists(Path.Combine(folder, name)); attempt++)
            name = $"{stem}-{attempt}.json";
        return name;
    }

    // ---- What every door that lands or removes a course does -----------------------

    /// <summary>
    /// The folders placed in a made group and really there, sorted: what
    /// Remove Group takes to Archived.
    /// </summary>
    public static List<string> FoldersInGroup(string groupId, string coursesDirectory) =>
        FoldersInGroup(groupId, Read(coursesDirectory).Arrangement, coursesDirectory);

    private static List<string> FoldersInGroup(string groupId, ReferenceShelf.Arrangement arrangement, string coursesDirectory)
    {
        var folders = new List<string>();
        foreach (KeyValuePair<string, string> placement in arrangement.Placements)
        {
            if (placement.Value == groupId && FolderIsThere(placement.Key, coursesDirectory)) folders.Add(placement.Key);
        }
        folders.Sort(StringComparer.Ordinal);
        return folders;
    }

    /// <summary>
    /// Plans a group's removal into the step that takes its courses out, inside
    /// the lock: the group and its placements go, and each archive is
    /// remembered with the group (#1002). Refused when the group holds other
    /// courses than were archived. Returns the refusal, or null.
    /// </summary>
    internal static string? PlanGroupRemoval(UndoActionStep step, string groupId, IReadOnlyDictionary<string, string> archiveNamesByFolder,
                                             string coursesDirectory)
    {
        var archived = new List<string>(archiveNamesByFolder.Keys);
        archived.Sort(StringComparer.Ordinal);
        Decision decision = Decide(coursesDirectory, arrangement =>
        {
            if (arrangement.GroupWithId(groupId) is not { } group || !FoldersInGroup(groupId, arrangement, coursesDirectory).SequenceEqual(archived))
                return ReferenceGroupWording.CouldNotSaveGroups;
            arrangement.Groups.Remove(group);
            // An entry kept aside because it repeated this id goes too, or the
            // group would come back under that entry's name.
            arrangement.KeptGroupEntries.RemoveAll(entry =>
                entry is UndoJson.Members members && members.Items.TryGetValue("id", out UndoJson? id) && id is UndoJson.Text text && text.Value == groupId);
            foreach (string folder in new List<string>(arrangement.Placements.Keys))
            {
                if (arrangement.Placements[folder] == groupId) arrangement.Placements.Remove(folder);
            }
            foreach (string archiveName in archiveNamesByFolder.Values) arrangement.ArchivedGroups[archiveName] = group;
            return null;
        });
        if (decision.Refusal is not null) return decision.Refusal;
        PlanWrite(step, coursesDirectory, decision);
        return null;
    }

    /// <summary>
    /// Plans a group's return from Archived into the restore's step, inside
    /// the lock and as ONE change (#1002, the mac's <c>planGroupArrival</c>):
    /// the group with its own id and name, each course's placement in it by
    /// the folder it comes back in, and their archives' entries gone. Refused
    /// when one of the archives is no longer in that group. Returns the
    /// refusal, or null.
    /// </summary>
    internal static string? PlanGroupArrival(UndoActionStep step, ReferenceShelf.MadeGroup group, IReadOnlyDictionary<string, string> archiveNamesByFolder,
                                             string coursesDirectory)
    {
        Decision decision = Decide(coursesDirectory, arrangement =>
        {
            foreach (string archiveName in archiveNamesByFolder.Values)
            {
                if (arrangement.ArchivedGroups.GetValueOrDefault(archiveName)?.Id != group.Id) return ReferenceGroupWording.CouldNotSaveGroups;
            }
            if (arrangement.GroupWithId(group.Id) is null) arrangement.Groups.Add(group);
            foreach ((string folder, string archiveName) in archiveNamesByFolder)
            {
                arrangement.KeptPlacementEntries.Remove(folder);
                arrangement.Placements[folder] = group.Id;
                arrangement.ArchivedGroups.Remove(archiveName);
            }
            return null;
        });
        if (decision.Refusal is not null) return decision.Refusal;
        PlanWrite(step, coursesDirectory, decision);
        return null;
    }

    /// <summary>
    /// Plans a course's arrival, or its removal, into the step that makes it
    /// (<c>groups.arrivals</c>): filed in <paramref name="madeGroupId"/>, or in
    /// no made group at all, so a folder name used again never inherits the
    /// group of the course that had it. Call it inside the lock. True when the
    /// step will change the shelf's file. A shelf that cannot be written stops
    /// nothing: the course lands or goes, and the trail says so.
    /// </summary>
    internal static bool PlanArrival(UndoActionStep step, HeldLock held, string folderName, string? madeGroupId, string coursesDirectory,
                                     string? restoredFromArchive = null)
    {
        string path = FilePath(coursesDirectory);
        // No arrangement: no placement to clear, and no group to put a course in.
        if (!File.Exists(path) && !Directory.Exists(path)) return false;
        Decision decision = !held.IsHeld
            ? Decision.Refused(ReferenceGroupWording.CouldNotSaveGroups)
            : Decide(coursesDirectory, arrangement =>
            {
                if (madeGroupId is not null && arrangement.GroupWithId(madeGroupId) is not null)
                {
                    arrangement.Placements[folderName] = madeGroupId;
                }
                else
                {
                    arrangement.Placements.Remove(folderName);
                    arrangement.KeptPlacementEntries.Remove(folderName);
                }
                if (restoredFromArchive is not null) arrangement.ArchivedGroups.Remove(restoredFromArchive);
                return null;
            });
        if (decision.Refusal is { } sentence)
        {
            NoteNotChanged($"record which group {folderName} is in", sentence);
            return false;
        }
        PlanWrite(step, coursesDirectory, decision);
        return decision.Writes;
    }

    /// <summary>
    /// Lands a finished reference course from its staged folder as ONE step of
    /// the course's own: the shelf's record first, then the folder, so the
    /// course is never seen before its place is written.
    /// </summary>
    internal static void LandAsOneStep(string staged, string folderName, string? madeGroupId, string coursesDirectory, UndoStepMaker maker,
                                       UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        var step = new UndoActionStep(maker, WorkingFolderOf(coursesDirectory), folderName, null, holds: "course", undo, door);
        using HeldLock held = HeldLock.Take(coursesDirectory);
        bool shelfWillChange = PlanArrival(step, held, folderName, madeGroupId, coursesDirectory);
        step.TakeInTree(staged, Path.Combine(coursesDirectory, folderName));
        step.Make();
        if (shelfWillChange) Changed?.Invoke(coursesDirectory);
    }

    // ---- Helpers -------------------------------------------------------------------

    internal static void SayItChanged(string coursesDirectory) => Changed?.Invoke(coursesDirectory);

    internal static void NoteNotChanged(string asked, string sentence) =>
        ActivityTrail.Note(ActivityTrail.Event.ReferenceGroupsNotChanged, $"did not {asked} on the Reference Courses shelf: {sentence}");

    private static void NoteMoved(ReferenceShelf.Entry entry, MoveResult moved) =>
        ActivityTrail.Note(ActivityTrail.Event.ReferenceCourseMovedToAGroup, $"moved {Named(entry)} from \"{moved.From}\" to \"{moved.To}\"");

    private static string Named(ReferenceShelf.Entry entry) => $"{entry.ShownCode} ({entry.FolderName})";

    private static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;

    /// <summary>A step refused or not made, or a disk that would not write: the change did not happen, and is said.</summary>
    private static bool IsARefusedWrite(Exception error) =>
        error is IOException or UnauthorizedAccessException or UndoStepRefusedException or UndoStepAnotherChangeException;
}
