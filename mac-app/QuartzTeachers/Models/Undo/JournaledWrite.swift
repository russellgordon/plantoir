import Foundation

/// One file before and after a change, as the action that made it saw it.
nonisolated struct UndoFileChange: Equatable, Sendable {

    // MARK: - Stored properties

    /// Inside the working folder, forward slashes.
    let relativePath: String

    /// Nil when there was no file.
    let before: Data?

    /// Nil when the change removed it.
    let after: Data?

    /// A removed file's permissions, as `UndoFilePermissions` spells them
    /// (#961); nil for the plain ones.
    var permissions: String? = nil

    /// For a file taken away because its page has a new name: where the page
    /// is now, named as `relativePath` is. It is one page (#1068). No op says
    /// it: the step writes and removes the same with it or without.
    var newPlace: String? = nil
}

/// What an action hands the door: everything about the step but its number.
nonisolated struct UndoStepDraft: Sendable {

    // MARK: - Stored properties

    let action: UndoAction

    let madeBy: String

    /// The working folder's root: the folder holding `courses/`.
    let workingFolderURL: URL

    /// Its canonical path (`FolderIdentity.canonicalPath` in the app).
    let workingFolderPath: String

    let course: String

    let section: Int?

    let actionClass: String

    let holds: String

    let changes: [UndoFileChange]

    /// Files kept true by a rule, re-derived after the other ops.
    let recomputes: [UndoOp]

    /// Pages asked for and right already (`UndoStep.foundRight`).
    var foundRight: [String] = []
}

/// A step given as its ops, for the kinds U2 defines: everything about the
/// step but its number, and the content its ops need from the list.
nonisolated struct UndoOpsDraft: Sendable {

    // MARK: - Stored properties

    let action: UndoAction

    let madeBy: String

    /// The working folder's root (the folder holding `courses/`), or nil
    /// for a step none of whose ops names a path.
    let workingFolderURL: URL?

    let workingFolderPath: String?

    let course: String?

    let section: Int?

    let actionClass: String?

    let holds: String?

    let ops: [UndoOp]

    /// Every blob the ops name that holds content (a tree's listing and
    /// files, a whole file's bytes), stored before the begin.
    let blobs: [Data]

    /// Every blob the ops name that is read from a file on the disk as the
    /// begin is written (#899 U4c-1: the files of a folder taken in), one
    /// at a time and never held whole in memory.
    var blobFiles: [UndoBlobFile] = []

    /// Each `createTree` path made going forward by renaming a folder
    /// already on the disk (its staged place) onto it, rather than by
    /// building it from the blobs (#899 U4c-1). Undo and Redo never read it.
    var takenIn: [String: URL] = [:]

    /// The 785 store's pictures the step holds (#899 U5d), by checksum: a
    /// `storeHeld` op is recorded for them and their hold written inside
    /// the begin, before anything changes. Empty: none.
    var picturesToHold: Set<String> = []

    /// Ops whose change the action made before its step, outside the door
    /// (#1071 D3a: a deploy's legs, the website versions, the folder it
    /// copied into and the fragments `deploy.py` wrote): written in the
    /// begin before `ops`, vetted as they are, and never planned forward,
    /// since what they name is already as their `after` says. Empty: none.
    var opsAlreadyMade: [UndoOp] = []

    /// #1071 D6: the label of the deploy set for later whose run this step
    /// records. In the lock that writes this step's `applied`, the newest
    /// step on the list that set that job leaves it by a `scheduleRan`
    /// line (D2). Nil: none.
    var scheduledDeployThatRan: String?

    /// Pages asked for and right already (`UndoStep.foundRight`).
    var foundRight: [String] = []

    /// Every op the step's begin holds: those already made, then `ops`.
    var allOps: [UndoOp] {
        var result: [UndoOp] = opsAlreadyMade
        for op in ops {
            result.append(op)
        }
        return result
    }
}

/// A blob stored from a file on the disk (#899 U4c-1): the SHA-256 its
/// bytes had when the step was planned, the file, and the place of the op
/// it belongs to, which a refusal names.
nonisolated struct UndoBlobFile: Equatable, Sendable {

    // MARK: - Stored properties

    let sha: String

    let url: URL

    let place: String
}

/// A file read into the content store no longer hashes to what it held
/// when the step was planned (#899 U4c-1): the step is refused before its
/// begin, and nothing changes. Judged by content, never by times.
nonisolated struct UndoBlobFileChanged: Error, Equatable {

    // MARK: - Stored properties

    let place: String
}

/// How the door went.
nonisolated enum JournaledWriteOutcome: Equatable, Sendable {

    /// Recorded and made.
    case applied(seq: Int)

    /// The list could not be written: nothing was changed.
    case couldNotRecordTheStep

    /// Live mode, and a step that keeps a file true by a rule was left part
    /// way by a process that died, on the same course: it must be settled
    /// and re-derived first (`performAndRederive`, `undoNewestAndRederive`),
    /// so this door changes nothing (the third hard review of U2b, LOW 1).
    case anotherChangeIsUnderWay

    /// Live mode, and the list's lock is held by another change still being
    /// made, to any course or working folder (#899 u7-22): nothing changed.
    case theListIsBusy

    /// Something was in the way, and nothing was changed.
    case refused(UndoRefusal)

    /// Refused part way: a swap could not be reversed, so a page holds the
    /// new content while its original is kept beside it (`keptOriginals`,
    /// staged names in the page's own folder). The step is left in flight
    /// for recovery; the teacher is told only part was changed.
    case leftPartWay(UndoRefusal, keptOriginals: [String])

    /// Recorded and made, as `applied`, while another program saved the
    /// step's one file in the same instant (#1068): only for a caller that
    /// asked for such a race to be settled (`UndoRaceOnOneFile`).
    case appliedOverAnotherChange(seq: Int, UndoRaceLanding)

    /// A one-file JSON step stopped part way and its content could not be
    /// judged or the step closed at once (`UndoStoppedStep.judgeAtOnce`):
    /// left in flight, and the caller offers to put it back (#899).
    case couldNotFinish(seq: Int, UndoRefusal)

    /// A one-file JSON step stopped part way whose file holds neither value
    /// (another program wrote it, or it is half written), closed by the
    /// door's own rule for a file changed by hand: the list cleared, nothing
    /// offered, nothing written over the file (#899, fix round one).
    case notMade(seq: Int)

    /// A `trash` step only (#899 U5a): the trash call moved the file, the
    /// step could not be recorded, and the file could not be put back where
    /// it was. It is in the Trash at `resultingPath` with no step for it on
    /// the list; nothing else was changed.
    case inTheTrashWithoutAStep(resultingPath: String)

    /// Nothing to change.
    case changedNothing

    /// A test stopped the work at a kill point, as a process that died
    /// there would have: nothing more was written, the list included.
    case stoppedByATest
}

/// What stands in the way of a change, an undo or a redo. Each names the
/// first page in the way, inside the working folder.
/// Why a change could not be written, when the system said (Round 38
/// number 9, #899 Mac E): EPERM is a file locked in the Finder; EACCES and
/// EROFS are a read-only file or folder, or no permission.
nonisolated enum UndoWriteProblem: Equatable, Sendable {
    case notTold
    case locked
    case readOnly
}

nonisolated enum UndoRefusal: Equatable, Sendable {

    /// What the step changed has been changed since (`undo.wording.pageChangedSince`).
    case changedSince(firstPath: String, others: Int)

    /// A file could not be swapped in, and the swaps already made were
    /// reversed (`undo.wording.fileIsInUse`).
    case fileIsInUse(path: String)

    /// A file it must read is there and could not be read just now (no
    /// permission, a disk error, a cloud file not downloaded): cannot tell
    /// whether it was changed, so refused for now and never a reason to
    /// clear the list (the director's ruling on U2b's review).
    case cannotTellNow(path: String)

    /// A new content could not be written beside its page: the disk is
    /// full, or the folder will not take a new file (read-only, no
    /// permission). Nothing was swapped and nothing of the step is left
    /// beside any page (`undo.rule.stagedThenSwapped`; the Fable sweep of
    /// U1, F1). Never `fileIsInUse`, which would tell the teacher a file is
    /// open somewhere when it is not. `diskIsFull` when the write was turned
    /// down for want of room, so Edit > Undo can say so (Round 33 number 1,
    /// #899 Mac A). `problem` when the system said which (Round 38 number
    /// 9): a file locked in the Finder, or one that is read-only.
    case couldNotWrite(path: String, diskIsFull: Bool = false, problem: UndoWriteProblem = .notTold)

    /// Content the step needs is missing from the list.
    case contentMissing(path: String)

    /// A web host's leg whose deploy could not read the version live
    /// before it, with the website still showing the deploy: nothing to put
    /// back, so nothing changed (Round 34 number 3; verdict `beforeUnknown`).
    /// Never succeeds, so an Undo clears the list as for `changedSince`.
    case websiteBeforeUnknown(target: String)

    /// The step holds an op this version cannot read.
    case notReadable

    // MARK: - Functions

    /// What is wrong with the refused file itself, at `file` (ruling 216):
    /// the system's own reason and the file as it is now must agree. A
    /// refusal that comes from the file's folder or its disk is `notTold`,
    /// so the steps for one file are never given for them.
    func problemOfTheFileItself(at file: URL) -> UndoWriteProblem {
        guard case .couldNotWrite(_, _, let reason) = self else {
            return .notTold
        }
        switch reason {
        case .locked:
            // Made here, so nothing it was asked before is remembered.
            let asItIsNow: URL = URL(fileURLWithPath: file.path)
            let values: URLResourceValues? = try? asItIsNow.resourceValues(forKeys: [.isUserImmutableKey])
            return values?.isUserImmutable == true ? .locked : .notTold
        case .readOnly:
            let onlyTheFile: Bool = FileManager.default.fileExists(atPath: file.path)
                && !FileManager.default.isWritableFile(atPath: file.path)
                && FileManager.default.isWritableFile(atPath: file.deletingLastPathComponent().path)
            return onlyTheFile ? .readOnly : .notTold
        case .notTold:
            return .notTold
        }
    }
}

