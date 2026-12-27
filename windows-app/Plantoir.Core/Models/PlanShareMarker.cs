using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>
/// One school year's record of what is shared, <c>plans-&lt;year&gt;.json</c>
/// (<c>unitPlanning.share.markerFile</c>), as <c>share_plan.py</c> wrote it.
/// The bar shows what it says and nothing it remembers itself.
/// </summary>
public sealed record PlanShareMarker(int Year, JsonObject Data)
{
    // MARK: - Computed properties

    public string YearLabel => PlanSharing.YearLabel(Year);
    public string Address => Text("address");
    public bool IsProtected => Truth("protected");

    /// <summary>Whether the teacher last asked for a password, proved or not.</summary>
    public bool AskedForProtection => Text("asked") == "protected" || IsProtected;

    public bool FailClosed => Truth("failClosed");
    public int AnswerKeysLeftOut => Number("answerKeysLeftOut");
    public bool NewPasswordWaiting => Truth("newPasswordWaiting");
    public PlanShareBar Bar => PlanSharing.Bar(Data, null);

    /// <summary>When it was last shared, in this computer's time; null when the marker does not say.</summary>
    public DateTime? LastShared =>
        DateTimeOffset.TryParse(Text("lastShared"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset when)
            ? when.LocalDateTime : null;

    /// <summary>Whether a notice says the plans may still be open.</summary>
    public bool MayStillBeOpen => Bar is PlanShareBar.Stopping or PlanShareBar.StopNotChecked or PlanShareBar.StillOpen;

    // MARK: - Functions

    public string Text(string key) => Data[key] is JsonValue value && value.TryGetValue(out string? text) ? text ?? "" : "";
    public bool Truth(string key) => Data[key] is JsonValue value && value.TryGetValue(out bool answer) && answer;
    public int Number(string key) => Data[key] is JsonValue value && value.TryGetValue(out int number) ? number : 0;

    /// <summary>The marker in a file's bytes; null when it is none, or has no address yet.</summary>
    public static PlanShareMarker? From(byte[] contents, int year)
    {
        if (PlanSharing.ObjectIn(contents) is not { } data) return null;
        var marker = new PlanShareMarker(year, data);
        return marker.Address.Length == 0 ? null : marker;
    }
}

/// <summary>Why a stopped share could not be put back (<c>stopPutsBack.outcomes.notPutBack</c>).</summary>
public enum PlanShareNotPutBackCause
{
    /// <summary>Cloudflare could not be reached, or did not say that it was done.</summary>
    Cloudflare,
    /// <summary>The launcher itself could not start: its own words follow.</summary>
    TheLauncherCouldNotStart,
    /// <summary>A program of the share would not end, or Windows would not say that it had.</summary>
    StillInUse,
}

/// <summary>A banner on the share bar, and what the dialog says when a share ends the same way.</summary>
/// <param name="TryAgain">What its Try Again does; null for no such button.</param>
/// <param name="IsCaution">Whether it wears the caution's symbol: all but the one that says Plantoir is waiting.</param>
public sealed record PlanShareNotice(string Title, IReadOnlyList<string> Lines, PlanShareChoice? TryAgain, bool IsCaution);

/// <summary>The files a share leaves, read; and the notices, questions and lines drawn from them.</summary>
public static partial class PlanSharing
{
    // MARK: - Stored properties

    private static readonly Regex MarkerName = new(@"^plans-([0-9]{4})\.json\z", RegexOptions.CultureInvariant);

    /// <summary>A stopped share's record, and one waiting beside it (<see cref="PlanShareBefore"/>).</summary>
    private static readonly Regex WaitingShareName = new(@"^plans-[0-9]{4}\.before(?:-kept)?\z", RegexOptions.CultureInvariant);

    // MARK: - The files

