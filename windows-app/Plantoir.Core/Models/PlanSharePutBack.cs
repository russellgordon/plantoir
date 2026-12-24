using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Plantoir.Core.Models;

/// <summary>What the share bar or its dialog asked for (<c>deployArguments.planShareCases</c>).</summary>
public enum PlanShareChoice { ShareOpen, ShareProtected, ShareAgain, AddPassword, ChangePassword, RemovePassword, Stop }

/// <summary>What a run of the unit plans' launcher was started to do (<c>quittingWhileWorkIsUnderWay.whileUnitPlansAreShared</c>).</summary>
public enum PlanWork { Sharing, ChangingPassword, Stopping }

/// <summary>What the share bar shows for one school year (<c>unitPlanning.share.barCases</c>).</summary>
public enum PlanShareBar { NotShared, NotPutBack, Stopping, StopNotChecked, StillOpen, Unfinished, Protected, Open }

/// <summary>How far a share had got, from the launcher (<c>stopPutsBack.steps</c>).</summary>
public enum PlanShareStep { HandedOver, Sending, TooLateToCancel, ClosingOlderCopy, PuttingBack, NewVersionWasLive }

/// <summary>The phase of a year's record of the share before (<c>stopPutsBack.beforeFile.phases</c>).</summary>
public enum PlanSharePhase { Asking, Sending, Closing, Stopping, PutBack }

/// <summary>What a pressed Cancel does (<c>stopPutsBack.otherPlanWork.cases</c>).</summary>
public enum PlanShareAfterCancel { NothingRuns, PutBack, CannotBePressed }

/// <summary>
/// The launcher's arguments for a share of unit plans and for putting one
/// back, and the bar's status: <c>unitPlanning.share</c>, the mac's
/// <c>PlanSharing</c> (#709, #824, #992, #1153).
/// </summary>
public static partial class PlanSharing
{
    /// <summary>The course's folder of website records.</summary>
    public const string MarkerFolderName = ".cloudflare_sites";

    /// <summary>
    /// The section a share's work is recorded under. No section is numbered 0,
    /// so the course reads as busy and no section's own deploy is refused by it.
    /// </summary>
    public const int LeaseSection = 0;

    /// <summary>
    /// The text of a file under <see cref="MarkerFolderName"/>, opened so that
    /// it can be replaced or deleted meanwhile: <c>share_plan.py</c> and
    /// <c>deploy.ps1</c> do both to the year's marker and record, at the
    /// moments an open dialog reads them, and a refusal would end a share
    /// there. Every read of either file here goes through this.
    /// </summary>
    public static string ReadSharing(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>What a choice does, for the quit question and for Cancel.</summary>
    public static PlanWork WorkOf(PlanShareChoice choice) => choice switch
    {
        PlanShareChoice.Stop => PlanWork.Stopping,
        PlanShareChoice.ChangePassword => PlanWork.ChangingPassword,
        _ => PlanWork.Sharing,
    };

    /// <summary>What <c>deploy.ps1</c> is asked for one choice. Never a username or a password.</summary>
    public static IReadOnlyList<string> Arguments(
        string courseCode, PlanShareChoice choice, bool includeAnswerKeys, int year, string cloudflareAccountID = "")
    {
        var arguments = new List<string> { courseCode, "--plans" };
        switch (choice)
        {
            case PlanShareChoice.ShareProtected:
            case PlanShareChoice.AddPassword:
                arguments.Add("--protect");
                break;
            case PlanShareChoice.ChangePassword:
                arguments.AddRange(new[] { "--protect", "--change-password", "--password-only" });
                break;
            case PlanShareChoice.RemovePassword:
                arguments.Add("--remove-password");
                break;
            case PlanShareChoice.Stop:
                arguments.Add("--stop-sharing");
                break;
        }
        bool isOpen = choice is PlanShareChoice.ShareOpen or PlanShareChoice.ShareAgain or PlanShareChoice.RemovePassword;
        if (includeAnswerKeys && isOpen) arguments.Add("--include-answer-keys");
        AddYearAndAccount(arguments, year, cloudflareAccountID);
        return arguments;
    }

    /// <summary>What <c>deploy.ps1</c> is asked to put a stopped share back (<c>deployArguments.planPutBackCases</c>).</summary>
    public static IReadOnlyList<string> PutBackArguments(
        string courseCode, int year, bool wasCancelled, bool waits, string cloudflareAccountID = "")
    {
        var arguments = new List<string> { courseCode, "--plans", "--put-back" };
        if (wasCancelled) arguments.Add("--cancelled");
        if (!waits) arguments.Add("--do-not-wait");
        AddYearAndAccount(arguments, year, cloudflareAccountID);
        arguments.Add("--non-interactive");
        return arguments;
    }

    private static void AddYearAndAccount(List<string> arguments, int year, string cloudflareAccountID)
    {
        arguments.Add("--year");
        arguments.Add(year.ToString(CultureInfo.InvariantCulture));
        string account = cloudflareAccountID.Trim();
        if (account.Length == 0) return;
        arguments.Add("--account");
        arguments.Add(account);
    }

    /// <summary>The bar's status, from the year's marker and the record beside it; <c>null</c> for a file that is not there.</summary>
    public static PlanShareBar Bar(JsonObject? marker, PlanSharePhase? before)
    {
        if (before == PlanSharePhase.Sending) return PlanShareBar.NotPutBack;
        if (marker is null || Text(marker, "address").Length == 0) return PlanShareBar.NotShared;
        bool someStillOpen = marker["stillOpen"] is JsonArray { Count: > 0 };
        string state = Text(marker, "state");
        if (state == "stopping") return someStillOpen ? PlanShareBar.Stopping : PlanShareBar.StopNotChecked;
        bool isProtected = IsTrue(marker, "protected");
        string asked = Text(marker, "asked");
        bool askedForProtection = asked.Length > 0 ? asked == "protected" : isProtected;
        if (askedForProtection && someStillOpen) return PlanShareBar.StillOpen;
        if (state == "sending") return PlanShareBar.Unfinished;
        return isProtected ? PlanShareBar.Protected : PlanShareBar.Open;
    }

    /// <summary>
    /// Whether the bar also says that an earlier copy could not be removed.
    /// Not while the share is still to be put back, nor with no address.
    /// </summary>
    public static bool ShowsOldCopies(JsonObject? marker, PlanSharePhase? before)
    {
        if (Bar(marker, before) is PlanShareBar.NotPutBack or PlanShareBar.NotShared) return false;
        return marker!["oldCopies"] is JsonValue value && value.TryGetValue(out int count) && count > 0;
    }

    private static string Text(JsonObject marker, string key) =>
        marker[key] is JsonValue value && value.TryGetValue(out string? text) ? text ?? "" : "";

    private static bool IsTrue(JsonObject marker, string key) =>
        marker[key] is JsonValue value && value.TryGetValue(out bool answer) && answer;
}

/// <summary>
/// A school year's record of the share before, <c>plans-&lt;year&gt;.before</c>,
/// which <c>share_plan.py</c> writes and Plantoir only reads.
/// </summary>
public sealed record PlanShareBefore(PlanSharePhase Phase, bool WasCancelled, bool AskedForProtection, bool LooksOnceMore)
{
    private static readonly Regex RecordName = new(@"^plans-([0-9]{4})\.before\z", RegexOptions.CultureInvariant);