/// The one door every write into a working folder goes through (plan 3.3):
/// it records the step, then makes the change.
nonisolated enum JournaledWrite {

    // MARK: - Functions

    /// The ops that describe one file's change: `editLine` for each
    /// front-matter entry it changed when that is ALL it changed, otherwise
    /// one `writeFile`. The line form is only chosen when applying its ops to
    /// the before text gives the after text byte for byte, and undoing them
    /// gives the before text back, so a page the line model cannot describe
    /// exactly falls back to the whole file rather than to a guess.
    static func ops(for change: UndoFileChange) -> [UndoOp] {
        let wholeFile: UndoOp = UndoOp.writeFile(
            path: change.relativePath,
            beforeSha: UndoHash.sha256(ofOptional: change.before),
            afterSha: UndoHash.sha256(ofOptional: change.after),
            permissions: change.after == nil ? change.permissions : nil
        )
        guard let beforeData = change.before, let afterData = change.after else {
            return [wholeFile]
        }
        guard let beforeText = UndoText.decode(beforeData), let afterText = UndoText.decode(afterData) else {
            return [wholeFile]
        }
        if let lineOps = UndoLineOps.ops(path: change.relativePath, before: beforeText, after: afterText) {
            return lineOps
        }
        return [wholeFile]
    }

    /// Every op of a draft, in order, with the recomputes last.
    static func ops(for draft: UndoStepDraft) -> [UndoOp] {
        var result: [UndoOp] = []
        for change in draft.changes {
            if change.before == change.after {
                continue
            }
            for op in ops(for: change) {
                result.append(op)
            }
        }
        for op in draft.recomputes {
            result.append(op)
        }
        return result
    }

    /// Records the step, makes the change, and marks it made: the three
    /// phases of plan 2.4. The `begin` is on the disk before any file is
    /// touched, and the files are staged beside their targets and swapped in
    /// only when all are written (`UndoSwap`).
    ///
    /// `settlingARace`: a caller that can say so has a race on the step's
    /// one file settled at once (`undo.rule.aRaceOnOneFile`, #1068).
    /// `whenItCannotBegin` is given the error of a list that cannot be
    /// written, which refuses the step before anything changes.
    static func perform(
        _ draft: UndoStepDraft,
        in journal: UndoJournal,
        settlingARace: Bool = false,
        whenItCannotBegin: (Error) -> Void = { _ in }
    ) -> JournaledWriteOutcome {
        let ops: [UndoOp] = ops(for: draft)
        var hasContentOp: Bool = false
        for op in ops where op.knownKind != .recompute {
            hasContentOp = true
        }
        if !hasContentOp {
            return .changedNothing
        }

        var targets: [UndoSwapTarget] = []
        for change in draft.changes where change.before != change.after {
            targets.append(UndoSwapTarget(
                url: draft.workingFolderURL.appendingPathComponent(change.relativePath),
                // Landed with the recorded path's bytes (#899 U4d-0a).
                place: UndoPlacePath.join(root: draft.workingFolderURL.path, relative: change.relativePath),
                relativePath: change.relativePath,
                expected: change.before,
                replacement: change.after
            ))
        }

        let seq: Int
        do {
            seq = try begin(draft, ops: ops, in: journal)
        } catch UndoJournalError.notTheNewestStep {
            return .anotherChangeIsUnderWay
        } catch {
            UndoTrailHook.couldNotRecord(draft: draft, change: .nothingWasChanged, problem: error)
            if UndoTrailHook.listWasHeldByAnotherChange(error) {
                // The list's lock is held by another change still being
                // made: the teacher is told so (#899 u7-22, Round 15).
                return .theListIsBusy
            }
            whenItCannotBegin(error)
            return .couldNotRecordTheStep
        }

        if UndoKillPoints.stopsHere(.afterBegin) {
            return .stoppedByATest
        }

        switch UndoSwap.swap(targets, label: "\(seq)-apply", root: draft.workingFolderURL) {
        case .refused(let refusal):
            finish(seq: seq, with: .failed, phase: .begin, reason: "refused", in: journal)
            return .refused(refusal)
        case .notPutBack(let refusal, let keptOriginals):
            if settlingARace, let landing = UndoRaceOnOneFile.settle(
                targets, keptOriginals: keptOriginals,
                course: draft.course, section: draft.section, root: draft.workingFolderURL
            ) {
                finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal)
                return .appliedOverAnotherChange(seq: seq, landing)
            }
            // Left IN FLIGHT, never `failed`: a page may be new with its
            // original beside it, so recovery settles it from the content
            // once this process is gone, or when this one next opens its
            // working folder (`undo.rule.recovery`, #899 u7-10b).
            UndoStepsLeftHere.note(seq, in: journal)
            return .leftPartWay(refusal, keptOriginals: keptOriginals)
        case .stoppedByATest:
            return .stoppedByATest
        case .swapped:
            break
        }

        if UndoKillPoints.stopsHere(.beforeApplied) {
            return .stoppedByATest
        }
        finish(seq: seq, with: .applied, phase: nil, reason: nil, in: journal)
        return .applied(seq: seq)
    }

    /// Phase one: under the lock, run recovery, take the next number, store
    /// the content, append `begin`, and sync. The redo branch is cut when the
    /// step is APPLIED, not here, so a step that is refused or never written
    /// leaves Redo as it was (the core review's M3).
    static func begin(
        _ draft: UndoStepDraft,
        ops: [UndoOp],
        in journal: UndoJournal
    ) throws -> Int {
        var pathsNamed: [String] = []
        for change in draft.changes {
            pathsNamed.append(change.relativePath)
        }
        if !UndoOneWorkingFolder.namesOnlyPathsInside(ops: ops, paths: pathsNamed) {
            throw UndoJournalError.namesTwoWorkingFolders
        }
        let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: draft.workingFolderURL)
        let wait: Double = UndoSwitch.lockWaitSeconds
        return try journal.withLock(waitingAtMost: wait) { writer in
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            if let waiting = UndoRecovery.deadStepThatKeepsAFileTrue(writer, course: draft.course) {
                throw UndoJournalError.notTheNewestStep(waiting)
            }
            var wholeFilePaths: Set<String> = []
            for op in ops where op.knownKind == .writeFile {
                if let path = op.path {
                    wholeFilePaths.insert(path)
                }
            }
            for change in draft.changes where wholeFilePaths.contains(change.relativePath) {
                if let before = change.before {
                    try writer.writeBlob(before)
                }
                if let after = change.after {
                    try writer.writeBlob(after)
                }
            }
            let seq: Int = writer.fold.highestSeq + 1
            var step: UndoStep = UndoStep(
                seq: seq,
                madeAt: UndoMoment.text(journal.now()),
                action: draft.action,
                madeBy: draft.madeBy,
                workingFolder: UndoWorkingFolder(id: folderID, pathAtTheTime: draft.workingFolderPath),
                course: draft.course,
                section: draft.section,
                actionClass: draft.actionClass,
                holds: draft.holds,
                ops: ops
            )
            step.foundRight = UndoLaterChange.worthRecording(draft.foundRight, writer)
            try writer.append(UndoEventLine(seq: seq, event: .begin, step: step, process: journal.process))
            try writer.sync()
            return seq
        }
    }

    /// Phase three: append the closing event and prune. When the event is
    /// `applied`, every undone step below it is dropped first: the new step
    /// cut the redo branch. When the lock cannot be had, the closing event
    /// is kept and written at this process's next lock, so the step is not
    /// left in flight for the life of the process (the core review's I3).
    static func finish(
        seq: Int,
        with event: UndoEventKind,
        phase: UndoPhase?,
        reason: String?,
        in journal: UndoJournal,
        takingOffTheScheduleOf job: String? = nil,
        stoodIn: [String: UndoJSON]? = nil
    ) {
        // Longer than a begin waits: a step left unfinished holds Undo back
        // until its process has gone and recovery settles it.
        let wait: Double = UndoSwitch.finishWaitSeconds
        let closing: UndoEventLine = UndoEventLine(seq: seq, event: event, phase: phase, reason: reason, stoodIn: stoodIn)
        do {
            try journal.withLock(waitingAtMost: wait) { writer in
                if event == .applied {
                    JournaledWrite.dropTheRedoBranch(below: seq, writer)
                }
                try writer.append(closing)
                if event == .applied, let job {
                    try JournaledWrite.takeOffTheScheduleThatRan(job, above: seq, writer)
                }
                // Recovery before the prune, in this hold (the Windows
                // recovery review's 14).
                UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
                UndoPruning.prune(writer)
            }
        } catch {
            UndoFoldCache.keepPendingClosing(closing, for: journal.folderURL)
            UndoTrailHook.couldNotFinish(seq: seq, event: event, problem: error)
        }
    }

    /// #1071 D6 (Round 9 Q4): every done step below `seq` that set the
    /// deploy for later `job` leaves the list, with nothing shown: the
    /// first setting and each change of its time alike, since the job has
    /// run and none has anything left to cancel. One `scheduleRan` line
    /// each (the contract's line names one seq). None on the list
    /// (cleared, pruned, or set before the list): nothing.
    static func takeOffTheScheduleThatRan(_ job: String, above seq: Int, _ writer: UndoJournalWriter) throws {
        var leaving: [UndoStepRecord] = []
        for record in writer.fold.stepsOnTheList where record.phase == .done && record.step.seq < seq {
            if record.step.setsTheScheduledDeploy(job) {
                leaving.append(record)
            }
        }
        for record in leaving {
            try writer.append(UndoEventLine(seq: record.step.seq, event: .scheduleRan, job: job))
        }
    }

    /// Drops every undone step below a step that has just taken effect.
    static func dropTheRedoBranch(below seq: Int, _ writer: UndoJournalWriter) {
        for record in writer.fold.stepsOnTheList where record.phase == .undone && record.step.seq < seq {
            try? writer.append(UndoEventLine(seq: record.step.seq, event: .dropped, reason: "newStep"))
        }
    }

    // MARK: - A step given as ops (U2's kinds)

    /// Records a step given as its ops (any kind this version defines),
    /// then makes it: the begin is on the disk first, with every blob the
    /// ops need; then the ops are planned FORWARD from what is on the disk,
    /// exactly as a Redo plans them, so a step is made by the same check
    /// and the same staged swap that later undoes and redoes it; then
    /// `applied`. Refused (and closed `failed`) when anything is not as the
    /// step expects. The kinds U1 writes keep `perform`, which works their
    /// ops out from the files' before and after.
    ///
    /// A list that cannot be written refuses the step before anything
    /// changes; `whenItCannotBegin` is given the error.
    static func perform(
        ops draft: UndoOpsDraft,
        in journal: UndoJournal,
        places: UndoExternalPlaces = UndoAppPlaces(),
        whenItCannotBegin: (Error) -> Void = { _ in }
    ) -> JournaledWriteOutcome {
        var hasContentOp: Bool = false
        for op in draft.allOps where op.knownKind != .recompute {
            hasContentOp = true
        }
        if !hasContentOp {
            return .changedNothing
        }
        // Nothing changes until the step is one every reader can undo: it
        // reads back readable (every shape and the wholeOps rule), every
        // path stays inside the working folder through its links, and every
        // blob it names is given or already held, with the right hash (the
        // hard review of U2b, HIGH 1).
        // Pictures are held in the store of a working folder: a step with
        // none cannot hold any (#899 U5d).
        if !draft.picturesToHold.isEmpty && draft.workingFolderURL == nil {
            return .refused(.notReadable)
        }
        switch JournaledWrite.vet(draft, in: journal) {
        case .acceptable:
            break
        case .refused:
            return .refused(.notReadable)
        case .listUnreadable:
            return .couldNotRecordTheStep
        }
        let seq: Int
        do {
            seq = try beginOps(draft, in: journal, places: places)
        } catch UndoJournalError.notTheNewestStep {
            return .anotherChangeIsUnderWay
        } catch let changed as UndoBlobFileChanged {
            return .refused(.changedSince(firstPath: changed.place, others: 0))
        } catch {
            if UndoTrailHook.listWasHeldByAnotherChange(error) {
                return .theListIsBusy
            }
            whenItCannotBegin(error)
            return .couldNotRecordTheStep
        }
        if UndoKillPoints.stopsHere(.afterBegin) {
            return .stoppedByATest
        }
        let root: URL = draft.workingFolderURL ?? URL(fileURLWithPath: "/", isDirectory: true)
        let plan: UndoPlan = UndoCheck.plan(
            draft.ops, direction: .forward, root: root, journal: journal, places: places, takingIn: draft.takenIn
        )
        guard case .ready(let targets, let recomputes, _) = plan else {
            finish(seq: seq, with: .failed, phase: .begin, reason: "refused", in: journal)
            if case .refused(let refusal) = plan {
                return .refused(refusal)
            }
            // Content the step needs is in the list and cannot be read just
            // now: nothing was changed, and the step is not made.
            return .couldNotRecordTheStep
        }
        switch UndoSwap.swap(targets, label: "\(seq)-apply", places: places, root: draft.workingFolderURL) {
        case .refused(let refusal):
            finish(seq: seq, with: .failed, phase: .begin, reason: "refused", in: journal)
            return .refused(refusal)
        case .notPutBack(let refusal, let keptOriginals):
            // A one-file JSON step (a Course Settings field, Set School
            // Year) is judged at once by content and closed, as recovery
            // would close it, so nothing is left in flight while the app is
            // open (#899, Russell's ruling of 2026-11-26).
            if UndoStoppedStep.isOneFileJSONStep(draft.ops) {
                return JournaledWrite.closedAtOnce(seq: seq, refusal: refusal, in: journal, places: places)
            }
            // Left IN FLIGHT, never `failed`: a page may be new with its
            // original beside it, so recovery settles it from the content
            // once this process is gone, or when this one next opens its
            // working folder (`undo.rule.recovery`, #899 u7-10b).
            UndoStepsLeftHere.note(seq, in: journal)
            return .leftPartWay(refusal, keptOriginals: keptOriginals)
        case .stoppedByATest:
            return .stoppedByATest
        case .swapped:
            break
        }
        if UndoKillPoints.stopsHere(.beforeApplied) {
            return .stoppedByATest
        }
        // A renamed course's built site goes with its folder before the step
        // is closed, so a stop here is one recovery still finishes (#1158).
        if let workingFolder = draft.workingFolderURL {
            if !BuildOutputLocation.followRenamedCourse(draft.ops, direction: .forward, workingFolder: workingFolder)
                || UndoKillPoints.stopsHere(.afterTheBuiltSiteMoved) {
                return .stoppedByATest
            }
        }
        // Re-derived by the caller once this answers
        // (`performAndRederive(ops:)`), outside the lock.
        _ = recomputes
        finish(
            seq: seq, with: .applied, phase: nil, reason: nil, in: journal,
            takingOffTheScheduleOf: draft.scheduledDeployThatRan
        )
        return .applied(seq: seq)
    }

    /// The door's answer for a one-file JSON step judged at once after it
    /// stopped part way: made, put back (nothing changed, said as a
    /// refusal is), or left for the caller to offer Put It Back.
    static func closedAtOnce(
        seq: Int, refusal: UndoRefusal, in journal: UndoJournal, places: UndoExternalPlaces
    ) -> JournaledWriteOutcome {
        switch UndoStoppedStep.judgeAtOnce(seq: seq, in: journal, places: places) {
        case .finished(let finishedSeq):
            return .applied(seq: finishedSeq)
        case .putBack:
            return .refused(refusal)
        case .couldNotFinish(let leftSeq):
            return .couldNotFinish(seq: leftSeq, refusal)
        case .notMade:
            return .notMade(seq: seq)
        }
    }

    /// What the door found when it vetted a step before writing anything.
    enum Vetting: Equatable {
        case acceptable
        case refused
        case listUnreadable
    }

    /// The checks `perform(ops:)` makes before the begin line.
    static func vet(_ draft: UndoOpsDraft, in journal: UndoJournal) -> Vetting {
        // 1. Read back as a reader of this version reads it.
        var folder: UndoWorkingFolder? = nil
        if let url = draft.workingFolderURL {
            folder = UndoWorkingFolder(id: "00000000-0000-0000-0000-000000000000", pathAtTheTime: url.path)
        }
        let step: UndoStep = UndoStep(
            seq: 1, madeAt: UndoMoment.text(journal.now()), action: draft.action, madeBy: draft.madeBy,
            workingFolder: folder, course: draft.course, section: draft.section,
            actionClass: draft.actionClass, holds: draft.holds, ops: draft.allOps
        )
        guard let encoded = try? JSONEncoder().encode(step),
              let readBack = try? JSONDecoder().decode(UndoStep.self, from: encoded),
              readBack.isReadable else {
            return .refused
        }
        // 2. Every path inside the working folder, its links resolved.
        for op in readBack.ops {
            for path in op.pathsNamed {
                guard let root = draft.workingFolderURL, UndoPlaces.staysInside(root, path, namedBy: op) else {
                    return .refused
                }
            }
        }
        // 3. Every blob it names, given or already held, hashing to its name.
        var given: [String: Data] = [:]
        for blob in draft.blobs {
            given[UndoHash.sha256(of: blob)] = blob
        }
        // Read from the disk at the begin, and checked against these names
        // there (U4c-1).
        var givenFromFiles: Set<String> = []
        for blobFile in draft.blobFiles {
            givenFromFiles.insert(blobFile.sha)
        }
        func content(_ name: String) throws -> Data? {
            if let data = given[name] {
                return data
            }
            return try journal.blobContent(sha: name)
        }
        do {
            for op in readBack.ops {
                for name in op.namedBlobs where !givenFromFiles.contains(name) {
                    if try content(name) == nil {
                        return .refused
                    }
                }
                if op.knownKind == .createTree || op.knownKind == .removeTree, let listingSha = op.listingSha {
                    guard let data = try content(listingSha), let listing = UndoTreeListing.parse(data) else {
                        return .refused
                    }
                    // A folder held by a zip (#899 u7-2) keeps its listing
                    // alone: its files are the zip's.
                    for file in listing.files where op.heldBy == nil && !(op.blobs ?? []).contains(file.sha) {
                        return .refused
                    }
                }
            }
        } catch {
            return .listUnreadable
        }
        return .acceptable
    }

    /// `perform(ops:)`, then the re-derivation of the step's `recompute`
    /// files, awaited outside the lock (`UndoMaintainers`).
    @concurrent
    static func performAndRederive(
        ops draft: UndoOpsDraft,
        in journal: UndoJournal,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) async -> JournaledWriteOutcome {
        // A step that died part way and keeps a file true by a rule is
        // settled AND re-derived first: the recovery inside the begin below
        // leaves such a step for this one (the second hard review, MEDIUM 1).
        await UndoRecovery.recoverAndRederive(journal, resolveRoot: { folder in UndoReach.root(for: folder) }, places: places)
        // A deploy's Undo cut off after its website was set: tried again at
        // each change, through the host, in the background (D4a's review,
        // MEDIUM 1).
        UndoWebsiteRecovery.startSettling(journal, resolveRoot: { folder in UndoReach.root(for: folder) })
        let outcome: JournaledWriteOutcome = perform(ops: draft, in: journal, places: places)
        if case .applied = outcome, let root = draft.workingFolderURL {
            await UndoMaintainers.rederive(draft.ops, root: root)
        }
        return outcome
    }

    /// Phase one for a step given as ops: the same as `begin`, with the
    /// draft's own blobs stored and no working folder when none is needed.
    static func beginOps(
        _ draft: UndoOpsDraft,
        in journal: UndoJournal,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) throws -> Int {
        if !UndoOneWorkingFolder.namesOnlyPathsInside(ops: draft.allOps, paths: []) {
            throw UndoJournalError.namesTwoWorkingFolders
        }
        var folder: UndoWorkingFolder? = nil
        if let url = draft.workingFolderURL {
            let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: url)
            folder = UndoWorkingFolder(id: folderID, pathAtTheTime: draft.workingFolderPath ?? url.path)
        }
        let wait: Double = UndoSwitch.lockWaitSeconds
        return try journal.withLock(waitingAtMost: wait) { writer in
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root, places: places)
            if let waiting = UndoRecovery.deadStepThatKeepsAFileTrue(writer, course: draft.course) {
                throw UndoJournalError.notTheNewestStep(waiting)
            }
            do {
                for blob in draft.blobs {
                    try writer.writeBlob(blob)
                }
                for blobFile in draft.blobFiles {
                    try writer.writeBlob(copying: blobFile)
                }
                return try numberAndRecord(draft, workingFolder: folder, in: writer)
            } catch {
                // No step: none of the content stored for it is left behind,
                // which on a full disk would hold the room the teacher is
                // told to make (#595). A line that did go in keeps its own.
                UndoPruning.deleteUnneededContent(writer)
                throw error
            }
        }
    }

    /// The rest of `beginOps`' one hold, once the step's content is stored:
    /// its number, its hold on the store's pictures, and its begin line.
    private static func numberAndRecord(
        _ draft: UndoOpsDraft,
        workingFolder folder: UndoWorkingFolder?,
        in writer: UndoJournalWriter
    ) throws -> Int {
        let seq: Int = writer.fold.highestSeq + 1
        let madeAt: Date = writer.journal.now()
        var ops: [UndoOp] = draft.allOps
        // The store's pictures are held before anything changes, under
        // the step's own number (#899 U5d); a hold that cannot be
        // written refuses the step, with nothing changed.
        var held: SharedMediaStore? = nil
        var heldStepID: String = ""
        if !draft.picturesToHold.isEmpty, let root = draft.workingFolderURL {
            let store: SharedMediaStore = SharedMediaStore(
                coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true)
            )
            heldStepID = "\(try writer.journal.computerID())-\(seq)"
            try store.keepForUndo(stepID: heldStepID, checksums: draft.picturesToHold, writtenAt: madeAt)
            held = store
            ops.append(UndoOp.storeHeld(store: SharedMediaStore.storeRelativePath, listName: "undo-\(heldStepID).json"))
        }
        var step: UndoStep = UndoStep(
            seq: seq,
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
        step.foundRight = UndoLaterChange.worthRecording(draft.foundRight, writer)
        do {
            try writer.append(UndoEventLine(seq: seq, event: .begin, step: step, process: writer.journal.process))
            try writer.sync()
        } catch {
            // No step: no hold of its own left behind.
            held?.releaseForUndo(stepID: heldStepID)
            throw error
        }
        return seq
    }

    // MARK: - The trace replayer's writer

    /// A page's text with one top-level key's entry set to `line`: the entry
    /// replaced when the key is there once, inserted at the top of the block
    /// when it is not, and a block made when the page has none. The writer
    /// the traces in `contracts/undo-traces.json` describe their steps with,
    /// so both apps make byte-identical changes from the same data. Nil when
    /// the key is there more than once.
    ///
    /// A leading byte-order mark is DROPPED first, because that is what
    /// today's publish does: it reads the page with `String(contentsOf:)`,
    /// which drops one (measured), as .NET's `File.ReadAllText` does, and
    /// writes the text back without it (the contract review's INCOMPLETE 5).
    static func settingEntry(key: String, to line: String, in pageText: String) -> String? {
        var text: String = pageText
        if text.unicodeScalars.first == "\u{FEFF}" {
            text = String(String.UnicodeScalarView(text.unicodeScalars.dropFirst()))
        }
        guard let layout = UndoFrontMatter.layout(of: text) else {
            return "---\n" + line + "\n---\n" + text
        }
        let found: [UndoFrontMatter.Entry] = layout.entries(forKey: key)
        if found.count > 1 {
            return nil
        }
        var lines: [String] = layout.lines
        if let entry = found.first {
            // The new entry keeps the carriage return of the line it replaces.
            var replacement: String = line
            if lines[entry.start].hasSuffix("\r") && !line.hasSuffix("\r") {
                replacement += "\r"
            }
            lines.replaceSubrange(entry.start..<entry.end, with: [replacement])
            return lines.joined(separator: "\n")
        }
        var replacement: String = line
        if lines[layout.openIndex].hasSuffix("\r") && !line.hasSuffix("\r") {
            replacement += "\r"
        }
        lines.insert(replacement, at: layout.openIndex + 1)
        return lines.joined(separator: "\n")
    }
}

