import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The app's own screens in a window off the screen, their buttons pressed
/// as VoiceOver presses them, so a test sees what a question's button DOES
/// (#1002 review, M1). `QuestionKeysTests` presses the same questions on a
/// page of its own, which says nothing about the screens' closures.
@MainActor
struct ScreenUnderTest {

    // MARK: - Stored properties

    let window: NSWindow

    // MARK: - Initializer

    init(showing view: some View) {
        window = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 760, height: 1000),
            styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.title = "Screen \(UUID().uuidString)"
        window.contentView = NSHostingView(rootView: view)
        window.orderFrontRegardless()
    }

    // MARK: - Functions

    /// Runs the run loop until `condition` holds, or says it never did.
    @discardableResult
    func wait(_ what: String, file: StaticString = #filePath, line: UInt = #line, until condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTFail("never happened: \(what)", file: file, line: line)
        return false
    }

    /// Presses the one button with this identifier, once it is there.
    func press(_ identifier: String, file: StaticString = #filePath, line: UInt = #line) {
        wait("\(identifier) is on the screen", file: file, line: line) {
            return AccessibilityTree(ofWindowTitled: window.title).elements(identifiedAs: identifier).count == 1
        }
        XCTAssertEqual(
            AccessibilityTree.press(identifiedAs: identifier, inWindowTitled: window.title).count, 1, identifier,
            file: file, line: line
        )
    }

    /// Presses a button of the question that is up, and waits for the
    /// question to go.
    func answer(_ identifier: String, file: StaticString = #filePath, line: UInt = #line) {
        let asked: NSWindow? = window.attachedSheet
        press(identifier, file: file, line: line)
        wait("\(identifier) closes the question", file: file, line: line) {
            return window.attachedSheet == nil || window.attachedSheet !== asked
        }
    }

    func close() {
        if let sheet = window.attachedSheet {
            window.endSheet(sheet)
        }
        window.orderOut(nil)
        window.contentView = nil
    }
}

/// Restore from Backup…, asked by the real sidebar.
@MainActor
final class RestoreQuestionWiringTests: XCTestCase {

    // MARK: - Stored properties

    /// Words only a section's restore writes on the trail.
    static let sectionLine: String = "put the section back from"

    /// Words only a whole course's restore writes (`restoredTrailLine`).
    static let wholeCourseLine: String = "; a course you teach"

    // MARK: - Functions

    /// Asks about a backup made for `occasion` in the real sidebar: Cancel
    /// first, then the same question again and `button`. Hands back the
    /// trail and how many courses are in Archived once that restore has
    /// written its line. A Cancel that restored would leave a line or an
    /// archived course of its own beside it.
    func restore(
        madeFor occasion: BackupOccasion, pressing button: String
    ) async throws -> (trail: String, archived: Int) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let trailFolder: URL = made.root.appendingPathComponent("trail")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        defer {
            ActivityTrail.store = previousTrail
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Original.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        let coursesFolder: URL = made.root.appendingPathComponent("courses")
        let course: Course = try XCTUnwrap(workspace.courses.first)
        let backupURL: URL = try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesFolder, for: occasion)
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: course.code))

        let screen: ScreenUnderTest = ScreenUnderTest(showing: SidebarView().environment(workspace))
        defer { screen.close() }
        workspace.backupRestoreRequest = item
        screen.answer("restoreBackupCancel")
        XCTAssertNil(workspace.backupRestoreRequest, "Cancel left the question asked")
        workspace.backupRestoreRequest = item
        screen.answer(button)

        // The restore's own line is written once it has finished.
        var trail: String = ""
        let end: Date = Date(timeIntervalSinceNow: 60)
        while Date() < end {
            trail = ActivityTrail.store.activityText(includingPrompts: true)
            if trail.contains(RestoreQuestionWiringTests.sectionLine) || trail.contains(RestoreQuestionWiringTests.wholeCourseLine) {
                break
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        return (trail: trail, archived: WorkspaceModel.findArchivedItems(in: coursesFolder).count)
    }

    // MARK: - Tests

    /// R43-83: Restore Section N puts back that section alone; Restore Whole
    /// Course, and Restore for a teacher's own backup, the whole course.
    /// Swapped, a teacher who asks for one section would lose every
    /// section's work since.
    func testEachButtonOfTheSidebarsRestoreQuestionDoesItsOwnRestore() async throws {
        let section: BackupOccasion = .menu(sectionNumber: 1, inMenu: .section)
        let cases: [(occasion: BackupOccasion, button: String, sectionAlone: Bool)] = [
            (occasion: section, button: "restoreBackupGoAhead", sectionAlone: true),
            (occasion: section, button: "restoreBackupOtherGoAhead", sectionAlone: false),
            (occasion: .teacherPressedBackUp, button: "restoreBackupGoAhead", sectionAlone: false),
        ]
        for each in cases {
            let result: (trail: String, archived: Int) = try await restore(madeFor: each.occasion, pressing: each.button)
            let what: String = "\(each.button), \(each.occasion): \(result.trail)"
            XCTAssertEqual(result.trail.contains(RestoreQuestionWiringTests.sectionLine), each.sectionAlone, what)
            XCTAssertEqual(result.trail.contains(RestoreQuestionWiringTests.wholeCourseLine), !each.sectionAlone, what)
            XCTAssertEqual(result.archived, 1, what)
        }
    }
}

/// Stop Sharing, asked by the real share bar.
@MainActor
final class PlanShareBarStopTests: XCTestCase {

    // MARK: - Tests

