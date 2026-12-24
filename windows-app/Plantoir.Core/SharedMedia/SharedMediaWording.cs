namespace Plantoir.Core.SharedMedia;

/// <summary>
/// Every sentence a <see cref="SharedMediaProblem"/> can show a teacher (#912 W3),
/// as <c>course-management.json</c> → <c>backups.sharedMedia.wording</c> holds
/// them, so Windows shows the same words as the mac. Each template is the
/// contract's, placeholders and all; <see cref="SharedMediaProblem.Message"/> is
/// built only by filling one. The mac's <c>SharedMediaWording</c> (785b-3),
/// pinned by <c>SharedMediaWordingContractTests</c>.
/// </summary>
public static class SharedMediaWording
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>
    /// <c>{CODE}</c> and <c>{WHEN}</c> are what the Backups list shows for a backup,
    /// its course and when it was made (<c>BackupItem.CourseCode</c> and
    /// <c>WhenDescription</c>), never its file name (THE MODEL, lines 1 and 4).
    /// </summary>
    public const string CodePlaceholder = "{CODE}";
    public const string WhenPlaceholder = "{WHEN}";
    public const string PathPlaceholder = "{PATH}";
    public const string CountPlaceholder = "{COUNT}";
    public const string NamePlaceholder = "{NAME}";

    public const string NotASmallBackupName =
        "No backup was saved.";
    public const string NameAlreadyTaken =
        "A backup of {CODE} made {WHEN} is already there, so nothing was written over it.";
    public const string MediaUnreadable =
        "\"{PATH}\" could not be read, so no backup was saved.\n\n"
        + "Wait for the working folder to finish syncing, then try again. "
        + "If it happens again, open \"{PATH}\" to check that the file is not damaged.";
    public const string MediaFolderUnreadableOnWindows =
        "\"{PATH}\" could not be read, so no backup was saved.\n\n"
        + "Wait for the working folder to finish syncing, then try again. "
        + "If it happens again, open the folder \"{PATH}\" in File Explorer to check that it can be opened.";
    public const string MediaNameCannotBeKept =
        "\"{PATH}\" has a backslash in its name, so no backup was saved. "
        + "Rename it, then try again.";
    public const string MediaChangedWhileBeingSaved =
        "\"{PATH}\" changed while the backup was being saved, so no backup was saved. "
        + "Try again.";
    public const string CopyDidNotMatch =
        "The copy of \"{PATH}\" did not match the original, so no backup was saved. Try again.";
    public const string TooManyEntries =
        "The course’s Media folder holds more than {COUNT} files and folders, so no backup was saved. Move what you no longer need out of Media, then try again.";
    public const string CouldNotSave =
        "The backup could not be saved. Try again.";

    /// <summary>Back Up Now's own alert title, for the plain failure only (MP3), said by <c>CourseArchiver.AlertForAFailedBackUpNow</c> (W9).</summary>
    public const string BackupCouldNotBeSavedTitle =
        "The backup could not be saved.";

    /// <summary>Back Up Now's own alert message, for the plain failure only (MP3), said by <c>CourseArchiver.AlertForAFailedBackUpNow</c> (W9).</summary>
    public const string BackupCouldNotBeSaved =
        "Your course has not been changed. This can happen when the working folder is busy syncing "
        + "or cannot be reached. Try again in a moment. If it happens again, check that the working "
        + "folder is available.";

    /// <summary>
    /// Back Up Now's message when another program holds a file of the course open
    /// (#912 F, Russell's ruling of 2026-12-12; Windows only): <c>course-management.json</c>
    /// → <c>backups.backUpNow.wording.heldByAnotherProgram</c>, three paragraphs with a
    /// blank line between. <c>{NAME}</c> is the held file's own name, <c>{CODE}</c> the course.
    /// </summary>
    public const string BackUpNowHeldByAnotherProgram =
        "\u201C{NAME}\u201D is open in another program, so Plantoir could not back up {CODE}.\n\n"
        + "Nothing in {CODE} has changed.\n\n"
        + "Close \u201C{NAME}\u201D, then choose Try Again.";

    public const string BackupFolderUnreadable =
        "A folder the backup needs could not be opened, so no backup was saved. Try again.";
    public const string BackupDidNotReadBack =
        "The backup was not complete when it was checked, so no backup was saved. Try again.";
    public const string RestoreFolderUnreadable =
        "A folder the restore needs could not be opened, so nothing was changed. Wait for the working folder to finish syncing, then try again.";
    public const string CouldNotMakeAFolder =
        "The restore could not make the folder \"{PATH}\", so nothing was changed.";
    public const string ListUnreadable =
        "The backup of {CODE} made {WHEN} could not be read, so nothing was changed.";
    public const string CouldNotKeepForUndo =
        "This change could not be kept for Undo.";
    public const string MediaNotPutBack =
        "The pictures in the backup of {CODE} made {WHEN} were not put back, so nothing was changed.";

    /// <summary>
    /// What fills <c>{CODE}</c> and <c>{WHEN}</c> for a name that does not read as a
    /// backup, so no sentence shows a file name (the mac's 785b-4, LOW 2).
    /// </summary>
    public const string CodeNotRead = "this course";
    public const string WhenNotRead = "at a time that could not be read";

    private const string BackupMarker = "_backup_";

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// The template held for a contract key of <c>backups.sharedMedia.wording</c>;
    /// null for a key this file does not hold.
    /// </summary>
    public static string? TemplateFor(string key)
    {
        switch (key)
        {
            case "notASmallBackupName": return NotASmallBackupName;
            case "nameAlreadyTaken": return NameAlreadyTaken;
            case "mediaUnreadable": return MediaUnreadable;
            case "mediaFolderUnreadableOnWindows": return MediaFolderUnreadableOnWindows;
            case "mediaNameCannotBeKept": return MediaNameCannotBeKept;
            case "mediaChangedWhileBeingSaved": return MediaChangedWhileBeingSaved;
            case "copyDidNotMatch": return CopyDidNotMatch;
            case "tooManyEntries": return TooManyEntries;
            case "couldNotSave": return CouldNotSave;
            case "backupCouldNotBeSavedTitle": return BackupCouldNotBeSavedTitle;
            case "backupCouldNotBeSaved": return BackupCouldNotBeSaved;
            case "backupFolderUnreadable": return BackupFolderUnreadable;
            case "backupDidNotReadBack": return BackupDidNotReadBack;
            case "restoreFolderUnreadable": return RestoreFolderUnreadable;
            case "couldNotMakeAFolder": return CouldNotMakeAFolder;
            case "listUnreadable": return ListUnreadable;
            case "couldNotKeepForUndo": return CouldNotKeepForUndo;
            case "mediaNotPutBack": return MediaNotPutBack;
            case "codeNotRead": return CodeNotRead;
            case "whenNotRead": return WhenNotRead;
            default: return null;
        }
    }

    /// <summary>
    /// The template held for a contract key of <c>backups.backUpNow.wording</c>
    /// (#912 F, Windows only); null for a key this file does not hold.
    /// </summary>
    public static string? BackUpNowTemplateFor(string key)
    {
        switch (key)
        {
            case "heldByAnotherProgram": return BackUpNowHeldByAnotherProgram;
            default: return null;
        }
    }

    /// <summary>
    /// Back Up Now's message naming the file another program holds open:
    /// <paramref name="fileName"/> is the file's own name, never its path.
    /// </summary>
    public static string HeldByAnotherProgram(string courseCode, string fileName)
    {
        string withName = Filled(BackUpNowHeldByAnotherProgram, NamePlaceholder, fileName);
        return Filled(withName, CodePlaceholder, courseCode);
    }

    /// <summary>A template with its one placeholder filled.</summary>
    public static string Filled(string template, string placeholder, string value)
    {
        return template.Replace(placeholder, value, StringComparison.Ordinal);
    }

    /// <summary>A template naming a backup, filled with what the Backups list shows for <paramref name="fileName"/>.</summary>
    public static string WithBackup(string template, string fileName)
    {
        (string Code, string When) shown = ShownInBackups(fileName);
        string withCode = Filled(template, CodePlaceholder, shown.Code);
        return Filled(withCode, WhenPlaceholder, shown.When);
    }

    /// <summary>
    /// What the Backups list shows for a backup's file name.
    /// <see cref="Models.BackupItem.From"/> reads the name as given, and reads a small
    /// backup as its whole twin (<see cref="Models.BackupItem.NameAsShown"/>, #912
    /// W11a), so a small backup is named as its whole twin (THE MODEL, line 1). A name that does not
    /// read as a backup is shown as <see cref="CodeNotRead"/> and
    /// <see cref="WhenNotRead"/> (the code before <c>_backup_</c> when there is one),
    /// so no sentence shows a file name.
    /// </summary>
    public static (string Code, string When) ShownInBackups(string fileName)
    {
        int markerAt = fileName.IndexOf(BackupMarker, StringComparison.Ordinal);
        if (markerAt < 0)
        {
            return (CodeNotRead, WhenNotRead);
        }
        string code = fileName.Substring(0, markerAt);
        Models.BackupItem? listed = Models.BackupItem.From(fileName, code);
        if (listed is null)
        {
            return (code, WhenNotRead);
        }
        return (listed.CourseCode, listed.WhenDescription);
    }

    /// <summary>
    /// How a sentence names a backup: by its course and when it was made, as
    /// the Backups list shows them, never by its file (ruling 211.23).
    /// </summary>
    public static string TheBackup(string fileName)
    {
        (string Code, string When) shown = ShownInBackups(fileName);
        return $"the backup of {shown.Code} made {shown.When}";
    }

    /// <summary>A template with <c>{PATH}</c> filled with the path inside the course.</summary>
    public static string WithPath(string template, string path)
    {
        return Filled(template, PathPlaceholder, path);
    }

    /// <summary>A template with <c>{COUNT}</c> filled as this computer writes numbers ("200,000").</summary>
    public static string WithCount(string template, int count)
    {
        return Filled(template, CountPlaceholder, count.ToString("N0"));
    }
}
