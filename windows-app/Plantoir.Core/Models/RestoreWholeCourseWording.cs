using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// What a whole-course restore says when it stops (#873, the mac's
/// <c>RestoreWholeCourseWording</c>): <c>course-management.json</c> →
/// <c>backups.restoreWholeCourse.wording</c>, by key. A test holds every
/// sentence here to the contract's template; a key not here yet is held by
/// name in the ledger.
/// </summary>
public static class RestoreWholeCourseWording
{
    // MARK: - Functions

    /// <summary><c>leftAsItWas</c>: nothing of the course changed, and why.</summary>
    public static string LeftAsItWas(string course, string reason) =>
        $"{course} was left as it was, because the restore could not finish: {reason}";

    /// <summary><c>anotherRestoreUnderWay</c>: another restore of the course holds it.</summary>
    public static string AnotherRestoreUnderWay(string course) =>
        $"{course} is being restored somewhere else right now, in another copy of Plantoir or on another computer that uses this folder. Wait for that to finish, then restore.";

    /// <summary><c>notEnoughSpace</c>: the course's disk has no room for the archive and the unpacked backup; <paramref name="shortfall"/> is the bytes still needed.</summary>
    public static string NotEnoughSpace(string course, long shortfall) =>
        $"{course} was left as it was, because the disk it is on does not have room for the restore. About {ReferenceImport.Size(shortfall)} more free space is needed.";

    /// <summary><c>ranOutOfSpace</c>: the disk filled while the backup was unpacked; nothing of the course changed.</summary>
    public static string RanOutOfSpace(string course) =>
        $"{course} was left as it was, because the disk it is on ran out of room while the backup was being opened.";

    /// <summary><c>backupCouldNotBeOpenedTitle</c>: the title of the alert a restore refused because the backup file will not unpack says (#912 W9; Russell's ruling 9, 2026-12-07).</summary>
    public const string BackupCouldNotBeOpenedTitle = "This backup could not be opened.";

    /// <summary><c>backupCouldNotBeOpened</c>: that alert's message.</summary>
    public const string BackupCouldNotBeOpened =
        "Your course has not been changed. The backup file is damaged or incomplete, which can happen when a sync "
        + "service such as iCloud Drive or OneDrive has not finished downloading it. Wait a few minutes and try "
        + "again, or choose another backup.";

    /// <summary><c>backupHoldsNoCopy</c>: a backup with no copy of <paramref name="course"/> in it (#912 night 1w, Russell's 2a).</summary>
    public static string BackupHoldsNoCopy(string course) =>
        $"Your course has not been changed.\n\nThis backup does not hold a copy of {course}. The file may have been renamed, or it may be a backup of a different course.\n\nChoose another backup of {course}.";

    /// <summary><c>backupSettingsUnreadable</c>: the course settings inside the backup do not read (Russell's 2b).</summary>
    public static string BackupSettingsUnreadable(string course) =>
        $"Your course has not been changed.\n\nThe course settings inside this backup could not be read, so Plantoir cannot tell how to put the course back. The backup may be damaged, or may not have finished syncing.\n\nWait a few minutes and try again, or choose an earlier backup of {course}.";

    /// <summary><c>backupPictureListUnreadable</c>: a small backup's list of pictures does not read (Russell's 2c).</summary>
    public static string BackupPictureListUnreadable(string course) =>
        $"Your course has not been changed.\n\nThe list of pictures inside this backup could not be read, so Plantoir cannot tell which pictures belong to the course. The backup may be damaged, or may not have finished syncing.\n\nWait a few minutes and try again, or choose an earlier backup of {course}.";

