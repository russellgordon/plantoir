import Foundation

/// #899 U6a: after a live Undo that leaves a section's website showing what
/// was undone, Plantoir offers, once, to deploy that section (ruling 19;
/// Russell's words of 2026-12-12, round 6, Q3:
/// `shared-rules.json` → `undo.deployOffer`).
///
/// **Asked of the published-pages record after the move** (`UndoWebsite.
/// answer`, `rule.deployed`), once for each section whose website the
/// step's pages are on (a page inside `section<N>/` is asked of section N
/// alone; a page elsewhere in the course, of every section), with each
/// page's visibility worked out for that section by the build's own hide
/// rule. Only `offerToDeploy` offers: `noOffer` and `cannotTell`
/// say nothing, and the section's own Deploy button stays the truth (D3).
/// A step whose action is a deploy (`deploySection`, #1071, whatever its Undo comes
/// to be). The alert is shown for an Undo that leaves exactly one section
/// out of step; a Redo, and a move that leaves two or more sections out of
/// step, leave a trail line and nothing else (Round 10 of 2026-12-13, M2
/// and M1). Edit ▸ Undo reaches it through `WorkspaceModel.
/// offerToDeployAfterTheMove` (#899 u7-15). With deploys on the list
/// (#1071), the offer is reached only when the deploy that carried the
/// change is not on this computer's list: one typed in Terminal, or one
/// made on another computer that shares the working folder.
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

    /// What Edit ▸ Undo reads before the move (#899 u7-15): the step the
    /// item named, and its pages' texts as they stood.
    struct Before: Equatable, Sendable {

        // MARK: - Stored properties

        let step: UndoStep
        let pageTexts: [String: String?]
    }

    /// The action key of a deploy's own step (#1071): never offers.
    static let deployActionKey: String = "deploySection"

    static let deployButton: String = "Deploy"
    static let cancelButton: String = "Cancel"

    // MARK: - Functions

    /// The alert's title, Russell's words letter for letter.
    static func title(section: Int) -> String {
        return "Section \(section)\u{2019}s website still shows what you undid."
    }

    /// The alert's message, Russell's words letter for letter.
    static func message(section: Int) -> String {
        return "Deploy section \(section) now to bring its website up to date?"
    }

    /// What a live move comes to, section by section.
    static func decide(step: UndoStep, pages: [PageText], sections: [SectionRecord]) -> Decision {
        if let action = step.action, action.key == UndoDeployOffer.deployActionKey {
            return .nothing
        }
        let changesMore: Bool = UndoDeployOffer.changesMoreThanVisibility(step)
        var outOfStep: [Int] = []
        for section in sections {
            var moves: [UndoWebsite.PageMove] = []
            for page in pages {
                guard let place = UndoWebsite.place(ofPath: page.path) else {
                    continue
                }
                if !UndoDeployOffer.isOnTheWebsite(ofSection: section.section, place: place) {
                    continue
                }
                moves.append(UndoWebsite.PageMove(
                    place: place,
                    visibleBeforeTheMove: UndoDeployOffer.isVisible(page.textBeforeTheMove, inSection: section.section),
                    visibleAfterTheMove: UndoDeployOffer.isVisible(page.textAfterTheMove, inSection: section.section)
                ))
            }
            if moves.isEmpty {
                // None of the step's pages is on this section's website.
                continue
            }
            let answer: UndoWebsite.Answer = UndoWebsite.answer(
                moves: moves,
                changesMoreThanVisibility: changesMore,
                record: section.record,
                destinations: section.destinations,
                siteMarkers: section.siteMarkers
            )
            if answer == .offerToDeploy {
                outOfStep.append(section.section)
            }
        }
        if outOfStep.isEmpty {
            return .nothing
        }
        if outOfStep.count == 1 {
            return .offer(section: outOfStep[0])
        }
        return .severalSections(outOfStep)
    }

    /// Whether a page at this place (as the record names it) is on the
    /// section's website: a page inside a `section<N>/` folder is on section
    /// N's website alone; any other page of the course (its `shared/`
    /// folder, its top level) is on every section's.
    static func isOnTheWebsite(ofSection section: Int, place: String) -> Bool {
        let parts: [Substring] = place.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count < 2 {
            return true
        }
        let folder: String = String(parts[0]).lowercased()
        let prefix: String = "section"
        if !folder.hasPrefix(prefix) {
            return true
        }
        let digits: String = String(folder.dropFirst(prefix.count))
        guard let number = Int(digits), String(number) == digits else {
            return true
        }
        return number == section
    }

    /// Whether students of this section meet the page, by the build's hide
    /// rule: anything but certainly hidden is shown. No file: not shown.
    static func isVisible(_ text: String?, inSection section: Int) -> Bool {
        guard let text else {
            return false
        }
        return AssistPageVisibility.answer(in: text, forSection: section) != .hidden
    }

    /// Whether the step changes anything besides whether students see a
    /// page: any op but a visibility line or a re-derivation.
    static func changesMoreThanVisibility(_ step: UndoStep) -> Bool {
        for op in step.ops {
            if op.kind == "recompute" {
                continue
            }
            if op.kind == "editLine", let key = op.key, CopiedPageText.namesAVisibilityKey(key + ":") {
                continue
            }
            return true
        }
        return false
    }

    /// Every page (`.md`) the step's ops name, each once, in order.
    static func pagePaths(of step: UndoStep) -> [String] {
        var paths: [String] = []
        for op in step.ops {
            let named: [String?] = [op.path, op.from, op.to]
            for candidate in named {
                guard let path = candidate, UndoWebsite.place(ofPath: path) != nil else {
                    continue
                }
                if !paths.contains(path) {
                    paths.append(path)
                }
            }
        }
        return paths
    }

    /// Each page's text as it stands now under the working folder (nil:
    /// no such file or not readable): taken before the move and again after.
    static func pageTexts(of step: UndoStep, workingFolder: URL) -> [String: String?] {
        var texts: [String: String?] = [:]
        for path in UndoDeployOffer.pagePaths(of: step) {
            let url: URL = workingFolder.appendingPathComponent(path)
            texts[path] = .some(try? String(contentsOf: url, encoding: .utf8))
        }
        return texts
    }

    /// "1", "1 and 2", "1, 2 and 3".
    static func spoken(_ sections: [Int]) -> String {
        var words: String = ""
        var index: Int = 0
        for section in sections {
            if index > 0 {
                words += index == sections.count - 1 ? " and " : ", "
            }
            words += String(section)
            index += 1
        }
        return words
    }
}
