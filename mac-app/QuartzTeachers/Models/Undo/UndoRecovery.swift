import Foundation
import Synchronization

/// Settles steps whose process died part way (plan 2.4; `undo.rule.recovery`).
///
/// Run inside the lock before every new step, undo and redo. For each
/// unfinished event whose process is gone, it reads where each FILE the step
/// changed stands, by its content, never its times:
///
/// - every file where the work started: nothing took effect, `failed` (an
///   undo or redo ends, and the step is back where it stood);
/// - every file where the work was going: completed (`applied`, `undone`,
///   `redone`);
/// - some of each: what took effect is put back, `rolledBack`, a trail line;
/// - any file neither (changed by hand since the process died): every file
///   that CAN be verified is put back where the work started, the step is
///   `interrupted` naming the files in the way by path, the whole list is
///   CLEARED (reason `interrupted`, as ruling 13 clears for a refused step)
///   and a trail line is written. The journal never says done or failed
///   for a step that is half applied (the core review's I1).
///
/// Recovery's own repair is made inside the lock: the one exception to
/// "never while a change is applied", so two processes cannot repair the
/// same step at once. It is rare (a crash) and bounded by the step's size.
///
/// Content a put-back needs that the list no longer holds is taken from the
/// step's own kept original beside the page (`-orig`) when its hash is the
/// one the journal recorded, and the step is rolled back (Russell's ruling
/// of 2026-11-20, 15:20). A put-back that still cannot be planned (no kept
/// original matches, or a file it must move is in the way) can never
/// succeed later either: the step is closed `interrupted` (reason
/// `couldNotPutBack`, naming the files left part way) and the list
/// cleared, and every kept original that differs from its page is left
/// beside it, the only copy of what it held, named on the trail. A swap
/// that is refused (a file another program holds, the everyday case on
/// Windows) is tried again on a bounded schedule (`UndoRefusedSwaps`): at
/// once at an Undo or a Redo, and on the ordinary path one minute after the
/// first refusal, doubling to an hour, so an ordinary action pays nothing
/// for it in between (the director's ruling 5 on U1's third round; measured
/// before, 187 to 255 ms on every action for a 300-page put-back). A step
/// whose working folder cannot be reached, or that
/// this version cannot read, is left as it is while it is on the list, and
/// Undo is not available while it is the newest (ruling 10); pruning closes
/// it once it is past the limits (`UndoPruning`), so nothing stays in flight
/// for ever (the director's ruling 4 on U1's second reviews: measured
/// before, 121 steps and none pruned behind one such step).
///
/// A step closed `interrupted` leaves nothing of the journal's in a course
/// but the kept originals that are the only copy of what a page held: its
/// staged files are removed when it is closed, and when its folder could
/// not be reached then, by the first recovery in each process that can reach
/// it (`tidyClosedSteps`; the director's ruling 6 on U1's third round).
nonisolated enum UndoRecovery {

    // MARK: - Stored properties

    /// Closed steps whose staged files this process has already looked for,
    /// by list and step number.
    private static let tidied: Mutex<Set<String>> = Mutex([])

    // MARK: - Functions

    /// `trySwapsNow`: an Undo or a Redo, where a put-back refused earlier is
    /// tried again at once; false on the ordinary path, where it waits for
    /// its turn on `UndoRefusedSwaps`' schedule.
    @discardableResult
    static func run(
        _ writer: UndoJournalWriter,
        trySwapsNow: Bool = true,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces = UndoAppPlaces(),
        leavingStepsThatRederive: Bool = true,
        settlingStepsLeftHere: Bool = false,
        settlingMovesGivenUpHere: Bool = false
    ) -> [UndoRecoveryResult] {
        writer.recoveredInThisHold = true
        var results: [UndoRecoveryResult] = []
        let now: Date = writer.journal.now()
        UndoLaterChange.setAsideWhatLaterStepsWrote(writer, resolveRoot: resolveRoot)
        // A folder held by a zip (#899 u7-2), unzipped beside its place by an
        // Undo or a Redo killed before its rename: the unzip folder goes,
        // the place is never touched. Never one a live process
        // is using (u7-11, C-L1 of the review of u7-8 to u7-10).
        // Steps whose course another settle of this process is putting right
        // at this moment (#1082): never judged by a half-moved course.
        var beingSettledElsewhere: [Int: String] = [:]
        for record in writer.fold.stepsOnTheList where record.isReadable {
            var holdsAZip: Bool = false
            for op in record.step.ops where op.heldBy != nil {
                holdsAZip = true
            }
            if holdsAZip, let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) {
                UndoHeldByZip.tidyWhatNoLiveProcessIsUsing(
                    record.step, root: root, processIsAlive: writer.journal.processIsAlive
                )
            }
            // A course whose contents a step replaced in place (#899
            // u7-5a): an unfinished restore of it is settled by
            // `RestoreSettle` before anything judges the step.
            // So is an arrival from Backups (u7-5c), whose one move a
            // settle may put back.
            let restoresACourse: Bool = UndoReplaceContents.holdsOne(record.step) || UndoRestoreBackupStep.isAnArrival(record.step)
            if restoresACourse, let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) {
                if let place = UndoReplaceContents.settleTheCourses(of: record.step, root: root, writer: writer) {
                    beingSettledElsewhere[record.step.seq] = place
                }
            }
        }
        for record in writer.fold.inFlight {
            guard let process = record.process else {
                continue
            }
            // A live process's step is its own to finish, except one this
            // very process left part way and is no longer making, which the
            // next opening of its working folder settles (`settlingStepsLeftHere`,
            // #899 u7-10b): "Plantoir puts it back the next time this
            // working folder is opened".
            if writer.journal.processIsAlive(process) {
                // An Undo or Redo of a deploy's folder this process gave up
                // on part way (#1111 part a2) is settled by the next Undo or
                // Redo too: "recovery runs before every Undo and Redo".
                let isAMove: Bool = record.phase == .undoing || record.phase == .redoing
                let settlingHere: Bool = settlingStepsLeftHere || (settlingMovesGivenUpHere && isAMove)
                let leftHere: Bool = settlingHere && UndoStepsLeftHere.holds(record.step.seq, in: writer.journal)
                if !leftHere {
                    continue
                }
            }
            // Left in flight for the next recovery, which finds the course
            // whole; an Undo or Redo asked for now is told to try again.
            if let place = beingSettledElsewhere[record.step.seq] {
                writer.leftByRecovery[record.step.seq] = .cannotTellNow(path: place)
                continue
            }
            // A step this version cannot read, or whose working folder
            // cannot be found, is left as it is (ruling 10); the trail says
            // so once per launch (#1083, Round 30).
            if !record.isReadable {
                UndoErrorsSaid.noteAStepLeft(record, in: writer.journal, step: "reading a change that stopped", about: nil)
                continue
            }
            guard let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) else {
                UndoErrorsSaid.noteAStepLeft(record, in: writer.journal, step: "finding the working folder", about: record.step.action?.key)
                continue
            }
            // A step that keeps a file true by a rule is held open until a
            // runner for its maintainer exists: never settled with its
            // re-derivation skipped (the hard review of U2b, MEDIUM 5).
            if !UndoMaintainers.canRun(record.step.ops) {
                continue
            }
            // A live step that keeps a file true by a rule is settled only by
            // a recovery that will re-derive what it settles
            // (`recoverAndRederive`); a recovery run inside another write's
            // lock, which drops its results, leaves it in flight for that
            // one (the second hard review of U2b, MEDIUM 1).
            if leavingStepsThatRederive && UndoRecovery.keepsAFileTrue(record.step) {
                continue
            }
            // A folder move given up on here is moved back to where it
            // started first, each file judged by its hash (#1111 part a3): a
            // page changed by hand since is never moved, and the settle below
            // closes the step as the contract says. One that will not go
            // back is left in flight, nothing settled, with the move's own
            // refusal; one whose teacher's old page is now only in the held
            // place is left in flight too, so the held place is kept.
            if UndoStepsLeftHere.holds(record.step.seq, in: writer.journal) {
                switch UndoFolderDeploy.putBackTheMovesGivenUp(of: record, root: root, mover: writer.journal.folderMover) {
                case .everyFileThatCanBeVerifiedIsBack:
                    break
                case .notPutBack(let folder):
                    writer.leftByRecovery[record.step.seq] = .couldNotWrite(path: folder)
                    continue
                case .oldPageOnlyHeld(let folder):
                    writer.leftByRecovery[record.step.seq] = .changedSince(firstPath: folder, others: 0)
                    continue
                }
            }
            let key: String = UndoRefusedSwaps.key(for: record, in: writer.journal)
            if !trySwapsNow && !UndoRefusedSwaps.isDue(key, now: now) {
                continue
            }
            // An Undo or Redo of a deploy's folder that a closed process
            // left part way (#1111 part b): judged file by file, never by
            // the folder's one state, so a part-moved folder is put back
            // where the move started and the settle records it rolled back
            // with one trail line (`undo.rule.recovery`). A live process's
            // step never reaches here (the lease check above).
            var foldersPutBack: Int = 0
            let isACutOffMove: Bool = record.phase == .undoing || record.phase == .redoing
            if isACutOffMove && !writer.journal.processIsAlive(process) && UndoFolderDeploy.movesAFolder(record.step) {
                let cutOff: UndoFolderDeploy.CutOffAnswer = UndoFolderDeploy.settleACutOffMove(
                    of: record, root: root, mover: writer.journal.folderMover
                )
                switch cutOff.answer {
                case .everyFileThatCanBeVerifiedIsBack:
                    foldersPutBack = cutOff.filesPutBack
                case .notPutBack(let folder):
                    writer.leftByRecovery[record.step.seq] = .couldNotWrite(path: folder)
                    continue
                case .oldPageOnlyHeld(let folder):
                    writer.leftByRecovery[record.step.seq] = .changedSince(firstPath: folder, others: 0)
                    continue
                }
            }
            var swapRefused: Bool = false
            var leftFor: UndoRefusal? = nil
            if let result = settle(
                record, root: root, writer: writer, places: places, foldersPutBack: foldersPutBack,
                swapRefused: &swapRefused, leftFor: &leftFor
            ) {
                UndoRefusedSwaps.forget(key)
                results.append(result)
            } else if swapRefused {
                UndoRefusedSwaps.noteARefusal(key, now: now)
                if let leftFor {
                    writer.leftByRecovery[record.step.seq] = leftFor
                }
            }
        }
        tidyClosedSteps(writer, resolveRoot: resolveRoot)
        return results
    }

    /// Recovery under the lock, then, with the lock released, the
    /// re-derivation of every step it settled (`UndoMaintainers`). The
    /// runner is awaited on its own actor, so the main actor is never
    /// blocked while the lock is held, and the lock never waits on it.
    ///
    /// Returns how many steps it settled (none left alone), so a reading
    /// that waited for it reads the folder again only when it settled
    /// something (#899 u7-10c).
    ///
    /// `whatIsLeft` is given what stopped each step it tried and had to
    /// leave, by its number, once the list was locked and read (#1070).
    @discardableResult
    @concurrent
    static func recoverAndRederive(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces = UndoAppPlaces(),
        settlingStepsLeftHere: Bool = false,
        whatIsLeft: LockedValue<[Int: UndoRefusal]?>? = nil
    ) async -> Int {
        var settled: [UndoRecoveryResult] = []
        do {
            settled = try journal.withLock { writer -> [UndoRecoveryResult] in
                let results: [UndoRecoveryResult] = UndoRecovery.run(
                    writer, resolveRoot: resolveRoot, places: places,
                    leavingStepsThatRederive: false, settlingStepsLeftHere: settlingStepsLeftHere
                )
                whatIsLeft?.value = writer.leftByRecovery
                if settlingStepsLeftHere {
                    UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                }
                return results
            }
        } catch {
            // A change made outside Undo, settled and removed by another
            // process meanwhile (#1070): nothing to do, and nothing to say.
            if case UndoJournalError.theListIsGone = error {
                return 0
            }
            // The list could not be locked or read: nothing was settled, and
            // the next opening tries again; the trail says so once per
            // launch (#1083, Round 30).
            var step: String = "reading the undo list"
            if let journalError = error as? UndoJournalError {
                switch journalError {
                case .lockBusy, .couldNotOpenTheLock:
                    step = "locking the undo list"
                default:
                    step = "reading the undo list"
                }
            }
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: UndoErrorsSaid.launchRecovery, step: step, about: nil,
                errorKind: ActivityTrail.errorKind(error), next: "It tries again at the next opening."
            )
            UndoErrorsSaid.noteOnce(key: journal.folderURL.standardizedFileURL.path + "#" + step, line: line)
            return 0
        }
        var settledCount: Int = 0
        for result in settled where result.outcome != .leftAlone {
            settledCount += 1
            await UndoMaintainers.rederive(stepNumbered: result.seq, in: journal, resolveRoot: resolveRoot)
        }
        return settledCount
    }

    /// Removes the staged files of every step closed `interrupted` that this
    /// process has not yet tidied and whose folder it can reach. Each is
    /// tidied once per process, a few folder listings for the rare step that
    /// was closed; one whose file could not be removed (held, or made
    /// immutable) is looked for again at the next lock. A kept original
    /// that differs from its page is kept: the step is
    /// closed, so nothing will put its page back from the list, whose
    /// content for it is pruned with it (the third review of U3a, LOW 1).
    static func tidyClosedSteps(
        _ writer: UndoJournalWriter,
        resolveRoot: (UndoWorkingFolder) -> URL?
    ) {
        for seq in writer.fold.orderedSeqs {
            guard let record = writer.fold.records[seq], record.phase == .interrupted else {
                continue
            }
            let key: String = writer.journal.folderURL.standardizedFileURL.path + "#" + String(seq)
            let done: Bool = tidied.withLock { (tidiedKeys: inout Set<String>) -> Bool in
                return tidiedKeys.contains(key)
            }
            if done {
                continue
            }
            guard let folder = record.step.workingFolder, let root = resolveRoot(folder) else {
                continue
            }
            // Closed `interrupted`: the step did not settle, so a kept
            // original that is the only copy of its page's earlier content
            // stays beside the page (the second review of U3a, MEDIUM b).
            // A page the step removed or moved away, kept only in its hidden
            // original because something else now holds its place, is kept
            // under a visible name beside it first (kept-original-named).
            let pagesNamed: Bool = UndoRecovery.keepPagesWhosePlaceIsTaken(of: record.step, root: root)
            if !tidyStagedFiles(of: record.step, root: root, keepingOnlyCopies: true) || !pagesNamed {
                // Something held or locked: looked for again at the next lock.
                continue
            }
            tidied.withLock { (tidiedKeys: inout Set<String>) -> Void in
                tidiedKeys.insert(key)
            }
        }
    }

    /// Every staged file a step's apply, undo, redo or recovery left beside
    /// the files it names. True when none is left. `keepingOnlyCopies`, for
    /// a step that did not settle: a kept original that differs from its
    /// page is left where it is (`UndoSwap.isACopyOfItsPlace`).
    @discardableResult
    static func tidyStagedFiles(
        of step: UndoStep, root: URL, keepingOnlyCopies: Bool = false, unlessTheListHoldsFrom journal: UndoJournal? = nil,
        keepingCopiesHolding notInTheList: Set<String> = []
    ) -> Bool {
        let urls: [URL] = UndoRecovery.placesStagedBeside(of: step, root: root)
        var listHolds: ((URL, URL) -> Bool)? = nil
        if let journal {
            listHolds = UndoRecovery.listHolds(step, root: root, from: journal)
        }
        var allGone: Bool = true
        for work in ["apply", "undo", "redo"] {
            if !UndoSwap.tidyLeftovers(
                label: "\(step.seq)-\(work)", beside: urls, asideListings: asideListings(of: step, root: root),
                onAside: { found in UndoRecovery.noteAnAsideFolder(found, of: step, root: root, journal: nil) },
                root: root, keepingOnlyCopies: keepingOnlyCopies,
                unlessTheListHolds: listHolds, keepingCopiesHolding: notInTheList
            ) {
                allGone = false
            }
        }
        return allGone
    }

    /// Whether a kept original's bytes are exactly what the list gives for
    /// its page, so it is not the only copy of what it holds: what the
    /// step's ops on that page come to, undone or redone, from what the page
    /// holds now (a whole file by its recorded hash, whose content the list
    /// must still hold; a line, a hunk or a member derived from the page).
    /// Never true for a kept original that holds anything else, such as an
    /// in-place edit that raced the swap into the original's inode (the
    /// third review of U3a, LOW 1: the old test only asked whether the
    /// step's blobs were there, and a key edit needs none).
    static func listHolds(_ step: UndoStep, root: URL, from journal: UndoJournal) -> (_ kept: URL, _ place: URL) -> Bool {
        return { keptURL, place in
            guard case .file(let kept) = UndoItem.read(at: keptURL) else {
                return false
            }
            let wanted: String = place.standardizedFileURL.path
            var opsOnThePlace: [UndoOp] = []
            let carriers: [String: UndoOp] = UndoCheck.carriers(in: step.ops)
            for op in step.ops where op.knownKind != .recompute && !op.isWhole {
                guard let path = op.path else {
                    continue
                }
                if UndoPlacePath.url(root: root, relative: path).standardizedFileURL.path == wanted {
                    opsOnThePlace.append(op)
                } else if let carrier = carriers[path], let from = carrier.from, let to = carrier.to {
                    // A carried page whose folder has moved back (U4b): the
                    // same op, judged at its old place.
                    let oldPlace: String = UndoOp.placeBeforeTheMove(path, from: from, to: to)
                    if UndoPlacePath.url(root: root, relative: oldPlace).standardizedFileURL.path == wanted {
                        var atTheOldPlace: UndoOp = op
                        atTheOldPlace.path = oldPlace
                        opsOnThePlace.append(atTheOldPlace)
                    }
                }
            }
            if opsOnThePlace.isEmpty {
                return false
            }
            for direction in [UndoDirection.backward, UndoDirection.forward] {
                let plan: UndoPlan = UndoCheck.plan(opsOnThePlace, direction: direction, root: root, journal: journal)
                guard case .ready(let targets, _, _) = plan else {
                    continue
                }
                for target in targets where target.url.standardizedFileURL.path == wanted && target.replacement == kept {
                    return true
                }
            }
            return false
        }
    }

    /// What a step's own swap kept beside a page as its original (`-orig`,
    /// any of the step's labels: its apply, undo, redo or a recovery's),
    /// answered for a page's path and the hash of the whole content wanted
    /// there only when a kept original's bytes hash to exactly that: the
    /// journal's record of what the page held (Russell's ruling of
    /// 2026-11-20, 15:20). Nil when none matches; a kept original that does
    /// not match is never used, and never removed for not matching.
    ///
    /// A kept original that is there and cannot be read just now (a cloud
    /// placeholder not downloaded, a permission) is told to `couldNotRead`
    /// with its page's path when none matches: it may be the one, so the
    /// caller answers "cannot tell now", never "no kept original matches"
    /// (the first review of U3c, LOW 5).
    static func keptOriginal(
        of step: UndoStep, root: URL, couldNotRead: ((_ path: String) -> Void)? = nil
    ) -> (_ path: String, _ sha: String) -> Data? {
        // A page inside a folder the step moves is looked for where the
        // page is now (`placeNow`): after an Undo its kept copies are under
        // the move's `from` (the part-two review's M1, second layer).
        let carriers: [String: UndoOp] = UndoCheck.carriers(in: step.ops)
        return { path, sha in
            var placePath: String = path
            if let carrier = carriers[path] {
                placePath = UndoRecovery.placeNow(of: path, carriedBy: carrier, root: root)
            }
            let place: URL = UndoPlacePath.url(root: root, relative: placePath)
            var unreadable: Bool = false
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: place) {
                let item: UndoItem = UndoItem.read(at: kept)
                if item == .unreadable {
                    unreadable = true
                    continue
                }
                guard case .file(let data) = item else {
                    continue
                }
                if UndoHash.sha256(of: data) == sha {
                    return data
                }
            }
            if unreadable {
                couldNotRead?(path)
            }
            return nil
        }
    }

    /// Writes back into the list what a put-back from kept originals takes
    /// and sets aside (the first review of U3c, MEDIUM): each kept original's
    /// bytes as the blob its hash names, and what the page holds now as the
    /// other direction's blob when it hashes to the recorded other hash, so
    /// the swap's tidy removes no only copy and the step's other direction
    /// can still be made. Inside the lock, before the swap. The pages whose
    /// other direction's content could not be made whole (the list would
    /// not take it, or the page does not hash to what was recorded): their
    /// outgoing bytes must be kept beside them, never tidied.
    ///
    /// A kept original whose own bytes the list will not take is never
    /// ignored (the second review of U3c, MEDIUM): once the page holds them
    /// it is a copy of its page, and the next move the other way would leave
    /// them in no file at all. Its hash is told back, and no tidy removes a
    /// kept original holding it (`keepingCopiesHolding`).
    static func storeWhatKeptOriginalsGive(_ uses: [UndoKeptOriginalUse], _ writer: UndoJournalWriter) -> UndoWhatTheListCouldNotTake {
        var notWhole: [String] = []
        var keptNotStored: Set<String> = []
        for use in uses {
            if (try? writer.writeBlob(use.kept)) == nil {
                keptNotStored.insert(UndoHash.sha256(of: use.kept))
            }
            guard let otherSha = use.otherSha else {
                // The other direction wants no file there: nothing to keep.
                continue
            }
            if writer.journal.readBlob(sha: otherSha) != nil {
                continue
            }
            var stored: Bool = false
            if case .file(let outgoing) = use.outgoing, UndoHash.sha256(of: outgoing) == otherSha {
                stored = (try? writer.writeBlob(outgoing)) != nil
            }
            if !stored && !notWhole.contains(use.path) {
                notWhole.append(use.path)
            }
        }
        return UndoWhatTheListCouldNotTake(outgoingOf: notWhole, keptOriginalsHolding: keptNotStored)
    }

    /// What an Undo or a Redo's swap is about to take off each page, into
    /// the list as a blob when the step's OTHER direction needs it and the
    /// list does not hold it (U3c review 3, LOW 3, fixed in U4a): a page
    /// whose content for the Redo (or the Undo) was gone from the list had
    /// its only copy deleted by the swap's tidy, and that Redo then came to
    /// `contentMissing`. By the line's first invariant an only copy is never
    /// deleted: the bytes go into the list, and when the list will not take
    /// them the page is named here, so the swap keeps them beside it
    /// (`keepingTheOriginalsOf`) and the other direction is made from that
    /// kept file, as a put-back from a kept original is. Inside the lock,
    /// before the swap.
    ///
    /// Bytes a kept original of the step already holds beside the page need
    /// nothing more: that file is the copy the other direction is made from
    /// (U3c's put-back keeps it, `keepingCopiesHolding`).
    static func storeWhatTheOtherDirectionNeeds(
        _ targets: [UndoSwapTarget], of step: UndoStep, direction: UndoDirection, root: URL, _ writer: UndoJournalWriter
    ) -> [String] {
        var notStored: [String] = []
        for target in targets {
            guard case .file = target.change, let outgoing = target.expected else {
                continue
            }
            let outgoingSha: String = UndoHash.sha256(of: outgoing)
            var needed: Bool = false
            for op in step.ops where op.knownKind == .writeFile && op.path == target.relativePath {
                let otherSha: String? = direction == .backward ? op.afterSha : op.beforeSha
                if otherSha == outgoingSha {
                    needed = true
                }
            }
            if !needed || writer.journal.readBlob(sha: outgoingSha) != nil {
                continue
            }
            var alreadyKept: Bool = false
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: UndoPlacePath.url(root: root, relative: target.relativePath)) {
                if case .file(let data) = UndoItem.read(at: kept), UndoHash.sha256(of: data) == outgoingSha {
                    alreadyKept = true
                }
            }
            if alreadyKept {
                continue
            }
            if (try? writer.writeBlob(outgoing)) == nil && !notStored.contains(target.relativePath) {
                notStored.append(target.relativePath)
            }
        }
        return notStored
    }

    /// Thins the kept originals of this step beside each of these pages to
    /// ONE per content (U3c review 3, LOW 1, fixed in U4a): with both
    /// contents gone and the list taking no new file, every Undo and Redo
    /// kept its outgoing bytes under a new name and nothing removed them, so
    /// the copies piled up, alternating between two contents. A kept copy
    /// whose bytes another kept copy of the same step and page holds too is
    /// superseded: no offer rests on it, since an offer rests on content,
    /// and that content stays beside the page. The copy this move just made
    /// (`newestLabel`) is the one kept for its content; otherwise the first
    /// by name. A copy that cannot be read is never removed, and nothing but
    /// this step's own kept copies is touched.
    static func removeSupersededKeptCopies(of step: UndoStep, root: URL, paths: [String], newestLabel: String) {
        for path in paths {
            let place: URL = UndoPlacePath.url(root: root, relative: path)
            var keptFor: [String: URL] = [:]
            var others: [(url: URL, sha: String)] = []
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: place) {
                guard case .file(let data) = UndoItem.read(at: kept) else {
                    continue
                }
                let sha: String = UndoHash.sha256(of: data)
                if UndoSwap.isStaged(UndoPlacePath.lastPart(of: kept.path), label: newestLabel), let earlier = keptFor[sha] {
                    others.append((url: earlier, sha: sha))
                    keptFor[sha] = kept
                    continue
                }
                if keptFor[sha] == nil {
                    keptFor[sha] = kept
                } else {
                    others.append((url: kept, sha: sha))
                }
            }
            for superseded in others where keptFor[superseded.sha] != superseded.url {
                _ = UndoSwap.removeStaged(superseded.url)
            }
        }
    }

    /// Every kept original (`-orig`, a file) of this step's beside one
    /// place, by name order.
    static func keptOriginalFiles(of step: UndoStep, beside place: URL) -> [URL] {
        // Named from the place's own String, so a kept name found here is
        // named with the bytes it has on disk (#899 U4d-0b).
        let placeName: String = UndoPlacePath.lastPart(of: place.path)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: UndoPlacePath.parent(of: place.path)) else {
            return []
        }
        let prefix: String = "." + placeName + UndoSwap.stagedMarker + "\(step.seq)-"
        var found: [URL] = []
        for name in names.sorted() where name.hasPrefix(prefix) && name.hasSuffix("-orig") {
            if UndoSwap.placeOfStagedName(name) != placeName {
                continue
            }
            let url: URL = UndoPlacePath.url(beside: place.path, named: name)
            if UndoSwap.isAFolderSetAside(url) {
                continue
            }
            found.append(url)
        }
        return found
    }

    /// Of these kept originals' hidden names, those whose bytes hash to what
    /// the journal recorded for their page (a `writeFile` op's before or
    /// after): kept because the list no longer holds that content, never
    /// because they differ from it (the first review of U3c, LOW 2).
    static func keptOriginalsOfWhatWasRecorded(_ names: [String], of step: UndoStep, root: URL) -> [String] {
        var recorded: [String] = []
        for op in step.ops where op.knownKind == .writeFile {
            guard let path = op.path else {
                continue
            }
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: UndoPlacePath.url(root: root, relative: path)) {
                let name: String = UndoPlacePath.lastPart(of: kept.path)
                if !names.contains(name) || recorded.contains(name) {
                    continue
                }
                guard case .file(let data) = UndoItem.read(at: kept) else {
                    continue
                }
                let sha: String = UndoHash.sha256(of: data)
                if sha == op.beforeSha || sha == op.afterSha {
                    recorded.append(name)
                }
            }
        }
        return recorded
    }

    /// The hidden name of every kept original of this step still beside the
    /// files it names, each once, in the order the step names its files.
    static func keptOriginalsLeft(of step: UndoStep, root: URL) -> [String] {
        var names: [String] = []
        for op in step.ops {
            for path in op.pathsNamed {
                for kept in UndoRecovery.keptOriginalFiles(of: step, beside: UndoPlacePath.url(root: root, relative: path)) {
                    if !names.contains(UndoPlacePath.lastPart(of: kept.path)) {
                        names.append(UndoPlacePath.lastPart(of: kept.path))
                    }
                }
            }
        }
        return names
    }

    /// The trail line for a teacher's folder found set aside, written
    /// before it is renamed (the intent first): being put back changed
    /// (what changed, counted against the step's record when the list
    /// still holds it), or kept under a visible name beside its place
    /// because something else holds that place (both named). A folder put
    /// back as recorded needs no line.
    static func noteAnAsideFolder(_ found: UndoAsideFolder, of step: UndoStep, root: URL, journal: UndoJournal?) {
        if found.putBack && found.matched {
            return
        }
        let place: String = UndoRecovery.insideTheFolder(found.place, root: root)
        var keptAs: String? = nil
        if let keptURL = found.keptAs {
            keptAs = UndoRecovery.insideTheFolder(keptURL, root: root)
        }
        var changes: String = ""
        if found.putBack {
            changes = UndoRecovery.whatChanged(at: found.foundAt, against: step, place: place, journal: journal)
        }
        UndoTrailHook.foundAFolderSetAsideLine?(step.course ?? "", step.section, place, found.hiddenName, keptAs, changes)
    }

    /// U4b3 kept-original-named: for a step that did not settle, every
    /// kept original (`-orig`, a file) of a place an op of the step leaves
    /// or fills whole (`UndoCheck.placeLeft`, `placeFilled`: a page removed
    /// or moved away going one way or the other) that is the only copy of
    /// what it holds while something else (a file, a folder or a link) now
    /// holds that place is renamed, exclusively and never over anything,
    /// to the first free visible name beside its place, `<name> (kept by
    /// Undo).md`, then `(kept by Undo) 2.md` and on (the folder's rule,
    /// Russell's ruling of 2026-11-19; the words before the extension, his
    /// ruling of 2026-11-26). The trail line naming the place and the
    /// visible name is written just before the rename (the intent first).
    /// A page the step edited in place is kept the same way once another
    /// program has changed it (`editedPageChangedSince`; Round 43 number 58).
    /// A kept original whose place is free, or one beside a page nobody
    /// changed, is left as it is. False when a place or a name cannot be read now: it
    /// stays hidden for a later try and nothing is said.
    @discardableResult
    static func keepPagesWhosePlaceIsTaken(of step: UndoStep, root: URL) -> Bool {
        var places: [String] = []
        for op in step.ops {
            for place in [UndoCheck.placeLeft(by: op), UndoCheck.placeFilled(by: op)] {
                if let place, !places.contains(place) {
                    places.append(place)
                }
            }
        }
        var allNamed: Bool = true
        for op in step.ops {
            guard let page = op.path, !places.contains(page) else {
                continue
            }
            switch UndoRecovery.editedPageChangedSince(op, page: page, root: root) {
            case .neither:
                places.append(page)
            case .cannotTell:
                allNamed = false
            case .before, .after:
                continue
            }
        }
        for place in places {
            let placeURL: URL = UndoPlacePath.url(root: root, relative: place)
            for kept in UndoRecovery.keptOriginalFiles(of: step, beside: placeURL) {
                // Only whether anything is there counts, so every item is read.
                let inItsPlace: UndoTreeReading = UndoTreeReading.read(at: placeURL, rule: .everyItem)
                if inItsPlace == .cannotRead {
                    allNamed = false
                    continue
                }
                if inItsPlace == .absent || UndoSwap.isACopyOfItsPlace(kept, place: placeURL) {
                    continue
                }
                let named: Bool = UndoSwap.renameToAVisibleName(kept, place: placeURL, isAPage: true, tellingFirst: { keptURL in
                    UndoTrailHook.keptAPageLine?(
                        step.course ?? "", step.section,
                        UndoRecovery.insideTheFolder(placeURL, root: root),
                        UndoRecovery.insideTheFolder(keptURL, root: root)
                    )
                })
                if !named {
                    allNamed = false
                }
            }
        }
        return allNamed
    }

    /// What a page an op edits in place holds now: `neither` when another
    /// program changed it since, so its kept original is the teacher's page
    /// as it was. `before` for anything that is not a page (a course's
    /// settings file is never given a visible second copy) and for a file
    /// kept true by a rule, which is written again and not put back.
    static func editedPageChangedSince(_ op: UndoOp, page: String, root: URL) -> UndoOpState {
        if op.knownKind == .recompute || (page as NSString).pathExtension.lowercased() != "md" {
            return .before
        }
        let item: UndoItem = UndoItem.read(at: UndoPlacePath.url(root: root, relative: page))
        if item == .absent {
            return .before
        }
        return UndoCheck.state(of: op, in: item)
    }

    /// A place's path inside the working folder, or its last name when it
    /// is not inside it.
    static func insideTheFolder(_ url: URL, root: URL) -> String {
        // From the place's own String, never through a URL (#899 U4d-0b).
        if let inside = UndoPlacePath.relative(of: url.path, under: root) {
            return inside
        }
        return UndoPlacePath.lastPart(of: url.path)
    }

    /// "1 file added, 2 changed" against the step's recorded listing, or
    /// "changed" when the list no longer holds it.
    static func whatChanged(at url: URL, against step: UndoStep, place: String, journal: UndoJournal?) -> String {
        var recordedSha: String? = nil
        for op in step.ops where op.path == place {
            recordedSha = op.listingSha
        }
        guard let journal, let recordedSha, let data = try? journal.blobContent(sha: recordedSha),
              let recorded = UndoTreeListing.parse(data),
              case .tree(let now, _) = UndoTreeReading.read(at: url, rule: UndoTreeListing.Rule.forPlace(place)) else {
            return "changed"
        }
        var before: [String: String] = [:]
        for file in recorded.files {
            before[file.path] = file.sha
        }
        var added: Int = 0
        var changed: Int = 0
        var seen: Set<String> = []
        for file in now.files {
            seen.insert(file.path)
            if let sha = before[file.path] {
                if sha != file.sha {
                    changed += 1
                }
            } else {
                added += 1
            }
        }
        var removed: Int = 0
        for (path, _) in before where !seen.contains(path) {
            removed += 1
        }
        var parts: [String] = []
        if added > 0 {
            parts.append(added == 1 ? "1 file added" : "\(added) files added")
        }
        if changed > 0 {
            parts.append(changed == 1 ? "1 changed" : "\(changed) changed")
        }
        if removed > 0 {
            parts.append(removed == 1 ? "1 removed" : "\(removed) removed")
        }
        return parts.isEmpty ? "changed" : parts.joined(separator: ", ")
    }

    /// u7-7a: a replacement pair stopped after its folder came in and before
    /// the folder taken out was deleted. When the place holds the folder
    /// the work was moving TO, by its rule, and the folder set aside under
    /// this work's `-orig` name lists as the one it was moving FROM, the
    /// swap had gone in: the folder aside is the one taken out, and it goes
    /// as a finished take-out's does (`removeAFolderTakenOut`, locked files
    /// included), never kept under a visible name beside a place that is
    /// whole. Both are judged as the swap judges them, with the list: a
    /// course's folder Obsidian opened after it was made still counts as
    /// made (`isStillToTakeOut`, the review of u7-7a, LOW 1). Anything else
    /// is left to the tidying, which puts a folder aside back into a free
    /// place.
    static func finishTheTakeOutOfAReplacementPair(
        of step: UndoStep, label: String, phase: UndoPhase, root: URL, journal: UndoJournal
    ) {
        let goingForward: Bool = phase == .begin || phase == .redoing
        for pair in UndoOp.replacementPairs(in: step.ops) {
            guard let path = pair.creation.path,
                  let outgoingSha = goingForward ? pair.removal.listingSha : pair.creation.listingSha else {
                continue
            }
            let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forPlace(path)
            let place: URL = UndoPlacePath.url(root: root, relative: path)
            let wanted: UndoOpState = goingForward ? .after : .before
            let now: UndoOpState = UndoCheck.replacementPairState(
                removal: pair.removal, creation: pair.creation, root: root, places: UndoAppPlaces(), journal: journal
            )
            if now != wanted {
                continue
            }
            let placeName: String = UndoPlacePath.lastPart(of: place.path)
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: UndoPlacePath.parent(of: place.path)) else {
                continue
            }
            for name in names where UndoSwap.isStaged(name, label: label) && name.hasSuffix("-orig") {
                let aside: URL = UndoPlacePath.url(beside: place.path, named: name)
                if UndoSwap.placeOfStagedName(name) != placeName || !UndoSwap.isAFolderSetAside(aside) {
                    continue
                }
                let made: UndoMadeTree? = UndoCheck.madeTree(listingSha: outgoingSha, journal: journal)
                if UndoCheck.isStillToTakeOut(at: aside, listingSha: outgoingSha, rule: rule, made: made) {
                    _ = UndoSwap.removeAFolderTakenOut(aside)
                }
            }
        }
    }

    /// Every tree op's folder of this step that a staged `-orig` name still
    /// holds beside it, by its place, with the hidden name.
    static func foldersKeptAside(of step: UndoStep, root: URL) -> [String: String] {
        var kept: [String: String] = [:]
        for op in step.ops where op.knownKind == .createTree || op.knownKind == .removeTree {
            guard let path = op.path else {
                continue
            }
            let place: URL = UndoPlacePath.url(root: root, relative: path)
            let placeName: String = UndoPlacePath.lastPart(of: place.path)
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: UndoPlacePath.parent(of: place.path)) else {
                continue
            }
            for name in names where name.hasPrefix("." + placeName + UndoSwap.stagedMarker + "\(step.seq)-") {
                if UndoSwap.placeOfStagedName(name) == placeName && UndoSwap.isAFolderSetAside(UndoPlacePath.url(beside: place.path, named: name)) {
                    kept[path] = name
                }
            }
        }
        return kept
    }

    /// The number of a step a dead process left in flight that keeps a file
    /// true by a rule, on this course (any course when none is given): the
    /// plain doors refuse while one waits, because only a recovery that
    /// re-derives may settle it (the third hard review of U2b, LOW 1).
    static func deadStepThatKeepsAFileTrue(_ writer: UndoJournalWriter, course: String?) -> Int? {
        for record in writer.fold.inFlight where UndoRecovery.keepsAFileTrue(record.step) {
            guard let process = record.process, !writer.journal.processIsAlive(process) else {
                continue
            }
            if let course, let stepCourse = record.step.course, course != stepCourse {
                continue
            }
            return record.step.seq
        }
        return nil
    }

    /// Whether a step holds a `recompute` op.
    static func keepsAFileTrue(_ step: UndoStep) -> Bool {
        for op in step.ops where op.knownKind == .recompute {
            return true
        }
        return false
    }

    /// The listing each tree op of a step recorded, by its folder's path:
    /// what a folder set aside must still be for recovery to put it back.
    static func asideListings(of step: UndoStep, root: URL) -> [String: UndoAsideListing] {
        var listings: [String: UndoAsideListing] = [:]
        for op in step.ops where op.knownKind == .createTree || op.knownKind == .removeTree {
            if let path = op.path, let listingSha = op.listingSha {
                listings[UndoPlacePath.url(root: root, relative: path).standardizedFileURL.path] = UndoAsideListing(
                    sha: listingSha, rule: UndoTreeListing.Rule.forPlace(path)
                )
            }
        }
        return listings
    }

    /// Where each file of a step stands: before, after or neither.
    ///
    /// A move, a tree or an external op is one place of its own, named by
    /// `placeName` and judged whole (`UndoCheck.wholeState`): a move by its
    /// pair, never by one side.
    ///
    /// U4b (opKinds.wholeOps' order): an edit a move of the step carries is
    /// read where its folder is now (`placeNow`), and the move is judged as
    /// if the step's edits inside it were taken back, without the step's own
    /// staged files and kept originals inside it (`carryingMoveState`), so a
    /// step killed between its move and its edits settles whole, by content.
    static func fileStates(
        of step: UndoStep,
        root: URL,
        places: UndoExternalPlaces = UndoAppPlaces(),
        journal: UndoJournal? = nil
    ) -> [(path: String, state: UndoOpState)] {
        var order: [String] = []
        var states: [String: UndoOpState] = [:]
        var items: [String: UndoItem] = [:]
        let carriers: [String: UndoOp] = UndoCheck.carriers(in: step.ops)
        var carryingMoves: [UndoOp] = []
        for (_, carrier) in carriers where !carryingMoves.contains(carrier) {
            carryingMoves.append(carrier)
        }
        for op in step.ops {
            // A course's contents replaced in place (#899 u7-5a): judged
            // whole, by the course's listing, after `RestoreSettle`.
            if op.knownKind == .replaceContents, let path = op.path {
                if states[path] == nil {
                    order.append(path)
                }
                states[path] = UndoReplaceContents.state(of: op, root: root)
                continue
            }
            if op.isWhole {
                let place: String = op.placeName
                if states[place] == nil {
                    order.append(place)
                }
                // u7-7a: a replacement pair is one place, judged as one.
                if let pair = UndoOp.replacementPair(holding: op, in: step.ops) {
                    states[place] = UndoCheck.replacementPairState(
                        removal: pair.removal, creation: pair.creation, root: root, places: places, journal: journal
                    )
                    continue
                }
                if carryingMoves.contains(op) {
                    states[place] = UndoRecovery.carryingMoveState(op, of: step, carriers: carriers, root: root, places: places, journal: journal)
                } else {
                    states[place] = UndoCheck.wholeState(of: op, root: root, places: places, journal: journal)
                }
                continue
            }
            guard let kind = op.knownKind, kind != .recompute, let path = op.path else {
                continue
            }
            if items[path] == nil {
                var readPath: String = path
                if let carrier = carriers[path] {
                    readPath = UndoRecovery.placeNow(of: path, carriedBy: carrier, root: root)
                }
                items[path] = UndoItem.read(at: UndoPlacePath.url(root: root, relative: readPath))
                order.append(path)
            }
            let state: UndoOpState = UndoCheck.state(of: op, in: items[path] ?? .absent)
            if let earlier = states[path] {
                if earlier == .cannotTell || state == .cannotTell {
                    states[path] = .cannotTell
                } else if earlier != state {
                    states[path] = .neither
                }
            } else {
                states[path] = state
            }
        }
        var result: [(path: String, state: UndoOpState)] = []
        for path in order {
            result.append((path: path, state: states[path] ?? .neither))
        }
        return result
    }

    /// Whether the folder (or file) a move carries edits with is at its old
    /// place now: nothing at `to` and something at `from`.
    static func isAtItsOldPlace(_ move: UndoOp, root: URL) -> Bool {
        guard let from = move.from, let to = move.to else {
            return false
        }
        let atTo: UndoItem = UndoItem.read(at: UndoPlacePath.url(root: root, relative: to))
        let atFrom: UndoItem = UndoItem.read(at: UndoPlacePath.url(root: root, relative: from))
        return atTo == .absent && atFrom != .absent
    }

    /// Where an edit named inside a move's new place is on the disk now:
    /// under the move's `from` while the folder is still (or again) there,
    /// otherwise where it is named (U4b).
    static func placeNow(of path: String, carriedBy move: UndoOp, root: URL) -> String {
        guard let from = move.from, let to = move.to, UndoRecovery.isAtItsOldPlace(move, root: root) else {
            return path
        }
        return UndoOp.placeBeforeTheMove(path, from: from, to: to)
    }

    /// A move that carries edits (U4b), judged on whichever side its folder
    /// is: each carried page as it is once the step's edits on it are taken
    /// back, and the step's own staged files and kept originals inside the
    /// folder left out, as the swap judges it (`ownFilesInside`). A carried
    /// page that is neither as the step left it nor as before is left as it
    /// is, so the move is then a change since too.
    static func carryingMoveState(
        _ move: UndoOp, of step: UndoStep, carriers: [String: UndoOp], root: URL,
        places: UndoExternalPlaces, journal: UndoJournal?
    ) -> UndoOpState {
        guard let from = move.from, let to = move.to else {
            return .neither
        }
        let atItsOldPlace: Bool = UndoRecovery.isAtItsOldPlace(move, root: root)
        let side: URL = UndoPlacePath.url(root: root, relative: atItsOldPlace ? from : to)
        var overriding: [String: UndoItem] = [:]
        let ownMarker: String = UndoSwap.stagedMarker + "\(step.seq)-"
        if let walker = FileManager.default.enumerator(atPath: side.path) {
            while let inside = walker.nextObject() as? String {
                if (inside as NSString).lastPathComponent.contains(ownMarker) {
                    overriding[inside] = .absent
                }
            }
        }
        var index: Int = step.ops.count - 1
        while index >= 0 {
            let edit: UndoOp = step.ops[index]
            index -= 1
            guard let path = edit.path, edit.isWhole == false, let carrier = carriers[path], carrier == move else {
                continue
            }
            guard let inside = UndoOp.partInside(to, of: path) else {
                continue
            }
            let place: URL = inside.isEmpty ? side : UndoPlacePath.url(root: side, relative: inside)
            let current: UndoItem = overriding[inside] ?? UndoItem.read(at: place)
            guard UndoCheck.state(of: edit, in: current) == .after, let journal else {
                continue
            }
            let takenBack: UndoItem? = (try? UndoCheck.moved(edit, from: current, direction: .backward, journal: journal)) ?? nil
            if let takenBack {
                overriding[inside] = takenBack
            }
        }
        if move.isCaseOnlyMove {
            // One place under two spellings: the same files either way.
            return UndoCheck.wholeState(of: move, root: root, places: places, overridingTo: overriding, overridingFrom: overriding)
        }
        if atItsOldPlace {
            return UndoCheck.wholeState(of: move, root: root, places: places, overridingFrom: overriding)
        }
        return UndoCheck.wholeState(of: move, root: root, places: places, overridingTo: overriding)
    }

    /// Every place a step's staged files can be beside: each path its ops
    /// name, and for an edit a move carries, the same page under the move's
    /// `from`, where the folder takes its kept originals when it moves back
    /// (U4b).
    static func placesStagedBeside(of step: UndoStep, root: URL) -> [URL] {
        var urls: [URL] = []
        for op in step.ops {
            for path in op.pathsNamed {
                urls.append(UndoPlacePath.url(root: root, relative: path))
            }
        }
        for (path, carrier) in UndoCheck.carriers(in: step.ops) {
            if let from = carrier.from, let to = carrier.to {
                urls.append(UndoPlacePath.url(root: root, relative: UndoOp.placeBeforeTheMove(path, from: from, to: to)))
            }
        }
        return urls
    }

    /// Where every content op of a step stands now, counted by file.
    static func census(of step: UndoStep, root: URL) -> (before: Int, after: Int, neither: Int) {
        var before: Int = 0
        var after: Int = 0
        var neither: Int = 0
        for file in fileStates(of: step, root: root) {
            switch file.state {
            case .before:
                before += 1
            case .after:
                after += 1
            case .neither, .cannotTell:
                neither += 1
            }
        }
        return (before: before, after: after, neither: neither)
    }

    /// Nil when nothing was written: `swapRefused` says whether that was a
    /// put-back refused because a file is in use.
    static func settle(
        _ record: UndoStepRecord,
        root: URL,
        writer: UndoJournalWriter,
        places: UndoExternalPlaces = UndoAppPlaces(),
        foldersPutBack: Int = 0,
        wanting wish: UndoSettleWish = .whatItStoodAt,
        swapRefused: inout Bool,
        leftFor: inout UndoRefusal?
    ) -> UndoRecoveryResult? {
        // Files a restore replaced while the step was in flight are never
        // judged or written (#899, the director's ruling on M2): only the
        // step's other ops are, and a step so settled is closed off the
        // list (`closingWithFilesSetAside`), since what an Undo of it would
        // act on was replaced.
        let setAside: [String] = record.setAsidePaths
        let step: UndoStep = UndoRestoreSetAside.stepWithout(setAside, record.step)
        let phase: UndoPhase
        let label: String
        switch record.phase {
        case .begun:
            phase = .begin
            label = "\(step.seq)-apply"
        case .undoing:
            phase = .undoing
            label = "\(step.seq)-undo"
        case .redoing:
            phase = .redoing
            label = "\(step.seq)-redo"
        default:
            return nil
        }
        let urls: [URL] = UndoRecovery.placesStagedBeside(of: step, root: root)
        UndoRecovery.finishTheTakeOutOfAReplacementPair(
            of: step, label: label, phase: phase, root: root, journal: writer.journal
        )
        // Before the plan is known to settle, every kept original that
        // differs from its page stays, even one whose bytes the list
        // gives (the Windows recovery review's 15; the first review of
        // U3c, LOW 1: a page the list holds may still be left part way
        // and the list cleared when ANOTHER page cannot be put back, and
        // then the kept original is the only copy). Those the list holds
        // are tidied only once the step has settled, below.
        UndoSwap.tidyLeftovers(
            label: label, beside: urls, asideListings: asideListings(of: step, root: root),
            onAside: { found in UndoRecovery.noteAnAsideFolder(found, of: step, root: root, journal: writer.journal) },
            root: root, keepingOnlyCopies: true
        )
        if UndoKillPoints.stopsHere(.afterRecoveryTidied) {
            return nil
        }

        // Which state the work was moving FROM, and TO.
        let startedFromBefore: Bool = phase == .begin || phase == .redoing
        let startState: UndoOpState = startedFromBefore ? .before : .after
        var files: [(path: String, state: UndoOpState)] = fileStates(of: step, root: root, places: places, journal: writer.journal)
        // A teacher's folder still set aside after the tidying (its place
        // could not be read, or a rename failed) is IN THE WAY: never
        // settled as if the folder were gone (the second hard review of
        // U2b, MEDIUM 3), and a place that cannot be read stays "cannot
        // tell now", tried again, never a change since (the fourth review,
        // LOW 3).
        let keptAside: [String: String] = UndoRecovery.foldersKeptAside(of: step, root: root)
        if !keptAside.isEmpty {
            var judged: [(path: String, state: UndoOpState)] = []
            for file in files {
                if keptAside[file.path] != nil && file.state != .cannotTell {
                    judged.append((path: file.path, state: .neither))
                } else {
                    judged.append(file)
                }
            }
            files = judged
        }
        // A file that could not be read now is never judged changed by hand:
        // the step is left as it is and tried again on the schedule, as for
        // a file in use (the director's ruling on U2b's review).
        for file in files where file.state == .cannotTell {
            swapRefused = true
            leftFor = .cannotTellNow(path: file.path)
            return nil
        }
        var atStart: Int = 0
        var atEnd: Int = 0
        var inTheWay: [String] = []
        var endPaths: Set<String> = []
        var startPaths: Set<String> = []
        // An `interrupted` line names files inside the working folder: an
        // external op's target is no path, so it is never named there.
        var externalTargets: Set<String> = []
        for op in step.ops where op.knownKind == .external {
            externalTargets.insert(op.placeName)
        }
        func pathsOnly(_ places: [String]) -> [String] {
            var result: [String] = []
            for place in places where !externalTargets.contains(place) {
                result.append(place)
            }
            return result
        }
        for file in files {
            if file.state == .neither {
                inTheWay.append(file.path)
            } else if file.state == startState {
                atStart += 1
                startPaths.insert(file.path)
            } else {
                atEnd += 1
                endPaths.insert(file.path)
            }
        }

        // Finish (#1068): the files still to do get what the step was to
        // write, and the step is then judged as one that went in whole. A
        // file another program changed cannot be finished: left in flight.
        if wish == .everythingMade {
            guard inTheWay.isEmpty, phase == .begin else {
                return nil
            }
            if let refusal = UndoRecovery.makeTheRest(
                of: step, stillToDo: startPaths, label: label, root: root, journal: writer.journal, places: places
            ) {
                swapRefused = true
                leftFor = refusal
                return nil
            }
            atEnd += atStart
            atStart = 0
        }

        var outcome: UndoRecoveryResult.Outcome
        var events: [UndoEventLine] = []
        // Kept originals' bytes a put-back took that the list would not take
        // just now: no tidy removes a kept original holding them (the second
        // review of U3c, MEDIUM).
        var keptNotTaken: Set<String> = []
        // Files of a deploy's folder that took effect and were put back
        // before this settle (#1111 part b) make it a rollback.
        if inTheWay.isEmpty && atEnd == 0 && foldersPutBack == 0 {
            outcome = .nothingTookEffect
            events.append(UndoEventLine(seq: step.seq, event: .failed, phase: phase, reason: "nothingTookEffect"))
        } else if inTheWay.isEmpty && atStart == 0 && wish != .everythingBack {
            outcome = .completed
            let finishing: UndoEventKind
            switch phase {
            case .begin:
                finishing = .applied
            case .undoing:
                finishing = .undone
            case .redoing:
                finishing = .redone
            }
            if finishing == .applied && setAside.isEmpty {
                JournaledWrite.dropTheRedoBranch(below: step.seq, writer)
            }
            events.append(UndoEventLine(seq: step.seq, event: finishing))
        } else {
            // Put back every file that took effect and can be verified.
            var putBack: Int = foldersPutBack
            if !endPaths.isEmpty {
                let back: UndoDirection = startedFromBefore ? .backward : .forward
                var opsToPutBack: [UndoOp] = []
                for op in step.ops {
                    if op.knownKind == .recompute || !endPaths.contains(op.placeName) {
                        continue
                    }
                    // A deploy set for later whose moment has gone by is
                    // never set again: it stays off, and the rest goes back
                    // (#1180), rather than nothing going back for it.
                    if op.knownKind == .external, op.standsApart, let target = op.target,
                       !places.canSet(target, back == .backward ? op.valueBefore : op.valueAfter) {
                        continue
                    }
                    opsToPutBack.append(op)
                }
                // Content the list no longer holds is taken from the step's
                // own kept original beside the page when its hash is the one
                // recorded (Russell's ruling of 2026-11-20, 15:20): the first
                // tidy above left every such original for this.
                var keptOriginalNotRead: String? = nil
                var uses: [UndoKeptOriginalUse] = []
                let plan: UndoPlan = UndoCheck.plan(
                    opsToPutBack, direction: back, root: root, journal: writer.journal, places: places,
                    keptOriginal: UndoRecovery.keptOriginal(of: step, root: root, couldNotRead: { path in
                        if keptOriginalNotRead == nil {
                            keptOriginalNotRead = path
                        }
                    }),
                    keptOriginalUsed: { use in uses.append(use) },
                    ownSeq: step.seq
                )
                if case .refused(.contentMissing) = plan, let keptOriginalNotRead {
                    // A kept original that cannot be read just now may be the
                    // one: cannot tell now, so the step is left for the next
                    // recovery, never closed and the list never cleared (the
                    // first review of U3c, LOW 5).
                    swapRefused = true
                    leftFor = .cannotTellNow(path: keptOriginalNotRead)
                    return nil
                }
                if plan == .listUnreadable {
                    // Content it needs cannot be read just now: never
                    // closed for it, tried again on the schedule, as for a
                    // swap that was refused.
                    swapRefused = true
                    return nil
                }
                guard case .ready(let targets, _, _) = plan else {
                    // It can never be put back (no kept original matches
                    // what the list no longer holds): closed, never left in
                    // flight.
                    var leftPartWay: [String] = Array(endPaths).sorted()
                    for path in inTheWay where !leftPartWay.contains(path) {
                        leftPartWay.append(path)
                    }
                    let closing: [UndoEventLine] = [
                        UndoEventLine(seq: step.seq, event: .interrupted, phase: phase, reason: "couldNotPutBack", paths: pathsOnly(leftPartWay)),
                        UndoEventLine(seq: step.seq, event: .cleared, reason: UndoClearing.interrupted.rawValue),
                    ]
                    if !BuildOutputLocation.bringTheSiteToItsCourse(step.ops, workingFolder: root) {
                        return nil
                    }
                    if !UndoRecovery.write(closing, step: step, writer) {
                        return nil
                    }
                    // Nothing that is an only copy is deleted: a kept
                    // original that differs from its page stays beside it
                    // under its hidden name (the list cannot put the page
                    // back, so `tidyClosedSteps` keeps it too). Only the
                    // staged new content and copies go.
                    UndoSwap.tidyLeftovers(label: label, beside: urls, root: root, keepingOnlyCopies: true)
                    UndoSwap.tidyLeftovers(label: label + "-recover", beside: urls, root: root, keepingOnlyCopies: true)
                    // A page the step removed or moved away whose place is now
                    // taken is kept under a visible name, never left hidden.
                    UndoRecovery.keepPagesWhosePlaceIsTaken(of: step, root: root)
                    // Said after the tidy, so it names what is on the disk.
                    UndoTrailHook.couldNotPutBackLine?(
                        step.course ?? "", step.section, phase, leftPartWay.count,
                        UndoRecovery.keptOriginalsLeft(of: step, root: root)
                    )
                    return UndoRecoveryResult(seq: step.seq, phase: phase, outcome: .interrupted(filesInTheWay: leftPartWay.count, filesPutBack: 0))
                }
                // What the kept originals give, and what the pages hold now,
                // into the list before the swap (the first review of U3c,
                // MEDIUM). A step that stays on the list (an undo or a redo
                // put back to where it began) needs the content the swap sets
                // aside for its next Undo or Redo: kept beside its page when
                // the list will not take it. A change rolled back leaves the
                // list, and what it set aside is its own new content.
                // The plan is ready, so the list will put these pages back:
                // only now does a kept original whose bytes the list gives
                // go (the first review of U3c, LOW 1). One a put-back takes
                // from a kept original is not among them, its content not
                // in the list yet.
                UndoSwap.tidyLeftovers(
                    label: label, beside: urls, root: root, keepingOnlyCopies: true,
                    unlessTheListHolds: UndoRecovery.listHolds(step, root: root, from: writer.journal)
                )
                let notTaken: UndoWhatTheListCouldNotTake = UndoRecovery.storeWhatKeptOriginalsGive(uses, writer)
                var keepingTheOriginalsOf: Set<String> = []
                if phase != .begin {
                    keepingTheOriginalsOf = Set(notTaken.outgoingOf)
                    keptNotTaken = notTaken.keptOriginalsHolding
                }
                // A course's contents that took effect (#899 u7-5a) are put
                // back first, and only by the same staged restore the other
                // way, its record naming this step: never dropped by the plan,
                // never moved by anything else. Stopped or refused: the step
                // stays in flight, and the next pass settles the course with
                // `RestoreSettle` before judging it again (the review of
                // u7-5a, HIGH).
                var contentsToPutBack: [UndoOp] = []
                for op in opsToPutBack where op.knownKind == .replaceContents {
                    contentsToPutBack.append(op)
                }
                if !contentsToPutBack.isEmpty {
                    guard let computer = try? writer.journal.computerID() else {
                        swapRefused = true
                        return nil
                    }
                    let stepID: String = "\(computer)-\(step.seq)"
                    for op in contentsToPutBack {
                        do {
                            try UndoReplaceContents.perform(op, direction: back, root: root, journalStep: stepID, in: step)
                        } catch {
                            swapRefused = true
                            leftFor = .cannotTellNow(path: op.path ?? "")
                            return nil
                        }
                        putBack += 1
                    }
                }
                switch UndoSwap.swap(
                    targets, label: label + "-recover", places: places, root: root,
                    keepingTheOriginalsOf: keepingTheOriginalsOf
                ) {
                case .swapped:
                    break
                case .refused(let refusal), .notPutBack(let refusal, _):
                    // A file in use: tried again on the schedule.
                    swapRefused = true
                    leftFor = refusal
                    return nil
                case .stoppedByATest:
                    swapRefused = true
                    return nil
                }
                putBack += targets.count
            }
            if inTheWay.isEmpty {
                outcome = .rolledBack(files: putBack)
                events.append(UndoEventLine(seq: step.seq, event: .rolledBack, phase: phase, reason: "partlyTookEffect"))
                UndoTrailHook.rolledBackLine?(step.course ?? "", step.section, phase, putBack)
            } else {
                outcome = .interrupted(filesInTheWay: inTheWay.count, filesPutBack: putBack)
                events.append(UndoEventLine(seq: step.seq, event: .interrupted, phase: phase, reason: "changedByHand", paths: pathsOnly(inTheWay)))
                events.append(UndoEventLine(seq: step.seq, event: .cleared, reason: UndoClearing.interrupted.rawValue))
                UndoTrailHook.interruptedLine?(step.course ?? "", step.section, phase, putBack, inTheWay.count)
            }
        }
        // A renamed course's built site goes with its folder before the step
        // is closed (#1158): finished, as the door carries it; closed any
        // other way, to wherever the folder is now.
        if outcome == .completed {
            let direction: UndoDirection = phase == .undoing ? .backward : .forward
            if !BuildOutputLocation.followRenamedCourse(step.ops, direction: direction, workingFolder: root) {
                return nil
            }
        } else if !BuildOutputLocation.bringTheSiteToItsCourse(step.ops, workingFolder: root) {
            return nil
        }
        if !setAside.isEmpty {
            events = closingWithFilesSetAside(events, phase: phase, setAside: setAside, because: record.setAsideReason)
        }
        if !UndoRecovery.write(events, step: step, writer) {
            return nil
        }
        // Settled (made, nothing taken effect, or put back): its kept
        // originals are needed no more. An `interrupted` outcome
        // keeps them (`tidyClosedSteps`, keeping only copies).
        switch outcome {
        case .completed, .nothingTookEffect, .rolledBack:
            // Except a kept original whose bytes the list does not hold
            // (an edit that raced the swap): the only copy of it, kept
            // beside its page and named on the trail (the third review
            // of U3a, LOW 1).
            let listHolds: (URL, URL) -> Bool = UndoRecovery.listHolds(step, root: root, from: writer.journal)
            UndoSwap.tidyLeftovers(
                label: label, beside: urls, root: root, keepingOnlyCopies: true,
                unlessTheListHolds: listHolds, keepingCopiesHolding: keptNotTaken
            )
            UndoSwap.tidyLeftovers(
                label: label + "-recover", beside: urls, root: root, keepingOnlyCopies: true,
                unlessTheListHolds: listHolds, keepingCopiesHolding: keptNotTaken
            )
            // Another program's version of a page is never left hidden
            // (#1068), whoever settles the step.
            UndoVersionsKept.nameEach(of: step, root: root, journal: writer.journal)
            let kept: [String] = UndoRecovery.keptOriginalsLeft(of: step, root: root)
            if !kept.isEmpty {
                UndoTrailHook.keptAnOriginalLine?(
                    step.course ?? "", step.section, phase, kept,
                    UndoRecovery.keptOriginalsOfWhatWasRecorded(kept, of: step, root: root)
                )
            }
        case .interrupted:
            UndoVersionsKept.nameEach(of: step, inTheWay: inTheWay, root: root, journal: writer.journal)
        case .leftAlone:
            break
        }
        // The files kept true by a rule are re-derived, whichever way the
        // step was settled, by `recoverAndRederive` once the lock is
        // released (re-deriving is idempotent): judged by its content ops
        // alone, a step that died after its swaps and before its
        // re-derivation would otherwise be left with its front page stale
        // (`undo.laterPieces.U2`; the Fable sweep of U1, T5).
        return UndoRecoveryResult(seq: step.seq, phase: phase, outcome: outcome)
    }

    /// Swaps in what `step` was to write to each file in `stillToDo`, from
    /// what the list kept: nil when every one went in, else what stood in the
    /// way, every file of this swap put back as far as it could be.
    private static func makeTheRest(
        of step: UndoStep,
        stillToDo: Set<String>,
        label: String,
        root: URL,
        journal: UndoJournal,
        places: UndoExternalPlaces
    ) -> UndoRefusal? {
        var opsToMake: [UndoOp] = []
        for op in step.ops {
            if op.knownKind != .recompute && stillToDo.contains(op.placeName) {
                opsToMake.append(op)
            }
        }
        if opsToMake.isEmpty {
            return nil
        }
        let plan: UndoPlan = UndoCheck.plan(
            opsToMake, direction: .forward, root: root, journal: journal, places: places, ownSeq: step.seq
        )
        guard case .ready(let targets, _, _) = plan else {
            return .cannotTellNow(path: opsToMake[0].placeName)
        }
        switch UndoSwap.swap(targets, label: label + "-recover", places: places, root: root) {
        case .swapped:
            return nil
        case .refused(let refusal), .notPutBack(let refusal, _):
            return refusal
        case .stoppedByATest:
            return .cannotTellNow(path: opsToMake[0].placeName)
        }
    }

    /// A step with files a restore set aside never goes back on the list,
    /// and never stays where it began: its other files settled (made,
    /// nothing taken effect, or put back), it is closed `interrupted`,
    /// reason `setAsideByARestore` (or a later change's), naming the files set aside (partly
    /// applied or unknown, off the list), with no clearing, as a step
    /// wholly set aside is. Any other closing (changed by hand, could not
    /// put back) is kept as it is, its clearing with it.
    static func closingWithFilesSetAside(
        _ events: [UndoEventLine], phase: UndoPhase, setAside: [String], because: String
    ) -> [UndoEventLine] {
        var result: [UndoEventLine] = []
        for event in events {
            let settles: Bool = event.event == UndoEventKind.applied.rawValue
                || event.event == UndoEventKind.undone.rawValue
                || event.event == UndoEventKind.redone.rawValue
                || event.event == UndoEventKind.failed.rawValue
                || event.event == UndoEventKind.rolledBack.rawValue
            if settles {
                result.append(UndoEventLine(
                    seq: event.seq, event: .interrupted, phase: phase, reason: because, paths: setAside
                ))
            } else {
                result.append(event)
            }
        }
        return result
    }

    /// Appends recovery's lines, a clearing's `seq` the highest in the
    /// journal at that moment, and makes them durable.
    static func write(_ events: [UndoEventLine], step: UndoStep, _ writer: UndoJournalWriter) -> Bool {
        do {
            for event in events {
                var written: UndoEventLine = event
                if written.event == UndoEventKind.cleared.rawValue {
                    written.seq = max(writer.fold.highestSeq, step.seq)
                }
                try writer.append(written)
            }
            try writer.sync()
        } catch {
            return false
        }
        return true
    }

    /// The phase an unfinished step's work ended in, for its closing line.
    static func endedPhase(of record: UndoStepRecord) -> UndoPhase? {
        switch record.phase {
        case .begun:
            return .begin
        case .undoing:
            return .undoing
        case .redoing:
            return .redoing
        default:
            return nil
        }
    }
}

