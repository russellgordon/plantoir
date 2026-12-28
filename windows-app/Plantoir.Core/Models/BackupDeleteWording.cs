using System;
using System.Collections.Generic;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Every word Delete Backup shows (#899 W9d; the mac's
/// <c>BackupDeleteWording</c> and <c>WorkspaceModel.deleteBackupsCommand</c>),
/// held as <c>contracts/course-management.json → deleteBackup</c> words them
/// and turned into Windows' words in ONE place, <see cref="ForWindows"/>:
/// Russell's round 13, "Recycle Bin" for "Trash" and "File Explorer" for "the
/// Finder", every other word the mac's. <c>UndoDeleteBackupStepTests</c> reads
/// every word key of <c>deleteBackup</c> by enumeration against
/// <see cref="ForKey"/>, so a key added to the contract turns it red.
/// </summary>
public static class BackupDeleteWording
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The contract's words, by key under <c>deleteBackup</c>, before round 13's substitutions.</summary>
    private static readonly Dictionary<string, string> s_contractWords = new(StringComparer.Ordinal)
    {
        ["titles.one"] = "Delete Backup",
        ["titles.several"] = "Delete {count} Backups",
        ["titles.severalOne"] = "Delete 1 Backup",
        ["titles.severalNoneChosen"] = "Delete Backups",
        ["noTrashQuestion.title"] = "Are you sure you want to delete “{fileName}”?",
        ["noTrashQuestion.delete"] = "Delete",
        ["noTrashQuestion.cancel"] = "Cancel",
        ["oneDriveOnlineOnlyQuestion.message"] =
            "This backup is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring it back.",
        ["oneDriveOnlineOnlyQuestion.delete"] = "Delete",
        ["oneDriveOnlineOnlyQuestion.cancel"] = "Cancel",
        ["oneDriveOnlineOnlySeveralQuestion.some"] =
            "{count} of these {total} backups are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring those {count} back.",
        ["oneDriveOnlineOnlySeveralQuestion.one"] =
            "1 of these {total} backups is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring that one back.",
        ["oneDriveOnlineOnlySeveralQuestion.all"] =
            "These {total} backups are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring them back.",
        ["oneDriveOnlineOnlySeveralQuestion.delete"] = "Delete",
        ["oneDriveOnlineOnlySeveralQuestion.cancel"] = "Cancel",
        ["anotherServiceOnlineOnlySeveralQuestion.some"] =
            "{count} of these {total} backups are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring those {count} back.",
        ["anotherServiceOnlineOnlySeveralQuestion.one"] =
            "1 of these {total} backups is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring that one back.",
        ["anotherServiceOnlineOnlySeveralQuestion.all"] =
            "These {total} backups are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring them back.",
        ["anotherServiceOnlineOnlySeveralQuestion.delete"] = "Delete",
        ["anotherServiceOnlineOnlySeveralQuestion.cancel"] = "Cancel",
        ["anotherServiceOnlineOnlyQuestion.message"] =
            "This backup is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring it back.",
        ["anotherServiceOnlineOnlyQuestion.delete"] = "Delete",
        ["anotherServiceOnlineOnlyQuestion.cancel"] = "Cancel",
        ["notMoved.couldNotRecord.one"] = ForAMomentOne,
        ["notMoved.couldNotRecord.several"] = ForAMomentSeveral,
        ["notMoved.anotherChangeIsUnderWay.one"] = ForAMomentOne,
        ["notMoved.anotherChangeIsUnderWay.several"] = ForAMomentSeveral,
        ["notMoved.couldNotReadIt.one"] = ForAMomentOne,
        ["notMoved.couldNotReadIt.several"] = ForAMomentSeveral,
        ["notMoved.notAFileUndoCanBringBack.one"] =
            "The Trash on this drive could not take the {thing} in a way Undo can bring back, so it was left where it was. To remove it, delete it in the Finder.",
        ["notMoved.notAFileUndoCanBringBack.several"] =
            "The Trash on this drive could not take the {thing}s in a way Undo can bring back, so they were left where they were. To remove them, delete them in the Finder.",
    };

    /// <summary>The contract's words, by key under <c>deleteArchive</c> (#899 W9e); its reasons are <c>deleteBackup.notMoved</c>'s.</summary>
    private static readonly Dictionary<string, string> s_contractArchiveWords = new(StringComparer.Ordinal)
    {
        ["title"] = "Delete Archive",
        ["oneDriveOnlineOnlyQuestion"] =
            "This archive is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring it back.",
        ["anotherServiceOnlineOnlyQuestion"] =
            "This archive is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring it back.",
        // A group in Archived deleted whole (#1002, ruling 269.2).
        ["titleSeveral"] = "Delete {count} Archives",
        ["couldNotDeleteSeveralTitle"] = "Could not delete the archives",
        ["severalNotDeleted"] = "{count} archives could not be deleted: {reason}",
        ["oneOfSeveralNotDeleted"] = "1 archive could not be deleted: {reason}",
        ["oneDriveOnlineOnlySeveralSome"] =
            "{count} of these {total} archives are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring those {count} back.",
        ["oneDriveOnlineOnlySeveralOne"] =
            "1 of these {total} archives is stored in OneDrive. Deleting it moves it to OneDrive’s recycle bin, and Undo can’t bring that one back.",
        ["oneDriveOnlineOnlySeveralAll"] =
            "These {total} archives are stored in OneDrive. Deleting them moves them to OneDrive’s recycle bin, and Undo can’t bring them back.",
        ["anotherServiceOnlineOnlySeveralSome"] =
            "{count} of these {total} archives are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring those {count} back.",
        ["anotherServiceOnlineOnlySeveralOne"] =
            "1 of these {total} archives is stored online only. Deleting it may not put it in the Recycle Bin, and Undo can’t bring that one back.",
        ["anotherServiceOnlineOnlySeveralAll"] =
            "These {total} archives are stored online only. Deleting them may not put them in the Recycle Bin, and Undo can’t bring them back.",
    };

    /// <summary>
    /// Windows' words of <c>deletingForGood</c>, by dotted key (rulings 272, 274.3,
    /// 277 and 281.4): its reasons are written for each computer, so nothing is substituted.
    /// </summary>
    private static readonly Dictionary<string, string> s_forGoodWords = new(StringComparer.Ordinal)
    {
        ["severalArchives.title"] = "Are you sure you want to delete the {count} archives in “{group}”?",
        ["severalArchives.then"] = "They will be deleted immediately.",
        ["oneArchive.then"] = "It will be deleted immediately.",
        ["oneBackup.then"] = "It will be deleted immediately.",
        ["reasons.driveDoesNotUseTheRecycleBin.severalArchives"] = "This drive does not use the Recycle Bin, so Undo can’t bring the archives back.",
        ["reasons.driveDoesNotUseTheRecycleBin.oneArchive"] = "This drive does not use the Recycle Bin, so Undo can’t bring the archive back.",
        ["reasons.driveDoesNotUseTheRecycleBin.oneBackup"] = "This drive does not use the Recycle Bin, so Undo can’t bring the backup back.",
        ["reasons.tooBigForTheRecycleBin.severalArchives"] = "The archives are too big for the Recycle Bin, so Undo can’t bring them back.",
        ["reasons.tooBigForTheRecycleBin.oneArchive"] = "The archive is too big for the Recycle Bin, so Undo can’t bring it back.",
        ["reasons.tooBigForTheRecycleBin.oneBackup"] = "The backup is too big for the Recycle Bin, so Undo can’t bring it back.",
    };

    private const string ForAMomentOne =
        "Another change was still being saved, so the {thing} was left where it was. Try {action} again in a moment.";

    private const string ForAMomentSeveral =
        "Another change was still being saved, so the {thing}s were left where they were. Try {action} again in a moment.";

    /// <summary>A question's title and what stands under it.</summary>
    public sealed record QuestionWords(string Title, string Message);

    // ---- Computed properties -------------------------------------------------------

    /// <summary>The question's Delete button: plain, never the destructive style (<c>deleteIsDestructive</c> false).</summary>
    public static string NoRecycleBinDelete => Word("noTrashQuestion.delete");

    /// <summary>The question's Cancel button (Esc).</summary>
    public static string NoRecycleBinCancel => Word("noTrashQuestion.cancel");

    /// <summary>Delete Archive's title (<c>deleteArchive.title</c>).</summary>
    public static string DeleteArchiveTitle => ForArchiveKey("title")!;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Windows' words for a word key of <c>deleteArchive</c>; null for a key it does not hold.</summary>
    internal static string? ForArchiveKey(string key) =>
        s_contractArchiveWords.TryGetValue(key, out string? words) ? ForWindows(words) : null;

    /// <summary>The words of a dotted key of <c>deletingForGood</c>; null for a key Windows does not hold.</summary>
    internal static string? ForGoodKey(string key) => s_forGoodWords.TryGetValue(key, out string? words) ? words : null;

    /// <summary>
    /// The question before <paramref name="count"/> archives of a group go where
    /// Undo cannot bring them back: how many and which group, then why, then what
    /// will happen (<c>deletingForGood</c>; the mac's <c>noTrashForSeveralArchives</c>).
    /// </summary>
    public static QuestionWords SeveralArchivesForGood(int count, string group, WhyNotInTheRecycleBin why) => new(
        ForGoodKey("severalArchives.title")!.Replace("{count}", Said(count)).Replace("{group}", group),
        UnderTheQuestion("severalArchives", why));

    /// <summary>
    /// The question before ONE archive goes where Undo cannot bring it back: its
    /// file's name, then why, then what will happen (ruling 281.4).
    /// </summary>
    public static QuestionWords OneArchiveForGood(string fileName, WhyNotInTheRecycleBin why) =>
        new(NoRecycleBinTitle(fileName), UnderTheQuestion("oneArchive", why));

    /// <summary>The same before ONE backup goes (ruling 281.4).</summary>
    public static QuestionWords OneBackupForGood(string fileName, WhyNotInTheRecycleBin why) =>
        new(NoRecycleBinTitle(fileName), UnderTheQuestion("oneBackup", why));

    /// <summary>Why Undo cannot bring back what <paramref name="asked"/> names in <c>deletingForGood</c>, then what will happen, each a paragraph.</summary>
    private static string UnderTheQuestion(string asked, WhyNotInTheRecycleBin why)
    {
        string reason = why == WhyNotInTheRecycleBin.TooBig ? "tooBigForTheRecycleBin" : "driveDoesNotUseTheRecycleBin";
        return ForGoodKey($"reasons.{reason}.{asked}")! + "\n\n" + ForGoodKey(asked + ".then")!;
    }

    /// <summary>Round 13's two substitutions, the only place they are made.</summary>
    internal static string ForWindows(string contractWords) =>
        contractWords.Replace("the Finder", "File Explorer", StringComparison.Ordinal)
                     .Replace("Trash", "Recycle Bin", StringComparison.Ordinal);

    /// <summary>Windows' words for a word key of <c>deleteBackup</c> (placeholders unfilled); null for a key it does not hold.</summary>
    internal static string? ForKey(string key) =>
        s_contractWords.TryGetValue(key, out string? words) ? ForWindows(words) : null;

    private static string Word(string key) => ForKey(key)!;

    private static string Said(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The command that deletes one archive, or a group in Archived whole,
    /// naming how many archives it holds (ruling 269.2; the mac's
    /// <c>deleteArchivesCommand</c>).
    /// </summary>
    public static string DeleteArchivesCommand(int count) =>
        count == 1 ? DeleteArchiveTitle : ForArchiveKey("titleSeveral")!.Replace("{count}", Said(count));

    /// <summary>The alert's sentence for the <paramref name="count"/> archives of a group that are still there (the mac's <c>archivesNotDeleted</c>).</summary>
    public static string ArchivesNotDeleted(int count, string reason) =>
        ForArchiveKey(count == 1 ? "oneOfSeveralNotDeleted" : "severalNotDeleted")!.Replace("{count}", Said(count)).Replace("{reason}", reason);

    /// <summary>
    /// The one question asked before a group's <paramref name="total"/> archives
    /// go when OneDrive, or <paramref name="anotherService"/>, keeps
    /// <paramref name="onlineOnly"/> of them online only: in the pattern of
    /// several backups (<c>deleteArchive.onlineOnlySeveralWhy</c>).
    /// </summary>
    public static string ArchivesOnlineOnlyMessage(int onlineOnly, int total, bool anotherService)
    {
        string which = onlineOnly == total ? "All" : onlineOnly == 1 ? "One" : "Some";
        return ForArchiveKey((anotherService ? "anotherServiceOnlineOnlySeveral" : "oneDriveOnlineOnlySeveral") + which)!
            .Replace("{count}", Said(onlineOnly)).Replace("{total}", Said(total));
    }

    /// <summary>The command that deletes <paramref name="count"/> backups, as its menu names it (the mac's <c>deleteBackupsCommand</c>).</summary>
    public static string DeleteBackupsCommand(int count) =>
        count == 1 ? Word("titles.one") : Word("titles.several").Replace("{count}", count.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>All Backups' one button: "Delete Backups" (greyed) for none, "Delete 1 Backup", "Delete 3 Backups".</summary>
    public static string AllBackupsButton(int count)
    {
        if (count == 0) return Word("titles.severalNoneChosen");
        if (count == 1) return Word("titles.severalOne");
        return Word("titles.several").Replace("{count}", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The question asked before deleting a backup OneDrive keeps online only (Round 22 number 4).</summary>
    public static string OneDriveMessage => Word("oneDriveOnlineOnlyQuestion.message");

    /// <summary>Its Delete button.</summary>
    public static string OneDriveDelete => Word("oneDriveOnlineOnlyQuestion.delete");

    /// <summary>Its Cancel button.</summary>
    public static string OneDriveCancel => Word("oneDriveOnlineOnlyQuestion.cancel");

    /// <summary>
    /// The one question asked before several backups go when OneDrive keeps
    /// <paramref name="onlineOnly"/> of the <paramref name="chosen"/> online only
    /// (Round 28 numbers 2 and 2b): one of several, all of several, or some.
    /// </summary>
    public static string OneDriveSeveralMessage(int onlineOnly, int chosen)
    {
        string total = chosen.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string count = onlineOnly.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (onlineOnly == chosen) return Word("oneDriveOnlineOnlySeveralQuestion.all").Replace("{total}", total);
        if (onlineOnly == 1) return Word("oneDriveOnlineOnlySeveralQuestion.one").Replace("{total}", total);
        return Word("oneDriveOnlineOnlySeveralQuestion.some").Replace("{count}", count).Replace("{total}", total);
    }

    /// <summary>
    /// The one question asked before several backups go when another service
    /// keeps <paramref name="onlineOnly"/> of the <paramref name="chosen"/> online
    /// only (Round 28 number 3, "several in the pattern of number 2").
    /// </summary>
    public static string AnotherServiceSeveralMessage(int onlineOnly, int chosen)
    {
        string total = chosen.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string count = onlineOnly.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (onlineOnly == chosen) return Word("anotherServiceOnlineOnlySeveralQuestion.all").Replace("{total}", total);
        if (onlineOnly == 1) return Word("anotherServiceOnlineOnlySeveralQuestion.one").Replace("{total}", total);
        return Word("anotherServiceOnlineOnlySeveralQuestion.some").Replace("{count}", count).Replace("{total}", total);
    }

    /// <summary>The question asked before deleting a backup another service (Dropbox, iCloud) keeps online only (Round 28 number 3).</summary>
    public static string AnotherServiceMessage => Word("anotherServiceOnlineOnlyQuestion.message");

    /// <summary>The question asked before deleting an archive OneDrive keeps online only (Round 28 number 1).</summary>
    public static string ArchiveOneDriveMessage => ForArchiveKey("oneDriveOnlineOnlyQuestion")!;

    /// <summary>The question asked before deleting an archive another service keeps online only (Round 28 number 3, "archive" for an archive).</summary>
    public static string ArchiveAnotherServiceMessage => ForArchiveKey("anotherServiceOnlineOnlyQuestion")!;

    /// <summary>The no-Recycle-Bin question's title, naming the backup's file.</summary>
    public static string NoRecycleBinTitle(string fileName) => Word("noTrashQuestion.title").Replace("{fileName}", fileName);

    /// <summary>Why <paramref name="count"/> backups were left where they were while another change was saved (three cases, one sentence; round 11).</summary>
    public static string NotMovedForAMoment(string thing, int count, string action) =>
        Word(count == 1 ? "notMoved.couldNotRecord.one" : "notMoved.couldNotRecord.several")
            .Replace("{thing}", thing).Replace("{action}", action);

    /// <summary>Why <paramref name="count"/> backups were left where they were when the Recycle Bin could not take them in a way Undo can bring back.</summary>
    public static string NotMovedRecycleBinCannotTakeIt(string thing, int count) =>
        Word(count == 1 ? "notMoved.notAFileUndoCanBringBack.one" : "notMoved.notAFileUndoCanBringBack.several")
            .Replace("{thing}", thing);
}
