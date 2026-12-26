namespace Plantoir.Core.Undo;

/// <summary>
/// Every Undo list of this process (#949 W1, Round 24; the mac's M1): one
/// list for each working folder, at <c>undo\folders\&lt;folder id&gt;\</c>,
/// and one for steps made with no working folder, at <c>undo\no-folder\</c>
/// (<see cref="UndoJournalLocation"/>). Each is a whole list with its own
/// lock, <c>computer-id</c>, segments and content, so a change in one folder
/// never cuts, bars, clears, prunes or waits for another's. A list's
/// directory is named by the folder's id (<c>courses\.internal\folder-id</c>),
/// never by its name, so a folder renamed or moved keeps its list.
///
/// <para>The composition root: the app and every <c>plantoir-mcp.exe</c> use
/// <see cref="Current"/>, made after <c>--state-dir</c> is applied; a test
/// makes its own over a throwaway folder.</para>
/// </summary>
internal sealed class UndoLists
{
    // ---- Stored properties ----------------------------------------------------------

    private static readonly Lazy<UndoLists> TheProcess = new(
        () => new UndoLists(UndoJournalLocation.Folder, UndoTrail.ToTheActivityTrail),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Dictionary<string, UndoForThisProcess> _made = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _clock;

    // ---- Initializer ----------------------------------------------------------------

    /// <param name="root">The <c>undo\</c> folder the lists are kept under.</param>
    /// <param name="trail">Where Undo's trail lines go: the real activity trail in the app.</param>
    internal UndoLists(string root, Action<UndoTrailLine>? trail, TimeProvider? clock = null, IUndoMaintainers? maintainers = null)
    {
        Root = root;
        Trail = trail;
        _clock = clock ?? TimeProvider.System;
        Maintainers = maintainers ?? new UndoSectionFrontPage();
        OutsideUndo = new OutsideUndoLists(this, _clock);
    }

    // ---- Computed properties --------------------------------------------------------

    /// <summary>This process's lists, made the first time they are asked for (after <c>--state-dir</c>).</summary>
    internal static UndoLists Current => TheProcess.Value;

    internal string Root { get; }
    internal Action<UndoTrailLine>? Trail { get; }
    internal IUndoMaintainers Maintainers { get; }

    /// <summary>The whole-course changes made outside Undo (#1070): never among <see cref="EveryList"/>.</summary>
    internal OutsideUndoLists OutsideUndo { get; }

    // ---- Functions ------------------------------------------------------------------

    /// <summary>
    /// The list of the working folder at <paramref name="workingFolder"/>,
    /// making the folder's id when it has none yet (as a step's begin does);
    /// with no working folder, the no-folder list. Throws
    /// <see cref="UndoJournalException"/> (<see cref="UndoJournalFailure.CouldNotWrite"/>)
    /// when the id can be neither read nor made, and when the folder is not
    /// there: the Edit menu asks each time a window comes to the front, and
    /// making the id would make a folder that was moved anew (#1068).
    /// </summary>
    internal UndoForThisProcess ForWorkingFolder(string? workingFolder)
    {
        if (workingFolder is null) return NoFolder();
        if (!Directory.Exists(workingFolder))
            throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder is not there.");
        return Made(UndoJournalLocation.FolderFor(Root, IdentityMadeFor(workingFolder)));
    }

    /// <summary>The folder's id, made when it has none yet; throws as <see cref="ForWorkingFolder"/> says.</summary>
    internal string IdentityMadeFor(string workingFolder) =>
        new FolderIdentityFile(IdentityFileOf(workingFolder), _clock).ReadOrMake()
            ?? throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder's identifier could not be read or made.");

    /// <summary>The folder's id as it is, making nothing; null when it has none or it cannot be read.</summary>
    internal string? ExistingIdentityOf(string workingFolder) =>
        new FolderIdentityFile(IdentityFileOf(workingFolder), _clock).Read().Identifier;

    /// <summary>
    /// The list a working folder already has, read without making anything: null
    /// when the folder has no identifier or its list was never made (#949 S1, the
    /// backups prune).
    /// </summary>
    internal UndoJournal? ExistingJournalFor(string workingFolder)
    {
        if (ExistingIdentityOf(workingFolder) is not { } identity) return null;
        string folder = UndoJournalLocation.FolderFor(Root, identity);
        return Directory.Exists(folder) ? Made(folder).Journal : null;
    }

    /// <summary>The list of steps made with no working folder open (Round 27 number 4; W5 hands them over).</summary>
    internal UndoForThisProcess NoFolder() => Made(UndoJournalLocation.NoFolder(Root));

    /// <summary>
    /// A window has just opened the working folder at <paramref name="workingFolder"/>:
    /// the steps made with no working folder open join its list (#949 W5,
    /// Round 27 number 4; <see cref="UndoNoFolderHandOver"/>). Never throws: a
    /// failure writes one line and leaves the steps for the next folder opened.
    /// </summary>
    internal int HandOverTheNoFolderSteps(string workingFolder)
    {
        if (!Directory.Exists(UndoJournalLocation.NoFolder(Root))) return 0;
        UndoForThisProcess noFolder = NoFolder();
        try
        {
            return UndoNoFolderHandOver.HandOver(noFolder.Journal, () => ForWorkingFolder(workingFolder).Journal, workingFolder, Trail);
        }
        catch (Exception error)
        {
            // Any error, expected or not (w5 review LOW): the task runs unobserved, so one line is written either way (Round 30).
            string words = Plantoir.Core.Scripting.ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoRecovery.HandingOverChangesMadeWithNoFolderOpen,
                                                                                    null, Plantoir.Core.Scripting.ActivityTrail.ErrorKind(error), UndoRecovery.TriesAgain);
            Trail?.Invoke(new UndoTrailLine(Plantoir.Core.Scripting.ActivityTrail.Event.ActionMetAnError, null, null, words));
            return 0;
        }
    }