/// Which way a settle takes a step that stopped part way.
nonisolated enum UndoSettleWish: Equatable, Sendable {

    /// Recovery's own rule: made when every file went in, else put back.
    case whatItStoodAt

    /// Put Everything Back (#1068): back, even when every file went in.
    case everythingBack

    /// Finish (#1068): the files still to do are made, and the step with them.
    case everythingMade
}

/// What recovery did with one step.
nonisolated struct UndoRecoveryResult: Equatable, Sendable {

    // MARK: - Stored properties

    let seq: Int

    let phase: UndoPhase

    let outcome: Outcome

    enum Outcome: Equatable, Sendable {
        case nothingTookEffect
        case completed
        case rolledBack(files: Int)
        case interrupted(filesInTheWay: Int, filesPutBack: Int)
        case leftAlone
    }
}

/// The limits on the DISK (rulings 3 and 5, `undo.rule.limits`). What is
/// OFFERED is judged when the list is read (`UndoFold.offer`); this decides
/// what may be deleted, later and more carefully.
nonisolated enum UndoPruning {

    // MARK: - Functions

    /// Prunes one OLDEST run of the list: past the newest fifty, or made
    /// more than thirty days plus a grace of thirty before the clock (never
    /// while the clock is behind the journal). It stops at the first step
    /// that stays, so no step newer than one kept is ever pruned. A step a
    /// DEAD process left in flight (its folder unreachable, a file in use,
    /// or a step this version cannot read) is closed there as `interrupted`
    /// with reason `unsettled`, naming every file it names, rather than
    /// stopping the run for good; no clearing goes with it, because nothing
    /// older than it is offered any more and a clearing would take every
    /// newer step. A step a running process holds stops the run. A step this
    /// version cannot read is pruned like any other once past the limits.
    /// Then it deletes the content and old segments nothing kept can need.
    /// Inside the lock only, and never failing a caller.
    static func prune(
        _ writer: UndoJournalWriter,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) {
        // Recovery runs before every prune, in the same hold (the Windows
        // recovery review's 14): a dead step past the limits would otherwise
        // be closed `unsettled`, its original tidied and its content deleted,
        // though a recovery could still have settled it.
        if !writer.recoveredInThisHold {
            return
        }
        let fold: UndoFold = writer.fold
        let now: Date = writer.journal.now()
        let ageLimit: Double = Double(UndoSwitch.daysKept + UndoFold.deletionGraceDays) * 86_400
        let ageCutoff: Date = now.addingTimeInterval(-ageLimit)
        let trustTheClock: Bool = !fold.clockIsBehindTheJournal(now: now)
        let times: [Int: Date] = fold.effectiveTimes()
        let list: [UndoStepRecord] = fold.stepsOnTheList
        var remaining: Int = list.count
        for record in list {
            let tooMany: Bool = remaining > UndoSwitch.stepsKept
            var tooOld: Bool = false
            if trustTheClock, let time = times[record.step.seq], time < ageCutoff {
                tooOld = true
            }
            if record.phase.isInFlight {
                if let process = record.process, writer.journal.processIsAlive(process) {
                    break
                }
                if !tooMany && !tooOld {
                    break
                }
                guard let ended = UndoRecovery.endedPhase(of: record) else {
                    break
                }
                var paths: [String] = []
                for op in record.step.ops {
                    for path in op.pathsNamed where !paths.contains(path) {
                        paths.append(path)
                    }
                }
                do {
                    try writer.append(UndoEventLine(seq: record.step.seq, event: .interrupted, phase: ended, reason: "unsettled", paths: paths))
                } catch {
                    return
                }
                // Nothing of the journal's is left in a course: its staged
                // files go now when its folder can be reached, or at the
                // first recovery that can reach it (`tidyClosedSteps`).
                // Closed unsettled: a kept original that is the only copy of
                // its page's earlier content stays (the Windows recovery
                // review's 14).
                if let folder = record.step.workingFolder, let root = resolveRoot(folder) {
                    UndoRecovery.tidyStagedFiles(of: record.step, root: root, keepingOnlyCopies: true)
                }
                UndoRefusedSwaps.forget(UndoRefusedSwaps.key(for: record, in: writer.journal))
                remaining -= 1
                continue
            }
            if !tooMany && !tooOld {
                break
            }
            do {
                try writer.append(UndoEventLine(seq: record.step.seq, event: .pruned, reason: tooMany ? "tooMany" : "tooOld"))
            } catch {
                return
            }
            remaining -= 1
        }
        deleteUnneededContent(writer)
        releaseUnneededHolds(writer, resolveRoot: resolveRoot)
        // The kept folders of deploys that belong to no step, once per
        // working folder in this process (Round 39 number 5).
        UndoKeptPlaceSweep.sweepOnce(writer, resolveRoot: resolveRoot)
        deleteUnneededSegments(writer, now: now, trustTheClock: trustTheClock)
    }

    /// The store holds (#899 U5d) of every step whose content is no longer
    /// needed, by the same rule as its blobs (`stillNeeds`): pruned,
    /// cleared, dropped or failed alike, released together with that
    /// content, and never while the step is on the list. A step this
    /// version cannot read keeps its hold (its 61 days are the backstop),
    /// and so does one whose working folder cannot be reached now. It runs at EVERY prune, not once:
    /// each off-list step still in the list's files is released again
    /// (removing a list already gone is nothing), so a working folder that
    /// could not be reached is tried again at the next prune.
    static func releaseUnneededHolds(_ writer: UndoJournalWriter, resolveRoot: (UndoWorkingFolder) -> URL?) {
        for seq in writer.fold.orderedSeqs {
            guard let record = writer.fold.records[seq], !stillNeeds(record), record.isReadable else {
                continue
            }
            for op in record.step.ops where op.knownKind == .storeHeld {
                guard op.store == SharedMediaStore.storeRelativePath, let listName = op.listName,
                      let stepID = UndoOp.holdStepID(inListName: listName),
                      let folder = record.step.workingFolder, let root = resolveRoot(folder) else {
                    continue
                }
                let store: SharedMediaStore = SharedMediaStore(
                    coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true)
                )
                store.releaseForUndo(stepID: stepID)
            }
            // A zip a step moved to the held place (#899 u7-2) goes with
            // the step's content, by the same rule.
            if let folder = record.step.workingFolder, let root = resolveRoot(folder) {
                let neverWhollyMade: Bool = record.phase == .failed || record.phase == .rolledBack || record.phase == .interrupted
                // Never a zip a step still on the list names (#1114): an
                // undone removal's archive, or a restore's of it.
                let namedOnTheList: Set<String> = UndoHeldByZip.zipsNamed(
                    onTheListOf: writer.fold, inWorkingFolder: folder.id, root: root
                )
                UndoHeldByZip.releaseZipsInTheHeldPlace(
                    of: record.step, root: root, neverWhollyMade: neverWhollyMade, namedOnTheList: namedOnTheList
                )
            }
        }
    }

    /// Whether a step's content is still needed: while it is on the list.
    static func stillNeeds(_ record: UndoStepRecord) -> Bool {
        return record.phase.isOnTheList
    }

    /// Blobs nothing kept can need: none a step on the list names (an op's
    /// `blobs` and hashes, and for a step this version cannot read every
    /// blob name its line holds), and none a line this version cannot read
    /// holds, while that line's segment is kept (the director's ruling 5 on
    /// U1's second reviews: an unreadable line stops the deletion only of
    /// what it could reference).
    static func deleteUnneededContent(_ writer: UndoJournalWriter) {
        var needed: Set<String> = []
        for seq in writer.fold.orderedSeqs {
            guard let record = writer.fold.records[seq], stillNeeds(record) else {
                continue
            }
            for op in record.step.ops {
                for name in op.namedBlobs {
                    needed.insert(name)
                }
            }
            for name in record.referencedBlobs {
                needed.insert(name)
            }
        }
        for barrier in writer.fold.barriers {
            for name in barrier.referencedBlobs {
                needed.insert(name)
            }
        }
        let content: URL = writer.journal.contentFolderURL
        guard let prefixes = try? FileManager.default.contentsOfDirectory(atPath: content.path) else {
            return
        }
        for prefix in prefixes {
            let folder: URL = content.appendingPathComponent(prefix, isDirectory: true)
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
                continue
            }
            for name in names where !needed.contains(name) {
                try? FileManager.default.removeItem(at: folder.appendingPathComponent(name))
            }
        }
    }

    /// Old segments, from the oldest end only, while they hold no event of a
    /// step still on the list and are older than the segment holding the
    /// highest step number (so a number is never used twice). A segment
    /// holding a line this version cannot read goes too, once its bound is
    /// past the limits on the disk and the clock is trusted, like any other:
    /// its own record (the newest time written in it), or, for a segment
    /// with no readable time at all, the record of the first later segment
    /// that has one (`segmentBound`). Never for ever (the director's ruling 7
    /// on U1's third round: before it, such a segment kept itself and every
    /// newer segment for good).
    static func deleteUnneededSegments(_ writer: UndoJournalWriter, now: Date, trustTheClock: Bool) {
        guard let numbers = try? writer.journal.segmentNumbers(), numbers.count > 1 else {
            return
        }
        let ageLimit: Double = Double(UndoSwitch.daysKept + UndoFold.deletionGraceDays) * 86_400
        let ageCutoff: Date = now.addingTimeInterval(-ageLimit)
        let barrierSegments: Set<Int> = writer.fold.segmentsHoldingABarrier
        var needed: Set<Int> = []
        for seq in writer.fold.orderedSeqs {
            guard let record = writer.fold.records[seq], stillNeeds(record) else {
                continue
            }
            for segment in record.segments {
                needed.insert(segment)
            }
        }
        var index: Int = 0
        while index < numbers.count - 1 {
            let number: Int = numbers[index]
            if needed.contains(number) || number >= writer.fold.highestSeqSegment {
                return
            }
            if barrierSegments.contains(number) {
                guard trustTheClock, let bound = segmentBound(number, among: numbers, writer.fold), bound < ageCutoff else {
                    return
                }
            }
            if (try? FileManager.default.removeItem(at: writer.journal.segmentURL(number: number))) == nil {
                return
            }
            writer.forgetSegment(number)
            index += 1
        }
    }

    /// The time a segment is judged by: the newest time written in it, or,
    /// when it holds none it can read, the newest time of the first later
    /// segment that has one. Lines are appended in order, so every line of a
    /// segment was written before every line of the segments after it, and
    /// under a clock that has not gone back the later segment's newest time
    /// is no earlier than this one's own would be: the bound keeps such a
    /// segment at least as long as its own time would have. Deleting a
    /// segment never takes a kept step's blob, which its step keeps. Nil
    /// when no later segment has a time either.
    static func segmentBound(_ number: Int, among numbers: [Int], _ fold: UndoFold) -> Date? {
        if let own = fold.segmentNewestAt[number] {
            return own
        }
        for later in numbers where later > number {
            if let found = fold.segmentNewestAt[later] {
                return found
            }
        }
        return nil
    }
}

