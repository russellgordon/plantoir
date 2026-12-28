import Foundation

/// The lines of the assistant's plans, what carrying a plan out says, and the
/// refusals beside them, whose words are the same on both computers (#1001,
/// the first slice of same words, one entry). No word was changed. In the
/// contract as `assist-wording.json`; Windows reads the same keys.
nonisolated extension AssistWording {

    // MARK: - Every plan

    /// Said under a list cut short.
    static func andSoManyMore(_ count: Int) -> String {
        return "…and \(count) more."
    }

    /// Read by an outside assistant, which has no Go and Cancel of its own;
    /// never by the teacher.
    static let askBeforeGoingAhead: String =
        "Nothing has been changed. Show this to the teacher and ask before going ahead."

    static let nothingNeededChanging: String = "Nothing needed changing."

    static let backedUpBeforeThisConversation: String =
        "The course was backed up before this conversation changed anything, so this can also be undone "
      + "from Plantoir's Backups list."

    /// `title` is the page's own, without quotes.
    static func pageUnreadableNothingChanged(_ title: String) -> String {
        return "“\(title)” could not be read, so nothing was changed."
    }

    // MARK: - Publishing and hiding pages

    static func planPagesWouldChange(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page" : "pages") would change:"
    }

    static func planPagesAlreadyPublished(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page is" : "pages are") already published."
    }

    static func planPagesAlreadyHidden(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page is" : "pages are") already hidden."
    }

    static func planLinkedPagesStayPublished(_ count: Int) -> String {
        return "\(count) linked \(count == 1 ? "page stays" : "pages stay") published:"
    }

    /// The reasons a linked page stays, each finishing "“Ohm's Law” stays
    /// published, because …".
    static let staysAsAFoldersLandingPage: String =
        "it is a folder's landing page, which following links never takes down."

    static let staysInKeyLinks: String = "it is in this section's Key Links."

    static let staysAsACurriculumPage: String = "it is a curriculum page."

    static func staysLinkedFrom(_ referrer: String) -> String {
        return "“\(referrer)” still links to it."
    }

    /// `page` is the page as the plan names it, quotes included.
    static func planTakesTheSameDateAs(_ classTitle: String, page: String) -> String {
        return "\(page) will take the same date as “\(classTitle)”."
    }

    /// `names` are in quotes already, joined with commas and a final "and".
    static func noPageInThisSectionIsCalled(_ names: String) -> String {
        return "No page in this section is called \(names)."
    }

    /// `unit` is the course's word and the number: "Unit 4", "Module 2".
    static func aWholeUnitWasPublished(_ unit: String) -> String {
        return "\(unit) was published."
    }

    static func aWholeUnitWasHidden(_ unit: String) -> String {
        return "\(unit) was hidden."
    }

    /// Said over the pages an undo left as they were.
    static let theOnesILeftAlone: String = "The ones I left alone:"

    // MARK: - Re-dating

    static let reDatePlanChangesNothing: String = "Every page is already on the day it should be."

    static func reDatePagesWouldMove(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page" : "pages") would move:"
    }

    static func movesToADay(page: String, to day: String) -> String {
        return "“\(page)” moves to \(day)."
    }

    /// A page that moves because a class that uses it does.
    static func movesToADay(page: String, to day: String, with classTitle: String) -> String {
        return "“\(page)” moves to \(day), with “\(classTitle)”."
    }

    static let curriculumPagesAreLeftAlone: String =
        "Curriculum pages are left alone — Plantoir dates those itself every time it builds the site."

    static func recordedDatesLeftOver(_ count: Int) -> String {
        return "\(count) recorded \(count == 1 ? "date is" : "dates are") left over at the end."
    }

    /// Said after a re-dating: moving dates changes nothing on the site.
    static let reDatingPublishedNothing: String =
        "Nothing was published or hidden, so students see no change until you deploy."

    /// What a roll over's plan says about the section's website.
    static let rollOverPlanStartsANewWebsite: String =
        "Start a new website for this section, so deploying it no longer replaces the old one. The old "
      + "website's details are kept, and any deploy set to happen on its own is turned off."

    /// The same, under a plan that moves dates as well.
    static let rollOverPlanWouldAlsoStartANewWebsite: String =
        "It would also start a new website for this section, so deploying it no longer replaces the old one. "
      + "The old website's details are kept, and any deploy set to happen on its own is turned off."

    static let rollOverPlanKeepsTheOldWebsite: String = "Keep deploying this section to the old website."

    // MARK: - Making room

    /// `place` is the course and section, as "ICS3U Section 1".
    static func makeRoomWouldChangeNothing(_ place: String) -> String {
        return "Nothing would change in \(place)."
    }

    static func makeRoomPlanRenamed(_ count: Int) -> String {
        return "Renamed — \(count) \(count == 1 ? "page" : "pages"):"
    }

    static let makeRoomPlanNoLinks: String =
        "No links point at any of those names, so nothing else needs changing."

    static func makeRoomPlanLinks(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "link points" : "links point") at those names and would be updated to match."
    }

    static let unitAndDayNumbersStartAtOne: String = "Unit and day numbers start at 1."

    /// `shape` is how the course names its class pages: "Unit N, Day N".
    static func noPagesToMakeRoomIn(_ place: String, shape: String) -> String {
        return "\(place) has no pages named “\(shape)”, so there is nothing to make room in."
    }

    static let nothingNeededMoving: String = "Nothing needed moving."

    /// The model reads this one; a club's teacher reads `madeRoom(noun:)`.
    static func madeRoomByRenamingAndMoving(renamed: Int, moved: Int, links: Int) -> String {
        return "Renamed \(renamed), moved \(moved) onto later class days, and updated "
             + "\(links) \(links == 1 ? "link" : "links")."
    }

    // MARK: - Adding class pages

    static let unitNumberStartsAtOne: String = "A unit number starts at 1."

    static let dayNumberStartsAtOne: String = "A day number starts at 1."

    /// `titles` are joined as each app joins a list: the Mac with a final
    /// "and", Windows with commas.
    static func pagesAlreadyThereLeftAlone(_ titles: String, count: Int) -> String {
        return "\(count) already \(count == 1 ? "exists and is" : "exist and are") left alone: \(titles)."
    }

    static let nothingWasCreatedThePageIsThere: String =
        "Nothing was created, because the page is already there. A page with that name is never written "
      + "over: it may be a lesson written months ago."

    static func addedThePageDated(_ title: String, on day: String) -> String {
        return "Added \(title), dated \(day)."
    }

    // MARK: - Pointing a page at the curriculum

    static func nothingToAddToThePage(_ page: String) -> String {
        return "Nothing to add to “\(page)”."
    }

    static func wouldAddExpectations(_ count: Int, to page: String, in place: String) -> String {
        return "Add \(count) curriculum \(count == 1 ? "expectation" : "expectations") to “\(page)” in \(place):"
    }

    static let expectationsJoinTheBlock: String = "They join the curriculum block already on the page."

    static let expectationsGetABlock: String =
        "A curriculum block is added for them, before the list of things to do."

    static let nothingElseOnThePageChanges: String =
        "Nothing else on the page changes, and no page's visibility changes."

    /// `codes` are joined with commas.
    static func notExpectationsInTheCourse(_ codes: String, count: Int, course: String) -> String {
        if count == 1 {
            return "\(codes) is not an expectation in \(course), so it was left out."
        }
        return "\(codes) are not expectations in \(course), so they were left out."
    }

    static let expectationsAreWrappedInTheMarkers: String =
        "They are wrapped in the curriculum markers, so a course installed without curriculum still builds."

    static func noExpectationMatches(_ filter: String, course: String) -> String {
        return "No curriculum expectation in \(course) matches “\(filter)”."
    }

    static func courseHasNoExpectations(_ course: String) -> String {
        return "\(course) has no curriculum expectations — this course was installed without them."
    }

    // MARK: - A course named by the code a reference course shows

    /// `kept` is the one course's own name, "ICS3U 2".
    static func codeIsShownByOneKeptForReference(_ code: String, kept: String) -> String {
        return "No course you are teaching is called \(code). \(kept) is kept for reference and shows that "
             + "code — name it as \(kept)."
    }

    /// `kept` are the courses' own names, joined with commas.
    static func codeIsShownBySeveralKeptForReference(_ code: String, kept: String) -> String {
        return "No course you are teaching is called \(code). These are kept for reference and show that "
             + "code: \(kept). Name the one you mean."
    }

    // MARK: - Lists, dates and a scheduled deploy

    /// Read by the model, under a list of pages cut short.
    static func morePagesThanListed(_ more: Int, of total: Int) -> String {
        return "…and \(more) more of \(total). Pass `matching` to narrow this down."
    }

    /// A date on file that no class page has yet.
    static let aDateWithNoPageYet: String = "(page not yet created)"

    /// `place` is the course and section; `moment` as each app writes one.
    static func scheduledADeploy(_ place: String, to destination: String, at moment: String) -> String {
        return "Scheduled: \(place) deploys to \(destination) at \(moment)."
    }
}
