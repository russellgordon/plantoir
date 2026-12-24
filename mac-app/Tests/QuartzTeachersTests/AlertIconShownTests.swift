import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Plantoir's icon on the alerts themselves (ruling 221.1), read from the
/// panel macOS puts up: the app's own screens, off the displays, each with
/// one of its alerts open. `AlertLookTests` checks the table and the source;
/// this checks what `AlertLook.swift` makes the system draw.
@MainActor
final class AlertIconShownTests: XCTestCase {

    // MARK: - Types

    /// One alert drawn on a page of its own, with the caution triangle: no
    /// SwiftUI alert of the app has it, and `alertLook` still answers for it.
    struct CriticalPage: View {

        // MARK: - Stored properties

        @State var isShown: Bool = true

        // MARK: - Body

        var body: some View {
            Color.white
                .alert("Delete the new website too?", isPresented: $isShown) {
                    Button("OK") {
                    }
                } message: {
                    Text("Undo can’t bring it back.")
                }
                .alertLook(.deleteTheNewWebsiteToo)
        }
    }

    // MARK: - Stored properties

    var folders: [URL] = []
    var screens: [ScreenUnderTest] = []
    var sheetHosts: [SheetHost] = []
    var settingsSuiteName: String = ""

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "alert-icon-trail")
        settingsSuiteName = "AlertIconShownTests-" + UUID().uuidString
    }

    override func tearDown() async throws {
        for screen in screens {
            screen.close()
        }
        for host in sheetHosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        for folder in folders {
            try? FileManager.default.removeItem(at: folder)
        }
        UserDefaults.standard.removePersistentDomain(forName: settingsSuiteName)
    }

    /// Runs the run loop until `window` has a sheet, and hands it back.
    func alert(on window: NSWindow, _ what: String) throws -> NSWindow {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while window.attachedSheet == nil && Date() < end {
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return try XCTUnwrap(window.attachedSheet, what + " did not open")
    }

    /// The real sidebar, over an empty working folder of its own.
    func sidebar() throws -> (workspace: WorkspaceModel, window: NSWindow) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        folders.append(made.root)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        let screen: ScreenUnderTest = ScreenUnderTest(showing: SidebarView().environment(workspace))
        screens.append(screen)
        return (workspace: workspace, window: screen.window)
    }

    /// "Could not restore", on the sidebar's window.
    func couldNotRestoreAlert() throws -> NSWindow {
        let made = try sidebar()
        made.workspace.restoreProblem = "The folder could not be moved."
        return try alert(on: made.window, "Could not restore")
    }

    /// The question about a backup on a drive with no Trash.
    func deleteABackupAlert() throws -> NSWindow {
        let made = try sidebar()
        made.workspace.backupDeleteForGoodRequest = BackupItem(
            courseCode: "ICS3U", backedUpAt: Date(),
            fileURL: URL(fileURLWithPath: "/pretend/ICS3U backup.zip"), maker: .teacher
        )
        return try alert(on: made.window, "the question about a backup")
    }

    /// A change that could not be saved, over the real sheet of the Section
    /// menu.
    func alertOverASheet() throws -> NSWindow {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        folders.append(made.root)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1,
            title: AssistWording.menuPublishPagesTitle(course: "ICS3U", section: "1"), item: .publishPages
        )
        let host: SheetHost = SheetHost(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
            }
        ))
        sheetHosts.append(host)
        let sheet: NSWindow = try XCTUnwrap(host.sheet, "the sheet did not open")
        model.show(finished: StoppedChangeAlertTests.stopped(outcome: SaveThatStopped(
            title: SaveThatStopped.Wording.published("Unit 3", several: false), row: nil
        )))
        return try alert(on: sheet, "the alert over the sheet")
    }

    /// "Stop the deploy?", asked by the real progress panel.
    func stopTheDeployAlert() throws -> NSWindow {
        let runner: ScriptRunner = ScriptRunner()
        runner.milestones = TaskMilestones.preview
        runner.isRunning = true
        let screen: ScreenUnderTest = ScreenUnderTest(showing: TaskProgressView(
            runner: runner,
            title: "Deploying ICS3U Section 1",
            showingDetailsForTesting: false,
            takesTheCancelKeys: false,
            stopQuestion: .deploy,
            settings: AppSettings(store: .suite(name: settingsSuiteName)),
            onCancel: {
            }
        ))
        screens.append(screen)
        screen.press("taskCancelButton")
        return try alert(on: screen.window, "Stop the deploy?")
    }

    /// The largest picture drawn in `alert`, or nil when it shows none. The
    /// system hides the icon's view, or leaves it out, when it shows no icon.
    static func icon(in alert: NSWindow) -> NSImageView? {
        var largest: NSImageView? = nil
        var waiting: [NSView] = []
        if let content = alert.contentView {
            waiting.append(content)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if view.isHidden {
                continue
            }
            if let picture = view as? NSImageView, picture.image != nil, picture.frame.width >= 32 {
                if picture.frame.width > (largest?.frame.width ?? 0) {
                    largest = picture
                }
            }
            waiting.append(contentsOf: view.subviews)
        }
        return largest
    }

    // MARK: - Tests

    func testAnAlertOnAWindowShowsTheIcon() throws {
        XCTAssertNotNil(AlertIconShownTests.icon(in: try couldNotRestoreAlert()))
    }

    func testTheQuestionAboutABackupShowsTheIcon() throws {
        XCTAssertNotNil(AlertIconShownTests.icon(in: try deleteABackupAlert()))
    }

    func testAnAlertOverASheetShowsTheIcon() throws {
        XCTAssertNotNil(AlertIconShownTests.icon(in: try alertOverASheet()))
    }

    /// The icon joins the "Don't ask again" box; it does not take its place.
    func testTheStopQuestionShowsTheIconAndKeepsItsBox() throws {
        let alert: NSWindow = try stopTheDeployAlert()
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert))
        var boxes: [String] = []
        var waiting: [NSView] = [try XCTUnwrap(alert.contentView)]
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if let button = view as? NSButton, !button.isHidden {
                boxes.append(button.title)
            }
            waiting.append(contentsOf: view.subviews)
        }
        XCTAssertTrue(boxes.contains(StopQuestionSettingsWording.dontAskAgain), "\(boxes)")
    }

    /// The triangle WITH the icon, never the bare one: the same picture as
    /// the real question, which stands alone.
    func testACriticalAlertOnAWindowShowsTheIcon() throws {
        let screen: ScreenUnderTest = ScreenUnderTest(showing: CriticalPage())
        screens.append(screen)
        let onAWindow: NSImageView = try XCTUnwrap(
            AlertIconShownTests.icon(in: try alert(on: screen.window, "the critical alert"))
        )
        let question: NSAlert = EditUndoCommandsModel.newWebsiteQuestion(title: "Delete the new website too?", message: "")
        question.layout()
        let alone: NSImageView = try XCTUnwrap(AlertIconShownTests.icon(in: question.window))
        XCTAssertTrue(
            onAWindow.image?.tiffRepresentation == alone.image?.tiffRepresentation,
            "the triangle on a window is not the one an alert that stands alone has"
        )
    }

    /// An `NSAlert` put on a window, as Undo's messages may be.
    func testAnNSAlertOnAWindowShowsTheIcon() throws {
        let screen: ScreenUnderTest = ScreenUnderTest(showing: Color.white)
        screens.append(screen)
        let question: NSAlert = NSAlert()
        question.wearLook(of: .undoOrRedoCouldNotGoAhead)
        question.messageText = "Could not undo"
        question.beginSheetModal(for: screen.window, completionHandler: nil)
        XCTAssertNotNil(AlertIconShownTests.icon(in: try alert(on: screen.window, "the NSAlert")))
    }
}
