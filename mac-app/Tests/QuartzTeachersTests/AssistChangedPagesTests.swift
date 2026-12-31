import XCTest
@testable import QuartzTeachers

/// Every page an assistant publishes or hides is named: one in the sentence,
/// more in a table under it (#1001, ruling 304.11). `class-planning.json` →
/// `pagesAnAssistantChanged`. Windows' twin is `AssistChangedPagesTests.cs`.
@MainActor
final class AssistChangedPagesTests: XCTestCase {

    // MARK: - The contract's cases

    /// MUST FAIL with the pages left in the order they were written, or with
    /// one page given a table.
    func testEveryCaseIsTheContracts() throws {
        let block: [String: Any] = try AssistChangedPagesTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var pages: [AssistChangedPages.Page] = []
            for page in try XCTUnwrap(testCase["pages"] as? [[String: Any]], name) {
                pages.append(AssistChangedPages.Page(
                    title: try XCTUnwrap(page["title"] as? String, name),
                    folder: try XCTUnwrap(page["folder"] as? String, name),
                    becauseLinked: try XCTUnwrap(page["becauseLinked"] as? Bool, name)
                ))
            }
            let changed: AssistChangedPages = AssistChangedPages(pages)
            let publishing: Bool = testCase["change"] as? String == "published"
            var said: String = changed.sentence(publishing: publishing)
            switch testCase["asked"] as? String {
            case "unit":
                said = changed.sentence(
                    publishing: publishing,
                    whenSeveral: publishing
                        ? AssistWording.aWholeUnitWasPublished("Unit 4") : AssistWording.aWholeUnitWasHidden("Unit 4")
                )
            case "day":
                said = changed.sentence(
                    publishing: publishing, whenSeveral: AssistWording.publishedTheClassesOn("2026-09-14", count: 1)
                )
            default:
                XCTAssertNil(testCase["asked"], name)
            }
            XCTAssertEqual(said, testCase["expectSentence"] as? String, name)
            XCTAssertEqual(AssistChangedPagesTests.cells(changed.rowsToShow), testCase["expectRows"] as? [[String]], name)
        }
    }

    func testTheTableScrollsAfterTheContractsRows() throws {
        let block: [String: Any] = try AssistChangedPagesTests.block()
        let most: [String: Any] = try XCTUnwrap(block["mostRowsShown"] as? [String: Any])
        XCTAssertEqual(most["mac"] as? Int, AssistChangedPages.mostRowsShown)
    }

    // MARK: - What the tools answer

    /// Two pages and the one they link to: counted, and all three listed.
    /// MUST FAIL with the pages not carried on the answer.
    func testPublishingSeveralPagesListsEveryOneLinkedPagesToo() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(for: self)
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 1"]], on: made.runner
        )
        XCTAssertEqual(outcome.summary, "Published 3 pages.")
        XCTAssertEqual(AssistChangedPagesTests.cells(outcome.changedPages?.rowsToShow ?? []), [
            ["Unit 1, Day 1", "section1/All Classes"],
            ["Unit 1, Day 2", "section1/All Classes"],
            ["Parabolas", "Concepts"],
        ])
    }

    func testOnePageIsNamedAndHasNoTable() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(for: self)
        let published: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: made.runner
        )
        XCTAssertEqual(published.summary, "Published “Unit 1, Day 2”.")
        XCTAssertEqual(published.changedPages?.rowsToShow, [])
        let hidden: AssistToolOutcome = await AssistFixture.run(
            "unpublish_pages", with: ["pages": ["Unit 1, Day 2"]], on: made.runner
        )
        XCTAssertEqual(hidden.summary, "“Unit 1, Day 2” is now hidden.")
        XCTAssertEqual(hidden.changedPages?.rowsToShow, [])
    }

    /// A whole unit is one act, taken page by page: every page of it is listed,
    /// lowest day first though the highest is hidden first.
    /// MUST FAIL with the unit's pages not collected.
    func testAWholeUnitListsEveryPage() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(for: self)
        let published: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1"]], on: made.runner
        )
        XCTAssertEqual(published.summary, AssistWording.aWholeUnitWasPublished("Unit 1"))
        XCTAssertEqual(AssistChangedPagesTests.cells(published.changedPages?.rowsToShow ?? []).count, 3)
        let hidden: AssistToolOutcome = await AssistFixture.run(
            "unpublish_pages", with: ["pages": ["Unit 1"]], on: made.runner
        )
        let rows: [[String]] = AssistChangedPagesTests.cells(hidden.changedPages?.rowsToShow ?? [])
        XCTAssertEqual(rows.first, ["Unit 1, Day 1", "section1/All Classes"])
        XCTAssertTrue(rows.contains(["Unit 1, Day 2", "section1/All Classes"]))
    }

    /// A whole unit or a day's class that wrote one page names it (ruling
    /// 321.1), by the pages written and never the classes. The Section menu
    /// keeps its own sentence.
    /// MUST FAIL with the unit named, or the date given, for one page.
    func testAUnitOrADayWithOnePageNamesThePage() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(for: self)
        let steps: [(tool: String, arguments: [String: Any], said: String)] = [
            ("publish_class_on", ["date": "2026-09-09"], "Published “Unit 1, Day 2”."),
            ("unpublish_pages", ["pages": ["Unit 1"]], "“Unit 1, Day 2” is now hidden."),
            ("publish_class_on", ["date": "2026-09-08"], "Published the class on 2026-09-08."),
            ("publish_pages", ["pages": ["Unit 1"]], "Published “Unit 1, Day 2”."),
        ]
        for step in steps {
            let outcome: AssistToolOutcome = await AssistFixture.run(step.tool, with: step.arguments, on: made.runner)
            XCTAssertEqual(outcome.summary, step.said, "\(step.tool) \(step.arguments)")
        }
        let menu: AssistFixture.Made = try AssistChangedPagesTests.aSection(surface: .menu, for: self)
        let fromTheMenu: AssistToolOutcome = await AssistFixture.run(
            "publish_class_on", with: ["date": "2026-09-09"], on: menu.runner
        )
        XCTAssertEqual(fromTheMenu.summary, "Published the class on 2026-09-09.")
    }

    /// The menu showed its table before Go, and counts.
    func testTheMenuCountsAsBefore() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(surface: .menu, for: self)
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: made.runner
        )
        XCTAssertEqual(outcome.summary, "Published 1 page.")
        XCTAssertNil(outcome.changedPages)
    }

    // MARK: - The conversation

    /// MUST FAIL with the rows left out of the line of the conversation.
    func testTheConversationsLineCarriesTheTable() async throws {
        let made: AssistFixture.Made = try AssistChangedPagesTests.aSection(for: self)
        let agent: AssistAgent = AssistFixture.makeAgent(tools: made.runner, asksBeforeChanging: false)
        await agent.say("Publish Unit 1, Day 1")
        var lists: [[[String]]] = []
        for entry in agent.entries where !entry.changedPages.isEmpty {
            lists.append(AssistChangedPagesTests.cells(entry.changedPages))
        }
        XCTAssertEqual(lists, [[["Unit 1, Day 1", "section1/All Classes"], ["Parabolas", "Concepts"]]])
    }

    /// The window draws them. MUST FAIL with the table left out of the bubble.
    func testTheWindowDrawsTheTable() throws {
        let window: String = try String(
            contentsOf: AlertLookTests.appFolder().appendingPathComponent("Views/Assist/AssistWindowView.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(window.contains("AssistChangedPagesTable(rows: entry.changedPages, answer: entry.text)"))
    }

    // MARK: - Helpers

    /// Two hidden classes, and a hidden page the first links to.
    private static func aSection(
        surface: AssistToolRunner.Surface = .local, for testCase: XCTestCase
    ) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        try AssistFixture.write(
            page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "[[Parabolas]]", in: made.course
        )
        try AssistFixture.write(
            page: "Unit 1, Day 2", publish: "false", date: "2026-09-09", body: "Two.", in: made.course
        )
        try "---\ntitle: Parabolas\npublishForSection1: false\n---\n\nA curve.\n".write(
            to: made.course.directoryURL.appendingPathComponent("Concepts/Parabolas.md"),
            atomically: true, encoding: .utf8
        )
        return made
    }

    private static func cells(_ rows: [AssistChangedPages.Row]) -> [[String]] {
        var cells: [[String]] = []
        for row in rows {
            cells.append([row.title, row.folder])
        }
        return cells
    }

    private static func block() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/class-planning.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all["pagesAnAssistantChanged"] as? [String: Any])
    }
}