    /// <summary>
    /// "2026-27", with a plain hyphen (<c>schoolYear</c>): it is the label in
    /// the address, not <see cref="SchoolYear.Label"/>'s with its en dash.
    /// </summary>
    public static string YearLabel(int year) => $"{Written(year)}-{((year + 1) % 100).ToString("D2", CultureInfo.InvariantCulture)}";

    public static string MarkerPath(string courseFolder, int year) =>
        Path.Combine(courseFolder, MarkerFolderName, $"plans-{year.ToString(CultureInfo.InvariantCulture)}.json");

    /// <summary>As <see cref="ReadSharing"/>, byte for byte.</summary>
    public static byte[] ReadSharingBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var contents = new MemoryStream();
        stream.CopyTo(contents);
        return contents.ToArray();
    }

    internal static byte[]? BytesOrNull(string path)
    {
        try { return ReadSharingBytes(path); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static JsonObject? ObjectIn(byte[] contents)
    {
        try
        {
            if (JsonNode.Parse(contents) is not JsonObject found) return null;
            _ = found.Count;   // a key written twice throws here, not in a reader
            return found;
        }
        catch (Exception problem) when (problem is JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Every school year this course shares, newest first. Only
    /// <c>plans-&lt;four digits&gt;.json</c>: one a reference copy moved aside
    /// is no year still shared.
    /// </summary>
    public static IReadOnlyList<PlanShareMarker> Markers(string courseFolder)
    {
        var found = new List<PlanShareMarker>();
        string[] files;
        try { files = Directory.GetFiles(Path.Combine(courseFolder, MarkerFolderName)); }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { return found; }
        foreach (string file in files)
        {
            Match name = MarkerName.Match(Path.GetFileName(file));
            if (!name.Success || BytesOrNull(file) is not { } contents) continue;
            int year = int.Parse(name.Groups[1].Value, CultureInfo.InvariantCulture);
            if (PlanShareMarker.From(contents, year) is { } marker) found.Add(marker);
        }
        found.Sort((one, other) => other.Year.CompareTo(one.Year));
        return found;
    }

    /// <summary>
    /// Writes a whole marker by a temporary file beside it and a replace, so a
    /// reader never meets half of one, asked again while another program holds
    /// it (#1037). False when it could not be.
    /// </summary>
    internal static bool WriteMarker(string path, JsonObject marker)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AgentGuidance.WriteAtomically(path, marker.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            return true;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes the places the teacher settled into the year's marker before the
    /// share's question is answered (<c>rememberedChoices</c>): every other key
    /// stays as found. False when it could not be written, and the share must
    /// then not be told yes.
    /// </summary>
    public static bool WriteChoices(string courseFolder, PlanShareTables tables)
    {
        if (tables.Lists.Year <= 0) return false;
        string path = MarkerPath(courseFolder, tables.Lists.Year);
        JsonObject marker = new();
        if (File.Exists(path))
        {
            if (BytesOrNull(path) is not { } contents || ObjectIn(contents) is not { } found) return false;
            marker = found;
        }
        var previous = new Dictionary<string, string>(StringComparer.Ordinal);
        if (marker["documents"] is JsonObject earlier)
        {
            foreach (var (place, where) in earlier)
            {
                if (where is JsonValue value && value.TryGetValue(out string? text)) previous[place] = text;
            }
        }
        var choices = new JsonObject();
        foreach (var (place, where) in tables.ChoicesToWrite(previous)) choices[place] = where;
        marker["documents"] = choices;
        return WriteMarker(path, marker);
    }

    // MARK: - What the bar says

    /// <summary>
    /// A school year's banner, or null (#1087). An earlier year is never shared
    /// again, so its banner has no Try Again that would.
    /// </summary>
    public static PlanShareNotice? Notice(PlanShareMarker marker, bool isStoppingNow, bool isEarlierYear)
    {
        if (isStoppingNow)
            return new PlanShareNotice(PlanSharingWording.StoppingTitle, new[] { PlanSharingWording.StoppingMessage }, null, IsCaution: false);
        return marker.Bar switch
        {
            PlanShareBar.Stopping => new PlanShareNotice(PlanSharingWording.StopUnconfirmedTitle,
                new[] { PlanSharingWording.StopUnconfirmedMessage, PlanSharingWording.StopUnconfirmedAdvice }, PlanShareChoice.Stop, true),
            PlanShareBar.StopNotChecked => new PlanShareNotice(PlanSharingWording.StopUnconfirmedTitle,
                new[] { PlanSharingWording.StopNotCheckedMessage, PlanSharingWording.StopUnconfirmedAdvice }, PlanShareChoice.Stop, true),
            PlanShareBar.StillOpen => new PlanShareNotice(PlanSharingWording.StillOpenTitle,
                new[] { PlanSharingWording.StillOpenMessage, PlanSharingWording.StillOpenAdvice },
                isEarlierYear ? null : PlanShareChoice.ShareAgain, true),
            _ => null,
        };
    }

    /// <summary>
    /// What the dialog says when a run ends with an address still open
    /// (<c>stillOpenSheet</c>), or null: the banner's words, but the line that
    /// names Try Again, whose button is right there.
    /// </summary>
    public static PlanShareNotice? SheetNotice(string courseFolder, int year)
    {
        foreach (PlanShareMarker marker in Markers(courseFolder))
        {
            if (marker.Year != year) continue;
            if (Notice(marker, isStoppingNow: false, isEarlierYear: false) is not { } notice) return null;
            if (notice.TryAgain != PlanShareChoice.Stop) return notice;
            return notice with { Lines = new[] { notice.Lines[0], PlanSharingWording.KeepsChecking } };
        }
        return null;
    }

    /// <summary>This PC's alone: <c>stopPutsBack.windowsWording.stillInUse</c> (ruling 209.24I).</summary>
    public const string NotPutBackStillInUse = "Something on this PC is still using them. Restart the PC, then open Plantoir. It tries again by itself.";

    /// <summary>
    /// What is said while a stopped share could not be put back: the cause and
    /// the advice in the dialog, on the bar only what may be open. Its Try
    /// Again puts it back, so it names no choice. When the launcher itself could
    /// not start, its own words follow; when something of the run would not end,
    /// the one sentence for that says that Plantoir tries again as well.
    /// </summary>
    public static PlanShareNotice NotPutBackNotice(bool askedForProtection, bool inTheSheet,
                                                   PlanShareNotPutBackCause cause = PlanShareNotPutBackCause.Cloudflare)
    {
        var lines = new List<string> { askedForProtection ? PlanSharingWording.NotPutBackPassword : PlanSharingWording.NotPutBackOpen };
        if (inTheSheet && cause == PlanShareNotPutBackCause.StillInUse)
        {
            lines.Add(PlanSharing.NotPutBackStillInUse);
        }
        else if (inTheSheet)
        {
            if (cause == PlanShareNotPutBackCause.Cloudflare) lines.Add(PlanSharingWording.NotPutBackAdvice);
            lines.Add(PlanSharingWording.NotPutBackKeepsTrying);
        }
        else
        {
            lines.Add(PlanSharingWording.NotPutBackKeepsTryingInTheTab);
        }
        return new PlanShareNotice(PlanSharingWording.NotPutBackTitle, lines, null, IsCaution: true);
    }

    /// <summary>Whether the bar says that the last share did not finish: one put back that nobody cancelled.</summary>
    public static bool SaysTheLastShareDidNotFinish(PlanShareBefore? before) =>
        before is { Phase: PlanSharePhase.PutBack, WasCancelled: false };

    /// <summary><c>courseRowMark</c>: the newest school year that may still be open, or null.</summary>
    public static int? NewestYearStillOpen(IEnumerable<PlanShareMarker> markers)
    {
        int? newest = null;
        foreach (PlanShareMarker marker in markers)
        {
            if (marker.MayStillBeOpen && marker.Year > (newest ?? 0)) newest = marker.Year;
        }
        return newest;
    }

    /// <summary>What a flood of requests does to a protected address; null for one open to anyone.</summary>
    public static string? FloodSentence(PlanShareMarker marker) =>
        !marker.IsProtected ? null : marker.FailClosed ? PlanSharingWording.FloodClosed : PlanSharingWording.FloodOpen;

    /// <summary><c>warningCases</c>: whether the public-address question comes before this choice's share.</summary>
    public static bool Warns(bool? markerAskedForProtection, PlanShareChoice choice) => choice switch
    {
        PlanShareChoice.RemovePassword => true,
        PlanShareChoice.ShareOpen => markerAskedForProtection is null,
        _ => false,
    };

    /// <summary><c>oneSheet.titles</c>: the dialog's one title, by what was pressed, from the start to the end.</summary>
    public static string SheetTitle(PlanShareChoice choice, int year) => (choice switch
    {
        PlanShareChoice.Stop => PlanSharingWording.StoppingSheetTitle,
        PlanShareChoice.ChangePassword => PlanSharingWording.ChangingPasswordSheetTitle,
        _ => PlanSharingWording.SharingSheetTitle,
    }).Replace("{year}", YearLabel(year));

    /// <summary><c>oneSheet.filesButton</c>: Share only when pressing it starts the share.</summary>
    public static string FilesButton(bool passwordQuestionFollows) =>
        passwordQuestionFollows ? PlanSharingWording.ListsContinueButton : PlanSharingWording.ListsShareButton;

    /// <summary><c>oneSheet.failed.says</c>: what did not happen, by what was pressed.</summary>
    public static string WhatDidNotHappen(PlanShareChoice choice, bool wasAlreadyShared) => choice switch
    {
        PlanShareChoice.Stop => PlanSharingWording.StillShared,
        PlanShareChoice.ChangePassword => PlanSharingWording.PasswordNotChanged,
        _ => wasAlreadyShared ? PlanSharingWording.NotSharedAgain : PlanSharingWording.NotShared,
    };

    /// <summary>The lines under the dialog's title while a share runs or is put back (<c>stopPutsBack.steps</c>).</summary>
    /// <param name="checksFirst">Whether it is a share's own run, which checks the plans until it says otherwise (<c>oneSheet.working</c>).</param>
    public static IReadOnlyList<string> StatusLines(IReadOnlyList<PlanShareStep> steps, bool isPuttingBack, bool checksFirst = false)
    {
        if (isPuttingBack)
        {
            return steps.Contains(PlanShareStep.NewVersionWasLive)
                ? new[] { PlanSharingWording.PuttingBack, PlanSharingWording.PuttingBackMinute }
                : new[] { PlanSharingWording.PuttingBack };
        }
        if (steps.Contains(PlanShareStep.ClosingOlderCopy)) return new[] { PlanSharingWording.ClosingOlderCopy };
        if (steps.Contains(PlanShareStep.Sending)) return new[] { PlanSharingWording.SendingThePlans };
        return checksFirst ? new[] { PlanSharingWording.CheckingThePlans } : Array.Empty<string>();
    }

    // MARK: - The questions

    /// <summary><c>stopSharing.questionRows</c>: Stop Sharing's question about one school year's plans; an address that is not known is no row.</summary>
    public static FactsQuestion StopQuestion(string yearLabel, string address)
    {
        var rows = new List<FactsQuestionRow>();
        if (address.Length > 0) rows.Add(new(PlanSharingWording.StopAddressLabel, address));
        rows.Add(new(PlanSharingWording.StopsWorkingLabel, PlanSharingWording.StopsWorkingValue));
        rows.Add(new(PlanSharingWording.StopYourPlansLabel, PlanSharingWording.StopYourPlansValue));
        return new FactsQuestion(PlanSharingWording.StopTitle.Replace("{year}", yearLabel), PlanSharingWording.StopMessage, rows,
                                 PlanSharingWording.StopSharing, StopQuestionWording.CancelButton);
    }

    /// <summary><c>warningSheet</c>: the answer-key row only when a key sits in Shared.</summary>
    public static FactsQuestion WarningQuestion(int shared, int heldBack, int keysInShared)
    {
        var rows = new List<FactsQuestionRow>
        {
            new(PlanSharingWording.CrawlerRowLabel, PlanSharingWording.CrawlerRowValue),
            new(PlanSharingWording.DocumentsRowLabel, PlanSharingWording.DocumentsRowValue
                .Replace("{shared}", Written(shared)).Replace("{heldBack}", Written(heldBack))),
        };
        if (keysInShared > 0)
            rows.Add(new(PlanSharingWording.AnswerKeysRowLabel, (keysInShared == 1 ? PlanSharingWording.AnswerKeysRowValueOne
                : PlanSharingWording.AnswerKeysRowValue).Replace("{n}", Written(keysInShared))));
        rows.Add(new(PlanSharingWording.PasswordRowLabel, PlanSharingWording.PasswordRowValue));
        return new FactsQuestion(PlanSharingWording.CrawlerWarningTitle, PlanSharingWording.CrawlerWarningMessage, rows,
                                 PlanSharingWording.ShareAnyway, StopQuestionWording.CancelButton);
    }

    /// <summary><c>changePasswordCases</c>: the earlier-years row only while an earlier year is still shared.</summary>
    public static FactsQuestion NewPasswordQuestion(bool earlierYearShared)
    {
        var rows = new List<FactsQuestionRow>
        {
            new(PlanSharingWording.AskedForNowLabel, PlanSharingWording.AskedForNowValue),
            new(PlanSharingWording.WhatChangesItLabel, PlanSharingWording.WhatChangesItValue),
        };
        if (earlierYearShared) rows.Add(new(PlanSharingWording.EarlierYearsLabel, PlanSharingWording.EarlierYearsValue));
        return new FactsQuestion(PlanSharingWording.NewPasswordSavedTitle, PlanSharingWording.NewPasswordSavedMessage, rows,
                                 PlanSharingWording.ShareAgain, PlanSharingWording.Later);
    }

    public static string Written(int number) => number.ToString(CultureInfo.InvariantCulture);

    // MARK: - A reference copy

    /// <summary>
    /// Renames every school year's marker aside when a course is made into a
    /// reference course (<c>file-formats.json → unitPlanShared.readOnlyExactly</c>),
    /// as its sections' markers are: never deleted, so the copy cannot reach
    /// this year's plans and their address is still on disk. One another
    /// program holds is asked for again (#1037); one that still cannot be moved
    /// throws, and the course is then not made. The records of a share still to
    /// be put back are the live course's alone, and are removed
    /// (<c>stopPutsBack.beforeFile.inAReferenceCopy</c>, #1181).
    /// </summary>
    /// <param name="stamp">The moment, as <c>yyyy-MM-dd_HHmmss</c>.</param>
    public static void ReleasePlanMarkers(string courseFolder, string stamp)
    {
        string folder = Path.Combine(courseFolder, MarkerFolderName);
        if (!Directory.Exists(folder)) return;
        foreach (string marker in Directory.GetFiles(folder))
        {
            if (WaitingShareName.IsMatch(Path.GetFileName(marker)))
            {
                HeldFiles.WhileHeld(() => File.Delete(marker), marker);
                continue;
            }
            Match name = MarkerName.Match(Path.GetFileName(marker));
            if (!name.Success) continue;
            string kept = Path.Combine(folder, $"plans-{name.Groups[1].Value}.previous-{stamp}.json");
            HeldFiles.WhileHeld(() => File.Move(marker, kept), marker);
        }
    }
}