    /// <summary>
    /// A list of its own in the temporary folder, never one of these lists
    /// (the mac's M7, <c>JournaledStep.listOfItsOwn()</c>): an outside
    /// assistant's change goes through the same door, all or none, and the
    /// caller removes it once made, so it appends no step anywhere.
    /// </summary>
    internal UndoForThisProcess OfItsOwn() =>
        new(Path.Combine(Path.GetTempPath(), "plantoir-outside-change-" + Guid.NewGuid().ToString("N")), Trail, _clock, Maintainers);

    /// <summary>Every list on disk now: each folder's under <c>folders\</c>, then the no-folder list.</summary>
    internal IReadOnlyList<UndoForThisProcess> EveryList()
    {
        var lists = new List<UndoForThisProcess>();
        string folders = Path.Combine(Root, "folders");
        if (Directory.Exists(folders))
        {
            foreach (string one in Directory.EnumerateDirectories(folders).Order(StringComparer.OrdinalIgnoreCase))
                lists.Add(Made(one));
        }
        if (Directory.Exists(UndoJournalLocation.NoFolder(Root))) lists.Add(NoFolder());
        return lists;
    }

    /// <summary>
    /// Recovery at launch over every list, each in turn in its own lock (the
    /// mac's M1): first a folder's list long unused is removed whole, then
    /// each list left is recovered. Never throws. Returns the folders of the
    /// lists recovered.
    /// </summary>
    internal IReadOnlyList<string> RecoverEveryListAtLaunch(Action<string>? diagnostic = null)
    {
        // What a killed Plantoir left of a whole-course change outside Undo (#1070).
        OutsideUndo.SettleEveryList(diagnostic);
        var recovered = new List<string>();
        IReadOnlyList<UndoForThisProcess> lists;
        try { lists = EveryList(); }
        catch (Exception error)
        {
            diagnostic?.Invoke($"undo recovery at launch did not run: {error.GetType().Name}: {error.Message}");
            return recovered;
        }
        foreach (UndoForThisProcess list in lists)
        {
            if (RemovedAsLongUnused(list, diagnostic)) continue;
            list.RecoverAtLaunch(diagnostic);
            recovered.Add(list.Folder);
        }
        return recovered;
    }

    /// <summary><see cref="RecoverEveryListAtLaunch"/> for this process, on a thread of its own: no UI thread waits on a list's lock.</summary>
    internal static Task RecoverThisProcessAtLaunch(Action<string>? diagnostic = null) =>
        Task.Run(() =>
        {
            try { Current.RecoverEveryListAtLaunch(diagnostic); }
            catch (Exception error) { diagnostic?.Invoke($"undo recovery at launch did not run: {error.GetType().Name}: {error.Message}"); }
        });

    /// <summary>
    /// Removes a working folder's list no one has used for longer than steps
    /// are kept and their grace (<see cref="UndoLimits.DaysKept"/> +
    /// <see cref="UndoLimits.Grace"/>): its newest file older than that, the
    /// clock not behind it, and no step on it still in flight. Only while its
    /// lock file can be had alone at once (no other process holds the list);
    /// by explicit path. The no-folder list is never removed this way.
    /// </summary>
    private bool RemovedAsLongUnused(UndoForThisProcess list, Action<string>? diagnostic)
    {
        if (string.Equals(list.Folder, UndoJournalLocation.NoFolder(Root), StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            DateTime newest = DateTime.MinValue;
            var files = new List<string>();
            foreach (string file in Directory.EnumerateFiles(list.Folder, "*", SearchOption.AllDirectories))
            {
                files.Add(file);
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written > newest) newest = written;
            }
            DateTime now = _clock.GetUtcNow().UtcDateTime;
            if (newest > now || !(newest < now - (UndoLimits.DaysKept + UndoLimits.Grace))) return false;
            foreach (UndoFoldedStep step in list.Journal.Read().Folded.Steps.Values)
            {
                if (step.State is UndoStepState.Begun or UndoStepState.Undoing or UndoStepState.Redoing) return false;
            }
            string lockPath = list.Journal.LockPath;
            using (FileStream? alone = File.Exists(lockPath)
                       ? new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                       : null)
            {
                foreach (string file in files)
                {
                    if (!string.Equals(file, lockPath, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
                }
            }
            Directory.Delete(list.Folder, recursive: true);
            lock (_made) _made.Remove(list.Folder);
            diagnostic?.Invoke($"undo removed a list unused for {UndoLimits.DaysKept.Days + UndoLimits.Grace.Days} days: {Path.GetFileName(list.Folder)}");
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UndoJournalException or UndoListUnreadableException)
        {
            UndoRecovery.SayAnError(list.Trail, list.Memory, UndoProcessMemory.KeyOf(list.Folder) + "#" + UndoRecovery.RemovingAnUnusedList,
                                    null, null, UndoRecovery.RemovingAnUnusedList, null, error, UndoRecovery.ListLeftAsItWas);
            return false;
        }
    }

    private UndoForThisProcess Made(string folder)
    {
        lock (_made)
        {
            if (!_made.TryGetValue(folder, out UndoForThisProcess? list))
            {
                list = new UndoForThisProcess(folder, Trail, _clock, Maintainers);
                _made[folder] = list;
            }
            return list;
        }
    }

    private static string IdentityFileOf(string workingFolder) =>
        Path.Combine(workingFolder, "courses", ".internal", "folder-id");
}
