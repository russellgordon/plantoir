import Foundation

/// Sentences the assistant's answers were still typing where they were said,
/// given a home here by the last sweep of #1001 (2026-12-27). No word was
/// changed. In the contract as `assist-wording.json`.
nonisolated extension AssistWording {

    // MARK: - A plan to hide a whole unit

    /// The line under a plan to hide a whole unit, about the pages its
    /// classes link to.
    static let planPagesOnlyTheyUseComeDown: String =
        "Pages only they use come down too; anything still needed stays."

    // MARK: - Listing a section's pages

    /// `place` is the course and section, as "ICS3U Section 1".
    static func foundPages(_ count: Int, in place: String) -> String {
        return "Found \(count) \(count == 1 ? "page" : "pages") in \(place)."
    }

    static func nothingMatchedInASection(_ place: String) -> String {
        return "Nothing matched in \(place)."
    }

    static func sectionHasNoPages(_ place: String) -> String {
        return "\(place) has no pages."
    }

    static func noPageMatches(_ filter: String, in place: String) -> String {
        return "No page in \(place) matches “\(filter)”."
    }

    // MARK: - What students would see

    static func studentsWouldSee(_ count: Int, in place: String) -> String {
        return "Students would see \(count) \(count == 1 ? "page" : "pages") in \(place)."
    }

    /// The heading over the links that lead to a hidden page.
    static func linksToAPageThatIsNotThere(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "link" : "links") would take a student to a page that isn't there:"
    }

    /// Said only by the Windows app, which types the apostrophe differently;
    /// here for the contract, which this app writes.
    static func linksToAPageThatIsNotThereOnWindows(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "link" : "links") would take a student to a page that isn’t there:"
    }

    static let eitherPublishOrTakeTheLinkOff: String =
        "Either publish the page each one points at, or take the link off the page that points at it."

    static func previewIsBuildingNow(showing count: Int) -> String {
        let these: String = count == 1 ? "this page" : "these \(count) pages"
        return "The preview is building now, and will show \(these) when it finishes."
    }

    static let nothingIsBeingPreviewed: String =
        "Nothing is being previewed at the moment. Say “Preview” if you would like to look the section over."

    // MARK: - A deploy set for later

    static func noDeployScheduled(_ place: String) -> String {
        return "There is no deploy scheduled for \(place)."
    }

    static func noDeployScheduledSoNothingToCallOff(_ place: String) -> String {
        return "There is no deploy scheduled for \(place), so there was nothing to call off."
    }

    static func cancelledTheScheduledDeploy(_ place: String) -> String {
        return "Cancelled the scheduled deploy for \(place)."
    }

    /// Said before what stopped it.
    static let nothingWasScheduled: String = "Nothing was scheduled."

    /// Said before what stopped it.
    static let thatCouldNotBeCancelled: String = "That could not be cancelled:"

    // MARK: - Adding a class, the dates and the curriculum

    static let theNextClassPageAlreadyExists: String = "The next class page already exists."

    static let nothingNeededAddingThePageExists: String = "Nothing needed adding — that page already exists."

    static func everyDateOnFile(_ place: String) -> String {
        return "Every date on file for \(place):"
    }

    static func thereAreMoreDates(_ count: Int) -> String {
        return "There \(count == 1 ? "is" : "are") \(count) more. Say “show me all the dates” to see the full schedule."
    }

    static let lookThePageOverInPlantoir: String = "Look the page over in Plantoir."

    // MARK: - The one-line summaries that go with a plan

    /// `day` is the date as the plan writes it, 2026-09-15.
    static func workedOutPublishingAClassOnADay(_ day: String) -> String {
        return "Worked out what publishing the class on \(day) would do."
    }

    static let workedOutPublishingPages: String = "Worked out what publishing those pages would do."

    static func workedOutTheStartOfTheYear(course: String, section: String) -> String {
        return "Worked out what getting \(course) Section \(section) ready for the start of the year would do."
    }

    static let workedOutSchedulingADeploy: String = "Worked out what scheduling that deploy would mean."

    static let workedOutTheNextClassPage: String = "Worked out what the next class page would be."

    static func workedOutDuplicatingAPage(_ page: String) -> String {
        return "Worked out what duplicating “\(page)” would do."
    }

    static let workedOutRollingOver: String = "Worked out what rolling that section over would do."

    static let workedOutReDating: String = "Worked out what re-dating that section would do."

    static let workedOutMakingRoom: String = "Worked out what making room in that unit would do."

    static func workedOutPointingAtExpectations(_ page: String) -> String {
        return "Worked out what pointing “\(page)” at those expectations would do."
    }

    static let workedOutWhereHowITeachGoes: String = "Worked out where the How I Teach page would go."

    static let workedOutReplacingHowITeach: String = "Worked out what replacing the How I Teach page would do."
}
