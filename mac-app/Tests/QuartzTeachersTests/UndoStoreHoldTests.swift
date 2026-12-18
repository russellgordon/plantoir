import XCTest
@testable import QuartzTeachers

/// A step that holds pictures of the 785 store (#899 U5d, ruling 1 of
/// 2026-12-11): the hold is written before the step changes anything, and
/// released only when the prune deletes the step's own content; a hold that
/// cannot be written refuses the step with nothing changed. Every test uses
/// a scratch working folder of its own.
final class UndoStoreHoldTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    let places: UndoMemoryPlaces = UndoMemoryPlaces()

    static let pagePath: String = "courses/TST1O/section1/Day 1.md"

    static let movedPath: String = "courses/TST1O/section1/Archive/Day 1.md"

    static let heldChecksum: String = String(repeating: "a", count: 64)

    // MARK: - Computed properties

    var root: URL {
        return scratchURL.appendingPathComponent("folder", isDirectory: true)
    }

    var journal: UndoJournal {
        return UndoJournal(folderURL: scratchURL.appendingPathComponent("undo", isDirectory: true))
    }

    var store: SharedMediaStore {
        return SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true))
    }

    // MARK: - Functions

    override func setUpWithError() throws {
        scratchURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("UndoStoreHoldTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        try UndoContractReplay.write("page\n", to: UndoStoreHoldTests.pagePath, in: root)
    }

    override func tearDownWithError() throws {
        UndoKillPoints.hook = nil
        UndoKillPoints.syncFails = nil
        try? FileManager.default.removeItem(at: scratchURL)
    }

    /// One step moving the page between its two places, holding `pictures`.
    /// The list cleared by one `cleared` line, as any clearing writes it,
    /// then recovered and pruned in the same hold. False when nothing is on
    /// the list.
    func clearTheList() throws -> Bool {
        return try journal.withLock { writer -> Bool in
            if writer.fold.stepsOnTheList.isEmpty {
                return false
            }
            try writer.append(UndoEventLine(seq: writer.fold.highestSeq, event: .cleared, reason: UndoClearing.interrupted.rawValue))
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            UndoPruning.prune(writer)
            return true
        }
    }

    func moveThePage(holding pictures: Set<String>) -> JournaledWriteOutcome {
        var from: String = UndoStoreHoldTests.pagePath
        var to: String = UndoStoreHoldTests.movedPath
        if UndoContractKinds.text(at: from, in: root) == nil {
            from = UndoStoreHoldTests.movedPath
            to = UndoStoreHoldTests.pagePath
        }
        let op: UndoOp = UndoOp.moveFile(from: from, to: to, sha: UndoHash.sha256(of: Data("page\n".utf8)))
        var draft: UndoOpsDraft = UndoContractKinds.draft(ops: [op], blobs: [], root: root, action: "deleteBackup")
        draft.picturesToHold = pictures
        return JournaledWrite.perform(ops: draft, in: journal, places: places)
    }

    /// The fixture Trash the trash door's tests move the page into (never
    /// the real Trash).
    var trashFolder: URL {
        return scratchURL.appendingPathComponent("Trash", isDirectory: true)
    }

    /// One step moving the page to the fixture Trash through the trash door
    /// (#899 U5a), holding `pictures`.
    func trashThePage(holding pictures: Set<String>, through trashing: UndoTrashing? = nil) throws -> JournaledWriteOutcome {
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        var draft: UndoOpsDraft = UndoContractKinds.draft(ops: [], blobs: [], root: root, action: "deleteBackup")
        draft.picturesToHold = pictures
        return try JournaledWrite.perform(
            trashing: UndoStoreHoldTests.pagePath, draft: draft, in: journal,
            trashing: trashing ?? UndoFixtureTrash(folder: trashFolder)
        )
    }

    /// Whether the page is in the fixture Trash.
    var pageIsInTheTrash: Bool {
        return FileManager.default.fileExists(atPath: trashFolder.appendingPathComponent("Day 1.md").path)
    }

    /// The hold's list for step `seq` of this list's computer.
    func holdURL(forStep seq: Int) throws -> URL {
        let stepID: String = "\(try journal.computerID())-\(seq)"
        return store.listsURL.appendingPathComponent("undo-\(stepID).json")
    }

    /// One prune of the list now, as every finished step runs one.
    func pruneNow() throws {
        try journal.withLock { (writer: UndoJournalWriter) -> Void in
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            UndoPruning.prune(writer)
        }
    }

    /// The storeHeld ops step `seq` carries.
    func storeHeldOps(ofStep seq: Int) throws -> [UndoOp] {
        var result: [UndoOp] = []
        guard let record = try journal.read().records[seq] else {
            return result
        }
        for op in record.step.ops where op.knownKind == .storeHeld {
            result.append(op)
        }
        return result
    }

    /// (1) The hold names the pictures and is on the disk before the first
    /// swap; the step records one storeHeld op naming it. RED before.
    func testTheHoldIsWrittenBeforeTheFirstSwap() throws {
        UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
            return point == .afterBegin
        }
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .stoppedByATest)
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n", "nothing moved yet")
        let hold: Data = try Data(contentsOf: try holdURL(forStep: 1))
        XCTAssertTrue(String(decoding: hold, as: UTF8.self).contains(UndoStoreHoldTests.heldChecksum))
        let ops: [UndoOp] = try storeHeldOps(ofStep: 1)
        XCTAssertEqual(ops.count, 1)
        XCTAssertEqual(ops.first?.store, "courses/_backups/.shared-media")
        XCTAssertEqual(ops.first?.listName, try holdURL(forStep: 1).lastPathComponent)
    }

    /// (2) A store that cannot be written refuses the step: nothing
    /// changed, no list file, nothing on the list.
    func testAHoldThatCannotBeWrittenRefusesTheStep() throws {
        try UndoContractReplay.write("not a folder\n", to: "courses/_backups/.shared-media", in: root)
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .couldNotRecordTheStep)
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (2b) The hold is written BEFORE the begin (review LOW 2): a hold that
    /// cannot be written leaves no begin line at all, through either door.
    func testAHoldThatCannotBeWrittenLeavesNoBeginLine() throws {
        try UndoContractReplay.write("not a folder\n", to: SharedMediaStore.storeRelativePath, in: root)
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .couldNotRecordTheStep)
        XCTAssertTrue(try journal.read().records.isEmpty, "no begin through the ops door")
        XCTAssertEqual(try trashThePage(holding: [UndoStoreHoldTests.heldChecksum]), .couldNotRecordTheStep)
        XCTAssertTrue(try journal.read().records.isEmpty, "no begin through the trash door")
    }

    /// (9) The trash door holds the pictures too (review MEDIUM 1): one
    /// storeHeld op on the step, the hold on the disk before the trash call.
    func testATrashStepHoldsItsPictures() throws {
        let holdPath: String = try holdURL(forStep: 1).path
        let trashing: UndoTrashSeeingTheHold = UndoTrashSeeingTheHold(folder: trashFolder, holdPath: holdPath)
        XCTAssertEqual(try trashThePage(holding: [UndoStoreHoldTests.heldChecksum], through: trashing), .applied(seq: 1))
        XCTAssertEqual(trashing.holdWasThere, [true], "the hold is written before the trash call")
        XCTAssertTrue(pageIsInTheTrash)
        let hold: Data = try Data(contentsOf: try holdURL(forStep: 1))
        XCTAssertTrue(String(decoding: hold, as: UTF8.self).contains(UndoStoreHoldTests.heldChecksum))
        let ops: [UndoOp] = try storeHeldOps(ofStep: 1)
        XCTAssertEqual(ops.count, 1)
        XCTAssertEqual(ops.first?.store, SharedMediaStore.storeRelativePath)
        XCTAssertEqual(ops.first?.listName, try holdURL(forStep: 1).lastPathComponent)
        XCTAssertEqual(journal.undoNewest(places: places), .undone(seq: 1))
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        XCTAssertTrue(FileManager.default.fileExists(atPath: holdPath), "Undo leaves the hold")
    }

    /// (10) A trash step whose hold cannot be written is refused with
    /// nothing trashed and nothing on the list.
    func testATrashStepWhoseHoldCannotBeWrittenTrashesNothing() throws {
        try UndoContractReplay.write("not a folder\n", to: SharedMediaStore.storeRelativePath, in: root)
        let trashing: UndoCountingTrash = UndoCountingTrash(folder: trashFolder)
        XCTAssertEqual(try trashThePage(holding: [UndoStoreHoldTests.heldChecksum], through: trashing), .couldNotRecordTheStep)
        XCTAssertTrue(trashing.calls.isEmpty, "the trash call is never made")
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (11) A trash call that fails records nothing and leaves no hold.
    func testAFailedTrashCallLeavesNoHold() throws {
        XCTAssertThrowsError(try trashThePage(holding: [UndoStoreHoldTests.heldChecksum], through: UndoFailingTrash()))
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (12) A file moved whose step the op cannot hold goes back, and its
    /// hold goes with it.
    func testATrashStepThatCannotBeRecordedLeavesNoHold() throws {
        let trashing: UndoTrashThatTouchesTheFile = UndoTrashThatTouchesTheFile(folder: trashFolder)
        XCTAssertEqual(try trashThePage(holding: [UndoStoreHoldTests.heldChecksum], through: trashing), .refused(.notReadable))
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        XCTAssertFalse(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
        XCTAssertEqual(journal.undoNewest(), .nothingToUndo)
    }

    /// (12b) The begin line is written but cannot be made durable, and the
    /// file cannot be put back (late-3 review LOW): the begin is on the
    /// list, so recovery will complete the step, and its hold stays. The
    /// new file comes to the path at the failed sync, after the trash call.
    func testABeginWrittenButNotSyncedKeepsItsHold() throws {
        let pageURL: URL = root.appendingPathComponent(UndoStoreHoldTests.pagePath)
        UndoKillPoints.syncFails = { () -> Bool in
            try? Data("a new page\n".utf8).write(to: pageURL)
            return true
        }
        let outcome: JournaledWriteOutcome = try trashThePage(holding: [UndoStoreHoldTests.heldChecksum])
        UndoKillPoints.syncFails = nil
        let trashedPath: String = trashFolder.appendingPathComponent("Day 1.md").path
        XCTAssertEqual(outcome, .inTheTrashWithoutAStep(resultingPath: trashedPath))
        XCTAssertNotNil(try journal.read().records[1], "the begin line is on the list")
        XCTAssertTrue(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path), "the step on the list keeps its hold")
    }

    /// (3) Undo and Redo leave the hold; the step is undone and redone.
    func testUndoAndRedoLeaveTheHold() throws {
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .applied(seq: 1))
        XCTAssertEqual(journal.undoNewest(places: places), .undone(seq: 1))
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root), "page\n")
        try pruneNow()
        XCTAssertTrue(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path), "an undone step is still on the list")
        XCTAssertEqual(journal.redoNewest(places: places), .redone(seq: 1))
        XCTAssertEqual(UndoContractKinds.text(at: UndoStoreHoldTests.movedPath, in: root), "page\n")
        XCTAssertTrue(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
    }

    /// (4) Pruned past fifty: the hold goes with the step's content.
    func testPruningTheStepReleasesItsHold() throws {
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .applied(seq: 1))
        for seq in 2...(UndoSwitch.stepsKept + 1) {
            XCTAssertEqual(moveThePage(holding: []), .applied(seq: seq))
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
    }

    /// (5) A cleared step's hold goes when its content goes.
    func testAClearedStepsHoldGoesWithItsContent() throws {
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .applied(seq: 1))
        XCTAssertTrue(try clearTheList())
        XCTAssertFalse(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
    }

    /// (6) A step still on the list keeps its hold through every prune.
    func testAStepStillOnTheListKeepsItsHold() throws {
        XCTAssertEqual(moveThePage(holding: [UndoStoreHoldTests.heldChecksum]), .applied(seq: 1))
        for seq in 2...UndoSwitch.stepsKept {
            XCTAssertEqual(moveThePage(holding: []), .applied(seq: seq))
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path))
    }

    /// (8) Every `shared-rules.json` → `undo.storeHeldCases` row, replayed.
    func testEveryStoreHeldCaseReplays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["storeHeldCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9)
        for row in cases {
            let name: String = row["name"] as? String ?? "?"
            try tearDownWithError()
            try setUpWithError()
            try replay(row, named: name)
        }
    }

    func replay(_ row: [String: Any], named name: String) throws {
        if row["storeWritable"] as? Bool == false {
            try UndoContractReplay.write("not a folder\n", to: SharedMediaStore.storeRelativePath, in: root)
        }
        if row["stopsAfterTheBegin"] as? Bool == true {
            UndoKillPoints.hook = { (point: UndoKillPoint) -> Bool in
                return point == .afterBegin
            }
        }
        let made: String
        let outcome: JournaledWriteOutcome
        if row["door"] as? String == "trash" {
            outcome = try trashThePage(holding: [UndoStoreHoldTests.heldChecksum])
        } else {
            outcome = moveThePage(holding: [UndoStoreHoldTests.heldChecksum])
        }
        switch outcome {
        case .applied:
            made = "recorded"
        case .stoppedByATest:
            made = "stopped"
        case .couldNotRecordTheStep:
            made = "couldNotRecord"
        default:
            made = "other"
        }
        UndoKillPoints.hook = nil
        XCTAssertEqual(made, row["made"] as? String, name)
        let wasWritten: Bool = FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path)
        let calls: [String] = row["then"] as? [String] ?? []
        for call in calls {
            if call == "undo" {
                XCTAssertEqual(journal.undoNewest(places: places), .undone(seq: 1), name)
            } else if call == "redo" {
                XCTAssertEqual(journal.redoNewest(places: places), .redone(seq: 1), name)
            } else if call == "clearTheList" {
                XCTAssertTrue(try clearTheList(), name)
            } else if call.hasPrefix("stepsAfter:") {
                let count: Int = try XCTUnwrap(Int(call.dropFirst("stepsAfter:".count)), name)
                for _ in 0..<count {
                    if case .applied = moveThePage(holding: []) {
                        continue
                    }
                    XCTFail("\(name): a step after it was not made")
                }
            } else {
                XCTFail("\(name): a call this replay does not know: \(call)")
            }
        }
        let isThere: Bool = FileManager.default.fileExists(atPath: try holdURL(forStep: 1).path)
        var hold: String = "neverWritten"
        if isThere {
            hold = "kept"
        } else if wasWritten {
            hold = "released"
        }
        XCTAssertEqual(hold, row["hold"] as? String, name)
        var pageEndsAt: String = "nowhere"
        if UndoContractKinds.text(at: UndoStoreHoldTests.pagePath, in: root) != nil {
            pageEndsAt = "before"
        } else if UndoContractKinds.text(at: UndoStoreHoldTests.movedPath, in: root) != nil {
            pageEndsAt = "after"
        } else if pageIsInTheTrash {
            pageEndsAt = "inTheTrash"
        }
        XCTAssertEqual(pageEndsAt, row["pageEndsAt"] as? String, name)
    }

    /// (7) Guard (the store already honours Undo's lists, 785b): the sweep
    /// after a step's hold keeps the held picture though no backup lists it.
    func testTheSweepKeepsAHeldPictureNoBackupLists() throws {
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let course: URL = courses.appendingPathComponent("TST1O", isDirectory: true)
        try SharedMediaTestFiles.write(Data("{}".utf8), to: course.appendingPathComponent("course_config.json"))
        try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(500), to: course.appendingPathComponent("Media/a.png"))
        let clock: SharedMediaTestClock = SharedMediaTestClock()
        clock.now = Date()
        let start: Date = clock.now
        let sweeping: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses, clock: { clock.now }, computer: "THIS-MAC")
        let written: SharedMediaStore.Written = try sweeping.writeSmallBackup(
            courseFolderURL: course, courseCode: "TST1O",
            zipName: "TST1O_backup_2026-12-12_190000_assistant-section1_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: course)
        )
        XCTAssertEqual(moveThePage(holding: written.list.checksums), .applied(seq: 1))
        try FileManager.default.removeItem(at: written.zipURL)
        clock.now = start.addingTimeInterval(2 * 86_400)
        sweeping.sweep()
        clock.now = start.addingTimeInterval(3 * 86_400 + 3600)
        sweeping.sweep()
        XCTAssertEqual(sweeping.pathsNotHeld(by: written.list), [], "the step's hold keeps its pictures")
    }
}