/// When recovery next tries a put-back whose swap was refused because a file
/// is in use (the director's ruling 5 on U1's third round). Per process: a
/// process that has never seen the refusal tries at its first lock, and
/// after each refusal it waits one minute, then two, four and so on, never
/// more than an hour (`UndoSwitch.refusedSwapFirstRetrySeconds` and
/// `refusedSwapLongestWaitSeconds`). An Undo or a Redo tries at once
/// whatever the schedule, because that is when the teacher is waiting for
/// it. Bounded at the other end too: once the step is past the limits,
/// pruning closes it `unsettled` and it is forgotten here.
///
/// Rejected: trying at every lock (measured, the core review of U1's second
/// round: 187 to 255 ms on each of about 50 actions for a 300-page step,
/// against 7 to 11 ms for a free page); trying only once per process (a
/// file a program holds for a minute would then wait for the next launch).
nonisolated enum UndoRefusedSwaps {

    // MARK: - Stored properties

    /// By step: how many refusals in a row, and when to try next.
    private static let schedule: Mutex<[String: (refusals: Int, nextTry: Date)]> = Mutex([:])

    // MARK: - Functions

    /// One step's work in one list: its number, where its work stands, and
    /// when it began, so a new list in a reused folder is never confused
    /// with an old one.
    static func key(for record: UndoStepRecord, in journal: UndoJournal) -> String {
        return journal.folderURL.standardizedFileURL.path + "#" + String(record.step.seq)
            + "#" + record.phase.rawValue + "#" + record.step.madeAt
    }

    static func isDue(_ key: String, now: Date) -> Bool {
        return schedule.withLock { (entries: inout [String: (refusals: Int, nextTry: Date)]) -> Bool in
            guard let entry = entries[key] else {
                return true
            }
            return now >= entry.nextTry
        }
    }

    static func noteARefusal(_ key: String, now: Date) {
        schedule.withLock { (entries: inout [String: (refusals: Int, nextTry: Date)]) -> Void in
            let refusals: Int = (entries[key]?.refusals ?? 0) + 1
            var wait: Double = UndoSwitch.refusedSwapFirstRetrySeconds
            var doubled: Int = 1
            while doubled < refusals && wait < UndoSwitch.refusedSwapLongestWaitSeconds {
                wait = wait * 2
                doubled += 1
            }
            if wait > UndoSwitch.refusedSwapLongestWaitSeconds {
                wait = UndoSwitch.refusedSwapLongestWaitSeconds
            }
            entries[key] = (refusals: refusals, nextTry: now.addingTimeInterval(wait))
        }
    }

    static func forget(_ key: String) {
        schedule.withLock { (entries: inout [String: (refusals: Int, nextTry: Date)]) -> Void in
            entries[key] = nil
        }
    }
}

