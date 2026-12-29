using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>
/// One leg of a deploy as its step reads it: its destination, whether it
/// succeeded, its <c>PLANTOIR_DEPLOY_REPLACED:</c> line (null: none); for a
/// folder leg (#1071 D2b) or a GitHub Pages leg (#669) the folder it was told
/// to keep what it replaced in (null: none), and for a folder leg the folder
/// it copied the website into.
/// </summary>
internal sealed record UndoDeployLeg(string DestinationType, string Description, bool Succeeded, string? ReplacedLine,
                                     string? KeptPlace = null, string? FolderDestination = null);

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

    /// <summary>Who made a deploy set for later's step when its Schedule Deploy step is no longer on the list (<c>undo.deployStep.scheduledRun</c>).</summary>
    internal const string MakerWhenTheSchedulingStepIsGone = "sheet";

    /// <summary>
    /// The madeBy of the step a deploy set for later makes when it runs
    /// (#1071 D6a, the mac's <c>UndoScheduledDeployRun.schedulingStep</c>):
    /// that of the newest done step on the list that set the job
    /// <paramref name="job"/>, or <c>sheet</c> when none is on the list.
    /// </summary>
    internal static string MadeByOfTheScheduledRun(UndoFolded folded, string job)
    {
        string madeBy = MakerWhenTheSchedulingStepIsGone;
        foreach (UndoFoldedStep folding in folded.Steps.Values)
        {
            if (folding.State == UndoStepState.Done && UndoDeployStep.SetsTheScheduledDeploy(folding.Step, job)
                && folding.Step.MadeBy is { } maker)
            {
                madeBy = maker;
            }
        }
        return madeBy;
    }

    /// <summary>What the trail says next when the door refused the step (the mac's words).</summary>
    internal const string RefusedNext = "The website was deployed; Edit ▸ Undo does not list this deploy.";

    /// <summary>The name a folder leg's kept folder starts with (the mac's <c>keptFolderPrefix</c>).</summary>
    internal const string KeptFolderPrefix = "deploy-";

    /// <summary>The trail's step when a kept folder no op names could not be removed (the mac's words).</summary>
    internal const string RemovingAKeptFolder = "removing a deploy's kept folder";

    // ---- Functions ----------------------------------------------------------

    /// <summary>
    /// Whether a leg keeps, on this PC, what it replaces: a folder, and GitHub
    /// Pages, which keeps no earlier version itself (#669).
    /// </summary>
    internal static bool KeepsWhatItReplaces(string destinationType) =>
        destinationType is "local_folder" or UndoDeployStep.GitHubPages;

    /// <summary>
    /// A new folder for one deploy's leg to keep what it replaces in
    /// (#1071 D2b, the mac's <c>newKeptPlace</c>): a name of its own directly
    /// in the working folder's held place. deploy.ps1 makes it. The name is
    /// <c>deploy-&lt;pid&gt;-&lt;uuid&gt;</c>, with this process's id (the app's,
    /// or a scheduled run's), so the next start's sweep can tell a deploy
    /// still under way from one stopped by Quit Anyway (#1071 eve batch 7,
    /// <see cref="UndoKeptPlaceSweep"/>).
    /// </summary>
    internal static string NewKeptPlace(string workingFolder) =>
        Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar),
                     KeptFolderPrefix + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                     + "-" + Guid.NewGuid().ToString("D"));

    /// <summary>
    /// The <c>folderDeploy</c> op a folder leg's line makes (the mac's
    /// <c>folderOp</c>), or null when it kept nothing (<c>"kept": null</c>) or
    /// the kept folder is not the one this deploy named: then its Undo could
    /// only guess.
    /// </summary>
    internal static JsonObject? FolderOpOf(string line, string keptPlace, string destination, string workingFolder, int section)
    {
        if (!IsTheLine(line)) return null;
        JsonObject? read;
        try { read = JsonNode.Parse(line.Trim()[(MarkerPrefix.Length + 1)..]) as JsonObject; }
        catch (JsonException) { return null; }
        if (read is null || TextOf(read, "destination") != "local_folder" || TextOf(read, "kept") is not { } kept) return null;
        string keptFull;
        string placeFull;
        string destinationFull;
        try
        {
            keptFull = Path.GetFullPath(kept);
            placeFull = Path.GetFullPath(keptPlace);
            destinationFull = Path.GetFullPath(destination);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        if (!string.Equals(keptFull.TrimEnd('\\', '/'), placeFull.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return null;
        string heldFolder = UndoHeldByZip.HeldPlace + "/" + Path.GetFileName(placeFull.TrimEnd('\\', '/'));
        string expected = Path.GetFullPath(Path.Combine(workingFolder, heldFolder.Replace('/', Path.DirectorySeparatorChar)));
        if (!UndoHeldByZip.IsInTheHeldPlace(heldFolder) || !string.Equals(expected, placeFull, StringComparison.OrdinalIgnoreCase)) return null;
        var added = new List<string>();
        if (read["added"] is JsonArray list)
        {
            foreach (JsonNode? item in list)
            {
                if (item is not JsonValue value || !value.TryGetValue(out string? path)) return null;
                added.Add(path);
            }
        }
        else
        {
            return null;
        }
        if (FilesAndHashes(placeFull) is not { } keptFiles) return null;
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in keptFiles.Keys.Concat(added))
        {
            string full = Path.Combine(destinationFull, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full) && ShaOf(full) is { } sha) written[path] = sha;
        }
        return UndoDeployStep.FolderDeployOp(destinationFull, section, heldFolder, keptFiles, written, added);
    }

    /// <summary>
    /// Every file under <paramref name="folder"/>, by its path inside it
    /// (<c>/</c> between names), and its SHA-256; null when the folder is not
    /// there or cannot be listed whole (an entry that cannot be read, a file
    /// that cannot be hashed): never a short list, so a folderDeploy
    /// op never leaves out a file it replaced (review of D2b, LOW 3).
    /// </summary>
    internal static Dictionary<string, string>? FilesAndHashes(string folder)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return null;
        try
        {
            foreach (string full in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                if (ShaOf(full) is not { } sha) return null;
                result[Path.GetRelativePath(folder, full).Replace('\\', '/')] = sha;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        return result;
    }

    private static string? ShaOf(string path)
    {
        try { return UndoCheck.Sha(File.ReadAllBytes(path)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Removes each leg's kept folder that no recorded op
    /// names (the mac's <c>removeKeptPlaces</c>): a leg that failed, a line
    /// that did not match, <c>"kept": null</c>, a step the door refused.
    /// Nothing else would ever remove it. Only a <c>deploy-</c> folder
    /// directly in the held place is removed.
    /// </summary>
    internal static void RemoveKeptPlaces(IReadOnlyList<UndoDeployLeg> legs, IReadOnlySet<string> recorded, Action<string> note)
    {
        foreach (UndoDeployLeg leg in legs)
        {
            if (leg.KeptPlace is not { } keptPlace || recorded.Contains(keptPlace)) continue;
            string? parent = Path.GetDirectoryName(keptPlace.TrimEnd('\\', '/'));
            if (parent is null || !string.Equals(Path.GetFileName(parent), ".plantoir-undo-held", StringComparison.Ordinal)
                || !Path.GetFileName(keptPlace).StartsWith(KeptFolderPrefix, StringComparison.Ordinal)) continue;
            if (!Directory.Exists(keptPlace)) continue;
            try { UndoFolderDeploy.DeleteClearingReadOnlyMarks(keptPlace); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, RemovingAKeptFolder,
                     UndoDeployOffer.DeployActionKey, ActivityTrail.ErrorKind(error), "The folder is left as it was."));
            }
        }
    }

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
    /// Whether a web host's leg put the website up, whatever ended its run
    /// (#1136, <c>oldCloudflareVersions.never</c>): a web host's deploy prints
    /// its replaced line only once the website has gone out, and may then
    /// spend some seconds deleting old Cloudflare versions. A Cancel in those
    /// seconds takes nothing back, so the leg counts as deployed and its Undo
    /// step is made. A folder prints the same line and is judged as before.
    /// </summary>
    internal static bool WebsiteWentOut(string destinationType, IEnumerable<string>? replacedLines) =>
        destinationType != "local_folder" && LastLineIn(replacedLines) is not null;

    /// <summary>
    /// The <c>website</c> op a web-host leg's line makes, or null when the
    /// line does not carry what one needs (then the leg records nothing).
    /// <paramref name="keptPlace"/> is where a GitHub Pages leg kept the website
    /// it replaced (#669); the other web hosts keep their own earlier versions.
    /// </summary>
    internal static JsonObject? WebsiteOpOf(string courseCode, int section, string line, string? keptPlace = null)
    {
        if (!IsTheLine(line)) return null;
        string json = line.Trim()[(MarkerPrefix.Length + 1)..];
        JsonObject? read;
        try { read = JsonNode.Parse(json) as JsonObject; }
        catch (JsonException) { return null; }
        if (read is null || TextOf(read, "destination") is not { } destination) return null;
        if (!UndoDeployStep.WebHosts.Contains(destination)) return null;
        string? keptIn = null;
        if (destination == UndoDeployStep.GitHubPages)
        {
            if (keptPlace is null) return null;
            keptIn = UndoHeldByZip.HeldPlace + "/" + Path.GetFileName(keptPlace.TrimEnd('\\', '/'));
        }
        string siteKey = UndoDeployStep.SiteKey(destination);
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
        return UndoDeployStep.WebsiteOp(target, beforeValue, afterValue, beforeCreated, keptIn);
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
    /// No leg succeeded: no step. A GitHub Pages leg's op names the folder it
    /// kept the earlier website in (#669). A folder leg that kept what it replaced is
    /// one <c>folderDeploy</c> op (D2b); every kept folder no op names is removed.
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

    /// <summary>What comes next when a deploy set for later had a build that handed no line over (nothing changed during the upload); Russell's ruling of 2026-12-19.</summary>
    internal const string TheNextBuildFindsThemAgain = "The next build finds them again.";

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
        var recordedKeptPlaces = new HashSet<string>(StringComparer.Ordinal);
        if (!anySucceeded)
        {
            RemoveKeptPlaces(legs, recordedKeptPlaces, note);
            return UndoDeployStepAnswer.NoStep;
        }

        // The contract's order (undo.deployStep.step): every website op (leg
        // order), then every folderDeploy op (leg order), then the fragments
        // (review of D2b, LOW 1).
        foreach (UndoDeployLeg leg in legs)
        {
            if (!leg.Succeeded || !UndoDeployStep.WebHosts.Contains(leg.DestinationType)) continue;
            JsonObject? op = leg.ReplacedLine is null ? null : WebsiteOpOf(courseCode, section, leg.ReplacedLine, leg.KeptPlace);
            if (op is null)
            {
                // Never expected: the launcher is the bundle's own, which
                // prints the line after every leg that succeeded.
                note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, ReadingWhatItReplaced,
                     UndoDeployOffer.DeployActionKey, null, "Edit ▸ Undo does not take back the deploy to " + leg.Description + "."));
                continue;
            }
            step.RecordAlreadyMade(op);
            if (leg.KeptPlace is { } keptByTheLeg) recordedKeptPlaces.Add(keptByTheLeg);
        }
        foreach (UndoDeployLeg leg in legs)
        {
            // A folder leg (#1071 D2b): one folderDeploy op naming its kept folder, or nothing.
            if (leg.Succeeded && leg.DestinationType == "local_folder" && leg.KeptPlace is { } keptPlace
                && leg.FolderDestination is { } folderDestination && leg.ReplacedLine is { } folderLine
                && step.WorkingFolderPath is { } workingFolder
                && FolderOpOf(folderLine, keptPlace, folderDestination, workingFolder, section) is { } folderOp)
            {
                step.RecordAlreadyMade(folderOp);
                recordedKeptPlaces.Add(keptPlace);
                continue;
            }
            if (leg.Succeeded && leg.DestinationType == "local_folder")
            {
                // "kept": null (a full disk), a line that names another folder,
                // or a kept folder that cannot be listed whole: Undo could only guess.
                if (leg.KeptPlace is not null)
                    note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, ReadingWhatItReplaced,
                         UndoDeployOffer.DeployActionKey, null, "Edit ▸ Undo does not take back the deploy to " + leg.Description + "."));
            }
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
        if (step.AlreadyMadeCount == 0 && !stampPlanned && !reportPlanned)
        {
            RemoveKeptPlaces(legs, recordedKeptPlaces, note);
            return UndoDeployStepAnswer.NoStep;
        }

        try
        {
            step.Make();
            if (reportPlanned)
            {
                if (plannedSettings is not null)
                    course!.Configuration.FinishRecord(plannedSettings, PreviewReportStep.SettingsChangeOf(heldReport!), course.ConfigFilePath);
                reportLanded = true;
            }
            RemoveKeptPlaces(legs, recordedKeptPlaces, note);
            return UndoDeployStepAnswer.Made;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            note(ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, RecordingTheDeploy,
                 UndoDeployOffer.DeployActionKey, ActivityTrail.ErrorKind(error), RefusedNext));
            // A step left in flight holds its kept folders; one the door refused names none.
            bool changedNothing = TheDoorChangedNothing(error);
            RemoveKeptPlaces(legs, changedNothing ? new HashSet<string>() : recordedKeptPlaces, note);
            return changedNothing ? UndoDeployStepAnswer.RefusedNothingChanged : UndoDeployStepAnswer.LeftPartWay;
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
