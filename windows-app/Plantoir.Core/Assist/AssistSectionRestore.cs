using Plantoir.Core.Models;

namespace Plantoir.Core.Assist;

/// <summary>
/// The way back for a WHOLE conversation: one section, put back to how it was
/// when the chat started, from the copy the first change saved.
///
/// <para>A different promise from <see cref="UndoHistory"/>, which takes back
/// one change at a time. A teacher who let the assistant make six changes and
/// wants the section as it was would otherwise have to undo six times and
/// know that is what they were doing. The wording and the code live together
/// here, as they do on the mac (<c>AssistSectionRestore.swift</c>), whose
/// sentences these are verbatim.</para>
/// </summary>
public static class AssistSectionRestore
{
    public class Problem(string message) : Exception(message);

    /// <summary>
    /// The restore stopped part way and could not put everything back (#911,
    /// by <c>course-management.json</c> → <c>backups.restoreOneSection</c>):
    /// the message is the whole sentence, said without "Nothing was put back:",
    /// because something WAS changed.
    /// </summary>
    public sealed class StoppedPartWay(string message) : Problem(message);

    public const string NothingToRestore =
        "This conversation hasn't changed anything yet, so there is nothing to put back.";
    public const string NoWorkingFolder =
        "Plantoir cannot find the working folder these courses live in.";
    /// <summary>The backup named as <see cref="Plantoir.Core.Models.BackupItem.NameAsShown"/> gives it (#912 W11b).</summary>
    public static string UnreadableBackup(string name) =>
        $"The copy saved for this conversation ({Plantoir.Core.Models.BackupItem.NameAsShown(name)}) could not be read.";

    /// <summary>Whether Restore Section N… waits for a long change of the course: a rename, or a whole-course restore (the mac's <c>waitsForARename</c> and u7-23's <c>waitsForAWholeCourseRestore</c>; #899 Win-37).</summary>
    /// <remarks>Disables the button before the click (#899 W8b-19b2); <see cref="Restore"/>'s refusal stays as the backstop.</remarks>
    public static bool WaitsForARename(string courseCode, string? coursesDirectory) =>
        coursesDirectory is not null
        && Plantoir.Core.Models.CourseActivity.LongChangeIsUnderWay(WorkingFolderOf(coursesDirectory), courseCode);

    /// <summary>The working folder a courses directory sits in.</summary>
    private static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;

    /// <summary>
    /// "Restore Section 2", no ellipsis: it acts at once with no question
    /// first, and Edit ▸ Undo takes it back (#949 S5d, the mac's M6, Round 27 number 1).
    /// </summary>
    public static string ButtonTitle(int sectionNumber) => $"Restore Section {sectionNumber}";
    public static string BannerTitle(int sectionNumber) => $"This conversation has changed Section {sectionNumber}.";
    public static string BannerDetail() => "A copy from before it started is saved.";

    /// <summary>The last sentence of the line once the section is back (Round 27 number 1): the restore is one step on the folder's Undo list.</summary>
    public const string EditUndoTakesItBack = "To take this back, choose Edit > Undo.";

