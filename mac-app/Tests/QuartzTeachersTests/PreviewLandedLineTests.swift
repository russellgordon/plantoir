import XCTest
@testable import QuartzTeachers

/// The preview opens on the website builder's line saying the site has
/// landed (#1011): `contracts/app-rules.json` →
/// `previewPorts.theSiteHasLanded`.
@MainActor
final class PreviewLandedLineTests: XCTestCase {

    // MARK: - Functions

    private static func repositoryFile(_ path: String) throws -> String {
        let root: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
        return try String(contentsOf: root.appendingPathComponent(path), encoding: .utf8)
    }

    private func rule() throws -> [String: Any] {
        let text: String = try PreviewLandedLineTests.repositoryFile("contracts/app-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(text.utf8)) as? [String: Any]
        )
        let ports: [String: Any] = try XCTUnwrap(rules["previewPorts"] as? [String: Any])
        return try XCTUnwrap(ports["theSiteHasLanded"] as? [String: Any])
    }

    private func phaseTwo() throws -> String {
        let source: String = try PreviewLandedLineTests.repositoryFile(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        )
        let second: Range<String.Index> = try XCTUnwrap(source.range(of: "// Phase 2:"))
        let third: Range<String.Index> = try XCTUnwrap(source.range(of: "// Phase 3:"))
        return String(source[second.upperBound..<third.lowerBound])
    }

    // MARK: - The line

    func testTheMarkerIsTheContracts() throws {
        XCTAssertEqual(PreviewLanding.marker, try XCTUnwrap(rule()["marker"] as? String))
    }

    func testEveryLineCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rule()["lineCases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for lineCase in cases {
            let name: String = try XCTUnwrap(lineCase["name"] as? String)
            let pieces: [String] = try XCTUnwrap(lineCase["pieces"] as? [String])
            let runner: ScriptRunner = ScriptRunner()
            for piece in pieces {
                runner.receiveOutput(piece)
            }
            XCTAssertEqual(runner.hasAnnouncedSiteLanded, try XCTUnwrap(lineCase["landed"] as? Bool), name)
        }
    }

    func testTheConsoleLeavesTheLineOut() throws {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput("before\r\n" + (try XCTUnwrap(rule()["shape"] as? String)) + "\r\nafter\r\n")
        XCTAssertTrue(runner.hasAnnouncedSiteLanded)
        XCTAssertFalse(runner.transcript.displayText.contains("PLANTOIR_"))
        XCTAssertTrue(runner.transcript.displayText.contains("after"))
    }

    func testANewRunForgetsTheLine() {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput("Started a Quartz server\nPLANTOIR_SITE_LANDED: {}\n")
        XCTAssertTrue(runner.hasAnnouncedSiteLanded)
        XCTAssertTrue(runner.hasAnnouncedServerStarted)
        runner.prepareForContinuationForTesting(keepingTranscript: false)
        XCTAssertFalse(runner.hasAnnouncedSiteLanded)
        XCTAssertFalse(runner.hasAnnouncedServerStarted)
    }

    // MARK: - The wait

    func testEveryCaseOfWhatTheWaitDoes() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rule()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for waitCase in cases {
            let name: String = try XCTUnwrap(waitCase["name"] as? String)
            let next: PreviewLanding.NextStep = PreviewLanding.nextStep(
                launched: try XCTUnwrap(waitCase["launched"] as? Bool),
                landed: try XCTUnwrap(waitCase["landed"] as? Bool),
                runIsOver: try XCTUnwrap(waitCase["runIsOver"] as? Bool),
                secondsOfSilence: waitCase["secondsOfSilence"] as? Int
            )
            XCTAssertEqual(next.rawValue, try XCTUnwrap(waitCase["expect"] as? String), name)
        }
    }

    /// Each line wakes the wait as it arrives, long before its bound.
    func testTheLineAndTheServersLineWakeTheWait() async {
        for line in ["PLANTOIR_SITE_LANDED: {}\n", "Started a Quartz server\n"] {
            let runner: ScriptRunner = ScriptRunner()
            let woke: XCTestExpectation = expectation(description: "woke on " + line)
            Task { @MainActor in
                await ScriptRunnerWait(runner).untilTheRunChanges(orAfter: .seconds(60))
                woke.fulfill()
            }
            await Task.yield()
            runner.receiveOutput(line)
            await fulfillment(of: [woke], timeout: 5)
        }
    }

    /// The view asks the rule, waits on the run, and reads the built page
    /// only where the line never came.
    func testTheSecondPhaseWaitsOnTheLineAndReadsTheFileOnlyWithoutIt() throws {
        let phase: String = try phaseTwo()
        XCTAssertTrue(phase.contains("PreviewLanding.nextStep("))
        XCTAssertFalse(phase.contains("orAfter: .seconds(1))"), "a reading once a second is back")
        XCTAssertFalse(phase.contains("Task.sleep"))
        XCTAssertTrue(
            phase.contains("silence = nil\n                noticeWhatTheRunIsSaying()\n                break waitForTheSiteToLand"),
            "the quiet is counted again from the line"
        )
        let pieces: [String] = phase.components(separatedBy: "builtIndexWrittenAt()")
        XCTAssertEqual(pieces.count, 2, "the built page is read in one place")
        let before: String = try XCTUnwrap(pieces.first)
        let lastCase: String = try XCTUnwrap(before.components(separatedBy: "case .").last)
        XCTAssertTrue(lastCase.hasPrefix("askWithoutTheLine:"), "and only when the line never came")
    }

    // MARK: - The late reload

    /// A run that went quiet first and then said its site landed gets its
    /// one reload on the line, though the built page looks unchanged.
    func testTheLateReloadComesOnTheLine() async {
        let before: Date = Date(timeIntervalSince1970: 1_000)
        var landed: Bool = false
        var pauses: Int = 0
        let shouldReload: Bool = await PreviewLateBuild.waitForTheBuildToLand(
            siteAsItWas: before,
            whenWritten: {
                return before
            },
            theRunSaysItLanded: {
                return landed
            },
            theRunIsStillTheOne: {
                return true
            },
            limit: 600,
            pause: {
                pauses += 1
                landed = true
            }
        )
        XCTAssertTrue(shouldReload)
        XCTAssertEqual(pauses, 1)
    }
}
