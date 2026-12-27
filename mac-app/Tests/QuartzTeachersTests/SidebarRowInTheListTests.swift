import AppKit
import XCTest
@testable import QuartzTeachers

/// The − button and the sidebar's keys act only on a row that is in the list:
/// one the Filter box shows, under headings that are all open (ruling 213.10,
/// #1164; `sidebarDeleteKey.rowInTheList`). A selected course outside it stays
/// open, and the menus still act on it.
@MainActor
final class SidebarRowInTheListTests: XCTestCase {

    // MARK: - Stored properties

    /// The contract's own working folder, made on the disk.
    private var root: URL = FileManager.default.temporaryDirectory

    /// The Undo list, builds and deploys set for later, all of the test's own.
    private var ownFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("row-in-list-\(unique)", isDirectory: true)
        ownFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("row-in-list-own-\(unique)", isDirectory: true)
        for name in ["LaunchAgents", "scheduled"] {
            try FileManager.default.createDirectory(
                at: ownFolder.appendingPathComponent(name), withIntermediateDirectories: true
            )
        }
        UndoJournalLocation.folderOverride = ownFolder.appendingPathComponent("list", isDirectory: true)
        BuildOutputLocation.buildsRootOverride = ownFolder.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = ownFolder.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = ownFolder.appendingPathComponent("scheduled")
        try writeTheContractsFolder()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: ownFolder)
    }

    // MARK: - Functions: tests

    func testEveryCaseIsInTheListExactlyWhenTheContractSays() throws {
        let workspace: WorkspaceModel = UndoReferenceShelfStepTests.loadedWorkspace(at: root)
        defer { TemporaryFolders.unlockAndRemove(root) }
        let day: Date = Date(timeIntervalSince1970: 1_790_000_000)
        let backup: BackupItem = BackupItem(
            courseCode: "MPM2D", backedUpAt: day, fileURL: root.appendingPathComponent("MPM2D.zip"), maker: .teacher
        )
        let archive: ArchivedItem = ArchivedItem(
            courseCode: "MPM2D", sectionNumber: nil, archivedAt: day, fileURL: root.appendingPathComponent("MPM2D-archived.zip")
        )
        workspace.backupItems = [backup]
        workspace.archivedItems = [archive]

        let cases: [[String: Any]] = try XCTUnwrap(try rule()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 24)
        for testCase in cases {
            let why: String = try XCTUnwrap(testCase["why"] as? String)
            workspace.filterText = try XCTUnwrap(testCase["filter"] as? String)
            open(everythingBut: Set(try XCTUnwrap(testCase["folded"] as? [String])), in: workspace)
            let selected: String = try XCTUnwrap(testCase["selected"] as? String)
            switch selected {
            case "":
                workspace.selection = nil
            case "backup":
                workspace.selection = .backup(backup.id)
            case "archived":
                workspace.selection = .archived(archive.id)
            default:
                workspace.selection = try XCTUnwrap(SidebarSelection.fromStorageValue(selected), why)
            }

            let isInTheList: Bool = workspace.selectedRowIsInTheList
            XCTAssertEqual(isInTheList, testCase["inTheList"] as? Bool, why)

            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            switch workspace.selection {
            case .course:
                situation.row = .course
            case .section:
                situation.row = .section
            case .referenceGroup:
                workspace.putTheSelectedGroup(into: &situation)
            case .backup:
                situation.row = .backup
            case .archived:
                situation.row = .archived
            case .archivedGroup:
                situation.row = .archivedGroup
            case .archivedSection:
                situation.row = .archivedSection
            case .allBackups, nil:
                situation.row = .none
            }
            let deletes: SubjectMenuRules.Item? = isInTheList ? SubjectMenuRules.deleteKeyItem(for: situation.row) : nil
            XCTAssertEqual(deletes?.rawValue, testCase["deleteKey"] as? String, "Delete: " + why)
            let minusIsLive: Bool = SubjectMenuRules.minusButtonIsEnabled(situation, rowIsInTheList: isInTheList)
            let removes: SubjectMenuRules.Item? = minusIsLive ? SubjectMenuRules.minusButtonItem(for: situation.row) : nil
            XCTAssertEqual(removes?.rawValue, testCase["minusButton"] as? String, "−: " + why)

            // The menu's own item does not wait for the row.
            if situation.row == .course || situation.row == .section {
                let item: SubjectMenuRules.Item = try XCTUnwrap(SubjectMenuRules.deleteKeyItem(for: situation.row))
                XCTAssertTrue(SubjectMenuRules.enabledItems(situation).contains(item), "the menu: " + why)
                XCTAssertNotNil(workspace.selectedCourse, "its page stays open: " + why)
            }
        }
    }

    /// The real window: a course the filter hides stays selected and its −
    /// goes grey, and clearing the filter brings the button back.
    func testTheRealMinusButtonWaitsForTheRow() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        defer {
            workspace.filterText = ""
            workspace.selection = nil
        }
        workspace.selection = .course("ICS3U")
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
        try await until("− is live on a course in the list") {
            return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        }
        workspace.filterText = "MPM"
        try await until("− is grey while the filter hides the course") {
            return !AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        }
        XCTAssertEqual(workspace.selection, .course("ICS3U"), "the course stays open")
        workspace.filterText = ""
        try await until("− is live again") {
            return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        }
        XCTAssertEqual(workspace.selection, .course("ICS3U"))
    }

    /// The real window: Course ▸ Rename on a course the filter hides clears
    /// the filter, so the course's row is back with its field, holding the
    /// code and taking the keyboard. A filter that shows the course stays.
    func testRenamingACourseTheFilterHidesBringsItsRowBack() async throws {
        try await renameWhileTheFilterHides(.course("ICS3U"))
    }

    /// The same with one of the course's sections selected.
    func testRenamingFromASectionTheFilterHidesBringsTheCoursesRowBack() async throws {
        try await renameWhileTheFilterHides(.section("ICS3U", 1))
    }

    private func renameWhileTheFilterHides(_ selected: SidebarSelection) async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        defer {
            workspace.renamingCourseCode = nil
            workspace.filterText = ""
            workspace.selection = nil
        }
        let window: NSWindow = try XCTUnwrap(workspace.window)
        // A field holds the keyboard only while its app is active.
        try await bringToTheFront(window)
        workspace.expandedCourseCodes.insert("ICS3U")
        workspace.selection = selected
        try await until("the selected row is highlighted") {
            return (ReferenceGroupRowTests.sidebar(in: window)?.selectedRow ?? -1) >= 0
        }
        workspace.filterText = "MPM"
        try await until("the filter has taken the course's row away") {
            return ReferenceGroupRowTests.sidebar(in: window)?.selectedRow == -1
        }
        workspace.beginRenamingSelectedCourse()
        XCTAssertEqual(workspace.filterText, "", "the filter still hides the course")
        XCTAssertTrue(workspace.courseRowIsInTheList("ICS3U"))
        XCTAssertEqual(workspace.renamingCourseCode, "ICS3U")
        XCTAssertEqual(workspace.selection, selected)
        try await until("the course's field has the keyboard, from \(selected)") {
            guard let editor = window.firstResponder as? NSTextView else {
                return false
            }
            return editor.isFieldEditor && editor.string == "ICS3U"
        }
        workspace.renamingCourseCode = nil

        workspace.filterText = "ICS"
        workspace.beginRenamingSelectedCourse()
        XCTAssertEqual(workspace.renamingCourseCode, "ICS3U")
        XCTAssertEqual(workspace.filterText, "ICS", "a filter that shows the course is left alone")
    }

    /// The real window: Delete does nothing while the filter hides the
    /// selected course, and removes a course whose row is shown.
    func testTheRealDeleteKeyWaitsForTheRow() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        defer {
            workspace.filterText = ""
            workspace.selection = nil
        }
        let window: NSWindow = try XCTUnwrap(workspace.window)
        let course: URL = root.appendingPathComponent("courses/ICS3U")
        // The list sends Delete to the key window.
        try await bringToTheFront(window)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        workspace.selection = .course("ICS3U")
        try await until("the selected row is highlighted") {
            return (ReferenceGroupRowTests.sidebar(in: window)?.selectedRow ?? -1) >= 0
        }
        workspace.filterText = "MPM"
        try await until("the filter has taken the course's row away") {
            return ReferenceGroupRowTests.sidebar(in: window)?.selectedRow == -1
        }
        let list: NSTableView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window))
        try pressDelete(on: list, in: window)

        // The key works on the course the filter does show. Its removal comes
        // after anything the first press began, so ICS3U would be gone by then.
        let shownCourse: URL = root.appendingPathComponent("courses/MPM2D")
        workspace.selection = .course("MPM2D")
        // The list takes the key only once its own Delete command is live. The
        // row's highlight and the − button can come on a drawing pass sooner,
        // and a key pressed between the two passes does nothing.
        try await until("the shown course's row is highlighted, and the list's Delete is live") {
            return list.selectedRow >= 0 && deleteIsLive()
        }
        try pressDelete(on: list, in: window)
        try await until("the shown course is in Archived") {
            return workspace.selection == nil && !FileManager.default.fileExists(atPath: shownCourse.path)
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: course.path), "Delete removed a course the filter hides")
    }

    /// The real window: Return on a selected group opens Rename Group, holding
    /// its name; on a school year's own group it does nothing; and − removes
    /// the group (rulings 213.8 and 213.9).
    func testReturnRenamesAndTheRealMinusButtonRemovesAGroup() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: root)
        removeWhenTestEndsAfterTheWindowLetsGo(root)
        defer {
            workspace.selection = nil
        }
        let window: NSWindow = try XCTUnwrap(workspace.window)
        workspace.isShowingReferenceCourses = true
        let made: SidebarSelection = .referenceGroup("made-g-1")

        workspace.selection = .referenceGroup("year-2025")
        try await until("the year's row is highlighted") {
            return (ReferenceGroupRowTests.sidebar(in: window)?.selectedRow ?? -1) >= 0
        }
        let list: NSTableView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window))
        let yearRow: Int = list.selectedRow
        try pressReturn(on: list, in: window)
        XCTAssertNil(workspace.renameGroupRequest, "a school year's own group has no name to change")

        workspace.selection = made
        try await until("the group's row is highlighted") {
            return list.selectedRow >= 0 && list.selectedRow != yearRow
        }
        try pressReturn(on: list, in: window)
        XCTAssertEqual(workspace.renameGroupRequest?.title, "Robotics")
        try await until("the Rename Group sheet is up") {
            return window.attachedSheet != nil
        }
        workspace.renameGroupRequest = nil
        try await until("the sheet has gone") {
            return window.attachedSheet == nil && !workspace.sheetIsUp
        }

        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        try await until("− is live on the group") {
            return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        }
        XCTAssertTrue(AccessibilityInspector.press(identifier: "removeSelectedButton"), "− could not be pressed")
        let groupsCourse: URL = root.appendingPathComponent("courses/SNC2D-2025")
        try await until("the group and its course are in Archived") {
            return workspace.selection == nil && !FileManager.default.fileExists(atPath: groupsCourse.path)
        }
        XCTAssertNil(window.attachedSheet, "− asks nothing: Undo takes it back")
        XCTAssertTrue(FileManager.default.fileExists(atPath: root.appendingPathComponent("courses/ICS4U-2025").path))
    }

    // MARK: - Functions: helpers

    private func rule() throws -> [String: Any] {
        let section: [String: Any] = try SharedRulesContractTests.section("sidebarDeleteKey")
        return try XCTUnwrap(section["rowInTheList"] as? [String: Any])
    }

    /// Everything open but what is named, in the contract's words.
    private func open(everythingBut folded: Set<String>, in workspace: WorkspaceModel) {
        workspace.isShowingReferenceCourses = !folded.contains("referenceCourses")
        workspace.isShowingBackups = !folded.contains("backups")
        workspace.isShowingArchived = !folded.contains("archived")
        var openCourses: Set<String> = []
        for course in workspace.courses where !folded.contains(course.code) {
            openCourses.insert(course.code)
        }
        workspace.expandedCourseCodes = openCourses
        workspace.expandedReferenceYears = folded.contains("year-2025") ? [] : [2025]
        workspace.expandedReferenceGroups = folded.contains("made-g-1") ? [] : ["g-1"]
    }

    private func writeTheContractsFolder() throws {
        let folder: [String: Any] = try XCTUnwrap(try rule()["folder"] as? [String: Any])
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let live: [[String: Any]] = try XCTUnwrap(folder["courses"] as? [[String: Any]])
        let reference: [[String: Any]] = try XCTUnwrap(folder["referenceCourses"] as? [[String: Any]])
        var placements: [String: String] = [:]
        for told in live + reference {
            let code: String = try XCTUnwrap(told["code"] as? String)
            let name: String = told["folder"] as? String ?? code
            let sections: [Int] = try XCTUnwrap(told["sections"] as? [Int])
            var settings: [String: Any] = [
                "course_code": code, "course_name": try XCTUnwrap(told["name"] as? String), "section_numbers": sections,
            ]
            if let schoolYear = told["schoolYear"] as? Int {
                settings["kept_for_reference"] = true
                settings["reference_school_year"] = schoolYear
                settings["deploy_target"] = "local_folder"
            }
            if let group = told["group"] as? String {
                placements[name] = group
            }
            let course: URL = courses.appendingPathComponent(name, isDirectory: true)
            for section in sections {
                let sectionFolder: URL = course.appendingPathComponent("section\(section)", isDirectory: true)
                try FileManager.default.createDirectory(at: sectionFolder, withIntermediateDirectories: true)
                try Data("---\ntitle: Front\n---\n".utf8).write(to: sectionFolder.appendingPathComponent("index.md"))
            }
            try JSONSerialization.data(withJSONObject: settings).write(to: course.appendingPathComponent("course_config.json"))
        }
        for launcher in ["preview.sh", "deploy.sh"] {
            try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent(launcher))
        }
        var filed: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        for told in try XCTUnwrap(folder["groups"] as? [[String: Any]]) {
            filed.groups.append(ReferenceShelf.MadeGroup(
                id: try XCTUnwrap(told["id"] as? String), name: try XCTUnwrap(told["name"] as? String)
            ))
        }
        filed.placements = placements
        let shelf: URL = UndoReferenceShelfStepTests.shelfURL(in: root)
        try FileManager.default.createDirectory(at: shelf.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(filed).write(to: shelf)
    }

    private func bringToTheFront(_ window: NSWindow) async throws {
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        try await until("the window is the key window of the active app") {
            return NSApp.isActive && window.isKeyWindow
        }
    }

    /// Whether Delete would act now, asked as the menu bar asks it to dim
    /// Edit ▸ Delete: of whatever in the key window answers `delete:`.
    private func deleteIsLive() -> Bool {
        let action: Selector = #selector(NSText.delete(_:))
        let item: NSMenuItem = NSMenuItem(title: "Delete", action: action, keyEquivalent: "")
        guard let answering = NSApp.target(forAction: action, to: nil, from: item) as? NSUserInterfaceValidations else {
            return false
        }
        return answering.validateUserInterfaceItem(item)
    }

    private func pressReturn(on list: NSTableView, in window: NSWindow) throws {
        try press("\r", keyCode: 36, on: list, in: window)
    }

    private func pressDelete(on list: NSTableView, in window: NSWindow) throws {
        try press("\u{7f}", keyCode: 51, on: list, in: window)
    }

    /// A key as the keyboard sends it, with the sidebar's list in focus.
    private func press(_ characters: String, keyCode: UInt16, on list: NSTableView, in window: NSWindow) throws {
        XCTAssertTrue(window.makeFirstResponder(list), "the sidebar's list did not take the keyboard")
        NSApp.sendEvent(try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
            windowNumber: window.windowNumber, context: nil, characters: characters,
            charactersIgnoringModifiers: characters, isARepeat: false, keyCode: keyCode
        )))
    }

    private func until(
        _ name: String, file: StaticString = #filePath, line: UInt = #line, _ isTrue: () -> Bool
    ) async throws {
        let end: Date = Date(timeIntervalSinceNow: 20)
        while !isTrue() && Date() < end {
            try await Task.sleep(for: .milliseconds(50))
        }
        XCTAssertTrue(isTrue(), name, file: file, line: line)
    }
}
