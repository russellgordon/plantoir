import Foundation

/// Answers the two computers said in different words, or typed twice, now one
/// entry each in `assist-wording.json` (#1001): the six pairs of ruling 304.9,
/// what publishing and hiding pages says (ruling 304.11), and the lines of
/// Restore Section. Windows reads the same keys.
nonisolated extension AssistWording {

    // MARK: - The six pairs (ruling 304.9)

    /// `sections` are the ones there are, in order. "It has Section 1." for one.
    static func noSuchSection(course: String, section: Int, sections: [Int]) -> String {
        let refusal: String = "\(course) has no Section \(section)."
        if sections.isEmpty {
            return refusal
        }
        var numbers: [String] = []
        for number in sections {
            numbers.append(String(number))
        }
        let word: String = numbers.count == 1 ? "Section" : "Sections"
        return refusal + " It has \(word) \(SectionTimetableStore.list(numbers))."
    }

    static func alreadyPointsAt(page: String, codes: [String]) -> String {
        return "Nothing to add — “\(page)” already points at \(SectionTimetableStore.list(codes))."
    }

    /// Under a plan that adds others.
    static func expectationsAlreadyThere(_ codes: [String]) -> String {
        return "Already there, left alone: \(SectionTimetableStore.list(codes))."
    }

    static func addedExpectations(_ codes: [String], to page: String) -> String {
        let word: String = codes.count == 1 ? "expectation" : "expectations"
        return "Added \(codes.count) curriculum \(word) to “\(page)”: \(SectionTimetableStore.list(codes))."
    }

    /// `place` is "Unit 4 of ICS3U Section 1". One page has one date.
    static func createdClassPages(count: Int, in place: String, from first: String, to last: String) -> String {
        if count == 1 {
            return "Created 1 class page in \(place), dated \(first)."
        }
        return "Created \(count) class pages in \(place), dated \(first) to \(last)."
    }

    // MARK: - What publishing and hiding pages says (ruling 304.11)

    /// Over the table of the pages, and in the Section menu's answer.
    static func pagesArePublished(_ count: Int) -> String {
        return "Published \(count) \(count == 1 ? "page" : "pages")."
    }

    /// The one page, named: no table.
    static func publishedThePage(_ page: String) -> String {
        return "Published “\(page)”."
    }

    static func thePageIsNowHidden(_ page: String) -> String {
        return "“\(page)” is now hidden."
    }

    // MARK: - Restore Section

    static let sectionRestoreNothingToPutBack: String =
        "This conversation hasn't changed anything yet, so there is nothing to put back."

    static let sectionRestoreNoWorkingFolder: String =
        "Plantoir cannot find the working folder these courses live in."

    static func sectionRestoreBannerTitle(section: String) -> String {
        return "This conversation has changed Section \(section)."
    }

    static let sectionRestoreBannerDetail: String = "A copy from before it started is saved."

    static func sectionRestoreDone(course: String, section: String) -> String {
        return "Put \(course) Section \(section) back to how it was when this conversation started. Nothing in your "
            + "other sections was touched. Ask me to rebuild the preview to see it."
    }

    static let sectionRestoreEditUndoTakesItBack: String = "To take this back, choose Edit > Undo."
}
