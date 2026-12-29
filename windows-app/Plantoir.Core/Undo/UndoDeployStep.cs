using System.Text.Json.Nodes;

namespace Plantoir.Core.Undo;

/// <summary>What a check of a <c>website</c> op says (<c>undo.websiteCheckCases</c>; the mac's <c>UndoDeployStep.Verdict</c>).</summary>
internal enum UndoDeployVerdict { CanUndo, AlreadyBack, CanRedo, AlreadyRedone, BeforeUnknown, ChangedSince }

/// <summary>The alerts of an Undo Deploy that could not finish (Round 9 Q3; Round 34 number 3).</summary>
internal enum UndoDeployAlert { ChangedSince, HostDidNotAnswer, BeforeUnknown }

/// <summary>What is known when the Edit menu's state is worked out (the mac's <c>UndoDeployStep.Situation</c>).</summary>
internal readonly record struct UndoDeploySituation(bool Connected, bool TokenInSettings, DateTimeOffset? BeforeCreated, bool ChangedAfterTheUndo, DateTimeOffset Now);

/// <summary>
/// #1071 D1b, the Windows copy of the mac's D2: how a deploy is a step, as the
/// list reads it (<c>shared-rules.json</c> → <c>undo.deployStep</c>;
/// <c>file-formats.json</c> → <c>undoJournal.opKinds.external</c>, family
/// <c>website</c>, <c>opKinds.folderDeploy</c>, <c>events.scheduleRan</c>).
/// Pure: reading, judging and the lines' shapes only. Nothing here reads a
/// host, rolls a website back or copies a file, and no place answers for a
/// website or a folder deploy yet, so an Undo of one is cannot tell
/// (<see cref="UndoCheck.WholeStateOf"/>).
/// </summary>
internal static class UndoDeployStep
{
    internal const string Family = "website";
    internal static readonly IReadOnlyList<string> WebHosts = ["netlify", "cloudflare_pages", GitHubPages];

    /// <summary>The web host that keeps no earlier version itself, so its leg keeps one here (#669, <c>githubPages.undoDeploy</c>).</summary>
    internal const string GitHubPages = "github_pages";
    internal const double NetlifyKeepsDays = 30;
    internal const string UnknownBefore = "unknown";

