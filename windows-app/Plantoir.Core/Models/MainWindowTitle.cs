namespace Plantoir.Core.Models;

/// <summary>
/// What the main window's title bar says (#996): the section as a teacher says
/// it, a course's code, or the working folder's name when neither is selected.
/// <c>contracts/app-rules.json</c> → <c>publishedFreshness.windowTitle</c>.
/// The title bar only: a sentence that names a section keeps "ICS3U-S1".
/// </summary>
public static class MainWindowTitle
{
    /// <summary>With no working folder open: the app's own name.</summary>
    public const string WithNoFolderOpen = "Plantoir";

    /// <param name="folderShown">The working folder's name as File Explorer shows it; null with no folder open.</param>
    /// <param name="hasUnpublishedEdits">Of the selected section; it says nothing about any other selection.</param>
    public static string For(string? folderShown, SidebarSelection? selection, IReadOnlyList<Course> courses,
                             bool hasUnpublishedEdits)
    {
        if (folderShown is null) return WithNoFolderOpen;
        return selection switch
        {
            SidebarSelection.SectionItem(var code, var number) when Named(code, courses) is { } course =>
                SectionPublishState.WindowTitle($"{ReferenceCourse.ShownCode(course)} Section {number}", hasUnpublishedEdits),
            SidebarSelection.CourseItem(var code) when Named(code, courses) is { } course => ReferenceCourse.ShownCode(course),
            // Nothing, an archive, a backup, or a course that is gone.
            _ => folderShown,
        };
    }

    private static Course? Named(string code, IReadOnlyList<Course> courses) =>
        courses.FirstOrDefault(course => course.Code == code);
}
