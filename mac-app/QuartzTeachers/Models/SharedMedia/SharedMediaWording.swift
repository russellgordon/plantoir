import Foundation

/// Every sentence `SharedMediaStore.Problem` can show a teacher, as
/// `contracts/course-management.json` → `backups.sharedMedia.wording`
/// holds them (#785, F3), so Windows shows the same words. Each template is
/// the contract's, placeholders and all; `Problem.errorDescription` builds
/// its sentence only by filling one. Pinned by `SharedMediaContractTests`.
nonisolated enum SharedMediaWording {

    // MARK: - Stored properties

    /// `{CODE}` and `{WHEN}` are what the Backups list shows for a backup,
    /// its Course and Made columns (`BackupItem.courseCode` and
    /// `whenDescription`), never its file name (THE MODEL, lines 1 and 4).
    static let codePlaceholder: String = "{CODE}"
    static let whenPlaceholder: String = "{WHEN}"
    static let pathPlaceholder: String = "{PATH}"
    static let countPlaceholder: String = "{COUNT}"

    static let notASmallBackupName: String =
        "No backup was saved."
    static let nameAlreadyTaken: String =
        "A backup of {CODE} made {WHEN} is already there, so nothing was written over it."
    static let mediaUnreadable: String =
        "\"{PATH}\" could not be read, so no backup was saved.\n\n"
        + "Wait for the working folder to finish syncing, then try again. "
        + "If it happens again, open \"{PATH}\" to check that the file is not damaged."
    static let mediaFolderUnreadable: String =
        "\"{PATH}\" could not be read, so no backup was saved.\n\n"
        + "Wait for the working folder to finish syncing, then try again. "
        + "If it happens again, open the folder \"{PATH}\" in the Finder to check that it can be opened."
    static let mediaNameCannotBeKept: String =
        "\"{PATH}\" has a backslash in its name, so no backup was saved. "
        + "Rename it, then try again."
    static let mediaChangedWhileBeingSaved: String =
        "\"{PATH}\" changed while the backup was being saved, so no backup was saved. "
        + "Try again."
    static let copyDidNotMatch: String =
        "The copy of \"{PATH}\" did not match the original, so no backup was saved. Try again."
    static let tooManyEntries: String =
        "The course’s Media folder holds more than {COUNT} files and folders, so no backup was saved. Move what you no longer need out of Media, then try again."
    static let couldNotSave: String =
        "The backup could not be saved. Try again."
    /// Back Up Now's own alert, for the plain failure only
    /// (`CourseArchiver.isAPlainBackUpFailure`; #785 MP3, Russell's ruling
    /// 9 of 2026-12-07, approved as written).
    static let backupCouldNotBeSavedTitle: String =
        "The backup could not be saved."
    static let backupCouldNotBeSaved: String =
        "Your course has not been changed. This can happen when the working folder is busy syncing "
        + "or cannot be reached. Try again in a moment. If it happens again, check that the working "
        + "folder is available."
    static let backupFolderUnreadable: String =
        "A folder the backup needs could not be opened, so no backup was saved. Try again."
    static let backupDidNotReadBack: String =
        "The backup was not complete when it was checked, so no backup was saved. Try again."
    static let restoreFolderUnreadable: String =
        "A folder the restore needs could not be opened, so nothing was changed. Wait for the working folder to finish syncing, then try again."
    static let couldNotMakeAFolder: String =
        "The restore could not make the folder \"{PATH}\", so nothing was changed."
    static let listUnreadable: String =
        "The backup of {CODE} made {WHEN} could not be read, so nothing was changed."
    static let couldNotKeepForUndo: String =
        "This change could not be kept for Undo."
    static let mediaNotPutBack: String =
        "The pictures in the backup of {CODE} made {WHEN} were not put back, so nothing was changed."

    /// What fills `{CODE}` and `{WHEN}` for a name that does not read as a
    /// backup, so no sentence shows a file name (785b-4, LOW 2).
    static let codeNotRead: String = "this course"
    static let whenNotRead: String = "at a time that could not be read"

    // MARK: - Functions

    /// A template with its one placeholder filled.
    static func filled(_ template: String, _ placeholder: String, with value: String) -> String {
        return template.replacingOccurrences(of: placeholder, with: value)
    }

    /// A template naming a backup, filled with what the Backups list shows
    /// for `fileName`.
    static func withBackup(_ template: String, _ fileName: String) -> String {
        let shown: (code: String, when: String) = shownInBackups(fileName)
        let withCode: String = filled(template, codePlaceholder, with: shown.code)
        return filled(withCode, whenPlaceholder, with: shown.when)
    }

    /// What the Backups list shows for a backup's file name: `BackupItem`'s
    /// own reading of it, which reads a small backup as its whole twin
    /// (THE MODEL line 1). A name that does not read as
    /// a backup is reached only by a programmer's mistake; it is shown as
    /// `codeNotRead` and `whenNotRead` (the code before `_backup_` when
    /// there is one), so no sentence shows a file name (785b-4, LOW 2).
    static func shownInBackups(_ fileName: String) -> (code: String, when: String) {
        let marker: String = "_backup_"
        guard let markerRange = fileName.range(of: marker) else {
            return (code: codeNotRead, when: whenNotRead)
        }
        let code: String = String(fileName[..<markerRange.lowerBound])
        let listed: BackupItem? = BackupItem.from(
            fileURL: URL(fileURLWithPath: "/").appendingPathComponent(fileName), courseCode: code
        )
        guard let listed else {
            return (code: code, when: whenNotRead)
        }
        return (code: listed.courseCode, when: listed.whenDescription)
    }

    /// How a sentence names a backup: by its course and when it was made, as
    /// the Backups list shows them, never by its file (ruling 211.23).
    static func theBackup(_ fileName: String) -> String {
        return withBackup("the backup of {CODE} made {WHEN}", fileName)
    }

    static func withPath(_ template: String, _ path: String) -> String {
        return filled(template, pathPlaceholder, with: path)
    }

    /// The count as this Mac writes numbers ("200,000"; review 1, L4).
    static func withCount(_ template: String, _ count: Int) -> String {
        return filled(template, countPlaceholder, with: count.formatted())
    }
}
