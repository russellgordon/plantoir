import XCTest
@testable import QuartzTeachers

/// Cancel's fallback ends only the run it was asked for (#1033), and the app
/// waits with structured concurrency, not the main queue (#1015).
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

    /// Nothing in the app defers work through the main queue.
    func testNothingWaitsOnTheMainQueue() throws {
        let root: URL = try ActivityTrailWiringTests.productSourceFolderURL()
        let files: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(at: root, includingPropertiesForKeys: nil)
        )
        var filesRead: Int = 0
        var found: [String] = []
        while let file = files.nextObject() as? URL {
            if file.pathExtension != "swift" {
                continue
            }
            filesRead += 1
            let source: String = try String(contentsOf: file, encoding: .utf8)
            for line in source.components(separatedBy: "\n") {
                let code: String = line.trimmingCharacters(in: .whitespaces)
                if code.hasPrefix("//") {
                    continue
                }
                if code.contains("DispatchQueue.main") || code.contains("DispatchWorkItem") {
                    found.append(file.lastPathComponent + ": " + code)
                }
            }
        }
        XCTAssertGreaterThan(filesRead, 100)
        XCTAssertEqual(found, [])
    }

    /// If macOS never says it has finished restoring windows, a waiting
    /// window still settles when claims close.
    func testAWaitingWindowSettlesWhenClaimsClose() async {
        WindowFolderMemory.reset(with: [])
        WindowFolderMemory.claimsOpenUntil = Date().addingTimeInterval(0.2)
        let settled: XCTestExpectation = expectation(description: "the window settled")
        let round: WindowClaimRound = WindowClaimRound(
            claimant: WindowFolderClaimant(),
            frame: {
                return "{{0, 0}, {400, 300}}"
            },
            windowHasSettled: {
                return false
            },
            otherWindowFrames: {
                return []
            },
            restoration: LaunchRestoration(),
            adopt: { _, _ in
                XCTFail("there was nothing to claim")
            },
            settleWithNoEntry: {
                settled.fulfill()
            }
        )
        round.begin(watching: nil)
        XCTAssertFalse(round.isOver, "it waits while claims are open")
        await fulfillment(of: [settled], timeout: 10)
        XCTAssertTrue(round.isOver)
    }
}
