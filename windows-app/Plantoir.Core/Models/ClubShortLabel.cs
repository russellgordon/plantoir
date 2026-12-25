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
    /// Whether a course has the box at all (<c>clubShortLabel.shownWhen</c>, ruling 233.6): one recorded
    /// as a club, whatever its code; one whose code is a club's; and one whose code is too short to judge
    /// and that has a label saved, which its teacher must be able to change or clear.
    /// </summary>
    public static bool HasABox(string code, bool isRecordedAsAClub, string savedLabel, CourseNameCatalog catalog) =>
        isRecordedAsAClub || ClubCodeRule.IsClub(code, catalog) ||
        OneLineText.Cleaned(savedLabel).Trim().Length > 0 && ClubCodeRule.CannotJudge(code, catalog);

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
