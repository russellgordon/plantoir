import Foundation

/// What stands where a backup's course goes, before a whole-course restore:
/// it says which fact the question shows about the course as it is now.
nonisolated enum CourseBeforeARestore: Equatable, Sendable {

    // MARK: - Cases

    /// A course the sidebar lists: it moves to Archived first.
    case listed

    /// A folder that is there but is not one: it is kept with its backups.
    case folderNotListed

    case noFolder
}

/// Restore from Backup…'s question about one backup, worked out once when it
/// is asked (#1002), so nothing in it changes while its sheet is closing.
struct BackupRestoreQuestion: Identifiable {

    // MARK: - Stored properties

    let item: BackupItem

    /// The section offered on its own (R43-83), or nil when only the whole
    /// course can go back.
    let section: Int?

    let question: FactsQuestion

    // MARK: - Computed properties

    var id: BackupItem.ID {
        return item.id
    }
}
