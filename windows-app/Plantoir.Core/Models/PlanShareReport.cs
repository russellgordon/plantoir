using System.Globalization;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// The activity trail's lines for a share of unit plans, a Stop Sharing and a
/// Change Password, from the launcher's machine lines
/// (<c>activityTrail.mustRecord</c>, the mac's <c>PlanShareReport</c>). Never
/// the address, which the machine line carries: its random letters are a line
/// of defence, and the trail goes into problem reports.
/// </summary>
public static class PlanShareReport
{
    // MARK: - Stored properties

    public const string SharedPrefix = "PLANTOIR_PLAN_SHARED:";
    public const string RefusedPrefix = "PLANTOIR_PLAN_REFUSED:";
    public const string StoppedPrefix = "PLANTOIR_PLAN_STOPPED:";
    public const string PasswordSavedPrefix = "PLANTOIR_PLAN_PASSWORD_SAVED:";

    // MARK: - Functions

    /// <summary>The words after a machine line's prefix; null for another line.</summary>
    public static string[]? Words(string prefix, string line)
    {
        int at = line.IndexOf(prefix, StringComparison.Ordinal);
        if (at < 0) return null;
        return line[(at + prefix.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>A line's place on the trail; null when it is not exactly one of the four.</summary>
    public static (ActivityTrail.Event Event, string Line)? From(string line)
    {
        foreach (string prefix in new[] { SharedPrefix, RefusedPrefix, StoppedPrefix, PasswordSavedPrefix })
        {
            if (Words(prefix, line) is not { } words) continue;
            string? said = prefix switch
            {
                SharedPrefix => Shared(words),
                RefusedPrefix => Refused(words),
                StoppedPrefix => Stopped(words),
                _ => PasswordSaved(words),
            };
            if (said is not null) return (EventFor(prefix), said);
        }
        return null;
    }

    /// <summary>The event each of the four lines is recorded as; the runner hands it to <see cref="ActivityTrail.Note"/>.</summary>
    private static ActivityTrail.Event EventFor(string prefix) => prefix switch
    {
        SharedPrefix => ActivityTrail.Event.UnitPlansShared,
        RefusedPrefix => ActivityTrail.Event.UnitPlanShareRefused,
        StoppedPrefix => ActivityTrail.Event.UnitPlanSharingStopped,
        PasswordSavedPrefix => ActivityTrail.Event.UnitPlanPasswordChanged,
        _ => throw new ArgumentOutOfRangeException(nameof(prefix), prefix, "not one of the four lines"),
    };

    /// <summary>Whether a line says the run ended with an address open or not checked (<c>stillOpenSheet</c>).</summary>
    public static bool SaysAnAddressMayBeOpen(string line) =>
        Words(StoppedPrefix, line) is { Length: 4 } stopped && stopped[3] == "unconfirmed"
        || Words(RefusedPrefix, line) is { Length: 2 } refused && refused[1] == "stillOpenWithoutPassword";

    /// <summary>Whether a line is a refusal, or the one the launcher says itself with no machine line (<c>refusals.stillSharing</c>).</summary>
    public static bool IsARefusal(string line) =>
        Words(RefusedPrefix, line) is not null || line.Contains(PlanSharingWording.StillSharing, StringComparison.Ordinal);

    /// <summary>Whether a refusal lists what to fix above it, in the output.</summary>
    public static bool ListsWhatToFix(string line) => Words(RefusedPrefix, line) is { Length: 3 } words && words[1] == "checkFound";

    /// <summary>
    /// A refusal in the contract's words, to follow what did not happen
    /// (<c>oneSheet.failed</c>). Null for one that says no more there:
    /// <c>cloudflareSaidNo</c> points at lines "above", and the rest have an
    /// ending of their own.
    /// </summary>
    public static string? WhyItWasRefused(string line)
    {
        if (Words(RefusedPrefix, line) is not { } words) return IsARefusal(line) ? PlanSharingWording.StillSharing : null;
        return words.ElementAtOrDefault(1) switch
        {
            "checkFound" when words.Length == 3 && Count(words[2]) is { } count =>
                count == 1 ? PlanSharingWording.CheckFoundOne : PlanSharingWording.CheckFound.Replace("{n}", PlanSharing.Written(count)),
            "tooLarge" => PlanSharingWording.TooLarge,
            "noPassword" => PlanSharingWording.NoPassword,
            "listNotShareable" => PlanSharingWording.ListNotShareable,
            "stillSharing" => PlanSharingWording.StillSharing,
            _ => null,
        };
    }

    /// <summary>
    /// Whether a failed run's output says that this computer could not reach
    /// Cloudflare (<c>words.couldNotReachCloudflare</c>): the launcher's own
    /// check of the saved token, Python's or the upload tool's name lookup, or
    /// a request Python could not make.
    /// </summary>
    public static bool SaysCloudflareWasOutOfReach(string output) =>
        output.Contains("could not reach Cloudflare " + FailureExplainer.SavedTokenUnheardMarker, StringComparison.Ordinal)
        || output.Contains("<urlopen error ", StringComparison.Ordinal)
        || output.Contains("getaddrinfo ", StringComparison.Ordinal)
        || FailureExplainer.SaysThereIsNoConnection(output);

    /// <summary>A course code as the machine lines write it, "+" for its space; null for anything that could be a path.</summary>
    private static string? Course(string word)
    {
        if (word.Length is 0 or > 40) return null;
        foreach (char character in word)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '+') return null;
        }
        return word.Replace('+', ' ');
    }

    private static string? Year(string word) => word.Length == 4 && Count(word) is { } year ? PlanSharing.YearLabel(year) : null;

    private static int? Count(string? word) =>
        int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : null;

    internal static string? Shared(string[] words)
    {
        if (words.Length is not (8 or 10) || Course(words[0]) is not { } course || Year(words[1]) is not { } year) return null;
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string word in words[3..])
        {
            string[] parts = word.Split(':', 2);
            if (parts.Length == 2) values[parts[0]] = parts[1];
        }
        if (Count(values.GetValueOrDefault("units")) is not { } units || Count(values.GetValueOrDefault("oldCopies")) is not { } oldCopies) return null;
        bool isProtected = values.GetValueOrDefault("protected") == "yes";
        string line = $"{course} · unit plans for {year} shared to Cloudflare Pages, {(units == 1 ? "1 unit" : $"{units} units")}, "
            + (isProtected ? "with a password" : "open to anyone with the link");
        if (values.GetValueOrDefault("answerKeys") == "out") line += ", answer keys left out";
        if (isProtected) line += values.GetValueOrDefault("failClosed") == "yes" ? ", the plans close if flooded" : ", the plans would open if flooded";
        if (oldCopies > 0) line += ", an earlier copy could not be removed";
        if (Count(values.GetValueOrDefault("documents")) is { } documents && Count(values.GetValueOrDefault("heldBack")) is { } heldBack)
            line += $", {documents} document(s) shared and {heldBack} held back";
        return line;
    }

