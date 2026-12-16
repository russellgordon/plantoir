import XCTest
@testable import QuartzTeachers

/// u7-10 of #899 (U7c with U7e): when Plantoir starts, before the Edit menu
/// can offer anything, recovery runs once over the whole list in the mode
/// the switch says, off the main actor, settling every step a process that
/// is gone left in flight (`UndoLaunchRecovery`). The launch hook itself is
/// never run here: the tests drive `UndoLaunchRecovery.start` with their own
/// list and mode, and read `AppDelegate.swift` for the one call.
///
/// The step left in flight is the contract replay's: two pages of section 1
/// published, each written whole, by a process that is gone
/// (`UndoContractReplay.goneProcess`), stopped after the first page's swap.
@MainActor
final class UndoLaunchRecoveryTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var before: [String: Data] = [:]

    var after: [String: Data] = [:]

    var hooksBefore: (couldNotPutBack: ((String, Int?, UndoPhase, Int, [String]) -> Void)?, interrupted: ((String, Int?, UndoPhase, Int, Int) -> Void)?)? = nil

    let said: LinesSaid = LinesSaid()

    /// The whole-course restores of u7-10b's tests, torn down after each.
    var fixtures: [WholeCourseFixture] = []

    /// The folders a killed restore was copied into.
    var killedCopies: [URL] = []

    var setAsideHookBefore: ((String, Int?, UndoPhase, Int, Int, Bool) -> Void)? = nil

    /// Whether this test put its own set-aside hook in.
    var listenedToTheSetAside: Bool = false

    var linesSaid: [String] {
        return said.lines()
    }

    static let pages: [String] = [
        "courses/TST1O/Section 1/Classes/Page 1.md",
        "courses/TST1O/Section 1/Classes/Page 2.md",
    ]

    // MARK: - Setting up

    override func setUp() async throws {
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory.appendingPathComponent("undo-launch-recovery-\(unique)")
        listFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-launch-recovery-list-\(unique)")
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        UndoLaunchRecovery.forgetForATest()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        UndoLaunchRecovery.forgetForATest()
        if let hooksBefore {
            UndoTrailHook.couldNotPutBackLine = hooksBefore.couldNotPutBack
            UndoTrailHook.interruptedLine = hooksBefore.interrupted
        }
        hooksBefore = nil
        if listenedToTheSetAside {
            UndoTrailHook.setAsideByARestoreLine = setAsideHookBefore
        }
        listenedToTheSetAside = false
        setAsideHookBefore = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        for fixture in fixtures {
            fixture.tearDown()
        }
        fixtures = []
        for copy in killedCopies {
            _ = RestoreSwap.removeUnlocking(copy)
        }
        killedCopies = []
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Functions: helpers

    /// The list as the next launch sees it: the process that made the step
    /// is gone.
    func theNextLaunchsList() -> UndoJournal {
        return UndoJournal(folderURL: listFolder, processIsAlive: { process in
            return process.pid != UndoContractReplay.goneProcess.pid
        })
    }

    func resolve() -> @Sendable (UndoWorkingFolder) -> URL? {
        let folder: URL = root
        return { _ in folder }
    }

    func page(_ index: Int) -> Data? {
        return try? Data(contentsOf: root.appendingPathComponent(UndoLaunchRecoveryTests.pages[index]))
    }

    /// Two pages published by a process that then died after the first
    /// page's swap: the first new, the second as it was, the step in flight.
    func leaveAStepInFlight(mode: UndoMode) throws {
        var edits: [(path: String, key: String, line: String)] = []
        for path in UndoLaunchRecoveryTests.pages {
            let pageURL: URL = root.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: pageURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("---\ntitle: \(pageURL.deletingPathExtension().lastPathComponent)\npublish: false\n---\nBody.\n".utf8).write(to: pageURL)
            edits.append((path: path, key: "publish", line: "publish: true"))
            before[path] = try Data(contentsOf: pageURL)
        }
        var changes: [UndoFileChange] = []
        for change in UndoContractReplay.changes(setting: edits, in: root) {
            let whole: Data = (change.after ?? Data()) + Data("A line the step added.\n".utf8)
            changes.append(UndoFileChange(relativePath: change.relativePath, before: change.before, after: whole))
            after[change.relativePath] = whole
        }
        let draft: UndoStepDraft = UndoContractReplay.draft(changes: changes, root: root, action: "publishPages")
        let dying: UndoJournal = UndoJournal(folderURL: listFolder, process: UndoContractReplay.goneProcess)
        UndoKillPoints.hook = { point in point == .beforeSwap(1) }
        let outcome: JournaledWriteOutcome = JournaledWrite.perform(draft, in: dying, mode: mode)
        UndoKillPoints.hook = nil
        XCTAssertEqual(outcome, .stoppedByATest)
        XCTAssertEqual(page(0), after[UndoLaunchRecoveryTests.pages[0]], "the first page was swapped")
        XCTAssertEqual(page(1), before[UndoLaunchRecoveryTests.pages[1]], "the second was not")
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 1, "the step is in flight")
    }

    /// Records which of the two recovery lines are said, and what.
    func listenToTheTrail() {
        hooksBefore = (couldNotPutBack: UndoTrailHook.couldNotPutBackLine, interrupted: UndoTrailHook.interruptedLine)
        let box: LinesSaid = said
        UndoTrailHook.couldNotPutBackLine = { course, section, phase, leftPartWay, keptOriginals in
            box.add("couldNotPutBack: " + UndoTrail.couldNotPutBackLine(
                course: course, section: section, phase: phase, leftPartWay: leftPartWay, keptOriginals: keptOriginals
            ))
        }
        UndoTrailHook.interruptedLine = { course, section, phase, putBack, inTheWay in
            box.add("rolledBack: " + UndoTrail.interruptedLine(
                course: course, section: section, phase: phase, putBack: putBack, inTheWay: inTheWay
            ))
        }
    }

    func phaseOfTheStep() throws -> UndoStepPhase? {
        let fold: UndoFold = try theNextLaunchsList().read()
        for seq in fold.orderedSeqs {
            return fold.records[seq]?.phase
        }
        return nil
    }

    // MARK: - Functions: 1 and 2, settled at launch in the switch's mode

    /// 1. Live: the dead process's step is settled at launch: the first
    /// page put back, nothing in flight. MUST FAIL with no launch recovery.
    func testADeadProcesssStepIsSettledAtLaunchLive() async throws {
        try leaveAStepInFlight(mode: .live)

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve()).value

        XCTAssertEqual(page(0), before[UndoLaunchRecoveryTests.pages[0]], "the first page is put back")
        XCTAssertEqual(page(1), before[UndoLaunchRecoveryTests.pages[1]])
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 0, "nothing left in flight")
        XCTAssertEqual(try phaseOfTheStep(), .rolledBack)
    }

    /// 2. Shadow: recorded, and no page written. MUST FAIL with recovery
    /// run live while the switch is off.
    func testInShadowItIsRecordedAndNoPageIsWritten() async throws {
        try leaveAStepInFlight(mode: .shadow)

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .shadow, resolveRoot: resolve()).value

        XCTAssertEqual(page(0), after[UndoLaunchRecoveryTests.pages[0]], "no page written: the first stays as the step left it")
        XCTAssertEqual(page(1), before[UndoLaunchRecoveryTests.pages[1]])
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 0, "what it found is recorded")
        XCTAssertEqual(try phaseOfTheStep(), .interrupted)
    }

    // MARK: - Functions: 3, the flag the menu reads

    /// 3. `hasRun` is false until recovery has run, then true; and the
    /// step is still in flight while it is false. MUST FAIL with the flag
    /// set before recovery.
    func testTheFlagTurnsTrueOnlyAfterRecovery() async throws {
        try leaveAStepInFlight(mode: .live)
        XCTAssertFalse(UndoLaunchRecovery.hasRun)

        let task: Task<Void, Never> = UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve())
        XCTAssertTrue(UndoLaunchRecovery.isStarted)
        XCTAssertFalse(UndoLaunchRecovery.hasRun, "true before recovery ran")
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 1)

        await UndoLaunchRecovery.untilItHasRun()
        XCTAssertTrue(UndoLaunchRecovery.hasRun)
        XCTAssertEqual(try theNextLaunchsList().read().inFlight.count, 0, "the flag is true and the step is settled")
        let again: Task<Void, Never> = UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve())
        XCTAssertEqual(again, task, "once per launch")
    }

    // MARK: - Functions: 4, the launch hook

    /// 4. Under the test host no launch recovery runs; and the app's launch
    /// makes the one call. MUST FAIL with the call taken out of
    /// `applicationDidFinishLaunching`.
    func testTheLaunchMakesTheCallAndTheTestHostRunsNone() throws {
        UndoLaunchRecovery.startAtLaunch(isRunningTests: true)
        XCTAssertFalse(UndoLaunchRecovery.isStarted, "a launch recovery ran under the test host")
        UndoLaunchRecovery.startAtLaunch()
        XCTAssertFalse(UndoLaunchRecovery.isStarted, "the default reads the test host")

        let appDelegate: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/App/AppDelegate.swift")
        let source: String = try String(contentsOf: appDelegate, encoding: .utf8)
        let launching: String = try XCTUnwrap(source.components(separatedBy: "func applicationDidFinishLaunching").last)
        let body: String = try XCTUnwrap(launching.components(separatedBy: "\n    func ").first)
        XCTAssertTrue(body.contains("UndoLaunchRecovery.startAtLaunch()"), "the launch does not start recovery")
    }

    // MARK: - Functions: 5, the line for content missing

    /// 5. (U7e.) A step whose content is gone from the list and whose kept
    /// original no longer matches: launch recovery closes it couldNotPutBack
    /// and says content it needs is missing, in the contract's words, never
    /// that files were changed by hand. MUST FAIL with the old words.
    func testCouldNotPutBackSaysContentWasMissingNeverChangedByHand() async throws {
        try leaveAStepInFlight(mode: .live)
        try FileManager.default.removeItem(at: theNextLaunchsList().contentFolderURL)
        for staged in UndoContractKinds.stagedLeftovers(in: root) where staged.hasSuffix("-orig") {
            let keptURL: URL = root.appendingPathComponent(staged)
            try (try Data(contentsOf: keptURL) + Data("A line added to the kept original.\n".utf8)).write(to: keptURL)
        }
        listenToTheTrail()

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve()).value

        XCTAssertEqual(try phaseOfTheStep(), .interrupted)
        XCTAssertEqual(linesSaid.count, 1, "\(linesSaid)")
        let line: String = try XCTUnwrap(linesSaid.first)
        XCTAssertTrue(line.hasPrefix("couldNotPutBack: "), line)
        XCTAssertTrue(line.contains(UndoLaunchRecoveryTests.contractWordsForContentMissing()), line)
        XCTAssertFalse(line.contains("changed by hand"), line)
    }

    /// The words of the contract's line for this case, from
    /// `activityTrail.mustRecord` (event "undo could not put back a change
    /// that stopped"): what it needs to put it back is no longer in the list.
    static func contractWordsForContentMissing() -> String {
        return "because what it needs to put it back is no longer in the list"
    }

    /// The contract still says those words, for that event, and the U7
    /// later piece no longer asks for the line to be corrected.
    func testTheContractSaysContentWasMissing() throws {
        let rules: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let json: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: rules)) as? [String: Any])
        let trail: [String: Any] = try XCTUnwrap(json["activityTrail"] as? [String: Any])
        let rows: [[String: Any]] = try XCTUnwrap(trail["mustRecord"] as? [[String: Any]])
        var line: String? = nil
        for row in rows where (row["event"] as? String) == "undo could not put back a change that stopped" {
            line = row["line"] as? String
        }
        XCTAssertTrue(try XCTUnwrap(line).contains(UndoLaunchRecoveryTests.contractWordsForContentMissing()))
        let undo: [String: Any] = try XCTUnwrap(json["undo"] as? [String: Any])
        let later: [String: Any] = try XCTUnwrap(undo["laterPieces"] as? [String: Any])
        let u7: String = try XCTUnwrap(later["U7"] as? String)
        XCTAssertTrue(u7.contains("recovery at every launch (since #899 u7-10"), "U7 still lists launch recovery as to do")
    }

    // MARK: - Functions: 6, a page changed by hand while its kept original waits

    /// 6. (U7m's gap.) The step killed after the first page's swap, then
    /// that page edited by hand elsewhere while its kept original sits
    /// beside it: launch recovery never writes over the hand edit (it puts
    /// a page back from its kept original only when the hash matches, the
    /// ruling of 2026-11-20 15:20), closes the step changed by hand, and no
    /// page is lost: the edit stays, and so does the second page.
    func testAPageChangedByHandWhileItsKeptOriginalWaitsIsNeverLost() async throws {
        try leaveAStepInFlight(mode: .live)
        let edited: Data = (after[UndoLaunchRecoveryTests.pages[0]] ?? Data()) + Data("Edited in Obsidian.\n".utf8)
        try edited.write(to: root.appendingPathComponent(UndoLaunchRecoveryTests.pages[0]))
        listenToTheTrail()

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve()).value

        XCTAssertEqual(page(0), edited, "the hand edit is kept")
        XCTAssertEqual(page(1), before[UndoLaunchRecoveryTests.pages[1]])
        XCTAssertEqual(try phaseOfTheStep(), .interrupted)
        XCTAssertEqual(linesSaid.count, 1, "\(linesSaid)")
        XCTAssertTrue((linesSaid.first ?? "").contains("changed by hand"), "\(linesSaid)")
    }
}

