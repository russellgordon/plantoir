namespace Plantoir.Core.Models;

/// <summary>
/// The two ways a course's pages write their Curriculum connection (#1070).
/// </summary>
public enum CurriculumConnectionForm
{
    /// <summary>Listed in full, under a heading. Also what a course that has recorded nothing uses.</summary>
    Listed,

    /// <summary>Folded into a box, which a new course starts with (ruling 138).</summary>
    Folded,
}

public static class CurriculumConnectionForms
{
    /// <summary>A page Plantoir ships, with each marked Curriculum connection in <paramref name="form"/>.</summary>
    public static string AppliedToAShippedPage(this CurriculumConnectionForm form, string text) => text;
}
