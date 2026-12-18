using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>One leg of a deploy as its step reads it: its destination, whether it succeeded, its <c>PLANTOIR_DEPLOY_REPLACED:</c> line (null: none).</summary>
internal sealed record UndoDeployLeg(string DestinationType, string Description, bool Succeeded, string? ReplacedLine);

/// <summary>What became of a deploy's step.</summary>
internal enum UndoDeployStepAnswer
{
    /// <summary>No leg succeeded, or none recorded anything: no step; the stamp is the caller's as before.</summary>
    NoStep,

    /// <summary>The step is on the list, the stamp in it when planned.</summary>
    Made,

    /// <summary>The door refused it and changed nothing: the caller writes the stamp as before.</summary>
    RefusedNothingChanged,

    /// <summary>The door left it part way (it is on the list and holds what it planned): no stamp is written directly.</summary>
    LeftPartWay,
}

/// <summary>
/// #1071 D2a (the mac's <c>UndoDeployRecord</c> and
/// <c>MultiDestinationDeployRunner.recordTheDeploysStep</c>): what a deploy
/// the app starts records, as ops of its ONE step
/// (<c>shared-rules.json</c> → <c>undo.deployStep</c>). Read from each web
/// leg's <c>PLANTOIR_DEPLOY_REPLACED:</c> line and from the disk after the
/// run; nothing here reaches a host. The ONE function both loops call (the
/// Deploy button's runner and the assistant window's loop), after their last
/// leg, so the list's lock is taken only then.
/// </summary>
internal static class UndoDeployRecord
{
    // ---- Stored properties --------------------------------------------------

    /// <summary>The line's prefix: deploy.py's <c>DEPLOY_REPLACED_MARKER</c>.</summary>
    internal const string MarkerPrefix = "PLANTOIR_DEPLOY_REPLACED:";

    /// <summary>The trail's step when a leg that succeeded printed no line it can read (the mac's words).</summary>
    internal const string ReadingWhatItReplaced = "reading what the deploy replaced";

    /// <summary>The trail's step when the door refused the deploy's step (the mac's words).</summary>
    internal const string RecordingTheDeploy = "recording the deploy as a change Undo can take back";

    /// <summary>What the trail says next when the door refused the step (the mac's words).</summary>
    internal const string RefusedNext = "The website was deployed; Edit ▸ Undo does not list this deploy.";

    // ---- Functions ----------------------------------------------------------

    /// <summary>Whether a line printed by a run is the deploy's replaced line.</summary>
    internal static bool IsTheLine(string line) => line.TrimStart().StartsWith(MarkerPrefix + " ", StringComparison.Ordinal);

    /// <summary>The last replaced line among <paramref name="lines"/>, trimmed, or null.</summary>
    internal static string? LastLineIn(IEnumerable<string>? lines)
    {
        string? last = null;
        if (lines is null) return null;
        foreach (string line in lines)
        {
            if (IsTheLine(line)) last = line.Trim();
        }
        return last;
    }

