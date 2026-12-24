namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher reads when a reference course they are bringing in has a
/// name that is taken (Keep Both, Stop or Replace; #1002 e), and why the one
/// that is there was not replaced (#826): <c>contracts/shared-rules.json</c> →
/// <c>referenceCourses.replacing.wording</c>, key by key
/// (<c>ReferenceReplacerTests</c>). <c>course</c> is the code a teacher reads,
/// <c>folder</c> the course's folder, which is the name its row has in Backups.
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

    /// <summary><c>alreadyThereValue</c>; no size is said.</summary>
    public static string AlreadyThereValue(string sections, string pages) => $"{sections}, {pages}";

    /// <summary><c>backedUpValue</c>: the folder of the course already there, which its backup is listed under.</summary>
    public static string BackedUpValue(string folder) => $"{folder}, in Backups in the sidebar";

    public static string Sections(int count) => count == 1 ? "1 section" : $"{count} sections";

    public static string Pages(int count) => count == 1 ? "1 page" : $"{count} pages";

    /// <summary>The whole question. <paramref name="keptOn"/> is null when that day cannot be read, and then there is no row for it.</summary>
    public static FactsQuestion Question(string course, string group, int sections, int pages, string? keptOn, string folder, string keepBothAdds)
    {
        var rows = new List<FactsQuestionRow> { new(AlreadyThereLabel, AlreadyThereValue(Sections(sections), Pages(pages))) };
        if (keptOn is not null) rows.Add(new FactsQuestionRow(KeptOnLabel, keptOn));
        rows.Add(new FactsQuestionRow(BackedUpLabel, BackedUpValue(folder)));
        rows.Add(new FactsQuestionRow(KeepBothAddsLabel, keepBothAdds));
        return new FactsQuestion(Title(course, group), Message, rows, ConfirmButton, StopButton, KeepBothButton);
    }

    // ---- Why it was not replaced -----------------------------------------------------

    /// <summary><c>notTheCourseInTheWay</c>: the course the question was about has gone from that group since.</summary>
    public static string NotTheCourseInTheWay(string folder) =>
        $"{folder} is no longer in the way in that school year, so nothing was replaced. Look at the choices again.";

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

    /// <summary><c>couldNotReplace</c>.</summary>
    public static string CouldNotReplace(string course) => $"{course} could not be replaced. It is as it was.";

    /// <summary><c>couldNotPutBackYet</c>: the next reading of the folder puts it back.</summary>
    public static string CouldNotPutBackYet(string course) =>
        $"{course} could not be replaced, and it could not be put back straight away. " +
        "Plantoir puts it back the next time this working folder is opened, and its backup is in Backups in the sidebar.";
}
