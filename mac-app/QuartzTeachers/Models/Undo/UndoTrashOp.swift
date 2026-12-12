import Foundation

/// The seam a trash call goes through (#899 U5a).
nonisolated protocol UndoTrashing: Sendable {
    /// Moves the item at `url` to the Trash and gives back where it is now.
    func trashItem(at url: URL) throws -> URL
}

nonisolated extension JournaledWrite {

    // MARK: - Functions

    static func perform(
        trashing path: String, draft: UndoOpsDraft, in journal: UndoJournal, mode: UndoMode, trashing: UndoTrashing
    ) throws -> JournaledWriteOutcome {
        return .refused(.notReadable)
    }
}