/// The trail lines a test heard, from whichever thread recovery said them on.
final class LinesSaid: @unchecked Sendable {

    // MARK: - Stored properties

    private let lock: NSLock = NSLock()

    private var heard: [String] = []

    // MARK: - Functions

    func add(_ line: String) {
        lock.lock()
        heard.append(line)
        lock.unlock()
    }

    func lines() -> [String] {
        lock.lock()
        defer {
            lock.unlock()
        }
        return heard
    }
}

/// u7-10b of #899 (MEDIUM 1 and MEDIUM 2 of the sweep of window int27): a
/// whole-course restore killed part way, and Plantoir opened again. Launch
/// recovery and the window's first reading must not settle the one record
/// at once inside one process; recovery never waits for the list's lock it
/// already holds; whichever comes first, the restore's own step is kept,
/// so Undo is offered; and the window reads the folder again once recovery
/// has settled it, so a course put back is in the sidebar.
extension UndoLaunchRecoveryTests {

    // MARK: - Functions: helpers for a killed restore

    /// What a restore killed at the hook named `killedAt` (or at "the
    /// second move", the settings already out) leaves: a copy of
    /// the working folder and of the list taken at that moment, the
    /// record's owner a process that has gone. Also the course as it was,
    /// and as the finished restore made it.
    func aRestoreKilled(at killedAt: String) async throws -> (root: URL, list: URL, asItWas: [String: Data], restored: [String: Data]) {
        let previousList: URL? = UndoJournalLocation.folderOverride
        let restoreList: URL = listFolder.appendingPathComponent("the-restore", isDirectory: true)
        UndoJournalLocation.folderOverride = restoreList
        JournaledStep.modeOverride = .live
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        fixtures.append(fixture)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let archiveBegan: Date = Date()
        let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        let killed: URL = fixture.rootURL.deletingLastPathComponent()
            .appendingPathComponent("killed-\(UUID().uuidString)", isDirectory: true)
        killedCopies.append(killed)
        let real: RestoreSwap.Hooks = RestoreSwap.Hooks.real
        var copied: Bool = false
        var movesSeen: Int = 0
        let hooks: RestoreSwap.Hooks = RestoreSwap.Hooks(
            step: { (name: String) throws in
                var killsHere: Bool = name == killedAt
                if name.hasPrefix("move ") {
                    movesSeen += 1
                    if killedAt == "the second move" && movesSeen == 2 {
                        killsHere = true
                    }
                }
                if killsHere && !copied {
                    copied = true
                    try UndoRestoreFromBackupStepTests.copy(fixture.rootURL, to: killed.appendingPathComponent("root"))
                    try UndoRestoreFromBackupStepTests.copy(restoreList, to: killed.appendingPathComponent("list"))
                }
                try real.step(name)
            },
            move: real.move,
            moveBack: real.moveBack,
            flushes: false
        )
        try CourseRestorer.restoreBackup(
            try WholeCourseRestoreDoorTests.backup(fixture),
            coursesDirectoryURL: fixture.coursesDirectoryURL,
            archiveURL: archiveURL,
            archiveBegan: archiveBegan,
            hooks: hooks
        )
        XCTAssertTrue(copied, "the restore reached \(killedAt)")
        let restored: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let killedRoot: URL = killed.appendingPathComponent("root")
        try UndoRestoreFromBackupStepTests.makeEveryRestoreRecordsOwnerGone(
            coursesDirectoryURL: killedRoot.appendingPathComponent("courses")
        )
        UndoJournalLocation.folderOverride = previousList
        return (root: killedRoot, list: killed.appendingPathComponent("list"), asItWas: asItWas, restored: restored)
    }

