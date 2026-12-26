using System.Collections.Generic;

namespace Plantoir.Core.Models;

/// <summary>
/// The two ways a course's pages write their Curriculum connection (#1070):
/// listed in full under a heading, or folded into a box. Both are read for
/// good. A course has one form for all of its pages, kept in
/// <c>course_config.json</c> as <c>curriculum_connections</c>
/// (<see cref="CourseConfiguration.CurriculumConnections"/>). The mac's
/// <c>CurriculumConnectionForm</c>.
/// </summary>
public enum CurriculumConnectionForm
{
    /// <summary>Listed in full. Also what a course that has recorded nothing uses.</summary>
    Listed,

    /// <summary>Folded into a box, which a new course starts with (ruling 138).</summary>
    Folded,
}

/// <summary>
/// Shipped text in a course's form. The texts, the rule and the cases are
/// <c>contracts/shared-rules.json</c> → <c>curriculumRules.connectionForms</c>;
/// setup's <c>fold_curriculum_connections</c> is the same rule for the pages a
/// new course starts with.
/// </summary>
public static class CurriculumConnectionForms
{
    /// <summary>The heading that opens a connection listed in full.</summary>
    public const string Heading = "## Curriculum connection";

    /// <summary>The line that opens a connection folded into a box.</summary>
    public const string BoxTitle = "> [!INFO]- Curriculum connection";

    /// <summary>The form <c>curriculum_connections</c> names: absent (""), or a value this app does not know, is listed in full.</summary>
    internal static CurriculumConnectionForm Named(string stored) =>
        stored == "folded" ? CurriculumConnectionForm.Folded : CurriculumConnectionForm.Listed;

    /// <summary>
    /// A page Plantoir ships, with each marked Curriculum connection in
    /// <paramref name="form"/>. Shipped pages are kept listed in full, so
    /// listed is the page as it is. Only for text that still has its markers,
    /// which say where a connection ends; a teacher's own page has none.
    /// </summary>
    public static string AppliedToAShippedPage(this CurriculumConnectionForm form, string text) =>
        form == CurriculumConnectionForm.Folded ? FoldingMarkedConnections(text) : text;

    /// <summary>
    /// Setup's <c>fold_curriculum_connections</c>, line for line: each marked
    /// block that opens with the connection's heading becomes the box, inside
    /// the same markers. A marked block that opens with anything else has one
    /// form only and stays as it is, and so does one with no end marker.
    /// </summary>
    private static string FoldingMarkedConnections(string text)
    {
        string[] lines = text.Split('\n');
        var result = new List<string>();
        int index = 0;
        while (index < lines.Length)
        {
            string line = lines[index];
            result.Add(line);
            index++;
            if (line.Trim() != FolderScaffold.CurriculumBlockStart) continue;

            int end = index;
            while (end < lines.Length && lines[end].Trim() != FolderScaffold.CurriculumBlockEnd) end++;
            if (end == lines.Length || lines[index].Trim() != Heading) continue;

            // What is under the heading, without the empty lines around it.
            int first = index + 1, last = end - 1;
            while (first <= last && lines[first].Trim().Length == 0) first++;
            while (last >= first && lines[last].Trim().Length == 0) last--;
            result.Add(BoxTitle);
            result.Add(">");
            for (int held = first; held <= last; held++) result.Add(("> " + lines[held]).TrimEnd());
            index = end;
        }
        return string.Join("\n", result);
    }
}
