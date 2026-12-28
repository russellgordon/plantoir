using System;

namespace Plantoir.Core.Assist;

/// <summary>
/// Sentences the assistant's answers were still typing where they were said,
/// given a home here by the last sweep of #1001 (2026-12-27). No word was
/// changed. Each is a key of <c>assist-wording.json</c> → <c>wording</c>;
/// <c>place</c> is the course and section, as "ICS3U Section 1".
/// </summary>
public static partial class AssistWording
{
    /// <summary>The line under a plan to hide a whole unit, about the pages its classes link to.</summary>
    public const string PlanPagesOnlyTheyUseComeDown =
        "Pages only they use come down too; anything still needed stays.";

    public static string FoundPages(int count, string place) =>
        $"Found {count} {(count == 1 ? "page" : "pages")} in {place}.";

    public static string NothingMatchedInASection(string place) =>
        $"Nothing matched in {place}.";

    public static string SectionHasNoPages(string place) =>
        $"{place} has no pages.";

    public static string NoPageMatches(string filter, string place) =>
        $"No page in {place} matches “{filter}”.";

    public static string StudentsWouldSee(int count, string place) =>
        $"Students would see {count} {(count == 1 ? "page" : "pages")} in {place}.";

    /// <summary>
    /// The heading over the links that lead to a hidden page. The apostrophe is
    /// curly (ruling 211.F3), on both apps.
    /// </summary>
    public static string LinksToAPageThatIsNotThere(int count) =>
        $"{count} {(count == 1 ? "link" : "links")} would take a student to a page that isn’t there:";

    public const string EitherPublishOrTakeTheLinkOff =
        "Either publish the page each one points at, or take the link off the page that points at it.";

    public static string PreviewIsBuildingNow(int count) =>
        $"The preview is building now, and will show {(count == 1 ? "this page" : $"these {count} pages")} when it finishes.";

    public const string NothingIsBeingPreviewed =
        "Nothing is being previewed at the moment. Say “Preview” if you would like to look the section over.";

    public static string NoDeployScheduled(string place) =>
        $"There is no deploy scheduled for {place}.";

    public static string NoDeployScheduledSoNothingToCallOff(string place) =>
        $"There is no deploy scheduled for {place}, so there was nothing to call off.";

    public static string CancelledTheScheduledDeploy(string place) =>
        $"Cancelled the scheduled deploy for {place}.";

    /// <summary>Said before what stopped it.</summary>
    public const string NothingWasScheduled = "Nothing was scheduled.";

    /// <summary>Said before what stopped it.</summary>
    public const string ThatCouldNotBeCancelled = "That could not be cancelled:";

    public const string TheNextClassPageAlreadyExists = "The next class page already exists.";

    /// <summary>The same, as a club reads it.</summary>
    public const string TheNextClassPageAlreadyExistsForAMeeting = "The next meeting page already exists.";

    public const string NothingNeededAddingThePageExists = "Nothing needed adding — that page already exists.";

    public static string EveryDateOnFile(string place) =>
        $"Every date on file for {place}:";

    public static string ThereAreMoreDates(int count) =>
        $"There {(count == 1 ? "is" : "are")} {count} more. Say “show me all the dates” to see the full schedule.";

    public const string LookThePageOverInPlantoir = "Look the page over in Plantoir.";

    // The contract samples a counted sentence twice, and names the one that
    // counts one page; ContractTests walks the keys by member name.
    public static string FoundPagesNamingOne(string place) => FoundPages(1, place);

    public static string StudentsWouldSeeNamingOne(string place) => StudentsWouldSee(1, place);

    public static string LinksToAPageThatIsNotThereNamingOne() => LinksToAPageThatIsNotThere(1);

    public static string PreviewIsBuildingNowNamingOne() => PreviewIsBuildingNow(1);

    public static string ThereAreMoreDatesNamingOne() => ThereAreMoreDates(1);
}
