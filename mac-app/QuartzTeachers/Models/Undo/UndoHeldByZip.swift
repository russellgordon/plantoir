import Foundation

/// Where a folder's content is held when it is not in the list (#899 u7-2,
/// file-formats.json -> undoJournal.opKinds.removeTree): a zip Plantoir
/// made inside the working folder (the archive Remove Course makes, the
/// safety archive a restore makes, Replace's backup). A `removeTree` or a
/// `createTree` carrying it keeps only the folder's listing in the list; the
/// files come from the zip when the folder is made again.
nonisolated struct UndoHeldBy: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The zip's path inside the working folder, forward slashes.
    var zip: String

    /// Which zip it was (`UndoFileIdentity`: size, file number, modified),
    /// read when the step was made. A copy of the zip is not that zip.
    var identity: UndoFileIdentity

    /// The folder's place inside the zip, forward slashes; empty when the
    /// zip's top is the folder itself.
    var inZip: String
}

/// What a step whose folder is held by a zip finds now.
nonisolated enum UndoHeldByAnswer: String, Equatable, Sendable {
    /// The zip is that very zip (and, when read, holds the folder as listed).
    case available
    /// Nothing is at the zip's path: greyed.
    case zipGone
    /// A file is there but is not that zip (identity differs): greyed.
    case zipChanged
    /// The zip's folder does not list as the op's `listingSha`: greyed.
    case listingDiffers
    /// The zip, or the working folder, cannot be read just now: greyed.
    case cannotTellNow
}

