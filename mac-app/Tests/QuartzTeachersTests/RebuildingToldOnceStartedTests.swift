import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Rebuild Preview is told as "rebuilding" only once the window's run has
/// started (#1133), through the REAL section page, in a window that is never
/// put on screen, with a stand-in `preview.sh`.
@MainActor
final class RebuildingToldOnceStartedTests: XCTestCase {

    // MARK: - Types

    /// The page, with its working folder, as the window gives it.
    struct Page: View {

        // MARK: - Stored properties

        let course: Course
        let workspace: WorkspaceModel

        // MARK: - Body

        var body: some View {
            SectionDetailView(course: course, sectionNumber: 1)
                .environment(workspace)
        }
    }

    // MARK: - Stored properties

    /// A run notes itself and stays up; a stop goes on until the test lets
    /// it go.
    static let standIn: String = """
        #!/bin/bash
        here="$(cd "$(dirname "$0")" && pwd)"
        for word in "$@"; do
          if [ "$word" = "--stop" ]; then
            while [ -e "$here/.hold-the-stop" ]; do sleep 0.05; done
            exit 0
          fi
        done
        echo run >> "$here/.stand-in-log"
        exec sleep 60
        """

    private var rootURL: URL = FileManager.default.temporaryDirectory

    private var window: NSWindow?

    // MARK: - Computed properties

    private var launcherURL: URL {
        return rootURL.appendingPathComponent("preview.sh")
    }

    private var holdTheStopURL: URL {
        return rootURL.appendingPathComponent(".hold-the-stop")
    }

    private var aRunBegan: Bool {
        return FileManager.default.fileExists(atPath: rootURL.appendingPathComponent(".stand-in-log").path)
    }

    // MARK: - Functions

    override func setUp() async throws {
        // Process-wide: an earlier class's quit test may leave it set.
        ScriptRunner.refusesNewRuns = false
        useThrowawayTrail(prefix: "rebuilding-told-trail")
        rootURL = try FixtureWorkspace.materialize()
        try RebuildingToldOnceStartedTests.standIn.write(to: launcherURL, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: launcherURL.path)
    }

    override func tearDown() async throws {
        window?.contentView = nil
        window?.close()
        window = nil
        try? FileManager.default.removeItem(at: rootURL)
    }

    private func runUntil(_ what: String, _ condition: () -> Bool) {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while Date() < end {
            if condition() {
                return
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTFail("never happened: " + what)
    }

    /// The section's real page, once it has registered itself.
    private func openThePage() throws -> (course: Course, controller: SectionWindowControllers.Controller) {
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: rootURL.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = rootURL
        let shown: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 900, height: 700),
            styleMask: [.titled, .resizable], backing: .buffered, defer: false
        )
        shown.isReleasedWhenClosed = false
        let host: NSHostingView<Page> = NSHostingView(rootView: Page(course: course, workspace: workspace))
        shown.contentView = host
        host.layoutSubtreeIfNeeded()
        window = shown
        var controller: SectionWindowControllers.Controller?
        runUntil("the page registers itself") {
            controller = SectionWindowControllers.shared.controller(
                folderPath: rootURL.path, courseCode: course.code, sectionNumber: 1
            )
            return controller != nil
        }
        return (course: course, controller: try XCTUnwrap(controller))
    }

