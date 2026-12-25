import Foundation

/// A course or a club that could not be renamed, with nothing changed,
/// because another change is still being made or because its folder itself
/// could not be renamed (rulings 227.6 and 227.7, #1031). In the contract as
/// `course-management.json` → `renameCourseThatStopped`, which Windows says
/// too. Never the system's own message, and never a word for what the course
/// is. Try Again renames with the name already typed.
nonisolated struct CourseRenameStopped: Error, LocalizedError, Equatable, Sendable {

    // MARK: - Types

    /// The words of `renameCourseThatStopped.wording`; the rest are said
    /// elsewhere too, and are used from there.
    enum Wording {

        // MARK: - Stored properties

        static let cancelButton: String = "Cancel"
        static let tryAgainButton: String = "Try Again"

        // MARK: - Functions

        static func locked(folder: String) -> String {
            return "“\(folder)” is locked. To unlock it, select it in the Finder, choose File ▸ Get Info, "
                + "and clear the Locked checkbox. Then choose Try Again."
        }
    }

    /// What stopped it, carried as data from the system's error.
    enum Cause: Equatable, Sendable {
        case anotherChange(listIsBusy: Bool)
        case diskFull
        case locked
        case anyOther

        // MARK: - Initializer

        /// Told by the error `step` stopped with and by the course's folder as
        /// it now is, never by the error's words (`whichIsSaid`).
        init(of error: Error, making step: JournaledStep, folder: URL) {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                self = .anotherChange(listIsBusy: RefusedForAnotherChange.listIsBusy(error))
                return
            }
            // Most often met at the Undo list, which says only that it could
            // not take the step; the step knows whether that was for room.
            if FullDisk.isTheReason(for: step.sayingWhenTheListHadNoRoom(error)) {
                self = .diskFull
                return
            }
            if case JournaledStepError.refused(let refusal, _) = error,
               refusal.problemOfTheFileItself(at: folder) == .locked {
                self = .locked
                return
            }
            self = .anyOther
        }
    }

    // MARK: - Stored properties

    /// The course's code as the sidebar still shows it.
    let course: String

    /// The course's own folder, by the name it still has.
    let folder: String

    let cause: Cause

    // MARK: - Computed properties

    /// Each paragraph under the title.
    var paragraphs: [String] {
        switch cause {
        case .anotherChange(let listIsBusy):
            return [
                RefusedForAnotherChange.renameCourse(course: course, listIsBusy: listIsBusy),
                RefusedForAnotherChange.waitAMoment,
            ]
        case .diskFull:
            return [SaveThatStopped.Wording.diskIsFull]
        case .locked:
            return [Wording.locked(folder: folder)]
        case .anyOther:
            return [BackupStopped.Wording.anyOther]
        }
    }

    var errorDescription: String? {
        return paragraphs.joined(separator: "\n\n")
    }

    // MARK: - Initializer

    init(course: String, folder: String, cause: Cause) {
        self.course = course
        self.folder = folder
        self.cause = cause
    }

    @MainActor
    init(course: Course, cause: Cause) {
        self.init(course: course.displayCode, folder: course.directoryURL.lastPathComponent, cause: cause)
    }
}