/// Text from bytes and back, exactly.
nonisolated enum UndoText {

    // MARK: - Functions

    /// The bytes as text, or nil when they are not UTF-8 exactly: decoding
    /// and encoding again must give the same bytes, so a byte-order mark is
    /// kept and an invalid sequence is refused rather than replaced.
    static func decode(_ data: Data) -> String? {
        let text: String = String(decoding: data, as: UTF8.self)
        if Data(text.utf8) != data {
            return nil
        }
        return text
    }

    /// Byte-for-byte equality. Swift's `==` on strings is canonical
    /// equivalence, which calls a precomposed é equal to a decomposed one:
    /// that is not what "exactly as the step left it" means.
    static func same(_ first: String?, _ second: String?) -> Bool {
        guard let first, let second else {
            return first == nil && second == nil
        }
        return Data(first.utf8) == Data(second.utf8)
    }
}

/// A page's front matter as lines and top-level entries.
///
/// The block is found with the reader both apps use
/// (`PageVisibilityReader.fenceIndices`: three dashes or more, blank lines
/// allowed before the opening fence). An ENTRY is a top-level key's line
/// and the lines its value runs on to: lines that start with a space or a
/// tab, and column-0 sequence items. A blank line, a column-0 comment or the
/// next key ends it. Lines are split on the line feed alone, so a carriage
/// return stays on its line and is compared like any other byte.
nonisolated struct UndoFrontMatter {

    // MARK: - Stored properties

    let lines: [String]

    let openIndex: Int

    let closeIndex: Int

    let entries: [Entry]

    /// One top-level key and the lines it spans, `start..<end`.
    struct Entry: Equatable {

        // MARK: - Stored properties

        let key: String

        let start: Int

        let end: Int
    }

    // MARK: - Functions

    static func layout(of text: String) -> UndoFrontMatter? {
        guard let fences = PageVisibilityReader.fenceIndices(in: text) else {
            return nil
        }
        let lines: [String] = text.components(separatedBy: "\n")
        var entries: [Entry] = []
        var index: Int = fences.openIndex + 1
        while index < fences.closeIndex {
            guard let key = topLevelKey(inLine: lines[index]) else {
                index += 1
                continue
            }
            var end: Int = index + 1
            while end < fences.closeIndex && continuesAValue(lines[end]) {
                end += 1
            }
            entries.append(Entry(key: key, start: index, end: end))
            index = end
        }
        return UndoFrontMatter(lines: lines, openIndex: fences.openIndex, closeIndex: fences.closeIndex, entries: entries)
    }

    /// The key a column-0 line names, quotes taken off, or nil.
    static func topLevelKey(inLine rawLine: String) -> String? {
        let line: String = PageFrontmatter.trimmingCarriageReturn(rawLine)
        guard let first = line.first else {
            return nil
        }
        if first == " " || first == "\t" || first == "#" || first == "-" {
            return nil
        }
        guard let colon = line.firstIndex(of: ":") else {
            return nil
        }
        var key: String = String(line[line.startIndex..<colon]).trimmingCharacters(in: .whitespaces)
        if key.count >= 2 {
            let opening: Character = key[key.startIndex]
            let closing: Character = key[key.index(before: key.endIndex)]
            if (opening == "\"" || opening == "'") && closing == opening {
                key = String(key.dropFirst().dropLast())
            }
        }
        if key.isEmpty {
            return nil
        }
        return key
    }

    /// Whether a line carries on the value of the entry above it.
    static func continuesAValue(_ rawLine: String) -> Bool {
        let line: String = PageFrontmatter.trimmingCarriageReturn(rawLine)
        guard let first = line.first else {
            return false
        }
        if first == " " || first == "\t" {
            return !line.trimmingCharacters(in: .whitespaces).isEmpty
        }
        return first == "-" && !line.hasPrefix("---")
    }

    func entries(forKey key: String) -> [Entry] {
        var found: [Entry] = []
        for entry in entries where entry.key == key {
            found.append(entry)
        }
        return found
    }

    /// The entry's lines joined with a line feed.
    func text(of entry: Entry) -> String {
        var part: [String] = []
        var index: Int = entry.start
        while index < entry.end {
            part.append(lines[index])
            index += 1
        }
        return part.joined(separator: "\n")
    }

    /// The key of the entry just before this one, or nil for the first.
    func keyBefore(_ entry: Entry) -> String? {
        var previous: String? = nil
        for candidate in entries {
            if candidate.start == entry.start {
                return previous
            }
            previous = candidate.key
        }
        return previous
    }
}

