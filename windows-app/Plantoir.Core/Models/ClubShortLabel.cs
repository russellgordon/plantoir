using System.Globalization;
using System.Text;
using Plantoir.Core.Catalogs;

namespace Plantoir.Core.Models;

/// <summary>
/// How much the box for a club's short label takes: 12 characters, counted as
/// <c>scripts/setup_course.py</c> counts them when it asks for the label
/// (<c>shared-rules.json</c> → <c>clubShortLabel</c>; the mac's <c>ClubShortLabel</c>).
/// </summary>
public static class ClubShortLabel
{
    public const int Limit = 12;

    /// <summary>
    /// Whether a course is a club (<c>clubShortLabel.shownWhen.isAClub</c>): one recorded as a club,
    /// whatever its code, or one whose code is a club's.
    /// </summary>
    public static bool IsAClub(string code, bool isRecordedAsAClub, CourseNameCatalog catalog) =>
        isRecordedAsAClub || ClubCodeRule.IsClub(code, catalog);

    /// <summary>
    /// The words beside the emoji on the website, as <c>build_site.resolve_header_label</c> makes them
    /// (<c>clubShortLabel.onTheWebsite</c>): the label, for a course recorded as a club whatever
    /// its code and for any other whose code has no grade in it; else the code in capitals. A code with a
    /// grade in it is not taken for a club's: MFR--10 is a course.
    /// </summary>
    public static string ShownOnTheWebsite(string code, bool isRecordedAsAClub, string savedLabel)
    {
        string label = OneLineText.Cleaned(savedLabel).Trim();
        bool labelShows = label.Length > 0 && WebsiteShowsALabel(code, isRecordedAsAClub);
        return labelShows ? label : code.ToUpperInvariant();
    }

    /// <summary>
    /// Whether the website shows a label at all, once there is one: for a course recorded as a club, and for
    /// any other whose code has no grade in it.
    /// </summary>
    private static bool WebsiteShowsALabel(string code, bool isRecordedAsAClub) =>
        isRecordedAsAClub || SectionAdder.GradeLabel(code).Length == 0;

    /// <summary>
    /// Whether Course Settings has the box (<c>clubShortLabel.shownWhen</c>, rulings 233.6, 237.6 and 239.9):
    /// never where the website shows the code whatever is typed, as for ROBOT12 made before a club was
    /// recorded as one. Otherwise for a club, and for any other course with a saved label, which its teacher
    /// must be able to change or clear.
    /// </summary>
    public static bool HasABox(string code, bool isRecordedAsAClub, string savedLabel, CourseNameCatalog catalog) =>
        WebsiteShowsALabel(code, isRecordedAsAClub) &&
        (IsAClub(code, isRecordedAsAClub, catalog) || OneLineText.Cleaned(savedLabel).Trim().Length > 0);

    /// <summary>What Course Settings calls the box (<c>clubShortLabel.shownWhen.names</c>).</summary>
    public static string BoxName(bool onAClub) => onAClub
        ? "Short label beside emoji (clubs, ≤ 12 characters)"
        : "Short label beside emoji (≤ 12 characters)";

    /// <summary>What the box holds after an edit that would turn <paramref name="earlier"/> into <paramref name="typed"/>.</summary>
    /// <param name="afterTheCaret">
    /// What follows the caret once the edit is made: the end of
    /// <paramref name="earlier"/> the edit leaves alone. Null when it is not
    /// known, and then it is whatever both texts end in.
    /// </param>
    public static string Held(string typed, string earlier, string? afterTheCaret = null)
    {
        string wanted = OneLineText.Cleaned(typed);
        int wantedLength = Length(wanted);
        // A longer label from the course's file can still be shortened, and one letter typed over another.
        if (wantedLength <= Limit || wantedLength <= Length(earlier)) return wanted;

        bool caretIsKnown = afterTheCaret is not null && wanted.EndsWith(afterTheCaret, StringComparison.Ordinal) &&
                            earlier.EndsWith(afterTheCaret, StringComparison.Ordinal);
        string tail = caretIsKnown ? afterTheCaret! : EndingInCommon(wanted, earlier);
        string head = wanted[..^tail.Length];
        // Something added to a full box, or to a longer label with no room for any of it.
        if (Length(tail) >= Limit || Length(earlier) >= Limit && head.StartsWith(earlier[..^tail.Length], StringComparison.Ordinal)) return earlier;

        var taken = new StringBuilder();
        int length = Length(tail);
        foreach (string character in Characters(head))
        {
            length += Length(character);
            if (length > Limit) break;
            taken.Append(character);
        }
        return taken + tail;
    }

    /// <summary>Counted as Python's <c>len</c> counts: code points.</summary>
    private static int Length(string text) => text.EnumerateRunes().Count();

    /// <summary>The characters as they are shown: one made of several code points is one.</summary>
    private static List<string> Characters(string text)
    {
        var characters = new List<string>();
        TextElementEnumerator each = StringInfo.GetTextElementEnumerator(text);
        while (each.MoveNext()) characters.Add(each.GetTextElement());
        return characters;
    }

    private static string EndingInCommon(string first, string second)
    {
        List<string> ofFirst = Characters(first);
        List<string> ofSecond = Characters(second);
        string ending = "";
        while (ofFirst.Count > 0 && ofSecond.Count > 0 && ofFirst[^1] == ofSecond[^1])
        {
            ending = ofFirst[^1] + ending;
            ofFirst.RemoveAt(ofFirst.Count - 1);
            ofSecond.RemoveAt(ofSecond.Count - 1);
        }
        return ending;
    }
}
