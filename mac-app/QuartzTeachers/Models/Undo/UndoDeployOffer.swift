import Foundation

/// #899 U6a: after a live Undo that leaves a section's website showing what
/// was undone, Plantoir offers, once, to deploy that section (ruling 19;
/// Russell's words of 2026-12-12, round 6, Q3:
/// `shared-rules.json` → `undo.deployOffer`).
nonisolated enum UndoDeployOffer {

    // MARK: - Stored properties

    /// Which way the move went.
    enum Direction: String, Sendable {
        case undo
        case redo
    }

    /// One page the step changes: its op path inside the working folder,
    /// and its text before and after the move (nil: no such file).
    struct PageText: Equatable, Sendable {

        // MARK: - Stored properties

        let path: String
        let textBeforeTheMove: String?
        let textAfterTheMove: String?
    }

    /// What `UndoWebsite.answer` needs about one section of the course.
    struct SectionRecord: Equatable, Sendable {

        // MARK: - Stored properties

        let section: Int
        let record: [UndoWebsite.Fragment]?
        let destinations: [String]
        let siteMarkers: Set<String>
    }

    /// What the move comes to.
    enum Decision: Equatable, Sendable {
        case nothing
        case offer(section: Int)
        case severalSections([Int])

        // MARK: - Computed properties

        /// The sections left out of step, in order.
        var sections: [Int] {
            switch self {
            case .nothing:
                return []
            case .offer(let section):
                return [section]
            case .severalSections(let sections):
                return sections
            }
        }
    }

    /// The alert, as shown.
    struct Offer: Identifiable, Equatable, Sendable {

        // MARK: - Stored properties

        let id: UUID
        let courseCode: String
        let section: Int
        let title: String
        let message: String
    }

    static let deployButton: String = ""
    static let cancelButton: String = ""

    // MARK: - Functions

    static func title(section: Int) -> String {
        return ""
    }

    static func message(section: Int) -> String {
        return ""
    }

    static func decide(step: UndoStep, pages: [PageText], sections: [SectionRecord], journalIsLive: Bool) -> Decision {
        return .nothing
    }
}
