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

    /// <summary><c>newcomersKept</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string NewcomersKept(string course, string keptAt) =>
        throw new NotImplementedException("873-1b");

    /// <summary><c>stoppedPartWay</c>: <paramref name="keptAt"/> is a path inside the working folder.</summary>
    public static string StoppedPartWay(string course, string keptAt) =>
        throw new NotImplementedException("873-1b");

    /// <summary><c>stoppedPartWayNothingToOpen</c>: nothing at all was kept.</summary>
    public static string StoppedPartWayNothingToOpen(string course) =>
        throw new NotImplementedException("873-1b");

    /// <summary><c>notInTheSidebar</c>: the course has no <c>course_config.json</c> after the way back.</summary>
    public static string NotInTheSidebar(string course) =>
        throw new NotImplementedException("873-1b");

    /// <summary><c>restoreAgainToPutItRight</c>: follows <see cref="NotInTheSidebar"/>.</summary>
    public static string RestoreAgainToPutItRight(string course) =>
        throw new NotImplementedException("873-1b");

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
            return new CourseRestorer.RestoreException(LeftAsItWas(courseCode, leftAsItWas.Reason));
        if (failure is RestoreSwap.Failure.StoppedPartWay)
            throw new NotImplementedException("873-1b");
        return new CourseRestorer.RestoreException(failure.Message);
    }
}
