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

    // MARK: - Functions

    /// <summary>What one place holds: nothing, a file by its SHA-256, a file another program will not let be read, or something else (a folder, a file that cannot be read).</summary>
    internal abstract record Holding
    {
        private Holding() { }
        internal sealed record Nothing : Holding;
        internal sealed record File(string Sha) : Holding;
        internal sealed record InUse : Holding;
        internal sealed record SomethingElse : Holding;
    }

    /// <summary>The op judged for a move one way.</summary>
    internal enum VerdictKind { CanMove, AlreadyThere, ChangedSince, CannotTell, InUse }

    /// <summary>The verdict and the file (full path) it is about, for in use.</summary>
    internal sealed record Verdict(VerdictKind Kind, string? File = null);

    /// <summary>A file of the move that could not go in: its full path and Windows' error number (0: not known).</summary>
    internal sealed record Failure(string File, int Error);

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
            return new Holding.SomethingElse();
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
            Holding atDestination = HoldingAt(atDestinationPath);
            Holding atKept = HoldingAt(Under(kept, path));
            if (atDestination is Holding.InUse) return new Verdict(VerdictKind.InUse, atDestinationPath);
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
    internal static Failure? Move(UndoOp op, bool backward, string root, UndoSeams? seams = null)
    {
        if (op.Destination is not { } destination || KeptPlace(op, root) is not { } kept) return new Failure(op.Destination ?? "", 0);
        var moved = new List<string>();
        foreach (string path in FilePaths(op))
        {
            string atDestination = Under(destination, path);
            string atKept = Under(kept, path);
            (Holding Destination, Holding Kept) wanted = Side(op, path, afterTheDeploy: !backward);
            if (HoldingAt(atDestination) == wanted.Destination && HoldingAt(atKept) == wanted.Kept) continue;
            if (Exchange(atDestination, atKept, seams) is { } failed)
            {
                for (int index = moved.Count - 1; index >= 0; index--)
                    Exchange(Under(destination, moved[index]), Under(kept, moved[index]), seams: null);
                return failed;
            }
            moved.Add(path);
        }
        if (backward) RemoveEmptyAddedFolders(op, destination);
        else RemoveEmptyFoldersOfRemovedFiles(op, destination);
        return null;
    }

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
        try
        {
            if (secondHolds) System.IO.File.Move(firstCopy, first, overwrite: true);
            else System.IO.File.Delete(first);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            DeleteIfThere(firstCopy);
            DeleteIfThere(secondCopy);
            return new Failure(first, ErrorOf(error));
        }
        // The destination is done; the held place's side follows.
        try
        {
            if (firstHolds) System.IO.File.Move(secondCopy, second, overwrite: true);
            else System.IO.File.Delete(second);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Failure(second, ErrorOf(error));
        }
        return null;
    }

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
