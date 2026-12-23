import XCTest
@testable import QuartzTeachers

/// Cancel's fallback ends only the run it was asked for (#1033).
@MainActor
final class RunEndsAndDelaysTests: XCTestCase {

    // MARK: - Functions

    /// A run cancelled, then ended, then another begun on the same runner
    /// within the fallback's two seconds: the second runs to its own end.
    func testAnOldCancelDoesNotEndTheNextRun() async throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("old-cancel-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        try "read line\nexit 0\n".write(
            to: folder.appendingPathComponent("first.sh"), atomically: true, encoding: .utf8
        )
        try "sleep 4\nexit 7\n".write(
            to: folder.appendingPathComponent("second.sh"), atomically: true, encoding: .utf8
        )
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "first.sh", arguments: [], workingDirectory: folder)
        runner.cancelByUser()
        runner.send(line: "")
        await runner.waitUntilFinished()
        runner.run(scriptNamed: "second.sh", arguments: [], workingDirectory: folder)
        XCTAssertTrue(runner.isRunning)
        await runner.waitUntilFinished()
        XCTAssertEqual(runner.lastExitCode, 7, "the old cancel ended the new run")
    }

    /// A run that ignores the interrupt is still ended by the fallback.
    func testCancelStillEndsARunThatDoesNotStop() async throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("stubborn-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        try "trap '' INT\nfor turn in 1 2 3 4 5 6 7 8 9 10; do sleep 1; done\nexit 7\n".write(
            to: folder.appendingPathComponent("stubborn.sh"), atomically: true, encoding: .utf8
        )
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "stubborn.sh", arguments: [], workingDirectory: folder)
        runner.cancelByUser()
        await runner.waitUntilFinished()
        XCTAssertNotEqual(runner.lastExitCode, 7, "the fallback never ended it")
    }
}
