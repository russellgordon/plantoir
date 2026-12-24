using System;
using System.Collections.Generic;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The report files of ONE deploy (#1097, the mac's <c>holdTheReport</c>):
/// one for the build before it and one for each leg, since a leg may build
/// the site again for itself (for its website's own address, or a site an
/// older Plantoir built). Every one is the same course reported whole, the
/// course untouched meanwhile, so only the newest that reads is landed, once,
/// in the deploy's one step. Used by both deploy loops, the Deploy button's
/// and the assistant window's, each on its own one thread in sequence.
/// </summary>
internal sealed class DeployReports(string workingFolder, Course course)
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly List<(PreflightReport Report, int Leg)> _named = new();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A new report file for the script about to run for the leg at <paramref name="leg"/>.</summary>
    internal PreflightReport ForTheNextRun(int leg)
    {
        PreflightReport report = PreflightReport.ForADeploy(workingFolder, course);
        _named.Add((report, leg));
        return report;
    }

    /// <summary>
    /// After the last leg: every file is finished with, and the newest report
    /// that was held is answered with its own trail lines and the leg whose
    /// run gave it. No report: null, no lines.
    /// </summary>
    internal (PreviewReportStep.Report? Report, IReadOnlyList<string> TrailLines, int Leg) TakeTheNewest()
    {
        (PreviewReportStep.Report? Report, IReadOnlyList<string> TrailLines, int Leg) newest = (null, Array.Empty<string>(), 0);
        foreach ((PreflightReport named, int leg) in _named)
        {
            named.Finish();
            (PreviewReportStep.Report? report, IReadOnlyList<string> trailLines) = named.TakeHeld();
            if (report is not null) newest = (report, trailLines, leg);
        }
        _named.Clear();
        return newest;
    }
}