/// Where an `editLine` op's key stands in some text.
nonisolated enum UndoEntryReading: Equatable {
    /// No such key at the top level (or no front matter at all).
    case absent
    /// Exactly one entry, with this text.
    case entry(String)
    /// The key more than once, or the page cannot be read: never a guess.
    case unreadable
}

/// The `editLine` op: reading, applying, and finding them in a change.
nonisolated enum UndoLineOps {

    // MARK: - Functions

    /// How an op's key reads in this text.
    static func reading(key: String, in text: String) -> UndoEntryReading {
        guard let layout = UndoFrontMatter.layout(of: text) else {
            if PageVisibilityReader.pageTextOpensAFence(text) {
                return .unreadable
            }
            return .absent
        }
        let found: [UndoFrontMatter.Entry] = layout.entries(forKey: key)
        if found.isEmpty {
            return .absent
        }
        if found.count > 1 {
            return .unreadable
        }
        return .entry(layout.text(of: found[0]))
    }

    /// Whether a reading is what an entry text (nil: absent) says.
    static func reading(_ reading: UndoEntryReading, matches expected: String?) -> Bool {
        switch reading {
        case .absent:
            return expected == nil
        case .entry(let text):
            guard let expected else {
                return false
            }
            return UndoText.same(text, expected)
        case .unreadable:
            return false
        }
    }

    /// The text with the op's key moved from `from` to `to` (each nil for
    /// absent), or nil when the text does not read `from`.
    static func moving(_ op: UndoOp, from: String?, to: String?, in text: String) -> String? {
        guard let key = op.key else {
            return nil
        }
        let current: UndoEntryReading = reading(key: key, in: text)
        if !reading(current, matches: from) {
            return nil
        }
        if UndoText.same(from, to) {
            return text
        }
        guard let layout = UndoFrontMatter.layout(of: text) else {
            // No block: only a step that made one can put an entry here.
            guard let to, op.createdTheBlock == true else {
                return nil
            }
            return "---\n" + to + "\n---\n" + text
        }
        var lines: [String] = layout.lines
        let found: [UndoFrontMatter.Entry] = layout.entries(forKey: key)
        if let entry = found.first {
            if let to {
                lines.replaceSubrange(entry.start..<entry.end, with: to.components(separatedBy: "\n"))
                return lines.joined(separator: "\n")
            }
            lines.removeSubrange(entry.start..<entry.end)
            let wasTheOnlyEntry: Bool = layout.entries.count == 1
            let blockIsNowEmpty: Bool = wasTheOnlyEntry && layout.closeIndex - layout.openIndex - 1 == entry.end - entry.start
            if op.createdTheBlock == true && blockIsNowEmpty && layout.openIndex == 0 {
                // Both fences go, and the line feed after the closing one.
                lines.removeSubrange(0..<2)
            }
            return lines.joined(separator: "\n")
        }
        guard let to else {
            return text
        }
        var insertAt: Int = layout.openIndex + 1
        if let afterKey = op.afterKey {
            let anchors: [UndoFrontMatter.Entry] = layout.entries(forKey: afterKey)
            if anchors.count == 1 {
                insertAt = anchors[0].end
            }
        }
        lines.insert(contentsOf: to.components(separatedBy: "\n"), at: insertAt)
        return lines.joined(separator: "\n")
    }

    /// The `editLine` ops that turn `before` into `after`, or nil when the
    /// change is not only front-matter entries or the ops do not reproduce
    /// it exactly in both directions.
    static func ops(path: String, before: String, after: String) -> [UndoOp]? {
        if UndoText.same(before, after) {
            return []
        }
        let afterLayout: UndoFrontMatter? = UndoFrontMatter.layout(of: after)
        guard let afterLayout else {
            return nil
        }
        let beforeLayout: UndoFrontMatter? = UndoFrontMatter.layout(of: before)
        var result: [UndoOp] = []

        guard let beforeLayout else {
            // The step gave the page its front matter: one entry, made whole.
            if afterLayout.entries.count != 1 {
                return nil
            }
            let entry: UndoFrontMatter.Entry = afterLayout.entries[0]
            result.append(UndoOp.editLine(
                path: path, key: entry.key, before: nil,
                after: afterLayout.text(of: entry), afterKey: nil, createdTheBlock: true
            ))
            return verified(result, before: before, after: after)
        }

        var seenKeys: Set<String> = []
        for entry in afterLayout.entries {
            if seenKeys.contains(entry.key) {
                return nil
            }
            seenKeys.insert(entry.key)
            let inBefore: [UndoFrontMatter.Entry] = beforeLayout.entries(forKey: entry.key)
            if inBefore.count > 1 {
                return nil
            }
            let afterText: String = afterLayout.text(of: entry)
            var beforeText: String? = nil
            if let found = inBefore.first {
                beforeText = beforeLayout.text(of: found)
            }
            if UndoText.same(beforeText, afterText) {
                continue
            }
            result.append(UndoOp.editLine(
                path: path, key: entry.key, before: beforeText, after: afterText,
                afterKey: afterLayout.keyBefore(entry), createdTheBlock: false
            ))
        }
        for entry in beforeLayout.entries where !seenKeys.contains(entry.key) {
            if beforeLayout.entries(forKey: entry.key).count > 1 {
                return nil
            }
            seenKeys.insert(entry.key)
            result.append(UndoOp.editLine(
                path: path, key: entry.key, before: beforeLayout.text(of: entry), after: nil,
                afterKey: beforeLayout.keyBefore(entry), createdTheBlock: false
            ))
        }
        if result.isEmpty {
            return nil
        }
        return verified(result, before: before, after: after)
    }

    /// The ops, if applying them forward to `before` gives `after` and
    /// backward to `after` gives `before`, byte for byte.
    static func verified(_ ops: [UndoOp], before: String, after: String) -> [UndoOp]? {
        var forward: String = before
        for op in ops {
            guard let moved = moving(op, from: op.before, to: op.after, in: forward) else {
                return nil
            }
            forward = moved
        }
        if !UndoText.same(forward, after) {
            return nil
        }
        var backward: String = after
        var index: Int = ops.count - 1
        while index >= 0 {
            let op: UndoOp = ops[index]
            guard let moved = moving(op, from: op.after, to: op.before, in: backward) else {
                return nil
            }
            backward = moved
            index -= 1
        }
        if !UndoText.same(backward, before) {
            return nil
        }
        return ops
    }
}

