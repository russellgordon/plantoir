import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// No box ever asks a teacher to answer a script (#1019): a question the
/// script names opens the sheet made for it, and one with no sheet ends the
/// task. Stand-ins for the launchers run on a real pseudo-terminal.
@MainActor
final class NoInputBoxTests: XCTestCase {

    // MARK: - Stored properties

    var folder: URL = URL(fileURLWithPath: "/")
    var previousTrail: ProblemReportStore = ActivityTrail.store
    var runners: [ScriptRunner] = []
    var screens: [ScreenUnderTest] = []

    // MARK: - Functions

    override func setUp() async throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-no-input-box-\(UUID().uuidString)", isDirectory: true)
        let trailFolder: URL = folder.appendingPathComponent("trail")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
    }

    override func tearDown() async throws {
        for screen in screens {
            screen.close()
        }
        for runner in runners where runner.isRunning {
            runner.terminate()
            try? await waitFor("a stand-in to end") { !runner.isRunning }
        }
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: folder)
    }

    /// Runs a stand-in for one of the launchers.
    func run(_ script: String, named name: String = "deploy.sh", arguments: [String] = ["ICS3U", "2"]) throws -> ScriptRunner {
        try Data(("#!/bin/bash\n" + script + "\n").utf8).write(to: folder.appendingPathComponent(name))
        let runner: ScriptRunner = ScriptRunner()
        runner.reportStore = ActivityTrail.store
        runners.append(runner)
        runner.run(scriptNamed: name, arguments: arguments, workingDirectory: folder)
        XCTAssertNil(runner.launchProblem)
        return runner
    }

    /// Waits twenty seconds at most, and fails in words.
    func waitFor(_ what: String, line: UInt = #line, until condition: @escaping @MainActor () -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(20)
        while Date() < end {
            if condition() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: \(what)", line: line)
        throw CancellationError()
    }

    func deployPanel(_ runner: ScriptRunner) -> TaskProgressView {
        return TaskProgressView(
            runner: runner, title: "Deploying ICS3U Section 2", stopQuestion: .deploy,
            taskForBuilderTrouble: .deploy(course: "ICS3U", section: 2)
        )
    }

    func previewPanel(_ runner: ScriptRunner) -> TaskProgressView {
        return TaskProgressView(
            runner: runner, title: "Previewing ICS3U Section 2", taskForBuilderTrouble: .preview(course: "ICS3U")
        )
    }

    func show(_ panel: TaskProgressView) -> ScreenUnderTest {
        let screen: ScreenUnderTest = ScreenUnderTest(showing: panel)
        screens.append(screen)
        return screen
    }

    func drawn(on screen: ScreenUnderTest) -> String {
        return AccessibilityTree(ofWindowTitled: screen.window.title).described()
    }

    static func rules() throws -> [String: Any] {
        let file: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/app-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(rules["scriptQuestions"] as? [String: Any])
    }

    // MARK: - Tests: nothing is guessed

    /// A status line that ends in a colon and then goes quiet raises nothing,
    /// for longer than the old guess waited.
    func testAStatusLineEndingInAColonRaisesNothing() async throws {
        let runner: ScriptRunner = try run("""
            printf 'Paste Netlify token:'
            read -t 5 -r answer
            exit 0
            """)
        try await waitFor("the line") { runner.transcript.currentLine.hasSuffix("token:") }
        // The silence is what is tested: the guess came after three seconds.
        let end: Date = Date().addingTimeInterval(4)
        while Date() < end {
            XCTAssertFalse(runner.isAwaitingInput)
            XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .none)
            if runner.isAwaitingInput {
                return
            }
            try await Task.sleep(for: .milliseconds(100))
        }
        XCTAssertTrue(runner.isRunning, "the task was ended for a line that asks nothing")
        try await waitFor("the end") { !runner.isRunning }
        XCTAssertFalse(runner.stoppedAtAQuestionWithNoSheet)
    }

    /// The box is nowhere in the app, nor the guess that raised it.
    func testTheBoxAndTheGuessAreNowhereInTheApp() throws {
        let app: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        let files: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(at: app, includingPropertiesForKeys: nil)
        )
        var read: Int = 0
        for case let file as URL in files where file.pathExtension == "swift" {
            let source: String = try String(contentsOf: file, encoding: .utf8)
            read += 1
            for gone in ["Input required", "looksLikeQuestion", "type your answer here"] {
                XCTAssertFalse(source.contains(gone), "\(file.lastPathComponent) has \(gone)")
            }
        }
        XCTAssertGreaterThan(read, 100)
    }

    // MARK: - Tests: the sheet a name opens

    /// Every question of the contract is answered where the contract says.
    func testEveryQuestionIsAnsweredWhereTheContractSays() throws {
        let questions: [[String: Any]] = try XCTUnwrap(try NoInputBoxTests.rules()["questions"] as? [[String: Any]])
        XCTAssertGreaterThan(questions.count, 10)
        for row in questions {
            let name: String = try XCTUnwrap(row["id"] as? String)
            let answeredBy: String = try XCTUnwrap(row["answeredBy"] as? String)
            let question: NamedQuestion = NamedQuestion(name: name, facts: [:])
            switch answeredBy {
            case "nobody":
                XCTAssertEqual(question.answeredIn, .nothing, name)
            case "settings":
                XCTAssertEqual(question.answeredIn, .settings, name)
            default:
                if name == NamedQuestion.teacherSurname {
                    // Asked before a run starts, never during one.
                    XCTAssertEqual(question.answeredIn, .nothing, name)
                } else {
                    XCTAssertNotEqual(question.answeredIn, .nothing, name)
                    XCTAssertNotEqual(question.answeredIn, .settings, name)
                }
            }
            XCTAssertEqual(CredentialRequest.asked(by: question) != nil, question.answeredIn == .credentialSheet, name)
        }
    }

    /// By its name, whatever its words, and at once.
    func testATokenOpensItsSheetWhateverItsWords() async throws {
        let runner: ScriptRunner = try run("""
            echo 'PLANTOIR_QUESTION: netlifyToken {}'
            printf 'Something else entirely> '
            IFS= read -r answer; printf '%s' "$answer" > answer.txt
            exit 0
            """)
        let screen: ScreenUnderTest = show(deployPanel(runner))
        try await waitFor("the sheet") { screen.window.attachedSheet != nil }
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .credential)
        XCTAssertEqual(runner.pendingCredentialRequest, CredentialRequest.netlifyToken)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertEqual(trail.components(separatedBy: "asked for the Netlify token").count, 2, trail)
        runner.send(line: "a-token")
        try await waitFor("the end") { !runner.isRunning }
        XCTAssertEqual(runner.lastExitCode, 0)
        XCTAssertEqual(try String(contentsOf: folder.appendingPathComponent("answer.txt"), encoding: .utf8), "a-token")
        try await waitFor("the sheet closes") { screen.window.attachedSheet == nil }
    }

    /// One question straight after another: the second has its own sheet.
    func testAQuestionStraightAfterAnotherOpensItsOwnSheet() async throws {
        let runner: ScriptRunner = try run("""
            echo 'PLANTOIR_QUESTION: githubToken {}'
            printf 'Paste GitHub token: '; IFS= read -r answer
            echo 'PLANTOIR_QUESTION: repositoryNameConflict {"taken": "a", "suggested": "a-2"}'
            printf 'Another name: '; IFS= read -r answer
            exit 0
            """)
        let screen: ScreenUnderTest = show(deployPanel(runner))
        try await waitFor("the token's sheet") { self.drawn(on: screen).contains(CredentialRequest.githubToken.title) }
        runner.send(line: "a-token")
        let taken: CredentialRequest = CredentialRequest.repositoryNameConflict
        try await waitFor("the name's sheet") { self.drawn(on: screen).contains(taken.explanation) }
        runner.send(line: "a-2")
        try await waitFor("the end") { !runner.isRunning }
    }

    // MARK: - Tests: a question with no sheet

    /// A question nobody can answer ends the task, whatever asks it.
    func testAQuestionWithNoSheetEndsTheTask() async throws {
        for name in ["somethingNew", "teacherSurname", "courseCodeZero"] {
            let runner: ScriptRunner = try run("""
                echo 'PLANTOIR_QUESTION: \(name) {}'
                printf 'What now? '
                IFS= read -r answer
                exit 0
                """)
            try await waitFor("\(name) to end the task") { !runner.isRunning }
            XCTAssertTrue(runner.stoppedAtAQuestionWithNoSheet, name)
            XCTAssertNotEqual(runner.lastExitCode, 0, name)
            XCTAssertFalse(runner.wasStoppedByUser, name)
            XCTAssertFalse(runner.wasCancelled, name)
            XCTAssertFalse(runner.isAwaitingInput, name)
        }
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("stopped at a question nobody was there to answer"), trail)
    }

    /// The words are the contract's.
    func testTheWordsAreTheContracts() throws {
        let contract: [String: Any] = try XCTUnwrap(try NoInputBoxTests.rules()["deployWithNoSheet"] as? [String: Any])
        XCTAssertEqual(DeployWithNoSheetWording.title, contract["title"] as? String)
        XCTAssertEqual(DeployWithNoSheetWording.says, contract["says"] as? [String])
        // Ruling 340, 9a: the one form.
        XCTAssertEqual(
            DeployWithNoSheetWording.says.last,
            "Choose Deploy again. If it happens again, choose Report a Problem… from the Help menu."
        )
    }

    /// A deploy says so in its panel, with the details closed.
    func testADeployStoppedAtAQuestionSaysSo() async throws {
        let runner: ScriptRunner = try run("""
            echo 'PLANTOIR_QUESTION: somethingNew {}'
            printf 'What now? '
            IFS= read -r answer
            exit 0
            """)
        let screen: ScreenUnderTest = show(deployPanel(runner))
        try await waitFor("the words") {
            self.drawn(on: screen).contains(DeployWithNoSheetWording.says[2])
        }
        let shown: String = drawn(on: screen)
        XCTAssertTrue(shown.contains(DeployWithNoSheetWording.title), shown)
        for paragraph in DeployWithNoSheetWording.says {
            XCTAssertTrue(shown.contains(paragraph), paragraph)
        }
        XCTAssertTrue(shown.contains("Show Details"), "the details are open:\n\(shown)")
        XCTAssertFalse(shown.contains("consoleText"), "the details are open:\n\(shown)")
        XCTAssertNil(screen.window.attachedSheet)
    }

    /// A preview ends as any failed preview does.
    func testAPreviewStoppedAtAQuestionEndsAsAnyFailedTask() async throws {
        let runner: ScriptRunner = try run("""
            for _ in {1..200}; do [ -e shown ] && break; sleep 0.1; done
            echo 'PLANTOIR_QUESTION: courseCodeZero {"course": "ICS30", "suggested": "ICS3O"}'
            exit 3
            """, named: "preview.sh")
        let screen: ScreenUnderTest = show(previewPanel(runner))
        // The panel opens its details when the run ends in front of it, so the
        // stand-in ends only once the panel is drawn.
        try await waitFor("the panel") { self.drawn(on: screen).contains("Show Details") }
        try Data().write(to: folder.appendingPathComponent("shown"))
        try await waitFor("the end") { !runner.isRunning }
        try await waitFor("the details") { self.drawn(on: screen).contains("consoleText") }
        let shown: String = drawn(on: screen)
        XCTAssertTrue(shown.contains("Something went wrong"), shown)
        XCTAssertFalse(shown.contains(DeployWithNoSheetWording.says[0]), shown)
    }

    /// With nobody there the script refuses by itself, and says why: nothing
    /// is stopped here, and no sheet opens.
    func testARunNobodyIsWatchingRefusesByItself() async throws {
        let runner: ScriptRunner = try run("""
            echo 'PLANTOIR_QUESTION: netlifyToken {}'
            sleep 0.5
            echo 'the refusal'
            exit 3
            """, arguments: ["ICS3U", "2", "--non-interactive"])
        try await waitFor("the end") {
            XCTAssertFalse(runner.isAwaitingInput)
            return !runner.isRunning
        }
        XCTAssertEqual(runner.lastExitCode, 3)
        XCTAssertFalse(runner.stoppedAtAQuestionWithNoSheet)
        XCTAssertTrue(runner.transcript.displayText.contains("the refusal"))
    }

    /// New Course answers its own script: naming those questions stops nothing.
    func testAQuestionOfTheNewCourseIsLeftToIt() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput("PLANTOIR_QUESTION: newCourseSettings {\"asks\": \"Course name\"}\r\nCourse name: ")
        XCTAssertFalse(runner.stoppedAtAQuestionWithNoSheet)
        XCTAssertFalse(runner.isAwaitingInput)
    }

    // MARK: - Tests: the share

    /// A share stopped so ends in the words of any share that failed with no
    /// known cause (ruling 269.5).
    func testAShareStoppedAtAQuestionEndsAsAnyFailedShare() async throws {
        let runner: ScriptRunner = try run("""
            echo 'PLANTOIR_QUESTION: somethingNew {}'
            printf 'What now? '
            IFS= read -r answer
            exit 0
            """)
        try await waitFor("the end") { !runner.isRunning }
        XCTAssertEqual(
            PlanShareOutcome.failure(
                choice: .shareOpen, wasShared: false, output: runner.transcript.recentText(maximumCharacters: 8000)
            ),
            .failed(says: PlanSharingWording.notShared, why: nil)
        )
    }
}
