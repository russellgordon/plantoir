using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Scripting;

/// <summary>
/// A build that stopped because a page uses something this computer has not
/// downloaded and could not download now (a sound, #679; a science simulation,
/// #936), read from what the build printed (<c>shared-rules.json</c> →
/// <c>keptDownloads.stop.explainedRule</c>). LIFTED, never reworded.
/// </summary>
public static class KeptDownloadsStops
{
    /// <summary>The words every such stop's first line carries, whatever the reason: <c>markerWords</c> and <c>markerWordsAlso</c>.</summary>
    public static readonly IReadOnlyList<string> Markers = new[] { "was not built, because ", "that its pages use" };

    /// <summary>How the build separates a row's two cells (<c>keptDownloads.stop.row</c>).</summary>
    public const string CellMark = " | ";

    /// <summary>
    /// The stop in the output, or null when it holds none: the first line
    /// lifted, then the likely cause and what to do, from the lines set in by
    /// three spaces, then the table, from the lines set in by six.
    /// </summary>
    public static KeptDownloadsStop? Read(string output)
    {
        const string setIn = "   ";
        const string setInFurther = "      ";
        var paragraphs = new List<string>();
        var headings = new List<string>();
        var rows = new List<IReadOnlyList<string>>();
        string notListed = "";
        foreach (string line in output.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (paragraphs.Count == 0)
            {
                if (Markers.All(marker => line.Contains(marker, StringComparison.Ordinal))) paragraphs.Add(FailureExplainer.LiftedLine(line));
                continue;
            }
            string words = line.Trim();
            if (!line.StartsWith(setIn, StringComparison.Ordinal) || words.Length == 0) break;
            if (!line.StartsWith(setInFurther, StringComparison.Ordinal))
            {
                paragraphs.Add(words);
                continue;
            }
            int mark = words.IndexOf(CellMark, StringComparison.Ordinal);
            if (mark < 0) notListed = words;
            else if (headings.Count == 0) headings.AddRange([words[..mark], words[(mark + CellMark.Length)..]]);
            else rows.Add([words[..mark], words[(mark + CellMark.Length)..]]);
        }
        return paragraphs.Count == 0 ? null : new KeptDownloadsStop(paragraphs, headings, rows, notListed);
    }
}

/// <summary>
/// Such a stop in the parts the window shows (ruling 325): short paragraphs,
/// then a table of what is missing and the page that uses it.
/// </summary>
/// <param name="Paragraphs">What went wrong, the likely cause when there is one, and what to do.</param>
/// <param name="Headings">The table's two headings, "Sound" and "Page"; none when the build could not say what is missing.</param>
/// <param name="Rows">What is missing, each with a page that uses it: the rows of a table (ruling 190).</param>
/// <param name="RowsNotListed">The line under a table cut short, "and 3 more"; empty when it is whole.</param>
public sealed record KeptDownloadsStop(IReadOnlyList<string> Paragraphs, IReadOnlyList<string> Headings,
                                       IReadOnlyList<IReadOnlyList<string>> Rows, string RowsNotListed)
{
    /// <summary>Everything, for a place that shows only text.</summary>
    public string Text
    {
        get
        {
            var blocks = new List<string>(Paragraphs);
            if (Rows.Count > 0)
            {
                var lines = new List<string> { string.Join(KeptDownloadsStops.CellMark, Headings) };
                lines.AddRange(Rows.Select(row => string.Join(KeptDownloadsStops.CellMark, row)));
                if (RowsNotListed.Length > 0) lines.Add(RowsNotListed);
                blocks.Add(string.Join("\n", lines));
            }
            return string.Join("\n\n", blocks);
        }
    }
}