/// The places a test or the harness stops a step, to prove what recovery
/// does with a process that dies there. Nil in the app: reaching a point
/// costs one check.
nonisolated enum UndoKillPoint: Equatable, Sendable {
    case afterBegin
    /// An undo or redo has checked its ops and has written nothing yet: a
    /// contract case begins another process's step here, to prove a
    /// clearing takes a step in flight (`undo.rule.clearing`).
    case afterTheCheck
    case beforeSwap(Int)
    case beforeApplied
    case afterUndoing
    case beforeUndone
    case afterRedoing
    case beforeRedone
    /// A renamed course's built site is on its way with its folder: the
    /// course's link names the site's new place and the site is not there
    /// yet (#1158).
    case whileTheBuiltSiteMoves
    /// A renamed course's built site has gone with its folder, and the step
    /// is not closed yet (#1158).
    case afterTheBuiltSiteMoved
    /// A swap that took a folder out has renamed it to its `-gone` name
    /// and has not finished deleting it.
    case whileDeletingAFolder
    /// Recovery has tidied what a dead process left (a folder put back or
    /// kept under a visible name) and has written nothing to the list yet.
    case afterRecoveryTidied
    /// An undo or redo of a folder held by a zip (#899 u7-2) has unzipped
    /// it beside its place and has not renamed it in.
    case afterTheUnzip
    /// A swap has made every rename of its targets and has not yet tidied
    /// what it set aside (#899 u7-7a): a replacement pair's folder taken out
    /// is still beside the place the other folder now fills.
    case afterTheLastSwap
    /// A hand-over of the no-folder list (#899 M5) has appended its steps
    /// to the working folder's list and has not cleared the no-folder list.
    case afterTheHandOverAppended
    /// A change made outside Undo (#1070) has ended, and the folder of its
    /// list has not gone yet.
    case beforeAnOutsideUndoListGoes
    /// That folder is being taken away, and this many of its parts have
    /// gone.
    case whileAnOutsideUndoListGoes(Int)
}