    /// <summary>
    /// The title and message of the alert a refused restore shows, at both
    /// Backups doors (#912 W9, the mac's <c>WorkspaceModel.saysTheBackupWillNotUnpack</c>
    /// at Restore's catch and Restore Section N's): Restore… (and Get Ready's
    /// Restore Course, which runs it) and Restore Section N. A backup that
    /// will not unpack, told apart by its TYPE, says Russell's
    /// <see cref="BackupCouldNotBeOpenedTitle"/> over <see cref="BackupCouldNotBeOpened"/>;
    /// any other refusal says <see cref="BackupProblemTitle.Restoring"/> over
    /// its own sentence, as before.
    /// </summary>
    public static (string Title, string Message) AlertForARefusedRestore(string courseCode, Exception error)
    {
        if (error is CourseRestorer.BackupWillNotUnpack)
            return (BackupCouldNotBeOpenedTitle, BackupCouldNotBeOpened);
        // #1163: an earlier restore's leftovers that could not be tidied up at the press; it has a title of its own.
        if (error is CourseRestorer.EarlierRestoreNotTidiedException)
            return (EarlierRestoreNotTidiedTitle(courseCode), EarlierRestoreNotTidied(courseCode));
        // #912 night 1w (Russell's pm round 2): three more backups that cannot be opened, each saying why,
        // told apart by kind; Restore from Archived never comes here and keeps the archive's own sentence.
        if (error is CourseRestorer.BackupHoldsNoCopy)
            return (BackupCouldNotBeOpenedTitle, BackupHoldsNoCopy(courseCode));
        if (error is CourseRestorer.BackupSettingsUnreadable)
            return (BackupCouldNotBeOpenedTitle, BackupSettingsUnreadable(courseCode));
        if (error is SharedMedia.SharedMediaProblem { Case: SharedMedia.SharedMediaProblemCase.ListUnreadable })
            return (BackupCouldNotBeOpenedTitle, BackupPictureListUnreadable(courseCode));
        return (BackupProblemTitle.Restoring(courseCode), error.Message);
    }

    /// <summary><c>earlierRestoreNotTidiedTitle</c>: the sheet for what an earlier restore left that could not be tidied up at the press (#1163).</summary>
    public static string EarlierRestoreNotTidiedTitle(string course) =>
        $"{course} was not restored. Nothing was changed.";

    /// <summary><c>earlierRestoreNotTidied</c>: that sheet's two paragraphs.</summary>
    public static string EarlierRestoreNotTidied(string course) =>
        $"Plantoir could not finish tidying up after an earlier restore of {course}."
        + "\n\n"
        + "Another program, such as one that syncs your files, may be using those files.";

    /// <summary><c>folderInTheWayTitle</c>: a restore from Archived stopped by a folder with the course's name that is not a listed course (#1162, ruling 217 number 3). The earlier restore's sheet has the same title.</summary>
    public static string FolderInTheWayTitle(string course) => EarlierRestoreNotTidiedTitle(course);

    /// <summary><c>folderInTheWay</c>: that alert's message, Show in File Explorer beside its OK.</summary>
    public static string FolderInTheWay(string course) =>
        $"There is already a folder named \u201c{course}\u201d in the courses folder of your working folder, but it is not a course you teach. "
        + "Rename that folder or move it somewhere else, then restore again.";

    /// <summary>What the Archived page says of a section whose course is not in the sidebar, its Restore grey (<c>wording.sectionNeedsItsCourse</c>, ruling 213 number 1).</summary>
    public static string SectionNeedsItsCourse(string courseCode) =>
        $"{courseCode} is not in Courses & Clubs. Restore the course first, then restore this section into it.";

    /// <summary>What the page of a section inside an archived course adds to its date: it comes back only with its course (<c>wording.restoreTheCourseForThisSection</c>, ruling 269.1).</summary>
    public static string RestoreTheCourseForThisSection(string courseCode) =>
        $"To bring this section back, restore {courseCode}.";

    /// <summary><c>doneButton</c>: closes that sheet; <c>tryAgainButton</c>, the default, presses Restore again.</summary>
    public const string DoneButton = "Done";

    /// <summary><c>leftAsItWasLocked</c>: <paramref name="name"/> is the course's top-level item a move was refused for by a lock.</summary>
    public static string LeftAsItWasLocked(string course, string name) =>
        $"{course} was left as it was, because \"{name}\" in it is locked or cannot be changed. Unlock it, then restore again.";

    /// <summary><c>leftAsItWasFolderLocked</c>: the course folder itself refuses changes.</summary>
    public static string LeftAsItWasFolderLocked(string course) =>
        $"{course} was left as it was, because its folder, \"{course}\", is locked or cannot be changed. Unlock the folder, then restore again.";

    /// <summary><c>leftAsItWasInUse</c>: <paramref name="name"/> is the course's top-level item another program holds open.</summary>
    public static string LeftAsItWasInUse(string course, string name) =>
        $"{course} was left as it was, because \"{name}\" in it is open in another program. Close it there, then restore again.";

