using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>Which host a deploy token is for (#921, mac #696), GitHub Pages included (#669).</summary>
public enum DeployTokenDestination { Netlify, Cloudflare, GitHub }

/// <summary>
/// What <c>deploy.ps1 --token ...</c> answered: one line of JSON in the shape
/// <c>contracts/shared-rules.json</c> → <c>deployTokens.answerShape</c> names.
/// It never holds the token. The mac's <c>DeployTokenAnswer</c>.
/// </summary>
public sealed record DeployTokenAnswer(
    bool Saved, string Answer, string? EndsOn, string? Problem,
    IReadOnlyList<string> Unreachable, IReadOnlyList<string> Unchecked)
{
    /// <summary>
    /// The answer word the app gives a launcher that could not be run, or
    /// answered in another shape: nothing is known about the token then. The
    /// launcher never prints it.
    /// </summary>
    public const string NotAnsweredWord = "notAnswered";

    /// <summary><c>--token saved</c>'s word for a token that is there: the service was not asked (#1129).</summary>
    public const string NotCheckedWord = "notChecked";

    public static readonly DeployTokenAnswer NotAnswered =
        new(false, NotAnsweredWord, null, null, Array.Empty<string>(), Array.Empty<string>());

    /// <summary>The host's name as a teacher reads it.</summary>
    public static string ServiceName(DeployTokenDestination destination) => destination switch
    {
        DeployTokenDestination.Cloudflare => "Cloudflare",
        DeployTokenDestination.GitHub => "GitHub",
        _ => "Netlify",
    };

    /// <summary>What <c>course_config.json</c> calls a destination that uses this service.</summary>
    public static string DestinationType(DeployTokenDestination destination) => destination switch
    {
        DeployTokenDestination.Cloudflare => "cloudflare_pages",
        DeployTokenDestination.GitHub => "github_pages",
        _ => "netlify",
    };

    /// <summary>
    /// The service a destination needs a token for, or null for a folder.
    /// Anything unknown is Netlify, as an absent <c>deploy_target</c> is.
    /// </summary>
    public static DeployTokenDestination? ServiceFor(string destinationType) => destinationType switch
    {
        "local_folder" => null,
        "cloudflare_pages" => DeployTokenDestination.Cloudflare,
        "github_pages" => DeployTokenDestination.GitHub,
        _ => DeployTokenDestination.Netlify,
    };

    /// <summary>What the launcher's <c>--target</c> is given.</summary>
    public static string LauncherTarget(DeployTokenDestination destination) => destination switch
    {
        DeployTokenDestination.Cloudflare => "cloudflare",
        DeployTokenDestination.GitHub => "github",
        _ => "netlify",
    };

    /// <summary>
    /// The answer in a launcher's output, or null when there is none: the last
    /// line that is a JSON object of the right shape. Anything else printed (a
    /// refusal of an argument, say) is passed over.
    /// </summary>
    public static DeployTokenAnswer? Parse(string output)
    {
        DeployTokenAnswer? found = null;
        foreach (string line in (output ?? "").Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith('{') && ReadLine(trimmed) is { } answer) found = answer;
        }
        return found;
    }

    private static DeployTokenAnswer? ReadLine(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            JsonElement read = document.RootElement;
            return new DeployTokenAnswer(
                read.GetProperty("saved").GetBoolean(),
                read.GetProperty("answer").GetString() ?? throw new FormatException("no answer word"),
                TextOf(read, "endsOn"), TextOf(read, "problem"),
                PlacesOf(read, "unreachable"), PlacesOf(read, "unchecked"));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static string? TextOf(JsonElement read, string name) =>
        read.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;

    private static IReadOnlyList<string> PlacesOf(JsonElement read, string name)
    {
        var places = new List<string>();
        if (!read.TryGetProperty(name, out JsonElement listed)) return places;
        foreach (JsonElement place in listed.EnumerateArray())
        {
            places.Add(place.GetString() ?? throw new FormatException("a place that is not text"));
        }
        return places;
    }
}

/// <summary>The four states of <c>deployTokens.endDate.rule</c>.</summary>
public enum DeployTokenEndState { None, Ends, EndsSoon, Ended }

/// <summary>
/// When a token ends (<c>deployTokens.endDate.rule</c>): the instant the
/// service gave, that instant's date in the PC's time zone, and the whole
/// calendar days from today to it (null once it has passed).
/// </summary>
public sealed record DeployTokenEndDate(DeployTokenEndState State, DateOnly? LocalDate, int? DaysLeft)
{
    /// <summary>Under this many days away is a warning; exactly this many is not.</summary>
    public const int WarningDays = 30;

    private static readonly DeployTokenEndDate None = new(DeployTokenEndState.None, null, null);

    /// <summary>
    /// The instant an end date names, or null when it is not a date and time
    /// with seconds and a zone (<c>endDate.reading.rule</c>).
    /// </summary>
    public static DateTimeOffset? InstantFrom(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (!Regex.IsMatch(text, @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]+)?(Z|[+-][0-9]{2}:[0-9]{2})\z")) return null;
        // More of the fraction than .NET keeps is no part of the date.
        string whole = Regex.Replace(text, @"\.[0-9]+", "");
        return DateTimeOffset.TryParseExact(whole, "yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture,
                                            DateTimeStyles.AssumeUniversal, out DateTimeOffset instant)
            ? instant : null;
    }

    /// <summary>The reading of an end date at a moment, in a time zone.</summary>
    public static DeployTokenEndDate Reading(string? endsOn, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        if (InstantFrom(endsOn) is not { } instant) return None;
        DateOnly lastDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);
        if (instant <= now) return new DeployTokenEndDate(DeployTokenEndState.Ended, lastDay, null);
        DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        int daysLeft = lastDay.DayNumber - today.DayNumber;
        return new DeployTokenEndDate(daysLeft < WarningDays ? DeployTokenEndState.EndsSoon : DeployTokenEndState.Ends, lastDay, daysLeft);
    }
}

