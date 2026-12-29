using System.Globalization;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// The build's <c>PLANTOIR_DOWNLOADED:</c> line (<c>shared-rules.json</c> →
/// <c>keptDownloads.marker</c>; GitHub issue #936, the mac's #674 and its
/// <c>KeptDownloadsReport.swift</c>): what a build downloaded the first time
/// its pages used it, or why it stopped without it, turned into ONE line on
/// the trail. Read through <see cref="BuildMachineLines.Record"/>, so from a
/// run the app or <c>plantoir-mcp</c> starts and from a scheduled deploy's
/// record alike. It names no page and no file.
/// </summary>
/// <param name="Reason">Why it stopped (offline, damaged or notReady), or null when it downloaded.</param>
public sealed record KeptDownloadsReport(
    string Kind, int Count, double Bytes, double Seconds, string? Reason, string? Course, int? Section)
{
    public const string Marker = "PLANTOIR_DOWNLOADED:";

    /// <summary>
    /// <c>keptDownloads.kinds</c>: how one and several of each kind are said.
    /// A kind this app does not know yet is said as files, never dropped.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string One, string Several)> KindWords =
        new Dictionary<string, (string One, string Several)>(StringComparer.Ordinal)
        {
            ["phet"] = ("a science simulation", "science simulations"),
            ["sounds"] = ("a sound", "sounds"),
        };

    /// <summary><c>keptDownloads.marker.trailWords.unknownKind</c>.</summary>
    public static readonly (string One, string Several) UnknownKindWords = ("a file", "files");

    /// <summary><c>keptDownloads.marker.trailWords.why</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string> WhyWords = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["offline"] = "no internet connection, or the download stopped",
        ["damaged"] = "what arrived was not what was asked for, and was thrown away",
        ["notReady"] = "something on this computer went wrong while making it ready",
    };

    // A switch and not `? :`, so ActivityTrailWiringTests sees both events recorded.
    public ActivityTrail.Event Event => Reason switch
    {
        null => ActivityTrail.Event.FilesForTheSiteDownloaded,
        _ => ActivityTrail.Event.FilesForTheSiteCouldNotBeDownloaded,
    };

    /// <summary>'a science simulation', '3 science simulations', or with no count (nothing could be named) 'science simulations'.</summary>
    private string What
    {
        get
        {
            (string one, string several) = KindWords.TryGetValue(Kind, out var words) ? words : UnknownKindWords;
            return Count switch
            {
                0 => several,
                1 => one,
                _ => $"{Count.ToString(CultureInfo.InvariantCulture)} {several}",
            };
        }
    }

    /// <summary><c>trailWords.downloaded</c> or <c>trailWords.failed</c>, without the course and section.</summary>
    public string TrailSentence
    {
        get
        {
            if (Reason is { } reason)
            {
                string why = WhyWords.TryGetValue(reason, out string? words) ? words : reason;
                return $"could not download {What} for the site, so it was not built: {why}";
            }
            string megabytes = (Bytes / 1_000_000).ToString("0.0", CultureInfo.InvariantCulture);
            string seconds = Seconds.ToString("0.0", CultureInfo.InvariantCulture);
            return $"downloaded {What} for the site ({megabytes} MB in {seconds} s), kept on this computer for later builds";
        }
    }

    /// <summary>
    /// The report on one line, or null when it is not one: a line with no
    /// kind, or with neither a count downloaded nor a count failed and its reason.
    /// </summary>
    public static KeptDownloadsReport? Parse(string? line)
    {
        if (MachineLineFields.After(Marker, line) is not { } fields || fields.Words("kind") is not { } kind) return null;
        string? course = fields.Words("course");
        int? section = fields.Whole("section");
        if (fields.Whole("downloaded") is { } downloaded)
            return new KeptDownloadsReport(kind, downloaded, fields.Number("bytes") ?? 0, fields.Number("seconds") ?? 0, null, course, section);
        if (fields.Whole("failed") is { } failed && fields.Words("reason") is { } reason)
            return new KeptDownloadsReport(kind, failed, 0, 0, reason, course, section);
        return null;
    }

    /// <summary>Writes the trail line, under its course and section when the line names both.</summary>
    public void Record(DateTime? moment = null)
    {
        if (Course is { } course && Section is { } section) ActivityTrail.Note(Event, TrailSentence, course, section, moment);
        else ActivityTrail.Note(Event, TrailSentence, moment);
    }
}
