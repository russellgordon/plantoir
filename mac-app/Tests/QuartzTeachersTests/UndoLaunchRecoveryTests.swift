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
