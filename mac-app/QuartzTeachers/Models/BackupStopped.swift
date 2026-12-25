import Foundation

/// What a teacher reads when the backup of a course that an action saves
/// first could not be saved, so the action changed nothing (rulings 222.2,
/// 223.1, 223.2, 224.G4 and 225.2): a title and one sentence. In the contract as
/// `course-management.json` → `backups.stoppedByTheBackup`, which Windows
/// says too. Never a path, and never the system's own message.
nonisolated struct BackupStopped: Equatable, Sendable {

    // MARK: - Types

    /// The words both platforms say, retyped from the contract and pinned key
    /// by key (`BackupStoppedTests`).
    enum Wording {

        // MARK: - Stored properties

        static let anyOther: String =
            "Make sure your working folder is available and has free space, then try again."
        static let cancelButton: String = "Cancel"
        static let tryAgainButton: String = "Try Again"

        // MARK: - Functions

        static func title(course: String, notDone: String) -> String {
            return "\(course) could not be backed up, so \(notDone)."
        }
    }

    /// What the action did not do, which ends the title (`wording.notDone`).
    enum NotDone: String, CaseIterable, Sendable {
        case nothingChanged
        case noDatesChanged
        case pageNotChanged
        case nothingMoved
        case noPagesCreated
        case nothingCopied
        case nothingRenamed

        // MARK: - Computed properties

        var words: String {
            switch self {
            case .nothingChanged:
                return "nothing was changed"
            case .noDatesChanged:
                return "no dates were changed"
            case .pageNotChanged:
                return "the page was not changed"
            case .nothingMoved:
                return "nothing was moved"
            case .noPagesCreated:
                return "no pages were created"
            case .nothingCopied:
                return "nothing was copied"
            case .nothingRenamed:
                return "nothing was renamed"
            }
        }
    }

    // MARK: - Stored properties

    /// That the course could not be backed up, and what was left alone.
    let title: String

    /// What to do about it.
    let sentence: String

    // MARK: - Initializer

    /// `course` is the course's code as the sidebar shows it. `error` stopped
    /// the backup; nil when it was never begun. A reason Plantoir names itself,
    /// such as a picture that cannot be read, has a sentence of its own.
    init(course: String, notDone: NotDone, error: Error?) {
        title = Wording.title(course: course, notDone: notDone.words)
        if let error, !CourseArchiver.isAPlainBackUpFailure(error) {
            sentence = error.localizedDescription
        } else {
            sentence = Wording.anyOther
        }
    }

    // MARK: - Computed properties

    /// The same words with no alert to say them in, a paragraph each.
    var asSentences: String {
        return title + "\n\n" + sentence
    }
}
