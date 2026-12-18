using System.IO.Compression;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>One side of a <c>replaceContents</c>: the zip holding that side's contents, which zip it is, the course's place inside it, and the course folder's listing with those contents in it.</summary>
internal sealed record UndoContentsSide(string Zip, UndoTrashIdentity Identity, string InZip, string ListingSha);

/// <summary>
/// #949 S4a (the mac's u7-5a, <c>UndoReplaceContents.swift</c>): a course
/// folder's CONTENTS replaced in place, as a whole-course restore does
/// (<c>file-formats.json → undoJournal.opKinds.replaceContents</c>). The
/// listing a restore moves, the judgement of
/// <c>shared-rules.json → undo.replaceContentsCases</c>, pure and from the
/// disk, the zips the op holds from the prunes, and its move through
/// <see cref="RestoreSwap"/> (<see cref="Perform"/>, <see cref="PutBack"/>); Restore from Backup's door records it (S4b).
/// </summary>
internal static class UndoReplaceContents
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>What the course folder's listing hashes to now, as the cases name it.</summary>
    internal enum ListingNow { After, Before, Other, CannotTell }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A course's own folder, <c>courses/&lt;CODE&gt;</c>: exactly two parts, the first <c>courses</c>.</summary>
    internal static bool IsACourseFolder(string path)
    {
        string[] parts = path.Split('/');
        return parts.Length == 2 && parts[0] == "courses" && parts[1].Length > 0;
    }

    /// <summary>
    /// The judgement (<c>undo.replaceContentsCasesHow</c>): undo when the
    /// course lists as after and before's zip (and leftOut's) is that very
    /// zip; redo when it lists as before and after's zip is; never while a
    /// restore of the course is unsettled. Only the zip the direction opens
    /// is checked.
    /// </summary>
    internal static bool Decide(bool backward, ListingNow listing, UndoHeldByAnswer beforeZip, UndoHeldByAnswer afterZip,
                                UndoHeldByAnswer? leftOutZip, bool unsettled)
    {
        if (unsettled) return false;
        if (backward)
        {
            if (listing != ListingNow.After || beforeZip != UndoHeldByAnswer.Available) return false;
            return leftOutZip is null || leftOutZip == UndoHeldByAnswer.Available;
        }
        return listing == ListingNow.Before && afterZip == UndoHeldByAnswer.Available;
    }

    /// <summary>
    /// The course folder's listing as a restore moves it: the course-folder
    /// rule, less every item whose first part is kept in place at the top
    /// (<see cref="RestoreSwap.KeptInPlace"/>) and every item with a part a
    /// restore makes again (<see cref="RestoreSwap.LeftOutNamesMadeAgain"/>).
    /// Null when it cannot be read just now or is not a folder.
    /// </summary>
    internal static UndoTreeListing? Listing(string courseFolder)
    {
        if (UndoTreeReading.Read(courseFolder, UndoListingRule.CourseFolder) is not UndoTreeReading.Tree tree) return null;
        var folders = new List<string>();
        foreach (string folder in tree.Listing.Folders)
        {
            if (IsListed(folder)) folders.Add(folder);
        }
        var files = new List<(string Path, string Sha)>();
        foreach ((string path, string sha) in tree.Listing.Files)
        {
            if (IsListed(path)) files.Add((path, sha));
        }
        return new UndoTreeListing(folders, files);
    }

    /// <summary>The listing's hash, or null.</summary>
    internal static string? ListingSha(string courseFolder) => Listing(courseFolder)?.Sha;

    private static bool IsListed(string path)
    {
        string[] parts = path.Split('/');
        if (RestoreSwap.KeptInPlace.Contains(parts[0])) return false;
        foreach (string part in parts)
        {
            if (RestoreSwap.LeftOutNamesMadeAgain.Contains(part)) return false;
        }
        return true;
    }

    /// <summary>The judgement read from the disk: the course's listing, each zip by its identity alone, and the course's restore records.</summary>
    internal static bool IsAvailable(UndoOp op, string root, bool backward)
    {
        if (!op.Readable || op.Kind != UndoOp.ReplaceContents || op.Path is not { } path
            || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after) return false;
        string courses = Path.Combine(root, "courses");
        string code = path.Split('/')[1];
        bool unsettled = RestoreSettle.UnsettledRecord(courses, code, null) is not null;
        string? now = ListingSha(UndoDoor.FullPath(root, path));
        ListingNow listing = now is null ? ListingNow.CannotTell
            : now == after.ListingSha ? ListingNow.After
            : now == before.ListingSha ? ListingNow.Before
            : ListingNow.Other;
        UndoHeldByAnswer beforeZip = UndoHeldByZip.IdentityAnswer(root, before.Zip, before.Identity);
        UndoHeldByAnswer afterZip = UndoHeldByZip.IdentityAnswer(root, after.Zip, after.Identity);
        UndoHeldByAnswer? leftOutZip = op.ContentsLeftOut is { } leftOut ? UndoHeldByZip.IdentityAnswer(root, leftOut.Zip, leftOut.Identity) : null;
        return Decide(backward, listing, beforeZip, afterZip, leftOutZip, unsettled);
    }

    /// <summary>The op's state by the course's listing, for recovery (after, before or neither); cannot tell when it cannot be read.</summary>
    internal static UndoOpState StateOf(UndoOp op, string root)
    {
        if (!op.Readable || op.Path is not { } path || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after)
            return UndoOpState.NotReadable;
        string? now = ListingSha(UndoDoor.FullPath(root, path));
        if (now is null) return UndoOpState.CannotTell;
        if (now == after.ListingSha) return UndoOpState.After;
        if (now == before.ListingSha) return UndoOpState.Before;
        return UndoOpState.Neither;
    }

    /// <summary>Whether a step holds a replaceContents.</summary>
    internal static bool HoldsOne(UndoStep step)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == ReplaceContentsKind) return true;
        }
        return false;
    }

    private const string ReplaceContentsKind = UndoOp.ReplaceContents;

    /// <summary>The door's 1c (the mac's <c>isAvailable(step:)</c>): every replaceContents of the step judged from the disk; a step with none is not greyed here.</summary>
    internal static bool IsAvailable(UndoStep step, string root, bool backward)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == ReplaceContentsKind && !IsAvailable(op, root, backward)) return false;
        }
        return true;
    }

    // ---- The move ---------------------------------------------------------------------

    /// <summary>Why staged contents were refused: they do not list as the step recorded them (never shown; the step is greyed before it gets here).</summary>
    internal const string ContentsDifferReason = "it no longer holds the course as the step recorded it";

    /// <summary>
    /// Replaces the course's contents with one side's, in place, by
    /// <see cref="RestoreSwap.Restore"/> alone (the mac's <c>perform</c>):
    /// Undo from before's zip, Redo from after's, the other zip as the
    /// restore's archive when it is still that very zip. Before the first
    /// move the staged contents get the leftOut zip and the add-ons (Undo
    /// only), their pictures, and only then must list as the side. The
    /// record names the step (<paramref name="journalStep"/>). No new safety
    /// archive is made. Throws what the restore throws.
    /// </summary>
    internal static void Perform(UndoOp op, bool backward, string root, string journalStep, RestoreSwap.Hooks? hooks = null)
    {
        if (op.Path is not { } path || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after)
            throw new RestoreSwap.Failure.Unreadable("the step cannot be read");
        UndoContentsSide side = backward ? before : after;
        UndoContentsSide other = backward ? after : before;
        string code = path.Split('/')[1];
        string courses = Path.Combine(root, "courses");
        string zip = UndoDoor.FullPath(root, side.Zip);
        string? archive = UndoHeldByZip.IdentityAnswer(root, other.Zip, other.Identity) == UndoHeldByAnswer.Available
            ? UndoDoor.FullPath(root, other.Zip) : null;
        string? leftOut = backward && op.ContentsLeftOut is { } held ? UndoDoor.FullPath(root, held.Zip) : null;
        IReadOnlyList<string> addOns = backward ? op.ContentsAddOns ?? [] : [];
        string? staged = null;
        RestoreSwap.Hooks theHooks = (hooks ?? RestoreSwap.Hooks.Real) with
        {
            CheckPayload = payload =>
            {
                staged = payload;
                Prepare(payload, side, leftOut, addOns);
            },
            BeforeTheSwap = _ =>
            {
                if (staged is null || ListingSha(staged) != side.ListingSha) throw new RestoreSwap.Failure.Unreadable(ContentsDifferReason);
            },
        };
        RestoreSwap.Restored restored;
        try { restored = RestoreSwap.Restore(zip, code, courses, theHooks, archivedFirst: archive, journalStep: journalStep); }
        catch (RestoreSwap.Failure.StoppedPartWay stopped)
        {
            // Nothing of the teacher's stays hidden with nothing said: the same
            // line a restore writes (#949 S4b; the mac's, the review of u7-5a, L1).
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreStoppedPartWay,
                ActivityTrail.CourseRestoreStoppedPartWayLine(stopped.KeptAt), code, 0);
            throw;
        }
        // What it kept in Backups: the restore's own course restore kept files lines.
        WholeCourseRestoreTrail.NoteWhatWasKept(restored, code);
    }

    /// <summary>The staged contents made as the side held them: leftOut's zip unzipped over them (laid out as the main zip is) and Plantoir's add-ons made from the app's carried copy.</summary>
    private static void Prepare(string payload, UndoContentsSide side, string? leftOut, IReadOnlyList<string> addOns)
    {
        try
        {
            if (leftOut is not null)
            {
                string target = side.InZip.Length == 0 ? payload : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(payload))!;
                ZipFile.ExtractToDirectory(leftOut, target, overwriteFiles: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            throw new RestoreSwap.Failure.Unreadable(ContentsDifferReason);
        }
        if (addOns.Count > 0 && !ObsidianFigureAddOns.PutBack(addOns, payload, ObsidianFigureAddOns.CarriedPath))
            throw new RestoreSwap.Failure.Unreadable(ContentsDifferReason);
    }

    /// <summary>
    /// Puts back, newest first, the contents <see cref="Perform"/> moved
    /// going <paramref name="backward"/>, by the restore the other way. False
    /// when any could not be put back now: the step then stays in flight.
    /// </summary>
    internal static bool PutBack(IReadOnlyList<UndoOp> moved, bool backward, string root, string journalStep)
    {
        for (int index = moved.Count - 1; index >= 0; index--)
        {
            try { Perform(moved[index], !backward, root, journalStep); }
            catch (Exception) { return false; }
        }
        return true;
    }

    // ---- Recovery ---------------------------------------------------------------------

    /// <summary>
    /// Settles every unfinished restore of each course a replaceContents of
    /// <paramref name="step"/> names, by <see cref="RestoreSettle"/> alone,
    /// before the step is judged (the mac's <c>settleTheCourses</c>). Run
    /// inside the list's lock: <paramref name="writer"/> is handed to the
    /// settle, and the restore's own step is never set aside by it.
    /// </summary>
    internal static void SettleTheCourses(UndoStep step, string root, UndoJournalWriter writer, Action<UndoTrailLine>? trail = null)
    {
        string courses = Path.Combine(root, "courses");
        // #949 S4b: so is an arrival from Backups, whose one move a settle may put back.
        bool isAnArrival = UndoRestoreBackupStep.IsAnArrival(step);
        foreach (UndoOp op in step.Ops)
        {
            bool restoresTheCourse = op.Kind == ReplaceContentsKind || (isAnArrival && op.Kind == UndoOp.CreateTree);
            if (!restoresTheCourse || op.Path is not { } path) continue;
            RestoreSettle.Settle(courses, DateTime.UtcNow, new RestoreSettle.Seams { HeldList = writer, HeldListTrail = trail }, path.Split('/')[1]);
        }
    }

    /// <summary>Every zip the op names, as full paths: the backups prune never deletes one while the step is on the list.</summary>
    internal static void AddZipsNamed(UndoOp op, string root, HashSet<string> named)
    {
        if (op.Kind != UndoOp.ReplaceContents) return;
        if (op.ContentsBefore is { } before) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, before.Zip)));
        if (op.ContentsAfter is { } after) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, after.Zip)));
        if (op.ContentsLeftOut is { } leftOut) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, leftOut.Zip)));
    }

    /// <summary>
    /// Once the step leaves the list: its zips in the held place (leftOut's;
    /// a main zip only when it is there) are deleted for good, only if still
    /// those very zips and named by no step still on the list (relative names, as the list writes them).
    /// </summary>
    internal static void ReleaseZipsInTheHeldPlace(UndoOp op, string root, IReadOnlySet<string>? namedOnTheList)
    {
        if (op.Kind != UndoOp.ReplaceContents) return;
        var held = new List<(string Zip, UndoTrashIdentity Identity)>();
        if (op.ContentsBefore is { } before) held.Add((before.Zip, before.Identity));
        if (op.ContentsAfter is { } after) held.Add((after.Zip, after.Identity));
        if (op.ContentsLeftOut is { } leftOut) held.Add((leftOut.Zip, leftOut.Identity));
        foreach ((string zip, UndoTrashIdentity identity) in held)
        {
            if (!UndoHeldByZip.IsInTheHeldPlace(zip)) continue;
            if (namedOnTheList is not null && namedOnTheList.Contains(zip)) continue;
            if (UndoHeldByZip.IdentityAnswer(root, zip, identity) != UndoHeldByAnswer.Available) continue;
            try { File.Delete(UndoDoor.FullPath(root, zip)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
