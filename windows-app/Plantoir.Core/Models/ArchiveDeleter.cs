using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Delete Archive (#899 W9e, the mac's U5c, <c>course-management.json → deleteArchive</c>):
/// asks nothing and sends the archive to the Recycle Bin through Undo's door
/// as ONE step (action <c>deleteArchive</c>, one <c>trash</c> op, no hold: no
/// archive is ever written small), so Undo brings it back. Only when its drive
/// keeps no Recycle Bin (off, or the archive over its limit) is the teacher
/// asked, in <c>deleteBackup.noTrashQuestion</c>'s words
/// (<see cref="Outcome.AskAboutDeletingForGood"/>); Delete then goes through
/// <see cref="DeleteForGood"/>, with no step. Any other failure is named with
/// the ruled reason (<c>deleteBackup.notMoved</c>, {thing} archive, the one
/// form, {action} Delete Archive) or the call's own sentence.
/// </summary>
public static class ArchiveDeleter
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The command, as the reasons name it (<c>deleteArchive.title</c>).</summary>
    private static string Action => BackupDeleteWording.DeleteArchiveTitle;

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
        string relative = Path.GetRelativePath(workingFolder, Path.GetFullPath(item.FilePath));
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return new Outcome(false, NoSuchFileSentence);
        // Kept online only (Round 28 numbers 1 and 3): asked first, nothing
        // sent through the door; Delete then removes it for good.
        if ((keptOnlineOnly ?? OneDriveFile.IsKeptOnlineOnly)(item.FilePath))
            return new Outcome(false, null) { AskAboutDeletingForGood = true, OnlineOnlyMessage = BackupDeleteWording.ArchiveOneDriveMessage };
        if ((keptOnlineOnlyElsewhere ?? OneDriveFile.IsKeptOnlineOnlyByAnotherService)(item.FilePath))
            return new Outcome(false, null) { AskAboutDeletingForGood = true, OnlineOnlyMessage = BackupDeleteWording.ArchiveAnotherServiceMessage };
        relative = relative.Replace(Path.DirectorySeparatorChar, '/');
        var draft = new UndoOpsDraft
        {
            ActionKey = "deleteArchive",
            MadeBy = "menu",
            WorkingFolder = workingFolder,
            Course = item.CourseCode,
            Class = "A",
            Holds = "course",
            Ops = [],
        };
        UndoTrashEachOutcome each = door.PerformTrashingEach([relative], draft, bin);
        if (each.Sent.Contains(relative)) return new Outcome(true, null);
        foreach (UndoNotSent notSent in each.NotSent)
        {
            // The question only for a drive with no Recycle Bin (round 6 Q2,
            // Round 15 ruling 1): never for a permission error.
            if (notSent.Case == UndoNotSentCase.NoRecycleBin) return new Outcome(false, null) { AskAboutDeletingForGood = true };
            if (notSent.Case == UndoNotSentCase.NoLongerAtItsPlace) return new Outcome(false, null) { WasAlreadyGone = true };
            return new Outcome(false, WhyNotSent(notSent));
        }
        // Left in the Recycle Bin without a step: gone from its place, a delete (the mac's .inTheTrashWithoutAStep).
        if (!File.Exists(item.FilePath)) return new Outcome(true, null);
        return new Outcome(false, NoSuchFileSentence);
    }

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

    /// <summary>The system's own sentence for a file no longer at its place (ERROR_FILE_NOT_FOUND).</summary>
    private static string NoSuchFileSentence => new Win32Exception(2).Message;

    /// <summary>Why the archive was not sent, in the ruled words (round 11 with round 13), the one form.</summary>
    private static string WhyNotSent(UndoNotSent notSent) => notSent.Case switch
    {
        UndoNotSentCase.CouldNotBeRecorded or UndoNotSentCase.AnotherChangeIsUnderWay or UndoNotSentCase.CouldNotBeReadJustNow =>
            BackupDeleteWording.NotMovedForAMoment("archive", 1, Action),
        UndoNotSentCase.NotAFileUndoCanBringBack => BackupDeleteWording.NotMovedRecycleBinCannotTakeIt("archive", 1),
        UndoNotSentCase.NoLongerAtItsPlace => NoSuchFileSentence,
        _ => notSent.Error?.Message ?? NoSuchFileSentence,
    };
}
