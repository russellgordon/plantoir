import XCTest
@testable import QuartzTeachers

/// The build's count of the files and folders kept by Undo it left off a
/// website (#1068, rulings 211.11 and 218.1), read out of the console and a scheduled deploy's log onto
/// the activity trail, without a name, and never shown in the console.
///
/// Every value comes from `contracts/shared-rules.json` →
/// `keptByUndoOffTheWebsite`; `scripts/test_how_i_teach.py` checks that the
/// real build leaves the files out and prints exactly `marker.examples`.
@MainActor
final class KeptByUndoLeftOffReportTests: XCTestCase {

    // MARK: - Stored properties

    private var rule: [String: Any] = [:]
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
        rule = try XCTUnwrap(all["keptByUndoOffTheWebsite"] as? [String: Any])
        scratchFolderURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("kept-by-undo-\(UUID().uuidString)", isDirectory: true)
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
        let marker: [String: Any] = try XCTUnwrap(rule["marker"] as? [String: Any])
        XCTAssertEqual(marker["prefix"] as? String, KeptByUndoLeftOffReport.markerPrefix)
        return try XCTUnwrap(marker["examples"] as? [String])
    }

    /// `trailLine` with its count filled in, "page or folder" for one.
    private func trailLine(count: Int) throws -> String {
        let line: String = try XCTUnwrap(rule["trailLine"] as? String)
        return line.replacingOccurrences(of: "{count}", with: String(count))
            .replacingOccurrences(of: "page(s)", with: count == 1 ? "page" : "pages")
            .replacingOccurrences(of: "folder(s)", with: count == 1 ? "folder" : "folders")
    }

    func testEveryExampleIsReadAndWordedAsTheContractSays() throws {
        let reports: [KeptByUndoLeftOffReport] = KeptByUndoLeftOffReport.reports(
            in: "building\r\n" + (try examples()).joined(separator: "\r\n") + "\r\n"
        )
        XCTAssertEqual(reports, [
            KeptByUndoLeftOffReport(course: "ICS3U", section: 1, count: 1),
            KeptByUndoLeftOffReport(course: "ICS3U", section: 2, count: 3),
        ])
        XCTAssertEqual(reports.first?.trailSentence, try trailLine(count: 1))
        XCTAssertEqual(reports.last?.trailSentence, try trailLine(count: 3))
    }

    func testALineCutShortOrCountingNothingReportsNothing() {
        let prefix: String = KeptByUndoLeftOffReport.markerPrefix
        XCTAssertEqual(KeptByUndoLeftOffReport.reports(in: prefix + " {\"course\": \"ICS3U\", \"sec"), [])
        XCTAssertEqual(
            KeptByUndoLeftOffReport.reports(in: prefix + " {\"course\": \"ICS3U\", \"section\": 1, \"count\": 0}"), []
        )
    }

    /// Through the real runner, with real line endings: the count lands on
    /// the trail, and the console shows only the plain sentence.
    func testARunRecordsTheCountAndHidesTheMarker() throws {
        let sentence: String = try XCTUnwrap(rule["line"] as? String)
        let scriptRunner: ScriptRunner = ScriptRunner()
        scriptRunner.receiveOutput(sentence + "\r\n")
        scriptRunner.receiveOutput((try XCTUnwrap(try examples().last)) + "\r\n")
        let shown: String = scriptRunner.transcript.displayText
        XCTAssertFalse(shown.contains("PLANTOIR_"), shown)
        XCTAssertTrue(shown.contains(sentence), shown)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("ICS3U/2 · " + (try trailLine(count: 3))), trail)
    }

    /// The names of `nameCases` the build leaves out: of files, or of folders.
    private func namesLeftOut(ofFolders: Bool) throws -> Set<String> {
        var leftOut: Set<String> = []
        for nameCase in try XCTUnwrap(rule["nameCases"] as? [[String: Any]]) {
            let isAFolder: Bool = nameCase["isAFolder"] as? Bool ?? false
            if isAFolder == ofFolders && nameCase["keptOffTheWebsite"] as? Bool == true {
                leftOut.insert(try XCTUnwrap(nameCase["name"] as? String))
            }
        }
        return leftOut
    }

    /// The names Undo really gives a kept folder are ones the build leaves
    /// out (ruling 218.1).
    func testTheNamesUndoGivesAFolderAreOnesTheBuildLeavesOut() throws {
        let leftOut: Set<String> = try namesLeftOut(ofFolders: true)
        for (place, number) in [("Unit 1", 1), ("Unit 1", 2), ("Unit 1", 12), ("Version 1.5", 1)] {
            let kept: String = UndoSwap.visibleName(for: place, number: number)
            XCTAssertTrue(leftOut.contains(kept), kept)
        }
    }

    /// The names Undo really gives a kept file are ones the build leaves out.
    func testTheNamesUndoGivesAreOnesTheBuildLeavesOut() throws {
        let leftOut: Set<String> = try namesLeftOut(ofFolders: false)
        for (place, number) in [("index.md", 1), ("Unit 1, Day 3.md", 2), ("course_config.json", 1)] {
            let kept: String = UndoSwap.visibleName(for: place, number: number, isAPage: true)
            XCTAssertTrue(leftOut.contains(kept), kept)
        }
    }

    /// The app's own two name questions, over every name in the contract.
    func testTheAppsNameQuestionsAnswerAsTheContractSays() throws {
        let nameCases: [[String: Any]] = try XCTUnwrap(rule["nameCases"] as? [[String: Any]])
        XCTAssertGreaterThan(nameCases.count, 20)
        for nameCase in nameCases {
            let name: String = try XCTUnwrap(nameCase["name"] as? String)
            let expected: Bool = try XCTUnwrap(nameCase["keptOffTheWebsite"] as? Bool)
            if nameCase["isAFolder"] as? Bool == true {
                XCTAssertEqual(KeptByUndoName.isAFolderKeptByUndo(name), expected, name)
            } else {
                XCTAssertEqual(KeptByUndoName.isAFileKeptByUndo(name), expected, name)
            }
        }
    }

    /// `activityTrail.mustRecord` names the event as the app writes it.
    func testTheContractNamesTheEvent() {
        XCTAssertEqual(ActivityTrail.Event.pagesKeptByUndoLeftOff.rawValue, "pages kept by Undo left off the website")
    }
}
