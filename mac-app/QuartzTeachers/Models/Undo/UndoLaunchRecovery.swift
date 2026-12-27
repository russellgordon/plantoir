import Foundation
import Synchronization

/// Recovery at every launch (#899 u7-10, U7c with U7e): when Plantoir
/// starts, before the Edit menu can offer anything, the list's recovery
/// runs once over the whole list, off the main actor. It settles every step
/// a process that is gone left in flight: a page write, a replacement pair
/// (u7-7a), a section restore (u7-6b) and every other kind recovery knows,
/// and repairs (`UndoRecovery.recoverAndRederive`, the re-derivation of
/// what it settled included).
///
/// Before this, a step a crash left in flight waited for the next action
/// that took the list's lock. The menu reads `hasRun` before it offers
/// (u7-13), or awaits `untilItHasRun()`; there is no timed wait anywhere.
///
/// Never under the test host: the tests run the app as their host, and a
/// launch recovery there would act on the real list while a test uses its
/// own (`AppUpdates` skips the same way). Tests drive `start` directly.
@MainActor
enum UndoLaunchRecovery {

    // MARK: - Stored properties

    /// True once this launch's recovery has run to its end; false before
    /// it starts and while it runs.
    private(set) static var hasRun: Bool = false

    /// This launch's recovery, once started. One per launch.
    private static var running: Task<Void, Never>? = nil

    /// Whether this launch owes a recovery (#899 u7-10b): true in the app
    /// from its first moment, before `applicationDidFinishLaunching` starts
    /// it, so a window that reads its folder first still waits for it;
    /// never under the test host, where a test's `start` owes one.
    private static var owedAtThisLaunch: Bool = !WorkspaceModel.isRunningTests

    /// Readings waiting for a recovery owed and not yet started.
    private static var waitingForTheStart: [CheckedContinuation<Void, Never>] = []

    /// The reading's recovery of steps this process left part way, while
    /// it runs, by the working folder's identifier in lower case: one at a
    /// time for each folder, so a second folder opened meanwhile waits for
    /// its own and is settled too (#1070).
    private static var settlingStepsLeftHere: [String: Task<Void, Never>] = [:]

    /// How many steps this process's recoveries of a working folder (this
    /// launch's, and each settle of steps left here) have settled so far
    /// (#899 u7-10c): a reading that waited for one reads the folder again
    /// only when this has grown meanwhile.
    private(set) static var settledSoFar: Int = 0

    // MARK: - Computed properties

    /// Whether this launch's recovery has been started.
    static var isStarted: Bool {
        return running != nil
    }

    /// Whether a reading of a working folder must leave its settles to a
    /// recovery and read again after it (#899 u7-10b): while this launch's
    /// recovery is owed and has not run.
    static var aReadingWaits: Bool {
        return owedAtThisLaunch && !hasRun
    }

    // MARK: - Functions

    /// The call `applicationDidFinishLaunching` makes: the app's own list.
    /// Nothing at all under the test host.
    static func startAtLaunch(isRunningTests: Bool = WorkspaceModel.isRunningTests) {
        if isRunningTests {
            return
        }
        // Open Recent's list first, so recovery finds a folder moved since
        // its step was made (#899 u7-18's LOW): `UndoReach` reads the list
        // `RecentWorkingFolders.shared` publishes once it is built.
        _ = RecentWorkingFolders.shared
        // Every list on disk (#899 M1): each working folder's and the
        // no-folder list, one after another, each in its own lock.
        UndoLaunchRecovery.start(
            journals: UndoJournalLocation.everyList(),
            outsideUndo: OutsideUndoLists.everyList(),
            removingLongUnused: true,
            resolveRoot: { folder in
                return UndoReach.root(for: folder)
            }
        )
    }

    /// Starts recovery over `journal` in `mode`, once: a second call hands
    /// back the first one's task. `hasRun` turns true only after it ends.
    @discardableResult
    static func start(
        journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) -> Task<Void, Never> {
        return start(journals: [journal], resolveRoot: resolveRoot)
    }

