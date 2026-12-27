using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// An archived course opened on its sections (#1002 d, ruling 79;
/// <c>shared-rules.json → referenceCourses.groups.archived</c>, <c>theCoursesRow</c>
/// and <c>theSectionsRow</c>). They come back only with their course, so their
/// rows can be selected and have no menu.
/// </summary>
public sealed partial class SidebarPane
{
    private readonly ArchivedCourseSections _archivedSections = new();

    /// <summary>The rows under an archived course: what has been read of it, never read here.</summary>
    private void ReconcileArchivedSections(SidebarRow courseRow, ArchivedItem course)
    {
        var desired = new List<SidebarRow>();
        foreach (int number in _archivedSections.Of(course))
        {
            var selection = new SidebarSelection.ArchivedSection(course.Id, number);
            desired.Add(courseRow.Children.FirstOrDefault(row => Equals(row.Selection, selection))
                ?? new SidebarRow
                {
                    Title = $"Section {number}",
                    Glyph = DocumentGlyph,
                    Selection = selection,
                    AutomationId = $"archived-{course.CourseCode}-section{number}",
                });
        }
        ApplyDesiredOrder(courseRow.Children, desired);
    }

    /// <summary>An archived course has been opened, by the teacher or by a window that comes back with it open: its sections are read and drawn.</summary>
    private async Task ReadTheSectionsOf(ArchivedItem course)
    {
        if (!await _archivedSections.ReadWhenOpened(course) || _window.IsClosed) return;
        Refresh();
    }
}