    /// <summary>
    /// The <c>website</c> op a web-host leg's line makes, or null when the
    /// line does not carry what one needs (then the leg records nothing).
    /// </summary>
    internal static JsonObject? WebsiteOpOf(string courseCode, int section, string line)
    {
        if (!IsTheLine(line)) return null;
        string json = line.Trim()[(MarkerPrefix.Length + 1)..];
        JsonObject? read;
        try { read = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
        if (read is null || TextOf(read, "destination") is not { } destination) return null;
        if (!UndoDeployStep.WebHosts.Contains(destination)) return null;
        string siteKey = destination == "netlify" ? "site" : "project";
        if (TextOf(read, siteKey) is not { Length: > 0 } site) return null;
        if (TextOf(read, "after") is not { Length: > 0 } after) return null;
        UndoJson afterValue = Version(siteKey, site, after);
        UndoJson beforeValue = UndoJson.Null.Value;
        string? before = TextOf(read, "before");
        if (before == UndoDeployStep.UnknownBefore) beforeValue = UndoJson.From(JsonDocument.Parse("\"unknown\"").RootElement)!;
        else if (before is { Length: > 0 }) beforeValue = Version(siteKey, site, before);
        string? beforeCreated = null;
        if (destination == "netlify" && beforeValue is not UndoJson.Null && before != UndoDeployStep.UnknownBefore)
            beforeCreated = TextOf(read, "beforeCreated");
        string target = UndoDeployStep.Family + ":" + courseCode + "/section" + section + "/" + destination;
        return UndoDeployStep.WebsiteOp(target, beforeValue, afterValue, beforeCreated);
    }

    /// <summary>The folder deploy.py writes a section's published-pages fragments in.</summary>
    internal static string FragmentFolder(string courseDirectory, int section) =>
        Path.Combine(courseDirectory, ".publish_state", "section" + section + ".published-pages");

    /// <summary>The fragments' names now, by name alone, never by time.</summary>
    internal static HashSet<string> FragmentNames(string courseDirectory, int section)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        string folder = FragmentFolder(courseDirectory, section);
        if (!Directory.Exists(folder)) return names;
        try
        {
            foreach (string path in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(path);
                if (name.EndsWith(".json", StringComparison.Ordinal) && !name.StartsWith('.')) names.Add(name);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return names;
    }

    /// <summary>
    /// Records the deploy as ONE step on <paramref name="step"/> (made by the
    /// caller for the section's own working folder, action
    /// <c>deploySection</c>), once its last leg has finished: one
    /// <c>website</c> op per web-host leg that succeeded, from its line; each
    /// fragment the run made, as a made <c>writeFile</c>; and, when every leg
    /// succeeded, the publish stamp, planned through the door with the rest.
    /// No leg succeeded: no step. A folder leg records nothing here (D2b).
    /// </summary>
    internal static UndoDeployStepAnswer RecordTheDeploysStep(
        UndoActionStep step, string courseCode, string courseDirectory, int section,
        IReadOnlyList<UndoDeployLeg> legs, IReadOnlySet<string> fragmentsBefore, string? fingerprint,
        Action<string>? trail = null) =>
        RecordTheDeploysStep(step, courseCode, courseDirectory, section, legs, fragmentsBefore, fingerprint,
                             heldReport: null, course: null, out _, trail);

    /// <summary>The trail's step words when the build's report is dropped from the deploy's step (#1071 D2c, the mac's noteTheReportWasDropped).</summary>
    internal const string RecordingWhatTheBuildFound = "recording the folders and folder notes the build found";

    /// <summary>What comes next when the build's report is dropped (the mac's words).</summary>
    internal const string TheReportWasDroppedNext = "A page or the settings changed during the upload; the next build finds them again.";

    /// <summary>
    /// As above, with the report of the build before the deploy
    /// (<paramref name="heldReport"/>, #1071 D2c): planned LAST into the same
    /// one step, compared on the bytes the plan is built from. A page or the
    /// settings changed since the build: the report's part is dropped (one
    /// <c>action met an error</c> line) and the deploy is still a step. No
    /// leg succeeded: nothing lands. <paramref name="reportLanded"/> is true
    /// only when the step was made with the report's part in it.
    /// </summary>
    internal static UndoDeployStepAnswer RecordTheDeploysStep(
        UndoActionStep step, string courseCode, string courseDirectory, int section,
        IReadOnlyList<UndoDeployLeg> legs, IReadOnlySet<string> fragmentsBefore, string? fingerprint,
        PreviewReportStep.Report? heldReport, Course? course, out bool reportLanded,
        Action<string>? trail = null)
    {
        reportLanded = false;
        Action<string> note = trail ?? (words => ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, words, courseCode, section));
        bool anySucceeded = false;
        bool allSucceeded = legs.Count > 0;
        var destinations = new List<string>();
        foreach (UndoDeployLeg leg in legs)
        {
            if (leg.Succeeded)
            {
                anySucceeded = true;
                destinations.Add(leg.DestinationType);
            }
            else
            {
                allSucceeded = false;
            }
        }
        if (!anySucceeded) return UndoDeployStepAnswer.NoStep;

        foreach (UndoDeployLeg leg in legs)
        {
            if (!leg.Succeeded || !UndoDeployStep.WebHosts.Contains(leg.DestinationType)) continue;
            JsonObject? op = leg.ReplacedLine is null ? null : WebsiteOpOf(courseCode, section, leg.ReplacedLine);
            if (op is null)
            {
                // Never expected: the launcher is the bundle's own, which
                // prints the line after every leg that succeeded.
                note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, ReadingWhatItReplaced,
                     UndoDeployOffer.DeployActionKey, null, "Edit ▸ Undo does not take back the deploy to " + leg.Description + "."));
                continue;
            }
            step.RecordAlreadyMade(op);
        }

