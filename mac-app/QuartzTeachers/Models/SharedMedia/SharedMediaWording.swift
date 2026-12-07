import Foundation

/// Every sentence `SharedMediaStore.Problem` can show a teacher, as
/// `contracts/course-management.json` → `backups.sharedMedia.wording`
/// holds them (#785, F3), so Windows shows the same words. Each template is
/// the contract's, placeholders and all; `Problem.errorDescription` builds
/// its sentence only by filling one. Pinned by `SharedMediaContractTests`.
nonisolated enum SharedMediaWording {

    // MARK: - Stored properties

    static let namePlaceholder: String = "{NAME}"
    static let pathPlaceholder: String = "{PATH}"
    static let countPlaceholder: String = "{COUNT}"
    static let reasonPlaceholder: String = "{REASON}"
    static let idPlaceholder: String = "{ID}"

    static let notASmallBackupName: String =
        "No backup was saved, because \"{NAME}\" is not a name a backup can have."
    static let nameAlreadyTaken: String =
        "A backup called \"{NAME}\" is already there, so nothing was written over it."
    static let mediaUnreadable: String =
        "\"{PATH}\" could not be read, so no backup was saved."
    static let mediaNameCannotBeKept: String =
        "\"{PATH}\" has a backslash in its name, so no backup was saved. "
        + "Rename it, then try again."
    static let mediaChangedWhileBeingSaved: String =
        "\"{PATH}\" changed while the backup was being saved, so no backup was saved. "
        + "Try again."
    static let copyDidNotMatch: String =
        "The copy of \"{PATH}\" did not match the original, so no backup was saved. Try again."
    static let tooManyEntries: String =
        "The course's Media folder holds more than {COUNT} files and folders, so no backup was saved."
    static let couldNotSave: String =
        "The backup could not be saved: {REASON}"
    static let backupFolderUnreadable: String =
        "A folder the backup needs could not be opened, so no backup was saved. Try again."
    static let backupDidNotReadBack: String =
        "The backup did not read back correctly, so no backup was saved. Try again."
    static let restoreFolderUnreadable: String =
        "A folder the restore needs could not be opened, so nothing was changed."
    static let couldNotMakeAFolder: String =
        "The restore could not make the folder \"{PATH}\", so nothing was changed."
    static let notASmallBackup: String =
        "\"{NAME}\" could not be read as a backup, so nothing was changed."
    static let listUnreadable: String =
        "\"{NAME}\" could not be read, so nothing was changed."
    static let badUndoStepID: String =
        "\"{ID}\" does not name a step that can be undone."
    static let mediaNotPutBack: String =
        "The pictures in \"{NAME}\" were not put back, so nothing was changed."

    // MARK: - Functions

    /// A template with its one placeholder filled.
    static func filled(_ template: String, _ placeholder: String, with value: String) -> String {
        return template.replacingOccurrences(of: placeholder, with: value)
    }

    static func withName(_ template: String, _ name: String) -> String {
        return filled(template, namePlaceholder, with: name)
    }

    static func withPath(_ template: String, _ path: String) -> String {
        return filled(template, pathPlaceholder, with: path)
    }

    static func withCount(_ template: String, _ count: Int) -> String {
        return filled(template, countPlaceholder, with: String(count))
    }

    static func withReason(_ template: String, _ reason: String) -> String {
        return filled(template, reasonPlaceholder, with: reason)
    }

    static func withID(_ template: String, _ id: String) -> String {
        return filled(template, idPlaceholder, with: id)
    }
}
