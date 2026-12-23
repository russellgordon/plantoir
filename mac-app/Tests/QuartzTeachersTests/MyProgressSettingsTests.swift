import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Course Settings' "My progress" group (#595): the switch and the list show
/// what the build reads, and change that and nothing else
/// (`contracts/shared-rules.json` → `myProgress.settings`). The last tests
/// drive the real table, off the screen.
@MainActor
final class MyProgressSettingsTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var session: CourseSettingsSession = CourseSettingsSession()

    let key: String = "success_criteria_headings"

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("my-progress-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("my-progress-\(unique)", isDirectory: true)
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

    func configuration(_ values: [String: Any]) -> CourseConfiguration {
        return CourseConfiguration(values: values, lastSavedData: Data())
    }

    func settings() throws -> [String: Any] {
        let block: [String: Any] = try SharedRulesContractTests.section("myProgress")
        return try XCTUnwrap(block["settings"] as? [String: Any])
    }

    func names(of rows: [ListTableRow]) -> [String] {
        var names: [String] = []
        for row in rows {
            names.append(row.name)
        }
        return names
    }

    func onDisk(_ course: Course) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: course.configFileURL)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    func wait(_ what: String, until isTrue: () throws -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if try isTrue() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: " + what)
    }

    /// The one box being typed in, or nil.
    func box(in view: NSView?) -> NSTextField? {
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                return field
            }
            if let field = box(in: child) {
                return field
            }
        }
        return nil
    }

    func host(_ course: Course, list: SuccessCriteriaHeadingsList) -> TableHost {
        return TableHost(MyProgressUnderTest(course: course, session: session, list: list))
    }

    func type(_ text: String, into field: NSTextField) throws {
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText(text, replacementRange: editor.selectedRange())
    }

    // MARK: - The contract

    func testTheWordsAreTheContracts() throws {
        let words: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        XCTAssertEqual(CourseSettingsWording.myProgressHeader, words["myProgressHeader"] as? String)
        XCTAssertEqual(CourseSettingsWording.myProgressInclude, words["myProgressInclude"] as? String)
        XCTAssertEqual(CourseSettingsWording.myProgressHeadingsLabel, words["myProgressHeadingsLabel"] as? String)
    }

    func testTheHeadingsAreComparedAsTheBuildComparesThem() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("myProgress")
        let headings: [String: Any] = try XCTUnwrap(block["headings"] as? [String: Any])
        XCTAssertEqual(SuccessCriteriaHeadings.defaults, headings["defaults"] as? [String])
        let cases: [[String: Any]] = try XCTUnwrap(headings["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            let heading: String = try XCTUnwrap(one["heading"] as? String)
            let counting: [String] = one["headings"] as? [String] ?? SuccessCriteriaHeadings.defaults
            let counts: Bool = SuccessCriteriaHeadings.headingThatRepeats(heading, in: counting) != nil
            XCTAssertEqual(counts, one["counts"] as? Bool, heading)
        }
    }

    func testTheOrderIsTheContracts() throws {
        let order: [String: Any] = try XCTUnwrap(try settings()["order"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(order["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            let headings: [String] = try XCTUnwrap(one["headings"] as? [String])
            XCTAssertEqual(
                SuccessCriteriaHeadings.inOrder(headings), one["inOrder"] as? [String], one["name"] as? String ?? ""
            )
        }
    }

    func testEachActionLeavesWhatTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try settings()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            var values: [String: Any] = [:]
            if let before = one["before"] as? [String] {
                values[key] = before
            }
            let configuration: CourseConfiguration = configuration(values)
            let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
            if let removed = one["remove"] as? [String] {
                var ids: Set<String> = []
                for heading in removed {
                    ids.insert(SuccessCriteriaHeadingsList.rowID(for: heading))
                }
                list.select(rowsWithIDs: ids, for: configuration)
                list.removeSelected(from: configuration)
            } else {
                var typed: String = ""
                if let renamed = one["rename"] as? [String] {
                    list.rename(renamed[0], in: configuration)
                    typed = renamed[1]
                } else {
                    list.add(to: configuration)
                    XCTAssertFalse(list.showsPlaceholders(for: configuration), name)
                    typed = try XCTUnwrap(one["add"] as? String, name)
                }
                list.type(typed, in: configuration)
                list.endEdit(try XCTUnwrap(list.edit?.id, name))
            }
            XCTAssertEqual(configuration.values[key] as? [String], one["after"] as? [String], name)
            XCTAssertEqual(names(of: list.rows(for: configuration)), one["shown"] as? [String], name)
            XCTAssertEqual(list.showsPlaceholders(for: configuration), one["placeholders"] as? Bool, name)
            XCTAssertEqual(list.selected, Set(try XCTUnwrap(one["selected"] as? [String])), name)
            XCTAssertEqual(list.canRemove(from: configuration), !list.selected.isEmpty, name)
        }
    }

    // MARK: - The switch

    /// A map written by hand is read; a press replaces it with one boolean.
    func testThePressReplacesAPerSectionMap() {
        let configuration: CourseConfiguration = configuration(
            ["include_my_progress": ["sections": ["section1": false]]]
        )
        XCTAssertFalse(configuration.includesMyProgress)
        XCTAssertTrue(configuration.includesMyProgress(inSection: 2))
        configuration.includesMyProgress = true
        XCTAssertEqual(configuration.values["include_my_progress"] as? Bool, true)
        configuration.includesMyProgress = false
        XCTAssertFalse(configuration.includesMyProgress(inSection: 2))
    }

    // MARK: - The list

    func testAFileInAnotherOrderIsShownInOrderAndNotWritten() {
        let configuration: CourseConfiguration = configuration([key: ["Learning goals", "I can"]])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        XCTAssertEqual(names(of: list.rows(for: configuration)), ["I can", "Learning goals"])
        list.rename("I can", in: configuration)
        list.type("I can", in: configuration)
        list.endEdit(list.edit?.id ?? UUID())
        XCTAssertEqual(configuration.values[key] as? [String], ["Learning goals", "I can"])
    }

    func testEscapeGivesBackWhatWasThere() {
        let configuration: CourseConfiguration = configuration([:])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        list.add(to: configuration)
        list.type("I can", in: configuration)
        XCTAssertEqual(configuration.successCriteriaHeadings, ["I can"])
        list.cancelEdit(in: configuration)
        XCTAssertNil(configuration.values[key])
        XCTAssertTrue(list.showsPlaceholders(for: configuration))
    }

    func testAPlaceholderCannotBeSelected() {
        let configuration: CourseConfiguration = configuration([:])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        var ids: Set<String> = []
        for row in list.rows(for: configuration) {
            ids.insert(row.id)
        }
        list.select(rowsWithIDs: ids, for: configuration)
        XCTAssertTrue(list.selectedRowIDs().isEmpty)
        XCTAssertFalse(list.canRemove(from: configuration))
    }

    // MARK: - In a window

    /// + gives a row that has the keyboard; what is typed is written when
    /// the row is left, as one step, and not before.
    func testANewRowIsTypedInAtOnceAndWrittenWhenItIsLeft() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        XCTAssertEqual(try XCTUnwrap(host.tables().first).numberOfRows, 3)
        XCTAssertEqual(host.tables().first?.rowHeight, ListTableMetrics.rowHeight)

        list.add(to: course.configuration)
        try await wait("the new row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        let field: NSTextField = try XCTUnwrap(box(in: host.window.contentView))
        try type("I can", into: field)
        try await wait("the model has it", until: { return course.configuration.successCriteriaHeadings == ["I can"] })
        host.pump()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertNil(try onDisk(course)[key], "a keystroke was written")

        host.window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try onDisk(course)[key] as? [String] == ["I can"] })
        try await wait("the edit has ended", until: { return list.edit == nil })
        XCTAssertEqual(list.selected, ["I can"])
        XCTAssertEqual(try UndoJournal(folderURL: listFolder).read().records.count, 1)
    }

    /// Return ends the edit too.
    func testReturnEndsTheEdit() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["Goals"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        list.rename("Goals", in: course.configuration)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("I can", into: try XCTUnwrap(box(in: host.window.contentView)))
        host.press(keyCode: 36, characters: "\r")
        try await wait("the edit has ended", until: { return list.edit == nil })
        try await wait("the file has it", until: { return try onDisk(course)[key] as? [String] == ["I can"] })
    }

    /// Delete removes every selected row as one step; the rows an Undo brings
    /// back are selected (Round 43 ruling 71).
    func testDeleteRemovesEverySelectedRowAndUndoSelectsThem() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        let table: NSTableView = try XCTUnwrap(host.tables().first)
        XCTAssertTrue(table.allowsMultipleSelection)
        await session.autosave(for: course).untilEverythingIsWritten()
        let steps: Int = try UndoJournal(folderURL: listFolder).read().records.count

        _ = host.window.makeFirstResponder(table)
        table.selectRowIndexes(IndexSet([0, 2]), byExtendingSelection: false)
        host.pump()
        host.pressDelete()
        try await wait("the file has it", until: { return try onDisk(course)[key] as? [String] == ["B"] })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try UndoJournal(folderURL: listFolder).read().records.count, steps + 1)

        _ = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root })
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        try await wait("the rows are selected", until: { return list.selected == ["A", "C"] })
        XCTAssertEqual(host.tables().first?.numberOfRows, 3)
    }
}

/// The group as Course Settings holds it: in its form, with the page's own
/// way of writing a change.
struct MyProgressUnderTest: View {

    // MARK: - Stored properties

    let course: Course

    let session: CourseSettingsSession

    let list: SuccessCriteriaHeadingsList

    // MARK: - Body

    var body: some View {
        Form {
            MyProgressSettingsView(configuration: course.configuration, list: list)
        }
        .formStyle(.grouped)
        .environment(\.settingsAutosave, session.autosave(for: course))
        .onChange(of: NSDictionary(dictionary: course.configuration.values), initial: true) {
            session.autosave(for: course).valuesChanged()
        }
    }
}
