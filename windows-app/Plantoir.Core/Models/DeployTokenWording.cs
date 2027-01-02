using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Plantoir.Core.Models;

/// <summary>
/// Every sentence about the teacher's deploy tokens, and which of them an
/// answer shows (<c>contracts/shared-rules.json</c> → <c>deployTokens.words</c>
/// and <c>.shownFor</c>; #921, #924). Said once here for the rows in Settings,
/// the Change Token window and the Deploy screen. The mac's
/// <c>DeployTokenWording</c>; <c>DeployTokenWordingContractTests</c> compares
/// every key.
/// </summary>
public static class DeployTokenWording
{
    public const string SectionHeaderNetlify = "Netlify";

    /// <summary>The destination's own name (<c>githubPages.destination.name</c>), as Cloudflare Pages' heading is.</summary>
    public const string SectionHeaderGitHubPages = "GitHub Pages";
    public const string StatusChecking = "Checking the token…";
    public const string StatusConnected = "Connected to {service}.";
    public const string StatusConnectedEndsOn = "Connected to {service}. The token ends on {date}.";
    public const string StatusConnectedEndsSoon = "Connected to {service}. The token ends on {date}, less than 30 days from now. Make a new one before then.";
    public const string StatusConnectedEnded = "Connected to {service}, though the token's end date, {date}, has passed. Make a new one now.";
    public const string StatusNotConnected = "None yet";
    public const string TokenLabel = "Token";
    public const string StatusRefused = "{service} no longer accepts the saved token. Change it before the next deploy.";
    public const string StatusExpired = "The saved token has expired. Change it before the next deploy.";
    public const string StatusDisabled = "{service} says the saved token is turned off. Change it before the next deploy.";
    public const string StatusCannotUseAccount = "The saved token cannot deploy to the Cloudflare account above. Check its permission and its account, or change it.";
    public const string StatusUnheard = "Plantoir could not reach {service} just now to check the token. It is still saved.";
    public const string StatusNoWorkingFolder = "Open a working folder to check the token.";
    public const string StatusNotAnswered = "Plantoir could not check the {service} token just now. Choose Check Again.";
    public const string ChangeButton = "Change Token…";
    public const string AddButton = "Add Token…";
    public const string RemoveButton = "Remove Token";
    public const string CheckAgainButton = "Check Again";
    public const string RemoveTitle = "Remove the {service} token?";
    public const string RemoveMessage = "Deploys to {service} stop until you add a new token.";
    public const string RemoveScheduledLabel = "Deploys set for later";
    public const string RemoveScheduledValue = "Will not run";
    public const string RemoveConfirm = "Remove";
    public const string ChangeTitle = "Change the {service} Token";
    public const string AddTitle = "Add your {service} token";
    public const string ChangeConfirm = "Save";
    public const string CheckingNewToken = "Checking the new token with {service}…";
    public const string ProblemTokenEmpty = "Paste the token first.";
    public const string ProblemTokenHasSpaces = "What was pasted has a space or a line break inside it. Copy the token again, and paste only the token itself.";
    public const string ProblemTokenNotPlainText = "What was pasted has a character no token has, such as a curly quote. Copy the token again from {service}'s page.";
    public const string ProblemTokenRefused = "{service} did not accept that token. Nothing was changed.";
    public const string ProblemTokenRefusedCloudflare = "Cloudflare did not accept that token. Check that it has the 'Cloudflare Pages - Edit' permission, then try again.";
    public const string ProblemTokenExpired = "That token has already expired. Nothing was changed.";
    public const string ProblemTokenDisabled = "{service} says that token is turned off. Nothing was changed.";
    /// <summary>GitHub only (#1275): the token signs in, and may not make a website.</summary>
    public const string ProblemTokenCannotDoThis = "Your {service} token can’t deploy to your account.\n\n“All repositories” was probably not chosen when the token was made, or the form was filled in without Plantoir’s link.\n\nChoose “All repositories”.";
    public const string ProblemTokenCannotUseAccount = "That token cannot deploy to the Cloudflare account in Settings. Check that it has the 'Cloudflare Pages - Edit' permission and names that account.";
    public const string ProblemUnheard = "Plantoir could not reach {service} to check this token, so it was not saved.\n\nThis {machine} may be offline, or the network may be waiting for you to sign in.\n\nConnect, then choose Save again.";
    public const string ProblemCouldNotSave = "{service} accepted this token, but it could not be saved on this {machine}.\n\nThe {machine}’s {passwordStore}, where passwords are kept, may be locked.\n\nRestart the {machine}, then add the token again.";
    public const string ProblemAccountNotValid = "The Cloudflare Account ID in Settings is not a whole ID, so the token was not checked or saved. Correct the Account ID first.";
    public const string ProblemNotAnswered = "Plantoir could not check that token just now, so nothing was changed. Try again.";
    public const string UnreachableTitle = "That token cannot reach {count} of your class websites.";
    public const string UnreachableTitleOne = "That token cannot reach one of your class websites.";
    /// <summary>
    /// GitHub Pages' own (ruling 321.2): a deploy with a token of another account stops there, where the other two
    /// services make a new website.
    /// </summary>
    public const string UnreachableMessageOnGitHub = "A deploy with it would stop, and nothing would be deployed.";
    public const string LinksValueOnGitHub = "Will keep working";
    public const string UnreachableWhatToDoOnGitHub = "Choose Cancel, sign in to GitHub as {account}, and make a new token there";
    public const string SitesNotCheckedMessageOnGitHub = "GitHub accepted the token. If it belongs to a different GitHub account, a deploy with it would stop, and nothing would be deployed.";
    public const string UnreachableMessage = "A deploy with it would make a new website at a new address.";
    public const string WebsiteLabel = "Website";
    public const string WebsitesLabel = "Websites";
    public const string LinksLabel = "Students’ links";
    public const string LinksValue = "Would stop working";
    public const string CauseLabel = "Likely cause";
    public const string UnreachableCause = "The token belongs to another {service} account";
    public const string SitesNotCheckedTitle = "Plantoir could not check {count} of your class websites.";
    public const string SitesNotCheckedTitleOne = "Plantoir could not check one of your class websites.";
    public const string SitesNotCheckedMessage = "{service} accepted the token. If it belongs to a different {service} account, a deploy with it would make a new website at a new address.";
    public const string SitesNotCheckedCause = "{service} is slow, or not answering properly just now";
    public const string WhatToDoLabel = "What to do";
    public const string SitesNotCheckedWhatToDo = "Try again. If that fails, use the token if it is from the same {service} account";
    public const string TryAgainButton = "Try Again";
    public const string CancelButton = "Cancel";
    public const string UseNewToken = "Use the New Token";
    public const string PlaceSection = "{course} section {section}";
    public const string PlaceUnitPlans = "{course} unit plans for {year}";
    public const string DeployScreenEndsSoon = "The {service} token ends on {date}. Make a new one and change it in {deployingSettings} before then.";
    public const string DeployScreenEnded = "The {service} token ended on {date}, so deploys to {service} will stop. Change it in {deployingSettings}.";
    public const string OpenSettingsButton = "Open Settings…";