nonisolated enum UndoKillPoints {

    // MARK: - Stored properties

    /// Answers true to stop the work at a point, exactly as a process that
    /// died there would stop: no reversal, no tidying, no journal event. A
    /// harness may instead end its own process there with `SIGKILL`. Set
    /// only by tests and the harness.
    static let hookSeam: UndoSeam<(@Sendable (UndoKillPoint) -> Bool)?> = UndoSeam(nil)

    /// Answers true to make the swap at this index fail as a file another
    /// program holds would (Windows' fact 5): the swaps already made are
    /// reversed and the file is named.
    static let fileInUseAtSwapSeam: UndoSeam<(@Sendable (Int) -> Bool)?> = UndoSeam(nil)

    /// Answers true to make the staging write at this index fail as a full
    /// disk does: the staged file is CREATED, then writing into it fails
    /// (measured by the Fable sweep of U1 on a 3 MB disk image: the file is
    /// left at 0 bytes). Set only by tests.
    static let stagingWriteFailsAtSeam: UndoSeam<(@Sendable (Int) -> Bool)?> = UndoSeam(nil)

    /// Answers true to make a read of the list fail as a failing disk or a
    /// network home that drops mid-read does (`UndoFileReads`). Set only by
    /// tests.
    static let readOfTheListFailsSeam: UndoSeam<(@Sendable () -> Bool)?> = UndoSeam(nil)

    /// Answers true to make making the list's lines durable fail, as a disk
    /// that refuses both `F_FULLFSYNC` and `fsync` does
    /// (`UndoJournalWriter.sync`): the lines already appended stay written.
    /// Set only by tests.
    static let syncFailsSeam: UndoSeam<(@Sendable () -> Bool)?> = UndoSeam(nil)

    /// Called as a line of the list is about to be written, its file open: a
    /// test fills the list's own small disk there (#595). Set only by tests.
    static let asALineIsWrittenSeam: UndoSeam<(@Sendable () -> Void)?> = UndoSeam(nil)

    /// Answers true to make opening this file of the list (a segment, a
    /// blob, or a working folder's identifier file) fail as a failing disk,
    /// a permission or too many open files does (`UndoFileReads.openFile`):
    /// never as a file that is gone. Set only by tests.
    static let openFailsSeam: UndoSeam<(@Sendable (URL) -> Bool)?> = UndoSeam(nil)

    /// Answers an error number to make keeping the original at this index
    /// fail as the copy a volume without hard links falls back to does
    /// (`UndoSwap.keep`); nil lets it go ahead. Set only by tests.
    static let keepingTheOriginalFailsSeam: UndoSeam<(@Sendable (Int) -> Int32?)?> = UndoSeam(nil)

    /// Called with a file's index and the name its original is about to be
    /// kept under, after that name was found free and before the original
    /// is kept there: a test puts a file at that name, as another Mac
    /// syncing the folder could in that instant (the first review of U3c,
    /// LOW 4). Set only by tests.
    static let beforeKeepingTheOriginalSeam: UndoSeam<(@Sendable (Int, URL) -> Void)?> = UndoSeam(nil)

    /// Called with a file's index and place just after its original is kept
    /// and before the new content is renamed in: a test edits the file IN
    /// PLACE there, as another program racing the swap would. Set only by
    /// tests.
    static let beforeTheRenameSeam: UndoSeam<(@Sendable (Int, URL) -> Void)?> = UndoSeam(nil)

    /// Told the two paths of each rename that never replaces, just before
    /// it: an error number makes it answer that, as a drive without such a
    /// rename does (`ENOTSUP`, `EINVAL`), nil lets it go ahead (#1124). A
    /// test may change the disk here, as another program could in that
    /// instant. Set only by tests.
    static let exclusiveRenameFailsSeam: UndoSeam<(@Sendable (String, String) -> Int32?)?> = UndoSeam(nil)

    /// Answers an error number to make making the folder at a path fail, as a
    /// full disk does (`ENOSPC`, `UndoPlacePath.makeFolders`); nil lets it be
    /// made. Set only by tests.
    static let makingAFolderFailsSeam: UndoSeam<(@Sendable (String) -> Int32?)?> = UndoSeam(nil)

    /// Answers an error number to make the look before a plain rename fail,
    /// as a drive failing in that instant does (`UndoPlacePath.lookAt`); nil
    /// lets it look. Set only by tests.
    static let lookBeforeARenameFailsSeam: UndoSeam<(@Sendable (String) -> Int32?)?> = UndoSeam(nil)

    /// Answers true to make putting a file back fail at this index while a
    /// swap is being reversed, as a file another program holds does on
    /// Windows. Set only by tests.
    static let putBackFailsAtSeam: UndoSeam<(@Sendable (Int) -> Bool)?> = UndoSeam(nil)

    /// Called with the list's folder once its segments are listed and
    /// before any of them is opened: a test takes a segment away there, as
    /// a sync service or a person could in that instant (#1004). Set only
    /// by tests.
    static let afterTheSegmentsAreListedSeam: UndoSeam<(@Sendable (URL) -> Void)?> = UndoSeam(nil)

    /// Answers an error number to make cloning this file into the list's
    /// content store refused, as another volume or a file system without
    /// clones refuses it (#899 U4c-5b): the file is then copied. Nil lets
    /// the clone go ahead. Set only by tests.
    static let cloneIntoTheStoreRefusedSeam: UndoSeam<(@Sendable (URL) -> Int32?)?> = UndoSeam(nil)

    /// Called with an identifier file's place once its bytes were read and
    /// found to hold no identifier, before anything else looks at the name:
    /// a test puts a good file there, as another process could in that
    /// instant (#1004). Set only by tests.
    static let afterAnIdentifierFileIsReadSeam: UndoSeam<(@Sendable (URL) -> Void)?> = UndoSeam(nil)

    /// Called with an identifier file's place after the last look that it
    /// is still the file read and before it is renamed aside (#1004). Set
    /// only by tests.
    static let beforeAnIdentifierFileIsSetAsideSeam: UndoSeam<(@Sendable (URL) -> Void)?> = UndoSeam(nil)

    /// Called with an identifier file's place just before a file set aside
    /// from it is put back: a test takes the name there, as a third process
    /// could (#1004). Set only by tests.
    static let beforeAnIdentifierFileIsPutBackSeam: UndoSeam<(@Sendable (URL) -> Void)?> = UndoSeam(nil)

    // MARK: - Computed properties

    /// `hookSeam`'s value, read and written under its lock.
    static var hook: (@Sendable (UndoKillPoint) -> Bool)? {
        get {
            return hookSeam.value
        }
        set {
            hookSeam.value = newValue
        }
    }

    /// `fileInUseAtSwapSeam`'s value, read and written under its lock.
    static var fileInUseAtSwap: (@Sendable (Int) -> Bool)? {
        get {
            return fileInUseAtSwapSeam.value
        }
        set {
            fileInUseAtSwapSeam.value = newValue
        }
    }

    /// `stagingWriteFailsAtSeam`'s value, read and written under its lock.
    static var stagingWriteFailsAt: (@Sendable (Int) -> Bool)? {
        get {
            return stagingWriteFailsAtSeam.value
        }
        set {
            stagingWriteFailsAtSeam.value = newValue
        }
    }

    /// `readOfTheListFailsSeam`'s value, read and written under its lock.
    static var readOfTheListFails: (@Sendable () -> Bool)? {
        get {
            return readOfTheListFailsSeam.value
        }
        set {
            readOfTheListFailsSeam.value = newValue
        }
    }

    /// `syncFailsSeam`'s value, read and written under its lock.
    static var syncFails: (@Sendable () -> Bool)? {
        get {
            return syncFailsSeam.value
        }
        set {
            syncFailsSeam.value = newValue
        }
    }

    /// `asALineIsWrittenSeam`'s value, read and written under its lock.
    static var asALineIsWritten: (@Sendable () -> Void)? {
        get {
            return asALineIsWrittenSeam.value
        }
        set {
            asALineIsWrittenSeam.value = newValue
        }
    }

    /// `openFailsSeam`'s value, read and written under its lock.
    static var openFails: (@Sendable (URL) -> Bool)? {
        get {
            return openFailsSeam.value
        }
        set {
            openFailsSeam.value = newValue
        }
    }

    /// `keepingTheOriginalFailsSeam`'s value, read and written under its lock.
    static var keepingTheOriginalFails: (@Sendable (Int) -> Int32?)? {
        get {
            return keepingTheOriginalFailsSeam.value
        }
        set {
            keepingTheOriginalFailsSeam.value = newValue
        }
    }

    /// `beforeKeepingTheOriginalSeam`'s value, read and written under its lock.
    static var beforeKeepingTheOriginal: (@Sendable (Int, URL) -> Void)? {
        get {
            return beforeKeepingTheOriginalSeam.value
        }
        set {
            beforeKeepingTheOriginalSeam.value = newValue
        }
    }

    /// `beforeTheRenameSeam`'s value, read and written under its lock.
    static var beforeTheRename: (@Sendable (Int, URL) -> Void)? {
        get {
            return beforeTheRenameSeam.value
        }
        set {
            beforeTheRenameSeam.value = newValue
        }
    }

    /// `exclusiveRenameFailsSeam`'s value, read and written under its lock.
    static var exclusiveRenameFails: (@Sendable (String, String) -> Int32?)? {
        get {
            return exclusiveRenameFailsSeam.value
        }
        set {
            exclusiveRenameFailsSeam.value = newValue
        }
    }

    /// `makingAFolderFailsSeam`'s value, read and written under its lock.
    static var makingAFolderFails: (@Sendable (String) -> Int32?)? {
        get {
            return makingAFolderFailsSeam.value
        }
        set {
            makingAFolderFailsSeam.value = newValue
        }
    }

    /// `lookBeforeARenameFailsSeam`'s value, read and written under its lock.
    static var lookBeforeARenameFails: (@Sendable (String) -> Int32?)? {
        get {
            return lookBeforeARenameFailsSeam.value
        }
        set {
            lookBeforeARenameFailsSeam.value = newValue
        }
    }

    /// `putBackFailsAtSeam`'s value, read and written under its lock.
    static var putBackFailsAt: (@Sendable (Int) -> Bool)? {
        get {
            return putBackFailsAtSeam.value
        }
        set {
            putBackFailsAtSeam.value = newValue
        }
    }

    /// `afterTheSegmentsAreListedSeam`'s value, read and written under its lock.
    static var afterTheSegmentsAreListed: (@Sendable (URL) -> Void)? {
        get {
            return afterTheSegmentsAreListedSeam.value
        }
        set {
            afterTheSegmentsAreListedSeam.value = newValue
        }
    }

    /// `cloneIntoTheStoreRefusedSeam`'s value, read and written under its lock.
    static var cloneIntoTheStoreRefused: (@Sendable (URL) -> Int32?)? {
        get {
            return cloneIntoTheStoreRefusedSeam.value
        }
        set {
            cloneIntoTheStoreRefusedSeam.value = newValue
        }
    }

    /// `afterAnIdentifierFileIsReadSeam`'s value, read and written under its lock.
    static var afterAnIdentifierFileIsRead: (@Sendable (URL) -> Void)? {
        get {
            return afterAnIdentifierFileIsReadSeam.value
        }
        set {
            afterAnIdentifierFileIsReadSeam.value = newValue
        }
    }

    /// `beforeAnIdentifierFileIsSetAsideSeam`'s value, read and written under its lock.
    static var beforeAnIdentifierFileIsSetAside: (@Sendable (URL) -> Void)? {
        get {
            return beforeAnIdentifierFileIsSetAsideSeam.value
        }
        set {
            beforeAnIdentifierFileIsSetAsideSeam.value = newValue
        }
    }

    /// `beforeAnIdentifierFileIsPutBackSeam`'s value, read and written under its lock.
    static var beforeAnIdentifierFileIsPutBack: (@Sendable (URL) -> Void)? {
        get {
            return beforeAnIdentifierFileIsPutBackSeam.value
        }
        set {
            beforeAnIdentifierFileIsPutBackSeam.value = newValue
        }
    }

    // MARK: - Functions

    static func stopsHere(_ point: UndoKillPoint) -> Bool {
        guard let hook else {
            return false
        }
        return hook(point)
    }
}

