namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher reads when a reference course they are bringing in has a
/// name that is taken (Keep Both, Stop or Replace; #1002 e), and why the one
/// that is there was not replaced (#826): <c>contracts/shared-rules.json</c> →
/// <c>referenceCourses.replacing.wording</c>, key by key
/// (<c>ReferenceReplacerTests</c>). <c>course</c> is the code a teacher reads,
/// <c>folder</c> the course's folder, which is the name its row has in Backups,
/// <c>file</c> an open file's own name, never a path.
/// </summary>
public static class ReferenceReplaceWording
{
    // ---- The question ----------------------------------------------------------------

    public const string Message = "Plantoir backs up the one that’s there before replacing it.";
    public const string AlreadyThereLabel = "Already there";
    public const string KeptOnLabel = "Kept on";
    public const string BackedUpLabel = "Backed up as";
    public const string KeepBothAddsLabel = "Keep Both adds";
    public const string KeepBothButton = "Keep Both";
    public const string StopButton = "Stop";
    public const string ConfirmButton = "Replace";

    /// <summary><c>title</c>: <paramref name="group"/> as the sidebar names it.</summary>
    public static string Title(string course, string group) =>
        $"A course named “{course}” already exists in Reference Courses for {group}. Do you want to replace it with the one you’re bringing in?";

    /// <summary><c>titleInNoYear</c>: the same for the group with no school year, under the sidebar's name for it (ruling 209.24J).</summary>
    public static string TitleInNoYear(string course, string group) =>
        $"A course named “{course}” already exists in Reference Courses, in {group}. Do you want to replace it with the one you’re bringing in?";

    /// <summary><c>alreadyThereValue</c>; no size is said.</summary>
    public static string AlreadyThereValue(string sections, string pages) => $"{sections}, {pages}";

    /// <summary><c>backedUpValue</c>: the folder of the course already there, which its backup is listed under.</summary>
    public static string BackedUpValue(string folder) => $"{folder}, in Backups in the sidebar";

    public static string Sections(int count) => count == 1 ? "1 section" : $"{count} sections";

    public static string Pages(int count) => count == 1 ? "1 page" : $"{count} pages";

    /// <summary>The whole question. <paramref name="keptOn"/> is null when that day cannot be read, and then there is no row for it. <paramref name="inNoYear"/> when it is in the group with no school year.</summary>
    public static FactsQuestion Question(string course, string group, bool inNoYear, int sections, int pages, string? keptOn, string folder, string keepBothAdds)
    {
        var rows = new List<FactsQuestionRow> { new(AlreadyThereLabel, AlreadyThereValue(Sections(sections), Pages(pages))) };
        if (keptOn is not null) rows.Add(new FactsQuestionRow(KeptOnLabel, keptOn));
        rows.Add(new FactsQuestionRow(BackedUpLabel, BackedUpValue(folder)));
        rows.Add(new FactsQuestionRow(KeepBothAddsLabel, keepBothAdds));
        return new FactsQuestion(inNoYear ? TitleInNoYear(course, group) : Title(course, group), Message, rows, ConfirmButton, StopButton, KeepBothButton);
    }

    // ---- Why it was not replaced -----------------------------------------------------

    /// <summary><c>notTheCourseInTheWay</c>: the course the question was about has gone from that group since. <paramref name="course"/> is the code shown.</summary>
    public static string NotTheCourseInTheWay(string course) =>
        $"The {course} you were replacing has been moved or changed, so nothing was replaced. Look at the choices again.";

    /// <summary><c>alreadyBeingReplaced</c>: another replace holds its name, and will leave the new copy in place.</summary>
    public static string AlreadyBeingReplaced(string folder) =>
        $"{folder} is already being replaced in another window, or in another copy of Plantoir, so nothing was made here.\n\n" +
        $"When that finishes, {folder} will hold the new copy. There is nothing more to do.";

    /// <summary><c>replacedNote</c>: in the import's summary, once the course was replaced.</summary>
    public static string ReplacedNote(string course, string group, string folder) =>
        $"The {course} in {group} was replaced. Its backup is in Backups in the sidebar as {folder}.";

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

    /// <summary><c>couldNotReplace</c>: for any cause but an open file or an open folder.</summary>
    public static string CouldNotReplace(string course) => $"{course} could not be replaced. It is as it was.";

    /// <summary><c>fileIsOpen</c>: <paramref name="file"/> is the open file's own name (ruling 209.14).</summary>
    public static string FileIsOpen(string course, string file) =>
        $"{course} was left as it was, because “{file}” in it is open in another program. Close it there, then try again.";

    /// <summary><c>aFileIsOpen</c>: a file is open, and it cannot be told which, or it is a hidden one.</summary>
    public static string AFileIsOpen(string course) =>
        $"{course} was left as it was, because a file in it is open in another program. Close it there, then try again.";

    /// <summary><c>folderIsOpen</c>: no file is open, but a folder is, in File Explorer or a terminal (ruling 213.4).</summary>
    public static string FolderIsOpen(string course) =>
        $"{course} was left as it was, because its folder is open in another window or program. Close it there, then try again.";

    /// <summary><c>couldNotPutBackYet</c>: the next reading of the folder puts it back.</summary>
    public static string CouldNotPutBackYet(string course) =>
        $"{course} could not be replaced, and it could not be put back straight away. " +
        "Plantoir puts it back the next time this working folder is opened, and its backup is in Backups in the sidebar.";
}
