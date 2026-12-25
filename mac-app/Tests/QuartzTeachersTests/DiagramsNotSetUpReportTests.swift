import XCTest
@testable import QuartzTeachers

/// Why a build could not set up a site's diagrams (#566, ruling 232.1), read
/// out of the console and a scheduled deploy's log onto the activity trail,
/// and never shown in the console.
///
/// Every value comes from `contracts/shared-rules.json` →
/// `mermaidDiagrams.marker`; `scripts/test_mermaid_assets.py` checks that the
/// real build prints exactly `marker.examples`.
@MainActor
final class DiagramsNotSetUpReportTests: XCTestCase {

    // MARK: - Stored properties

    private var marker: [String: Any] = [:]
    private var trailRule: [String: Any] = [:]
    private var previousStore: ProblemReportStore = ActivityTrail.store
    private var scratchFolderURL: URL = FileManager.default.temporaryDirectory

    // MARK: - Set up and tear down

    override func setUpWithError() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let rule: [String: Any] = try XCTUnwrap(all["mermaidDiagrams"] as? [String: Any])
        marker = try XCTUnwrap(rule["marker"] as? [String: Any])
        trailRule = try XCTUnwrap(marker["trail"] as? [String: Any])
        scratchFolderURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("diagrams-not-set-up-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: scratchFolderURL, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchFolderURL)
    }

    override func tearDownWithError() throws {
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: scratchFolderURL)
    }

    // MARK: - Functions

    private func examples() throws -> [String] {
        let found: [String] = try XCTUnwrap(marker["examples"] as? [String])
        XCTAssertEqual(found.count, 3)
        return found
    }

    /// `trail.line` with everything in it filled in.
    private func trailLine(course: String, section: Int, what: String, reason: String) throws -> String {
        let line: String = try XCTUnwrap(trailRule["line"] as? String)
        let whatWords: [String: String] = try XCTUnwrap(trailRule["whatWords"] as? [String: String])
        return line.replacingOccurrences(of: "{course}", with: course)
            .replacingOccurrences(of: "{section}", with: String(section))
            .replacingOccurrences(of: "{whatWords}", with: try XCTUnwrap(whatWords[what]))
            .replacingOccurrences(of: "{reason}", with: reason)
    }

    /// The three lines the contract's three examples must leave.
    private func expectedTrailLines() throws -> [String] {
        return [
            try trailLine(course: "ICS3U", section: 1, what: "notCopied", reason: "No space left on device"),
            try trailLine(course: "ICS3U", section: 1, what: "notServed", reason: "changed shape"),
            try trailLine(course: "ICS3U", section: 1, what: "notChecked", reason: "RuntimeError"),
        ]
    }

    func testTheAppKnowsWhatTheContractNames() throws {
        XCTAssertEqual(marker["prefix"] as? String, DiagramsNotSetUpReport.markerPrefix)
        XCTAssertEqual(trailRule["event"] as? String, ActivityTrail.Event.diagramsCouldNotBeSetUp.rawValue)
        let named: [String: String] = try XCTUnwrap(marker["what"] as? [String: String])
        let whatWords: [String: String] = try XCTUnwrap(trailRule["whatWords"] as? [String: String])
        XCTAssertEqual(DiagramsNotSetUpReport.What.allCases.count, named.count)
        for what in DiagramsNotSetUpReport.What.allCases {
            XCTAssertNotNil(named[what.rawValue], what.rawValue)
            XCTAssertEqual(what.words, whatWords[what.rawValue], what.rawValue)
        }
    }

    /// Through the real runner, with real line endings: each reason lands on
    /// the trail, and the console shows only the build's own message.
    func testARunRecordsEachReasonAndHidesTheMarker() throws {
        let scriptRunner: ScriptRunner = ScriptRunner()
        scriptRunner.receiveOutput("What draws diagrams could not be put on the website.\r\n")
        for example in try examples() {
            scriptRunner.receiveOutput(example + "\r\n")
        }
        let shown: String = scriptRunner.transcript.displayText
        XCTAssertFalse(shown.contains("PLANTOIR_"), shown)
        XCTAssertFalse(shown.contains("No space left on device"), shown)
        XCTAssertTrue(shown.contains("What draws diagrams could not be put on the website."), shown)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(trail.contains("PLANTOIR_"), trail)
        for line in try expectedTrailLines() {
            XCTAssertEqual(trail.components(separatedBy: " · " + line).count, 2, trail)
        }
    }

    /// The build nobody watches: a scheduled deploy reads its own log, from
    /// where this run began.
    func testAScheduledDeployRecordsItFromItsLog() throws {
        let home: URL = scratchFolderURL.appendingPathComponent("home", isDirectory: true)
        let label: String = ScheduledDeploy.legacyAgentLabel(courseCode: "ICS3U", sectionNumber: 1) + ".0a1b2c3d"
        let log: URL = ScheduledDeploy.logURL(label: label, inHomeFolder: home)
        try FileManager.default.createDirectory(at: log.deletingLastPathComponent(), withIntermediateDirectories: true)
        let markerLines: [String] = try examples()
        let lastNight: String = markerLines[1] + "\n"
        let tonight: String = "Deploying ICS3U…\n" + markerLines[0] + "\nDeploy complete\n"
        try (lastNight + tonight).write(to: log, atomically: true, encoding: .utf8)

        ScheduledDeploy.recordFolderProblems(
            label: label,
            section: (courseDirectory: URL(fileURLWithPath: "/tmp"), courseCode: "ICS3U", sectionNumber: 1),
            fromByteOffset: UInt64(lastNight.utf8.count),
            inHomeFolder: home
        )
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        let expected: [String] = try expectedTrailLines()
        XCTAssertTrue(trail.contains(expected[0]), trail)
        XCTAssertFalse(trail.contains(expected[1]), "an earlier night's line was recorded again")
    }

    func testALineCutShortOrNamingNothingKnownRecordsNothing() {
        let prefix: String = DiagramsNotSetUpReport.markerPrefix
        XCTAssertEqual(DiagramsNotSetUpReport.reports(in: prefix + " {\"course\": \"ICS3U\", \"sec"), [])
        XCTAssertEqual(
            DiagramsNotSetUpReport.reports(
                in: prefix + " {\"course\": \"ICS3U\", \"section\": 1, \"what\": \"somethingNewer\", \"reason\": \"x\"}"
            ), []
        )
        XCTAssertEqual(
            DiagramsNotSetUpReport.reports(in: prefix + " {\"course\": \"ICS3U\", \"section\": 1, \"what\": \"notCopied\"}"), []
        )
    }
}
