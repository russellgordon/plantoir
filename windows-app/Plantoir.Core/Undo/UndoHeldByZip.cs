using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Undo;

/// <summary>A tree's <c>heldBy</c> (<c>file-formats.json → undoJournal.opKinds.removeTree</c>): the zip that holds its files.</summary>
internal sealed record UndoHeldBy(string Zip, UndoTrashIdentity Identity, string InZip, UndoHeldLeftOut? LeftOut = null, IReadOnlyList<string>? AddOns = null);

/// <summary><c>heldBy.leftOut</c>: a zip in the held place holding what the main zip leaves out.</summary>
internal sealed record UndoHeldLeftOut(string Zip, UndoTrashIdentity Identity);

/// <summary>Whether a step's zips can put its folders in place or let them be taken out now.</summary>
internal enum UndoHeldByAnswer { Available, ZipGone, ZipChanged, ListingDiffers, CannotTellNow }

/// <summary>
/// #949 S1 (the mac's u7-2, <c>UndoHeldByZip.swift</c>): a folder taken out
/// or made is held by a zip Plantoir made inside the working folder, and the
/// list keeps only the folder's listing. Putting the folder in place unzips
/// that very zip BESIDE the place (<c>.&lt;name&gt;.plantoir-undo-&lt;seq&gt;-unzip</c>),
/// checks the listing, and takes it in by one rename; taking it out checks the
/// zip's identity first. A zip gone, changed or holding another folder greys
/// the item: judged by identity alone, never by opening the zip, which is
/// opened only at Undo or Redo.
/// </summary>
internal static class UndoHeldByZip
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Where a step moves a zip it would otherwise delete; the list's prune deletes it once the step leaves the list.</summary>
    internal const string HeldPlace = "courses/_backups/.plantoir-undo-held";

    internal const string UnzipRole = "unzip";
    internal const string UnzipOwnerRole = "unzip-owner";

    /// <summary>What <see cref="Unpack"/> made: each held folder's unzipped place by its path, and the answer.</summary>
    internal sealed class Unpacked : IDisposable
    {
        private readonly UndoStep? _step;
        private readonly string _root;
        private bool _leftForRecovery;

        internal Unpacked(UndoStep? step, string root, IReadOnlyDictionary<string, string> takingIn, UndoHeldByAnswer answer)
        {
            _step = step;
            _root = root;
            TakingIn = takingIn;
            Answer = answer;
        }

        internal IReadOnlyDictionary<string, string> TakingIn { get; }
        internal UndoHeldByAnswer Answer { get; }

        /// <summary>A test's stop after the unzip: what a process killed there leaves, for recovery to remove.</summary>
        internal void LeaveForRecovery() => _leftForRecovery = true;

        /// <summary>Whatever the outcome, the unzip folders go afterwards.</summary>
        public void Dispose()
        {
            if (_step is not null && !_leftForRecovery) Tidy(_step, _root);
        }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A path inside the working folder with / between parts, none empty, "." or "..", and no backslash.</summary>
    internal static bool IsAPlainRelativePath(string path)
    {
        if (path.Length == 0 || path.StartsWith('/') || path.Contains('\\') || path.Contains(':')) return false;
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part == "." || part == "..") return false;
        }
        return true;
    }

    /// <summary>A zip directly inside the held place.</summary>
    internal static bool IsInTheHeldPlace(string zip) =>
        IsAPlainRelativePath(zip) && zip.StartsWith(HeldPlace + "/", StringComparison.Ordinal)
        && !zip.Substring(HeldPlace.Length + 1).Contains('/');

    /// <summary>Whether the full path <paramref name="file"/> is inside a working folder's held place, at any depth.</summary>
    internal static bool IsAFileOfTheHeldPlace(string file) =>
        file.Replace('\\', '/').Contains("/" + HeldPlace + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether going this way puts the folder in place from its zip (Undo of a removeTree, Redo of a createTree).</summary>
    internal static bool MakesFromTheZip(UndoOp op, bool backward)
    {
        if (op.HeldBy is null) return false;
        if (op.Kind == UndoOp.RemoveTree) return backward;
        if (op.Kind == UndoOp.CreateTree) return !backward;
        return false;
    }

    /// <summary>Whether the step names a zip the list's prune releases when it leaves: a held tree's, or a replaceContents' (#949 S4a).</summary>
    internal static bool NamesHeldZips(UndoStep step)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.HeldBy is not null || op.Kind == UndoOp.ReplaceContents) return true;
            // #1071 D2b: a deploy's folder leg keeps what it replaced in a folder
            // of its own in the held place; so does its GitHub Pages leg (#669).
            if (op.Kind is UndoOp.FolderDeploy or UndoOp.External && op.KeptIn is not null) return true;
        }
        return false;
    }

    /// <summary>Whether any op of the step is held by a zip.</summary>
    internal static bool Holds(UndoStep step)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.HeldBy is not null) return true;
        }
        return false;
    }

    /// <summary>A test's answer for a zip's identity, or null to read it; nothing in the product sets it.</summary>
    [ThreadStatic] internal static Func<string, UndoHeldByAnswer?>? IdentityInATest;

    /// <summary>One zip judged by its identity alone, never opened.</summary>
    internal static UndoHeldByAnswer IdentityAnswer(string root, string zip, UndoTrashIdentity recorded)
    {
        if (IdentityInATest?.Invoke(zip) is { } given) return given;
        UndoIdentityReading found = UndoFileIdentity.ReadingAt(UndoDoor.FullPath(root, zip));
        switch (found.Kind)
        {
            case UndoIdentityReadingKind.Absent: return UndoHeldByAnswer.ZipGone;
            case UndoIdentityReadingKind.NotAFile: return UndoHeldByAnswer.ZipChanged;
            case UndoIdentityReadingKind.Unreadable: return UndoHeldByAnswer.CannotTellNow;
        }
        return found.Identity == recorded ? UndoHeldByAnswer.Available : UndoHeldByAnswer.ZipChanged;
    }

    /// <summary>
    /// Where the main zip of <paramref name="heldBy"/> is read going this way
    /// (#949 S3, the mac's u7-4): <c>heldBy.zip</c> names where the step LEAVES
    /// it; when the same step has a <c>move</c> whose <c>to</c> is that zip,
    /// going forward (Redo, and the make itself) it is read at the move's
    /// <c>from</c>, where it is before the move.
    /// </summary>
    internal static string ZipReadAt(UndoStep step, UndoHeldBy heldBy, bool backward)
    {
        if (backward) return heldBy.Zip;
        foreach (UndoOp other in step.Ops)
        {
            if (other.Kind == UndoOp.Move && other.From is { } from && string.Equals(other.To, heldBy.Zip, StringComparison.Ordinal)) return from;
        }
        return heldBy.Zip;
    }

    /// <summary>One op's zips (the main one where this way reads it, then leftOut), by identity alone.</summary>
    internal static UndoHeldByAnswer AnswerFor(UndoStep step, UndoOp op, string root, bool backward)
    {
        if (op.HeldBy is not { } heldBy) return UndoHeldByAnswer.Available;
        UndoHeldByAnswer main = IdentityAnswer(root, ZipReadAt(step, heldBy, backward), heldBy.Identity);
        if (main != UndoHeldByAnswer.Available) return main;
        if (heldBy.LeftOut is { } leftOut) return IdentityAnswer(root, leftOut.Zip, leftOut.Identity);
        return UndoHeldByAnswer.Available;
    }

    /// <summary>The Edit menu's answer for a step going this way: every held op's zips, where this way reads them, by identity alone.</summary>
    internal static UndoHeldByAnswer AnswerFor(UndoStep step, string root, bool backward)
    {
        foreach (UndoOp op in step.Ops)
        {
            UndoHeldByAnswer found = AnswerFor(step, op, root, backward);
            if (found != UndoHeldByAnswer.Available) return found;
        }
        return UndoHeldByAnswer.Available;
    }

    /// <summary>The staged place a held folder is unzipped into, beside its place.</summary>
    internal static string UnzipFolder(UndoOp op, long seq, string root) =>
        UndoSwap.BesidePath(UndoDoor.FullPath(root, op.Path!), seq.ToString(System.Globalization.CultureInfo.InvariantCulture), UnzipRole);

    /// <summary>The file beside the unzip folder naming the process that unzipped it.</summary>
    internal static string UnzipOwnerFile(UndoOp op, long seq, string root) =>
        UndoSwap.BesidePath(UndoDoor.FullPath(root, op.Path!), seq.ToString(System.Globalization.CultureInfo.InvariantCulture), UnzipOwnerRole);

    /// <summary>
    /// At Undo or Redo, before the plan: every folder this way takes out has its
    /// zip checked by identity; every folder it puts in place is unzipped beside
    /// its place and its listing checked. Anything other than available leaves
    /// nothing behind. Dispose the result to remove the unzip folders afterwards.
    /// </summary>
    internal static Unpacked Unpack(UndoStep step, bool backward, string root, JsonObject owner)
    {
        var takingIn = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Holds(step)) return new Unpacked(null, root, takingIn, UndoHeldByAnswer.Available);
        foreach (UndoOp op in step.Ops)
        {
            if (op.HeldBy is null || MakesFromTheZip(op, backward)) continue;
            UndoHeldByAnswer identityNow = AnswerFor(step, op, root, backward);
            if (identityNow != UndoHeldByAnswer.Available) return new Unpacked(null, root, takingIn, identityNow);
        }
        foreach (UndoOp op in step.Ops)
        {
            if (!MakesFromTheZip(op, backward) || op.HeldBy is not { } heldBy || op.Path is not { } path || op.ListingSha is not { } listingSha) continue;
            UndoHeldByAnswer answer = UnpackOne(step, op, heldBy, backward, root, owner, out string? staged);
            if (answer != UndoHeldByAnswer.Available || staged is null || UndoTreeReading.Read(staged, UndoListingRules.ForPlace(path)) is not { } reading
                || !string.Equals(reading.ListingSha, listingSha, StringComparison.Ordinal))
            {
                if (answer == UndoHeldByAnswer.Available)
                {
                    bool cannotRead = staged is not null && UndoTreeReading.Read(staged, UndoListingRules.ForPlace(path)) is UndoTreeReading.CannotRead;
                    answer = cannotRead ? UndoHeldByAnswer.CannotTellNow : UndoHeldByAnswer.ListingDiffers;
                }
                Tidy(step, root);
                return new Unpacked(null, root, new Dictionary<string, string>(StringComparer.Ordinal), answer);
            }
            takingIn[path] = staged;
        }
        return new Unpacked(step, root, takingIn, UndoHeldByAnswer.Available);
    }

    /// <summary>One held folder unzipped beside its place: the zip checked by identity, its owner written, then the zip and leftOut over it.</summary>
    private static UndoHeldByAnswer UnpackOne(UndoStep step, UndoOp op, UndoHeldBy heldBy, bool backward, string root, JsonObject owner, out string? staged)
    {
        staged = null;
        long seq = step.Seq;
        UndoHeldByAnswer identityNow = AnswerFor(step, op, root, backward);
        if (identityNow != UndoHeldByAnswer.Available) return identityNow;
        string unzipFolder = UnzipFolder(op, seq, root);
        string ownerFile = UnzipOwnerFile(op, seq, root);
        try
        {
            if (Directory.Exists(unzipFolder)) Directory.Delete(unzipFolder, recursive: true);
            File.WriteAllText(ownerFile, owner.ToJsonString());
            ZipFile.ExtractToDirectory(UndoDoor.FullPath(root, ZipReadAt(step, heldBy, backward)), unzipFolder, overwriteFiles: false);
            if (heldBy.LeftOut is { } leftOut) ZipFile.ExtractToDirectory(UndoDoor.FullPath(root, leftOut.Zip), unzipFolder, overwriteFiles: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return UndoHeldByAnswer.CannotTellNow;
        }
        string made = heldBy.InZip.Length == 0 ? unzipFolder : UndoTreeReading.Under(unzipFolder, heldBy.InZip);
        // Plantoir's own add-ons, never held, made again from the app's
        // carried copy before the listing is checked (#949 S2, Round 14).
        if (heldBy.AddOns is { Count: > 0 } addOns
            && !Plantoir.Core.Models.ObsidianFigureAddOns.PutBack(addOns, made, Plantoir.Core.Models.ObsidianFigureAddOns.CarriedPath))
            return UndoHeldByAnswer.CannotTellNow;
        // A small backup's pictures (#949 S4b, the mac's putBackPictures): from
        // the shared store, which the step holds them in, before the listing is
        // checked; a whole zip carries no list and passes on.
        if (!PutBackPictures(unzipFolder, made, Path.GetFileName(ZipReadAt(step, heldBy, backward)), root))
            return UndoHeldByAnswer.CannotTellNow;
        staged = made;
        return UndoHeldByAnswer.Available;
    }

    /// <summary>
    /// Fills a folder made from a small backup with the pictures its list
    /// names, from the shared store, as the restore does, the store's lock let
    /// go once they are in (the mac's <c>putBackPictures</c>). True for a zip
    /// that carries no list. False when none can be found or the store cannot
    /// be read, so the step is greyed.
    /// </summary>
    private static bool PutBackPictures(string unzipFolder, string staged, string zipName, string root)
    {
        var store = new Plantoir.Core.SharedMedia.SharedMediaStore(Path.Combine(root, "courses"));
        Plantoir.Core.SharedMedia.SharedMediaRestore? mediaRestore = null;
        try
        {
            store.PutPicturesBack(unzipFolder, staged, currentCourseFolder: null, zipName,
                (Plantoir.Core.SharedMedia.SharedMediaRestore holding) => mediaRestore = holding);
            Plantoir.Core.SharedMedia.SharedMediaStore.RefuseUnlessItsMediaWasPutBack(unzipFolder, zipName);
        }
        catch (Exception error) when (error is Plantoir.Core.SharedMedia.SharedMediaProblem or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            mediaRestore?.End();
        }
        return true;
    }

    /// <summary>Removes every unzip folder of the step and its owner file; never the place.</summary>
    internal static void Tidy(UndoStep step, string root)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.HeldBy is null || op.Path is null) continue;
            RemoveTheUnzip(op, step.Seq, root);
        }
    }

    private static void RemoveTheUnzip(UndoOp op, long seq, string root)
    {
        try { if (Directory.Exists(UnzipFolder(op, seq, root))) Directory.Delete(UnzipFolder(op, seq, root), recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        try { File.Delete(UnzipOwnerFile(op, seq, root)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Recovery: removes a step's unzip folders unless their owner file names a process still running.</summary>
    internal static void TidyWhatNoLiveProcessIsUsing(UndoStep step, string root, Func<UndoProcess?, bool> isAlive)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.HeldBy is null || op.Path is null) continue;
            string unzipFolder = UnzipFolder(op, step.Seq, root);
            string ownerFile = UnzipOwnerFile(op, step.Seq, root);
            if (!Directory.Exists(unzipFolder) && !File.Exists(ownerFile)) continue;
            if (OwnerIn(ownerFile) is { } owner && isAlive(owner)) continue;
            RemoveTheUnzip(op, step.Seq, root);
        }
    }

    private static UndoProcess? OwnerIn(string ownerFile)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(ownerFile));
            return UndoFormat.ReadProcess(document.RootElement);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Every zip a step on the list names in this working folder (told by its
    /// identifier), as full paths: nothing Plantoir removes by itself is one
    /// of them. Null when the list, the folder's identifier, or a step or a
    /// line on the list is there and cannot be read (S1's review, M1; #1063,
    /// <c>spaceLimit.whenItCannotKnow</c>): then nothing is removed. Empty for
    /// a folder that never had a step.
    /// </summary>
    /// <param name="given">A test's own list; by default the one the folder has, never made here.</param>
    internal static HashSet<string>? ZipsTheListMayNeed(string root, UndoJournal? given = null)
    {
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FolderIdentityFile.Answer folderId = new FolderIdentityFile(
            Path.Combine(root, "courses", ".internal", "folder-id"), given?.Clock ?? TimeProvider.System).Read();
        if (folderId.Outcome == FolderIdentityFile.Outcome.Absent) return named;
        if (folderId.Identifier is not { } identifier) return null;
        UndoJournal? journal = given;
        if (journal is null)
        {
            if (!Directory.Exists(UndoJournalLocation.FolderFor(UndoLists.Current.Root, identifier))) return named;
            journal = UndoLists.Current.ExistingJournalFor(root);
            if (journal is null) return null;
        }
        UndoReading reading;
        try { reading = journal.Read(); }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { return null; }
        if (!reading.IsFresh) return null;
        if (reading.Folded.Barriers.Count > 0) return null;
        foreach (UndoFoldedStep record in reading.Folded.OnTheList)
        {
            if (!record.Readable) return null;
        }
        foreach (UndoFoldedStep record in reading.Folded.OnTheList)
        {
            if (!string.Equals(record.Step.WorkingFolder?.Id, identifier, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (UndoOp op in record.Step.Ops)
            {
                // #949 S4a: a course's contents replaced in place holds its two zips and leftOut's.
                UndoReplaceContents.AddZipsNamed(op, root, named, record.Step);
                // #1162: an archive the step moves to the held place, whatever holds the step's content, at both its places.
                if (AnArchiveItsMoveHolds(op) is { } archive)
                {
                    named.Add(Path.GetFullPath(UndoDoor.FullPath(root, archive.HeldAt)));
                    named.Add(Path.GetFullPath(UndoDoor.FullPath(root, archive.From)));
                }
                if (op.HeldBy is not { } heldBy) continue;
                named.Add(Path.GetFullPath(UndoDoor.FullPath(root, heldBy.Zip)));
                // #949 S3: an archive the step moves into the held place is kept where it was too.
                named.Add(Path.GetFullPath(UndoDoor.FullPath(root, ZipReadAt(record.Step, heldBy, backward: false))));
                if (heldBy.LeftOut is { } leftOut) named.Add(Path.GetFullPath(UndoDoor.FullPath(root, leftOut.Zip)));
            }
        }
        return named;
    }

    /// <summary>
    /// The list's prune, once a step leaves the list: its zips in the held
    /// place are deleted for good, only if still those very zips:
    /// <c>heldBy</c>'s zip, and the zip at the <c>from</c> of the step's own
    /// move of it (#949 E3g, Round 37 number 11: a removal's archive, held
    /// there while its removal is undone). A zip anywhere else is the
    /// teacher's and is never deleted here. Nor is one that holds a course's
    /// materials that are nowhere else: it goes back to Archived (#1257;
    /// <c>course-management.json</c> → <c>backups.materials.afterUndo</c>).
    /// </summary>
    /// <param name="neverWhollyMade">The step failed, was rolled back or was interrupted: a zip at its move's <c>from</c> in the held place was never listed for it, so it is renamed back to <c>heldBy</c>'s zip (listed under Archived, as a refused removal's archive always was), never deleted (the mac's <c>putBack</c>).</param>
    /// <param name="namedByANewerStep">True for a held zip a NEWER step in the list's files (on the list or not) names by heldBy: it is never put back, whatever order the steps are released in (#949 E3g2's low; that step's own release deletes it, S1).</param>
    /// <param name="seen">What <see cref="UndoJournal.LookAtTheMaterialsHeld"/> compared before the list was locked, by the zip's place. A zip of materials it does not name goes back to Archived.</param>
    internal static void ReleaseZipsInTheHeldPlace(UndoStep step, string root, IReadOnlySet<string>? namedOnTheList = null, bool neverWhollyMade = false, Func<string, bool>? namedByANewerStep = null,
                                                   IReadOnlyDictionary<string, Plantoir.Core.Models.MaterialsSeen>? seen = null)
    {
        // First, wherever in the step its move is: one still there after that
        // was not deleted, for a reason that holds below too.
        var teachersArchives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (UndoOp op in step.Ops)
        {
            if (AnArchiveItsMoveHolds(op) is not { } archive) continue;
            ReleaseAnArchive(archive, step, root, namedOnTheList, neverWhollyMade, namedByANewerStep);
            teachersArchives.Add(archive.HeldAt);
        }
        foreach (UndoOp op in step.Ops)
        {
            if (AnArchiveItsMoveHolds(op) is not null) continue;
            UndoReplaceContents.ReleaseZipsInTheHeldPlace(op, root, namedOnTheList, step, neverWhollyMade, namedByANewerStep, teachersArchives);
            // A deploy's folder leg keeps what it replaced in a folder of its
            // own in the held place (#1071 D2b, the mac's D3a), made by
            // deploy.ps1 --keep-replaced-in for that step alone: it goes with it.
            // So does a GitHub Pages leg's (#669).
            if (op.Kind is UndoOp.FolderDeploy or UndoOp.External && op.KeptIn is { } keptIn && IsInTheHeldPlace(keptIn))
            {
                string keptPath = UndoDoor.FullPath(root, keptIn);
                UndoFolderDeploy.DeleteTheKeptFolder(keptPath);
                continue;
            }
            if (op.HeldBy is not { } heldBy) continue;
            var held = new List<(string Zip, UndoTrashIdentity Identity)> { (heldBy.Zip, heldBy.Identity) };
            // Where the step's own move takes it from (a removal's archive, held there while its removal is undone).
            string from = ZipReadAt(step, heldBy, backward: false);
            // #949 E3g2: never an archive a step on the list names (a restore of it holds it there).
            bool isNamedOnTheList = namedOnTheList is not null && namedOnTheList.Contains(from);
            if (!isNamedOnTheList && !string.Equals(from, heldBy.Zip, StringComparison.Ordinal))
            {
                // #1257: nor is it deleted when the removal was undone and its
                // materials were not put back, or were deleted or changed since.
                if (neverWhollyMade || MayHoldTheOnlyMaterials(from, heldBy.Identity, op, root, seen))
                {
                    if (namedByANewerStep is null || !namedByANewerStep(from)) PutBack(from, heldBy.Zip, heldBy.Identity, root);
                }
                else held.Add((from, heldBy.Identity));
            }
            if (heldBy.LeftOut is { } leftOut) held.Add((leftOut.Zip, leftOut.Identity));
            foreach ((string zip, UndoTrashIdentity identity) in held)
            {
                if (!IsInTheHeldPlace(zip) || teachersArchives.Contains(zip)) continue;
                // #949 S3: the same archive restored again is held by a step still on the list.
                if (namedOnTheList is not null && namedOnTheList.Contains(zip)) continue;
                if (IdentityAnswer(root, zip, identity) != UndoHeldByAnswer.Available) continue;
                try { File.Delete(UndoDoor.FullPath(root, zip)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>
    /// The archive a step's own move takes from Archived to the held place
    /// (Restore from Archive, #1162), or null for any other op. The zips the
    /// step's content is held by may be others (a section's two sides, a
    /// course kept for reference under a new number), so the archive is
    /// released by its move and not by them.
    /// </summary>
    private static (string From, string HeldAt, string Sha)? AnArchiveItsMoveHolds(UndoOp op) =>
        op is { Kind: UndoOp.Move, From: { } from, To: { } to, Sha: { } sha }
        && IsInTheHeldPlace(to) && !IsInTheHeldPlace(from) && from.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? (from, to, sha) : null;

    /// <summary>
    /// Whether the archive of a course whose removal was undone holds materials
    /// that are not in the course's folder for them as they are in the archive
    /// (#1257, ruling 378). Asked within moments of the Undo, as the next change
    /// lets the archive go. The list is locked here, so no file is read: they
    /// were compared before it was (<paramref name="seen"/>), and here each must
    /// be as it was then. True for materials nobody compared,
    /// and for a zip whose identity cannot be read now: it is then not deleted,
    /// even if it can be read a moment later.
    /// </summary>
    private static bool MayHoldTheOnlyMaterials(string zip, UndoTrashIdentity identity, UndoOp op, string root,
                                                IReadOnlyDictionary<string, Plantoir.Core.Models.MaterialsSeen>? seen)
    {
        if (!IsHeldForACourse(zip, op)) return false;
        UndoHeldByAnswer isThatZip = IdentityAnswer(root, zip, identity);
        if (isThatZip == UndoHeldByAnswer.CannotTellNow) return true;
        if (isThatZip != UndoHeldByAnswer.Available) return false;
        if (seen is not null && seen.TryGetValue(zip, out Plantoir.Core.Models.MaterialsSeen? materials))
            return !materials.AreStillThere(UndoDoor.FullPath(root, op.Path!));
        return Plantoir.Core.Models.MaterialsInAZip.MayHoldAny(UndoDoor.FullPath(root, zip));
    }

    /// <summary>Whether <paramref name="zip"/>, in the held place, is still that very archive of a course; the zip is not opened.</summary>
    internal static bool MayHoldACoursesMaterials(string zip, UndoTrashIdentity identity, UndoOp op, string root) =>
        IsHeldForACourse(zip, op) && IdentityAnswer(root, zip, identity) == UndoHeldByAnswer.Available;

    private static bool IsHeldForACourse(string zip, UndoOp op) =>
        op.Path is { } path && Plantoir.Core.Models.MaterialsAfterUndo.IsACoursesPlace(path) && IsInTheHeldPlace(zip);

    /// <summary>
    /// Whether an archive a restore took there, weeks ago perhaps, holds
    /// materials that are not in the course's folder for them. Every
    /// file it held was in the folder then, and a file changed since is the
    /// teacher's own work, so only one that is not there counts.
    /// </summary>
    private static bool HoldsTheOnlyMaterials((string From, string HeldAt, string Sha) archive, UndoStep step, string root)
    {
        string[] parts = archive.From.Split('/');
        string path = "courses/" + (parts.Length > 1 ? parts[^2] : "");
        foreach (UndoOp op in step.Ops)
        {
            if (op.Path is { } place && Plantoir.Core.Models.MaterialsAfterUndo.IsACoursesPlace(place)
                && string.Equals(op.HeldBy?.Zip, archive.HeldAt, StringComparison.OrdinalIgnoreCase)) path = place;
        }
        return Plantoir.Core.Models.MaterialsInAZip.AreOnlyIn(UndoDoor.FullPath(root, archive.HeldAt), UndoDoor.FullPath(root, path));
    }

    /// <summary>The archives this process has said it could not put back, so each is said once: the prune runs again at every change.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> ArchivesSaid = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>That archive, once its step leaves the list: back in Archived when the step was never wholly made, or when it holds materials that are nowhere else (#1257), else deleted with it; only while it is that very file, and never while another step names it. One that cannot be moved back stays where it is, said on the trail once in this process.</summary>
    private static void ReleaseAnArchive((string From, string HeldAt, string Sha) archive, UndoStep step, string root, IReadOnlySet<string>? namedOnTheList,
                                         bool neverWhollyMade, Func<string, bool>? namedByANewerStep)
    {
        if (!IsAPlainRelativePath(archive.HeldAt) || !IsAPlainRelativePath(archive.From)) return;
        if (namedOnTheList is not null && namedOnTheList.Contains(archive.HeldAt)) return;
        string held = UndoDoor.FullPath(root, archive.HeldAt), from = UndoDoor.FullPath(root, archive.From);
        if (!File.Exists(held)) return;
        bool isNamedByANewerStep = namedByANewerStep is not null && namedByANewerStep(archive.HeldAt);
        bool goesBack = neverWhollyMade;
        if (goesBack && isNamedByANewerStep) return;
        try
        {
            string sha;
            using (FileStream reading = File.OpenRead(held)) sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(reading));
            if (sha != archive.Sha) return;
            goesBack = neverWhollyMade || HoldsTheOnlyMaterials(archive, step, root);
            if (goesBack && isNamedByANewerStep) return;
            if (!goesBack) File.Delete(held);
            else File.Move(held, from);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!goesBack || !ArchivesSaid.TryAdd(held, true)) return;
            string words = Scripting.ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, "putting an archive back in Archived",
                step.ActionKey, Scripting.ActivityTrail.ErrorKind(error), "The archive is left where it is.");
            if (step.Course is { } course) Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.ActionMetAnError, words, course, (int)(step.Section ?? 0));
            else Scripting.ActivityTrail.Note(Scripting.ActivityTrail.Event.ActionMetAnError, words);
        }
    }

    /// <summary>Renames that very zip (<paramref name="identity"/>) in the held place at <paramref name="from"/> back to <paramref name="to"/>, when nothing is there; anything else is left as it is (the mac's <c>putBack</c>).</summary>
    internal static void PutBack(string from, string to, UndoTrashIdentity identity, string root)
    {
        if (!IsInTheHeldPlace(from) || !IsAPlainRelativePath(to)) return;
        if (IdentityAnswer(root, from, identity) != UndoHeldByAnswer.Available) return;
        if (UndoFileIdentity.ReadingAt(UndoDoor.FullPath(root, to)).Kind != UndoIdentityReadingKind.Absent) return;
        try { File.Move(UndoDoor.FullPath(root, from), UndoDoor.FullPath(root, to)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
