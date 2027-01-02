import AppKit
import XCTest
@testable import QuartzTeachers

/// An archived course opens to show its sections, which come back only with
/// it (#1002, Russell's ruling 79; `contracts/shared-rules.json` →
/// `referenceCourses.groups.archived`, `theCoursesRow` and
/// `theSectionsRow`). Real archives, made as Remove Course makes them.
@MainActor
final class ArchivedCourseSectionsTests: XCTestCase {

    // MARK: - Stored properties

    /// The folder and the course Restore from Archive's own tests use.
    let fixture: RestoreFromArchivedOverACourseTests = RestoreFromArchivedOverACourseTests()

    // MARK: - Setting up

    override func setUp() async throws {
        try await fixture.setUp()
    }

    override func tearDown() async throws {
        try await fixture.tearDown()
    }

    // MARK: - Functions: helpers

    /// A window's model with ICS3U, of these sections, in Archived.
    func archivedCourse(sections: [Int]) async throws -> (workspace: WorkspaceModel, item: ArchivedItem) {
        try fixture.makeCourse(saying: "then", sections: sections)
        let workspace: WorkspaceModel = fixture.openWindow()
        try await fixture.remove(.course("ICS3U"), in: workspace)
        workspace.isShowingArchived = true
        return (workspace: workspace, item: try XCTUnwrap(workspace.archivedItems.first))
    }

    /// Zips a folder named ICS3U holding these settings, or none, and a page.
    private func zip(settings: [String: Any]?, named name: String) throws -> ArchivedItem {
        let holder: URL = fixture.root.appendingPathComponent("made-\(name)", isDirectory: true)
        let course: URL = holder.appendingPathComponent("ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        try Data("A page\n".utf8).write(to: course.appendingPathComponent("index.md"))
        if let settings {
            try JSONSerialization.data(withJSONObject: settings).write(to: course.appendingPathComponent("course_config.json"))
        }
        let zipURL: URL = holder.appendingPathComponent("ICS3U_\(name).zip")
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        process.currentDirectoryURL = holder
        process.arguments = ["-q", "-r", zipURL.path, "ICS3U"]
        try process.run()
        process.waitUntilExit()
        XCTAssertEqual(process.terminationStatus, 0)
        return ArchivedItem(courseCode: "ICS3U", sectionNumber: nil, archivedAt: Date(), fileURL: zipURL)
    }

    /// The window's own view of `workspace`, read as VoiceOver reads it.
    private func read(_ workspace: WorkspaceModel) throws -> AccessibilityTree {
        let host: TableHost = TableHost(MainWindowView().environment(workspace), size: NSSize(width: 1000, height: 650))
        defer {
            host.close()
        }
        let title: String = "archived-sections-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(tree.foundTheWindow)
        return tree
    }

    private func says(_ words: String, in tree: AccessibilityTree) -> Bool {
        for element in tree.elements {
            if element.value == words || element.names.contains(words) {
                return true
            }
        }
        return false
    }

    // MARK: - Functions: tests, the sections

    func testEverySectionCaseIsReadFromARealZip() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try ArchivedShelfTests.archivedRules()["sectionCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4, "a case was added or lost; the README census counts them")
        for (index, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let item: ArchivedItem = try zip(settings: testCase["settings"] as? [String: Any], named: "case\(index)")
            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.archivedItems = [item]
            workspace.setArchivedCourse(item, isOpen: true)
            await workspace.readTheSectionsIfOpen(item)
            XCTAssertEqual(workspace.archivedSectionNumbers(of: item), testCase["expect"] as? [Int], name)
        }
    }

    /// An archive Remove Course made: read when the course is opened, never
    /// before, and once.
    func testTheSectionsAreReadWhenTheCourseIsOpenedAndOnlyOnce() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertEqual(workspace.archivedSectionNumbers(of: item), [], "a folded course's zip was read")

        workspace.setArchivedCourse(item, isOpen: true)
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertEqual(workspace.archivedSectionNumbers(of: item), [1, 2])

        // One that can be read and names another section, so a second read
        // would show it.
        let other: ArchivedItem = try zip(settings: ["section_numbers": [5]], named: "other")
        let sectionsOfTheOther: [Int]? = await ArchivedCourseSections.sectionNumbers(of: other)
        XCTAssertEqual(sectionsOfTheOther, [5])
        try Data(contentsOf: other.fileURL).write(to: item.fileURL)
        workspace.setArchivedCourse(item, isOpen: false)
        workspace.setArchivedCourse(item, isOpen: true)
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertEqual(workspace.archivedSectionNumbers(of: item), [1, 2], "the zip was read again")
    }

