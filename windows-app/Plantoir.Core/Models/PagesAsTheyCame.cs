using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// Which pages of a course are still as Plantoir wrote them (#1194):
/// <c>contracts/file-formats.json</c> → <c>pagesAsTheyCame</c>, the Windows
/// reading of <c>scripts/pages_as_they_came.py</c>. The record is a set of
/// digests in the course's own folder; it names no page and holds no word of one.
/// </summary>
public static class PagesAsTheyCame
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The settings a tip can be about, in the order they are hashed (<c>settingsThatCount</c>).</summary>
    public static readonly IReadOnlyList<string> SettingsThatCount = ["printable", "codeRunner"];

    /// <summary>UTF-8 that refuses what is not UTF-8, and leaves a byte-order mark where it is.</summary>
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Where the record of the course in <paramref name="courseFolder"/> is.</summary>
    public static string RecordPath(string courseFolder) => Path.Combine(courseFolder, ".internal", "pages-as-they-came.json");

    /// <summary>
    /// A page's text from its bytes: one byte-order mark dropped and every line
    /// end a line feed, both on the BYTES. Null for a page that is not UTF-8.
    /// </summary>
    internal static string? TextOf(byte[] page)
    {
        int at = page.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        var settled = new byte[page.Length - at];
        int length = 0;
        for (; at < page.Length; at++)
        {
            byte one = page[at];
            if (one == (byte)'\r')
            {
                one = (byte)'\n';
                if (at + 1 < page.Length && page[at + 1] == (byte)'\n') at++;
            }
            settled[length++] = one;
        }
        try { return Strict.GetString(settled, 0, length); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>The digest of a page's bytes, in lower-case hexadecimal; null for a page that is not UTF-8.</summary>
    public static string? DigestOf(byte[] page) => TextOf(page) is { } text ? DigestOfText(text) : null;

    /// <summary>The digest of a page, from its text as <see cref="TextOf"/> reads it.</summary>
    private static string DigestOfText(string text)
    {
        var hashed = new StringBuilder();
        foreach (string name in SettingsThatCount)
            if (IsOn(name, text)) hashed.Append(name).Append(": true\n");
        hashed.Append('\n').Append(TextBelowTheSettings(text).Trim('\n'));
        return Convert.ToHexString(SHA256.HashData(Strict.GetBytes(hashed.ToString()))).ToLowerInvariant();
    }

    /// <summary>
    /// Whether a page is as it came, by a record's <paramref name="digests"/>:
    /// as it is, or with its curriculum connections in another form
    /// (<c>eitherForm</c>), since the change of a whole course's form writes no
    /// digest. The last is a page that came folded with a <c>%%</c> note under
    /// its box: listing it in full marks no end there, and folding again takes
    /// the note in.
    /// </summary>
    public static bool IsAsItCame(byte[] page, IReadOnlySet<string> digests)
    {
        if (digests.Count == 0 || TextOf(page) is not { } text) return false;
        return digests.Contains(DigestOfText(text))
               || digests.Contains(DigestOfText(CurriculumConnectionForm.Listed.AppliedToATeachersPage(text)))
               || digests.Contains(DigestOfText(CurriculumConnectionForm.Folded.AppliedToATeachersPage(text)))
               || digests.Contains(DigestOfText(CurriculumConnectionForms.FoldedWithHiddenNotesLeftOut(
                   CurriculumConnectionForm.Listed.AppliedToATeachersPage(text))));
    }

    /// <summary>
    /// Whether the page's settings turn <paramref name="name"/> on, as
    /// <c>pageOptIns</c> reads it: one of YAML's spellings of yes, without
    /// quotes. The last line that names it wins, as in the build.
    /// </summary>
    /// <param name="text">The page as <see cref="TextOf"/> reads it.</param>
    internal static bool IsOn(string name, string text)
    {
        if (PageVisibilityReader.FenceIndices(text) is not { } fences) return false;
        string[] settings = text.Split('\n')[(fences.Open + 1)..fences.Close];
        return PageVisibilityReader.LastTopLevelEntry(name, settings) is { } entry
               && PageVisibilityReader.ReadScalar(entry.Value, entry.NextLine) is { WasQuoted: false } scalar
               && PageVisibilityReader.IsYamlTrue(scalar.Value);
    }

    /// <summary>The text below the page's settings; the whole page when it has none, or they never close.</summary>
    private static string TextBelowTheSettings(string text)
    {
        if (PageVisibilityReader.FenceIndices(text) is not { } fences) return text;
        return string.Join('\n', text.Split('\n')[(fences.Close + 1)..]);
    }

    /// <summary>The digests a record holds. No record, or one that cannot be made sense of, holds none.</summary>
    public static IReadOnlySet<string> DigestsIn(byte[]? record)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (record is null) return found;
        try
        {
            using JsonDocument whole = JsonDocument.Parse(record);
            if (whole.RootElement.ValueKind != JsonValueKind.Object
                || !whole.RootElement.TryGetProperty("digests", out JsonElement digests)
                || digests.ValueKind != JsonValueKind.Array) return found;
            foreach (JsonElement entry in digests.EnumerateArray())
                if (entry.ValueKind == JsonValueKind.String && entry.GetString() is { } digest && IsADigest(digest)) found.Add(digest);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            found.Clear();
        }
        return found;
    }

    private static bool IsADigest(string text) => text.Length == 64 && text.All(char.IsAsciiHexDigitLower);

    /// <summary>The record's bytes for <paramref name="digests"/>, in its one spelling: sorted, one to a line.</summary>
    internal static byte[] RecordOf(IEnumerable<string> digests)
    {
        IEnumerable<string> lines = digests.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(digest => $"    \"{digest}\"");
        return Strict.GetBytes("{\n  \"digests\": [\n" + string.Join(",\n", lines) + "\n  ]\n}\n");
    }

    /// <summary>
    /// The record's bytes once <paramref name="added"/> is in it;
    /// <paramref name="record"/> itself when it holds them all already.
    /// Nothing is ever taken out.
    /// </summary>
    internal static byte[]? Adding(IReadOnlyCollection<string> added, byte[]? record)
    {
        IReadOnlySet<string> known = DigestsIn(record);
        return added.All(known.Contains) ? record : RecordOf(known.Union(added));
    }
}
