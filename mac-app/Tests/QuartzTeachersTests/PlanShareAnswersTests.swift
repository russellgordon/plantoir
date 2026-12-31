import XCTest
@testable import QuartzTeachers

/// What the share's sheet asks the teacher for (#1019): the last name before
/// anything starts, and the plans' username and password in one step
/// (contracts/shared-rules.json → unitPlanning.share.lastNameStep and
/// .usernameAndPassword). The launchers run on a real pseudo-terminal.
@MainActor
final class PlanShareAnswersTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = FileManager.default.temporaryDirectory
    private var previousStore: ProblemReportStore = ActivityTrail.store
    private var planRunners: [PlanShareRunner] = []

    private let password: String = " quiet river 9 "

    /// What `ask_for_the_plan_credential` needs round it, and what it was given.
    private let asksForTheCredential: String = """
        ask_for_the_plan_credential
        printf '<%s>\\n' "$PLAN_CRED" >> answers.txt
        echo ASKED

        """

    // MARK: - Set up and tear down

    override func setUp() async throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plan-share-answers-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: folder.appendingPathComponent("trail"), withIntermediateDirectories: true
        )
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder.appendingPathComponent("trail"))
    }

    override func tearDown() async throws {
        for planRunner in planRunners where planRunner.runner.isRunning {
            await stop(planRunner.runner)
            planRunner.finished()
        }
        planRunners = []
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: folder)
    }

    // MARK: - Functions

    private static func repositoryURL() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    /// Shell functions lifted out of the real deploy.sh.
    private static func functionsOfDeploy(_ names: [String]) throws -> String {
        let text: String = try String(contentsOf: repositoryURL().appendingPathComponent("deploy.sh"), encoding: .utf8)
        var lifted: String = "set -euo pipefail\nNON_INTERACTIVE=false\nCOURSE_CODE=SNC2D\n"
        for name in names {
            let start: Range<String.Index> = try XCTUnwrap(text.range(of: "\n\(name)() {\n"), name)
            let end: Range<String.Index> = try XCTUnwrap(
                text.range(of: "\n}\n", range: start.upperBound..<text.endIndex), name
            )
            lifted += text[start.lowerBound..<end.upperBound]
        }
        return lifted
    }

    private static func theRealQuestion() throws -> String {
        return try functionsOfDeploy(["name_the_question", "assert_can_ask", "ask_for_the_plan_credential"])
    }

    private var courseDirectory: URL {
        return folder.appendingPathComponent("courses/SNC2D", isDirectory: true)
    }

    private func save(lastName json: String) throws {
        let secrets: URL = folder.appendingPathComponent("courses/.internal", isDirectory: true)
        try FileManager.default.createDirectory(at: secrets, withIntermediateDirectories: true)
        try Data(json.utf8).write(to: secrets.appendingPathComponent("profile.json"))
    }

    private func write(marker json: String, year: Int) throws {
        let markerURL: URL = PlanSharing.markerURL(courseDirectory: courseDirectory, year: year)
        try FileManager.default.createDirectory(
            at: markerURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        try Data(json.utf8).write(to: markerURL)
    }

    /// A share, or other work, begun over a launcher that is `script`.
    private func start(_ choice: PlanSharing.Choice, launcher script: String) throws -> PlanShareRunner {
        let launcher: URL = folder.appendingPathComponent("deploy.sh")
        try Data(("#!/bin/bash\n" + script).utf8).write(to: launcher)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: launcher.path)
        try FileManager.default.createDirectory(at: courseDirectory, withIntermediateDirectories: true)
        let settings: URL = courseDirectory.appendingPathComponent("course_config.json")
        try Data(#"{"course_code": "SNC2D"}"#.utf8).write(to: settings)
        let course: Course = Course(
            code: "SNC2D", directoryURL: courseDirectory, configuration: try CourseConfiguration(contentsOf: settings)
        )
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunners.append(planRunner)
        planRunner.start(
            course: course, folder: folder, choice: choice, includeAnswerKeys: false, year: 2026, cloudflareAccountID: ""
        )
        return planRunner
    }

    private func answers() -> String {
        return (try? String(contentsOf: folder.appendingPathComponent("answers.txt"), encoding: .utf8)) ?? ""
    }

    private func waitFor(
        _ what: String, line: UInt = #line, until condition: @escaping @MainActor () -> Bool
    ) async throws {
        let end: Date = Date().addingTimeInterval(20)
        while Date() < end {
            if condition() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: \(what)", line: line)
    }

    /// Waits for a launcher to end, and never for ever: one still waiting for
    /// an answer after twenty seconds fails the test and is ended. False then.
    @discardableResult
    private func waitUntilItEnds(_ runner: ScriptRunner, _ what: String, line: UInt = #line) async -> Bool {
        let limit: Date = Date().addingTimeInterval(20)
        while runner.isRunning {
            if Date() > limit {
                XCTFail("\(what): the launcher still waits, at: \(runner.transcript.currentLine)", line: line)
                await stop(runner)
                return false
            }
            try? await Task.sleep(for: .milliseconds(10))
        }
        return true
    }

    /// Ends a launcher that waits for an answer: nothing in it holds off an end.
    private func stop(_ runner: ScriptRunner) async {
        runner.stopByUser()
        let limit: Date = Date().addingTimeInterval(20)
        while runner.isRunning {
            if Date() > limit {
                XCTFail("the launcher did not end when it was stopped, at: \(runner.transcript.currentLine)")
                return
            }
            try? await Task.sleep(for: .milliseconds(10))
        }
    }

    private func end(_ planRunner: PlanShareRunner, line: UInt = #line) async {
        await waitUntilItEnds(planRunner.runner, "the run", line: line)
        planRunner.finished()
    }

    // MARK: - Tests: the words and the rules

    func testTheWordsAreTheContracts() throws {
        let share: [String: Any] = try PlanSharingTests.share()
        let credential: [String: Any] = try XCTUnwrap(share["usernameAndPassword"] as? [String: Any])
        XCTAssertEqual(try XCTUnwrap(credential["words"] as? [String: String]), [
            "heading": PlanShareAnswersWording.heading,
            "explanation": PlanShareAnswersWording.explanation,
            "usernameLabel": PlanShareAnswersWording.usernameLabel,
            "usernameNote": PlanShareAnswersWording.usernameNote,
            "passwordLabel": PlanShareAnswersWording.passwordLabel,
            "passwordNote": PlanShareAnswersWording.passwordNote,
            "cancelButton": PlanShareAnswersWording.cancelButton,
            "continueButton": PlanShareAnswersWording.continueButton,
        ])
        let lastName: [String: Any] = try XCTUnwrap(share["lastNameStep"] as? [String: Any])
        XCTAssertEqual(try XCTUnwrap(lastName["words"] as? [String: String]), [
            "heading": PlanShareAnswersWording.lastNameHeading,
            "explanation": PlanShareAnswersWording.lastNameExplanation,
            "lastNameLabel": PlanShareAnswersWording.lastNameLabel,
            "lastNameNote": PlanShareAnswersWording.lastNameNote,
            "cancelButton": PlanShareAnswersWording.cancelButton,
            "continueButton": PlanShareAnswersWording.continueButton,
        ])
    }

    func testAUsernameIsJudgedAsTheContractsPatternSays() throws {
        let credential: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["credential"] as? [String: Any])
        let pattern: String = try XCTUnwrap(credential["usernamePattern"] as? String)
        let typed: [String] = [
            "", "a", "science-dept", "Sci.Dept_9", "two words", "école", "a:b", "sci\u{2028}ence",
            String(repeating: "a", count: 32), String(repeating: "a", count: 33),
        ]
        for username in typed {
            let fits: Bool = username.range(of: pattern, options: .regularExpression) != nil
            XCTAssertEqual(PlanUsernameCheck.canBeUsed(username), fits, username)
        }
        XCTAssertTrue(PlanUsernameCheck.canBeUsed(" science "))
        XCTAssertEqual(PlanUsernameCheck.answerToSend(" science "), "science")
    }

    /// Continue waits for both.
    func testContinueWaitsForAUsernameAndAPasswordThatCanBeUsed() {
        let planRunner: PlanShareRunner = PlanShareRunner()
        let cases: [(username: String, password: String, canContinue: Bool)] = [
            ("", "", false), ("science", "", false), ("", "exactly8", false),
            ("science", "seven77", false), ("two words", "exactly8", false),
            ("science", "motdepassé", false), ("science", "exactly8", true),
        ]
        for each in cases {
            planRunner.typedUsername = each.username
            planRunner.typedPassword = each.password
            XCTAssertEqual(planRunner.theUsernameAndPasswordCanBeUsed, each.canContinue, "\(each)")
        }
    }

    // MARK: - Tests: when the last name is asked for

    func testTheLastNameIsAskedForOnlyWhenTheShareWillNeedIt() throws {
        func asks(_ choice: PlanSharing.Choice) -> Bool {
            return PlanSharing.asksForTheLastName(
                choice: choice, courseDirectory: courseDirectory, year: 2026, workingFolder: folder
            )
        }
        for choice in PlanSharing.Choice.allCases {
            XCTAssertEqual(asks(choice), CourseActivity.PlanWork.of(choice) == .sharing, choice.rawValue)
        }
        // Another year's project is not this year's, and choices alone name none.
        try write(marker: #"{"name": "x", "address": "https://x.pages.dev/"}"#, year: 2025)
        try write(marker: #"{"documents": {"u/Quiz.pdf": "shared"}}"#, year: 2026)
        XCTAssertTrue(asks(.shareOpen))
        // Named, though the share never got an address.
        try write(marker: #"{"name": "x", "subdomain": "x.pages.dev"}"#, year: 2026)
        XCTAssertFalse(asks(.shareOpen), "the marker names the project")
        try FileManager.default.removeItem(at: PlanSharing.markerURL(courseDirectory: courseDirectory, year: 2026))
        try save(lastName: #"{"teacher_last_name": "123"}"#)
        XCTAssertTrue(asks(.shareOpen), "no letter is left of it")
        try save(lastName: #"{"teacher_last_name": "quillfeather"}"#)
        XCTAssertFalse(asks(.shareOpen), "one is saved")
    }

    // MARK: - Tests: the last name

    private let asksForTheLastName: String = """
        echo ran >> answers.txt
        echo 'PLANTOIR_QUESTION: teacherSurname {}'
        read -rp "First time setup... what is your last name? (letters only): " name
        printf '<%s>\\n' "$name" >> answers.txt
        exit 1

        """

    func testNothingStartsUntilTheLastNameIsGiven() async throws {
        let planRunner: PlanShareRunner = try start(.shareOpen, launcher: asksForTheLastName)
        XCTAssertEqual(planRunner.step, .lastName)
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertFalse(planRunner.runner.isRunning)
        XCTAssertTrue(PlanShareRunner.sharesUnderWay.isEmpty, "the course is held before anything starts")
        planRunner.typedLastName = "123"
        planRunner.goOnFromTheLastName()
        XCTAssertEqual(planRunner.step, .lastName, "no letter is left of it")

        planRunner.typedLastName = " Côté-Quillfeather "
        planRunner.goOnFromTheLastName()
        XCTAssertTrue(planRunner.runner.isRunning, planRunner.runner.launchProblem ?? "")
        await end(planRunner)
        XCTAssertEqual(answers(), "ran\n<Côté-Quillfeather>\n")

        // Try Again asks nothing a second time.
        planRunner.tryAgain()
        XCTAssertNotEqual(planRunner.step, .lastName)
        await end(planRunner)
        XCTAssertEqual(answers(), "ran\n<Côté-Quillfeather>\nran\n<Côté-Quillfeather>\n")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.contains("Quillfeather"), trail)
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: folder.appendingPathComponent("courses/.internal/profile.json").path
        ), "the script saves it, never the app")
    }

    func testCancelAtTheLastNameStartsNothing() async throws {
        let planRunner: PlanShareRunner = try start(.shareOpen, launcher: asksForTheLastName)
        planRunner.typedLastName = "Quillfeather"
        planRunner.cancelAtTheLastName()
        XCTAssertFalse(planRunner.isShowingSheet)
        XCTAssertFalse(planRunner.runner.isRunning)
        XCTAssertEqual(planRunner.outcome, .nothingToTell)
        XCTAssertEqual(planRunner.typedLastName, "")
        XCTAssertEqual(answers(), "")
        XCTAssertFalse(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"))
    }

    /// A Change Password makes no project.
    func testAChangePasswordAsksForNoLastName() async throws {
        let planRunner: PlanShareRunner = try start(.changePassword, launcher: "exit 1\n")
        XCTAssertNotEqual(planRunner.step, .lastName)
        XCTAssertTrue(planRunner.runner.isRunning)
        await end(planRunner)
    }

    // MARK: - Tests: the username and password

    /// The real question of deploy.sh, each time from the start: both answers
    /// arrive exactly as typed, the password step never comes on its own, and
    /// neither is ever in what the teacher can read.
    func testBothGoToTheRealLauncherAndNeitherIsEverShown() async throws {
        try save(lastName: #"{"teacher_last_name": "quillfeather"}"#)
        let script: String = try PlanShareAnswersTests.theRealQuestion() + asksForTheCredential
        for choice in [PlanSharing.Choice.shareProtected, .changePassword] {
            let planRunner: PlanShareRunner = try start(choice, launcher: script)
            try await waitFor("the step") { planRunner.step == .usernameAndPassword }
            planRunner.typedUsername = "science"
            planRunner.typedPassword = password
            planRunner.sendTheUsernameAndPassword()
            XCTAssertEqual(planRunner.typedPassword, "", "let go of as it is handed on")
            var steps: [PlanShareSheetStep] = []
            let limit: Date = Date().addingTimeInterval(20)
            while planRunner.runner.isRunning && Date() < limit {
                if steps.last != planRunner.step {
                    steps.append(planRunner.step)
                }
                if planRunner.step.isAQuestionOfTheLauncher {
                    break
                }
                try await Task.sleep(for: .milliseconds(5))
            }
            if planRunner.runner.isRunning {
                XCTFail("the launcher still waits for the password, at the step \(planRunner.step)")
                await stop(planRunner.runner)
                planRunner.finished()
                return
            }
            XCTAssertEqual(steps, [.working], "something else was asked")
            XCTAssertEqual(planRunner.runner.lastExitCode, 0)
            XCTAssertFalse(planRunner.runner.holdsAnAnswer(toQuestionNamed: NamedQuestion.unitPlanPassword))
            let shown: String = planRunner.runner.transcript.recentText(maximumCharacters: 8000)
            XCTAssertTrue(shown.contains("ASKED"), shown)
            XCTAssertFalse(shown.contains("quiet river"), shown)
            XCTAssertFalse(shown.contains("science"), shown)
            await end(planRunner)
        }
        XCTAssertEqual(answers(), "<science:\(password)>\n<science:\(password)>\n")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.contains("quiet river"), trail)
        // Windows writes the same line.
        XCTAssertEqual(trail.components(separatedBy: "asked for the Username and Password").count - 1, 2, "one line for each step: \(trail)")
        XCTAssertEqual(trail.components(separatedBy: "asked for the ").count - 1, 2, trail)
    }

    /// Many times over with nothing in between: an answer typed the moment
    /// its question is asked never reaches the console.
    func testAPasswordTypedAtOnceNeverReachesTheConsole() async throws {
        // Echo is already off as each question is named: a password typed any
        // time after that cannot show, however quick or slow the app is.
        let notesTheEcho: String = """
            eval "$(declare -f name_the_question | sed '1s/name_the_question/say_its_name/')"
            name_the_question() {
              case "$(stty -a)" in *" -echo "*) echo "off $1" ;; *) echo "on $1" ;; esac >> echo.txt
              say_its_name "$@"
            }

            """
        let script: String = try PlanShareAnswersTests.theRealQuestion() + notesTheEcho + asksForTheCredential
        try Data(("#!/bin/bash\n" + script).utf8).write(to: folder.appendingPathComponent("deploy.sh"))
        for run in 1...40 {
            let runner: ScriptRunner = ScriptRunner()
            runner.reportStore = ActivityTrail.store
            runner.holdAnswer("science", toQuestionNamed: NamedQuestion.unitPlanUsername)
            runner.holdAnswer(password, toQuestionNamed: NamedQuestion.unitPlanPassword)
            runner.run(scriptNamed: "deploy.sh", arguments: ["SNC2D"], workingDirectory: folder)
            if !(await waitUntilItEnds(runner, "run \(run)")) {
                return
            }
            XCTAssertEqual(runner.lastExitCode, 0, "run \(run)")
            let shown: String = runner.transcript.recentText(maximumCharacters: 8000)
            XCTAssertFalse(shown.contains("quiet river"), "run \(run): \(shown)")
        }
        XCTAssertEqual(answers(), String(repeating: "<science:\(password)>\n", count: 40))
        let echo: String = try String(contentsOf: folder.appendingPathComponent("echo.txt"), encoding: .utf8)
        XCTAssertEqual(echo, String(repeating: "off unitPlanUsername\noff unitPlanPassword\n", count: 40))
    }

    /// Python's own password prompt throws away anything typed before its
    /// words: an answer already given still reaches it, and is not shown.
    func testAnAnswerAlreadyGivenReachesPythonsPasswordPrompt() async throws {
        let python: String = "/usr/bin/python3"
        try XCTSkipUnless(FileManager.default.isExecutableFile(atPath: python), "no python3 on this Mac")
        try Data("""
            import getpass, time
            print('PLANTOIR_QUESTION: unitPlanPassword {}', flush=True)
            # Slow to ask, so an answer typed at the line is there to lose.
            time.sleep(0.3)
            given = getpass.getpass('Choose a password for these unit plans: ')
            open('answers.txt', 'a').write('<' + given + '>\\n')
            """.utf8).write(to: folder.appendingPathComponent("ask.py"))
        try Data("#!/bin/bash\nexec \(python) ask.py\n".utf8).write(to: folder.appendingPathComponent("deploy.sh"))
        for run in 1...10 {
            let runner: ScriptRunner = ScriptRunner()
            runner.reportStore = ActivityTrail.store
            runner.holdAnswer(password, toQuestionNamed: NamedQuestion.unitPlanPassword)
            runner.run(scriptNamed: "deploy.sh", arguments: ["SNC2D"], workingDirectory: folder)
            if !(await waitUntilItEnds(runner, "run \(run)")) {
                return
            }
            XCTAssertEqual(runner.lastExitCode, 0, "run \(run)")
            let shown: String = runner.transcript.recentText(maximumCharacters: 8000)
            XCTAssertFalse(shown.contains("quiet river"), "run \(run): \(shown)")
        }
        XCTAssertEqual(answers(), String(repeating: "<\(password)>\n", count: 10))
    }

    /// Cancel on the step ends the share, sends nothing and keeps nothing.
    func testCancelLetsGoOfThePassword() async throws {
        try save(lastName: #"{"teacher_last_name": "quillfeather"}"#)
        let script: String = try PlanShareAnswersTests.theRealQuestion() + asksForTheCredential
        let planRunner: PlanShareRunner = try start(.shareProtected, launcher: script)
        try await waitFor("the step") { planRunner.step == .usernameAndPassword }
        planRunner.typedUsername = "science"
        planRunner.typedPassword = password
        planRunner.runner.holdAnswer(password, toQuestionNamed: NamedQuestion.unitPlanPassword)
        planRunner.cancelAtAQuestion()
        XCTAssertEqual(planRunner.typedPassword, "")
        XCTAssertEqual(planRunner.typedUsername, "")
        XCTAssertFalse(planRunner.runner.holdsAnAnswer(toQuestionNamed: NamedQuestion.unitPlanPassword))
        XCTAssertFalse(planRunner.isShowingSheet)
        await end(planRunner)
        XCTAssertEqual(answers(), "")
    }

    /// A run that ended before it asked for the password keeps none.
    func testARunThatEndsLetsGoOfThePassword() async throws {
        let planRunner: PlanShareRunner = try start(.changePassword, launcher: """
            echo 'PLANTOIR_QUESTION: unitPlanUsername {"course": "SNC2D"}'
            IFS= read -rsp "Choose a username for these unit plans: " username; echo
            exit 1
            """)
        try await waitFor("the step") { planRunner.step == .usernameAndPassword }
        planRunner.typedUsername = "science"
        planRunner.typedPassword = password
        planRunner.sendTheUsernameAndPassword()
        await end(planRunner)
        XCTAssertFalse(planRunner.runner.holdsAnAnswer(toQuestionNamed: NamedQuestion.unitPlanPassword))

        // Try Again shows the username as it was, and an empty password.
        planRunner.tryAgain()
        try await waitFor("the step again") { planRunner.step == .usernameAndPassword }
        XCTAssertEqual(planRunner.typedUsername, "science")
        XCTAssertEqual(planRunner.typedPassword, "")
        planRunner.cancelAtAQuestion()
        XCTAssertEqual(planRunner.typedUsername, "", "the sheet has closed")
        await end(planRunner)
    }

    /// Asked for again, the step opens again: an answer is typed once.
    func testAPasswordAskedForAgainOpensTheStepAgain() async throws {
        let planRunner: PlanShareRunner = try start(.changePassword, launcher: """
            echo 'PLANTOIR_QUESTION: unitPlanUsername {"course": "SNC2D"}'
            IFS= read -rsp "Choose a username for these unit plans: " username; echo
            for again in 1 2; do
              echo 'PLANTOIR_QUESTION: unitPlanPassword {"course": "SNC2D"}'
              IFS= read -rsp "Choose a password for these unit plans: " password; echo
              printf '<%s>\\n' "$password" >> answers.txt
            done
            exit 1
            """)
        try await waitFor("the step") { planRunner.step == .usernameAndPassword }
        planRunner.typedUsername = "science"
        planRunner.typedPassword = password
        planRunner.sendTheUsernameAndPassword()
        try await waitFor("the step again") { planRunner.step == .usernameAndPassword }
        XCTAssertTrue(planRunner.asksForThePasswordAlone)
        XCTAssertEqual(planRunner.typedUsername, "science")
        planRunner.typedPassword = "another river"
        planRunner.sendTheUsernameAndPassword()
        await end(planRunner)
        XCTAssertEqual(answers(), "<\(password)>\n<another river>\n")
    }
}
