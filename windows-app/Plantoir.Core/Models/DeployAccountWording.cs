using System;
using System.Collections.Generic;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// The Account row in Course Settings, the banner for a custom address that is
/// not valid, and what a deploy says when it stops part-way for a token
/// (<c>deployTokens.accountRow</c>, <c>.customAddressNotValid</c>,
/// <c>.partWay</c>; #1129). <c>DeployAccountWordingContractTests</c> compares
/// every word.
/// </summary>
public static class DeployAccountWording
{
    public const string RowLabel = "Account";
    public const string RowConnected = "Cloudflare, connected";
    public const string RowNotSetUp = "Not set up";
    public const string RowExplanation = "Plantoir uses one Cloudflare account for all your courses. You set it up once, in Settings.";
    public const string RowExplanationButton = "About this account";

    public const string CustomAddressTitle = "{place}’s custom address isn’t valid.";
    public const string CustomAddressMessage = "Students cannot reach the website at that address. Correct it in Course Settings.";
    public const string CustomAddressButton = "Course Settings";

    /// <summary>Given to a deploy a teacher watches, so a token is never asked for part-way.</summary>
    public const string PartWayFlag = "--accounts-from-settings";
    public const string PartWayFirstLine = "Plantoir needs your {need} to deploy.";
    public const string PartWaySecondLine = "Add it in Settings.";

    /// <summary>What <c>{need}</c> can be.</summary>
    public static readonly IReadOnlyList<string> PartWayNeeds = new[] { "Netlify token", "Cloudflare token", "Cloudflare Account ID" };

    /// <summary>
    /// The Account row's value: "Not set up" when the one rule finds anything
    /// short for Cloudflare alone, connected when nothing is and the token is
    /// saved, and null (no value) while the token's state is not known.
    /// </summary>
    public static string? RowValue(string? accountId, DeployAccountNeed.TokenState cloudflareToken)
    {
        if (DeployAccountNeed.First(new[] { "cloudflare_pages" }, accountId, cloudflareToken, DeployAccountNeed.TokenState.Unknown) is not null)
            return RowNotSetUp;
        return cloudflareToken == DeployAccountNeed.TokenState.Saved ? RowConnected : null;
    }

    /// <summary>The banner's title for one section, "ICS3U Section 1’s custom address isn’t valid."</summary>
    public static string CustomAddressTitleFor(string courseCode, int section) =>
        CustomAddressTitle.Replace("{place}", $"{courseCode} Section {section}");

    /// <summary>
    /// Whether any website this section deploys to has a SAVED custom address
    /// that cannot be one. A folder has none.
    /// </summary>
    public static bool HasACustomAddressThatIsNotValid(CourseConfiguration saved, int section) =>
        saved.AllDeployDestinations.Any(destination => destination.Type != "local_folder"
            && !CourseConfiguration.CanBeAnAddress(CourseConfiguration.NormalizedCustomDomain(saved.CustomDomain(section, destination.Type))));
}
