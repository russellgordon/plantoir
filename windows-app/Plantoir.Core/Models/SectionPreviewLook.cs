using Plantoir.Core.Catalogs;

namespace Plantoir.Core.Models;

/// <summary>
/// What one section's small preview in Course Settings shows (#986): the
/// top-left corner of its website, worked out from the settings the form holds
/// now. No page is read and nothing is built
/// (<c>shared-rules.json</c> → <c>sectionPreviewLook</c>).
/// </summary>
/// <param name="SiteTitle">At the top of the website's sidebar: "📚 ICS3U S2".</param>
/// <param name="PageTitle">The front page's title.</param>
/// <param name="Background">The scheme's LIGHT colours, in the dark theme too: it is a picture of a website.</param>
public sealed record SectionPreviewLook(string SiteTitle, string PageTitle,
                                        string Background, string Text, string Link,
                                        string HeaderFont, string BodyFont)
{
    public static SectionPreviewLook For(CourseConfiguration config, int section,
                                         IReadOnlyList<ColourScheme> schemes, CourseNameCatalog names) =>
        new("", "", "", "", "", "", "");
}
