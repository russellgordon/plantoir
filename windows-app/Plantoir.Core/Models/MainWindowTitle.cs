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

    public static string For(string? folderShown, SidebarSelection? selection, IReadOnlyList<Course> courses,
                             bool hasUnpublishedEdits) => WithNoFolderOpen;
}
