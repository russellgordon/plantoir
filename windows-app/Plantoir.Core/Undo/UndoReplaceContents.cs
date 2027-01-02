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

    /// <summary>A section's own folder, <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c>: its number, or null (#949 S5b, the mac's <c>sectionNumber(ofPlace:)</c>).</summary>
    internal static int? SectionNumber(string path)
    {
        string[] parts = path.Split('/');
        if (parts.Length != 3 || parts[0] != "courses" || parts[1].Length == 0 || !parts[2].StartsWith("section", StringComparison.Ordinal)) return null;
        string digits = parts[2]["section".Length..];
        if (digits.Length == 0 || digits.Length > 4 || digits[0] == '0' || !digits.All(char.IsAsciiDigit)) return null;
        return int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The course the path names, its second part (the mac's <c>courseCode(ofPlace:)</c>).</summary>
    internal static string CourseCode(string path) => path.Split('/')[1];

    /// <summary>
    /// The op's place and outside, as the contract allows: a course's own
    /// folder with no outside, or a section's own folder with outside paths,
    /// each inside the same course, none inside the section's folder, none twice.
    /// </summary>
    internal static bool HasItsShape(string path, IReadOnlyList<string>? outside)
    {
        if (IsACourseFolder(path)) return outside is null;
        if (SectionNumber(path) is null || outside is not { Count: > 0 }) return false;
        string course = "courses/" + CourseCode(path) + "/";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string named in outside)
        {
            if (!named.StartsWith(course, StringComparison.Ordinal) || named.StartsWith(path + "/", StringComparison.Ordinal)) return false;
            if (!seen.Add(named)) return false;
        }
        return true;
    }

    /// <summary>
    /// The files outside a section's folder that a section restore brings back
    /// from the backup (<see cref="OneSectionRestore.FilesOutsideTheSection"/>,
    /// treatment <c>FromTheBackup</c>), in the restore's order, as paths from
    /// the working folder: what a section's op names under <c>outside</c>
    /// (the mac's <c>outsidePaths</c>). The links checklist a restore discards
    /// is not among them.
    /// </summary>
    internal static List<string> OutsidePaths(string courseCode, int section)
    {
        var paths = new List<string>();
        foreach (OneSectionRestore.OutsideFile file in OneSectionRestore.FilesOutsideTheSection)
        {
            if (file.Treatment != OneSectionRestore.Treatment.FromTheBackup) continue;
            paths.Add("courses/" + courseCode + "/" + file.PathFor(section).Replace('\\', '/'));
        }
        return paths;
    }

    /// <summary>
    /// A section's listing in <paramref name="courseFolder"/> (the mac's
    /// <c>sectionListing</c>): the section folder's every item, less
    /// <see cref="RestoreSwap.LeftOutNamesMadeAgain"/> at any depth, each
    /// written <c>section&lt;N&gt;/...</c> (the section's own folder has no
    /// line, as on the mac); then each outside path as it is
    /// now: a file, a folder and everything in it, or nothing when absent.
    /// Null when anything cannot be read.
    /// </summary>
    internal static UndoTreeListing? SectionListing(string courseFolder, int section)
    {
        string folderName = "section" + section;
        var folders = new List<string>();
        var files = new List<(string Path, string Sha)>();
        if (UndoTreeReading.Read(Path.Combine(courseFolder, folderName), UndoListingRule.EveryItem) is not UndoTreeReading.Tree tree) return null;
        AddListing(tree.Listing, folderName, folders, files);
        string course = Path.GetFileName(Path.TrimEndingDirectorySeparator(courseFolder));
        string prefix = "courses/" + course + "/";
        foreach (string outside in OutsidePaths(course, section))
        {
            string relative = outside[prefix.Length..];
            string full = UndoTreeReading.Under(courseFolder, relative);
            if (Directory.Exists(full))
            {
                if (UndoTreeReading.Read(full, UndoListingRule.EveryItem) is not UndoTreeReading.Tree inside) return null;
                folders.Add(relative);
                AddListing(inside.Listing, relative, folders, files);
                continue;
            }
            if (!File.Exists(full)) continue;
            try { files.Add((relative, UndoCheck.Sha(File.ReadAllBytes(full)))); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        }
        return new UndoTreeListing(folders, files);
    }

    /// <summary>A folder's listing added under <paramref name="prefix"/>, leaving out <see cref="RestoreSwap.LeftOutNamesMadeAgain"/> at any depth (the mac's <c>addListing</c>).</summary>
    private static void AddListing(UndoTreeListing listing, string prefix, List<string> folders, List<(string Path, string Sha)> files)
    {
        foreach (string folder in listing.Folders)
        {
            if (!HasANameMadeAgain(folder)) folders.Add(prefix + "/" + folder);
        }
        foreach ((string path, string sha) in listing.Files)
        {
            if (!HasANameMadeAgain(path)) files.Add((prefix + "/" + path, sha));
        }
    }

    private static bool HasANameMadeAgain(string path)
    {
        foreach (string part in path.Split('/'))
        {
            if (RestoreSwap.LeftOutNamesMadeAgain.Contains(part)) return true;
        }
        return false;
    }

    /// <summary>The listing of the op's place in the course folder: a section's, or the course's.</summary>
    private static string? ListingShaOf(UndoOp op, string root)
    {
        string coursePath = "courses/" + CourseCode(op.Path!);
        if (SectionNumber(op.Path!) is int section)
        {
            if (!OutsideIsTheRestoresOwn(op, section)) return null;
            return SectionListing(UndoDoor.FullPath(root, coursePath), section)?.Sha;
        }
        return ListingSha(UndoDoor.FullPath(root, coursePath));
    }

    /// <summary>A section's op names exactly the restore's own outside list; any other cannot be told (the two cannotTell rows).</summary>
    private static bool OutsideIsTheRestoresOwn(UndoOp op, int section) =>
        op.ContentsOutside is { } outside && outside.SequenceEqual(OutsidePaths(CourseCode(op.Path!), section), StringComparer.Ordinal);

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

    /// <summary>
    /// The other place a side's zip can be (#1162,
    /// <c>undo.replaceContentsZipPlaceCases</c>): the step names it where it
    /// LEAVES it, and a move of the same step may take it there (Restore from
    /// Archive over a course that is there). Null when no move of the step
    /// names it, or no step is given.
    /// </summary>
    internal static string? ZipCameFrom(UndoStep? step, string zip)
    {
        if (step is null) return null;
        foreach (UndoOp other in step.Ops)
        {
            if (other.Kind == UndoOp.Move && other.From is { } from && string.Equals(other.To, zip, StringComparison.Ordinal)) return from;
        }
        return null;
    }

    /// <summary>
    /// Where a side's zip is now: its own place while that very zip is there,
    /// else where the step's move takes it from. Never by the direction: a
    /// step's contents move before its moves, and may be put back before them.
    /// </summary>
    internal static string ZipPlaceNow(UndoStep? step, string zip, UndoTrashIdentity identity, string root)
    {
        if (ZipCameFrom(step, zip) is not { } from) return zip;
        if (UndoHeldByZip.IdentityAnswer(root, zip, identity) == UndoHeldByAnswer.Available) return zip;
        return UndoHeldByZip.IdentityAnswer(root, from, identity) == UndoHeldByAnswer.Available ? from : zip;
    }

    /// <summary>The judgement read from the disk: the course's listing, each zip by its identity alone where it is now, and the course's restore records.</summary>
    internal static bool IsAvailable(UndoOp op, string root, bool backward, UndoStep? step = null) =>
        IsAvailable(op, root, backward, step, out _);

    /// <summary>The same; <paramref name="couldNotTell"/>: the listing or a zip could not be read at that moment (#1240).</summary>
    private static bool IsAvailable(UndoOp op, string root, bool backward, UndoStep? step, out bool couldNotTell)
    {
        couldNotTell = false;
        if (!op.Readable || op.Kind != UndoOp.ReplaceContents || op.Path is not { } path
            || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after) return false;
        string courses = Path.Combine(root, "courses");
        string code = CourseCode(path);
        bool unsettled = RestoreSettle.UnsettledRecord(courses, code, null) is not null;
        string? now = ListingShaOf(op, root);
        // A course restored to just what it was lists as both sides: it is then
        // the side this way starts from. Its materials may have come back in the
        // same step (#1257), and a Redo must bring them back again.
        bool sidesAreTheSame = before.ListingSha == after.ListingSha;
        ListingNow listing = now is null ? ListingNow.CannotTell
            : now == after.ListingSha && (backward || !sidesAreTheSame) ? ListingNow.After
            : now == before.ListingSha ? ListingNow.Before
            : ListingNow.Other;
        UndoHeldByAnswer beforeZip = UndoHeldByZip.IdentityAnswer(root, ZipPlaceNow(step, before.Zip, before.Identity, root), before.Identity);
        UndoHeldByAnswer afterZip = UndoHeldByZip.IdentityAnswer(root, ZipPlaceNow(step, after.Zip, after.Identity, root), after.Identity);
        UndoHeldByAnswer? leftOutZip = op.ContentsLeftOut is { } leftOut ? UndoHeldByZip.IdentityAnswer(root, leftOut.Zip, leftOut.Identity) : null;
        couldNotTell = listing == ListingNow.CannotTell || beforeZip == UndoHeldByAnswer.CannotTellNow
            || afterZip == UndoHeldByAnswer.CannotTellNow || leftOutZip == UndoHeldByAnswer.CannotTellNow;
        return Decide(backward, listing, beforeZip, afterZip, leftOutZip, unsettled);
    }

    /// <summary>The op's state by the course's listing, for recovery (after, before or neither); cannot tell when it cannot be read.</summary>
    internal static UndoOpState StateOf(UndoOp op, string root)
    {
        if (!op.Readable || op.Path is not { } path || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after)
            return UndoOpState.NotReadable;
        string? now = ListingShaOf(op, root);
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
    internal static bool IsAvailable(UndoStep step, string root, bool backward) => IsAvailable(step, root, backward, out _);

    /// <summary>The same; <paramref name="couldNotTell"/>: not available because something could not be read at that moment (#1240).</summary>
    internal static bool IsAvailable(UndoStep step, string root, bool backward, out bool couldNotTell)
    {
        couldNotTell = false;
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == ReplaceContentsKind && !IsAvailable(op, root, backward, step, out couldNotTell)) return false;
        }
        couldNotTell = false;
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
    /// archive is made. Throws what the restore throws. A section's op goes by the one-section swap, with <paramref name="sectionHooks"/> (a test's kill points).
    /// </summary>
    internal static void Perform(UndoOp op, bool backward, string root, string journalStep, RestoreSwap.Hooks? hooks = null,
        CourseRestorer.SectionSwapHooks? sectionHooks = null, UndoStep? step = null)
    {
        if (op.Path is not { } path || op.ContentsBefore is not { } before || op.ContentsAfter is not { } after)
            throw new RestoreSwap.Failure.Unreadable("the step cannot be read");
        UndoContentsSide side = backward ? before : after;
        UndoContentsSide other = backward ? after : before;
        string code = CourseCode(path);
        string courses = Path.Combine(root, "courses");
        string zip = UndoDoor.FullPath(root, ZipPlaceNow(step, side.Zip, side.Identity, root));
        if (SectionNumber(path) is int section)
        {
            // A section's op: the one-section swap, route undo (#949 S5b).
            string? leftOutZip = backward && op.ContentsLeftOut is { } heldOut ? UndoDoor.FullPath(root, heldOut.Zip) : null;
            IReadOnlyList<string> sectionAddOns = backward ? op.ContentsAddOns ?? [] : [];
            CourseRestorer.SwapASectionForUndo(section, zip, code, courses, journalStep, payload =>
            {
                Prepare(payload, side, leftOutZip, sectionAddOns);
                if (SectionListing(payload, section)?.Sha != side.ListingSha) throw new RestoreSwap.Failure.Unreadable(ContentsDifferReason);
            }, sectionHooks);
            return;
        }
        string otherZip = ZipPlaceNow(step, other.Zip, other.Identity, root);
        string? archive = UndoHeldByZip.IdentityAnswer(root, otherZip, other.Identity) == UndoHeldByAnswer.Available
            ? UndoDoor.FullPath(root, otherZip) : null;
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
    internal static bool PutBack(IReadOnlyList<UndoOp> moved, bool backward, string root, string journalStep, UndoStep? step = null)
    {
        for (int index = moved.Count - 1; index >= 0; index--)
        {
            try { Perform(moved[index], !backward, root, journalStep, step: step); }
            catch (Exception) { return false; }
        }
        return true;
    }

    // ---- Recovery ---------------------------------------------------------------------

    /// <summary>
    /// The first place a step names in a course that a settle of this program
    /// is working on at this moment (#1082), or null: that course may be half
    /// moved, so the step must not be judged by it yet. Every op's places are
    /// asked, not only a restore's: a page the step made is as easily in the
    /// half that is out.
    /// </summary>
    internal static string? PlaceBeingSettledHere(UndoStep step, string root)
    {
        string courses = Path.Combine(root, "courses");
        foreach (UndoOp op in step.Ops)
        {
            foreach (string place in op.PathsNamed)
            {
                string[] parts = place.Split('/');
                if (parts.Length < 2 || !string.Equals(parts[0], "courses", StringComparison.OrdinalIgnoreCase)) continue;
                if (RestoreSettle.IsBeingSettledHere(courses, parts[1])) return place;
            }
        }
        return null;
    }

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
            RestoreSettle.Settle(courses, DateTime.UtcNow, new RestoreSettle.Seams { HeldList = writer, HeldListTrail = trail }, CourseCode(path));
        }
    }

    /// <summary>Every zip the op names, as full paths, and where a move of its step takes one from: the backups prune never deletes one while the step is on the list.</summary>
    internal static void AddZipsNamed(UndoOp op, string root, HashSet<string> named, UndoStep? step = null)
    {
        if (op.Kind != UndoOp.ReplaceContents) return;
        if (op.ContentsAfter is { } moved && ZipCameFrom(step, moved.Zip) is { } from) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, from)));
        if (op.ContentsBefore is { } before) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, before.Zip)));
        if (op.ContentsAfter is { } after) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, after.Zip)));
        if (op.ContentsLeftOut is { } leftOut) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, leftOut.Zip)));
    }

    /// <summary>
    /// Once the step leaves the list: its zips in the held place (leftOut's;
    /// a main zip only when it is there) are deleted for good, only if still
    /// those very zips and named by no step still on the list (relative names, as the list writes them).
    /// </summary>
    /// <param name="step">The op's step: a zip its own move took to the held place is the teacher's archive.</param>
    /// <param name="teachersArchives">The archives the step's own moves took there, let go already or kept for a reason (#1257): never deleted here.</param>
    /// <param name="neverWhollyMade">The step failed, was rolled back or was interrupted: that archive goes back to Archived, never deleted (#1162).</param>
    internal static void ReleaseZipsInTheHeldPlace(UndoOp op, string root, IReadOnlySet<string>? namedOnTheList, UndoStep? step = null,
        bool neverWhollyMade = false, Func<string, bool>? namedByANewerStep = null, IReadOnlySet<string>? teachersArchives = null)
    {
        if (op.Kind != UndoOp.ReplaceContents) return;
        bool theArchiveIsTheTeachers = false;
        if (neverWhollyMade && op.ContentsAfter is { } teachers && ZipCameFrom(step, teachers.Zip) is { } cameFrom)
        {
            bool namedElsewhere = (namedOnTheList is not null && namedOnTheList.Contains(teachers.Zip)) || (namedByANewerStep is not null && namedByANewerStep(teachers.Zip));
            if (!namedElsewhere) UndoHeldByZip.PutBack(teachers.Zip, cameFrom, teachers.Identity, root);
            theArchiveIsTheTeachers = true;
        }
        var held = new List<(string Zip, UndoTrashIdentity Identity)>();
        if (op.ContentsBefore is { } before) held.Add((before.Zip, before.Identity));
        if (op.ContentsAfter is { } after && !theArchiveIsTheTeachers) held.Add((after.Zip, after.Identity));
        if (op.ContentsLeftOut is { } leftOut) held.Add((leftOut.Zip, leftOut.Identity));
        foreach ((string zip, UndoTrashIdentity identity) in held)
        {
            if (!UndoHeldByZip.IsInTheHeldPlace(zip)) continue;
            if (teachersArchives is not null && teachersArchives.Contains(zip)) continue;
            if (namedOnTheList is not null && namedOnTheList.Contains(zip)) continue;
            if (UndoHeldByZip.IdentityAnswer(root, zip, identity) != UndoHeldByAnswer.Available) continue;
            try { File.Delete(UndoDoor.FullPath(root, zip)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
