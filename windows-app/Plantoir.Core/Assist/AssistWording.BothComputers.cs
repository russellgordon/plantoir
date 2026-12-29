using System;
using System.Collections.Generic;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Assist;

/// <summary>
/// The assistant's sentences the owner settled for both computers: three of
/// ruling 283, the card of ruling 286.1, and the pairs that differed only in the apostrophe (ruling
/// 211.F3) or in the computer's name (211.19). Each is one key of
/// <c>assist-wording.json</c> → <c>wording</c>; what a platform says its own way
/// is a placeholder there, recorded in <c>shared-rules.json</c> →
/// <c>specialNames.platformWording</c>. <c>place</c> is the course and section,
/// as "ICS3U Section 1".
/// </summary>
public static partial class AssistWording
{
    /// <summary><c>platformWording.awakeThen.placeholder</c>; said as <see cref="ScheduledDeploy.AwakeThenWithTheLidOpen"/>.</summary>
    private const string AwakeThenPlaceholder = "{awakeThen}";

    /// <summary><c>platformWording.assistantSettings.placeholder</c>.</summary>
    private const string AssistantSettingsPlaceholder = "{assistantSettings}";

    /// <summary><c>platformWording.assistantSettings.windows</c>: a Mac says "Plantoir" for "File".</summary>
    private const string AssistantSettingsOnThisPlatform = "File ▸ Settings ▸ Assistant";

    // The three below are the contract's text, placeholders and all
    // (`{place}` is the contract's `{course} Section {section}`).
    private const string ScheduledDeployNeedsTheComputerAwakeContract =
        "This {machine} has to be {awakeThen} Plantoir cannot wake it up. To cancel the deploy, ask me.";

    private const string ScheduleDeployCardContract =
        "Set this {machine} to deploy {place} to {destination} at {moment}. It has to be {awakeThen} Plantoir cannot wake it up.";

    private const string StopAskingOfferContract =
        "You have said yes to 15 of my plans now. If you would rather I just did what you ask, there is a switch " +
        "for it in {assistantSettings} — “Ask me before changing anything”. You can turn it back on there whenever " +
        "you like, and “Undo that” still takes back anything I do. I always ask before deploying.";

    private static string SaidOnThisPlatform(string sentence) =>
        MachineWord.Fill(sentence)
            .Replace(AwakeThenPlaceholder, ScheduledDeploy.AwakeThenWithTheLidOpen, StringComparison.Ordinal)
            .Replace(AssistantSettingsPlaceholder, AssistantSettingsOnThisPlatform, StringComparison.Ordinal);

    /// <summary>
    /// A course that is not in the folder (ruling 283.1). <paramref name="courses"/>
    /// is every course that is, so the right one can be seen; with none,
    /// <see cref="NoCoursesYet"/> says all there is to say.
    /// </summary>
    public static string NoSuchCourse(string code, IReadOnlyList<string> courses)
    {
        if (courses.Count == 0) return NoCoursesYet;
        string end = courses.Count == 1
            ? $"The only course here is {courses[0]}."
            : $"The courses here are {MultiDestinationDeployRunner.JoinedWithAnd(courses)}.";
        return $"There is no course called “{code}” in this working folder. {end}";
    }

    /// <summary>Said after a deploy is set for later (ruling 283.2).</summary>
    public static string ScheduledDeployNeedsTheComputerAwake() =>
        SaidOnThisPlatform(ScheduledDeployNeedsTheComputerAwakeContract);

    /// <summary>The card shown before a deploy is set for later (ruling 211.19).</summary>
    public static string ScheduleDeployCard(string place, string destination, string moment) =>
        SaidOnThisPlatform(ScheduleDeployCardContract)
            .Replace("{place}", place, StringComparison.Ordinal)
            .Replace("{destination}", destination, StringComparison.Ordinal)
            .Replace("{moment}", moment, StringComparison.Ordinal);

    // The card shown once, after fifteen accepted plans (ruling 286.1);
    // AssistStopAskingOffer says when, and what its buttons do.
    public const string StopAskingOfferTitle = "There is a setting for this";
    public const string StopAskingOfferJustDoIt = "Just Do It";
    public const string StopAskingOfferKeepChecking = "Keep Checking";

    /// <summary>What the card says, with where Settings is on a PC.</summary>
    public static string StopAskingOffer() => SaidOnThisPlatform(StopAskingOfferContract);

    /// <summary>A time that cannot be read (ruling 283.4).</summary>
    public static string UnreadableTime(string given) =>
        $"“{given}” isn’t a time I can read. Use YYYY-MM-DD HH:MM, for example 2026-09-09 06:30.";

    /// <summary><paramref name="argument"/> is the name of the argument the date was given for.</summary>
    public static string UnreadableDate(string given, string argument) =>
        $"“{given}” isn’t a date {argument} can use. Give it as YYYY-MM-DD, for example 2026-09-15.";

    public static string NoClassPagesInTheUnit(string unitWord, int unit, string place) =>
        $"I can’t find any class pages in {unitWord} {unit} of {place}.";

    /// <summary>The heading over the visible pages nothing links to.</summary>
    public static string VisiblePagesLinkedFromNowhere(int count) =>
        $"{count} visible {(count == 1 ? "page is" : "pages are")} linked from nowhere. Students can still reach these " +
        "through the site’s explorer, and no publish or hide rule that follows links will ever touch them:";

    public static string DoNotKnowWhenItMeets(string place) =>
        $"I don’t know when {place} meets yet.";

    // The contract samples a counted sentence twice, and names the one that
    // counts one; ContractTests walks the keys by member name.
    public static string NoSuchCourseNamingOne(string code, string course) => NoSuchCourse(code, [course]);

    public static string VisiblePagesLinkedFromNowhereNamingOne() => VisiblePagesLinkedFromNowhere(1);
}
