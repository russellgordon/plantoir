import Foundation

/// Recovery at every launch (#899 u7-10, U7c with U7e): when Plantoir
/// starts, before the Edit menu can offer anything, the list's recovery
/// runs once over the whole list, in the mode the switch says, off the main
/// actor. It settles every step a process that is gone left in flight: a
/// page write, a replacement pair (u7-7a), a section restore (u7-6b) and
/// every other kind recovery knows. Live, it repairs (`UndoRecovery.
/// recoverAndRederive`, the re-derivation of what it settled included); in
/// shadow it only records what it found and never writes into a working
/// folder (`UndoMode.shadow`).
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

    // MARK: - Computed properties

    /// Whether this launch's recovery has been started.
    static var isStarted: Bool {
        return running != nil
    }

    // MARK: - Functions

    /// The call `applicationDidFinishLaunching` makes: the app's own list,
    /// in the switch's mode. Nothing at all under the test host.
    static func startAtLaunch(isRunningTests: Bool = WorkspaceModel.isRunningTests) {
        if isRunningTests {
            return
        }
        UndoLaunchRecovery.start(
            journal: UndoJournalLocation.standardJournal(),
            mode: UndoSwitch.currentMode,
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
        mode: UndoMode,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) -> Task<Void, Never> {
        if let running {
            return running
        }
        let task: Task<Void, Never> = Task { @MainActor in
            await UndoLaunchRecovery.recover(journal, mode: mode, resolveRoot: resolveRoot)
            UndoLaunchRecovery.hasRun = true
        }
        running = task
        return task
    }

    /// Returns once this launch's recovery has run; at once when it has,
    /// or when none was started (under the test host).
    static func untilItHasRun() async {
        guard let running else {
            return
        }
        await running.value
    }

    /// Recovery itself, off the main actor. Live: under the list's lock,
    /// then each settled step's re-derivation with the lock released.
    /// Shadow: under the lock, recorded only. A list that cannot be locked
    /// now is left for the next action's recovery, as always.
    @concurrent
    nonisolated static func recover(
        _ journal: UndoJournal,
        mode: UndoMode,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async {
        if mode == .live {
            await UndoRecovery.recoverAndRederive(journal, resolveRoot: resolveRoot)
            return
        }
        // Remembered as every shadow caller's is, so a lock shadow gave up
        // on costs the next shadow attempt no wait (the review of u7-8 to
        // u7-10, C-L2).
        _ = try? journal.withLock(inShadow: true) { writer -> [UndoRecoveryResult] in
            return UndoRecovery.run(writer, mode: .shadow, resolveRoot: resolveRoot)
        }
    }

    /// For tests: forgets this launch's recovery, so the next `start` runs
    /// one.
    static func forgetForATest() {
        running = nil
        hasRun = false
    }
}
