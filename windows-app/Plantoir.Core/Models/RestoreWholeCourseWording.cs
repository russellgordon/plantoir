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

    /// <summary><c>leftAsItWasLocked</c>: <paramref name="name"/> is the course's top-level item a move was refused for by a lock.</summary>
    public static string LeftAsItWasLocked(string course, string name) => throw new NotImplementedException("873-2");

    /// <summary><c>leftAsItWasFolderLocked</c>: the course folder itself refuses changes.</summary>
    public static string LeftAsItWasFolderLocked(string course) => throw new NotImplementedException("873-2");

    /// <summary><c>leftAsItWasInUse</c>: <paramref name="name"/> is the course's top-level item another program holds open.</summary>
    public static string LeftAsItWasInUse(string course, string name) => throw new NotImplementedException("873-2");

    /// <summary><c>unlockIt</c>: <c>placeholders.unlockInTheFileManager.windows</c>.</summary>
    public static string UnlockIt => throw new NotImplementedException("873-2");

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
        if (failure is RestoreSwap.Failure.Unreadable unreadable)
            return new CourseRestorer.RestoreException(CourseRestorer.ArchiveUnreadable(unreadable.Reason));
        if (failure is RestoreSwap.Failure.LeftAsItWas leftAsItWas)
        {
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
