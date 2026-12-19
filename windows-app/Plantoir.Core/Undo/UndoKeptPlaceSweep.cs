using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// #1071, Round 39 number 5 (2026-12-18; the mac's <c>UndoKeptPlaceSweep</c>,
/// eve batch 6 with its unreadable-line skip): the folders a deploy's folder
/// leg kept what it replaced in that belong to no step are removed, silently,
/// at the next start (<c>shared-rules.json</c> → <c>undo.deployStep.folderLeg</c>,
/// rows <c>undo.keptPlaceSweepCases</c>).
/// </summary>
/// <remarks>
/// A deploy stopped by Quit Anyway never writes its step and never runs its
/// own <see cref="UndoDeployRecord.RemoveKeptPlaces"/>, so its
/// <c>deploy-&lt;pid&gt;-&lt;uuid&gt;</c> folder would stay in the held place
/// for good. At the first prune of each working folder's list in a process
/// (after its recovery, in the same hold: <see cref="UndoJournal.Prune"/>),
/// every folder directly in the held place whose name starts <c>deploy-</c>,
/// that no step the list still knows names in an op's <c>keptIn</c> (whatever
/// its state: on the list, in flight, closed and not yet pruned away), and
/// whose <c>&lt;pid&gt;</c> is known not to be running on this computer, is
/// removed. Nothing else is ever removed: not a file, not a zip, not anything
/// in a subfolder, never anything outside the held place. The sweep never
/// waits and never fails its prune.
/// </remarks>
internal static class UndoKeptPlaceSweep
{
    // ---- Nested types ---------------------------------------------------------

    /// <summary>How the part of a kept folder's name after <c>deploy-</c> reads.</summary>
    internal enum NameReading
    {
        /// <summary>The whole of it is a UUID: no <c>&lt;pid&gt;</c>.</summary>
        NoProcess,

        /// <summary><c>&lt;pid&gt;-&lt;UUID&gt;</c> with <c>&lt;pid&gt;</c> decimal digits that fit a process id.</summary>
        Process,

        /// <summary>Anything else (<c>&lt;x&gt;-&lt;UUID&gt;</c> with <c>&lt;x&gt;</c> not digits, a name of neither shape): kept.</summary>
        NotPlantoirs,
    }

    // ---- Stored properties ----------------------------------------------------

    /// <summary>
    /// The lists already swept in this process, by their folder's full path
    /// (one list per working folder, so this is "each working folder once").
    /// A concurrent set: prunes of different lists may run on different threads.
    /// </summary>
    private static readonly ConcurrentDictionary<string, byte> SweptLists = new(StringComparer.OrdinalIgnoreCase);

    private const int UuidLength = 36;

    // ---- Functions ------------------------------------------------------------

    /// <summary>
    /// Called by <see cref="UndoJournal.Prune"/> inside the list's hold, after
    /// recovery. Sweeps the held place of the working folder this list belongs
    /// to the first time it is called for this list in this process; later
    /// calls do nothing. A list holding a line this version cannot read, or
    /// whose working folder cannot be reached now, is not marked, so a later
    /// prune sweeps it.
    /// </summary>
    internal static void SweepOnce(UndoJournal journal, UndoFolded folded)
    {
        string listKey = Path.GetFullPath(journal.Folder);
        if (SweptLists.ContainsKey(listKey)) return;
        // A line this version cannot read may name a kept folder: while the
        // list holds one, nothing is swept (the mac's d0c68a548).
        if (folded.Barriers.Count > 0) return;
        foreach (UndoFoldedStep step in folded.Steps.Values)
        {
            if (!step.Readable) return;
        }
        if (NewestWorkingFolderStep(folded) is not { } newest || journal.ReachedRoot(newest) is not { } root) return;
        // Marked once the working folder is reached; the list's hold keeps
        // two prunes of one list from running at once.
        SweptLists[listKey] = 0;
        Sweep(root, KeptFolderNames(folded), journal.KeptPlaceOwnerMayBeRunning);
    }

    /// <summary>The newest step the list knows that names a working folder (the mac's <c>workingFolder(of:)</c>).</summary>
    private static UndoStep? NewestWorkingFolderStep(UndoFolded folded)
    {
        UndoStep? found = null;
        foreach (UndoFoldedStep step in folded.Steps.Values)
        {
            if (step.Step.WorkingFolder is not null) found = step.Step;
        }
        return found;
    }

