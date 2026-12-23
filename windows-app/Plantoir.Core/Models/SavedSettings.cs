namespace Plantoir.Core.Models;

/// <summary>
/// The course's settings as SAVED in its file, for every act that sends a
/// site somewhere or sets a deploy (#357 / mac #335,
/// <c>shared-rules.json → actsUseTheSavedSettings</c>), and what Course
/// Settings says when a change reaches no preview or deploy under way (#272).
/// The window's copy differs from the file only while a field is being typed
/// in or a change could not be written; the launcher, the approval card, both
/// assistants and a scheduled run read the file, so the window's acts do too.
///
/// <para>When the file cannot be read the act is REFUSED — a destination has no
/// safe default, so the window's copy is never used in its place.</para>
/// </summary>
public static class SavedSettings
{
    /// <summary>The course as its file says now, or null when the file cannot be read.</summary>
    public static Course? Read(Course course)
    {
        try { return new Course(course.Code, course.DirectoryPath, CourseConfiguration.Load(course.ConfigFilePath)); }
        catch { return null; }
    }

    // ---- specialNames (message only) -----------------------------------

    public static string CouldNotBeReadToDeploy(string course) =>
        $"{course}’s settings could not be read just now, so there is no telling where to deploy it. Open " +
        "Course Settings, check them and save, then try again.";

    public const string SavedWhilePreviewing = "Settings have changed. Press Preview to see their effect.";

    /// <summary><c>settingsSavedWhilePreviewing.button</c>.</summary>
    public const string PreviewButton = "Preview";

    public const string SavedWhilePublishing =
        "This course is being deployed right now, and that deploy uses the settings from before this save. " +
        "Deploy again once it has finished to send what you just saved.";

    public const string PreviewAgainNothingOpen =
        "That preview has stopped since, so there is nothing to preview again. Open the section and press Preview " +
        "to see what you saved.";
}
