using System;
using System.Collections.Generic;
using System.Text.Json;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The quiet line after a deploy to GitHub Pages, which tells every browser to
/// keep a page for ten minutes (#669, ruling 303.4:
/// <c>contracts/shared-rules.json</c>, <c>githubPages.words.tenMinutes</c>). The
/// mac's <c>GitHubPagesTenMinutes</c>.
/// </summary>
public static class GitHubPagesTenMinutes
{
    public const string Line = "A page opened just before this deploy may show its old version for up to 10 minutes.";

    /// <summary>
    /// Whether the line is said: the deploy went to GitHub Pages and put a new
    /// version in place of another. A first deploy has no old page to see.
    /// </summary>
    public static bool IsShown(IEnumerable<string> deployReplacedLines)
    {
        foreach (string line in deployReplacedLines)
        {
            if (!UndoDeployRecord.IsTheLine(line)) continue;
            try
            {
                using JsonDocument read = JsonDocument.Parse(line.Trim()[UndoDeployRecord.MarkerPrefix.Length..]);
                JsonElement said = read.RootElement;
                if (said.ValueKind != JsonValueKind.Object) continue;
                if (said.TryGetProperty("destination", out JsonElement destination) && destination.ValueKind == JsonValueKind.String
                    && destination.GetString() == UndoDeployStep.GitHubPages
                    && said.TryGetProperty("before", out JsonElement before) && before.ValueKind == JsonValueKind.String)
                    return true;
            }
            catch (JsonException) { /* Not a line this can read: nothing is said. */ }
        }
        return false;
    }
}
