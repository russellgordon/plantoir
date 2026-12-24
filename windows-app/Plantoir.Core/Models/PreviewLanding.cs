using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace Plantoir.Core.Models;

/// <summary>
/// When a preview may be opened (#1011): on the website builder's own line
/// saying the site has landed, and never on a guess. The Windows half of the
/// mac's <c>PreviewLanding</c>.
///
/// <para><c>scripts/build_site.py</c> prints the line once in a preview, when
/// the site has been built, checked and copied to the section's built folder
/// and its server answers. The rule and its cases are
/// <c>app-rules.json → previewPorts.theSiteHasLanded</c>.</para>
/// </summary>
public static class PreviewLanding
{
    /// <summary>What the line starts with. Its rest names the course and the section.</summary>
    public const string Marker = "PLANTOIR_SITE_LANDED:";

    public enum Step
    {
        /// <summary>The site has landed: ask its address.</summary>
        AskForTheSite,
        /// <summary>The line never came, from an older launcher or a site that never landed: ask the address once.</summary>
        AskWithoutTheLine,
        /// <summary>Wait for the run to change, or for the quiet bound.</summary>
        Wait,
        /// <summary>The run is over: open nothing.</summary>
        LeaveIt,
    }

    /// <summary>What the wait does next.</summary>
    /// <param name="launched">This run has said its server is launching.</param>
    /// <param name="landed">It has said its site has landed.</param>
    /// <param name="runIsOver">It ended, or the teacher pressed Stop.</param>
    /// <param name="secondsOfSilence">How long it has said nothing since its server started; null before that.</param>
    public static Step NextStep(bool launched, bool landed, bool runIsOver, int? secondsOfSilence)
    {
        if (runIsOver) return Step.LeaveIt;
        if (!launched) return Step.Wait;
        if (landed) return Step.AskForTheSite;
        return secondsOfSilence >= PreviewReachability.SecondsOfSilenceAllowed ? Step.AskWithoutTheLine : Step.Wait;
    }

    /// <summary>
    /// Whether a line, its colour codes out, says that the site of THIS run
    /// has landed. The line counts once everything it says is there: its JSON
    /// object is whole. ConPTY can hold a line's end back until the next
    /// drawing (#623, #661), and this is the last line before a quiet server,
    /// so the end itself is not waited for; a part of the line is not the line.
    /// </summary>
    /// <param name="runArguments">The run's own arguments, course then section. A line that names another section is not this run's; a run with none takes any.</param>
    public static bool SaysThisRunsSiteHasLanded(string line, IReadOnlyList<string> runArguments)
    {
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0) return false;
        try
        {
            // Reads one whole value and leaves whatever follows it alone.
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(line[(at + Marker.Length)..]));
            using JsonDocument said = JsonDocument.ParseValue(ref reader);
            if (said.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (runArguments.Count < 2 || !int.TryParse(runArguments[1], out int section)) return true;
            return said.RootElement.TryGetProperty("course", out JsonElement course)
                && course.ValueKind == JsonValueKind.String
                && string.Equals(course.GetString(), runArguments[0], StringComparison.OrdinalIgnoreCase)
                && said.RootElement.TryGetProperty("section", out JsonElement number)
                && number.ValueKind == JsonValueKind.Number
                && number.TryGetInt32(out int saidSection)
                && saidSection == section;
        }
        catch (JsonException) { return false; }
    }
}
