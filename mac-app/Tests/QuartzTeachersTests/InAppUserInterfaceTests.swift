import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Drives the app's REAL user interface from inside the app process:
/// manipulates the shared workspace model the way clicks would, lets
/// SwiftUI render, captures screenshots, and verifies effects on disk.
///
/// (The separate XCUITest suite does the same via synthesized clicks, but
/// needs a one-time macOS automation approval to run.)
final class InAppUserInterfaceTests: XCTestCase {

    // MARK: - Functions

    /// Where screenshots land for review: the folder `UITEST_SCREENSHOT_DIR`
    /// names, which is kept, or else a folder of this test's own, removed
    /// when it ends. (They went into the temp folder's root until the #978
    /// follow-ups; nothing read them there.)
    func makeScreenshotDirectory() throws -> String {
        let environment: [String: String] = ProcessInfo.processInfo.environment
        if let stored = environment["UITEST_SCREENSHOT_DIR"] {
            return stored
        }
        return try makeTemporaryFolder(prefix: "in-app-screenshots").path
    }

    /// The fixture workspace path supplied by the test invocation.
    var fixtureWorkspacePath: String? {
        let environment: [String: String] = ProcessInfo.processInfo.environment
        return environment["UITEST_WORKSPACE"]
    }

    /// Waits for SwiftUI to process pending updates and render.
    @MainActor
    func settle(seconds: Double = 0.7) async {
        try? await Task.sleep(for: .seconds(seconds))
    }

    @MainActor
    func testWalkThroughRealInterface() async throws {
        let screenshotDirectory: String = try makeScreenshotDirectory()
        // Use the supplied workspace when given; otherwise build a fresh
        // disposable one, so plain Cmd-U needs no setup.
        var fixtureURL: URL
        if let fixturePath = fixtureWorkspacePath {
            fixtureURL = URL(fileURLWithPath: fixturePath)
        } else {
            fixtureURL = try FixtureWorkspace.materialize()
            removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        }
        // Drive the model the WINDOW is showing. Creating a separate one
        // would leave the interface displaying whatever folder the teacher
        // last used, and the assertions below would be about that instead.
        guard let workspace = WorkspaceModel.windowModels.first else {
            XCTFail("No window model registered; the interface is not on screen")
            return
        }

        // Make the window a predictable size for screenshots.
        if let window = NSApp.windows.first {
            window.setFrame(NSRect(x: 100, y: 100, width: 1100, height: 720), display: true)
        }

        // 1. Adopt the fixture workspace, as the folder picker would.
        workspace.chooseWorkspace(at: fixtureURL)
        await settle()
        XCTAssertNil(workspace.workspaceProblem, "Fixture workspace should validate")
        XCTAssertFalse(workspace.courses.isEmpty, "Fixture should contain the EXC2O course")

        var foundExample: Bool = false
        for course in workspace.courses {
            if course.code == "EXC2O" {
                foundExample = true
            }
        }
        XCTAssertTrue(foundExample, "EXC2O should be listed")
        try WindowCapture.captureMainWindow(to: screenshotDirectory + "/01-sidebar-no-selection.png")

        // The window capture cannot draw the sidebar's vibrancy material,
        // so prove the rows exist by walking the REAL window's
        // accessibility tree (the same thing VoiceOver reads).
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
        let visibleLabels: [String] = AccessibilityInspector.collectAllLabels()
        XCTAssertTrue(visibleLabels.contains("EXC2O"), "Sidebar should expose the EXC2O row; found \(visibleLabels.count) labels: \(visibleLabels.prefix(40))")

        // The bundled colour schemes must have loaded for the pickers.
        XCTAssertFalse(ColourSchemeCatalog.schemes.isEmpty, "colour_schemes.json should be bundled and loaded")

        // 1b. The sidebar's own add/remove/filter controls must exist.
        XCTAssertTrue(visibleLabels.contains("Add Course or Club"), "The sidebar should offer an add button")
        XCTAssertTrue(visibleLabels.contains("Remove Selected"), "The sidebar should offer a remove button")
        XCTAssertTrue(visibleLabels.contains("Filter"), "The sidebar should offer a filter field")

        // 2. Select the course — the settings form should appear.
        workspace.selection = .course("EXC2O")
        await settle()
        try WindowCapture.captureMainWindow(to: screenshotDirectory + "/02-course-settings.png")

        // 3. Edit a setting the way the form would, then Save.
        guard let course = workspace.selectedCourse else {
            XCTFail("Selected course should resolve")
            return
        }
        let originalValue: Bool = course.configuration.showReadingTime
        course.configuration.showReadingTime = !originalValue
        XCTAssertTrue(course.configuration.hasUnsavedChanges)
        await settle(seconds: 0.3)

        try course.configuration.write(to: course.configFileURL)
        XCTAssertFalse(course.configuration.hasUnsavedChanges)

        // The file on disk must reflect the change.
        let savedData: Data = try Data(contentsOf: course.configFileURL)
        let savedObject: Any = try JSONSerialization.jsonObject(with: savedData)
        let savedDictionary: [String: Any] = savedObject as? [String: Any] ?? [:]
        XCTAssertEqual(savedDictionary["show_reading_time"] as? Bool, !originalValue)

        // 4. Cancel path: edit again, discard, confirm the value reverts.
        course.configuration.showReadingTime = originalValue
        try course.configuration.discardChanges()
        XCTAssertEqual(course.configuration.showReadingTime, !originalValue, "Cancel reverts to last SAVE, not the original file")

        // Restore the fixture's original value for repeatable runs.
        course.configuration.showReadingTime = originalValue
        try course.configuration.write(to: course.configFileURL)

        // 5. Select a section — preview/deploy view should appear.
        workspace.selection = .section("EXC2O", 1)
        await settle()
        try WindowCapture.captureMainWindow(to: screenshotDirectory + "/03-section-view.png")

        // 5b. Render font-preview samples in the actual bundled typefaces
        // for visual review (a distinct look per line proves registration).
        let sampleFamilies: [String] = ["Playfair Display", "Montserrat", "Lora", "JetBrains Mono", "Fira Code", "Ubuntu Mono"]
        let fontSampleView = VStack(alignment: .leading, spacing: 6) {
            ForEach(sampleFamilies, id: \.self) { familyName in
                Text("\(familyName): Grade 11 Computer Science — for x in range(10)")
                    .font(FontChoiceEditorView.previewFont(family: familyName, size: 16))
            }
        }
        .padding(16)
        .background(.white)
        try WindowCapture.captureView(
            fontSampleView,
            size: CGSize(width: 640, height: 220),
            to: screenshotDirectory + "/05-font-previews.png"
        )

        // 5c. Render the Finder-style path bar for visual review, once each
        // folder's name and icon have been looked up.
        let desktop: URL = URL(fileURLWithPath: NSHomeDirectory() + "/Desktop")
        FolderCrumbLooks.shared.look(atTrail: FinderPathBarView.ancestorPaths(for: desktop))
        await settle()
        try WindowCapture.captureView(
            FinderPathBarView(folderURL: desktop).pathRow
                .padding(12)
                .background(.white),
            size: CGSize(width: 560, height: 44),
            to: screenshotDirectory + "/08-path-bar.png"
        )

        // 6. Open the New Course wizard sheet.
        workspace.isShowingNewCourseWizard = true
        await settle(seconds: 1.2)
        try WindowCapture.captureMainWindow(to: screenshotDirectory + "/04-new-course-wizard.png")
        workspace.isShowingNewCourseWizard = false
        await settle(seconds: 0.5)
    }
}
