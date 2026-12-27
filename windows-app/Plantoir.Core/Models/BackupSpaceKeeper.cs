using System.Globalization;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Keeps one working folder's backups under the limit (#1063, the mac's
/// <c>BackupSpaceKeeper</c>), after a backup is saved: brings every course
/// back to its five, measures, moves Plantoir's own oldest backups to the
/// Recycle Bin, starts one sweep of the shared pictures, writes one trail
/// line, and says when the one alert is due.
/// </summary>
/// <remarks>
/// Nothing in the product awaits a pass. The passes of one working folder run
/// one after another. Who holds a backup is asked AFTER the measuring, inside
/// the one lock (<see cref="BackupHolds.Gate"/>), and the removals happen
/// before it is let go of.
///
/// <para>Only the app runs one. <c>plantoir-mcp</c> cannot see what the app's
/// windows hold, so it removes nothing (<see cref="ServesAnAssistant"/>). On
/// Windows that program also saves the copies of the app's OWN assistant and
/// menus, so the app starts their pass when the call that saved one ends
/// (<see cref="CopiesSavedByAServer"/>).</para>
/// </remarks>
public static class BackupSpaceKeeper
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>What one pass did.</summary>
    public sealed record Outcome
    {
        /// <summary>The backups moved to the Recycle Bin.</summary>
        public IReadOnlyList<string> Moved { get; init; } = [];

        public int CouldNotMove { get; init; }

        /// <summary>The drive keeps no Recycle Bin, so nothing (more) was moved.</summary>
        public bool HasNoRecycleBin { get; init; }

        /// <summary>Something had to go, but who still needs a backup could not be told, so nothing was moved.</summary>
        public bool CouldNotTell { get; init; }

        /// <summary>How many the five newest rule deleted, over every course.</summary>
        public int PrunedByTheFives { get; init; }

        /// <summary>What the backups use once the pass is over.</summary>
        public long InUse { get; init; }
    }

    /// <summary>What a window on the folder has to hear when a pass, or the pruning at an opening, ends.</summary>
    /// <param name="BackupsWent">Its Backups list is to be read again.</param>
    /// <param name="AlertIsDue">The one alert is due, with <paramref name="InUse"/> and <paramref name="Limit"/>.</param>
    public sealed record News(string CoursesDirectory, bool BackupsWent, bool AlertIsDue, long InUse, BackupSpaceLimit Limit);

    /// <summary>What a test puts in place of the product's own, for its own flow; null in the product.</summary>
    internal sealed class Watch
    {
        /// <summary>The settings as the store has them.</summary>
        public Func<StoredBackupSpace?>? Stored;

        public IUndoRecycleBin? Bin;

        /// <summary>The clock a stamp is judged against.</summary>
        public DateTime? Now;

        /// <summary>Run once a pass has measured, before it takes the lock and asks who holds a backup.</summary>
        public Action? OnceMeasured;

        /// <summary>Run by the five newest rule once it has asked who holds a backup, before it deletes any.</summary>
        public Action? OnceAskedByTheFives;

        /// <summary>The pass, or the pruning at an opening, started last.</summary>
        public Task<Outcome>? LastStarted;

        /// <summary>How many were started.</summary>
        public int StartCount;
    }

    // ---- Stored properties ---------------------------------------------------------

    internal static readonly AsyncLocal<Watch?> Watching = new();

    /// <summary>
    /// Set by the test assembly alone: a copy saved by a test that is not
    /// watching starts no pass, so none outlives its test (as
    /// <see cref="SharedMediaSweeping"/>'s).
    /// </summary>
    internal static bool OnlyWhenWatched;

    /// <summary>A test's answer to <see cref="ServesAnAssistant"/>, for its own flow.</summary>
    internal static readonly AsyncLocal<bool?> ServesAnAssistantInATest = new();

    private static volatile bool s_servesAnAssistant;

    private static readonly object s_passesLock = new();

    /// <summary>The pass started last for each working folder: the next one waits for it. Under <see cref="s_passesLock"/>.</summary>
    private static readonly Dictionary<string, Task<Outcome>> s_newestPasses = new(StringComparer.OrdinalIgnoreCase);

    // ---- Computed properties -------------------------------------------------------

    /// <summary>Whether this is the process an assistant talks to, which removes no backup (<c>spaceLimit.whoRemoves</c>).</summary>
    public static bool ServesAnAssistant => ServesAnAssistantInATest.Value ?? s_servesAnAssistant;

    // ---- Functions: starting -------------------------------------------------------

    /// <summary>Raised off any window's thread, with no lock held, when a pass or an opening's pruning has something to say.</summary>
    public static event Action<News>? Ended;

    /// <summary>Said once by <c>plantoir-mcp</c>, before it serves anything.</summary>
    public static void ThisProcessServesAnAssistant() => s_servesAnAssistant = true;

    /// <summary>
    /// Starts one pass after <paramref name="backupPath"/> was saved, and
    /// returns at once; the backup is held until its pass is over. A Back Up
    /// the teacher pressed removes nothing, and neither does a backup saved
    /// before the one alert was answered (ruling 181).
    /// </summary>
    /// <param name="toldWhenSaved">Whether the alert had been answered when the backup was saved; read now when it is not given.</param>
    public static Task<Outcome> Start(string backupPath, BackupOccasion occasion, string coursesDirectory, bool? toldWhenSaved = null)
    {
        if (!Runs) return Task.FromResult(new Outcome());
        bool told = toldWhenSaved ?? ReadStored()?.Told ?? false;
        bool removes = occasion.IsPlantoirsOwn && told;
        IDisposable justMade = BackupHolds.HoldUntilItsPass(backupPath);
        return AfterThePassBefore(coursesDirectory, () =>
        {
            try { return KeepUnderTheLimit(removes, coursesDirectory); }
            finally { justMade.Dispose(); }
        });
    }

    /// <summary>
    /// Brings every course of a folder a window has just opened back to its
    /// five (#1145, <c>pruneHolds.appPrunes</c>), and returns at once.
    /// </summary>
    public static Task<Outcome> StartPruningAtOpening(string coursesDirectory)
    {
        if (!Runs) return Task.FromResult(new Outcome());
        return AfterThePassBefore(coursesDirectory, () =>
        {
            int pruned = CourseArchiver.PruneEveryCourse(coursesDirectory, Watching.Value?.Now);
            if (pruned > 0)
            {
                SharedMediaSweeping.Start(coursesDirectory);
                Ended?.Invoke(new News(coursesDirectory, true, false, 0, BackupSpaceLimit.OneGigabyte));
            }
            return new Outcome { PrunedByTheFives = pruned };
        });
    }

    private static bool Runs => !ServesAnAssistant && (!OnlyWhenWatched || Watching.Value is not null);

    private static StoredBackupSpace? ReadStored() =>
        Watching.Value?.Stored is { } stored ? stored() : StoredBackupSpace.Read();

    /// <summary>Runs <paramref name="work"/> off this thread, once the folder's pass before it has ended.</summary>
    private static Task<Outcome> AfterThePassBefore(string coursesDirectory, Func<Outcome> work)
    {
        string folder = WorkingFolder.Resolved(coursesDirectory);
        Task<Outcome> mine;
        lock (s_passesLock)
        {
            Task before = s_newestPasses.TryGetValue(folder, out Task<Outcome>? newest) ? newest : Task.CompletedTask;
            mine = Task.Run(async () =>
            {
                await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return work();
            });
            s_newestPasses[folder] = mine;
        }
        if (Watching.Value is { } watch)
        {
            watch.LastStarted = mine;
            Interlocked.Increment(ref watch.StartCount);
        }
        return mine;
    }

    /// <summary>A backup went outside a pass (one a newer one replaced, #1068): every window on the folder reads its backups again. With no lock held.</summary>
    internal static void SayThatABackupWent(string coursesDirectory) =>
        Ended?.Invoke(new News(coursesDirectory, true, false, 0, BackupSpaceLimit.OneGigabyte));

    // ---- Functions: one pass -------------------------------------------------------

    private static Outcome KeepUnderTheLimit(bool removes, string coursesDirectory)
    {
        Watch? watch = Watching.Value;
        // The fives of every course first (#1145), alert answered or not:
        // copies an outside assistant made are cleared by nothing else.
        int pruned = CourseArchiver.PruneEveryCourse(coursesDirectory, watch?.Now);
        IReadOnlyList<BackupSpace.Entry> measured = BackupSpace.Entries(coursesDirectory);
        watch?.OnceMeasured?.Invoke();

        Outcome outcome;
        List<BackupSpace.Entry> staying;
        StoredBackupSpace? stored;
        lock (BackupHolds.Gate)
        {
            stored = ReadStored();
            // One deleted while the pass measured is not counted.
            staying = measured.Where(entry => File.Exists(entry.Item.FilePath)).ToList();
            outcome = removes && stored is not null
                ? MakeRoom(staying, stored.Limit, coursesDirectory, watch)
                : new Outcome();
        }
        staying.RemoveAll(entry => !File.Exists(entry.Item.FilePath));
        outcome = outcome with { PrunedByTheFives = pruned, InUse = BackupSpace.InUse(staying) };

        bool backupsWent = pruned > 0 || outcome.Moved.Count > 0;
        if (backupsWent) SharedMediaSweeping.Start(coursesDirectory);
        if (TrailLine(outcome) is { } line) ActivityTrail.Note(ActivityTrail.Event.BackupsMovedForSpace, line);
        bool alertIsDue = stored is { Told: false } && BackupSpace.IsAlertDue(staying, stored.Limit);
        if (backupsWent || alertIsDue)
        {
            Ended?.Invoke(new News(coursesDirectory, backupsWent, alertIsDue, outcome.InUse,
                                   stored?.Limit ?? BackupSpaceLimit.OneGigabyte));
        }
        return outcome;
    }

    /// <summary>Asks who holds what and moves what has to go. Inside <see cref="BackupHolds.Gate"/>.</summary>
    private static Outcome MakeRoom(IReadOnlyList<BackupSpace.Entry> entries, BackupSpaceLimit limit, string coursesDirectory, Watch? watch)
    {
        var backups = entries.Select(entry => entry.Item).ToList();
        if (BackupHolds.HeldPaths(backups, coursesDirectory) is not { } held)
        {
            // Said only when something would otherwise have moved (page eight, decision 5).
            BackupSpace.Decision ifNothingWereHeld = BackupSpace.Decide(entries, limit, new HashSet<string>(), watch?.Now);
            return new Outcome { CouldNotTell = ifNothingWereHeld.ToRemove.Count > 0 };
        }
        // One kept online only would go to that service's own bin, not this
        // PC's: Delete Backup asks about it, so nothing takes it by itself.
        foreach (BackupItem backup in backups)
        {
            if (OneDriveFile.IsKeptOnlineOnly(backup.FilePath) || OneDriveFile.IsKeptOnlineOnlyByAnotherService(backup.FilePath))
                held.Add(BackupHolds.Comparable(backup.FilePath));
        }
        return MoveToTheRecycleBin(BackupSpace.Decide(entries, limit, held, watch?.Now).ToRemove, coursesDirectory,
                                   watch?.Bin ?? UndoRecycleBinForThisProcess.Current);
    }

    /// <summary>
    /// Moves these to the Recycle Bin, oldest first. A drive with none says so
    /// at the first and nothing more is tried; a backup its Recycle Bin cannot
    /// take beside the others of this pass is never handed to the shell, which
    /// would delete it, or one of them, for good.
    /// </summary>
    /// <remarks>
    /// The pictures of a small backup are held first, as Delete Backup holds
    /// them (<see cref="SharedMediaStore.KeepForUndo"/>, 61 days), so one put
    /// back from the Recycle Bin is whole. No hold, no move.
    /// </remarks>
    private static Outcome MoveToTheRecycleBin(IReadOnlyList<BackupSpace.Entry> leaving, string coursesDirectory, IUndoRecycleBin bin)
    {
        var store = new SharedMediaStore(coursesDirectory);
        var moved = new List<string>();
        int couldNotMove = 0;
        bool hasNoRecycleBin = false;
        long sent = 0;
        foreach (BackupSpace.Entry entry in leaving)
        {
            string path = entry.Item.FilePath;
            if (bin.LimitFor(path) is not { } mostItTakes)
            {
                hasNoRecycleBin = true;
                break;
            }
            if (entry.Bytes > mostItTakes - sent)
            {
                couldNotMove++;
                continue;
            }
            string? picturesHeldBy = null;
            try
            {
                if (entry.Pictures.Count > 0)
                {
                    string holdId = "space-" + Guid.NewGuid().ToString("D").ToUpperInvariant();
                    store.KeepForUndo(holdId, entry.Pictures.Keys.ToHashSet(StringComparer.Ordinal), DateTimeOffset.UtcNow);
                    picturesHeldBy = holdId;
                }
                bin.Recycle(path);
                moved.Add(path);
                sent += entry.Bytes;
            }
            catch (Exception error)
            {
                // Gone all the same (moved, and then an error): its pictures stay held.
                bool isStillThere = File.Exists(path);
                if (isStillThere && picturesHeldBy is not null) store.ReleaseForUndo(picturesHeldBy);
                if (error is UndoNoRecycleBinException)
                {
                    hasNoRecycleBin = true;
                    break;
                }
                if (isStillThere) couldNotMove++;
            }
        }
        return new Outcome { Moved = moved, CouldNotMove = couldNotMove, HasNoRecycleBin = hasNoRecycleBin };
    }

    /// <summary>The line on the trail, or null when nothing had to go. Never a size.</summary>
    internal static string? TrailLine(Outcome outcome)
    {
        static string Counted(int count) => count == 1 ? "1 backup" : string.Create(CultureInfo.InvariantCulture, $"{count} backups");
        var parts = new List<string>();
        if (outcome.Moved.Count > 0)
            parts.Add($"moved {Counted(outcome.Moved.Count)} Plantoir made to the Recycle Bin to stay under the limit: "
                      + string.Join(", ", outcome.Moved.Select(path => Path.GetFileName(path))));
        if (outcome.HasNoRecycleBin) parts.Add("moved no backups to the Recycle Bin: this drive has no Recycle Bin");
        if (outcome.CouldNotTell) parts.Add("moved no backups to the Recycle Bin: Plantoir could not tell which backups are still needed");
        if (outcome.CouldNotMove > 0) parts.Add($"could not move {Counted(outcome.CouldNotMove)} to the Recycle Bin");
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    // ---- Functions: the copies the app's own servers save --------------------------

    /// <summary>
    /// Around ONE call to a server the app started (its assistant's or its
    /// menus'): any backup stamped since the call began starts its pass here,
    /// in the app, as one the app saved itself does, and is held from the
    /// moment it is saved. Another program's copy made meanwhile starts one
    /// too, which only makes the pass come sooner. The backups are listed once,
    /// after the call, so the call waits for no listing.
    /// </summary>
    public sealed class CopiesSavedByAServer
    {
        private readonly string _coursesDirectory;
        private readonly DateTime _beganUtc;
        private readonly bool _toldBefore;
        private readonly IDisposable _whatItSaves;

        private CopiesSavedByAServer(string coursesDirectory)
        {
            _coursesDirectory = coursesDirectory;
            _toldBefore = ReadStored()?.Told ?? false;
            // A stamp has no fraction of a second.
            DateTime now = Watching.Value?.Now ?? DateTime.Now;
            DateTime began = new(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Local);
            _beganUtc = BackupHolds.StampInUtc(began);
            _whatItSaves = BackupHolds.HoldWhatACallSaves(coursesDirectory, began);
        }

        /// <summary>Before the call. Reads the settings and may wait for a removal: not on a window's thread.</summary>
        public static CopiesSavedByAServer Before(string coursesDirectory) => new(coursesDirectory);

        /// <summary>After the call, however it ended. Answers how many passes were started.</summary>
        /// <param name="replaced">The backup the server's new one takes the place of (#1068), deleted here for it, before the fives are counted.</param>
        public int StartTheirPasses(string? replaced = null)
        {
            // Let go of last: by then each one's own pass holds it.
            using IDisposable whatItSaves = _whatItSaves;
            if (replaced is not null && CourseArchiver.RemoveTheReplaced(replaced, _coursesDirectory))
                SharedMediaSweeping.Start(_coursesDirectory);
            int started = 0;
            foreach (BackupItem backup in Backups(_coursesDirectory))
            {
                if (BackupHolds.StampInUtc(backup.BackedUpAt) < _beganUtc) continue;
                BackupOccasion occasion = backup.Maker switch
                {
                    BackupMaker.Assistant assistant => new BackupOccasion.Assistant(assistant.SectionNumber),
                    BackupMaker.Menu menu => new BackupOccasion.Menu(menu.SectionNumber, menu.InMenu),
                    // Named as the teacher's: a small one was saved before an action.
                    _ => backup.IsSmall ? new BackupOccasion.BeforeAnAction() : new BackupOccasion.TeacherPressedBackUp(),
                };
                Start(backup.FilePath, occasion, _coursesDirectory, _toldBefore);
                started++;
            }
            return started;
        }

        private static List<BackupItem> Backups(string coursesDirectory)
        {
            var found = new List<BackupItem>();
            foreach (string courseFolder in BackupSpace.CourseFolders(coursesDirectory))
            {
                string[] files;
                try { files = Directory.GetFiles(courseFolder, "*.zip"); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
                foreach (string file in files)
                    if (BackupItem.From(file, Path.GetFileName(courseFolder)) is { } backup) found.Add(backup);
            }
            return found;
        }
    }
}
