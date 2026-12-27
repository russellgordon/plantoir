using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 S5c (the mac's <c>UndoRestoreSectionStep</c>, u7-6b-2): Restore
/// Section N from the menu is ONE step, <c>restoreFromBackup</c>,
/// <c>madeBy: menu</c>, <c>holds: section</c>, section N, begun after every
/// refusal, the unpack and <c>.staged</c>, before the swap's lock, and closed
/// by outcome. Its ops: one <c>replaceContents</c> at
/// <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c> with the restore's own
/// <c>outside</c> list (before: the safety archive, what it leaves out held;
/// after: the backup, or a held zip of what comes back when its pages took
/// the course's form, #1070), then each shared page the restore will write, as
/// planned before the swap.
///
/// <para>#949 S5d (the mac's M6, Round 27 number 1): the assistant window's
/// Restore Section N is ONE step by the same type, key
/// <c>restoreSectionInTheAssistant</c> ("Undo Restore Section"). It makes no
/// safety archive, so both sides are zips the step makes in the held place,
/// each holding the section's folder and every outside path that is there,
/// every item: before, the live course's; after, the backup's section with
/// the outside paths as the live course has them. The list's prune deletes
/// them when the step leaves the list; a step not made or failed deletes them at once.</para>
/// </summary>
internal sealed class UndoRestoreSectionStep
{
    // MARK: - Stored properties

    private readonly string _root;
    private readonly string _code;
    private readonly int _section;
    private readonly string _backup;
    private readonly string? _archive;
    private readonly string _actionKey;
    private readonly List<string> _heldSides = [];
    private readonly UndoForThisProcess? _undo;
    private UndoDoor? _door;
    private long? _seq;
    private string? _leftOutZip;

    /// <summary>Restore in Archived over a section that is there (#1162): the teacher's archive, which the step moves from Archived to this place in the held place. Null for the other restores.</summary>
    private string? _archiveHeldAt;
    private bool _archiveIsHeld;
    private string? _why;

    // MARK: - Computed properties

    /// <summary>The step's number once begun, else null.</summary>
    internal long? Seq => _seq;

    private string Place => "courses/" + _code + "/section" + _section;

    // MARK: - Initializer

    internal UndoRestoreSectionStep(string workingFolder, string courseCode, int section, string backupZip, string safetyArchive, UndoForThisProcess? undo)
        : this(workingFolder, courseCode, section, backupZip, Path.GetFullPath(safetyArchive), UndoRestoreBackupStep.ActionKey, undo)
    {
    }

    private UndoRestoreSectionStep(string workingFolder, string courseCode, int section, string backupZip, string? safetyArchive, string actionKey, UndoForThisProcess? undo)
    {
        _root = Path.GetFullPath(workingFolder);
        _code = courseCode;
        _section = section;
        _backup = Path.GetFullPath(backupZip);
        _archive = safetyArchive;
        _actionKey = actionKey;
        _undo = undo;
    }

    /// <summary>The assistant window's Restore Section N (the mac's <c>init(assistantWindowRestoreOf:)</c>): no safety archive; both sides are held zips made at the begin.</summary>
    internal static UndoRestoreSectionStep ForTheAssistantWindow(string workingFolder, string courseCode, int section, string backupZip, UndoForThisProcess? undo) =>
        new(workingFolder, courseCode, section, backupZip, null, AssistantWindowActionKey, undo);

    /// <summary>
    /// Restore in Archived over a section that is there (#1162, ruling 213
    /// number 1), action <c>restoreFromArchive</c>: the assistant window's
    /// shape, both sides held zips made at the begin with the files outside
    /// the section as they are now, since the archive holds the section's
    /// folder alone; and one <c>move</c> more, the archive out of Archived.
    /// </summary>
    internal static UndoRestoreSectionStep FromArchived(string workingFolder, string courseCode, int section, string archive, UndoForThisProcess? undo)
    {
        var step = new UndoRestoreSectionStep(workingFolder, courseCode, section, archive, null, UndoRestoreBackupStep.FromArchivedActionKey, undo);
        step._archiveHeldAt = Path.Combine(step._root, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar), Path.GetFileName(step._backup));
        return step;
    }

    /// <summary>The assistant window's key: "Undo Restore Section" (Round 27 number 1).</summary>
    internal const string AssistantWindowActionKey = "restoreSectionInTheAssistant";

    // MARK: - Functions

    /// <summary>
    /// The begin: the step's <c>&lt;computer id&gt;-&lt;seq&gt;</c> for the
    /// record. A backup or archive outside the working folder, which no step
    /// can name, refuses the restore. Another change under way throws
    /// <see cref="UndoStepAnotherChangeException"/>; a list that cannot take
    /// the step refuses the restore with nothing moved.
    /// </summary>
    /// <param name="scratch">A folder of the restore's own staging (the assistant window's): the after side is laid out there, and removed again.</param>
    /// <param name="backupHoldsWhatComesBack">False when pages of the unpacked copy took the course's form (#1070): the menu's after side is then a held zip of that copy, as the backup would make Redo bring back the other form.</param>
    internal string Begin(string courseFolder, string payload, IReadOnlyList<CourseRestorer.PlannedPage> pages, string? scratch = null,
                          bool backupHoldsWhatComesBack = true)
    {
        if (!IsInsideTheWorkingFolder(_backup) || (_archive is not null && !IsInsideTheWorkingFolder(_archive)))
        {
            // No step can name it, so the restore is refused, as the mac's couldNotRecordTheStep (#949 S5c fix round).
            NoteCouldNotRecord("the list could not be written");
            throw Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite));
        }
        var outside = new JsonArray();
        foreach (string path in UndoReplaceContents.OutsidePaths(_code, _section)) outside.Add(path);
        JsonObject op;
        List<byte[]> blobs;
        try
        {
            (op, blobs) = _archive is null
                ? TheAssistantWindowsSection(courseFolder, payload, scratch ?? throw new ArgumentNullException(nameof(scratch)))
                : TheMenusSection(courseFolder, payload, _archive, backupHoldsWhatComesBack);
        }
        catch (UndoStepRefusedException)
        {
            // A listing that cannot be read now: its own refusal, not a zip that could not be written.
            LetGoOfTheLeftOutZip();
            throw;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            LetGoOfTheLeftOutZip();
            NoteCouldNotRecord("the step's zips could not be written");
            throw Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite));
        }
        op["outside"] = outside;
        var ops = new JsonArray { op };
        foreach (CourseRestorer.PlannedPage page in pages)
        {
            string relative = "courses/" + _code + "/" + page.RelativePath.Replace('\\', '/');
            foreach (JsonNode? pageOp in UndoLineOps.ForAFile(relative, page.Before, page.After))
            {
                ops.Add(pageOp!.DeepClone());
                if ((string?)pageOp["kind"] != UndoOp.WriteFile) continue;
                blobs.Add(page.Before);
                blobs.Add(page.After);
            }
        }
        if (_archiveHeldAt is { } heldAt)
        {
            ops.Add(new JsonObject
            {
                ["kind"] = UndoOp.Move, ["from"] = CourseArchiver.RelativeTo(_root, _backup), ["to"] = CourseArchiver.RelativeTo(_root, heldAt),
                ["sha"] = UndoCheck.Sha(File.ReadAllBytes(_backup)),
            });
        }
        var draft = new UndoOpsDraft
        {
            ActionKey = _actionKey,
            MadeBy = "menu",
            WorkingFolder = _root,
            Course = _code,
            Class = "A",
            Holds = "section",
            Section = _section,
            Ops = ops,
            Blobs = blobs,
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
            _why = UndoDoor.WordFor(error);
        }
        if (begun.Kind == UndoOutcomeKind.Applied)
        {
            _seq = begun.Seq;
            HoldTheArchive();
            return $"{_door!.Journal.ComputerId()}-{_seq}";
        }
        LetGoOfTheLeftOutZip();
        if (begun.Kind == UndoOutcomeKind.AnotherChangeIsUnderWay) throw new UndoStepAnotherChangeException(begun.ListIsBusy);
        // As the other doors' trail says it (the mac's UndoTrailHook.couldNotRecordLine): nothing was changed.
        NoteCouldNotRecord(_why ?? "the list could not be written");
        throw Refused(begun.Refusal ?? new UndoRefusal(UndoRefusalKind.CouldNotWrite));
    }

    /// <summary>The close after the restore: <c>applied</c>, or how it stopped.</summary>
    internal void Close(Exception? error)
    {
        if (_seq is not long seq || _door is null)
        {
            LetGoOfTheLeftOutZip();
            return;
        }
        if (error is null)
        {
            _door.CloseBegun(seq, "applied");
            return;
        }
        if (error is CourseRestorer.SectionRestoreStoppedPartWay)
        {
            _door.CloseBegun(seq, "interrupted", "begin", UndoRestoreSetAside.Reason, [Place]);
            PutTheArchiveBack();
            return;
        }
        _door.CloseBegun(seq, "failed", "begin", "actionStopped");
        LetGoOfTheLeftOutZip();
        PutTheArchiveBack();
    }

    /// <summary>As <see cref="UndoRestoreBackupStep"/>'s: out of Archived once the step is begun and before the section's first move; one that cannot be moved refuses with nothing changed.</summary>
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

    /// <summary>The menu's section op: before, the safety archive with what it leaves out INSIDE the section held; after, the backup, or a held zip of the unpacked copy when it is no longer what the backup holds.</summary>
    private (JsonObject Op, List<byte[]> Blobs) TheMenusSection(string courseFolder, string payload, string archive, bool backupHoldsWhatComesBack)
    {
        (UndoTreeListing before, UndoTreeListing after) = Listings(courseFolder, payload);
        JsonObject afterSide = backupHoldsWhatComesBack
            ? Side(_backup, Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)), after.Sha)
            : Side(HoldInAZip(WhatComesBack(payload), payload, _code + "-section" + _section + "-after-" + Guid.NewGuid().ToString("N")), _code, after.Sha);
        var op = new JsonObject
        {
            ["kind"] = UndoOp.ReplaceContents, ["path"] = Place,
            ["before"] = Side(archive, Path.GetFileName(Path.TrimEndingDirectorySeparator(courseFolder)), before.Sha),
            ["after"] = afterSide,
            ["blobs"] = new JsonArray(before.Sha, after.Sha),
        };
        // Only what lies inside this section: the swap moves nothing else (the mac's sectionPrefix filter).
        CourseArchiver.HeldBeside held = CourseArchiver.HoldWhatTheArchiveLeavesOut(courseFolder, archive, _root,
            insideOnly: "section" + _section);
        _leftOutZip = held.Zip;
        if (held.Zip is not null)
            op["leftOut"] = new JsonObject { ["zip"] = CourseArchiver.RelativeTo(_root, held.Zip), ["identity"] = CourseArchiver.IdentityOf(held.Zip) };
        return (op, [before.Bytes, after.Bytes]);
    }

    /// <summary>What a section restore brings back of the unpacked copy: the section's folder, and each file outside it that the copy has.</summary>
    private List<string> WhatComesBack(string payload)
    {
        var names = new List<string> { "section" + _section };
        string coursePrefix = "courses/" + _code + "/";
        foreach (string path in UndoReplaceContents.OutsidePaths(_code, _section))
        {
            string name = path[coursePrefix.Length..];
            string full = Path.Combine(payload, name.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) || Directory.Exists(full)) names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// The assistant window's section op (the mac's <c>planTheAssistantWindowsSection</c>):
    /// before, a held zip of the live section and its outside paths; after, a
    /// held zip of the backup's section with those paths as they are now,
    /// laid out in <paramref name="scratch"/>. No leftOut: each zip holds every item.
    /// </summary>
    private (JsonObject Op, List<byte[]> Blobs) TheAssistantWindowsSection(string courseFolder, string payload, string scratch)
    {
        string folderName = "section" + _section;
        string coursePrefix = "courses/" + _code + "/";
        var outsideInTheCourse = new List<string>();
        foreach (string path in UndoReplaceContents.OutsidePaths(_code, _section))
        {
            if (path.StartsWith(coursePrefix, StringComparison.Ordinal)) outsideInTheCourse.Add(path.Substring(coursePrefix.Length));
        }
        string afterCourse = Path.Combine(scratch, "undo-after", _code);
        try
        {
            Directory.CreateDirectory(afterCourse);
            var namesBefore = new List<string>();
            var namesAfter = new List<string>();
            if (Directory.Exists(Path.Combine(courseFolder, folderName))) namesBefore.Add(folderName);
            string backedUpSection = Path.Combine(payload, folderName);
            if (Directory.Exists(backedUpSection))
            {
                CopyFolder(backedUpSection, Path.Combine(afterCourse, folderName));
                namesAfter.Add(folderName);
            }
            foreach (string path in outsideInTheCourse)
            {
                string live = Path.Combine(courseFolder, path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(live) && !Directory.Exists(live)) continue;
                namesBefore.Add(path);
                namesAfter.Add(path);
                string copy = Path.Combine(afterCourse, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                if (File.Exists(live)) File.Copy(live, copy);
                else CopyFolder(live, copy);
            }
            (UndoTreeListing before, UndoTreeListing after) = Listings(courseFolder, afterCourse);
            string stamp = Guid.NewGuid().ToString("N");
            string beforeZip = HoldInAZip(namesBefore, courseFolder, _code + "-section" + _section + "-before-" + stamp);
            string afterZip = HoldInAZip(namesAfter, afterCourse, _code + "-section" + _section + "-after-" + stamp);
            var op = new JsonObject
            {
                ["kind"] = UndoOp.ReplaceContents, ["path"] = Place,
                ["before"] = Side(beforeZip, _code, before.Sha),
                ["after"] = Side(afterZip, _code, after.Sha),
                ["blobs"] = new JsonArray(before.Sha, after.Sha),
            };
            return (op, [before.Bytes, after.Bytes]);
        }
        finally
        {
            try { if (Directory.Exists(Path.Combine(scratch, "undo-after"))) Directory.Delete(Path.Combine(scratch, "undo-after"), recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private (UndoTreeListing Before, UndoTreeListing After) Listings(string courseFolder, string afterFolder)
    {
        UndoTreeListing? before = UndoReplaceContents.SectionListing(courseFolder, _section);
        UndoTreeListing? after = UndoReplaceContents.SectionListing(afterFolder, _section);
        if (before is null || after is null) throw Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, _code));
        return (before, after);
    }

    /// <summary>A zip in the held place holding each named item of <paramref name="folder"/>, every item, under the course's code.</summary>
    private string HoldInAZip(IReadOnlyList<string> names, string folder, string name)
    {
        string heldPlace = Path.Combine(_root, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(heldPlace);
        string held = Path.Combine(heldPlace, name + ".zip");
        _heldSides.Add(held);
        using var zip = ZipFile.Open(held, ZipArchiveMode.Create);
        zip.CreateEntry(_code + "/");
        foreach (string item in names)
        {
            string full = Path.Combine(folder, item.Replace('/', Path.DirectorySeparatorChar));
            string entry = _code + "/" + item;
            if (File.Exists(full)) zip.CreateEntryFromFile(full, entry, CompressionLevel.Fastest);
            else CourseArchiver.AddEverything(zip, full, entry);
        }
        return held;
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string sub in Directory.EnumerateDirectories(from))
        {
            if ((new DirectoryInfo(sub).Attributes & FileAttributes.ReparsePoint) != 0) continue;
            CopyFolder(sub, Path.Combine(to, Path.GetFileName(sub)));
        }
    }

    /// <summary>The "undo could not record a step" line, nothing changed (the mac's <c>couldNotRecordLine</c>).</summary>
    private void NoteCouldNotRecord(string why)
    {
        Action<UndoTrailLine>? trail = _undo?.Trail ?? UndoLists.Current.Trail;
        trail?.Invoke(new UndoTrailLine(Plantoir.Core.Scripting.ActivityTrail.Event.UndoCouldNotRecordAStep, _code, _section,
            UndoTrail.CouldNotRecordWords(_actionKey, why, UndoUnrecordedChange.NothingWasChanged)));
    }

    private bool IsInsideTheWorkingFolder(string full)
    {
        string relative = Path.GetRelativePath(_root, full);
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    private JsonObject Side(string zip, string inZip, string listingSha) => new()
    {
        ["zip"] = CourseArchiver.RelativeTo(_root, zip), ["identity"] = CourseArchiver.IdentityOf(zip),
        ["inZip"] = inZip, ["listingSha"] = listingSha,
    };

    /// <summary>Deletes the leftOut zip and the held sides while no step names them.</summary>
    private void LetGoOfTheLeftOutZip()
    {
        var zips = new List<string>(_heldSides);
        if (_leftOutZip is not null) zips.Add(_leftOutZip);
        foreach (string zip in zips)
        {
            try { File.Delete(zip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _leftOutZip = null;
        _heldSides.Clear();
    }

    private static UndoStepRefusedException Refused(UndoRefusal refusal) => new(refusal, "the list of changes could not take the step");
}
