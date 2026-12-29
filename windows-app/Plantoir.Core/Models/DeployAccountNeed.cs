using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// The one rule that greys Deploy when an account or a token is missing, and
/// the words of the banner that says why (<c>contracts/shared-rules.json</c> →
/// <c>deployTokens.deployGreyed</c>; #1129, #921). The mac's
/// <c>DeployAccountNeed</c>.
/// </summary>
public sealed record DeployAccountNeed(DeployAccountNeed.Kind What, DeployTokenDestination Destination)
{
    /// <summary>
    /// What the last answer said about a saved token. Unknown never greys
    /// Deploy; CannotUseAccount is a token that works, but not for the account
    /// in Settings (ruling 209).
    /// </summary>
    public enum TokenState { Unknown, Saved, NotSaved, Refused, CannotUseAccount }

    /// <summary>What is short, by its key in <c>deployGreyed.banners</c>.</summary>
    public enum Kind { AccountAndTokenMissing, AccountIDMissing, TokenMissing, AccountIDNotRight, TokenNotAccepted, TokenCannotUseAccount, BothMissing }

    public string Title => Fill(Words(What).Title);
    public string Message => Fill(Words(What).Message);

    /// <summary>The title and the message as one text, as an assistant and a deploy set for later say it.</summary>
    public string AsText => $"{Title} {Message}".Replace("\n\n", " ");

    /// <summary>Whether what is short is a token rather than the Account ID.</summary>
    public bool IsAboutTheToken => What is Kind.TokenMissing or Kind.TokenNotAccepted or Kind.TokenCannotUseAccount;

    /// <summary>Whether this is what stops a deploy to one kind of destination.</summary>
    public bool IsAbout(string destinationType) => destinationType == DeployTokenAnswer.DestinationType(Destination);

    private string Fill(string words) => DeployTokenWording.Filled(words, ("service", DeployTokenAnswer.ServiceName(Destination)));

    /// <summary>The rule for a course's destinations and what is known of the tokens: what every way to deploy asks.</summary>
    public static DeployAccountNeed? First(IReadOnlyList<CourseConfiguration.DeployDestination> destinations, string? accountId, SavedDeployTokens tokens) =>
        First(destinations.Select(destination => destination.Type).ToList(), accountId, tokens.Cloudflare, tokens.Netlify, tokens.GitHub);

    /// <summary>
    /// The first thing short, or null when Deploy may be pressed.
    /// <paramref name="deployTypes"/> are the course's destinations in its own order.
    /// </summary>
    public static DeployAccountNeed? First(IReadOnlyList<string> deployTypes, string? accountId, TokenState cloudflareToken, TokenState netlifyToken,
                                           TokenState githubToken = TokenState.Unknown)
    {
        bool noAccountId = string.IsNullOrWhiteSpace(accountId);
        if (deployTypes.Contains("cloudflare_pages") && deployTypes.Contains("netlify")
            && noAccountId && cloudflareToken == TokenState.NotSaved && netlifyToken == TokenState.NotSaved)
        {
            return new DeployAccountNeed(Kind.BothMissing, DeployTokenDestination.Cloudflare);
        }
        foreach (string type in deployTypes)
        {
            DeployAccountNeed? need = null;
            if (type == "cloudflare_pages")
            {
                if (noAccountId)
                    return new DeployAccountNeed(cloudflareToken == TokenState.NotSaved ? Kind.AccountAndTokenMissing : Kind.AccountIDMissing, DeployTokenDestination.Cloudflare);
                if (CourseConfiguration.CloudflareAccountProblem(accountId!) is not null)
                    return new DeployAccountNeed(Kind.AccountIDNotRight, DeployTokenDestination.Cloudflare);
                need = TokenNeed(cloudflareToken, DeployTokenDestination.Cloudflare);
            }
            else if (type == "netlify")
            {
                need = TokenNeed(netlifyToken, DeployTokenDestination.Netlify);
            }
            else if (type == "github_pages")
            {
                need = TokenNeed(githubToken, DeployTokenDestination.GitHub);
            }
            if (need is not null) return need;
        }
        return null;
    }

    private static DeployAccountNeed? TokenNeed(TokenState state, DeployTokenDestination destination) => state switch
    {
        TokenState.NotSaved => new DeployAccountNeed(Kind.TokenMissing, destination),
        TokenState.Refused => new DeployAccountNeed(Kind.TokenNotAccepted, destination),
        TokenState.CannotUseAccount => new DeployAccountNeed(Kind.TokenCannotUseAccount, destination),
        _ => null,
    };

    /// <summary>
    /// The state the launcher's answer about the SAVED token leaves; a refused
    /// paste's answer says nothing about it.
    /// </summary>
    public static TokenState StateFrom(DeployTokenAnswer status) => status.Answer switch
    {
        "notSaved" => TokenState.NotSaved,
        "accepted" when status.Saved => TokenState.Saved,
        DeployTokenAnswer.NotCheckedWord when status.Saved => TokenState.Saved,
        "refused" when status.Saved => status.Problem == "tokenCannotUseAccount" ? TokenState.CannotUseAccount : TokenState.Refused,
        _ => TokenState.Unknown,
    };

    /// <summary>A banner's title and message before <c>{service}</c> is filled in.</summary>
    public static (string Title, string Message) Words(Kind kind) => kind switch
    {
        Kind.AccountAndTokenMissing => ("Plantoir needs your Cloudflare account to deploy.",
            "Add your Account ID and token in Settings."),
        Kind.AccountIDMissing => ("Plantoir needs your Cloudflare Account ID to deploy.",
            "Add it in Settings."),
        Kind.TokenMissing => ("Plantoir needs your {service} token to deploy.",
            "Add it in Settings."),
        Kind.AccountIDNotRight => ("The Cloudflare Account ID in Settings isn’t right.",
            "An Account ID is 32 letters and digits. Copy it from Cloudflare again and paste it in Settings."),
        Kind.TokenNotAccepted => ("{service} didn’t accept your token.",
            "It may have expired or been turned off. Change it in Settings."),
        Kind.TokenCannotUseAccount => ("Your {service} token can’t deploy to your account.",
            "Change it in Settings."),
        _ => ("Plantoir needs your Cloudflare and Netlify accounts to deploy.", "Add them in Settings."),
    };
}
