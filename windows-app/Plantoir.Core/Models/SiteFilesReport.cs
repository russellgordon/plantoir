using System.Globalization;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// The build's <c>PLANTOIR_SITE_FILES:</c> line (<c>shared-rules.json</c> →
/// <c>siteFiles.marker</c>; the Windows half of the mac's #901, carried by
/// #936; its <c>SiteFilesReport.swift</c>): how many of the course's files the
/// built site leaves off because no page students can see uses them, and what
/// the check after the build put right. Counts only, never a file's name.
/// Read through <see cref="BuildMachineLines.Record"/>.
/// </summary>
/// <param name="Unreferenced">Course files found on the site that no page names, those taken out included.</param>
/// <param name="StoppedAtLimit">The follow limit, when the build stopped there; the line then carries no counts.</param>
public sealed record SiteFilesReport(
    string? Course, int? Section, int LeftOff, int PutBack, int PutBackFailed, int TakenOut, int Unreferenced,
    bool FirstTime, bool Changed, string AssetsEmitter, int? StoppedAtLimit = null)
{
    public const string Marker = "PLANTOIR_SITE_FILES:";

    /// <summary>The emitter that copies every file, so the check took off the rest after the build.</summary>
    public const string QuartzsOwnEmitter = "quartz";

    /// <summary>The <c>stopped</c> value of <c>siteFiles.marker.stoppedRule</c>.</summary>
    public const string StoppedAtTheFollowLimit = "followLimit";

    /// <summary><c>siteFiles.marker.writtenWhen</c>: nothing on a build that changed nothing.</summary>
    public bool IsWorthWriting =>
        StoppedAtLimit is not null || FirstTime || Changed
        || PutBack > 0 || PutBackFailed > 0 || TakenOut > 0 || Unreferenced > 0
        || AssetsEmitter == QuartzsOwnEmitter;

    /// <summary>
    /// The mustRecord event's <c>line</c>, <c>lineWhenSortedAfterTheBuild</c>
    /// or <c>lineWhenStopped</c>, without the course and section.
    /// </summary>
    public string TrailSentence
    {
        get
        {
            if (StoppedAtLimit is { } limit)
                return $"the website was not built: more than {Said(limit)} of the course's own web pages and stylesheets load one another";

            // notZero: each part only when its count is above zero. The marker's
            // unreferenced counts the files already taken out too, so what was
            // KEPT is the difference.
            int kept = Unreferenced - TakenOut;
            string notZero = PutBackFailed > 0 ? $", {Said(PutBackFailed)} could not be put back" : "";
            if (kept > 0) notZero += $", {Said(kept)} kept because the website mentions them";
            string sortedAfter = AssetsEmitter == QuartzsOwnEmitter
                ? ", sorted after the build because the website builder's settings had changed shape"
                : "";
            return $"the website leaves off {Said(LeftOff)} files no published page uses{sortedAfter} "
                 + $"({Said(PutBack)} put back, {Said(TakenOut)} taken out{notZero})";
        }
    }

    private static string Said(int count) => count.ToString(CultureInfo.InvariantCulture);

    /// <summary>The report on one line, or null when it is not one (no count left off, and not stopped).</summary>
    public static SiteFilesReport? Parse(string? line)
    {
        if (MachineLineFields.After(Marker, line) is not { } fields) return null;
        string? course = fields.Words("course");
        int? section = fields.Whole("section");
        if (fields.Words("stopped") == StoppedAtTheFollowLimit)
            return new SiteFilesReport(course, section, 0, 0, 0, 0, 0, false, false, "plantoir", fields.Whole("limit") ?? 0);
        if (fields.Whole("leftOff") is not { } leftOff) return null;
        return new SiteFilesReport(course, section, leftOff,
            fields.Whole("putBack") ?? 0, fields.Whole("putBackFailed") ?? 0,
            fields.Whole("takenOut") ?? 0, fields.Whole("unreferenced") ?? 0,
            fields.IsTrue("firstTime"), fields.IsTrue("changed"),
            fields.Words("assetsEmitter") ?? "plantoir");
    }

    /// <summary>Writes the trail line when it is worth writing, under its course and section when the line names both.</summary>
    public void Record(DateTime? moment = null)
    {
        if (!IsWorthWriting) return;
        const ActivityTrail.Event written = ActivityTrail.Event.SiteLeavesOffFilesNoPublishedPageUses;
        if (Course is { } course && Section is { } section) ActivityTrail.Note(written, TrailSentence, course, section, moment);
        else ActivityTrail.Note(written, TrailSentence, moment);
    }
}
