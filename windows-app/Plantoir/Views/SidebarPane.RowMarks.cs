using System;
using System.Collections.Generic;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>The one mark on each section's row, and the ring on a course's whose sections are folded away (#1089).</summary>
public sealed partial class SidebarPane
{
    /// <summary>What other programs hold in this window's folder, as last read for the rows. Used on the window's own thread only.</summary>
    private IReadOnlyList<WorkLease.Other> _heldElsewhere = Array.Empty<WorkLease.Other>();

    private void ReadWhatOthersHold() =>
        _heldElsewhere = Workspace.WorkspacePath is { } folder ? SectionRowFactsReader.Elsewhere(folder) : Array.Empty<WorkLease.Other>();

    private SectionRowFacts WhatIsHappeningTo(Course course, int section) =>
        Workspace.WorkspacePath is { } folder
            ? SectionRowFactsReader.WithItsDeploy(folder, course.Code, course.DirectoryPath, section, _heldElsewhere, SectionVisits.Shared,
                                                   ReferenceCourse.IsKeptForReference(course))
            : SectionRowFacts.Nothing;

    /// <summary>
    /// Every row's work and deploy are read again and its mark worked out from
    /// them, without rebuilding the tree. Called on the window's own thread.
    /// </summary>
    public void RefreshRowMarks()
    {
        ReadWhatOthersHold();
        var courses = new Dictionary<string, Course>(StringComparer.OrdinalIgnoreCase);
        foreach (Course course in Workspace.Courses) courses[course.Code] = course;

        void Walk(IEnumerable<SidebarRow> rows)
        {
            foreach (SidebarRow row in rows)
            {
                if (row.SectionNumber > 0 && courses.TryGetValue(row.CourseCode, out Course? course))
                    row.Happening = WhatIsHappeningTo(course, row.SectionNumber);
                Walk(row.Children);
                RefreshSectionsWork(row);
            }
        }
        Walk(_roots);
    }

    /// <summary>Windows' own Animation effects were turned on or off: every ring turns or stands still at once.</summary>
    public void RefreshRings()
    {
        static void Walk(IEnumerable<SidebarRow> rows)
        {
            foreach (SidebarRow row in rows)
            {
                row.RaiseTheRing();
                Walk(row.Children);
            }
        }
        Walk(_roots);
    }

    /// <summary>A course's row: the whole course's own work first, or its folded sections'. Any other row is left alone.</summary>
    private void RefreshSectionsWork(SidebarRow row)
    {
        if (row.Selection is not SidebarSelection.CourseItem(var code)) return;
        string folder = Workspace.WorkspacePath ?? "";
        bool isKeptForReference = _coursesGroup is null || !_coursesGroup.Children.Contains(row);
        string? itsOwn = isKeptForReference ? null : CourseActivity.WorkUnderWay(folder, code, IsZipping(folder, code));
        row.WorkUnderWay = itsOwn ?? SectionsWork(row);
    }

    /// <summary>What a section folded away under a course's row is busy with, or null (<c>sidebarRowMarks.courseRow</c>).</summary>
    private static string? SectionsWork(SidebarRow courseRow)
    {
        var marks = new List<SectionRowMark>();
        foreach (SidebarRow section in courseRow.Children) marks.Add(section.Mark);
        string words = SectionRowMarkWording.Work(SectionRowMarks.ForTheCourse(!courseRow.IsExpanded, marks));
        return words.Length > 0 ? words : null;
    }
}
