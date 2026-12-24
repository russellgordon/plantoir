import Foundation

/// A file whose lock stops an Undo or a Redo (rulings 220.4 and 220.5,
/// `shared-rules.json` → `undo.lockedFiles`): the teacher's own is never
/// unlocked and the message names it; one Plantoir keeps for itself is
/// unlocked, and locked again if the Undo is put back.
nonisolated enum UndoLockedFile {

    // MARK: - Stored properties

    /// The visible files that are Plantoir's own, by name
    /// (`lockedFiles.plantoirsOwnFiles`). Besides these only what a leading
    /// dot hides is: a file's ending never decides, so a teacher's own
    /// script or stylesheet is theirs.
    static let plantoirsOwnFileNames: [String] = ["course_config.json"]

    // MARK: - Functions

    /// Whether a path is one the teacher can see and knows by its name (the
    /// review of Mac A, M1; `lockedFiles.whoseFileCases`): a page, a folder,
    /// a picture, a script or any other file of theirs, with no part hidden
    /// by a leading dot. A place that is not a file (a setting, a website)
    /// and a file Plantoir keeps for itself are never named.
    static func isTheTeachersOwn(_ path: String) -> Bool {
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: true)
        // A setting or a website has its colon before the first slash; one
        // after it is a slash the teacher typed in a name in the Finder.
        if let first = parts.first, first.contains(":"), !path.hasPrefix("/") {
            return false
        }
        guard let last = parts.last else {
            return false
        }
        for part in parts {
            if part.hasPrefix(".") {
                return false
            }
        }
        for plantoirsOwn in plantoirsOwnFileNames {
            if last.lowercased() == plantoirsOwn {
                return false
            }
        }
        return true
    }

    /// The file of Plantoir's own whose lock may be what refused this
    /// change, or nil: refused for a lock, a file's content or a file's
    /// move, not the teacher's own, and not in a course kept for reference.
    static func plantoirsOwn(stopping target: UndoSwapTarget, _ refusal: UndoRefusal, root: URL) -> URL? {
        guard case .couldNotWrite(_, _, .locked) = refusal else {
            return nil
        }
        var path: String = target.relativePath
        var file: URL = target.url
        switch target.change {
        case .file:
            break
        case .moveHere(let from, let fromPath, _):
            path = fromPath
            file = from
        default:
            return nil
        }
        if isTheTeachersOwn(path) || isInACourseKeptForReference(path, root: root) {
            return nil
        }
        return file
    }

    /// Whether any folder a path is in is a course kept for reference,
    /// asked of the settings file on the disk.
    static func isInACourseKeptForReference(_ path: String, root: URL) -> Bool {
        var folder: URL = root
        for part in path.split(separator: "/", omittingEmptySubsequences: true).dropLast() {
            folder = folder.appendingPathComponent(String(part))
            if ReferenceLock.frozenCourseOnDisk(at: folder) != nil {
                return true
            }
        }
        return false
    }

    /// Clears the Finder's Locked checkbox of one file. True only when the
    /// file itself was locked and no longer is: never a folder.
    static func unlock(_ file: URL) -> Bool {
        return setLocked(false, on: file)
    }

    /// Locks a file again, as it was before `unlock`. One that could not be
    /// locked leaves a line on the activity trail, naming it by `path`.
    static func lockAgain(_ file: URL, path: String) {
        if setLocked(true, on: file) || ReferenceLock.isLocked(file) {
            return
        }
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: "Undo", step: "locking a file again", about: path, errorKind: nil, next: "The file is left unlocked."
        )
        ActivityTrail.note(.actionMetAnError, line)
    }

    /// True when the lock was changed. Every other flag stays as it is.
    private static func setLocked(_ locked: Bool, on file: URL) -> Bool {
        return file.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return false
            }
            var information: stat = stat()
            if lstat(path, &information) != 0 || information.st_mode & S_IFMT != S_IFREG {
                return false
            }
            let theLock: UInt32 = UInt32(UF_IMMUTABLE)
            let isLocked: Bool = information.st_flags & theLock != 0
            if isLocked == locked {
                return false
            }
            let flags: UInt32 = locked ? information.st_flags | theLock : information.st_flags & ~theLock
            return chflags(path, flags) == 0
        }
    }
}
