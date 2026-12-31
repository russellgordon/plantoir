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
        // A last name is saved, so a share asks for none before it starts.
        let secrets: URL = folder.appendingPathComponent("courses/.internal", isDirectory: true)
        try FileManager.default.createDirectory(at: secrets, withIntermediateDirectories: true)
        try Data(#"{"teacher_last_name": "quillfeather"}"#.utf8).write(to: secrets.appendingPathComponent("profile.json"))
        try Data(#"{"course_code": "SNC2D"}"#.utf8)
            .write(to: courseDirectory.appendingPathComponent("course_config.json"))
        return Course(
            code: "SNC2D", directoryURL: courseDirectory,
            configuration: try CourseConfiguration(
                contentsOf: courseDirectory.appendingPathComponent("course_config.json")
            )
        )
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
        XCTAssertFalse(try XCTUnwrap(found[2026]).looksOnceMore)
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
        XCTAssertEqual(PlanSharing.statusLines(steps: [], isPuttingBack: false, isAShare: false), [])
        XCTAssertEqual(PlanSharing.statusLines(steps: [.sending], isPuttingBack: false, isAShare: false), [PlanSharingWording.sendingThePlans])
        XCTAssertEqual(
            PlanSharing.statusLines(steps: [.sending, .tooLateToCancel, .closingOlderCopy], isPuttingBack: false, isAShare: false),
            [PlanSharingWording.closingOlderCopy]
        )
        XCTAssertEqual(PlanSharing.statusLines(steps: [.sending], isPuttingBack: true, isAShare: false), [PlanSharingWording.puttingBack])
        XCTAssertEqual(
            PlanSharing.statusLines(steps: [.puttingBack, .newVersionWasLive], isPuttingBack: true, isAShare: false),
            [PlanSharingWording.puttingBack, PlanSharingWording.puttingBackMinute]
        )
    }

    func testWhatMayBeOpenIsSaidByWhatWasShared() {
        let open: PlanSharing.Notice = PlanSharing.notPutBackNotice(
            askedForProtection: false, inTheSheet: true, cause: .cloudflare
        )
        XCTAssertEqual(open.title, "Plantoir could not put the unit plans back as they were.")
        XCTAssertEqual(open.lines, [
            "The new version may be open to anyone with the address.",
            "Plantoir could not reach Cloudflare. Check that this computer is online, then choose Try Again.",
            "Plantoir also tries again every few minutes while it is open.",
        ])
        let protected: PlanSharing.Notice = PlanSharing.notPutBackNotice(
            askedForProtection: true, inTheSheet: false, cause: .cloudflare
        )
        XCTAssertEqual(protected.lines, [
            "Anyone who has the password may see the new version.",
            "Plantoir tries again every few minutes while it is open. To try now, choose Try Again.",
        ])
    }

    /// Ruling 217.9: when part of the share still runs, the sheet says so and
    /// what to do, and nothing else about trying again. The Mac's sentence is
    /// the contract's own, beside the Windows one.
    func testStillInUseSaysWhatToDoAndNothingElseAboutTryingAgain() throws {
        let macWording: [String: String] = try XCTUnwrap(
            try PlanSharePutBackTests.stopPutsBack()["macWording"] as? [String: String]
        )
        let sentence: String = try XCTUnwrap(macWording["stillInUse"])
        XCTAssertEqual(PlanSharingWording.notPutBackStillInUse, sentence)
        XCTAssertEqual(
            sentence,
            "Something on this Mac is still using them. Restart the Mac, then open Plantoir. It tries again by itself."
        )

        let open: PlanSharing.Notice = PlanSharing.notPutBackNotice(
            askedForProtection: false, inTheSheet: true, cause: .stillInUse
        )
        XCTAssertEqual(open.title, "Plantoir could not put the unit plans back as they were.")
        XCTAssertEqual(open.lines, ["The new version may be open to anyone with the address.", sentence])
        let protected: PlanSharing.Notice = PlanSharing.notPutBackNotice(
            askedForProtection: true, inTheSheet: true, cause: .stillInUse
        )
        XCTAssertEqual(protected.lines, ["Anyone who has the password may see the new version.", sentence])
    }

    /// No other cause says it, and the Planning tab says the same for all.
    func testOnlyStillInUseSaysToRestartAndTheTabSaysTheSameForEveryCause() {
        for cause in PlanSharing.NotPutBackCause.allCases {
            let sheet: PlanSharing.Notice = PlanSharing.notPutBackNotice(
                askedForProtection: false, inTheSheet: true, cause: cause
            )
            XCTAssertEqual(sheet.lines.contains(PlanSharingWording.notPutBackStillInUse), cause == .stillInUse, "\(cause)")
            XCTAssertEqual(sheet.lines.contains(PlanSharingWording.notPutBackAdvice), cause == .cloudflare, "\(cause)")
            XCTAssertEqual(sheet.lines.contains(PlanSharingWording.notPutBackKeepsTrying), cause != .stillInUse, "\(cause)")
            let tab: PlanSharing.Notice = PlanSharing.notPutBackNotice(
                askedForProtection: false, inTheSheet: false, cause: cause
            )
            XCTAssertEqual(tab.lines, [
                "The new version may be open to anyone with the address.",
                "Plantoir tries again every few minutes while it is open. To try now, choose Try Again.",
            ], "\(cause)")
        }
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

    /// The share's end is noticed again while everything is put back: the
    /// putting back goes on, and the course stays held for it.
    func testAnEndNoticedAgainLeavesThePuttingBackAlone() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"read -r _; echo '{"phase": "putBack", "cancelled": true}' > "$before"; exit 0"#
        ))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .puttingBack)

        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .puttingBack, "the putting back was settled before it ended")
        XCTAssertTrue(planRunner.cancelIsGrey)
        XCTAssertTrue(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"), "the course was let go")

        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .no)
        XCTAssertFalse(planRunner.isShowingSheet)
        XCTAssertEqual(asked().count, 2)
    }

    /// An end is settled once: noticed again after the teacher answered the
    /// question a Change Password ends with, it does not ask it again.
    func testAnEndNoticedTwiceIsSettledOnce() async throws {
        let course: Course = try course(launcher: """
            echo "PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting"
            exit 0
            """)
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.start(
            course: course, folder: folder, choice: .changePassword, includeAnswerKeys: false, year: 2026,
            cloudflareAccountID: ""
        )
        XCTAssertTrue(planRunner.runner.isRunning, planRunner.runner.launchProblem ?? "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertTrue(planRunner.isAskingAboutNewPassword)

        // The teacher answers Later, and the same end is noticed again.
        planRunner.isAskingAboutNewPassword = false
        planRunner.finished()
        XCTAssertFalse(planRunner.isAskingAboutNewPassword, "the question already answered was asked again")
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
        XCTAssertEqual(
            planRunner.notPutBackNotice,
            PlanSharing.notPutBackNotice(askedForProtection: false, inTheSheet: true, cause: .cloudflare)
        )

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

    // MARK: - Tests: Stop Sharing and Change Password (#1153)

    /// A Stop Sharing or a Change Password that waits to be stopped, having
    /// said `steps`, and a putting back that ends as `putBack` says.
    private static func launcherOfOtherWork(steps: [String], putBack: String) -> String {
        var saying: String = ""
        for step in steps {
            saying += "echo \"PLANTOIR_PLAN_STEP: SNC2D \(step)\"\n"
        }
        return """
            before=courses/SNC2D/.cloudflare_sites/plans-2026.before
            echo "$*" >> asked.txt
            case " $* " in
              *" --put-back "*)
                \(putBack) ;;
            esac
            \(saying)
            echo READY
            trap 'exit 130' INT
            read -r _
            exit 0
            """
    }

    private func startOtherWork(_ choice: PlanSharing.Choice, on planRunner: PlanShareRunner, course: Course) async throws {
        planRunner.start(
            course: course, folder: folder, choice: choice, includeAnswerKeys: false, year: 2026, cloudflareAccountID: ""
        )
        XCTAssertTrue(planRunner.runner.isRunning, planRunner.runner.launchProblem ?? "")
        let deadline: Date = Date().addingTimeInterval(20)
        while !planRunner.runner.transcript.lines.contains("READY") && Date() < deadline {
            await Task.yield()
        }
        XCTAssertTrue(planRunner.runner.transcript.lines.contains("READY"))
    }

    func testEveryCaseOfACancelledStopSharingOrChangePassword() async throws {
        let rules: [String: Any] = try PlanSharePutBackTests.stopPutsBack()
        let section: [String: Any] = try XCTUnwrap(rules["otherPlanWork"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 5)
        for testCase in cases {
            let what: String = "\(testCase)"
            try? FileManager.default.removeItem(at: folder.appendingPathComponent("asked.txt"))
            let choice: PlanSharing.Choice = testCase["choice"] as? String == "stop" ? .stop : .changePassword
            let course: Course = try course(launcher: PlanSharePutBackTests.launcherOfOtherWork(
                steps: try XCTUnwrap(testCase["steps"] as? [String]), putBack: "exit 0"
            ))
            let planRunner: PlanShareRunner = PlanShareRunner()
            try await startOtherWork(choice, on: planRunner, course: course)
            XCTAssertEqual(planRunner.cancelIsGrey, testCase["cancelIsGrey"] as? Bool, what)
            planRunner.cancel()
            let after: String = try XCTUnwrap(testCase["afterCancel"] as? String)
            if after == "cannotBePressed" {
                XCTAssertEqual(planRunner.stopping, .no, what)
                XCTAssertTrue(planRunner.runner.isRunning, what)
                planRunner.runner.send(line: "")
                _ = await planRunner.runner.waitUntilFinished()
                planRunner.finished()
                XCTAssertEqual(asked().count, 1, what)
                XCTAssertTrue(planRunner.isShowingSheet, what)
                continue
            }
            XCTAssertTrue(planRunner.cancelIsGrey, what)
            XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.puttingBack], what)
            _ = await planRunner.runner.waitUntilFinished()
            planRunner.finished()
            if after == "putBack" {
                XCTAssertEqual(planRunner.stopping, .puttingBack, what)
                XCTAssertTrue(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"), what)
                _ = await planRunner.runner.waitUntilFinished()
                planRunner.finished()
                XCTAssertEqual(asked().last, "SNC2D --plans --put-back --cancelled --year 2026 --non-interactive", what)
            }
            XCTAssertEqual(asked().count, after == "putBack" ? 2 : 1, what)
            XCTAssertEqual(planRunner.stopping, .no, what)
            XCTAssertFalse(planRunner.isShowingSheet, what)
            XCTAssertFalse(planRunner.isAskingAboutNewPassword, what)
            XCTAssertFalse(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"), what)
        }
    }

    /// The Cancel met the delete on its way: the stop is finished, and the
    /// sheet stays to say how it ended.
    func testACancelThatMetTheDeleteLeavesTheSheetToSayItStopped() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcherOfOtherWork(
            steps: ["handedOver"],
            putBack: #"echo "PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel"; exit 0"#
        ))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startOtherWork(.stop, on: planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertEqual(planRunner.stopping, .no)
        XCTAssertEqual(planRunner.statusLines, [])
        XCTAssertFalse(planRunner.runner.wasCancelled)
    }

    /// The file says the delete is on its way before the line can be read.
    /// One left by an earlier stop says nothing of this one.
    func testCancelIsGreyFromTheFileOfAStopSharing() async throws {
        let planRunner: PlanShareRunner = PlanShareRunner()
        let course: Course = try course(launcher: PlanSharePutBackTests.launcherOfOtherWork(
            steps: ["handedOver"], putBack: "exit 0"
        ))
        try await startOtherWork(.stop, on: planRunner, course: course)
        XCTAssertFalse(planRunner.cancelIsGrey)
        try Data(#"{"phase": "stopping"}"#.utf8).write(
            to: PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        )
        XCTAssertTrue(planRunner.cancelIsGrey)
        planRunner.runner.planShareSteps = []
        XCTAssertFalse(planRunner.cancelIsGrey, "the website builder has not been given the work")
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
    }

    // MARK: - Tests: a share that puts itself back (ruling 204)

    /// While the share itself puts something back, the sheet says so and
    /// Cancel is grey; once it sends, Cancel works again.
    func testAShareThatPutsItselfBackSaysSo() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: "exit 0"))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.runner.receiveOutput("PLANTOIR_PLAN_STEP: SNC2D puttingBack\r\nPLANTOIR_PLAN_STEP: SNC2D newVersionWasLive\r\n")
        XCTAssertTrue(planRunner.cancelIsGrey)
        XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.puttingBack, PlanSharingWording.puttingBackMinute])
        planRunner.runner.receiveOutput("PLANTOIR_PLAN_STEP: SNC2D sending\r\n")
        XCTAssertFalse(planRunner.cancelIsGrey)
        XCTAssertEqual(planRunner.statusLines, [PlanSharingWording.sendingThePlans])
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        // It failed, and its file still says `sending`: nobody pressed
        // Cancel, and the sheet still says what is true and offers Try Again.
        XCTAssertEqual(planRunner.stopping, .notPutBack)
        XCTAssertNotNil(planRunner.notPutBackNotice)
        XCTAssertTrue(PlanShareRunner.sharesUnderWay.isEmpty)
    }

    // MARK: - Tests: Quit Anyway

    /// Quit Anyway ends the share and puts everything back before the app
    /// goes, without waiting out the minute.
    func testAQuitPutsTheShareBackFirst() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"echo '{"phase": "putBack", "cancelled": true}' > "$before"; exit 0"#
        ))
        XCTAssertFalse(PlanShareRunner.aQuitPutsSomethingBack(reason: .theTeacherAskedToQuit))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        XCTAssertTrue(PlanShareRunner.aQuitPutsSomethingBack(reason: .theTeacherAskedToQuit))
        XCTAssertFalse(PlanShareRunner.aQuitPutsSomethingBack(reason: .theMacIsLoggingOutOrShuttingDown))
        await PlanShareRunner.putBackEveryShareForAQuit()
        XCTAssertEqual(asked().last, "SNC2D --plans --put-back --cancelled --do-not-wait --year 2026 --non-interactive")
        XCTAssertEqual(asked().count, 2)
        XCTAssertEqual(PlanShareBefore.read(courseDirectory: course.directoryURL, year: 2026)?.phase, .putBack)
        XCTAssertTrue(PlanShareRunner.sharesUnderWay.isEmpty)
        // The share bar notices the same end late: nothing more is run.
        planRunner.finished()
        XCTAssertEqual(asked().count, 2)
    }

    /// A share past its point of no return is not taken back by a quit, nor
    /// waited for.
    func testAQuitLeavesAShareThatIsPastTakingBack() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: "exit 0"))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.runner.receiveOutput("PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel\r\n")
        XCTAssertTrue(PlanShareRunner.anyShareIsPastTakingBack)
        XCTAssertFalse(PlanShareRunner.aQuitPutsSomethingBack(reason: .theTeacherAskedToQuit))
        await PlanShareRunner.putBackEveryShareForAQuit()
        XCTAssertTrue(planRunner.runner.isRunning)
        XCTAssertEqual(asked().count, 1)
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
    }

    /// The quit asks the shares to be put back, after its question.
    func testTheQuitWaitsForThePuttingBack() throws {
        let delegate: String = try AccessibilityNamesTests.source("App/AppDelegate.swift")
        XCTAssertTrue(delegate.contains("PlanShareRunner.aQuitPutsSomethingBack(reason: reason)"))
        XCTAssertTrue(delegate.contains("if waitsForWork || putsSharesBack {"))
        XCTAssertTrue(delegate.contains("await PlanShareRunner.putBackEveryShareForAQuit()"))
    }

    // MARK: - Tests: the later tries

    func testEveryLaterTryCase() throws {
        let rules: [String: Any] = try XCTUnwrap(try PlanSharePutBackTests.stopPutsBack()["laterTries"] as? [String: Any])
        XCTAssertEqual(rules["everyMinutes"] as? Int, PlanAddressLook.everyMinutes)
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 5)
        for testCase in cases {
            let phase: String = try XCTUnwrap(testCase["phase"] as? String)
            let looksOnceMore: Bool = try XCTUnwrap(testCase["lookOnceMore"] as? Bool)
            let before: PlanShareBefore = try XCTUnwrap(
                PlanShareBefore.from(Data("{\"phase\": \"\(phase)\", \"lookOnceMore\": \(looksOnceMore)}".utf8))
            )
            XCTAssertEqual(before.isDue(isTheOpening: true), testCase["atTheOpening"] as? Bool, phase)
            XCTAssertEqual(before.isDue(isTheOpening: false), testCase["later"] as? Bool, phase)
        }
    }

    /// A reference course is never shared, so nothing of one is due, whatever
    /// a file in it says (#1181).
    func testNoYearOfAReferenceCourseIsDue() throws {
        let rules: [String: Any] = try XCTUnwrap(try PlanSharePutBackTests.stopPutsBack()["laterTries"] as? [String: Any])
        let ofReferenceCourses: [String: Any] = try XCTUnwrap(rules["referenceCourses"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(ofReferenceCourses["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 6)
        let course: Course = try course(launcher: "exit 1")
        let before: URL = PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        for testCase in cases {
            let phase: String = try XCTUnwrap(testCase["phase"] as? String)
            let looksOnceMore: Bool = try XCTUnwrap(testCase["lookOnceMore"] as? Bool)
            let isTheOpening: Bool = try XCTUnwrap(testCase["isTheOpening"] as? Bool)
            let isDue: Bool = try XCTUnwrap(testCase["due"] as? Bool)
            course.configuration.keptForReference = try XCTUnwrap(testCase["keptForReference"] as? Bool)
            try Data("{\"phase\": \"\(phase)\", \"lookOnceMore\": \(looksOnceMore)}".utf8).write(to: before)
            var expected: [Int] = []
            if isDue {
                expected.append(2026)
            }
            XCTAssertEqual(
                PlanShareLaterTries.yearsDue(course, isTheOpening: isTheOpening), expected, "\(testCase)"
            )
        }
    }

    /// A copy made before #1181 still holds the file: no round runs anything
    /// for it, and nothing is on the trail.
    func testARoundRunsNothingForAReferenceCourse() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: "exit 1"))
        course.configuration.keptForReference = true
        let before: URL = PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        try Data(#"{"phase": "sending", "asked": "open"}"#.utf8).write(to: before)
        let tries: PlanShareLaterTries = PlanShareLaterTries()
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: true)
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: false)
        XCTAssertEqual(asked(), [])
        XCTAssertEqual(tries.triesEnded, 0)
    }

    /// The file and one waiting are not in a reference copy, for any year;
    /// a name of another shape is left alone (#1181).
    func testAReferenceCopyHasNoShareWaiting() throws {
        let beforeFile: [String: Any] = try XCTUnwrap(try PlanSharePutBackTests.stopPutsBack()["beforeFile"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(beforeFile["inAReferenceCopy"] as? [String: Any])
        let found: [String] = try XCTUnwrap(rule["found"] as? [String])
        let left: [String] = try XCTUnwrap(rule["left"] as? [String])
        XCTAssertEqual(found.count, 5)
        let markers: URL = folder.appendingPathComponent(PlanSharing.markerFolderName, isDirectory: true)
        try FileManager.default.createDirectory(at: markers, withIntermediateDirectories: true)
        for name in found {
            try Data(#"{"phase": "sending"}"#.utf8).write(to: markers.appendingPathComponent(name))
        }
        XCTAssertEqual(PlanSharing.releasePlanMarkers(courseDirectory: folder), 0)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: markers.path).sorted(), left)
    }

    /// As the folder opens, and again each round until it is put back, with
    /// no sheet; then nothing more is run.
    func testAStoppedShareIsPutBackByTheLaterTries() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"if [ -e online ]; then echo '{"phase": "putBack"}' > "$before"; exit 0; fi; exit 1"#
        ))
        let before: URL = PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        try Data(#"{"phase": "sending", "asked": "open"}"#.utf8).write(to: before)
        let tries: PlanShareLaterTries = PlanShareLaterTries()
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: true)
        XCTAssertEqual(PlanShareBefore.from(try Data(contentsOf: before))?.phase, .sending)
        XCTAssertEqual(asked(), ["SNC2D --plans --put-back --year 2026 --non-interactive"])

        try Data().write(to: folder.appendingPathComponent("online"))
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: false)
        XCTAssertEqual(PlanShareBefore.from(try Data(contentsOf: before))?.phase, .putBack)
        XCTAssertEqual(asked().count, 2)
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: false)
        XCTAssertEqual(asked().count, 2, "nothing is due any more")
        XCTAssertEqual(tries.triesEnded, 2)
        XCTAssertNil(tries.courseFolder)
        XCTAssertFalse(CourseActivity.courseIsBusy(folderPath: folder.path, courseCode: "SNC2D"))
    }

    /// A share under way has the same file beside its marker: it is left be.
    func testNoLaterTryStartsWhileAShareRuns() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: "exit 0"))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        await PlanShareLaterTries().round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: true)
        XCTAssertEqual(asked().count, 1)
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
    }

    /// The window makes the tries before each look, as its folder opens and
    /// after each rest.
    func testTheWindowsWatchMakesTheTries() async throws {
        let window: String = try AccessibilityNamesTests.source("Views/MainWindowView.swift")
        XCTAssertTrue(window.contains("await PlanShareLaterTries.shared.round("))
        let bar: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareBar.swift")
        XCTAssertTrue(bar.contains("PlanShareLaterTries.shared.courseFolder == course.directoryURL.path"))

        var openings: [Bool] = []
        await PlanShareWatcher().watch(
            folder: folder, courses: { return [] },
            asking: { return PlanAddressAskingOverHTTPS(cloudflareAccountID: "") },
            puttingBack: { (isTheOpening: Bool) in
                openings.append(isTheOpening)
            },
            rest: {
                if openings.count == 3 {
                    throw CancellationError()
                }
            }
        )
        XCTAssertEqual(openings, [true, false, false])
    }

    // MARK: - Tests: what is still true (the review of 2026-12-23)

    /// Cancels a share whose putting back ends as `putBack` says, and leaves
    /// the sheet open saying it could not be put back.
    private func aSheetThatCouldNotPutThingsBack(putBack: String) async throws -> (runner: PlanShareRunner, course: Course) {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(putBack: putBack))
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertEqual(planRunner.stopping, .notPutBack)
        XCTAssertTrue(planRunner.isShowingSheet)
        return (runner: planRunner, course: course)
    }

    /// A program of the share is still in the way: Cloudflare was not asked
    /// anything, so the sheet does not say that it could not be reached. The
    /// next run that does fail to reach it says so.
    func testSomethingStillInTheWayIsNotBlamedOnCloudflare() async throws {
        let outcomes: [String: Any] = try XCTUnwrap(try PlanSharePutBackTests.stopPutsBack()["outcomes"] as? [String: Any])
        XCTAssertEqual(
            outcomes["marker"] as? String,
            PlanSharing.putBackPrefix + " <CODE> <year> <outcome> [mayOpen:anyone|password] [cause:stillInUse]"
        )
        let sheet: (runner: PlanShareRunner, course: Course) = try await aSheetThatCouldNotPutThingsBack(
            putBack: "cause=' cause:stillInUse'; if [ -e gone ]; then cause=''; fi; "
                + "echo \"PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 notPutBack mayOpen:anyone$cause\"; exit 1"
        )
        XCTAssertEqual(
            sheet.runner.notPutBackNotice?.lines, [PlanSharingWording.notPutBackOpen, PlanSharingWording.notPutBackStillInUse]
        )
        try Data().write(to: folder.appendingPathComponent("gone"))
        sheet.runner.tryPuttingBackAgain()
        _ = await sheet.runner.runner.waitUntilFinished()
        sheet.runner.finished()
        XCTAssertEqual(sheet.runner.stopping, .notPutBack)
        XCTAssertEqual(sheet.runner.notPutBackNotice?.lines, [
            PlanSharingWording.notPutBackOpen, PlanSharingWording.notPutBackAdvice, PlanSharingWording.notPutBackKeepsTrying,
        ])
    }

    /// Ruling 209.11: Plantoir is putting a stopped share back, or finishing
    /// one, by itself. A quit asks nothing and waits for nothing, and the
    /// file stays for the next opening. An update still waits for it.
    func testAQuitLeavesALaterTryToTheNextOpening() async throws {
        let course: Course = try course(launcher: "read -r _\nexit 1\n")
        let before: URL = PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        for phase in ["sending", "closing"] {
            try Data("{\"phase\": \"\(phase)\"}".utf8).write(to: before)
            let tries: PlanShareLaterTries = PlanShareLaterTries()
            let round: Task<Void, Never> = Task { @MainActor in
                await tries.round(folder: self.folder, courses: [course], cloudflareAccountID: "", isTheOpening: true)
            }
            while PlanShareRunner.sharesUnderWay.first?.runner.isRunning != true {
                await Task.yield()
            }
            XCTAssertNil(QuitConfirmation.workUnderWay(), phase)
            XCTAssertFalse(PlanShareRunner.aQuitPutsSomethingBack(reason: .theTeacherAskedToQuit), phase)
            XCTAssertFalse(PlanShareRunner.anyShareIsPastTakingBack, phase)
            await PlanShareRunner.putBackEveryShareForAQuit()
            XCTAssertEqual(PlanShareRunner.sharesUnderWay.first?.runner.isRunning, true, phase)
            XCTAssertNotNil(UpdateGate.workUnderWay(
                publishes: CourseActivity.activePublishes, previewBuilds: [], previews: [], otherCopies: [], leases: []
            ), phase)
            PlanShareRunner.sharesUnderWay.first?.runner.send(line: "")
            await round.value
            XCTAssertTrue(FileManager.default.fileExists(atPath: before.path), phase)
        }
    }

    /// Try Again is the teacher's own, and is asked about. It finishes a share
    /// past its point of no return here, and its launcher has not said so
    /// yet: the question does not promise the plans stay as they were (M1).
    func testAQuitDuringTryAgainSaysTheShareIsFinishedNextTime() async throws {
        let course: Course = try course(launcher: "read -r _\nexit 1\n")
        try Data(#"{"phase": "closing"}"#.utf8).write(
            to: PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        )
        let planRunner: PlanShareRunner = PlanShareRunner()
        XCTAssertTrue(planRunner.putBack(
            course: course, folder: folder, year: 2026, cloudflareAccountID: "", showsTheSheet: true
        ))
        XCTAssertEqual(planRunner.runner.planShareSteps, [])
        XCTAssertEqual(QuitConfirmation.workUnderWay(), "sharing the unit plans of SNC2D")
        XCTAssertEqual(QuitConfirmation.explanation(), QuitConfirmation.shareMessagePastTakingBack)
        XCTAssertFalse(PlanShareRunner.aQuitPutsSomethingBack(reason: .theTeacherAskedToQuit))
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
    }

    /// M1, after a Cancel that came just too late: nothing says it is being
    /// put back, before the putting back's first line as well.
    func testACancelThatCameTooLateNeverSaysItIsPuttingBack() async throws {
        let course: Course = try course(launcher: """
            before=courses/SNC2D/.cloudflare_sites/plans-2026.before
            case " $* " in
              *" --put-back "*)
                read -r _
                echo "PLANTOIR_PLAN_STEP: SNC2D tooLateToCancel"; rm "$before"; exit 0 ;;
            esac
            echo '{"phase": "sending", "asked": "open"}' > "$before"
            echo "PLANTOIR_PLAN_STEP: SNC2D sending"
            read -r _
            exit 1
            """)
        let planRunner: PlanShareRunner = PlanShareRunner()
        try await startAShare(planRunner, course: course)
        planRunner.cancel()
        _ = await planRunner.runner.waitUntilFinished()
        // What the share wrote just before the Cancel reached it.
        try Data(#"{"phase": "closing"}"#.utf8).write(
            to: PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        )
        planRunner.finished()
        XCTAssertTrue(planRunner.runner.isRunning)
        XCTAssertEqual(planRunner.runner.planShareSteps, [])
        XCTAssertTrue(planRunner.isPastTakingBack)
        XCTAssertEqual(planRunner.statusLines, [])
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertTrue(planRunner.isShowingSheet, "it is shared, and the sheet says so")
    }

    /// A new share started over an earlier one still to be finished is not
    /// itself past anything: its Cancel works.
    func testANewShareIsNotPastTakingBackForAnEarlierOnesFile() async throws {
        let course: Course = try course(launcher: "read -r _\nexit 0\n")
        try Data(#"{"phase": "closing"}"#.utf8).write(
            to: PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        )
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.start(
            course: course, folder: folder, choice: .removePassword, includeAnswerKeys: false, year: 2026,
            cloudflareAccountID: ""
        )
        XCTAssertTrue(planRunner.runner.isRunning)
        XCTAssertFalse(planRunner.cancelIsGrey)
        planRunner.runner.send(line: "")
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
    }

    /// M2: a later try puts the share back while the sheet that could not is
    /// still open: the sheet stops saying so, and closes.
    func testTheOpenSheetHearsOfALaterTry() async throws {
        let sheet: (runner: PlanShareRunner, course: Course) = try await aSheetThatCouldNotPutThingsBack(
            putBack: #"if [ -e online ]; then echo '{"phase": "putBack", "cancelled": true}' > "$before"; exit 0; fi; exit 1"#
        )
        let tries: PlanShareLaterTries = PlanShareLaterTries()
        await tries.round(folder: folder, courses: [sheet.course], cloudflareAccountID: "", isTheOpening: false)
        sheet.runner.lookAgain()
        XCTAssertNotNil(sheet.runner.notPutBackNotice, "a try that failed changes nothing")
        XCTAssertTrue(sheet.runner.isShowingSheet)

        try Data().write(to: folder.appendingPathComponent("online"))
        await tries.round(folder: folder, courses: [sheet.course], cloudflareAccountID: "", isTheOpening: false)
        sheet.runner.lookAgain()
        XCTAssertNil(sheet.runner.notPutBackNotice)
        XCTAssertFalse(sheet.runner.isShowingSheet)
        XCTAssertNil(sheet.runner.runner.lastExitCode, "no \"Something went wrong\" as the sheet closes")
    }

    /// M2's twin (#1087): the look saw the address closed, and the sheet that
    /// said it may still be open stops saying so, and closes.
    func testTheOpenSheetHearsThatTheAddressHasClosed() async throws {
        let marker: String = #"{"address": "https://x.pages.dev/", "state": "stopping", "asked": "open", "stillOpen": ["https://x.pages.dev/"]}"#
        let course: Course = try course(launcher: """
            echo "PLANTOIR_PLAN_STOPPED: SNC2D 2026 https://x.pages.dev/ unconfirmed"
            exit 1
            """)
        let markerURL: URL = PlanSharing.markerURL(courseDirectory: course.directoryURL, year: 2026)
        try Data(marker.utf8).write(to: markerURL)
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.start(
            course: course, folder: folder, choice: .stop, includeAnswerKeys: false, year: 2026, cloudflareAccountID: ""
        )
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        XCTAssertNotNil(planRunner.runner.planStillOpenNotice)

        planRunner.lookAgain()
        XCTAssertNotNil(planRunner.runner.planStillOpenNotice, "the marker still says so")
        XCTAssertTrue(planRunner.isShowingSheet)

        try FileManager.default.removeItem(at: markerURL)
        planRunner.lookAgain()
        XCTAssertNil(planRunner.runner.planStillOpenNotice)
        XCTAssertFalse(planRunner.isShowingSheet)
        XCTAssertNil(planRunner.runner.lastExitCode, "no \"Something went wrong\" as the sheet closes")
    }

    /// A sheet that says neither is left alone by a look or a try.
    func testAnotherEndingsSheetStaysOpen() async throws {
        let course: Course = try course(launcher: "exit 1\n")
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.start(
            course: course, folder: folder, choice: .shareAgain, includeAnswerKeys: false, year: 2026, cloudflareAccountID: ""
        )
        _ = await planRunner.runner.waitUntilFinished()
        planRunner.finished()
        planRunner.lookAgain()
        XCTAssertTrue(planRunner.isShowingSheet)
        XCTAssertEqual(planRunner.runner.lastExitCode, 1)
    }

    /// The sheet's Try Again is grey while a later try has the course.
    func testTheSheetsTryAgainIsGreyDuringALaterTry() async throws {
        let sheet: (runner: PlanShareRunner, course: Course) = try await aSheetThatCouldNotPutThingsBack(
            putBack: "if [ -e waits ]; then read -r _; fi; exit 1"
        )
        XCTAssertFalse(sheet.runner.aLaterTryHasTheCourse)
        try Data().write(to: folder.appendingPathComponent("waits"))
        let round: Task<Void, Never> = Task { @MainActor in
            await PlanShareLaterTries.shared.round(
                folder: self.folder, courses: [sheet.course], cloudflareAccountID: "", isTheOpening: false
            )
        }
        while PlanShareRunner.sharesUnderWay.first?.runner.isRunning != true {
            await Task.yield()
        }
        XCTAssertTrue(sheet.runner.aLaterTryHasTheCourse)
        PlanShareRunner.sharesUnderWay.first?.runner.send(line: "")
        await round.value
        XCTAssertFalse(sheet.runner.aLaterTryHasTheCourse)
    }

    /// The bar, under the open sheet, passes both on to it.
    func testTheBarTellsTheOpenSheetToLookAgain() throws {
        let bar: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareBar.swift")
        for what in ["PlanShareWatcher.shared.noticesCleared", "PlanShareLaterTries.shared.triesEnded"] {
            XCTAssertTrue(bar.contains("""
                    .onChange(of: \(what)) {
                        lookAgain()
                        planRunner.lookAgain()
                    }
            """), what)
        }
        let sheet: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareSteps.swift")
        XCTAssertTrue(sheet.contains(".defaultButton(isEnabled: !planRunner.aLaterTryHasTheCourse)"))
    }

    /// L2, in ruling 274.4's words: a share never proved and put back says
    /// why and what to do, under the line for what did not happen, which is
    /// what was pressed's own. `share_plan.py` prints a paragraph a line.
    func testAShareNeverProvedSaysWhyAndWhatToDo() {
        let printed: String = """
            Sending…
            ❌ Plantoir could not check that the address works, so it put the unit plans back as they were.
               Cloudflare may be slow right now. Try again.
               If it happens again, choose Report a Problem… from the Help menu.
            PLANTOIR_PLAN_REFUSED: SNC2D notAnsweringYet

            """
        let threeParagraphs: String = "Plantoir could not check that the address works, so it put the unit plans back as they were."
            + "\n\nCloudflare may be slow right now. Try again."
            + "\n\nIf it happens again, choose Report a Problem… from the Help menu."
        XCTAssertEqual(FailureExplainer.explanation(in: printed), threeParagraphs)
        let pressed: [(choice: PlanSharing.Choice, wasShared: Bool, says: String)] = [
            (.shareOpen, false, "The unit plans were not shared."),
            (.shareAgain, true, "The unit plans were not shared again. What you shared before is still there."),
            (.changePassword, true, "The password was not changed."),
        ]
        for each in pressed {
            XCTAssertEqual(
                PlanShareOutcome.failure(choice: each.choice, wasShared: each.wasShared, output: printed),
                .failed(says: each.says, why: threeParagraphs), each.choice.rawValue
            )
        }
        XCTAssertEqual(
            PlanShareOutcome.failure(choice: .shareOpen, wasShared: false, output: "<urlopen error timed out>\n" + printed),
            .failed(says: "The unit plans were not shared.", why: threeParagraphs), "they did reach Cloudflare"
        )
    }

    /// The Planning tab keeps its own sentence until the next share.
    func testThePlanningTabKeepsItsOwnSentence() throws {
        let bar: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareBar.swift")
        XCTAssertTrue(bar.contains("Text(PlanSharingWording.putBackAfterStopping)"))
        XCTAssertFalse(bar.contains("addressNotChecked"))
    }

    /// L3: the website builder did not start, so Cloudflare is not blamed; the
    /// builder's own words follow in the sheet.
    func testTheSheetDoesNotBlameCloudflareForTheWebsiteBuilder() async throws {
        let sheet: (runner: PlanShareRunner, course: Course) = try await aSheetThatCouldNotPutThingsBack(
            putBack: "echo \"❌ \(BuilderTrouble.couldNotStartMarker)\"; exit 1"
        )
        XCTAssertEqual(TaskProgressView.builderTrouble(of: sheet.runner.runner), .couldNotStart)
        XCTAssertEqual(sheet.runner.notPutBackNotice?.lines, [
            "The new version may be open to anyone with the address.",
            "Plantoir also tries again every few minutes while it is open.",
        ])
        let panel: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareSteps.swift")
        XCTAssertTrue(panel.contains("""
                    PlanNotPutBackSummary(notice: notPutBackNotice)
                    if let builderTrouble {
                        BuilderTroubleView(trouble: builderTrouble, task: .other)
        """))
    }

    /// Both at once: the builder's own words follow in the sheet and say what
    /// to do, so the notice does not say to restart the Mac.
    func testTheWebsiteBuildersTroubleComesBeforeStillInUse() async throws {
        let sheet: (runner: PlanShareRunner, course: Course) = try await aSheetThatCouldNotPutThingsBack(
            putBack: "echo \"PLANTOIR_PLAN_PUT_BACK: SNC2D 2026 notPutBack mayOpen:anyone cause:stillInUse\"; "
                + "echo \"❌ \(BuilderTrouble.couldNotStartMarker)\"; exit 1"
        )
        XCTAssertTrue(sheet.runner.runner.planShareIsStillInUse)
        XCTAssertEqual(TaskProgressView.builderTrouble(of: sheet.runner.runner), .couldNotStart)
        XCTAssertEqual(
            sheet.runner.notPutBackNotice?.lines, [PlanSharingWording.notPutBackOpen, PlanSharingWording.notPutBackKeepsTrying]
        )
    }

    /// L4: offline, the tries every three minutes leave one pair of lines and
    /// one record, not twenty an hour; the one that works is there too.
    func testOnlyTheFirstFailedLaterTryIsOnTheTrail() async throws {
        let course: Course = try course(launcher: PlanSharePutBackTests.launcher(
            putBack: #"if [ -e online ]; then echo '{"phase": "putBack"}' > "$before"; exit 0; fi; exit 1"#
        ))
        try Data(#"{"phase": "sending", "asked": "open"}"#.utf8).write(
            to: PlanShareBefore.url(courseDirectory: course.directoryURL, year: 2026)
        )
        let tries: PlanShareLaterTries = PlanShareLaterTries()
        for _ in 1...3 {
            await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: false)
        }
        XCTAssertEqual(asked().count, 3)
        XCTAssertEqual(trailLines(saying: "started deploy.sh"), 1)
        XCTAssertEqual(trailLines(saying: "deploy.sh — failed (exit 1)"), 1)
        try Data().write(to: folder.appendingPathComponent("online"))
        await tries.round(folder: folder, courses: [course], cloudflareAccountID: "", isTheOpening: false)
        XCTAssertEqual(trailLines(saying: "deploy.sh — finished"), 1)
    }

    private func trailLines(saying words: String) -> Int {
        var count: Int = 0
        for line in ActivityTrail.store.activityText(includingPrompts: true).split(separator: "\n") {
            if line.contains(words) {
                count += 1
            }
        }
        return count
    }
}
