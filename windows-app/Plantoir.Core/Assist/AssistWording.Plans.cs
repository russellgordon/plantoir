using System;

namespace Plantoir.Core.Assist;

/// <summary>
/// The lines of the assistant's plans, what carrying a plan out says, and the
/// refusals beside them, whose words are the same on both computers (#1001,
/// the first slice of same words, one entry). No word was changed. Each is a
/// key of <c>assist-wording.json</c> → <c>wording</c>; the Mac reads the same.
/// <c>place</c> is the course and section, as "ICS3U Section 1".
/// </summary>
public static partial class AssistWording
{
    // ---- Every plan ----------

    /// <summary>Said under a list cut short.</summary>
    public static string AndSoManyMore(int count) =>
        $"…and {count} more.";

    /// <summary>Read by an outside assistant, which has no Go and Cancel of its own; never by the teacher.</summary>
    public const string AskBeforeGoingAhead =
        "Nothing has been changed. Show this to the teacher and ask before going ahead.";

    public const string NothingNeededChanging =
        "Nothing needed changing.";

    public const string BackedUpBeforeThisConversation =
        "The course was backed up before this conversation changed anything, so this can also be undone from Plantoir's Backups list.";

    /// <summary><c>title</c> is the page's own, without quotes.</summary>
    public static string PageUnreadableNothingChanged(string title) =>
        $"“{title}” could not be read, so nothing was changed.";

    // ---- Publishing and hiding pages ----------

    public static string PlanPagesWouldChange(int count) =>
        $"{count} {(count == 1 ? "page" : "pages")} would change:";

    public static string PlanPagesAlreadyPublished(int count) =>
        $"{count} {(count == 1 ? "page is" : "pages are")} already published.";

    public static string PlanPagesAlreadyHidden(int count) =>
        $"{count} {(count == 1 ? "page is" : "pages are")} already hidden.";

    public static string PlanLinkedPagesStayPublished(int count) =>
        $"{count} linked {(count == 1 ? "page stays" : "pages stay")} published:";

    /// <summary>The reasons a linked page stays, each finishing "“Ohm's Law” stays published, because …".</summary>
    public const string StaysAsAFoldersLandingPage =
        "it is a folder's landing page, which following links never takes down.";

    public const string StaysInKeyLinks =
        "it is in this section's Key Links.";

    public const string StaysAsACurriculumPage =
        "it is a curriculum page.";

    public static string StaysLinkedFrom(string referrer) =>
        $"“{referrer}” still links to it.";

    /// <summary><c>page</c> is the page as the plan names it, quotes included.</summary>
    public static string PlanTakesTheSameDateAs(string classTitle, string page) =>
        $"{page} will take the same date as “{classTitle}”.";

    /// <summary><c>names</c> are in quotes already, joined with commas and a final "and".</summary>
    public static string NoPageInThisSectionIsCalled(string names) =>
        $"No page in this section is called {names}.";

    /// <summary><c>unit</c> is the course's word and the number: "Unit 4", "Module 2".</summary>
    public static string AWholeUnitWasPublished(string unit) =>
        $"{unit} was published.";

    public static string AWholeUnitWasHidden(string unit) =>
        $"{unit} was hidden.";

    /// <summary>Said over the pages an undo left as they were.</summary>
    public const string TheOnesILeftAlone =
        "The ones I left alone:";

    // ---- Re-dating ----------

    public const string ReDatePlanChangesNothing =
        "Every page is already on the day it should be.";

    public static string ReDatePagesWouldMove(int count) =>
        $"{count} {(count == 1 ? "page" : "pages")} would move:";

    public static string MovesToADay(string page, string day) =>
        $"“{page}” moves to {day}.";

    /// <summary>A page that moves because a class that uses it does.</summary>
    public static string MovesToADayWithItsClass(string page, string day, string classTitle) =>
        $"“{page}” moves to {day}, with “{classTitle}”.";

    public const string CurriculumPagesAreLeftAlone =
        "Curriculum pages are left alone — Plantoir dates those itself every time it builds the site.";

    public static string RecordedDatesLeftOver(int count) =>
        $"{count} recorded {(count == 1 ? "date is" : "dates are")} left over at the end.";

    /// <summary>Said after a re-dating: moving dates changes nothing on the site.</summary>
    public const string ReDatingPublishedNothing =
        "Nothing was published or hidden, so students see no change until you deploy.";

    /// <summary>What a roll over's plan says about the section's website.</summary>
    public const string RollOverPlanStartsANewWebsite =
        "Start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off.";

    /// <summary>The same, under a plan that moves dates as well.</summary>
    public const string RollOverPlanWouldAlsoStartANewWebsite =
        "It would also start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off.";

    public const string RollOverPlanKeepsTheOldWebsite =
        "Keep deploying this section to the old website.";

    // ---- Making room ----------

    /// <summary><c>place</c> is the course and section, as "ICS3U Section 1".</summary>
    public static string MakeRoomWouldChangeNothing(string place) =>
        $"Nothing would change in {place}.";

    public static string MakeRoomPlanRenamed(int count) =>
        $"Renamed — {count} {(count == 1 ? "page" : "pages")}:";

    public const string MakeRoomPlanNoLinks =
        "No links point at any of those names, so nothing else needs changing.";

    public static string MakeRoomPlanLinks(int count) =>
        $"{count} {(count == 1 ? "link points" : "links point")} at those names and would be updated to match.";

    public const string UnitAndDayNumbersStartAtOne =
        "Unit and day numbers start at 1.";

