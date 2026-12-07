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

    /// <summary>
    /// The sentence the door throws for what the engine reports (the mac's
    /// <c>WholeCourseRestore.problem</c>), as the alert titled
    /// <c>BackupProblemTitle.Restoring</c> says it.
    /// </summary>
    public static CourseRestorer.RestoreException Problem(RestoreSwap.Failure failure, string courseCode)
    {
        if (failure is RestoreSwap.Failure.Unreadable unreadable)
            return new CourseRestorer.RestoreException(CourseRestorer.ArchiveUnreadable(unreadable.Reason));
        if (failure is RestoreSwap.Failure.LeftAsItWas leftAsItWas)
            return new CourseRestorer.RestoreException(LeftAsItWas(courseCode, leftAsItWas.Reason));
        return new CourseRestorer.RestoreException(failure.Message);
    }
}
