import AppKit
import UniformTypeIdentifiers
import WebKit

/// The files the circuit simulator saves and opens in the preview (#487).
///
/// A web view inside an app saves nothing by itself: the simulator's File >
/// Save As… is a download, and WebKit drops one that no delegate takes. Here
/// it goes to the system's own save panel, starting in the course's Media
/// folder, where a page's circuit block finds a file by its name. File >
/// Open File… likewise opens nothing until the app shows the open panel.
///
/// Apple, File management, macOS: "a save view can also provide a browsing
/// experience that defaults to a logical location to help people place the
/// saved document where they want."
///
/// The file is downloaded to a temporary place first, because WebKit refuses
/// to write over a file, and the panel has already asked about replacing one.
///
/// Not a step of Edit > Undo: a file a teacher names and places in a save
/// panel is theirs, as the problem report is.
final class CircuitFilePanels: NSObject, WKDownloadDelegate {

    // MARK: - Types

    /// A download under way: where WebKit puts it, and where it goes.
    struct Saving {

        // MARK: - Stored properties

        let downloaded: URL
        let destination: URL
    }

    // MARK: - Stored properties

    /// The section's course folder, where the panels start (its Media).
    var courseFolder: URL?

    /// Told when a file could not be written where the teacher chose.
    var whenNotSaved: () -> Void = {}

    /// Told when a file is where the teacher chose. For the tests.
    var whenSaved: (URL) -> Void = { _ in }

    /// Asks where to save a file of this name. Replaced by a test, which
    /// shows no panel.
    var askWhereToSave: (String, URL?, NSWindow?) async -> URL? = CircuitFilePanels.showTheSavePanel

    /// Asks which files to open. Replaced by a test.
    var askWhatToOpen: (Bool, URL?, NSWindow?) async -> [URL]? = CircuitFilePanels.showTheOpenPanel

    private var underWay: [ObjectIdentifier: Saving] = [:]

    // MARK: - Computed properties

    /// The course's Media, or the course folder when there is no Media.
    var startingFolder: URL? {
        guard let courseFolder else {
            return nil
        }
        let media: URL = courseFolder.appendingPathComponent(CopyCourseFacts.mediaFolderName, isDirectory: true)
        var isFolder: ObjCBool = false
        if FileManager.default.fileExists(atPath: media.path, isDirectory: &isFolder), isFolder.boolValue {
            return media
        }
        return courseFolder
    }

    // MARK: - Functions

    /// The save panel, with the simulator's name for the file. The ending is
    /// always shown, because a circuit block names the whole of it.
    static func savePanel(suggestedName: String, startingIn folder: URL?) -> NSSavePanel {
        let panel: NSSavePanel = NSSavePanel()
        panel.nameFieldStringValue = suggestedName
        panel.directoryURL = folder
        panel.canCreateDirectories = true
        panel.isExtensionHidden = false
        let ending: String = (suggestedName as NSString).pathExtension
        if !ending.isEmpty, let type = UTType(filenameExtension: ending) {
            panel.allowedContentTypes = [type]
            panel.allowsOtherFileTypes = true
        }
        return panel
    }

    static func showTheSavePanel(suggestedName: String, startingIn folder: URL?, on window: NSWindow?) async -> URL? {
        let panel: NSSavePanel = savePanel(suggestedName: suggestedName, startingIn: folder)
        let answer: NSApplication.ModalResponse = await show(panel, on: window)
        return answer == .OK ? panel.url : nil
    }

    static func showTheOpenPanel(severalAllowed: Bool, startingIn folder: URL?, on window: NSWindow?) async -> [URL]? {
        let panel: NSOpenPanel = NSOpenPanel()
        panel.directoryURL = folder
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = severalAllowed
        let answer: NSApplication.ModalResponse = await show(panel, on: window)
        return answer == .OK ? panel.urls : nil
    }

    private static func show(_ panel: NSSavePanel, on window: NSWindow?) async -> NSApplication.ModalResponse {
        if let window {
            return await panel.beginSheetModal(for: window)
        }
        return await panel.begin()
    }

    /// Takes a download the simulator started.
    func take(_ download: WKDownload) {
        download.delegate = self
    }

    // MARK: - Functions: WKDownloadDelegate

    func download(
        _ download: WKDownload, decideDestinationUsing response: URLResponse, suggestedFilename: String
    ) async -> URL? {
        guard let destination = await askWhereToSave(suggestedFilename, startingFolder, download.webView?.window) else {
            return nil
        }
        let downloaded: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-circuit-" + UUID().uuidString)
        underWay[ObjectIdentifier(download)] = Saving(downloaded: downloaded, destination: destination)
        return downloaded
    }

    func downloadDidFinish(_ download: WKDownload) {
        guard let saving = underWay.removeValue(forKey: ObjectIdentifier(download)) else {
            return
        }
        do {
            let contents: Data = try Data(contentsOf: saving.downloaded)
            try contents.write(to: saving.destination, options: .atomic)
            whenSaved(saving.destination)
        } catch {
            whenNotSaved()
        }
        try? FileManager.default.removeItem(at: saving.downloaded)
    }

    func download(_ download: WKDownload, didFailWithError error: any Error, resumeData: Data?) {
        // Cancel in the panel ends the download too, and says nothing.
        guard let saving = underWay.removeValue(forKey: ObjectIdentifier(download)) else {
            return
        }
        try? FileManager.default.removeItem(at: saving.downloaded)
        whenNotSaved()
    }
}
