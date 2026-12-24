import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// What may go from a list in Course Settings goes at once, as one step that
/// Edit > Undo takes back, and what the course needs cannot be pressed (#986).
/// `contracts/shared-rules.json` → `specialNames.neededItemsAreGreyed`.
@MainActor
final class RemovingAsksNothingTests: XCTestCase {

    // MARK: - Stored properties

    let sharedFoldersTitle: String = "Shared folders (all sections)"

    var root: URL = FileManager.default.temporaryDirectory
    var listFolder: URL = FileManager.default.temporaryDirectory
    var previousTrail: ProblemReportStore = ActivityTrail.store
    var session: CourseSettingsSession = CourseSettingsSession()

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("removing-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("removing-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// The real Course Settings form in a window tall enough to draw it all.
    func shownForm(for course: Course) throws -> TableHost {
        let host: TableHost = TableHost(
            CourseSettingsView(course: course, session: session), size: NSSize(width: 800, height: 5000)
        )
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        return host
    }

    func table(titled title: String, in host: TableHost) throws -> NSTableView {
        for table in host.tables() {
            if table.tableColumns.first?.title == title {
                return table
            }
        }
        throw XCTSkip("no table titled “\(title)” was drawn")
    }

    func windowTitle(of host: TableHost) -> String {
        return host.window.accessibilityTitle() ?? ""
    }

    /// "1" for a control that can be pressed, "0" for a greyed one, and nil
    /// for one that is not drawn.
    func enabled(_ identifier: String, in host: TableHost) -> String? {
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: windowTitle(of: host))
        return tree.elements(identifiedAs: identifier).first?.enabled
    }

    func press(_ identifier: String, in host: TableHost) {
        let results: [AXError] = AccessibilityTree.press(
            identifiedAs: identifier, inWindowTitled: windowTitle(of: host)
        )
        XCTAssertEqual(results.count, 1, identifier)
        host.pump()
    }

    func trailText() -> String {
        let fileURL: URL = root.appendingPathComponent(".trail/activity.txt")
        return (try? String(contentsOf: fileURL, encoding: .utf8)) ?? ""
    }

    /// The course read again from its file, as a new object.
    func reloaded(_ course: Course) throws -> CourseConfiguration {
        return try CourseConfiguration(contentsOf: course.configFileURL)
    }

    func stepCount() throws -> Int {
        return try UndoJournal(folderURL: listFolder).read().records.count
    }

    // MARK: - What may go

    /// A folder that counts for marks, not the last, goes the moment − is
    /// pressed: no question, one step, and Undo and Redo carry the list, the
    /// exclusion and the marks pool together.
    func testAMarksFolderGoesAtOnceAsOneStep() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Tasks", "Tests"]
        try course.configuration.write(to: course.configFileURL)
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        await session.autosave(for: course).untilEverythingIsWritten()
        let stepsBefore: Int = try stepCount()

