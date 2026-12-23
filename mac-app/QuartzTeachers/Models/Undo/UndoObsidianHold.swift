import Foundation

/// Whether performing an Undo or a Redo needs Obsidian closed first (#899
/// U4d-6b). Russell's rulings of 2026-12-12: an Undo that moves a course's
/// folder, or takes it away, while Obsidian has the course open asks first
/// ("Ask first"), and Plantoir never closes Obsidian without asking (#995).
/// With Obsidian closed, no question.
///
/// The Edit menu (U7) reads this at the moment an Undo or a Redo is chosen:
/// a request means it asks the question named here (its words are
/// `CourseRenamer.obsidianQuestion(for:openVaultCount:)`, from
/// `contracts/shared-rules.json` → `undo.wording`) and, on a yes, performs
/// the step through `WorkspaceModel.closingObsidian`, which quits Obsidian,
/// acts, repoints the vaults and opens them again. Nothing here is offered
/// or said.
///
/// The rule: an op of the step moves a course's own folder (a folder
/// `move` whose `from` or `to` is `courses/<name>`,
/// `UndoTreeListing.Rule.forPlace`) or, for an Undo, takes one out (a
/// `createTree` at `courses/<name>`), AND an open vault would be stranded
/// by moving that folder (`FolderActions.openVaultWouldBeStranded`, the
/// rename's own test). The open vaults are passed in, never read here, and
/// nothing is written: the list is read without its lock, as
/// `UndoJournal.offer()` reads it.
nonisolated enum UndoObsidianHold {

    // MARK: - Stored properties

    /// Which way the step is about to be taken.
    enum Direction: Equatable, Sendable {
        case undo
        case redo
    }

    /// Which question is asked, one per action that lands or moves a whole
    /// course, by the direction it is taken in.
    enum Question: String, Equatable, Sendable, CaseIterable {
        /// Undo Rename Course: the folder moves back to its old name.
        case undoRenameCourse
        /// Redo Rename Course: the forward rename's own question.
        case redoRenameCourse
        /// Undo New Course: the course's folder is taken away.
        case undoNewCourse
        /// Undo Install Example Course: the example course's folder is taken away.
        case undoInstallExampleCourse
        /// Undo Import for Reference: the imported course's folder is taken away.
        case undoImportForReference
        /// Undo Keep a Copy for Reference: the copy's folder is taken away.
        case undoKeepACopyForReference
        /// Undo Restore from Archive: the restored course's folder is taken
        /// away (Round 41 number 2, 2026-12-19).
        case undoRestoreFromArchive
        /// Undo Restore from Backup of a course that was no longer there:
        /// its folder is taken away (Round 42 number 14, 2026-12-22).
        case undoRestoreFromBackup
        /// Redo Remove Course: the course's folder is taken away again
        /// (#1092, Round 37 number 10). Its Undo puts the folder back and
        /// asks nothing.
        case redoRemoveCourse
    }

    /// Where the course's folder is once the step is taken.
    enum FolderAfter: Equatable, Sendable {
        /// Moved to this place (an absolute path).
        case movedTo(String)
        /// Taken out: no vault opens on it again.
        case takenOut
    }

    /// What U7 needs to ask and to act.
    struct Request: Equatable, Sendable {

        // MARK: - Stored properties

        let question: Question

        /// The course folder's place now, before the step (an absolute path).
        let from: String

        let after: FolderAfter

        /// Every vault open when the check was asked, as it was given: all
        /// of them open again after Obsidian is closed, except a taken-out
        /// folder's.
        let openVaultPaths: [String]

        // MARK: - Computed properties

        /// The course's folder name now, for the alert's title.
        var courseFolderName: String {
            return URL(fileURLWithPath: from).lastPathComponent
        }
    }

    /// The check's answer.
    enum Answer: Equatable, Sendable {
        /// Obsidian is closed, or holds only other folders: the step is
        /// taken without a question.
        case noQuestion
        /// Obsidian has the course open: ask first.
        case closeObsidianFirst(Request)
        /// The step the item named is no longer the one Undo (or Redo) would
        /// take, or something holds it now (#899 u7-19d): nothing is asked
        /// and nothing moves; the menu is read again.
        case notTheNamedStep
    }

    // MARK: - Functions

    /// The answer for one step taken in one direction, given the working
    /// folder it was made in and the vaults open now.
    static func answer(
        for step: UndoStep, direction: Direction, root: URL, openVaultPaths: [String]
    ) -> Answer {
        for op in step.ops {
            if op.knownKind == .move, let opFrom = op.from, let opTo = op.to {
                if !isACourseFolder(opFrom) && !isACourseFolder(opTo) {
                    continue
                }
                // An Undo moves the folder from the op's `to` back to its
                // `from`; a Redo moves it again, as the step did.
                let placeNow: String = direction == .undo ? opTo : opFrom
                let placeAfter: String = direction == .undo ? opFrom : opTo
                let pathNow: String = root.appendingPathComponent(placeNow).path
                if !FolderActions.openVaultWouldBeStranded(byMoving: pathNow, openVaultPaths: openVaultPaths) {
                    continue
                }
                let question: Question = direction == .undo ? .undoRenameCourse : .redoRenameCourse
                return .closeObsidianFirst(Request(
                    question: question,
                    from: pathNow,
                    after: .movedTo(root.appendingPathComponent(placeAfter).path),
                    openVaultPaths: openVaultPaths
                ))
            }
            // A made course folder is taken out only by an Undo; a Redo
            // puts it back, and nothing can be open on a folder not there.
            if op.knownKind == .createTree && direction == .undo, let path = op.path {
                if !isACourseFolder(path) {
                    continue
                }
                let pathNow: String = root.appendingPathComponent(path).path
                if !FolderActions.openVaultWouldBeStranded(byMoving: pathNow, openVaultPaths: openVaultPaths) {
                    continue
                }
                return .closeObsidianFirst(Request(
                    question: questionForTakingOut(step),
                    from: pathNow,
                    after: .takenOut,
                    openVaultPaths: openVaultPaths
                ))
            }
            // A removed course's folder is taken out again only by a Redo;
            // its Undo puts it back (#1092). Remove Course's step alone
            // (`CourseArchiver.removeCourseAction`, main-actor): another
            // step's removeTree at a course's place is not this question.
            if op.knownKind == .removeTree && direction == .redo
                && step.action?.key == "removeCourse", let path = op.path {
                if !isACourseFolder(path) {
                    continue
                }
                let pathNow: String = root.appendingPathComponent(path).path
                if !FolderActions.openVaultWouldBeStranded(byMoving: pathNow, openVaultPaths: openVaultPaths) {
                    continue
                }
                return .closeObsidianFirst(Request(
                    question: .redoRemoveCourse,
                    from: pathNow,
                    after: .takenOut,
                    openVaultPaths: openVaultPaths
                ))
            }
        }
        return .noQuestion
    }

    /// Whether a place inside the working folder is a course's own folder
    /// (`courses/<name>`), by the listing rule's own test.
    private static func isACourseFolder(_ relativePath: String) -> Bool {
        return UndoTreeListing.Rule.forPlace(relativePath) == .courseFolder
    }

    /// The question for an Undo that takes a course's folder out, by the
    /// action that made it.
    private static func questionForTakingOut(_ step: UndoStep) -> Question {
        switch step.action?.key {
        case "installExampleCourse":
            return .undoInstallExampleCourse
        case "importForReference":
            return .undoImportForReference
        case "keepACopyForReference":
            return .undoKeepACopyForReference
        case "restoreFromArchive":
            return .undoRestoreFromArchive
        case "restoreFromBackup":
            return .undoRestoreFromBackup
        default:
            return .undoNewCourse
        }
    }

    /// The answer for the step Undo (or Redo) would take next; no question
    /// when it would take none, or its working folder cannot be reached.
    ///
    /// `named` is the number of the step the item named (#899 u7-19d): the
    /// question is about that step alone, so when another step is newest
    /// now, or that step is held or being made, the answer is
    /// `notTheNamedStep` and nothing is asked. Nil judges whatever is newest.
    static func answer(
        in journal: UndoJournal,
        direction: Direction,
        openVaultPaths: [String],
        named: Int? = nil,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) -> Answer {
        guard let offer = try? journal.offer() else {
            return .noQuestion
        }
        let side: UndoAvailability = direction == .undo ? offer.undo : offer.redo
        guard case .step(let record) = side else {
            if named != nil {
                return .notTheNamedStep
            }
            return .noQuestion
        }
        if let named, record.step.seq != named {
            return .notTheNamedStep
        }
        guard let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) else {
            return .noQuestion
        }
        return answer(for: record.step, direction: direction, root: root, openVaultPaths: openVaultPaths)
    }
}
