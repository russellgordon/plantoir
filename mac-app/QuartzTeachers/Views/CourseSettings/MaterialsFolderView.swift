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
            location: location,
            trail: DeployFolderLooks.shared.row(forFolder: location.path).trail,
            hold: materialsLooks.hold(ofCourseAt: course.directoryURL),
            course: course.displayCode
        )
    }

    /// The looks the menus read, so that the row says why they are greyed.
    private var materialsLooks: MaterialsLooks {
        return workspace?.materialsLooks ?? MaterialsLooks.shared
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
        let courseDirectory: URL = course.directoryURL
        let usual: DeployFolderChoice = DeployFolderChoice(ask: { (window: NSWindow?) in
            let rule: MaterialsFolderChooserRule = MaterialsFolderChooserRule(
                coursesFolder: courseDirectory.deletingLastPathComponent()
            )
            let now: MaterialsFolder.Location = MaterialsFolder.location(courseDirectory: courseDirectory)
            return await DeployFolderChoice.askWithTheSystemsChooser(
                on: window, message: nil, rule: rule, startingFolder: rule.startingFolder(besideTheFolderAt: now.path)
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
        // A course with an edit not saved stays the same `Course` after one.
        .onChange(of: workspace?.undoResultsShown) {
            readAgain()
        }
        // Put It Back has been answered.
        .onChange(of: session.putBackOffer) {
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
        materialsLooks.look(atCourse: course.directoryURL)
    }

    private func takeTheChosenFolder() {
        guard let picked = folderChoice.take() else {
            return
        }
        isWriting = true
        Task { @MainActor in
            await MaterialsFolderView.write(
                {
                    try await MaterialsFolder.choose(picked.path, for: course, on: CalendarDay.today())
                },
                for: course, session: session
            )
            isWriting = false
            readAgain()
        }
    }

    /// Makes the change, and says what kept it from being made as the page
    /// does for its other settings (`savingSettings.whenAChangeIsWritten`): a
    /// failure is tried once more, and a change refused for another one, or
    /// stopped part way, has its own words.
    static func write(
        _ change: () async throws -> Void, for course: Course, session: CourseSettingsSession, isSecondTry: Bool = false
    ) async {
        do {
            try await change()
            if !session.canTryAgain {
                session.saveProblem = nil
            }
            ActivityTrail.note(.settingsSaved, course.code + " — chose the folder for materials")
        } catch JournaledStepError.couldNotFinish(let seq, _) {
            session.putBackOffer = SettingPutBackOffer(seq: seq, setting: "course settings", valueBefore: nil)
            noteNotSaved(course, "stopped part way, offered to put back")
        } catch {
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                // With Try Again on screen the row is about a setting that
                // waits. This change does not wait: it is chosen again.
                if !session.canTryAgain {
                    session.saveProblem = RefusedForAnotherChange.said(RefusedForAnotherChange.saveCourseSettings(
                        course: course.displayCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                    ))
                }
                noteNotSaved(course, error.localizedDescription)
            } else if isSecondTry {
                session.couldNotBeSaved = true
                noteNotSaved(course, "tried twice — " + error.localizedDescription)
            } else {
                await write(change, for: course, session: session, isSecondTry: true)
            }
        }
    }

    private static func noteNotSaved(_ course: Course, _ why: String) {
        ActivityTrail.note(
            .settingsCouldNotBeSaved, "could not save the folder for materials of " + course.code + " — " + why
        )
    }
}

/// What the materials folder's chooser greys: the courses folder and all that
/// is in it, because a file kept there can reach a class website; a folder
/// that holds the courses, because its copies would hold them too; what the
/// website builder cannot reach, because it makes the PDFs; and a folder that
/// cannot be opened.
///
/// The system greys the Choose button too while the chooser stands in a grey
/// folder: measured for a typed path, a folder dropped on the chooser and a
/// link (`documentation/09-mac-app.md`). Apple does not promise it, so a
/// folder inside the courses, or that holds them, is refused in words as well.
@MainActor
final class MaterialsFolderChooserRule: NSObject, NSOpenSavePanelDelegate {

    // MARK: - Stored properties

    private let coursesFolder: URL

    private let homeFolder: URL

    private let canonicalHome: String

    private let canonicalCourses: String

    private let usualRule: DeployFolderChooserRule = DeployFolderChooserRule()

    // MARK: - Initializer

    init(coursesFolder: URL, homeFolder: URL = WorkingFolderReach.homeFolder) {
        self.coursesFolder = coursesFolder
        self.homeFolder = homeFolder
        canonicalHome = WorkingFolderReach.diskSpelling(homeFolder.path)
        canonicalCourses = WorkingFolderReach.diskSpelling(coursesFolder.path)
    }

    // MARK: - Functions

    func panel(_ sender: Any, shouldEnable url: URL) -> Bool {
        return canBeStoodIn(url) && !holdsTheCourses(url)
    }

    /// A grey folder can still be stood in, and a folder inside it chosen:
    /// measured, as the class's note says.
    private func canBeStoodIn(_ url: URL) -> Bool {
        if isInside(coursesFolder, url) || !isReachedByTheWebsiteBuilder(url) {
            return false
        }
        return usualRule.panel(self, shouldEnable: url)
    }

    /// The folder that holds the one in use, or the working folder when that
    /// is gone or grey. Left alone the system opens where its last chooser
    /// stood, and there every folder may be grey, with Choose too.
    func startingFolder(besideTheFolderAt path: String) -> URL {
        let holder: URL = URL(fileURLWithPath: path).deletingLastPathComponent()
        if canBeStoodIn(holder) {
            return holder
        }
        return coursesFolder.deletingLastPathComponent()
    }

    func panel(_ sender: Any, validate url: URL) throws {
        if isInside(coursesFolder, url) {
            throw CocoaError(
                .fileWriteNoPermission,
                userInfo: [NSLocalizedDescriptionKey: CourseSettingsWording.materialsFolderInsideACourse]
            )
        }
        if holdsTheCourses(url) {
            throw CocoaError(
                .fileWriteNoPermission,
                userInfo: [NSLocalizedDescriptionKey: CourseSettingsWording.materialsFolderHoldsTheCourses]
            )
        }
        try usualRule.panel(sender, validate: url)
    }

    /// The working folder, or one it is in.
    private func holdsTheCourses(_ url: URL) -> Bool {
        return isInside(url, coursesFolder) || isInside(
            URL(fileURLWithPath: WorkingFolderReach.diskSpelling(url.path)), URL(fileURLWithPath: canonicalCourses)
        )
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