        host.select(row: 3, in: try table(titled: sharedFoldersTitle, in: host))
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "1")
        press("removeFrom-" + sharedFoldersTitle, in: host)

        XCTAssertNil(host.window.attachedSheet, "a question was asked")
        XCTAssertEqual(course.configuration.sharedFolders, ["Concepts", "Curriculum", "Tasks"])
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), stepsBefore + 1)
        try assertTestsHasGone(from: try reloaded(course))

        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        guard case .undone = journal.undoNewest(resolveRoot: { _ in self.root }) else {
            return XCTFail("not undone")
        }
        let afterUndo: CourseConfiguration = try reloaded(course)
        XCTAssertEqual(afterUndo.sharedFolders, ["Concepts", "Curriculum", "Tasks", "Tests"])
        XCTAssertEqual(afterUndo.gradedFolders, ["Tasks", "Tests"])
        XCTAssertEqual(afterUndo.excludedItems(forScope: FolderScope.shared.exclusionKey), [])

        guard case .redone = journal.redoNewest(resolveRoot: { _ in self.root }, places: UndoMemoryPlaces()) else {
            return XCTFail("not redone")
        }
        try assertTestsHasGone(from: try reloaded(course))
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: course.directoryURL.appendingPathComponent("Tests").path),
            "removing never touches the folder on disk"
        )
    }

    func assertTestsHasGone(from configuration: CourseConfiguration) throws {
        XCTAssertEqual(configuration.sharedFolders, ["Concepts", "Curriculum", "Tasks"])
        XCTAssertEqual(configuration.gradedFolders, ["Tasks"])
        XCTAssertEqual(configuration.excludedItems(forScope: FolderScope.shared.exclusionKey), ["Tests"])
    }

    /// A curriculum folder, with the map off, goes the same way and comes back
    /// the same way.
    func testACurriculumFolderGoesAtOnceAndUndoBringsItBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.includesCurriculumCoverage = false
        try course.configuration.write(to: course.configFileURL)
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        await session.autosave(for: course).untilEverythingIsWritten()
        let stepsBefore: Int = try stepCount()

        host.select(row: 1, in: try table(titled: sharedFoldersTitle, in: host))
        press("removeFrom-" + sharedFoldersTitle, in: host)
        XCTAssertNil(host.window.attachedSheet, "a question was asked")
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), stepsBefore + 1)
        let afterRemoval: CourseConfiguration = try reloaded(course)
        XCTAssertEqual(afterRemoval.sharedFolders, ["Concepts", "Tasks", "Tests"])
        XCTAssertEqual(afterRemoval.excludedItems(forScope: FolderScope.shared.exclusionKey), ["Curriculum"])

        guard case .undone = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root }) else {
            return XCTFail("not undone")
        }
        let afterUndo: CourseConfiguration = try reloaded(course)
        XCTAssertEqual(afterUndo.sharedFolders, ["Concepts", "Curriculum", "Tasks", "Tests"])
        XCTAssertEqual(afterUndo.excludedItems(forScope: FolderScope.shared.exclusionKey), [])
        XCTAssertEqual(afterUndo.curriculumFolders, ["Curriculum"])
    }

    // MARK: - What the course needs

    /// Each kind the course needs greys −, does nothing on Delete, and keeps
    /// its ⓘ; a row beside it that may go does not.
    func testWhatTheCourseNeedsGreysRemove() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Tests"]
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        let needed: [(list: String, row: Int, name: String)] = [
            (sharedFoldersTitle, 1, "Curriculum"),
            (sharedFoldersTitle, 3, "Tests"),
            ("Per-section folders", 0, "All Classes"),
            ("Per-section files", 0, "index.md"),
        ]
        for (list, row, name) in needed {
            host.select(row: row, in: try table(titled: list, in: host))
            XCTAssertEqual(enabled("removeFrom-" + list, in: host), "0", name)
            XCTAssertEqual(enabled("whyBlocked-" + name, in: host), "1", name)
            host.pressDelete()
        }
        XCTAssertEqual(course.configuration.sharedFolders, ["Concepts", "Curriculum", "Tasks", "Tests"])
        XCTAssertEqual(course.configuration.perSectionFolders, ["All Classes", "Tasks"])
        XCTAssertEqual(course.configuration.perSectionFiles, ["index.md", "Announcements.md"])
        XCTAssertFalse(trailText().contains("could not remove"), "nothing was asked, so nothing was told")

        host.select(row: 0, in: try table(titled: sharedFoldersTitle, in: host))
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "1")
    }

    /// One of two curriculum folders with a map is not needed as a curriculum
    /// folder, but it is still the last one that counts for marks: − is greyed
    /// like its tick under Marks. The other curriculum folder may go.
    func testACurriculumFolderThatIsTheLastMarksFolderGreysRemove() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let second: String = "College Board Curriculum"
        for folder in ["Curriculum", second] {
            let folderURL: URL = course.directoryURL.appendingPathComponent(folder)
            try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
            try "Expectation".write(
                to: folderURL.appendingPathComponent("A1.1.md"), atomically: true, encoding: .utf8
            )
        }
        course.configuration.sharedFolders = ["Concepts", "Curriculum", "Tasks", "Tests", second]
        course.configuration.curriculumFolders = ["Curriculum", second]
        course.configuration.gradedFolders = [second]
        XCTAssertEqual(CurriculumFolderRule.resolvedFolders(for: course), ["Curriculum", second])
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }

        host.select(row: 4, in: try table(titled: sharedFoldersTitle, in: host))
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "0")
        XCTAssertEqual(enabled("whyBlocked-" + second, in: host), "1")
        // Two tables tick this folder: Curriculum folders, where it may be
        // unticked, and Marks, where it may not.
        var tickStates: [String] = []
        for tick in AccessibilityTree(ofWindowTitled: windowTitle(of: host)).elements(identifiedAs: "toggle-" + second) {
            tickStates.append(tick.enabled ?? "")
        }
        XCTAssertEqual(tickStates.sorted(), ["0", "1"], "the tick under Marks is greyed too")
        host.pressDelete()
        XCTAssertEqual(course.configuration.sharedFolders, ["Concepts", "Curriculum", "Tasks", "Tests", second])
        XCTAssertEqual(
            CourseSettingsView(course: course, session: session).sharedFolderProtection(for: second),
            .blocked(reason: SpecialNames.lastGradedFolderBlocked)
        )

        host.select(row: 1, in: try table(titled: sharedFoldersTitle, in: host))
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "1")
    }

    /// The last folder that counts for marks: its tick is greyed, and its ⓘ
    /// says why and leaves the trail line.
    func testTheLastMarksFolderCannotBeUntickedAndSaysWhy() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Tests"]
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        let marks: AccessibilityTree = AccessibilityTree(ofWindowTitled: windowTitle(of: host))
        XCTAssertFalse(marks.elements(identifiedAs: "toggle-Tests").isEmpty)
        XCTAssertEqual(enabled("toggle-Tests", in: host), "0")
        XCTAssertEqual(enabled("toggle-Tasks", in: host), "1")

        press("whyBlockedToggle-Tests", in: host)
        XCTAssertTrue(
            trailText().contains("from the marks list — " + SpecialNames.lastGradedFolderBlocked), trailText()
        )
    }

    /// A row the course needs has no Remove in its right-click menu, and no
    /// divider left at its end; its − is grey, and a row it can do without
    /// has Remove (ruling 209.24K). MUST FAIL with Remove drawn dimmed.
    func testARowsMenuLeavesOutRemoveForWhatTheCourseNeeds() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Tests"]
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        let list: NSTableView = try table(titled: sharedFoldersTitle, in: host)
        host.select(row: 3, in: list)
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "0", "− under the list stays grey")

        XCTAssertEqual(try menuTitles(ofRow: 3, in: list, of: host), ["Rename…"], "Tests, the last folder that counts for marks")
        XCTAssertEqual(try menuTitles(ofRow: 2, in: list, of: host), ["Rename…", "-", "Remove"], "Tasks")
    }

    /// The titles of the right-click menu of a row, "-" for a divider.
    func menuTitles(ofRow row: Int, in table: NSTableView, of host: TableHost) throws -> [String] {
        let rowRect: NSRect = table.rect(ofRow: row)
        let place: NSPoint = table.convert(NSPoint(x: rowRect.midX, y: rowRect.midY), to: nil)
        let click: NSEvent = try XCTUnwrap(NSEvent.mouseEvent(
            with: .rightMouseDown, location: place, modifierFlags: [], timestamp: 0,
            windowNumber: host.window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1
        ))
        let menu: NSMenu = try XCTUnwrap(table.menu(for: click))
        menu.update()
        var titles: [String] = []
        for item in menu.items {
            titles.append(item.isSeparatorItem ? "-" : item.title)
        }
        return titles
    }

    /// A folder deleted in the Finder since the page was drawn makes another
    /// the last one: the untick does nothing, and the page draws it greyed.
    func testATickThatBecameNeededDoesNothingAndIsDrawnGreyed() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Concepts", "Tests"]
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        XCTAssertEqual(enabled("toggle-Tests", in: host), "1")
        try FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent("Concepts"))

        press("toggle-Tests", in: host)
        XCTAssertEqual(course.configuration.gradedFolders, ["Concepts", "Tests"])
        XCTAssertEqual(enabled("toggle-Tests", in: host), "0")
        XCTAssertFalse(trailText().contains("could not remove"))
    }

    /// The same for −.
    func testARowThatBecameNeededStaysAndIsDrawnGreyed() throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.gradedFolders = ["Concepts", "Tests"]
        let host: TableHost = try shownForm(for: course)
        defer { host.close() }
        host.select(row: 3, in: try table(titled: sharedFoldersTitle, in: host))
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "1")
        try FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent("Concepts"))

        press("removeFrom-" + sharedFoldersTitle, in: host)
        XCTAssertEqual(course.configuration.sharedFolders, ["Concepts", "Curriculum", "Tasks", "Tests"])
        XCTAssertEqual(enabled("removeFrom-" + sharedFoldersTitle, in: host), "0")
        XCTAssertFalse(trailText().contains("could not remove"))
    }
}
