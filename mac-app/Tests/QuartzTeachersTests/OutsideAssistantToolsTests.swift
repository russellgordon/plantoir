import Synchronization
import XCTest
@testable import QuartzTeachers

/// An outside assistant is offered the same tools on a Mac as on Windows
/// (#1244): `contracts/assist-cases.json` → `outsideAssistantTools`, which
/// Windows' `OutsideAssistantToolsTests` reads too.
@MainActor
final class OutsideAssistantToolsTests: XCTestCase {

    // MARK: - The list

    /// The tools this Mac really serves are the shared list, and nothing else.
    func testTheToolsServedAreTheSharedList() throws {
        let names: [String] = try XCTUnwrap(try OutsideAssistantToolsTests.rule()["names"] as? [String])
        let made = try AssistFixture.makeRunner(surface: .mcp)
        var served: [String] = []
        for tool in made.runner.mcpDefinitions {
            served.append(tool.name)
        }
        XCTAssertEqual(
            served.sorted(), names.sorted(),
            "The Mac's tools and the shared list differ. A tool is added to both computers and to the list."
        )
    }

    // MARK: - list_recent_changes

    func testRecentChangesAreSaidNewestFirst() throws {
        let rule: [String: Any] = try OutsideAssistantToolsTests.rule(named: "recentChanges")
        var entries: [AssistRecentChanges.Entry] = []
        for change in try XCTUnwrap(rule["changes"] as? [[String: Any]]) {
            entries.append(AssistRecentChanges.Entry(
                time: try XCTUnwrap(change["time"] as? String),
                description: try XCTUnwrap(change["description"] as? String),
                fileCount: try XCTUnwrap(change["files"] as? Int)
            ))
        }
        XCTAssertEqual(AssistRecentChanges.said(entries), rule["says"] as? String)
    }

    /// Nothing at first, then the change just made, then nothing once it has
    /// been taken back.
    func testTheListFollowsWhatTheConversationDid() async throws {
        let rule: [String: Any] = try OutsideAssistantToolsTests.rule(named: "recentChanges")
        let none: String = try XCTUnwrap(rule["none"] as? String)
        let made = try AssistFixture.makeRunner(surface: .mcp)
        try layTheFirstCase(in: made.course)

        let before: String = try await answer(made.runner, "list_recent_changes", [:])
        XCTAssertEqual(before, none)
        _ = try await answer(made.runner, "sync_page_dates", ["course": "ICS3U", "section": 1])
        let after: String = try await answer(made.runner, "list_recent_changes", [:])
        XCTAssertNotNil(
            after.range(
                of: "^most recent: [0-2][0-9]:[0-5][0-9] — brought every class’ pages into date "
                  + "in ICS3U Section 1 \\(1 file\\)\n\nThe most recent one",
                options: .regularExpression
            ), after
        )
        _ = try await answer(made.runner, "undo_last_change", [:])
        let undone: String = try await answer(made.runner, "list_recent_changes", [:])
        XCTAssertEqual(undone, none)
    }

    // MARK: - read_timetable

