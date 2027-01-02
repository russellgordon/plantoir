using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 S4b (the mac's <c>UndoRestoreBackupStep</c>, u7-5b and u7-5c):
/// Restore from Backup of a whole course is ONE step, <c>restoreFromBackup</c>,
/// <c>madeBy: menu</c>, <c>holds: course</c>, no section, begun once the
/// backup is unpacked, checked, its pictures in and the third refusal asked,
/// before the record goes <c>swapping</c> (which names it), and closed after
/// the swap. Over a course that is there: one <c>replaceContents</c> at
/// <c>courses/&lt;CODE&gt;</c> (before: the safety archive, with what it leaves
/// out held; after: the backup). As an arrival: one <c>createTree</c> held by
/// the backup where it is in Backups (never moved). Plus <c>storeHeld</c> for
/// a small backup's pictures. An arrival also says, on the reference shelf, that
/// it is in no made group (#827), so it never inherits the group of the course
/// that had its folder name: one <c>editJSON</c> for each member that changes,
/// written once the step is begun, in the shelf's lock.
/// Restore from Archive over a course that is there (#1162) is the first
/// shape, action <c>restoreFromArchive</c>, whose after is the teacher's
/// archive, and one <c>move</c> more: that archive out of Archived.
/// </summary>
internal sealed class UndoRestoreBackupStep
{
    // MARK: - Stored properties

    /// <summary>The step's action.</summary>
    internal const string ActionKey = "restoreFromBackup";

    /// <summary>The action of a restore from Archived over a course that is there.</summary>
    internal const string FromArchivedActionKey = "restoreFromArchive";

    private readonly string _root;
    private readonly string _code;
    private readonly string _backup;
    private readonly string? _archive;
    private readonly bool _isSmall;

    /// <summary>
    /// Restore from Archive over a course that is there (#1162): the zip
    /// restored from is the teacher's archive, which the step moves from
    /// Archived to this place in the held place. Null for a backup, which stays.
    /// </summary>
    private string? _archiveHeldAt;
    private readonly bool _fromArchived;
    private bool _archiveIsHeld;
    private readonly UndoForThisProcess? _undo;
    private UndoDoor? _door;
    private long? _seq;
    private string? _leftOutZip;

    /// <summary>The course's materials in the backup, when their folder is gone (#1257).</summary>
    private MaterialsComingBack? _materials;

    /// <summary>The course as it lands, in a zip of its own, when that is not as the backup holds it: its materials have a new folder.</summary>
    private string? _ownZip;

    /// <summary>The shelf's change as planned, then as written: what the file held and what it holds after (null: none).</summary>
    private (byte[] Before, byte[] After)? _shelf;

    // MARK: - Computed properties

    /// <summary>The step's number once begun, else null.</summary>
    internal long? Seq => _seq;

    /// <summary>What the teacher is told of the course's materials, or null.</summary>
    internal MaterialsNews? Materials { get; private set; }

    private string Place => "courses/" + _code;

    private string CoursesDirectory => Path.Combine(_root, "courses");

    // MARK: - Initializer

    internal UndoRestoreBackupStep(string workingFolder, string courseCode, string backupZip, string? safetyArchive, bool isSmall, UndoForThisProcess? undo, bool fromArchived = false)
    {
        _root = Path.GetFullPath(workingFolder);
        _code = courseCode;
        _backup = Path.GetFullPath(backupZip);
        _archive = safetyArchive is null ? null : Path.GetFullPath(safetyArchive);
        _isSmall = isSmall;
        _undo = undo;
        _fromArchived = fromArchived;
        if (fromArchived)
            _archiveHeldAt = Path.Combine(_root, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar), Path.GetFileName(_backup));
    }

    // MARK: - Functions

    /// <summary>
    /// The begin (<see cref="RestoreSwap.Hooks.BeginTheStep"/>): the step's
    /// <c>&lt;computer id&gt;-&lt;seq&gt;</c>, or null when no step is made (a
    /// course folder there with no safety archive: set aside). A list that
    /// cannot take it refuses the restore with nothing moved.
    /// </summary>
    internal string? Begin(string payload, bool isAnArrival)
    {
        try { return BeginWithTheMaterials(payload, isAnArrival); }
        catch
        {
            _materials?.TakeAway();
            LetGoOfTheLeftOutZip();
            throw;
        }
    }

    private string? BeginWithTheMaterials(string payload, bool isAnArrival)
    {
        string courseFolder = Path.Combine(_root, "courses", _code);
        _materials = MaterialsComingBack.Plan(payload, courseFolder);
        Materials = _materials?.News;
        // A backup outside the working folder cannot be named by a step: no step (set aside; Backups is inside it).
        if ((!isAnArrival && _archive is null) || !IsInsideTheWorkingFolder(_backup))
        {
            _materials?.Put();
            return null;
        }
        if (_fromArchived && _materials is null && MaterialsComingBack.FolderKept(payload, courseFolder) is { } kept)
        {
            // It holds more than the folder that is kept, so it stays in Archived, and the step holds the course by it there.
            _archiveHeldAt = null;
            Materials = new MaterialsNews(kept, ArchiveIsKept: true);
        }
        if (_materials is { IsInstead: true }) _ownZip = CourseRestorer.HoldItAsItLands(payload, _code, _root);
        JsonObject op;
        var blobs = new List<byte[]>();
        // The shelf's lock before the list's, as every change to the shelf takes them.
        using ReferenceShelfStore.HeldLock? shelfLock = isAnArrival && File.Exists(ReferenceShelfStore.FilePath(CoursesDirectory))
            ? ReferenceShelfStore.HeldLock.Take(CoursesDirectory) : null;
        if (isAnArrival)
        {
            if (UndoTreeReading.Read(payload, UndoListingRules.ForPlace(Place)) is not UndoTreeReading.Tree tree)
                throw Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, _code));
            blobs.Add(tree.Listing.Bytes);
            op = new JsonObject
            {
                ["kind"] = UndoOp.CreateTree, ["path"] = Place, ["listingSha"] = tree.Listing.Sha,
                ["blobs"] = new JsonArray(tree.Listing.Sha),
                // The backup where it is: no move of it, so it stays in Backups both ways.
                ["heldBy"] = new JsonObject
                {
                    ["zip"] = CourseArchiver.RelativeTo(_root, _ownZip ?? _backup), ["identity"] = CourseArchiver.IdentityOf(_ownZip ?? _backup),
                    ["inZip"] = Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)),
                },
            };
        }
        else
        {
            UndoTreeListing? listingBefore = UndoReplaceContents.Listing(courseFolder);
            UndoTreeListing? listingAfter = UndoReplaceContents.Listing(payload);
            if (listingBefore is null || listingAfter is null)
                throw Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, _code));
            blobs.Add(listingBefore.Bytes);
            blobs.Add(listingAfter.Bytes);
            op = new JsonObject
            {
                ["kind"] = UndoOp.ReplaceContents, ["path"] = Place,
                ["before"] = Side(_archive!, Path.GetFileName(Path.TrimEndingDirectorySeparator(courseFolder)), listingBefore.Sha),
                ["after"] = Side(_ownZip ?? _backup, Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)), listingAfter.Sha, leftAt: _ownZip is null ? _archiveHeldAt : null),
                ["blobs"] = new JsonArray(listingBefore.Sha, listingAfter.Sha),
            };
            CourseArchiver.HeldBeside held = CourseArchiver.HoldWhatTheArchiveLeavesOut(courseFolder, _archive!, _root);
            _leftOutZip = held.Zip;
            if (held.Zip is not null)
                op["leftOut"] = new JsonObject { ["zip"] = CourseArchiver.RelativeTo(_root, held.Zip), ["identity"] = CourseArchiver.IdentityOf(held.Zip) };
            if (held.AddOns.Count > 0)
            {
                var ids = new JsonArray();
                foreach (string id in held.AddOns) ids.Add(id);
                op["addOns"] = ids;
            }
        }
        var ops = new JsonArray(op);
        if (_archiveHeldAt is { } heldAt && !isAnArrival)
        {
            // After the contents, which are moved first both ways (undoJournal.opKinds.replaceContents).
            ops.Add(new JsonObject
            {
                ["kind"] = UndoOp.Move, ["from"] = CourseArchiver.RelativeTo(_root, _backup), ["to"] = CourseArchiver.RelativeTo(_root, heldAt),
                ["sha"] = UndoCheck.Sha(File.ReadAllBytes(_backup)),
            });
        }
        if (_materials?.Op(_root, CourseArchiver.RelativeTo(_root, isAnArrival ? _backup : _archiveHeldAt ?? _backup), CourseArchiver.IdentityOf(_backup)) is { } planned)
        {
            ops.Add(planned.Op);
            blobs.Add(planned.Listing);
        }
        if (shelfLock is not null)
        {
            foreach (UndoMemberChange change in PlanTheShelf(shelfLock)) ops.Add(change.Op("courses/.internal/" + ReferenceShelfStore.FileName));
        }
        var draft = new UndoOpsDraft
        {
            ActionKey = _fromArchived ? FromArchivedActionKey : UndoRestoreBackupStep.ActionKey,
            MadeBy = "menu",
            WorkingFolder = _root,
            Course = _code,
            Class = "A",
            Holds = "course",
            Ops = ops,
            Blobs = blobs,
            PicturesToHold = PicturesToHold(),
        };
        UndoOutcome begun;
        try
        {
            _door = _undo?.Door() ?? UndoLists.Current.ForWorkingFolder(_root).Door();
            begun = _door.BeginOnly(draft);
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            begun = new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep);
        }
        if (begun.Kind == UndoOutcomeKind.Applied)
        {
            _seq = begun.Seq;
            WriteTheShelf();
            HoldTheArchive();
            PutTheMaterials();
            return $"{_door.Journal.ComputerId()}-{_seq}";
        }
        LetGoOfTheLeftOutZip();
        if (begun.Kind == UndoOutcomeKind.AnotherChangeIsUnderWay) throw new UndoStepAnotherChangeException(begun.ListIsBusy);
        throw Refused(begun.Refusal ?? new UndoRefusal(UndoRefusalKind.CouldNotWrite));
    }

    /// <summary>
    /// Whether <paramref name="step"/> is Restore from Backup's arrival (the
    /// mac's <c>isAnArrival</c>): a <c>restoreFromBackup</c> step with a
    /// <c>createTree</c> of one course, held by its backup.
    /// </summary>
    internal static bool IsAnArrival(UndoStep step)
    {
        if (step.ActionKey != ActionKey) return false;
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.CreateTree || op.HeldBy is null || op.Path is not { } path) continue;
            if (path.StartsWith("courses/", StringComparison.Ordinal) && !path["courses/".Length..].Contains('/')) return true;
        }
        return false;
    }

    /// <summary>The close after the restore: <c>applied</c>, or how it stopped.</summary>
    internal void Close(Exception? error)
    {
        if (_seq is not long seq || _door is null)
        {
            if (error is not null and not RestoreSwap.Failure.StoppedPartWay) _materials?.TakeAway();
            return;
        }
        if (error is null)
        {
            _door.CloseBegun(seq, "applied");
            if (_shelf is not null) ReferenceShelfStore.SayItChanged(CoursesDirectory);
            return;
        }
        if (error is RestoreSwap.Failure.StoppedPartWay)
        {
            // The teacher's archive is in Archived again, to be restored from again.
            PutTheArchiveBack();
            _door.CloseBegun(seq, "interrupted", "begin", UndoRestoreSetAside.Reason, [Place]);
            return;
        }
        PutTheShelfBack();
        PutTheArchiveBack();
        _materials?.TakeAway();
        _door.CloseBegun(seq, "failed", "begin", "actionStopped");
        LetGoOfTheLeftOutZip();
    }

    /// <summary>
    /// What the shelf's file must say for a course filed by its school year:
    /// each member that changes. Nothing to change: none. A shelf that cannot
    /// be written stops nothing, and the trail says so.
    /// </summary>
    private List<UndoMemberChange> PlanTheShelf(ReferenceShelfStore.HeldLock held)
    {
        ReferenceShelfStore.Decision decision = !held.IsHeld
            ? ReferenceShelfStore.Decision.Refused(ReferenceGroupWording.CouldNotSaveGroups)
            : ReferenceShelfStore.Decide(CoursesDirectory, arrangement =>
            {
                arrangement.Placements.Remove(_code);
                arrangement.KeptPlacementEntries.Remove(_code);
                return null;
            });
        if (decision.Refusal is { } sentence)
        {
            ReferenceShelfStore.NoteNotChanged($"record which group {_code} is in", sentence);
            return [];
        }
        if (decision.NewBytes is not { } wanted || decision.Over is not { } read) return [];
        if (ReferenceShelfStore.MembersMoved(read, wanted) is not { } moved)
            throw Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, _code));
        _shelf = (read, moved.Bytes);
        return moved.Changes;
    }

    /// <summary>The planned change written, the step begun: the course is never seen before its place is.</summary>
    private void WriteTheShelf()
    {
        if (_shelf is not { } planned) return;
        try { SharedMediaStore.WriteWhole(planned.After, ReferenceShelfStore.FilePath(CoursesDirectory)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaProblem)
        {
            _shelf = null;
            _door!.CloseBegun(_seq!.Value, "failed", "begin", "actionStopped");
            _seq = null;
            throw Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite));
        }
    }

    /// <summary>
    /// The teacher's archive moved out of Archived once the step is begun and
    /// before the first move of the course, so a stop in between leaves the
    /// archive alone to put back. It is unpacked and checked by now. One that
    /// cannot be moved refuses the restore with nothing changed.
    /// </summary>
    private void HoldTheArchive()
    {
        if (_archiveHeldAt is not { } heldAt) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(heldAt)!);
            HeldFiles.WhileHeld(() => File.Move(_backup, heldAt), _backup);
            _archiveIsHeld = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _door!.CloseBegun(_seq!.Value, "failed", "begin", "actionStopped");
            _seq = null;
            LetGoOfTheLeftOutZip();
            throw Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite));
        }
    }

    /// <summary>The materials in their place once the step is begun and before the first move of the course. When they cannot be put there the restore is refused with nothing changed.</summary>
    private void PutTheMaterials()
    {
        try { _materials?.Put(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            PutTheShelfBack();
            PutTheArchiveBack();
            _door!.CloseBegun(_seq!.Value, "failed", "begin", "actionStopped");
            _seq = null;
            throw;
        }
    }

    /// <summary>The restore did not go ahead, or stopped part way: the archive back in Archived. One that will not move now goes back when the step leaves the list.</summary>
    private void PutTheArchiveBack()
    {
        if (!_archiveIsHeld || _archiveHeldAt is not { } heldAt) return;
        try
        {
            HeldFiles.WhileHeld(() => File.Move(heldAt, _backup), heldAt);
            _archiveIsHeld = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The arrival did not go ahead: the shelf as it was, if it still holds what the arrival wrote.</summary>
    private void PutTheShelfBack()
    {
        if (_shelf is not { } written) return;
        _shelf = null;
        string path = ReferenceShelfStore.FilePath(CoursesDirectory);
        using ReferenceShelfStore.HeldLock held = ReferenceShelfStore.HeldLock.Take(CoursesDirectory);
        try
        {
            if (File.ReadAllBytes(path).AsSpan().SequenceEqual(written.After)) SharedMediaStore.WriteWhole(written.Before, path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaProblem) { }
    }

    private bool IsInsideTheWorkingFolder(string full)
    {
        string relative = Path.GetRelativePath(_root, full);
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    /// <param name="leftAt">Where the step leaves the zip, when it moves it: named there (a rename keeps its identity).</param>
    private JsonObject Side(string zip, string inZip, string listingSha, string? leftAt = null) => new()
    {
        ["zip"] = CourseArchiver.RelativeTo(_root, leftAt ?? zip), ["identity"] = CourseArchiver.IdentityOf(zip),
        ["inZip"] = inZip, ["listingSha"] = listingSha,
    };

    /// <summary>A small backup's pictures, held in the store while the step is on the list (as Delete Backup's).</summary>
    private HashSet<string> PicturesToHold()
    {
        var pictures = new HashSet<string>(StringComparer.Ordinal);
        if (!_isSmall) return pictures;
        try
        {
            var list = new SharedMediaStore(Path.Combine(_root, "courses")).ListOfBackupNamed(Path.GetFileName(_backup), _backup);
            pictures.UnionWith(list.Checksums);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaProblem) { }
        return pictures;
    }

    /// <summary>The zips the step made, deleted while no step names them.</summary>
    private void LetGoOfTheLeftOutZip()
    {
        foreach (string? zip in new[] { _leftOutZip, _ownZip })
        {
            if (zip is null) continue;
            try { File.Delete(zip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _leftOutZip = null;
        _ownZip = null;
    }

    private static UndoStepRefusedException Refused(UndoRefusal refusal) => new(refusal, "the list of changes could not take the step");
}
