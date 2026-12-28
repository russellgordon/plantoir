using System.Globalization;

namespace Plantoir.Core.Models;

/// <summary>
/// What is happening to a section, however it was started (#1089;
/// <c>app-rules.json → sidebarRowMarks.facts</c>). Read by
/// <see cref="SectionRowFactsReader"/>; the times are UTC.
/// </summary>
public sealed record SectionRowFacts
{
    public static SectionRowFacts Nothing { get; } = new();

    /// <summary>
    /// Whether the course is kept for reference. It is never deployed: a stamp
    /// in its folder is the original course's, copied with it.
    /// </summary>
    public bool KeptForReference { get; init; }

    public bool Deploying { get; init; }
    public bool BuildingThePreview { get; init; }
    public bool PreviewOpen { get; init; }

    /// <summary>When the section last deployed everywhere it goes, from its stamp.</summary>
    public DateTime? DeployedAt { get; init; }

    /// <summary>The latest deploy a teacher has seen the section after.</summary>
    public DateTime? SeenDeployAt { get; init; }

    /// <summary>When a deploy set for later did not get through, while that still needs attention.</summary>
    public DateTime? DeployStoppedAt { get; init; }

    public bool Problems { get; init; }
    public DateTime? SetForLater { get; init; }

    /// <summary>The finished deploy nobody has seen yet, or null.</summary>
    public DateTime? UnseenDeployAt =>
        !KeptForReference && DeployedAt is { } deployed && !(SeenDeployAt is { } seen && deployed <= seen) ? deployed : null;
}

/// <summary>
/// The one mark a section's row in the sidebar shows (#1089, ruling 127):
/// <c>app-rules.json → sidebarRowMarks</c>, the mac's <c>SectionRowMark</c>.
/// Worked out from facts and nothing else, so no mark can be left behind by a
/// deploy that failed or a window that closed: when the fact goes, the mark goes.
/// </summary>
public enum SectionRowMark
{
    None,

    /// <summary>A ring: a deploy of the section is running.</summary>
    Deploying,

    /// <summary>The same ring: its preview is being built.</summary>
    BuildingThePreview,

    /// <summary>A checkmark: a deploy finished, and nobody has been back.</summary>
    Deployed,

    /// <summary>The stopped deploy's mark: one set for later failed, or was not started.</summary>
    DeployStopped,

    /// <summary>Glasses: its preview is built and open.</summary>
    PreviewOpen,

    /// <summary>The same warning: its last build found problems.</summary>
    Problems,

    /// <summary>A clock: a deploy is set for later.</summary>
    SetForLater,
}

public static class SectionRowMarks
{
    /// <summary>The one mark the row shows: the order of these lines is the rule (<c>sidebarRowMarks.order</c>).</summary>
    public static SectionRowMark For(SectionRowFacts facts)
    {
        if (facts.Deploying) return SectionRowMark.Deploying;
        if (facts.BuildingThePreview) return SectionRowMark.BuildingThePreview;
        if (DeployNews(facts) is { } news) return news;
        if (facts.PreviewOpen) return SectionRowMark.PreviewOpen;
        if (facts.Problems) return SectionRowMark.Problems;
        if (facts.SetForLater is not null) return SectionRowMark.SetForLater;
        return SectionRowMark.None;
    }

    /// <summary>The newer of a finished deploy nobody has seen and one that did not get through; the stopped deploy's mark when they are the same moment.</summary>
    private static SectionRowMark? DeployNews(SectionRowFacts facts)
    {
        if (facts.UnseenDeployAt is not { } finished)
            return facts.DeployStoppedAt is null ? null : SectionRowMark.DeployStopped;
        return facts.DeployStoppedAt is { } stopped && stopped >= finished ? SectionRowMark.DeployStopped : SectionRowMark.Deployed;
    }

    /// <summary>Whether the mark is the ring.</summary>
    public static bool IsWork(SectionRowMark mark) => mark is SectionRowMark.Deploying or SectionRowMark.BuildingThePreview;

    /// <summary>The ring a course's own row shows for its sections, only while they are folded away (<c>sidebarRowMarks.courseRow</c>).</summary>
    public static SectionRowMark ForTheCourse(bool isFolded, IEnumerable<SectionRowMark> sections)
    {
        var found = SectionRowMark.None;
        if (!isFolded) return found;
        foreach (SectionRowMark mark in sections)
        {
            if (mark == SectionRowMark.Deploying) return mark;
            if (mark == SectionRowMark.BuildingThePreview) found = mark;
        }
        return found;
    }
}

/// <summary>What the marks say, to the pointer and to Narrator alike: <c>sidebarRowMarks.words</c>.</summary>
public static class SectionRowMarkWording
{
    public const string Deploying = "Deploying";
    public const string BuildingThePreview = "Building the preview";
    public const string PreviewOpen = "Preview is open";

    public const string DeployFailed = "A deploy that was set to happen on its own failed. Open this section to see what happened.";
    public const string DeployNotStarted = "A deploy that was set to happen on its own was not started. Open this section to see why.";

    /// <summary>
    /// The stopped deploy's words: one sentence for each of its two marks, so
    /// that they tell the two apart as the shape does (ruling 279). Neither
    /// names a date: the mark can stand for days, and the section's own notice
    /// has the date in full.
    /// </summary>
    public static string Stopped(bool failed) => failed ? DeployFailed : DeployNotStarted;

    /// <summary>The ring's words; empty for any other mark.</summary>
    public static string Work(SectionRowMark mark) => mark switch
    {
        SectionRowMark.Deploying => Deploying,
        SectionRowMark.BuildingThePreview => BuildingThePreview,
        _ => "",
    };

    /// <summary>The checkmark's words. Both moments are this computer's local time, written as it writes them.</summary>
    public static string Deployed(DateTime deployed, DateTime now, CultureInfo? culture = null)
    {
        string time = deployed.ToString("t", culture ?? CultureInfo.CurrentCulture);
        if (deployed.Date == now.Date) return $"Deployed at {time}";
        string day = deployed.ToString("M", culture ?? CultureInfo.CurrentCulture);
        return $"Deployed on {day} at {time}";
    }
}
