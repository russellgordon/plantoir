import Foundation
import Synchronization
import XCTest
@testable import QuartzTeachers

/// #1099: a run finishes only after the script's output has been read to
/// its end, so the very last line a script prints is never lost. When
/// that line is `deploy.sh`'s `PLANTOIR_DEPLOY_REPLACED:` marker, losing
/// it records the deploy's Undo step without its website op.
@MainActor
final class ScriptRunnerLastLineTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    static let markerLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"6750a1\",\"after\":\"6751b2\"}"

    static let lastSentence: String = "Section 1 is on the website."

    // MARK: - Setting up

    override func setUp() async throws {
        ScriptRunner.refusesNewRuns = false
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("script-runner-last-line-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        let script: String = """
        #!/bin/bash
        echo "Copying the pages."
        echo '\(ScriptRunnerLastLineTests.markerLine)'
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        let sentenceScript: String = """
        #!/bin/bash
        echo "Copying the pages."
        echo "\(ScriptRunnerLastLineTests.lastSentence)"
        """
        try sentenceScript.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
    }

    override func tearDown() async throws {
        ScriptRunner.beforeEachOutputReadForTests.withLock { hook in
            hook = nil
        }
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func runTheDeployStandIn() async -> ScriptRunner {
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "deploy.sh", arguments: [], workingDirectory: root)
        XCTAssertNil(runner.launchProblem)
        await runner.waitUntilFinished()
        return runner
    }

    // MARK: - Tests

    /// The marker is the script's last output, run 200 times: collected
    /// every time.
    func testTheMarkerPrintedLastIsCollectedOnEveryRun() async {
        var runsThatLostIt: Int = 0
        for _ in 1...200 {
            let runner: ScriptRunner = await runTheDeployStandIn()
            if runner.deployReplacedLines.last != ScriptRunnerLastLineTests.markerLine {
                runsThatLostIt += 1
            }
        }
        XCTAssertEqual(runsThatLostIt, 0, "every run collects the marker it printed last")
    }

    /// The reader is held back until the script has exited and been
    /// reported: the run still ends with the marker collected, because it
    /// finishes only after the output has been read.
    func testTheMarkerIsCollectedWhenTheReaderIsHeldBackPastTheExit() async {
        let gate: ReaderGate = ReaderGate()
        ScriptRunner.beforeEachOutputReadForTests.withLock { hook in
            hook = {
                gate.waitUntilOpened()
            }
        }
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "deploy.sh", arguments: [], workingDirectory: root)
        await runner.waitUntilFinished()
        let collected: [String] = runner.deployReplacedLines
        gate.open()
        XCTAssertEqual(collected, [ScriptRunnerLastLineTests.markerLine])
    }

    /// The console's last sentence is not lost the same way.
    func testTheLastSentenceReachesTheConsoleWhenTheReaderIsHeldBack() async {
        let gate: ReaderGate = ReaderGate()
        ScriptRunner.beforeEachOutputReadForTests.withLock { hook in
            hook = {
                gate.waitUntilOpened()
            }
        }
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "preview.sh", arguments: [], workingDirectory: root)
        await runner.waitUntilFinished()
        let shown: String = runner.transcript.displayText
        gate.open()
        XCTAssertTrue(shown.contains(ScriptRunnerLastLineTests.lastSentence), "the console shows: \(shown)")
    }
}

/// Holds the output reader on its own thread until the test opens it.
final class ReaderGate: Sendable {

    // MARK: - Stored properties

    let isOpen: Mutex<Bool> = Mutex(false)

    let condition: NSCondition = NSCondition()

    // MARK: - Functions

    func waitUntilOpened() {
        condition.lock()
        while !isOpenNow() {
            condition.wait()
        }
        condition.unlock()
    }

    func open() {
        condition.lock()
        isOpen.withLock { value in
            value = true
        }
        condition.broadcast()
        condition.unlock()
    }

    func isOpenNow() -> Bool {
        return isOpen.withLock { value in
            return value
        }
    }
}