    /// The list as the next launch sees it: every process that wrote it is
    /// gone.
    func theListAfterTheKill(_ folder: URL) -> UndoJournal {
        return UndoJournal(folderURL: folder, processIsAlive: { _ in false })
    }

    /// The number of unfinished restores waiting in the courses folder.
    func restoresWaiting(in root: URL) -> Int {
        let restoring: URL = RestoreSwap.restoringFolder(root.appendingPathComponent("courses"))
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? []
        var waiting: Int = 0
        for name in names where !name.hasPrefix(".") {
            waiting += 1
        }
        return waiting
    }

    /// Opens a window on `root`, as the app does at a launch.
    func aWindowOpened(on root: URL) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        return workspace
    }

    /// Whether the window lists the course `code`.
    func theWindowLists(_ code: String, _ workspace: WorkspaceModel) -> Bool {
        return WholeCourseRestoreDoorTests.course(code, in: workspace) != nil
    }

    /// Hears every set-aside line, and whether the list could be had.
    func listenToTheSetAside() -> LinesSaid {
        let heard: LinesSaid = LinesSaid()
        setAsideHookBefore = UndoTrailHook.setAsideByARestoreLine
        listenedToTheSetAside = true
        UndoTrailHook.setAsideByARestoreLine = { (course: String, _: Int?, _: UndoPhase, _: Int, _: Int, closed: Bool) in
            heard.add("\(course) list could be had: \(closed)")
        }
        return heard
    }

    // MARK: - Functions: 7, recovery over a done restore never waits for its own lock

    /// 7. (MEDIUM 1, the lock.) Killed after the commit, while the old copy
    /// is removed: launch recovery settles the record holding the list's
    /// lock, so its set-aside goes through that hold and never asks for
    /// the lock again. MUST FAIL with the 10-second wait and the trail
    /// line saying the list could not be had.
    func testRecoveryOverADoneRestoreDoesNotWaitForItsOwnLock() async throws {
        let killed = try await aRestoreKilled(at: "remove the old copy")
        UndoJournalLocation.folderOverride = killed.list
        let heard: LinesSaid = listenToTheSetAside()
        let began: Date = Date()

        await UndoLaunchRecovery.recover(theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root })

        let waited: TimeInterval = Date().timeIntervalSince(began)
        XCTAssertLessThan(waited, UndoSwitch.finishWaitSeconds, "recovery waited for the lock it holds")
        for line in heard.lines() {
            XCTAssertFalse(line.hasSuffix("false"), line)
        }
        XCTAssertEqual(restoresWaiting(in: killed.root), 0, "the restore is settled")
        let onTheList: [UndoStepRecord] = try theListAfterTheKill(killed.list).read().stepsOnTheList
        XCTAssertEqual(onTheList.count, 1, "the restore's own step is kept: Undo is offered")
    }

    // MARK: - Functions: 8 and 9, launch with that folder open

    /// 8. (MEDIUM 1, one settler, and its two endings.) Killed after the
    /// commit, and Plantoir opened again on that folder: the window's
    /// reading comes while launch recovery is under way. The reading
    /// leaves the record to recovery and reads again once it has ended;
    /// the course is the restored one and the restore's step is kept.
    /// MUST FAIL with the reading settling the record itself, and with
    /// the restore's own step closed as set aside, so no Undo.
    func testLaunchWithTheFolderOpenSettlesADoneRestoreOnceAndKeepsItsUndo() async throws {
        let killed = try await aRestoreKilled(at: "remove the old copy")
        UndoJournalLocation.folderOverride = killed.list
        let recovery: Task<Void, Never> = UndoLaunchRecovery.start(
            journal: theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root }
        )

        let workspace: WorkspaceModel = aWindowOpened(on: killed.root)
        XCTAssertEqual(restoresWaiting(in: killed.root), 1, "the reading left the restore to recovery")

        await recovery.value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(restoresWaiting(in: killed.root), 0, "the restore is settled")
        let course: [String: Data] = try WholeCourseFixture.snapshot(of: killed.root.appendingPathComponent("courses/ICS3U"))
        XCTAssertEqual(course, killed.restored, "the course is the restored one")
        let onTheList: [UndoStepRecord] = try theListAfterTheKill(killed.list).read().stepsOnTheList
        XCTAssertEqual(onTheList.count, 1, "the restore's own step is kept: Undo is offered")
        XCTAssertTrue(theWindowLists("ICS3U", workspace))
    }

    /// 9. (MEDIUM 1 and MEDIUM 2.) Killed during the swap, with the old
    /// course's settings out: the window opened during launch recovery
    /// does not list the course, recovery alone puts it back, and the
    /// window reads the folder again, so the course is in the sidebar.
    /// MUST FAIL with the reading settling the record itself, or with no
    /// reading after recovery.
    func testLaunchWithTheFolderOpenPutsBackASwapOnceAndTheSidebarShowsIt() async throws {
        let killed = try await aRestoreKilled(at: "the second move")
        UndoJournalLocation.folderOverride = killed.list
        let recovery: Task<Void, Never> = UndoLaunchRecovery.start(
            journal: theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root }
        )

        let workspace: WorkspaceModel = aWindowOpened(on: killed.root)
        XCTAssertEqual(restoresWaiting(in: killed.root), 1, "the reading left the restore to recovery")

        await recovery.value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(restoresWaiting(in: killed.root), 0, "the restore is settled")
        let course: [String: Data] = try WholeCourseFixture.snapshot(of: killed.root.appendingPathComponent("courses/ICS3U"))
        XCTAssertEqual(course, killed.asItWas, "the course is put back as it was")
        XCTAssertTrue(theWindowLists("ICS3U", workspace), "the course put back is in the sidebar")
    }

    // MARK: - Functions: 9b, the window reads before recovery starts

    /// 9b. (u7-10b's review, L2.) The app's own order: the window reads the
    /// folder before `applicationDidFinishLaunching` starts recovery. The
    /// reading leaves the restore to the recovery owed, waits for its start,
    /// and reads again once it has ended. MUST FAIL with the reading
    /// settling the record itself.
    func testTheWindowReadsBeforeRecoveryStarts() async throws {
        let killed = try await aRestoreKilled(at: "the second move")
        UndoJournalLocation.folderOverride = killed.list
        UndoLaunchRecovery.oweARecoveryForATest()

        let workspace: WorkspaceModel = aWindowOpened(on: killed.root)
        XCTAssertEqual(restoresWaiting(in: killed.root), 1, "the reading left the restore to the recovery owed")
        XCTAssertNotNil(workspace.readingAfterRecovery, "the reading reads again after recovery")

        let recovery: Task<Void, Never> = UndoLaunchRecovery.start(
            journal: theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root }
        )
        await recovery.value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(restoresWaiting(in: killed.root), 0, "the restore is settled")
        let course: [String: Data] = try WholeCourseFixture.snapshot(of: killed.root.appendingPathComponent("courses/ICS3U"))
        XCTAssertEqual(course, killed.asItWas, "the course is put back as it was")
        XCTAssertTrue(theWindowLists("ICS3U", workspace), "the course put back is in the sidebar")
    }

    // MARK: - Functions: 9c, a second window while the opening's settle runs

    /// 9c. (u7-10b's review, L1.) While an opening settles the steps this
    /// process left part way, an ordinary reading in another window on the
    /// folder waits for that settle rather than settling restores itself.
    /// MUST FAIL with the ordinary reading answered before the settle is
    /// looked at.
    func testAnOrdinaryReadingWaitsForTheOpeningsSettle() async throws {
        UndoJournalLocation.folderOverride = listFolder
        _ = try FolderIdentityFile.identifier(forWorkingFolder: root)
        UndoStepsLeftHere.note(1, in: UndoJournalLocation.standardJournal())

        let opening: Task<Void, Never>? = UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: true)
        let ordinary: Task<Void, Never>? = UndoLaunchRecovery.recoveryAReadingWaitsFor(workingFolderAt: root, opening: false)

        XCTAssertNotNil(opening, "the opening settles the step left here")
        XCTAssertEqual(ordinary, opening, "the ordinary reading waits for that settle")
        await opening?.value
    }

    // MARK: - Functions: 10, launch with no folder open

    /// 10. Killed after the commit, Plantoir opened with no working folder,
    /// and the folder opened once recovery has run: the reading finds
    /// nothing left to settle, and Undo is offered.
    func testLaunchWithNoFolderOpenThenTheFolderOpened() async throws {
        let killed = try await aRestoreKilled(at: "remove the old copy")
        UndoJournalLocation.folderOverride = killed.list
        await UndoLaunchRecovery.start(
            journal: theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root }
        ).value

        let workspace: WorkspaceModel = aWindowOpened(on: killed.root)
        XCTAssertNil(workspace.readingAfterRecovery, "recovery has run: the reading waits for nothing")

        XCTAssertEqual(restoresWaiting(in: killed.root), 0)
        let course: [String: Data] = try WholeCourseFixture.snapshot(of: killed.root.appendingPathComponent("courses/ICS3U"))
        XCTAssertEqual(course, killed.restored)
        let onTheList: [UndoStepRecord] = try theListAfterTheKill(killed.list).read().stepsOnTheList
        XCTAssertEqual(onTheList.count, 1, "the restore's own step is kept: Undo is offered")
        XCTAssertTrue(theWindowLists("ICS3U", workspace))
    }
}