    /// Starts recovery over each of `journals` in turn, once (#899 M1: one
    /// list per working folder). A list whose lock cannot be had now is
    /// left for its next action's recovery and holds up no other list.
    ///
    /// `removingLongUnused` first removes each list long unused
    /// (`UndoListsLongUnused`), as the app's launch does.
    ///
    /// `outsideUndo` is each change made outside Undo and left on this
    /// computer (#1070): settled in the same run, its folder then removed.
    @discardableResult
    static func start(
        journals: [UndoJournal],
        outsideUndo: [UndoJournal] = [],
        removingLongUnused: Bool = false,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) -> Task<Void, Never> {
        if let running {
            return running
        }
        owedAtThisLaunch = true
        let task: Task<Void, Never> = Task { @MainActor in
            var listsLeft: [UndoJournal] = journals
            if removingLongUnused {
                listsLeft = await UndoLaunchRecovery.keepingOnlyListsInUse(journals)
            }
            for journal in listsLeft {
                let settled: Int = await UndoLaunchRecovery.recover(journal, resolveRoot: resolveRoot)
                UndoLaunchRecovery.settledSoFar += settled
            }
            for list in outsideUndo {
                let settled: Int = await OutsideUndoLists.settle(list, resolveRoot: resolveRoot)
                UndoLaunchRecovery.settledSoFar += settled
            }
            UndoLaunchRecovery.hasRun = true
        }
        // A reading waiting for the start goes on only once this returns
        // (a resumed continuation runs later on the main actor), when
        // `running` is set.
        let waiting: [CheckedContinuation<Void, Never>] = waitingForTheStart
        waitingForTheStart = []
        for continuation in waiting {
            continuation.resume()
        }
        running = task
        return task
    }

