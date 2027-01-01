import AppKit
import SwiftUI

/// The row at the end of Course Settings' Printing: the folder where an
/// assistant puts the materials it makes for this course (#1257).
struct MaterialsFolderView: View {

    // MARK: - Stored properties

    let course: Course

    let session: CourseSettingsSession

    /// The working folder's drive is away, so nothing can be written.
    let folderIsAway: Bool

    /// The folder as last read from the course.
    @State private var location: MaterialsFolder.Location

    @State private var isWriting: Bool = false

    /// Asks with the system's chooser. The deploy folder's own way: the
    /// answer is written by the view on screen when it comes.
    @State private var folderChoice: DeployFolderChoice

    @Environment(WorkspaceModel.self) private var workspace: WorkspaceModel?

    // MARK: - Computed properties

    private var shown: MaterialsFolderRow {
        return MaterialsFolderRow(
            location: location, trail: DeployFolderLooks.shared.row(forFolder: location.path).trail
        )
    }

    /// While something else changes the whole course, or a folder is being
    /// written, another cannot be.
    private var chooseWaits: Bool {
        return folderIsAway || isWriting || course.settingsWaitForAnotherAction
    }

    // MARK: - Initializer

    /// A test hands in its own `folderChoice`.
    init(course: Course, session: CourseSettingsSession, folderIsAway: Bool, folderChoice: DeployFolderChoice? = nil) {
        self.course = course
        self.session = session
        self.folderIsAway = folderIsAway
        _location = State(initialValue: MaterialsFolder.defaultLocation(courseDirectory: course.directoryURL))
        let coursesFolder: URL = course.directoryURL.deletingLastPathComponent()
        let usual: DeployFolderChoice = DeployFolderChoice(ask: { (window: NSWindow?) in
            return await DeployFolderChoice.askWithTheSystemsChooser(
                on: window, message: nil, rule: MaterialsFolderChooserRule(coursesFolder: coursesFolder)
            )
        })
        _folderChoice = State(initialValue: folderChoice ?? usual)
    }

    // MARK: - Body

    var body: some View {
        ChosenFolderRow(
            label: CourseSettingsWording.materialsFolderLabel,
            path: location.path,
            trail: shown.trail,
            line: shown.line,
            caption: CourseSettingsWording.materialsFolderCaption,
            chooseIdentifier: "materialsFolderChooseButton",
            trailIdentifier: "materialsFolderTrail",
            problemIdentifier: "materialsFolderProblem",
            chooseWaits: chooseWaits,
            choose: {
                folderChoice.choose(for: .primary)
            }
        )
        // An assistant writes the same file, so it is read again whenever the
        // teacher may be coming back from one, and after every Undo.
        .onChange(of: ObjectIdentifier(course), initial: true) {
            readAgain()
        }
        .onChange(of: workspace?.undoResultsShown) {
            readAgain()
        }
        .modifier(LooksAgainAtDeployFolders {
            readAgain()
        })
        .onChange(of: folderChoice.picked) {
            takeTheChosenFolder()
        }
        .background(WindowAccessor { window in
            folderChoice.window = window
        })
    }

    // MARK: - Functions

    private func readAgain() {
        let remembered: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: course.directoryURL)
        if remembered != location {
            location = remembered
        }
    }

    private func takeTheChosenFolder() {
        guard let picked = folderChoice.take() else {
            return
        }
        isWriting = true
        Task { @MainActor in
            do {
                try await MaterialsFolder.choose(picked.path, for: course, on: CalendarDay.today())
                ActivityTrail.note(.settingsSaved, course.code + " — chose the folder for materials")
            } catch {
                session.couldNotBeSaved = true
                ActivityTrail.note(
                    .settingsCouldNotBeSaved,
                    "could not save the folder for materials of " + course.code + " — " + error.localizedDescription
                )
            }
            isWriting = false
            readAgain()
        }
    }
}

/// What the materials folder's chooser greys: the courses folder and all that
/// is in it, because a file kept there can reach a class website; what the
/// website builder cannot reach, because it makes the PDFs; and a folder that
/// cannot be opened.
///
/// The system greys the Choose button too while the chooser stands in a grey
/// folder, so nothing here has to be refused in words.
@MainActor
final class MaterialsFolderChooserRule: NSObject, NSOpenSavePanelDelegate {

    // MARK: - Stored properties

    private let coursesFolder: URL

    private let homeFolder: URL

    private let canonicalHome: String

    private let usualRule: DeployFolderChooserRule = DeployFolderChooserRule()

    // MARK: - Initializer

    init(coursesFolder: URL, homeFolder: URL = WorkingFolderReach.homeFolder) {
        self.coursesFolder = coursesFolder
        self.homeFolder = homeFolder
        canonicalHome = WorkingFolderReach.diskSpelling(homeFolder.path)
    }

    // MARK: - Functions

    func panel(_ sender: Any, shouldEnable url: URL) -> Bool {
        if isInside(coursesFolder, url) || !isReachedByTheWebsiteBuilder(url) {
            return false
        }
        return usualRule.panel(sender, shouldEnable: url)
    }

    func panel(_ sender: Any, validate url: URL) throws {
        try usualRule.panel(sender, validate: url)
    }

    private func isInside(_ folder: URL, _ url: URL) -> Bool {
        let folderParts: [String] = folder.standardizedFileURL.pathComponents
        let parts: [String] = url.standardizedFileURL.pathComponents
        return parts.starts(with: folderParts)
    }

    /// Asked for every folder the chooser draws, so the disk is asked its
    /// spelling only when the path as written is not in the home folder.
    private func isReachedByTheWebsiteBuilder(_ url: URL) -> Bool {
        if isInside(homeFolder, url) {
            return true
        }
        return WorkingFolderReach.isInside(
            canonicalFolderPath: WorkingFolderReach.diskSpelling(url.path), canonicalHomePath: canonicalHome
        )
    }
}
