import Foundation

/// The words of the one question Delete Backup can ask (#899 U5b, Russell's
/// round 6 Q2): only on a drive with no Trash, in the Finder's words.
/// Pinned by `contracts/course-management.json` -> `deleteBackup`.
nonisolated enum BackupDeleteWording {

    // MARK: - Stored properties

    static let noTrashMessage: String = "This item will be deleted immediately. You can\u{2019}t undo this action."

    static let noTrashDelete: String = "Delete"

    static let noTrashCancel: String = "Cancel"

    // MARK: - Functions

    static func noTrashTitle(fileName: String) -> String {
        return "Are you sure you want to delete \u{201C}\(fileName)\u{201D}?"
    }

    /// Why an item was not moved when its step could not be written down.
    static func notMovedCouldNotRecord(action: String) -> String {
        return CocoaError(.fileWriteUnknown).localizedDescription
    }

    /// Why an item was not moved while another change was being saved.
    static func notMovedAnotherChangeIsUnderWay(action: String) -> String {
        return CocoaError(.fileWriteUnknown).localizedDescription
    }

    /// Why an item was not moved when it could not be read just now.
    static func notMovedCouldNotReadIt(action: String) -> String {
        return CocoaError(.fileNoSuchFile).localizedDescription
    }

    /// Why an item was not moved when Undo could not bring it back.
    static func notMovedNotAFileUndoCanBringBack(action: String) -> String {
        return CocoaError(.fileNoSuchFile).localizedDescription
    }
}
