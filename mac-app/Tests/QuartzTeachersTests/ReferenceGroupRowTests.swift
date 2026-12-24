import AppKit
import XCTest
@testable import QuartzTeachers

/// A group's own row on the Reference Courses shelf is selected like any
/// other row, and the menu bar's group commands act on it and never on the
/// group of a selected course (#1014, Russell's ruling 210 of 2026-12-24).
@MainActor
final class ReferenceGroupRowTests: XCTestCase {

    // MARK: - Stored properties

    static let heldFolder: String = "ICS3U-2025"

    static let yearFolder: String = "ICS4U-2025"

    static let noYearFolder: String = "ADA1O REF"

    static let made: String = "made-g-3f9a1c2e"

    static let empty: String = "made-g-empty001"

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("group-row-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("group-row-list-\(unique)", isDirectory: true)
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        for folder in [
            ReferenceGroupRowTests.heldFolder, ReferenceGroupRowTests.yearFolder, ReferenceGroupRowTests.noYearFolder,
        ] {
            try ReferenceReplacerTests.writeCourse(at: courses.appendingPathComponent(folder), reference: true, says: folder)
        }
        let noYear: String = "{\"course_code\": \"ADA1O\", \"section_numbers\": [1], \"kept_for_reference\": true, "
            + "\"deploy_target\": \"local_folder\"}\n"
        try Data(noYear.utf8).write(
            to: courses.appendingPathComponent(ReferenceGroupRowTests.noYearFolder).appendingPathComponent("course_config.json")
        )
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        var filed: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        filed.groups = [
            ReferenceShelf.MadeGroup(id: "g-3f9a1c2e", name: "Robotics"),
            ReferenceShelf.MadeGroup(id: "g-empty001", name: "Empty"),
        ]
        filed.placements = [ReferenceGroupRowTests.heldFolder: "g-3f9a1c2e"]
        let shelf: URL = UndoReferenceShelfStepTests.shelfURL(in: root)
        try FileManager.default.createDirectory(at: shelf.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(filed).write(to: shelf)
        for name in ["LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(at: listFolder.appendingPathComponent(name), withIntermediateDirectories: true)
        }
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent("list")
        BuildOutputLocation.buildsRootOverride = listFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = listFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = listFolder.appendingPathComponent("scheduled")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Functions: tests

    /// A selected group is remembered with the window, as a course is.
    func testASelectedGroupIsRememberedAsACourseIs() {
        for identifier in ["year-2025", "other", ReferenceGroupRowTests.made] {
            let selection: SidebarSelection = .referenceGroup(identifier)
            XCTAssertEqual(selection.storageValue, "referenceGroup|" + identifier)
            XCTAssertEqual(SidebarSelection.fromStorageValue(selection.storageValue), selection)
        }
        XCTAssertNil(SidebarSelection.fromStorageValue("referenceGroup"))
    }

    /// The menu bar's two group commands, for each kind of selected row, a
    /// course and a section INSIDE the group among them. MUST FAIL with a
    /// selected course's group acted on.
    func testTheGroupCommandsActOnTheSelectedGroupOnly() throws {
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
        workspace.isShowingReferenceCourses = true
        defer { TemporaryFolders.unlockAndRemove(root) }
        let held: String = ReferenceGroupRowTests.heldFolder
        let rows: [(selection: SidebarSelection?, group: String?, commands: Set<SubjectMenuRules.Item>)] = [
            (selection: .referenceGroup("year-2025"), group: "2025–26", commands: []),
            (selection: .referenceGroup("other"), group: "Other", commands: [.renameGroup]),
            (selection: .referenceGroup(ReferenceGroupRowTests.made), group: "Robotics", commands: [.renameGroup, .removeGroup]),
            (selection: .referenceGroup(ReferenceGroupRowTests.empty), group: "Empty", commands: [.renameGroup, .removeGroup]),
            (selection: .referenceGroup("made-gone"), group: nil, commands: []),
            (selection: .course(held), group: nil, commands: []),
            (selection: .section(held, 1), group: nil, commands: []),
            (selection: nil, group: nil, commands: []),
        ]
        for row in rows {
            workspace.selection = row.selection
            let name: String = String(describing: row.selection)
            XCTAssertEqual(workspace.selectedReferenceGroup?.title, row.group, name)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            workspace.putTheSelectedGroup(into: &situation)
            XCTAssertEqual(situation.row, row.group == nil ? .none : .referenceGroup, name)
            let live: Set<SubjectMenuRules.Item> = SubjectMenuRules.enabledItems(situation)
            XCTAssertEqual(live.intersection([.renameGroup, .removeGroup]), row.commands, name)
            if row.group != nil {
                XCTAssertNil(workspace.selectedCourse, "no course command has a course: " + name)
            }
        }

        // An empty group the filter has narrowed away is not on the screen.
        workspace.selection = .referenceGroup(ReferenceGroupRowTests.empty)
        workspace.filterText = "ICS4U"
        XCTAssertNil(workspace.selectedReferenceGroup)
    }

    /// Folding the Reference Courses heading takes every group off the
    /// screen, so no command acts on the one selected before; opening it
    /// again brings the group and its commands back. MUST FAIL with the fold
    /// not asked about.
    func testAGroupUnderTheFoldedHeadingIsNotSelected() throws {
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
        defer { TemporaryFolders.unlockAndRemove(root) }
        workspace.selection = .referenceGroup(ReferenceGroupRowTests.made)
        for isOpen in [true, false, true] {
            workspace.isShowingReferenceCourses = isOpen
            XCTAssertEqual(workspace.selectedReferenceGroup?.title, isOpen ? "Robotics" : nil)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            workspace.putTheSelectedGroup(into: &situation)
            XCTAssertEqual(situation.row, isOpen ? .referenceGroup : .none)
            XCTAssertEqual(SubjectMenuRules.enabledItems(situation).contains(.removeGroup), isOpen)
        }
    }

    /// While a course of the selected group deploys, Remove Group waits and
    /// Rename Group… does not.
    func testRemoveGroupWaitsForACourseOfTheSelectedGroup() throws {
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
        workspace.isShowingReferenceCourses = true
        defer { TemporaryFolders.unlockAndRemove(root) }
        let path: String = try XCTUnwrap(workspace.workspaceURL).path
        CourseActivity.beginCopy(folderPath: path, courseCode: ReferenceGroupRowTests.heldFolder)
        for (identifier, isHeld) in [ReferenceGroupRowTests.made: true, ReferenceGroupRowTests.empty: false] {
            workspace.selection = .referenceGroup(identifier)
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            workspace.putTheSelectedGroup(into: &situation)
            XCTAssertEqual(situation.groupHeld, isHeld, identifier)
        }
        CourseActivity.endCopy(folderPath: path, courseCode: ReferenceGroupRowTests.heldFolder)
    }

    /// Removing the selected group leaves nothing selected, and Undo names
    /// the action; renaming it leaves it selected.
    func testTheSelectionAfterAGroupCommand() async throws {
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
        workspace.isShowingReferenceCourses = true
        defer { TemporaryFolders.unlockAndRemove(root) }
        workspace.selection = .referenceGroup(ReferenceGroupRowTests.empty)
        XCTAssertNil(workspace.renameReferenceGroup(try XCTUnwrap(workspace.selectedReferenceGroup), to: "Colleagues"))
        XCTAssertEqual(workspace.selectedReferenceGroup?.title, "Colleagues")

        let group: ReferenceShelfGroup = try XCTUnwrap(workspace.selectedReferenceGroup)
        await workspace.removeReferenceGroup(group, runner: FakeLaunchControl())
        XCTAssertNil(workspace.selection)
        let records: [Int: UndoStepRecord] = try UndoJournal(folderURL: listFolder.appendingPathComponent("list")).read().records
        let newest: Int = try XCTUnwrap(records.keys.max())
        XCTAssertEqual(records[newest]?.step.action?.key, "removeReferenceGroup")
    }

    /// The window's real sidebar: the group's row takes the selection both
    /// ways, opening the group does not select it, and a right-click acts on
    /// the row clicked while a course is selected. MUST FAIL without the
    /// row's tag, or with the item leaving the selection where it was.
    func testTheRealRowIsSelectedAndARightClickActsOnIt() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        workspace.isShowingReferenceCourses = true
        let rows: RowMenusLeaveOutTests = RowMenusLeaveOutTests()
        let rename: String = ReferenceGroupWording.renameGroupMenuItem
        let remove: String = ReferenceGroupWording.removeGroupMenuItem
        try await rows.expectMenu(holding: remove, in: window, holds: [rename, remove], lacks: [], "a made group")

        // The empty group is first of the made ones, A to Z.
        let list: NSTableView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window))
        let index: Int = try XCTUnwrap(ReferenceGroupRowTests.row(offering: remove, in: list, of: window))
        list.selectRowIndexes(IndexSet(integer: index), byExtendingSelection: false)
        try await until("the row's selection reaches the window") {
            return workspace.selection == .referenceGroup(ReferenceGroupRowTests.empty)
        }
        workspace.selection = .referenceGroup(ReferenceGroupRowTests.made)
        try await until("the window's selection reaches the row") {
            return list.selectedRow == index + 1
        }

