using System;
using System.Collections.Generic;

namespace Plantoir.Core.Scripting;

/// <param name="GoOnButton">The main button's words, when they are not Continue.</param>
/// <param name="StopButton">The other button's words, when it stops the whole deploy (#1019, ruling 316) and is not Cancel.</param>
public sealed record CredentialRequest(
    string Name,
    string Title,
    string Explanation,
    string FieldLabel,
    bool IsSecret,
    string LinkAddress,
    string LinkTitle,
    IReadOnlyList<string> Steps,
    string FieldPlaceholder = "",
    string? GoOnButton = null,
    string? StopButton = null);

public static class CredentialRequests
{
    private static readonly string[] CloudflareAccountIDSteps =
    [
        "Open the Cloudflare dashboard linked below, and sign in if you are asked to.",
        "Choose “Workers & Pages” from the list on the left.",
        "Find “Account ID” on the right-hand side, and copy it.",
        "Paste it below. (It is also the long code in your browser's address bar, just after dash.cloudflare.com/.)"
    ];

    public static readonly CredentialRequest NetlifyToken = new(
        Name: "netlifyToken",
        Title: "Connect to Netlify",
        Explanation: "Netlify hosts this section's website for free, and it needs to know that the deploys are coming from you. " +
                     "It does that with an access token — a long code that acts like a password made just for this app. " +
                     "Creating one takes about a minute, and you will not be asked again: it is saved securely on this computer.",
        FieldLabel: "Netlify token",
        FieldPlaceholder: "Paste it here",
        IsSecret: true,
        LinkAddress: "https://app.netlify.com/user/applications#personal-access-tokens",
        LinkTitle: "Open Netlify’s access tokens page",
        Steps:
        [
            "Open the Netlify page linked below, and sign in if you are asked to.",
            "Choose “New access token”.",
            "Describe it as something you will recognise later, such as “Class websites”.",
            "Change the expiry — it starts at 7 days. Set a date after the end of your school year: next July is a safe choice. " +
            "Choose “No expiration” instead if it is offered. An expired token stops your deploys working. " +
            "The next deploy then says the saved token no longer works, and Settings shows whether the saved token still works.",
            "Choose “Generate token”, then copy the long code Netlify shows you — it is only shown once.",
            "Paste it below."
        ]);

    public static readonly CredentialRequest CloudflareToken = new(
        Name: "cloudflareToken",
        Title: "Connect to Cloudflare",
        Explanation: "Cloudflare hosts this section's website for free, and it needs to know that the deploys are coming from you. " +
                     "It does that with an API token — a long code that acts like a password made just for this app. " +
                     "Creating one takes about two minutes, and you will not be asked again: it is saved securely on this computer.",
        FieldLabel: "Cloudflare token",
        FieldPlaceholder: "Paste it here",
        IsSecret: true,
        LinkAddress: "https://dash.cloudflare.com/profile/api-tokens",
        LinkTitle: "Open Cloudflare’s API tokens page",
        Steps:
        [
            "Open the Cloudflare page linked below, and sign in if you are asked to.",
            "Choose “Create Token”, then “Create Custom Token”.",
            "Name it something you will recognise later, such as “Class websites”.",
            "Give it one permission, chosen from the three dropdowns: Account, then Cloudflare Pages, then Edit.",
            "Under “Account Resources”, choose “Include” and then your own account by name. A token that names no account cannot deploy anything, " +
            "and what you get back if you skip this does not mention accounts at all.",
            "Under “TTL”, set the end date to after the end of your school year — next July is a safe choice — or leave it with no end date. " +
            "An expired token stops your deploys working. Plantoir shows the end date in Settings and warns you on the Deploy screen for the last 30 days before it.",
            "Choose “Continue to summary”, then “Create Token”.",
            "Copy the long code Cloudflare shows you — it is only shown once — and paste it below."
        ]);

