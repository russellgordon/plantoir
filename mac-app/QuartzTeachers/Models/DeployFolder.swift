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

    /// `isUsable` is what the last look at the folder found, or nil before
    /// the first one has answered. It is never asked for here, because the
    /// disk may take half a minute to answer.
    init(path rawPath: String, isUsable: Bool?) {
        path = rawPath.trimmingCharacters(in: .whitespaces)
        if let problem = CourseConfiguration.deployFolderLocationProblem(forPath: rawPath) {
            trail = .none
            line = problem
        } else if isUsable == false {
            trail = .questioned
            line = CourseSettingsWording.deployFolderGone
        } else {
            trail = .plain
            line = nil
        }
    }
}

/// What was found the last time each deploy folder was looked at, one answer
/// for the whole app: the settings row, the section's Deploy and the offer
/// after an Undo all read it here.
///
/// The disk is asked off the main actor, because a network drive that has
/// stopped answering can hold the question for half a minute. Meanwhile the
/// last answer stands. One look at a folder runs at a time.
@Observable
@MainActor
final class DeployFolderLooks {

    // MARK: - Stored properties

    static let shared: DeployFolderLooks = DeployFolderLooks()

    /// The same looks, asking of each window's working folder only whether
    /// its drive is connected (#1068, ruling 225.5): false is a drive that is
    /// not, and a folder gone for any other reason still answers true.
    static let workingFolderDrives: DeployFolderLooks = DeployFolderLooks(folderIsUsable: { path in
        return !RememberedFolder.volumeIsMissing(for: path)
    })

    /// Whether each folder looked at could be used, by its path.
    private(set) var usableFolders: [String: Bool] = [:]

    /// The folders being looked at now.
    @ObservationIgnored private var beingLookedAt: Set<String> = []

    /// Folders asked about again while a look was running. That look may have
    /// started before the drive came back, so another follows it.
    @ObservationIgnored private var askedAgain: Set<String> = []

    /// Asks the disk about one folder. A test hands in its own.
    @ObservationIgnored private let folderIsUsable: @Sendable (String) -> Bool

    // MARK: - Initializer

    init(folderIsUsable: @escaping @Sendable (String) -> Bool = DeployFolderLooks.askTheDisk) {
        self.folderIsUsable = folderIsUsable
    }

    // MARK: - Functions

    nonisolated static func askTheDisk(path: String) -> Bool {
        return CourseConfiguration.deployFolderProblem(forPath: path) == nil
    }

    /// Looks at a folder again and returns at once; the answer arrives in
    /// `usableFolders`.
    func look(atFolder rawPath: String) {
        if CourseConfiguration.deployFolderLocationProblem(forPath: rawPath) != nil {
            return
        }
        let path: String = rawPath.trimmingCharacters(in: .whitespaces)
        if beingLookedAt.contains(path) {
            askedAgain.insert(path)
            return
        }
        beingLookedAt.insert(path)
        Task { @MainActor in
            var isUsable: Bool = await answer(forFolder: path)
            while askedAgain.remove(path) != nil {
                isUsable = await answer(forFolder: path)
            }
            beingLookedAt.remove(path)
            if usableFolders[path] != isUsable {
                usableFolders[path] = isUsable
            }
        }
    }

    /// The disk's answer, waited for off the main actor.
    private func answer(forFolder path: String) async -> Bool {
        let folderIsUsable: @Sendable (String) -> Bool = self.folderIsUsable
        return await Task.detached(priority: .userInitiated) {
            return folderIsUsable(path)
        }.value
    }

    /// How a folder's row reads, by the last answer.
    func row(forFolder rawPath: String) -> DeployFolderRow {
        let path: String = rawPath.trimmingCharacters(in: .whitespaces)
        return DeployFolderRow(path: rawPath, isUsable: usableFolders[path])
    }

    /// Whether the last look found the drive of the folder at `rawPath` not
    /// connected. False before the first look has answered.
    func driveIsAway(ofFolder rawPath: String) -> Bool {
        return usableFolders[rawPath.trimmingCharacters(in: .whitespaces)] == false
    }

    /// Whether every folder among `destinations` can be deployed into: the
    /// primary and every additional one, as
    /// `MultiDestinationDeployRunner.refusalReason` checks them. A folder not
    /// yet answered for counts as usable; the press asks for itself. A missing
    /// Cloudflare Account ID is not a folder and is not asked about here.
    func everyFolderIsUsable(in destinations: [CourseConfiguration.DeployDestination]) -> Bool {
        for destination in destinations where destination.type == "local_folder" {
            if row(forFolder: destination.path).trail != .plain {
                return false
            }
        }
        return true
    }
}

/// The deploy folders of the course a section page shows. They are looked at
/// when the course's saved destinations change and at the events in
/// `LooksAgainAtDeployFolders`, never on a timer.
@Observable
@MainActor
final class DeployFolderWatch {

    // MARK: - Stored properties

    /// The destinations last looked at. An answer about a folder the course
    /// no longer deploys to is not read.
    private var destinations: [CourseConfiguration.DeployDestination] = []

    private let looks: DeployFolderLooks

    // MARK: - Computed properties

    var foldersAreUsable: Bool {
        return looks.everyFolderIsUsable(in: destinations)
    }

    // MARK: - Initializer

    init(looks: DeployFolderLooks = DeployFolderLooks.shared) {
        self.looks = looks
    }

    // MARK: - Functions

    func look(at newDestinations: [CourseConfiguration.DeployDestination]) {
        if destinations != newDestinations {
            destinations = newDestinations
        }
        for destination in newDestinations where destination.type == "local_folder" {
            looks.look(atFolder: destination.path)
        }
    }
}

/// Runs `look` at each event after which a folder may have gone or come back
/// (a deploy folder, or any folder of a trail):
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
