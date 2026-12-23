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
    private const string StandardScheme = "quartz-standard";

    public static SectionPreviewLook For(CourseConfiguration config, int section,
                                         IReadOnlyList<ColourScheme> schemes, CourseNameCatalog names)
    {
        bool marker = config.ShowsSectionMarker(section);
        string siteTitle = config.Emoji(section) + " " + HeaderLabel(config.CourseCode, config.CustomShortName);
        if (marker) siteTitle += $" S{section}";

        // A section with no scheme, or one no list knows, is built in the standard colours.
        string chosen = config.ColourSchemeId(section);
        ColourScheme? scheme = schemes.FirstOrDefault(s => s.Id == chosen) ?? schemes.FirstOrDefault(s => s.Id == StandardScheme);
        string Colour(string key, string standard) =>
            scheme is not null && scheme.LightModeColors.TryGetValue(key, out string? found) ? found : standard;

        FontChoice fonts = config.Font(section);
        return new SectionPreviewLook(
            siteTitle,
            CourseConfiguration.ComputedSiteTitle(NameShown(config.CourseName, config.CourseCode, names), config.CourseCode,
                                                  section, config.ShowsGradeInTitle(section), marker),
            Colour("light", "#faf8f8"), Colour("dark", "#2b2b2b"), Colour("secondary", "#284b63"),
            fonts.Header, fonts.Body);
    }

    /// <summary>The course's name, or while it is empty the short title looked up for a known code, else the code itself.</summary>
    private static string NameShown(string courseName, string courseCode, CourseNameCatalog names) =>
        string.IsNullOrWhiteSpace(courseName) ? names.DefaultName(courseCode) ?? courseCode : courseName;

    /// <summary>
    /// The words beside the emoji, as <c>build_site.resolve_header_label</c>
    /// makes them: the code in capitals, or for a code with no grade in it
    /// the course's own short label when it has one.
    /// </summary>
    private static string HeaderLabel(string courseCode, string shortName)
    {
        string label = OneLineText.CourseName(shortName).Trim();
        return SectionAdder.GradeLabel(courseCode).Length == 0 && label.Length > 0 ? label : courseCode.ToUpperInvariant();
    }
}
