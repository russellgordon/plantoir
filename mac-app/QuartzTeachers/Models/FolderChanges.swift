import Foundation

/// Says when something in one folder changed: a file arrived, was replaced or
/// was taken away. The kernel's own event, through the watch
/// `ScheduledPublishWatcher` uses, never a timer.
///
/// Built for #836: the record of which website builder is ready is written by
/// any launcher, and a scheduled deploy is set or cancelled from several
/// places, another program among them. In both, the file is the event.
@MainActor
final class FolderChanges {

    // MARK: - Stored properties

    /// The folder watched.
    private let folder: URL

    /// The one task reading the watch.
    private var watchTask: Task<Void, Never>?

    // MARK: - Initializer

    init(folder: URL) {
        self.folder = folder
    }

    deinit {
        watchTask?.cancel()
    }

    // MARK: - Functions

    /// Begin watching, making the folder if it is not there. The watch is
    /// armed before this returns, so nothing written afterwards is missed.
    /// Calling it again does nothing.
    func start(whenChanged: @escaping @MainActor () -> Void) {
        if watchTask != nil {
            return
        }
        let folder: URL = self.folder
        let firstWatch: AsyncStream<ScheduledPublishWatcher.Change> = FolderChanges.arm(folder)
        watchTask = Task { @MainActor in
            var changes: AsyncStream<ScheduledPublishWatcher.Change> = firstWatch
            while !Task.isCancelled {
                var folderWentAway: Bool = false
                for await change in changes {
                    if change == .theWatchedThingWentAway {
                        folderWentAway = true
                        break
                    }
                    whenChanged()
                }
                // The stream ended by itself: the folder could not be opened,
                // or this was stopped. Trying again without an event to cause
                // it would be a spin.
                if !folderWentAway {
                    return
                }
                changes = FolderChanges.arm(folder)
                whenChanged()
            }
        }
    }

    /// Stop watching.
    func stop() {
        watchTask?.cancel()
        watchTask = nil
    }

    /// Makes the folder when it is missing, and arms the watch on it.
    private static func arm(_ folder: URL) -> AsyncStream<ScheduledPublishWatcher.Change> {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        return ScheduledPublishWatcher.changes(at: folder, watching: [.write, .delete, .rename])
    }
}
