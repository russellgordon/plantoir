namespace Plantoir.Core.Undo;

/// <summary>
/// The folder leg of a deploy step (#1071 D4a1, the mac's <c>UndoFolderDeploy</c>,
/// D4b, with D6b's copy-beside-then-rename built in): a <c>folderDeploy</c> op
/// judged and moved. Each file the op names has two places, the destination
/// and the step's held place (<c>keptIn</c>), and two sides:
/// as the deploy left it (after: the destination holds <c>written</c>, the
/// held place <c>keptFiles</c>) and as before it (the destination holds
/// <c>keptFiles</c>, the held place the deploy's file, kept there for Redo).
/// Undo exchanges each file from after to before, then removes the folders the
/// deploy added when empty; Redo exchanges back. The bytes are never blobs:
/// the held place holds whichever side is not in the destination.
/// </summary>
internal static class UndoFolderDeploy
{
    // MARK: - Stored properties

    /// <summary>The start of a temporary copy's name, beside the place it goes to (the mac's <c>copyPrefix</c>).</summary>
    internal const string CopyPrefix = ".plantoir-exchange-";

    /// <summary>The trail's step when a move cut off part way was settled (the mac's <c>noteTheLeftoversRepaired</c>): the leg, never a path.</summary>
    internal const string FinishingAMoveCutOff = "finishing a folder deploy's move that was cut off";

    /// <summary>The trail's step when a leftover could not be settled, so the move stopped (the mac's <c>noteALeftoverNotRepaired</c>, FL1).</summary>
    internal const string CouldNotFinishAMoveCutOff = "could not finish a folder deploy's move that was cut off";

    // MARK: - Functions

    /// <summary>What one place holds: nothing, a file by its SHA-256, a file another program will not let be read, a file that cannot be read for another reason (what it holds is not known, so it is never called changed), or something else (a folder).</summary>
    internal abstract record Holding
    {
        private Holding() { }
        internal sealed record Nothing : Holding;
        internal sealed record File(string Sha) : Holding;
        internal sealed record InUse : Holding;
        internal sealed record NotRead : Holding;
        internal sealed record SomethingElse : Holding;
    }

    /// <summary>The op judged for a move one way.</summary>
    internal enum VerdictKind { CanMove, AlreadyThere, ChangedSince, CannotTell, InUse }

    /// <summary>The verdict and the file (full path) it is about, for in use.</summary>
    internal sealed record Verdict(VerdictKind Kind, string? File = null);

    /// <summary>Where a test can cut an exchange off (the mac's <c>ExchangeStop</c>).</summary>
    internal enum ExchangeStop
    {
        /// <summary>Both copies whole under their temporary names; nothing renamed yet.</summary>
        AfterTheCopies,
        /// <summary>The destination holds its new file; the held place not yet.</summary>
        AfterTheFirstRename,
        /// <summary>A settle is about to rename the held place's copy in; a stop here stands for that rename refused.</summary>
        AtTheSettleRename,
        /// <summary>A refused exchange is about to rename the destination's file back in, its copy standing beside it; a stop here stands for that rename refused.</summary>
        AtThePutBack,
    }

    /// <summary>Thrown by a test's cut point: the swap stops there as a process killed there would, nothing reversed or tidied.</summary>
    internal sealed class CutOffByATest : Exception;

    /// <summary>What a cut-off exchange left for one file, and what settles it (the mac's <c>Leftover</c>).</summary>
    internal enum Leftover
    {
        /// <summary>No temporary copy beside either place.</summary>
        None,
        /// <summary>The places are a side already: each temporary copy is a spare.</summary>
        RemoveTheCopies,
        /// <summary>The destination holds its new file; the copy beside the held place is renamed into it.</summary>
        RenameTheCopyIntoTheHeldPlace,
        /// <summary>The destination holds its new file and the held place a second copy of it, where the side wants nothing: that copy goes.</summary>
        RemoveTheHeldDuplicate,
        /// <summary>Not something an exchange leaves: judged as it stands.</summary>
        NotAnExchange,
    }

