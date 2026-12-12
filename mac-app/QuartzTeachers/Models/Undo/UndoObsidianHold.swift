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
    }

    // MARK: - Functions

    /// The answer for one step taken in one direction, given the working
    /// folder it was made in and the vaults open now.
    static func answer(
        for step: UndoStep, direction: Direction, root: URL, openVaultPaths: [String]
    ) -> Answer {
        return .noQuestion
    }

    /// The answer for the step Undo (or Redo) would take next; no question
    /// when it would take none, or its working folder cannot be reached.
    static func answer(
        in journal: UndoJournal,
        direction: Direction,
        openVaultPaths: [String],
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) -> Answer {
        return .noQuestion
    }
}