    /// <summary>
    /// Every kept folder's name that a step the list still knows names,
    /// whatever its state; compared without case. Any op's <c>keptIn</c>
    /// counts, so an op this version cannot act on still keeps its folder.
    /// </summary>
    internal static IReadOnlySet<string> KeptFolderNames(UndoFolded folded)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (UndoFoldedStep step in folded.Steps.Values)
        {
            foreach (UndoOp op in step.Step.Ops)
            {
                if (op.KeptIn is not { } keptIn || !UndoHeldByZip.IsInTheHeldPlace(keptIn)) continue;
                names.Add(keptIn[(UndoHeldByZip.HeldPlace.Length + 1)..]);
            }
        }
        return names;
    }

    /// <summary>Removes each folder directly in <paramref name="root"/>'s held place that the rule lets go, and nothing else.</summary>
    internal static void Sweep(string root, IReadOnlySet<string> namedByAStep, Func<int, bool> mayBeRunning)
    {
        string heldPlace;
        List<string> folders;
        try
        {
            heldPlace = Path.GetFullPath(Path.Combine(root, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar)));
            if (!Directory.Exists(heldPlace)) return;
            folders = Directory.EnumerateDirectories(heldPlace).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return;
        }
        foreach (string folder in folders)
        {
            string name = Path.GetFileName(folder);
            if (!ShouldRemove(name, namedByAStep, mayBeRunning)) continue;
            // Directly in the held place, and nowhere else.
            if (!UndoHeldByZip.IsInTheHeldPlace(UndoHeldByZip.HeldPlace + "/" + name)) continue;
            string entry = Path.Combine(heldPlace, name);
            if (!string.Equals(Path.GetDirectoryName(Path.GetFullPath(entry)), heldPlace, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                UndoFolderDeploy.DeleteClearingReadOnlyMarks(entry);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // As RemoveKeptPlaces writes it: never swallowed, no path.
                ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError,
                    ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoDeployRecord.RemovingAKeptFolder,
                        UndoDeployOffer.DeployActionKey, ActivityTrail.ErrorKind(error), "The folder is left as it was."));
            }
        }
    }

    /// <summary>The rule on one folder's name directly in the held place: it starts <c>deploy-</c>, no step names it, and its process is known not to be running.</summary>
    internal static bool ShouldRemove(string name, IReadOnlySet<string> namedByAStep, Func<int, bool> mayBeRunning)
    {
        if (!name.StartsWith(UndoDeployRecord.KeptFolderPrefix, StringComparison.Ordinal)) return false;
        if (namedByAStep.Contains(name)) return false;
        (NameReading reading, int pid) = Reading(name);
        return reading switch
        {
            NameReading.NoProcess => true,
            // A <pid> of 0 is kept before any liveness check is asked.
            NameReading.Process => pid > 0 && !mayBeRunning(pid),
            _ => false,
        };
    }

    /// <summary>How a <c>deploy-</c> name reads (<c>undo.deployStep.folderLeg</c>), with its pid when it has one.</summary>
    internal static (NameReading Reading, int Pid) Reading(string name)
    {
        if (!name.StartsWith(UndoDeployRecord.KeptFolderPrefix, StringComparison.Ordinal)) return (NameReading.NotPlantoirs, 0);
        string rest = name[UndoDeployRecord.KeptFolderPrefix.Length..];
        if (IsAUuid(rest)) return (NameReading.NoProcess, 0);
        if (rest.Length < UuidLength + 2) return (NameReading.NotPlantoirs, 0);
        string uuidPart = rest[^UuidLength..];
        string beforeUuid = rest[..^UuidLength];
        if (!IsAUuid(uuidPart) || !beforeUuid.EndsWith('-')) return (NameReading.NotPlantoirs, 0);
        string pidText = beforeUuid[..^1];
        if (pidText.Length == 0) return (NameReading.NotPlantoirs, 0);
        foreach (char character in pidText)
        {
            if (character is < '0' or > '9') return (NameReading.NotPlantoirs, 0);
        }
        if (!int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out int pid)) return (NameReading.NotPlantoirs, 0);
        return (NameReading.Process, pid);
    }

    /// <summary>8-4-4-4-12 hexadecimal digits, either case.</summary>
    private static bool IsAUuid(string text) => text.Length == UuidLength && Guid.TryParseExact(text, "D", out _);

    /// <summary>
    /// Whether any process with that id may be running on this computer,
    /// whatever its name and whenever it started; true when it cannot be told.
    /// </summary>
    internal static bool ProcessMayBeRunning(int pid)
    {
        try
        {
            using Process found = Process.GetProcessById(pid);
            try { return !found.HasExited; }
            catch (Exception error) when (error is InvalidOperationException) { return false; }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or NotSupportedException) { return true; }
        }
        catch (ArgumentException) { return false; }                  // no such process
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException) { return true; }
    }
}
