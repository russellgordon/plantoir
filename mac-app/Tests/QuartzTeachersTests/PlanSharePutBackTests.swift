import XCTest
@testable import QuartzTeachers

/// A share of unit plans stopped part way (#992): the app's half of
/// contracts/shared-rules.json → unitPlanning.share.stopPutsBack. The shared
/// Python's half is scripts/test_share_plan.py (PutBackTests).
@MainActor
final class PlanSharePutBackTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = FileManager.default.temporaryDirectory
    private var previousStore: ProblemReportStore = ActivityTrail.store

    // MARK: - Set up and tear down

    override func setUpWithError() throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plan-put-back-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder.appendingPathComponent("trail"))
    }

    override func tearDownWithError() throws {
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: folder)
    }

    // MARK: - Functions

    private static func contract(_ name: String) throws -> [String: Any] {
        let contracts: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts", isDirectory: true)
        let data: Data = try Data(contentsOf: contracts.appendingPathComponent(name + ".json"))
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private static func stopPutsBack() throws -> [String: Any] {
        let planning: [String: Any] = try XCTUnwrap(try contract("shared-rules")["unitPlanning"] as? [String: Any])
        let share: [String: Any] = try XCTUnwrap(planning["share"] as? [String: Any])
        return try XCTUnwrap(share["stopPutsBack"] as? [String: Any])
    }

    private func write(_ json: String, year: Int) throws {
        let place: URL = PlanShareBefore.url(courseDirectory: folder, year: year)
        try FileManager.default.createDirectory(
            at: place.deletingLastPathComponent(), withIntermediateDirectories: true
        )
        try Data(json.utf8).write(to: place)
    }

    /// A working folder whose deploy.sh is `script`, with one course in it.
    private func course(launcher script: String) throws -> Course {
        let launcher: URL = folder.appendingPathComponent("deploy.sh")
        try Data(("#!/bin/bash\n" + script).utf8).write(to: launcher)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: launcher.path)
        let courseDirectory: URL = folder.appendingPathComponent("courses/SNC2D", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseDirectory.appendingPathComponent(".cloudflare_sites"), withIntermediateDirectories: true
        )
        try Data(#"{"course_code": "SNC2D"}"#.utf8)
            .write(to: courseDirectory.appendingPathComponent("course_config.json"))
        return Course(code: "SNC2D", directoryURL: courseDirectory, configuration: CourseConfiguration())
    }

    /// The launcher every test below runs: a share that waits to be stopped,
    /// and a putting back that ends as `putBack` says.
    private static func launcher(putBack: String) -> String {
        return """
            before=courses/SNC2D/.cloudflare_sites/plans-2026.before
            echo "$*" >> asked.txt
            case " $* " in
              *" --put-back "*)
                echo "PLANTOIR_PLAN_STEP: SNC2D puttingBack"
                \(putBack) ;;
            esac
            echo '{"phase": "sending", "asked": "open"}' > "$before"
            echo "PLANTOIR_PLAN_STEP: SNC2D sending"
            trap 'exit 130' INT
            read -r _
            exit 1
            """
    }

    private func startAShare(_ planRunner: PlanShareRunner, course: Course) async throws {
        planRunner.start(
            course: course, folder: folder, choice: .removePassword, includeAnswerKeys: false, year: 2026,
            cloudflareAccountID: ""
        )
        XCTAssertTrue(planRunner.runner.isRunning, planRunner.runner.launchProblem ?? "")
        while planRunner.runner.isRunning && !planRunner.runner.planShareSteps.contains(.sending) {
            await Task.yield()
        }
        XCTAssertEqual(planRunner.runner.planShareSteps, [.sending])
    }

    private func asked() -> [String] {
        let text: String = (try? String(contentsOf: folder.appendingPathComponent("asked.txt"), encoding: .utf8)) ?? ""
        var lines: [String] = []
        for line in text.split(separator: "\n") {
            lines.append(String(line))
        }
        return lines
    }

    // MARK: - Tests: the contract

    func testThePhasesAndStepsAreTheContracts() throws {
        let rules: [String: Any] = try PlanSharePutBackTests.stopPutsBack()
        let file: [String: Any] = try XCTUnwrap(rules["beforeFile"] as? [String: Any])
        let phases: [String: String] = try XCTUnwrap(file["phases"] as? [String: String])
        var known: Set<String> = []
        for phase in PlanShareBefore.Phase.allCases {
            known.insert(phase.rawValue)
        }
        XCTAssertEqual(known, Set(phases.keys))
        var steps: [String: String] = try XCTUnwrap(rules["steps"] as? [String: String])
        let marker: String = try XCTUnwrap(steps.removeValue(forKey: "marker"))
        XCTAssertTrue(marker.hasPrefix(PlanShareStep.prefix + " "))
        var knownSteps: Set<String> = []
        for step in PlanShareStep.allCases {
            knownSteps.insert(step.rawValue)
        }
        XCTAssertEqual(knownSteps, Set(steps.keys))
    }

    func testEveryPutBackArgumentCase() throws {
        let rules: [String: Any] = try XCTUnwrap(
            try PlanSharePutBackTests.contract("app-rules")["deployArguments"] as? [String: Any]
        )
        let section: [String: Any] = try XCTUnwrap(rules["planPutBackCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        for testCase in cases {
            let arguments: [String] = PlanSharing.putBackArguments(
                courseCode: try XCTUnwrap(testCase["course"] as? String),
                year: try XCTUnwrap(testCase["year"] as? Int),
                wasCancelled: try XCTUnwrap(testCase["cancelled"] as? Bool),
                waits: try XCTUnwrap(testCase["waits"] as? Bool),
                cloudflareAccountID: try XCTUnwrap(testCase["account"] as? String)
            )
            XCTAssertEqual(arguments, testCase["expect"] as? [String], "\(testCase)")
        }
    }

    // MARK: - Tests: what is read

    func testTheFileBesideTheMarkerIsReadByYear() throws {
        try write(#"{"phase": "sending", "asked": "protected"}"#, year: 2026)
        try write(#"{"phase": "putBack"}"#, year: 2025)
        try write(#"{"phase": "somethingElse"}"#, year: 2024)
        let found: [Int: PlanShareBefore] = PlanShareBefore.all(courseDirectory: folder)
        XCTAssertEqual(Set(found.keys), [2025, 2026])
        XCTAssertEqual(found[2026], PlanShareBefore(phase: .sending, wasCancelled: false, askedForProtection: true))
        XCTAssertTrue(PlanSharing.markers(courseDirectory: folder).isEmpty, "it is never read as a marker")
    }

    func testTheLineAfterAPowerCutAndNoneAfterACancel() throws {
        let afterAPowerCut: PlanShareBefore = try XCTUnwrap(PlanShareBefore.from(Data(#"{"phase": "putBack"}"#.utf8)))
        XCTAssertTrue(afterAPowerCut.saysTheLastShareDidNotFinish)
        let afterACancel: PlanShareBefore = try XCTUnwrap(
            PlanShareBefore.from(Data(#"{"phase": "putBack", "cancelled": true}"#.utf8))
        )
        XCTAssertFalse(afterACancel.saysTheLastShareDidNotFinish)
        for phase in ["asking", "sending", "closing"] {
            let before: PlanShareBefore = try XCTUnwrap(PlanShareBefore.from(Data("{\"phase\": \"\(phase)\"}".utf8)))
            XCTAssertFalse(before.saysTheLastShareDidNotFinish, phase)
        }
    }

    func testALineThatIsNotAStepIsNone() {
        let lines: [String] = [
            "PLANTOIR_PLAN_STEP: SNC2D sending\r", "PLANTOIR_PLAN_STEP: SNC2D flying", "PLANTOIR_PLAN_STEP: sending",
        ]
        XCTAssertEqual(PlanShareStep.steps(in: lines), [.sending])
    }

    // MARK: - Tests: what is said

    func testTheSheetsLines() {
        XCTAssertEqual(PlanSharing.statusLines(steps: [], isPuttingBack: false), [])
        XCTAssertEqual(PlanSharing.statusLines(steps: [.sending], isPuttingBack: false), [PlanSharingWording.sendingThePlans])
        XCTAssertEqual(
            PlanSharing.statusLines(steps: [.sending, .tooLateToCancel, .closingOlderCopy], isPuttingBack: false),
            [PlanSharingWording.closingOlderCopy]
        )
        XCTAssertEqual(PlanSharing.statusLines(steps: [.sending], isPuttingBack: true), [PlanSharingWording.puttingBack])
        XCTAssertEqual(
            PlanSharing.statusLines(steps: [.puttingBack, .newVersionWasLive], isPuttingBack: true),
            [PlanSharingWording.puttingBack, PlanSharingWording.puttingBackMinute]
        )
    }

    func testWhatMayBeOpenIsSaidByWhatWasShared() {
        let open: PlanSharing.Notice = PlanSharing.notPutBackNotice(askedForProtection: false, inTheSheet: true)
        XCTAssertEqual(open.title, "Plantoir could not put the unit plans back as they were.")
        XCTAssertEqual(open.lines, [
            "The new version may be open to anyone with the address.",
            "Plantoir could not reach Cloudflare. Check that this computer is online, then choose Try Again.",
            "Plantoir also tries again every few minutes while it is open.",
        ])
        let protected: PlanSharing.Notice = PlanSharing.notPutBackNotice(askedForProtection: true, inTheSheet: false)
        XCTAssertEqual(protected.lines, [
            "Anyone who has the password may see the new version.",
            "Plantoir tries again every few minutes while it is open. To try now, choose Try Again.",
        ])
    }

    // MARK: - Tests: Cancel

    /// Cancel ends the share, and the same sheet puts everything back with
    /// Cancel grey, and closes by itself.
    func testCancelPutsTheShareBackAndTheSheetCloses() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"echo '{"phase": "putBack", "cancelled": true}' > "$before"; exit 0"#
        ))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        XCTAssertFalse(planRunner.cancelIsGrey)
        XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.sendingThePlans])

        planRunner.cancel()
        XCTAssertTrue(planRunner.cancelIsGrey)
        XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.puttingBack])
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .puttingBack)
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertTrue(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"), "the course is held throughout")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()

        XCTAssertEqual(asked().last, "SNC2D --plans --put-back --cancelled --year 2026 --non-interactive")
        XCTAssertEqual(asked().count, 2)
        XCTAssertEqual(planRunner.stopping, .no)
        XCTAssertFalse(planRunner.isShowingSheet)
        XCTAssertFalse(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"))
    }

    /// Cloudflare cannot be reached: the sheet stays, says so, and its Try
    /// Again puts things back.
    func testASheetThatCouldNotPutThingsBackSaysSoAndTriesAgain() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"if [ -e online ]; then echo '{"phase": "putBack", "cancelled": true}' > "$before"; exit 0; fi; exit 1"#
        ))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .notPutBack)
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertEqual(planRunner.notPutBackNotice, PlanSharing.notPutBackNotice(askedForProtection: false, inTheSheet: true))

        try Data().write(to: folder.appendingPathComponent("online"))
        planRunner.tryPuttingBackAgain()
        XCTAssertNil(planRunner.notPutBackNotice)
        XCTAssertTrue(planRunner.cancelIsGrey)
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertFalse(planRunner.isShowingSheet)
    }

    /// A Cancel that came just too late: the share is finished, and the sheet
    /// stays to say so rather than close as if it had been taken back.
    func testACancelThatCameTooLateLeavesTheSheetToSayItIsShared() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"echo "PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel"; rm "$before"; exit 0"#
        ))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertEqual(planRunner.stopping, .no)
        XCTAssertFalse(planRunner.runner.wasCancelled)
    }

    /// Once the new version is proved the share can no longer be stopped.
    func testCancelIsGreyFromTheProof() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: "exit 0"))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.runner.receiveOutput("PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel\r\nPLANTOIR_PLAN_STEP: SNC2D closingOlderCopy\r\n")
        XCTAssertTrue(planRunner.cancelIsGrey)
        XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.closingOlderCopy])
        planRunner.cancel()
        XCTAssertEqual(planRunner.stopping, .no, "a Cancel that cannot work does nothing")
        XCTAssertTrue(planRunner.runner.isRunning)
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(asked().count, 1, "nothing is put back")
    }

    /// A Stop Sharing is not put back, and its question does not promise it.
    func testAStopSharingKeepsItsOwnSentence() {
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.choice = .stop
        XCTAssertEqual(planRunner.stopMessage, ShareStopWording.messageForOtherPlanWork)
        XCTAssertEqual(planRunner.statusLines, [])
        planRunner.choice = .removePassword
        XCTAssertNil(planRunner.stopMessage)
    }
}
