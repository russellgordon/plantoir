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

    // ---- Nested types ---------------------------------------------------------------

    /// <summary>What the wrapper handed over: the fingerprint (null: none taken) and one leg per destination.</summary>
    internal sealed record HandedOver(string? Fingerprint, IReadOnlyList<UndoDeployLeg> Legs);

    // ---- Functions ------------------------------------------------------------------

    /// <summary>A new hand-over file for <paramref name="taskName"/>, beside the wrapper (never in the course).</summary>
    internal static string NewPathFor(string taskName) =>
        Path.Combine(TaskScheduling.ScheduledScriptsDirectory(),
                     TaskScheduling.SafeName(taskName) + "-" + Guid.NewGuid().ToString("N") + ".legs");

    /// <summary>
    /// The legs, one per destination in the wrapper's order: succeeded when
    /// the leg's line says exit 0; a destination with no <c>leg</c> line (the
    /// wrapper stopped before it finished) did not succeed. A missing file
    /// hands over nothing.
    /// </summary>
    internal static HandedOver Read(string path, IReadOnlyList<CourseConfiguration.DeployDestination> destinations)
    {
        string[] lines;
        try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { lines = []; }

        string? fingerprint = null;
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
            legs.Add(new UndoDeployLeg(destinations[index].Type, DeployCommand.DestinationDescription(destinations[index]),
                                       succeeded, replaced));
        }
        return new HandedOver(fingerprint, legs);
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
        string legsPath, ScheduledRun.Job job, Course course,
        IReadOnlyList<CourseConfiguration.DeployDestination> destinations,
        IReadOnlySet<string> fragmentsBefore, UndoLists lists)
    {
        try
        {
            HandedOver handedOver = Read(legsPath, destinations);
            bool anySucceeded = handedOver.Legs.Any(leg => leg.Succeeded);
            if (!anySucceeded) return UndoDeployStepAnswer.NoStep;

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
            UndoDeployStepAnswer answer = UndoDeployRecord.RecordTheDeploysStep(
                step, course.Code, course.DirectoryPath, job.Section, handedOver.Legs, fragmentsBefore, handedOver.Fingerprint);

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
        }
    }
}