        var madeFragments = new List<string>();
        foreach (string name in FragmentNames(courseDirectory, section))
        {
            if (!fragmentsBefore.Contains(name)) madeFragments.Add(name);
        }
        madeFragments.Sort(StringComparer.Ordinal);
        string fragmentFolder = FragmentFolder(courseDirectory, section);
        foreach (string name in madeFragments)
        {
            string full = Path.Combine(fragmentFolder, name);
            byte[] bytes;
            try { bytes = File.ReadAllBytes(full); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            if (step.RelativePathOf(full) is not { } relative) continue;
            foreach (JsonNode? op in UndoLineOps.ForAFile(relative, null, bytes))
            {
                if (op is JsonObject made) step.RecordAlreadyMade((JsonObject)made.DeepClone(), [bytes]);
            }
        }

        bool stampPlanned = false;
        if (fingerprint is not null && allSucceeded)
        {
            byte[] stamp = SectionPublishState.StampBytes(fingerprint, destinations);
            string stampPath = SectionPublishState.StampPath(courseDirectory, section);
            // Its folder is made by the door's swap if it is not there.
            step.WriteBytes(stampPath, stamp);
            stampPlanned = true;
        }
        // The build's report, last, through the same door (#1071 D2c).
        CourseConfiguration.PlannedRecord? plannedSettings = null;
        bool reportPlanned = false;
        bool reportChangesSomething = heldReport is not null && course is not null
                                      && !(heldReport.Members.Count == 0 && heldReport.Pages.Count == 0);
        if (reportChangesSomething && PreviewReportStep.CompareReads(heldReport!, course!) is { } reads)
        {
            try
            {
                plannedSettings = PreviewReportStep.Plan(heldReport!, reads, course!, step);
                reportPlanned = true;
            }
            catch (Exception error) when (error is InvalidDataException or Newtonsoft.Json.JsonException or IOException)
            {
                // The settings did not read as JSON: PlanRecordOnDisk throws before it plans.
            }
        }
        if (reportChangesSomething && !reportPlanned)
        {
            note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, RecordingWhatTheBuildFound,
                 UndoDeployOffer.DeployActionKey, null, TheReportWasDroppedNext));
        }
        if (step.AlreadyMadeCount == 0 && !stampPlanned && !reportPlanned) return UndoDeployStepAnswer.NoStep;

        try
        {
            step.Make();
            if (reportPlanned)
            {
                if (plannedSettings is not null)
                    course!.Configuration.FinishRecord(plannedSettings, PreviewReportStep.SettingsChangeOf(heldReport!), course.ConfigFilePath);
                reportLanded = true;
            }
            return UndoDeployStepAnswer.Made;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, RecordingTheDeploy,
                 UndoDeployOffer.DeployActionKey, ActivityTrail.ErrorKind(error), RefusedNext));
            return TheDoorChangedNothing(error) ? UndoDeployStepAnswer.RefusedNothingChanged : UndoDeployStepAnswer.LeftPartWay;
        }
    }

    /// <summary>True for a door's answer that left nothing written; a step left part way or not finished is on the list.</summary>
    internal static bool TheDoorChangedNothing(Exception error) =>
        error is not (UndoStepLeftPartWayException or UndoStepCouldNotFinishException or UndoStepStoppedByATestException);

    private static string? TextOf(JsonObject read, string key) =>
        read[key] is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static UndoJson Version(string siteKey, string site, string version)
    {
        var json = new JsonObject { [siteKey] = site, ["version"] = version };
        return UndoJson.From(JsonDocument.Parse(json.ToJsonString()).RootElement)!;
    }
}
