using System;
using System.Collections.Generic;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// What Copy a Page says above Cancel and Copy when a full disk stopped the
/// copy (<c>copyingAPageBetweenCourses.whenTheDiskIsFull</c>, ruling 222.1; the
/// mac's <c>CopyStoppedByAFullDisk</c>): a line for each page not copied, and
/// last the one sentence that says the disk is full and what to do.
/// </summary>
/// <param name="Rows">Every line but the last, a row of the table each. Empty when one page was being copied: then there is no table.</param>
/// <param name="Sentence">The last line, which stands under the table, always in sight.</param>
public sealed record CopyStoppedByAFullDisk(IReadOnlyList<string> Rows, string Sentence)
{
    // ---- The table's size ------------------------------------------------------

    /// <summary>The rows shown before the table scrolls (<c>rowsBeforeItScrolls</c>).</summary>
    public const int RowsBeforeItScrolls = 4;

    /// <summary>The most the checklist above it is tall while it shows, as the mac's 380 becomes 200.</summary>
    public const double ChecklistMostTall = 200;

    /// <summary>The height of the table's rows, its heading not counted.</summary>
    public static double RowsHeight(int rows) => Math.Min(rows, RowsBeforeItScrolls) * PlanTableLayout.RowPitch;

    // ---- What a copy did ---------------------------------------------------------

    /// <summary>
    /// What <paramref name="outcome"/> is said as; null when a full disk did
    /// not stop it. The checklist is still on the dialog, so a page it says is
    /// left out is not said again; nor is a picture, for no page was copied that would show it.
    /// </summary>
    /// <param name="leftOutOnTheChecklist">What the checklist on the dialog says is left out; empty when there is none.</param>
    /// <param name="noun">What the course copied FROM calls a class.</param>
    /// <param name="intoCourse">The destination's folder name.</param>
    public static CopyStoppedByAFullDisk? Of(CoursePageCopy.Outcome outcome, IReadOnlyList<CoursePageCopy.Skip> leftOutOnTheChecklist,
                                             ClassNoun noun, string intoCourse)
    {
        if (!outcome.WasStoppedByAFullDisk) return null;
        var notYetSaid = new List<CoursePageCopy.Skip>();
        foreach (CoursePageCopy.Skip skip in outcome.Skipped)
        {
            bool isOnTheChecklist = false;
            foreach (CoursePageCopy.Skip leftOut in leftOutOnTheChecklist)
                if (leftOut == skip) isOnTheChecklist = true;
            if (!isOnTheChecklist && skip.Reason != "aPictureCouldNotBeCopied") notYetSaid.Add(skip);
        }
        List<string> lines = CopyPageWording.SkipLines(notYetSaid, outcome, noun, intoCourse);
        return new CopyStoppedByAFullDisk(lines.GetRange(0, lines.Count - 1), lines[^1]);
    }
}