    /// Returns once this launch's recovery has run; at once when it has,
    /// or when none is owed (under the test host). A recovery owed and not
    /// yet started is waited for from its start.
    ///
    /// Never called from code the assistant's server runs (#899 u7-10c):
    /// that process owes a recovery (`owedAtThisLaunch` is true there too)
    /// and never starts one, so it would wait for good. Work that must not
    /// start in a section recovery is moving waits for the recovery's
    /// leases instead (`UndoRecoveryLeases`, read through
    /// `CourseActivity.untilNoUndoMoveMeets`), which end when it does.
    static func untilItHasRun() async {
        if hasRun || !owedAtThisLaunch {
            return
        }
        if running == nil {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                UndoLaunchRecovery.waitingForTheStart.append(continuation)
            }
        }
        guard let running else {
            return
        }
        await running.value
    }

    /// The recovery a reading of the working folder at `root` leaves its
    /// settles to and reads again after (#899 u7-10b), or nil when there is
    /// none: this launch's, while it is owed; otherwise, when the window is
    /// opening the folder (`opening`; never an ordinary reading again, as
    /// after a restore or a rename, which leave a step stopped part way in
    /// flight for its offers), one that settles, off the main actor, the
    /// steps this process left part way in that folder and is no longer
    /// making (live only, as only live notes them). One recovery settles a
    /// record; the reading settles after it.
    ///
    /// Opening a folder settles its changes made outside Undo too (#1070), a
    /// process that is gone having left them: with the folder's drive away at
    /// launch, the launch could not reach their pages.
    static func recoveryAReadingWaitsFor(workingFolderAt root: URL, opening: Bool) -> Task<Void, Never>? {
        if aReadingWaits {
            return Task { @MainActor in
                await UndoLaunchRecovery.untilItHasRun()
                if opening, let folderID = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
                    let settled: Int = await OutsideUndoLists.settleEveryChange(inWorkingFolderAt: root, id: folderID)
                    UndoLaunchRecovery.settledSoFar += settled
                }
            }
        }
        if !opening && settlingStepsLeftHere.isEmpty {
            return nil
        }
        guard let folderID = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) else {
            return nil
        }
        // Any reading, an opening or not, waits for a settle of its folder
        // already under way, so a second window never settles beside it
        // (u7-10b's review, L1).
        if let settling = settlingStepsLeftHere[folderID.lowercased()] {
            return settling
        }
        if !opening {
            return nil
        }
        // Only this folder's own list holds its steps (#899 M1).
        let journal: UndoJournal = UndoJournalLocation.journal(forWorkingFolderID: folderID)
        let holdsStepsLeftHere: Bool = UndoStepsLeftHere.holdsAny(in: journal)
        if !holdsStepsLeftHere && OutsideUndoLists.lists(forWorkingFolderID: folderID).isEmpty {
            return nil
        }
        // Only this folder's steps: "the next time THIS working folder is
        // opened".
        let resolveRoot: @Sendable (UndoWorkingFolder) -> URL? = { (folder: UndoWorkingFolder) -> URL? in
            if folder.id.lowercased() == folderID.lowercased() {
                return root
            }
            return nil
        }
        let task: Task<Void, Never> = Task { @MainActor in
            var settled: Int = 0
            if holdsStepsLeftHere {
                settled += await UndoRecoveryLeases.recoverHolding(
                    journal, resolveRoot: resolveRoot, settlingStepsLeftHere: true
                )
            }
            settled += await OutsideUndoLists.settleEveryChange(inWorkingFolderAt: root, id: folderID)
            UndoLaunchRecovery.settledSoFar += settled
            UndoLaunchRecovery.settlingStepsLeftHere[folderID.lowercased()] = nil
            if !holdsStepsLeftHere {
                return
            }
            // A deploy's Undo cut off after its website was set: settled
            // through the host in the background, awaited by no reading.
            UndoWebsiteRecovery.startSettling(journal, resolveRoot: resolveRoot)
        }
        settlingStepsLeftHere[folderID.lowercased()] = task
        return task
    }

    /// Recovery itself, off the main actor: under the list's lock, then each
    /// settled step's re-derivation with the lock released. A list that
    /// cannot be locked now is left for the next action's recovery, as
    /// always.
    ///
    /// Each step it may move is held by its lease while it runs, as an Undo
    /// holds its own (`UndoRecoveryLeases`). Returns how many steps it
    /// settled in a working folder.
    @discardableResult
    @concurrent
    nonisolated static func recover(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> Int {
        let settled: Int = await UndoRecoveryLeases.recoverHolding(journal, resolveRoot: resolveRoot)
        // A deploy's Undo cut off after its website was set (D4a's review,
        // MEDIUM 1): through the host, in the background, so the launch and
        // the first window wait for no host.
        UndoWebsiteRecovery.startSettling(journal, resolveRoot: resolveRoot)
        return settled
    }

    /// Removes, off the main actor, each of `journals` long unused, and
    /// answers the rest.
    @concurrent
    nonisolated static func keepingOnlyListsInUse(_ journals: [UndoJournal]) async -> [UndoJournal] {
        var kept: [UndoJournal] = []
        for journal in journals {
            if !UndoListsLongUnused.removeIfLongUnused(journal) {
                kept.append(journal)
            }
        }
        return kept
    }

    /// For tests: this launch owes a recovery not yet started, as the app
    /// does from its first moment (#899 u7-10b's review, L2).
    static func oweARecoveryForATest() {
        owedAtThisLaunch = true
    }

    /// For tests: forgets this launch's recovery, so the next `start` runs
    /// one.
    static func forgetForATest() {
        running = nil
        hasRun = false
        owedAtThisLaunch = false
        let waiting: [CheckedContinuation<Void, Never>] = waitingForTheStart
        waitingForTheStart = []
        for continuation in waiting {
            continuation.resume()
        }
    }
}

/// A live recovery as the app runs it (#899 u7-10c, LOW 2 of the sweep of
/// window int28): each step it may move is held by the step's lease for as
/// long as it runs, through `CourseActivity` and so `WorkLeaseRegistry`,
/// exactly as an Undo holds its own (`UndoLeaseTaking`). So a Deploy,
/// Preview or Back Up Now of a section recovery is putting back greys or
/// waits by what u7-12b built, and another program sees the lease file.
/// Recovery never waits for work itself: it settles, as before.
@MainActor
enum UndoRecoveryLeases {

    // MARK: - Functions

