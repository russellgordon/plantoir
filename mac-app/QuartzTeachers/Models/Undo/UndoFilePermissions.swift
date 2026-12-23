import Foundation

/// A file's permissions as a step's record carries them (#961): three octal
/// digits, such as "600" for a file only the teacher can read, and nil for
/// the plain ones (644), which every file an Undo or a Redo makes has unless
/// its record says otherwise. `contracts/file-formats.json` →
/// `undoJournal.opKinds.writeFile`. Mac only.
nonisolated enum UndoFilePermissions {

    // MARK: - Stored properties

    /// The permissions a file has when nothing says otherwise.
    static let plain: mode_t = 0o644

    // MARK: - Functions

    /// What a record carries for the file at `url` now: nil when it has the
    /// plain permissions, or when nothing is there.
    static func read(at url: URL) -> String? {
        var information: stat = stat()
        let found: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return lstat(path, &information)
        }
        if found != 0 {
            return nil
        }
        let mode: mode_t = information.st_mode & 0o777
        if mode == plain {
            return nil
        }
        return String(mode, radix: 8)
    }

    /// The permissions a record names, or nil when it names none a record
    /// can carry (one to three octal digits, no leading zero).
    static func mode(of permissions: String?) -> mode_t? {
        guard let permissions, permissions.count <= 3, let mode = mode_t(permissions, radix: 8) else {
            return nil
        }
        if String(mode, radix: 8) != permissions {
            return nil
        }
        return mode
    }
}
