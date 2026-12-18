import XCTest
@testable import QuartzTeachers

/// Runs the scenarios in `contracts/assist-cases.json` — the same file the
/// Windows suite runs.
///
/// **Why the cases live in JSON and not here.** They were here, in Swift, and
/// the Windows app was built from a prose description of them written by hand
/// in documentation/10-local-ai-assistant.md. That is a translation, once per change, by somebody
/// who cannot run this suite — and a translation of an ORDER ("stop the
/// preview, wait, then deploy") is exactly the kind of thing that survives
/// review while being wrong. Now both platforms read the same list, and a case
/// nobody has implemented fails on the side that has not implemented it.
///
/// **What stays in Swift.** The file says WHAT must happen; this file says HOW
/// to make it happen on a Mac — which fake stands in for a section window, how
/// a page gets written, what a "write" event even is here. That division is
/// deliberate and is the reason the contract is portable: nothing in it names
/// a Swift type, a WinUI control, or a container.
///
/// A scenario that this runner cannot yet set up FAILS rather than being
/// skipped quietly. A skipped case is a case both platforms believe the other
/// one is covering.
@MainActor
final class AssistScenarioTests: XCTestCase {

    // MARK: - Stored properties

    /// Where this suite's scheduled deploys are read from and written to,
    /// instead of the Mac's own `~/Library/LaunchAgents`.
    ///
    /// **Set for every scenario, because one of them reaches it without
    /// scheduling anything.** "A deploy asked for at a time…" puts a
    /// scheduled card up, and since issue #195 the card reads whether a
    /// deploy is already set for the section — Mac-wide, by design, until #237
    /// scoped it to the working folder — so with
    /// no override it read the REAL `ICS3U` section-1 agent of whoever was
    /// running the suite, and its transcript depended on their Mac. Both
    /// folders together: moving one without the other is trapped in Debug.
    private nonisolated static let scheduleFolderSeam: LockedValue<URL?> = LockedValue(nil)

    /// `scheduleFolderSeam`'s value, read and written under its lock (#1094).
    private nonisolated static var scheduleFolder: URL? {
        get {
            return scheduleFolderSeam.value
        }
        set {
            scheduleFolderSeam.value = newValue
        }
    }

    // MARK: - Setting up

    nonisolated override func setUpWithError() throws {
        try super.setUpWithError()
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("scenario-schedules-\(UUID().uuidString)", isDirectory: true)
        let agents: URL = folder.appendingPathComponent("LaunchAgents", isDirectory: true)
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        ScheduledDeploy.scheduledScriptsDirectoryOverride = folder.appendingPathComponent("scheduled")
        AssistScenarioTests.scheduleFolder = folder
    }

    nonisolated override func tearDownWithError() throws {
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        if let folder = AssistScenarioTests.scheduleFolder {
            try? FileManager.default.removeItem(at: folder)
        }
        AssistScenarioTests.scheduleFolder = nil
        try super.tearDownWithError()
    }

    // MARK: - The Mac's own scheduled deploys stay out of it

    /// Every scenario runs against a stand-in for `~/Library/LaunchAgents`.
    /// Without it the scheduled card reads the real agent of whoever runs the
    /// suite (issue #195), which is the #240 fault in a new place.
    func testTheScenariosNeverReadThisMacsScheduledDeploys() {
        let real: URL = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library")
            .appendingPathComponent("LaunchAgents")
        XCTAssertNotEqual(
            ScheduledDeploy.launchAgentsDirectoryURL().standardizedFileURL.path,
            real.standardizedFileURL.path
        )
        XCTAssertNotNil(ScheduledDeploy.scheduledScriptsDirectoryOverride)
    }

    // MARK: - Types

    /// One case, as the contract writes it.
    private struct Scenario {
        let name: String
        let given: [String: Any]
        let when: String
        let expectEvents: [String]?
        let expectReply: String?
        let expectTranscript: [String]?

        /// The same ordered check, matched by CONTAINS rather than equality.
        ///
        /// **Needed because a composed reply cannot be pinned by equality.**
        /// A rollover answers two things at once — "Re-dated 3 classes and 2
        /// pages they use." and then the website question — so no single named
        /// sentence equals the line. Asserting the line CONTAINS the named
        /// sentence keeps the wording in the contract, where it belongs, while
        /// letting each platform arrange a composed reply its own way. Order
        /// is portable; exact composition is not, which is the same reason
        /// `expectTranscript` checks order rather than adjacency.
        let expectTranscriptContains: [String]?

