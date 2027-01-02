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

    /// <summary>
    /// Whether an archive is known to hold a course kept for reference, by the
    /// zip's path: one comes back beside the course that is there, which is not
    /// copied then. A zip never changes, so each is opened once, and never
    /// while a page or a menu is drawn.
    /// </summary>
    public static DiskLooks<bool> ReferenceArchives { get; } = new(
        path => CourseRestorer.IsKeptForReference(new ArchivedItem("", null, default, path)), whenItCannotBeAsked: false);

    /// <summary>
    /// Has the materials of every course looked at again, and returns at once:
    /// when the courses are read (after every Undo too), when a window comes to
    /// the front, and when a drive comes or goes (<c>greyed.whenItIsLookedAt</c>).
    /// </summary>
    public static void LookAtAll(IReadOnlyList<Course> courses, IReadOnlyList<ArchivedItem> archives)
    {
        foreach (Course course in courses) LookAt(course.DirectoryPath);
        foreach (ArchivedItem item in archives)
            if (CourseItMayReplace(item, courses) is not null && ReferenceArchives.Answer(item.FilePath) is null)
                _ = ReferenceArchives.Look(item.FilePath);
    }

    /// <summary>
    /// The course a Restore of this archive would take the place of, as far as
    /// it can be told without the zip (the mac's <c>courseItMayReplace</c>): a
    /// whole course's, with its code, and not kept for reference.
    /// </summary>
    internal static Course? CourseItMayReplace(ArchivedItem item, IReadOnlyList<Course> courses)
    {
        if (item.SectionNumber is not null) return null;
        Course? there = courses.FirstOrDefault(course => string.Equals(course.Code, item.CourseCode, StringComparison.OrdinalIgnoreCase));
        return there is null || ReferenceCourse.IsKeptForReference(there) ? null : there;
    }

    /// <summary>Why this archive cannot come back now: the course it replaces is archived first. None for one that comes back beside it, or alone.</summary>
    public static MaterialsHold OnRestoring(ArchivedItem item, IReadOnlyList<Course> courses) =>
        OnRestoring(item, courses, Looks, ReferenceArchives);

    internal static MaterialsHold OnRestoring(ArchivedItem item, IReadOnlyList<Course> courses, DiskLooks<MaterialsHold> looks, DiskLooks<bool> referenceArchives) =>
        CourseItMayReplace(item, courses) is { } replaced && referenceArchives.Answer(item.FilePath) != true
            ? Of(replaced.DirectoryPath, looks)
            : MaterialsHold.None;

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

    // course-management.json → backups.materials.wording.greyed
    internal const string RemoveButtonDriveAwayTemplate = "{CODE}’s materials are on a drive that is not connected";
    internal const string RemoveButtonHoldsTheCoursesTemplate = "{CODE}’s materials folder has your courses in it";
    internal const string RestoreLineDriveAwayTemplate =
        "{CODE}’s materials are on a drive that is not connected. Connect it, or choose another folder beside Materials for {CODE}, then restore.";
    internal const string RestoreLineHoldsTheCoursesTemplate =
        "{CODE}’s materials folder has your courses in it. Choose another folder beside Materials for {CODE} and move the materials into it, then restore.";

    /// <summary>What the sidebar's greyed remove button says under the pointer, or null.</summary>
    public static string? RemoveButtonHelp(MaterialsHold hold, string course) => hold switch
    {
        MaterialsHold.DriveIsNotConnected => RemoveButtonDriveAwayTemplate.Replace("{CODE}", course),
        MaterialsHold.HoldsTheCourses => RemoveButtonHoldsTheCoursesTemplate.Replace("{CODE}", course),
        _ => null,
    };

    /// <summary>The line on the page of a backup or an archive whose Restore is greyed, or null.</summary>
    public static string? RestoreLine(MaterialsHold hold, string course) => hold switch
    {
        MaterialsHold.DriveIsNotConnected => RestoreLineDriveAwayTemplate.Replace("{CODE}", course),
        MaterialsHold.HoldsTheCourses => RestoreLineHoldsTheCoursesTemplate.Replace("{CODE}", course),
        _ => null,
    };
}
