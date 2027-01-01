import Foundation
import Observation

/// Moves a counter when a scheduled deploy is set, changed or cancelled, from
/// any window, by the assistant, by an Undo, or by another program (#836).
/// The waiting deploys are files in one folder, and any a released version
/// set are in another (#1062), so those two folders are what is watched.
@MainActor
@Observable
final class ScheduledDeployJobsWatcher {

    // MARK: - Stored properties

    /// The one for the app, started from `AppDelegate`, never under the suite.
    static let shared: ScheduledDeployJobsWatcher = ScheduledDeployJobsWatcher()

    /// Nothing reads its value: a view names it so that it reads the jobs
    /// again when it moves.
    private(set) var generation: Int = 0

    /// The watches themselves, one for each folder.
    @ObservationIgnored private var watches: [FolderChanges] = []

    // MARK: - Functions

    /// Begin watching the folders the scheduled deploys are kept in.
    func start(
        folders: [URL] = [ScheduledDeploy.waitingDeploysDirectoryURL(), ScheduledDeploy.launchAgentsDirectoryURL()]
    ) {
        if !watches.isEmpty {
            return
        }
        for folder in folders {
            let watch: FolderChanges = FolderChanges(folder: folder)
            watch.start { [weak self] in
                self?.generation += 1
            }
            watches.append(watch)
        }
    }
}