    /// <summary>
    /// <c>unlockIt</c>: <c>placeholders.unlockInTheFileManager.windows</c>, the
    /// contract's draft for File Explorer (the implementation review's I6).
    /// </summary>
    public static string UnlockIt =>
        "In File Explorer, right-click it, choose Properties, and untick Read-only, or give yourself Modify on the Security tab.";

    /// <summary><c>didNotFinish</c>: a restore from a backup put back as it was at the next reading.</summary>
    public static string DidNotFinish(string course) =>
        $"The restore of {course} from a backup did not finish, so {course} was left as it was. The backup is still in Backups, and you can restore it again.";

    /// <summary><c>didNotFinishFromArchived</c>: the same, for a restore from Archived.</summary>
    public static string DidNotFinishFromArchived(string course) =>
        $"The restore of {course} from Archived did not finish, so {course} was left as it was. Its archive is still in Archived, and you can restore it again.";

    /// <summary>
    /// <c>setAsideFilesKept</c>: files a cut-short restore had set aside, kept in
    /// the folder "Files a restore set aside" in the course's backups (#873 R2w,
    /// Russell's ruling 2 of 2026-12-07, letter for letter). No path is named.
    /// </summary>
    public static string SetAsideFilesKept(string course) =>
        $"{course} is as it was before the restore. Some files the restore had moved out of the way were kept as well, in a folder named \"Files a restore set aside\" in {course}'s backups. You do not need them unless something is missing from {course}. Delete that folder whenever you like.";

    /// <summary><c>notRestoredTitle</c>: the title of the alert whose safety copy a file open in another program refused (#873 R5w, Russell's ruling 5; ruling 9 for Restore Section N, titled with the course code too).</summary>
    public static string NotRestoredTitle(string course) =>
        $"{course} was not restored.";

    /// <summary>
    /// <c>safetyCopyBlockedByAnOpenFile</c>: <paramref name="name"/> is the held
    /// file's own name, never its path (#873 R5w, Russell's ruling 5, letter for letter).
    /// </summary>
    public static string SafetyCopyBlockedByAnOpenFile(string course, string name) =>
        $"\"{name}\" is open in another program, so Plantoir could not make a safety copy of {course} before restoring. Nothing in {course} has changed. Close \"{name}\", then choose Try Again.";

    /// <summary><c>tryAgainButton</c>: the alert's default button; it restores from the same backup at once.</summary>
    public const string TryAgainButton = "Try Again";

    /// <summary><c>checkAgainButton</c>: the button beside OK on the alert that says another computer's restore has not finished yet; it reads the folder again as File → Reload Courses does (#873 R10w, ruling 10).</summary>
    public static string CheckAgainButton =>
        "Check Again";

    /// <summary><c>setAsideFilesKeptCourseUnknown</c>: the same when no course could be told from the folder ("a course" in place of the code; Russell's answer to ruling 2's question 1).</summary>
    public static string SetAsideFilesKeptCourseUnknown =>
        "A course is as it was before the restore. Some files the restore had moved out of the way were kept as well, in a folder named \"Files a restore set aside\" in a course's backups. You do not need them unless something is missing from a course. Delete that folder whenever you like.";

    /// <summary><c>setAsideFilesKeptBeforeARestore</c>: the same for this computer's own record, whose kept folder keeps its name "ABC before a restore" (Russell's answer to question 2).</summary>
    public static string SetAsideFilesKeptBeforeARestore(string course) =>
        $"{course} is as it was before the restore. Some files the restore had moved out of the way were kept as well, in a folder named \"{course} before a restore\" in {course}'s backups. You do not need them unless something is missing from {course}. Delete that folder whenever you like.";

    /// <summary><c>didNotFinishTitle</c>: the title of the alert at the next reading when a restore did not finish (#873-9c).</summary>
    public static string DidNotFinishTitle =>
        "A restore did not finish.";

    /// <summary><c>showSetAsideFolderButtonOnWindows</c>: the button beside OK on the alert that says files were set aside; it reveals their folder (#873 R3w, rulings 3 and 8).</summary>
    public static string ShowSetAsideFolderButtonOnWindows =>
        "Show in File Explorer";

    /// <summary><c>didNotFinishCause</c>: the likely cause, said once at the end of the next reading's alert (#873 R1w).</summary>
    public static string DidNotFinishCause =>
        "This happens when Plantoir is closed, or the computer shuts down or restarts, before a restore finishes.";