    /// Takes the lease of every step this recovery may move, runs it off
    /// the main actor, and lets every lease go when it has ended. Returns
    /// how many steps it settled.
    @discardableResult
    static func recoverHolding(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces = UndoAppPlaces(),
        settlingStepsLeftHere: Bool = false,
        whatIsLeft: LockedValue<[Int: UndoRefusal]?>? = nil
    ) async -> Int {
        let leases: [UndoStepLease] = await leasesOfWhatItMayMove(
            journal, resolveRoot: resolveRoot, settlingStepsLeftHere: settlingStepsLeftHere
        )
        for lease in leases {
            CourseActivity.beginUndoMove(lease)
        }
        let settled: Int = await UndoRecovery.recoverAndRederive(
            journal, resolveRoot: resolveRoot, places: places, settlingStepsLeftHere: settlingStepsLeftHere,
            whatIsLeft: whatIsLeft
        )
        for lease in leases {
            CourseActivity.endUndoMove(lease)
        }
        return settled
    }

    /// The leases of the steps recovery may move, read from the list
    /// without its lock, off the main actor: each step in flight whose
    /// process is gone (or, settling the steps left here, one this process
    /// left part way), and each step on the list that restores a course
    /// while that course's folder holds a restore not yet settled. One
    /// lease per section or course.
    @concurrent
    nonisolated static func leasesOfWhatItMayMove(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?,
        settlingStepsLeftHere: Bool
    ) async -> [UndoStepLease] {
        guard let fold = try? journal.read() else {
            return []
        }
        var leases: [UndoStepLease] = []
        for record in fold.stepsOnTheList where record.isReadable {
            var mayMove: Bool = false
            if record.phase.isInFlight, let process = record.process {
                if !journal.processIsAlive(process) {
                    mayMove = true
                } else if settlingStepsLeftHere && UndoStepsLeftHere.holds(record.step.seq, in: journal) {
                    mayMove = true
                }
            }
            let restoresACourse: Bool = UndoReplaceContents.holdsOne(record.step) || UndoRestoreBackupStep.isAnArrival(record.step)
            if restoresACourse, let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) {
                let restoring: URL = RestoreSwap.restoringFolder(root.appendingPathComponent("courses", isDirectory: true))
                if FileManager.default.fileExists(atPath: restoring.path) {
                    mayMove = true
                }
            }
            if !mayMove {
                continue
            }
            for lease in UndoStepLease.of(record.step, resolveRoot: resolveRoot) where !leases.contains(lease) {
                leases.append(lease)
            }
        }
        return leases
    }
}

/// The live steps this process left part way (#899 u7-10b): in flight on
/// the list, their making ended here with something not put back
/// (`JournaledWrite`'s `leftPartWay`), so nothing of this process is still
/// making them. The list's recovery leaves a live process's step alone; the
/// next opening of the step's working folder in this process settles these
/// (`UndoRecovery.run`'s `settlingStepsLeftHere`), so the sentence "Plantoir
/// puts it back the next time this working folder is opened" holds while
/// Plantoir stays open. Kept by list folder and step number.
nonisolated enum UndoStepsLeftHere {

    // MARK: - Stored properties

    private static let keys: Mutex<Set<String>> = Mutex([])

    // MARK: - Functions

    static func key(_ seq: Int, in journal: UndoJournal) -> String {
        return journal.folderURL.standardizedFileURL.path + "#" + String(seq)
    }

    /// Notes a step this process has just left part way.
    static func note(_ seq: Int, in journal: UndoJournal) {
        let noted: String = key(seq, in: journal)
        keys.withLock { (heldKeys: inout Set<String>) -> Void in
            heldKeys.insert(noted)
        }
    }

    /// Whether this process left step `seq` of this list part way.
    static func holds(_ seq: Int, in journal: UndoJournal) -> Bool {
        let wanted: String = key(seq, in: journal)
        return keys.withLock { (heldKeys: inout Set<String>) -> Bool in
            return heldKeys.contains(wanted)
        }
    }

    /// Whether this process left any step of this list part way.
    static func holdsAny(in journal: UndoJournal) -> Bool {
        let prefix: String = journal.folderURL.standardizedFileURL.path + "#"
        return keys.withLock { (heldKeys: inout Set<String>) -> Bool in
            for key in heldKeys where key.hasPrefix(prefix) {
                return true
            }
            return false
        }
    }

    /// Inside the lock, after a recovery: forgets every step of this list
    /// that is no longer in flight.
    static func keepOnlyThoseStillInFlight(_ writer: UndoJournalWriter) {
        let prefix: String = writer.journal.folderURL.standardizedFileURL.path + "#"
        var stillInFlight: Set<String> = []
        for record in writer.fold.inFlight {
            stillInFlight.insert(key(record.step.seq, in: writer.journal))
        }
        keys.withLock { (heldKeys: inout Set<String>) -> Void in
            var kept: Set<String> = []
            for key in heldKeys {
                if !key.hasPrefix(prefix) || stillInFlight.contains(key) {
                    kept.insert(key)
                }
            }
            heldKeys = kept
        }
    }
}