    /// <summary>Where Windows keeps passwords (<c>placeholders.passwordStore.windows</c>).</summary>
    public const string PasswordStoreOnWindows = "Credential Manager";

    /// <summary>Every sentence by its contract key, for the test that pins them.</summary>
    public static readonly IReadOnlyDictionary<string, string> EveryKey = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sectionHeaderNetlify"] = SectionHeaderNetlify,
        ["statusChecking"] = StatusChecking,
        ["statusConnected"] = StatusConnected,
        ["statusConnectedEndsOn"] = StatusConnectedEndsOn,
        ["statusConnectedEndsSoon"] = StatusConnectedEndsSoon,
        ["statusConnectedEnded"] = StatusConnectedEnded,
        ["statusNotConnected"] = StatusNotConnected,
        ["tokenLabel"] = TokenLabel,
        ["statusRefused"] = StatusRefused,
        ["statusExpired"] = StatusExpired,
        ["statusDisabled"] = StatusDisabled,
        ["statusCannotUseAccount"] = StatusCannotUseAccount,
        ["statusUnheard"] = StatusUnheard,
        ["statusNoWorkingFolder"] = StatusNoWorkingFolder,
        ["statusNotAnswered"] = StatusNotAnswered,
        ["changeButton"] = ChangeButton,
        ["addButton"] = AddButton,
        ["removeButton"] = RemoveButton,
        ["checkAgainButton"] = CheckAgainButton,
        ["removeTitle"] = RemoveTitle,
        ["removeMessage"] = RemoveMessage,
        ["removeScheduledLabel"] = RemoveScheduledLabel,
        ["removeScheduledValue"] = RemoveScheduledValue,
        ["removeConfirm"] = RemoveConfirm,
        ["changeTitle"] = ChangeTitle,
        ["addTitle"] = AddTitle,
        ["changeConfirm"] = ChangeConfirm,
        ["checkingNewToken"] = CheckingNewToken,
        ["problemTokenEmpty"] = ProblemTokenEmpty,
        ["problemTokenHasSpaces"] = ProblemTokenHasSpaces,
        ["problemTokenNotPlainText"] = ProblemTokenNotPlainText,
        ["problemTokenRefused"] = ProblemTokenRefused,
        ["problemTokenRefusedCloudflare"] = ProblemTokenRefusedCloudflare,
        ["problemTokenExpired"] = ProblemTokenExpired,
        ["problemTokenDisabled"] = ProblemTokenDisabled,
        ["problemTokenCannotUseAccount"] = ProblemTokenCannotUseAccount,
        ["problemTokenCannotDoThis"] = ProblemTokenCannotDoThis,
        ["problemUnheard"] = ProblemUnheard,
        ["problemCouldNotSave"] = ProblemCouldNotSave,
        ["problemAccountNotValid"] = ProblemAccountNotValid,
        ["problemNotAnswered"] = ProblemNotAnswered,
        ["unreachableTitle"] = UnreachableTitle,
        ["unreachableTitleOne"] = UnreachableTitleOne,
        ["unreachableMessage"] = UnreachableMessage,
        ["websiteLabel"] = WebsiteLabel,
        ["websitesLabel"] = WebsitesLabel,
        ["linksLabel"] = LinksLabel,
        ["linksValue"] = LinksValue,
        ["causeLabel"] = CauseLabel,
        ["unreachableCause"] = UnreachableCause,
        ["sitesNotCheckedTitle"] = SitesNotCheckedTitle,
        ["sitesNotCheckedTitleOne"] = SitesNotCheckedTitleOne,
        ["sitesNotCheckedMessage"] = SitesNotCheckedMessage,
        ["sitesNotCheckedCause"] = SitesNotCheckedCause,
        ["whatToDoLabel"] = WhatToDoLabel,
        ["sitesNotCheckedWhatToDo"] = SitesNotCheckedWhatToDo,
        ["unreachableMessageOnGitHub"] = UnreachableMessageOnGitHub,
        ["linksValueOnGitHub"] = LinksValueOnGitHub,
        ["unreachableWhatToDoOnGitHub"] = UnreachableWhatToDoOnGitHub,
        ["sitesNotCheckedMessageOnGitHub"] = SitesNotCheckedMessageOnGitHub,
        ["tryAgainButton"] = TryAgainButton,
        ["cancelButton"] = CancelButton,
        ["useNewToken"] = UseNewToken,
        ["placeSection"] = PlaceSection,
        ["placeUnitPlans"] = PlaceUnitPlans,
        ["deployScreenEndsSoon"] = DeployScreenEndsSoon,
        ["deployScreenEnded"] = DeployScreenEnded,
        ["openSettingsButton"] = OpenSettingsButton,
    };

    /// <summary>The activity trail's lines about the tokens (<c>deployTokens.trail.lines</c>).</summary>
    public static readonly IReadOnlyDictionary<string, string> TrailLines = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["changed"] = "Settings ▸ Deploying — changed the {service} token",
        ["changedUnchecked"] = "Settings ▸ Deploying — changed the {service} token, though {count} class website(s) could not be checked",
        ["changedAnyway"] = "Settings ▸ Deploying — changed the {service} token, though it cannot reach {count} class website(s)",
        ["removed"] = "Settings ▸ Deploying — removed the {service} token",
        ["refused"] = "Settings ▸ Deploying — a new {service} token was not saved: {problem}",
        ["keptOld"] = "Settings ▸ Deploying — kept the old {service} token, because the new one cannot reach {count} class website(s)",
        ["endDateLearned"] = "The {service} token's end date is now {date}, as {source} read it",
        ["endDateNone"] = "The {service} token has no end date, as {source} read it",
        ["sourceSettings"] = "Settings ▸ Deploying",
        ["sourceDeploy"] = "a deploy",
        ["sourceScheduledDeploy"] = "a scheduled deploy",
    };

    /// <summary>
    /// A sentence with its placeholders filled in: the values given, then this
    /// platform's own words, which every sentence takes the same way.
    /// </summary>
    public static string Filled(string sentence, params (string Name, string Value)[] values)
    {
        foreach (var (name, value) in values) sentence = sentence.Replace("{" + name + "}", value);
        return MachineWord.Fill(sentence)
            .Replace("{deployingSettings}", DeployingSettings.Place)
            .Replace("{passwordStore}", PasswordStoreOnWindows);
    }

    private static string For(string sentence, DeployTokenDestination destination) =>
        Filled(sentence, ("service", DeployTokenAnswer.ServiceName(destination)));

    /// <summary>The date a teacher reads, as the app's other lists write one.</summary>
    public static string ShownDate(DateOnly date, CultureInfo? culture = null) =>
        date.ToString("d MMMM yyyy", culture ?? CultureInfo.CurrentCulture);

    /// <summary>What a token's own line says for a check's answer.</summary>
    public static string StatusLine(DeployTokenAnswer answer, DeployTokenDestination destination,
                                    DateTimeOffset now, TimeZoneInfo timeZone, CultureInfo? culture = null)
    {
        switch (answer.Answer)
        {
            case DeployTokenAnswer.NotAnsweredWord: return For(StatusNotAnswered, destination);
            case "notSaved": return For(StatusNotConnected, destination);
            case "refused":
                return For(answer.Problem switch
                {
                    "tokenExpired" => StatusExpired,
                    "tokenDisabled" => StatusDisabled,
                    "tokenCannotUseAccount" => StatusCannotUseAccount,
                    _ => StatusRefused,
                }, destination);
            case "accepted":
                var end = DeployTokenEndDate.Reading(answer.EndsOn, now, timeZone);
                if (end.LocalDate is not { } lastDay) return For(StatusConnected, destination);
                return Filled(end.State switch
                {
                    // Accepted although its end date has passed: a clock set
                    // wrong, or a service that is late to stop it.
                    DeployTokenEndState.Ended => StatusConnectedEnded,
                    DeployTokenEndState.EndsSoon => StatusConnectedEndsSoon,
                    _ => StatusConnectedEndsOn,
                }, ("service", DeployTokenAnswer.ServiceName(destination)), ("date", ShownDate(lastDay, culture)));
            default: return For(StatusUnheard, destination);
        }
    }

    /// <summary>
    /// Whether an answer turns away the token itself, so the box it was pasted
    /// in is marked: not a service that did not answer, a website that could
    /// not be asked about, or a token that could not be saved.
    /// </summary>
    public static bool RefusesTheToken(DeployTokenAnswer answer) =>
        !answer.Saved && answer.Problem is "tokenEmpty" or "tokenHasSpaces" or "tokenNotPlainText" or "tokenRefused"
            or "tokenExpired" or "tokenDisabled" or "tokenCannotUseAccount" or "tokenCannotDoThis";

    /// <summary>
    /// What is said under the box when a save did not keep the new token, or
    /// null when there is nothing to say there: it was saved, or the answer
    /// opens a question of its own (<see cref="QuestionFor"/>).
    /// </summary>
    public static string? SheetProblem(DeployTokenAnswer answer, DeployTokenDestination destination)
    {
        if (answer.Saved) return null;
        if (answer.Answer == DeployTokenAnswer.NotAnsweredWord) return For(ProblemNotAnswered, destination);
        return answer.Problem switch
        {
            "tokenEmpty" => For(ProblemTokenEmpty, destination),
            "tokenHasSpaces" => For(ProblemTokenHasSpaces, destination),
            "tokenNotPlainText" => For(ProblemTokenNotPlainText, destination),
            "tokenRefused" => For(destination == DeployTokenDestination.Cloudflare ? ProblemTokenRefusedCloudflare : ProblemTokenRefused, destination),
            "tokenExpired" => For(ProblemTokenExpired, destination),
            "tokenDisabled" => For(ProblemTokenDisabled, destination),
            "tokenCannotUseAccount" => For(ProblemTokenCannotUseAccount, destination),
            "tokenCannotDoThis" => For(ProblemTokenCannotDoThis, destination),
            "couldNotSave" => For(ProblemCouldNotSave, destination),
            "accountNotValid" => For(ProblemAccountNotValid, destination),
            "tokenCannotReachSites" or "sitesNotChecked" => null,
            _ => For(ProblemUnheard, destination),
        };
    }

    /// <summary>
    /// The question a save's answer opens, or null when it opens none. <paramref name="recordedAccount"/> is the GitHub
    /// account the first website out of reach was made with (<see cref="DeployTokenRecordedAccount"/>).
    /// </summary>
    public static FactsQuestion? QuestionFor(DeployTokenAnswer answer, DeployTokenDestination destination, string? recordedAccount = null) =>
        answer.Saved ? null : answer.Problem switch
        {
            "tokenCannotReachSites" => UnreachableQuestion(answer.Unreachable, destination, recordedAccount),
            "sitesNotChecked" => SitesNotCheckedQuestion(answer.Unchecked, destination),
            _ => null,
        };

    /// <summary>
    /// "ICS3U section 2" for the launcher's "ICS3U/2", and "MPM2D unit plans
    /// for 2026" for its "MPM2D/plans-2026"; any other shape as it came.
    /// </summary>
    public static string Place(string courseAndSection)
    {
        const string plans = "plans-";
        string[] parts = courseAndSection.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return courseAndSection;
        return parts[1].StartsWith(plans, StringComparison.Ordinal)
            ? Filled(PlaceUnitPlans, ("course", parts[0]), ("year", parts[1][plans.Length..]))
            : Filled(PlaceSection, ("course", parts[0]), ("section", parts[1]));
    }

    /// <summary>Remove Token's question.</summary>
    public static FactsQuestion RemoveQuestion(DeployTokenDestination destination) => new(
        For(RemoveTitle, destination), For(RemoveMessage, destination),
        new[] { new FactsQuestionRow(RemoveScheduledLabel, RemoveScheduledValue) },
        RemoveConfirm, CancelButton);

    /// <summary>The question when a new token cannot reach some class websites.</summary>
    public static FactsQuestion UnreachableQuestion(IReadOnlyList<string> places, DeployTokenDestination destination, string? recordedAccount = null)
    {
        bool isGitHub = destination == DeployTokenDestination.GitHub;
        var rows = new List<FactsQuestionRow>
        {
            WebsitesRow(places),
            new FactsQuestionRow(LinksLabel, isGitHub ? LinksValueOnGitHub : LinksValue),
            new FactsQuestionRow(CauseLabel, For(UnreachableCause, destination)),
        };
        if (isGitHub && recordedAccount is not null)
            rows.Add(new FactsQuestionRow(WhatToDoLabel, Filled(UnreachableWhatToDoOnGitHub, ("account", recordedAccount))));
        string title = places.Count == 1 ? UnreachableTitleOne : Filled(UnreachableTitle, ("count", places.Count.ToString(CultureInfo.InvariantCulture)));
        return new FactsQuestion(title, isGitHub ? UnreachableMessageOnGitHub : UnreachableMessage, rows, UseNewToken, CancelButton);
    }

    /// <summary>
    /// The question when some class websites gave no usable answer (#925): Try
    /// Again first, and Use the New Token when trying again never helps.
    /// </summary>
    public static FactsQuestion SitesNotCheckedQuestion(IReadOnlyList<string> places, DeployTokenDestination destination)
    {
        var rows = new List<FactsQuestionRow>();
        if (places.Count > 0) rows.Add(WebsitesRow(places));
        rows.Add(new FactsQuestionRow(CauseLabel, For(SitesNotCheckedCause, destination)));
        rows.Add(new FactsQuestionRow(WhatToDoLabel, For(SitesNotCheckedWhatToDo, destination)));
        string title = places.Count > 1 ? Filled(SitesNotCheckedTitle, ("count", places.Count.ToString(CultureInfo.InvariantCulture))) : SitesNotCheckedTitleOne;
        string message = destination == DeployTokenDestination.GitHub ? SitesNotCheckedMessageOnGitHub : For(SitesNotCheckedMessage, destination);
        return new FactsQuestion(title, message, rows, TryAgainButton, CancelButton, UseNewToken);
    }

    private static FactsQuestionRow WebsitesRow(IReadOnlyList<string> places) =>
        new(places.Count == 1 ? WebsiteLabel : WebsitesLabel, string.Join("\n", places.Select(Place)));

    /// <summary>
    /// The warning a section's Deploy screen shows, or null: only for a kept
    /// end date under 30 days away or past.
    /// </summary>
    public static string? DeployScreenWarning(DeployTokenDestination destination, string keptEndsOn, DateTimeOffset now, TimeZoneInfo timeZone, CultureInfo? culture = null)
    {
        var end = DeployTokenEndDate.Reading(keptEndsOn, now, timeZone);
        if (end.LocalDate is not { } lastDay) return null;
        string service = DeployTokenAnswer.ServiceName(destination);
        return end.State switch
        {
            DeployTokenEndState.EndsSoon => Filled(DeployScreenEndsSoon, ("service", service), ("date", ShownDate(lastDay, culture))),
            DeployTokenEndState.Ended => Filled(DeployScreenEnded, ("service", service), ("date", ShownDate(lastDay, culture))),
            _ => null,
        };
    }

    /// <summary>
    /// Every warning for a course that deploys to <paramref name="destinationTypes"/>, a paragraph for each service, or
    /// null for none. Never about <paramref name="alreadyAskedFor"/>, whose own banner asks for its token.
    /// </summary>
    public static string? DeployScreenWarnings(
        IReadOnlyList<string> destinationTypes, DeployTokenDestination? alreadyAskedFor, AppSettings settings,
        DateTimeOffset now, TimeZoneInfo timeZone, CultureInfo? culture = null)
    {
        var warnings = new List<string>();
        foreach (DeployTokenDestination destination in DeployTokenEndReport.ThatSayWhenATokenEnds)
        {
            if (destination == alreadyAskedFor || !destinationTypes.Contains(DeployTokenAnswer.DestinationType(destination))) continue;
            string kept = DeployTokenEndReport.KeptFor(destination, settings);
            if (DeployScreenWarning(destination, kept, now, timeZone, culture) is { } warning) warnings.Add(warning);
        }
        return warnings.Count == 0 ? null : string.Join("\n\n", warnings);
    }
}