/// #899 u7-10c (MEDIUM 1, LOW 2 and LOW 3 of the sweep of window int28): a
/// recovery holds what it moves as an Undo does, and the reading after it
/// happens only when it is needed and loses nothing the teacher typed.
extension UndoLaunchRecoveryTests {

    // MARK: - Functions: helpers

    /// A course TST1O in this test's working folder, so a window lists it.
    func aCourseInTheFolder() throws {
        try WholeCourseFixture.writeCourse(at: root.appendingPathComponent("courses/TST1O"), tag: "TST1O")
    }

    // MARK: - Functions: 11, MEDIUM 1, an edit made while recovery is held

    /// 11. A whole-course restore killed after its commit, the folder
    /// opened while launch recovery is owed, and a setting changed in
    /// Course Settings and not saved before recovery ends: once it has
    /// ended, the window's course is the one holding the edit, still
    /// unsaved. MUST FAIL with the reading after recovery replacing every
    /// course.
    func testAnEditMadeWhileRecoveryIsHeldIsStillThereAndUnsaved() async throws {
        let killed = try await aRestoreKilled(at: "remove the old copy")
        UndoJournalLocation.folderOverride = killed.list
        UndoLaunchRecovery.oweARecoveryForATest()
        let workspace: WorkspaceModel = aWindowOpened(on: killed.root)
        XCTAssertNotNil(workspace.readingAfterRecovery, "the reading reads again after recovery")
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        course.configuration.hiddenItems = ["An edit not yet saved"]
        XCTAssertTrue(course.configuration.hasUnsavedChanges)

        await UndoLaunchRecovery.start(
            journal: theListAfterTheKill(killed.list), mode: .live, resolveRoot: { _ in killed.root }
        ).value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(restoresWaiting(in: killed.root), 0, "the restore is settled")
        let shown: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        XCTAssertTrue(shown === course, "the course holding the edit is kept")
        XCTAssertEqual(shown.configuration.hiddenItems, ["An edit not yet saved"])
        XCTAssertTrue(shown.configuration.hasUnsavedChanges, "the edit is still unsaved")
    }