/// What became of a change the list could not record, as the
/// `undo could not record a step` line says it: written only once that is
/// known, never before the write that can still refuse (the U3 sweep,
/// finding 2).
nonisolated enum UndoUnrecordedChange: Equatable, Sendable {
    /// Refused before anything changed.
    case nothingWasChanged
    /// Refused part way: some files hold the new content, what each held
    /// before kept beside it.
    case stoppedPartWay
    /// Made and recorded, but its closing line could not be written now;
    /// it is written at this process's next lock.
    case madeButNotClosed
}

/// How the list reaches the activity trail. The core leaves it empty so it
/// compiles on its own; the app sets it (`UndoTrail.install()`).
nonisolated enum UndoTrailHook {

    // MARK: - Stored properties

    /// A step could not be written down: the action's key, the course and
    /// section, what became of the change, and a word for why. Never page
    /// text.
    static let couldNotRecordLineSeam: UndoSeam<(@Sendable (_ action: String, _ course: String, _ section: Int?, _ change: UndoUnrecordedChange, _ why: String) -> Void)?> = UndoSeam(nil)

    /// Recovery or a failed swap put files back: the course and section,
    /// what it ended, and how many files.
    static let rolledBackLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ files: Int) -> Void)?> = UndoSeam(nil)

    /// Recovery found a step half applied with a file changed by hand in the
    /// way: the course and section, what it ended, how many files were put
    /// back and how many were in the way. The list was cleared.
    static let interruptedLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ putBack: Int, _ inTheWay: Int) -> Void)?> = UndoSeam(nil)

    /// Recovery could not put back a step left part way, because content it
    /// needs is gone from the list and no kept original beside its page
    /// matches: the course and section, what it ended, how many files were
    /// left part way, and the hidden name of every kept original still
    /// beside its page (never removed: the only copy of what it held). The
    /// list was cleared.
    static let couldNotPutBackLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ leftPartWay: Int, _ keptOriginals: [String]) -> Void)?> = UndoSeam(nil)

    /// Recovery settled a step left part way (made, nothing taken effect, or
    /// put back) and kept beside a page a kept original that the list does
    /// not hold, such as an edit another program made as the swap went in:
    /// the course and section, what it ended, and each kept original's
    /// hidden name. Never removed: the only copy of what it holds.
    /// `noLongerInTheList` names those whose bytes are exactly what the list
    /// recorded for the page, kept because the list no longer holds that
    /// content (its blob gone, or the list would not take it); every other
    /// one differs from what the list recorded (the first review of U3c,
    /// LOW 2).
    static let keptAnOriginalLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ keptOriginals: [String], _ noLongerInTheList: [String]) -> Void)?> = UndoSeam(nil)

    /// An Undo (`isUndo`) or a Redo put a page back from its kept original
    /// and the list would not take all it needs for the step: the course
    /// and section, the hidden name what each page held a moment before is
    /// kept under beside it (`keptOriginals`, the first review of U3c,
    /// MEDIUM), and the hidden name of each kept original it put back whose
    /// bytes the list would not take, which stays beside its page
    /// (`keptOfWhatItHoldsNow`, the second review's MEDIUM). The step stays
    /// on the list with both directions offered: the next Undo or Redo of it
    /// uses those files (Russell's ruling of 2026-11-20, night). Every kept
    /// file is given by its path in the working folder (its page's folder
    /// plus its hidden name), and `putBackFromAKeptOriginal` names pages by
    /// their paths, so two pages with the same name in two folders are told
    /// apart (the part-two review of U4b, LOW 4). `pagesOfTheStep` is every
    /// page the step changes, by path, so a named page that shares its file
    /// name with any of them is named by its path (U4b2-4 review 1, LOW 1).
    static let keptWhatItReplacedLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ isUndo: Bool, _ keptOriginals: [String], _ keptOfWhatItHoldsNow: [String], _ putBackFromAKeptOriginal: [String], _ pagesOfTheStep: [String]) -> Void)?> = UndoSeam(nil)

    /// An Undo (`isUndo`) or a Redo was refused because the newest step is
    /// a gone process's that recovery has just tried and left: the course
    /// and section, and the refusal, which names the file. The list is kept.
    static let leftNewestLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ isUndo: Bool, _ refusal: UndoRefusal) -> Void)?> = UndoSeam(nil)

    /// Recovery found a teacher's folder set aside by a dead process and is
    /// about to put it back in its place though it changed while aside
    /// (with what changed; `keptAs` nil), or to keep it under the visible
    /// name `keptAs` beside its place because something else now holds
    /// that place. The course and section, its place, its hidden name.
    static let foundAFolderSetAsideLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ place: String, _ hiddenName: String, _ keptAs: String?, _ changes: String) -> Void)?> = UndoSeam(nil)

    /// U4b3 kept-original-named: recovery is about to keep a page a step
    /// that stopped removed or moved away, found only in its hidden kept
    /// original, under the visible name `keptAs` beside its place, because
    /// something else now holds that place. The course and section, the
    /// place and the visible name, both inside the working folder.
    static let keptAPageLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ place: String, _ keptAs: String) -> Void)?> = UndoSeam(nil)

    /// #899, ahead of U5: a restore replacing a course closed a step left
    /// in flight there (`UndoRestoreSetAside`), so recovery never judges the
    /// restored files against it. The course and section, which work had
    /// stopped, how many files the step names, and whether the list could
    /// be reached at all (`closed` false: nothing was closed).
    /// `reason` is the line's own: a later change of the same files sets them
    /// aside too (#1068, `UndoLaterChange`).
    static let setAsideByARestoreLineSeam: UndoSeam<(@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ files: Int, _ stillJudged: Int, _ closed: Bool, _ reason: String) -> Void)?> = UndoSeam(nil)

    /// `course restore kept files` for an Undo or Redo of a restore (#899
    /// u7-5b, the review of u7-5a, L1): what it kept in Backups, a path
    /// inside the working folder, and whether because no archive held it.
    static let restoreKeptFilesLineSeam: UndoSeam<(@Sendable (_ course: String, _ keptAt: String, _ noArchive: Bool) -> Void)?> = UndoSeam(nil)

    /// `course restore stopped part way` for an Undo or Redo of a restore,
    /// or its settle at the next reading: where the copy was kept.
    static let restoreStoppedPartWayLineSeam: UndoSeam<(@Sendable (_ course: String, _ keptAt: String, _ atTheNextReading: Bool) -> Void)?> = UndoSeam(nil)

    // MARK: - Computed properties

    /// `couldNotRecordLineSeam`'s value, read and written under its lock.
    static var couldNotRecordLine: (@Sendable (_ action: String, _ course: String, _ section: Int?, _ change: UndoUnrecordedChange, _ why: String) -> Void)? {
        get {
            return couldNotRecordLineSeam.value
        }
        set {
            couldNotRecordLineSeam.value = newValue
        }
    }

    /// `rolledBackLineSeam`'s value, read and written under its lock.
    static var rolledBackLine: (@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ files: Int) -> Void)? {
        get {
            return rolledBackLineSeam.value
        }
        set {
            rolledBackLineSeam.value = newValue
        }
    }

    /// `interruptedLineSeam`'s value, read and written under its lock.
    static var interruptedLine: (@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ putBack: Int, _ inTheWay: Int) -> Void)? {
        get {
            return interruptedLineSeam.value
        }
        set {
            interruptedLineSeam.value = newValue
        }
    }

    /// `couldNotPutBackLineSeam`'s value, read and written under its lock.
    static var couldNotPutBackLine: (@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ leftPartWay: Int, _ keptOriginals: [String]) -> Void)? {
        get {
            return couldNotPutBackLineSeam.value
        }
        set {
            couldNotPutBackLineSeam.value = newValue
        }
    }

    /// `keptAnOriginalLineSeam`'s value, read and written under its lock.
    static var keptAnOriginalLine: (@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ keptOriginals: [String], _ noLongerInTheList: [String]) -> Void)? {
        get {
            return keptAnOriginalLineSeam.value
        }
        set {
            keptAnOriginalLineSeam.value = newValue
        }
    }

    /// `keptWhatItReplacedLineSeam`'s value, read and written under its lock.
    static var keptWhatItReplacedLine: (@Sendable (_ course: String, _ section: Int?, _ isUndo: Bool, _ keptOriginals: [String], _ keptOfWhatItHoldsNow: [String], _ putBackFromAKeptOriginal: [String], _ pagesOfTheStep: [String]) -> Void)? {
        get {
            return keptWhatItReplacedLineSeam.value
        }
        set {
            keptWhatItReplacedLineSeam.value = newValue
        }
    }

    /// `leftNewestLineSeam`'s value, read and written under its lock.
    static var leftNewestLine: (@Sendable (_ course: String, _ section: Int?, _ isUndo: Bool, _ refusal: UndoRefusal) -> Void)? {
        get {
            return leftNewestLineSeam.value
        }
        set {
            leftNewestLineSeam.value = newValue
        }
    }

    /// `foundAFolderSetAsideLineSeam`'s value, read and written under its lock.
    static var foundAFolderSetAsideLine: (@Sendable (_ course: String, _ section: Int?, _ place: String, _ hiddenName: String, _ keptAs: String?, _ changes: String) -> Void)? {
        get {
            return foundAFolderSetAsideLineSeam.value
        }
        set {
            foundAFolderSetAsideLineSeam.value = newValue
        }
    }

    /// `keptAPageLineSeam`'s value, read and written under its lock.
    static var keptAPageLine: (@Sendable (_ course: String, _ section: Int?, _ place: String, _ keptAs: String) -> Void)? {
        get {
            return keptAPageLineSeam.value
        }
        set {
            keptAPageLineSeam.value = newValue
        }
    }

    /// `setAsideByARestoreLineSeam`'s value, read and written under its lock.
    static var setAsideByARestoreLine: (@Sendable (_ course: String, _ section: Int?, _ phase: UndoPhase, _ files: Int, _ stillJudged: Int, _ closed: Bool, _ reason: String) -> Void)? {
        get {
            return setAsideByARestoreLineSeam.value
        }
        set {
            setAsideByARestoreLineSeam.value = newValue
        }
    }

    /// `restoreKeptFilesLineSeam`'s value, read and written under its lock.
    static var restoreKeptFilesLine: (@Sendable (_ course: String, _ keptAt: String, _ noArchive: Bool) -> Void)? {
        get {
            return restoreKeptFilesLineSeam.value
        }
        set {
            restoreKeptFilesLineSeam.value = newValue
        }
    }

    /// `restoreStoppedPartWayLineSeam`'s value, read and written under its lock.
    static var restoreStoppedPartWayLine: (@Sendable (_ course: String, _ keptAt: String, _ atTheNextReading: Bool) -> Void)? {
        get {
            return restoreStoppedPartWayLineSeam.value
        }
        set {
            restoreStoppedPartWayLineSeam.value = newValue
        }
    }

    // MARK: - Functions

    static func couldNotRecord(draft: UndoStepDraft, change: UndoUnrecordedChange, problem: Error) {
        couldNotRecordLine?(draft.action.key, draft.course, draft.section, change, UndoTrailHook.word(for: problem))
    }

    /// The closing line of a step could not be written: a step that took
    /// effect was made (its closing is written at the next lock); one that
    /// failed changed nothing.
    static func couldNotFinish(seq: Int, event: UndoEventKind, problem: Error) {
        let change: UndoUnrecordedChange = event == .failed ? .nothingWasChanged : .madeButNotClosed
        couldNotRecordLine?("step \(seq)", "", nil, change, UndoTrailHook.word(for: problem))
    }

    /// Whether a step could not begin because the list's lock is held by
    /// another change still being made (#899 u7-22): nothing was written.
    static func listWasHeldByAnotherChange(_ error: Error) -> Bool {
        guard let journalError = error as? UndoJournalError else {
            return false
        }
        if case .lockBusy = journalError {
            return true
        }
        return false
    }

    /// A word for a problem, never its description (which can carry a path).
    static func word(for problem: Error) -> String {
        if let journalError = problem as? UndoJournalError {
            switch journalError {
            case .lockBusy:
                return "the list was busy"
            case .couldNotOpenTheLock, .couldNotStartASegment, .couldNotStoreContent:
                return "the list could not be written"
            case .couldNotSync:
                return "the list could not be saved to the disk"
            case .couldNotRead:
                return "the list could not be read"
            case .couldNotEncode:
                return "the step could not be written as a line"
            case .notTheNewestStep:
                return "the list had moved on"
            case .identifierBeingMade:
                return "the working folder's identifier was being made"
            case .namesTwoWorkingFolders:
                return "the change named a place outside its working folder"
            case .theListIsGone:
                return "the list was gone"
            }
        }
        return "the list could not be written"
    }
}

/// A step belongs to ONE working folder (#899 M1, DESIGN section 5): every
/// path it names is inside that folder, relative to the folder that holds
/// `courses/`, so the step is on that folder's list alone. A path that
/// starts at the top of the disk or climbs out with `..` would name a
/// second folder; the draft is refused before anything is written.
/// `external` targets and the Trash's `resultingPath` are outside every
/// working folder by design and are not read here.
nonisolated enum UndoOneWorkingFolder {

    // MARK: - Functions

    static func namesOnlyPathsInside(ops: [UndoOp], paths: [String]) -> Bool {
        var named: [String] = paths
        for op in ops {
            if let path = op.path {
                named.append(path)
            }
            if let from = op.from {
                named.append(from)
            }
            if let to = op.to {
                named.append(to)
            }
        }
        for path in named {
            if !isInsideTheFolder(path) {
                return false
            }
        }
        return true
    }

    static func isInsideTheFolder(_ path: String) -> Bool {
        if path.hasPrefix("/") || path.hasPrefix("~") {
            return false
        }
        let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
        for part in parts where part == ".." {
            return false
        }
        return true
    }
}