    /// <summary><c>unfinishedOnAnotherComputer</c>: another computer's restore of the course, not finished yet (Russell's words, ruling 10 of 2026-12-07; no cause sentence).</summary>
    public static string UnfinishedOnAnotherComputer(string course) =>
        $"{course} is being restored on another computer that shares this folder, and the restore has not finished yet. {course} will appear here when it has. If {course} does not appear, open Plantoir on the other computer and leave it open until the restore finishes.";

    /// <summary><c>keptWhatWasInTheFolder</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string KeptWhatWasInTheFolder(string course, string keptAt) =>
        $"What was in the {course} folder before the restore is kept in the folder \u201c{keptAt}\u201d inside your working folder."
        + "\n\n"
        + $"You do not need that folder unless something is missing from {course}. Delete it whenever you like.";

    /// <summary><c>keptWhatTheArchiveMayNotHold</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string KeptWhatTheArchiveMayNotHold(string course, string keptAt) =>
        $"Some files that were in {course} may not be in the copy that moved to Archived, because they were added or changed while that copy was being made or are of a kind backups leave out. They are kept in the folder \"{keptAt}\" inside your working folder.";

    /// <summary><c>restoredTitle</c>: the title of the alert a restore that worked shows when it kept files (873-9a).</summary>
    public static string RestoredTitle(string course) => $"{course} is restored.";

    /// <summary>The same for the courses an Undo or a Redo brought back together (the mac's <c>restoredTitle(courses:)</c>).</summary>
    public static string RestoredTitle(IReadOnlyList<string> courses) =>
        courses.Count == 1 ? RestoredTitle(courses[0]) : $"{ListOf(courses)} are restored.";

    /// <summary>"ICS3U", "ICS3U and ADA1O".</summary>
    public static string ListOf(IReadOnlyList<string> courses) =>
        courses.Count < 2 ? string.Concat(courses) : string.Join(", ", courses.Take(courses.Count - 1)) + " and " + courses[^1];

    /// <summary>
    /// What a restore that worked tells the teacher about what it kept, or
    /// null when it kept nothing (the mac's <c>WholeCourseRestore.sentenceForWhatWasKept</c>):
    /// <see cref="KeptWhatWasInTheFolder"/>, then <see cref="KeptWhatTheArchiveMayNotHold"/>,
    /// each after a blank line (<c>joins</c>). It never names a picture: the
    /// pictures a restore could not find are rows of <see cref="PicturesMissingReport"/>'s
    /// dialog (#785 pm-3, #912 night 3w).
    /// </summary>
    public static string? WhatWasKept(RestoreSwap.Restored restored, string course)
    {
        var sentences = new List<string>();
        if (restored.KeptWhatWasReplacedAt is { } whole)
            sentences.Add(KeptWhatWasInTheFolder(course, whole));
        if (restored.KeptWhatTheArchiveMayNotHoldAt is { } some)
            sentences.Add(KeptWhatTheArchiveMayNotHold(course, some));
        if (restored.Materials is { } materials)
            sentences.Add(materials.Sentence);
        return sentences.Count == 0 ? null : string.Join("\n\n", sentences);
    }

    // course-management.json → backups.materials.wording (#1257)

    /// <summary><c>putInstead</c>: the materials could not go back where they were.</summary>
    public static string MaterialsPutInstead(string folder) =>
        $"Its materials are now in the folder “{folder}” in your working folder, because the folder they were in could not be used.";

    /// <summary><c>archivePage</c>: on the page of an archive whose materials a restore would not bring back, in place of its usual line.</summary>
    public static string ArchiveHoldsOtherMaterials(string folder) =>
        $"This archive holds materials that are not in the folder “{folder}”, or older versions of them. To get them, rename that folder, then restore this archive again. The course as it is now then moves to Archived.";

    /// <summary><c>archiveKept</c>: the materials folder was there and was kept, and the archive holds more.</summary>
    public static string MaterialsArchiveKept(string folder) =>
        $"The folder “{folder}” was still there, so it was kept as it is. The archive holds other or older materials, so it is still in Archived.";

    /// <summary><c>picturesMissingTitle</c>: the title of the dialog a restore that could not find some pictures shows (Russell's rounds 5 and 6 of 2026-12-12).</summary>
    public const string PicturesMissingTitle = "The course was restored, but some pictures are missing.";

