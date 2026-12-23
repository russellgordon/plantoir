import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// "Settings have changed. Press Preview to see their effect." shows only
/// while a preview made with the earlier settings is still up (Round 43
/// ruling 72; `savingSettings.theStrip`). The real Course Settings form in a
/// real window, a real change written, and a real lease.
@MainActor
final class OlderPreviewStripTests: XCTestCase {

    // MARK: - Stored properties

    private var rootURL: URL!
    private var listFolder: URL!
    private var previousStore: ProblemReportStore?
    private var session: CourseSettingsSession = CourseSettingsSession()
    private var course: Course!
    private var host: TableHost!
    private let windowTitle: String = "older-preview-strip-\(UUID().uuidString)"

    // MARK: - Functions

    override func setUp() async throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("older-preview-strip-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("older-preview-strip-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
        PreviewLeases.reset()
    }

    override func tearDown() async throws {
        if let course {
            await session.autosave(for: course).untilEverythingIsWritten()
        }
        host?.close()
        FakePreview.shared.forget()
        PreviewLeases.reset()
        UndoJournalLocation.folderOverride = nil
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: rootURL)
    }

    private func openSettings(previewUp: Bool) throws -> SectionWindowControllers.Controller {
        course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        FakePreview.shared.register(
            folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1, running: previewUp, holdingALease: true
        )
        host = TableHost(
            CourseDetailContent(course: course, session: session, showsPlanning: false) {
                Color.white
            },
            size: NSSize(width: 760, height: 900)
        )
        host.pump(0.3)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        return try XCTUnwrap(SectionWindowControllers.shared.controller(
            folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1
        ))
    }

    /// A change in the form, written as every change is.
    private func change(toLocale locale: String) {
        course.configuration.locale = locale
        XCTAssertTrue(runUntil(timeout: 10) {
            let saved: CourseConfiguration? = try? CourseConfiguration(contentsOf: course.configFileURL)
            return saved?.locale == locale && !course.configuration.hasUnsavedChanges
        }, "the change was never written")
        host.pump(0.2)
    }

    private func runUntil(timeout: TimeInterval = 5, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    private func stop(_ preview: SectionWindowControllers.Controller) {
        Task { @MainActor in
            await preview.stopPreview()
        }
        XCTAssertTrue(runUntil { PreviewLeases.active.isEmpty }, "the preview never stopped")
    }

    private func isInTheWindow(_ identifier: String) -> Bool {
        host.window.title = windowTitle
        host.window.subtitle = ""
        return !AccessibilityTree(ofWindowTitled: windowTitle).elements(identifiedAs: identifier).isEmpty
    }

    // MARK: - Tests

    func testTheSentenceGoesWithThePreviewAndDoesNotComeBackWithANewOne() throws {
        let preview: SectionWindowControllers.Controller = try openSettings(previewUp: true)
        change(toLocale: "fr-FR")
        XCTAssertTrue(runUntil { isInTheWindow("settingsPreviewAgainButton") }, "the older preview is up, and nothing says so")

        stop(preview)
        XCTAssertTrue(runUntil { !isInTheWindow("settingsSaveNotice") }, "the preview has stopped and the strip still speaks")

        preview.startPreview()
        host.pump(0.3)
        XCTAssertFalse(isInTheWindow("settingsSaveNotice"), "a preview made with the settings as they are is no older preview")

        change(toLocale: "de-DE")
        XCTAssertTrue(runUntil { isInTheWindow("settingsPreviewAgainButton") }, "it is an older preview after the next change")
    }

    func testWithNoPreviewNothingIsSaid() throws {
        _ = try openSettings(previewUp: false)
        change(toLocale: "fr-FR")
        XCTAssertFalse(isInTheWindow("settingsSaveNotice"))
    }

    /// The other sentences stay when the preview goes, without its button.
    func testTheOtherSentencesStay() throws {
        let preview: SectionWindowControllers.Controller = try openSettings(previewUp: true)
        let lease: PreviewLeases.Lease = try XCTUnwrap(PreviewLeases.active.first)
        session.saveNotice = SettingsSaveNotice(
            sentences: [SpecialNames.settingsSaveReplacedSidebarChange, SpecialNames.settingsSavedWhilePreviewing],
            sectionsToPreviewAgain: [1], olderPreviews: [lease.start]
        )
        XCTAssertTrue(runUntil { isInTheWindow("settingsPreviewAgainButton") })
        stop(preview)
        XCTAssertTrue(runUntil { !isInTheWindow("settingsPreviewAgainButton") }, "a button with nothing to preview again")
        XCTAssertTrue(isInTheWindow("settingsSaveNotice"), "the sentence about the sidebar went too")
    }
}
