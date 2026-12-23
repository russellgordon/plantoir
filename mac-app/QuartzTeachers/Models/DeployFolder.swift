import AppKit
import Observation
import SwiftUI

/// How a deploy folder's row reads, and whether a course's deploy folders
/// can be used (#986; `contracts/app-rules.json` →
/// `configurationRules.deployFolderRow`).
struct DeployFolderRow: Equatable {

    // MARK: - Types

    /// How the folder's location is drawn.
    enum Trail: String {
        /// No location to draw: nothing chosen, or a partial location typed
        /// into an older Plantoir.
        case none
        case plain
        /// The last crumb is a folder with a question mark.
        case questioned
    }

    // MARK: - Stored properties

    /// The folder, without spaces around it: what a deploy is handed.
    let path: String

    let trail: Trail

    /// What is said under the trail, or nil for the row's usual caption.
    let line: String?

    // MARK: - Initializer

    init(path rawPath: String) {
        path = rawPath.trimmingCharacters(in: .whitespaces)
        guard let problem = CourseConfiguration.deployFolderProblem(forPath: rawPath) else {
            trail = .plain
            line = nil
            return
        }
        if path.hasPrefix("/") {
            trail = .questioned
            line = CourseSettingsWording.deployFolderGone
        } else {
            trail = .none
            line = problem
        }
    }

    // MARK: - Functions

    /// Whether every folder among `destinations` can be deployed into: the
    /// primary and every additional one, exactly as
    /// `MultiDestinationDeployRunner.refusalReason` checks them. A missing
    /// Cloudflare Account ID is not a folder and is not asked about here.
    static func everyFolderIsUsable(in destinations: [CourseConfiguration.DeployDestination]) -> Bool {
        for destination in destinations where destination.type == "local_folder" {
            if CourseConfiguration.deployFolderProblem(forPath: destination.path) != nil {
                return false
            }
        }
        return true
    }
}

/// Whether a section's deploy folders could be used when last looked at.
/// Looked at when the course's saved destinations change and at the events in
/// `LooksAgainAtDeployFolders`, never on a timer.
@Observable
@MainActor
final class DeployFolderWatch {

    // MARK: - Stored properties

    private(set) var foldersAreUsable: Bool = true

    // MARK: - Functions

    func look(at destinations: [CourseConfiguration.DeployDestination]) {
        let usableNow: Bool = DeployFolderRow.everyFolderIsUsable(in: destinations)
        if usableNow != foldersAreUsable {
            foldersAreUsable = usableNow
        }
    }
}

/// Runs `look` at each event after which a folder may have gone or come back:
/// a window coming to the front (the teacher was in the Finder), and a drive
/// connected or disconnected.
struct LooksAgainAtDeployFolders: ViewModifier {

    // MARK: - Stored properties

    let look: @MainActor () -> Void

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.didBecomeKeyNotification)) { _ in
                look()
            }
            .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didMountNotification)) { _ in
                look()
            }
            .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didUnmountNotification)) { _ in
                look()
            }
    }
}
