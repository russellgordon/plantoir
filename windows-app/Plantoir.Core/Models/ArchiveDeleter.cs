using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Delete Archive (#899 W9e, the mac's U5c, <c>course-management.json → deleteArchive</c>):
/// asks nothing and sends the archive to the Recycle Bin through Undo's door
/// as ONE step (action <c>deleteArchive</c>, one <c>trash</c> op, no hold: no
/// archive is ever written small), so Undo brings it back. Only when its drive
/// keeps no Recycle Bin (off, or the archive over its limit) is the teacher
/// asked, by the archive's file name and with why Undo cannot bring it back
/// (<see cref="Outcome.AskAboutDeletingForGood"/>, <see cref="Outcome.Words"/>;
/// ruling 281.4); Delete then goes through
/// <see cref="DeleteForGood"/>, with no step. Any other failure is named with
/// the ruled reason (<c>deleteBackup.notMoved</c>, {thing} archive, the one
/// form, {action} Delete Archive) or the call's own sentence.
///
/// <para>A group in Archived is deleted whole by <see cref="DeleteGroup(ArchivedShelf.Group, string, GroupQuestion)"/>
/// (#1002, ruling 269.2), through the same door as ONE step.</para>
/// </summary>
public static class ArchiveDeleter
{
    // ---- The shapes ----------------------------------------------------------------

    /// <summary>What one Delete Archive did.</summary>
    public sealed record Outcome(bool Deleted, string? Problem)
    {
        /// <summary>True when the archive's drive keeps no Recycle Bin: the caller asks the question. Nothing was done to it.</summary>
        public bool AskAboutDeletingForGood { get; init; }

        /// <summary>True for the delete the question asked about: gone for good, with no Undo step.</summary>
        public bool DeletedForGood { get; init; }

        /// <summary>
        /// True when the archive was already gone from disk (deleted in File
        /// Explorer, or in another window): its row leaves the list and
        /// nothing is said (Round 27 item 6).
        /// </summary>
        public bool WasAlreadyGone { get; init; }

        /// <summary>The question asked first when the archive is kept online only (Round 28 numbers 1 and 3), or null.</summary>
        public string? OnlineOnlyMessage { get; init; }

        /// <summary>The question asked when the Recycle Bin does not take the archive, which says why; null when none is, and for one kept online only.</summary>
        public BackupDeleteWording.QuestionWords? Words { get; init; }
    }

    /// <summary>
    /// What is asked, ONCE, before anything of a group goes: the archives
    /// Undo could not bring back, and the words.
    /// </summary>
    /// <param name="ForGood">The archives Delete removes for good, with no Undo step; the rest go as one step.</param>
    /// <param name="Name">What the no-Recycle-Bin question names: the file when it is about one archive, the group when about several.</param>
    /// <param name="OnlineOnlyMessage">The question for archives kept online only, or null for the no-Recycle-Bin one.</param>
    public sealed record GroupQuestion(IReadOnlyList<ArchivedItem> ForGood, string Name, string? OnlineOnlyMessage)
    {
        /// <summary>Why the Recycle Bin does not take them; null when they are kept online only.</summary>
        public WhyNotInTheRecycleBin? Why { get; init; }

        /// <summary>
        /// The question, which says why (rulings 272, 274.3, 277 and 281.4):
        /// about one archive as Delete Archive asks it, and about several by
        /// how many and the group; null for archives kept online only.
        /// </summary>
        public BackupDeleteWording.QuestionWords? Words =>
            Why is not { } why ? null
            : ForGood.Count == 1 ? BackupDeleteWording.OneArchiveForGood(Name, why)
            : BackupDeleteWording.SeveralArchivesForGood(ForGood.Count, Name, why);
    }

    /// <summary>What deleting a group in Archived did.</summary>
    /// <param name="Moved">Sent to the Recycle Bin, as one Undo step.</param>
    /// <param name="DeletedForGood">Deleted after the question, with no Undo step.</param>
    /// <param name="Reasons">Why each archive still there was not deleted, one for each. One already gone from disk is in none of the three (Round 27 item 6).</param>
    public sealed record GroupOutcome(IReadOnlyList<ArchivedItem> Moved, IReadOnlyList<ArchivedItem> DeletedForGood, IReadOnlyList<string> Reasons)
    {
        /// <summary>Set when the teacher must be asked first: nothing was done.</summary>
        public GroupQuestion? Question { get; init; }

        /// <summary>The alert's sentence: how many are still there and the first one's reason; null when none is.</summary>
        public string? Problem => Reasons.Count == 0 ? null : BackupDeleteWording.ArchivesNotDeleted(Reasons.Count, Reasons[0]);
    }

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Delete Archive through this process's Undo list and Recycle Bin.</summary>
    /// <param name="workingFolder">The working folder the delete was asked in: the step's root.</param>
    public static Outcome Delete(ArchivedItem item, string workingFolder) =>
        Delete(item, workingFolder, UndoLists.Current.ForWorkingFolder(workingFolder).Door(), UndoRecycleBinForThisProcess.Current);

    /// <summary>The delete through a given door and Recycle Bin (a test's own; never the real Recycle Bin in a test).</summary>
    internal static Outcome Delete(ArchivedItem item, string workingFolder, UndoDoor door, IUndoRecycleBin bin,
                                   Func<string, bool>? keptOnlineOnly = null, Func<string, bool>? keptOnlineOnlyElsewhere = null)
    {
        if (PathInTheFolder(item, workingFolder) is not { } relative) return new Outcome(false, NoSuchFileSentence);
        // Kept online only (Round 28 numbers 1 and 3): asked first, nothing
        // sent through the door; Delete then removes it for good.
        if ((keptOnlineOnly ?? OneDriveFile.IsKeptOnlineOnly)(item.FilePath))
            return new Outcome(false, null) { AskAboutDeletingForGood = true, OnlineOnlyMessage = BackupDeleteWording.ArchiveOneDriveMessage };
        if ((keptOnlineOnlyElsewhere ?? OneDriveFile.IsKeptOnlineOnlyByAnotherService)(item.FilePath))
            return new Outcome(false, null) { AskAboutDeletingForGood = true, OnlineOnlyMessage = BackupDeleteWording.ArchiveAnotherServiceMessage };
        UndoTrashEachOutcome each = door.PerformTrashingEach([relative], Draft(workingFolder, item.CourseCode), bin);
        if (each.Sent.Contains(relative)) return new Outcome(true, null);
        foreach (UndoNotSent notSent in each.NotSent)
        {
            // The question only for a drive with no Recycle Bin (round 6 Q2,
            // Round 15 ruling 1): never for a permission error.
            if (notSent.Why is { } why)
                return new Outcome(false, null)
                {
                    AskAboutDeletingForGood = true, Words = BackupDeleteWording.OneArchiveForGood(Path.GetFileName(item.FilePath), why),
                };
            if (notSent.Case == UndoNotSentCase.NoLongerAtItsPlace) return new Outcome(false, null) { WasAlreadyGone = true };
            return new Outcome(false, WhyNotSent(notSent, 1));
        }
        // Left in the Recycle Bin without a step: gone from its place, a delete (the mac's .inTheTrashWithoutAStep).
        if (!File.Exists(item.FilePath)) return new Outcome(true, null);
        return new Outcome(false, NoSuchFileSentence);
    }

    /// <summary>
    /// Delete on a group in Archived that holds several archives (#1002, ruling
    /// 269.2; <c>shared-rules.json → referenceCourses.groups.archived.delete</c>):
    /// every one goes to the Recycle Bin as ONE step, and Undo brings the group
    /// back with them, since the shelf's file is not written. The questions
    /// already approved come first (<see cref="GroupOutcome.Question"/>), once
    /// for the group and with nothing done yet: archives kept online only, else
    /// ones the drive's Recycle Bin cannot take. The caller asks, and on Delete
    /// calls again with that question as <paramref name="answered"/>. A group of
    /// one archive is <see cref="Delete(ArchivedItem, string)"/> on it.
    /// </summary>
    public static GroupOutcome DeleteGroup(ArchivedShelf.Group group, string workingFolder, GroupQuestion? answered) =>
        DeleteGroup(group, workingFolder, answered, UndoLists.Current.ForWorkingFolder(workingFolder).Door(), UndoRecycleBinForThisProcess.Current);

    /// <summary>The same through a given door and Recycle Bin (a test's own).</summary>
    internal static GroupOutcome DeleteGroup(ArchivedShelf.Group group, string workingFolder, GroupQuestion? answered, UndoDoor door, IUndoRecycleBin bin,
                                             Func<string, bool>? keptOnlineOnly = null, Func<string, bool>? keptOnlineOnlyElsewhere = null)
    {
        IReadOnlyList<ArchivedItem> forGood = answered?.ForGood ?? [];
        var reasons = new List<string>();
        var paths = new List<string>();
        var itemOfPath = new Dictionary<string, ArchivedItem>(StringComparer.Ordinal);
        foreach (ArchivedItem item in group.Items)
        {
            if (forGood.Contains(item)) continue;
            if (PathInTheFolder(item, workingFolder) is not { } path)
            {
                reasons.Add(NoSuchFileSentence);
                continue;
            }
            paths.Add(path);
            itemOfPath[path] = item;
        }
        if (answered is null)
        {
            GroupQuestion? first = AskedOnlineOnly(group, keptOnlineOnly ?? OneDriveFile.IsKeptOnlineOnly, anotherService: false)
                ?? AskedOnlineOnly(group, keptOnlineOnlyElsewhere ?? OneDriveFile.IsKeptOnlineOnlyByAnotherService, anotherService: true);
            if (first is null)
            {
                var notTaken = new List<ArchivedItem>();
                // A drive that does not use the Recycle Bin takes none of them, so the first one's reason is every one's.
                WhyNotInTheRecycleBin? why = null;
                foreach (UndoNotTaken one in UndoDoor.NotTakenByTheRecycleBin(workingFolder, paths, bin))
                {
                    notTaken.Add(itemOfPath[one.Path]);
                    why ??= one.Why;
                }
                if (notTaken.Count > 0)
                    first = new GroupQuestion(notTaken, notTaken.Count == 1 ? Path.GetFileName(notTaken[0].FilePath) : group.Title, null) { Why = why };
            }
            if (first is not null) return new GroupOutcome([], [], []) { Question = first };
        }

        var moved = new List<ArchivedItem>();
        var left = new List<UndoNotSent>();
        if (paths.Count > 0)
        {
            // The step names a course only when every archive is of that one, as several backups' does.
            var courses = new HashSet<string>(StringComparer.Ordinal);
            foreach (ArchivedItem item in itemOfPath.Values) courses.Add(item.CourseCode);
            UndoTrashEachOutcome each = door.PerformTrashingEach(paths, Draft(workingFolder, courses.Count == 1 ? courses.First() : null), bin);
            foreach (string path in paths)
            {
                if (each.Sent.Contains(path))
                {
                    moved.Add(itemOfPath[path]);
                    continue;
                }
                UndoNotSent? notSent = each.NotSent.Find(one => one.Path == path);
                // One already gone from disk leaves the list and nothing is said.
                if (notSent?.Case == UndoNotSentCase.NoLongerAtItsPlace) continue;
                if (notSent is not null) left.Add(notSent);
                // A step that could not be recorded and could not be put back whole: this one is in the
                // Recycle Bin without a step, a delete, or back at its place.
                else if (File.Exists(itemOfPath[path].FilePath)) left.Add(new UndoNotSent(path, UndoNotSentCase.CouldNotBeRecorded));
                else moved.Add(itemOfPath[path]);
            }
        }
        // Refused for a moment: the ones that would go for good are left too, so the same command again
        // deletes all of them, and one count is said for both.
        bool refusedForAMoment = left.Exists(one => one.Case is UndoNotSentCase.CouldNotBeRecorded or UndoNotSentCase.AnotherChangeIsUnderWay
                                                        or UndoNotSentCase.CouldNotBeReadJustNow);
        int notMoved = left.Count + (refusedForAMoment ? forGood.Count : 0);
        foreach (UndoNotSent one in left) reasons.Add(WhyNotSent(one, notMoved));
        var deletedForGood = new List<ArchivedItem>();
        foreach (ArchivedItem item in forGood)
        {
            if (refusedForAMoment)
            {
                reasons.Add(BackupDeleteWording.NotMovedForAMoment("archive", notMoved, BackupDeleteWording.DeleteArchivesCommand(notMoved)));
                continue;
            }
            Outcome outcome = DeleteForGood(item);
            if (outcome.Problem is { } problem) reasons.Add(problem);
            else deletedForGood.Add(item);
        }
        return new GroupOutcome(moved, deletedForGood, reasons);
    }

    /// <summary>The question for the group's archives <paramref name="isKeptOnlineOnly"/> finds; null when it finds none.</summary>
    private static GroupQuestion? AskedOnlineOnly(ArchivedShelf.Group group, Func<string, bool> isKeptOnlineOnly, bool anotherService)
    {
        var found = new List<ArchivedItem>();
        foreach (ArchivedItem item in group.Items)
        {
            if (isKeptOnlineOnly(item.FilePath)) found.Add(item);
        }
        return found.Count == 0 ? null
            : new GroupQuestion(found, group.Title, BackupDeleteWording.ArchivesOnlineOnlyMessage(found.Count, group.Items.Count, anotherService));
    }

    /// <summary>The archive's path in the working folder as a step spells it; null when it is not inside.</summary>
    private static string? PathInTheFolder(ArchivedItem item, string workingFolder)
    {
        string relative = Path.GetRelativePath(workingFolder, Path.GetFullPath(item.FilePath));
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return null;
        return relative.Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>The step every delete of archives is, of <paramref name="course"/> or, for a group's of several courses, of none.</summary>
    private static UndoOpsDraft Draft(string workingFolder, string? course) => new()
    {
        ActionKey = "deleteArchive",
        MadeBy = "menu",
        WorkingFolder = workingFolder,
        Course = course,
        Class = "A",
        Holds = course is null ? null : "course",
        Ops = [],
    };

    /// <summary>
    /// Deletes the archive for good, with no Undo step: only after the teacher
    /// chose Delete in the no-Recycle-Bin question (the mac's
    /// <c>deleteArchiveForGood</c>).
    /// </summary>
    public static Outcome DeleteForGood(ArchivedItem item)
    {
        try
        {
            CourseRestorer.DeleteArchive(item);
            return new Outcome(true, null) { DeletedForGood = true };
        }
        catch (Exception error)
        {
            return new Outcome(false, error.Message) { DeletedForGood = true };
        }
    }

    /// <summary>Whether a delete leaves an <c>archive deleted</c> line: once per delete that sent or deleted it.</summary>
    public static bool WritesATrailLine(Outcome outcome) => outcome.Deleted;

    /// <summary>
    /// Whether the window re-reads its list after Delete Archive: when the
    /// archive went, and also when it could not go, so an archive already
    /// gone from disk loses its row (sweep int-29 MEDIUM), with nothing said
    /// (Round 27 item 6).
    /// </summary>
    public static bool ReloadsTheWindow(Outcome outcome) => outcome.Deleted || outcome.WasAlreadyGone || outcome.Problem is not null;

    /// <summary>
    /// The <c>archive deleted</c> line (<c>activityTrail.mustRecord</c>, with
    /// round 13): "moved the archive of ICS3U Section 2 to the Recycle Bin:
    /// &lt;file name&gt;", or "deleted the archive of …" after the question.
    /// </summary>
    public static string TrailLine(ArchivedItem item, Outcome outcome)
    {
        string what = "the archive of " + item.CourseCode + (item.SectionNumber is int n ? " Section " + n : "");
        string line = outcome.DeletedForGood
            ? "deleted " + what
            : "moved " + what + " " + BackupDeleteWording.ForWindows("to the Trash");
        return line + ": " + Path.GetFileName(item.FilePath);
    }

    /// <summary>A group's lines: one for each archive that went, none when none did.</summary>
    public static IReadOnlyList<string> TrailLines(GroupOutcome outcome)
    {
        var lines = new List<string>();
        foreach (ArchivedItem item in outcome.Moved) lines.Add(TrailLine(item, new Outcome(true, null)));
        foreach (ArchivedItem item in outcome.DeletedForGood) lines.Add(TrailLine(item, new Outcome(true, null) { DeletedForGood = true }));
        return lines;
    }

    /// <summary>The system's own sentence for a file no longer at its place (ERROR_FILE_NOT_FOUND).</summary>
    private static string NoSuchFileSentence => new Win32Exception(2).Message;

    /// <summary>Why one archive was not sent, in the ruled words (round 11 with round 13), by how many were left.</summary>
    private static string WhyNotSent(UndoNotSent notSent, int count) => notSent.Case switch
    {
        UndoNotSentCase.CouldNotBeRecorded or UndoNotSentCase.AnotherChangeIsUnderWay or UndoNotSentCase.CouldNotBeReadJustNow =>
            BackupDeleteWording.NotMovedForAMoment("archive", count, BackupDeleteWording.DeleteArchivesCommand(count)),
        // No Recycle Bin only among several, as with several backups: one archive is asked about.
        UndoNotSentCase.NotAFileUndoCanBringBack or UndoNotSentCase.NoRecycleBin =>
            BackupDeleteWording.NotMovedRecycleBinCannotTakeIt("archive", count),
        UndoNotSentCase.NoLongerAtItsPlace => NoSuchFileSentence,
        _ => notSent.Error?.Message ?? NoSuchFileSentence,
    };
}
