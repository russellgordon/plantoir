import XCTest
@testable import QuartzTeachers

/// `roll_over_section`, and the timetable `plan_re_date_classes` and
/// `re_date_classes` take (#1244): `contracts/assist-cases.json` →
/// `outsideAssistantTools.rollingOver`, which Windows'
/// `OutsideAssistantToolsTests` reads too.
@MainActor
final class RollOverSectionToolTests: XCTestCase {

    // MARK: - Stored properties

    private var previousTrail: ProblemReportStore = ActivityTrail.store

    private var listFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        startAFreshList()
        UndoContractReplay.registerTheFrontPageMaintainer()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.fileInUseAtSwap = nil
        ActivityTrail.store = previousTrail
    }

    private func startAFreshList() {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("roll-over-section-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(listFolder)
        UndoJournalLocation.folderOverride = listFolder
    }

    // MARK: - The contract's cases

    /// The plan an assistant shows first uses the timetable it was given.
    func testThePlanUsesTheTimetableGivenAndChangesNothing() async throws {
        for each in try RollOverSectionToolTests.cases() {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try lay(each)
            let before: [String: String] = try contents(of: each, in: made.course)
            let said: String = await answer(made.runner, "plan_re_date_classes", try arguments(of: each, in: made.root))
            if let refusal = each["refuses"] as? String {
                XCTAssertEqual(said, refusal, name)
            } else {
                let plan: String = try XCTUnwrap(each["plan"] as? String)
                XCTAssertEqual(said, plan + "\n\n" + AssistWording.askBeforeGoingAhead, name)
            }
            XCTAssertEqual(try contents(of: each, in: made.course), before, name)
            XCTAssertEqual(try datesOnFile(in: made.course), each["onFileBefore"] as? [String], name)
        }
    }

    /// What it did is what the plan said, the dates are written down as the
    /// class dates on file, and the answer ends with what is worth looking at.
    func testRollingOverWritesTheDatesAndSaysWhatIsWorthLookingAt() async throws {
        let rule: [String: Any] = try RollOverSectionToolTests.rule()
        let nothingHidden: String = try XCTUnwrap(rule["nothingHidden"] as? String)
        let lead: String = try XCTUnwrap(rule["worthLookingAtLead"] as? String)
        for each in try RollOverSectionToolTests.cases() {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try lay(each)
            let before: [String: String] = try contents(of: each, in: made.course)
            let said: String = await answer(made.runner, "roll_over_section", try arguments(of: each, in: made.root))
            if let refusal = each["refuses"] as? String {
                XCTAssertEqual(said, refusal, name)
                XCTAssertEqual(try contents(of: each, in: made.course), before, name)
                XCTAssertNil(try datesOnFile(in: made.course), name)
                XCTAssertFalse(made.runner.hasConversationBackup, name)
                continue
            }
            var ending: String = "\n\n" + nothingHidden
            let worthLookingAt: [String] = try XCTUnwrap(each["worthLookingAt"] as? [String])
            if !worthLookingAt.isEmpty {
                ending += "\n\n" + lead
                for line in worthLookingAt {
                    ending += "\n  • " + line
                }
            }
            XCTAssertTrue(said.hasSuffix(ending), "\(name):\n\(said)\n\nwas to end:\(ending)")
            try assertTheDates(of: each, in: made.course, name)
            XCTAssertEqual(try datesOnFile(in: made.course), each["onFile"] as? [String], name)
            XCTAssertTrue(made.runner.hasConversationBackup, name)
        }
    }

    /// An ordinary re-date given the same timetable uses the same dates, and
    /// says nothing of a website.
    func testReDatingWithATimetableUsesTheSameDates() async throws {
        for each in try RollOverSectionToolTests.cases() where each["refuses"] == nil {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let made = try lay(each)
            let said: String = await answer(made.runner, "re_date_classes", try arguments(of: each, in: made.root))
            XCTAssertFalse(said.contains("website"), "\(name): \(said)")
            try assertTheDates(of: each, in: made.course, name)
            XCTAssertEqual(try datesOnFile(in: made.course), each["onFile"] as? [String], name)
        }
    }

    // MARK: - What a plan says of the dates on file (ruling 350.4)

    /// Onto a new website, "undo that" takes the website back first, so the
    /// plan says it is said twice; keeping the website, once.
    func testAPlanOntoANewWebsiteSaysUndoThatIsSaidTwice() async throws {
        let wording: [String: String] = try RollOverSectionToolTests.wording()
        let once: String = try XCTUnwrap(wording["reDatingUndoLeavesTheDatesOnFile"])
        let twice: String = try XCTUnwrap(wording["reDatingUndoTwiceLeavesTheDatesOnFile"])
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first, hasDeployedBefore: true)
        var given: [String: Any] = try arguments(of: first, in: made.root)
        given["website"] = "new"
        try assertThePlanOffers(given)
        let planned: AssistToolOutcome = await AssistFixture.run("plan_re_date_classes", with: given, on: made.runner)
        // What the assistant reads, and the card.
        for ontoANewOne in [planned.detail, planned.forTheCard] {
            XCTAssertTrue(ontoANewOne.contains("\n\n" + twice + "\n\n"), ontoANewOne)
            XCTAssertFalse(ontoANewOne.contains(once), ontoANewOne)
            XCTAssertTrue(ontoANewOne.contains(AssistWording.rollOverPlanWouldAlsoStartANewWebsite), ontoANewOne)
        }

        given["website"] = "same"
        let keepingIt: String = await answer(made.runner, "plan_re_date_classes", given)
        XCTAssertTrue(keepingIt.contains("\n\n" + once + "\n\n"), keepingIt)
        XCTAssertFalse(keepingIt.contains(twice), keepingIt)
    }

    /// A section on no website has none to take back, so "undo that" is said
    /// once, and the rollover leaves one change.
    func testAPlanForASectionOnNoWebsiteSaysUndoThatOnce() async throws {
        let wording: [String: String] = try RollOverSectionToolTests.wording()
        let once: String = try XCTUnwrap(wording["reDatingUndoLeavesTheDatesOnFile"])
        let twice: String = try XCTUnwrap(wording["reDatingUndoTwiceLeavesTheDatesOnFile"])
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first)
        var given: [String: Any] = try arguments(of: first, in: made.root)
        given["website"] = "new"
        let said: String = await answer(made.runner, "plan_re_date_classes", given)
        XCTAssertTrue(said.contains("\n\n" + once + "\n\n"), said)
        XCTAssertFalse(said.contains(twice), said)
        XCTAssertTrue(said.contains(AssistWording.menuRollOverNotDeployedYet), said)
        XCTAssertFalse(said.contains(AssistWording.rollOverPlanWouldAlsoStartANewWebsite), said)

        _ = await answer(made.runner, "roll_over_section", try arguments(of: first, in: made.root))
        XCTAssertEqual(made.runner.changeCount, 1)
    }

    /// An assistant knows only what the tools' schemas and descriptions say:
    /// whatever `roll_over_section` takes its plan takes too, and the
    /// description names the website the plan must be given.
    func testAnAssistantIsToldToPlanOntoANewWebsite() throws {
        let rolling: AssistToolDefinition = try tool("roll_over_section")
        let plan: AssistToolDefinition = try tool("plan_re_date_classes")
        for name in rolling.parameters.keys {
            XCTAssertNotNil(plan.parameters[name], "plan_re_date_classes does not offer \(name)")
        }
        XCTAssertNotNil(plan.parameters["website"])
        XCTAssertTrue(rolling.description.contains(
            "Call plan_re_date_classes first, with the same timetable and with website \"new\""
        ), rolling.description)
    }

    /// With no timetable in the call the dates on file are what the plan goes
    /// by, and nothing replaces them.
    func testAPlanOnTheDatesOnFileSaysNothingIsReplaced() async throws {
        let wording: [String: String] = try RollOverSectionToolTests.wording()
        let replaces: String = try XCTUnwrap(wording["reDatingReplacesTheDatesOnFile"])
        let onFile: String = try XCTUnwrap(wording["reDatingOntoTheDatesOnFile"])
            .replacingOccurrences(of: "{course}", with: "ICS3U")
            .replacingOccurrences(of: "{section}", with: "1")
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first)
        try write("{\"section\": 1, \"dates\": [\"2026-12-01\", \"2026-12-02\"], \"source\": \"typed\"}",
                  to: ".internal/timetable/section1.json", in: made.course)
        let said: String = await answer(made.runner, "plan_re_date_classes", ["course": "ICS3U", "section": 1])
        XCTAssertTrue(said.hasPrefix(onFile + "\n\n2 classes run from "), said)
        XCTAssertFalse(said.contains(replaces), said)
        XCTAssertFalse(said.contains("Undo that"), said)
    }

    /// A club's card says meeting, and names the item in its own menu.
    func testAClubsPlanWithATimetableSaysMeetings() throws {
        let wording: [String: String] = try RollOverSectionToolTests.wording()
        let day: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-10-13"))
        var plan: SectionReDatePlan = SectionReDatePlan(
            courseCode: "ICS3U", sectionNumber: 1, classCount: 1, firstDay: day, lastDay: day,
            spareDates: 0, overflowing: 0,
            moves: [ReDatedPage(
                title: "Week 1", fileURL: URL(fileURLWithPath: "/tmp/Week 1.md"), isSectionLocal: true,
                from: nil, to: day, reason: .aClass, unpublishes: false
            )]
        )
        plan.bringsATimetable = true
        let replaces: String = try XCTUnwrap(wording["reDatingReplacesTheDatesOnFileForAMeeting"])
        let once: String = try XCTUnwrap(wording["reDatingUndoLeavesTheDatesOnFileForAMeeting"])
        let twice: String = try XCTUnwrap(wording["reDatingUndoTwiceLeavesTheDatesOnFileForAMeeting"])
        let card: String = plan.describe(noun: .meeting)
        XCTAssertTrue(card.contains("\n" + replaces + "\n\n" + once + "\n\n"), card)
        let ontoANewWebsite: String = plan.describe(noun: .meeting, startsANewWebsite: true)
        XCTAssertTrue(ontoANewWebsite.contains("\n" + replaces + "\n\n" + twice + "\n\n"), ontoANewWebsite)

        plan.hasNoDatesOnFile = true
        let becomes: String = try XCTUnwrap(wording["reDatingBecomesTheDatesOnFileForAMeeting"])
        let withNoneOnFile: String = plan.describe(noun: .meeting)
        XCTAssertTrue(withNoneOnFile.contains("\n" + becomes + "\n\n" + once + "\n\n"), withNoneOnFile)
    }

    // MARK: - What a rollover is

    /// The dates written down are the ones the next re-date goes by, so it
    /// finds every class on its day.
    func testAnOrdinaryReDateAfterwardsMovesNothing() async throws {
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first)
        _ = await answer(made.runner, "roll_over_section", try arguments(of: first, in: made.root))
        let said: String = await answer(made.runner, "plan_re_date_classes", ["course": "ICS3U", "section": 1])
        XCTAssertTrue(said.hasPrefix(AssistWording.everyPageIsAlreadyOnItsDay(course: "ICS3U", section: 1)), said)
    }

    /// A day the sheet gives twice, or out of its order, is one class day.
    func testADayListedTwiceIsOneClassDay() async throws {
        let made = try AssistFixture.makeRunner(surface: .mcp)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        for day in 1...3 {
            try write("---\ndraft: false\ncreated: 2025-09-0\(day)T07:00:00.000-0400\n---\nA lesson.\n",
                      to: "section1/All Classes/Unit 1, Day \(day).md", in: made.course)
        }
        let file: URL = made.root.appendingPathComponent("timetable.csv")
        try "F,\n2026-10-20,1\n2026-10-13,2\n2026-10-13,3\n".write(to: file, atomically: true, encoding: .utf8)
        let given: [String: Any] = ["course": "ICS3U", "section": 1, "timetable": file.path, "block": "F"]
        _ = await answer(made.runner, "roll_over_section", given)

        XCTAssertEqual(try datesOnFile(in: made.course), ["2026-10-13", "2026-10-20"])
        let third: String = try text("section1/All Classes/Unit 1, Day 3.md", in: made.course)
        XCTAssertTrue(third.contains("created: 2026-10-20"), third)
        XCTAssertTrue(third.contains("publish: false"), third)
    }

    /// Classes, Roll Over's own code: last year's website is let go with the
    /// pages, whichever of them the assistant's own undo takes back first.
    func testItLetsLastYearsWebsiteGo() async throws {
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first, hasDeployedBefore: true)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path))
        let said: String = await answer(made.runner, "roll_over_section", try arguments(of: first, in: made.root))
        XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), said)
        XCTAssertTrue(said.contains(AssistWording.rolloverStartedANewWebsite), said)
        XCTAssertEqual(made.runner.changeCount, 2, "the re-date, then the website, as from the window")
    }

    /// The pages, the website and the dates written down are one step: when
    /// its last file cannot be written, every one is as it was.
    func testItIsAllOrNothing() async throws {
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first, hasDeployedBefore: true)
        let before: [String: String] = try contents(of: first, in: made.course)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        let timetable: String = ".internal/timetable/section1.json"
        let typed: String = "{\"section\": 1, \"dates\": [\"2026-12-01\"], \"source\": \"typed\"}"
        try write(typed, to: timetable, in: made.course)
        let given: [String: Any] = try arguments(of: first, in: made.root)

        // The four pages come first, so the fifth swap is the dates'.
        UndoKillPoints.fileInUseAtSwap = { index in index == 4 }
        let said: String = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await self.answer(made.runner, "roll_over_section", given)
        }
        UndoKillPoints.fileInUseAtSwap = nil

        XCTAssertFalse(said.contains("Re-dated"), said)
        XCTAssertFalse(said.contains("Nothing was hidden"), said)
        XCTAssertEqual(try contents(of: first, in: made.course), before)
        XCTAssertEqual(try text(timetable, in: made.course), typed)
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path))
    }

    /// The timetable is never guessed at: without one the dates on file are
    /// not used in its place.
    func testItNeverFallsBackToTheDatesOnFile() async throws {
        let first: [String: Any] = try RollOverSectionToolTests.cases()[0]
        let made = try lay(first)
        let before: [String: String] = try contents(of: first, in: made.course)
        try write("{\"section\": 1, \"dates\": [\"2026-12-01\", \"2026-12-02\"], \"source\": \"typed\"}",
                  to: ".internal/timetable/section1.json", in: made.course)
        let said: String = await answer(made.runner, "roll_over_section", ["course": "ICS3U", "section": 1, "timetable": "", "block": "F"])
        XCTAssertEqual(said, "No timetable was given.")
        XCTAssertEqual(try contents(of: first, in: made.course), before)
    }

    // MARK: - The size of a gap

    /// Halves go to the even number, as Windows rounds them: 76 days is two
    /// and a half months.
    func testAGapIsSaidTheWayAPersonWould() {
        XCTAssertEqual(DateAudit.gap(days: 13), "13 days")
        XCTAssertEqual(DateAudit.gap(days: 14), "about 2 weeks")
        XCTAssertEqual(DateAudit.gap(days: 59), "about 8 weeks")
        XCTAssertEqual(DateAudit.gap(days: 60), "about 2 months")
        XCTAssertEqual(DateAudit.gap(days: 76), "about 2 months")
        XCTAssertEqual(DateAudit.gap(days: 210), "about 7 months")
    }

    func testTheToleranceIsTheContracts() throws {
        XCTAssertEqual(DateAudit.toleranceInDays, try RollOverSectionToolTests.rule()["tolerance"] as? Int)
    }

    // MARK: - Private

    private func tool(_ name: String) throws -> AssistToolDefinition {
        for tool in AssistToolRunner.mcpTools where tool.name == name {
            return tool
        }
        return try XCTUnwrap(nil, "\(name) is not served")
    }

    /// Every argument is one an outside assistant can see to send.
    private func assertThePlanOffers(_ arguments: [String: Any]) throws {
        let plan: AssistToolDefinition = try tool("plan_re_date_classes")
        for name in arguments.keys {
            XCTAssertNotNil(plan.parameters[name], "plan_re_date_classes does not offer \(name)")
        }
    }

    private static func rule() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-cases.json")
        let cases: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        let tools: [String: Any] = try XCTUnwrap(cases["outsideAssistantTools"] as? [String: Any])
        return try XCTUnwrap(tools["rollingOver"] as? [String: Any])
    }

    private static func wording() throws -> [String: String] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-wording.json")
        let whole: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(whole["wording"] as? [String: String])
    }

    private static func cases() throws -> [[String: Any]] {
        let cases: [[String: Any]] = try XCTUnwrap(try rule()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        return cases
    }

    private func lay(_ each: [String: Any], hasDeployedBefore: Bool = false) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(hasDeployedBefore: hasDeployedBefore, surface: .mcp)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        for page in try XCTUnwrap(each["pages"] as? [[String: String]]) {
            try write(try XCTUnwrap(page["text"]), to: try XCTUnwrap(page["path"]), in: made.course)
        }
        if let onFileBefore = each["onFileBefore"] as? [String] {
            let dates: String = "\"" + onFileBefore.joined(separator: "\", \"") + "\""
            try write("{\"section\": 1, \"dates\": [\(dates)], \"source\": \"typed\"}",
                      to: ".internal/timetable/section1.json", in: made.course)
        }
        return made
    }

    private func write(_ text: String, to path: String, in course: Course) throws {
        let file: URL = course.directoryURL.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: file, atomically: true, encoding: .utf8)
    }

    private func text(_ path: String, in course: Course) throws -> String {
        return try String(contentsOf: course.directoryURL.appendingPathComponent(path), encoding: .utf8)
    }

    private func arguments(of each: [String: Any], in root: URL) throws -> [String: Any] {
        let file: URL = root.appendingPathComponent("timetable.csv")
        let sheet: String = try XCTUnwrap(try RollOverSectionToolTests.rule()["sheet"] as? String)
        try sheet.write(to: file, atomically: true, encoding: .utf8)
        var arguments: [String: Any] = [
            "course": "ICS3U", "section": 1, "timetable": file.path,
            "block": (each["block"] as? String) ?? "F", "startYear": 2026,
        ]
        if let firstDay = each["firstDay"] as? String {
            arguments["firstDay"] = firstDay
        }
        if let classes = each["classes"] as? [String] {
            arguments["pages"] = classes.joined(separator: "; ")
        }
        if let meetings = each["meetings"] as? [Int] {
            var numbers: [String] = []
            for meeting in meetings {
                numbers.append(String(meeting))
            }
            arguments["meetings"] = numbers.joined(separator: ", ")
        }
        return arguments
    }

    private func answer(
        _ runner: AssistToolRunner, _ tool: String, _ arguments: [String: Any]
    ) async -> String {
        return await AssistFixture.run(tool, with: arguments, on: runner).detail
    }

    private func contents(of each: [String: Any], in course: Course) throws -> [String: String] {
        var found: [String: String] = [:]
        for page in try XCTUnwrap(each["pages"] as? [[String: String]]) {
            let path: String = try XCTUnwrap(page["path"])
            found[path] = try text(path, in: course)
        }
        return found
    }

    private func assertTheDates(of each: [String: Any], in course: Course, _ name: String) throws {
        let after: [String: String] = try contents(of: each, in: course)
        for (path, day) in try XCTUnwrap(each["dates"] as? [String: String]) {
            let text: String = try XCTUnwrap(after[path])
            XCTAssertTrue(text.contains(": \(day)T07:00:00.000-0400\n"), "\(name): \(path)\n\(text)")
        }
    }

    /// The class dates on file, or nil when there are none.
    private func datesOnFile(in course: Course) throws -> [String]? {
        let file: URL = SectionTimetableStore.fileURL(forSection: 1, in: course)
        guard FileManager.default.fileExists(atPath: file.path) else {
            return nil
        }
        let values: [String: Any]? = try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any]
        return values?["dates"] as? [String]
    }
}
