namespace Plantoir.Core.Models;

/// <summary>
/// Whether a page holds a program students can run
/// (<c>contracts/shared-rules.json</c> → <c>codeRunnerBlocks</c>), as
/// <c>scripts/page_features.py</c> → <c>runner_for</c> reads it.
/// </summary>
public static class CodeRunnerBlocks
{
    /// <summary>The languages the website runs, by the first word of a block (<c>languages</c>).</summary>
    public static readonly IReadOnlyList<string> Languages = ["python", "swift"];

    /// <summary>
    /// What parts the words after a block's fence, the site's and the build's
    /// own set (<c>INFO_SPACE</c>): not .NET's whitespace, which has more.
    /// </summary>
    private static readonly char[] InfoSpaces =
    [
        '\t', ' ', '\u00A0', '\u1680', '\u2000', '\u2001', '\u2002', '\u2003', '\u2004', '\u2005',
        '\u2006', '\u2007', '\u2008', '\u2009', '\u200A', '\u202F', '\u205F', '\u3000',
    ];

    /// <summary>Whether a block with this <paramref name="info"/> string runs, on a page that asks for it (<c>fences.cases</c>).</summary>
    public static bool Runs(string info)
    {
        string[] words = info.Split(InfoSpaces, StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && Languages.Contains(words[0]) && words.Skip(1).Contains("run");
    }

    /// <summary>Whether the page holds a block that runs, once it asks for it (<c>fences.pageShapes</c>). One inside a second container on its line does not.</summary>
    public static bool AreOn(string text) => FigureFenceScan.Blocks(text).Any(block => !block.Nested && Runs(block.Info));
}
