namespace Plantoir.Core.Models;

/// <summary>
/// What the sidebar selects once New Course has made something (#1165, ruling
/// 211.13; <c>contracts/course-management.json</c> → <c>afterCreateCourse</c>;
/// the mac's <c>WorkspaceModel.showNewCourse</c>). The sidebar opens the
/// groups the selected row sits in, so a selected section opens its course.
/// </summary>
public static class AfterCreateCourse
{
    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// The first of the course's sections, which is Section 1 when it has one;
    /// the course itself when it is kept for reference. Null when the course
    /// is not in the list.
    /// </summary>
    public static SidebarSelection? Selects(string madeCode, IReadOnlyList<Course> courses)
    {
        foreach (Course course in courses)
        {
            if (course.Code != madeCode) continue;
            return Selects(course.Code, course.SectionNumbers, ReferenceCourse.IsKeptForReference(course));
        }
        return null;
    }

    internal static SidebarSelection Selects(string code, IReadOnlyList<int> sections, bool keptForReference)
    {
        if (keptForReference || sections.Count == 0) return new SidebarSelection.CourseItem(code);
        int first = sections[0];
        foreach (int section in sections)
        {
            if (section < first) first = section;
        }
        return new SidebarSelection.SectionItem(code, first);
    }
}