        // The triangle: it opens the group and leaves the selection alone.
        workspace.selection = .referenceGroup(ReferenceGroupRowTests.empty)
        try await until("the empty group is selected") {
            return list.selectedRow == index
        }
        let outline: NSOutlineView = try XCTUnwrap(list as? NSOutlineView)
        outline.expandItem(outline.item(atRow: index + 1))
        try await until("the group opens") {
            return workspace.expandedReferenceGroups.contains("g-3f9a1c2e")
        }
        XCTAssertEqual(workspace.selection, .referenceGroup(ReferenceGroupRowTests.empty))

        // A right-click with a course selected.
        workspace.selection = .course(ReferenceGroupRowTests.yearFolder)
        let menu: NSMenu = try XCTUnwrap(RemoveGroupTests.rowMenu(holding: remove, in: window))
        menu.performActionForItem(at: menu.indexOfItem(withTitle: rename))
        try await until("the row clicked is acted on") {
            return workspace.renameGroupRequest?.id == ReferenceGroupRowTests.empty
        }
        XCTAssertEqual(workspace.selection, .referenceGroup(ReferenceGroupRowTests.empty))
        workspace.renameGroupRequest = nil
        try await until("the sheet has gone") {
            return window.attachedSheet == nil && !workspace.sheetIsUp
        }

