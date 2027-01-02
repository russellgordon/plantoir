import AppKit
import Observation

/// Asks for a deploy folder with the system's folder chooser, the only way
/// one is ever set (#986).
///
/// The answer is not written from here. It is left in `picked`, and the view
/// on screen THEN takes it and writes it, so a course read again while the
/// chooser was open gets the answer, and one that has gone gets nothing.
@Observable
@MainActor
final class DeployFolderChoice {

    // MARK: - Types

    /// Which of a course's folders is being chosen.
    enum Slot {
        case primary
        case additional
    }

    struct Picked: Equatable {
        let slot: Slot
        let path: String
    }

    // MARK: - Stored properties

    /// The folder being chosen now, or nil with no chooser open. While it is
    /// set, the menu or switch that opened the chooser shows the new choice.
    private(set) var asking: Slot? = nil

    /// A folder chosen and not yet taken by the view.
    private(set) var picked: Picked? = nil

    /// The window the chooser is attached to.
    @ObservationIgnored weak var window: NSWindow? = nil

    /// Shows the chooser and answers with the folder's path, or nil for
    /// Cancel. A test hands in its own.
    @ObservationIgnored private let ask: @MainActor (NSWindow?) async -> String?

    // MARK: - Initializer

    init(ask: @escaping @MainActor (NSWindow?) async -> String? = DeployFolderChoice.askWithTheSystemsChooser) {
        self.ask = ask
    }

    // MARK: - Functions

    /// Opens the chooser for `slot`. Nothing while one is already open.
    @discardableResult
    func choose(for slot: Slot) -> Task<Void, Never>? {
        guard asking == nil else {
            return nil
        }
        asking = slot
        return Task { @MainActor in
            if let path = await ask(window) {
                picked = Picked(slot: slot, path: path)
            } else {
                asking = nil
            }
        }
    }

    /// Hands over the folder chosen, once, and ends the asking.
    func take() -> Picked? {
        guard let answer = picked else {
            return nil
        }
        picked = nil
        asking = nil
        return answer
    }

    /// The system's folder chooser for a deploy folder.
    static func askWithTheSystemsChooser(on window: NSWindow?) async -> String? {
        return await askWithTheSystemsChooser(
            on: window,
            message: "Choose the folder this course's sections deploy into.",
            rule: DeployFolderChooserRule()
        )
    }

    /// The system's folder chooser, as a sheet on `window`. `rule` says what
    /// it greys and what Choose refuses. With no `startingFolder` it opens
    /// where the system last stood.
    static func askWithTheSystemsChooser(
        on window: NSWindow?, message: String?, rule: any NSOpenSavePanelDelegate, startingFolder: URL? = nil
    ) async -> String? {
        let panel: NSOpenPanel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.canCreateDirectories = true
        panel.prompt = "Choose"
        if let message {
            panel.message = message
        }
        if let startingFolder {
            panel.directoryURL = startingFolder
        }
        panel.delegate = rule
        let response: NSApplication.ModalResponse
        if let window {
            response = await panel.beginSheetModal(for: window)
        } else {
            response = await panel.begin()
        }
        // The panel holds its delegate weakly.
        return withExtendedLifetime(rule) {
            if response == .OK {
                return panel.url?.path
            }
            return nil
        }
    }
}

/// What the chooser greys, and what Choose refuses.
///
/// A greyed folder cannot be gone through, so only one that cannot be opened
/// is grey: a school server's top folder is often read-only with the teacher's
/// own folder inside it. One that opens and cannot be written to is refused
/// when Choose is pressed; the chooser says why and stays open.
@MainActor
final class DeployFolderChooserRule: NSObject, NSOpenSavePanelDelegate {

    // MARK: - Functions

    func panel(_ sender: Any, shouldEnable url: URL) -> Bool {
        let fileManager: FileManager = FileManager.default
        // To open a folder is to list it and to go into it.
        return fileManager.isReadableFile(atPath: url.path) && fileManager.isExecutableFile(atPath: url.path)
    }

    func panel(_ sender: Any, validate url: URL) throws {
        if let problem = CourseConfiguration.deployFolderProblem(forPath: url.path) {
            throw CocoaError(.fileWriteNoPermission, userInfo: [NSLocalizedDescriptionKey: problem])
        }
    }
}
