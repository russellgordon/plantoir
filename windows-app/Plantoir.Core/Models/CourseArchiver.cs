using System.Globalization;
using System.IO.Compression;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Removes a course or section without destroying content: zip first into
/// courses/_backups/&lt;CODE&gt;/, then delete. The archive root contains the
/// folder itself (section3/…, ICS3U/…) — the restorer depends on that.
/// </summary>
public static partial class CourseArchiver
{
    /// <summary>The same exclusion list the setup wizard uses for its own backups.</summary>
    public static readonly IReadOnlyList<string> ExcludedFromArchives = new[]
    {
        ".merged_output", "node_modules", ".git", ".quartz-cache", ".cache",
        "dist", "build", "out", "__pycache__", ".DS_Store",
    };

    /// <summary>
    /// How many of the ASSISTANT's backups of one course are kept.
    ///
    /// A course full of images makes a large zip, and the assistant saves one
    /// per conversation whether or not anybody asked for it, so without a
    /// limit a term of chats fills a disk with copies of copies. (Until
    /// 2026-09-07 this comment described the mac and not this code, which
    /// saved one per CHANGE — so after six changes the copy from before the
    /// conversation had already been pruned. See
    /// <c>AssistWorkspace.BackUpOnceForThisConversation</c>.)
    ///
    /// A teacher's OWN backups are never counted here and never pruned. They
    /// made those on purpose; deciding on their behalf that a backup from
    /// last month has expired is not the app's call to make.
    /// </summary>
    public const int MostBackupsKept = 5;

    public static string TimestampedName(string prefix, DateTime stamp, string suffix = "") =>
        $"{prefix}_{stamp.ToString(ArchivedItem.StampFormat, CultureInfo.InvariantCulture)}{suffix}.zip";

    /// <summary>
    /// Makes the store the door writes a small copy through, for a test that needs the
    /// store's hooks (#912 W13a). Null in the product, where the door makes
    /// <c>new SharedMediaStore(coursesDirectory)</c>; nothing in the product sets it.
    /// Per flow of a test, so a test running beside it never meets its store.
    /// </summary>
    internal static readonly AsyncLocal<Func<string, SharedMediaStore>?> StoreForTesting = new();

    /// <summary>
    /// The name a copy made now for <paramref name="occasion"/> takes in
    /// <paramref name="folder"/>: its maker's piece, then, for a copy that keeps its
    /// pictures once, <see cref="SharedMediaNames.SmallBackupEnding"/>, which is how
    /// <see cref="BackupItem"/> and the store tell it from its whole twin (#912 W13a, the
    /// mac's <c>backupName</c>). The door uses it for a small copy only; a whole copy
    /// keeps <see cref="Archive"/>'s own name and wait, so Back Up Now's zip is unchanged.
    /// </summary>
    public static string BackupName(string code, string stamp, BackupOccasion occasion, string folder)
    {
        string suffix = occasion.Maker.NameSuffix;
        if (occasion.KeepsPicturesOnce)
        {
            suffix += SharedMediaNames.SmallBackupEnding;
        }
        return UnusedBackupName(code, stamp, suffix, folder);
    }

    /// <summary>
    /// A backup's name no other backup of the course already has (the mac's
    /// <c>unusedBackupName</c>): stamped to the second, so a second copy in the same
    /// second is <c>&lt;stamp&gt;-2</c>, then <c>-3</c>, before any maker's piece and the
    /// ending (<c>course-management.json</c> &#8594; <c>backups.sharedMedia.nameCases</c>),
    /// a form <see cref="BackupItem.From"/> reads and pruning orders.
    /// </summary>
    public static string UnusedBackupName(string code, string stamp, string suffix, string folder)
    {
        string name = $"{code}_backup_{stamp}{suffix}.zip";
        int attempt = 2;
        while (File.Exists(Path.Combine(folder, name)))
        {
            name = $"{code}_backup_{stamp}-{attempt}{suffix}.zip";
            attempt += 1;
        }
        return name;
    }

    public static string BackupsDirectory(string coursesDirectory, string courseCode) =>
        Path.Combine(coursesDirectory, "_backups", courseCode);

