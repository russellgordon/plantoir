import Foundation

/// The archive a restore from Archived takes, moved into the hidden held
/// place (`UndoHeldByZip.heldPlace`) by a step whose swap is the restore's
/// own (#1162): a course or a section put back over the one that is there.
///
/// The step names the move as one `move` op, so Undo lists the archive under
/// Archived again and Redo takes it off. It is made once the step has begun
/// and before anything in the course moves, and put back when the restore
/// did not happen.
nonisolated final class UndoArchiveMove {

    // MARK: - Stored properties

    let archiveURL: URL

    let workingFolderURL: URL

    /// Whether the archive is in the held place by this move.
    private var isMade: Bool = false

    // MARK: - Computed properties

    /// Where the step leaves the archive, inside the working folder.
    var heldPath: String {
        return UndoHeldByZip.heldPlace + "/" + archiveURL.lastPathComponent
    }

    var heldURL: URL {
        return UndoPlacePath.url(root: workingFolderURL, relative: heldPath)
    }

    // MARK: - Initializer

    init(archiveURL: URL, workingFolderURL: URL) {
        self.archiveURL = archiveURL
        self.workingFolderURL = workingFolderURL
    }

    // MARK: - Functions

    /// The step's `move` op, read from the archive as it is now.
    func plan() throws -> UndoOp {
        guard let from = UndoPlacePath.relative(of: archiveURL.path, under: workingFolderURL),
              let sha = UndoHash.sha256(ofFileAt: archiveURL),
              !FileManager.default.fileExists(atPath: heldURL.path) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        return UndoOp.moveFile(from: from, to: heldPath, sha: sha)
    }

    /// Moves the archive, once the step has begun.
    func make() throws {
        try FileManager.default.createDirectory(at: heldURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try FileManager.default.moveItem(at: archiveURL, to: heldURL)
        isMade = true
    }

    /// Lists the archive under Archived again: the restore did not happen.
    func putBack() {
        if !isMade {
            return
        }
        if !FileManager.default.fileExists(atPath: archiveURL.path) {
            try? FileManager.default.moveItem(at: heldURL, to: archiveURL)
        }
        isMade = false
    }
}
