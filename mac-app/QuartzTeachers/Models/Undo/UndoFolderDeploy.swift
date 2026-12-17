import Foundation

/// The folder leg of a deploy step (#1071 D4b): a `folderDeploy` op judged
/// and moved. Each file the op names has two places, the destination and
/// the step's held place (`keptIn`), and two sides:
///
/// - as the deploy left it (after): the destination holds the deploy's
///   file (`written`, or nothing when the deploy removed it) and the held
///   place holds the file it replaced (`keptFiles`, or nothing when it
///   added it);
/// - as before the deploy (before): the destination holds the replaced
///   file (or nothing) and the held place holds the deploy's file (or
///   nothing), kept there so Redo has it.
///
/// Undo exchanges each file from after to before, then removes the folders
/// the deploy added, deepest first, when they are empty; Redo exchanges
/// back. Each file is judged and moved on its own, so a move cut off part
/// way leaves every file on one side or the other, and the move either way
/// finishes or reverses it. A file on neither side is a change since. A
/// destination that is not there at all (its disk not connected) cannot be
/// told, never a change since.
nonisolated enum UndoFolderDeploy {

    /// What one place holds: nothing, a file with this SHA-256, or
    /// something that is not that (a folder, a link, an unreadable file).
    enum Holding: Equatable {
        case nothing
        case file(String)
        case somethingElse
    }

    enum Verdict: Equatable {
        /// Every file is on the side it leaves: the move can go in.
        case canMove
        /// Every file is already on the side wanted.
        case alreadyThere
        /// This file (a path inside the destination) is on neither side.
        case changedSince(path: String)
        /// The destination could not be read (not connected).
        case cannotTell
    }

    // MARK: - Functions

    /// Every file path the op names, kept and written together, sorted.
    static func filePaths(of op: UndoOp) -> [String] {
        var paths: Set<String> = []
        for (path, _) in op.keptFiles ?? [:] {
            paths.insert(path)
        }
        for (path, _) in op.written ?? [:] {
            paths.insert(path)
        }
        return paths.sorted()
    }

    /// What the destination and the held place hold for `path` on one side.
    static func side(of op: UndoOp, path: String, afterTheDeploy: Bool) -> (destination: Holding, kept: Holding) {
        var deployed: Holding = .nothing
        if let sha = op.written?[path] {
            deployed = .file(sha)
        }
        var replaced: Holding = .nothing
        if let sha = op.keptFiles?[path] {
            replaced = .file(sha)
        }
        if afterTheDeploy {
            return (destination: deployed, kept: replaced)
        }
        return (destination: replaced, kept: deployed)
    }

    /// What `url` holds now.
    static func holding(at url: URL) -> Holding {
        var isFolder: ObjCBool = false
        let values: URLResourceValues? = try? url.resourceValues(forKeys: [.isSymbolicLinkKey])
        if values?.isSymbolicLink == true {
            return .somethingElse
        }
        if !FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
            return .nothing
        }
        if isFolder.boolValue {
            return .somethingElse
        }
        guard let sha = UndoHash.sha256(ofFileAt: url) else {
            return .somethingElse
        }
        return .file(sha)
    }

    /// The held place's folder, inside the working folder.
    static func keptPlace(of op: UndoOp, root: URL) -> URL? {
        guard let keptIn = op.keptIn, UndoHeldByZip.isInTheHeldPlace(keptIn) else {
            return nil
        }
        return URL(fileURLWithPath: UndoPlacePath.join(root: root.path, relative: keptIn), isDirectory: true)
    }

    /// Whether the destination folder itself is there.
    static func destinationIsThere(_ op: UndoOp) -> Bool {
        guard let destination = op.destination else {
            return false
        }
        var isFolder: ObjCBool = false
        return FileManager.default.fileExists(atPath: destination, isDirectory: &isFolder) && isFolder.boolValue
    }

    /// The op's state: `.after` as the deploy left it, `.before` as before
    /// it, `.cannotTell` when the destination is not there, else `.neither`.
    static func state(of op: UndoOp, root: URL) -> UndoOpState {
        switch verdict(op, direction: .backward, root: root) {
        case .canMove:
            return .after
        case .alreadyThere:
            return .before
        case .cannotTell:
            return .cannotTell
        case .changedSince:
            return .neither
        }
    }

    /// The op judged for a move this way.
    static func verdict(_ op: UndoOp, direction: UndoDirection, root: URL) -> Verdict {
        guard UndoDeployStep.folderShapeIsKnown(op), let destination = op.destination,
              let kept = keptPlace(of: op, root: root) else {
            return .cannotTell
        }
        if !destinationIsThere(op) {
            return .cannotTell
        }
        let leavingAfter: Bool = direction == .backward
        var everyOneThere: Bool = true
        var anyToMove: Bool = false
        for path in filePaths(of: op) {
            let atDestination: Holding = holding(at: URL(fileURLWithPath: destination).appendingPathComponent(path))
            let atKept: Holding = holding(at: kept.appendingPathComponent(path))
            let leaving = side(of: op, path: path, afterTheDeploy: leavingAfter)
            let wanted = side(of: op, path: path, afterTheDeploy: !leavingAfter)
            if atDestination == wanted.destination && atKept == wanted.kept {
                continue
            }
            everyOneThere = false
            if atDestination == leaving.destination && atKept == leaving.kept {
                anyToMove = true
                continue
            }
            return .changedSince(path: path)
        }
        if everyOneThere || !anyToMove {
            return .alreadyThere
        }
        return .canMove
    }

    /// Moves every file of the op this way, then (going back) removes the
    /// folders the deploy added when empty. A file already on the side
    /// wanted is left. On a failure every file moved is moved back and the
    /// path that failed is returned; nil when every file went in.
    static func move(_ op: UndoOp, direction: UndoDirection, root: URL) -> String? {
        guard let destination = op.destination, let kept = keptPlace(of: op, root: root) else {
            return op.destination ?? ""
        }
        let destinationURL: URL = URL(fileURLWithPath: destination, isDirectory: true)
        let leavingAfter: Bool = direction == .backward
        var moved: [String] = []
        for path in filePaths(of: op) {
            let atDestination: URL = destinationURL.appendingPathComponent(path)
            let atKept: URL = kept.appendingPathComponent(path)
            let wanted = side(of: op, path: path, afterTheDeploy: !leavingAfter)
            if holding(at: atDestination) == wanted.destination && holding(at: atKept) == wanted.kept {
                continue
            }
            if !exchange(atDestination, atKept) {
                var index: Int = moved.count - 1
                while index >= 0 {
                    _ = exchange(destinationURL.appendingPathComponent(moved[index]), kept.appendingPathComponent(moved[index]))
                    index -= 1
                }
                return path
            }
            moved.append(path)
        }
        if direction == .backward {
            removeEmptyAddedFolders(of: op, in: destinationURL)
        }
        return nil
    }

    /// Exchanges what `first` and `second` hold (either may hold nothing):
    /// a file moved aside beside `second` first, so neither is overwritten.
    /// Moves across disks copy then remove (`FileManager.moveItem`).
    static func exchange(_ first: URL, _ second: URL) -> Bool {
        let manager: FileManager = FileManager.default
        let firstHolds: Bool = manager.fileExists(atPath: first.path)
        let secondHolds: Bool = manager.fileExists(atPath: second.path)
        let aside: URL = second.deletingLastPathComponent()
            .appendingPathComponent(".plantoir-exchange-" + second.lastPathComponent)
        do {
            if firstHolds {
                try manager.createDirectory(at: second.deletingLastPathComponent(), withIntermediateDirectories: true)
                try manager.moveItem(at: first, to: aside)
            }
            if secondHolds {
                try manager.createDirectory(at: first.deletingLastPathComponent(), withIntermediateDirectories: true)
                try manager.moveItem(at: second, to: first)
            }
            if firstHolds {
                try manager.moveItem(at: aside, to: second)
            }
        } catch {
            if manager.fileExists(atPath: aside.path) && !manager.fileExists(atPath: first.path) {
                try? manager.moveItem(at: aside, to: first)
            }
            return false
        }
        return true
    }

    /// Each folder the deploy added (the op's `added` entries that are
    /// folders, deepest first as recorded), removed when it is empty;
    /// `rmdir` never removes one holding anything.
    static func removeEmptyAddedFolders(of op: UndoOp, in destination: URL) {
        let added: [String] = op.added ?? []
        var folders: [String] = []
        for path in added where op.written?[path] == nil {
            folders.append(path)
        }
        // Deepest first, whatever order they were recorded in.
        folders.sort { (first: String, second: String) -> Bool in
            return first.count > second.count
        }
        for path in folders {
            let url: URL = destination.appendingPathComponent(path)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), isFolder.boolValue {
                _ = url.withUnsafeFileSystemRepresentation { (name: UnsafePointer<CChar>?) -> Int32 in
                    guard let name else {
                        return -1
                    }
                    return rmdir(name)
                }
            }
        }
    }
}