    // MARK: - Functions: 12 and 13, LOW 3, a second reading only when needed

    /// 12. The switch off: shadow recovery records a dead step and settles
    /// nothing in the folder, and no restore was left unsettled, so the
    /// folder is read once: the course the window shows is the one the
    /// first reading made. MUST FAIL with a second reading at every launch.
    func testWithTheSwitchOffTheFolderIsReadOnce() async throws {
        try aCourseInTheFolder()
        try leaveAStepInFlight(mode: .shadow)
        UndoJournalLocation.folderOverride = listFolder
        UndoLaunchRecovery.oweARecoveryForATest()
        let workspace: WorkspaceModel = aWindowOpened(on: root)
        let first: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("TST1O", in: workspace))

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .shadow, resolveRoot: resolve()).value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(try phaseOfTheStep(), .interrupted, "shadow recorded what it found")
        let shown: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("TST1O", in: workspace))
        XCTAssertTrue(shown === first, "no second reading")
    }

    /// 13. Live, recovery puts a dead step back: the folder is read again
    /// once it has ended.
    func testALiveRecoveryThatSettlesAStepReadsTheFolderAgain() async throws {
        try aCourseInTheFolder()
        try leaveAStepInFlight(mode: .live)
        UndoJournalLocation.folderOverride = listFolder
        UndoLaunchRecovery.oweARecoveryForATest()
        let workspace: WorkspaceModel = aWindowOpened(on: root)
        let first: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("TST1O", in: workspace))

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve()).value
        await workspace.readingAfterRecovery?.value

        XCTAssertEqual(try phaseOfTheStep(), .rolledBack)
        let shown: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("TST1O", in: workspace))
        XCTAssertFalse(shown === first, "the folder was read again")
    }

    // MARK: - Functions: 14, LOW 2, recovery holds what it moves

    /// 14. While launch recovery puts a dead step of section 1 back, this
    /// copy holds section 1's lease, as an Undo does, so a deploy, a
    /// preview or a backup of that section waits; section 2 is not held,
    /// and nothing is held once recovery has ended. MUST FAIL with recovery
    /// taking no lease.
    func testRecoveryHoldsTheSectionItMoves() async throws {
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        addTeardownBlock { @MainActor in
            CourseActivity.reset()
            WorkLeaseRegistry.reconcile()
        }
        try leaveAStepInFlight(mode: .live)
        let rolledBackLineBefore: ((String, Int?, UndoPhase, Int) -> Void)? = UndoTrailHook.rolledBackLine
        addTeardownBlock { @MainActor in
            UndoTrailHook.rolledBackLine = rolledBackLineBefore
        }
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let sectionOne: UndoLeaseSeen = UndoLeaseSeen()
        let sectionTwo: UndoLeaseSeen = UndoLeaseSeen()
        UndoTrailHook.rolledBackLine = { _, _, _, _ in
            let holdings: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(courseCode: "TST1O", coursesDirectory: courses, ownPID: 0)
            sectionOne.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 1) != nil)
            sectionTwo.record(WorkLeaseFiles.blocking(among: holdings, asker: .aBuild, claim: nil, section: 2) != nil)
        }

        await UndoLaunchRecovery.start(journal: theNextLaunchsList(), mode: .live, resolveRoot: resolve()).value

        XCTAssertEqual(try phaseOfTheStep(), .rolledBack)
        XCTAssertEqual(sectionOne.all, [true], "section 1 is held while recovery moves it")
        XCTAssertEqual(sectionTwo.all, [false])
        XCTAssertTrue(CourseActivity.activeUndoMoves.isEmpty, "let go once recovery has ended")
    }
}
