using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Scripting;

/// <summary>
/// A deploy to GitHub Pages that could not be done, said in the words
/// <c>scripts/deploy.py</c> prints (#669: <c>contracts/shared-rules.json</c>,
/// <c>githubPages.failures</c>): what went wrong, the likely cause, what to do.
/// LIFTED, never reworded.
/// </summary>
public static class GitHubPagesFailures
{
    /// <summary>A part of each failure's first line that no other run prints, without what is filled in.</summary>
    public static readonly IReadOnlyList<string> FirstLines = new[]
    {
        "No GitHub token was given to this deploy",
        "GitHub did not accept your token, so nothing was deployed.",
        "Your GitHub token is not allowed to make or change this section",
        "This section’s website belongs to the GitHub account ",
        "Your GitHub account already has a repository named ",
        "Some files are too large for GitHub Pages",
        "This website is too large for GitHub Pages",
        "GitHub is refusing more requests for now",
        "GitHub did not answer",
        "GitHub did not take the website",
        "This section’s website was changed while this deploy was running",
        "GitHub has the new website but could not put it up.",
        "This section’s files are on GitHub, but the website could not be put up.",
        "GitHub has the new website, but had not put it up after ",
        "The earlier website Plantoir kept on this computer is no longer whole",
        "No other name was chosen, so nothing was deployed.",
    };

    /// <summary>How deploy.py writes a file that is too large and its size.</summary>
    private const string SizeMark = " — ";

    /// <summary>The failure as text alone, or null when the output holds none.</summary>
    public static string? Explanation(string output) => Read(output)?.Text;

    /// <summary>
    /// The failure in the output, or null when it holds none. Its other lines
    /// are set in by three spaces, and the files it lists by more. GitHub's own
    /// answer ("Details: ...") is not among them; it is in the full output.
    /// </summary>
    public static GitHubPagesFailure? Read(string output)
    {
        const string setIn = "   ";
        var paragraphs = new List<string>();
        var files = new List<IReadOnlyList<string>>();
        string notListed = "";
        var afterTheFiles = new List<string>();
        foreach (string line in output.Replace("\r", "").Split('\n'))
        {
            if (paragraphs.Count == 0)
            {
                if (!FirstLines.Any(first => line.Contains(first, StringComparison.Ordinal))) continue;
                int start = 0;
                while (start < line.Length && !char.IsAsciiLetterOrDigit(line[start])) start++;
                paragraphs.Add(line[start..].Trim());
                continue;
            }
            if (!line.StartsWith(setIn, StringComparison.Ordinal) || line.Trim().Length == 0) break;
            string words = line.Trim();
            if (line[setIn.Length] == ' ')
            {
                int mark = words.LastIndexOf(SizeMark, StringComparison.Ordinal);
                if (mark < 0) notListed = words;
                else files.Add([words[..mark], words[(mark + SizeMark.Length)..]]);
                continue;
            }
            // deploy.py's line is for both computers; the teacher reads "This PC" (ruling 304.5).
            words = words.Replace("This computer may be offline", $"This {Models.MachineWord.Name} may be offline", StringComparison.Ordinal);
            (files.Count == 0 ? paragraphs : afterTheFiles).Add(words);
        }
        return paragraphs.Count == 0 ? null : new GitHubPagesFailure(paragraphs, files, notListed, afterTheFiles);
    }
}

/// <summary>
/// Why a deploy to GitHub Pages stopped, in the parts the window shows (#669,
/// ruling 304.5): short paragraphs, and the files that are too large between them.
/// </summary>
/// <param name="Paragraphs">What went wrong, then the paragraphs before any list of files.</param>
/// <param name="Files">The files that are too large, each its name and its size: the rows of a table (ruling 190).</param>
/// <param name="FilesNotListed">The last line of a list cut short, "…and 3 more."; empty when it is whole.</param>
/// <param name="ParagraphsAfterTheFiles">What to do, after the files; empty when there are none.</param>
public sealed record GitHubPagesFailure(IReadOnlyList<string> Paragraphs, IReadOnlyList<IReadOnlyList<string>> Files,
                                        string FilesNotListed, IReadOnlyList<string> ParagraphsAfterTheFiles)
{
    /// <summary>Everything, for a place that shows only text.</summary>
    public string Text
    {
        get
        {
            var blocks = new List<string>(Paragraphs);
            var lines = Files.Select(file => string.Join(" — ", file)).ToList();
            if (FilesNotListed.Length > 0) lines.Add(FilesNotListed);
            if (lines.Count > 0) blocks.Add(string.Join("\n", lines));
            blocks.AddRange(ParagraphsAfterTheFiles);
            return string.Join("\n\n", blocks);
        }
    }
}
