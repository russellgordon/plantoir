using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Assist;

/// <summary>
/// Answers the two computers said in different words, or typed twice, now one
/// entry each in <c>assist-wording.json</c> (#1001): the six pairs of ruling
/// 304.9, what publishing and hiding pages says (ruling 304.11), and the lines
/// of Restore Section. The Mac's are <c>AssistWordingOneEntry.swift</c>.
/// </summary>
public static partial class AssistWording
{
    // ---- The six pairs (ruling 304.9) ----------

    /// <summary><paramref name="sections"/> are the ones there are, in order. "It has Section 1." for one.</summary>
    public static string NoSuchSection(string course, int section, IReadOnlyList<int> sections)
    {
        string refusal = $"{course} has no Section {section}.";
        if (sections.Count == 0) return refusal;
        string word = sections.Count == 1 ? "Section" : "Sections";
        return $"{refusal} It has {word} {ListedWithAnd(sections.Select(number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList())}.";
    }

    public static string AlreadyPointsAt(string page, IReadOnlyList<string> codes) =>
        $"Nothing to add — “{page}” already points at {ListedWithAnd(codes)}.";

    /// <summary>Under a plan that adds others.</summary>
    public static string ExpectationsAlreadyThere(IReadOnlyList<string> codes) =>
        $"Already there, left alone: {ListedWithAnd(codes)}.";

    public static string AddedExpectations(IReadOnlyList<string> codes, string page) =>
        $"Added {codes.Count} curriculum {(codes.Count == 1 ? "expectation" : "expectations")} to “{page}”: {ListedWithAnd(codes)}.";

    /// <summary><paramref name="place"/> is "Unit 4 of ICS3U Section 1". One page has one date.</summary>
    public static string CreatedClassPages(int count, string place, string first, string last) =>
        count == 1
            ? $"Created 1 class page in {place}, dated {first}."
            : $"Created {count} class pages in {place}, dated {first} to {last}.";

    // ---- What publishing and hiding pages says (ruling 304.11) ----------

    /// <summary>Over the table of the pages, and in the Section menu's answer.</summary>
    public static string PagesArePublished(int count) =>
        $"Published {count} {(count == 1 ? "page" : "pages")}.";

    /// <summary>The one page, named: no table.</summary>
    public static string PublishedThePage(string page) => $"Published “{page}”.";

    public static string ThePageIsNowHidden(string page) => $"“{page}” is now hidden.";

    // ---- Restore Section ----------

    public const string SectionRestoreNothingToPutBack =
        "This conversation hasn't changed anything yet, so there is nothing to put back.";

    public const string SectionRestoreNoWorkingFolder =
        "Plantoir cannot find the working folder these courses live in.";

    public static string SectionRestoreBannerTitle(string section) =>
        $"This conversation has changed Section {section}.";

    public const string SectionRestoreBannerDetail =
        "A copy from before it started is saved.";

    public static string SectionRestoreDone(string course, string section) =>
        $"Put {course} Section {section} back to how it was when this conversation started. Nothing in your " +
        "other sections was touched. Ask me to rebuild the preview to see it.";

    public const string SectionRestoreEditUndoTakesItBack =
        "To take this back, choose Edit > Undo.";

    // ---- The one-item forms ----------

    // The contract samples a counted sentence twice, and names the one that
    // counts one; ContractTests walks the keys by member name.
    public static string NoSuchSectionNamingOne(string course, int section, int onlySection) =>
        NoSuchSection(course, section, [onlySection]);

    public static string AddedExpectationsNamingOne(string code, string page) => AddedExpectations([code], page);

    public static string CreatedClassPagesNamingOne(string place, string date) => CreatedClassPages(1, place, date, date);

    public static string PagesArePublishedNamingOne() => PagesArePublished(1);

    // ---- A list as it is said ----------

    /// <summary>"A1.1", "A1.1 and A2.2", "A1.1, A2.2 and A3.1".</summary>
    private static string ListedWithAnd(IReadOnlyList<string> items) =>
        items.Count == 0 ? "nothing"
        : items.Count == 1 ? items[0]
        : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
}
