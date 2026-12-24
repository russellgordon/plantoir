namespace Plantoir.Core.Models;

public static partial class CourseActivity
{
    /// <summary>
    /// The courses of a working folder being copied into a backup, or put back
    /// from one, in this program: every backup of such a course is held
    /// (<see cref="BackupHolds.HeldPaths"/>, #1063 and #1145).
    /// </summary>
    internal static IReadOnlyList<string> CoursesBeingCopiedOrRestored(string folderPath)
    {
        var courses = new List<string>();
        lock (_gate)
        {
            foreach (PublishRecord copy in _copies)
                if (WorkingFolder.IsTheSame(copy.FolderPath, folderPath)) courses.Add(copy.CourseCode);
            foreach (PublishRecord restore in _restores)
                if (WorkingFolder.IsTheSame(restore.FolderPath, folderPath)) courses.Add(restore.CourseCode);
        }
        return courses;
    }
}
