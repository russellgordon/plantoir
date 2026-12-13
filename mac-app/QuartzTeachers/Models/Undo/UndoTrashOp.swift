import Foundation

/// The seam a trash call goes through (#899 U5a): the system's Trash in the
/// app, a folder of the test's own in a test, so no test ever touches the
/// real Trash.
nonisolated protocol UndoTrashing: Sendable {
    /// Moves the item at `url` to the Trash and gives back where it is now.
    /// Throws when it cannot (a volume with no Trash, no permission), having
    /// moved nothing.
    func moveToTrash(_ url: URL) throws -> URL
}

/// The system's Trash, through FileManager.
nonisolated struct UndoSystemTrash: UndoTrashing {

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        var resulting: NSURL? = nil
        try FileManager.default.trashItem(at: url, resultingItemURL: &resulting)
        guard let resulting, let path = resulting.path else {
            throw CocoaError(.fileWriteUnknown)
        }
        return URL(fileURLWithPath: path)
    }
}

/// A Trash that is a plain folder (#899 U5b): what a redirected process
/// (the unit suite, a UI test's `--state-dir`) uses instead of the real
/// Trash. A name already there gets a number, as the Finder's does.
nonisolated struct UndoFolderTrash: UndoTrashing {

    // MARK: - Stored properties

    let folder: URL

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let name: String = url.lastPathComponent
        var resulting: URL = folder.appendingPathComponent(name)
        var number: Int = 2
        while FileManager.default.fileExists(atPath: resulting.path) {
            let stem: String = (name as NSString).deletingPathExtension
            let ext: String = (name as NSString).pathExtension
            let numbered: String = ext.isEmpty ? "\(stem) \(number)" : "\(stem) \(number).\(ext)"
            resulting = folder.appendingPathComponent(numbered)
            number += 1
        }
        try FileManager.default.moveItem(at: url, to: resulting)
        return resulting
    }
}

/// Which file a `trash` op moved, told apart without reading its content
/// (file-formats.json -> undoJournal.opKinds.trash): its size, its file
/// number and its content modification time, in nanoseconds since 1970. A
/// backup can be gigabytes, and hashing it at every check would make the
/// Edit menu wait; a rename within one volume keeps all three.
nonisolated struct UndoFileIdentity: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    let size: Int64

    let fileNumber: UInt64

    let modified: Int64

    // MARK: - Functions

    /// What is at `path` (an absolute path), read once with `lstat`.
    static func read(atPath path: String) -> UndoIdentityReading {
        var information: stat = stat()
        if lstat(path, &information) != 0 {
            if errno == ENOENT || errno == ENOTDIR {
                return .absent
            }
            return .unreadable
        }
        if (information.st_mode & S_IFMT) != S_IFREG {
            return .notAFile
        }
        let seconds: Int64 = Int64(information.st_mtimespec.tv_sec)
        let nanoseconds: Int64 = Int64(information.st_mtimespec.tv_nsec)
        let identity: UndoFileIdentity = UndoFileIdentity(
            size: Int64(information.st_size),
            fileNumber: UInt64(information.st_ino),
            modified: seconds * 1_000_000_000 + nanoseconds
        )
        return .file(identity)
    }
}

/// What a trash op finds at one of its two ends.
nonisolated enum UndoIdentityReading: Equatable, Sendable {
    case absent
    case file(UndoFileIdentity)
    /// A folder or a link: never the file the op moved.
    case notAFile
    /// Something is there and could not be read: cannot tell now.
    case unreadable
}

nonisolated extension UndoCheck {

    // MARK: - Functions

    /// Where a `trash` op stands now, judged as a PAIR as a move is: the
    /// path free and the file with the recorded identity at `resultingPath`
    /// is as the step left it; the file at the path and the Trash place
    /// free is as before; anything else is changed since, never guessed at.
    static func trashState(of op: UndoOp, root: URL) -> UndoOpState {
        guard let path = op.path, let resultingPath = op.resultingPath, let identity = op.identity else {
            return .neither
        }
        return UndoCheck.trashPairState(
            atThePath: UndoPlacePath.join(root: root.path, relative: path), inTheTrash: resultingPath, identity: identity
        )
    }

    /// The pair read now, at the two absolute places: the ONE judgement the
    /// check and the swap's re-check just before the rename both make.
    static func trashPairState(atThePath placeInTheFolder: String, inTheTrash placeInTheTrash: String, identity: UndoFileIdentity) -> UndoOpState {
        let atThePath: UndoIdentityReading = UndoFileIdentity.read(atPath: placeInTheFolder)
        let inTheTrash: UndoIdentityReading = UndoFileIdentity.read(atPath: placeInTheTrash)
        if atThePath == .unreadable || inTheTrash == .unreadable {
            return .cannotTell
        }
        if atThePath == .absent && inTheTrash == .file(identity) {
            return .after
        }
        if atThePath == .file(identity) && inTheTrash == .absent {
            return .before
        }
        return .neither
    }
}