    /// Cancel starts nothing; Stop Sharing stops the year asked about, an
    /// earlier one here, and its console comes up once the question is gone.
    func testStopSharingStopsThatYearAndTheConsoleComesUp() throws {
        let root: URL = try FixtureWorkspace.materialize()
        defer { try? FileManager.default.removeItem(at: root) }
        let withoutLaunchers: URL = root.appendingPathComponent("no-launchers-here")
        try FileManager.default.createDirectory(at: withoutLaunchers, withIntermediateDirectories: true)
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: root.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        let earlierYear: Int = PlanSharing.schoolYear(on: CalendarDay.today()) - 1
        let marker: PlanSharing.Marker = PlanSharing.Marker(
            year: earlierYear, address: "https://ics3u-plans.pages.dev", state: "shared", asked: "", isProtected: false,
            failClosed: true, answerKeysIncluded: false, answerKeysLeftOut: 0, lastShared: nil, units: 1, oldCopies: 0
        )
        for button in ["planShareStopCancel", "planShareStopGoAhead"] {
            let planRunner: PlanShareRunner = PlanShareRunner()
            let screen: ScreenUnderTest = ScreenUnderTest(showing: PlanShareBar(
                course: course, folder: withoutLaunchers, settings: AppSettings(store: TestDefaults.makeStore()),
                planRunner: planRunner, markerAwaitingStop: marker
            ))
            screen.wait("the question is asked") { return screen.window.attachedSheet != nil }
            screen.answer(button)
            if button == "planShareStopCancel" {
                XCTAssertNotEqual(planRunner.choice, .stop, "Cancel stopped sharing")
                XCTAssertEqual(planRunner.year, 0, "Cancel started a run")
                XCTAssertFalse(planRunner.isShowingSheet)
            } else {
                XCTAssertEqual(planRunner.choice, .stop)
                XCTAssertEqual(planRunner.year, earlierYear)
                screen.wait("the console comes up") {
                    return screen.window.attachedSheet != nil && planRunner.isShowingSheet
                }
            }
            screen.close()
        }
    }
}

/// Remove…, asked by Settings ▸ Other Assistants.
@MainActor
final class OtherAssistantsRemovalTests: XCTestCase {

    // MARK: - Tests

    func testRemoveTakesAwayTheOneAskedAboutAndCancelNothing() throws {
        let home: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-removal-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: home) }
        try SetUpRecord.store(SetUpReviewFixTests.entry("claude", block: nil), home: home)
        try SetUpRecord.store(SetUpReviewFixTests.entry("copilot", block: nil), home: home)
        let centre: AssistantSetUpCentre = AssistantSetUpCentre(
            home: home,
            dependencies: SetUpRunnerTests.dependencies(shell: "/bin/zsh"),
            doorFinds: { (_: String) -> Bool in
                return true
            },
            openWindow: { (_: String) -> Bool in
                return false
            },
            windowFolder: { () throws -> URL in
                return home
            },
            presenceChanged: {
            }
        )
        centre.refresh()
        let screen: ScreenUnderTest = ScreenUnderTest(showing: OtherAssistantsSettingsView(centre: centre))
        defer { screen.close() }

        screen.press("otherAssistantRemove-copilot")
        screen.answer("otherAssistantRemoveCancel")
        XCTAssertTrue(centre.canRemove(AssistantSetUp.copilot), "Cancel removed it")

        screen.press("otherAssistantRemove-copilot")
        screen.answer("otherAssistantRemoveGoAhead")
        XCTAssertFalse(centre.canRemove(AssistantSetUp.copilot), "Remove left it")
        XCTAssertTrue(centre.canRemove(AssistantSetUp.claude), "Remove took another one away")
        XCTAssertNil(SetUpRecord.entry(for: "copilot", home: home))
        XCTAssertNotNil(SetUpRecord.entry(for: "claude", home: home))
    }
}

/// Remove…, asked by Settings ▸ Assistant beside a download.
@MainActor
final class AssistantRemovalQuestionTests: XCTestCase {

    // MARK: - Tests

    func testRemoveDeletesTheDownloadAskedAbout() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-removal-models-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        AssistModelStore.directoryOverride = folder
        AssistModelStores.reset()
        defer {
            AssistModelStores.reset()
            AssistModelStore.directoryOverride = nil
            try? FileManager.default.removeItem(at: folder)
        }
        // Files of the right size with nothing in them: both are "there".
        for tier in AssistModelTier.allCases {
            let file: URL = folder.appendingPathComponent(tier.fileName)
            FileManager.default.createFile(atPath: file.path, contents: nil)
            let handle: FileHandle = try FileHandle(forWritingTo: file)
            try handle.truncate(atOffset: UInt64(tier.downloadBytes))
            try handle.close()
        }
        let library: AssistModelLibrary = AssistModelLibrary(
            budget: AssistHardwareBudget(physicalMemoryBytes: 48 * 1_073_741_824, coreCount: 8, performanceCoreCount: 4),
            settings: AppSettings(store: TestDefaults.makeStore())
        )
        let small: URL = folder.appendingPathComponent(AssistModelTier.small.fileName)
        let large: URL = folder.appendingPathComponent(AssistModelTier.large.fileName)
        let screen: ScreenUnderTest = ScreenUnderTest(showing: AssistantSettingsView(library: library))
        defer { screen.close() }

        screen.press("assistantRemoveSmall")
        screen.answer("assistantRemoveCancel")
        XCTAssertTrue(FileManager.default.fileExists(atPath: small.path), "Cancel deleted it")

        screen.press("assistantRemoveSmall")
        screen.answer("assistantRemoveGoAhead")
        XCTAssertFalse(FileManager.default.fileExists(atPath: small.path), "Remove left it")
        XCTAssertTrue(FileManager.default.fileExists(atPath: large.path), "Remove deleted the other one")
    }
}