    private static string? Refused(string[] words)
    {
        if (words.Length is not (2 or 3) || Course(words[0]) is not { } course || Reason(words[1]) is not { } reason) return null;
        if (words.Length == 3)
        {
            if (Count(words[2]) is not { } count) return null;
            reason = reason.Replace("{n}", PlanSharing.Written(count));
        }
        return $"{course} · unit plans not shared: {reason}";
    }

    /// <summary>The reason by its key (<c>unitPlanning.share.refusals</c>).</summary>
    private static string? Reason(string key) => key switch
    {
        "checkFound" => "{n} thing(s) in them needed fixing first",
        "tooLarge" => "a file in them was larger than Cloudflare Pages takes",
        "noPassword" => "no username and password were given",
        "notProtectedYet" => "the address did not yet ask for the password",
        "stillOpenWithoutPassword" => "an address still opened without the password a minute after Cloudflare took it",
        "notAnsweringYet" => "the address did not answer yet",
        "cloudflareSaidNo" => "Cloudflare did not take them",
        "referenceCourse" => "the course is kept for reference",
        "stillSharing" => "they were already being shared",
        "notConfirmed" => "the teacher chose not to share them after reading the lists of files",
        "listNotShareable" => "the list of files to share named a file Plantoir cannot share",
        _ => null,
    };

    internal static string? Stopped(string[] words)
    {
        if (words.Length != 4 || Course(words[0]) is not { } course || Year(words[1]) is not { } year) return null;
        string? outcome = words[3] switch
        {
            "deleted" => "deleted",
            "alreadyGone" => "already gone",
            "failed" => "failed, so the address still works",
            "unconfirmed" => "not confirmed, so the address may still work",
            _ => null,
        };
        return outcome is null ? null : $"{course} · stopped sharing the {year} unit plans ({outcome})";
    }

    private static string? PasswordSaved(string[] words)
    {
        if (words.Length != 3 || Course(words[0]) is not { } course || Year(words[1]) is not { } year) return null;
        string? how = words[2] switch
        {
            "waiting" => ", not in use until they are shared again",
            "notShared" => ", nothing shared yet",
            _ => null,
        };
        return how is null ? null : $"{course} · new password saved for the {year} unit plans{how}";
    }
}
