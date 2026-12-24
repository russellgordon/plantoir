import AppKit
import XCTest
@testable import QuartzTeachers

/// Make Room for Classes… as a table (#1151; Windows' `MakeRoomTableTests`):
/// every page it would change is one row, under the name it has now. The
/// cases are `class-planning.json` → `insertion.table`, each through the
/// menu's own plan on a course built on disk.
@MainActor
final class MakeRoomTableTests: XCTestCase {

    // MARK: - Functions

    private static func contract(_ file: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/\(file)")
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any])
    }

    private static func rule() throws -> [String: Any] {
        let insertion: [String: Any] = try XCTUnwrap(try contract("class-planning.json")["insertion"] as? [String: Any])
        return try XCTUnwrap(insertion["table"] as? [String: Any])
    }

    private static func cases() throws -> [[String: Any]] {
        return try XCTUnwrap(try rule()["cases"] as? [[String: Any]])
    }

    /// A course holding a case's pages and class dates.
    private func course(for testCase: [String: Any], surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        let root: URL = made.root
        addTeardownBlock {
            try? FileManager.default.removeItem(at: root)
        }
        if let word = testCase["word"] as? String {
            made.course.configuration.unitWord = word
        }
        if let scheme = testCase["scheme"] as? String {
            made.course.configuration.classPageScheme = ClassPageScheme.reading(scheme)
        }
        if testCase["club"] as? Bool == true {
            made.course.configuration.classNoun = .meeting
        }
        try made.course.configuration.write(to: made.course.directoryURL.appendingPathComponent("course_config.json"))
        try SectionTimetableStore.applyRememberTimetable(try SectionTimetableStore.planRememberTimetable(
            dates: try XCTUnwrap(testCase["timetable"] as? [String]), source: "typed in", forSection: 1, in: made.course
        ))
        for page in try XCTUnwrap(testCase["existingClasses"] as? [[String: Any]]) {
            let title: String = try XCTUnwrap(page["title"] as? String)
            var created: String = ""
            if let date = page["date"] as? String {
                created = "created: \(date)T07:00:00.000-0400\n"
            }
            let body: String = page["body"] as? String ?? title
            try "---\ntitle: \(title)\npublish: true\n\(created)---\n\n\(body)\n".write(
                to: ClassPages.folderURL(forSection: 1, in: made.course).appendingPathComponent(title + ".md"),
                atomically: true, encoding: .utf8
            )
        }
        return made
    }

    /// What a surface answers to the plan of a case.
    private func plan(_ testCase: [String: Any], surface: AssistToolRunner.Surface) async throws -> AssistToolOutcome {
        let made: AssistFixture.Made = try course(for: testCase, surface: surface)
        let day: Any? = testCase["insertAtNumber"] ?? testCase["insertAtDay"]
        let arguments: [String: Any] = [
            "course": "ICS3U",
            "section": 1,
            "unit": testCase["insertAtUnit"] as? Int ?? 1,
            "atDay": try XCTUnwrap(day as? Int),
            "howMany": try XCTUnwrap(testCase["count"] as? Int),
        ]
        let encoded: Data = try JSONSerialization.data(withJSONObject: arguments)
        return await made.runner.run(call: AssistToolCall(
            id: UUID().uuidString, type: "function",
            function: AssistToolCall.Function(
                name: "plan_make_room_for_classes", arguments: String(decoding: encoded, as: UTF8.self)
            )
        ))
    }

    private func sheet(showing outcome: AssistToolOutcome, course: Course) -> SectionVerbSheet {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .makeRoom, course: course, sectionNumber: 1,
            title: AssistWording.menuMakeRoomTitle(course: "ICS3U", section: "1"), item: .makeRoomForClasses
        )
        model.show(planned: outcome)
        return SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
    }

    /// Thirty classes on thirty days, and a day to spare.
    private func aLongUnit() throws -> [String: Any] {
        var classes: [[String: Any]] = []
        var days: [String] = []
        for number in 1...30 {
            let date: String = String(format: "2026-09-%02d", number)
            days.append(date)
            classes.append(["title": "Unit 1, Day \(number)", "date": date])
        }
        days.append("2026-10-01")
        classes[0]["body"] = "See [[Unit 1, Day 2]]."
        return ["existingClasses": classes, "timetable": days, "insertAtUnit": 1, "insertAtDay": 1, "count": 1]
    }

    // MARK: - The rows

    /// Every case: the sentences above, each row in the order the table opens
    /// in, and the line under it or none. Must fail with a renamed page's
    /// move a row of its own, a page under its new name, or a line for no
    /// links.
    func testEveryCaseIsDrawnAsTheContractSays() async throws {
        let cases: [[String: Any]] = try MakeRoomTableTests.cases()
        XCTAssertGreaterThanOrEqual(cases.count, 8, "insertion.table lost cases")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let outcome: AssistToolOutcome = try await plan(testCase, surface: .menu)
            if testCase["expectNoTable"] as? Bool == true {
                XCTAssertFalse(outcome.isPlan, "\(name): Make Room was offered")
                XCTAssertNil(outcome.reDateTable, name)
                XCTAssertTrue(outcome.summary.hasPrefix("Nothing would change in ICS3U Section 1."), outcome.summary)
                continue
            }
            XCTAssertTrue(outcome.isPlan, "\(name): \(outcome.summary)")
            guard let table = outcome.reDateTable else {
                XCTFail("\(name): no table")
                continue
            }
            var drawn: [[String]] = []
            for row in table.rows {
                drawn.append([row.title, row.dateNow, row.newDate, row.why])
            }
            XCTAssertEqual(table.sentences, try XCTUnwrap(testCase["expectAbove"] as? [String]), name)
            XCTAssertEqual(drawn, try XCTUnwrap(testCase["expectRows"] as? [[String]]), name)
            XCTAssertEqual(table.note, testCase["expectUnder"] as? String ?? "", name)
        }
    }

    /// An assistant, in the window or over MCP, is given no rows and keeps
    /// its card. Must fail with the rows given to every surface.
    func testOnlyTheMenuIsGivenTheTable() async throws {
        let testCase: [String: Any] = try XCTUnwrap(try MakeRoomTableTests.cases().first)
        let menu: AssistToolOutcome = try await plan(testCase, surface: .menu)
        for surface in [AssistToolRunner.Surface.local, AssistToolRunner.Surface.mcp] {
            let outcome: AssistToolOutcome = try await plan(testCase, surface: surface)
            XCTAssertTrue(outcome.isPlan)
            XCTAssertNil(outcome.reDateTable)
            XCTAssertEqual(outcome.forTheCard, menu.forTheCard)
        }
    }

    // MARK: - The sheet

    /// The headings are the contract's, the last What changes; a long plan has
    /// every row and still fits a 13-inch screen. Must fail with the last
    /// heading Why.
    func testTheSheetShowsTheContractsHeadingsAndFits() async throws {
        let testCase: [String: Any] = try aLongUnit()
        let outcome: AssistToolOutcome = try await plan(testCase, surface: .menu)
        let table: ReDateTable = try XCTUnwrap(outcome.reDateTable)
        XCTAssertEqual(table.rows.count, 31)
        XCTAssertEqual(table.note, AssistWording.menuMakeRoomLinks(1))

        let wording: [String: Any] = try XCTUnwrap(
            try MakeRoomTableTests.contract("assist-wording.json")["wording"] as? [String: Any]
        )
        var headings: [String] = []
        for key in try XCTUnwrap(try MakeRoomTableTests.rule()["columns"] as? [String]) {
            headings.append(try XCTUnwrap(wording[key] as? String))
        }

        let made: AssistFixture.Made = try course(for: testCase, surface: .menu)
        let shown: SectionVerbSheet = sheet(showing: outcome, course: made.course)
        let height: CGFloat = PageTablesSheetTests.fittingSize(of: shown).height
        print("MakeRoomTableTests: \(height) pt, against \(CopyPageChecklist.tallestSheet)")
        XCTAssertLessThanOrEqual(height, CopyPageChecklist.tallestSheet)

        let host: SheetHost = SheetHost(shown)
        defer {
            host.close()
        }
        let window: NSWindow = try XCTUnwrap(host.sheet, "no sheet was presented")
        let scroll: NSScrollView = try XCTUnwrap(PageTablesSheetTests.firstScrollView(in: window.contentView))
        let drawn: NSTableView = try XCTUnwrap(scroll.documentView as? NSTableView, "the plan is not a table")
        XCTAssertEqual(PageTablesSheetTests.titles(of: drawn), headings)

        // At the size the sheet opens at, the new page's words are whole and
        // no column is out of sight. Must fail with Re-date's widths.
        let font: NSFont = NSFont.systemFont(ofSize: NSFont.systemFontSize)
        let words: CGFloat = (AssistWording.menuMakeRoomNewPage as NSString).size(withAttributes: [.font: font]).width
        let widths: [CGFloat] = PageTablesSheetTests.widths(of: drawn)
        print("MakeRoomTableTests: sheet \(window.frame.width), columns \(widths), the words \(words), "
              + "table \(drawn.frame.width) in \(scroll.contentSize.width)")
        XCTAssertGreaterThanOrEqual(try XCTUnwrap(widths.last), words, "the words are cut off")
        XCTAssertLessThanOrEqual(drawn.frame.width, scroll.contentSize.width + 0.5, "the table scrolls sideways")
        XCTAssertFalse(host.reachedAScreen, "the sheet reached a display")
    }
}
