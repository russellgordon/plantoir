import Foundation

/// #1071 D4a's review, MEDIUM 1: an Undo or Redo Deploy cut off by a crash
/// or Force Quit after a website was set is finished or set back by the same
/// recovery as any step, through the web host. It runs in the background
/// after the launch's (or a folder opening's, or an action's) own recovery,
/// so nothing waits for a host: not the launch, not the first window, not a
/// reading. When the host cannot be reached, the step is left in flight and
/// tried again at the next launch, opening or change.
nonisolated enum UndoWebsiteRecovery {

    // MARK: - Stored properties

    /// Makes the host recovery reads: set by the app at launch, never under
    /// the test host (no test reaches a real host); a test sets a fake.
    nonisolated(unsafe) private static var makeHost: (@Sendable () -> UndoWebsiteHost)?

    /// The lists a background settling is running on, by folder path.
    nonisolated(unsafe) private static var settling: Set<String> = []

    private static let guardLock: NSLock = NSLock()

    // MARK: - Functions

    static func useHost(_ make: (@Sendable () -> UndoWebsiteHost)?) {
        guardLock.lock()
        makeHost = make
        guardLock.unlock()
    }

    static func host() -> UndoWebsiteHost? {
        guardLock.lock()
        let make: (@Sendable () -> UndoWebsiteHost)? = makeHost
        guardLock.unlock()
        guard let make else {
            return nil
        }
        return make()
    }

    /// Whether `journal` holds a step in flight, whose process is gone,
    /// that sets a website.
    static func holdsACutOffWebsiteStep(_ journal: UndoJournal) -> Bool {
        guard let fold = try? journal.read() else {
            return false
        }
        for record in fold.stepsOnTheList where record.isReadable && record.phase.isInFlight {
            guard let process = record.process, !journal.processIsAlive(process) else {
                continue
            }
            for op in record.step.ops {
                if op.knownKind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target) {
                    return true
                }
            }
        }
        return false
    }

    /// Settles each such step through the host, holding its lease as any
    /// recovery does. Returns how many steps it settled.
    @discardableResult
    @concurrent
    static func settle(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> Int {
        guard let host = host(), holdsACutOffWebsiteStep(journal) else {
            return 0
        }
        return await UndoRecoveryLeases.recoverHolding(
            journal, resolveRoot: resolveRoot, places: UndoMovePlaces(website: host)
        )
    }

    /// `settle` in the background, awaited by nothing; one at a time per
    /// list.
    static func startSettling(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) {
        let key: String = journal.folderURL.path
        guardLock.lock()
        let hasAHost: Bool = makeHost != nil
        let alreadyRunning: Bool = settling.contains(key)
        if hasAHost && !alreadyRunning {
            settling.insert(key)
        }
        guardLock.unlock()
        if !hasAHost || alreadyRunning {
            return
        }
        Task.detached {
            await UndoWebsiteRecovery.settle(journal, resolveRoot: resolveRoot)
            UndoWebsiteRecovery.finishedSettling(key)
        }
    }

    /// Only for tests: forgets when `journal`'s settling may try again.
    static func forgetTheSchedule(of journal: UndoJournal) {
    }

    static func finishedSettling(_ key: String) {
        guardLock.lock()
        settling.remove(key)
        guardLock.unlock()
    }
}
