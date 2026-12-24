using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Plantoir.Core.Models;

/// <summary>
/// Which of a course's files a build's site leaves off because no page
/// students can see uses them, and what the check after the build put right
/// (#901; Windows #1157; the mac's <c>SiteFilesReport</c>). The shared Python
/// (<c>scripts/site_files.py</c>) prints one <c>PLANTOIR_SITE_FILES:</c> line
/// a build, counts only, never a file's name; this reads it back so the
/// activity trail can say it.
///
/// <para>Shape and words from <c>contracts/shared-rules.json</c> →
/// <c>siteFiles.marker</c> and <c>activityTrail.mustRecord</c>. Read through
/// <see cref="Plantoir.Core.Scripting.BuildMachineLines.Record"/>, as every
/// build line is.</para>
/// </summary>
public sealed record SiteFilesReport
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>siteFiles.marker.prefix</c>.</summary>
    public const string Marker = "PLANTOIR_SITE_FILES:";

    /// <summary>The emitter name that means Quartz's own copied every file and the check took off the rest.</summary>
    public const string QuartzsOwnEmitter = "quartz";

    /// <summary>The <c>stopped</c> value of a build stopped at the follow limit (<c>siteFiles.marker.stoppedRule</c>).</summary>
    public const string StoppedAtTheFollowLimitValue = "followLimit";

    public string? Course { get; init; }
    public int? Section { get; init; }
    public int LeftOff { get; init; }
    public int PutBack { get; init; }
    public int PutBackFailed { get; init; }
    public int TakenOut { get; init; }

    /// <summary>Course files found on the site that no built page names, those taken out included.</summary>
    public int Unreferenced { get; init; }

    public bool FirstTime { get; init; }
    public bool Changed { get; init; }
    public string AssetsEmitter { get; init; } = "plantoir";

    /// <summary>A build stopped at the follow limit carries no counts, only the limit.</summary>
    public bool StoppedAtTheFollowLimit { get; init; }
    public int FollowLimit { get; init; }

    // ---- Computed properties -------------------------------------------------------

    /// <summary><c>siteFiles.marker.writtenWhen</c>: nothing for a build that changed nothing.</summary>
    public bool IsWorthWriting =>
        StoppedAtTheFollowLimit || FirstTime || Changed
        || PutBack > 0 || PutBackFailed > 0 || TakenOut > 0 || Unreferenced > 0
        || AssetsEmitter == QuartzsOwnEmitter;

    /// <summary>The files no page names that are still on the site because its text mentions them (<c>notZero.keptRule</c>).</summary>
    public int KeptBecauseMentioned => Math.Max(0, Unreferenced - TakenOut);

    /// <summary>The parts said only when their count is above zero (<c>notZero</c>), in the contract's order.</summary>
    private string CountsSaidWhenNotZero
    {
        get
        {
            string parts = "";
            if (PutBackFailed > 0) parts += $", {PutBackFailed} could not be put back";
            if (KeptBecauseMentioned > 0) parts += $", {KeptBecauseMentioned} kept because the website mentions them";
            return parts;
        }
    }

    /// <summary>
    /// The trail line without its course and section: the contract's
    /// <c>line</c>, <c>lineWhenSortedAfterTheBuild</c> when Quartz's own
    /// emitter ran, or <c>lineWhenStopped</c>.
    /// </summary>
    public string TrailSentence
    {
        get
        {
            if (StoppedAtTheFollowLimit)
                return $"the website was not built: more than {FollowLimit} of the course's own web pages and stylesheets load one another";
            string sorted = AssetsEmitter == QuartzsOwnEmitter
                ? ", sorted after the build because the website builder's settings had changed shape"
                : "";
            return $"the website leaves off {LeftOff} files no published page uses{sorted} "
                 + $"({PutBack} put back, {TakenOut} taken out{CountsSaidWhenNotZero})";
        }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The report a line carries, read from the prefix onward, or null when it
    /// carries none: a line with neither a count of files left off nor the
    /// follow limit's stop is not a report.
    /// </summary>
    public static SiteFilesReport? Parse(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        int at = line.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0) return null;
        try
        {
            if (JsonNode.Parse(line[(at + Marker.Length)..].Trim()) is not JsonObject read) return null;
            string? course = Text(read, "course");
            if (string.IsNullOrEmpty(course)) course = null;
            int? section = Count(read, "section");
            if (Text(read, "stopped") == StoppedAtTheFollowLimitValue)
            {
                return new SiteFilesReport
                {
                    Course = course, Section = section,
                    StoppedAtTheFollowLimit = true, FollowLimit = Count(read, "limit") ?? 0,
                };
            }
            if (Count(read, "leftOff") is not { } leftOff) return null;
            return new SiteFilesReport
            {
                Course = course,
                Section = section,
                LeftOff = leftOff,
                PutBack = Count(read, "putBack") ?? 0,
                PutBackFailed = Count(read, "putBackFailed") ?? 0,
                TakenOut = Count(read, "takenOut") ?? 0,
                Unreferenced = Count(read, "unreferenced") ?? 0,
                FirstTime = IsTrue(read, "firstTime"),
                Changed = IsTrue(read, "changed"),
                AssetsEmitter = Text(read, "assetsEmitter") ?? "plantoir",
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the report on the trail when it is worth writing, under its
    /// course and section when the line names both, dated
    /// <paramref name="moment"/> when given (a scheduled record's time).
    /// </summary>
    public void Record(DateTime? moment = null)
    {
        if (!IsWorthWriting) return;
        const Plantoir.Core.Scripting.ActivityTrail.Event leavesOff =
            Plantoir.Core.Scripting.ActivityTrail.Event.SiteLeavesOffFilesNoPublishedPageUses;
        if (Course is { } course && Section is { } section)
            Plantoir.Core.Scripting.ActivityTrail.Note(leavesOff, TrailSentence, course, section, moment);
        else
            Plantoir.Core.Scripting.ActivityTrail.Note(leavesOff, TrailSentence, moment);
    }

    private static string? Text(JsonObject read, string key) =>
        read[key] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static int? Count(JsonObject read, string key) =>
        read[key] is JsonValue value && value.TryGetValue(out int count) ? count : null;

    private static bool IsTrue(JsonObject read, string key) =>
        read[key] is JsonValue value && value.TryGetValue(out bool said) && said;
}
