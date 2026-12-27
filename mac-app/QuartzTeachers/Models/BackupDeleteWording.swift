import Foundation

/// The words of the one question Delete Backup can ask (#899 U5b, Russell's
/// round 6 Q2): only on a drive with no Trash, in the Finder's words.
/// Pinned by `contracts/course-management.json` -> `deleteBackup`, with
/// the reasons an item was not moved (`notMoved`, the U5b review's LOW 1).
nonisolated enum BackupDeleteWording {

    // MARK: - Stored properties

    static let noTrashMessage: String = "This item will be deleted immediately. You can\u{2019}t undo this action."

    static let noTrashDelete: String = "Delete"

    static let noTrashCancel: String = "Cancel"

    // MARK: - Functions

    static func noTrashTitle(fileName: String) -> String {
        return "Are you sure you want to delete \u{201C}\(fileName)\u{201D}?"
    }

    /// The command that deletes one archive, or a whole group in Archived,
    /// naming the number (ruling 269.2; `deleteArchive.title` and
    /// `.titleSeveral`).
    static func deleteArchivesCommand(count: Int) -> String {
        if count == 1 {
            return "Delete Archive"
        }
        return "Delete \(count) Archives"
    }

    /// The alert's sentence for a group's archives that are still there.
    static func archivesNotDeleted(count: Int, reason: String) -> String {
        if count == 1 {
            return "1 archive could not be deleted: \(reason)"
        }
        return "\(count) archives could not be deleted: \(reason)"
    }

    /// Why an item was not moved when its step could not be written down,
    /// another change was being saved, or it could not be read just now:
    /// all three say the same (Russell, round 11, 2026-12-13: "Users don't
    /// need to know about Plantoir internals."). `thing` is "backup" or
    /// "archive"; the sentence follows `count`; `action` is the command's
    /// title as the teacher chose it ("Delete 3 Backups").
    static func notMovedForAMoment(thing: String, count: Int, action: String) -> String {
        if count == 1 {
            return "Another change was still being saved, so the \(thing) was left where it was. Try \(action) again in a moment."
        }
        return "Another change was still being saved, so the \(thing)s were left where they were. Try \(action) again in a moment."
    }

    /// Why an item was not moved when the Trash could not take it in a way
    /// Undo can bring back (round 11, approved as written).
    static func notMovedTrashCannotTakeIt(thing: String, count: Int) -> String {
        if count == 1 {
            return "The Trash on this drive could not take the \(thing) in a way Undo can bring back, "
                + "so it was left where it was. To remove it, delete it in the Finder."
        }
        return "The Trash on this drive could not take the \(thing)s in a way Undo can bring back, "
            + "so they were left where they were. To remove them, delete them in the Finder."
    }
}
