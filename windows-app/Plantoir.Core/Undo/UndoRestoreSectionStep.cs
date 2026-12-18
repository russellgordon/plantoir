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
/// after: the backup), then each shared page the restore will write, as
/// planned before the swap.
/// </summary>
internal sealed class UndoRestoreSectionStep
{
    // MARK: - Stored properties

    private readonly string _root;
    private readonly string _code;
    private readonly int _section;
    private readonly string _backup;
    private readonly string _archive;
    private readonly UndoForThisProcess? _undo;
    private UndoDoor? _door;
    private long? _seq;
    private string? _leftOutZip;

    // MARK: - Computed properties

    /// <summary>The step's number once begun, else null.</summary>
    internal long? Seq => _seq;

    private string Place => "courses/" + _code + "/section" + _section;

    // MARK: - Initializer

    internal UndoRestoreSectionStep(string workingFolder, string courseCode, int section, string backupZip, string safetyArchive, UndoForThisProcess? undo)
    {
        _root = Path.GetFullPath(workingFolder);
        _code = courseCode;
        _section = section;
        _backup = Path.GetFullPath(backupZip);
        _archive = Path.GetFullPath(safetyArchive);
        _undo = undo;
    }

    // MARK: - Functions

    /// <summary>
    /// The begin: the step's <c>&lt;computer id&gt;-&lt;seq&gt;</c> for the
    /// record, or null when no step can name the backup (one outside the
    /// working folder: set aside). Another change under way throws
    /// <see cref="UndoStepAnotherChangeException"/>; a list that cannot take
    /// the step refuses the restore with nothing moved.
    /// </summary>
    internal string? Begin(string courseFolder, string payload, IReadOnlyList<CourseRestorer.PlannedPage> pages)
    {
        if (!IsInsideTheWorkingFolder(_backup) || !IsInsideTheWorkingFolder(_archive)) return null;
        UndoTreeListing? listingBefore = UndoReplaceContents.SectionListing(courseFolder, _section);
        UndoTreeListing? listingAfter = UndoReplaceContents.SectionListing(payload, _section);
        if (listingBefore is null || listingAfter is null)
            throw Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, _code));
        var blobs = new List<byte[]> { listingBefore.Bytes, listingAfter.Bytes };
        var outside = new JsonArray();
        foreach (string path in UndoReplaceContents.OutsidePaths(_code, _section)) outside.Add(path);
        var op = new JsonObject
        {
            ["kind"] = UndoOp.ReplaceContents, ["path"] = Place,
            ["before"] = Side(_archive, Path.GetFileName(Path.TrimEndingDirectorySeparator(courseFolder)), listingBefore.Sha),
            ["after"] = Side(_backup, Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)), listingAfter.Sha),
            ["blobs"] = new JsonArray(listingBefore.Sha, listingAfter.Sha),
            ["outside"] = outside,
        };
        CourseArchiver.HeldBeside held = CourseArchiver.HoldWhatTheArchiveLeavesOut(courseFolder, _archive, _root);
        _leftOutZip = held.Zip;
        if (held.Zip is not null)
            op["leftOut"] = new JsonObject { ["zip"] = CourseArchiver.RelativeTo(_root, held.Zip), ["identity"] = CourseArchiver.IdentityOf(held.Zip) };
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
        var draft = new UndoOpsDraft
        {
            ActionKey = UndoRestoreBackupStep.ActionKey,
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
        }
        if (begun.Kind == UndoOutcomeKind.Applied)
        {
            _seq = begun.Seq;
            return $"{_door.Journal.ComputerId()}-{_seq}";
        }
        LetGoOfTheLeftOutZip();
        if (begun.Kind == UndoOutcomeKind.AnotherChangeIsUnderWay) throw new UndoStepAnotherChangeException(begun.ListIsBusy);
        throw Refused(begun.Refusal ?? new UndoRefusal(UndoRefusalKind.CouldNotWrite));
    }

    /// <summary>The close after the restore: <c>applied</c>, or how it stopped.</summary>
    internal void Close(Exception? error)
    {
        if (_seq is not long seq || _door is null) return;
        if (error is null)
        {
            _door.CloseBegun(seq, "applied");
            return;
        }
        if (error is CourseRestorer.SectionRestoreStoppedPartWay)
        {
            _door.CloseBegun(seq, "interrupted", "begin", UndoRestoreSetAside.Reason, [Place]);
            return;
        }
        _door.CloseBegun(seq, "failed", "begin", "actionStopped");
        LetGoOfTheLeftOutZip();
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

    private void LetGoOfTheLeftOutZip()
    {
        if (_leftOutZip is null) return;
        try { File.Delete(_leftOutZip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        _leftOutZip = null;
    }

    private static UndoStepRefusedException Refused(UndoRefusal refusal) => new(refusal, "the list of changes could not take the step");
}