    /// <summary>What settling one file's leftover came to.</summary>
    internal enum SettleAnswer { Nothing, Repaired, CouldNotRepair }

    /// <summary>A file of the move that could not go in: its full path and Windows' error number (0: not known).</summary>
    internal sealed record Failure(string File, int Error)
    {
        /// <summary>
        /// A file could not be put back on the side it started from (#1071,
        /// D4a2's review, HIGH 1): the step is left part way, in flight for
        /// recovery, never "failed" on its list, so no prune can delete a
        /// copy that is the teacher's only one.
        /// </summary>
        internal bool LeftPartWay { get; init; }
    }

    /// <summary>Every file path the op names, kept and written together, sorted.</summary>
    internal static List<string> FilePaths(UndoOp op)
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        if (op.KeptFiles is not null)
        {
            foreach (string path in op.KeptFiles.Keys) paths.Add(path);
        }
        if (op.Written is not null)
        {
            foreach (string path in op.Written.Keys) paths.Add(path);
        }
        return new List<string>(paths);
    }

    /// <summary>What the destination and the held place hold for <paramref name="path"/> on one side.</summary>
    internal static (Holding Destination, Holding Kept) Side(UndoOp op, string path, bool afterTheDeploy)
    {
        Holding deployed = op.Written is not null && op.Written.TryGetValue(path, out string? wrote) ? new Holding.File(wrote) : new Holding.Nothing();
        Holding replaced = op.KeptFiles is not null && op.KeptFiles.TryGetValue(path, out string? kept) ? new Holding.File(kept) : new Holding.Nothing();
        if (afterTheDeploy) return (deployed, replaced);
        return (replaced, deployed);
    }

    /// <summary>What <paramref name="fullPath"/> holds now, read without writing.</summary>
    internal static Holding HoldingAt(string fullPath)
    {
        if (Directory.Exists(fullPath)) return new Holding.SomethingElse();
        if (!System.IO.File.Exists(fullPath)) return new Holding.Nothing();
        try
        {
            return new Holding.File(UndoCheck.Sha(System.IO.File.ReadAllBytes(fullPath)));
        }
        catch (IOException error) when (IsInUse(error.HResult & 0xFFFF))
        {
            return new Holding.InUse();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Holding.NotRead();
        }
    }

    /// <summary>Windows' sharing or lock violation (Win32 32 or 33).</summary>
    internal static bool IsInUse(int error) => error is 32 or 33;

    /// <summary>The held place's folder, inside the working folder, or null when the op names none there.</summary>
    internal static string? KeptPlace(UndoOp op, string root)
    {
        if (op.KeptIn is not { } keptIn || !UndoHeldByZip.IsInTheHeldPlace(keptIn)) return null;
        return Path.Combine(root, keptIn.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string Under(string folder, string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The op's state: after as the deploy left it, before as before it, cannot tell when the destination is not there or a file is held, else neither.</summary>
    internal static UndoOpState StateOf(UndoOp op, string root) => VerdictOf(op, backward: true, root).Kind switch
    {
        VerdictKind.CanMove => UndoOpState.After,
        VerdictKind.AlreadyThere => UndoOpState.Before,
        VerdictKind.ChangedSince => UndoOpState.Neither,
        _ => UndoOpState.CannotTell,
    };

    /// <summary>
    /// The op judged for a move this way (the mac's <c>verdict</c>): every file
    /// on the side wanted is already there; on the side it leaves, it can move;
    /// on neither, it is changed since. A destination not there cannot be told,
    /// never a change since.
    /// </summary>
    internal static Verdict VerdictOf(UndoOp op, bool backward, string root)
    {
        if (!UndoDeployStep.FolderShapeIsKnown(op) || op.Destination is not { } destination || KeptPlace(op, root) is not { } kept)
            return new Verdict(VerdictKind.CannotTell);
        if (!Directory.Exists(destination)) return new Verdict(VerdictKind.CannotTell);
        bool leavingAfter = backward;
        bool everyOneThere = true;
        bool anyToMove = false;
        foreach (string path in FilePaths(op))
        {
            string atDestinationPath = Under(destination, path);
            // Judged as a cut-off exchange's leftovers will be once settled
            // (#1071 D4a2, the mac's review of D4b, MEDIUM 1); nothing is written by a reading.
            (Holding atDestination, Holding atKept) = SettledHoldings(op, path, atDestinationPath, Under(kept, path));
            if (atDestination is Holding.InUse) return new Verdict(VerdictKind.InUse, atDestinationPath);
            if (atKept is Holding.InUse) return new Verdict(VerdictKind.InUse, Under(kept, path));
            if (atDestination is Holding.NotRead || atKept is Holding.NotRead) return new Verdict(VerdictKind.CannotTell);
            (Holding Destination, Holding Kept) leaving = Side(op, path, afterTheDeploy: leavingAfter);
            (Holding Destination, Holding Kept) wanted = Side(op, path, afterTheDeploy: !leavingAfter);
            if (atDestination == wanted.Destination && atKept == wanted.Kept) continue;
            everyOneThere = false;
            if (atDestination == leaving.Destination && atKept == leaving.Kept)
            {
                anyToMove = true;
                continue;
            }
            return new Verdict(VerdictKind.ChangedSince, atDestinationPath);
        }
        if (everyOneThere || !anyToMove) return new Verdict(VerdictKind.AlreadyThere);
        return new Verdict(VerdictKind.CanMove);
    }

    /// <summary>
    /// Each file of the op as recovery judges it, FILE BY FILE
    /// (<c>undo.rule.recovery</c>; #1071 D4a2 fix B): after as the deploy
    /// left it, before as before it, else neither, each named by its full
    /// place in the deploy folder, so two folder ops of one step never share
    /// an entry. A file the same on both sides is not judged. A destination
    /// not there cannot be told: one entry. A file another program holds is in
    /// use, named by its own place, the held copy's included.
    /// </summary>
    internal static List<(string Place, UndoOpState State)> StatesOfEachFile(UndoOp op, string root)
    {
        var states = new List<(string Place, UndoOpState State)>();
        if (!UndoDeployStep.FolderShapeIsKnown(op) || op.Destination is not { } destination || KeptPlace(op, root) is not { } kept
            || !Directory.Exists(destination))
        {
            states.Add((op.PlaceName, UndoOpState.CannotTell));
            return states;
        }
        foreach (string path in FilePaths(op))
        {
            string atDestinationPath = Under(destination, path);
            (Holding atDestination, Holding atKept) = SettledHoldings(op, path, atDestinationPath, Under(kept, path));
            if (atDestination is Holding.InUse || atKept is Holding.InUse)
            {
                // The file held is the one named: the alert says where it is, and asks which program has it.
                states.Add((atDestination is Holding.InUse ? atDestinationPath : Under(kept, path), UndoOpState.InUse));
                continue;
            }
            if (atDestination is Holding.NotRead || atKept is Holding.NotRead)
            {
                states.Add((atDestinationPath, UndoOpState.CannotTell));
                continue;
            }
            (Holding Destination, Holding Kept) after = Side(op, path, afterTheDeploy: true);
            (Holding Destination, Holding Kept) before = Side(op, path, afterTheDeploy: false);
            bool isAfter = atDestination == after.Destination && atKept == after.Kept;
            bool isBefore = atDestination == before.Destination && atKept == before.Kept;
            if (isAfter && isBefore) continue;
            UndoOpState state = UndoOpState.Neither;
            if (isAfter) state = UndoOpState.After;
            else if (isBefore) state = UndoOpState.Before;
            states.Add((atDestinationPath, state));
        }
        return states;
    }

    /// <summary>The deploy folder of the step's folder op that <paramref name="place"/> belongs to (a file of its website, a copy it keeps, or the op itself), or null.</summary>
    internal static string? DeployFolderOf(UndoStep step, string place, string root)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != UndoOp.FolderDeploy || op.Destination is not { } destination) continue;
            if (string.Equals(place, op.PlaceName, StringComparison.Ordinal) || NamesThePlace(op, place, root)) return destination;
            if (KeptPlace(op, root) is { } kept && place.StartsWith(kept + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return destination;
        }
        return null;
    }

    /// <summary>Whether <paramref name="place"/> is one of the places <see cref="StatesOfEachFile"/> names for the op.</summary>
    /// <remarks>Matched by name only, nothing read or hashed (#1071 D4a2 fix D, L1): each file is hashed once per recovery, by <see cref="StatesOfEachFile"/>.</remarks>
    internal static bool NamesThePlace(UndoOp op, string place, string root)
    {
        if (op.Destination is not { } destination) return false;
        foreach (string path in FilePaths(op))
        {
            if (string.Equals(Under(destination, path), place, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// Recovery's put-back of a cut-off move, FILE BY FILE (undo.rule.recovery,
    /// "every file that can be verified is put back"; #1071 D4a2 fix D): only
    /// the files <see cref="StatesOfEachFile"/> judged on the end side
    /// (<paramref name="judgedAtTheEnd"/>, full places) are exchanged back to
    /// the side the work started from (<paramref name="backward"/>: the side
    /// before the deploy); a file changed by hand is never touched. Returns the
    /// number put back, or the failure (the step left part way, in flight).
    /// </summary>
    internal static (int PutBack, Failure? Failed) PutBackEachFileJudged(UndoOp op, bool backward, string root, IReadOnlySet<string> judgedAtTheEnd, UndoSeams? seams)
    {
        if (op.Destination is not { } destination || KeptPlace(op, root) is not { } kept) return (0, new Failure(op.Destination ?? "", 0) { LeftPartWay = true });
        int putBack = 0;
        foreach (string path in FilePaths(op))
        {
            string atDestination = Under(destination, path);
            if (!judgedAtTheEnd.Contains(atDestination)) continue;
            if (Exchange(atDestination, Under(kept, path), seams) is { } failed) return (putBack, failed with { LeftPartWay = true });
            putBack += 1;
        }
        if (backward) RemoveEmptyAddedFolders(op, destination);
        else RemoveEmptyFoldersOfRemovedFiles(op, destination);
        return (putBack, null);
    }

    /// <summary>
    /// The first file changed by hand (<paramref name="inTheWay"/>, full places)
    /// whose teacher's own page (the op's kept bytes for it) is now only in the
    /// held place, though the work started with it in the deploy folder (a Redo
    /// or the deploy itself cut part way): releasing the held place would delete
    /// it (#1071 D4a2 fix D). Null when there is none.
    /// </summary>
    internal static string? FileWhoseOldPageIsOnlyHeld(UndoOp op, bool startedFromBefore, string root, IReadOnlyCollection<string> inTheWay)
    {
        if (!startedFromBefore || op.Destination is not { } destination || KeptPlace(op, root) is not { } kept || op.KeptFiles is null) return null;
        foreach ((string path, string sha) in op.KeptFiles)
        {
            string atDestination = Under(destination, path);
            if (!inTheWay.Contains(atDestination)) continue;
            if (HoldingAt(Under(kept, path)) == new Holding.File(sha)) return atDestination;
        }
        return null;
    }

    /// <summary>The op's file at <paramref name="place"/> by its path within the deploy folder, or null when the op names no such place.</summary>
    internal static string? PathInTheDeployFolder(UndoOp op, string place)
    {
        if (op.Destination is not { } destination) return null;
        foreach (string path in FilePaths(op))
        {
            if (string.Equals(Under(destination, path), place, StringComparison.Ordinal)) return path;
        }
        return null;
    }

    /// <summary>
    /// Every file's cut-off exchange settled (#1071 D4a2), read never
    /// guessed, with one trail line; null when nothing was left or all of it
    /// was settled, or when the op names no deploy folder that is there (its
    /// judging says so). One that cannot be settled leaves the op part way
    /// and keeps the held place's copy (FL1).
    /// </summary>
    internal static Failure? SettleEveryLeftover(UndoOp op, string root, UndoSeams? seams, Action<string>? note)
    {
        if (op.Destination is not { } destination || KeptPlace(op, root) is not { } kept || !Directory.Exists(destination)) return null;
        return SettleEveryLeftover(op, destination, kept, seams, note);
    }

    private static Failure? SettleEveryLeftover(UndoOp op, string destination, string kept, UndoSeams? seams, Action<string>? note)
    {
        int repaired = 0;
        foreach (string path in FilePaths(op))
        {
            int refusedWith = 0;
            SettleAnswer answer = SettleTheLeftover(op, path, Under(destination, path), Under(kept, path), seams, error => refusedWith = error);
            if (answer == SettleAnswer.Repaired) repaired += 1;
            if (answer == SettleAnswer.CouldNotRepair)
            {
                if (repaired > 0) note?.Invoke(RepairedWords(repaired));
                note?.Invoke(NotRepairedWords());
                // The rename refused is the one INTO the held place: that file is the one to ask about.
                return new Failure(Under(kept, path), refusedWith) { LeftPartWay = true };
            }
        }
        if (repaired > 0) note?.Invoke(RepairedWords(repaired));
        return null;
    }

    /// <summary>The temporary copy's place beside <paramref name="fullPath"/>, on its own disk.</summary>
    internal static string CopyPlace(string fullPath) =>
        Path.Combine(Path.GetDirectoryName(fullPath)!, CopyPrefix + Path.GetFileName(fullPath));

    /// <summary>
    /// Moves every file of the op to the side wanted, each by <see cref="Exchange"/>;
    /// a file already on that side is left. On a failure every file moved is
    /// moved back and the failure is returned; null when every file went in.
    /// Then, going back, the folders the deploy added are removed when empty;
    /// going forward, the folders that held only files the deploy removed.
    /// </summary>
    internal static Failure? Move(UndoOp op, bool backward, string root, UndoSeams? seams = null, Action<string>? note = null)
    {
        if (op.Destination is not { } destination || KeptPlace(op, root) is not { } kept) return new Failure(op.Destination ?? "", 0);
        // A cut-off exchange's leftovers are settled first, read never
        // guessed, with one trail line naming the leg (#1071 D4a2). One that
        // cannot be settled stops the move: the held place's copy may be the
        // only copy of the teacher's replaced file, so it is never removed (FL1).
        if (SettleEveryLeftover(op, destination, kept, seams, note) is { } notSettled) return notSettled;
        var moved = new List<string>();
        foreach (string path in FilePaths(op))
        {
            string atDestination = Under(destination, path);
            string atKept = Under(kept, path);
            (Holding Destination, Holding Kept) wanted = Side(op, path, afterTheDeploy: !backward);
            if (HoldingAt(atDestination) == wanted.Destination && HoldingAt(atKept) == wanted.Kept) continue;
            if (Exchange(atDestination, atKept, seams) is { } failed)
            {
                // All or nothing: the files moved before it are put back; one
                // that cannot be leaves the move part way.
                bool everyOneBack = !failed.LeftPartWay;
                for (int index = moved.Count - 1; index >= 0; index--)
                {
                    if (Exchange(Under(destination, moved[index]), Under(kept, moved[index]), seams: null) is not null) everyOneBack = false;
                }
                return everyOneBack ? failed : failed with { LeftPartWay = true };
            }
            moved.Add(path);
        }
        if (backward) RemoveEmptyAddedFolders(op, destination);
        else RemoveEmptyFoldersOfRemovedFiles(op, destination);
        return null;
    }

    /// <summary>One rename that replaces, asked again while another program holds either file (#1037); then the system's own refusal.</summary>
    private static void RenameOnto(string copy, string place) =>
        Models.HeldFiles.WhileHeld(() => System.IO.File.Move(copy, place, overwrite: true), copy, place);

    /// <summary>
    /// Exchanges what <paramref name="first"/> (in the destination) and
    /// <paramref name="second"/> (in the held place) hold; either may hold
    /// nothing. Each file is first COPIED beside the place it goes to, on that
    /// place's own disk; only when both copies stand is each renamed into
    /// place (one rename that replaces), the destination first. Nothing is
    /// removed before its whole copy stands in its new place.
    /// </summary>
    internal static Failure? Exchange(string first, string second, UndoSeams? seams)
    {
        bool firstHolds = System.IO.File.Exists(first);
        bool secondHolds = System.IO.File.Exists(second);
        string firstCopy = CopyPlace(first);
        string secondCopy = CopyPlace(second);
        string reading = first;
        try
        {
            DeleteIfThere(firstCopy);
            DeleteIfThere(secondCopy);
            if (firstHolds)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(second)!);
                System.IO.File.Copy(first, secondCopy, overwrite: true);
            }
            if (secondHolds)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(first)!);
                System.IO.File.Copy(second, firstCopy, overwrite: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DeleteIfThere(firstCopy);
            DeleteIfThere(secondCopy);
            return new Failure(reading, ErrorOf(error));
        }
        if (seams?.FolderExchangeStopsAfterTheCopies?.Invoke(first) == true) return new Failure(first, 0);
        if (seams?.FolderExchangeStopsAt?.Invoke(ExchangeStop.AfterTheCopies, first) == true) throw new CutOffByATest();
        try
        {
            if (secondHolds) RenameOnto(firstCopy, first);
            else System.IO.File.Delete(first);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DeleteIfThere(firstCopy);
            DeleteIfThere(secondCopy);
            return new Failure(first, ErrorOf(error));
        }
        if (seams?.FolderExchangeStopsAt?.Invoke(ExchangeStop.AfterTheFirstRename, first) == true) throw new CutOffByATest();
        // The destination is done. The held file is Plantoir's own kept
        // copy: a read-only attribute it took from the file it copies is
        // cleared, so it never refuses the rename onto it.
        try
        {
            ClearReadOnly(second);
            if (firstHolds) RenameOnto(secondCopy, second);
            else System.IO.File.Delete(second);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PutTheDestinationBack(first, firstHolds, secondCopy, seams, new Failure(second, ErrorOf(error)));
        }
        return null;
    }

    /// <summary>
    /// The rename onto the held file was refused (#1071, D4a2's review,
    /// HIGH 1): the destination is put back as it was, from the copy beside
    /// the held file (copied beside the destination, renamed in, and only
    /// then the copy removed), so a refused exchange leaves the file on the
    /// side it started from, as a refused first rename does. If that is
    /// refused too, the copy beside the held file (the only copy of the
    /// destination's old file) is kept and the exchange is left part way.
    /// </summary>
    private static Failure PutTheDestinationBack(string first, bool firstHolds, string secondCopy, UndoSeams? seams, Failure refused)
    {
        string firstCopy = CopyPlace(first);
        // The destination's file as the first rename left it: on an Undo the
        // teacher's restored page. Its read-only mark is cleared only so the
        // put-back can replace or remove it, and given back if that is refused
        // (the re-review of fix A, L1): the teacher's file keeps what it had.
        FileAttributes? attributesBefore = System.IO.File.Exists(first) ? System.IO.File.GetAttributes(first) : null;
        try
        {
            // What the destination holds now is Plantoir's own copy of the held file.
            if (firstHolds)
            {
                System.IO.File.Copy(secondCopy, firstCopy, overwrite: true);
                ClearReadOnly(first);
                if (seams?.FolderExchangeStopsAt?.Invoke(ExchangeStop.AtThePutBack, first) == true) throw new IOException("The put-back was refused by a test.");
                RenameOnto(firstCopy, first);
                DeleteIfThere(secondCopy);
            }
            else
            {
                ClearReadOnly(first);
                System.IO.File.Delete(first);
            }
            return refused;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DeleteIfThere(firstCopy);
            GiveBackTheAttributes(first, attributesBefore);
            return refused with { LeftPartWay = true };
        }
    }

    /// <summary>
    /// The prune's delete of a step's kept folder in the held place: each
    /// read-only file in it is cleared first, since a recursive delete refuses
    /// one and would leave the folder for good (the re-review of fix A, L3).
    /// The folder is Plantoir's own; a refusal leaves it for the next prune.
    /// </summary>
    internal static void DeleteTheKeptFolder(string keptPath)
    {
        try
        {
            if (!Directory.Exists(keptPath)) return;
            DeleteClearingReadOnlyMarks(keptPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Deletes a kept folder of Plantoir's own, each read-only file in it
    /// cleared first (a recursive delete refuses one). Throws as
    /// <see cref="Directory.Delete(string, bool)"/> does, so a caller that
    /// writes a trail line on a refusal still writes it (the review of batch 7, LOW 1).
    /// </summary>
    internal static void DeleteClearingReadOnlyMarks(string keptPath)
    {
        foreach (string file in Directory.EnumerateFiles(keptPath, "*", SearchOption.AllDirectories)) ClearReadOnly(file);
        Directory.Delete(keptPath, recursive: true);
    }

    /// <summary>Gives a file still in its place the attributes it had before the put-back cleared its read-only mark.</summary>
    private static void GiveBackTheAttributes(string path, FileAttributes? attributesBefore)
    {
        if (attributesBefore is not { } before || !System.IO.File.Exists(path)) return;
        try
        {
            if (System.IO.File.GetAttributes(path) != before) System.IO.File.SetAttributes(path, before);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Clears a read-only attribute on a file of Plantoir's own, when it is there.</summary>
    private static void ClearReadOnly(string path)
    {
        if (!System.IO.File.Exists(path)) return;
        FileAttributes attributes = System.IO.File.GetAttributes(path);
        if ((attributes & FileAttributes.ReadOnly) != 0) System.IO.File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
    }

    /// <summary>
    /// What a cut-off exchange left for one file, read without writing (the
    /// mac's <c>leftover</c>). An exchange copies each file beside the place
    /// it goes to, then renames the destination's copy in, then the held
    /// place's; so the only states it leaves are a side with spare copies, or
    /// the destination done with the held place's copy (or a duplicate) still
    /// to go in.
    /// </summary>
    internal static Leftover LeftoverOf(UndoOp op, string path, string destination, string kept)
    {
        string destinationCopy = CopyPlace(destination);
        string keptCopy = CopyPlace(kept);
        bool anyCopy = System.IO.File.Exists(destinationCopy) || System.IO.File.Exists(keptCopy);
        Holding atDestination = HoldingAt(destination);
        Holding atKept = HoldingAt(kept);
        (Holding Destination, Holding Kept) after = Side(op, path, afterTheDeploy: true);
        (Holding Destination, Holding Kept) before = Side(op, path, afterTheDeploy: false);
        bool isASide = (atDestination == after.Destination && atKept == after.Kept) || (atDestination == before.Destination && atKept == before.Kept);
        if (isASide) return anyCopy ? Leftover.RemoveTheCopies : Leftover.None;
        Holding keptCopyHolds = HoldingAt(keptCopy);
        if (keptCopyHolds is Holding.File
            && ((atDestination == after.Destination && keptCopyHolds == after.Kept) || (atDestination == before.Destination && keptCopyHolds == before.Kept)))
            return Leftover.RenameTheCopyIntoTheHeldPlace;
        if (atKept == atDestination && atDestination is Holding.File
            && ((atDestination == after.Destination && after.Kept is Holding.Nothing) || (atDestination == before.Destination && before.Kept is Holding.Nothing)))
            return Leftover.RemoveTheHeldDuplicate;
        return Leftover.NotAnExchange;
    }

    /// <summary>What the two places will hold once the leftover is settled (the mac's <c>settledHoldings</c>), read without writing.</summary>
    internal static (Holding Destination, Holding Kept) SettledHoldings(UndoOp op, string path, string destination, string kept)
    {
        Holding atDestination = HoldingAt(destination);
        return LeftoverOf(op, path, destination, kept) switch
        {
            Leftover.RenameTheCopyIntoTheHeldPlace => (atDestination, HoldingAt(CopyPlace(kept))),
            Leftover.RemoveTheHeldDuplicate => (atDestination, new Holding.Nothing()),
            _ => (atDestination, HoldingAt(kept)),
        };
    }

    /// <summary>
    /// Settles what a cut-off exchange left for one file, before a move or a
    /// recovery goes on (the mac's <c>settleTheLeftover</c>). The held place's
    /// copy that cannot be renamed in is never removed: it may be the only
    /// copy of the teacher's replaced file (FL1).
    /// </summary>
    /// <param name="refusedWith">Told the system's error when the rename into the held place is refused (#1071, D4a2 fix C: the alert of a step chosen again is the one its first refusal gave).</param>
    internal static SettleAnswer SettleTheLeftover(UndoOp op, string path, string destination, string kept, UndoSeams? seams, Action<int>? refusedWith = null)
    {
        string destinationCopy = CopyPlace(destination);
        string keptCopy = CopyPlace(kept);
        switch (LeftoverOf(op, path, destination, kept))
        {
            case Leftover.None or Leftover.NotAnExchange:
                return SettleAnswer.Nothing;
            case Leftover.RemoveTheCopies:
                DeleteIfThere(destinationCopy);
                DeleteIfThere(keptCopy);
                return SettleAnswer.Repaired;
            case Leftover.RenameTheCopyIntoTheHeldPlace:
                if (seams?.FolderExchangeStopsAt?.Invoke(ExchangeStop.AtTheSettleRename, destination) == true) return SettleAnswer.CouldNotRepair;
                try
                {
                    RenameOnto(keptCopy, kept);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    refusedWith?.Invoke(ErrorOf(error));
                    return SettleAnswer.CouldNotRepair;
                }
                DeleteIfThere(destinationCopy);
                return SettleAnswer.Repaired;
            default:
                // RemoveTheHeldDuplicate: the destination holds the same file.
                DeleteIfThere(kept);
                DeleteIfThere(destinationCopy);
                DeleteIfThere(keptCopy);
                return SettleAnswer.Repaired;
        }
    }

    internal static string RepairedWords(int files) =>
        Scripting.ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, FinishingAMoveCutOff + " (" + files + " file" + (files == 1 ? "" : "s") + ")",
                                                      UndoDeployOffer.DeployActionKey, null, "The folder was set right; nothing was lost.");

    private static string NotRepairedWords() =>
        Scripting.ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, CouldNotFinishAMoveCutOff,
                                                      UndoDeployOffer.DeployActionKey, null, "Nothing was moved; the files kept aside are still there.");

    private static int ErrorOf(Exception error) => error is UnauthorizedAccessException ? 5 : error.HResult & 0xFFFF;

    /// <summary>Removes a copy of the move's own, even one that took a read-only file's attribute from the file it copies.</summary>
    private static void DeleteIfThere(string path)
    {
        try
        {
            if (!System.IO.File.Exists(path)) return;
            System.IO.File.SetAttributes(path, FileAttributes.Normal);
            System.IO.File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Removes <paramref name="folder"/> when it is empty; never a folder holding anything.</summary>
    private static void RemoveIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder, recursive: false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Each folder the deploy added (the op's <c>added</c> entries that are not written files), removed when empty, deepest first.</summary>
    private static void RemoveEmptyAddedFolders(UndoOp op, string destination)
    {
        var folders = new List<string>();
        foreach (string path in op.Added ?? [])
        {
            if (op.Written is not null && op.Written.ContainsKey(path)) continue;
            folders.Add(path);
        }
        RemoveDeepestFirst(folders, destination);
    }

    /// <summary>Redo: the folders that held only files the deploy removed are removed again when empty, deepest first, never the destination itself.</summary>
    private static void RemoveEmptyFoldersOfRemovedFiles(UndoOp op, string destination)
    {
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in op.KeptFiles?.Keys ?? Enumerable.Empty<string>())
        {
            if (op.Written is not null && op.Written.ContainsKey(path)) continue;
            int slash = path.LastIndexOf('/');
            while (slash > 0)
            {
                string parent = path.Substring(0, slash);
                folders.Add(parent);
                slash = parent.LastIndexOf('/');
            }
        }
        RemoveDeepestFirst(new List<string>(folders), destination);
    }

    private static void RemoveDeepestFirst(List<string> folders, string destination)
    {
        folders.Sort((string first, string second) => second.Length.CompareTo(first.Length));
        foreach (string path in folders) RemoveIfEmpty(Under(destination, path));
    }
}
