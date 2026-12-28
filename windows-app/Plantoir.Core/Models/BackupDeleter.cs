using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Globalization;
using Plantoir.Core.Assist;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Deletes backups (#283 / mac #242, <c>course-management.json → backups.deleteCases</c>;
/// #899 W9d, the mac's U5b, <c>deleteBackup</c>): one, or several from All
/// Backups, asking nothing. Every backup that may go is sent to the Recycle Bin
/// through Undo's door as ONE step (action <c>deleteBackup</c>, one <c>trash</c>
/// op per backup, the store's pictures of each small backup held under the
/// step), so Undo brings every one back.
///
/// <para><b>Never the backup an open assistant conversation can restore
/// from</b> (<c>backups.neverDeletedWhileAConversationCanRestoreFromIt</c>):
/// that one is KEPT, the rest asked for still go, and the caller says which
/// assistant window to close. One refusal, or one backup that will not go, is
/// not a reason to stop: it is named in the failure sentence with its ruled
/// reason (<c>deleteBackup.notMoved</c>).</para>
///
/// <para>Only when ONE backup was asked for and its drive keeps no Recycle Bin
/// (off, or the backup over its limit) is the teacher asked, by the backup's
/// file name and with why Undo cannot bring it back
/// (<see cref="Outcome.AskAboutDeletingForGood"/>, <see cref="Outcome.Words"/>; ruling 281.4);
/// Delete then goes through <see cref="DeleteForGood"/>, with no step.</para>
/// </summary>
public static class BackupDeleter
{
    /// <param name="Kind">The kind of error it met, its type and HResult (<c>IOException 0x80070020</c>), for the trail (#1083); never the system's sentence.</param>
    public sealed record Failure(BackupItem Item, string Problem, string? Kind = null);

    public sealed record Outcome(
        IReadOnlyList<BackupItem> Deleted, IReadOnlyList<BackupItem> Kept, IReadOnlyList<Failure> Failed)
    {
        /// <summary>
        /// Backups already gone from disk (deleted in File Explorer, or in
        /// another window): their rows leave the list and nothing is said
        /// (Round 27 item 6). Neither deleted nor failed.
        /// </summary>
        public IReadOnlyList<BackupItem> AlreadyGone { get; init; } = Array.Empty<BackupItem>();

        /// <summary>The one backup asked for whose drive keeps no Recycle Bin: the caller asks the question about it. Nothing was done to it.</summary>
        public BackupItem? AskAboutDeletingForGood { get; init; }

        /// <summary>True for the delete the question asked about: gone for good, with no Undo step.</summary>
        public bool DeletedForGood { get; init; }

        /// <summary>
        /// True when <see cref="AskAboutDeletingForGood"/> is a backup OneDrive
        /// keeps online only: the question is OneDrive's (Round 22 number 4).
        /// </summary>
        public bool AsksAboutOneDrive { get; init; }

        /// <summary>The question asked before a file kept online only is deleted (Round 28), or null when none is.</summary>
        public string? OnlineOnlyMessage { get; init; }

        /// <summary>The question asked when the Recycle Bin does not take the one backup, which says why; null when none is, and for one kept online only.</summary>
        public BackupDeleteWording.QuestionWords? Words { get; init; }

        /// <summary>True when several were chosen and some are kept online only by OneDrive: asked once, nothing done yet.</summary>
        public bool AsksBeforeDeletingSeveral { get; init; }

        /// <summary>The backups kept online only that were deleted for good after the teacher chose Delete (no Undo step).</summary>
        public IReadOnlyList<BackupItem> DeletedOnlineOnly { get; init; } = Array.Empty<BackupItem>();
    }

    /// <summary>
    /// Deletes <paramref name="asked"/> through this process's Undo list and
    /// Recycle Bin (a folder of the run's own under <c>--state-dir</c>, as the
    /// mac's <c>UndoTrashLocation.forThisProcess</c>).
    /// </summary>
    /// <param name="coursesDirectory">
    /// The working folder's <c>courses</c> folder, from the caller
    /// (<c>Workspace.CoursesDirectory(askedIn)</c>), never guessed from a zip's path: the
    /// one sweep after the delete runs there.
    /// </param>
    /// <param name="workingFolder">The working folder the delete was asked in: the step's root.</param>
    /// <param name="onlineOnlyAnswered">
    /// True after the teacher chose Delete in the question several backups kept
    /// online only by OneDrive ask (<see cref="Outcome.AsksBeforeDeletingSeveral"/>):
    /// those go for good, the rest as one step.
    /// </param>
    public static Outcome Delete(IEnumerable<BackupItem> asked, IReadOnlySet<string> held, string coursesDirectory, string workingFolder,
                                 bool onlineOnlyAnswered = false) =>
        Delete(asked, held, coursesDirectory, workingFolder, UndoLists.Current.ForWorkingFolder(workingFolder).Door(), UndoRecycleBinForThisProcess.Current,
               onlineOnlyAnswered: onlineOnlyAnswered);

    /// <summary>
    /// The delete through a given door and Recycle Bin (a test's own; never the
    /// real Recycle Bin in a test). <paramref name="keptOnlineOnly"/> says
    /// whether OneDrive keeps a file online only (<see cref="OneDriveFile.IsKeptOnlineOnly"/>
    /// unless a test gives its own): such a backup is never sent through the
    /// door, since OneDrive's online recycle bin would take it and Undo could
    /// not bring it back.
    /// </summary>
    internal static Outcome Delete(IEnumerable<BackupItem> asked, IReadOnlySet<string> held, string? coursesDirectory,
                                   string workingFolder, UndoDoor door, IUndoRecycleBin bin, Func<string, bool>? keptOnlineOnly = null,
                                   Func<string, bool>? keptOnlineOnlyElsewhere = null, bool onlineOnlyAnswered = false, Action<BackupItem>? deleteOne = null)
    {
        keptOnlineOnly ??= OneDriveFile.IsKeptOnlineOnly;
        keptOnlineOnlyElsewhere ??= OneDriveFile.IsKeptOnlineOnlyByAnotherService;
        deleteOne ??= CourseRestorer.DeleteBackup;
        var askedList = asked.ToList();
        var kept = new List<BackupItem>();
        var going = new List<BackupItem>();
        foreach (var item in askedList)
        {
            if (held.Contains(Path.GetFullPath(item.FilePath))) kept.Add(item);
            else going.Add(item);
        }
        var deleted = new List<BackupItem>();
        var failed = new List<Failure>();
        BackupItem? askAbout = null;
        BackupDeleteWording.QuestionWords? words = null;
        var oneDriveKeeps = new List<BackupItem>();
        var elsewhereKeeps = new List<BackupItem>();
        var alreadyGone = new List<BackupItem>();
        // Which of several are kept online only, read once before anything is
        // done: OneDrive's, and another service's (Round 28 number 3, "several
        // in the pattern of number 2"). A choice that mixes the two is set
        // aside: OneDrive's are asked about, the other service's go as before.
        var oneDrivesOnes = new HashSet<BackupItem>();
        var elsewhereOnes = new HashSet<BackupItem>();
        if (askedList.Count > 1)
        {
            foreach (BackupItem item in going)
            {
                if (keptOnlineOnly(item.FilePath)) oneDrivesOnes.Add(item);
            }
            if (oneDrivesOnes.Count == 0)
            {
                foreach (BackupItem item in going)
                {
                    if (keptOnlineOnlyElsewhere(item.FilePath)) elsewhereOnes.Add(item);
                }
            }
        }
        // The step was refused for a moment (another change being saved): the
        // ones kept online only are left too, so Try Again deletes all of them.
        bool stepWasRefused = false;
        int refusedCount = 0;
        if (going.Count > 0)
        {
            UndoTrashEachOutcome? each = null;
            var itemOfPath = new Dictionary<string, BackupItem>(StringComparer.Ordinal);
            var paths = new List<string>();
            var pictures = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in going)
            {
                string relative = Path.GetRelativePath(workingFolder, Path.GetFullPath(item.FilePath));
                if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
                {
                    failed.Add(new Failure(item, NoSuchFileSentence));
                    continue;
                }
                // Kept online only by OneDrive (Round 22 number 4, Round 28
                // numbers 2 and 2b): one asked for is asked about in OneDrive's
                // words; several are asked about once, before anything goes,
                // and after Delete these go for good while the rest are a step.
                if (askedList.Count == 1 && keptOnlineOnly(item.FilePath))
                    return new Outcome(deleted, kept, failed)
                    {
                        AskAboutDeletingForGood = item, AsksAboutOneDrive = true, OnlineOnlyMessage = BackupDeleteWording.OneDriveMessage,
                    };
                if (oneDrivesOnes.Contains(item))
                {
                    oneDriveKeeps.Add(item);
                    continue;
                }
                // Kept online only by another service (Round 28 number 3): one
                // asked for is asked about in its words; several once, as
                // OneDrive's are.
                if (askedList.Count == 1 && keptOnlineOnlyElsewhere(item.FilePath))
                    return new Outcome(deleted, kept, failed) { AskAboutDeletingForGood = item, OnlineOnlyMessage = BackupDeleteWording.AnotherServiceMessage };
                if (elsewhereOnes.Contains(item))
                {
                    elsewhereKeeps.Add(item);
                    continue;
                }
                relative = relative.Replace(Path.DirectorySeparatorChar, '/');
                paths.Add(relative);
                itemOfPath[relative] = item;
                // A small backup's pictures stay in the store while the step
                // is on the Undo list (#899 W9b, the mac's U5d): the sweep
                // after the delete keeps what the step holds.
                if (item.IsSmall && coursesDirectory is not null)
                {
                    try
                    {
                        var list = new SharedMediaStore(coursesDirectory).ListOfBackupNamed(Path.GetFileName(item.FilePath), item.FilePath);
                        pictures.UnionWith(list.Checksums);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaProblem) { }
                }
            }
            // Asked once before anything is deleted; Cancel leaves every one.
            if (oneDriveKeeps.Count > 0 && !onlineOnlyAnswered)
                return new Outcome(Array.Empty<BackupItem>(), Array.Empty<BackupItem>(), Array.Empty<Failure>())
                {
                    AsksBeforeDeletingSeveral = true,
                    OnlineOnlyMessage = BackupDeleteWording.OneDriveSeveralMessage(oneDriveKeeps.Count, askedList.Count),
                };
            if (elsewhereKeeps.Count > 0 && !onlineOnlyAnswered)
                return new Outcome(Array.Empty<BackupItem>(), Array.Empty<BackupItem>(), Array.Empty<Failure>())
                {
                    AsksBeforeDeletingSeveral = true,
                    OnlineOnlyMessage = BackupDeleteWording.AnotherServiceSeveralMessage(elsewhereKeeps.Count, askedList.Count),
                };
            oneDriveKeeps.AddRange(elsewhereKeeps);
            if (paths.Count > 0)
            {
                var courses = going.Select(b => b.CourseCode).Distinct(StringComparer.Ordinal).ToList();
                string? course = courses.Count == 1 ? courses[0] : null;
                var draft = new UndoOpsDraft
                {
                    ActionKey = "deleteBackup",
                    ActionArguments = new Dictionary<string, string>(StringComparer.Ordinal) { ["backupCount"] = paths.Count.ToString(CultureInfo.InvariantCulture) },
                    MadeBy = "menu",
                    WorkingFolder = workingFolder,
                    Course = course,
                    Class = "A",
                    Holds = course is null ? null : "course",
                    Ops = [],
                    PicturesToHold = pictures,
                };
                each = door.PerformTrashingEach(paths, draft, bin);
            }
            if (each is not null)
            {
                foreach (string path in each.Sent) deleted.Add(itemOfPath[path]);
                // How many stay where they were, so the sentence follows the
                // count and names the command for how many were LEFT (the
                // mac's moveToTheTrash, round 11).
                int notMovedCount = 0;
                foreach (UndoNotSent notSent in each.NotSent)
                {
                    if (notSent.Case != UndoNotSentCase.NoLongerAtItsPlace) notMovedCount++;
                }
                foreach (UndoNotSent notSent in each.NotSent)
                {
                    if (notSent.Case is UndoNotSentCase.CouldNotBeRecorded or UndoNotSentCase.AnotherChangeIsUnderWay or UndoNotSentCase.CouldNotBeReadJustNow)
                        stepWasRefused = true;
                }
                // A refused step leaves those kept online only too (below): ONE
                // count for both groups, as the button's "Delete 3 Backups" had
                // it (#949 E7, sweep of tree 32 item 6).
                if (stepWasRefused) notMovedCount += oneDriveKeeps.Count;
                string action = BackupDeleteWording.DeleteBackupsCommand(notMovedCount);
                refusedCount = notMovedCount;
                foreach (UndoNotSent notSent in each.NotSent)
                {
                    BackupItem item = itemOfPath[notSent.Path];
                    if (notSent.Case == UndoNotSentCase.NoLongerAtItsPlace)
                    {
                        alreadyGone.Add(item);
                        continue;
                    }
                    if (notSent.Why is { } why && askedList.Count == 1)
                    {
                        // One backup on a drive with no Recycle Bin is asked
                        // about (round 6 Q2); nothing else is.
                        askAbout = item;
                        words = BackupDeleteWording.OneBackupForGood(Path.GetFileName(item.FilePath), why);
                        continue;
                    }
                    failed.Add(new Failure(item, WhyNotSent(notSent, notMovedCount, action)));
                }
                // One left in the Recycle Bin without a step is gone from the
                // list, as a delete (the mac's .inTheTrashWithoutAStep).
                if (each.Outcome.Kind == UndoOutcomeKind.InTheRecycleBinWithoutAStep)
                {
                    foreach ((string path, BackupItem item) in itemOfPath)
                    {
                        if (each.Sent.Contains(path) || each.NotSent.Any(n => n.Path == path)) continue;
                        if (!File.Exists(item.FilePath)) deleted.Add(item);
                    }
                }
            }
        }
        // The teacher chose Delete in the question: these go to OneDrive's
        // recycle bin, with no Undo step.
        var deletedOnlineOnly = new List<BackupItem>();
        foreach (BackupItem item in oneDriveKeeps)
        {
            if (stepWasRefused)
            {
                failed.Add(new Failure(item, BackupDeleteWording.NotMovedForAMoment("backup", refusedCount, BackupDeleteWording.DeleteBackupsCommand(refusedCount))));
                continue;
            }
            try
            {
                deleteOne(item);
                deleted.Add(item);
                deletedOnlineOnly.Add(item);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed.Add(new Failure(item, error.Message, Plantoir.Core.Scripting.ActivityTrail.ErrorKind(error)));
            }
        }
        // ONE sweep for the whole delete, after every zip is gone (#912 W14):
        // the only way a picture a deleted small backup listed leaves the disk.
        // A picture the step holds is kept by its hold.
        if (deleted.Count > 0 && coursesDirectory is not null)
        {
            SharedMediaSweeping.Start(coursesDirectory);
        }
        return new Outcome(deleted, kept, failed) { AskAboutDeletingForGood = askAbout, Words = words, AlreadyGone = alreadyGone, DeletedOnlineOnly = deletedOnlineOnly };
    }

    /// <summary>
    /// Deletes ONE backup for good, with no Undo step: only after the teacher
    /// chose Delete in the question a drive with no Recycle Bin asks (the
    /// mac's <c>deleteBackupForGood</c>). It checks nothing again: the backup
    /// passed <see cref="Delete(IEnumerable{BackupItem}, IReadOnlySet{string}, string, string, bool)"/>'s
    /// checks before the question was asked.
    /// </summary>
    public static Outcome DeleteForGood(BackupItem item, string? coursesDirectory, Action<BackupItem>? deleteOne = null)
    {
        deleteOne ??= CourseRestorer.DeleteBackup;
        var deleted = new List<BackupItem>();
        var failed = new List<Failure>();
        try
        {
            deleteOne(item);
            deleted.Add(item);
        }
        catch (Exception error)
        {
            failed.Add(new Failure(item, error.Message, Plantoir.Core.Scripting.ActivityTrail.ErrorKind(error)));
        }
        if (deleted.Count > 0 && coursesDirectory is not null) SharedMediaSweeping.Start(coursesDirectory);
        return new Outcome(deleted, Array.Empty<BackupItem>(), failed) { DeletedForGood = true };
    }

    /// <summary>The system's own sentence for a file no longer at its place (ERROR_FILE_NOT_FOUND).</summary>
    private static string NoSuchFileSentence => new Win32Exception(2).Message;

    /// <summary>Why one backup was not sent, in the ruled words (<c>deleteBackup.notMoved</c>, round 11 with round 13).</summary>
    private static string WhyNotSent(UndoNotSent notSent, int count, string action) => notSent.Case switch
    {
        UndoNotSentCase.CouldNotBeRecorded or UndoNotSentCase.AnotherChangeIsUnderWay or UndoNotSentCase.CouldNotBeReadJustNow =>
            BackupDeleteWording.NotMovedForAMoment("backup", count, action),
        // notAFileUndoCanBringBack, and a drive with no Recycle Bin among
        // several (the ruled sentence is true for both, the amendment of
        // 2026-12-15): it says to delete it in File Explorer.
        UndoNotSentCase.NotAFileUndoCanBringBack or UndoNotSentCase.NoRecycleBin =>
            BackupDeleteWording.NotMovedRecycleBinCannotTakeIt("backup", count),
        UndoNotSentCase.NoLongerAtItsPlace => NoSuchFileSentence,
        _ => notSent.Error?.Message ?? NoSuchFileSentence,
    };

    /// <summary>
    /// Whether a delete leaves a <c>backups deleted</c> line: only when at least
    /// one backup went ("One line per delete, and none when nothing was
    /// deleted" — <c>activityTrail.mustRecord</c>). The single Delete Backup and
    /// the delete-several both ask this, so a hold that appears between the
    /// click and the delete for every chosen backup writes nothing.
    /// </summary>
    public static bool WritesATrailLine(Outcome outcome) =>
        outcome.Deleted.Count > 0 || outcome.Failed.Count > 0 || outcome.AlreadyGone.Count > 0;

    /// <summary>
    /// Whether the window re-reads its Backups after a delete: when a backup
    /// went, and also when one failed, so a backup already gone from disk
    /// (deleted in File Explorer, or in another window) loses its row
    /// (sweep int-29 MEDIUM), with nothing said (Round 27 item 6). Only a
    /// delete that kept everything leaves the list as it is.
    /// </summary>
    public static bool ReloadsTheWindow(Outcome outcome) =>
        outcome.Deleted.Count > 0 || outcome.AlreadyGone.Count > 0 || outcome.Failed.Count > 0;

    /// <summary>
    /// The trail line for <c>backups deleted</c>: course codes, how many (no
    /// size: no backup shows one, 785b-7), each deleted file's NAME
    /// (a course code, a moment and who made it — never anything on a page),
    /// and what was kept or could not be deleted. What was kept is told by
    /// SOURCE since #468 (mac #458): the window's clause as it always read,
    /// and, separately, the ones an outside session still open made, by its
    /// assistant's name (<see cref="BackupsOfSessions.AssistantNamed"/>) —
    /// <paramref name="madeByOtherSessions"/>, from
    /// <see cref="HeldBackups.ByOtherSessions"/>.
    /// </summary>
    public static string TrailLine(Outcome outcome, IReadOnlySet<string>? madeByOtherSessions = null)
    {
        // A delete that deleted nothing (#1083): what could not go, each with
        // the kind of error it met; and what was already gone, said apart.
        if (outcome.Deleted.Count == 0)
        {
            var clauses = new List<string>();
            if (outcome.Failed.Count > 0) clauses.Add(NotDeletedClause(outcome));
            if (outcome.AlreadyGone.Count > 0) clauses.Add(AlreadyGoneClause(outcome.AlreadyGone));
            return string.Join("; ", clauses);
        }
        return DeletedLine(outcome, madeByOtherSessions)
               + (outcome.AlreadyGone.Count > 0 ? "; " + AlreadyGoneClause(outcome.AlreadyGone) : "");
    }

    private static string CodesOf(IEnumerable<BackupItem> items) =>
        string.Join(", ", items.Select(b => b.CourseCode).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal));

    /// <summary><c>could not move 1 backup of ICS3U to the Recycle Bin: {name}: IOException 0x80070020</c> (or <c>could not delete …</c> with no Recycle Bin).</summary>
    private static string NotDeletedClause(Outcome outcome)
    {
        int count = outcome.Failed.Count;
        string what = $"{count} backup{(count == 1 ? "" : "s")} of {CodesOf(outcome.Failed.Select(f => f.Item))}";
        string opening = outcome.DeletedForGood
            ? "could not delete " + what
            : "could not move " + what + " " + BackupDeleteWording.ForWindows("to the Trash");
        return opening + ": " + string.Join(", ", outcome.Failed.Select(f =>
            Path.GetFileName(f.Item.FilePath) + (string.IsNullOrEmpty(f.Kind) ? "" : ": " + f.Kind)));
    }

    /// <summary><c>1 backup of ICS3U was already gone: {name}</c>.</summary>
    private static string AlreadyGoneClause(IReadOnlyList<BackupItem> gone) =>
        $"{gone.Count} backup{(gone.Count == 1 ? "" : "s")} of {CodesOf(gone)} {(gone.Count == 1 ? "was" : "were")} already gone: "
        + string.Join(", ", gone.Select(b => Path.GetFileName(b.FilePath)));

    private static string DeletedLine(Outcome outcome, IReadOnlySet<string>? madeByOtherSessions)
    {
        var codes = outcome.Deleted.Concat(outcome.Kept).Concat(outcome.Failed.Select(f => f.Item))
            .Select(b => b.CourseCode).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal);
        // "moved ... to the Recycle Bin" for a step; "deleted" after the
        // no-Recycle-Bin question (activityTrail.mustRecord, with round 13).
        // The Recycle Bin clause names only what went there; those deleted for
        // good because they were kept online only have their own clause.
        var movedOrDeleted = outcome.Deleted.Except(outcome.DeletedOnlineOnly).ToList();
        string line;
        if (movedOrDeleted.Count == 0)
        {
            // Every backup chosen was kept online only (ordinary in OneDrive):
            // no Recycle Bin clause, only how many were deleted for good (#949 E7,
            // sweep of tree 32 item 7).
            int count = outcome.DeletedOnlineOnly.Count;
            line = $"deleted {count} backup{(count == 1 ? "" : "s")} of {string.Join(", ", codes)} for good, stored online only: "
                   + string.Join(", ", outcome.DeletedOnlineOnly.Select(b => Path.GetFileName(b.FilePath)));
        }
        else
        {
            string what = $"{movedOrDeleted.Count} backup{(movedOrDeleted.Count == 1 ? "" : "s")} of {string.Join(", ", codes)}";
            line = outcome.DeletedForGood
                ? "deleted " + what
                : "moved " + what + " " + BackupDeleteWording.ForWindows("to the Trash");
            line += ": " + string.Join(", ", movedOrDeleted.Select(b => Path.GetFileName(b.FilePath)));
            if (outcome.DeletedOnlineOnly.Count > 0)
                line += "; deleted for good, stored online only: " + string.Join(", ", outcome.DeletedOnlineOnly.Select(b => Path.GetFileName(b.FilePath)));
        }
        var bySession = outcome.Kept.Where(b => madeByOtherSessions?.Contains(Path.GetFullPath(b.FilePath)) == true).ToList();
        var byWindow = outcome.Kept.Except(bySession).ToList();
        if (byWindow.Count > 0)
            line += "; kept because an open assistant conversation can restore from it: " +
                    string.Join(", ", byWindow.Select(b => Path.GetFileName(b.FilePath)));
        if (bySession.Count > 0)
            line += "; kept " + string.Join(", ", bySession.Select(b => Path.GetFileName(b.FilePath))) +
                    ", which a " + ((madeByOtherSessions as BackupsOfSessions)?.AssistantNamed(bySession)
                                    ?? OutsideAssistantNaming.AnyAssistant) + " session still open made";
        if (outcome.Failed.Count > 0)
            line += $"; {outcome.Failed.Count} could not be deleted: " +
                    string.Join(", ", outcome.Failed.Select(f => Path.GetFileName(f.Item.FilePath)));
        return line;
    }
}