    func testEveryTimetableSheetIsReadAsTheContractSays() async throws {
        let rule: [String: Any] = try OutsideAssistantToolsTests.rule(named: "timetableSheets")
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let file: URL = made.root.appendingPathComponent("timetable.csv")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            try XCTUnwrap(each["sheet"] as? String).write(to: file, atomically: true, encoding: .utf8)
            var arguments: [String: Any] = [
                "timetable": file.path, "block": try XCTUnwrap(each["block"] as? String),
                "startYear": try XCTUnwrap(each["startYear"] as? Int),
            ]
            if let firstDay = each["firstDay"] as? String {
                arguments["firstDay"] = firstDay
            }
            let said: String = try await answer(made.runner, "read_timetable", arguments)
            XCTAssertEqual(said, each["says"] as? String, name)
        }
    }

    /// The year comes from today when none is given (the fixture's today is
    /// 2026-09-08).
    func testTheSchoolYearComesFromTodayWhenNoneIsGiven() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let file: URL = made.root.appendingPathComponent("timetable.csv")
        try "F,\nOct-13,1\nFeb-8,2\n".write(to: file, atomically: true, encoding: .utf8)
        let said: String = try await answer(made.runner, "read_timetable", ["timetable": file.path, "block": "F"])
        XCTAssertTrue(said.hasPrefix("Block F: 2 class meetings, 2026-10-13 to 2027-02-08."), said)
    }

    /// A Google Sheet is fetched as the CSV of the tab its link names, and one
    /// that is not shared says so. Nothing here reaches the network.
    func testAGoogleSheetIsReadFromItsLink() async throws {
        let rule: [String: Any] = try OutsideAssistantToolsTests.rule(named: "timetableLinks")
        let problems: [String: Any] = try ScheduleRulesContractTests.section("problems")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try AssistFixture.makeRunner(surface: .mcp)
            let asked: Mutex<[String]> = Mutex([])
            let answers: Data = Data((each["answers"] as? String ?? "").utf8)
            made.runner.fetchATimetable = { address in
                asked.withLock { addresses in
                    addresses.append(address.absoluteString)
                }
                return answers
            }
            let said: String = try await answer(made.runner, "read_timetable", [
                "timetable": try XCTUnwrap(each["link"] as? String), "block": "F", "startYear": 2026,
            ])
            var expected: String? = each["says"] as? String
            if let problem = each["saysTheProblem"] as? String {
                expected = problems[problem] as? String
            }
            XCTAssertEqual(said, try XCTUnwrap(expected, name), name)
            var addresses: [String] = []
            if let address = each["asksFor"] as? String {
                addresses.append(address)
            }
            XCTAssertEqual(asked.withLock { addresses in return addresses }, addresses, name)
        }
    }

    func testAFileThatIsNotThereIsSaid() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let said: String = try await answer(made.runner, "read_timetable", ["timetable": "/nowhere/t.csv", "block": "F"])
        XCTAssertEqual(said, "There’s no file at “/nowhere/t.csv”, and it isn’t a web address either.")
    }

    // MARK: - plan_sync_page_dates and sync_page_dates

    func testThePlanSaysWhatWouldMoveAndChangesNothing() async throws {
        for each in try OutsideAssistantToolsTests.syncCases() {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try AssistFixture.makeRunner(surface: .mcp)
            try lay(each, in: made.course)
            let before: [String: String] = try contents(of: each, in: made.course)
            let said: String = try await answer(made.runner, "plan_sync_page_dates", try arguments(of: each))
            if let refusal = each["refuses"] as? String {
                XCTAssertEqual(said, refusal, name)
            } else {
                let plan: String = try XCTUnwrap(each["plan"] as? String)
                XCTAssertEqual(said, plan + "\n\n" + AssistWording.askBeforeGoingAhead, name)
            }
            XCTAssertEqual(try contents(of: each, in: made.course), before, name)
            XCTAssertFalse(made.runner.hasConversationBackup, name)
        }
    }

    func testTheWriteMovesOnlyTheDatesThePlanNamed() async throws {
        for each in try OutsideAssistantToolsTests.syncCases() {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try AssistFixture.makeRunner(surface: .mcp)
            try lay(each, in: made.course)
            let before: [String: String] = try contents(of: each, in: made.course)
            let said: String = try await answer(made.runner, "sync_page_dates", try arguments(of: each))
            XCTAssertEqual(said, (each["says"] as? String) ?? (each["refuses"] as? String), name)

            let after: [String: String] = try contents(of: each, in: made.course)
            for (path, day) in try XCTUnwrap(each["dates"] as? [String: String]) {
                let text: String = try XCTUnwrap(after[path])
                XCTAssertTrue(text.contains(": \(day)T07:00:00.000-0400\n"), "\(name): \(path)\n\(text)")
            }
            for (path, text) in after {
                XCTAssertEqual(
                    withoutItsDate(text), withoutItsDate(try XCTUnwrap(before[path])),
                    "\(name): \(path) changed in more than its date"
                )
            }
            XCTAssertEqual(made.runner.hasConversationBackup, after != before, "\(name): a copy goes with a change")
        }
    }

    /// Taken back whole by the assistant's own undo.
    func testUndoPutsTheDatesBack() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        let first: [String: Any] = try layTheFirstCase(in: made.course)
        let before: [String: String] = try contents(of: first, in: made.course)
        _ = try await answer(made.runner, "sync_page_dates", try arguments(of: first))
        XCTAssertNotEqual(try contents(of: first, in: made.course), before)
        _ = try await answer(made.runner, "undo_last_change", [:])
        XCTAssertEqual(try contents(of: first, in: made.course), before)
    }

    // MARK: - Private

    private static func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-cases.json")
        let cases: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(cases["outsideAssistantTools"] as? [String: Any])
    }

    private static func rule(named name: String) throws -> [String: Any] {
        return try XCTUnwrap(try rule()[name] as? [String: Any])
    }

    private static func syncCases() throws -> [[String: Any]] {
        let cases: [[String: Any]] = try XCTUnwrap(
            try rule(named: "bringingPagesIntoDate")["cases"] as? [[String: Any]]
        )
        XCTAssertFalse(cases.isEmpty)
        return cases
    }

    private func answer(
        _ runner: AssistToolRunner, _ tool: String, _ arguments: [String: Any]
    ) async throws -> String {
        let encoded: Data = try JSONSerialization.data(withJSONObject: arguments)
        let call: AssistToolCall = AssistToolCall(
            id: UUID().uuidString, type: "function",
            function: AssistToolCall.Function(name: tool, arguments: String(decoding: encoded, as: UTF8.self))
        )
        return await runner.run(call: call).detail
    }

    private func arguments(of each: [String: Any]) throws -> [String: Any] {
        let classes: [String] = try XCTUnwrap(each["classes"] as? [String])
        return ["course": "ICS3U", "section": 1, "classes": classes.joined(separator: "; ")]
    }

    @discardableResult
    private func layTheFirstCase(in course: Course) throws -> [String: Any] {
        let first: [String: Any] = try OutsideAssistantToolsTests.syncCases()[0]
        try lay(first, in: course)
        return first
    }

    private func lay(_ each: [String: Any], in course: Course) throws {
        for page in try XCTUnwrap(each["pages"] as? [[String: String]]) {
            let file: URL = course.directoryURL.appendingPathComponent(try XCTUnwrap(page["path"]))
            try XCTUnwrap(page["text"]).write(to: file, atomically: true, encoding: .utf8)
        }
    }

    private func contents(of each: [String: Any], in course: Course) throws -> [String: String] {
        var found: [String: String] = [:]
        for page in try XCTUnwrap(each["pages"] as? [[String: String]]) {
            let path: String = try XCTUnwrap(page["path"])
            found[path] = try String(contentsOf: course.directoryURL.appendingPathComponent(path), encoding: .utf8)
        }
        return found
    }

    private func withoutItsDate(_ text: String) -> String {
        var kept: [String] = []
        for line in text.components(separatedBy: "\n") where !line.hasPrefix("created") {
            kept.append(line)
        }
        return kept.joined(separator: "\n")
    }
}