    /// Asks for Rebuild Preview, does `meanwhile`, and hands back the answer.
    private func rebuild(_ course: Course, meanwhile: () -> Void = {}) throws -> AssistToolOutcome {
        let verbs: SectionVerbs = SectionVerbs(
            folderPath: rootURL.path, siteWork: StubSiteWork(),
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! }
        )
        var outcome: AssistToolOutcome?
        Task { @MainActor in
            outcome = await verbs.perform(
                SectionVerbs.rebuildPreview(course: course.code, section: 1),
                item: .rebuildPreview, courseCode: course.code, sectionNumber: 1
            )
        }
        meanwhile()
        runUntil("Rebuild Preview is answered") { return outcome != nil }
        return try XCTUnwrap(outcome)
    }

    private func stop(_ controller: SectionWindowControllers.Controller) {
        var stopped: Bool = false
        Task { @MainActor in
            await controller.stopPreview()
            stopped = true
        }
        runUntil("the preview stops") { return stopped }
    }

    private var trail: String {
        return ActivityTrail.store.activityText(includingPrompts: false)
    }

    private func ranLine(_ ending: String) -> String {
        return SectionVerbs.ranLine(.rebuildPreview, ending: ending, counts: "", noun: .class)
    }

    // MARK: - Tests

    /// The launcher is not there, which the run finds out after the start's
    /// wait: told why, never "rebuilding".
    func testARunThatCannotBeLaunchedIsNotToldAsRebuilding() throws {
        let page = try openThePage()
        try FileManager.default.removeItem(at: launcherURL)
        let outcome: AssistToolOutcome = try rebuild(page.course)
        XCTAssertEqual(outcome.summary, ScriptRunner.folderIsMissingAPiece)
        XCTAssertTrue(outcome.isShownInTheWindow, "the window's alert says it, so no sheet says it again")
        XCTAssertTrue(trail.contains(ranLine("not rebuilt")), trail)
    }

    /// The preview is stopped while its start waits for an older stop, so
    /// the start is dropped and nothing runs.
    func testAStartDroppedDuringItsWaitIsNotToldAsRebuilding() throws {
        let page = try openThePage()
        try Data().write(to: holdTheStopURL)
        PreviewStopper.stopSectionProcesses(courseCode: page.course.code, sectionNumber: 1, workspaceURL: rootURL)
        XCTAssertFalse(PreviewStopper.running.isEmpty, "an older stop is going on")
        let outcome: AssistToolOutcome = try rebuild(page.course, meanwhile: {
            runUntil("the start is waiting") { return CourseActivity.activePreviewBuilds.count == 1 }
            Task { @MainActor in
                await page.controller.stopPreview()
            }
            runUntil("the start is given up") { return CourseActivity.activePreviewBuilds.isEmpty }
            try? FileManager.default.removeItem(at: holdTheStopURL)
        })
        XCTAssertEqual(outcome.summary, AssistWording.previewDidNotBuild(course: page.course.code, section: "1"))
        XCTAssertFalse(outcome.isShownInTheWindow)
        XCTAssertFalse(aRunBegan)
        XCTAssertTrue(trail.contains(ranLine("not rebuilt")), trail)
        runUntil("every stop has ended") { return PreviewStopper.running.isEmpty }
    }

    /// A run that started is told as rebuilding, while it is still building.
    func testARunThatStartedIsToldAsRebuilding() throws {
        let page = try openThePage()
        let outcome: AssistToolOutcome = try rebuild(page.course)
        XCTAssertEqual(outcome.summary, AssistWording.previewIsRebuilding(course: page.course.code, section: "1"))
        XCTAssertEqual(page.controller.previewState(), .building, "the run has started")
        XCTAssertTrue(trail.contains(ranLine("rebuilt")), trail)
        stop(page.controller)
    }

    /// Asked again while the first start waits: one start, and both askers
    /// are told what it came to.
    func testASecondAskIsToldWhatTheFirstStartCameTo() throws {
        let page = try openThePage()
        try Data().write(to: holdTheStopURL)
        PreviewStopper.stopSectionProcesses(courseCode: page.course.code, sectionNumber: 1, workspaceURL: rootURL)
        XCTAssertNil(page.controller.startPreview())
        try FileManager.default.removeItem(at: launcherURL)
        let outcome: AssistToolOutcome = try rebuild(page.course, meanwhile: {
            try? FileManager.default.removeItem(at: holdTheStopURL)
        })
        XCTAssertEqual(outcome.summary, ScriptRunner.folderIsMissingAPiece)
    }
}
