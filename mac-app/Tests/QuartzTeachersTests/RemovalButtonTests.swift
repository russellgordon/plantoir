import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The sidebar's − button, driven end to end in the real window: select a
/// course, press the button through the accessibility tree, and the course goes
/// to Archived at once, with nothing asked (#1002, Round 42 number 3; Edit >
/// Undo takes it back). Until #1002 the same press had to show a question, and
/// this test guards the same thing it did then: a − that does nothing.
///
/// The one removal still asked about, a course open in Obsidian, is in
/// `RemoveAndRestoreAskNothingTests` and `RemoveCourseAsksAboutObsidianTests`.
@MainActor
final class RemovalButtonTests: XCTestCase {

    // MARK: - Stored properties

    /// The Undo list, builds and deploys set for later, all of the test's own.
    private var ownFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Functions

    override func setUp() async throws {
        ownFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("removal-button-\(UUID().uuidString)", isDirectory: true)
        for name in ["LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(
                at: ownFolder.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        UndoJournalLocation.folderOverride = ownFolder.appendingPathComponent("list", isDirectory: true)
        BuildOutputLocation.buildsRootOverride = ownFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = ownFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = ownFolder.appendingPathComponent("scheduled")
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: ownFolder)
    }

    /// Waits until `condition` holds, or five seconds have passed.
    private func wait(until condition: () -> Bool) async throws -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 5)
        while Date() < end {
            if condition() {
                return true
            }
            try await Task.sleep(for: .milliseconds(50))
        }
        return condition()
    }

    private func courseCodes(in workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for course in workspace.courses {
            codes.append(course.code)
        }
        return codes
    }

    // MARK: - Tests

    func testMinusButtonRemovesTheCourseAtOnceAndAsksNothing() async throws {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        workspace.chooseWorkspace(at: fixtureURL)
        let code: String = try XCTUnwrap(workspace.teachingCourses.first, "Fixture should contain a course").code
        let archivedBefore: Int = workspace.archivedItems.count

        // Select the course, as clicking its sidebar row would.
        workspace.selection = SidebarSelection.course(code)
        defer {
            workspace.selection = nil
        }
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
        let enabled: Bool = try await wait {
            return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        }
        XCTAssertTrue(enabled, "The − button should be present and enabled with a course selected")
        XCTAssertTrue(AccessibilityInspector.press(identifier: "removeSelectedButton"), "− could not be pressed")

        let removed: Bool = try await wait {
            return !courseCodes(in: workspace).contains(code)
        }
        XCTAssertTrue(removed, "Pressing − must remove \(code) at once")
        XCTAssertNil(workspace.removalRequest, "a question is waiting")
        XCTAssertNil(workspace.window?.attachedSheet, "an alert is on the window")
        for label in AccessibilityInspector.collectAllLabels() {
            XCTAssertFalse(label.contains("Remove \(code)?"), "the old question is on screen: \(label)")
        }
        XCTAssertEqual(workspace.archivedItems.count, archivedBefore + 1, "it is in Archived")
        let journal: UndoJournal = UndoJournal(folderURL: ownFolder.appendingPathComponent("list", isDirectory: true))
        XCTAssertEqual(try journal.read().records.count, 1, "Edit > Undo has one step to take it back")
    }
}
