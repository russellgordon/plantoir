import Foundation
import Observation

/// Moves a counter when a scheduled deploy is set, changed or cancelled, from
/// any window, by the assistant, by an Undo, or by another program (#836).
/// The jobs are files in one folder, so that folder is what is watched.
@MainActor
@Observable
final class ScheduledDeployJobsWatcher {

    // MARK: - Stored properties

    /// The one for the app, started from `AppDelegate`, never under the suite.
    static let shared: ScheduledDeployJobsWatcher = ScheduledDeployJobsWatcher()

    /// Nothing reads its value: a view names it so that it reads the jobs
    /// again when it moves.
    private(set) var generation: Int = 0

    /// The watch itself.
    @ObservationIgnored private var changes: FolderChanges?

    // MARK: - Functions

    /// Begin watching the folder the jobs are kept in.
    func start(folder: URL = ScheduledDeploy.launchAgentsDirectoryURL()) {
        if changes != nil {
            return
        }
        let watch: FolderChanges = FolderChanges(folder: folder)
        watch.start { [weak self] in
            self?.generation += 1
        }
        changes = watch
    }
}