/// A working folder's list with nothing left in it, removed whole at
/// launch (#899 M1): a folder never opened again would otherwise keep its
/// list, and the content its last steps stored, for ever. A list goes only
/// when it keeps no step at all (none on the list, none in flight) and
/// nothing in it was written in the last sixty days (the thirty days a step
/// is kept and the thirty of grace a segment holding an unreadable line is
/// kept after it, `UndoFold.deletionGraceDays`), by its newest line's own
/// time or, with no line, its files' modification times; never while the
/// clock is behind the list. Checked and removed inside the list's own
/// lock, by its explicit path; a list that cannot be locked now is left for
/// the next launch.
nonisolated enum UndoListsLongUnused {

    // MARK: - Computed properties

    static var daysUnused: Int {
        return UndoSwitch.daysKept + UndoFold.deletionGraceDays
    }

    // MARK: - Functions

    /// Removes each of `lists` that is long unused; answers how many went.
    @discardableResult
    static func removeEach(of lists: [UndoJournal]) -> Int {
        var removed: Int = 0
        for list in lists {
            if removeIfLongUnused(list) {
                removed += 1
            }
        }
        return removed
    }

    static func removeIfLongUnused(_ list: UndoJournal) -> Bool {
        var removed: Bool = false
        do {
            try list.withLock(waitingAtMost: 0) { writer in
                if !isLongUnused(writer.fold, in: list) {
                    return
                }
                UndoFoldCache.forget(list.folderURL)
                try FileManager.default.removeItem(at: list.folderURL)
                removed = true
            }
        } catch {
            // Another copy holds the list, or it could not be removed: it is
            // left, and the trail says so once (#1083, Round 30). A removal
            // that succeeds writes nothing: it is housekeeping.
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: UndoErrorsSaid.launchRecovery, step: "removing an unused list", about: nil,
                errorKind: ActivityTrail.errorKind(error), next: "The list is left as it was."
            )
            UndoErrorsSaid.noteOnce(key: list.folderURL.standardizedFileURL.path + "#removing an unused list", line: line)
            return false
        }
        return removed
    }

    static func isLongUnused(_ fold: UndoFold, in list: UndoJournal) -> Bool {
        if !fold.stepsOnTheList.isEmpty || !fold.inFlight.isEmpty {
            return false
        }
        var newest: Date? = fold.newestWrittenAt
        if newest == nil {
            newest = newestModification(under: list.folderURL)
        }
        guard let newest else {
            return false
        }
        let now: Date = list.now()
        if newest > now {
            return false
        }
        return now.timeIntervalSince(newest) > Double(daysUnused) * 86_400
    }

    /// The newest modification time of the list's own files (its lock
    /// left out: taking it is no use of the list).
    static func newestModification(under folder: URL) -> Date? {
        guard let walker = FileManager.default.enumerator(
            at: folder, includingPropertiesForKeys: [.contentModificationDateKey, .isRegularFileKey]
        ) else {
            return nil
        }
        var newest: Date? = nil
        while let item = walker.nextObject() as? URL {
            if item.lastPathComponent == ".lock" {
                continue
            }
            let values: URLResourceValues? = try? item.resourceValues(forKeys: [.contentModificationDateKey, .isRegularFileKey])
            guard let values, values.isRegularFile == true, let modified = values.contentModificationDate else {
                continue
            }
            if newest == nil || modified > newest! {
                newest = modified
            }
        }
        return newest
    }
}