/// The rules for a folder held by a zip (#899 u7-2): the check the menu
/// reads, the unzip beside the place, the tidy a recovery runs, and the
/// holds the prunes honour.
nonisolated enum UndoHeldByZip {

    // MARK: - Stored properties

    /// The hidden held place inside the working folder: a zip a step moves
    /// here (a restore's archive, which used to be deleted for good) stays
    /// while the step is on the list and is deleted by the list's prune
    /// once it leaves (`releaseZipsInTheHeldPlace`). Hidden, so
    /// `CourseArchiver.pruneBackups` and the Archived list never see it.
    static let heldPlace: String = "courses/_backups/.plantoir-undo-held"

    /// The role in an unzip folder's staged name, beside the place.
    static let unzipRole: String = "unzip"

    // MARK: - Functions

    /// Whether this op is made from its zip going `direction`: a
    /// `removeTree` going back, a `createTree` going forward.
    static func makesFromTheZip(_ op: UndoOp, direction: UndoDirection) -> Bool {
        guard op.heldBy != nil else {
            return false
        }
        if op.knownKind == .removeTree {
            return direction == .backward
        }
        if op.knownKind == .createTree {
            return direction == .forward
        }
        return false
    }

    /// What one op's zip is now, by identity alone (cheap: the menu's
    /// check). `readingTheListing` also opens the zip and lists the folder
    /// in it (Undo and Redo time only), into a throwaway folder that is
    /// removed before this returns.
    static func answer(for op: UndoOp, root: URL, readingTheListing: Bool = false) -> UndoHeldByAnswer {
        guard let heldBy = op.heldBy else {
            return .available
        }
        let zipPath: String = UndoPlacePath.join(root: root.path, relative: heldBy.zip)
        switch UndoFileIdentity.read(atPath: zipPath) {
        case .absent:
            return .zipGone
        case .notAFile:
            return .zipChanged
        case .unreadable:
            return .cannotTellNow
        case .file(let found):
            if found != heldBy.identity {
                return .zipChanged
            }
        }
        if !readingTheListing {
            return .available
        }
        guard let listingSha = op.listingSha, let path = op.path else {
            return .listingDiffers
        }
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-undo-zip-\(UUID().uuidString)", isDirectory: true)
        defer {
            try? FileManager.default.removeItem(at: scratch)
        }
        guard unzip(zipPath: zipPath, into: scratch) else {
            return .cannotTellNow
        }
        let folder: URL = heldBy.inZip.isEmpty ? scratch : scratch.appendingPathComponent(heldBy.inZip, isDirectory: true)
        let reading: UndoTreeReading = UndoTreeReading.read(at: folder, rule: UndoTreeListing.Rule.forPlace(path))
        if reading == .cannotRead {
            return .cannotTellNow
        }
        return reading.listingSha == listingSha ? .available : .listingDiffers
    }

    /// For the step `direction` would take next, the first answer that is
    /// not `.available` among its ops made from a zip, or `.available` when
    /// every one is that very zip (or the step has none). The Edit menu
    /// greys the item for any other answer; nothing is written.
    static func answer(
        in journal: UndoJournal,
        direction: UndoDirection,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) -> UndoHeldByAnswer {
        guard let offer = try? journal.offer() else {
            return .available
        }
        let found: UndoAvailability = direction == .backward ? offer.undo : offer.redo
        guard case .step(let record) = found else {
            return .available
        }
        return answer(for: record.step, direction: direction, resolveRoot: resolveRoot)
    }

    /// The same answer for one step.
    static func answer(
        for step: UndoStep, direction: UndoDirection, resolveRoot: (UndoWorkingFolder) -> URL?
    ) -> UndoHeldByAnswer {
        var madeFromAZip: [UndoOp] = []
        for op in step.ops where makesFromTheZip(op, direction: direction) {
            madeFromAZip.append(op)
        }
        if madeFromAZip.isEmpty {
            return .available
        }
        guard let root = UndoCheck.root(of: step, resolveRoot: resolveRoot) else {
            return .cannotTellNow
        }
        for op in madeFromAZip {
            let found: UndoHeldByAnswer = answer(for: op, root: root)
            if found != .available {
                return found
            }
        }
        return .available
    }

    /// The unzip folder of one op, beside its place: never the place itself.
    static func unzipFolder(for op: UndoOp, seq: Int, root: URL) -> URL? {
        guard let path = op.path else {
            return nil
        }
        let place: URL = UndoPlacePath.url(root: root, relative: path)
        return UndoSwap.besideURL(for: place, label: "\(seq)", role: unzipRole)
    }

    /// Unzips every op of `step` made from its zip going `direction` into
    /// its own unzip folder beside its place, and checks the folder there
    /// against the op's `listingSha`. Gives back, by op path, the staged
    /// folder the swap takes in by one rename (`takeInTree`), or the first
    /// answer that is not `.available`, with every unzip folder removed.
    /// Nothing is written at any place.
    static func unpack(
        _ step: UndoStep, direction: UndoDirection, root: URL
    ) -> (takingIn: [String: URL], answer: UndoHeldByAnswer) {
        var takingIn: [String: URL] = [:]
        for op in step.ops where makesFromTheZip(op, direction: direction) {
            guard let heldBy = op.heldBy, let path = op.path, let listingSha = op.listingSha,
                  let unzipFolder = unzipFolder(for: op, seq: step.seq, root: root) else {
                continue
            }
            let identityNow: UndoHeldByAnswer = answer(for: op, root: root)
            if identityNow != .available {
                tidy(step, root: root)
                return ([:], identityNow)
            }
            try? FileManager.default.removeItem(at: unzipFolder)
            let zipPath: String = UndoPlacePath.join(root: root.path, relative: heldBy.zip)
            if !unzip(zipPath: zipPath, into: unzipFolder) {
                tidy(step, root: root)
                return ([:], .cannotTellNow)
            }
            let staged: URL = heldBy.inZip.isEmpty ? unzipFolder : unzipFolder.appendingPathComponent(heldBy.inZip, isDirectory: true)
            let reading: UndoTreeReading = UndoTreeReading.read(at: staged, rule: UndoTreeListing.Rule.forPlace(path))
            if reading.listingSha != listingSha {
                tidy(step, root: root)
                return ([:], reading == .cannotRead ? .cannotTellNow : .listingDiffers)
            }
            takingIn[path] = staged
        }
        return (takingIn, .available)
    }

    /// Removes every unzip folder a step's ops left beside their places:
    /// after a swap (what is left once the folder was taken in), after a
    /// refusal, and at every recovery, for a step killed after its unzip and
    /// before its rename. The place itself is never touched.
    static func tidy(_ step: UndoStep, root: URL) {
        for op in step.ops where op.heldBy != nil {
            guard let unzipFolder = unzipFolder(for: op, seq: step.seq, root: root) else {
                continue
            }
            try? FileManager.default.removeItem(at: unzipFolder)
        }
    }

    /// Every zip a step on the list names, as absolute paths in this
    /// working folder (`root`): Plantoir's own pruning never deletes one.
    /// The working folder is told by its own identifier, never by how its
    /// path is spelled.
    static func zipsNamedOnTheList(_ journal: UndoJournal, root: URL) -> Set<String> {
        var named: Set<String> = []
        guard let folderID = FolderIdentityFile.existingIdentifier(forWorkingFolder: root),
              let fold = try? journal.read() else {
            return named
        }
        for record in fold.stepsOnTheList {
            guard let folder = record.step.workingFolder, folder.id.lowercased() == folderID.lowercased() else {
                continue
            }
            for op in record.step.ops {
                if let heldBy = op.heldBy {
                    named.insert(UndoPlacePath.url(root: root, relative: heldBy.zip).standardizedFileURL.path)
                }
            }
        }
        return named
    }

    /// Whether a zip's path inside the working folder is in the held place.
    static func isInTheHeldPlace(_ zip: String) -> Bool {
        return zip.hasPrefix(heldPlace + "/") && !zip.dropFirst(heldPlace.count + 1).contains("/")
    }

    /// The list's prune (`UndoPruning.releaseUnneededHolds`): a zip in the
    /// held place named by a step whose content is no longer needed is
    /// deleted for good, when it is still that very zip. A zip anywhere
    /// else is the teacher's and is never deleted here.
    static func releaseZipsInTheHeldPlace(of step: UndoStep, root: URL) {
        for op in step.ops {
            guard let heldBy = op.heldBy, isInTheHeldPlace(heldBy.zip) else {
                continue
            }
            let zipPath: String = UndoPlacePath.join(root: root.path, relative: heldBy.zip)
            if UndoFileIdentity.read(atPath: zipPath) == .file(heldBy.identity) {
                try? FileManager.default.removeItem(atPath: zipPath)
            }
        }
    }

    /// Unzips with `ditto`, as every restore does.
    static func unzip(zipPath: String, into folder: URL) -> Bool {
        let unzipper: Process = Process()
        unzipper.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        unzipper.arguments = ["-x", "-k", zipPath, folder.path]
        unzipper.standardOutput = FileHandle.nullDevice
        unzipper.standardError = FileHandle.nullDevice
        do {
            try unzipper.run()
        } catch {
            return false
        }
        unzipper.waitUntilExit()
        return unzipper.terminationStatus == 0
    }
}

nonisolated extension UndoOp {

    // MARK: - Functions

    /// A path with forward slashes, not empty, not absolute, with no empty,
    /// `.` or `..` part: one that stays inside the folder it is read from.
    static func isAPlainRelativePath(_ path: String) -> Bool {
        if path.isEmpty || path.hasPrefix("/") || path.contains("\\") {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        for part in parts {
            if part.isEmpty || part == "." || part == ".." {
                return false
            }
        }
        return true
    }
}
