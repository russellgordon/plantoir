import Foundation

/// Starts the shared Media store's sweep after every door that removes a
/// backup's zip (#785, 785b-8).
nonisolated enum SharedMediaSweeping {

    // MARK: - Stored properties

    /// The sweep started last, so a test can await it. Nothing in the
    /// product reads it.
    nonisolated(unsafe) static var lastStarted: Task<SharedMediaStore.SweepResult, Never>?

    /// How many sweeps have been started, so a test can see one door
    /// starts exactly one. Nothing in the product reads it.
    nonisolated(unsafe) static var startCount: Int = 0

    /// Whether the last sweep ran on the main thread, read by exactly one
    /// test, as `BackupSizes.lastPassRanOnTheMainThread` is. Nothing in the
    /// product reads it.
    nonisolated(unsafe) static var lastRanOnTheMainThread: Bool?
}