    /// <summary><c>shape</c> is how the course names its class pages: "Unit N, Day N".</summary>
    public static string NoPagesToMakeRoomIn(string place, string shape) =>
        $"{place} has no pages named “{shape}”, so there is nothing to make room in.";

    public const string NothingNeededMoving =
        "Nothing needed moving.";

    /// <summary>The model reads this one; a club's teacher reads <c>MadeRoomForAMeeting</c>.</summary>
    public static string MadeRoomByRenamingAndMoving(int renamed, int moved, int links) =>
        $"Renamed {renamed}, moved {moved} onto later class days, and updated {links} {(links == 1 ? "link" : "links")}.";

    // ---- Adding class pages ----------

    public const string UnitNumberStartsAtOne =
        "A unit number starts at 1.";

    public const string DayNumberStartsAtOne =
        "A day number starts at 1.";

    /// <summary><c>titles</c> are joined as each app joins a list: the Mac with a final "and", Windows with commas.</summary>
    public static string PagesAlreadyThereLeftAlone(string titles, int count) =>
        $"{count} already {(count == 1 ? "exists and is" : "exist and are")} left alone: {titles}.";

    public const string NothingWasCreatedThePageIsThere =
        "Nothing was created, because the page is already there. A page with that name is never written over: it may be a lesson written months ago.";

    public static string AddedThePageDated(string title, string day) =>
        $"Added {title}, dated {day}.";

    // ---- Pointing a page at the curriculum ----------

    public static string NothingToAddToThePage(string page) =>
        $"Nothing to add to “{page}”.";

    public static string WouldAddExpectations(int count, string page, string place) =>
        $"Add {count} curriculum {(count == 1 ? "expectation" : "expectations")} to “{page}” in {place}:";

    public const string ExpectationsJoinTheBlock =
        "They join the curriculum block already on the page.";

    public const string ExpectationsGetABlock =
        "A curriculum block is added for them, before the list of things to do.";

    public const string NothingElseOnThePageChanges =
        "Nothing else on the page changes, and no page's visibility changes.";

    /// <summary><c>codes</c> are joined with commas.</summary>
    public static string NotExpectationsInTheCourse(string codes, int count, string course) =>
        count == 1
            ? $"{codes} is not an expectation in {course}, so it was left out."
            : $"{codes} are not expectations in {course}, so they were left out.";

    public const string ExpectationsAreWrappedInTheMarkers =
        "They are wrapped in the curriculum markers, so a course installed without curriculum still builds.";

    public static string NoExpectationMatches(string filter, string course) =>
        $"No curriculum expectation in {course} matches “{filter}”.";

    public static string CourseHasNoExpectations(string course) =>
        $"{course} has no curriculum expectations — this course was installed without them.";

    // ---- A course named by the code a reference course shows ----------

    /// <summary><c>kept</c> is the one course's own name, "ICS3U 2".</summary>
    public static string CodeIsShownByOneKeptForReference(string code, string kept) =>
        $"No course you are teaching is called {code}. {kept} is kept for reference and shows that code — name it as {kept}.";

    /// <summary><c>kept</c> are the courses' own names, joined with commas.</summary>
    public static string CodeIsShownBySeveralKeptForReference(string code, string kept) =>
        $"No course you are teaching is called {code}. These are kept for reference and show that code: {kept}. Name the one you mean.";

    // ---- Lists, dates and a scheduled deploy ----------

    /// <summary>Read by the model, under a list of pages cut short.</summary>
    public static string MorePagesThanListed(int more, int total) =>
        $"…and {more} more of {total}. Pass `matching` to narrow this down.";

    /// <summary>A date on file that no class page has yet.</summary>
    public const string ADateWithNoPageYet =
        "(page not yet created)";

    /// <summary><c>place</c> is the course and section; <c>moment</c> as each app writes one.</summary>
    public static string ScheduledADeploy(string place, string destination, string moment) =>
        $"Scheduled: {place} deploys to {destination} at {moment}.";

    // The contract samples a counted sentence twice, and names the one that
    // counts one; ContractTests walks the keys by member name.
    public static string PlanPagesWouldChangeNamingOne() => PlanPagesWouldChange(1);

    public static string PlanPagesAlreadyPublishedNamingOne() => PlanPagesAlreadyPublished(1);

    public static string PlanPagesAlreadyHiddenNamingOne() => PlanPagesAlreadyHidden(1);

    public static string PlanLinkedPagesStayPublishedNamingOne() => PlanLinkedPagesStayPublished(1);

    public static string ReDatePagesWouldMoveNamingOne() => ReDatePagesWouldMove(1);

    public static string RecordedDatesLeftOverNamingOne() => RecordedDatesLeftOver(1);

    public static string MakeRoomPlanRenamedNamingOne() => MakeRoomPlanRenamed(1);

    public static string MakeRoomPlanLinksNamingOne() => MakeRoomPlanLinks(1);

    public static string MadeRoomByRenamingAndMovingNamingOneLink(int renamed, int moved) => MadeRoomByRenamingAndMoving(renamed, moved, 1);

    public static string PagesAlreadyThereLeftAloneNamingOne(string title) => PagesAlreadyThereLeftAlone(title, 1);

    public static string WouldAddExpectationsNamingOne(string page, string place) => WouldAddExpectations(1, page, place);

    public static string NotExpectationsInTheCourseNamingOne(string code, string course) => NotExpectationsInTheCourse(code, 1, course);
}