    /// <summary><c>picturesMissing</c>: that dialog's message, two paragraphs; it names no picture.</summary>
    public const string PicturesMissing =
        "Everything else in the course is back as it was in the backup. The pictures listed below could not be found on this computer. This can happen when the backup was made on another computer and its pictures have not finished syncing."
        + "\n\n"
        + "To get them back, wait until the working folder has finished syncing, then choose Restore from Backup\u2026 and pick this same backup again. Or copy the pictures into the course's Media folder yourself, in the folders shown below.";

    /// <summary><c>picturesMissingColumn</c>: the heading of that dialog's one column, and the list's name read aloud.</summary>
    public const string PicturesMissingColumn = "Picture";

    /// <summary><c>copyListButton</c>: the button at the bottom left that copies every row at once.</summary>
    public const string CopyListButton = "Copy List";

    /// <summary>A path inside the course, as the path inside its Media folder (the mac's <c>pathInsideMedia</c>).</summary>
    public static string PathInsideMedia(string pathInTheCourse)
    {
        const string mediaPrefix = "Media/";
        return pathInTheCourse.StartsWith(mediaPrefix, StringComparison.Ordinal)
            ? pathInTheCourse[mediaPrefix.Length..]
            : pathInTheCourse;
    }

    /// <summary><c>confirmMessage</c>: the whole-course question's one sentence (R43-86); its facts are <see cref="ConfirmRows"/>.</summary>
    public static string ConfirmMessage(string course) =>
        $"{course} goes back to how it was when this backup was made.";

    /// <summary>The whole-course question's button that goes ahead.</summary>
    public const string RestoreButton = "Restore";

    /// <summary>The label of the fact about the course as it is now, in both restore questions.</summary>
    public static string AsItIsNowLabel(string course) => $"{course} as it is now";

    /// <summary>That fact's value when the course is archived first.</summary>
    public const string MovesToArchived = "Moves to Archived, at the bottom of the sidebar";

    /// <summary>
    /// The whole-course question's facts, in the contract's order
    /// (<c>questionRows</c>; the mac's <c>confirmRows</c>). What happens to the
    /// course as it is now is decided by the restore's own test; with no folder
    /// the row says what the course comes back as instead (#1163). "Made by" for a
    /// backup the teacher made and "Made" for one Plantoir made is ruling 178.
    /// </summary>
    public static IReadOnlyList<FactsQuestionRow> ConfirmRows(
        string course, BackupMaker maker, ClassNoun noun, string when, CourseRestorer.WhatHappensToTheCourse whatHappens)
    {
        var rows = new List<FactsQuestionRow> { new("Backed up", when) };
        rows.Add(maker is BackupMaker.Teacher
            ? new("Made by", "You")
            : new("Made", FactsQuestion.StartingWithACapital(maker.DescriptionFor(noun))));
        rows.Add(new("Not included", "Anything added since then"));
        if (whatHappens == CourseRestorer.WhatHappensToTheCourse.ArchivedFirst)
            rows.Add(new(AsItIsNowLabel(course), MovesToArchived));
        else if (whatHappens == CourseRestorer.WhatHappensToTheCourse.KeptWithItsBackups)
            rows.Add(new(AsItIsNowLabel(course), "Kept in a folder of its own with its backups"));
        else
            rows.Add(new("Comes back as", $"A course named {course}, beside the courses you have now"));
        rows.Add(new("This backup", "Kept"));
        return rows;
    }

    /// <summary>
    /// The whole question for a backup whose whole course goes back. The
    /// sentence is left out when nothing of the course is there: it does not
    /// go back to how it was, it comes back (#1163).
    /// </summary>
    public static FactsQuestion Question(
        string course, BackupMaker maker, ClassNoun noun, string when, CourseRestorer.WhatHappensToTheCourse whatHappens) => new(
        OneSectionRestoreWording.Title(course),
        whatHappens == CourseRestorer.WhatHappensToTheCourse.NothingReplaced ? "" : ConfirmMessage(course),
        ConfirmRows(course, maker, noun, when, whatHappens),
        Action: RestoreButton,
        Cancel: "Cancel");

    /// <summary><c>newcomersKept</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string NewcomersKept(string course, string keptAt) =>
        $"Files made in {course} while the restore was unfinished are in the folder \"{keptAt}\" inside your working folder.";

