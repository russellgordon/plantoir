using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// Whether a page names a 3D model's file as a picture is named
/// (<c>contracts/shared-rules.json</c> → <c>modelFences.embeds</c>). The
/// rules, and the patterns, are those of the build's own
/// <c>scripts/models.py</c> → <c>embeds_on_page</c>.
/// </summary>
public static class ModelEmbeds
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The kinds of file whose embed is a model's (<c>embeds.named</c>). Pinned by the contract tests.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["stl", "glb", "gltf", "3mf", "obj"];

    private static readonly Regex ObsidianForm = new(
        @"!\[\[(?<name>[^\[\]|#\n]+)(?:#[^\[\]|\n]*)?(?:\|[^\[\]|\n]*)*\]\]", RegexOptions.CultureInvariant);

    private static readonly Regex MarkdownForm = new(
        @"!\[[^\[\]\n]*\]\((?:<(?<address>[^<>\n]+)>|(?<address>[^()\s]+))\)", RegexOptions.CultureInvariant);

    private static readonly Regex PageSettings = new(
        @"\A\s*---[ \t]*\n.*?^-{3,}[ \t]*$",
        RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.Multiline);

    private static readonly Regex HtmlComment = new(@"<!--.*?-->", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Whether the page shows a model by its file's name: outside code, notes,
    /// comments, the page's settings and a table's row.
    /// </summary>
    /// <param name="text">The page, its line ends line feeds.</param>
    public static bool AreOn(string text)
    {
        if (!text.Contains("![", StringComparison.Ordinal)) return false;
        List<(int Start, int End)>? leftOut = null;
        foreach (int start in ModelsNamed(text))
        {
            leftOut ??= LeftOut(text);
            if (!IsInside(leftOut, start) && !IsInATablesRow(text, start)) return true;
        }
        return false;
    }

    /// <summary>Where each embed that names a model's file starts, wherever on the page it is.</summary>
    private static List<int> ModelsNamed(string text)
    {
        var starts = new List<int>();
        foreach (Match embed in ObsidianForm.Matches(text))
            if (IsAModel(embed.Groups["name"].Value.Trim())) starts.Add(embed.Index);
        foreach (Match embed in MarkdownForm.Matches(text))
        {
            string address = embed.Groups["address"].Value;
            if (address.Contains("://", StringComparison.Ordinal)) continue;
            if (IsAModel(Uri.UnescapeDataString(address.Split('#')[0]).Trim())) starts.Add(embed.Index);
        }
        return starts;
    }

    private static bool IsAModel(string name) =>
        Kinds.Contains(Path.GetExtension(name).TrimStart('.').ToLowerInvariant(), StringComparer.Ordinal);

    /// <summary>Code, notes, the page's settings, and the comments that start in none of them.</summary>
    private static List<(int Start, int End)> LeftOut(string text)
    {
        List<(int Start, int End)> ranges = MarkdownCode.NotALinkRanges(text);
        Match settings = PageSettings.Match(text);
        if (settings.Success) ranges.Add((settings.Index, settings.Index + settings.Length));
        var comments = new List<(int Start, int End)>();
        foreach (Match comment in HtmlComment.Matches(text))
            if (!IsInside(ranges, comment.Index)) comments.Add((comment.Index, comment.Index + comment.Length));
        ranges.AddRange(comments);
        return ranges;
    }

    private static bool IsInside(List<(int Start, int End)> ranges, int position)
    {
        foreach ((int start, int end) in ranges)
            if (start <= position && position < end) return true;
        return false;
    }

    /// <summary>A block cannot stand in a table, so the site leaves an embed there as it was typed.</summary>
    private static bool IsInATablesRow(string text, int position)
    {
        int lineStart = text.LastIndexOf('\n', position) + 1;
        return text[lineStart..position].TrimStart(' ', '\t', '>').StartsWith('|');
    }
}