/// <summary>
/// The backups outside sessions made and still hold, by full path
/// (<see cref="HeldBackups.ByOtherSessions"/>), and which door each session
/// came from, so what is said of the ones kept names the assistant
/// (<c>doorCourseHold.naming</c>: the keys of the sessions that made the
/// backups the sentence counts).
/// </summary>
public sealed class BackupsOfSessions : HashSet<string>
{
    private readonly Dictionary<string, List<string?>> _keys = new(StringComparer.OrdinalIgnoreCase);

    internal BackupsOfSessions() : base(StringComparer.OrdinalIgnoreCase) { }

    internal void Add(string path, IEnumerable<string?> assistantKeys)
    {
        Add(path);
        if (!_keys.TryGetValue(path, out var keys)) _keys[path] = keys = new List<string?>();
        keys.AddRange(assistantKeys);
    }

    /// <summary>The assistant's name for a sentence about these backups; all three when a session named none.</summary>
    public string AssistantNamed(IEnumerable<BackupItem> kept) =>
        OutsideAssistantNaming.Named(kept.SelectMany(item =>
            _keys.TryGetValue(Path.GetFullPath(item.FilePath), out var keys) ? keys : new List<string?> { null }));
}

/// <summary>
/// The backups an assistant conversation can still restore from, so a delete
/// leaves them alone (#283).
///
/// <para><b>In this app</b>: each open assistant window holds the backup its
/// conversation made, from the moment it exists until the window closes.
/// Holds are COUNTED (bundle-8 ruling 9): two holders of one zip, one closes,
/// the zip is still held. Only that zip — an older assistant backup of the
/// same section is an ordinary backup now (deleteCases[2]).</para>
///
/// <para><b>In another program</b> (rulings 4 and 9): <c>plantoir-mcp</c>
/// writes the zip its conversation made into a record beside its lease,
/// <c>&lt;COURSE&gt;.held-backup.&lt;pid&gt;</c> in the activity folder
/// (<see cref="RecordFor"/>), and removes it at exit. A record counts while that
/// pid holds a live <c>assist</c> lease, so a killed session's leftover record
/// holds nothing. The earlier "newest assistant backup of the course" guess is
/// gone: it released the outside session's own zip whenever this app's
/// assistant had made a later one.</para>
/// </summary>
public static class HeldBackups
{
    private static readonly Dictionary<string, int> s_held = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_gate = new();