    /// A zip that could not be read shows nothing, and is tried again.
    func testAZipThatCannotBeReadIsTriedAgain() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        let whole: Data = try Data(contentsOf: item.fileURL)
        try Data("not a zip".utf8).write(to: item.fileURL)
        workspace.setArchivedCourse(item, isOpen: true)
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertEqual(workspace.archivedSectionNumbers(of: item), [])

        try whole.write(to: item.fileURL)
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertEqual(workspace.archivedSectionNumbers(of: item), [1, 2])
    }

    // MARK: - Functions: tests, the section's row

    /// Nothing acts on a section there, and Restore on its course brings it
    /// back with the rest.
    func testASectionComesBackOnlyWithItsCourse() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        workspace.setArchivedCourse(item, isOpen: true)
        await workspace.readTheSectionsIfOpen(item)
        workspace.selection = .archivedSection(item.id, 2)

        XCTAssertEqual(workspace.selectedArchivedSection?.sectionNumber, 2)
        XCTAssertNil(workspace.selectedArchivedItem, "File > Restore from Archive and Delete Archive act on it")
        XCTAssertNil(workspace.selectedCourse)
        XCTAssertNil(workspace.removalOfTheSelection())
        XCTAssertNil(SubjectMenuRules.deleteKeyItem(for: .archivedSection))
        XCTAssertNil(SubjectMenuRules.minusButtonItem(for: .archivedSection))

        workspace.selection = .archived(item.id)
        await workspace.restore(item)?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.selectedCourse?.sectionNumbers, [1, 2])
        XCTAssertTrue(workspace.archivedItems.isEmpty)
    }

    func testTheRowIsInTheListOnlyUnderOpenRows() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        workspace.selection = .archivedSection(item.id, 2)
        workspace.setArchivedCourse(item, isOpen: true)
        XCTAssertFalse(workspace.selectedRowIsInTheList, "its row is not drawn before the zip is read")
        await workspace.readTheSectionsIfOpen(item)
        XCTAssertTrue(workspace.selectedRowIsInTheList)
        workspace.setArchivedCourse(item, isOpen: false)
        XCTAssertFalse(workspace.selectedRowIsInTheList, "its course is folded")
        workspace.setArchivedCourse(item, isOpen: true)
        workspace.isShowingArchived = false
        XCTAssertFalse(workspace.selectedRowIsInTheList, "Archived is folded")
    }

    // MARK: - Functions: tests, what the window remembers

    func testASelectedSectionIsRememberedAsACourseIs() {
        let selection: SidebarSelection = .archivedSection("/courses/_backups/ICS3U/ICS3U_2026-12-01_101500.zip", 2)
        XCTAssertEqual(SidebarSelection.fromStorageValue(selection.storageValue), selection)
        XCTAssertNil(SidebarSelection.fromStorageValue("archivedSection|/a.zip"))
        XCTAssertNil(SidebarSelection.fromStorageValue("archivedSection|/a.zip|two"))
    }

    /// Which archived courses are open comes back with the window.
    func testTheOpenCoursesAreRememberedWithTheWindow() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        workspace.setArchivedCourse(item, isOpen: true)
        let defaults: UserDefaults = TestDefaults.make()
        WorkspaceModel.registerWindowModel(workspace)
        defer { WorkspaceModel.unregisterWindowModel(workspace) }
        WorkspaceModel.rememberOpenFolders(defaults: defaults)

        WindowFolderMemory.resetForLoading()
        WindowFolderMemory.systemRestoresWindowsOverride = true
        defer { WindowFolderMemory.systemRestoresWindowsOverride = nil }
        var remembered: WindowFolderMemory.Entry? = nil
        while let entry = WindowFolderMemory.claimNextEntry(defaults: defaults) {
            if entry.path == fixture.root.path {
                remembered = entry
            }
        }
        XCTAssertEqual(remembered?.expandedArchivedCourses, [item.fileURL.lastPathComponent])
    }

    // MARK: - Functions: tests, the window

    /// The section's page says whose it is, when it was archived and how to
    /// bring it back (ruling 269.1), and has no button; its course's page has
    /// both of its own.
    func testTheSectionsPageSaysHowToBringItBackAndHasNoButton() async throws {
        let (workspace, item) = try await archivedCourse(sections: [1, 2])
        workspace.selection = .archived(item.id)
        let coursePage: AccessibilityTree = try read(workspace)
        XCTAssertEqual(coursePage.elements(identifiedAs: "restoreArchivedButton").count, 1, coursePage.described())

        workspace.selection = .archivedSection(item.id, 2)
        let sectionPage: AccessibilityTree = try read(workspace)
        XCTAssertTrue(says("ICS3U — Section 2", in: sectionPage), sectionPage.described())
        XCTAssertTrue(
            says("\(item.subtitle). To bring this section back, restore ICS3U.", in: sectionPage), sectionPage.described()
        )
        XCTAssertEqual(sectionPage.elements(identifiedAs: "restoreArchivedButton").count, 0)
        XCTAssertEqual(sectionPage.elements(identifiedAs: "deleteArchivedButton").count, 0)
    }

    /// The window's real sidebar: a section archived on its own has no
    /// triangle, and a course archived beside it has one.
    func testASectionArchivedOnItsOwnHasNoTriangle() async throws {
        try fixture.makeCourse(saying: "then", sections: [1, 2])
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: fixture.root)
        removeWhenTestEndsAfterTheWindowLetsGo(fixture.root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try await fixture.remove(.section("ICS3U", 2), in: workspace)
        workspace.isShowingArchived = true
        XCTAssertEqual(workspace.archivedItems.first?.sectionNumber, 2)
        let rows: ReferenceGroupRowTests = ReferenceGroupRowTests()
        let list: NSOutlineView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window) as? NSOutlineView)
        try await rows.until("the section's row is drawn") {
            return self.archiveRows(in: list, of: window).count == 1
        }
        let sectionRow: Int = try XCTUnwrap(archiveRows(in: list, of: window).first)
        XCTAssertFalse(list.isExpandable(list.item(atRow: sectionRow)), "a section archived on its own has a triangle")

        try await fixture.remove(.course("ICS3U"), in: workspace)
        try await rows.until("the course's row is drawn too, and it alone has a triangle") {
            var withATriangle: Int = 0
            let drawn: [Int] = self.archiveRows(in: list, of: window)
            for row in drawn where list.isExpandable(list.item(atRow: row)) {
                withATriangle += 1
            }
            return drawn.count == 2 && withATriangle == 1
        }
        workspace.selection = nil
    }

    /// The rows of archives, told by Delete Archive in their menus.
    private func archiveRows(in list: NSOutlineView, of window: NSWindow) -> [Int] {
        var found: [Int] = []
        for row in 0..<list.numberOfRows {
            if let menu = ReferenceGroupRowTests.menu(ofRow: row, in: list, of: window),
               menu.indexOfItem(withTitle: "Delete Archive") >= 0 {
                found.append(row)
            }
        }
        return found
    }

    /// The window's real sidebar: the course's triangle opens it on its
    /// sections, a section's row has no menu, and it can be selected.
    func testTheRealRowOpensOnItsSectionsAndTheyHaveNoMenu() async throws {
        try fixture.makeCourse(saying: "then", sections: [1, 2])
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "the interface is not on screen")
        workspace.chooseWorkspace(at: fixture.root)
        removeWhenTestEndsAfterTheWindowLetsGo(fixture.root)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        try await fixture.remove(.course("ICS3U"), in: workspace)
        workspace.isShowingArchived = true
        let item: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first)
        let rows: ReferenceGroupRowTests = ReferenceGroupRowTests()
        let list: NSOutlineView = try XCTUnwrap(ReferenceGroupRowTests.sidebar(in: window) as? NSOutlineView)
        try await rows.until("the course's row is drawn") {
            return ReferenceGroupRowTests.row(offering: "Delete Archive", in: list, of: window) != nil
        }
        let index: Int = try XCTUnwrap(ReferenceGroupRowTests.row(offering: "Delete Archive", in: list, of: window))
        XCTAssertEqual(list.numberOfRows, index + 1, "its sections are drawn while it is folded")

        list.expandItem(list.item(atRow: index))
        try await rows.until("the course opens on its two sections") {
            return workspace.archivedCourseIsOpen(item) && list.numberOfRows == index + 3
        }
        for row in [index + 1, index + 2] {
            let menu: NSMenu? = ReferenceGroupRowTests.menu(ofRow: row, in: list, of: window)
            XCTAssertEqual(menu?.items.count ?? 0, 0, "a section in Archived has a command")
        }
        list.selectRowIndexes(IndexSet(integer: index + 2), byExtendingSelection: false)
        try await rows.until("the row's selection reaches the window") {
            return workspace.selection == .archivedSection(item.id, 2)
        }
        workspace.selection = nil
    }
}
