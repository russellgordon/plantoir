import XCTest
@testable import QuartzTeachers

/// u7-9 of #899: setting a deploy for later and cancelling one are each ONE
/// step (Russell's ruling 23, 2026-11-14: "Setting or cancelling a deploy
/// for later IS a step. It changes something on this computer, not the
/// website: Undo cancels the scheduled deploy and Redo sets it again.").
///
/// The step's one op is the `external` `scheduledDeploy:<label>` target,
/// its value the job's plist and script bytes before and after
/// (`UndoScheduledDeploys`). Undo puts the schedule back as it was: it
/// cancels a new one, sets again a cancelled one while its moment is
/// ahead, and restores a replaced one; Redo does it again. A moment
/// already past is left apart and named, as the rollover's is.
///
/// launchd is always a fake (`FakeLaunchControl`), and the jobs live in
/// folders of the test's own. Every test runs the door LIVE
/// (`JournaledStep.modeOverride`), as u7-21 will.
@MainActor
final class UndoDeployLaterStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let scratch: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-deploy-later-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(scratch)
        listFolder = scratch.appendingPathComponent("list", isDirectory: true)
        root = scratch.appendingPathComponent("working", isDirectory: true)
        let agents: URL = scratch.appendingPathComponent("LaunchAgents", isDirectory: true)
        try FileManager.default.createDirectory(at: agents, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try "#!/usr/bin/env bash\nexit 0\n".write(
            to: root.appendingPathComponent(DeployCommand.scriptName), atomically: true, encoding: .utf8
        )
        ScheduledDeploy.launchAgentsDirectoryOverride = agents
        ScheduledDeploy.scheduledScriptsDirectoryOverride = scratch.appendingPathComponent("scheduled", isDirectory: true)
        ActivityTrail.store = ProblemReportStore(folderURL: scratch.appendingPathComponent("trail", isDirectory: true))
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
    }

    // MARK: - The fixture

    /// ICS3U with one section, deploying to Netlify, in the working folder.
    func course() throws -> Course {
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let values: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "deploy_target": "netlify",
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: data)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    var label: String {
        return ScheduledDeploy.agentLabel(courseCode: "ICS3U", sectionNumber: 1, workingFolder: root)
    }

    var plistURL: URL {
        return ScheduledDeploy.plistURL(label: label)
    }

    var scriptURL: URL {
        return ScheduledDeploy.scriptURL(label: label)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func places(_ launchd: FakeLaunchControl, now: Date = Date()) -> UndoAppPlaces {
        return UndoAppPlaces(schedules: UndoScheduledDeploys(runner: launchd, now: { now }))
    }

    /// A moment `days` ahead, on the minute.
    func ahead(days: Double) -> Date {
        let moment: Date = Date().addingTimeInterval(days * 86_400)
        return Date(timeIntervalSince1970: (moment.timeIntervalSince1970 / 60).rounded(.down) * 60)
    }

    /// Sets a deploy for later from the sheet, through a fake launchd.
    @discardableResult
    func set(_ course: Course, at moment: Date, launchd: FakeLaunchControl = FakeLaunchControl()) -> String? {
        return ScheduledDeploy.scheduleDeploy(
            course: course, sectionNumber: 1, when: moment, workspaceURL: root,
            cloudflareAccountID: "", maker: UndoStepMaker.sheet("scheduleDeploy"), runner: launchd
        )
    }

    /// Cancels it from the sidebar, through a fake launchd.
    @discardableResult
    func cancel(launchd: FakeLaunchControl = FakeLaunchControl()) -> String? {
        return ScheduledDeploy.cancelScheduledDeploy(
            courseCode: "ICS3U", sectionNumber: 1, inWorkingFolder: root,
            maker: UndoStepMaker(madeBy: "menu", action: "cancelScheduledDeploy"), runner: launchd
        )
    }

    /// Every step on the list, in order.
    func steps() throws -> [UndoStep] {
        let fold: UndoFold = try journal().read()
        var result: [UndoStep] = []
        var seq: Int = 1
        while let record = fold.records[seq] {
            result.append(record.step)
            seq += 1
        }
        return result
    }

    /// The one op of a deploy-for-later step, checked to be the only one.
    func theOneExternalOp(of step: UndoStep) -> UndoOp? {
        XCTAssertEqual(step.ops.count, 1, "one op")
        guard let op = step.ops.first else {
            return nil
        }
        XCTAssertEqual(op.knownKind, .external)
        XCTAssertEqual(op.target, UndoScheduledDeploys.target(label: label))
        return op
    }

    /// The value the op family stores for the job on disk now.
    func valueOnDisk() -> UndoJSON? {
        let reading: UndoExternalReading = UndoScheduledDeploys(runner: FakeLaunchControl()).read(
            UndoScheduledDeploys.target(label: label)
        )
        if case .value(let value) = reading {
            return value
        }
        return nil
    }

    // MARK: - Tests

    /// (1) Set from the sheet: ONE step, made by the sheet, whose op takes
    /// the job from not set to its plist and script; Undo removes both and
    /// boots the job out; Redo sets them again, byte for byte. MUST FAIL
    /// while setting writes outside the door (no step).
    func testSettingADeployForLaterIsOneStepThatUndoCancelsAndRedoSetsAgain() throws {
        let course: Course = try course()
        XCTAssertNil(set(course, at: ahead(days: 3)))
        let plistSet: Data = try Data(contentsOf: plistURL)
        let scriptSet: Data = try Data(contentsOf: scriptURL)

        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 1, "one step")
        let step: UndoStep = try XCTUnwrap(made.first)
        XCTAssertEqual(step.action?.key, "scheduleDeploy")
        XCTAssertEqual(step.madeBy, "sheet")
        XCTAssertEqual(step.course, "ICS3U")
        XCTAssertEqual(step.section, 1)
        XCTAssertEqual(step.holds, "section")
        let op: UndoOp? = theOneExternalOp(of: step)
        XCTAssertNil(op?.valueBefore)
        XCTAssertEqual(op?.valueAfter, valueOnDisk())

        let undoing: FakeLaunchControl = FakeLaunchControl()
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places(undoing)), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: scriptURL.path))
        XCTAssertTrue(undoing.bootedOutLabels.contains(label))

        let redoing: FakeLaunchControl = FakeLaunchControl()
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places(redoing)), .redone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: plistURL), plistSet)
        XCTAssertEqual(try Data(contentsOf: scriptURL), scriptSet)
        XCTAssertEqual(redoing.bootstrappedURLs, [plistURL])
    }

    /// (2) Cancel from the sidebar: ONE step, made by the menu, from the
    /// job's bytes to not set; Undo sets it again while its moment is
    /// ahead, byte for byte; Redo cancels it again. MUST FAIL while
    /// cancelling writes outside the door.
    func testCancellingIsOneStepThatUndoSetsAgainWhileItsMomentIsAhead() throws {
        let course: Course = try course()
        XCTAssertNil(set(course, at: ahead(days: 3)))
        let plistSet: Data = try Data(contentsOf: plistURL)
        let scriptSet: Data = try Data(contentsOf: scriptURL)
        let valueSet: UndoJSON? = valueOnDisk()

        let cancelling: FakeLaunchControl = FakeLaunchControl()
        XCTAssertNil(cancel(launchd: cancelling))
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: scriptURL.path))
        XCTAssertTrue(cancelling.bootedOutLabels.contains(label))

        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 2, "the set, then the cancel")
        let step: UndoStep = try XCTUnwrap(made.last)
        XCTAssertEqual(step.action?.key, "cancelScheduledDeploy")
        XCTAssertEqual(step.madeBy, "menu")
        let op: UndoOp? = theOneExternalOp(of: step)
        XCTAssertEqual(op?.valueBefore, valueSet)
        XCTAssertNil(op?.valueAfter)

        let undoing: FakeLaunchControl = FakeLaunchControl()
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places(undoing)), .undone(seq: 2))
        XCTAssertEqual(try Data(contentsOf: plistURL), plistSet)
        XCTAssertEqual(try Data(contentsOf: scriptURL), scriptSet)
        XCTAssertEqual(undoing.bootstrappedURLs, [plistURL])

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places(FakeLaunchControl())), .redone(seq: 2))
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
    }

    /// (3) Setting the same section again REPLACES: the step's before is
    /// the earlier job's bytes, its after the new; Undo boots the new job
    /// out and sets the earlier one again, byte for byte. MUST FAIL when
    /// the replace keeps no earlier job (a before of not set).
    func testUndoOfAReplaceRestoresTheEarlierJob() throws {
        let course: Course = try course()
        XCTAssertNil(set(course, at: ahead(days: 3)))
        let plistEarlier: Data = try Data(contentsOf: plistURL)
        let valueEarlier: UndoJSON? = valueOnDisk()
        XCTAssertNil(set(course, at: ahead(days: 5)))
        XCTAssertNotEqual(try Data(contentsOf: plistURL), plistEarlier)

        let made: [UndoStep] = try steps()
        XCTAssertEqual(made.count, 2)
        let op: UndoOp? = theOneExternalOp(of: try XCTUnwrap(made.last))
        XCTAssertEqual(op?.valueBefore, valueEarlier)
        XCTAssertEqual(op?.valueAfter, valueOnDisk())

        let undoing: FakeLaunchControl = FakeLaunchControl()
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places(undoing)), .undone(seq: 2))
        XCTAssertEqual(try Data(contentsOf: plistURL), plistEarlier)
        XCTAssertTrue(undoing.bootedOutLabels.contains(label), "the newer job is booted out before the earlier is set")
        XCTAssertEqual(undoing.bootstrappedURLs, [plistURL])
    }

    /// (4) Undo of a cancel once the job's moment has gone by: the job is
    /// left off and named as left apart, as the rollover's is, and the
    /// rest of the list moves (the step goes to the redo side). MUST FAIL
    /// when a job for a moment already past is set again.
    func testUndoAfterTheMomentLeavesTheJobApartAndSaysSo() throws {
        let course: Course = try course()
        let moment: Date = ahead(days: 1)
        XCTAssertNil(set(course, at: moment))
        XCTAssertNil(cancel())

        let undoing: FakeLaunchControl = FakeLaunchControl()
        let later: Date = moment.addingTimeInterval(86_400)
        XCTAssertEqual(
            journal().undoNewest(resolveRoot: { _ in self.root }, places: places(undoing, now: later)),
            .undone(seq: 2, leftApart: [UndoScheduledDeploys.target(label: label)])
        )
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
        XCTAssertEqual(undoing.bootstrappedURLs, [])
    }

    /// (5) The built-in assistant's `schedule_deploy` and
    /// `cancel_scheduled_deploy` make the same steps, made by it. MUST FAIL
    /// while its path is not a step.
    func testTheAssistantsSetAndCancelAreTheSameSteps() async throws {
        try await assertSetAndCancelAreSteps(on: .local, madeByPrefix: "builtInAssistant:")
    }

    /// (5b) An outside assistant's set and cancel are made, and are no steps
    /// (#899 M7, Round 27 number 3).
    func testAnOutsideAssistantsSetAndCancelAreNoSteps() async throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: true, surface: .mcp)
        root = made.root
        let before: Int = try steps().count
        let set: AssistToolOutcome = await AssistFixture.run(
            "schedule_deploy", with: ["when": "2030-09-09 06:30"], on: made.runner
        )
        XCTAssertTrue(set.summary.hasPrefix("Scheduled:"), set.summary)
        let cancelled: AssistToolOutcome = await AssistFixture.run("cancel_scheduled_deploy", with: [:], on: made.runner)
        XCTAssertTrue(cancelled.summary.hasPrefix("Cancelled"), cancelled.summary)
        XCTAssertEqual(try steps().count, before)
    }

    /// (5a) The sidebar's Cancel Scheduled Deploy passes a maker, so it is a
    /// step: `cancelScheduledDeploy`'s `maker` defaults to nil (the tidy of
    /// jobs whose moment has passed is not a step), and the sidebar's call
    /// is the teacher's main door to cancel. A source-text pin, in the style
    /// of the other sidebar scans, since the view's call cannot be driven
    /// here. MUST FAIL when the sidebar's maker is taken away.
    func testTheSidebarsCancelIsAStep() throws {
        let sidebar: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        )
        let body: String = SheetConventionScanTests.functionBody(named: "cancelScheduledDeploy", in: sidebar)
        XCTAssertTrue(body.contains("ScheduledDeploy.cancelScheduledDeployOffTheMainActor("), body)
        XCTAssertTrue(
            body.contains("maker: UndoStepMaker(madeBy: \"menu\", action: ScheduledDeploy.cancelActionKey)"),
            "the sidebar's cancel is made as a step by the menu: \(body)"
        )
    }

    /// A `launchctl` that answers only when it is let go, and says which
    /// thread waited for it. On the main thread it answers at once, so a
    /// removal made there fails the test instead of stopping it for ever.
    final class SlowLaunchControl: LaunchControlRunning {

        // MARK: - Stored properties

        private let askedOnTheMainThread: LockedValue<[Bool]> = LockedValue([])
        private let isLetGo: LockedValue<Bool> = LockedValue(false)
        private let gate: NSCondition = NSCondition()

        // MARK: - Computed properties

        /// One answer for each time a job was to be ended.
        var asked: [Bool] {
            return askedOnTheMainThread.value
        }

        // MARK: - Functions

        func bootstrap(plistURL: URL) -> String? {
            return nil
        }

        func bootOut(label: String) {
            let isMain: Bool = Thread.isMainThread
            askedOnTheMainThread.value = askedOnTheMainThread.value + [isMain]
            if isMain {
                return
            }
            gate.lock()
            while !isLetGo.value {
                gate.wait()
            }
            gate.unlock()
        }

        func letGo() {
            gate.lock()
            isLetGo.value = true
            gate.broadcast()
            gate.unlock()
        }
    }

    /// (5b) Remove Scheduled Deploy from the Section menu, in the real
    /// sidebar: `launchctl` is waited for off the main thread, the window
    /// goes on meanwhile with the commands about that schedule greyed, and
    /// they are back once it is done (#1284).
    func testRemovingFromTheMenuNeverWaitsOnTheMainThread() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(hasDeployedBefore: true)
        root = made.root
        XCTAssertEqual(made.course.code, "ICS3U")
        XCTAssertNil(set(made.course, at: ahead(days: 3)))
        let slow: SlowLaunchControl = SlowLaunchControl()
        UndoScheduledDeploys.runnerOverride.value = slow
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        let section: SidebarSelection = .section("ICS3U", 1)
        workspace.selection = section
        let screen: ScreenUnderTest = ScreenUnderTest(showing: SidebarView().environment(workspace))
        defer {
            slow.letGo()
            screen.close()
            UndoScheduledDeploys.runnerOverride.value = nil
        }
        screen.wait("the sidebar is drawn") {
            return !AccessibilityTree(ofWindowTitled: screen.window.title)
                .elements(identifiedAs: "addCourseButton").isEmpty
        }
        XCTAssertEqual(workspace.selectedCourse?.code, "ICS3U")
        // Asked again until it is taken: a command that comes before the
        // window has drawn once is not a change the sidebar can see.
        screen.wait("launchctl is asked") {
            if workspace.scheduledDeploysBeingRemoved.isEmpty && slow.asked.isEmpty {
                workspace.sidebarCommandRequest = SidebarCommandRequest(item: .cancelScheduledDeploy, selection: section)
            }
            return !slow.asked.isEmpty
        }
        XCTAssertEqual(slow.asked, [false], "launchctl was waited for on the main thread")
        XCTAssertEqual(workspace.scheduledDeploysBeingRemoved, [section], "the commands are greyed meanwhile")
        slow.letGo()
        screen.wait("the removal ends") {
            return workspace.scheduledDeploysBeingRemoved.isEmpty
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
        XCTAssertEqual(try steps().last?.action?.key, "cancelScheduledDeploy")
    }

    /// (6) launchd refuses the job as it is set: nothing is recorded and
    /// nothing is left (no plist, no script), and the refusal is said.
    func testALaunchdRefusalRecordsNothingAndChangesNothing() throws {
        let course: Course = try course()
        let refusing: FakeLaunchControl = FakeLaunchControl()
        refusing.bootstrapFailure = "Bootstrap failed: 5: Input/output error"
        let said: String? = set(course, at: ahead(days: 3), launchd: refusing)
        XCTAssertEqual(said, "macOS would not accept the scheduled deploy: Bootstrap failed: 5: Input/output error")
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: scriptURL.path))
        // A refused step is written ahead and closed rolled back, never
        // applied: nothing for Undo to take back.
        let fold: UndoFold = try journal().read()
        var seq: Int = 1
        while let record = fold.records[seq] {
            XCTAssertNotEqual(record.phase, .done, "no step went in")
            seq += 1
        }
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places(FakeLaunchControl())), .nothingToUndo)
    }

    /// (7) The contract's step cases for a deploy set for later, set again
    /// and cancelled (`shared-rules.json` -> `undo.stepCases`), through the
    /// real code: five of them, none failing.
    func testTheContractsDeployLaterStepCases() throws {
        let parent: URL = listFolder.deletingLastPathComponent().appendingPathComponent("step-cases", isDirectory: true)
        let result: (cases: Int, failures: [String]) = try UndoScheduleStepCases.run(under: parent)
        XCTAssertEqual(result.cases, 5)
        XCTAssertEqual(result.failures, [])
    }

    // MARK: - The assistants

    func assertSetAndCancelAreSteps(on surface: AssistToolRunner.Surface, madeByPrefix: String) async throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: true, surface: surface)
        root = made.root
        let before: Int = try steps().count
        let set: AssistToolOutcome = await AssistFixture.run(
            "schedule_deploy", with: ["when": "2030-09-09 06:30"], on: made.runner
        )
        XCTAssertTrue(set.summary.hasPrefix("Scheduled:"), set.summary)
        let cancelled: AssistToolOutcome = await AssistFixture.run("cancel_scheduled_deploy", with: [:], on: made.runner)
        XCTAssertTrue(cancelled.summary.hasPrefix("Cancelled"), cancelled.summary)

        let every: [UndoStep] = try steps()
        XCTAssertEqual(every.count, before + 2, "the set, then the cancel")
        let steps: [UndoStep] = Array(every.suffix(2))
        var keys: [String] = []
        for step in steps {
            keys.append(step.action?.key ?? "")
            XCTAssertTrue((step.madeBy ?? "").hasPrefix(madeByPrefix), step.madeBy ?? "")
            let op: UndoOp? = theOneExternalOp(of: step)
            XCTAssertNotNil(op)
        }
        XCTAssertEqual(keys, ["scheduleDeploy", "cancelScheduledDeploy"])
        XCTAssertNil(steps.first?.ops.first?.valueBefore)
        XCTAssertNil(steps.last?.ops.first?.valueAfter)
    }

    // MARK: - By the app's own places (#1180)

    /// Setting a deploy for later, then cancelling it, each undone and
    /// redone through the Edit menu's own places and each stopped before its
    /// closing line and settled as the app's launch settles it: the job is
    /// as the step says, byte for byte. MUST FAIL with those places unable
    /// to read a deploy set for later.
    func testByTheAppsOwnPlacesASetAndACancelAreUndoneRedoneAndRecovered() async throws {
        UndoScheduledDeploys.runnerOverride.value = FakeLaunchControl()
        defer {
            UndoScheduledDeploys.runnerOverride.value = nil
            UndoKillPoints.hook = nil
        }
        let menu: UndoMovePlaces = UndoMovePlaces(website: FakeWebsiteHost())
        let workingRoot: URL = root
        let nextLaunch: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        let course: Course = try course()
        for cancelling in [false, true] {
            let seq: Int = cancelling ? 2 : 1
            UndoKillPoints.hook = { point in point == .beforeApplied }
            if cancelling {
                _ = cancel()
            } else {
                _ = set(course, at: ahead(days: 3))
            }
            UndoKillPoints.hook = nil
            await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
            let made: UndoStep = try XCTUnwrap(steps().last)
            let before: UndoJSON? = made.ops.first?.valueBefore
            let after: UndoJSON? = made.ops.first?.valueAfter
            XCTAssertNotEqual(before, after)
            XCTAssertEqual(valueOnDisk(), after, "made, stopped")

            XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }, places: menu), .undone(seq: seq))
            XCTAssertEqual(valueOnDisk(), before, "undone")
            XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }, places: menu), .redone(seq: seq))
            XCTAssertEqual(valueOnDisk(), after, "redone")

            UndoKillPoints.hook = { point in point == .beforeUndone }
            XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }, places: menu), .stoppedByATest)
            UndoKillPoints.hook = nil
            await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
            XCTAssertEqual(valueOnDisk(), before, "the Undo, stopped")

            UndoKillPoints.hook = { point in point == .beforeRedone }
            XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }, places: menu), .stoppedByATest)
            UndoKillPoints.hook = nil
            await UndoLaunchRecovery.recover(nextLaunch, resolveRoot: { _ in workingRoot })
            XCTAssertEqual(valueOnDisk(), after, "the Redo, stopped")
            XCTAssertEqual(try journal().read().records[seq]?.phase, .done, "the list is kept")
        }
    }
}
