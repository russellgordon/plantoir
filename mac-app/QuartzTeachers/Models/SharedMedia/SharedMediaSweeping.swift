import Foundation

/// Starts the shared Media store's sweep after every door that removes a
/// backup's zip (#785, 785b-8), so a picture leaves the disk only by
/// `SharedMediaStore.sweep()`, which decides everything by the contract's
/// rule (`backups.sharedMedia.sweepRule`; when it runs is
/// `backups.sharedMedia.sweepRunsWhen`).
///
/// Three doors, each starting exactly ONE sweep: `WorkspaceModel.deleteBackups`
/// after its removals (one backup or several), `CourseArchiver.pruneBackups`
/// after its removals (every saved copy), and `WorkspaceModel.pointAtFolder`
/// when a window opens a working folder (which catches a backup removed in
/// Finder, and gives the later sweeps that the rule's day of waiting needs).
/// The space-cap removals of #1063 will go through the delete door, so the
/// sweep follows them with no code of their own.
///
/// Nothing in the product awaits the task: a delete or a saved copy never
/// waits for a sweep, and the sweep never waits for the store's lock.
nonisolated enum SharedMediaSweeping {

    // MARK: - Stored properties

    /// The sweep started last, so a test can await it. Nothing in the
    /// product reads it.
    nonisolated(unsafe) static var lastStarted: Task<SharedMediaStore.SweepResult, Never>?

    /// How many sweeps have been started, so a test can see one door
    /// starts exactly one. Nothing in the product reads it.
    nonisolated(unsafe) static var startCount: Int = 0

    /// Whether the last sweep ran on the main thread, read by exactly one
    /// test, as `BackupSizes.lastPassRanOnTheMainThread` is: `@concurrent`
    /// can be lost in an edit without anything failing to compile. Nothing
    /// in the product reads it.
    nonisolated(unsafe) static var lastRanOnTheMainThread: Bool?

    /// Called at the moment a sweep is started, before it runs, so a test
    /// can see that a door starts its sweep only after its removals: the
    /// task itself waits for the caller's actor, which would hide a start
    /// moved before the removal loop. Nothing in the product sets it.
    nonisolated(unsafe) static var whenStarting: ((URL) -> Void)?

    // MARK: - Functions

    /// Starts one sweep of the store in `coursesDirectoryURL`, off the main
    /// actor, and returns at once.
    @discardableResult
    static func start(coursesDirectoryURL: URL) -> Task<SharedMediaStore.SweepResult, Never> {
        whenStarting?(coursesDirectoryURL)
        let sweep: Task<SharedMediaStore.SweepResult, Never> = Task {
            return await sweepOffTheMainActor(coursesDirectoryURL: coursesDirectoryURL)
        }
        startCount += 1
        lastStarted = sweep
        return sweep
    }

    @concurrent
    static func sweepOffTheMainActor(coursesDirectoryURL: URL) async -> SharedMediaStore.SweepResult {
        noteTheThread()
        return SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL).sweep()
    }

    /// A synchronous function, so `Thread.isMainThread` can be asked.
    private static func noteTheThread() {
        lastRanOnTheMainThread = Thread.isMainThread
    }
}