/// The `action met an error` lines this process has written, so each is
/// written once per step per launch, never once per retry (#1083, Round
/// 30): recovery runs before every change, and a step it cannot settle is
/// met again each time.
nonisolated enum UndoErrorsSaid {

    // MARK: - Stored properties

    private static let said: Mutex<Set<String>> = Mutex([])

    /// What every recovery line calls the action.
    static let launchRecovery: String = "launch recovery"

    // MARK: - Functions

    /// Writes the line once for `key` in this process: on the step's course
    /// and section when it has one, else with no place.
    static func noteOnce(key: String, line: String, course: String? = nil, section: Int? = nil) {
        let isNew: Bool = said.withLock { (saidKeys: inout Set<String>) -> Bool in
            return saidKeys.insert(key).inserted
        }
        if !isNew {
            return
        }
        if let course {
            ActivityTrail.note(ActivityTrail.Event.actionMetAnError, line, course: course, section: section ?? 0)
            return
        }
        ActivityTrail.note(ActivityTrail.Event.actionMetAnError, line)
    }

    /// Recovery met a step it leaves as it was: once per step per launch,
    /// keyed as `UndoRefusedSwaps` keys it.
    static func noteAStepLeft(_ record: UndoStepRecord, in journal: UndoJournal, step: String, about: String?) {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: launchRecovery, step: step, about: about, errorKind: nil, next: "The change is left as it was."
        )
        let key: String = UndoRefusedSwaps.key(for: record, in: journal) + "#" + step
        noteOnce(key: key, line: line, course: record.step.course, section: record.step.section)
    }

    /// Only for tests: forgets every line written.
    static func forgetForATest() {
        said.withLock { (saidKeys: inout Set<String>) -> Void in
            saidKeys = []
        }
    }
}