    public static string DoneMessage(string courseCode, int sectionNumber, int settingsNotPutBack = 0)
    {
        string done = $"Put {courseCode} Section {sectionNumber} back to how it was when this conversation " +
            "started. Nothing in your other sections was touched. Ask me to rebuild the preview to " +
            "see it.";
        return settingsNotPutBack <= 0
            ? done + " " + EditUndoTakesItBack
            : done + " " + AssistWording.SharedPagesWhoseSettingsCouldNotBePutBack(settingsNotPutBack, sectionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture))
              + " " + EditUndoTakesItBack;
    }

    /// <summary>
    /// The trail's count of shared pages that kept their setting (#308,
    /// `page settings left as they were`) - never which pages, and nothing
    /// when the count is 0.
    /// </summary>
    public static void NotePagesNotPutBack(int count, string courseCode, int sectionNumber)
    {
        if (count <= 0) return;
        Plantoir.Core.Scripting.ActivityTrail.Note(Plantoir.Core.Scripting.ActivityTrail.Event.PageSettingsLeftAsTheyWere,
            Plantoir.Core.Scripting.ActivityTrail.PageSettingsLeftAsTheyWereLine("putting the section back", count),
            courseCode, sectionNumber);
    }

    /// <summary>
    /// Puts the section back, or throws a <see cref="Problem"/> saying why
    /// not. Nothing is auto-rebuilt afterwards: the done sentence tells the
    /// teacher to ask, and a version that rebuilt on its own would contradict
    /// the sentence it had just shown.
    /// </summary>
    /// <returns>How many shared pages kept their current setting; see <see cref="DoneMessage"/>.</returns>
    public static int Restore(string? backupPath, string courseCode, int sectionNumber, string? coursesDirectory,
                              CourseRestorer.SectionSwapHooks? hooks = null) =>
        Restore(backupPath, courseCode, sectionNumber, coursesDirectory, Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(coursesDirectory), hooks);

    /// <summary>
    /// The same, holding <paramref name="theList"/> across the swap (W8c-3b2):
    /// a list still busy refuses before anything moves, and its reason reaches
    /// the window through the <see cref="CourseRestorer.RestoreException"/> below.
    /// </summary>
    internal static int Restore(string? backupPath, string courseCode, int sectionNumber, string? coursesDirectory,
                                Func<Plantoir.Core.Undo.UndoListForARestore> theList, CourseRestorer.SectionSwapHooks? hooks = null) =>
        RestoreSayingWhatWasKept(backupPath, courseCode, sectionNumber, coursesDirectory, theList, hooks).PagesNotPutBack;

    /// <summary>
    /// <see cref="Restore(string?, string, int, string?, Func{Plantoir.Core.Undo.UndoListForARestore}, CourseRestorer.SectionSwapHooks?)"/>,
    /// saying also where it kept the folders backups leave out that were
    /// inside the section (<c>leftOutFolders</c>, 873-3c): the window says
    /// <see cref="OneSectionRestoreWording.LeftOutKept"/> as a line of its own
    /// after its success sentence, which #897 froze.
    /// </summary>
    /// <remarks>The window's: ONE Undo step, "Undo Restore Section" (#949 S5d).</remarks>
    public static CourseRestorer.SectionPutBack RestoreSayingWhatWasKept(string? backupPath, string courseCode, int sectionNumber, string? coursesDirectory) =>
        RestoreSayingWhatWasKept(backupPath, courseCode, sectionNumber, coursesDirectory, Plantoir.Core.Undo.UndoListForARestore.OfThisProcess(coursesDirectory),
            asOneStep: true);

    /// <summary>
    /// The refusals the window asks on its own thread before the restore runs
    /// off it (the mac's <c>checkBeforeRestoring</c>): a <see cref="Problem"/>
    /// saying why not, else the backup to restore from. The restore asks them again.
    /// </summary>
    public static BackupItem CheckBeforeRestoring(string? backupPath, string courseCode, int sectionNumber, string? coursesDirectory)
    {
        if (backupPath is null) throw new Problem(NothingToRestore);
        if (coursesDirectory is null) throw new Problem(NoWorkingFolder);
        string workingFolder = WorkingFolderOf(coursesDirectory);
        if (Plantoir.Core.Models.CourseActivity.CourseIsRenamingItsUnitWord(workingFolder, courseCode))
            throw new Problem(Plantoir.Core.Undo.RefusedForAnotherChange.Said(
                Plantoir.Core.Undo.RefusedForAnotherChange.RestoreSection(sectionNumber, courseCode, listIsBusy: false)));
        if (Plantoir.Core.Models.CourseActivity.FolderRenameRefusal(workingFolder, courseCode) is { } renaming)
            throw new Problem(renaming);
        if (!File.Exists(backupPath) || BackupItem.From(backupPath, courseCode) is not { } item)
            throw new Problem(UnreadableBackup(Path.GetFileName(backupPath)));
        return item;
    }

    internal static CourseRestorer.SectionPutBack RestoreSayingWhatWasKept(string? backupPath, string courseCode, int sectionNumber, string? coursesDirectory,
                                Func<Plantoir.Core.Undo.UndoListForARestore> theList, CourseRestorer.SectionSwapHooks? hooks = null,
                                bool asOneStep = false, Plantoir.Core.Undo.UndoForThisProcess? undo = null)
    {
        if (backupPath is null) throw new Problem(NothingToRestore);
        if (coursesDirectory is null) throw new Problem(NoWorkingFolder);
        // #899 W8b-19a3 (the mac's Problem.folderRenameUnderWay): a Rename
        // folder of the course under way in any window refuses before the
        // backup is read or anything is moved.
        string workingFolder = WorkingFolderOf(coursesDirectory);
        // #949 E7 review, MEDIUM 2 (the mac's AssistSectionRestore 298): a
        // Rename Unit Word of the course in any window, first, with Round 15's
        // sentence for the section.
        if (Plantoir.Core.Models.CourseActivity.CourseIsRenamingItsUnitWord(workingFolder, courseCode))
            throw new Problem(Plantoir.Core.Undo.RefusedForAnotherChange.Said(
                Plantoir.Core.Undo.RefusedForAnotherChange.RestoreSection(sectionNumber, courseCode, listIsBusy: false)));
        if (Plantoir.Core.Models.CourseActivity.FolderRenameRefusal(workingFolder, courseCode) is { } renaming)
            throw new Problem(renaming);
        if (!File.Exists(backupPath) || BackupItem.From(backupPath, courseCode) is not { } item)
            throw new Problem(UnreadableBackup(Path.GetFileName(backupPath)));
        CourseRestorer.SectionPutBack put;
        try { put = CourseRestorer.RestoreSectionSayingWhatWasKept(sectionNumber, item, coursesDirectory, theList, hooks, asOneStep, undo); }
        catch (CourseRestorer.SectionRestoreStoppedPartWay stopped) { throw new StoppedPartWay(stopped.Message); }
        catch (CourseRestorer.RestoreException error) { throw new Problem(error.Message); }
        catch (IOException error) { throw new Problem(error.Message); }
        catch (UnauthorizedAccessException error) { throw new Problem(error.Message); }
        NotePagesNotPutBack(put.PagesNotPutBack, courseCode, sectionNumber);
        return put;
    }
}
