import Foundation

/// Starts the shared Media store's sweep after every door that removes a
/// backup's zip (#785, 785b-8), so a picture leaves the disk only by
/// `SharedMediaStore.sweep()`, which decides everything by the contract's
/// rule (`backups.sharedMedia.sweepRule`; when it runs is
/// `backups.sharedMedia.sweepRunsWhen`).
///
/// Four doors, each starting exactly ONE sweep: `WorkspaceModel.deleteBackups`
/// after its removals (one backup or several), `CourseArchiver.pruneBackups`
/// after its removals (every saved copy), `BackupSpaceKeeper` when its pass
/// removed something (#1063), and `WorkspaceModel.pointAtFolder`
/// when a window opens a working folder (which catches a backup removed in
/// Finder, and gives the later sweeps that the rule's day of waiting needs; one more
/// follows when that opening's pruning deleted a backup, #1145).
///
/// Nothing in the product awaits the task: a delete or a saved copy never
/// waits for a sweep, and the sweep never waits for the store's lock.
nonisolated enum SharedMediaSweeping {

    // MARK: - Stored properties

    // The four test seams exist only in a Debug build, so a Release build
    // cannot hold or call them (785b-8 review 1, L3).
    #if DEBUG
    /// The sweep started last, so a test can await it. Nothing in the
    /// product reads it.
    nonisolated static let lastStartedSeam: LockedValue<Task<SharedMediaStore.SweepResult, Never>?> = LockedValue(nil)

    /// `lastStartedSeam`'s value, read and written under its lock (#1094).
    nonisolated static var lastStarted: Task<SharedMediaStore.SweepResult, Never>? {
        get {
            return lastStartedSeam.value
        }
        set {
            lastStartedSeam.value = newValue
        }
    }

    /// How many sweeps have been started, so a test can see one door
    /// starts exactly one. Nothing in the product reads it.
    nonisolated static let startCountSeam: LockedValue<Int> = LockedValue(0)

    /// `startCountSeam`'s value, read and written under its lock (#1094).
    nonisolated static var startCount: Int {
        get {
            return startCountSeam.value
        }
        set {
            startCountSeam.value = newValue
        }
    }

    /// Whether the last sweep ran on the main thread, read by exactly one
    /// test: `@concurrent` can be lost in an edit without anything failing
    /// to compile. Nothing
    /// in the product reads it.
    nonisolated static let lastRanOnTheMainThreadSeam: LockedValue<Bool?> = LockedValue(nil)

    /// `lastRanOnTheMainThreadSeam`'s value, read and written under its lock (#1094).
    nonisolated static var lastRanOnTheMainThread: Bool? {
        get {
            return lastRanOnTheMainThreadSeam.value
        }
        set {
            lastRanOnTheMainThreadSeam.value = newValue
        }
    }

    /// Called at the moment a sweep is started, before it runs, so a test
    /// can see that a door starts its sweep only after its removals: the
    /// task runs on the global executor and can race the removal loop, so
    /// a start moved before the loop can still find the zip gone. Nothing
    /// in the product sets it.
    nonisolated static let whenStartingSeam: LockedValue<(@Sendable (URL) -> Void)?> = LockedValue(nil)

    /// `whenStartingSeam`'s value, read and written under its lock (#1094).
    nonisolated static var whenStarting: (@Sendable (URL) -> Void)? {
        get {
            return whenStartingSeam.value
        }
        set {
            whenStartingSeam.value = newValue
        }
    }
    #endif

    // MARK: - Functions

    /// Starts one sweep of the store in `coursesDirectoryURL`, off the main
    /// actor, and returns at once.
    @discardableResult
    static func start(coursesDirectoryURL: URL) -> Task<SharedMediaStore.SweepResult, Never> {
        #if DEBUG
        whenStarting?(coursesDirectoryURL)
        #endif
        let sweep: Task<SharedMediaStore.SweepResult, Never> = Task {
            return await sweepOffTheMainActor(coursesDirectoryURL: coursesDirectoryURL)
        }
        #if DEBUG
        startCountSeam.change { (count: inout Int) -> Void in
            count += 1
        }
        lastStarted = sweep
        #endif
        return sweep
    }

    /// One sweep of the store in `coursesDirectoryURL`, always off the main
    /// actor (`@concurrent`), so a large store never holds up the window.
    @concurrent
    static func sweepOffTheMainActor(coursesDirectoryURL: URL) async -> SharedMediaStore.SweepResult {
        noteTheThread()
        return SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL).sweep()
    }

    /// A synchronous function, so `Thread.isMainThread` can be asked.
    private static func noteTheThread() {
        #if DEBUG
        lastRanOnTheMainThread = Thread.isMainThread
        #endif
    }
}
