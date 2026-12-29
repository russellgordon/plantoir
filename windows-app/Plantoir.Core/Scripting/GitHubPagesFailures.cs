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
        "Your GitHub token is not allowed to make or change this section's website",
        "This section's website belongs to the GitHub account ",
        "Your GitHub account already has a repository named ",
        "Some files are too large for GitHub Pages",
        "This website is too large for GitHub Pages",
        "GitHub is refusing more requests for now",
        "GitHub did not answer as it should",
        "GitHub did not take the website",
        "This section's website was changed while this deploy was running",
        "GitHub has the new website but could not put it up.",
        "This section's files are on GitHub, but the website could not be put up.",
        "GitHub has the new website, but had not put it up after ",
        "The earlier website Plantoir kept on this computer is no longer whole",
    };

    /// <summary>
    /// The failure's lines, one paragraph each, or null when the output holds
    /// none. A failure's other lines are set in by three spaces, and the files
    /// it lists by more: those stay with the line above them. GitHub's own
    /// answer ("Details: ...") is not among them; it is in the full output.
    /// </summary>
    public static string? Explanation(string output)
    {
        const string setIn = "   ";
        var paragraphs = new List<string>();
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
            if (line.Length > setIn.Length && line[setIn.Length] == ' ') paragraphs[^1] += "\n" + line.Trim();
            else paragraphs.Add(line.Trim());
        }
        return paragraphs.Count == 0 ? null : string.Join("\n\n", paragraphs);
    }
}
