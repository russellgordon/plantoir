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

/// The door's one call that moves a file to the Trash (#899 U5a).
nonisolated extension JournaledWrite {

    // MARK: - Functions

    /// Moves the FILE at `path` (inside the draft's working folder) to the
    /// Trash through `trashing`, as ONE step holding one `trash` op
    /// (file-formats.json -> undoJournal.opKinds.trash). The file's identity
    /// is read and the call made inside the list's lock, and the step is
    /// recorded there once the call has said where the file went: so a
    /// call that FAILS records nothing and changes nothing, and its error is
    /// thrown to the caller unchanged. A folder, or nothing, at the path is
    /// refused before anything changes. A file moved whose step cannot be
    /// recorded is put back where it was; if that fails too, the answer is
    /// `.inTheTrashWithoutAStep`, naming where it is. `draft.ops` is not read.
    /// `draft.picturesToHold` is (#899 U5d): the hold is written inside the
    /// lock before the trash call, and released on every path that records
    /// no step.
    static func perform(
        trashing path: String, draft: UndoOpsDraft, in journal: UndoJournal, mode: UndoMode, trashing: UndoTrashing
    ) throws -> JournaledWriteOutcome {
        guard let root = draft.workingFolderURL, UndoOp.isSafeRelativePath(path),
              UndoPlaces.staysInside(root, path) else {
            return .refused(.notReadable)
        }
        let place: String = UndoPlacePath.join(root: root.path, relative: path)
        switch UndoFileIdentity.read(atPath: place) {
        case .file:
            break
        case .notAFile:
            return .refused(.notReadable)
        case .absent:
            return .refused(.changedSince(firstPath: path, others: 0))
        case .unreadable:
            return .refused(.cannotTellNow(path: path))
        }
        var folder: UndoWorkingFolder? = nil
        do {
            let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
            folder = UndoWorkingFolder(id: folderID, pathAtTheTime: draft.workingFolderPath ?? root.path)
        } catch {
            return .couldNotRecordTheStep
        }
        var callFailed: Error? = nil
        var refusedInside: UndoRefusal? = nil
        // Set when the file went to the Trash, the step could not be
        // recorded, and the file could not be put back: the caller is told
        // where it is, never that nothing changed.
        var leftInTheTrashAt: String? = nil
        let wait: Double = mode == .live ? UndoSwitch.lockWaitSeconds : UndoSwitch.shadowLockWaitSeconds
        let seq: Int?
        do {
            seq = try journal.withLock(waitingAtMost: wait, inShadow: mode == .shadow) { writer -> Int? in
                UndoRecovery.run(writer, mode: mode, trySwapsNow: false, resolveRoot: UndoReach.root)
                if mode == .live, let waiting = UndoRecovery.deadStepThatKeepsAFileTrue(writer, course: draft.course) {
                    throw UndoJournalError.notTheNewestStep(waiting)
                }
                // Read again inside the lock: the identity the op records is
                // the file's just before the call.
                guard case .file(let identity) = UndoFileIdentity.read(atPath: place) else {
                    refusedInside = .changedSince(firstPath: path, others: 0)
                    return nil
                }
                let newSeq: Int = writer.fold.highestSeq + 1
                let madeAt: Date = journal.now()
                // The store's pictures are held before the trash call, under
                // the step's own number (#899 U5d, as the begin of the other
                // door holds them); a hold that cannot be written refuses the
                // step with nothing trashed (thrown: could not record). Every
                // path below that records no step releases it.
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
                let resulting: URL
                do {
                    resulting = try trashing.moveToTrash(UndoPlacePath.url(forPath: place))
                } catch {
                    held?.releaseForUndo(stepID: heldStepID)
                    callFailed = error
                    return nil
                }
                let op: UndoOp = UndoOp.trash(path: path, resultingPath: resulting.path, identity: identity)
                var ops: [UndoOp] = [op]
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
                // A step no reader could undo is never recorded: the file
                // goes back where it was (a Trash that gives back a path the
                // op cannot hold).
                if !UndoOp.shapeIsKnown(op) || UndoCheck.trashState(of: op, root: root) != .after {
                    held?.releaseForUndo(stepID: heldStepID)
                    if UndoPlacePath.renameExclusively(resulting.path, onto: place) {
                        refusedInside = .notReadable
                    } else {
                        leftInTheTrashAt = resulting.path
                    }
                    return nil
                }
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
                    if UndoPlacePath.renameExclusively(resulting.path, onto: place) {
                        throw error
                    }
                    leftInTheTrashAt = resulting.path
                    return nil
                }
                return newSeq
            }
        } catch UndoJournalError.notTheNewestStep where mode == .live {
            return .anotherChangeIsUnderWay
        } catch {
            if let leftInTheTrashAt {
                return .inTheTrashWithoutAStep(resultingPath: leftInTheTrashAt)
            }
            return .couldNotRecordTheStep
        }
        if let callFailed {
            throw callFailed
        }
        if let leftInTheTrashAt {
            return .inTheTrashWithoutAStep(resultingPath: leftInTheTrashAt)
        }
        if let refusedInside {
            return .refused(refusedInside)
        }
        guard let seq else {
            return .couldNotRecordTheStep
        }
        finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal, mode: mode)
        return .applied(seq: seq)
    }
}