/// <summary>What read an end date, for the trail line (<c>deployTokens.trail.lines</c>).</summary>
public enum DeployTokenEndSource { Settings, Deploy, ScheduledDeploy }

/// <summary>
/// What a deploy to Cloudflare or GitHub said about its token's end date
/// (<c>PLANTOIR_TOKEN_ENDS:</c>, <c>deployTokens.endDate.marker</c>): a date,
/// null for a token with none, or <see cref="Cleared"/> when the saved token
/// was refused and is gone (#926). Kept so the section's Deploy screen can
/// warn without asking the service each time it opens. One date for each service.
/// </summary>
public sealed record DeployTokenEndReport(DeployTokenDestination Destination, string? EndsOn, bool Cleared)
{
    /// <summary>The services that say when a token ends. Netlify does not.</summary>
    public static readonly IReadOnlyList<DeployTokenDestination> ThatSayWhenATokenEnds =
        new[] { DeployTokenDestination.Cloudflare, DeployTokenDestination.GitHub };

    public const string MarkerPrefix = "PLANTOIR_TOKEN_ENDS:";

    /// <summary>What one line says, or null when it is not in the marker's exact shape.</summary>
    public static DeployTokenEndReport? SaidIn(string? line)
    {
        if (line is null) return null;
        int at = line.IndexOf(MarkerPrefix, StringComparison.Ordinal);
        if (at < 0) return null;
        string[] words = line[(at + MarkerPrefix.Length)..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2) return null;
        foreach (DeployTokenDestination destination in ThatSayWhenATokenEnds)
        {
            if (words[0] != DeployTokenAnswer.LauncherTarget(destination)) continue;
            if (words[1] == "none") return new DeployTokenEndReport(destination, null, false);
            if (words[1] == "cleared") return new DeployTokenEndReport(destination, null, true);
            return DeployTokenEndDate.InstantFrom(words[1]) is null ? null : new DeployTokenEndReport(destination, words[1], false);
        }
        return null;
    }

    /// <summary>The end date kept for a service's token, or empty for none.</summary>
    public static string KeptFor(DeployTokenDestination destination, AppSettings settings) => destination switch
    {
        DeployTokenDestination.Cloudflare => settings.CloudflareTokenEndsOn,
        DeployTokenDestination.GitHub => settings.GitHubTokenEndsOn,
        _ => "",
    };

    /// <summary>
    /// Keeps a report in the app's settings, and writes one trail line when
    /// the kept date CHANGES, dated <paramref name="moment"/> when given. A
    /// cleared token takes its date with it and writes no line. Never the
    /// token. A report older than the one kept is passed over: a night's record
    /// says nothing of a token added since. Called on the thread the app
    /// changes its settings on.
    /// </summary>
    public static void Keep(DeployTokenEndReport said, DeployTokenEndSource source, AppSettings settings, DateTime? moment = null)
    {
        string kept = said.Cleared ? "" : said.EndsOn ?? "";
        DateTime readAt = (moment ?? DateTime.Now).ToUniversalTime();
        // A file's own time may be up to two seconds coarse.
        bool isGitHubs = said.Destination == DeployTokenDestination.GitHub;
        DateTime? knownAt = isGitHubs ? settings.GitHubTokenEndReadAt : settings.CloudflareTokenEndReadAt;
        if (moment is not null && knownAt is { } known && readAt.AddSeconds(2) < known.ToUniversalTime()) return;
        bool isTheSame = KeptFor(said.Destination, settings) == kept;
        if (isGitHubs)
        {
            settings.GitHubTokenEndsOn = kept;
            settings.GitHubTokenEndReadAt = readAt;
        }
        else
        {
            settings.CloudflareTokenEndsOn = kept;
            settings.CloudflareTokenEndReadAt = readAt;
        }
        settings.Save();
        if (isTheSame || said.Cleared) return;
        ActivityTrail.Note(ActivityTrail.Event.CloudflareTokenEndDateLearned, TrailLine(said.Destination, said.EndsOn, source), moment: moment);
    }

    /// <summary>The trail line for a newly kept end date.</summary>
    public static string TrailLine(DeployTokenDestination destination, string? endsOn, DeployTokenEndSource source)
    {
        string service = DeployTokenAnswer.ServiceName(destination);
        string sourceWords = DeployTokenWording.TrailLines[source switch
        {
            DeployTokenEndSource.Deploy => "sourceDeploy",
            DeployTokenEndSource.ScheduledDeploy => "sourceScheduledDeploy",
            _ => "sourceSettings",
        }];
        return string.IsNullOrEmpty(endsOn)
            ? DeployTokenWording.Filled(DeployTokenWording.TrailLines["endDateNone"], ("service", service), ("source", sourceWords))
            : DeployTokenWording.Filled(DeployTokenWording.TrailLines["endDateLearned"], ("service", service), ("date", endsOn), ("source", sourceWords));
    }
}
