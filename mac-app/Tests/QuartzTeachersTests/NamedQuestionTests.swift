import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// A question is known by its name (#1019). A stand-in for the launcher runs
/// on a real pseudo-terminal, names each question as the scripts do, asks it,
/// and writes down what it was answered.
@MainActor
final class NamedQuestionTests: XCTestCase {

    // MARK: - Stored properties

    var folder: URL = URL(fileURLWithPath: "/")
    var previousTrail: ProblemReportStore = ActivityTrail.store
    var runners: [ScriptRunner] = []
    var screens: [ScreenUnderTest] = []

    static let siteNameLine: String = #"PLANTOIR_QUESTION: siteName {"suggested": "ics3u-s2-2026-quillfeather"}"#
    static let takenLine: String = #"PLANTOIR_QUESTION: siteNameConflict {"taken": "ics3u-s2", "suggested": "ics3u-s2-01"}"#
    static let takenAgainLine: String = #"PLANTOIR_QUESTION: siteNameConflict {"taken": "maple", "suggested": "ics3u-s2-02"}"#
    static let takenOnGitHubLine: String = #"PLANTOIR_QUESTION: repositoryNameConflict {"taken": "ics3u-s2", "suggested": "ics3u-s2-2"}"#

    // MARK: - Functions

    override func setUp() async throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-named-question-\(UUID().uuidString)", isDirectory: true)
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
            runner.stopByUser()
            await runner.waitUntilFinished()
        }
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: folder)
    }

    /// Starts a stand-in that names and asks each question in turn.
    func run(asking questions: [(line: String, words: String)], holding held: [String: String] = [:]) throws -> ScriptRunner {
        var script: String = "#!/bin/bash\n"
        for question in questions {
            script += "echo '\(question.line)'\nprintf '%s' \"\(question.words)\"\n"
            script += "IFS= read -r answer\nprintf '<%s>\\n' \"$answer\" >> answers.txt\n"
            script += "[ \"$answer\" = q ] && exit 1\n"
        }
        script += "exit 0\n"
        try script.write(to: folder.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        let runner: ScriptRunner = ScriptRunner()
        runner.reportStore = ProblemReportStore(folderURL: folder.appendingPathComponent("trail"))
        for (name, answer) in held {
            runner.holdAnswer(answer, toQuestionNamed: name)
        }
        runners.append(runner)
        runner.run(scriptNamed: "deploy.sh", arguments: ["ICS3U", "2"], workingDirectory: folder)
        XCTAssertNil(runner.launchProblem)
        return runner
    }

    /// What the stand-in was answered, one to a line.
    func answers() -> [String] {
        let written: String = (try? String(contentsOf: folder.appendingPathComponent("answers.txt"), encoding: .utf8)) ?? ""
        var lines: [String] = []
        for line in written.split(separator: "\n") {
            lines.append(String(line))
        }
        return lines
    }

    func waitFor(_ what: String, line: UInt = #line, until condition: @escaping @MainActor () -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(20)
        while Date() < end {
            if condition() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: \(what)", line: line)
    }

    func panel(_ runner: ScriptRunner) -> TaskProgressView {
        return TaskProgressView(
            runner: runner, title: "Deploying ICS3U Section 2", stopQuestion: .deploy,
            taskForBuilderTrouble: .deploy(course: "ICS3U", section: 2)
        )
    }

    // MARK: - Tests: reading the line

    func testALineIsReadWithItsFacts() throws {
        let question: NamedQuestion = try XCTUnwrap(NamedQuestion.reading(NamedQuestionTests.takenLine + "\r"))
        XCTAssertEqual(question.name, "siteNameConflict")
        XCTAssertEqual(question.facts, ["taken": "ics3u-s2", "suggested": "ics3u-s2-01"])
        XCTAssertEqual(NamedQuestion.reading("PLANTOIR_QUESTION: teacherSurname {}")?.name, "teacherSurname")
        XCTAssertNil(NamedQuestion.reading("Enter Netlify site name [ics3u-s2]: "))
    }

    /// A line cut across two readings is still one line.
    func testALineCutInTwoIsRead() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput("PLANTOIR_QUESTION: siteName {\"sugg")
        XCTAssertNil(runner.websiteAddressQuestion)
        runner.receiveOutput("ested\": \"ics3u-s2\"}\r\n")
        XCTAssertEqual(runner.websiteAddressQuestion?.facts["suggested"], "ics3u-s2")
    }

    // MARK: - Tests: the sheet a name opens

    /// By its name, whatever its words, and with no quiet spell first.
    func testATakenAddressOpensItsSheetWhateverItsWords() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(NamedQuestionTests.takenLine + "\r\nPick something else")
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .websiteAddress)
        XCTAssertEqual(runner.websiteAddressQuestion?.facts["taken"], "ics3u-s2")
        XCTAssertTrue(runner.isAwaitingInput)
        runner.receiveOutput(" [ics3u-s2-01]: ")
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .websiteAddress, "the words do not put it away")
    }

    /// Any other question keeps the way it is asked today.
    func testAnotherQuestionDoesNotOpenTheAddressSheet() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput(NamedQuestionTests.takenOnGitHubLine + "\r\nChoose a different GitHub repository name: ")
        XCTAssertNil(runner.websiteAddressQuestion)
        XCTAssertEqual(runner.pendingNamedQuestion?.name, "repositoryNameConflict")
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .none)
    }

    /// The address sent is the one shown, and a second that is taken too
    /// opens the sheet again with its own facts.
    func testASecondTakenAddressShowsItsOwnFacts() async throws {
        let runner: ScriptRunner = try run(asking: [
            (NamedQuestionTests.takenLine, "Another? "), (NamedQuestionTests.takenAgainLine, "Another? "),
        ])
        try await waitFor("the first sheet") { runner.websiteAddressQuestion != nil }
        let first: NamedQuestion = try XCTUnwrap(runner.websiteAddressQuestion)
        runner.send(line: "maple")
        XCTAssertNil(runner.websiteAddressQuestion, "an answer closes the sheet")
        try await waitFor("the second sheet") { runner.websiteAddressQuestion != nil }
        let second: NamedQuestion = try XCTUnwrap(runner.websiteAddressQuestion)
        XCTAssertNotEqual(first.id, second.id)
        let sheet: WebsiteAddressQuestionSheet = WebsiteAddressQuestionSheet(
            question: second, course: "ICS3U", section: "2", onUse: { (_: String) in }, onStop: {}
        )
        XCTAssertEqual(sheet.explanation, WebsiteAddressWording.takenExplanation(address: "maple"))
        XCTAssertEqual(sheet.address, "ics3u-s2-02")
        runner.send(line: "oak")
        let finished: Bool = await runner.waitUntilFinished()
        XCTAssertTrue(finished)
        XCTAssertEqual(answers(), ["<maple>", "<oak>"])
        XCTAssertNil(runner.websiteAddressQuestion)
    }

    // MARK: - Tests: an answer already given

    func testAnAnswerAlreadyGivenIsTypedOnceAndShowsNothing() async throws {
        let runner: ScriptRunner = try run(
            asking: [
                ("PLANTOIR_QUESTION: teacherSurname {}", "What is your last name? "),
                (NamedQuestionTests.siteNameLine, "Enter Netlify site name [x]: "),
                (NamedQuestionTests.siteNameLine, "Enter Netlify site name [x]: "),
            ],
            holding: ["teacherSurname": "Quillfeather", "siteName": "maple-ics3u"]
        )
        // Asked again, the teacher is asked.
        try await waitFor("the sheet for the second asking") { runner.websiteAddressQuestion != nil }
        XCTAssertEqual(answers(), ["<Quillfeather>", "<maple-ics3u>"])
        runner.send(line: "oak")
        await runner.waitUntilFinished()
        XCTAssertEqual(answers(), ["<Quillfeather>", "<maple-ics3u>", "<oak>"])
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.lowercased().contains("quillfeather"), trail)
        XCTAssertFalse(trail.contains("maple-ics3u"), trail)
        XCTAssertFalse(trail.contains("oak"), trail)
        XCTAssertEqual(trail.components(separatedBy: "asked for the Website address").count, 2, "said once, for the sheet that opened")
    }

    /// `getpass`, which asks for a password, throws away what was typed before
    /// its words: the answer waits for them.
    func testAnAnswerAlreadyGivenWaitsForTheWordsThatAskForIt() {
        let runner: ScriptRunner = ScriptRunner()
        runner.holdAnswer("maple-ics3u", toQuestionNamed: "siteName")
        runner.receiveOutput(NamedQuestionTests.siteNameLine + "\r\n")
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .none)
        XCTAssertTrue(runner.holdsAnAnswer(toQuestionNamed: "siteName"), "not typed yet")
        runner.receiveOutput("Enter Netlify site name: ")
        XCTAssertFalse(runner.holdsAnAnswer(toQuestionNamed: "siteName"))
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .none)
    }

    // MARK: - Tests: Stop Deploying

    func testStopDeployingAtATakenAddressSendsTheScriptsOwnWayOut() async throws {
        for line in [NamedQuestionTests.takenLine, NamedQuestionTests.takenOnGitHubLine] {
            let runner: ScriptRunner = try run(asking: [(line, "Another? ")])
            try await waitFor("the question") { runner.pendingNamedQuestion != nil }
            let name: String = try XCTUnwrap(runner.pendingNamedQuestion?.name)
            panel(runner).stopDeploying(atQuestionNamed: name)
            await runner.waitUntilFinished()
            XCTAssertEqual(answers(), ["<q>"], name)
            XCTAssertTrue(runner.wasCancelled, name)
            XCTAssertTrue(runner.wasStoppedByUser, name)
            XCTAssertNil(runner.websiteAddressQuestion, name)
            try FileManager.default.removeItem(at: folder.appendingPathComponent("answers.txt"))
        }
    }

    /// A q there would become the website's address.
    func testStopDeployingAtADeletedWebsiteSendsNothing() async throws {
        let runner: ScriptRunner = try run(asking: [(NamedQuestionTests.siteNameLine, "Enter Netlify site name: ")])
        try await waitFor("the sheet") { runner.websiteAddressQuestion != nil }
        panel(runner).stopDeploying(atQuestionNamed: "siteName")
        XCTAssertNil(runner.websiteAddressQuestion, "the sheet closes")
        await runner.waitUntilFinished()
        XCTAssertEqual(answers(), [])
        XCTAssertTrue(runner.wasCancelled)
        XCTAssertTrue(runner.wasStoppedByUser)
    }

    // MARK: - Tests: the sheet over the deploy's own panel

    /// The panel's own closures: the sheet opens over it, its button answers
    /// the script, and what it sends is what the box shows.
    func testTheSheetOverThePanelSendsTheAddressItShows() async throws {
        let runner: ScriptRunner = try run(asking: [(NamedQuestionTests.takenLine, "Another? ")])
        let screen: ScreenUnderTest = ScreenUnderTest(showing: panel(runner))
        screens.append(screen)
        try await waitFor("the sheet") { screen.window.attachedSheet != nil }
        let sheet: NSWindow = try XCTUnwrap(screen.window.attachedSheet)
        let content: NSView = try XCTUnwrap(sheet.contentView)
        try await waitFor("the box") { NamedQuestionTests.box(under: content) != nil }
        let field: NSTextField = try XCTUnwrap(NamedQuestionTests.box(under: content))
        XCTAssertEqual(field.stringValue, "ics3u-s2-01")

        XCTAssertTrue(sheet.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        try await waitFor("the box tidies what is typed") { field.formatter is WebsiteAddressFormatter }
        editor.selectAll(nil)
        editor.insertText("maple-ics3u", replacementRange: editor.selectedRange())
        editor.setSelectedRange(NSRange(location: 5, length: 0))
        editor.insertText("B", replacementRange: editor.selectedRange())
        try await waitFor("a small letter in the box") { editor.string == "mapleb-ics3u" }
        XCTAssertEqual(editor.selectedRange(), NSRange(location: 6, length: 0), "the insertion point stays where it was")

        // The line under the box says what will be sent.
        let note: String = WebsiteAddressWording.addressNote(address: "mapleb-ics3u")
        try await waitFor("the line under the box") {
            AccessibilityTree(ofWindowTitled: screen.window.title).described().contains(note)
        }
        screen.answer("websiteAddressUseButton")
        await runner.waitUntilFinished()
        XCTAssertEqual(answers(), ["<mapleb-ics3u>"])
    }

    static func box(under view: NSView) -> NSTextField? {
        if let field = view as? NSTextField, field.isEditable {
            return field
        }
        for child in view.subviews {
            if let field = box(under: child) {
                return field
            }
        }
        return nil
    }
}