    public static string PathFor(string courseFolder, int year) =>
        Path.Combine(courseFolder, PlanSharing.MarkerFolderName, $"plans-{year.ToString(CultureInfo.InvariantCulture)}.before");

    /// <summary>The record in a text, or <c>null</c> when it is none this app knows.</summary>
    public static PlanShareBefore? From(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject record) return null;
            if (PhaseNamed(record["phase"]?.ToString()) is not { } phase) return null;
            return new PlanShareBefore(
                phase,
                record["cancelled"]?.GetValueKind() == JsonValueKind.True,
                record["asked"]?.ToString() == "protected",
                record["lookOnceMore"]?.GetValueKind() == JsonValueKind.True);
        }
        catch (Exception problem) when (problem is JsonException or ArgumentException)
        {
            return null;
        }
    }

    public static PlanShareBefore? Read(string courseFolder, int year)
    {
        try
        {
            return From(PlanSharing.ReadSharing(PathFor(courseFolder, year)));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Every year's record of a course. One waiting as <c>.before-kept</c> is not among them.</summary>
    public static IReadOnlyDictionary<int, PlanShareBefore> All(string courseFolder)
    {
        var found = new SortedDictionary<int, PlanShareBefore>();
        string folder = Path.Combine(courseFolder, PlanSharing.MarkerFolderName);
        string[] files;
        try
        {
            files = Directory.GetFiles(folder);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return found;
        }
        foreach (string file in files)
        {
            Match name = RecordName.Match(Path.GetFileName(file));
            if (!name.Success) continue;
            int year = int.Parse(name.Groups[1].Value, CultureInfo.InvariantCulture);
            if (Read(courseFolder, year) is { } before) found[year] = before;
        }
        return found;
    }

    /// <summary>Whether a try runs without the teacher asking (<c>stopPutsBack.laterTries</c>).</summary>
    public bool IsDue(bool atTheOpening) => Phase switch
    {
        PlanSharePhase.Sending or PlanSharePhase.Closing => true,
        PlanSharePhase.PutBack => LooksOnceMore && atTheOpening,
        _ => false,
    };

    internal static PlanSharePhase? PhaseNamed(string? name) => name switch
    {
        "asking" => PlanSharePhase.Asking,
        "sending" => PlanSharePhase.Sending,
        "closing" => PlanSharePhase.Closing,
        "stopping" => PlanSharePhase.Stopping,
        "putBack" => PlanSharePhase.PutBack,
        _ => null,
    };
}

/// <summary>
/// One share, Stop Sharing or Change Password while it runs, and what Cancel
/// may still do about it (the mac's <c>PlanShareRunner</c>, the rule only).
/// It is told each console line and reads the year's record itself; it starts
/// and ends nothing. Told from one thread, the window's, and read from any: the
/// updater asks what is under way on a thread of its own.
/// </summary>
public sealed class PlanShareProgress
{
    /// <summary>The launcher's line for a step; never shown in the console.</summary>
    public const string StepPrefix = "PLANTOIR_PLAN_STEP:";

    /// <summary>What a putting back came to (<c>stopPutsBack.outcomes.marker</c>).</summary>
    public const string PutBackPrefix = "PLANTOIR_PLAN_PUT_BACK:";

    private readonly PlanShareChoice _choice;
    private readonly Func<PlanSharePhase?> _phaseInTheFile;
    // A new array for each step, never one changed in place.
    private volatile PlanShareStep[] _steps = Array.Empty<PlanShareStep>();
    private volatile bool _isPuttingBack;
    // Once too late, too late for the rest of the run: a record that cannot be
    // read for a moment never brings Cancel back.
    private volatile bool _wasPastTakingBack;
    private volatile bool _saysItIsStillInUse;

    public PlanShareProgress(PlanShareChoice choice, Func<PlanSharePhase?> phaseInTheFile)
    {
        _choice = choice;
        _phaseInTheFile = phaseInTheFile;
    }

    public PlanShareProgress(PlanShareChoice choice, string courseFolder, int year)
        : this(choice, () => PlanShareBefore.Read(courseFolder, year)?.Phase)
    {
    }

    /// <summary>Set by the caller once its Cancel has started <c>--put-back</c>.</summary>
    public bool IsPuttingBack { get => _isPuttingBack; set => _isPuttingBack = value; }

    public IReadOnlyList<PlanShareStep> Steps => _steps;

    /// <summary>
    /// Whether this run said that a program of the stopped share is still in
    /// the way (<c>outcomes.causeStillInUse</c>): nothing was asked of Cloudflare.
    /// </summary>
    public bool SaysItIsStillInUse => _saysItIsStillInUse;

    private bool IsAShare => PlanSharing.WorkOf(_choice) == PlanWork.Sharing;

    /// <summary>Notes a console line; true when it was a step's, which the console leaves out.</summary>
    public bool Note(string line)
    {
        if (PlanShareReport.Words(PutBackPrefix, line) is { Length: 5 } outcome
            && outcome[2] == "notPutBack" && outcome[4] == "cause:stillInUse") _saysItIsStillInUse = true;
        if (!line.StartsWith(StepPrefix, StringComparison.Ordinal)) return false;
        string[] words = line[StepPrefix.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 2 && StepNamed(words[1]) is { } step) _steps = _steps.Append(step).ToArray();
        return true;
    }

    /// <summary>
    /// Whether it can no longer be put back: the new version is proved, or
    /// Cloudflare is being told to delete. The record says so before the line
    /// can be read. It is this run's own only once a share sends, or once a
    /// Stop Sharing or a Change Password was handed over, or while either is
    /// put back: before that it may be an earlier share's.
    /// </summary>
    public bool IsPastTakingBack
    {
        get
        {
            if (_wasPastTakingBack || _steps.Contains(PlanShareStep.TooLateToCancel)) return true;
            PlanShareStep itsOwnFrom = IsAShare ? PlanShareStep.Sending : PlanShareStep.HandedOver;
            if (!IsPuttingBack && !_steps.Contains(itsOwnFrom)) return false;
            if (_phaseInTheFile() != (IsAShare ? PlanSharePhase.Closing : PlanSharePhase.Stopping)) return false;
            _wasPastTakingBack = true;
            return true;
        }
    }

    /// <summary>Whether a share that failed is putting itself, or an earlier one, back.</summary>
    public bool ThisRunPutsBack
    {
        get
        {
            foreach (PlanShareStep step in Enumerable.Reverse(_steps))
            {
                if (step == PlanShareStep.NewVersionWasLive) continue;
                return step == PlanShareStep.PuttingBack;
            }
            return false;
        }
    }

    /// <summary>Whether Cancel is grey.</summary>
    public bool CancelIsGrey => IsPuttingBack || ThisRunPutsBack || IsPastTakingBack;

    /// <summary>
    /// What a Cancel pressed now does, once the run and everything it started
    /// has ended. A Stop Sharing or a Change Password cancelled before
    /// <c>handedOver</c> has changed nothing, so nothing more runs.
    /// </summary>
    public PlanShareAfterCancel AfterCancel
    {
        get
        {
            if (CancelIsGrey) return PlanShareAfterCancel.CannotBePressed;
            if (!IsAShare && !_steps.Contains(PlanShareStep.HandedOver)) return PlanShareAfterCancel.NothingRuns;
            return PlanShareAfterCancel.PutBack;
        }
    }

    private static PlanShareStep? StepNamed(string name) => name switch
    {
        "handedOver" => PlanShareStep.HandedOver,
        "sending" => PlanShareStep.Sending,
        "tooLateToCancel" => PlanShareStep.TooLateToCancel,
        "closingOlderCopy" => PlanShareStep.ClosingOlderCopy,
        "puttingBack" => PlanShareStep.PuttingBack,
        "newVersionWasLive" => PlanShareStep.NewVersionWasLive,
        _ => null,
    };
}
