using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// The Account row in Course Settings, the banner for a custom domain that is
/// not valid, and what a deploy says when it stops part-way for a token
/// (<c>deployTokens.accountRow</c>, <c>.customAddressNotValid</c>,
/// <c>.partWay</c>; #1129). <c>DeployAccountWordingContractTests</c> compares
/// every word.
/// </summary>
public static class DeployAccountWording
{
    public const string RowLabel = "Account";
    public const string RowConnected = "{service}, connected";
    public const string RowNotSetUp = "Not set up";
    public const string RowExplanation = "Plantoir uses one {service} account for all your courses. You set it up once, in Settings.";
    public const string RowExplanationBoth = "Plantoir uses one Cloudflare account and one Netlify account for all your courses. You set them up once, in Settings.";
    public const string RowExplanationButton = "About this account";

    public const string CustomAddressTitle = "{place}’s custom domain isn’t valid.";
    public const string CustomAddressMessage = "Students cannot reach the website at that address. Correct it in Course Settings.";
    public const string CustomAddressButton = "Open Course Settings";

    /// <summary>Given to a deploy a teacher watches, so a token is never asked for part-way.</summary>
    public const string PartWayFlag = "--accounts-from-settings";
    public const string PartWayFirstLine = "Plantoir needs your {need} to deploy.";
    public const string PartWaySecondLine = "Add it in Settings.";

    /// <summary>What <c>{need}</c> can be.</summary>
    public static readonly IReadOnlyList<string> PartWayNeeds = new[] { "Netlify token", "Cloudflare token", "GitHub token", "Cloudflare Account ID" };

    /// <summary>
    /// The Account row's value: "Not set up" when the one rule finds anything
    /// short for the row's own service alone, connected when nothing is and the token is
    /// saved, and null (no value) while the token's state is not known.
    /// </summary>
    public static string? RowValue(DeployTokenDestination destination, string? accountId, SavedDeployTokens tokens)
    {
        string type = DeployTokenAnswer.DestinationType(destination);
        if (DeployAccountNeed.First(new[] { type }, accountId, tokens.Cloudflare, tokens.Netlify, tokens.GitHub) is not null)
            return RowNotSetUp;
        return tokens.StateOf(destination) == DeployAccountNeed.TokenState.Saved
            ? RowConnected.Replace("{service}", DeployTokenAnswer.ServiceName(destination))
            : null;
    }

    /// <summary>
    /// What the row's info button says: its own service, or both when the
    /// course deploys to both. GitHub's row always says its own: the sentence
    /// for two names Cloudflare and Netlify.
    /// </summary>
    public static string RowExplanationFor(DeployTokenDestination destination, IReadOnlyCollection<string> deployTypes) =>
        destination != DeployTokenDestination.GitHub && deployTypes.Contains("cloudflare_pages") && deployTypes.Contains("netlify")
            ? RowExplanationBoth
            : RowExplanation.Replace("{service}", DeployTokenAnswer.ServiceName(destination));

    /// <summary>The banner's title for one section, "ICS3U Section 1’s custom domain isn’t valid."</summary>
    public static string CustomAddressTitleFor(string courseCode, int section) =>
        CustomAddressTitle.Replace("{place}", $"{courseCode} Section {section}");

    /// <summary>
    /// Whether any website this section deploys to has a SAVED custom domain
    /// that cannot be an address, and the section has been deployed there.
    /// Worked out each time, so the banner stays until the domain is corrected
    /// or removed (ruling 154). A folder has none.
    /// </summary>
    public static bool HasACustomAddressThatIsNotValid(CourseConfiguration saved, Course course, int section) =>
        saved.AllDeployDestinations.Any(destination => destination.Type != "local_folder"
            && !CourseConfiguration.CanBeAnAddress(CourseConfiguration.NormalizedCustomDomain(saved.CustomDomain(section, destination.Type)))
            && DeployCommand.HasDeployedBefore(section, course, destination.Type));
}