    /// <summary><c>stoppedPartWay</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string StoppedPartWay(string course, string keptAt) =>
        $"The restore of {course} stopped part way, so {course} may now hold some files from the backup and some as they were. " +
        $"Nothing was deleted: the files that were set aside are in the folder \"{keptAt}\" inside your working folder.";

    /// <summary><c>stoppedPartWayNothingToOpen</c>: nothing at all was kept.</summary>
    public static string StoppedPartWayNothingToOpen(string course) =>
        $"The restore of {course} stopped part way, so {course} may now hold some files from the backup and some as they were. " +
        "Nothing was deleted, and none of your pages are left set aside.";

    /// <summary><c>notInTheSidebar</c>: the course has no <c>course_config.json</c> after the way back.</summary>
    public static string NotInTheSidebar(string course) =>
        $"Until its settings are back, {course} does not show in the sidebar.";

    /// <summary><c>restoreAgainToPutItRight</c>: follows <see cref="NotInTheSidebar"/>.</summary>
    public static string RestoreAgainToPutItRight(string course) =>
        $"To put it right, restore a backup of {course} again: what is in its folder now is kept first, not deleted.";

    /// <summary>
    /// The sentence the door throws for what the engine reports (the mac's
    /// <c>WholeCourseRestore.problem</c> and <c>CourseRestorer.Problem</c>),
    /// as the alert titled <c>BackupProblemTitle.Restoring</c> says it,
    /// joined as <c>wording.joins</c> says. <paramref name="settingsAreBack"/>
    /// is read from the course after the way back; <paramref name="archived"/>
    /// is whether the door archived the course first.
    /// </summary>
    public static CourseRestorer.RestoreException Problem(RestoreSwap.Failure failure, string courseCode, bool settingsAreBack, bool archived)
    {
        if (failure is RestoreSwap.Failure.AnotherRestoreUnderWay)
            return new CourseRestorer.RestoreException(AnotherRestoreUnderWay(courseCode));
        if (failure is RestoreSwap.Failure.AnotherChangeIsUnderWay)
            return new CourseRestorer.RestoreException(Plantoir.Core.Undo.RefusedForAnotherChange.Said(
                Plantoir.Core.Undo.RefusedForAnotherChange.RestoreCourse(courseCode, listIsBusy: true)));
        if (failure is RestoreSwap.Failure.NoSpace)
            return new CourseRestorer.RestoreException(RanOutOfSpace(courseCode));
        if (failure is RestoreSwap.Failure.Unreadable unreadable)
            return unreadable.Reason == CourseRestorer.SettingsCouldNotBeRead
                ? new CourseRestorer.BackupSettingsUnreadable()
                : new CourseRestorer.RestoreException(CourseRestorer.ArchiveUnreadable(unreadable.Reason));
        if (failure is RestoreSwap.Failure.LeftAsItWas leftAsItWas)
        {
            // What refused, decided once by RestoreSwap.WhatRefused: the folder first, then the item, then a program holding it open.
            if (leftAsItWas.CourseFolderRefuses)
                return new CourseRestorer.RestoreException(LeftAsItWasFolderLocked(courseCode) + " " + UnlockIt);
            if (leftAsItWas.LockedItem is { } locked)
                return new CourseRestorer.RestoreException(LeftAsItWasLocked(courseCode, locked) + " " + UnlockIt);
            if (leftAsItWas.InUseItem is { } inUse)
                return new CourseRestorer.RestoreException(LeftAsItWasInUse(courseCode, inUse));
            string said = LeftAsItWas(courseCode, leftAsItWas.Reason);
            if (leftAsItWas.NewcomersKeptAt is { } newcomersKeptAt)
                said += " " + NewcomersKept(courseCode, newcomersKeptAt);
            return new CourseRestorer.RestoreException(said);
        }
        if (failure is RestoreSwap.Failure.StoppedPartWay stopped)
        {
            string said = stopped.HoldsSomethingToOpen
                ? StoppedPartWay(courseCode, stopped.KeptAt)
                : StoppedPartWayNothingToOpen(courseCode);
            if (!settingsAreBack)
                said += " " + NotInTheSidebar(courseCode) + " " + RestoreAgainToPutItRight(courseCode);
            if (archived)
                said += " " + OneSectionRestoreWording.StoppedPartWayArchived;
            return new CourseRestorer.RestoreException(said);
        }
        return new CourseRestorer.RestoreException(failure.Message);
    }
}