/// What one step of several `trash` ops did (#899 U5b): the step's
/// outcome, and each asked-for path that is not in it, with why.
nonisolated struct UndoTrashEachOutcome {

    // MARK: - Stored properties

    /// The step's outcome: `.applied` when at least one file went.
    var outcome: JournaledWriteOutcome

    /// The paths the step holds, in the order asked.
    var moved: [String] = []

    /// Each path whose trash call failed, with the call's error, unchanged.
    /// Nothing was moved for it, and the others still went.
    var failed: [(path: String, error: Error)] = []

    /// Each path refused before its call (a folder, nothing, or something
    /// unreadable at it).
    var refused: [(path: String, refusal: UndoRefusal)] = []

    /// Why the step could not be written down, when it could not (shadow
    /// mode then moves the files without a record).
    var notRecordedBecause: Error? = nil
}

/// The door's call that moves files to the Trash (#899 U5a, U5b).
nonisolated extension JournaledWrite {

    // MARK: - Functions

    /// Shadow mode only: the step could not be written down, so each
    /// candidate not already failed or refused goes to the Trash with no
    /// record, as it would with no list at all, and one trail line says so
    /// (`UndoMode.shadow`: a failure to write the list "never blocks, slows
    /// or alters the action"; the U5b review's LOW 2).
    static func trashWithoutARecord(
        _ candidates: [String], root: URL, already: UndoTrashEachOutcome, draft: UndoOpsDraft,
        trashing: UndoTrashing, problem: Error
    ) -> UndoTrashEachOutcome {
        var result: UndoTrashEachOutcome = already
        result.notRecordedBecause = problem
        var movedAny: Bool = false
        for path in candidates {
            var settled: Bool = false
            for failure in result.failed where failure.path == path {
                settled = true
            }
            for refused in result.refused where refused.path == path {
                settled = true
            }
            if settled {
                continue
            }
            let place: String = UndoPlacePath.join(root: root.path, relative: path)
            do {
                _ = try trashing.moveToTrash(UndoPlacePath.url(forPath: place))
                result.moved.append(path)
                movedAny = true
            } catch {
                result.failed.append((path: path, error: error))
            }
        }
        let change: UndoUnrecordedChange = movedAny ? .wentAhead : .nothingWasChanged
        UndoTrailHook.couldNotRecordLine?(
            draft.action.key, draft.course ?? "", draft.section, change, UndoTrailHook.word(for: problem)
        )
        result.outcome = movedAny ? .appliedWithoutARecord : .changedNothing
        return result
    }

    /// Moves the FILE at `path` (inside the draft's working folder) to the
    /// Trash through `trashing`, as ONE step holding one `trash` op
    /// (file-formats.json -> undoJournal.opKinds.trash): `perform(trashingEach:)`
    /// with one path. A call that FAILS records nothing and changes nothing,
    /// and its error is thrown to the caller unchanged. A folder, or nothing,
    /// at the path is refused before anything changes.
    static func perform(
        trashing path: String, draft: UndoOpsDraft, in journal: UndoJournal, mode: UndoMode, trashing: UndoTrashing
    ) throws -> JournaledWriteOutcome {
        let each: UndoTrashEachOutcome = perform(trashingEach: [path], draft: draft, in: journal, mode: mode, trashing: trashing)
        for failure in each.failed {
            throw failure.error
        }
        for refused in each.refused {
            return .refused(refused.refusal)
        }
        return each.outcome
    }

    /// Moves each FILE at `paths` (inside the draft's working folder) to the
    /// Trash through `trashing`, as ONE step holding one `trash` op per file
    /// that went (#899 U5b: Delete Backup of several). Each file's identity
    /// is read and its call made inside the list's lock, and the step is
    /// recorded there once every call has said where its file went. A call
    /// that FAILS moves nothing for that file and never stops the rest: the
    /// file is left out of the step and its error is handed back unchanged.
    /// A folder, or nothing, at a path is refused for that path alone. When
    /// no file went, nothing is recorded. Files moved whose step cannot be
    /// recorded are each put back where they were; any that cannot be is
    /// `.inTheTrashWithoutAStep`, naming where the first is. `draft.ops` is
    /// not read. `draft.picturesToHold` is (#899 U5d): the hold is written
    /// inside the lock before the first trash call, and released on every
    /// path that records no step.
    static func perform(
        trashingEach paths: [String], draft: UndoOpsDraft, in journal: UndoJournal, mode: UndoMode, trashing: UndoTrashing
    ) -> UndoTrashEachOutcome {
        var result: UndoTrashEachOutcome = UndoTrashEachOutcome(outcome: .changedNothing)
        guard let root = draft.workingFolderURL else {
            result.outcome = .refused(.notReadable)
            return result
        }
        // Refused before the lock, path by path.
        var candidates: [String] = []
        for path in paths {
            guard UndoOp.isSafeRelativePath(path), UndoPlaces.staysInside(root, path) else {
                result.refused.append((path: path, refusal: .notReadable))
                continue
            }
            let place: String = UndoPlacePath.join(root: root.path, relative: path)
            switch UndoFileIdentity.read(atPath: place) {
            case .file:
                candidates.append(path)
            case .notAFile:
                result.refused.append((path: path, refusal: .notReadable))
            case .absent:
                result.refused.append((path: path, refusal: .changedSince(firstPath: path, others: 0)))
            case .unreadable:
                result.refused.append((path: path, refusal: .cannotTellNow(path: path)))
            }
        }
        if candidates.isEmpty {
            if let first = result.refused.first {
                result.outcome = .refused(first.refusal)
            }
            return result
        }
        var folder: UndoWorkingFolder? = nil
        do {
            let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
            folder = UndoWorkingFolder(id: folderID, pathAtTheTime: draft.workingFolderPath ?? root.path)
        } catch {
            if mode == .shadow {
                return trashWithoutARecord(candidates, root: root, already: result, draft: draft, trashing: trashing, problem: error)
            }
            result.outcome = .couldNotRecordTheStep
            return result
        }
        var failed: [(path: String, error: Error)] = []
        var refusedInside: [(path: String, refusal: UndoRefusal)] = []
        var moved: [String] = []
        // Set when files went to the Trash, the step could not be recorded,
        // and one could not be put back: the caller is told where it is,
        // never that nothing changed.
        var leftInTheTrashAt: String? = nil
        let wait: Double = mode == .live ? UndoSwitch.lockWaitSeconds : UndoSwitch.shadowLockWaitSeconds
        let seq: Int?
        do {
            seq = try journal.withLock(waitingAtMost: wait, inShadow: mode == .shadow) { writer -> Int? in
                UndoRecovery.run(writer, mode: mode, trySwapsNow: false, resolveRoot: UndoReach.root)
                if mode == .live, let waiting = UndoRecovery.deadStepThatKeepsAFileTrue(writer, course: draft.course) {
                    throw UndoJournalError.notTheNewestStep(waiting)
                }
                let newSeq: Int = writer.fold.highestSeq + 1
                let madeAt: Date = journal.now()
                // The store's pictures are held before the first trash call,
                // under the step's own number (#899 U5d, as the begin of the
                // other door holds them); a hold that cannot be written
                // refuses the step with nothing trashed (thrown: could not
                // record). Every path below that records no step releases it.
                var held: SharedMediaStore? = nil
                var heldStepID: String = ""
                if !draft.picturesToHold.isEmpty {
                    let store: SharedMediaStore = SharedMediaStore(
                        coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true)
                    )
                    heldStepID = "\(try journal.computerID())-\(newSeq)"
                    try store.keepForUndo(stepID: heldStepID, checksums: draft.picturesToHold, writtenAt: madeAt)
                    held = store
                }
                // Each file, one call each; a failure leaves that one out.
                var trashOps: [UndoOp] = []
                var movedHere: [(path: String, place: String, resulting: String)] = []
                for path in candidates {
                    let place: String = UndoPlacePath.join(root: root.path, relative: path)
                    // Read again inside the lock: the identity the op records
                    // is the file's just before the call.
                    guard case .file(let identity) = UndoFileIdentity.read(atPath: place) else {
                        refusedInside.append((path: path, refusal: .changedSince(firstPath: path, others: 0)))
                        continue
                    }
                    let resulting: URL
                    do {
                        resulting = try trashing.moveToTrash(UndoPlacePath.url(forPath: place))
                    } catch {
                        failed.append((path: path, error: error))
                        continue
                    }
                    let op: UndoOp = UndoOp.trash(path: path, resultingPath: resulting.path, identity: identity)
                    // A file no reader could undo is never in the step: it
                    // goes back where it was (a Trash that gives back a path
                    // the op cannot hold).
                    if !UndoOp.shapeIsKnown(op) || UndoCheck.trashState(of: op, root: root) != .after {
                        if UndoPlacePath.renameExclusively(resulting.path, onto: place) {
                            refusedInside.append((path: path, refusal: .notReadable))
                        } else if leftInTheTrashAt == nil {
                            leftInTheTrashAt = resulting.path
                        }
                        continue
                    }
                    trashOps.append(op)
                    movedHere.append((path: path, place: place, resulting: resulting.path))
                }
                if trashOps.isEmpty {
                    held?.releaseForUndo(stepID: heldStepID)
                    return nil
                }
                var ops: [UndoOp] = trashOps
                if held != nil {
                    ops.append(UndoOp.storeHeld(store: SharedMediaStore.storeRelativePath, listName: "undo-\(heldStepID).json"))
                }
                let step: UndoStep = UndoStep(
                    seq: newSeq,
                    madeAt: UndoMoment.text(madeAt),
                    action: draft.action,
                    madeBy: draft.madeBy,
                    workingFolder: folder,
                    course: draft.course,
                    section: draft.section,
                    actionClass: draft.actionClass,
                    holds: draft.holds,
                    ops: ops
                )
                // The hold is released only when the begin line was never
                // written: a begin appended but not made durable is on the
                // list, recovery completes that step, and the step keeps its
                // hold (late-3 review LOW).
                var beginWritten: Bool = false
                do {
                    try writer.append(UndoEventLine(seq: newSeq, event: .begin, step: step, process: journal.process))
                    beginWritten = true
                    try writer.sync()
                } catch {
                    if !beginWritten {
                        held?.releaseForUndo(stepID: heldStepID)
                    }
                    var allBack: Bool = true
                    for each in movedHere {
                        if !UndoPlacePath.renameExclusively(each.resulting, onto: each.place) {
                            allBack = false
                            if leftInTheTrashAt == nil {
                                leftInTheTrashAt = each.resulting
                            }
                        }
                    }
                    if allBack {
                        throw error
                    }
                    return nil
                }
                for each in movedHere {
                    moved.append(each.path)
                }
                return newSeq
            }
        } catch UndoJournalError.notTheNewestStep where mode == .live {
            result.outcome = .anotherChangeIsUnderWay
            return result
        } catch {
            if let leftInTheTrashAt {
                result.outcome = .inTheTrashWithoutAStep(resultingPath: leftInTheTrashAt)
                return result
            }
            // Shadow: a list that cannot take the step never blocks the
            // action (`UndoMode.shadow`). Everything moved was put back, so
            // each file still to go goes now, with no record.
            if mode == .shadow {
                result.failed = failed
                for refused in refusedInside {
                    result.refused.append(refused)
                }
                return trashWithoutARecord(candidates, root: root, already: result, draft: draft, trashing: trashing, problem: error)
            }
            result.outcome = .couldNotRecordTheStep
            return result
        }
        result.failed = failed
        for refused in refusedInside {
            result.refused.append(refused)
        }
        if let leftInTheTrashAt, seq == nil {
            result.outcome = .inTheTrashWithoutAStep(resultingPath: leftInTheTrashAt)
            return result
        }
        guard let seq else {
            if let first = result.refused.first, failed.isEmpty {
                result.outcome = .refused(first.refusal)
            } else {
                result.outcome = .changedNothing
            }
            return result
        }
        result.moved = moved
        finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal, mode: mode)
        result.outcome = .applied(seq: seq)
        return result
    }
}