    /// <summary>
    /// GitHub's token, as page thirty-nine has its sheet (#669, ruling 303.3:
    /// <c>shared-rules.json</c>, <c>githubPages.words</c>). Its link is of the day
    /// this program started; <see cref="GitHubTokenOn"/> gives any day's.
    /// </summary>
    public static readonly CredentialRequest GitHubToken = GitHubTokenOn(DateOnly.FromDateTime(DateTime.Today));

    /// <summary>The same sheet on a day: its link carries the end date to fill in.</summary>
    public static CredentialRequest GitHubTokenOn(DateOnly today) => new(
        Name: "githubToken",
        Title: "Add your GitHub token",
        Explanation: "GitHub keeps each class website in a repository, its word for a folder of files. This token lets Plantoir make them for you.\n\n" +
                     "The website’s files can be seen by anyone on GitHub. A page you hide later may still be found there.\n\n" +
                     "This token can also read, change or delete any other repository you own, private ones too. Keep it private, as you would a password.",
        FieldLabel: "GitHub token",
        IsSecret: true,
        LinkAddress: GitHubTokenLink.Address(today),
        LinkTitle: "Open GitHub’s token page, filled in",
        Steps:
        [
            "Open the GitHub page linked below, and sign in if you are asked to. Most of the form is already filled in, with an end date " + GitHubTokenLink.EndDateInWords(today) + ". " +
            "After that date, deploys stop until you make a new token.",
            "Under “Repository access”, choose “All repositories”. Plantoir makes a new repository for each section, and GitHub lets a token make repositories only with this choice.",
            "Choose “Generate token”.",
            "Copy the long code GitHub shows you before you leave that page.",
            "Paste it below."
        ]);

    public static readonly CredentialRequest CloudflareAccountID = new(
        Name: "cloudflareAccountID",
        Title: "One more thing from Cloudflare",
        Explanation: "The token you just made is allowed to deploy, but not to look up which Cloudflare account it belongs to — " +
                     "so the account's ID is needed as well. This is the only time you will be asked for it.",
        FieldLabel: "Account ID",
        IsSecret: false,
        LinkAddress: "https://dash.cloudflare.com",
        LinkTitle: "Open the Cloudflare dashboard",
        Steps: CloudflareAccountIDSteps);

    public static readonly CredentialRequest CloudflareAccountIDHelp = new(
        Name: "cloudflareAccountIDHelp",
        Title: "Where to find your Account ID",
        Explanation: "Cloudflare gives every account a 32-character ID, and it says which account your class websites are deployed into. " +
                     "It identifies you rather than a class, so you enter it once here and every course deployed to Cloudflare uses it.",
        FieldLabel: "Account ID",
        IsSecret: false,
        LinkAddress: "https://dash.cloudflare.com",
        LinkTitle: "Open the Cloudflare dashboard",
        Steps: CloudflareAccountIDSteps);