    /// <summary>
    /// Saves a copy of an entire course — and touches nothing: the course
    /// stays exactly where it is. Made on purpose before risky editing so
    /// there is always a way back (row 106). The name
    /// (&lt;CODE&gt;_backup_&lt;timestamp&gt;.zip) is what separates a backup from an
    /// archive in the shared _backups folder.
    /// </summary>
    /// <remarks>
    /// Every caller says why the copy is made (<paramref name="occasion"/>,
    /// #912 W12, the mac's 785b-4), with no default: a caller that forgets
    /// does not compile, and the occasion alone chooses the maker, so the
    /// name, the words in Backups and the pruning cannot disagree with why it
    /// was made. The occasion also chooses whole or small
    /// (<see cref="BackupOccasion.KeepsPicturesOnce"/>, #912 W13a): Back Up Now's
    /// copy is the whole zip of before; every other copy is a small backup
    /// written by <see cref="SharedMediaStore.WriteSmallBackup"/>, named by
    /// <see cref="BackupName"/>.
    /// </remarks>
    /// <param name="replacing">The backup the new one takes the place of (#1068, <c>savesOfSeveralPages.theCopyOfTheCourse</c>):
    /// deleted once the new one is saved, and never when it could not be. In the process an assistant or the menus talk to
    /// it stays, and the app deletes it once the call has ended.</param>
    public static string BackUpCourse(Course course, string coursesDirectory, BackupOccasion occasion, string? replacing = null)
    {
        // A course being copied into a backup holds every Undo of it (#949 E2, the mac's u7-12b).
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(coursesDirectory)) ?? coursesDirectory;
        string backupPath;
        IDisposable justMade;
        using (CourseActivity.BeginCopy(workingFolder, course.Code))
        {
            if (occasion.KeepsPicturesOnce)
            {
                // Every copy Plantoir saves on its own keeps each Media file once (#912 W13a,
                // the mac's 785b-5b). A copy the store refuses throws its SharedMediaProblem
                // and nothing is published: there is no whole-zip fall-back.
                string stamp = DateTime.Now.ToString(ArchivedItem.StampFormat, CultureInfo.InvariantCulture);
                string name = BackupName(course.Code, stamp, occasion, BackupsDirectory(coursesDirectory, course.Code));
                SharedMediaStore store = StoreForTesting.Value?.Invoke(coursesDirectory) ?? new SharedMediaStore(coursesDirectory);
                backupPath = store.WriteSmallBackup(course.DirectoryPath, course.Code, name).ZipPath;
            }
            else
            {
                backupPath = Archive(course.DirectoryPath, course.Code + "_backup", coursesDirectory, course.Code, occasion.Maker.NameSuffix, withMaterials: true);
            }
            // Held while the course still counts as being copied, so the backup
            // just made is never free between the two (#1145).
            justMade = BackupHolds.HoldUntilItsPass(backupPath);
        }
        using (justMade)
        {
            // Before the fives, so the backup this one replaces is not counted.
            if (replacing is not null) RemoveTheReplaced(replacing, coursesDirectory);
            // This copy's own record has ended: in force, the course would hold
            // every backup it has, and nothing would ever be pruned.
            PruneBackups(course.Code, coursesDirectory);
            // The limit on what the folder's backups use (#1063), whose pass holds
            // the backup until it is over. Not awaited: a saved copy never waits.
            BackupSpaceKeeper.Start(backupPath, occasion, coursesDirectory);
        }
        return backupPath;
    }

    /// <summary>
    /// Deletes a backup a newer one takes the place of (#1068), unless
    /// something still needs it: the question the five newest ask
    /// (<see cref="BackupHolds.HeldPaths"/>), asked and answered inside the one
    /// lock. Its own space pass is no hold: the pass passes over a file that has
    /// gone. A pass reading its list at that moment is asked again. Answers whether it went.
    /// </summary>
    internal static bool RemoveTheReplaced(string replaced, string coursesDirectory)
    {
        if (BackupSpaceKeeper.ServesAnAssistant || !File.Exists(replaced)) return false;
        string folder = Path.GetDirectoryName(Path.GetFullPath(replaced)) ?? "";
        string courseCode = Path.GetFileName(folder);
        if (!BackupHolds.Comparable(BackupsDirectory(coursesDirectory, courseCode)).Equals(BackupHolds.Comparable(folder), StringComparison.OrdinalIgnoreCase)) return false;
        if (BackupItem.From(replaced, courseCode) is not { } backup) return false;
        bool went = false;
        try
        {
            HeldFiles.RemoveAskingAgain(() =>
            {
                lock (BackupHolds.Gate)
                {
                    if (BackupHolds.HeldPaths([backup], coursesDirectory, countingThoseWaitingForTheirPass: false) is not { } held
                        || held.Contains(BackupHolds.Comparable(replaced))) return;
                    File.Delete(replaced);
                    went = true;
                }
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        if (went) BackupSpaceKeeper.SayThatABackupWent(coursesDirectory);
        return went;
    }

    /// <summary>
    /// Whether a failed Back Up Now is the plain failure, with no more
    /// specific sentence to say (#912 W9, the mac's <c>isAPlainBackUpFailure</c>,
    /// #785 MP3): the store's <c>CouldNotSave</c>, or any error that is not a
    /// <see cref="SharedMediaProblem"/> (the system's). A failure that names a
    /// picture or a count is not. Told by type and case, never by words. Back
    /// Up Now's copy is a whole zip that never uses the picture store, so no
    /// store case reaches this rule today and every failure of Back Up Now is
    /// the plain one; the rule stays right if that ever changes.
    /// </summary>
    public static bool IsAPlainBackUpFailure(Exception error)
    {
        if (error is not SharedMediaProblem problem) return true;
        return problem.Case == SharedMediaProblemCase.CouldNotSave;
    }

    /// <summary>
    /// The title and message of the alert a failed Back Up Now shows (#912 W9,
    /// the mac's <c>alertForAFailedBackUpNow</c>, Russell's ruling 9 of
    /// 2026-12-07). Said first, whatever the failure: an error that is not the
    /// store's writes <c>backup could not be saved</c> with its own words, the
    /// backup named "a backup" (the mac's <c>sentenceForAFailedBackUp</c>).
    /// Then the approved pair for the plain failure, and otherwise "Could not
    /// back up {CODE}" over the problem's own sentence, which names a picture
    /// or a count. A file of the course held open by another program
    /// (<see cref="FileHeldOpenException"/>, Windows only, #912 F) gives the
    /// approved title over <c>backups.backUpNow.wording.heldByAnotherProgram</c>
    /// naming the file's own name, and offers Try Again.
    /// </summary>
    public static BackUpNowAlert AlertForAFailedBackUpNow(string courseCode, Exception error)
    {
        NoteAFailedBackUpNow(courseCode, error);
        if (error is FileHeldOpenException held)
        {
            // Another program holds a file of the course open (#912 F, Russell's ruling of 2026-12-12, "Name the
            // open file"): the file's own name, never its folder, and Try Again, as Restore does.
            string message = SharedMediaWording.HeldByAnotherProgram(courseCode, Path.GetFileName(held.FilePath));
            return new BackUpNowAlert(SharedMediaWording.BackupCouldNotBeSavedTitle, message, OffersTryAgain: true);
        }
        if (IsAPlainBackUpFailure(error))
            return new BackUpNowAlert(SharedMediaWording.BackupCouldNotBeSavedTitle, SharedMediaWording.BackupCouldNotBeSaved, OffersTryAgain: false);
        return new BackUpNowAlert(BackupProblemTitle.BackingUp(courseCode), error.Message, OffersTryAgain: false);
    }

    /// <summary>The activity record's line for a Back Up Now that failed; the store writes its own.</summary>
    public static void NoteAFailedBackUpNow(string courseCode, Exception error)
    {
        if (error is SharedMediaProblem) return;
        ActivityTrail.Note(ActivityTrail.Event.BackupCouldNotBeSaved,
            ActivityTrail.BackupCouldNotBeSavedLine("a backup", RestoreSwap.WordsForTheTrail(error.Message)), courseCode, 0);
    }

    /// <summary>
    /// Deletes the oldest backups of one course until only
    /// <see cref="MostBackupsKept"/> are left.
    ///
    /// ONLY the assistant's and the Section menu's own backups are pruned,
    /// five of each. A teacher's backup is a
    /// decision — deleting that on a schedule they never agreed to is the app
    /// overruling them about their own work.
    ///
    /// And only backups whose stamp COULD BE TRUE. See
    /// <see cref="ArchiveStamp"/>: a zip carried in from a Mac that wrote its
    /// own calendar into the name parses cleanly as a year like 2569, sorts
    /// as the newest thing in the folder, and would take a real backup's
    /// place among the five that are kept.
    ///
    /// A backup something still needs is passed over (#1145,
    /// <c>backups.pruneHolds</c>), by the question the limit on backup space
    /// asks (<see cref="BackupHolds.HeldPaths"/>), and goes at a later pruning
    /// once it is free. When that cannot be told, nothing is deleted, and the
    /// trail says so (ruling 209.24N). The process an assistant talks to
    /// deletes nothing: it cannot see what the app's windows hold.
    /// The app deletes for it (<see cref="PruneEveryCourse"/>).
    /// </summary>
    /// <param name="now">
    /// The clock the plausibility check measures against. Nothing in the app
    /// passes it; tests do, because the CEILING is the half of the rule
    /// nothing on disk can exercise on its own — a stamp is past it or not
    /// depending only on when the suite happens to run. See
    /// <c>PruneBackups_AStampPastTheCeiling_CountsOnceTheClockCatchesUp</c>,
    /// which asks about one file twice with the clock in two places.
    /// </param>
    public static void PruneBackups(string courseCode, string coursesDirectory, DateTime? now = null) =>
        PruneBackups(courseCode, coursesDirectory, now, null);

    /// <summary>The prune, given the working folder's Undo list (a test's seam).</summary>
    /// <param name="undoJournal">The working folder's Undo list; by default the one it already has, never made here.</param>
    internal static void PruneBackups(string courseCode, string coursesDirectory, DateTime? now, Plantoir.Core.Undo.UndoJournal? undoJournal)
    {
        if (!Directory.Exists(BackupsDirectory(coursesDirectory, courseCode))) return;
        DeleteThosePastTheFive([courseCode], coursesDirectory, now, undoJournal);
        // ONE sweep after each pruning, whether or not anything went (#912 W14,
        // the mac's pruneBackups), and whatever kept the pruning from deleting:
        // every saved copy prunes, so a picture only a pruned copy listed leaves
        // through the sweep and nowhere else.
        SharedMediaSweeping.Start(coursesDirectory);
    }

    /// <summary>
    /// The pruning for EVERY course of a working folder, answering how many
    /// went (#1145, <c>backups.pruneHolds.appPrunes</c>): run when a window
    /// opens the folder and at the start of each space pass, because the
    /// processes assistants talk to delete nothing and may be the only ones
    /// that ever save a copy of a course. Never on a window's thread. It starts
    /// no sweep: its caller does, when something went.
    /// </summary>
    internal static int PruneEveryCourse(string coursesDirectory, DateTime? now = null, Plantoir.Core.Undo.UndoJournal? undoJournal = null)
    {
        if (BackupSpaceKeeper.ServesAnAssistant) return 0;
        // Listed first without the lock, so an ordinary folder never takes it.
        var crowded = new List<string>();
        foreach (string courseFolder in BackupSpace.CourseFolders(coursesDirectory))
        {
            string courseCode = Path.GetFileName(courseFolder);
            if (PastTheFive(courseCode, coursesDirectory, new HashSet<string>(), now).Count > 0) crowded.Add(courseCode);
        }
        return crowded.Count == 0 ? 0 : DeleteThosePastTheFive(crowded, coursesDirectory, now, undoJournal);
    }

    /// <summary>
    /// Deletes the backups past the five of these courses that nothing holds,
    /// and answers how many. Listed, asked and deleted inside the one lock
    /// (<see cref="BackupHolds.Gate"/>), so nothing can take hold of one
    /// between the asking and the deleting.
    /// </summary>
    private static int DeleteThosePastTheFive(IReadOnlyList<string> courseCodes, string coursesDirectory, DateTime? now,
                                              Plantoir.Core.Undo.UndoJournal? undoJournal)
    {
        if (BackupSpaceKeeper.ServesAnAssistant) return 0;
        int? deleted;
        lock (BackupHolds.Gate) deleted = DeleteThoseNothingHolds(courseCodes, coursesDirectory, now, undoJournal);
        // Written once the lock is let go: the trail is a file of its own.
        if (deleted is null) NoteThatItCouldNotTell(coursesDirectory);
        return deleted ?? 0;
    }

    /// <summary>
    /// How many were deleted, or null when a backup is past the five and who
    /// still needs it cannot be told. Inside <see cref="BackupHolds.Gate"/>.
    /// </summary>
    private static int? DeleteThoseNothingHolds(IReadOnlyList<string> courseCodes, string coursesDirectory, DateTime? now,
                                                Plantoir.Core.Undo.UndoJournal? undoJournal)
    {
        List<BackupItem> Leaving(IReadOnlySet<string> notCounting)
        {
            var leaving = new List<BackupItem>();
            foreach (string courseCode in courseCodes)
                leaving.AddRange(PastTheFive(courseCode, coursesDirectory, notCounting, now));
            return leaving;
        }
        // #949 S1 (the mac's u7-2): a zip a step on the Undo list names holds
        // that step's folder: never pruned while the step is on the list, and
        // not counted among the five.
        string root = BackupHolds.WorkingFolderOf(coursesDirectory);
        if (Plantoir.Core.Undo.UndoHeldByZip.ZipsTheListMayNeed(root, undoJournal) is not { } onTheUndoList)
            return Leaving(new HashSet<string>()).Count == 0 ? 0 : null;
        List<BackupItem> pastTheFive = Leaving(onTheUndoList);
        if (pastTheFive.Count == 0) return 0;
        if (BackupHolds.HeldPaths(pastTheFive, coursesDirectory, undoJournal) is not { } held) return null;
        s_couldNotTell.Remove(BackupHolds.Comparable(root));
        BackupSpaceKeeper.Watching.Value?.OnceAskedByTheFives?.Invoke();
        int deleted = 0;
        foreach (BackupItem backup in pastTheFive)
        {
            if (held.Contains(BackupHolds.Comparable(backup.FilePath))) continue;
            try
            {
                File.Delete(backup.FilePath);
                deleted++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // tried again at the next pruning
        }
        return deleted;
    }

    /// <summary>The working folders whose <see cref="KeptBecauseItCouldNotTell"/> is written, until it can be told again. Under <see cref="BackupHolds.Gate"/>.</summary>
    private static readonly HashSet<string> s_couldNotTell = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The trail's line (<c>activityTrail</c>, "older backups kept"; ruling 209.24N).</summary>
    internal const string KeptBecauseItCouldNotTell = "removed no older backups: Plantoir could not tell which are still needed";

    /// <summary>Once for a working folder until it can be told again: a saved copy prunes twice.</summary>
    private static void NoteThatItCouldNotTell(string coursesDirectory)
    {
        bool isNew;
        lock (BackupHolds.Gate) isNew = s_couldNotTell.Add(BackupHolds.Comparable(BackupHolds.WorkingFolderOf(coursesDirectory)));
        if (isNew) ActivityTrail.Note(ActivityTrail.Event.OlderBackupsKept, KeptBecauseItCouldNotTell);
    }

    /// <summary>
    /// The backups of one course past the five newest of their group. Two
    /// groups of five, counted APART (#489, mac #457 batch B;
    /// course-management.json → backups.pruneCases): the Section menu saves a
    /// copy before EVERY change, and an afternoon of menu changes must never
    /// push the copy an open conversation's Restore button needs off the disk.
    /// The teacher's own are in neither group, and never pruned.
    /// </summary>
    private static List<BackupItem> PastTheFive(string courseCode, string coursesDirectory, IReadOnlySet<string> notCounting, DateTime? now)
    {
        string[] entries;
        try { entries = Directory.GetFiles(BackupsDirectory(coursesDirectory, courseCode), "*.zip"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
        var assistantBackups = new List<BackupItem>();
        var menuBackups = new List<BackupItem>();
        foreach (var file in entries)
        {
            if (BackupItem.From(file, courseCode) is not { } item) continue;
            if (notCounting.Contains(Path.GetFullPath(file))) continue;
            var group = item.Maker switch
            {
                BackupMaker.Assistant => assistantBackups,
                BackupMaker.Menu => menuBackups,
                _ => null,
            };
            if (group is null) continue;
            // A stamp that cannot be true is not allowed to decide what gets
            // DELETED. The zip stays where it is and stays LISTED, so the
            // teacher can restore it or delete it themselves; it is simply
            // left out of the count and out of the sort, because its date is
            // the one thing about it known to be wrong and this list is
            // sorted by date before its tail is thrown away.
            if (!ArchiveStamp.CouldHaveBeenStamped(item.BackedUpAt, now)) continue;
            group.Add(item);
        }
        return [.. AllButTheNewest(assistantBackups), .. AllButTheNewest(menuBackups)];
    }

    /// <summary>All but the <see cref="MostBackupsKept"/> newest of one maker's backups.</summary>
    private static IEnumerable<BackupItem> AllButTheNewest(List<BackupItem> backups)
    {
        // Newest first. Two in the same second: the higher "-N" is the later
        // copy (the mac's same-second name), then by name.
        backups.Sort((first, second) =>
        {
            if (first.BackedUpAt == second.BackedUpAt)
            {
                int counters = SameSecondCounter(second.FilePath).CompareTo(SameSecondCounter(first.FilePath));
                if (counters != 0) return counters;
                return string.Compare(Path.GetFileName(second.FilePath), Path.GetFileName(first.FilePath), StringComparison.Ordinal);
            }
            return second.BackedUpAt.CompareTo(first.BackedUpAt);
        });
        return backups.Skip(MostBackupsKept);
    }

    /// <summary>The "-N" after a backup's time (1 when there is none), for ordering copies of one second.</summary>
    private static int SameSecondCounter(string filePath)
    {
        string name = Path.GetFileNameWithoutExtension(filePath);
        int backup = name.IndexOf("_backup_", StringComparison.Ordinal);
        if (backup < 0) return 1;
        string[] pieces = name[(backup + "_backup_".Length)..].Split('_');
        if (pieces.Length < 2) return 1;
        int dash = pieces[1].IndexOf('-');
        return dash >= 0 && int.TryParse(pieces[1][(dash + 1)..], out int counter) ? counter : 1;
    }

    /// <summary>
    /// Writes an archive of an entire course folder WITHOUT removing it —
    /// for restores, which replace the course's contents in place so
    /// Obsidian's file watcher (anchored to the folder) keeps up. The course's
    /// materials are in it, wherever their folder is (ruling 376).
    /// </summary>
    public static string ArchiveCourseWithoutRemoving(Course course, string coursesDirectory) =>
        Archive(course.DirectoryPath, course.Code, coursesDirectory, course.Code, withMaterials: true);

    /// <summary>
    /// The copy Restore in Archived makes of a section that is there before
    /// the archived one takes its place (#1162, ruling 213 number 1): named
    /// and listed in Archived as Remove Section's is, the section left where
    /// it is. A file held open refuses as <see cref="SafetyCopyBeforeRestoring"/> does.
    /// </summary>
    internal static string SafetyCopyOfASection(Course course, int sectionNumber, string coursesDirectory)
    {
        try
        {
            return Archive(course.SectionDirectory(sectionNumber), $"{course.Code}-section{sectionNumber}", coursesDirectory, course.Code);
        }
        catch (FileHeldOpenException held)
        {
            throw new SafetyCopyBlockedException(course.Code, Path.GetFileName(held.FilePath));
        }
    }

    /// <summary>
    /// The safety copy a restore makes of the whole course before it begins
    /// (the whole-course restore and Restore Section N, #873 R5w, Russell's
    /// rulings 5 and 9): <see cref="ArchiveCourseWithoutRemoving"/>, and when
    /// a file of the course is held open by another program, the one cause
    /// decided here for both callers, <see cref="SafetyCopyBlockedException"/>
    /// naming that file. Every other failure leaves as it always has.
    /// </summary>
    public static string SafetyCopyBeforeRestoring(Course course, string coursesDirectory)
    {
        try
        {
            return ArchiveCourseWithoutRemoving(course, coursesDirectory);
        }
        catch (FileHeldOpenException held)
        {
            throw new SafetyCopyBlockedException(course.Code, Path.GetFileName(held.FilePath));
        }
    }

    /// <summary>
    /// Remove Course's and Remove Section's refusal while a whole-course
    /// change outside Undo is being made in the course (#1070), or null: asked
    /// at the click, and again before anything is archived, since the question
    /// about Obsidian may have been up meanwhile. <see cref="MakeTheRemoval"/>
    /// asks once more after the zip.
    /// </summary>
    public static string? RemovalWaits(string workingFolder, string courseCode, int? section) =>
        !CourseActivity.CourseIsChangingOutsideUndo(workingFolder, courseCode) ? null
        : RefusedForAnotherChange.Said(section is { } number
            ? RefusedForAnotherChange.RemoveSection(number, courseCode, listIsBusy: false)
            : RefusedForAnotherChange.RemoveCourse(courseCode, listIsBusy: false));

    /// <summary>
    /// Archive a whole course, then take its folder out as one step on the
    /// shared Undo list (#949 S2; the step's door does the delete).
    /// </summary>
    public static string ArchiveAndRemoveCourse(Course course, string coursesDirectory) =>
        ArchiveAndRemoveCourse(course, coursesDirectory, undo: null);

    /// <summary>The same, naming in <paramref name="deploysTurnedOff"/> the sections whose deploy set for later went off with it (#1002's banner).</summary>
    public static string ArchiveAndRemoveCourse(Course course, string coursesDirectory, ICollection<int> deploysTurnedOff) =>
        ArchiveAndRemoveCourse(course, coursesDirectory, undo: null, deploysTurnedOff: deploysTurnedOff);

    /// <summary>
    /// Remove Course (#949 S2, the mac's u7-3; <c>shared-rules.json →
    /// scheduledDeployCancellation.order</c>): each deploy set for the course
    /// is read BEFORE the zip (one that cannot be read refuses, nothing
    /// zipped); the archive is made; then ONE step takes the folder out, held
    /// by that archive, with what the archive leaves out held beside it, and
    /// turns each deploy off, all or none. A deploy the scheduler will not let
    /// go refuses the whole step with the same sentence; nothing is removed
    /// and the archive stays. A reference course's locks are lifted by the
    /// door's take-out once the folder is out (U4c-4), never before.
    /// </summary>
    internal static string ArchiveAndRemoveCourse(Course course, string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door = null,
                                                  ICollection<int>? deploysTurnedOff = null)
    {
        string workingFolder = WorkingFolderOf(coursesDirectory);
        if (RemovalWaits(workingFolder, course.Code, section: null) is { } waits) throw new RemovalRefusedForAnotherChange(waits);
        var deploys = DeploysReadFirst(workingFolder, course.Code, section: null);
        string archivePath;
        HeldBeside held;
        using (CourseActivity.BeginCopy(workingFolder, course.Code))
        {
            archivePath = ArchiveCourseWithoutRemoving(course, coursesDirectory);
            held = HoldWhatTheArchiveLeavesOut(course.DirectoryPath, archivePath, workingFolder);
        }
        var step = new UndoActionStep(new UndoStepMaker("menu", "removeCourse"), workingFolder, course.Code, null, holds: "course", undo, door);
        bool shelfWillChange;
        try
        {
            // Its folder name is free once the step is made, and the next course
            // of that code and year is given it: its place in a made group goes
            // with it (#827). The shelf's lock, then the list's.
            using ReferenceShelfStore.HeldLock shelf = ReferenceShelfStore.HeldLock.Take(coursesDirectory);
            shelfWillChange = ReferenceShelfStore.PlanArrival(step, shelf, course.Code, madeGroupId: null, coursesDirectory);
            MakeTheRemoval(step, course.Code, course.DirectoryPath, workingFolder, archivePath, held, deploys);
        }
        catch (UndoStepAnotherChangeException another)
        {
            // Round 27 (Win-36's sentence): nothing removed, the archive stays.
            throw new RemovalRefusedForAnotherChange(RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveCourse(course.Code, another.ListIsBusy)));
        }
        if (shelfWillChange) ReferenceShelfStore.SayItChanged(coursesDirectory);
        NoteTheDeploysTurnedOff(deploys, course.Code, "turned off: the course was removed");
        NameTheSections(deploys, deploysTurnedOff);
        DiscardBuilds(coursesDirectory, course.Code);
        return archivePath;
    }

    /// <summary>The sections of <paramref name="deploys"/>, each once, for a caller that asked.</summary>
    private static void NameTheSections(List<(string Target, UndoJson Value, int Section)> deploys, ICollection<int>? turnedOff)
    {
        if (turnedOff is null) return;
        foreach ((_, _, int section) in deploys)
        {
            if (!turnedOff.Contains(section)) turnedOff.Add(section);
        }
    }

    /// <summary>
    /// Each deploy set for later for the course (one section, or all), read
    /// BEFORE the zip (<c>scheduledDeployCancellation.order</c>): one that
    /// cannot be read refuses with <c>couldNotTurnItOff…</c>, nothing zipped.
    /// </summary>
    private static List<(string Target, UndoJson Value, int Section)> DeploysReadFirst(string workingFolder, string courseCode, int? section)
    {
        var places = new UndoScheduledDeployPlaces();
        var deploys = new List<(string Target, UndoJson Value, int Section)>();
        var unreadable = new List<int>();
        foreach (var task in Plantoir.Core.Assist.TaskScheduling.InFolder(workingFolder))
        {
            if (!Plantoir.Core.Assist.TaskScheduling.SameCode(task.CourseCode, courseCode)) continue;
            if (section is int only && task.Section != only) continue;
            string target = UndoScheduledDeployPlaces.Family + task.Name;
            UndoExternalReading reading = places.Read(target);
            if (reading.NotSet) continue;
            if (reading.CannotTell || reading.Value is null)
            {
                if (!unreadable.Contains(task.Section)) unreadable.Add(task.Section);
                continue;
            }
            deploys.Add((target, reading.Value, task.Section));
        }
        if (unreadable.Count > 0)
        {
            unreadable.Sort();
            throw new Plantoir.Core.Assist.ScheduledDeployRemoval.StillScheduledException(
                Plantoir.Core.Assist.ScheduledDeployRemoval.CouldNotTurnItOff(courseCode, unreadable));
        }
        return deploys;
    }

    /// <summary>
    /// The one step (#949 S2): the folder taken out held by the archive, the
    /// left-out zip and the add-ons named, each deploy turned off; whatever
    /// else the caller planned into <paramref name="step"/> first goes with
    /// it. A deploy the scheduler will not let go refuses the whole step with
    /// the same sentence; a step refused or not made deletes the held zip; a
    /// step stopped part way keeps it for recovery and the prune.
    /// </summary>
    private static void MakeTheRemoval(UndoActionStep step, string courseCode, string folderPath, string workingFolder, string archivePath,
                                       HeldBeside held, List<(string Target, UndoJson Value, int Section)> deploys)
    {
        bool keepTheHeldZip = false;
        string? heldArchive = null;
        try
        {
            // Asked again after the zip (#1070): a whole-course change outside
            // Undo can begin meanwhile. The archive stays; the step is not made.
            if (CourseActivity.CourseIsChangingOutsideUndo(workingFolder, courseCode)) throw new UndoStepAnotherChangeException(false);
            JsonObject heldBy = HeldBy(workingFolder, archivePath, Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath)), held);
            heldArchive = HoldTheArchiveForItsMove(step, workingFolder, archivePath);
            step.TakeOutTree(folderPath, heldBy);
            foreach ((string target, UndoJson value, _) in deploys) step.SetExternal(target, value, null);
            try
            {
                step.Make();
            }
            catch (UndoStepRefusedException refused)
                when (refused.Refusal.Kind == UndoRefusalKind.CouldNotWrite && refused.Refusal.Path is { } target && step.PlansExternal(target))
            {
                var sections = new List<int>();
                foreach ((_, _, int section) in deploys)
                {
                    if (!sections.Contains(section)) sections.Add(section);
                }
                sections.Sort();
                throw new Plantoir.Core.Assist.ScheduledDeployRemoval.StillScheduledException(
                    Plantoir.Core.Assist.ScheduledDeployRemoval.CouldNotTurnItOff(courseCode, sections));
            }
            catch (Exception error) when (error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException or UndoStepStoppedByATestException)
            {
                // Stopped part way: recovery settles it, the archive's move with
                // it, and the prune that follows deletes the held zip (and, for a
                // step settled back, renames the archive back into Archived).
                keepTheHeldZip = true;
                throw;
            }
        }
        catch when (!keepTheHeldZip)
        {
            if (heldArchive is not null) PutTheArchiveBack(heldArchive, archivePath);
            if (held.Zip is not null)
            {
                try { File.Delete(held.Zip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    /// <summary>
    /// #949 E3g (Round 37 number 11, the mac's <c>holdTheArchiveForItsMove</c>;
    /// <c>file-formats.json → undoJournal.opKinds.removeTree</c>, the Mac B
    /// sentence): the removal's archive is renamed into the held place under
    /// the same name BEFORE the step is recorded, and the step plans its own
    /// move of it back to its place in Archived, done with the step. So the
    /// archive is listed under Archived exactly while the folder is removed:
    /// Undo moves it into the held place (read at <c>heldBy</c>'s zip first),
    /// Redo reads it at the move's <c>from</c> and moves it back. A plan that
    /// refuses puts it back at once.
    /// </summary>
    private static string HoldTheArchiveForItsMove(UndoActionStep step, string workingFolder, string archivePath)
    {
        string heldPlace = Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(heldPlace);
        string heldArchive = Path.Combine(heldPlace, Path.GetFileName(archivePath));
        HeldFiles.WhileHeld(() => File.Move(archivePath, heldArchive), archivePath);
        try
        {
            step.MoveAFile(heldArchive, archivePath);
        }
        catch
        {
            PutTheArchiveBack(heldArchive, archivePath);
            throw;
        }
        return heldArchive;
    }

    /// <summary>
    /// A removal's archive put back in Archived when its step was not made
    /// (refused, or the list not written): renamed back when it is in the
    /// held place and nothing is at its place in Archived (the mac's
    /// <c>putTheArchiveBack</c>). A step stopped part way is recovery's.
    /// </summary>
    private static void PutTheArchiveBack(string heldArchive, string archivePath)
    {
        if (!File.Exists(heldArchive) || File.Exists(archivePath) || Directory.Exists(archivePath)) return;
        try { HeldFiles.WhileHeld(() => File.Move(heldArchive, archivePath), heldArchive); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void NoteTheDeploysTurnedOff(List<(string Target, UndoJson Value, int Section)> deploys, string courseCode, string because)
    {
        // One line per section, however many tasks it had, as before #949 S2.
        var sections = new List<int>();
        foreach ((_, _, int section) in deploys)
        {
            if (!sections.Contains(section)) sections.Add(section);
        }
        foreach (int section in sections)
            ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployTurnedOff, because, courseCode, section);
    }

    private static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(coursesDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        ?? coursesDirectory;

    internal static string RelativeTo(string workingFolder, string fullPath) =>
        Path.GetRelativePath(workingFolder, fullPath).Replace('\\', '/');

    internal static JsonObject IdentityOf(string zipFull)
    {
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(zipFull).Identity
            ?? throw new IOException("Could not read the archive just written: " + Path.GetFileName(zipFull));
        return new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified };
    }

    internal static JsonObject HeldBy(string workingFolder, string archivePath, string inZip, HeldBeside held)
    {
        var heldBy = new JsonObject
        {
            ["zip"] = RelativeTo(workingFolder, archivePath), ["identity"] = IdentityOf(archivePath), ["inZip"] = inZip,
        };
        if (held.Zip is not null)
            heldBy["leftOut"] = new JsonObject { ["zip"] = RelativeTo(workingFolder, held.Zip), ["identity"] = IdentityOf(held.Zip) };
        if (held.AddOns.Count > 0)
        {
            var ids = new JsonArray();
            foreach (string id in held.AddOns) ids.Add(id);
            heldBy["addOns"] = ids;
        }
        return heldBy;
    }

    /// <summary>A removal refused because another change to the course is under way (Round 27): its message is the whole sentence.</summary>
    public sealed class RemovalRefusedForAnotherChange(string message) : Exception(message);

    /// <summary>What a removal holds beside its archive: the left-out zip (null when nothing is left out) and the add-ons named, never held.</summary>
    internal sealed record HeldBeside(string? Zip, List<string> AddOns);

    /// <summary>Called while the left-out zip is being written (a test looks at what is under way); nothing in the product sets it.</summary>
    [ThreadStatic] internal static Action? WhileTheLeftOutZipIsWritten;

    /// <summary>Called with a zip once it is written and before its materials are read back (a test damages it, #1257); nothing in the product sets it.</summary>
    [ThreadStatic] internal static Action<string>? BeforeTheMaterialsAreReadBack;

    /// <summary>
    /// What the archive leaves out inside <paramref name="folderPath"/>
    /// (<see cref="ExcludedFromArchives"/> past <c>.DS_Store</c>, and
    /// Plantoir's figure add-ons), zipped into the held place laid out as the
    /// archive is, the folder's own name at the top (Round 14, "Back
    /// exactly"). An add-on exactly as a pass makes it is named, never held
    /// (<c>heldBy.addOns</c>); one changed is held. Nothing held when nothing
    /// is left out. A link is never followed (#1055). A zip that cannot be
    /// written fails the removal as the archive's own does, and is deleted.
    /// </summary>
    /// <param name="insideOnly">#949 S5d: when given, only what lies inside this folder of <paramref name="folderPath"/> is held (the menu's one-section restore, the mac's <c>sectionPrefix</c>): the swap moves nothing else.</param>
    internal static HeldBeside HoldWhatTheArchiveLeavesOut(string folderPath, string archivePath, string workingFolder, string? insideOnly = null)
    {
        string rootName = Path.GetFileName(Path.TrimEndingDirectorySeparator(folderPath));
        var addOns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var named = new List<string>();
        string carriedPath = ObsidianFigureAddOns.CarriedPath;
        foreach (string inside in PlantoirAddOnsIn(folderPath))
        {
            string full = Path.GetFullPath(Path.Combine(folderPath, inside.Replace('/', Path.DirectorySeparatorChar)));
            addOns.Add(full);
            string id = Path.GetFileName(full);
            if (ObsidianFigureAddOns.IsExactlyAsCarried(id, full, carriedPath)) named.Add(id);
        }
        var leftOut = new List<(string Full, string Entry, bool IsFolder)>();
        FindLeftOut(folderPath, rootName, addOns, leftOut);
        var toHold = new List<(string Full, string Entry, bool IsFolder)>();
        foreach (var item in leftOut)
        {
            if (insideOnly is not null && !item.Entry.StartsWith(rootName + "/" + insideOnly + "/", StringComparison.Ordinal)) continue;
            if (!(item.IsFolder && named.Contains(Path.GetFileName(item.Full)) && addOns.Contains(Path.GetFullPath(item.Full)))) toHold.Add(item);
        }
        if (toHold.Count == 0) return new HeldBeside(null, named);
        leftOut = toHold;
        string heldPlace = Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(heldPlace);
        string held = Path.Combine(heldPlace, Path.GetFileNameWithoutExtension(archivePath) + "-left-out.zip");
        try
        {
            using var zip = ZipFile.Open(held, ZipArchiveMode.Create);
            WhileTheLeftOutZipIsWritten?.Invoke();
            foreach ((string full, string entry, bool isFolder) in leftOut)
            {
                if (isFolder) AddEverything(zip, full, entry);
                else zip.CreateEntryFromFile(full, entry, CompressionLevel.Fastest);
            }
        }
        catch
        {
            try { File.Delete(held); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return new HeldBeside(held, named);
    }

    private static void FindLeftOut(string folder, string entryPrefix, IReadOnlySet<string> addOns, List<(string, string, bool)> leftOut,
                                    bool atTheTop = true)
    {
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string name = Path.GetFileName(file);
            if (name == ".DS_Store" || !ExcludedFromArchives.Contains(name)) continue;
            leftOut.Add((file, entryPrefix + "/" + name, false));
        }
        foreach (string sub in Directory.EnumerateDirectories(folder))
        {
            string name = Path.GetFileName(sub);
            if ((new DirectoryInfo(sub).Attributes & FileAttributes.ReparsePoint) != 0) continue;
            // A course's built site at its top is left out of the listing too (UndoListingRules.LeavesOut): not held.
            if (atTheTop && name == ".merged_output") continue;
            if (ExcludedFromArchives.Contains(name) || addOns.Contains(Path.GetFullPath(sub)))
                leftOut.Add((sub, entryPrefix + "/" + name, true));
            else
                FindLeftOut(sub, entryPrefix + "/" + name, addOns, leftOut, atTheTop: false);
        }
    }

    internal static void AddEverything(ZipArchive zip, string folder, string entryPrefix)
    {
        zip.CreateEntry(entryPrefix + "/");
        foreach (string file in Directory.EnumerateFiles(folder))
            zip.CreateEntryFromFile(file, entryPrefix + "/" + Path.GetFileName(file), CompressionLevel.Fastest);
        foreach (string sub in Directory.EnumerateDirectories(folder))
        {
            if ((new DirectoryInfo(sub).Attributes & FileAttributes.ReparsePoint) != 0) continue;
            AddEverything(zip, sub, entryPrefix + "/" + Path.GetFileName(sub));
        }
    }

    internal static void DiscardBuilds(string coursesDirectory, string courseCode, int? sectionNumber = null)
    {
        string? workingFolder = Path.GetDirectoryName(coursesDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(workingFolder)) return;
        string buildsRoot = BuildOutputLocation.BuildsRootFor(workingFolder!);
        if (sectionNumber is int number)
            BuildOutputLocation.DiscardBuildsFor(buildsRoot, courseCode, number);
        else
            BuildOutputLocation.DiscardBuildsFor(buildsRoot, courseCode);
    }

    /// <summary>
    /// Throw away a course's built sites and build workspace but KEEP its kept
    /// copies of geogebra.org sketches (#805,
    /// <see cref="BuildOutputLocation.DiscardBuiltSitesFor"/>): what a restore
    /// from a backup does. Archiving uses <see cref="DiscardBuilds"/>, which
    /// takes everything.
    /// </summary>
    internal static void DiscardBuiltSites(string coursesDirectory, string courseCode)
    {
        if (BuildsRootOf(coursesDirectory) is { } buildsRoot)
            BuildOutputLocation.DiscardBuiltSitesFor(buildsRoot, courseCode);
    }

    /// <summary>The builds root of the working folder this courses directory belongs to (its parent).</summary>
    internal static string? BuildsRootOf(string coursesDirectory)
    {
        string? workingFolder = Path.GetDirectoryName(coursesDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrEmpty(workingFolder) ? null : BuildOutputLocation.BuildsRootFor(workingFolder!);
    }

    /// <summary>
    /// Archive one section, remove it, and take its number out of the
    /// course's settings (num_sections follows along).
    /// </summary>
    public static string ArchiveAndRemoveSection(Course course, int sectionNumber, string coursesDirectory) =>
        ArchiveAndRemoveSection(course, sectionNumber, coursesDirectory, undo: null);

    /// <summary>The same, naming in <paramref name="deploysTurnedOff"/> the section when its deploy set for later went off with it (#1002's banner).</summary>
    public static string ArchiveAndRemoveSection(Course course, int sectionNumber, string coursesDirectory, ICollection<int> deploysTurnedOff) =>
        ArchiveAndRemoveSection(course, sectionNumber, coursesDirectory, undo: null, deploysTurnedOff: deploysTurnedOff);

    /// <summary>
    /// Remove Section (#949 S2, the mac's u7-3): Remove Course's order for one
    /// section. Its deploy is read BEFORE the zip, the section archived, then
    /// ONE step (<c>removeSection</c>, <c>menu</c>, holds the course, the
    /// section set): the section's folder taken out held by its archive, what
    /// the archive leaves out held beside it, the settings' section list as
    /// an edit of <c>course_config.json</c>, and its deploy turned off, all or
    /// none. A step not made puts this copy's settings back.
    /// </summary>
    internal static string ArchiveAndRemoveSection(Course course, int sectionNumber, string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door = null,
                                                   ICollection<int>? deploysTurnedOff = null)
    {
        // A reference course stays as it is (#241): removing a section
        // changes the course. The sidebar does not offer it; this is what any
        // other caller meets, in a sentence rather than the file system's own.
        if (ReferenceCourse.IsKeptForReference(course))
            throw new InvalidOperationException(ReferenceCourse.StaysAsItIs(ReferenceCourse.ShownCode(course)));
        string workingFolder = WorkingFolderOf(coursesDirectory);
        if (RemovalWaits(workingFolder, course.Code, sectionNumber) is { } waits) throw new RemovalRefusedForAnotherChange(waits);
        var deploys = DeploysReadFirst(workingFolder, course.Code, sectionNumber);
        string sectionDir = course.SectionDirectory(sectionNumber);
        string archivePath;
        HeldBeside held;
        using (CourseActivity.BeginCopy(workingFolder, course.Code))
        {
            archivePath = Archive(sectionDir, $"{course.Code}-section{sectionNumber}", coursesDirectory, course.Code);
            held = HoldWhatTheArchiveLeavesOut(sectionDir, archivePath, workingFolder);
        }
        var step = new UndoActionStep(new UndoStepMaker("menu", "removeSection"), workingFolder, course.Code, sectionNumber, holds: "course", undo, door);
        CourseConfiguration config = course.Configuration;
        var previousValues = config.ValuesForPuttingBack();
        var remaining = new List<int>();
        foreach (int number in config.SectionNumbers)
        {
            if (number != sectionNumber) remaining.Add(number);
        }
        config.SetSectionNumbers(remaining);
        CourseConfiguration.PlannedSave planned;
        try
        {
            planned = config.PlanWrite(course.ConfigFilePath, step);
        }
        catch
        {
            config.PutValuesBack(previousValues);
            if (held.Zip is not null)
            {
                try { File.Delete(held.Zip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
        try
        {
            MakeTheRemoval(step, course.Code, sectionDir, workingFolder, archivePath, held, deploys);
        }
        catch (UndoStepAnotherChangeException another)
        {
            // Round 27 (Win-36's sentence): nothing removed, the archive stays.
            config.PutValuesBack(previousValues);
            throw new RemovalRefusedForAnotherChange(RefusedForAnotherChange.Said(
                RefusedForAnotherChange.RemoveSection(sectionNumber, course.Code, another.ListIsBusy)));
        }
        catch
        {
            config.PutValuesBack(previousValues);
            throw;
        }
        config.FinishWrite(course.ConfigFilePath, planned);
        NoteTheDeploysTurnedOff(deploys, course.Code, "turned off: the section was removed");
        NameTheSections(deploys, deploysTurnedOff);
        DiscardBuilds(coursesDirectory, course.Code, sectionNumber);
        return archivePath;
    }

    /// <summary>
    /// A course that is not there, its working folder moved, is refused before
    /// the folder for its backups is made: that would make the working folder
    /// anew, empty, where it was, and Plantoir would then find one there (#1068).
    /// </summary>
    internal static void SeeThatItIsThere(string courseFolder)
    {
        if (!Directory.Exists(courseFolder)) throw new DirectoryNotFoundException($"“{Path.GetFileName(courseFolder)}” is not there.");
    }

    private static string Archive(string folderPath, string prefix, string coursesDirectory, string courseCode, string suffix = "", bool withMaterials = false)
    {
        SeeThatItIsThere(folderPath);
        // Asked first: with the materials out of reach no zip is made (#1257).
        string? materials = withMaterials ? MaterialsInAZip.FolderFor(folderPath) : null;
        string backupsDir = BackupsDirectory(coursesDirectory, courseCode);
        Directory.CreateDirectory(backupsDir);

        // Names are stamped to the second, and two operations can easily land
        // in the same one — an assistant publishing two classes in a row does
        // it every time. Without this the second backup throws, which (because
        // no backup means no edits) turns a routine sequence into a refusal.
        //
        // On a collision, WAIT for the next second and stamp again (#187). When
        // this was written, a "-2", "-3"… on the name was read by neither
        // reader, so such a backup was invisible in the Backups list and
        // uncounted by pruning. Both readers read it now (BackupItem.From,
        // #489), and every small copy takes it (UnusedBackupName, #912 W13a);
        // the zips written here, Back Up Now's whole copy among them, still
        // wait. Rejected: a millisecond stamp (it changes the frozen zipNames
        // format). The cost is at most a second's wait, only when two land in
        // one second.
        string archivePath = Path.Combine(backupsDir, TimestampedName(prefix, DateTime.Now, suffix));
        // #949 E3g: an archive whose removal is undone keeps its name in the
        // held place, where its Redo takes it back from; the name is taken.
        string heldPlace = Path.Combine(WorkingFolderOf(coursesDirectory), UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        bool NameIsTaken(string path) => File.Exists(path) || File.Exists(Path.Combine(heldPlace, Path.GetFileName(path)));
        for (int attempt = 0; NameIsTaken(archivePath) && attempt < 3; attempt++)
        {
            Thread.Sleep(1000 - DateTime.Now.Millisecond + 10);   // timed: the next second, so that two backups never share a name
            archivePath = Path.Combine(backupsDir, TimestampedName(prefix, DateTime.Now, suffix));
        }

        ZipFolder(folderPath, archivePath, leavingOutMedia: false, smallBackupList: null, materials);
        return archivePath;
    }

    /// <summary>
    /// Zips a folder with the folder itself as the archive's root entry.
    /// The walk NEVER DESCENDS into an excluded folder — filtering paths
    /// after a full enumeration walked straight into .merged_output, where
    /// container-made links (content\Media) cannot be traversed by Windows
    /// and sank the whole backup. Reparse points are skipped for the same
    /// reason. A failure never leaves a partial zip behind.
    /// <para>Plantoir's own Obsidian add-ons are left out too (#581, the mac's
    /// #495; <c>obsidianAddOnsForFigures.backups</c>): every folder directly
    /// under the zipped folder's <c>.obsidian\plugins</c> that carries the
    /// <c>.plantoir</c> marker — a half-written <c>&lt;id&gt;.plantoir-partial</c>
    /// among them — about 12.9 MB a course. The teacher's own add-ons and the
    /// list stay, so a restored course gets Plantoir's back at the next pass on
    /// a PC whose answer is yes. Worked out at zip time, by the marker alone.</para>
    /// </summary>
    public static void ZipFolder(string folderPath, string archivePath) =>
        ZipFolder(folderPath, archivePath, leavingOutMedia: false, smallBackupList: null);

    /// <summary>
    /// The ONE zipper, for a whole zip and a small backup alike (#912 W5, the mac's
    /// <c>zipPages</c>). With <paramref name="leavingOutMedia"/>, the folder's top-level
    /// <c>Media</c> is left out too: the small backup passes it only when its walk found
    /// a folder listed as exactly <c>Media</c> (the mac's <c>leavingOutMedia: walked != nil</c>),
    /// so a course with only <c>media</c> keeps it here. <paramref name="smallBackupList"/>,
    /// when given, is added as the entry <c>.plantoir-backup.json</c> at the zip's root,
    /// after the pages. <paramref name="materials"/>, when given, is the course's folder
    /// for materials, copied beside the course's and read back (#1257).
    /// </summary>
    internal static void ZipFolder(string folderPath, string archivePath, bool leavingOutMedia, byte[]? smallBackupList, string? materials = null)
    {
        string rootName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar));
        var leftOut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string inside in PlantoirAddOnsIn(folderPath))
            leftOut.Add(Path.Combine(folderPath, inside.Replace('/', Path.DirectorySeparatorChar)));
        if (leavingOutMedia)
            leftOut.Add(Path.Combine(folderPath, SharedMedia.SharedMediaList.MediaFolderName));
        try
        {
            IReadOnlyDictionary<string, string>? copied = null;
            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                AddFolder(archive, folderPath, rootName, leftOut);
                if (smallBackupList is not null)
                {
                    ZipArchiveEntry listEntry = archive.CreateEntry(SharedMedia.SharedMediaNames.Marker, CompressionLevel.Optimal);
                    using Stream stream = listEntry.Open();
                    stream.Write(smallBackupList, 0, smallBackupList.Length);
                }
                if (materials is not null) copied = MaterialsInAZip.Add(archive, materials);
            }
            BeforeTheMaterialsAreReadBack?.Invoke(archivePath);
            if (materials is not null && copied is not null) MaterialsInAZip.ReadBack(archivePath, materials, copied);
        }
        catch
        {
            try { File.Delete(archivePath); } catch { }
            throw;
        }
    }

    /// <summary>
    /// What an archive of <paramref name="folderPath"/> leaves out on purpose
    /// (the mac's <c>WholeCourseRestore.leftOutOnPurpose</c>): the folders
    /// under <c>.obsidian\plugins</c> that carry Plantoir's marker, as paths
    /// inside the folder with <c>/</c>; none when either folder is a link.
    /// The ONE rule: <see cref="ZipFolder"/> leaves them out, and a restore
    /// archived first records them as <c>leftOutOnPurpose</c> (873-3b2).
    /// </summary>
    internal static List<string> PlantoirAddOnsIn(string folderPath)
    {
        var paths = new List<string>();
        string settings = Path.Combine(folderPath, ObsidianAddOns.SettingsFolderName);
        string plugins = Path.Combine(settings, "plugins");
        if (ObsidianFigureAddOns.KindOf(settings) != ObsidianFigureAddOns.EntryKind.Directory) return paths;
        if (ObsidianFigureAddOns.KindOf(plugins) != ObsidianFigureAddOns.EntryKind.Directory) return paths;
        foreach (string name in ObsidianFigureAddOns.PlantoirAddOnFolders(plugins))
            paths.Add(ObsidianAddOns.SettingsFolderName + "/plugins/" + name);
        return paths;
    }

    /// <summary>
    /// The bytes of every file an archive of the course would hold (the mac's
    /// <c>sizeOfWhatAnArchiveHolds</c>, <c>courseBytes</c> in <c>spaceCases</c>).
    /// Regular files only; a link is never followed (<c>UndoLinks.Look</c>);
    /// the names archives leave out are skipped at any depth, as
    /// <see cref="AddFolder"/> skips them.
    /// </summary>
    /// <remarks>
    /// An entry that vanishes or cannot be read while the count runs (a
    /// temporary file Obsidian removes, a folder this account may not list) is
    /// left out of the count, as the mac's walker skips it, so no raw error
    /// leaves the restore (873-5f, review 2c's LOW 1).
    /// </remarks>
    public static long SizeOfWhatAnArchiveHolds(string courseFolder)
    {
        long total = 0;
        IEnumerable<string> entries;
        try { entries = Directory.GetFileSystemEntries(courseFolder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
        foreach (string entry in entries)
        {
            if (ExcludedFromArchives.Contains(Path.GetFileName(entry))) continue;
            try
            {
                switch (Plantoir.Core.Undo.UndoLinks.Look(entry))
                {
                    case Plantoir.Core.Undo.UndoLinks.What.File:
                        total += new FileInfo(entry).Length;
                        break;
                    case Plantoir.Core.Undo.UndoLinks.What.Folder:
                        total += SizeOfWhatAnArchiveHolds(entry);
                        break;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return total;
    }

    /// <summary>
    /// What a whole zip leaves out of a folder it walks, at every depth: a file or
    /// folder named in <see cref="ExcludedFromArchives"/>, and a folder that is a
    /// directory reparse point (a junction or a folder link, never entered). The ONE
    /// rule <see cref="AddFolder"/> and the small backup's walk of Media
    /// (<c>SharedMediaWalk</c>, #912 W4) both call, so a small and a whole backup made
    /// on Windows hold the same course. A file link is not left out: the zip reads it
    /// through, as <c>CreateEntryFromFile</c> does.
    /// </summary>
    internal static bool IsLeftOutOfArchives(string path, bool isFolder)
    {
        if (ExcludedFromArchives.Contains(Path.GetFileName(path))) return true;
        if (isFolder && (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    /// <summary>
    /// One file into the zip. One another program holds is asked again for a
    /// moment (#1043, <see cref="HeldFiles.Pauses"/>), so a short hold is never
    /// said. The source is opened before its entry is made, so a hold met at
    /// opening has left nothing in the zip; one met part-way is not asked again.
    /// </summary>
    private static void AddFile(ZipArchive archive, string file, string entryName)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                return;
            }
            catch (IOException error) when (HeldFiles.IsSharingViolation(error))
            {
                if (HeldFiles.IsMetAtOpening(error) && HeldFiles.WaitBeforeTryingAgain(attempt)) continue;
                // The file the zip was reading when another program's hold refused it (#873 R5w): known here,
                // never parsed from the system's message. The same words and code as before for every caller.
                throw new FileHeldOpenException(file, error);
            }
        }
    }

    private static void AddFolder(ZipArchive archive, string folderPath, string entryPrefix, IReadOnlySet<string> leftOut)
    {
        // Every folder's own entry, as the mac's `zip -r` writes it, so an
        // empty folder comes back with a restore and an Undo (#949 S2a
        // review, M1). Archives made before hold none and still restore.
        archive.CreateEntry(entryPrefix + "/");
        foreach (string file in Directory.EnumerateFiles(folderPath))
        {
            if (IsLeftOutOfArchives(file, isFolder: false)) continue;   // .DS_Store
            AddFile(archive, file, entryPrefix + "/" + Path.GetFileName(file));
        }
        foreach (string sub in Directory.EnumerateDirectories(folderPath))
        {
            string name = Path.GetFileName(sub);
            if (IsLeftOutOfArchives(sub, isFolder: true)) continue;
            if (leftOut.Contains(sub)) continue;   // Plantoir's own add-on (#581)
            AddFolder(archive, sub, entryPrefix + "/" + name, leftOut);
        }
    }
}

/// <summary>
/// What a failed Back Up Now shows (#912 W9; #912 F): the alert's title and
/// message, and whether it offers Try Again (the default) beside Cancel, which
/// it does only when another program holds a file of the course open. Read as
/// a title and a message by every caller that shows only OK.
/// </summary>
public sealed record BackUpNowAlert(string Title, string Message, bool OffersTryAgain)
{
    // MARK: - Functions

    /// <summary>The title and the message alone.</summary>
    public void Deconstruct(out string title, out string message)
    {
        title = Title;
        message = Message;
    }
}

/// <summary>
/// A restore's safety copy was refused because another program holds a file of
/// the course open (#873 R5w): <see cref="FileName"/> is the file's own name,
/// and the message is <c>safetyCopyBlockedByAnOpenFile</c>. Nothing of the
/// course has moved and no archive is left.
/// </summary>
public sealed class SafetyCopyBlockedException(string courseCode, string fileName)
    : Exception(RestoreWholeCourseWording.SafetyCopyBlockedByAnOpenFile(courseCode, fileName))
{
    // MARK: - Stored properties

    /// <summary>The course whose safety copy was refused.</summary>
    public string CourseCode { get; } = courseCode;

    /// <summary>The held file's own name, never its path.</summary>
    public string FileName { get; } = fileName;
}

/// <summary>
/// The zip could not read <see cref="FilePath"/> because another program holds
/// it open (#873 R5w). The system's own message and code are kept, so a caller
/// that says <c>Message</c> says exactly what it said before.
/// </summary>
public sealed class FileHeldOpenException : IOException
{
    // MARK: - Stored properties

    /// <summary>The full path of the held file, as the zip was reading it.</summary>
    public string FilePath { get; }

    // MARK: - Initializer

    public FileHeldOpenException(string filePath, IOException error) : base(error.Message, error)
    {
        FilePath = filePath;
        HResult = error.HResult;
    }
}
