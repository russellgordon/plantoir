namespace Plantoir.Core.Models;

/// <summary>
/// Why no copy of a course can be made with its materials in it, known before
/// the teacher acts (#1257, ruling 384; <c>course-management.json</c> →
/// <c>backups.materials.greyed</c>; the mac's <c>MaterialsHold</c>). The
/// commands that would make one are greyed, and the reason shows in place.
/// </summary>
public enum MaterialsHold
{
    None,
    DriveIsNotConnected,
    /// <summary>The folder is, or holds, the working folder, as only an assistant can have recorded: which files in it are materials cannot be told.</summary>
    HoldsTheCourses,
}

/// <summary>
/// What the last look found of each course's materials, one answer for the
/// whole app, and what is said of it (the mac's <c>MaterialsLooks</c>).
/// </summary>
/// <remarks>
/// The disk is asked on a thread of its own (<see cref="DiskLooks{T}"/>), and
/// the last answer stands until the next. Any thread may call any member.
/// </remarks>
public static class MaterialsHolds
{
    /// <summary>The app's one set of answers, by the path of the course's folder.</summary>
    public static DiskLooks<MaterialsHold> Looks { get; } = new(OnDisk, whenItCannotBeAsked: MaterialsHold.None);

    /// <summary>What the last look found; none before the first has answered.</summary>
    public static MaterialsHold Of(string courseDirectory) => Of(courseDirectory, Looks);

    /// <inheritdoc cref="Of(string)"/>
    public static MaterialsHold Of(string courseDirectory, DiskLooks<MaterialsHold> looks) =>
        looks.Answer(courseDirectory) ?? MaterialsHold.None;

    /// <summary>Has a course's materials looked at again, and returns at once.</summary>
    public static void LookAt(string courseDirectory) => _ = Looks.Look(courseDirectory);

    /// <summary>
    /// The question put to the disk: two cheap looks. None for a folder that
    /// is simply gone, which keeps nothing from being done. Never on a
    /// window's thread: a network drive can hold it for half a minute.
    /// </summary>
    public static MaterialsHold OnDisk(string courseDirectory) => OnDisk(courseDirectory, LastWorkingFolder.DriveIsNotConnected);

    internal static MaterialsHold OnDisk(string courseDirectory, Func<string, bool> driveIsNotConnected)
    {
        string folder = MaterialsFolder.LocationOf(courseDirectory).Path;
        if (HoldsTheCourses(folder, MaterialsFolder.WorkingFolderOf(courseDirectory))) return MaterialsHold.HoldsTheCourses;
        return driveIsNotConnected(folder) ? MaterialsHold.DriveIsNotConnected : MaterialsHold.None;
    }

    private static bool HoldsTheCourses(string folder, string workingFolder)
    {
        if (MaterialsFolder.PartsUnder(folder, workingFolder) is not null) return true;
        // A folder inside this course, or another, is one like any other. Not
        // the whole of courses, nor its backups.
        return MaterialsFolder.PartsUnder(Path.Combine(workingFolder, "courses"), folder) is { } parts
               && (parts.Count == 0 || parts[0].StartsWith('_') || parts[0].StartsWith('.'));
    }

    // ---- What is said ------------------------------------------------------------------

    /// <summary>The line under the course's Materials row, or null.</summary>
    public static string? RowLine(MaterialsHold hold, string course) => hold switch
    {
        MaterialsHold.DriveIsNotConnected => CourseSettingsWording.MaterialsFolderDriveAway(course),
        MaterialsHold.HoldsTheCourses => CourseSettingsWording.MaterialsFolderHasTheCourses(course),
        _ => null,
    };
}
