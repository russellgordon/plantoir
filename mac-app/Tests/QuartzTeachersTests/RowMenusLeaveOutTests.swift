import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A right-click menu leaves out what cannot be used now, with its divider,
/// and gives no reason (#1014; the HIG's context menus: "Hide unavailable
/// menu items, don't dim them"). The menu bar goes on dimming. The menus are
/// the ones the window's real sidebar opens.
@MainActor
final class RowMenusLeaveOutTests: XCTestCase {

    // MARK: - Stored properties

    static let courseFolder: String = "ICS3U"

    static let waitingItems: [String] = ["Rename", "Add Section…", ReferenceWording.keepACopyMenuItem]

    static let copiedItems: [String] = ["Back Up Now", "Remove Course"]

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("row-menus-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("row-menus-list-\(unique)", isDirectory: true)
        try ReferenceReplacerTests.writeCourse(
            at: root.appendingPathComponent("courses").appendingPathComponent(RowMenusLeaveOutTests.courseFolder),
            reference: false, says: "a page"
        )
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent("list")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Functions: tests

    /// While a deploy of it runs, Rename, Add Section… and Keep a Copy
    /// for Reference… are not in the course's menu; the rest is, and nothing
    /// is dimmed. MUST FAIL with any of them drawn `.disabled`.
    func testACoursesMenuLeavesOutWhatWaitsForADeploy() async throws {
        let window: NSWindow = try openTheFolder()
        let path: String = try XCTUnwrap(WorkspaceModel.windowModels.first?.workspaceURL).path
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.waitingItems + RowMenusLeaveOutTests.copiedItems, lacks: [])

        CourseActivity.beginPublish(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder, sectionNumber: 1)
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.copiedItems, lacks: RowMenusLeaveOutTests.waitingItems)

        CourseActivity.endPublish(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder, sectionNumber: 1)
        try await expectCourseMenu(in: window, holds: RowMenusLeaveOutTests.waitingItems + RowMenusLeaveOutTests.copiedItems, lacks: [])
    }

    /// While the course is being zipped, Back Up Now and Remove Course are
    /// not in its menu, and no divider is left at its end.
    func testACoursesMenuLeavesOutBackUpAndRemoveWhileItIsCopied() async throws {
        let window: NSWindow = try openTheFolder()
        let path: String = try XCTUnwrap(WorkspaceModel.windowModels.first?.workspaceURL).path
        CourseActivity.beginCopy(folderPath: path, courseCode: RowMenusLeaveOutTests.courseFolder)
        try await expectCourseMenu(in: window, holds: [], lacks: RowMenusLeaveOutTests.copiedItems)
    }

    /// Revise With goes from a row's menu only when every assistant this Mac
    /// has must wait: it would then hold only Set Up an Assistant….
    func testReviseWithGoesOnlyWhenEveryAssistantMustWait() {
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [], waiting: []), "none set up: the way to set one up")
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [.claude, .codex], waiting: []))
        XCTAssertTrue(SidebarView.reviseWithIsOffered(installed: [.claude, .localAssistant], waiting: [.localAssistant]))
        XCTAssertFalse(SidebarView.reviseWithIsOffered(installed: [.claude, .localAssistant], waiting: [.claude, .localAssistant]))
        XCTAssertFalse(SidebarView.reviseWithIsOffered(installed: [.codex], waiting: [.codex]))
    }

    /// No function that draws a sidebar row's menu dims an item or says a
    /// reason. MUST FAIL when a new item is added with `.disabled`. A made
    /// group's row is not listed: the contract greys Remove Group by name.
    func testNoRowMenuDimsAnItemOrGivesAReason() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let sidebar: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let names: [String] = [
            "sectionRowMenu", "courseRowMenu", "moveToGroupMenu", "openInObsidianItem",
            "reviseWithSubmenu", "reviseWithClaudeItem", "reviseWithCodexItem", "reviseWithCopilotItem",
            "reviseWithAIItem", "copyAPageItem", "startOfYearItems", "deployedFolderItems", "sectionVerbItem",
            "folderMenuItems", "removeItem",
        ]
        for name in names {
            let body: String = TextFieldStyleScanTests.codeWithoutComments(
                SheetConventionScanTests.functionBody(named: name, in: sidebar)
            )
            XCTAssertFalse(body.isEmpty, "\(name) was not found")
            XCTAssertFalse(body.contains(".disabled("), "\(name) dims an item of a right-click menu")
            XCTAssertFalse(body.contains("Text("), "\(name) gives a reason in a right-click menu")
        }
        let backups: String = try String(contentsOf: views.appendingPathComponent("AllBackupsView.swift"), encoding: .utf8)
        let backupsMenu: String = SheetConventionScanTests.functionBody(named: "backupsMenu", in: backups)
        XCTAssertFalse(backupsMenu.isEmpty)
        XCTAssertFalse(backupsMenu.contains(".disabled("), "All Backups' menu dims an item")
    }

    // MARK: - Functions: helpers

    /// The app's window, showing this test's folder.
    func openTheFolder() throws -> NSWindow {
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        return try XCTUnwrap(workspace.window)
    }

    /// Waits for the course row's menu to hold and lack these titles, then
    /// checks that nothing in it is dimmed and no divider stands alone.
    func expectCourseMenu(
        in window: NSWindow, holds: [String], lacks: [String], file: StaticString = #filePath, line: UInt = #line
    ) async throws {
        var titles: [String] = []
        var problems: [String] = []
        let end: Date = Date(timeIntervalSinceNow: 10)
        var isRight: Bool = false
        while !isRight && Date() < end {
            // Copy a Page… is on a course's row only, and waits for neither.
            if let menu = RemoveGroupTests.rowMenu(holding: CopyPageWording.menuItem, in: window) {
                titles = []
                problems = []
                var lastWasADivider: Bool = true
                for item in menu.items {
                    titles.append(item.isSeparatorItem ? "-" : item.title)
                    if item.isSeparatorItem && lastWasADivider {
                        problems.append("a divider with nothing above it")
                    }
                    if !item.isSeparatorItem && !item.isEnabled {
                        problems.append("\(item.title) is dimmed")
                    }
                    lastWasADivider = item.isSeparatorItem
                }
                if lastWasADivider {
                    problems.append("a divider at the end")
                }
                isRight = problems.isEmpty
                for title in holds {
                    if !titles.contains(title) {
                        isRight = false
                    }
                }
                for title in lacks {
                    if titles.contains(title) {
                        isRight = false
                    }
                }
            }
            if !isRight {
                try await Task.sleep(for: .milliseconds(50))
            }
        }
        XCTAssertTrue(isRight, "The course's menu is \(titles); \(problems)", file: file, line: line)
    }
}