        // While a course of a group is held, its row's menu has no Remove Group.
        CourseActivity.beginCopy(folderPath: root.path, courseCode: ReferenceGroupRowTests.heldFolder)
        try await until("Remove Group is left out") {
            guard let made = ReferenceGroupRowTests.menu(ofRow: index + 1, in: list, of: window) else {
                return false
            }
            return made.indexOfItem(withTitle: rename) >= 0 && made.indexOfItem(withTitle: remove) < 0
        }
        CourseActivity.endCopy(folderPath: root.path, courseCode: ReferenceGroupRowTests.heldFolder)
    }

    /// The menu bar's items run on the selected group.
    func testTheMenuBarRunsTheRightClicksOwnFunctions() throws {
        let sidebar: String = FolderRenameGreysRowMenuTests.withSpacesCollapsed(
            try SectionProblemsTests().readSource("QuartzTeachers/Views/SidebarView.swift")
        )
        XCTAssertTrue(sidebar.contains("case .renameGroup: workspace.renameGroupRequest = workspace.selectedReferenceGroup"))
        XCTAssertTrue(sidebar.contains("case .removeGroup: if let group = workspace.selectedReferenceGroup {"))
        XCTAssertTrue(sidebar.contains("case .referenceGroup: workspace.putTheSelectedGroup(into: &situation)"))
    }

    // MARK: - Functions: helpers

    func until(
        _ name: String, file: StaticString = #filePath, line: UInt = #line, _ isTrue: () -> Bool
    ) async throws {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while !isTrue() && Date() < end {
            try await Task.sleep(for: .milliseconds(50))
        }
        XCTAssertTrue(isTrue(), name, file: file, line: line)
    }

    /// The window's outline of courses.
    static func sidebar(in window: NSWindow) -> NSTableView? {
        var waiting: [NSView] = []
        if let contentView = window.contentView {
            waiting.append(contentView)
        }
        while !waiting.isEmpty {
            let view: NSView = waiting.removeFirst()
            if let outline = view as? NSOutlineView {
                return outline
            }
            waiting.append(contentsOf: view.subviews)
        }
        return nil
    }

    static func menu(ofRow row: Int, in table: NSTableView, of window: NSWindow) -> NSMenu? {
        let rowRect: NSRect = table.rect(ofRow: row)
        let place: NSPoint = table.convert(NSPoint(x: rowRect.midX, y: rowRect.midY), to: nil)
        guard let click = NSEvent.mouseEvent(
            with: .rightMouseDown, location: place, modifierFlags: [], timestamp: 0,
            windowNumber: window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1
        ), let menu = table.menu(for: click) else {
            return nil
        }
        menu.update()
        return menu
    }

    /// The first row whose right-click menu has this item.
    static func row(offering title: String, in table: NSTableView, of window: NSWindow) -> Int? {
        for row in 0..<table.numberOfRows {
            if let menu = menu(ofRow: row, in: table, of: window), menu.indexOfItem(withTitle: title) >= 0 {
                return row
            }
        }
        return nil
    }
}
