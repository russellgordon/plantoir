using System.Text.Json;
using System.Text.Json.Serialization;

namespace Plantoir.Core.Models;

/// <summary>One thing on a page, as <c>website-check/judgements.js</c> answers for it (#1233; the mac's <c>WebsiteCheckItem</c>).</summary>
/// <param name="State">ok, broken, wait, ask (a video: its host is asked) or notSaid (the host's answer does not settle it).</param>
public sealed record WebsiteCheckItem(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("number")] int Number,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("reason")] string? Reason = null,
    [property: JsonPropertyName("language")] string? Language = null,
    [property: JsonPropertyName("line")] int? Line = null,
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("host")] string? Host = null,
    [property: JsonPropertyName("address")] string? Address = null)
{
    /// <summary>The same thing on another try of the page.</summary>
    [JsonIgnore] public string Identity => $"{Kind}|{Number}|{Line ?? 0}|{Language ?? ""}";
}

/// <summary><c>window.plantoirWebsiteCheck.judge()</c>'s answer.</summary>
/// <param name="LeftOut">What the build could not make ready and has listed itself.</param>
public sealed record WebsiteCheckAnswer(
    [property: JsonPropertyName("ready")] bool Ready,
    [property: JsonPropertyName("leftOut")] int LeftOut,
    [property: JsonPropertyName("items")] IReadOnlyList<WebsiteCheckItem>? Items)
{
    /// <summary>The answer in what <c>ExecuteScriptAsync</c> gives: a JSON text that holds the JSON text the page answered. Null for anything else.</summary>
    public static WebsiteCheckAnswer? Read(string? scriptResult) => ReadThePagesText<WebsiteCheckAnswer>(scriptResult);

    /// <summary>What a script on a page answered as a JSON text, or null.</summary>
    public static T? ReadThePagesText<T>(string? scriptResult) where T : class
    {
        if (string.IsNullOrEmpty(scriptResult)) return null;
        try
        {
            string? text = JsonSerializer.Deserialize<string>(scriptResult);
            return text is null ? null : JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>What a video player's own frame says (<c>website-check/video-player.js</c>).</summary>
public sealed record WebsiteCheckPlayerFacts(
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("video")] bool Video);

/// <summary>What was learned of one page.</summary>
/// <param name="Place">The page's place in the course folder.</param>
/// <param name="WasReached">Whether anything answered at all: false is no connection.</param>
/// <param name="Items">Empty when the page did not arrive, or was not the page it should be, or when all it holds was left out.</param>
/// <param name="LeftOut">What is on the page and is the build's to tell, not the website's.</param>
public sealed record WebsiteCheckPageResult(string Place, bool WasReached, IReadOnlyList<WebsiteCheckItem> Items, int LeftOut = 0)
{
    /// <summary>No row is broken, and something is not known (<c>websiteCheck.outcomes</c>).</summary>
    public bool CouldNotBeChecked
    {
        get
        {
            if (Items.Count == 0) return LeftOut == 0;
            var outcomes = Items.Select(item => WebsiteCheckRules.OutcomeOf(item.State)).ToList();
            return !outcomes.Contains(WebsiteCheckOutcome.Broken) && outcomes.Contains(WebsiteCheckOutcome.Unknown);
        }
    }
}

/// <summary><c>websiteCheck.outcomes</c>.</summary>
public enum WebsiteCheckOutcome { Ok, Broken, Unknown }

/// <summary>Why a check began.</summary>
public enum WebsiteCheckReason
{
    /// <summary>A deploy of this app has just put the website up.</summary>
    Deploy,

    /// <summary>A deploy that ran while Plantoir was not there to check it: a scheduled one.</summary>
    Owed,

    /// <summary>Section ▸ Check Website.</summary>
    Command,
}

/// <summary>How a check ended.</summary>
public abstract record WebsiteCheckEnding
{
    /// <summary>Every page was looked at, as far as each could be.</summary>
    /// <param name="ProblemIds">Only what THIS check found: a row kept for what could not be judged is not counted.</param>
    public sealed record Finished(int Checked, int NotChecked, IReadOnlyList<string> ProblemIds) : WebsiteCheckEnding
    {
        public int Problems => ProblemIds.Count;
    }

    public sealed record Cancelled : WebsiteCheckEnding;

    public sealed record NotReached : WebsiteCheckEnding;
}
