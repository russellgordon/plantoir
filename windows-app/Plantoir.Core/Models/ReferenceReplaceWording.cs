namespace Plantoir.Core.Models;

/// <summary>
/// Why a course on the Reference Courses shelf was not replaced, in the
/// sentence a teacher reads (#826): <c>contracts/shared-rules.json</c> →
/// <c>referenceCourses.replacing.wording</c>, key by key
/// (<c>ReferenceReplacerTests</c>). <c>course</c> is the code a teacher reads,
/// <c>folder</c> the course's folder, which is the name its row has in Backups.
/// </summary>
public static class ReferenceReplaceWording
{
    /// <summary><c>replaceWhileBusy</c>.</summary>
    public static string ReplaceWhileBusy(string course) =>
        $"{course} is previewing or being backed up right now. Wait for that to finish, then replace it.";

    /// <summary><c>openInObsidian</c>.</summary>
    public static string OpenInObsidian(string course) =>
        $"{course} is open in Obsidian. Close it there first, then replace it.";

    /// <summary><c>notOnTheShelf</c>: no door offers it; the act's own guard.</summary>
    public static string NotOnTheShelf(string course) =>
        $"Only a course kept for reference can be replaced, and {course} is not one.";

    /// <summary><c>couldNotBackUp</c>.</summary>
    public static string CouldNotBackUp(string course) =>
        $"{course} could not be backed up, so it was not replaced.";

    /// <summary><c>backupIsIncomplete</c>: the backup is kept, and said by the name its row has.</summary>
    public static string BackupIsIncomplete(string course, string folder) =>
        $"{course} was not replaced, and it is exactly as it was: some of its files could not go into a backup. " +
        $"The backup that was made is in Backups in the sidebar as {folder}, without those files. " +
        $"Keep {course} and choose another school year for the new one, or delete that backup if you do not need it.";

    /// <summary><c>couldNotReplace</c>.</summary>
    public static string CouldNotReplace(string course) => $"{course} could not be replaced. It is as it was.";

    /// <summary><c>couldNotPutBackYet</c>: the next reading of the folder puts it back.</summary>
    public static string CouldNotPutBackYet(string course) =>
        $"{course} could not be replaced, and it could not be put back straight away. " +
        "Plantoir puts it back the next time this working folder is opened, and its backup is in Backups in the sidebar.";
}
