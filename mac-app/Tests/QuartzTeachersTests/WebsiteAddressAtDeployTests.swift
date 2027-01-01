import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `websiteAddress`, at Deploy (#1019): when
/// the address or the last name is asked, what the sheet holds and says, and
/// that each answer is typed once at each place the deploy goes to.
@MainActor
final class WebsiteAddressAtDeployTests: XCTestCase {

    // MARK: - Stored properties

    let rules: WebsiteAddressTests = WebsiteAddressTests()

    // MARK: - Functions

    /// A course that deploys to these places, in this order.
    func section(deployingTo types: [String], lastName: String? = nil) throws -> (root: URL, course: Course) {
        let made = try AssistFixture.makeRunner()
        made.course.configuration.deployTarget = types[0]
        var others: [CourseConfiguration.AdditionalDeployTarget] = []
        for type in types.dropFirst() {
            others.append(CourseConfiguration.AdditionalDeployTarget(type: type, path: ""))
        }
        made.course.configuration.additionalDeployTargets = others
        if let lastName {
            try write("{\"teacher_last_name\": \"\(lastName)\"}", at: "courses/.internal/profile.json", in: made.root)
        }
        return (root: made.root, course: made.course)
    }

    func write(_ text: String, at path: String, in folder: URL) throws {
        let place: URL = folder.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: place, atomically: true, encoding: .utf8)
    }

    func sheet(_ made: (root: URL, course: Course)) -> WebsiteAddressAtDeploy.Sheet? {
        return WebsiteAddressAtDeploy.sheet(for: made.course, section: 1, workingFolder: made.root)
    }

    func entry(_ sheet: WebsiteAddressAtDeploy.Sheet, savedLastName: String = "") -> WebsiteAddressEntry {
        return WebsiteAddressEntry(sheet: sheet, course: "ICS3U", section: "2", year: 2026, savedLastName: savedLastName)
    }

    func shown(_ entry: WebsiteAddressEntry) -> WebsiteAddressAtDeploySheet {
        return WebsiteAddressAtDeploySheet(
            question: WebsiteAddressQuestionAtDeploy(courseName: "ICS3U", entry: entry), close: {}
        )
    }

    // MARK: - Tests: when it is asked

    func testANewNetlifySectionIsAskedForItsAddress() throws {
        XCTAssertEqual(sheet(try section(deployingTo: ["netlify"])), .atDeploy)
        XCTAssertEqual(sheet(try section(deployingTo: ["netlify"], lastName: "quillfeather")), .atDeploy)
        XCTAssertEqual(sheet(try section(deployingTo: ["cloudflare_pages", "netlify"])), .atDeploy, "an additional place too")
    }

    func testASectionAlreadyOnNetlifyIsAskedNothing() throws {
        let made = try section(deployingTo: ["netlify"])
        try write("{\"id\": \"one\"}", at: ".netlify_sites/section1.json", in: made.course.directoryURL)
        XCTAssertNil(sheet(made))
    }

    func testASectionWithOnlyTheOlderNetlifyRecordIsAskedNothing() throws {
        let made = try section(deployingTo: ["netlify"])
        let older: URL = DeployCommand.legacyMarkerURL(forSection: 1, in: made.course)
        try write("{\"id\": \"one\"}", at: older.lastPathComponent, in: older.deletingLastPathComponent())
        XCTAssertNil(sheet(made))
    }

    func testCloudflareAndGitHubAskForTheLastNameAlone() throws {
        for type in ["cloudflare_pages", "github_pages"] {
            XCTAssertEqual(sheet(try section(deployingTo: [type])), .lastNameOnly, type)
            XCTAssertNil(sheet(try section(deployingTo: [type], lastName: "quillfeather")), type)
            XCTAssertEqual(sheet(try section(deployingTo: [type], lastName: "42")), .lastNameOnly, "\(type): no letter is left")
        }
        XCTAssertNil(sheet(try section(deployingTo: ["local_folder"])))
    }

    func testAWebsiteThatHasItsNameAsksForNoLastName() throws {
        for (type, folder) in [("cloudflare_pages", ".cloudflare_sites"), ("github_pages", ".github_sites")] {
            let recorded = try section(deployingTo: [type])
            try write("{\"name\": \"a\", \"id\": 1, \"owner\": \"b\"}", at: "\(folder)/section1.json", in: recorded.course.directoryURL)
            XCTAssertNil(sheet(recorded), type)
        }
    }

    func testANameRollOverLeftAsksForNoLastName() throws {
        for (type, folder) in [("cloudflare_pages", ".cloudflare_sites"), ("github_pages", ".github_sites")] {
            let rolledOver = try section(deployingTo: [type])
            try write(
                RollOverAddressWord.waitingText(word: "fall", name: "ics3u-s1-2026-quillfeather-fall"),
                at: "\(folder)/section1.address.json", in: rolledOver.course.directoryURL
            )
            XCTAssertNil(sheet(rolledOver), type)
        }
    }

    // MARK: - Tests: what the sheet holds

    func testTheLastNameIsAskedOnlyWhenNoneIsSaved() {
        XCTAssertTrue(entry(.atDeploy).asksTheLastName)
        let saved: WebsiteAddressEntry = entry(.atDeploy, savedLastName: "quillfeather")
        XCTAssertFalse(saved.asksTheLastName)
        XCTAssertEqual(saved.address, "ics3u-s2-2026-quillfeather")
        XCTAssertTrue(saved.canDeploy)
        XCTAssertEqual(saved.answers, AnswersAtDeploy(lastName: nil, address: "ics3u-s2-2026-quillfeather"))
    }

    func testTheAddressFollowsTheLastNameUntilTheTeacherChangesIt() {
        var typed: WebsiteAddressEntry = entry(.atDeploy)
        XCTAssertEqual(typed.address, "ics3u-s2-2026")
        typed.typeTheLastName("Côté")
        XCTAssertEqual(typed.address, "ics3u-s2-2026-cote")
        typed.typeTheAddress("ics3u-s2-2026-cote")
        typed.typeTheLastName("Quillfeather")
        XCTAssertEqual(typed.address, "ics3u-s2-2026-quillfeather", "the box took the keyboard, and nothing was changed")
    }

    func testAnAddressTheTeacherChangedStaysTheTeachers() {
        var typed: WebsiteAddressEntry = entry(.atDeploy)
        typed.typeTheAddress("MAPLE--ics3u")
        typed.typeTheLastName("Quillfeather")
        XCTAssertEqual(typed.address, "maple-ics3u")
        XCTAssertEqual(typed.answers, AnswersAtDeploy(lastName: "Quillfeather", address: "maple-ics3u"))
    }

    func testDeployIsGreyUntilBothBoxesCanBeUsed() {
        var typed: WebsiteAddressEntry = entry(.atDeploy)
        XCTAssertFalse(typed.canDeploy, "no last name")
        typed.typeTheLastName("42")
        XCTAssertFalse(typed.canDeploy, "no letter is left")
        typed.typeTheLastName("Quillfeather")
        XCTAssertTrue(typed.canDeploy)
        for address in ["", "ics3u-", "ics3u s2"] {
            typed.typeTheAddress(address)
            XCTAssertFalse(typed.canDeploy, "“\(address)”")
        }
        var alone: WebsiteAddressEntry = entry(.lastNameOnly)
        XCTAssertFalse(alone.canDeploy)
        alone.typeTheLastName("Quillfeather")
        XCTAssertTrue(alone.canDeploy)
        XCTAssertEqual(alone.answers, AnswersAtDeploy(lastName: "Quillfeather", address: nil))
    }

    /// Only Deploy gives an answer; any other way the sheet goes is Cancel.
    func testTheSheetGoingAwayIsCancelUnlessDeployWasPressed() async {
        let cancelled: WebsiteAddressQuestionAtDeploy = WebsiteAddressQuestionAtDeploy(
            courseName: "ICS3U", entry: entry(.atDeploy, savedLastName: "quillfeather")
        )
        let noAnswer: WebsiteAddressAnswer = await withCheckedContinuation { continuation in
            cancelled.wait(on: continuation)
            cancelled.finish()
            cancelled.finish()
        }
        XCTAssertEqual(noAnswer, .cancelled)
        let empty: WebsiteAddressQuestionAtDeploy = WebsiteAddressQuestionAtDeploy(courseName: "ICS3U", entry: entry(.atDeploy))
        XCTAssertFalse(empty.deploy(), "Return, while Deploy is grey")
        XCTAssertEqual(empty.answer, .cancelled)
        XCTAssertTrue(cancelled.deploy())
        XCTAssertEqual(cancelled.answer, .goAhead(AnswersAtDeploy(lastName: nil, address: "ics3u-s2-2026-quillfeather")))
    }

    // MARK: - Tests: the record

    /// Ruling 340, 1a: one line for the sheet, with the button pressed, once,
    /// and nothing that was typed (`websiteAddress.trail`).
    func testTheRecordSaysWhichButtonAnsweredTheSheet() async throws {
        let trail: [String: Any] = try XCTUnwrap(try rules.rules()["trail"] as? [String: Any])
        let cases: [[String: String]] = try XCTUnwrap(trail["cases"] as? [[String: String]])
        XCTAssertEqual(cases.count, 4)
        let previous: ProblemReportStore = ActivityTrail.store
        defer { ActivityTrail.store = previous }
        for one in cases {
            let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("address-trail-\(UUID().uuidString)")
            defer { try? FileManager.default.removeItem(at: folder) }
            ActivityTrail.store = ProblemReportStore(folderURL: folder)
            var typed: WebsiteAddressEntry = entry(
                try XCTUnwrap(WebsiteAddressAtDeploy.Sheet(rawValue: try XCTUnwrap(one["sheet"])))
            )
            typed.typeTheLastName("Quillfeather")
            let question: WebsiteAddressQuestionAtDeploy = WebsiteAddressQuestionAtDeploy(courseName: "ICS3U", entry: typed)
            if one["pressed"] == "deployButton" {
                XCTAssertTrue(question.deploy())
            }
            _ = await withCheckedContinuation { (continuation: CheckedContinuation<WebsiteAddressAnswer, Never>) in
                question.wait(on: continuation)
                question.finish()
                question.finish()
            }
            let written: String = ActivityTrail.store.activityText(includingPrompts: true)
            let line: String = try XCTUnwrap(one["line"])
            XCTAssertEqual(written.components(separatedBy: " · ICS3U/2 · \(line)").count, 2, written)
            XCTAssertEqual(written.components(separatedBy: "ICS3U/2").count, 2, "one line: \(written)")
            XCTAssertFalse(written.lowercased().contains("quillfeather"), written)
        }
    }

    // MARK: - Tests: the words

    func testBothSheetsHaveTheContractsWords() throws {
        for sheet in [WebsiteAddressAtDeploy.Sheet.atDeploy, .lastNameOnly] {
            let view: WebsiteAddressAtDeploySheet = shown(entry(sheet))
            XCTAssertEqual(view.title, rules.filled(try rules.sheetWords(for: sheet.rawValue, "title")))
            XCTAssertEqual(view.explanation, rules.filled(try rules.sheetWords(for: sheet.rawValue, "explanation")))
            XCTAssertEqual(WebsiteAddressWording.cancelButton, try rules.sheetWords(for: sheet.rawValue, "cancelButton"))
            XCTAssertEqual(WebsiteAddressWording.deployButton, try rules.sheetWords(for: sheet.rawValue, "defaultButton"))
        }
        let words: [String: Any] = try XCTUnwrap(try rules.rules()["words"] as? [String: Any])
        XCTAssertEqual(WebsiteAddressWording.lastNameLabel, words["lastNameLabel"] as? String)
        XCTAssertEqual(WebsiteAddressWording.lastNameNote, words["lastNameNote"] as? String)
    }

    // MARK: - Tests: the answers reach the script

    /// Cloudflare Pages first, then Netlify, with a script that asks both
    /// places for the last name and saves nothing: each is typed it once, and
    /// the address goes to Netlify alone.
    func testEachPlaceIsTypedTheAnswersOnce() async throws {
        let made = try section(deployingTo: ["cloudflare_pages", "netlify"])
        try write("""
        #!/bin/bash
        [ "$1" = "--token" ] && exit 0
        echo 'PLANTOIR_QUESTION: teacherSurname {}'
        printf 'First time setup... what is your last name? (letters only): '
        read -r -t 10 name
        echo "name=$name" >> "\(made.root.path)/answers"
        case "$*" in *cloudflare*) exit 0 ;; esac
        echo 'PLANTOIR_QUESTION: siteName {"suggested": "offered"}'
        printf 'Netlify site name [offered]: '
        read -r -t 10 site
        echo "site=$site" >> "\(made.root.path)/answers"
        exit 0
        """, at: "deploy.sh", in: made.root)
        try FileManager.default.setAttributes(
            [.posixPermissions: 0o755], ofItemAtPath: made.root.appendingPathComponent("deploy.sh").path
        )
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: made.course, sectionNumber: 1, destinations: made.course.configuration.allDeployDestinations,
            cloudflareAccountID: "0123456789abcdef0123456789abcdef", workingDirectory: made.root, buildReason: nil,
            answers: AnswersAtDeploy(lastName: "Quillfeather", address: "maple-ics3u")
        )
        let answers: String = try String(contentsOf: made.root.appendingPathComponent("answers"), encoding: .utf8)
        XCTAssertEqual(answers, "name=Quillfeather\nname=Quillfeather\nsite=maple-ics3u\n")
        XCTAssertFalse(runner.legs[0].runner.holdsAnAnswer(toQuestionNamed: NamedQuestion.siteName), "the address is Netlify's")
    }

    /// A question no sheet asks stops the whole deploy: the place after it is
    /// not deployed to, and the panel stays on the one that asked (#1019).
    func testAQuestionWithNoSheetStopsTheWholeDeploy() async throws {
        let made = try section(deployingTo: ["cloudflare_pages", "netlify"])
        try write("""
        #!/bin/bash
        [ "$1" = "--token" ] && exit 0
        echo "$*" >> "\(made.root.path)/reached"
        echo 'PLANTOIR_QUESTION: somethingNew {}'
        printf 'What now? '
        read -r -t 10 answer
        exit 0
        """, at: "deploy.sh", in: made.root)
        try FileManager.default.setAttributes(
            [.posixPermissions: 0o755], ofItemAtPath: made.root.appendingPathComponent("deploy.sh").path
        )
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: made.course, sectionNumber: 1, destinations: made.course.configuration.allDeployDestinations,
            cloudflareAccountID: "0123456789abcdef0123456789abcdef", workingDirectory: made.root, buildReason: nil,
            answers: AnswersAtDeploy()
        )
        let reached: String = try String(contentsOf: made.root.appendingPathComponent("reached"), encoding: .utf8)
        XCTAssertEqual(reached.components(separatedBy: "\n").count, 2, reached)
        XCTAssertTrue(runner.activeRunner.stoppedAtAQuestionWithNoSheet)
        XCTAssertFalse(runner.legs[1].isFinished)
    }

    // MARK: - Tests: the assistant's deploy

    func assistantsDeploy(
        answering answer: WebsiteAddressAnswer, laterClasses: LaterClassesAnswer = .goAhead
    ) async throws -> AssistToolOutcome {
        let made = try AssistFixture.makeRunner()
        FakePreview.shared.register(
            folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1,
            answeringLaterClasses: laterClasses, answeringTheAddress: answer
        )
        return await made.runner.run(call: AssistToolCall(
            id: "one", type: "function",
            function: AssistToolCall.Function(name: "deploy_section", arguments: "{\"course\":\"ICS3U\",\"section\":1}")
        ))
    }

    func testTheAssistantsDeployAsksFirstAndPassesTheAnswersOn() async throws {
        defer { FakePreview.shared.forget() }
        let answers: AnswersAtDeploy = AnswersAtDeploy(lastName: "Quillfeather", address: "maple-ics3u")
        _ = try await assistantsDeploy(answering: .goAhead(answers))
        XCTAssertEqual(
            FakePreview.shared.events,
            ["askForTheWebsiteAddress", "askAboutClassesDatedLater", "stop-begins", "stop-ends", "deploy"]
        )
        XCTAssertEqual(FakePreview.shared.answersDeployedWith, answers)
    }

    func testCancelLeavesTheAssistantsPreviewAsItWas() async throws {
        defer { FakePreview.shared.forget() }
        let cancelled: AssistToolOutcome = try await assistantsDeploy(answering: .cancelled)
        XCTAssertEqual(FakePreview.shared.events, ["askForTheWebsiteAddress"])
        XCTAssertEqual(cancelled.summary, AssistWording.deployWasCancelled)
        let busy: AssistToolOutcome = try await assistantsDeploy(answering: .cannotAsk)
        XCTAssertEqual(FakePreview.shared.events, ["askForTheWebsiteAddress"])
        XCTAssertEqual(busy.summary, AssistWording.deployWaitsForAnOpenQuestion(course: "ICS3U", section: "1"))
    }

    // MARK: - Tests: the window

    /// A section's window cannot be hosted here, so its order is read from
    /// the source, as the question about later classes is.
    func testTheDeployButtonAsksForTheAddressBeforeAnythingElse() throws {
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        ))
        let start: String = try DeployAsksAboutLaterClassesTests.body(of: "    func startDeploy() {", in: view)
        let address: Range<String.Index> = try XCTUnwrap(start.range(of: "switch await askForTheWebsiteAddress() {"))
        let classes: Range<String.Index> = try XCTUnwrap(start.range(of: "askAboutClassesDatedLater(route: \"Deploy\")"))
        XCTAssertLessThan(address.lowerBound, classes.lowerBound)
        XCTAssertTrue(start.contains("case .cancelled, .cannotAsk:\n                return"))
        XCTAssertTrue(view.contains("await askForTheWebsiteAddress(askedByTheAssistant: true)"))
        XCTAssertTrue(view.contains("await deployAndWait(maker: maker, answers: answers)"))
        XCTAssertTrue(view.contains("maker: maker,\n            answers: answers\n"))
    }

    func testARefusedDeployAsksNothingAndTheNextQuestionFindsTheWindowFree() throws {
        let verbs: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift"
        ))
        let ask: String = try DeployAsksAboutLaterClassesTests.body(of: "    func askForTheWebsiteAddress(", in: verbs)
        XCTAssertTrue(ask.contains("willBeRefused: deployWillBeRefused()"))
        XCTAssertTrue(ask.contains("somethingIsUp: somethingIsUpOnThisWindow || run.waitsForAnAnswer"))
        let gone: String = try DeployAsksAboutLaterClassesTests.body(of: "    func goOnOnceTheAddressSheetHasGone()", in: verbs)
        XCTAssertTrue(gone.contains("if addressQuestion != nil || workspace.sheetIsUp {\n            return"))
    }
}