    private sealed class Hold : IDisposable
    {
        private string? _path;
        public Hold(string path) => _path = path;
        public void Dispose()
        {
            lock (s_gate)
            {
                if (_path is null) return;
                if (s_held.TryGetValue(_path, out int n) && n > 1) s_held[_path] = n - 1;
                else s_held.Remove(_path);
                _path = null;
            }
        }
    }

    /// <summary>Held until the returned object is disposed (the window closes).</summary>
    public static IDisposable HoldWhileOpen(string backupPath)
    {
        string full = Path.GetFullPath(backupPath);
        // Inside the one lock of every removal Plantoir makes by itself (#1145, BackupHolds).
        lock (BackupHolds.Gate)
        {
            lock (s_gate) s_held[full] = s_held.TryGetValue(full, out int n) ? n + 1 : 1;
        }
        return new Hold(full);
    }

    /// <summary>The backups held by assistant windows in this app.</summary>
    public static IReadOnlySet<string> InThisApp()
    {
        lock (s_gate) return new HashSet<string>(s_held.Keys, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>For tests: forget every hold.</summary>
    internal static void Reset() { lock (s_gate) s_held.Clear(); }

    /// <summary>Where a program records the zip its conversation made, beside its lease.</summary>
    public static string RecordFor(string workspacePath, string courseCode, int pid) =>
        Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity", $"{courseCode}.held-backup.{pid}");

    /// <summary>Write (or replace) this process's record. Best-effort: a record that cannot be written holds nothing.</summary>
    public static void Record(string workspacePath, string courseCode, string backupPath)
    {
        try
        {
            string record = RecordFor(workspacePath, courseCode, Environment.ProcessId);
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, Path.GetFullPath(backupPath));
        }
        catch (Exception) { }
    }

    /// <summary>Remove this process's records (at exit).</summary>
    public static void ForgetRecords(string workspacePath)
    {
        try
        {
            string dir = Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity");
            foreach (string file in Directory.EnumerateFiles(dir, $"*.held-backup.{Environment.ProcessId}")) File.Delete(file);
        }
        catch (Exception) { }
    }

    /// <summary>
    /// Everything a delete in <paramref name="workspacePath"/> must keep: this
    /// app's open conversations, plus each zip another program's live
    /// assistant session has on record.
    /// </summary>
    public static IReadOnlySet<string> For(string workspacePath, IEnumerable<BackupItem> backups,
                                           Func<string, IEnumerable<int>>? livingAssistantPids = null)
    {
        var held = new HashSet<string>(InThisApp(), StringComparer.OrdinalIgnoreCase);
        var living = (livingAssistantPids ?? AssistantPids)(workspacePath).ToHashSet();
        string dir = Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity");
        IEnumerable<string> records;
        try { records = Directory.EnumerateFiles(dir, "*.held-backup.*").ToList(); }
        catch (Exception) { return held; }
        foreach (string record in records)
        {
            if (PidOfRecord(Path.GetFileName(record)) is not { } pid || !living.Contains(pid)) continue;
            try { held.Add(Path.GetFullPath(File.ReadAllText(record).Trim())); } catch (Exception) { }
        }
        return held;
    }

    /// <summary>
    /// The backups an OUTSIDE session holds (#468): each zip recorded by
    /// another program with a live assist lease that is NOT one of this app's
    /// own window servers (<see cref="WindowServers"/>). The window's own
    /// server writes records too, for the zip its window already holds; those
    /// keep the window's sentences. The mac's <c>backupsHeldByOtherSessions</c>.
    /// </summary>
    public static BackupsOfSessions ByOtherSessions(string workspacePath,
                                                    Func<string, IEnumerable<int>>? livingAssistantPids = null)
    {
        var held = new BackupsOfSessions();
        // Each session's key beside its process; a caller that gives only processes names none.
        var living = (livingAssistantPids is null
                ? AssistantSessions(workspacePath).Select(lease => (lease.Pid, lease.Assistant))
                : livingAssistantPids(workspacePath).Select(pid => (Pid: pid, Assistant: (string?)null)))
            .Where(session => WindowServers.Find(session.Pid) is null)
            .ToLookup(session => session.Pid, session => session.Assistant);
        string dir = Path.Combine(Workspace.CoursesDirectory(workspacePath), ".internal", "activity");
        IEnumerable<string> records;
        try { records = Directory.EnumerateFiles(dir, "*.held-backup.*").ToList(); }
        catch (Exception) { return held; }
        foreach (string record in records)
        {
            if (PidOfRecord(Path.GetFileName(record)) is not { } pid || !living.Contains(pid)) continue;
            try { held.Add(Path.GetFullPath(File.ReadAllText(record).Trim()), living[pid]); } catch (Exception) { }
        }
        held.ExceptWith(InThisApp());
        return held;
    }

    /// <summary>
    /// The writer's process id from a record's NAME, or null when the name is
    /// not a record (<c>file-formats.json → heldBackupRecord.name</c>): the pid
    /// is the LAST dot-separated part, in decimal, and <c>held-backup</c> the
    /// second-last — so a course code with a dot in it still reads, and a lease
    /// (<c>ICS3U.assist.4321.lease</c>) never does. The mac's
    /// <c>pidOfHeldBackupRecord(named:)</c>.
    /// </summary>
    public static int? PidOfRecord(string fileName)
    {
        string[] parts = fileName.Split('.');
        if (parts.Length < 3 || parts[^2] != "held-backup") return null;
        string last = parts[^1];
        if (last.Length == 0 || !last.All(char.IsAsciiDigit)) return null;
        return int.TryParse(last, System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out int pid) ? pid : null;
    }

    private static IEnumerable<int> AssistantPids(string workspacePath) =>
        AssistantSessions(workspacePath).Select(l => l.Pid);

    private static IEnumerable<WorkLease.Other> AssistantSessions(string workspacePath) =>
        WorkLease.LiveLeasesOfOthers(workspacePath).Where(l => l.Kind == WorkLease.Assisting);
}