    public static readonly CredentialRequest TeacherSurname = new(
        Name: "teacherSurname",
        Title: "Teacher Surname",
        Explanation: "Your surname is used to create a clear, recognizable web address for your students and families (such as mcv4u-s1-2026-quillfeather), " +
                     "and to prevent naming conflicts with other classes. It is saved on this computer and only asked once.",
        FieldLabel: "Surname",
        FieldPlaceholder: "e.g. Quillfeather",
        IsSecret: false,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Type your surname below using letters only (for example, “Quillfeather”).",
            "It will be combined with course codes and the school year to name your class websites."
        ]);

    public static readonly CredentialRequest SiteName = new(
        Name: "siteName",
        Title: "Choose a Website Address",
        Explanation: "Every website deployed to Netlify (*.netlify.app) or Cloudflare Pages (*.pages.dev) needs a unique web address. " +
                     "On Netlify, this name is shared globally with all users across the world.",
        FieldLabel: "Website address",
        IsSecret: false,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Standard address (recommended): <course>-s<section>-<year>-<surname> (e.g. mcv4u-s1-2026-quillfeather)",
            "With school abbreviation: <school>-<course>-s<section>-<year>-<surname> (e.g. jhc-mcv4u-s1-2026-quillfeather)",
            "Use only lowercase letters, numbers, and hyphens."
        ]);

    public static readonly CredentialRequest SiteNameConflict = new(
        Name: "siteNameConflict",
        Title: "Website Address Already Taken",
        Explanation: "That website address is already in use by another site on Netlify. You can add a number suffix or include your school's initials to make it unique.",
        FieldLabel: "Website address",
        IsSecret: false,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Add a number suffix (such as -01, pre-filled below).",
            "Or add your school's initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
            "Use only lowercase letters, numbers, and hyphens."
        ]);

    /// <summary>
    /// A first deploy to GitHub Pages whose name the teacher's account already
    /// uses (#669, ruling 304.7): the sheet Netlify has, with its own first line.
    /// </summary>
    public static readonly CredentialRequest RepositoryNameConflict = new(
        Name: "repositoryNameConflict",
        Title: "Website Address Already Taken",
        Explanation: "You already have a repository with that name on GitHub.",
        FieldLabel: "Website address",
        IsSecret: false,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Add a number suffix (such as -2, pre-filled below).",
            "Or add your school’s initials (e.g. jhc-mcv4u-s1-2026-quillfeather).",
            "Use only lowercase letters, numbers, and hyphens."
        ],
        GoOnButton: WebsiteAddress.UseButton,
        StopButton: WebsiteAddress.StopButton);

    /// <summary>A protected share's username (#709, #824): the contract's words, with this computer's name filled in.</summary>
    public static readonly CredentialRequest UnitPlanUsername = new(
        Name: "unitPlanUsername",
        Title: "Choose a Username for These Plans",
        Explanation: $"Colleagues will be asked for this username and a password before the unit plans open. Choose ones made for them, not the password to your own accounts. Plantoir keeps them securely on this {Plantoir.Core.Models.MachineWord.Name}, so you are asked once.",
        FieldLabel: "Username",
        IsSecret: false,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Type a username of 1 to 32 letters, digits, dots, dashes or underscores.",
            "Give it, and the password you choose next, to the colleagues you plan with."
        ]);

    /// <summary>A protected share's password. Sent exactly as typed, never trimmed.</summary>
    public static readonly CredentialRequest UnitPlanPassword = new(
        Name: "unitPlanPassword",
        Title: "Choose a Password for These Plans",
        Explanation: "Colleagues type this password with the username before the unit plans open. Choose one made for them, 8 to 64 characters, not the password to your own accounts.",
        FieldLabel: "Password",
        IsSecret: true,
        LinkAddress: "",
        LinkTitle: "",
        Steps:
        [
            "Type a password of 8 to 64 letters, digits, spaces or symbols.",
            "Keep a copy somewhere safe to give to colleagues: Plantoir does not show it again."
        ]);

    public static CredentialRequest? MatchPrompt(string prompt)
    {
        string lower = prompt.ToLowerInvariant();
        if (lower.Contains("choose a username"))
            return UnitPlanUsername;
        if (lower.Contains("choose a password"))
            return UnitPlanPassword;
        if (lower.Contains("last name") || lower.Contains("surname"))
            return TeacherSurname;
        if (lower.Contains("choose a different netlify site name") || lower.Contains("different netlify site name"))
            return SiteNameConflict;
        if (lower.Contains("github") && lower.Contains("name") && !lower.Contains("token"))
            return RepositoryNameConflict;
        if (lower.Contains("enter netlify site name") || lower.Contains("netlify site name") || lower.Contains("website name"))
            return SiteName;
        if (lower.Contains("netlify") && (lower.Contains("token") || lower.Contains("personal access")))
            return NetlifyToken;
        if (lower.Contains("cloudflare") && (lower.Contains("account id") || lower.Contains("account")))
            return CloudflareAccountID;
        if (lower.Contains("cloudflare") && lower.Contains("token"))
            return CloudflareToken;
        if (lower.Contains("github") && lower.Contains("token"))
            return GitHubTokenOn(DateOnly.FromDateTime(DateTime.Today));
        return null;
    }
}
