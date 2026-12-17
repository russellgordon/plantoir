import XCTest
@testable import QuartzTeachers

/// #1071 D6: a deploy set for later is one `deploySection` step when it
/// runs, made by the same code as an app deploy's step, and the Schedule
/// Deploy step that set it quietly leaves the list in the same lock. A run
/// where no leg succeeded records nothing and the Schedule Deploy step
/// stays. The run is given its log text directly: no launchd job is loaded
/// and no host is reached.
@MainActor
final class UndoScheduledDeployRunStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let job: String = "com.plantoir.deploy.ics3u.s1.folder"

    static let netlifyLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"6750a1\",\"beforeCreated\":\"2026-12-01T08:15:00.000Z\",\"after\":\"6751b2\"}"

    static let folderLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"local_folder\",\"kept\":null,\"added\":[]}"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-scheduled-run-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-scheduled-run-list-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    func journal() throws -> UndoJournal {
        return try UndoJournalLocation.standardJournal(forWorkingFolderAt: root)
    }

    /// Writes a done step: a Schedule Deploy step setting `job`, or another
    /// change, made by `madeBy`.
    func writeAStep(seq: Int, actionKey: String, madeBy: String, settingJob job: String?) throws {
        var ops: [UndoOp] = [UndoOp.external(target: "preference:aPreferenceForTheCases", before: .string("a"), after: .string("b"))]
        if let job {
            ops = [UndoOp.external(
                target: UndoOp.scheduledDeployFamily + ":" + job, before: .null,
                after: .object(["plist": .string("cA=="), "script": .string("cw==")])
            )]
        }
        let step: UndoStep = UndoStep(
            seq: seq, madeAt: "2026-12-16T20:00:0\(seq)Z", action: UndoAction(key: actionKey, arguments: ["section": "1"]),
            madeBy: madeBy, workingFolder: nil, course: "ICS3U", section: 1, actionClass: "A", holds: "section", ops: ops
        )
        try journal().withLock(waitingAtMost: 2) { (writer: UndoJournalWriter) in
            try writer.append(UndoEventLine(seq: seq, event: .begin, at: Date(), step: step))
            try writer.append(UndoEventLine(seq: seq, event: .applied, at: Date()))
        }
    }

    func onTheList() throws -> [UndoStepRecord] {
        return try journal().read().stepsOnTheList
    }

    @discardableResult
    func run(log: String, job: String? = UndoScheduledDeployRunStepTests.job) -> Bool {
        return UndoScheduledDeployRun.record(
            job: job, courseCode: "ICS3U", courseDirectory: courseURL, section: 1,
            logText: log, fragmentsBefore: [], fingerprint: "fp", stampDestinations: ["netlify"]
        )
    }

    // MARK: - Tests

    /// (1) One Netlify leg: one `deploySection` step at the top, the
    /// Schedule Deploy step gone, the change before it next.
    func testARunIsOneDeployStepAndTheScheduleStepLeaves() throws {
        try writeAStep(seq: 1, actionKey: "changeSetting", madeBy: "menu", settingJob: nil)
        try writeAStep(seq: 2, actionKey: ScheduledDeploy.setActionKey, madeBy: "sheet", settingJob: UndoScheduledDeployRunStepTests.job)
        run(log: "building\n" + UndoScheduledDeployRunStepTests.netlifyLine + "\ndone\n")
        let list: [UndoStepRecord] = try onTheList()
        XCTAssertEqual(list.count, 2, "\(list)")
        XCTAssertEqual(list.last?.step.action?.key, UndoDeployOffer.deployActionKey, "the deploy is at the top")
        XCTAssertEqual(list.first?.step.action?.key, "changeSetting", "the next Undo is the change before scheduling")
        var websiteOps: Int = 0
        for op in try XCTUnwrap(list.last).step.ops where op.target?.hasPrefix("website:") == true {
            websiteOps += 1
        }
        XCTAssertEqual(websiteOps, 1)
    }

    /// (2) A replaced job: the newest step that set the job leaves, the
    /// older one was already replaced and stays as it was.
    func testEveryDoneSchedulingStepOfTheJobLeaves() throws {
        try writeAStep(seq: 1, actionKey: ScheduledDeploy.setActionKey, madeBy: "sheet", settingJob: UndoScheduledDeployRunStepTests.job)
        try writeAStep(seq: 2, actionKey: ScheduledDeploy.setActionKey, madeBy: "sheet", settingJob: UndoScheduledDeployRunStepTests.job)
        run(log: UndoScheduledDeployRunStepTests.netlifyLine + "\n")
        var seqs: [Int] = []
        for record in try onTheList() {
            seqs.append(record.step.seq)
        }
        // D6 review MEDIUM 1 (Round 9 Q4): the replaced step has nothing
        // left to cancel either, so both leave; only the deploy step stays.
        XCTAssertEqual(seqs.count, 1, "\(seqs)")
        XCTAssertFalse(seqs.contains(1), "the replaced step left")
        XCTAssertFalse(seqs.contains(2), "the replacing step left")
    }

    /// (3) Every leg failed: no step, the Schedule Deploy step stays.
    func testARunWithNoLegThatSucceededRecordsNothing() throws {
        try writeAStep(seq: 1, actionKey: ScheduledDeploy.setActionKey, madeBy: "sheet", settingJob: UndoScheduledDeployRunStepTests.job)
        let stamped: Bool = UndoScheduledDeployRun.record(
            job: UndoScheduledDeployRunStepTests.job, courseCode: "ICS3U", courseDirectory: courseURL, section: 1,
            logText: "Deploy failed\n", fragmentsBefore: [], fingerprint: "fp", stampDestinations: nil
        )
        XCTAssertFalse(stamped)
        let list: [UndoStepRecord] = try onTheList()
        XCTAssertEqual(list.count, 1)
        XCTAssertEqual(list.first?.step.action?.key, ScheduledDeploy.setActionKey)
    }

    /// (4) The Schedule Deploy step no longer on the list: the deploy step
    /// only, made by the sheet.
    func testWithNoSchedulingStepTheDeployStepAlone() throws {
        try writeAStep(seq: 1, actionKey: "changeSetting", madeBy: "menu", settingJob: nil)
        run(log: UndoScheduledDeployRunStepTests.netlifyLine + "\n")
        let list: [UndoStepRecord] = try onTheList()
        XCTAssertEqual(list.count, 2)
        XCTAssertEqual(list.last?.step.madeBy, UndoScheduledDeployRun.makerWhenTheSchedulingStepIsGone)
    }

    /// (6) A folder leg: deployed, no op for it, one trail line.
    func testAFolderLegIsNotRecordedAndTheTrailSaysSo() throws {
        run(log: UndoScheduledDeployRunStepTests.netlifyLine + "\n" + UndoScheduledDeployRunStepTests.folderLine + "\n")
        let deploy: UndoStepRecord = try XCTUnwrap(try onTheList().last)
        for op in deploy.step.ops {
            XCTAssertNotEqual(op.knownKind, UndoOpKind.folderDeploy, "no folder op")
        }
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("recording a deploy set for later to a folder"))
    }

    /// (8) `madeBy` is whoever set the job; the stamp is in the step.
    func testTheStepIsMadeByWhoeverSetTheJobAndHoldsTheStamp() throws {
        try writeAStep(seq: 1, actionKey: ScheduledDeploy.setActionKey, madeBy: "builtInAssistant:c1", settingJob: UndoScheduledDeployRunStepTests.job)
        XCTAssertTrue(run(log: UndoScheduledDeployRunStepTests.netlifyLine + "\n"))
        let deploy: UndoStepRecord = try XCTUnwrap(try onTheList().last)
        XCTAssertEqual(deploy.step.madeBy, "builtInAssistant:c1")
        var holdsTheStamp: Bool = false
        for op in deploy.step.ops where op.path == "courses/ICS3U/.publish_state/section1.json" {
            holdsTheStamp = true
        }
        XCTAssertTrue(holdsTheStamp, "\(deploy.step.ops)")
    }

    /// One place makes a deploy's step: the scheduled run and the app's
    /// runner call the same recording functions.
    func testTheRunAndTheRunnerShareTheStepMakingCode() throws {
        let tests: URL = URL(fileURLWithPath: #filePath)
        let app: URL = tests.deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        let runner: String = try String(contentsOf: app.appendingPathComponent("Scripting/MultiDestinationDeployRunner.swift"), encoding: .utf8)
        let run: String = try String(contentsOf: app.appendingPathComponent("Models/Undo/UndoScheduledDeployRun.swift"), encoding: .utf8)
        let schedule: String = try String(contentsOf: app.appendingPathComponent("Models/ScheduledDeploy.swift"), encoding: .utf8)
        for call in ["UndoDeployRecord.recordTheWebsite(", "UndoDeployRecord.recordTheMadeFragments("] {
            XCTAssertTrue(runner.contains(call), call)
            XCTAssertTrue(run.contains(call), call)
        }
        XCTAssertTrue(schedule.contains("UndoScheduledDeployRun.record("), "the run records its step")
    }
}
