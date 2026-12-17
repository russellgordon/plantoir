using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>One side of a <c>replaceContents</c>: the zip holding that side's contents, which zip it is, the course's place inside it, and the course folder's listing with those contents in it.</summary>
internal sealed record UndoContentsSide(string Zip, UndoTrashIdentity Identity, string InZip, string ListingSha);

/// <summary>
/// #949 S4a (the mac's u7-5a, <c>UndoReplaceContents.swift</c>): a course
/// folder's CONTENTS replaced in place, as a whole-course restore does
/// (<c>file-formats.json → undoJournal.opKinds.replaceContents</c>). The
/// listing a restore moves, the judgement of
/// <c>shared-rules.json → undo.replaceContentsCases</c>, pure and from the
/// disk, and the zips the op holds from the prunes. No door records the op
/// yet (S4b); its move through <see cref="RestoreSwap"/> is not built here.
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