/// The fixture Trash, noting at each call whether the step's hold is
/// already on the disk (#899 U5d, review MEDIUM 1).
nonisolated final class UndoTrashSeeingTheHold: UndoTrashing, Sendable {

    // MARK: - Stored properties

    let fixture: UndoFixtureTrash

    let holdPath: String

    private let storedHoldWasThere: UndoSeam<[Bool]> = UndoSeam([])

    // MARK: - Computed properties

    var holdWasThere: [Bool] {
        get {
            return storedHoldWasThere.value
        }
        set {
            storedHoldWasThere.value = newValue
        }
    }

    // MARK: - Initializer

    init(folder: URL, holdPath: String) {
        self.fixture = UndoFixtureTrash(folder: folder)
        self.holdPath = holdPath
    }

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        let holdIsThere: Bool = FileManager.default.fileExists(atPath: holdPath)
        storedHoldWasThere.change { (all: inout [Bool]) -> Void in
            all.append(holdIsThere)
        }
        return try fixture.moveToTrash(url)
    }
}

/// The fixture Trash, after which the file in the Trash has another
/// modification time: the op cannot hold what the call left, so the file
/// goes back and no step is recorded.
nonisolated struct UndoTrashThatTouchesTheFile: UndoTrashing {

    // MARK: - Stored properties

    let folder: URL

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        let resulting: URL = try UndoFixtureTrash(folder: folder).moveToTrash(url)
        let longAgo: Date = Date(timeIntervalSince1970: 1_000_000_000)
        try FileManager.default.setAttributes([.modificationDate: longAgo], ofItemAtPath: resulting.path)
        return resulting
    }
}
