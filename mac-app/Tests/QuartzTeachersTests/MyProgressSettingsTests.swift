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
        FolderRenameRun.quitIsGoingAhead = false
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func configuration(_ values: [String: Any]) -> CourseConfiguration {
        return CourseConfiguration(values: values, lastSavedData: Data())
    }

    /// A course with these settings, in a working folder of its own.
    func course(_ values: [String: Any], in folder: String = "Mine") -> Course {
        return Course(
            code: "ICS3U",
            directoryURL: root.appendingPathComponent(folder).appendingPathComponent("courses/ICS3U"),
            configuration: configuration(values)
        )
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
        XCTAssertEqual(CourseSettingsWording.myProgressHeadingRepeated, words["myProgressHeadingRepeated"] as? String)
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
            let course: Course = course(values)
            let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
            if let removed = one["remove"] as? [String] {
                var ids: Set<String> = []
                for heading in removed {
                    ids.insert(SuccessCriteriaHeadingsList.rowID(for: heading))
                }
                list.select(rowsWithIDs: ids, for: course)
                list.removeSelected(from: course)
            } else {
                var typed: String = ""
                if let renamed = one["rename"] as? [String] {
                    list.rename(renamed[0], in: course)
                    typed = renamed[1]
                } else {
                    list.add(to: course)
                    XCTAssertFalse(list.showsPlaceholders(for: course), name)
                    typed = try XCTUnwrap(one["add"] as? String, name)
                }
                list.type(typed, in: course)
                list.endEdit(try XCTUnwrap(list.edit?.id, name))
            }
            XCTAssertEqual(course.configuration.values[key] as? [String], one["after"] as? [String], name)
            XCTAssertEqual(names(of: list.rows(for: course)), one["shown"] as? [String], name)
            XCTAssertEqual(list.showsPlaceholders(for: course), one["placeholders"] as? Bool, name)
            XCTAssertEqual(list.selected, Set(try XCTUnwrap(one["selected"] as? [String])), name)
            XCTAssertEqual(list.edit?.repeatedHeading, one["marked"] as? String, name)
            XCTAssertEqual(list.edit != nil, one["marked"] != nil, name)
            XCTAssertEqual(list.canRemove(from: course), !list.selected.isEmpty || list.edit != nil, name)
        }
    }

    func rowIDs(_ headings: [String]) -> Set<String> {
        var ids: Set<String> = []
        for heading in headings {
            ids.insert(SuccessCriteriaHeadingsList.rowID(for: heading))
        }
        return ids
    }

    /// What may happen while a row is being typed in.
    func testWhatHappensWhileTypingLeavesWhatTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try settings()["whileTypingCases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            var values: [String: Any] = [:]
            if let before = one["before"] as? [String] {
                values[key] = before
            }
            let course: Course = course(values)
            let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
            if let renamed = one["rename"] as? [String] {
                list.rename(renamed[0], in: course)
                list.type(renamed[1], in: course)
            } else {
                list.add(to: course)
                list.type(try XCTUnwrap(one["add"] as? String, name), in: course)
            }
            let rows: [String] = one["rows"] as? [String] ?? []
            if one["returnFirst"] as? Bool == true {
                list.endEdit(try XCTUnwrap(list.edit?.id, name))
                XCTAssertNotNil(list.edit?.repeatedHeading, name)
            }
            if let clicked = one["clickFirst"] as? [String] {
                list.select(rowsWithIDs: rowIDs(clicked), for: course)
                XCTAssertNotNil(list.edit?.repeatedHeading, name)
            }
            switch try XCTUnwrap(one["then"] as? String, name) {
            case "escape":
                list.cancelEdit(in: course)
            case "minus":
                list.removeSelected(from: course)
            case "click":
                list.select(rowsWithIDs: rowIDs(rows), for: course)
            case "type":
                list.endEdit(try XCTUnwrap(list.edit?.id, name))
                XCTAssertNotNil(list.edit?.repeatedHeading, name)
                list.type(try XCTUnwrap(one["typed"] as? String, name), in: course)
            case "goesAway":
                list.closeEveryRow()
            case "switchOff":
                list.finishTheRowBeingTyped()
            case "menuRemove":
                list.removeFromTheRowMenu(Set(rows), from: course)
            case "plus":
                list.add(to: course)
            case "menuRename":
                list.rename(try XCTUnwrap(rows.first, name), in: course)
            case "anotherCourse":
                let other: Course = self.course([key: rows], in: "Other")
                list.type("x", in: other)
                list.cancelEdit(in: other)
                list.pageShowsAnotherCourse()
                list.type("x", in: other)
                list.cancelEdit(in: other)
                list.removeSelected(from: other)
                XCTAssertEqual(other.configuration.values[key] as? [String], rows, name)
            default:
                XCTFail("not known: " + name)
            }
            if let finished = one["finishes"] as? String {
                list.type(finished, in: course)
                list.endEdit(try XCTUnwrap(list.edit?.id, name))
            }
            XCTAssertEqual(course.configuration.values[key] as? [String], one["after"] as? [String], name)
            XCTAssertEqual(list.selected, Set(try XCTUnwrap(one["selected"] as? [String])), name)
            XCTAssertEqual(list.edit?.text, one["nowTyping"] as? String, name)
            var marked: [String] = []
            if let heading = one["marked"] as? String {
                marked = [heading]
            }
            XCTAssertEqual(list.repeatedHeadings(for: course), marked, name)
            var waiting: [String] = []
            for row in list.openRows where row.id != list.edit?.id {
                waiting.append(row.text)
            }
            XCTAssertEqual(waiting, one["waiting"] as? [String] ?? [], name)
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
        let course: Course = course([key: ["Learning goals", "I can"]])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        XCTAssertEqual(names(of: list.rows(for: course)), ["I can", "Learning goals"])
        list.rename("I can", in: course)
        list.type("I can", in: course)
        list.endEdit(list.edit?.id ?? UUID())
        XCTAssertEqual(course.configuration.values[key] as? [String], ["Learning goals", "I can"])
    }

    func testEscapeGivesBackWhatWasThere() {
        let course: Course = course([:])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        list.add(to: course)
        list.type("I can", in: course)
        XCTAssertEqual(course.configuration.successCriteriaHeadings, ["I can"])
        list.cancelEdit(in: course)
        XCTAssertNil(course.configuration.values[key])
        XCTAssertTrue(list.showsPlaceholders(for: course))
    }

    func testAPlaceholderCannotBeSelected() {
        let course: Course = course([:])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        var ids: Set<String> = []
        for row in list.rows(for: course) {
            ids.insert(row.id)
        }
        list.select(rowsWithIDs: ids, for: course)
        XCTAssertTrue(list.selectedRowIDs(for: course).isEmpty)
        XCTAssertFalse(list.canRemove(from: course))
    }

    /// An edit is of the settings file it was begun in: another working
    /// folder's course with the same code takes nothing from it. The course
    /// read again from the same file goes on with it.
    func testAnEditBelongsToTheFileItWasBegunIn() {
        let mine: Course = course([key: ["Mine"]])
        let other: Course = course([key: ["Second folder"]], in: "Other")
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        list.rename("Mine", in: mine)
        list.type("Mine and more", in: mine)

        XCTAssertNil(list.edit(in: other))
        XCTAssertEqual(names(of: list.rows(for: other)), ["Second folder"])
        XCTAssertFalse(list.canRemove(from: other))
        XCTAssertTrue(list.selectedRowIDs(for: other).isEmpty)
        list.type("x", in: other)
        list.cancelEdit(in: other)
        list.removeSelected(from: other)
        XCTAssertEqual(other.configuration.values[key] as? [String], ["Second folder"])

        let again: Course = course([key: ["Mine"]])
        list.type("Mine again", in: again)
        XCTAssertEqual(again.configuration.successCriteriaHeadings, ["Mine again"])
    }

    /// Another row chosen with the one being typed in (Shift or Command held)
    /// ends the edit, and both are selected.
    func testChoosingAnotherRowTooSelectsBoth() {
        let course: Course = course([key: ["A", "B", "C"]])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        list.rename("A", in: course)
        list.type("AA", in: course)
        let ids: Set<String> = [
            SuccessCriteriaHeadingsList.rowID(for: "A"), SuccessCriteriaHeadingsList.rowID(for: "C"),
        ]
        list.select(rowsWithIDs: ids, for: course)
        XCTAssertNil(list.edit)
        XCTAssertEqual(list.selected, ["AA", "C"])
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

        list.add(to: course)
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
        list.rename("Goals", in: course)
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

    /// The box being typed in takes the row it is in and no more: none of it
    /// is cut off, and no other row moves.
    func testTheBoxFitsInItsRow() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        list.rename("B", in: course)
        try await wait("the renamed row has a box", until: { return box(in: host.window.contentView) != nil })
        host.pump()
        try checkTheBox(isInRow: 1, of: host)
        list.add(to: course)
        try await wait("the new row has a box", until: { return host.tables().first?.numberOfRows == 4 })
        host.pump()
        try checkTheBox(isInRow: 3, of: host)
    }

    func checkTheBox(isInRow typedRow: Int, of host: TableHost) throws {
        let table: NSTableView = try XCTUnwrap(host.tables().first)
        for row in 0..<table.numberOfRows {
            XCTAssertEqual(table.rect(ofRow: row).height, ListTableMetrics.rowHeight, "row \(row)")
        }
        let field: NSTextField = try XCTUnwrap(box(in: host.window.contentView))
        let boxFrame: NSRect = field.convert(field.bounds, to: table)
        XCTAssertTrue(table.rect(ofRow: typedRow).contains(boxFrame), "\(boxFrame)")
        XCTAssertTrue(table.visibleRect.contains(boxFrame), "\(boxFrame) is cut off by \(table.visibleRect)")
    }

    /// A disabled `Table` leaves its text as it was, so the list dims it.
    func testTheHeadingsLookGreyWhileTheSwitchIsOff() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["Learning goals"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        host.window.appearance = NSAppearance(named: .aqua)
        host.pump()
        let whileOn: CGFloat = try contrastOfTheFirstRow(in: host)
        list.select(rowsWithIDs: [SuccessCriteriaHeadingsList.rowID(for: "Learning goals")], for: course)
        host.pump()
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 0))
        course.configuration.includesMyProgress = false
        host.pump()
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(), "a greyed row is highlighted")
        let whileOff: CGFloat = try contrastOfTheFirstRow(in: host)
        XCTAssertGreaterThan(whileOn, 0.5, "the premise: the heading was drawn")
        XCTAssertGreaterThan(whileOff, 0.05, "the heading can still be read")
        XCTAssertLessThan(whileOff, whileOn * 0.6)
    }

    /// How far apart the darkest and the lightest points of a row's text are.
    func contrastOfTheFirstRow(in host: TableHost) throws -> CGFloat {
        let content: NSView = try XCTUnwrap(host.window.contentView)
        let table: NSTableView = try XCTUnwrap(host.tables().first)
        let area: NSRect = table.convert(table.rect(ofRow: 0).insetBy(dx: 12, dy: 5), to: content)
        let picture: NSBitmapImageRep = try XCTUnwrap(content.bitmapImageRepForCachingDisplay(in: area))
        content.cacheDisplay(in: area, to: picture)
        var darkest: CGFloat = 1
        var lightest: CGFloat = 0
        for x in 0..<picture.pixelsWide {
            for y in 0..<picture.pixelsHigh {
                if let colour = picture.colorAt(x: x, y: y)?.usingColorSpace(.deviceGray) {
                    darkest = min(darkest, colour.whiteComponent)
                    lightest = max(lightest, colour.whiteComponent)
                }
            }
        }
        return lightest - darkest
    }

    /// The row clicked is the one selected, so − removes what is highlighted;
    /// the name being typed is kept. Its new name moves it down the list, so
    /// the row clicked is no longer in the place that was clicked. (The table
    /// is given the keyboard and the row in one turn, as a quick click does;
    /// the next test holds the button down.)
    func testClickingAnotherRowWhileTypingSelectsThatRow() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        list.rename("A", in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("Z", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == "Z" })
        // The table has drawn the last key before the click, as it has by the
        // time a hand reaches the mouse.
        host.pump()
        host.select(row: 1, in: try XCTUnwrap(host.tables().first))
        try await wait("the edit has ended", until: { return list.edit == nil })
        host.pump()
        XCTAssertEqual(list.selected, ["B"])
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 0))
        try await wait("the file has the name", until: { return try onDisk(course)[key] as? [String] == ["B", "C", "Z"] })
        list.removeSelected(from: course)
        try await wait("B is removed", until: { return try onDisk(course)[key] as? [String] == ["C", "Z"] })
    }

    /// The mouse button held down on another row: the box has lost the
    /// keyboard, and the table has not yet said which row was pressed. The
    /// rows may not change places until it has, or the row that moved to that
    /// place is the one selected.
    func testHoldingTheMouseButtonOnAnotherRowSelectsThatRow() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        list.rename("A", in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("Z", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == "Z" })
        host.pump()

        let table: NSTableView = try XCTUnwrap(host.tables().first)
        _ = host.window.makeFirstResponder(table)
        runAsATableFollowingAClick()
        XCTAssertNil(box(in: host.window.contentView)?.currentEditor(), "the premise: the box has lost the keyboard")
        XCTAssertNotNil(list.edit, "the edit ended while the button was down")
        XCTAssertEqual(names(of: list.rows(for: course)), ["A", "B", "C"], "the rows moved while the button was down")
        table.selectRowIndexes(IndexSet(integer: 1), byExtendingSelection: false)
        host.pump()
        XCTAssertNil(list.edit)
        XCTAssertEqual(list.selected, ["B"])
        XCTAssertEqual(names(of: list.rows(for: course)), ["B", "C", "Z"])
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 0))
    }

    /// The run loop in the mode a table keeps it in while the button is down.
    func runAsATableFollowingAClick() {
        let end: Date = Date().addingTimeInterval(0.3)
        while Date() < end {
            _ = RunLoop.main.run(mode: .eventTracking, before: end)
        }
    }

    /// The switch turned off while a row is typed in: the name is kept as
    /// Return keeps it, no box is left, and the choice is back with the switch.
    func testTurningTheSwitchOffWhileTypingKeepsTheName() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        list.rename("A", in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("Z", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == "Z" })
        course.configuration.includesMyProgress = false
        try await wait("the edit has ended", until: { return list.edit == nil })
        host.pump()
        XCTAssertNil(box(in: host.window.contentView), "a box is left")
        XCTAssertFalse(host.window.firstResponder is NSTextView, "something still has the keyboard")
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet())
        try await wait("the file has both", until: {
            let saved: [String: Any] = try onDisk(course)
            return saved[key] as? [String] == ["B", "Z"] && saved["include_my_progress"] as? Bool == false
        })
        course.configuration.includesMyProgress = true
        host.pump()
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 1), "Z is not selected again")
    }

    /// + while a row is selected: the table moving its highlight to the new
    /// row is not a click on another row.
    func testAddingWhileARowIsSelectedKeepsTheNewRow() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        host.select(row: 1, in: try XCTUnwrap(host.tables().first))
        XCTAssertEqual(list.selected, ["B"])
        list.add(to: course)
        try await wait("the new row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        host.pump()
        XCTAssertNotNil(list.edit)
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 3))
    }

    /// Remove from the menu of another row while one is being typed in: the
    /// name typed is kept, the row goes and stays gone, a step each.
    func testRemoveFromTheRowMenuWhileTyping() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        let autosave: SettingsAutosave = session.autosave(for: course)
        await autosave.untilEverythingIsWritten()
        let steps: Int = try UndoJournal(folderURL: listFolder).read().records.count
        list.rename("A", in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("AA", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == "AA" })
        let menu: NSMenu = try XCTUnwrap(rowMenu(ofRow: 1, in: try XCTUnwrap(host.tables().first)))
        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Remove"))
        try await wait("the file has both", until: { return try onDisk(course)[key] as? [String] == ["AA", "C"] })
        await autosave.untilEverythingIsWritten()
        XCTAssertNil(list.edit)
        XCTAssertEqual(names(of: list.rows(for: course)), ["AA", "C"])
        XCTAssertEqual(try UndoJournal(folderURL: listFolder).read().records.count, steps + 2)

        _ = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root })
        XCTAssertEqual(try headingsOnDisk(course), ["AA", "B", "C"], "the removal is undone first")
        _ = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root })
        XCTAssertEqual(try headingsOnDisk(course), ["A", "B", "C"], "then the new name")
    }

    /// A heading another row has: the row stays, marked, and nothing is
    /// written until the name is one the list does not have.
    func testAHeadingAlreadyInTheListStaysMarkedAndIsNotSaved() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["I can", "Learning goals"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        let autosave: SettingsAutosave = session.autosave(for: course)
        await autosave.untilEverythingIsWritten()
        let steps: Int = try stepCount()
        list.rename("I can", in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type("learning goals:", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == "learning goals:" })
        host.pump()
        XCTAssertNil(list.edit?.repeatedHeading, "marked at a keystroke")

        host.window.makeFirstResponder(nil)
        try await wait("the row is marked", until: { return list.edit?.repeatedHeading == "Learning goals" })
        host.pump()
        XCTAssertEqual(box(in: host.window.contentView)?.stringValue, "learning goals:", "what was typed is gone")
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try headingsOnDisk(course), ["I can", "Learning goals"])
        XCTAssertEqual(try stepCount(), steps)

        host.window.makeFirstResponder(try XCTUnwrap(box(in: host.window.contentView)))
        host.pump()
        try type("Today I can", into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the mark goes", until: { return list.edit != nil && list.edit?.repeatedHeading == nil })
        host.window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try headingsOnDisk(course) == ["Learning goals", "Today I can"] })
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), steps + 1)
    }

    /// The box of a row renamed to `heading`, left, and marked.
    func leaveAMarkedRow(
        renaming original: String, to heading: String, list: SuccessCriteriaHeadingsList, course: Course, host: TableHost
    ) async throws {
        list.rename(original, in: course)
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        try type(heading, into: try XCTUnwrap(box(in: host.window.contentView)))
        try await wait("the model has it", until: { return list.edit?.text == heading })
        host.pump()
        host.window.makeFirstResponder(nil)
        try await wait("the row is marked", until: { return list.edit?.repeatedHeading != nil })
        host.pump()
    }

    /// Ruling 207, 1a. Another row removed beside a marked one: only that
    /// row goes, and it is written although the marked row is still open.
    /// The row it repeats removed: what was typed is saved, a step of its own.
    func testRemovingOtherRowsBesideAMarkedOne() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B", "C"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        let autosave: SettingsAutosave = session.autosave(for: course)
        await autosave.untilEverythingIsWritten()
        let steps: Int = try stepCount()
        try await leaveAMarkedRow(renaming: "A", to: "b", list: list, course: course, host: host)

        host.select(row: 2, in: try XCTUnwrap(host.tables().first))
        host.pump()
        XCTAssertEqual(list.selected, ["C"])
        XCTAssertEqual(host.tables().first?.selectedRowIndexes, IndexSet(integer: 2))
        host.pressDelete()
        try await wait("the file has it", until: { return try headingsOnDisk(course) == ["A", "B"] })
        await autosave.untilEverythingIsWritten()
        host.pump()
        XCTAssertEqual(box(in: host.window.contentView)?.stringValue, "b", "what was typed is gone")
        XCTAssertEqual(list.repeatedHeadings(for: course), ["B"])
        XCTAssertEqual(try stepCount(), steps + 1)

        host.select(row: 1, in: try XCTUnwrap(host.tables().first))
        host.pump()
        XCTAssertEqual(list.selected, ["B"])
        host.pressDelete()
        try await wait("the file has what was typed", until: { return try headingsOnDisk(course) == ["b"] })
        await autosave.untilEverythingIsWritten()
        host.pump()
        XCTAssertNil(box(in: host.window.contentView))
        XCTAssertEqual(list.selected, ["b"])
        XCTAssertEqual(try stepCount(), steps + 3, "the removal and the new heading are a step each")
        _ = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root })
        XCTAssertEqual(try headingsOnDisk(course), ["A"], "the new heading is undone first")
        _ = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in self.root })
        XCTAssertEqual(try headingsOnDisk(course), ["A", "B"], "then the removal")
    }

    /// + with a row marked opens a second box, which has the keyboard; what
    /// is typed there is saved while the first waits.
    func testAddingBesideAMarkedRow() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        await session.autosave(for: course).untilEverythingIsWritten()
        try await leaveAMarkedRow(renaming: "A", to: "b", list: list, course: course, host: host)
        list.add(to: course)
        try await wait("the new row has the keyboard", until: {
            return boxWithTheKeyboard(in: host)?.stringValue == ""
        })
        try type("C", into: try XCTUnwrap(boxWithTheKeyboard(in: host)))
        try await wait("the model has it", until: { return list.edit?.text == "C" })
        host.pump()
        XCTAssertEqual(try headingsOnDisk(course), ["A", "B"], "a keystroke is written")
        host.window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try headingsOnDisk(course) == ["A", "B", "C"] })
        host.pump()
        XCTAssertEqual(box(in: host.window.contentView)?.stringValue, "b")
        XCTAssertEqual(list.repeatedHeadings(for: course), ["B"])
    }

    /// Two rows that take each other's place: the second is saved once the
    /// first is.
    func testAMarkedRowSavedLetsAnotherBeSaved() {
        let course: Course = course([key: ["A", "B", "C"]])
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        list.rename("C", in: course)
        list.type("a", in: course)
        list.rename("A", in: course)
        list.type("b", in: course)
        list.finishTheRowBeingTyped()
        XCTAssertEqual(list.repeatedHeadings(for: course), ["A", "B"])
        list.removeFromTheRowMenu(["B"], from: course)
        XCTAssertEqual(course.configuration.successCriteriaHeadings, ["a", "b"])
        XCTAssertTrue(list.openRows.isEmpty)
    }

    /// The switch turned off and on with a row marked: grey with no box or
    /// sentence, then marked as before. The window closed: dropped.
    func testAMarkedRowWaitsForTheSwitchAndIsDroppedWithTheWindow() async throws {
        let course: Course = try makeCourse(with: ["A", "B"], in: root.appendingPathComponent("Marked"))
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        try await leaveAMarkedRow(renaming: "A", to: "b", list: list, course: course, host: host)
        course.configuration.includesMyProgress = false
        try await wait("the box is gone", until: { return box(in: host.window.contentView) == nil })
        XCTAssertEqual(list.edit?.text, "b")
        course.configuration.includesMyProgress = true
        try await wait("the box is back", until: { return box(in: host.window.contentView)?.stringValue == "b" })
        host.pump()
        XCTAssertNil(boxWithTheKeyboard(in: host), "the box took the keyboard from the switch")
        XCTAssertEqual(list.repeatedHeadings(for: course), ["B"])

        host.close()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try headingsOnDisk(course), ["A", "B"])
    }

    /// The sentence is under the list for as long as the row is marked, and
    /// VoiceOver hears it on the box as well.
    func testVoiceOverHearsWhyTheRowIsMarked() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["I can", "Learning goals"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        host.window.title = "my-progress-\(UUID().uuidString)"
        list.rename("I can", in: course)
        host.pump()
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        list.type("learning goals", in: course)
        host.pump()
        XCTAssertTrue(sentences(in: host.window).isEmpty, "marked at a keystroke")

        list.endEdit(try XCTUnwrap(list.edit?.id))
        host.pump()
        let sentence: String = "“Learning goals” is already in the list. Type a different heading."
        XCTAssertEqual(sentences(in: host.window), [sentence])
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: host.window.title)
        let box: AccessibilityTree.Element = try XCTUnwrap(read.element(identifiedAs: "editing-Success criteria headings"))
        XCTAssertEqual(box.help, sentence)

        list.type("Today I can", in: course)
        host.pump()
        XCTAssertTrue(sentences(in: host.window).isEmpty, "the mark outlasts the repeat")
    }

    /// The sentences under the list, as VoiceOver is given them.
    func sentences(in window: NSWindow) -> [String] {
        var sentences: [String] = []
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        for element in read.elements(identifiedAs: "problem-Success criteria headings") {
            sentences.append(element.value)
        }
        return sentences
    }

    func testRenameFromTheRowMenuGivesTheRowABox() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        course.configuration.successCriteriaHeadings = ["A", "B"]
        let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
        let host: TableHost = host(course, list: list)
        defer { host.close() }
        let menu: NSMenu = try XCTUnwrap(rowMenu(ofRow: 0, in: try XCTUnwrap(host.tables().first)))
        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Rename"))
        try await wait("the row has the keyboard", until: { return box(in: host.window.contentView)?.currentEditor() != nil })
        XCTAssertEqual(list.edit?.original, "A")
    }

    // MARK: - On the page itself

    /// More rows than any other list on the page, so that this one is known.
    let numberOfRowsOnThePage: Int = 13

    func headingsOnThePage() -> [String] {
        var headings: [String] = []
        for number in 1...numberOfRowsOnThePage {
            headings.append(String(format: "Heading %02d", number))
        }
        return headings
    }

    /// `headingsOnThePage` with the first renamed.
    func headingsOnThePage(firstRenamed name: String) -> [String] {
        var headings: [String] = headingsOnThePage()
        headings.removeFirst()
        headings.append(name)
        return headings
    }

    func headingsOnDisk(_ course: Course) throws -> [String]? {
        return try onDisk(course)[key] as? [String]
    }

    func stepCount() throws -> Int {
        return try UndoJournal(folderURL: listFolder).read().records.count
    }

    func makeCourse(with headings: [String], in folder: URL) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: folder)
        course.configuration.successCriteriaHeadings = headings
        _ = try course.configuration.write(to: course.configFileURL)
        return course
    }

    func readAgain(_ course: Course) throws -> Course {
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        return Course(code: course.code, directoryURL: course.directoryURL, configuration: loaded)
    }

    /// The menu a right-click on this row opens.
    func rowMenu(ofRow row: Int, in table: NSTableView) -> NSMenu? {
        let rowRect: NSRect = table.rect(ofRow: row)
        let click: NSEvent? = NSEvent.mouseEvent(
            with: .rightMouseDown, location: table.convert(NSPoint(x: rowRect.midX, y: rowRect.midY), to: nil),
            modifierFlags: [], timestamp: 0, windowNumber: table.window?.windowNumber ?? 0, context: nil,
            eventNumber: 0, clickCount: 1, pressure: 1
        )
        guard let click, let menu = table.menu(for: click) else {
            return nil
        }
        menu.update()
        // As AppKit does when a menu closes. Without it the table goes on
        // drawing the menu's outline round the row, and stops the test run
        // when the menu's own Remove has taken that row away.
        table.didCloseMenu(menu, with: click)
        return menu
    }

    /// The whole Course Settings page, its first heading renamed from its
    /// menu and `Zebra` typed over it, with the keyboard still in the row.
    func pageWithZebraHalfTyped(_ shown: SettingsWhenLeavingTests.Shown) async throws -> TableHost {
        let course: Course = try XCTUnwrap(shown.course)
        let host: TableHost = TableHost(
            SettingsWhenLeavingTests.Page(shown: shown, session: session), size: NSSize(width: 900, height: 5000)
        )
        var headingsTables: [NSTableView] = []
        for table in host.tables() {
            if table.numberOfRows == numberOfRowsOnThePage {
                headingsTables.append(table)
            }
        }
        XCTAssertEqual(headingsTables.count, 1, "the premise: one list has this many rows")
        let menu: NSMenu = try XCTUnwrap(rowMenu(ofRow: 0, in: try XCTUnwrap(headingsTables.first)))
        menu.performActionForItem(at: menu.indexOfItem(withTitle: "Rename"))
        try await wait("the row has the keyboard", until: { return boxWithTheKeyboard(in: host) != nil })
        let field: NSTextField = try XCTUnwrap(boxWithTheKeyboard(in: host))
        XCTAssertEqual(field.stringValue, "Heading 01")
        try type("Zebra", into: field)
        let typed: [String] = headingsOnThePage(firstRenamed: "Zebra")
        try await wait("the form has it", until: { return course.configuration.successCriteriaHeadings == typed })
        host.pump()
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage(), "the premise: nothing is written while it is typed")
        return host
    }

    func boxWithTheKeyboard(in host: TableHost) -> NSTextField? {
        let editor: NSTextView? = host.window.firstResponder as? NSTextView
        return editor?.delegate as? NSTextField
    }

    /// The same course code in another working folder keeps the page. What was
    /// typed is the first course's; no later key reaches the second.
    func testAnotherWorkingFoldersCourseNeverTakesAHeadingBeingTyped() async throws {
        for escapeIsPressed in [false, true] {
            session = CourseSettingsSession()
            let folder: URL = root.appendingPathComponent(escapeIsPressed ? "Escape" : "Typing")
            let course: Course = try makeCourse(with: headingsOnThePage(), in: folder)
            let other: Course = try makeCourse(with: ["Second folder"], in: folder.appendingPathComponent("Other"))
            let shown: SettingsWhenLeavingTests.Shown = SettingsWhenLeavingTests.Shown(course: course)
            let stepsBefore: Int = try stepCount()
            let host: TableHost = try await pageWithZebraHalfTyped(shown)
            defer { host.close() }
            shown.course = other
            let typed: [String] = headingsOnThePage(firstRenamed: "Zebra")
            try await wait("the first course has it", until: { return try headingsOnDisk(course) == typed })
            host.pump()
            if escapeIsPressed {
                host.press(keyCode: 53, characters: "\u{1b}")
            } else if let editor = host.window.firstResponder as? NSTextView {
                editor.insertText("x", replacementRange: editor.selectedRange())
            }
            host.pump()
            host.window.makeFirstResponder(nil)
            host.pump()
            await session.autosave(for: other).untilEverythingIsWritten()
            XCTAssertEqual(other.configuration.successCriteriaHeadings, ["Second folder"], "Escape: \(escapeIsPressed)")
            XCTAssertEqual(try headingsOnDisk(other), ["Second folder"], "Escape: \(escapeIsPressed)")
            XCTAssertEqual(try headingsOnDisk(course), typed)
            XCTAssertTrue(session.autosave(for: other).keysBeingTyped.isEmpty)
            XCTAssertEqual(try stepCount(), stepsBefore + 1)
        }
    }

    /// The course read again from the same file, as every Edit > Undo does:
    /// the row goes on being typed in.
    func testTheCourseReadAgainKeepsTheHeadingBeingTyped() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let shown: SettingsWhenLeavingTests.Shown = SettingsWhenLeavingTests.Shown(course: course)
        let host: TableHost = try await pageWithZebraHalfTyped(shown)
        defer { host.close() }
        let again: Course = try readAgain(course)
        shown.course = again
        try await wait("the form shows the new course", until: { return session.writesFor(again) })
        host.pump()
        let editor: NSTextView = try XCTUnwrap(host.window.firstResponder as? NSTextView, "the row was closed")
        editor.insertText("s", replacementRange: NSRange(location: (editor.string as NSString).length, length: 0))
        host.pump()
        host.window.makeFirstResponder(nil)
        try await wait("the file has it", until: {
            return try headingsOnDisk(course) == headingsOnThePage(firstRenamed: "Zebras")
        })
    }

    func testClosingTheWindowWritesTheHeadingBeingTyped() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let host: TableHost = try await pageWithZebraHalfTyped(SettingsWhenLeavingTests.Shown(course: course))
        host.close()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage(firstRenamed: "Zebra"))
        XCTAssertEqual(try stepCount(), 1)
    }

    func testQuittingWritesTheHeadingBeingTyped() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let host: TableHost = try await pageWithZebraHalfTyped(SettingsWhenLeavingTests.Shown(course: course))
        defer { host.close() }
        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the write")
        await AppDelegate.waitForWorkUnderWay()
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage(firstRenamed: "Zebra"))
        XCTAssertEqual(try stepCount(), 1)
    }

    /// The row keeps the keyboard, and what is typed after coming back is a
    /// step of its own.
    func testSwitchingAppWritesTheHeadingAndTheRowGoesOn() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let host: TableHost = try await pageWithZebraHalfTyped(SettingsWhenLeavingTests.Shown(course: course))
        defer { host.close() }
        let autosave: SettingsAutosave = session.autosave(for: course)
        AppDelegate().applicationDidResignActive(Notification(name: NSApplication.didResignActiveNotification))
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage(firstRenamed: "Zebra"))
        let editor: NSTextView = try XCTUnwrap(host.window.firstResponder as? NSTextView, "the row was closed")
        editor.insertText("s", replacementRange: NSRange(location: (editor.string as NSString).length, length: 0))
        host.pump()
        XCTAssertEqual(try stepCount(), 1, "a keystroke was written")
        host.window.makeFirstResponder(nil)
        try await wait("the file has it", until: {
            return try headingsOnDisk(course) == headingsOnThePage(firstRenamed: "Zebras")
        })
        XCTAssertEqual(try stepCount(), 2)
    }

    func testEscapeInTheRowGivesBackWhatWasThere() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let host: TableHost = try await pageWithZebraHalfTyped(SettingsWhenLeavingTests.Shown(course: course))
        defer { host.close() }
        host.press(keyCode: 53, characters: "\u{1b}")
        try await wait("the row is closed", until: { return boxWithTheKeyboard(in: host) == nil })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(course.configuration.successCriteriaHeadings, headingsOnThePage())
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage())
        XCTAssertEqual(try stepCount(), 0)
    }

    /// Switching app wrote the text so far, so Escape afterwards writes what
    /// was there before, as a step of its own.
    func testEscapeAfterSwitchingAppWritesWhatWasThere() async throws {
        let course: Course = try makeCourse(with: headingsOnThePage(), in: root)
        let host: TableHost = try await pageWithZebraHalfTyped(SettingsWhenLeavingTests.Shown(course: course))
        defer { host.close() }
        let autosave: SettingsAutosave = session.autosave(for: course)
        AppDelegate().applicationDidResignActive(Notification(name: NSApplication.didResignActiveNotification))
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try headingsOnDisk(course), headingsOnThePage(firstRenamed: "Zebra"))
        host.press(keyCode: 53, characters: "\u{1b}")
        try await wait("the file has what was there", until: { return try headingsOnDisk(course) == headingsOnThePage() })
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 2)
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
            MyProgressSettingsView(course: course, list: list)
        }
        .formStyle(.grouped)
        .environment(\.settingsAutosave, session.autosave(for: course))
        .onChange(of: NSDictionary(dictionary: course.configuration.values), initial: true) {
            session.autosave(for: course).valuesChanged()
        }
    }
}
