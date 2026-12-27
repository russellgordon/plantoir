import Foundation

/// A place Undo writes, as a `String` path whose UTF-8 is the name's bytes
/// (#899 U4d-0a, `shared-rules.json` → `undo.namesAreBytes`).
///
/// Measured on macOS 26.7.3, APFS: a `URL` made from a `String` re-spells
/// `é` precomposed (`c3 a9`) as decomposed (`65 cc 81`) at once, in `.path`
/// and in its file-system form, and so does every URL derived from one, and
/// `FileManager.createDirectory`, `moveItem` and `Data.write(to:)` re-spell
/// what they create. APFS finds a name under either spelling, and a rename
/// OVER an entry keeps the entry's name, so only a NEW entry takes the
/// spelling of the path it is made by. A picture's name is written into the
/// page that embeds it, and a builder that compares names as bytes would
/// lose the picture if the file landed re-spelled. So every place Undo
/// makes is joined here by String concatenation and made by a C call on
/// that String (`mkdir`, `open`, `rename`, `renamex_np`), and every path a
/// step records is taken from the given path's own parts. A name is
/// normalised only to COMPARE (`UndoOp.partInside`), never here.
nonisolated enum UndoPlacePath {

    // MARK: - Functions

    /// A URL for `path` that keeps its bytes in `.path`, for a caller that
    /// hands the door a name it must keep (Copy a Page's pictures). No URL
    /// derived from it (`standardizedFileURL`, `deletingLastPathComponent`,
    /// `appendingPathComponent`) keeps them: derive from the String instead.
    static func url(forPath path: String) -> URL {
        return path.withCString { characters in
            return URL(fileURLWithFileSystemRepresentation: characters, isDirectory: false, relativeTo: nil)
        }
    }

    /// A URL for `relative` inside `root` that keeps the relative path's
    /// bytes in `.path` (#899 U4d-0b): `join`, then `url(forPath:)`. For
    /// every place Undo, Redo and recovery name from a recorded path.
    static func url(root: URL, relative: String) -> URL {
        return url(forPath: join(root: root.path, relative: relative))
    }

    /// The URL of `name` in the folder holding `path`, keeping both their
    /// bytes: a staged, kept or visible name beside a place.
    static func url(beside path: String, named name: String) -> URL {
        return url(forPath: join(root: parent(of: path), relative: name))
    }

    /// `relative` inside `root`: the root's own path, `/`, then the relative
    /// path, by String concatenation only.
    static func join(root: String, relative: String) -> String {
        if relative.isEmpty {
            return root
        }
        if root.hasSuffix("/") {
            return root + relative
        }
        return root + "/" + relative
    }

    /// The parts of an absolute path, `.` and empty parts dropped and `..`
    /// taking the part before it away, each part's bytes as given.
    static func parts(of path: String) -> [String] {
        var result: [String] = []
        for piece in path.split(separator: "/", omittingEmptySubsequences: true) {
            let part: String = String(piece)
            if part == "." {
                continue
            }
            if part == ".." {
                if !result.isEmpty {
                    result.removeLast()
                }
                continue
            }
            result.append(part)
        }
        return result
    }

    /// The path spelled from its parts: `/` and the parts, one `/` apart.
    static func path(fromParts parts: [String]) -> String {
        if parts.isEmpty {
            return "/"
        }
        return "/" + parts.joined(separator: "/")
    }

    /// The folder holding `path`.
    static func parent(of path: String) -> String {
        var pathParts: [String] = parts(of: path)
        if !pathParts.isEmpty {
            pathParts.removeLast()
        }
        return UndoPlacePath.path(fromParts: pathParts)
    }

    /// The last part of `path`, as given.
    static func lastPart(of path: String) -> String {
        return parts(of: path).last ?? ""
    }

    /// Whether anything is at `path` (a link counts, and is not followed).
    static func somethingIsAt(_ path: String) -> Bool {
        var information: stat = stat()
        return lstat(path, &information) == 0
    }

    /// `path` with every link resolved, for a place that may not exist yet:
    /// its deepest existing folder by `realpath` (which gives the names as
    /// the disk stores them), the parts below it added back as given.
    static func canonical(_ path: String) -> String {
        var existingParts: [String] = parts(of: path)
        var below: [String] = []
        while !existingParts.isEmpty && !FileManager.default.fileExists(atPath: UndoPlacePath.path(fromParts: existingParts)) {
            below.insert(existingParts.removeLast(), at: 0)
        }
        var resolved: String = UndoPlacePath.path(fromParts: existingParts)
        if let real = realpath(resolved, nil) {
            resolved = String(cString: real)
            free(real)
        }
        for part in below {
            resolved = join(root: resolved, relative: part)
        }
        return resolved
    }

    /// The path of `path` inside `root`, forward slashes, or nil: the root
    /// made canonical by `realpath` (so `/var` and `/private/var` are one),
    /// the part below it taken from the given path's own parts, never
    /// through a URL.
    static func relative(of path: String, under root: URL) -> String? {
        let rootPath: String = canonical(root.path) + "/"
        let placePath: String = canonical(path)
        if !placePath.hasPrefix(rootPath) {
            return nil
        }
        return String(placePath.dropFirst(rootPath.count))
    }

    /// Makes every missing folder down to `path` itself, by `mkdir` on the
    /// String, shallowest first; each folder made is returned, shallowest
    /// first. False when `path` is still not a folder afterwards.
    @discardableResult
    static func makeFolders(_ path: String, made: inout [String]) -> Bool {
        let folderParts: [String] = parts(of: path)
        var built: [String] = []
        for part in folderParts {
            built.append(part)
            let folder: String = UndoPlacePath.path(fromParts: built)
            if FileManager.default.fileExists(atPath: folder) {
                continue
            }
            if let answered = UndoKillPoints.makingAFolderFails?(folder) {
                errno = answered
                return false
            }
            if mkdir(folder, 0o755) == 0 {
                made.append(folder)
            } else if errno != EEXIST {
                return false
            }
        }
        var isFolder: ObjCBool = false
        return FileManager.default.fileExists(atPath: path, isDirectory: &isFolder) && isFolder.boolValue
    }

    /// A rename onto `to` that never replaces what is there: false when
    /// anything is there, or it failed, with `errno` saying which. A new
    /// entry at `to` has exactly `to`'s bytes.
    static func renameExclusively(_ from: String, onto to: String) -> Bool {
        let failure: Int32 = renameRefusingWhatIsThere(from, to)
        errno = failure
        return failure == 0
    }

    /// The one rename that never replaces (`RENAME_EXCL`): 0 when it went,
    /// `EEXIST` when anything is at `to`, otherwise the error number.
    ///
    /// Some drives have no such rename: exFAT, which many USB sticks use,
    /// answers `ENOTSUP` for a file and a folder alike (measured
    /// 2026-12-23), others may answer `EINVAL`. There it looks first and
    /// then renames plainly (#1124). The look is what keeps the promise: a
    /// plain rename replaces a file, and an empty folder, without a word.
    /// Something put at `to` in the instant between the two is not seen.
    static func renameRefusingWhatIsThere(_ from: UnsafePointer<CChar>, _ to: UnsafePointer<CChar>) -> Int32 {
        var failure: Int32 = 0
        if let answered = UndoKillPoints.exclusiveRenameFails?(String(cString: from), String(cString: to)) {
            failure = answered
        } else if renamex_np(from, to, UInt32(RENAME_EXCL)) != 0 {
            failure = errno
        }
        if !hasNoExclusiveRename(failure) {
            return failure
        }
        // Only "not there" is free: a drive that could not look just now has
        // not said so, and its own error is the answer.
        let place: String = String(cString: to)
        let looked: Int32 = lookAt(place)
        if looked == 0 {
            if !isOneItemSpelledTwoWays(String(cString: from), place) {
                return EEXIST
            }
        } else if looked != ENOENT && looked != ENOTDIR {
            return looked
        }
        return Darwin.rename(from, to) == 0 ? 0 : errno
    }

    /// Looks at a place: 0 when something is there, otherwise the error
    /// number (`ENOENT` or `ENOTDIR` when nothing is).
    static func lookAt(_ place: String) -> Int32 {
        if let answered = UndoKillPoints.lookBeforeARenameFails?(place) {
            return answered
        }
        var information: stat = stat()
        return lstat(place, &information) == 0 ? 0 : errno
    }

    /// Whether an error number says the drive has no rename that never
    /// replaces, rather than that this one failed.
    static func hasNoExclusiveRename(_ failure: Int32) -> Bool {
        return failure == ENOTSUP || failure == EINVAL
    }

    /// Whether two paths are one item whose name differs only in its
    /// capitals, on a drive that does not tell them apart: what is "at" the
    /// new spelling is then the item itself, and nothing is in its way.
    static func isOneItemSpelledTwoWays(_ first: String, _ second: String) -> Bool {
        if lastPart(of: first).caseInsensitiveCompare(lastPart(of: second)) != .orderedSame {
            return false
        }
        var firstItem: stat = stat()
        var secondItem: stat = stat()
        if lstat(first, &firstItem) != 0 || lstat(second, &secondItem) != 0 {
            return false
        }
        // Two names of one file by a hard link are two items here, and only
        // a file has them: a plain rename of one onto the other does nothing.
        if firstItem.st_nlink > 1 && firstItem.st_mode & S_IFMT != S_IFDIR {
            return false
        }
        return firstItem.st_dev == secondItem.st_dev && firstItem.st_ino == secondItem.st_ino
    }

    /// A rename onto `to`, replacing what is there (which keeps its name).
    static func rename(_ from: String, onto to: String) -> Bool {
        return Darwin.rename(from, to) == 0
    }
}
