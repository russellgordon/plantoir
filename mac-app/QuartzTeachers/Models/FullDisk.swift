import Foundation

/// Whether a full disk is why something could not be written: asked of the
/// error itself and of every error inside it, never of its words, which
/// change with the Mac's language.
///
/// Asked by Import Courses for Reference
/// (`shared-rules.json` → `referenceCourses.importing.whenTheDiskFills`,
/// ruling 217.4, #595). `RestoreSwap.saysTheDiskIsFull` is another question:
/// it reads what a program printed, because its exit is all there is to ask
/// there. A backup's `zip` is asked it once, where it ended
/// (`isWhatZipPrinted`), and the answer is
/// carried from there as data (`couldNotSave(_:diskIsFull:)`).
nonisolated enum FullDisk {

    // MARK: - Functions

    static func isTheReason(for error: Error) -> Bool {
        if error is NoRoomToRecordTheStep {
            return true
        }
        if case ReferenceTreeCopier.Trouble.couldNotCopy(_, _, let systemError) = error {
            return FullDisk.isWhat(systemError)
        }
        if let journalError = error as? UndoJournalError {
            switch journalError {
            case .couldNotStoreContent(let systemError), .couldNotOpenTheLock(let systemError), .couldNotSync(let systemError):
                return FullDisk.isWhat(systemError)
            case .couldNotStartASegment(_, let systemError):
                return FullDisk.isWhat(systemError)
            default:
                return false
            }
        }
        if case JournaledStepError.refused(.couldNotWrite(_, let diskIsFull, _), _) = error {
            return diskIsFull
        }

        if case SharedMediaStore.Problem.couldNotSave(_, let diskIsFull) = error {
            return diskIsFull
        }
        if let problem = error as? ReferenceReplacer.Problem {
            switch problem {
            case .couldNotBackUp(_, let diskIsFull), .couldNotReplace(_, let diskIsFull):
                return diskIsFull
            default:
                return false
            }
        }

        let systemError: NSError = error as NSError
        if systemError.domain == NSCocoaErrorDomain && systemError.code == NSFileWriteOutOfSpaceError {
            return true
        }
        if systemError.domain == NSPOSIXErrorDomain && FullDisk.isWhat(Int32(truncatingIfNeeded: systemError.code)) {
            return true
        }
        for innerError in systemError.underlyingErrors {
            if FullDisk.isTheReason(for: innerError) {
                return true
            }
        }
        return false
    }

    /// The system's two numbers for it: no room on the disk, and no room left
    /// in this account's share of it.
    static func isWhat(_ systemError: Int32) -> Bool {
        return systemError == ENOSPC || systemError == EDQUOT
    }

    /// Whether the reason `zip` gave for stopping is a full disk. Its exit
    /// status (14) says only that a write failed, and the free space cannot
    /// be asked afterwards: `zip` has by then removed its part-made file, and
    /// the room is back (measured, #595).
    static func isWhatZipPrinted(_ output: Data) -> Bool {
        guard let reason = systemReason(zipPrinted: output) else {
            return false
        }
        return RestoreSwap.saysTheDiskIsFull(reason)
    }

    /// The one line in which `zip` gives the system's error: its own prefix,
    /// then the system's text for the number, in English on every Mac because
    /// `zip` takes up no language. On its ordinary OUTPUT, where it prints
    /// what stopped it; only its warnings, which can name a file, go to its
    /// error output. Nil when it gave none.
    static func systemReason(zipPrinted output: Data) -> String? {
        let printed: String = String(decoding: output, as: UTF8.self)
        for line in printed.components(separatedBy: "\n") {
            if line.hasPrefix("zip I/O error: ") {
                return line
            }
        }
        return nil
    }
}

/// A step could not be written down because the disk filled: the list keeps
/// what the pages held, and every file of a course it takes in, and where the
/// disk cannot share a file's space that is a second whole copy. Nothing was
/// changed.
///
/// Says what `couldNotRecordTheStep` says, so everything but the import, which
/// asks `FullDisk`, and `SaveThatStopped` (#1068) keeps its own words.
nonisolated struct NoRoomToRecordTheStep: LocalizedError {

    // MARK: - Computed properties

    var errorDescription: String? {
        return JournaledStepError.couldNotRecordTheStep.errorDescription
    }
}
