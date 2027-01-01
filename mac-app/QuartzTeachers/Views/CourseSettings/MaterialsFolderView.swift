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
    @State private var path: String = ""

    @State private var isWriting: Bool = false

    /// Asks with the system's chooser. The deploy folder's own way: the
    /// answer is written by the view on screen when it comes.
    @State private var folderChoice: DeployFolderChoice

    @Environment(WorkspaceModel.self) private var workspace: WorkspaceModel?

    // MARK: - Computed properties

    private var shown: MaterialsFolderRow {
        return MaterialsFolderRow(trail: DeployFolderLooks.shared.row(forFolder: path).trail)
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
            path: path,
            trail: shown.trail,
            line: shown.line,
            caption: shown.caption,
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
        let remembered: String = MaterialsFolder.path(courseDirectory: course.directoryURL)
        if remembered != path {
            path = remembered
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
/// is in it, because a file kept there can reach a class website, and a folder
/// that cannot be opened.
///
/// The chooser may open standing inside the courses folder, where Choose with
/// nothing selected means that folder; Choose then says why not.
@MainActor
final class MaterialsFolderChooserRule: NSObject, NSOpenSavePanelDelegate {

    // MARK: - Stored properties

    private let coursesFolder: URL

    private let usualRule: DeployFolderChooserRule = DeployFolderChooserRule()

    // MARK: - Initializer

    init(coursesFolder: URL) {
        self.coursesFolder = coursesFolder
    }

    // MARK: - Functions

    func panel(_ sender: Any, shouldEnable url: URL) -> Bool {
        return !isInsideTheCourses(url) && usualRule.panel(sender, shouldEnable: url)
    }

    func panel(_ sender: Any, validate url: URL) throws {
        if isInsideTheCourses(url) {
            throw CocoaError(
                .fileWriteNoPermission,
                userInfo: [NSLocalizedDescriptionKey: CourseSettingsWording.materialsFolderInsideACourse]
            )
        }
        try usualRule.panel(sender, validate: url)
    }

    private func isInsideTheCourses(_ url: URL) -> Bool {
        let folderParts: [String] = coursesFolder.standardizedFileURL.pathComponents
        let parts: [String] = url.standardizedFileURL.pathComponents
        return parts.starts(with: folderParts)
    }
}
