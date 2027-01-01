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

    /// What the zip leaves out (`CourseArchiver.excludedFromArchives`:
    /// `.git`, `node_modules`, `build` and the rest) that Plantoir holds for
    /// the step itself, in a zip of its own in the held place, laid out as
    /// the main zip is (#899 u7-3, Russell's Round 14, "Back exactly").
    /// Nil when the folder held none.
    var leftOut: UndoHeldLeftOut? = nil

    /// Plantoir's own figure add-ons the zip leaves out
    /// (`ObsidianFigureAddOns.backupExclusions`), by id: put back at
    /// `.obsidian/plugins/<id>` from the app's carried copy, as a pass makes
    /// them (`ObsidianFigureAddOns.carriedFolder`), never held (#899 u7-3,
    /// Round 14). Nil when the folder held none.
    var addOns: [String]? = nil
}

/// The zip in the held place that keeps what a folder's zip leaves out
/// (#899 u7-3): its path inside the working folder and which zip it is.
nonisolated struct UndoHeldLeftOut: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The zip's path inside the working folder, in the held place.
    var zip: String

    /// Which zip it was, read when the step was made.
    var identity: UndoFileIdentity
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

    /// The role of the file beside an unzip folder that names the process
    /// unzipping into it (#899 u7-11, C-L1 of the review of u7-8 to u7-10).
    static let unzipOwnerRole: String = "unzip-owner"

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
    /// check; the zip is never opened here). The listing inside it is read
    /// at Undo and Redo time only, by `unpack`.
    static func answer(for op: UndoOp, root: URL, zipNow: String? = nil) -> UndoHeldByAnswer {
        guard let heldBy = op.heldBy else {
            return .available
        }
        let zipPath: String = UndoPlacePath.join(root: root.path, relative: zipNow ?? heldBy.zip)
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
        // What the zip leaves out, held for the step (#899 u7-3): the same
        // rule, that very zip.
        if let leftOut = heldBy.leftOut {
            let leftOutPath: String = UndoPlacePath.join(root: root.path, relative: leftOut.zip)
            switch UndoFileIdentity.read(atPath: leftOutPath) {
            case .absent:
                return .zipGone
            case .notAFile:
                return .zipChanged
            case .unreadable:
                return .cannotTellNow
            case .file(let found):
                if found != leftOut.identity {
                    return .zipChanged
                }
            }
        }
        return .available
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

    /// The same answer for one step. Every op held by a zip is checked, in
    /// BOTH directions: making the folder needs that very zip, and taking
    /// it out does too, since the zip is the list's content and a folder
    /// is never taken out unless the list can put it back (the hard review
    /// of U2b, HIGH 2; the am6 review of u7-2, MEDIUM 1).
    static func answer(
        for step: UndoStep, direction: UndoDirection, resolveRoot: (UndoWorkingFolder) -> URL?
    ) -> UndoHeldByAnswer {
        var heldByAZip: [UndoOp] = []
        for op in step.ops where op.heldBy != nil {
            heldByAZip.append(op)
        }
        if heldByAZip.isEmpty {
            return .available
        }
        guard let root = UndoCheck.root(of: step, resolveRoot: resolveRoot) else {
            return .cannotTellNow
        }
        for op in heldByAZip {
            let found: UndoHeldByAnswer = answer(for: op, root: root, zipNow: zipNow(of: op, in: step, direction: direction))
            if found != .available {
                return found
            }
        }
        return .available
    }

    /// Where an op's zip is before its step goes `direction` (#899 u7-4).
    /// `heldBy.zip` names it where the step LEAVES it; a step that moves
    /// the zip there itself (Restore from Archived moves its archive into
    /// the held place) has it at that move's `from` until it is redone, so
    /// going forward the zip is read there. Nil when the op has no zip.
    static func zipNow(of op: UndoOp, in step: UndoStep, direction: UndoDirection) -> String? {
        guard let heldBy = op.heldBy else {
            return nil
        }
        if direction == .forward {
            for other in step.ops where other.knownKind == .move && other.to == heldBy.zip {
                if let from = other.from {
                    return from
                }
            }
        }
        return heldBy.zip
    }

    /// The unzip folder of one op, beside its place: never the place itself.
    static func unzipFolder(for op: UndoOp, seq: Int, root: URL) -> URL? {
        guard let path = op.path else {
            return nil
        }
        let place: URL = UndoPlacePath.url(root: root, relative: path)
        return UndoSwap.besideURL(for: place, label: "\(seq)", role: unzipRole)
    }

    /// The file beside an op's unzip folder that names the process
    /// unzipping into it: written before the unzip, removed with the folder.
    static func unzipOwnerFile(for op: UndoOp, seq: Int, root: URL) -> URL? {
        guard let path = op.path else {
            return nil
        }
        let place: URL = UndoPlacePath.url(root: root, relative: path)
        return UndoSwap.besideURL(for: place, label: "\(seq)", role: unzipOwnerRole)
    }

    /// Checks that every op of `step` held by a zip still names that very
    /// zip, then unzips every op made from its zip going `direction` into
    /// its own unzip folder beside its place, and checks the folder there
    /// against the op's `listingSha`. Gives back, by op path, the staged
    /// folder the swap takes in by one rename (`takeInTree`), or the first
    /// answer that is not `.available`, with every unzip folder removed.
    /// Nothing is written at any place.
    ///
    /// `owner` is the process unzipping, written beside each unzip folder
    /// before the unzip, so another process's recovery leaves the folder
    /// while that process lives (`tidyWhatNoLiveProcessIsUsing`).
    static func unpack(
        _ step: UndoStep, direction: UndoDirection, root: URL, owner: UndoProcess
    ) -> (takingIn: [String: URL], answer: UndoHeldByAnswer) {
        var takingIn: [String: URL] = [:]
        // A folder taken out is checked too: its zip must still be that very
        // zip, or the folder could never be made again (the am6 review of
        // u7-2, MEDIUM 1). Identity only; nothing is unzipped for it.
        for op in step.ops where op.heldBy != nil && !makesFromTheZip(op, direction: direction) {
            let identityNow: UndoHeldByAnswer = answer(for: op, root: root, zipNow: zipNow(of: op, in: step, direction: direction))
            if identityNow != .available {
                return ([:], identityNow)
            }
        }
        for op in step.ops where makesFromTheZip(op, direction: direction) {
            guard let heldBy = op.heldBy, let path = op.path, let listingSha = op.listingSha,
                  let unzipFolder = unzipFolder(for: op, seq: step.seq, root: root) else {
                continue
            }
            let zipRelative: String = zipNow(of: op, in: step, direction: direction) ?? heldBy.zip
            let identityNow: UndoHeldByAnswer = answer(for: op, root: root, zipNow: zipRelative)
            if identityNow != .available {
                tidy(step, root: root)
                return ([:], identityNow)
            }
            try? FileManager.default.removeItem(at: unzipFolder)
            if !writeTheOwner(owner, for: op, seq: step.seq, root: root) {
                tidy(step, root: root)
                return ([:], .cannotTellNow)
            }
            let zipPath: String = UndoPlacePath.join(root: root.path, relative: zipRelative)
            if !unzip(zipPath: zipPath, into: unzipFolder) {
                tidy(step, root: root)
                return ([:], .cannotTellNow)
            }
            // What the zip leaves out goes in over it (#899 u7-3): the held
            // zip, laid out as the main zip is, then Plantoir's own add-ons
            // from the app's carried copy.
            if let leftOut = heldBy.leftOut {
                let leftOutPath: String = UndoPlacePath.join(root: root.path, relative: leftOut.zip)
                if !unzip(zipPath: leftOutPath, into: unzipFolder) {
                    tidy(step, root: root)
                    return ([:], .cannotTellNow)
                }
            }
            let staged: URL = heldBy.inZip.isEmpty ? unzipFolder : unzipFolder.appendingPathComponent(heldBy.inZip, isDirectory: true)
            if let addOns = heldBy.addOns, !putBackAddOns(addOns, into: staged) {
                tidy(step, root: root)
                return ([:], .cannotTellNow)
            }
            // A small backup's pictures (#899 u7-5c, an arrival from
            // Backups): put back from the shared store, which the step holds
            // them in, as the restore put them in; a whole zip passes on.
            if !putBackPictures(unzippedAt: unzipFolder, into: staged, zipName: (zipRelative as NSString).lastPathComponent, root: root) {
                tidy(step, root: root)
                return ([:], .cannotTellNow)
            }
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
            guard let unzipFolder = unzipFolder(for: op, seq: step.seq, root: root),
                  let ownerFile = unzipOwnerFile(for: op, seq: step.seq, root: root) else {
                continue
            }
            try? FileManager.default.removeItem(at: unzipFolder)
            try? FileManager.default.removeItem(at: ownerFile)
        }
    }

    /// Recovery's tidy: removes an unzip folder only when no live process
    /// is using it. Whose it is is told the way the list tells a live
    /// process from a dead one (`processIsAlive`, the work leases' rule): an
    /// Undo or a Redo unzips outside the lock, before it writes `undoing`,
    /// so another window's process or the outside assistant's server may be
    /// between its unzip and its rename (C-L1 of the review of u7-8 to
    /// u7-10). A folder whose owner file is missing or cannot be read has no
    /// live owner: the file is written before the unzip.
    static func tidyWhatNoLiveProcessIsUsing(
        _ step: UndoStep, root: URL, processIsAlive: (UndoProcess) -> Bool
    ) {
        for op in step.ops where op.heldBy != nil {
            guard let unzipFolder = unzipFolder(for: op, seq: step.seq, root: root),
                  let ownerFile = unzipOwnerFile(for: op, seq: step.seq, root: root) else {
                continue
            }
            if let data = try? Data(contentsOf: ownerFile),
               let owner = try? JSONDecoder().decode(UndoProcess.self, from: data),
               processIsAlive(owner) {
                continue
            }
            try? FileManager.default.removeItem(at: unzipFolder)
            try? FileManager.default.removeItem(at: ownerFile)
        }
    }

    /// Writes `owner` beside an op's unzip folder; false when it cannot be.
    static func writeTheOwner(_ owner: UndoProcess, for op: UndoOp, seq: Int, root: URL) -> Bool {
        guard let ownerFile = unzipOwnerFile(for: op, seq: seq, root: root),
              let data = try? JSONEncoder().encode(owner) else {
            return false
        }
        do {
            try data.write(to: ownerFile, options: .atomic)
        } catch {
            return false
        }
        return true
    }

    /// Every zip a step on the list names, as absolute paths in this working
    /// folder (`root`): nothing Plantoir removes by itself is one of them.
    /// Nil when the list, its identifier, a step or a line on it is there and
    /// cannot be read, so what it holds is not known (#1063). Empty for a
    /// working folder that never had a step. The working folder is told by
    /// its own identifier, never by how its path is spelled. `journal` is a
    /// test's own list; the folder's by default.
    static func zipsTheListMayNeed(root: URL, journal: UndoJournal? = nil) -> Set<String>? {
        let identifierURL: URL = FolderIdentityFile.fileURL(forWorkingFolder: root)
        do {
            guard let folderID = try UndoIdentifierFile.readStrictly(at: identifierURL) else {
                return FileManager.default.fileExists(atPath: identifierURL.path) ? nil : []
            }
            let list: UndoJournal = journal ?? UndoJournalLocation.journal(forWorkingFolderID: folderID)
            let fold: UndoFold = try list.read()
            if !fold.barriers.isEmpty {
                return nil
            }
            for record in fold.stepsOnTheList where !record.isReadable {
                return nil
            }
            return zipsNamed(onTheListOf: fold, inWorkingFolder: folderID, root: root)
        } catch {
            return nil
        }
    }

    /// Every zip a step on the list of `fold` names in the working folder
    /// told by `folderID`, as absolute paths in it (`root`): read inside
    /// the lock by the list's own prune (#1114), as `zipsTheListMayNeed`
    /// reads it outside.
    static func zipsNamed(onTheListOf fold: UndoFold, inWorkingFolder folderID: String, root: URL) -> Set<String> {
        var named: Set<String> = []
        for record in fold.stepsOnTheList {
            guard let folder = record.step.workingFolder, folder.id.lowercased() == folderID.lowercased() else {
                continue
            }
            for op in record.step.ops {
                // A course's contents replaced in place (#899 u7-5a): both
                // sides' zips and the leftOut zip.
                for zip in UndoReplaceContents.zipsNamed(by: op) {
                    named.insert(UndoPlacePath.url(root: root, relative: zip).standardizedFileURL.path)
                }
                // An archive the step moves into the held place (#1162),
                // wherever it is now.
                if let moved = archiveMoved(by: op) {
                    named.insert(UndoPlacePath.url(root: root, relative: moved.from).standardizedFileURL.path)
                    named.insert(UndoPlacePath.url(root: root, relative: moved.to).standardizedFileURL.path)
                }
                if let heldBy = op.heldBy {
                    named.insert(UndoPlacePath.url(root: root, relative: heldBy.zip).standardizedFileURL.path)
                    // Where the step's own move takes it from (#899 u7-4):
                    // an archive put back in Archived by an Undo.
                    if let from = zipNow(of: op, in: record.step, direction: .forward) {
                        named.insert(UndoPlacePath.url(root: root, relative: from).standardizedFileURL.path)
                    }
                    // The zip of the items archives leave out (#899 u7-3).
                    if let leftOut = heldBy.leftOut {
                        named.insert(UndoPlacePath.url(root: root, relative: leftOut.zip).standardizedFileURL.path)
                    }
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
    /// deleted for good, when it is still that very zip: `heldBy`'s zip, or
    /// the zip at the `from` of the step's own move of it (a removal's
    /// archive whose removal was undone). A zip anywhere else is the
    /// teacher's and is never deleted here.
    ///
    /// `neverWhollyMade`: the step failed, was rolled back or was
    /// interrupted, so a zip at its move's `from` in the held place was
    /// never listed for it (a removal refused as it is made, or settled back
    /// by recovery): it is put back where `heldBy` names it, listed under
    /// Archived as a refused removal's archive always was, never deleted
    /// (Round 37 number 11).
    ///
    /// `namedOnTheList` (#1114): the zips a step still on the list names
    /// (`zipsNamed(onTheListOf:inWorkingFolder:root:)`), as absolute paths.
    /// One of them is neither deleted nor put back: an undone removal's
    /// archive, or a restore's, is that step's to keep.
    static func releaseZipsInTheHeldPlace(
        of step: UndoStep, root: URL, neverWhollyMade: Bool = false, namedOnTheList: Set<String> = []
    ) {
        // The archives a step never wholly made had taken there: the
        // teacher's, so never deleted, even when one could not be moved back.
        var teachersArchives: Set<String> = []
        for op in step.ops {
            releaseAnArchive(
                movedBy: op, of: step, root: root, neverWhollyMade: neverWhollyMade, namedOnTheList: namedOnTheList
            )
            // One still there after that was not deleted, for a reason that
            // holds below too.
            if let moved = archiveMoved(by: op) {
                teachersArchives.insert(moved.to)
            }
        }
        for op in step.ops {
            var held: [(zip: String, identity: UndoFileIdentity)] = []
            // The leftOut zip of a `replaceContents` (#899 u7-5a), by the same
            // rule; a main zip is in the held place only when Plantoir made
            // it for the step: both of the assistant window's Restore Section
            // N (#899 M6), and the menu's `after` when a page took the
            // course's form (#1070).
            if let leftOut = op.leftOut {
                held.append((zip: leftOut.zip, identity: leftOut.identity))
            }
            if let before = op.contentsBefore {
                held.append((zip: before.zip, identity: before.identity))
            }
            if let after = op.contentsAfter {
                held.append((zip: after.zip, identity: after.identity))
            }
            if let heldBy = op.heldBy {
                held.append((zip: heldBy.zip, identity: heldBy.identity))
                // Where the step's own move takes it from (Round 37 number
                // 11: a removal's archive, held there while it is undone).
                if let from = zipNow(of: op, in: step, direction: .forward), from != heldBy.zip {
                    if neverWhollyMade {
                        if !isNamed(from, in: namedOnTheList, root: root) {
                            putBack(from, at: heldBy.zip, identity: heldBy.identity, root: root)
                        }
                    } else if holdsTheOnlyMaterials(from, of: op, root: root) {
                        // Undone, and then the materials were not put back, or
                        // were deleted or changed: never the last copy's end.
                        if !isNamed(from, in: namedOnTheList, root: root) {
                            putBack(from, at: heldBy.zip, identity: heldBy.identity, root: root)
                        }
                    } else {
                        held.append((zip: from, identity: heldBy.identity))
                    }
                }
                if let leftOut = heldBy.leftOut {
                    held.append((zip: leftOut.zip, identity: leftOut.identity))
                }
            }
            for zip in held where isInTheHeldPlace(zip.zip) && !isNamed(zip.zip, in: namedOnTheList, root: root) {
                if teachersArchives.contains(zip.zip) {
                    continue
                }
                let zipPath: String = UndoPlacePath.join(root: root.path, relative: zip.zip)
                if UndoFileIdentity.read(atPath: zipPath) == .file(zip.identity) {
                    try? FileManager.default.removeItem(atPath: zipPath)
                }
            }
            // A deploy's folder leg keeps what it replaced in a folder of
            // its own in the held place (#1071 D3a), made by `deploy.sh
            // --keep-replaced-in` for that step alone: it goes with it. So
            // does a GitHub Pages leg's (#669).
            let keepsWhatItReplaced: Bool = op.knownKind == .folderDeploy || op.knownKind == .external
            if keepsWhatItReplaced, let keptIn = op.keptIn, isInTheHeldPlace(keptIn) {
                let keptPath: String = UndoPlacePath.join(root: root.path, relative: keptIn)
                try? FileManager.default.removeItem(atPath: keptPath)
            }
        }
    }

    /// The archive an op moves into the held place, or nil: a restore from
    /// Archived takes its archive there (#899 u7-4, #1162).
    static func archiveMoved(by op: UndoOp) -> (from: String, to: String, sha: String)? {
        guard op.knownKind == .move, let from = op.from, let to = op.to, let sha = op.sha, isInTheHeldPlace(to) else {
            return nil
        }
        return (from: from, to: to, sha: sha)
    }

    /// Whether a path in the working folder is a course's own folder.
    static func isACoursesPlace(_ path: String) -> Bool {
        let parts: [String] = UndoPlacePath.parts(of: path)
        return parts.count == 2 && parts[0] == "courses"
    }

    /// Whether the archive of a course whose removal was undone holds
    /// materials that are not in the course's folder for them, as they are in
    /// the archive (#1257, ruling 378). Asked within moments of the Undo, as
    /// the next change lets the archive go.
    private static func holdsTheOnlyMaterials(_ zip: String, of op: UndoOp, root: URL) -> Bool {
        guard let path = op.path, isACoursesPlace(path), isInTheHeldPlace(zip) else {
            return false
        }
        return MaterialsInAZip.areOnly(
            in: UndoPlacePath.url(root: root, relative: zip), ofCourseAt: UndoPlacePath.url(root: root, relative: path),
            inZip: op.heldBy?.inZip ?? UndoPlacePath.lastPart(of: path), orDiffer: true
        )
    }

    /// The same for an archive a restore took there, weeks ago perhaps. Every
    /// file it held was in the folder then, and a file changed since is the
    /// teacher's own work, so only one that is not there counts.
    private static func holdsTheOnlyMaterials(
        _ moved: (from: String, to: String, sha: String), of step: UndoStep, root: URL
    ) -> Bool {
        let code: String = UndoPlacePath.lastPart(of: (moved.from as NSString).deletingLastPathComponent)
        var path: String = "courses/" + code
        for op in step.ops {
            if let place = op.path, isACoursesPlace(place), op.heldBy?.zip == moved.to {
                path = place
            }
        }
        return MaterialsInAZip.areOnly(
            in: UndoPlacePath.url(root: root, relative: moved.to), ofCourseAt: UndoPlacePath.url(root: root, relative: path),
            inZip: code, orDiffer: false
        )
    }

    /// Lets go of the archive a step moved into the held place (#1162): put
    /// back in Archived when the step was never wholly made, or when it holds
    /// materials that are nowhere else (#1257), and deleted for
    /// good otherwise; only that very archive, and never one a step on the
    /// list names. One that cannot be moved back stays where it is, and the
    /// activity record says so once per launch.
    private static func releaseAnArchive(
        movedBy op: UndoOp, of step: UndoStep, root: URL, neverWhollyMade: Bool, namedOnTheList: Set<String>
    ) {
        guard let moved = archiveMoved(by: op), !isNamed(moved.to, in: namedOnTheList, root: root) else {
            return
        }
        let heldURL: URL = UndoPlacePath.url(root: root, relative: moved.to)
        if !FileManager.default.fileExists(atPath: heldURL.path) || UndoHash.sha256(ofFileAt: heldURL) != moved.sha {
            return
        }
        if neverWhollyMade || holdsTheOnlyMaterials(moved, of: step, root: root) {
            let archiveURL: URL = UndoPlacePath.url(root: root, relative: moved.from)
            do {
                try FileManager.default.moveItem(at: heldURL, to: archiveURL)
            } catch {
                let line: String = ActivityTrail.actionMetAnErrorLine(
                    action: JournaledStep.recordingAChange, step: "putting an archive back in Archived",
                    about: step.action?.key, errorKind: ActivityTrail.errorKind(error),
                    next: "The archive is left where it is."
                )
                UndoErrorsSaid.noteOnce(
                    key: heldURL.path + "#putting an archive back", line: line, course: step.course, section: step.section
                )
            }
            return
        }
        try? FileManager.default.removeItem(at: heldURL)
    }

    /// Whether a zip's path inside the working folder is one of `named`,
    /// absolute paths as `zipsNamed(onTheListOf:inWorkingFolder:root:)`
    /// spells them.
    static func isNamed(_ zip: String, in named: Set<String>, root: URL) -> Bool {
        return named.contains(UndoPlacePath.url(root: root, relative: zip).standardizedFileURL.path)
    }

    /// Renames that very zip (`identity`) in the held place at `from` back
    /// to `to`, when nothing is there; anything else is left as it is.
    static func putBack(_ from: String, at to: String, identity: UndoFileIdentity, root: URL) {
        if !isInTheHeldPlace(from) {
            return
        }
        let fromPath: String = UndoPlacePath.join(root: root.path, relative: from)
        let toPath: String = UndoPlacePath.join(root: root.path, relative: to)
        if UndoFileIdentity.read(atPath: fromPath) != .file(identity) || UndoFileIdentity.read(atPath: toPath) != .absent {
            return
        }
        try? FileManager.default.moveItem(atPath: fromPath, toPath: toPath)
    }

    /// Where the app carries Plantoir's figure add-ons
    /// (`Contents/Resources/obsidian-addons`).
    static var carriedAddOnsURL: URL? {
        return Bundle.main.resourceURL?.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName, isDirectory: true)
    }

    /// Puts Plantoir's own figure add-ons back into a folder made from its
    /// zip (#899 u7-3, Round 14): each at `.obsidian/plugins/<id>`, made as a
    /// pass makes it (`ObsidianFigureAddOns.carriedFolder`: the carried
    /// files, checked against their pins, and the marker). False when one is
    /// not carried or cannot be written.
    static func putBackAddOns(_ ids: [String], into folder: URL) -> Bool {
        guard let carriedURL = carriedAddOnsURL else {
            return false
        }
        let pluginsURL: URL = folder
            .appendingPathComponent(ObsidianAddOns.settingsFolderName, isDirectory: true)
            .appendingPathComponent("plugins", isDirectory: true)
        for id in ids {
            var pinned: ObsidianFigureAddOn?
            for addOn in ObsidianFigureAddOns.pinned where addOn.id == id {
                pinned = addOn
            }
            guard let addOn = pinned, let made = ObsidianFigureAddOns.carriedFolder(of: addOn, in: carriedURL) else {
                return false
            }
            let addOnURL: URL = pluginsURL.appendingPathComponent(id, isDirectory: true)
            do {
                try FileManager.default.createDirectory(at: addOnURL, withIntermediateDirectories: true)
                for (name, data) in made.files {
                    try data.write(to: addOnURL.appendingPathComponent(name))
                }
            } catch {
                return false
            }
        }
        return true
    }

    /// Fills a folder made from a small backup with the pictures its list
    /// names, from the shared store (`SharedMediaStore.putPicturesBack`, as
    /// `WholeCourseRestore.restore` does), the store's lock let go once they
    /// are in. True for a zip that carries no list. False when none can be
    /// found or the store cannot be read, so the step is greyed.
    static func putBackPictures(unzippedAt unzipFolder: URL, into staged: URL, zipName: String, root: URL) -> Bool {
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true))
        var mediaRestore: SharedMediaRestore? = nil
        defer {
            mediaRestore?.end()
        }
        do {
            _ = try store.putPicturesBack(
                unpackedAt: unzipFolder,
                intoCourseAt: staged,
                currentCourseFolderURL: nil,
                backupFileName: zipName,
                holding: { (restore: SharedMediaRestore) in
                    mediaRestore = restore
                }
            )
            try SharedMediaStore.refuseUnlessItsMediaWasPutBack(unpackedAt: unzipFolder, backupFileName: zipName)
        } catch {
            return false
        }
        return true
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
