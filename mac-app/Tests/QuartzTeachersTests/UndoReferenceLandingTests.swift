import XCTest
@testable import QuartzTeachers

/// U4c-9 of #899: a reference course made in the New Course wizard lands as
/// ONE step: the staged, already locked course taken in at
/// `courses/<folder>` (U4c-1's `takeInTree`, U4c-4's whole take-out) and
/// its arrival on the Reference Courses shelf (one `editJSON` of
/// `["placements", "<folder>"]`, U4c-3's planner) together, planned from a
/// read made inside the shelf's lock and made before that lock is let go
/// (`ReferenceShelfStore.landAsOneStep`, which Keep a Copy and Import for
/// Reference reuse).
///
/// Setup itself is not run (`ReferenceCreationTests` says why): the files it
/// writes are put into the staged folder by the test, and the act on either
/// side of it (`ReferenceCreation.prepare`, `ReferenceCreation.finish`) is
/// the real one. The list is a folder of the test's own.
@MainActor
final class UndoReferenceLandingTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = FileManager.default.temporaryDirectory

    var workingFolderURL: URL = FileManager.default.temporaryDirectory

    var coursesDirectoryURL: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    nonisolated static let groupID: String = "g-00000001"

    nonisolated static let otherGroupID: String = "g-00000002"

    static let transcript: String = "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page"

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        rootURL = FileManager.default.temporaryDirectory.appendingPathComponent("undo-reference-landing-\(unique)", isDirectory: true)
        workingFolderURL = rootURL.appendingPathComponent("workspace", isDirectory: true)
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses", isDirectory: true)
        listFolder = rootURL.appendingPathComponent("list", isDirectory: true)
        let live: URL = coursesDirectoryURL.appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: live.appendingPathComponent("section1"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        try Data("{\"course_code\": \"ICS3U\", \"section_numbers\": [1]}\n".utf8)
            .write(to: live.appendingPathComponent("course_config.json"))
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.hook = nil
        ReferenceShelfStore.lockTakenHook = nil
        ActivityTrail.store = previousTrail
        let shelfURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: shelfURL.path)
        TemporaryFolders.unlockAndRemove(rootURL)
    }

    // MARK: - Helpers

    var shelfURL: URL {
        return ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        if !FileManager.default.fileExists(atPath: listFolder.path) {
            return []
        }
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The one step the landing left, or a failure.
    func onlyStep() throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "\(records.count) steps, not one")
        return try XCTUnwrap(records.last, "no step on the list")
    }

    /// The shelf's file with two made groups and no placement.
    func writeShelfWithTwoGroups() throws {
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [
            ReferenceShelf.MadeGroup(id: UndoReferenceLandingTests.groupID, name: "From colleagues"),
            ReferenceShelf.MadeGroup(id: UndoReferenceLandingTests.otherGroupID, name: "Department shares"),
        ]
        try ReferenceShelf.encoded(arrangement).write(to: shelfURL)
    }

    /// A reference course of 2026–27 prepared by the wizard's own
    /// preparation, its staged folder holding what setup writes.
    func preparedCourse(inGroup groupID: String?) throws -> ReferenceCreation.Prepared {
        let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
            configuration: ["course_code": "ICS3U", "section_numbers": [1]], schoolYear: 2026,
            coursesDirectoryURL: coursesDirectoryURL, existingFolderNames: ["ICS3U"], shelved: [],
            madeGroupID: groupID
        )
        try ReferenceCreationTests.writeWhatSetupWrites(into: prepared.stagingURL, withPages: true)
        return prepared
    }

    /// Lands the prepared course through the real `finish`.
    func finish(_ prepared: ReferenceCreation.Prepared) throws -> ReferenceCopier.Made {
        return try ReferenceCreation.finish(
            prepared, setupSucceeded: true, wasStopped: false, transcript: UndoReferenceLandingTests.transcript,
            madeBy: NewCourseCreator.referenceCourseMaker
        )
    }

    /// The `editJSON` key paths a step holds on the shelf's file.
    func shelfKeyPaths(_ record: UndoStepRecord) -> [[String]] {
        var result: [[String]] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            XCTAssertEqual(op.path, ReferenceShelfStore.stepPath)
            result.append(op.keyPath ?? [])
        }
        return result
    }

    /// The paths of a step's `createTree` ops.
    func treePaths(_ record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .createTree {
            result.append(op.path ?? "")
        }
        return result
    }

    /// The names in the courses folder that a landing or its Undo could
    /// leave behind: a `-gone` folder, a staged folder.
    func leftovers() throws -> [String] {
        var result: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path) {
            if name.contains("-gone") || name.hasPrefix(".plantoir-") {
                result.append(name)
            }
        }
        return result
    }

    /// Whether this process could take the shelf's lock right now.
    func shelfLockIsFree() -> Bool {
        return UndoReferenceShelfStepTests.shelfLockIsFree(in: workingFolderURL)
    }

    /// The made step: a course step for the new folder, by the wizard.
    func assertTheCourseStep(_ record: UndoStepRecord, folderName: String) {
        XCTAssertEqual(record.step.course, folderName)
        XCTAssertNil(record.step.section)
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(record.step.madeBy, "wizard")
        XCTAssertEqual(record.step.action?.key, "newCourse")
        XCTAssertEqual(record.phase, .done, "the step was not closed applied")
    }

    // MARK: - One step

    /// 1. A staged, locked reference course with a shelf file and a made
    /// group: ONE step holding one `createTree` at `courses/<folder>` and one
    /// `editJSON` of `["placements", "<folder>"]`; the course at its place,
    /// still locked; the shelf names the group. MUST FAIL with the arrival
    /// written by the old atomic write, or the take-in made by `moveItem`.
    func testTheCourseAndItsArrivalAreOneStep() throws {
        try writeShelfWithTwoGroups()
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)

        let made: ReferenceCopier.Made = try finish(prepared)

        let record: UndoStepRecord = try onlyStep()
        assertTheCourseStep(record, folderName: made.folderName)
        XCTAssertEqual(treePaths(record), ["courses/\(made.folderName)"])
        XCTAssertEqual(shelfKeyPaths(record), [["placements", made.folderName]])
        let place: URL = coursesDirectoryURL.appendingPathComponent(made.folderName)
        XCTAssertTrue(ReferenceLock.isLocked(place.appendingPathComponent("Lessons/Variables.md")), "the course is not locked")
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        XCTAssertEqual(arrangement.placements[made.folderName], UndoReferenceLandingTests.groupID)
        XCTAssertEqual(try leftovers(), [])
    }

    /// 2. No shelf file: one step, the take-in alone; no shelf file made.
    func testWithNoShelfFileTheStepIsTheTakeInAlone() throws {
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: nil)

        let made: ReferenceCopier.Made = try finish(prepared)

        let record: UndoStepRecord = try onlyStep()
        assertTheCourseStep(record, folderName: made.folderName)
        XCTAssertEqual(treePaths(record), ["courses/\(made.folderName)"])
        XCTAssertEqual(shelfKeyPaths(record), [])
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: shelfURL.path), "a shelf file was made")
    }

    /// 3. A shelf file that cannot be read: the course lands, the step holds
    /// the take-in alone, and the `referenceGroupsNotChanged` line is written.
    func testAnUnreadableShelfLeavesTheTakeInAloneAndALine() throws {
        try writeShelfWithTwoGroups()
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: shelfURL.path)
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)

        let made: ReferenceCopier.Made = try finish(prepared)

        let record: UndoStepRecord = try onlyStep()
        assertTheCourseStep(record, folderName: made.folderName)
        XCTAssertEqual(treePaths(record), ["courses/\(made.folderName)"])
        XCTAssertEqual(shelfKeyPaths(record), [])
        XCTAssertTrue(FileManager.default.fileExists(atPath: coursesDirectoryURL.appendingPathComponent(made.folderName).path))
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("did not record which group \(made.folderName) is in"), trail)
    }

    // MARK: - Undo and Redo

    /// 4. Undo: nothing at `courses/<folder>`, no `-gone` or staged folder,
    /// the shelf's bytes as before. Redo: both back.
    func testUndoTakesBothAwayAndRedoPutsBothBack() throws {
        try writeShelfWithTwoGroups()
        let shelfBefore: Data = try Data(contentsOf: shelfURL)
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)
        let made: ReferenceCopier.Made = try finish(prepared)
        let place: URL = coursesDirectoryURL.appendingPathComponent(made.folderName)
        let workingRoot: URL = workingFolderURL

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the course is still there")
        XCTAssertEqual(try leftovers(), [])
        XCTAssertEqual(try Data(contentsOf: shelfURL), shelfBefore, "the shelf is not as it was")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))

        XCTAssertTrue(FileManager.default.fileExists(atPath: place.appendingPathComponent("Lessons/Variables.md").path))
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        XCTAssertEqual(arrangement.placements[made.folderName], UndoReferenceLandingTests.groupID)
    }

    // MARK: - The lock

    /// 5. The step is made while the shelf's lock is held: the door's begin
    /// hook (inside `make()`) finds the lock taken. MUST FAIL with `make()`
    /// called after the lock is let go.
    func testTheStepIsMadeWhileTheShelfsLockIsHeld() throws {
        try writeShelfWithTwoGroups()
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)
        let workingFolder: URL = workingFolderURL
        let seen: UndoReferenceShelfStepTests.LockSeen = UndoReferenceShelfStepTests.LockSeen()
        UndoKillPoints.hook = { point in
            if point == .afterBegin {
                seen.begins += 1
                if UndoReferenceShelfStepTests.shelfLockIsFree(in: workingFolder) {
                    seen.heldAtEveryBegin = false
                }
            }
            return false
        }

        _ = try finish(prepared)

        XCTAssertEqual(seen.begins, 1, "the landing began one step")
        XCTAssertTrue(seen.heldAtEveryBegin, "the shelf's lock was let go before the step was made")
        XCTAssertTrue(shelfLockIsFree(), "the lock is let go once the course has landed")
    }

    /// 5b. The arrival is planned from the shelf as read INSIDE the lock:
    /// another window's change written the moment before the lock is taken
    /// (a placement of the same folder name in another group) is what the
    /// step's `editJSON` changes from. MUST FAIL with the shelf read before
    /// the lock is taken (the door refuses a member changed since, and the
    /// course does not land).
    func testTheArrivalIsPlannedFromTheShelfReadInsideTheLock() throws {
        try writeShelfWithTwoGroups()
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)
        let shelf: URL = shelfURL
        let folderName: String = prepared.folderName
        ReferenceShelfStore.lockTakenHook = {
            var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
            arrangement.groups = [
                ReferenceShelf.MadeGroup(id: UndoReferenceLandingTests.groupID, name: "From colleagues"),
                ReferenceShelf.MadeGroup(id: UndoReferenceLandingTests.otherGroupID, name: "Department shares"),
            ]
            arrangement.placements[folderName] = UndoReferenceLandingTests.otherGroupID
            try? ReferenceShelf.encoded(arrangement).write(to: shelf)
        }

        let made: ReferenceCopier.Made = try finish(prepared)
        ReferenceShelfStore.lockTakenHook = nil

        let record: UndoStepRecord = try onlyStep()
        var shelfOps: [UndoOp] = []
        for op in record.step.ops where op.knownKind == .editJSON {
            shelfOps.append(op)
        }
        XCTAssertEqual(shelfOps.count, 1)
        XCTAssertEqual(shelfOps.first?.valueBefore, .string(UndoReferenceLandingTests.otherGroupID))
        XCTAssertEqual(shelfOps.first?.valueAfter, .string(UndoReferenceLandingTests.groupID))
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        XCTAssertEqual(arrangement.placements[made.folderName], UndoReferenceLandingTests.groupID)
    }

    /// The number a course arrives with goes away with it and comes back
    /// with it (#1002 d).
    func testUndoAndRedoOfASecondCopyKeepItsNumber() throws {
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: nil)
        let made: ReferenceCopier.Made = try ReferenceCopier.makeIntoAReferenceCourse(
            at: prepared.stagingURL, schoolYear: 2026, copyNumber: 2
        )
        XCTAssertEqual(made.displayCode, "ICS3U 2")
        try ReferenceShelfStore.landAsOneStep(
            stagedAt: prepared.stagingURL, folderName: prepared.folderName,
            inMadeGroup: nil, coursesDirectoryURL: coursesDirectoryURL,
            maker: NewCourseCreator.referenceCourseMaker
        )
        ReferenceStaging.giveBack(prepared.folderName, inCoursesDirectory: coursesDirectoryURL)
        let place: URL = coursesDirectoryURL.appendingPathComponent(prepared.folderName)
        let landed: Data = try Data(contentsOf: place.appendingPathComponent("course_config.json"))

        let workingRoot: URL = workingFolderURL
        _ = journal().undoNewest(resolveRoot: { _ in workingRoot })
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path))
        _ = journal().redoNewest(resolveRoot: { _ in workingRoot })
        XCTAssertEqual(try Data(contentsOf: place.appendingPathComponent("course_config.json")), landed)
        XCTAssertEqual(ReferenceLock.frozenCourseOnDisk(at: place)?.displayCode, "ICS3U 2")
    }

    // MARK: - Refused

    /// 6. Something already at `courses/<folder>` when the landing runs:
    /// refused, no step to undo (the door closes its begin as failed, as
    /// U4c-1's refused take-in does), the shelf unchanged, and the staged folder still
    /// there for the caller.
    func testSomethingAtThePlaceRefusesTheLandingWhole() throws {
        try writeShelfWithTwoGroups()
        let shelfBefore: Data = try Data(contentsOf: shelfURL)
        let prepared: ReferenceCreation.Prepared = try preparedCourse(inGroup: UndoReferenceLandingTests.groupID)
        _ = try ReferenceCopier.makeIntoAReferenceCourse(at: prepared.stagingURL, schoolYear: 2026)
        let place: URL = coursesDirectoryURL.appendingPathComponent(prepared.folderName)
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        try Data("someone else's\n".utf8).write(to: place.appendingPathComponent("note.md"))

        XCTAssertThrowsError(try ReferenceShelfStore.landAsOneStep(
            stagedAt: prepared.stagingURL, folderName: prepared.folderName,
            inMadeGroup: UndoReferenceLandingTests.groupID, coursesDirectoryURL: coursesDirectoryURL,
            maker: NewCourseCreator.referenceCourseMaker
        ))

        for record in try steps() {
            XCTAssertEqual(record.phase, .failed, "a refused landing left a step to undo")
        }
        let workingRoot: URL = workingFolderURL
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .nothingToUndo)
        XCTAssertEqual(try Data(contentsOf: shelfURL), shelfBefore, "the shelf changed")
        XCTAssertTrue(FileManager.default.fileExists(atPath: prepared.stagingURL.appendingPathComponent("Lessons/Variables.md").path))
        XCTAssertEqual(try String(contentsOf: place.appendingPathComponent("note.md"), encoding: .utf8), "someone else's\n")
        XCTAssertTrue(shelfLockIsFree())
        ReferenceStaging.giveBack(prepared.folderName, inCoursesDirectory: coursesDirectoryURL)
    }
}
