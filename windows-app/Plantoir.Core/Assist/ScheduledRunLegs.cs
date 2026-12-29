using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// #1071 D6a2: the hand-over from a scheduled deploy's wrapper to the run
/// that started it. The run names one <c>.legs</c> file beside the wrapper
/// before writing it; the wrapper appends the fingerprint it took and, after
/// each leg, that leg's exit code and its <c>PLANTOIR_DEPLOY_REPLACED:</c>
/// line(s); the run reads the file once the wrapper has returned and records
/// the deploy as ONE <c>deploySection</c> step through
/// <c>UndoDeployRecord.RecordTheDeploysStep</c>,
/// the stamp planned in that step (the mac's
/// <c>UndoScheduledDeployRun.record</c>). The file carries no secret.
/// </summary>
internal static class ScheduledRunLegs
{
    // ---- Stored properties ----------------------------------------------------------

    /// <summary>The fingerprint's line: <c>fingerprint&lt;TAB&gt;value</c>.</summary>
    internal const string FingerprintKey = "fingerprint";

    /// <summary>A leg's line: <c>leg&lt;TAB&gt;index&lt;TAB&gt;exit code</c>, then its replaced lines.</summary>
    internal const string LegKey = "leg";

    /// <summary>The build's report line (#1071 D6b): <c>report&lt;TAB&gt;PLANTOIR_PREFLIGHT_CHANGES: …</c>.</summary>
    internal const string ReportKey = "report";

    // ---- Nested types ---------------------------------------------------------------

    /// <summary>What the wrapper handed over: the fingerprint (null: none taken) and one leg per destination.</summary>
    internal sealed record HandedOver(string? Fingerprint, IReadOnlyList<UndoDeployLeg> Legs, string? ReportLine = null);

    // ---- Functions ------------------------------------------------------------------

    /// <summary>A new hand-over file for <paramref name="taskName"/>, beside the wrapper (never in the course).</summary>
    internal static string NewPathFor(string taskName) =>
        Path.Combine(TaskScheduling.ScheduledScriptsDirectory(),
                     TaskScheduling.SafeName(taskName) + "-" + Guid.NewGuid().ToString("N") + ".legs");

    /// <summary>A new file for the run's build to write its report to (#1071 D6b), beside the wrapper, never in the course.</summary>
    internal static string NewReportPathFor(string taskName) =>
        Path.Combine(TaskScheduling.ScheduledScriptsDirectory(),
                     TaskScheduling.SafeName(taskName) + "-" + Guid.NewGuid().ToString("N") + ".report.json");

    /// <summary>
    /// Where each leg that keeps what it replaces does so (#1071 D6b, #669): a
    /// new place of its own in the working folder's held place for each folder
    /// and GitHub Pages destination, null for any other. deploy.ps1 makes it.
    /// </summary>
    internal static IReadOnlyList<string?> NewKeptPlaces(string workingFolder, IReadOnlyList<CourseConfiguration.DeployDestination> destinations)
    {
        var places = new List<string?>();
        foreach (CourseConfiguration.DeployDestination destination in destinations)
            places.Add(UndoDeployRecord.KeepsWhatItReplaces(destination.Type) ? UndoDeployRecord.NewKeptPlace(workingFolder) : null);
        return places;
    }

    /// <summary>The host a replaced line names (its <c>destination</c>), or null when it names none.</summary>
    private static string? HostIn(string line)
    {
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(line.Trim()[(UndoDeployRecord.MarkerPrefix.Length + 1)..]) is System.Text.Json.Nodes.JsonObject read
                   && read["destination"] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string? host) ? host : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>
    /// The legs, one per destination in the wrapper's order: succeeded when
    /// the leg's line says exit 0; a destination with no <c>leg</c> line (the
    /// wrapper stopped before it finished) did not succeed. A missing file
    /// hands over nothing.
    /// </summary>
    internal static HandedOver Read(string path, IReadOnlyList<CourseConfiguration.DeployDestination> destinations,
                                    IReadOnlyList<string?> keptPlaces, string workingFolder, int section)
    {
        string[] lines;
        try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { lines = []; }

        string? fingerprint = null;
        string? reportLine = null;
        var exitCodes = new Dictionary<int, int?>();
        var replacedLines = new Dictionary<int, List<string>>();
        int? current = null;
        foreach (string raw in lines)
        {
            string line = raw.TrimStart('\uFEFF');
            string[] parts = line.Split('\t');
            if (parts.Length == 2 && parts[0] == FingerprintKey && parts[1].Trim().Length > 0)
            {
                fingerprint = parts[1].Trim();
                current = null;
            }
            else if (parts.Length == 3 && parts[0] == LegKey && int.TryParse(parts[1], out int index))
            {
                exitCodes[index] = int.TryParse(parts[2].Trim(), out int code) ? code : null;
                replacedLines[index] = new List<string>();
                current = index;
            }
            else if (parts.Length >= 2 && parts[0] == ReportKey && PreflightReport.IsTheLine(line[(ReportKey.Length + 1)..]))
            {
                reportLine = line[(ReportKey.Length + 1)..].Trim();
                current = null;
            }
            else if (current is { } legIndex && UndoDeployRecord.IsTheLine(line))
            {
                replacedLines[legIndex].Add(line);
            }
        }

        var legs = new List<UndoDeployLeg>();
        for (int index = 0; index < destinations.Count; index++)
        {
            bool succeeded = exitCodes.TryGetValue(index, out int? code) && code == 0;
            string? replaced = replacedLines.TryGetValue(index, out List<string>? found) ? UndoDeployRecord.LastLineIn(found) : null;
            CourseConfiguration.DeployDestination destination = destinations[index];
            // The line must name the host the job was set to deploy to (the
            // review of D6a2, L3): one naming another cannot be recorded, and
            // the step says so as for a leg with no line.
            if (replaced is not null && HostIn(replaced) != destination.Type) replaced = null;
            bool isAFolder = destination.Type == "local_folder";
            legs.Add(new UndoDeployLeg(destination.Type, DeployCommand.DestinationDescription(destination),
                                       succeeded, replaced,
                                       index < keptPlaces.Count ? keptPlaces[index] : null,
                                       isAFolder ? DeployedFolderOffer.SectionFolder(destination.Path, workingFolder, section) : null));
        }
        return new HandedOver(fingerprint, legs, reportLine);
    }