        /// How many requests the engine must have received over the whole
        /// conversation, when the case says (#167).
        ///
        /// **A transcript cannot show an absence.** A turn answered in code
        /// that wrongly handed its answer back to the model still shows the
        /// same tool line; the only trace of the extra lap is a request the
        /// engine received. So such a case runs against a `StubEngine` that
        /// answers whatever it is sent, and this is asserted against its
        /// count — a regression fails here in a second rather than hanging.
        let expectModelRequests: Int?
    }

    // MARK: - Functions

    /// Every scenario in the contract, run for real.
    func testEveryScenarioInTheContract() async throws {
        let scenarios: [Scenario] = try readScenarios()
        XCTAssertGreaterThanOrEqual(scenarios.count, 8, "The contract has lost scenarios")

        for scenario in scenarios {
            try await run(scenario)
        }
    }

    /// The card phrasings, also from the contract: each one must reach the tool
    /// the file says it reaches, without the model being asked.
    func testEveryCardPhrasingInTheContractRoutesWhereItSays() throws {
        let cases: [String: Any] = try AssistScenarioTests.readContract(named: AssistContract.casesFileName)
        let phrasings: [String: Any] = try XCTUnwrap(cases["cardPhrasings"] as? [String: Any])

        for match in try XCTUnwrap(phrasings["matches"] as? [[String: Any]]) {
            let phrasing: String = try XCTUnwrap(match["phrasing"] as? String)
            let command: AssistCardCommand = try XCTUnwrap(
                AssistCardCommand.matching(phrasing), "\"\(phrasing)\" is in the contract and matches nothing"
            )
            XCTAssertEqual(command.toolName, match["tool"] as? String, phrasing)
            XCTAssertEqual(command.arguments, match["arguments"] as? [String: String] ?? [:], phrasing)
        }

        // The PARSED families too, both halves of each: the example must reach
        // the tool the file names, and the near-miss must reach nothing.
        //
        // Windows has run these since the families were first described
        // (`AssistCardCommandTests.cs`) and the mac never did — so a family
        // whose example had stopped matching would have gone red on their
        // machine, from a file generated on this one. Nine families in ten
        // entries now (#150 declares make-room's article form separately); the
        // deploy-at-a-time one also has a table of its own, in `deployAtATime`
        // and run by `ScheduleDeployCardTests`, because one example cannot
        // describe a grammar of times.
        let parsed: [[String: Any]] = try XCTUnwrap(phrasings["parsed"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(parsed.count, 6, "The contract has lost a parsed family")
        for family in parsed {
            let example: String = try XCTUnwrap(family["example"] as? String)
            // The one family that reads the window's course (#267) says which
            // course, and it matches nothing without one.
            let word: String? = family["inANumberedCourseWhosePagesAre"] as? String
            if word != nil {
                XCTAssertNil(
                    AssistCardCommand.matching(example),
                    "\"\(example)\" must match only in a numbered course"
                )
            }
            let command: AssistCardCommand = try XCTUnwrap(
                AssistCardCommand.matching(example, numberedPageWord: word),
                "\"\(example)\" is the contract's example for a parsed family and matches nothing"
            )
            XCTAssertEqual(command.toolName, family["tool"] as? String, example)

            let notThis: String = try XCTUnwrap(family["notThis"] as? String)
            XCTAssertNil(
                AssistCardCommand.matching(notThis, numberedPageWord: word),
                "\"\(notThis)\" is the near miss the contract says this family must refuse"
            )
            XCTAssertNotNil(family["becauseNotThis"] as? String, notThis)
        }
    }

    /// The arrow-key history, from the same contract.
    ///
    /// The KEYS are per platform; these semantics are not, and they are the
    /// part people notice. Each case applies its steps in order to a fresh
    /// history, exactly as a Windows runner would.
    func testThePromptHistoryBehavesAsTheContractSays() throws {
        let cases: [String: Any] = try AssistScenarioTests.readContract(named: AssistContract.casesFileName)
        let section: [String: Any] = try XCTUnwrap(cases["promptHistory"] as? [String: Any])
        XCTAssertEqual(section["mostRemembered"] as? Int, AssistPromptHistory.mostRemembered)

        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var history: AssistPromptHistory = AssistPromptHistory()
            for prompt in try XCTUnwrap(testCase["remember"] as? [String]) {
                history.remember(prompt)
            }

            if let expected = testCase["expectEntries"] as? [String] {
                XCTAssertEqual(history.entries, expected, name)
            }

            for step in (testCase["steps"] as? [[String: Any]]) ?? [] {
                let action: String = try XCTUnwrap(step["do"] as? String)
                // `expect` is absent for a step that only sets things up, and
                // present-but-null for a step that must hand back nothing.
                let wantsAnswer: Bool = step.keys.contains("expect")
                let expected: String? = step["expect"] as? String

                switch action {
                case "up":
                    let answer: String? = history.earlier(startingFrom: step["typed"] as? String ?? "")
                    if wantsAnswer {
                        XCTAssertEqual(answer, expected, "\(name): Up")
                    }
                case "down":
                    let answer: String? = history.later()
                    if wantsAnswer {
                        XCTAssertEqual(answer, expected, "\(name): Down")
                    }
                case "type":
                    history.stopBrowsing()
                default:
                    XCTFail("\(name): the contract asks for a step this runner does not know: \(action)")
                }
            }
        }
    }

    // MARK: - Running one scenario

    private func run(_ scenario: Scenario) async throws {
        let windowOpen: Bool = scenario.given["sectionWindowOpen"] as? Bool ?? false
        let previewRunning: Bool = scenario.given["previewRunning"] as? Bool ?? false
        let sectionBusy: Bool = scenario.given["sectionBusy"] as? Bool ?? false

        // #475: an assistant working from another app runs the call as the
        // MCP server does.
        var surface: AssistToolRunner.Surface = .local
        if scenario.given["surface"] as? String == "mcp" {
            surface = .mcp
        }
        let made = try AssistFixture.makeRunner(surface: surface)
        defer {
            FakePreview.shared.forget()
            ReferenceLock.clearLock(at: made.root)
            try? FileManager.default.removeItem(at: made.root)
        }

        // #378: the headless deploy refuses at a question.
        made.siteWork.deployMeetsAQuestion = scenario.given["theDeployMeetsAQuestion"] as? Bool ?? false

        // #475: what the section window's question answers, when it asks.
        var laterClassesAnswer: LaterClassesAnswer = .nothingToAsk
        switch scenario.given["laterClassesAnswer"] as? String {
        case "goAhead":
            laterClassesAnswer = .goAhead
        case "cancelled":
            laterClassesAnswer = .cancelled
        default:
            break
        }

        // #610: what the section window's Open in Obsidian press comes to,
        // and whether Obsidian is on this Mac (absent: it is, so a case does
        // not depend on the Mac running the suite).
        let obsidianPress: OpenInObsidianPress = AssistScenarioTests.obsidianPress(
            named: scenario.given["obsidianPress"] as? String,
            page: AssistScenarioTests.obsidianPage(of: scenario) ?? "Unit 1, Day 1",
            in: made.course
        )
        let obsidianInstalled: Bool = scenario.given["obsidianInstalled"] as? Bool ?? true
        made.runner.obsidianOpening.isInstalled = { return obsidianInstalled }

        // #610: the fixture's course, kept for reference — written before
        // the call, which reads the courses as they are saved now.
        if scenario.given["keptForReference"] as? Bool == true {
            try AssistScenarioTests.keepForReference(made.course)
        }

        if windowOpen {
            FakePreview.shared.register(
                folderPath: made.root.path,
                courseCode: "ICS3U",
                sectionNumber: 1,
                running: previewRunning,
                refusingToDeploy: sectionBusy
                    ? AssistWording.sectionIsBusy(course: "ICS3U", section: "1")
                    : nil,
                answeringLaterClasses: laterClassesAnswer,
                pressingObsidian: obsidianPress
            )
        }

        // #475: three published classes — today's, the next class day's, and
        // one after it, which is the one flagged.
        if scenario.given["classesDatedLater"] as? Bool == true {
            try AssistFixture.write(page: "Unit 2, Day 3", publish: "true", date: "2026-09-08", body: "Today.", in: made.course)
            try AssistFixture.write(page: "Unit 2, Day 4", publish: "true", date: "2026-09-09", body: "Next.", in: made.course)
            try AssistFixture.write(page: "Unit 2, Day 5", publish: "true", date: "2026-09-11", body: "Later.", in: made.course)
            // The question answered earlier in the window with every class
            // left ticked (#475; Return since #694).
            if scenario.given["laterClassesKeptAll"] as? Bool == true {
                let today: CalendarDay = CalendarDay(year: 2026, month: 9, day: 8)!
                ClassesDatedLater.keep(
                    ClassesDatedLater.flagged(forSection: 1, in: made.course, today: today),
                    forSection: 1, in: made.course
                )
            }
        }

        // A page edit needs a page to edit, and the watched file is what makes
        // a "write" appear in the sequence at the moment it actually happens.
        if scenario.when == "unpublish_pages" {
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "true", date: "2026-09-08", body: "one", in: made.course
            )
            FakePreview.shared.watch(pageAt: AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course))
        }

