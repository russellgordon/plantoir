using Plantoir.Core.Assist;

namespace Plantoir.Core.Models;

/// <summary>
/// Reads what is truly happening to a section, for its row's mark (#1089).
/// </summary>
/// <remarks>
/// Every answer is the work's own record: this app's deploys and preview
/// builds (<see cref="CourseActivity"/>), its open previews
/// (<see cref="PreviewLeases"/>), the live leases of other programs that NAME
/// the section (<see cref="WorkLease"/>: an assistant, a deploy set for later,
/// another copy of Plantoir), and the section's own stamp. Whoever draws from
/// this asks again at <see cref="CourseActivity.PublishChanged"/>,
/// <see cref="CourseActivity.PreviewChanged"/>,
/// <see cref="CourseActivity.UndoHoldsChanged"/> (a preview's build),
/// <see cref="LeaseWatcher.Changed"/> and <see cref="SectionVisits.Changed"/>.
/// The stamp is written before its deploy's record ends, so no notice of its
/// own is needed.
/// </remarks>
public static class SectionRowFactsReader
{
    /// <summary>What other programs hold in the folder, read once for every row drawn.</summary>
    public static IReadOnlyList<WorkLease.Other> Elsewhere(string workingFolder) => WorkLease.LiveLeasesOfOthers(workingFolder);

    /// <summary>The work and the open preview: what a folded course's row asks of each section.</summary>
    public static SectionRowFacts Activity(string workingFolder, string courseCode, int section, IReadOnlyList<WorkLease.Other> elsewhere)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (WorkLease.Other lease in elsewhere)
        {
            if (string.Equals(lease.Course, courseCode, StringComparison.OrdinalIgnoreCase)
                && lease.Sections is { } named && named.Contains(section)) kinds.Add(lease.Kind);
        }
        return new SectionRowFacts
        {
            Deploying = CourseActivity.IsPublishingSection(workingFolder, courseCode, section) || kinds.Contains(WorkLease.Publishing),
            // A deploy holds `build` beside `publish` the whole time, so `build` alone is a preview's.
            BuildingThePreview = CourseActivity.IsBuildingAPreviewOf(workingFolder, courseCode, section)
                                 || (kinds.Contains(WorkLease.Building) && !kinds.Contains(WorkLease.Publishing)),
            PreviewOpen = PreviewLeases.IsHeld(workingFolder, courseCode, section) || kinds.Contains(WorkLease.Previewing),
        };
    }

    /// <summary>The same, with the section's last deploy and whether it has been seen.</summary>
    public static SectionRowFacts WithItsDeploy(string workingFolder, string courseCode, string courseDirectory, int section,
                                                IReadOnlyList<WorkLease.Other> elsewhere, SectionVisits visits, bool keptForReference) =>
        Activity(workingFolder, courseCode, section, elsewhere) with
        {
            KeptForReference = keptForReference,
            DeployedAt = SectionPublishState.ReadStamp(courseDirectory, section)?.PublishedAt.ToUniversalTime(),
            SeenDeployAt = visits.SeenDeploy(workingFolder, courseCode, section),
        };
}
