using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>An open window, as an Undo's result is shown in it: its folder, its courses, its selection.</summary>
public interface IWindowShowingAnUndo
{
    /// <summary>The working folder the window shows, or null for none.</summary>
    string? WorkingFolder { get; }

    /// <summary>The window's courses, as last read.</summary>
    IReadOnlyList<Course> Courses { get; }

    /// <summary>What the window's sidebar has selected.</summary>
    SidebarSelection? Selection { get; set; }

    /// <summary>Reads the courses again, keeping each course with unsaved Course Settings edits as the same object, re-based on its file.</summary>
    void ReadTheCoursesAgainKeepingUnsavedEdits();

    /// <summary>A removal's band taken away or shown again in this window (Round 43 number 67).</summary>
    /// <param name="shownCode">The code the teacher reads for the course.</param>
    void MoveTheRemovalBanner(RemovalBannerMove move, string shownCode);

    /// <summary>Tells the window the result was shown, so a page that reads its files itself reads them again.</summary>
    void TellTheUndoResultWasShown();
}

/// <summary>
/// #949 E4 (the mac's <c>WorkspaceModel.showTheResult(ofStepInFolderAt:course:section:chosenIn:in:)</c>,
/// M4, Round 26): after Edit ▸ Undo or Redo moved a step, every open window
/// on the step's working folder shows the result at once.
/// </summary>
public static class UndoResultShown
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Every window whose folder is <paramref name="folder"/>
    /// (<see cref="WorkingFolder.Comparer"/>) reads its courses again and is
    /// told; the step's course (its section, when the course still has it) is
    /// selected only in <paramref name="chosen"/>; a selection that names a
    /// course or section now gone names nothing. No window is brought
    /// forward, and the preview is not rebuilt: "Refresh can happen
    /// manually" (Russell, Round 26). A window on another folder is not
    /// touched. One refresh for every kind of step.
    /// </summary>
    /// <param name="banners">What the step does to a removal's bands, in every one of those windows; null or none for nothing.</param>
    public static void ShowTheResult(string? folder, string? course, int? section,
                                     IWindowShowingAnUndo? chosen, IEnumerable<IWindowShowingAnUndo> windows,
                                     IReadOnlyList<RemovalBannerMove>? banners = null)
    {
        if (folder is null) return;
        foreach (IWindowShowingAnUndo window in windows.ToList())
        {
            if (window.WorkingFolder is not { } shown || !WorkingFolder.Comparer.Equals(shown, folder)) continue;
            foreach (RemovalBannerMove banner in banners ?? [])
            {
                // Named before the courses are read again: a Redo has taken the course out.
                Course? removed = window.Courses.FirstOrDefault(c => c.Code == banner.Removal.CourseCode);
                window.MoveTheRemovalBanner(banner, removed is null ? banner.Removal.CourseCode : ReferenceCourse.ShownCode(removed));
            }
            window.ReadTheCoursesAgainKeepingUnsavedEdits();
            Course? stepsCourse = ReferenceEquals(window, chosen) && course is not null
                ? window.Courses.FirstOrDefault(c => string.Equals(c.Code, course, StringComparison.OrdinalIgnoreCase))
                : null;
            if (stepsCourse is not null)
            {
                window.Selection = section is { } number && stepsCourse.SectionNumbers.Contains(number)
                    ? new SidebarSelection.SectionItem(stepsCourse.Code, number)
                    : new SidebarSelection.CourseItem(stepsCourse.Code);
            }
            else if (!IsListed(window.Selection, window.Courses))
            {
                window.Selection = null;
            }
            // Told last, so the page it reads again is the one now selected.
            window.TellTheUndoResultWasShown();
        }
    }

    /// <summary>Whether a selection names a course, or a section of a course, still listed; any other selection counts as listed.</summary>
    public static bool IsListed(SidebarSelection? selection, IReadOnlyList<Course> courses) => selection switch
    {
        SidebarSelection.CourseItem(var code) => courses.Any(c => c.Code == code),
        SidebarSelection.SectionItem(var code, var number) => courses.Any(c => c.Code == code && c.SectionNumbers.Contains(number)),
        _ => true,
    };
}