        // Class pages a direct call needs, published (#96): the first is
        // the first class a start-of-year plan keeps.
        var day: Int = 8
        for title in scenario.given["visibleClasses"] as? [String] ?? [] {
            try AssistFixture.write(
                page: title, publish: "true", date: String(format: "2026-09-%02d", day),
                body: "The words of \(title).", in: made.course
            )
            day += 1
        }

        // The section's remembered class dates, written before the turn
        // (#449; the key came from Windows with #411/#440's settler S2). The
        // same two calls the rollover fixture below uses, so a case that
        // names dates gets exactly what a teacher's timetable would leave.
        if let dates = scenario.given["rememberedDates"] as? [String] {
            let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
                dates: dates, source: "typed in by hand", forSection: 1, in: made.course
            )
            try SectionTimetableStore.applyRememberTimetable(plan)
        }

        switch scenario.when {
        case "approve", "decline", "say":
            try await runApproval(scenario, made: made)
        default:
            try await runTool(scenario, made: made)
        }
    }

    private func runTool(_ scenario: Scenario, made: AssistFixture.Made) async throws {
        var arguments: [String: Any] = ["course": "ICS3U", "section": 1]
        if scenario.when == "unpublish_pages" {
            arguments["pages"] = "Unit 1, Day 1"
        }
        for (key, value) in scenario.given["arguments"] as? [String: Any] ?? [:] {
            arguments[key] = value
        }
        let outcome: AssistToolOutcome = await made.runner.run(
            call: AssistScenarioTests.call(scenario.when, arguments: arguments)
        )

        if let expected = scenario.expectEvents {
            var wanted: [String] = []
            var runsTheLauncherItself: Bool = false
            for name in expected {
                if name == "runLauncherDirectly" {
                    runsTheLauncherItself = true
                    continue
                }
                wanted.append(AssistScenarioTests.fakeEventName(for: name))
            }
            XCTAssertEqual(
                FakePreview.shared.events, wanted,
                "\(scenario.name): the ORDER is the assertion, not the set"
            )
            if runsTheLauncherItself {
                XCTAssertEqual(
                    made.siteWork.deploys, 1,
                    "\(scenario.name): with no window to press, the launcher is run directly"
                )
            } else {
                XCTAssertEqual(
                    made.siteWork.deploys, 0,
                    "\(scenario.name): a window was open, so the window's own Deploy is what runs"
                )
            }
        }

        if let reply = scenario.expectReply {
            XCTAssertEqual(
                outcome.summary,
                try AssistScenarioTests.sentence(named: reply, page: AssistScenarioTests.obsidianPage(of: scenario)),
                "\(scenario.name): the reply is the sentence the contract names"
            )
        }
    }

    /// The page an Open in Obsidian case's press opened, as the sidebar
    /// names it (#610) — nil for every other case, whose sentences keep
    /// their `{page}` as written.
    private static func obsidianPage(of scenario: Scenario) -> String? {
        if let page = scenario.given["obsidianPage"] as? String {
            return page
        }
        if scenario.given["obsidianPress"] != nil {
            return "Unit 1, Day 1"
        }
        return nil
    }

    /// `given.obsidianPress`, as the section window's press would answer
    /// (#610). Absent: the window has no press of its own to report.
    private static func obsidianPress(named name: String?, page: String, in course: Course) -> OpenInObsidianPress {
        switch name {
        case "page":
            let place: String = "section1/All Classes/" + page
            return .opened(.page(
                course.directoryURL.appendingPathComponent(place + ".md"), place: place, hidden: false
            ))
        case "noPageShowing":
            return .opened(.fallback(.noPageShowing))
        case "notInTheList":
            return .opened(.fallback(.notInTheList))
        case "waitingForAnAnswer":
            return .waitingForAnAnswer
        case "alreadyOpening":
            return .alreadyOpening
        case "didNotOpen":
            return .didNotOpen
        default:
            return .noWindow
        }
    }

    /// Marks the fixture's course kept for reference, as `ReferenceRefusalTests`
    /// writes one (#610's reference case).
    private static func keepForReference(_ course: Course) throws {
        let configURL: URL = course.directoryURL.appendingPathComponent("course_config.json")
        var configuration: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: configURL)) as? [String: Any]
        )
        configuration["kept_for_reference"] = true
        configuration["reference_school_year"] = 2025
        configuration["deploy_target"] = "local_folder"
        configuration["deploy_folder_path"] = ""
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted]).write(to: configURL)
    }

    private func runApproval(_ scenario: Scenario, made: AssistFixture.Made) async throws {
        // `pending` names the tool a card must reach. A case that says what
        // the teacher types (`saying`) and scripts the model's answer
        // (`modelReply`, #411) needs none: no card is meant to match.
        // Relaxed ONLY when the reply is scripted: a case with `saying` and a
        // mistyped `pending` key must still fail here, not run unchecked.
        let scriptsTheModel: Bool = scenario.given["modelReply"] != nil && scenario.given["saying"] != nil
        var pending: String = ""
        if !scriptsTheModel {
            pending = try XCTUnwrap(
                scenario.given["pending"] as? String, "\(scenario.name): no pending tool given"
            )
        } else if let named = scenario.given["pending"] as? String {
            pending = named
        }
        // A plan needs something real to plan about. `makeRunner` pins today to
        // 2026-09-08, which is what makes "tomorrow" a fixed date here.
        if pending == "publish_class_on" {
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "false", date: "2026-09-09", body: "one", in: made.course
            )
        }
        // A page to hide needs to be published first, or the plan has nothing
        // to propose and the card never appears — which reads as the phrasing
        // not matching, when it is the fixture that is empty.
        if pending == "unpublish_pages" {
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "true", date: "2026-09-09", body: "one", in: made.course
            )
        }
        // A rollover needs THREE things or it refuses before reaching anything
        // worth asserting, and each refusal looks like a different bug: with no
        // class dates on file it offers the schedule sheet instead ("I don't
        // know when this section meets"); with no class pages there is nothing
        // to move; and with no site marker the release reports "had no website
        // yet" and the interesting branch never runs.
        if pending == "re_date_classes" {
            // Dated a day the section does not meet, so the FIRST turn has
            // something real to move — and so the second turn meets the
            // "already on its dates" branch, which is the one that was broken.
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "false", date: "2020-01-15", body: "one", in: made.course
            )
            let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
                dates: ["2026-09-08", "2026-09-10"], source: "timetable.xlsx, block H",
                forSection: 1, in: made.course
            )
            try SectionTimetableStore.applyRememberTimetable(plan)

            let markerFolder: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites")
            try FileManager.default.createDirectory(
                at: markerFolder, withIntermediateDirectories: true
            )
            // A record that names its site, as deploy.py writes one: a
            // record naming none is not a website (#899 U3b, round four).
            try "{\"id\":\"last-year\"}".write(
                to: markerFolder.appendingPathComponent("section1.json"),
                atomically: true, encoding: .utf8
            )
        }

        // "What does this page link to?" (#167) needs a page with a link on
        // it, and the page it links to must be a DRAFT so the answer has a
        // mark to show.
        if pending == "read_page" {
            try AssistFixture.write(
                page: "Unit 1, Day 1", publish: "true", date: "2026-09-08",
                body: "Today we use [[Unit 1, Day 2]].", in: made.course
            )
            try AssistFixture.write(
                page: "Unit 1, Day 2", publish: "false", date: "2026-09-10", body: "two", in: made.course
            )
        }

        // A case that counts the model's requests runs against an engine that
        // answers anything, so a lap nobody should have taken is counted
        // rather than left waiting on a connection that never opens.
        var engine: StubEngine? = nil
        let scriptedReply: [String: Any]? = scenario.given["modelReply"] as? [String: Any]
        if scenario.expectModelRequests != nil || scriptedReply != nil {
            let started: StubEngine = try StubEngine()
            if let scriptedReply {
                // The scripted reply answers the FIRST request; any lap after
                // it gets plain text, so a turn that should have ended in code
                // and handed back instead fails on the count below. Kept even
                // though the agent has had a lap cap since #689: this suite
                // must not depend on the thing it is checking.
                //
                // `modelReplyAnswers: everyRequest` (#689) answers EVERY
                // request with it instead — a model that keeps choosing the
                // same call — but through a FUSE, well past the cap, and then
                // plain text, so code without the cap fails on the count in
                // seconds rather than hanging (`StubEngine` repeats its last
                // entry for ever).
                let scripted: String = try AssistScenarioTests.engineReply(scriptedBy: scriptedReply)
                var served: [String] = [scripted]
                if scenario.given["modelReplyAnswers"] as? String == "everyRequest" {
                    let fuse: Int = AssistAgent.mostModelRequestsPerTurn * 3 + 2
                    while served.count < fuse {
                        served.append(scripted)
                    }
                } else if let answers = scenario.given["modelReplyAnswers"] {
                    XCTFail("\(scenario.name): modelReplyAnswers \(answers) is not one this runner knows")
                }
                served.append(
                    #"{"choices":[{"message":{"role":"assistant","content":"Here it is."}}],"usage":{"completion_tokens":4}}"#
                )
                started.serve(served)
            } else {
                started.serve(
                    #"{"choices":[{"message":{"role":"assistant","content":"Here it is."}}],"usage":{"completion_tokens":4}}"#
                )
            }
            engine = started
        }
        defer {
            engine?.stop()
        }
        let agent: AssistAgent = AssistFixture.makeAgent(tools: made.runner, engineAt: engine?.baseURL)

        // A conversation, not a single turn. `saying` lists what the teacher
        // types, in order, each one approved before the next — because some
        // behaviour only exists across turns: a rollover asks about the
        // website on the FIRST turn and is answered on the SECOND, and the
        // answer was a no-op for a while precisely because nothing exercised
        // two turns in a row. When `saying` is absent this is the old
        // single-turn behaviour, unchanged.
        var conversation: [String] = []
        if let saying = scenario.given["saying"] as? [String] {
            conversation = saying
        } else {
            conversation = [try AssistScenarioTests.phrasingReaching(pending)]
        }

        let pagesBefore: [String: String] = AssistScenarioTests.pagesOnDisk(in: made.course.directoryURL)
        for (turn, phrasing) in conversation.enumerated() {
            await agent.say(phrasing)
            let isLastTurn: Bool = turn == conversation.count - 1
            guard agent.pendingApproval != nil else {
                XCTAssertFalse(
                    isLastTurn && scenario.when == "approve",
                    "\(scenario.name): nothing is waiting to be agreed to after \"\(phrasing)\""
                )
                continue
            }
            // `say` means the last turn is ANSWERED rather than proposed, and
            // a card there is the failure it exists to catch: a Go button on a
            // turn where pressing it would change nothing.
            XCTAssertFalse(
                isLastTurn && scenario.when == "say",
                "\(scenario.name): \"\(phrasing)\" put up a card, and this case says it is answered"
            )
            if isLastTurn && scenario.when == "decline" {
                agent.declinePending()
            } else {
                await agent.approvePending()
            }
        }

        try assertTranscript(of: agent, matches: scenario)

        // What the window was asked to do, when the case says (#610: the
        // model's open_in_obsidian presses the window's own button).
        if let expected = scenario.expectEvents {
            var wanted: [String] = []
            for name in expected where name != "runLauncherDirectly" {
                wanted.append(AssistScenarioTests.fakeEventName(for: name))
            }
            XCTAssertEqual(FakePreview.shared.events, wanted, "\(scenario.name): the window's events, in order")
        }

        // A reply the engine STOPPED ran nothing, and the runner can see it
        // directly rather than only through the transcript: no launcher run,
        // no window action, no page written. That is what keeps the cut-off
        // case from passing vacuously (#411).
        if (scriptedReply?["finishReason"] as? String) == "length" {
            XCTAssertEqual(made.siteWork.deploys, 0, "\(scenario.name): a cut-off answer deployed")
            XCTAssertEqual(FakePreview.shared.events, [], "\(scenario.name): a cut-off answer acted")
            XCTAssertEqual(
                AssistScenarioTests.pagesOnDisk(in: made.course.directoryURL), pagesBefore,
                "\(scenario.name): a cut-off answer wrote a page"
            )
        }

        if let expected = scenario.expectModelRequests, let engine {
            XCTAssertEqual(
                engine.requestCount, expected,
                "\(scenario.name): the model was asked \(engine.requestCount) time(s); the case says \(expected)"
            )
        }
    }

    /// Both ordered transcript checks, so a scenario can use either.
    private func assertTranscript(of agent: AssistAgent, matches scenario: Scenario) throws {
        if let contains = scenario.expectTranscriptContains {
            var actual: [String] = []
            for entry in agent.entries {
                actual.append(AssistScenarioTests.transcriptLine(from: entry))
            }
            var searchedFrom: Int = 0
            for line in contains {
                // The speaker is matched as a PREFIX and the sentence as a
                // substring, separately. Resolving the whole thing and asking
                // whether the line contains it would demand that the sentence
                // follow the speaker immediately — which is exactly what a
                // composed reply does not do: "tool(x): Re-dated 1 class.\n\n
                // Should this be a new website…" contains the sentence, and
                // does not contain "tool(x): Should this be a new website…".
                let (speaker, wanted) = try AssistScenarioTests.speakerAndSentence(
                    of: line, page: AssistScenarioTests.obsidianPage(of: scenario)
                )
                var found: Int? = nil
                for index in searchedFrom..<actual.count
                where actual[index].hasPrefix(speaker) && actual[index].contains(wanted) && found == nil {
                    found = index
                }
                guard let at = found else {
                    XCTFail(
                        "\(scenario.name): no line in the transcript contains \"\(wanted)\" — it says \(actual)"
                    )
                    return
                }
                // The SAME line may satisfy the next expectation too, which is
                // the whole point of matching by contains: one reply composes
                // several named sentences — the question, how to answer it, and
                // what has not changed — and they are one bubble to a teacher.
                // Advancing past the line would demand a separate reply for
                // each, which is an arrangement no platform should be held to.
                searchedFrom = at
            }
        }

        guard let expected = scenario.expectTranscript else {
            return
        }
        // The named lines must appear IN THIS ORDER — not necessarily next to
        // each other, and not necessarily last.
        //
        // Asserting the final N lines was the first attempt and it was wrong
        // in a way worth recording: after an approval the tool's own result is
        // the last line, so "the teacher's choice is in the transcript" failed
        // against a conversation that contained exactly that. And a
        // transcript's exact composition is the one thing here that is
        // genuinely per-platform — Windows renders tool results differently and
        // should not be held to Swift's arrangement. Order is portable;
        // adjacency is not.
        var actual: [String] = []
        for entry in agent.entries {
            actual.append(AssistScenarioTests.transcriptLine(from: entry))
        }
        var searchedFrom: Int = 0
        for line in expected {
            let wanted: String = try AssistScenarioTests.resolve(transcriptLine: line)
            var found: Int? = nil
            for index in searchedFrom..<actual.count where actual[index] == wanted && found == nil {
                found = index
            }
            guard let at = found else {
                XCTFail("\(scenario.name): the transcript never says \"\(wanted)\" — it says \(actual)")
                return
            }
            searchedFrom = at + 1
        }
    }

    // MARK: - The contract's names, mapped onto this platform

    /// The contract's event names are its own, deliberately: they have to mean
    /// the same thing to a WinUI app with no `FakePreview` in it.
    private static func fakeEventName(for contractName: String) -> String {
        switch contractName {
        case "stopPreview.begins":
            return "stop-begins"
        case "stopPreview.ends":
            return "stop-ends"
        case "startPreview":
            return "start"
        default:
            return contractName
        }
    }

    /// "wording.deployed" → the real sentence, with the placeholders filled in
    /// for the fixture's course and section.
    private static func sentence(named reference: String, page: String? = nil) throws -> String {
        let key: String = reference.replacingOccurrences(of: "wording.", with: "")
        let wording: [String: String] = try XCTUnwrap(
            readContract(named: AssistContract.wordingFileName)["wording"] as? [String: String]
        )
        let template: String = try XCTUnwrap(wording[key], "No sentence called \(key)")
        var filled: String = template
            .replacingOccurrences(of: AssistContract.coursePlaceholder, with: "ICS3U")
            .replacingOccurrences(of: AssistContract.sectionPlaceholder, with: "1")
        // #698: a sentence naming the computer says this platform's word.
        filled = MachineWord.filling(filled)
        // #610: a page an Open in Obsidian case says was opened.
        if let page {
            filled = filled.replacingOccurrences(of: AssistContract.pagePlaceholder, with: page)
        }
        return filled
    }

    /// "assistant: wording.deployWasCancelled" → "assistant: Deploy cancelled."
    /// A contract transcript line split into who said it and what they said,
    /// with a `wording.` name resolved to the real sentence.
    private static func speakerAndSentence(of line: String, page: String? = nil) throws -> (String, String) {
        guard let split = line.range(of: ": ") else {
            return ("", line)
        }
        let speaker: String = String(line[line.startIndex..<split.upperBound])
        let rest: String = String(line[split.upperBound...])
        if rest.hasPrefix("wording.") {
            return (speaker, try sentence(named: rest, page: page))
        }
        return (speaker, rest)
    }

    private static func resolve(transcriptLine line: String) throws -> String {
        guard let split = line.range(of: ": ") else {
            return line
        }
        let speaker: String = String(line[line.startIndex..<split.lowerBound])
        let rest: String = String(line[split.upperBound...])
        if rest.hasPrefix("wording.") {
            return speaker + ": " + (try sentence(named: rest))
        }
        return line
    }

    private static func transcriptLine(from entry: AssistAgent.Entry) -> String {
        switch entry.speaker {
        case .teacher:
            return "teacher: " + entry.text
        case .assistant:
            return "assistant: " + entry.text
        case .problem:
            return "problem: " + entry.text
        case .toolResult(let name):
            return "tool(\(name)): " + entry.text
        }
    }

    /// A phrasing that reaches the named tool without the model — which is what
    /// lets an approval scenario run with no server anywhere near it.
    private static func phrasingReaching(_ tool: String) throws -> String {
        for shape in AssistCardCommand.everyFixedShape where shape.command.toolName == tool {
            return shape.phrasing
        }
        throw XCTSkip("No card phrasing reaches \(tool); this scenario needs a model.")
    }

    /// Every Markdown page under a folder, by path, with what it says — so a
    /// case can assert that nothing was written, rather than say so.
    private static func pagesOnDisk(in folder: URL) -> [String: String] {
        var pages: [String: String] = [:]
        let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: nil)
        while let item = walker?.nextObject() as? URL {
            if item.pathExtension == "md" {
                pages[item.path] = (try? String(contentsOf: item, encoding: .utf8)) ?? ""
            }
        }
        return pages
    }

    /// The engine's whole reply, built from a case's `given.modelReply` (#411).
    ///
    /// The grammar is the one Windows proposed: `finishReason`, and either a
    /// `toolCall` (`name` plus `arguments` as the model's own TEXT, so a
    /// half-written one can be scripted) or `content`. `{course}` in the
    /// arguments is the fixture's course, the placeholder the wording file
    /// uses, so a case names no real course.
    private static func engineReply(scriptedBy scripted: [String: Any]) throws -> String {
        let finishReason: String = try XCTUnwrap(
            scripted["finishReason"] as? String, "modelReply has no finishReason"
        )
        var message: [String: Any] = ["role": "assistant", "content": scripted["content"] as? String ?? ""]
        if let toolCall = scripted["toolCall"] as? [String: Any] {
            let name: String = try XCTUnwrap(toolCall["name"] as? String, "modelReply.toolCall has no name")
            let written: String = toolCall["arguments"] as? String ?? ""
            let arguments: String = written.replacingOccurrences(of: "{course}", with: "ICS3U")
            message["tool_calls"] = [[
                "id": "call-1", "type": "function",
                "function": ["name": name, "arguments": arguments],
            ]]
        }
        let reply: [String: Any] = [
            "choices": [["finish_reason": finishReason, "message": message]],
            "usage": ["completion_tokens": 512],
        ]
        let encoded: Data = try JSONSerialization.data(withJSONObject: reply)
        return String(decoding: encoded, as: UTF8.self)
    }

    private static func call(_ name: String, arguments: [String: Any]) -> AssistToolCall {
        let encoded: Data = (try? JSONSerialization.data(withJSONObject: arguments)) ?? Data("{}".utf8)
        return AssistToolCall(
            id: UUID().uuidString,
            type: "function",
            function: AssistToolCall.Function(
                name: name, arguments: String(decoding: encoded, as: UTF8.self)
            )
        )
    }

    // MARK: - Reading the contract

    private func readScenarios() throws -> [Scenario] {
        let cases: [String: Any] = try AssistScenarioTests.readContract(named: AssistContract.casesFileName)
        let scenarios: [String: Any] = try XCTUnwrap(cases["scenarios"] as? [String: Any])
        var read: [Scenario] = []
        for entry in try XCTUnwrap(scenarios["cases"] as? [[String: Any]]) {
            read.append(Scenario(
                name: try XCTUnwrap(entry["name"] as? String),
                given: entry["given"] as? [String: Any] ?? [:],
                when: try XCTUnwrap(entry["when"] as? String),
                expectEvents: entry["expectEvents"] as? [String],
                expectReply: entry["expectReply"] as? String,
                expectTranscript: entry["expectTranscript"] as? [String],
                expectTranscriptContains: entry["expectTranscriptContains"] as? [String],
                expectModelRequests: entry["expectModelRequests"] as? Int
            ))
        }
        return read
    }

    /// Read from the repository, not from the test bundle: the contract's whole
    /// point is that it is committed and reviewable.
    private static func readContract(named name: String) throws -> [String: Any] {
        let repository: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
        let data: Data = try Data(
            contentsOf: repository.appendingPathComponent("contracts").appendingPathComponent(name)
        )
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }
}
