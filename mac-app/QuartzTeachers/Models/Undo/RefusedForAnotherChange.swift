import Foundation

/// An action a teacher started from a sheet, alert or menu that was refused
/// because the Undo list is held by another change (#899 u7-22; Round 15
/// rulings 2 and 3, Round 18). Nothing of the action was written. The
/// teacher reads the action's own sentence, names filled in, then "Wait a
/// moment for it to finish, then try again." as a second short paragraph
/// (`shared-rules.json` → `undo.wording.refusedForAnotherChange`), never
/// "The file couldn’t be saved.".
nonisolated struct RefusedForAnotherChange: Error, LocalizedError, Equatable {

    // MARK: - Stored properties

    /// The action's first paragraph, names filled in.
    let firstParagraph: String

    // MARK: - Computed properties

    /// Both paragraphs, a blank line between them.
    var errorDescription: String? {
        return RefusedForAnotherChange.said(firstParagraph)
    }

    // MARK: - Functions: telling the case

    /// The one way every caller tells the case: the list was held by
    /// another change, so nothing of the action was written. Never by text.
    static func isAnotherChangeUnderWay(_ error: Error) -> Bool {
        if error is UndoRestoreSetAside.TheListIsBusy {
            return true
        }
        guard let stepError = error as? JournaledStepError else {
            return false
        }
        return stepError == .anotherChangeIsUnderWay
    }

    /// `error` as the action's two paragraphs when it is this case;
    /// otherwise `error` as it was.
    static func or(_ error: Error, saying firstParagraph: String) -> Error {
        if isAnotherChangeUnderWay(error) {
            return RefusedForAnotherChange(firstParagraph: firstParagraph)
        }
        return error
    }

    // MARK: - Functions: the words (`undo.wording.refusedForAnotherChange`)

    /// The second paragraph of every one of them.
    static let waitAMoment: String = "Wait a moment for it to finish, then try again."

    /// The first paragraph, then the second, as two paragraphs.
    static func said(_ firstParagraph: String) -> String {
        return firstParagraph + "\n\n" + waitAMoment
    }

    static func addSection(section: Int, course: String) -> String {
        return "Section \(section) could not be added because another change to \(course) is still being made."
    }

    static func unitWord(course: String) -> String {
        return "The unit word could not be changed because another change to \(course) is still being made."
    }

    static func restoreSection(section: Int, course: String) -> String {
        return "Section \(section) could not be restored because another change to \(course) is still being made."
    }

    static func restoreCourse(course: String) -> String {
        return "\(course) could not be restored because another change to \(course) is still being made."
    }

    static func renameCourse(course: String) -> String {
        return "\(course) could not be renamed because another change to \(course) is still being made."
    }

    static func removeCourse(course: String) -> String {
        return "\(course) could not be removed because another change to \(course) is still being made."
    }

    static func removeSection(section: Int, course: String) -> String {
        return "Section \(section) could not be removed because another change to \(course) is still being made."
    }

    // Round 18 (Russell, 2026-12-15): the pattern's remaining sentences.

    static func copyPage(page: String, course: String) -> String {
        return "“\(page)” could not be copied because another change to \(course) is still being made."
    }

    static func newCourse(course: String) -> String {
        return "\(course) could not be created because another change is still being made."
    }

    static func deployLaterSet(section: Int, course: String) -> String {
        return "Deploy Later could not be set for Section \(section) because another change to \(course) is still being made."
    }

    static func deployLaterCancelled(section: Int, course: String) -> String {
        return "Deploy Later could not be cancelled for Section \(section) because another change to \(course) is still being made."
    }

    static func timetable(section: Int, course: String) -> String {
        return "The timetable for Section \(section) could not be saved because another change to \(course) is still being made."
    }

    // MARK: - Functions: the support log (Round 15 ruling 3, Round 18 item 5)

    /// The trail's line for a whole-course restore refused for this reason.
    static func restoreCourseTrailLine(course: String) -> String {
        return "Restore of \(course) not started: another change to this course was still being made."
    }

    /// The trail's line for a one-section restore refused for this reason.
    static func restoreSectionTrailLine(section: Int, course: String) -> String {
        return "Restore of \(course) Section \(section) not started: another change to this course was still being made."
    }
}