    /// <summary>
    /// Records the run's deploy from the hand-over file and then removes the
    /// file, whatever became of the step. No leg succeeded: nothing is read
    /// from the list or written (the Schedule Deploy step stays). A step that
    /// was not made (no step, or refused with nothing changed) while every leg
    /// succeeded and a fingerprint was taken: the stamp is written directly,
    /// as the app's own deploy does.
    /// </summary>
    internal static UndoDeployStepAnswer RecordAndRemove(
        string legsPath, string reportPath, ScheduledRun.Job job, Course course,
        IReadOnlyList<CourseConfiguration.DeployDestination> destinations, IReadOnlyList<string?> keptPlaces,
        IReadOnlySet<string> fragmentsBefore, UndoLists lists)
    {
        try
        {
            HandedOver handedOver = Read(legsPath, destinations, keptPlaces, job.WorkingFolder, job.Section);
            bool anySucceeded = handedOver.Legs.Any(leg => leg.Succeeded);
            if (!anySucceeded)
            {
                // Nothing lands; every kept place goes (#1071 D6b).
                UndoDeployRecord.RemoveKeptPlaces(handedOver.Legs, new HashSet<string>(),
                    words => ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, words, course.Code, job.Section));
                return UndoDeployStepAnswer.NoStep;
            }

            string madeBy = UndoDeployRecord.MakerWhenTheSchedulingStepIsGone;
            try
            {
                madeBy = UndoDeployRecord.MadeByOfTheScheduledRun(lists.ForWorkingFolder(job.WorkingFolder).Journal.Read().Folded, job.TaskName);
            }
            catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
            {
                // The list cannot be read: the step's own door says so when it records.
            }
            var step = new UndoActionStep(new UndoStepMaker(madeBy, UndoDeployOffer.DeployActionKey),
                                          job.WorkingFolder, course.Code, job.Section, lists: lists)
            {
                ScheduledDeployThatRan = job.TaskName,
            };
            // The build's report, planned last into the same step (#1071 D6b,
            // D2c's held report): read once, checked against its line.
            PreviewReportStep.Report? heldReport = handedOver.ReportLine is { } reportLine ? ReportIn(reportLine, reportPath) : null;
            if (handedOver.ReportLine is null && ReportFoundSomethingIn(reportPath))
            {
                // The build ran without capture, so its line went to the
                // console and none was handed over (the D6b review's L1): the
                // report is dropped, and D2c's line says so.
                ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError,
                    ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoDeployRecord.RecordingWhatTheBuildFound,
                        UndoDeployOffer.DeployActionKey, null, UndoDeployRecord.TheNextBuildFindsThemAgain),
                    course.Code, job.Section);
            }
            UndoDeployStepAnswer answer = UndoDeployRecord.RecordTheDeploysStep(
                step, course.Code, course.DirectoryPath, job.Section, handedOver.Legs, fragmentsBefore, handedOver.Fingerprint,
                heldReport, course, out _);

            bool everyLegSucceeded = handedOver.Legs.All(leg => leg.Succeeded);
            bool stampPlanned = handedOver.Fingerprint is not null && everyLegSucceeded;
            var destinationNames = handedOver.Legs.Where(leg => leg.Succeeded).Select(leg => leg.Description).ToList();
            if (answer is UndoDeployStepAnswer.Made && stampPlanned)
            {
                ScheduledDeployCompletion.NoteWhatWentOut(course.Code, job.Section, destinationNames, recorded: true);
            }
            else if (answer is UndoDeployStepAnswer.NoStep or UndoDeployStepAnswer.RefusedNothingChanged && stampPlanned)
            {
                var destinationTypes = handedOver.Legs.Select(leg => leg.DestinationType).ToList();
                bool recorded = SectionPublishState.RecordPublish(course.DirectoryPath, job.Section, handedOver.Fingerprint!, destinationTypes);
                ScheduledDeployCompletion.NoteWhatWentOut(course.Code, job.Section, destinationNames, recorded);
            }
            return answer;
        }
        finally
        {
            try { File.Delete(legsPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            try { File.Delete(reportPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Whether the build wrote a report to <paramref name="reportPath"/> that would change a page or the settings.</summary>
    private static bool ReportFoundSomethingIn(string reportPath)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(reportPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        PreviewReportStep.Report? report = PreviewReportStep.ReportIn(bytes);
        return report is not null && (report.Members.Count > 0 || report.Pages.Count > 0);
    }

    /// <summary>The report the build wrote to <paramref name="reportPath"/>, when its bytes are the ones its line names; else null.</summary>
    private static PreviewReportStep.Report? ReportIn(string reportLine, string reportPath)
    {
        string? sha = PreviewReportStep.Sha256InLine(reportLine);
        byte[] bytes;
        try { bytes = File.ReadAllBytes(reportPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        if (sha is null || !string.Equals(PreviewReportStep.Sha256Hex(bytes), sha, StringComparison.Ordinal)) return null;
        return PreviewReportStep.ReportIn(bytes);
    }
}
