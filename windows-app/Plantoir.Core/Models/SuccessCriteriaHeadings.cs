using System.Globalization;
using System.Text;

namespace Plantoir.Core.Models;

/// <summary>
/// The list "Success criteria headings" in Course Settings (#595): how it is
/// ordered, and what adding, renaming and removing leave in it
/// (<c>shared-rules.json</c> → <c>myProgress.settings</c>; the mac's
/// <c>SuccessCriteriaHeadings</c>).
/// </summary>
public static class SuccessCriteriaHeadings
{
    /// <summary>A heading's words as the build compares them (<c>myProgress.headings.rule</c>).</summary>
    public static string Normalised(string heading)
    {
        string words = heading.Normalize(NormalizationForm.FormC)
            .Replace('\u2018', '\'').Replace('\u2019', '\'')
            .Replace('\u201C', '"').Replace('\u201D', '"');
        words = string.Join(" ", words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        while (words.Length > 0 && Rune.DecodeLastFromUtf16(words, out Rune last, out int length) == System.Buffers.OperationStatus.Done
               && (Rune.IsPunctuation(last) || Rune.IsWhiteSpace(last)))
        {
            words = words[..^length];
        }
        return words.ToLowerInvariant();
    }

    /// <summary>As File Explorer orders names: case and accents do not separate, and numbers count as numbers.</summary>
    public static List<string> InOrder(IEnumerable<string> headings) =>
        headings.OrderBy(heading => heading, Comparer<string>.Create(Compare)).ToList();

    /// <summary>The teacher's headings once <paramref name="typed"/> is added: unchanged when it has no words, or repeats one that is there.</summary>
    public static IReadOnlyList<string> Adding(string typed, IReadOnlyList<string> headings)
    {
        string heading = typed.Trim();
        if (Normalised(heading).Length == 0 || HeadingThatRepeats(heading, headings) is not null) return headings;
        return InOrder(headings.Append(heading));
    }

    /// <summary>The teacher's headings once <paramref name="old"/> is called <paramref name="typed"/>: unchanged when that has no words, or repeats another row.</summary>
    public static IReadOnlyList<string> Renaming(string old, string typed, IReadOnlyList<string> headings)
    {
        string heading = typed.Trim();
        List<string> others = headings.Where(other => other != old).ToList();
        if (heading == old || Normalised(heading).Length == 0 || HeadingThatRepeats(heading, others) is not null) return headings;
        return InOrder(others.Append(heading));
    }

    /// <summary>
    /// The other row that has the heading typed, or null. <paramref name="old"/>
    /// is the row being renamed, null for a new one; its own name is not a repeat.
    /// </summary>
    public static string? OtherRowRepeatedBy(string typed, string? old, IReadOnlyList<string> headings)
    {
        string heading = typed.Trim();
        if (Normalised(heading).Length == 0 || heading == old) return null;
        return HeadingThatRepeats(heading, headings.Where(other => other != old));
    }

    private static string? HeadingThatRepeats(string heading, IEnumerable<string> headings)
    {
        string wanted = Normalised(heading);
        return headings.FirstOrDefault(other => Normalised(other) == wanted);
    }

    // ---- The order ---------------------------------------------------------------------

    private static int Compare(string first, string second)
    {
        CompareInfo culture = CultureInfo.CurrentCulture.CompareInfo;
        int a = 0, b = 0;
        while (a < first.Length && b < second.Length)
        {
            string one = NextPiece(first, ref a), other = NextPiece(second, ref b);
            int order = char.IsAsciiDigit(one[0]) && char.IsAsciiDigit(other[0])
                ? CompareNumbers(one, other)
                : culture.Compare(one, other, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            if (order != 0) return order;
        }
        int left = (first.Length - a).CompareTo(second.Length - b);
        if (left != 0) return left;
        // The same but for case or accents: always the same way round.
        int spelled = culture.Compare(first, second, CompareOptions.None);
        return spelled != 0 ? spelled : string.CompareOrdinal(first, second);
    }

    /// <summary>The run of digits, or of anything else, that begins at <paramref name="at"/>.</summary>
    private static string NextPiece(string text, ref int at)
    {
        int start = at;
        bool digits = char.IsAsciiDigit(text[at]);
        while (at < text.Length && char.IsAsciiDigit(text[at]) == digits) at++;
        return text[start..at];
    }

    /// <summary>By value, whatever their length: never parsed, so never too big.</summary>
    private static int CompareNumbers(string first, string second)
    {
        string one = first.TrimStart('0'), other = second.TrimStart('0');
        return one.Length != other.Length ? one.Length.CompareTo(other.Length) : string.CompareOrdinal(one, other);
    }
}
