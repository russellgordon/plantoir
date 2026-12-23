import XCTest
@testable import QuartzTeachers

/// A preview that was showing and ends without the teacher stopping it hands
/// its lease back (#929): the runner says so at the end of the run, and the
/// section window releases what the preview held.
@MainActor
final class ServedPreviewEndTests: XCTestCase {

    // MARK: - Functions

    /// The run ends by itself after it began serving: said once.
    func testAServedRunThatEndsByItselfIsSaid() async throws {
        let said: Int = try await timesSaid(serving: true, stoppedByTheTeacher: false)
        XCTAssertEqual(said, 1)
    }

    /// The teacher's own Stop has already handed everything back.
    func testAStoppedRunIsNotSaid() async throws {
        let said: Int = try await timesSaid(serving: true, stoppedByTheTeacher: true)
        XCTAssertEqual(said, 0)
    }

    /// Before the page answers, the preview's own wait ends the run.
    func testARunThatNeverServedIsNotSaid() async throws {
        let said: Int = try await timesSaid(serving: false, stoppedByTheTeacher: false)
        XCTAssertEqual(said, 0)
    }

    /// The window asks to be told when the page answers, and then ends its
    /// wait and hands the lease back, if it is still the lease that served.
    func testTheWindowHandsTheLeaseBack() throws {
        let source: String = try String(
            contentsOf: ActivityTrailWiringTests.productSourceFolderURL()
                .appendingPathComponent("Views/Section/SectionDetailView.swift"),
            encoding: .utf8
        )
        let asked: Range<String.Index> = try XCTUnwrap(
            source.range(of: "previewRunner.whenAServedRunEndsByItself = {"),
            "the window never asks to be told"
        )
        let after: String = String(source[asked.upperBound...].prefix(400))
        XCTAssertTrue(after.contains("previewLease == leaseThatServed"))
        XCTAssertTrue(after.contains("previewBuildWait.end()"))
        XCTAssertTrue(after.contains("releasePreviewLease()"))
    }

    /// Runs a small script that waits for a line, and counts what is said.
    private func timesSaid(serving: Bool, stoppedByTheTeacher: Bool) async throws -> Int {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("served-end-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        try "read line\nexit 1\n".write(
            to: folder.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8
        )
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "preview.sh", arguments: ["ICS3U", "1"], workingDirectory: folder)
        XCTAssertTrue(runner.isRunning)
        var said: Int = 0
        runner.hasBeenServing = serving
        runner.whenAServedRunEndsByItself = {
            said += 1
        }
        if stoppedByTheTeacher {
            runner.stopByUser()
        } else {
            runner.send(line: "")
        }
        await runner.waitUntilFinished()
        XCTAssertNil(runner.whenAServedRunEndsByItself, "let go of once the run is over")
        return said
    }
}
