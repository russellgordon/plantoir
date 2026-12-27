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
        return stepError == .anotherChangeIsUnderWay || stepError == .theListIsBusy
    }

    /// Whether the other change held the whole list (its lock is one for
    /// every course and working folder), so Plantoir cannot tell which
    /// course it is to: the sentence then names none. False for a step of
    /// the same course left part way. By type, never by text.
    static func listIsBusy(_ error: Error) -> Bool {
        if error is UndoRestoreSetAside.TheListIsBusy {
            return true
        }
        guard let stepError = error as? JournaledStepError else {
            return false
        }
        return stepError == .theListIsBusy
    }

    /// `error` as the action's two paragraphs when it is this case, the
    /// first said for whether the list was busy; otherwise `error` as it was.
    static func or(_ error: Error, saying firstParagraph: (Bool) -> String) -> Error {
        if isAnotherChangeUnderWay(error) {
            return RefusedForAnotherChange(firstParagraph: firstParagraph(listIsBusy(error)))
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

    /// How every first paragraph but New Course's and Rename Course's ends: naming the course
    /// when the other change is to it, naming none when the list was busy
    /// (`endingForTheCourse`, `endingWhenTheListIsBusy`).
    static func ending(course: String, listIsBusy: Bool) -> String {
        if listIsBusy {
            return "because another change is still being made."
        }
        return "because another change to \(course) is still being made."
    }

    static func addSection(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Section \(section) could not be added " + ending(course: course, listIsBusy: listIsBusy)
    }

    /// Add Class…, in a new unit or as a copy, while the course's unit word
    /// is being renamed (#899 u7-19b; Round 15's pattern for an action not
    /// named in the ruling). `count` is how many classes were asked for
    /// (ruling 220.3).
    static func addClass(noun: ClassNoun, count: Int, course: String, listIsBusy: Bool) -> String {
        let word: String = count == 1 ? noun.singular : noun.plural
        return "The \(word) could not be added " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func unitWord(course: String, listIsBusy: Bool) -> String {
        return "The unit word could not be changed " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func restoreSection(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Section \(section) could not be restored " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func restoreCourse(course: String, listIsBusy: Bool) -> String {
        return "\(course) could not be restored " + ending(course: course, listIsBusy: listIsBusy)
    }

    /// Only the reason, since the title above it has said what could not be
    /// done (ruling 227.6; `renameCourse`, `renameCourseWhenTheListIsBusy`).
    static func renameCourse(course: String, listIsBusy: Bool) -> String {
        if listIsBusy {
            return "Another change is still being made."
        }
        return "Another change to \(course) is still being made."
    }

    static func removeCourse(course: String, listIsBusy: Bool) -> String {
        return "\(course) could not be removed " + ending(course: course, listIsBusy: listIsBusy)
    }

    /// Remove Course's sentence with the group's name (Russell's ruling 57).
    static func removeGroup(group: String, listIsBusy: Bool) -> String {
        return removeCourse(course: group, listIsBusy: listIsBusy)
    }

    static func removeSection(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Section \(section) could not be removed " + ending(course: course, listIsBusy: listIsBusy)
    }

    // Round 18 (Russell, 2026-12-15): the pattern's remaining sentences.

    static func copyPage(page: String, course: String, listIsBusy: Bool) -> String {
        return "“\(page)” could not be copied " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func newCourse(course: String) -> String {
        return "\(course) could not be created because another change is still being made."
    }

    static func deployLaterSet(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Deploy Later could not be set for Section \(section) " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func deployLaterCancelled(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Deploy Later could not be cancelled for Section \(section) " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func timetable(section: Int, course: String, listIsBusy: Bool) -> String {
        return "The timetable for Section \(section) could not be saved " + ending(course: course, listIsBusy: listIsBusy)
    }

    // Round 27 number 2 (Russell, 2026-12-16): {folder} the special folder's
    // name as the sidebar shows it before the rename; {nouns} the course's
    // own class word, plural and lower case.

    static func renameFolder(folder: String, course: String, listIsBusy: Bool) -> String {
        return "“\(folder)” could not be renamed " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func saveCourseSettings(course: String, listIsBusy: Bool) -> String {
        return "The settings for \(course) could not be saved " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func redateClasses(section: Int, course: String, noun: ClassNoun, listIsBusy: Bool) -> String {
        return "The \(noun.plural) in Section \(section) could not be re-dated "
            + ending(course: course, listIsBusy: listIsBusy)
    }

    static func makeRoomForClasses(section: Int, course: String, noun: ClassNoun, listIsBusy: Bool) -> String {
        return "Room for new \(noun.plural) could not be made in Section \(section) "
            + ending(course: course, listIsBusy: listIsBusy)
    }

    // Ruling 220.2 (Russell, 2026-12-24): `what` is the pages asked for, as
    // the title of `SaveThatStopped` names them.

    static func publishPages(what: String, course: String, listIsBusy: Bool) -> String {
        return "\(what) could not be published " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func hidePages(what: String, course: String, listIsBusy: Bool) -> String {
        return "\(what) could not be hidden " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func duplicatePage(course: String, listIsBusy: Bool) -> String {
        return "The page could not be duplicated " + ending(course: course, listIsBusy: listIsBusy)
    }

    static func getReadyForTheStartOfTheYear(section: Int, course: String, listIsBusy: Bool) -> String {
        return "\(course) Section \(section) could not be made ready for the start of the year "
            + ending(course: course, listIsBusy: listIsBusy)
    }

    // Round 23 number 3 (Russell, 2026-12-16).

    static func replaceReferenceCourse(course: String, listIsBusy: Bool) -> String {
        return "\(course) could not be replaced " + ending(course: course, listIsBusy: listIsBusy)
    }

    // MARK: - Functions: the support log (Round 15 ruling 3, Round 18 item 5)

    /// The trail's line for a whole-course restore refused for this reason.
    static func restoreCourseTrailLine(course: String, listIsBusy: Bool) -> String {
        return "Restore of \(course) not started: " + trailEnding(listIsBusy: listIsBusy)
    }

    /// The trail's line for a one-section restore refused for this reason.
    static func restoreSectionTrailLine(section: Int, course: String, listIsBusy: Bool) -> String {
        return "Restore of \(course) Section \(section) not started: " + trailEnding(listIsBusy: listIsBusy)
    }

    private static func trailEnding(listIsBusy: Bool) -> String {
        if listIsBusy {
            return "another change was still being made."
        }
        return "another change to this course was still being made."
    }
}
