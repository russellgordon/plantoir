using System.Collections.Immutable;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// What the strip under Course Settings says there is to do
/// (<c>shared-rules.json</c> → <c>savingSettings.theStrip</c>; the mac's
/// <c>SettingsSaveNotice</c>), kept as facts so that a later write can keep
/// what is still true. Nothing here changes once made, and nothing reads the disk.
/// </summary>
/// <param name="ReplacedSidebarChange">A write replaced a change made elsewhere to what the sidebar hides.</param>
/// <param name="ScheduledDeploys">What the writes mean for the course's deploys set to happen on their own.</param>
/// <param name="Running">What was running at the latest write.</param>
public sealed record SettingsStrip(bool ReplacedSidebarChange, ImmutableList<SettingsStrip.ScheduledDeploy> ScheduledDeploys,
                                   SettingsStrip.WhatIsRunning Running)
{
    // ---- Types -----------------------------------------------------------------------

    /// <summary>One section's deploy set to happen on its own, as a write leaves it.</summary>
    /// <param name="GoesTo">Where the course deploys after the write, in the teacher's words.</param>
    /// <param name="CannotGoAheadBecause">Why it could not go ahead as set now, or null when it would.</param>
    public sealed record ScheduledDeploy(int Section, DateTime Moment, IReadOnlyList<string> GoesTo, string? CannotGoAheadBecause)
    {
        public string Sentence => CannotGoAheadBecause is not null
            ? $"Section {Section} is set to deploy on its own on {Moment:dddd d MMMM, h:mm tt}, but it could not " +
              $"go ahead the way this course is set now: {CannotGoAheadBecause}. Put that right and it will go ahead as set."
            : $"Section {Section}’s deploy set for {Moment:dddd d MMMM, h:mm tt} will go to {string.Join(", ", GoesTo)} now.";
    }

    public enum WhatIsRunning
    {
        Nothing,
        /// <summary>A deploy of the course, which uses the settings from before.</summary>
        ADeploy,
        /// <summary>A preview of the course, which the Preview button builds afresh.</summary>
        APreview,
    }

    // ---- Stored properties -----------------------------------------------------------

    /// <summary>
    /// The previews that were up at the latest write, so were made with the
    /// earlier settings: each <see cref="PreviewLeases.Lease.Start"/>.
    /// </summary>
    public ImmutableList<Guid> OlderPreviews { get; init; } = ImmutableList<Guid>.Empty;

    public static readonly SettingsStrip Nothing = new(false, ImmutableList<ScheduledDeploy>.Empty, WhatIsRunning.Nothing);

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The sentences, in the order they are shown, each there once.</summary>
    public IReadOnlyList<string> Sentences
    {
        get
        {
            var sentences = new List<string>();
            if (ReplacedSidebarChange) sentences.Add(CourseConfiguration.SaveReplacedSidebarChange);
            foreach (ScheduledDeploy deploy in ScheduledDeploys) sentences.Add(deploy.Sentence);
            switch (Running)
            {
                case WhatIsRunning.ADeploy: sentences.Add(SavedSettings.SavedWhilePublishing); break;
                case WhatIsRunning.APreview: sentences.Add(SavedSettings.SavedWhilePreviewing); break;
            }
            return sentences;
        }
    }

    /// <summary>Whether the Preview button is there.</summary>
    public bool OffersPreview => Running == WhatIsRunning.APreview;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The strip once a later write has worked out <paramref name="latest"/>:
    /// what this one says that is still true stays. Where a deploy will go
    /// stays while it is still set for the same moment and the course still
    /// deploys there; that one cannot go ahead is said again by every write
    /// that finds it so. What is running is always the latest write's.
    /// </summary>
    /// <param name="stillToCome">The course's deploys still set to happen on their own.</param>
    /// <param name="goesTo">Where the course deploys, as its file now says (<see cref="DestinationsOf"/>).</param>
    public SettingsStrip Then(SettingsStrip latest, IReadOnlyList<(int Section, DateTime Moment)> stillToCome, IReadOnlyList<string> goesTo)
    {
        ImmutableList<ScheduledDeploy> deploys = latest.ScheduledDeploys;
        foreach (ScheduledDeploy before in ScheduledDeploys)
        {
            if (before.CannotGoAheadBecause is not null || !before.GoesTo.SequenceEqual(goesTo)) continue;
            if (deploys.Any(now => now.Section == before.Section)) continue;
            if (stillToCome.Contains((before.Section, before.Moment))) deploys = deploys.Add(before);
        }
        return latest with { ReplacedSidebarChange = ReplacedSidebarChange || latest.ReplacedSidebarChange, ScheduledDeploys = deploys };
    }

    /// <summary>The settings were read again: nothing is said of a deploy for a course that now deploys somewhere else.</summary>
    public SettingsStrip KeepingDeploysTo(IReadOnlyList<string> goesTo) =>
        this with { ScheduledDeploys = ScheduledDeploys.RemoveAll(deploy => !deploy.GoesTo.SequenceEqual(goesTo)) };

    /// <summary>Nothing more is said about a preview: Preview was pressed, or every older one has gone.</summary>
    public SettingsStrip WithoutPreview() =>
        OffersPreview ? this with { Running = WhatIsRunning.Nothing, OlderPreviews = ImmutableList<Guid>.Empty } : this;

    /// <summary>
    /// The strip as it is true now: the sentence about a preview, and its
    /// button, go once no preview made with the earlier settings is up
    /// (Round 43 ruling 72). One started since is not such a preview.
    /// </summary>
    /// <param name="up">The course's previews that are up now.</param>
    public SettingsStrip WhileOlderPreviewsAreUp(IReadOnlyList<PreviewLeases.Lease> up) =>
        OffersPreview && OlderAmong(up).Count == 0 ? WithoutPreview() : this;

    /// <summary>Of the previews that are up, the ones made with the earlier settings.</summary>
    public IReadOnlyList<PreviewLeases.Lease> OlderAmong(IReadOnlyList<PreviewLeases.Lease> up) =>
        up.Where(lease => OlderPreviews.Contains(lease.Start)).ToList();

    /// <summary>Where a course deploys, in the teacher's words.</summary>
    public static IReadOnlyList<string> DestinationsOf(CourseConfiguration configuration) =>
        configuration.AllDeployDestinations.Select(DeployCommand.DestinationDescription).ToList();
}