    /// <summary>Russell's words, letter for letter, as <c>undo.deployStep.words</c> holds them; <c>UndoDeployStepTests</c> checks each.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["undoGreyedNoInternet"] = "Connect to the internet to undo this deploy.",
        ["undoGreyedNoToken"] = "Add your {host} token in Settings \u25b8 Deploying to undo this deploy.",
        ["undoGreyedTooOld"] = "Netlify no longer keeps the website as it was before this deploy, so it cannot be put back.",
        ["redoGreyedNoInternet"] = "Connect to the internet to redo this deploy.",
        ["redoGreyedNoToken"] = "Add your {host} token in Settings \u25b8 Deploying to redo this deploy.",
        ["redoGreyedChangedSince"] = "Section {number}\u2019s website was changed after you undid this deploy.",
        ["undoChangedSinceTitle"] = "Section {number}\u2019s website was changed after this deploy.",
        ["undoChangedSinceMessage"] = "It now shows a later deploy, so Plantoir did not put it back. Nothing was changed.",
        ["undoChangedSinceNext"] = "To change the website, deploy section {number} again.",
        ["undoNotAnsweredTitle"] = "Section {number}\u2019s website could not be put back.",
        ["undoNotAnsweredMessage"] = "{host} did not answer, so the website still shows this deploy. Nothing in your course was changed.",
        ["undoNotAnsweredNext"] = "Check that you are connected to the internet, then choose Edit \u25b8 Undo Deploy again.",
        ["undoBeforeUnknownMessage"] = "Plantoir could not tell what the website showed before this deploy, so it changed nothing.",
        ["redoNotAnsweredTitle"] = "Section {number}\u2019s website could not be brought back to this deploy.",
        ["redoNotAnsweredMessage"] = "{host} did not answer, so the website still shows what it showed before. Nothing in your course was changed.",
        ["redoNotAnsweredNext"] = "Check that you are connected to the internet, then choose Edit \u25b8 Redo Deploy again.",
    };

    // ---- targets -------------------------------------------------------------------

    internal static bool IsWebsiteTarget(string target) => target.StartsWith(Family + ":", StringComparison.Ordinal);

    /// <summary>The three parts of a <c>website:</c> target (course, <c>section&lt;N&gt;</c>, destination), or null.</summary>
    private static string[]? Parts(string target)
    {
        if (!IsWebsiteTarget(target)) return null;
        string[] parts = target[(Family.Length + 1)..].Split('/');
        return parts.Length == 3 ? parts : null;
    }

    internal static string? DestinationOf(string target) => Parts(target)?[2];

    /// <summary>The course a target names, or null.</summary>
    internal static string? CourseCodeOf(string target) => Parts(target)?[0] is { Length: > 0 } code ? code : null;

    /// <summary>The section number <c>section&lt;N&gt;</c> names: ASCII digits only, as the mac reads it.</summary>
    internal static int? SectionNumberOf(string target)
    {
        if (Parts(target) is not { } parts || !parts[1].StartsWith("section", StringComparison.Ordinal)) return null;
        string number = parts[1]["section".Length..];
        if (number.Length == 0 || !number.All(char.IsAsciiDigit)) return null;
        return int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    // ---- shapes --------------------------------------------------------------------

    /// <summary>A <c>website</c> op as <c>opKinds.external</c> defines it (the mac's <c>UndoDeployStep.shapeIsKnown</c>).</summary>
    internal static bool ShapeIsKnown(UndoOp op)
    {
        if (op.Path is not null || op.Target is not { } target || Parts(target) is not { } parts) return false;
        if (parts[0].Length == 0 || SectionNumberOf(target) is null || !WebHosts.Contains(parts[2])) return false;
        string siteKey = SiteKey(parts[2]);
        if (op.ValueAfter is not { } after || !IsAVersion(after, siteKey)) return false;
        if (op.ValueBefore is not { } before) return false;
        bool beforeKnown = before is UndoJson.Null || IsUnknown(before) || IsAVersion(before, siteKey);
        if (!beforeKnown) return false;
        // keptIn on GitHub Pages, always and alone (#669).
        if (parts[2] == GitHubPages)
        {
            if (op.KeptIn is not { } keptIn || !UndoHeldByZip.IsInTheHeldPlace(keptIn)) return false;
        }
        else if (op.KeptIn is not null)
        {
            return false;
        }
        return op.BeforeCreated is null || parts[2] == "netlify";
    }

    /// <summary>The member a version names its site by, for each web host.</summary>
    internal static string SiteKey(string destination) => destination switch
    {
        "netlify" => "site",
        GitHubPages => "repository",
        _ => "project",
    };

    /// <summary><c>{site, version}</c> (or the host's own member): exactly those two members, each a non-empty string.</summary>
    internal static bool IsAVersion(UndoJson value, string siteKey)
    {
        if (value is not UndoJson.Members members || members.Items.Count != 2) return false;
        return members.Items.TryGetValue(siteKey, out UndoJson? site) && site is UndoJson.Text { Value.Length: > 0 }
            && members.Items.TryGetValue("version", out UndoJson? version) && version is UndoJson.Text { Value.Length: > 0 };
    }

    private static bool IsUnknown(UndoJson? value) => value is UndoJson.Text { Value: UnknownBefore };

    /// <summary>
    /// A <c>folderDeploy</c> op as <c>opKinds.folderDeploy</c> defines it. The
    /// destination is absolute: on Windows with its drive, and the mac's own
    /// form (a path from <c>/</c>) is read the same, as the mac's reader
    /// accepts it.
    /// </summary>
    internal static bool FolderShapeIsKnown(UndoOp op)
    {
        if (op.Path is not null || op.Target is not null || op.From is not null || op.To is not null || op.Blobs.Count > 0) return false;
        if (op.Destination is not { } destination || destination.Contains('\0')) return false;
        bool absolute = (destination.StartsWith('/') && destination.Length > 1) || Path.IsPathFullyQualified(destination);
        if (!absolute) return false;
        if (op.KeptIn is not { } keptIn || !UndoHeldByZip.IsInTheHeldPlace(keptIn)) return false;
        if (op.KeptFiles is null || op.Written is null || op.Added is null) return false;
        foreach ((string path, string sha) in op.KeptFiles.Concat(op.Written))
        {
            if (!IsSafeRelativePath(path) || !UndoFormat.IsBlobName(sha)) return false;
        }
        return op.Added.All(IsSafeRelativePath);
    }

    private static bool IsSafeRelativePath(string path) => !path.Contains('\0') && UndoHeldByZip.IsAPlainRelativePath(path);

    // ---- verdicts ------------------------------------------------------------------

    /// <summary>Undo's check against the version live now (null: none read); <paramref name="stoodIn"/> the one-page version an Undo of a first deploy made live.</summary>
    internal static UndoDeployVerdict UndoVerdictOf(UndoOp op, UndoJson? live, UndoJson? stoodIn)
    {
        if (live is null) return UndoDeployVerdict.ChangedSince;
        UndoJson? before = op.ValueBefore;
        if (UndoJson.Same(live, op.ValueAfter)) return IsUnknown(before) ? UndoDeployVerdict.BeforeUnknown : UndoDeployVerdict.CanUndo;
        if (IsAnEarlierVersion(before) && UndoJson.Same(live, before)) return UndoDeployVerdict.AlreadyBack;
        if (before is UndoJson.Null && stoodIn is not null && UndoJson.Same(live, stoodIn)) return UndoDeployVerdict.AlreadyBack;
        return UndoDeployVerdict.ChangedSince;
    }

    /// <summary>Redo's check against the version live now.</summary>
    internal static UndoDeployVerdict RedoVerdictOf(UndoOp op, UndoJson? live, UndoJson? stoodIn)
    {
        if (live is null) return UndoDeployVerdict.ChangedSince;
        UndoJson? before = op.ValueBefore;
        if (UndoJson.Same(live, op.ValueAfter)) return UndoDeployVerdict.AlreadyRedone;
        if (IsAnEarlierVersion(before) && UndoJson.Same(live, before)) return UndoDeployVerdict.CanRedo;
        if (before is UndoJson.Null && stoodIn is not null && UndoJson.Same(live, stoodIn)) return UndoDeployVerdict.CanRedo;
        return UndoDeployVerdict.ChangedSince;
    }

    private static bool IsAnEarlierVersion(UndoJson? before) => before is not null and not UndoJson.Null && !IsUnknown(before);

    // ---- words ---------------------------------------------------------------------

    /// <summary>The reason line under a greyed Undo Deploy or Redo Deploy, or null when nothing known beforehand stops it; a folder leg is greyed by none.</summary>
    internal static string? GreyedReason(string destination, bool redo, int section, UndoDeploySituation situation)
    {
        if (!WebHosts.Contains(destination)) return null;
        string host = HostName(destination);
        string way = redo ? "redo" : "undo";
        if (!situation.Connected) return Fill(Words[way + "GreyedNoInternet"], section, host);
        if (!situation.TokenInSettings) return Fill(Words[way + "GreyedNoToken"], section, host);
        if (redo) return situation.ChangedAfterTheUndo ? Fill(Words["redoGreyedChangedSince"], section, host) : null;
        if (destination == "netlify" && situation.BeforeCreated is { } created
            && (situation.Now - created).TotalSeconds > NetlifyKeepsDays * 86_400)
            return Fill(Words["undoGreyedTooOld"], section, host);
        return null;
    }

    /// <summary>An alert's title, and its message with the Next line as its own paragraph; null for a target that is not a website's, and for Redo's changed since (greyed beforehand) and before unknown.</summary>
    internal static (string Title, string Message)? AlertWords(UndoDeployAlert alert, bool redo, string target)
    {
        if (SectionNumberOf(target) is not { } section || DestinationOf(target) is not { } destination || !WebHosts.Contains(destination)) return null;
        string host = HostName(destination);
        string prefix;
        switch (alert)
        {
            case UndoDeployAlert.ChangedSince:
                if (redo) return null;
                prefix = "undoChangedSince";
                break;
            case UndoDeployAlert.HostDidNotAnswer:
                prefix = redo ? "redoNotAnswered" : "undoNotAnswered";
                break;
            default:
                if (redo) return null;
                return (Fill(Words["undoNotAnsweredTitle"], section, host), Fill(Words["undoBeforeUnknownMessage"], section, host));
        }
        return (Fill(Words[prefix + "Title"], section, host),
                Fill(Words[prefix + "Message"], section, host) + "\n\n" + Fill(Words[prefix + "Next"], section, host));
    }

    internal static string HostName(string destination) => destination switch
    {
        "netlify" => "Netlify",
        GitHubPages => "GitHub",
        _ => "Cloudflare",
    };

    private static string Fill(string text, int number, string host) =>
        text.Replace("{number}", number.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{host}", host, StringComparison.Ordinal);

    /// <summary>Whether the alert's Undo clears the list (ruling 13): a refusal does; the host's alert does not.</summary>
    internal static bool AlertClearsTheList(UndoDeployAlert alert) => alert != UndoDeployAlert.HostDidNotAnswer;

    // ---- the lines' shapes ---------------------------------------------------------

    /// <summary>A <c>website</c> op as it is written: before left out when not given, <c>beforeCreated</c> and <c>keptIn</c> when there is one.</summary>
    internal static JsonObject WebsiteOp(string target, UndoJson? before, UndoJson after, string? beforeCreated, string? keptIn = null)
    {
        var op = new JsonObject { ["kind"] = UndoOp.External, ["target"] = target };
        if (before is not null) op["before"] = JsonNode.Parse(before.Spelled()!);
        op["after"] = JsonNode.Parse(after.Spelled()!);
        if (beforeCreated is not null) op["beforeCreated"] = beforeCreated;
        if (keptIn is not null) op["keptIn"] = keptIn;
        return op;
    }

    /// <summary>A <c>folderDeploy</c> op as it is written.</summary>
    internal static JsonObject FolderDeployOp(string destination, long? section, string keptIn,
                                              IReadOnlyDictionary<string, string> keptFiles, IReadOnlyDictionary<string, string> written,
                                              IReadOnlyList<string> added)
    {
        var op = new JsonObject { ["kind"] = UndoOp.FolderDeploy, ["destination"] = destination };
        if (section is not null) op["section"] = section.Value;
        op["keptIn"] = keptIn;
        var kept = new JsonObject();
        foreach ((string path, string sha) in keptFiles) kept[path] = sha;
        op["keptFiles"] = kept;
        var wrote = new JsonObject();
        foreach ((string path, string sha) in written) wrote[path] = sha;
        op["written"] = wrote;
        var list = new JsonArray();
        foreach (string path in added) list.Add(path);
        op["added"] = list;
        return op;
    }

    /// <summary>A <c>scheduleRan</c> line: the Schedule Deploy step's seq and the job's name.</summary>
    internal static JsonObject ScheduleRanLine(long seq, string job, DateTimeOffset at) => new()
    {
        ["v"] = 1, ["seq"] = seq, ["event"] = "scheduleRan", ["at"] = UndoMoment.Format(at), ["job"] = job,
    };

    /// <summary>Whether a step set the deploy for later named <paramref name="job"/> (an external op on <c>scheduledDeploy:&lt;job&gt;</c> with a value after it).</summary>
    internal static bool SetsTheScheduledDeploy(UndoStep step, string job)
    {
        string target = UndoScheduledDeployPlaces.Family + job;
        return step.Ops.Any(op => op.Readable && op.Kind == UndoOp.External && op.Target == target
                                  && op.ValueAfter is not null and not UndoJson.Null);
    }
}
