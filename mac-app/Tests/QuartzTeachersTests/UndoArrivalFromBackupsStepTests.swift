import XCTest
@testable import QuartzTeachers

/// #899 u7-5c: Restore from Backup of a course that is NOT in the sidebar
/// (an arrival) is ONE `restoreFromBackup` step: a `createTree` at
/// `courses/<CODE>` held by the backup zip LEFT WHERE IT IS in Backups
/// (never moved to the held place), with the shelf's record of the arrival
/// and, for a small backup, the store's hold on its pictures. The step
/// begins before the restore's `swapping` record, which names it. Undo
/// takes the course folder away and leaves the backup in Backups; Redo
/// brings the course back from that same backup; all or none under a kill.
@MainActor
final class UndoArrivalFromBackupsStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var fixtures: [WholeCourseFixture] = []

    // MARK: - Setting up

    override func setUp() async throws {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-arrival-backup-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        for fixture in fixtures {
            fixture.tearDown()
        }
        fixtures = []
        try? FileManager.default.removeItem(at: listFolder)
    }

    func setUpAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// A working folder whose course ICS3U is NOT there, with its backup in
    /// Backups: the restore is an arrival.
    func makeFixture() throws -> WholeCourseFixture {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        fixtures.append(fixture)
        try FileManager.default.removeItem(at: fixture.courseURL)
        return fixture
    }

    func open(_ fixture: WholeCourseFixture) throws -> WorkspaceModel {
        return try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
    }

    /// The shelf still holding ICS3U in a made group: the arrival files it
    /// by its school year again, in the same step.
    func shelveTheCourse(_ fixture: WholeCourseFixture) throws {
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement(
            groups: [ReferenceShelf.MadeGroup(id: "g-0000abcd", name: "Last year")],
            placements: ["ICS3U": "g-0000abcd"]
        )
        let fileURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: fixture.coursesDirectoryURL)
        try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try ReferenceShelf.encoded(arrangement).write(to: fileURL)
    }

    func placementOfTheCourse(_ coursesDirectoryURL: URL) -> String? {
        return ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement.placements["ICS3U"]
    }

    func stepsOnTheList() throws -> [UndoStepRecord] {
        return try journal().read().stepsOnTheList
    }

    func ops(of kind: UndoOpKind, in record: UndoStepRecord) -> [UndoOp] {
        var found: [UndoOp] = []
        for op in record.step.ops where op.knownKind == kind {
            found.append(op)
        }
        return found
    }

    func undo(root: URL) -> UndoOutcome {
        return journal().undoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
    }

    func redo(root: URL) -> UndoOutcome {
        return journal().redoNewest(resolveRoot: { _ in root }, places: UndoMemoryPlaces())
    }

    func fileNumber(of url: URL) -> UInt64 {
        var information: stat = stat()
        _ = lstat(url.path, &information)
        return UInt64(information.st_ino)
    }

    func relative(_ url: URL, under root: URL) -> String {
        let prefix: String = root.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        let full: String = url.standardizedFileURL.resolvingSymlinksInPath().path
        return full.hasPrefix(prefix) ? String(full.dropFirst(prefix.count)) : full
    }

    func exists(_ url: URL) -> Bool {
        return FileManager.default.fileExists(atPath: url.path)
    }

    /// A small backup with a picture whose bytes are in the shared store.
    func smallBackup(of fixture: WholeCourseFixture) throws -> URL {
        let source: URL = fixture.rootURL.appendingPathComponent("small-\(UUID().uuidString)/ICS3U", isDirectory: true)
        try WholeCourseFixture.writeCourse(at: source, tag: "SMALL")
        try WholeCourseFixture.write("SMALL diagram\n", to: source.appendingPathComponent("Media/diagram.png"))
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: fixture.coursesDirectoryURL)
        let written: SharedMediaStore.Written = try store.writeSmallBackup(
            courseFolderURL: source, courseCode: "ICS3U",
            zipName: "ICS3U_backup_2026-11-14_090000_shared-media.zip",
            rules: CourseArchiver.archiveRules(forFolderAt: source)
        )
        try FileManager.default.removeItem(at: source.deletingLastPathComponent())
        return written.zipURL
    }

    /// Staging folders under `courses/.internal/restoring` that still hold
    /// a restore record.
    func stagingWithARecord(_ coursesDirectoryURL: URL) -> [String] {
        let restoring: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
        var found: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? [] {
            let folder: URL = restoring.appendingPathComponent(name)
            for inside in (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [] where inside.hasPrefix("restore") {
                found.append(name)
            }
        }
        return found
    }

    // MARK: - Tests

    /// (1) One step: one `createTree` at the course held by the backup where
    /// it is (no move, nothing in the held place), the shelf's record in it.
    func testAnArrivalIsOneStepHeldByTheBackupWhereItIs() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        try shelveTheCourse(fixture)
        let backupBytes: Data = try Data(contentsOf: fixture.zipURL)
        let backupNumber: UInt64 = fileNumber(of: fixture.zipURL)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNil(workspace.backupProblem)
        XCTAssertTrue(exists(fixture.courseURL), "the course arrived")
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1, "one step, never two or none")
        let record: UndoStepRecord = try XCTUnwrap(steps.first)
        XCTAssertEqual(record.step.action?.key, "restoreFromBackup")
        XCTAssertEqual(record.step.holds, "course")
        let trees: [UndoOp] = ops(of: .createTree, in: record)
        XCTAssertEqual(trees.count, 1, "one createTree")
        let tree: UndoOp = try XCTUnwrap(trees.first)
        XCTAssertEqual(tree.path, "courses/ICS3U")
        let heldBy: UndoHeldBy = try XCTUnwrap(tree.heldBy, "held by the backup")
        XCTAssertEqual(heldBy.zip, relative(fixture.zipURL, under: fixture.rootURL), "the backup where it is, in Backups")
        XCTAssertFalse(heldBy.zip.hasPrefix(UndoHeldByZip.heldPlace), "never the held place")
        XCTAssertTrue(ops(of: .move, in: record).isEmpty, "the backup is never moved")
        var shelfOps: Int = 0
        for op in record.step.ops where op.path == "courses/.internal/reference-shelf.json" {
            shelfOps += 1
        }
        XCTAssertGreaterThan(shelfOps, 0, "the shelf's record of the arrival is in the step")
        XCTAssertNil(placementOfTheCourse(fixture.coursesDirectoryURL), "filed by its school year")
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "the backup byte for byte")
        XCTAssertEqual(fileNumber(of: fixture.zipURL), backupNumber, "that very backup, in Backups")
        XCTAssertTrue(ops(of: .storeHeld, in: record).isEmpty, "a whole backup holds no pictures")
    }

    /// (1) A small backup: its pictures are held by the step (`storeHeld`).
    func testASmallBackupsPicturesAreHeldByTheStep() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let small: URL = try smallBackup(of: fixture)
        let workspace: WorkspaceModel = try open(fixture)

        await workspace.restoreBackup(try XCTUnwrap(BackupItem.from(fileURL: small, courseCode: "ICS3U")))

        XCTAssertNil(workspace.backupProblem)
        let record: UndoStepRecord = try XCTUnwrap(try stepsOnTheList().first)
        XCTAssertEqual(ops(of: .storeHeld, in: record).count, 1, "the small backup's pictures are held")
        XCTAssertEqual(ops(of: .createTree, in: record).count, 1)
    }

    /// (2) Undo takes the course folder away and puts the shelf back; the
    /// backup stays in Backups, byte for byte.
    func testUndoTakesTheCourseAwayAndLeavesTheBackup() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        try shelveTheCourse(fixture)
        let backupBytes: Data = try Data(contentsOf: fixture.zipURL)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))

        XCTAssertFalse(exists(fixture.courseURL), "the course taken away")
        XCTAssertEqual(placementOfTheCourse(fixture.coursesDirectoryURL), "g-0000abcd", "the shelf as it was")
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "the backup still in Backups")
    }

    /// (3) Redo brings the course back from that same backup.
    func testRedoBringsTheCourseBackFromTheSameBackup() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        try shelveTheCourse(fixture)
        let backupBytes: Data = try Data(contentsOf: fixture.zipURL)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let arrived: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertEqual(redo(root: fixture.rootURL), .redone(seq: seq))

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), arrived, "the course as it arrived")
        XCTAssertNil(placementOfTheCourse(fixture.coursesDirectoryURL), "filed by its school year again")
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "the backup still in Backups")
    }

    /// (3) A small backup: Redo puts its pictures back from the store, so
    /// the course comes back exactly as it arrived.
    func testRedoOfASmallBackupPutsItsPicturesBack() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let small: URL = try smallBackup(of: fixture)
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try XCTUnwrap(BackupItem.from(fileURL: small, courseCode: "ICS3U")))
        let arrived: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        XCTAssertNotNil(arrived["Media/diagram.png"], "the picture came from the store")
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertFalse(exists(fixture.courseURL))
        XCTAssertEqual(redo(root: fixture.rootURL), .redone(seq: seq))

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), arrived, "the picture put back again")
        XCTAssertTrue(exists(small), "the small backup still in Backups")
    }

    /// (4) The backup gone after Undo (Delete Backup): Redo greyed by the
    /// identity check; the backup back where it was (Undo Delete Backup):
    /// Redo offered again.
    func testTheBackupGoneGreysRedoUntilItIsBack() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let record: UndoStepRecord = try XCTUnwrap(try stepsOnTheList().first)
        let root: URL = fixture.rootURL
        XCTAssertEqual(undo(root: root), .undone(seq: record.step.seq))
        let resolve: (UndoWorkingFolder) -> URL? = { (_: UndoWorkingFolder) -> URL? in
            return root
        }
        XCTAssertEqual(UndoHeldByZip.answer(for: record.step, direction: .forward, resolveRoot: resolve), .available)

        let away: URL = root.appendingPathComponent("away.zip")
        try FileManager.default.moveItem(at: fixture.zipURL, to: away)
        XCTAssertEqual(UndoHeldByZip.answer(for: record.step, direction: .forward, resolveRoot: resolve), .zipGone, "Redo greyed")
        XCTAssertNotEqual(redo(root: root), .redone(seq: record.step.seq), "Redo not done")
        XCTAssertFalse(exists(fixture.courseURL), "nothing made")

        try FileManager.default.moveItem(at: away, to: fixture.zipURL)
        XCTAssertEqual(UndoHeldByZip.answer(for: record.step, direction: .forward, resolveRoot: resolve), .available, "offered again")
        XCTAssertEqual(redo(root: root), .redone(seq: record.step.seq))
    }

    /// (5) An arrival, then a restore over it (u7-5b's step), then two
    /// Undos: back to no course at all, the backup still in Backups.
    func testAnArrivalThenARestoreOverItThenTwoUndosLeavesNothing() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        let backupBytes: Data = try Data(contentsOf: fixture.zipURL)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let arrived: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        try WholeCourseFixture.write("Edited after the arrival\n", to: fixture.courseURL.appendingPathComponent("Concepts/Edited.md"))
        workspace.reloadCourses()
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 2, "the arrival, then the restore over it")
        let first: Int = try XCTUnwrap(steps.first).step.seq
        let second: Int = try XCTUnwrap(steps.last).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: second))
        var edited: [String: Data] = arrived
        edited["Concepts/Edited.md"] = Data("Edited after the arrival\n".utf8)
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), edited, "the course as it was before the second restore")
        try FileManager.default.removeItem(at: fixture.courseURL.appendingPathComponent("Concepts/Edited.md"))
        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: first))

        XCTAssertFalse(exists(fixture.courseURL), "no course at all")
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "the backup still in Backups")
    }

    /// (6) The step begins before the `swapping` record, which names it; a
    /// kill at every point of the restore (before the unpack's record,
    /// after the unpack and before the step, between the step's begin and
    /// `swapping`, at the move, between `done` and the close), settled and
    /// recovered, leaves either no step, no course and the shelf as it was,
    /// or the step, the course as it arrived and the shelf changed; never a
    /// staging folder with a record.
    func testKilledAtEachPointIsAllOrNone() async throws {
        var killPoint: Int = 0
        var pointsInTheRestore: Int = 1
        var sawBothEnds: (none: Bool, all: Bool) = (none: false, all: false)
        while killPoint < pointsInTheRestore {
            try await setUpAgain()
            let fixture: WholeCourseFixture = try makeFixture()
            _ = try open(fixture)
            try shelveTheCourse(fixture)
            let killed: URL = fixture.rootURL.deletingLastPathComponent()
                .appendingPathComponent("killed-\(UUID().uuidString)", isDirectory: true)
            defer { try? FileManager.default.removeItem(at: killed) }
            var pointsSeen: Int = 0
            var stepInFlightAtTheSwappingRecord: Bool = false
            var recordNamedTheStepAtTheMove: Bool = false
            let list: URL = listFolder
            let point: Int = killPoint
            let killHere: () throws -> Void = { () throws in
                if pointsSeen == point {
                    try UndoRestoreFromBackupStepTests.copy(fixture.rootURL, to: killed.appendingPathComponent("root"))
                    try UndoRestoreFromBackupStepTests.copy(list, to: killed.appendingPathComponent("list"))
                }
                pointsSeen += 1
            }
            let real: RestoreSwap.Hooks = RestoreSwap.Hooks.real
            let hooks: RestoreSwap.Hooks = RestoreSwap.Hooks(
                step: { (name: String) throws in
                    if name == "record swapping" {
                        let fold: UndoFold? = try? UndoJournal(folderURL: list).read()
                        for record in fold?.inFlight ?? [] where record.step.action?.key == "restoreFromBackup" {
                            stepInFlightAtTheSwappingRecord = true
                        }
                    }
                    try killHere()
                    try real.step(name)
                },
                move: { (source: URL, destination: URL) throws in
                    let fold: UndoFold? = try? UndoJournal(folderURL: list).read()
                    for record in fold?.inFlight ?? [] where record.step.action?.key == "restoreFromBackup" {
                        let stepID: String = "\((try? UndoJournal(folderURL: list).computerID()) ?? "")-\(record.step.seq)"
                        recordNamedTheStepAtTheMove = UndoRestoreFromBackupStepTests.aRestoreRecordNames(
                            stepID, coursesDirectoryURL: fixture.coursesDirectoryURL
                        )
                    }
                    try killHere()
                    try real.move(source, destination)
                },
                moveBack: real.moveBack,
                flushes: false
            )
            try CourseRestorer.restoreBackup(
                try WholeCourseRestoreDoorTests.backup(fixture),
                coursesDirectoryURL: fixture.coursesDirectoryURL,
                beforeTheSwap: { (_: URL) throws in
                    // After the unpack, before the step.
                    try killHere()
                },
                hooks: hooks
            )
            pointsInTheRestore = pointsSeen
            XCTAssertTrue(stepInFlightAtTheSwappingRecord, "the step's begin is on the list before the swapping record")
            XCTAssertTrue(recordNamedTheStepAtTheMove, "the restore's record carries the step")
            let arrived: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

            // The process gone: the next reading settles, the list recovers.
            let killedRoot: URL = killed.appendingPathComponent("root")
            let killedCourses: URL = killedRoot.appendingPathComponent("courses")
            try UndoRestoreFromBackupStepTests.makeEveryRestoreRecordsOwnerGone(coursesDirectoryURL: killedCourses)
            let gone: UndoProcess = UndoProcess(host: "", pid: 2_000_000_005, name: "gone", started: "1.000000")
            let killedList: UndoJournal = UndoJournal(
                folderURL: killed.appendingPathComponent("list"), process: gone, processIsAlive: { _ in false }
            )
            try killedList.withLock { writer in
                _ = UndoRecovery.run(writer, mode: .live, resolveRoot: { _ in killedRoot })
            }
            _ = WholeCourseRestore.settleUnfinishedRestores(in: killedCourses)

            let killedCourse: URL = killedCourses.appendingPathComponent("ICS3U")
            let onTheList: [UndoStepRecord] = try killedList.read().stepsOnTheList
            var applied: [UndoStepRecord] = []
            for record in onTheList where record.phase.isOnTheList && !record.phase.isInFlight {
                applied.append(record)
            }
            XCTAssertTrue(try killedList.read().inFlight.isEmpty, "kill at point \(point): nothing left in flight")
            if applied.isEmpty {
                XCTAssertFalse(exists(killedCourse), "kill at point \(point): no step, so no course")
                XCTAssertEqual(placementOfTheCourse(killedCourses), "g-0000abcd", "kill at point \(point): the shelf as it was")
                sawBothEnds.none = true
            } else {
                XCTAssertEqual(applied.count, 1, "kill at point \(point)")
                XCTAssertEqual(try WholeCourseFixture.snapshot(of: killedCourse), arrived, "kill at point \(point): the course arrived")
                XCTAssertNil(placementOfTheCourse(killedCourses), "kill at point \(point): the shelf changed")
                sawBothEnds.all = true
            }
            XCTAssertEqual(stagingWithARecord(killedCourses), [], "kill at point \(point): no staging with a record left")
            killPoint += 1
        }
        XCTAssertGreaterThan(pointsInTheRestore, 4, "the restore has points to kill at")
        XCTAssertTrue(sawBothEnds.none && sawBothEnds.all, "kills land on both sides")
    }

    /// Rider (review of u7-5b, LOW 1): in shadow, a restore in place that
    /// stops part way leaves no zip of the left-out items behind, since no
    /// list would ever release it.
    func testInShadowAStopPartWayLeavesNoLeftOutZip() async throws {
        JournaledStep.modeOverride = .shadow
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        fixtures.append(fixture)
        try WholeCourseFixture.write("ref: refs/heads/x\n", to: fixture.courseURL.appendingPathComponent("section1/.git/HEAD"))
        let workspace: WorkspaceModel = try open(fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        let staged: URL = fixture.rootURL.appendingPathComponent("staged-\(UUID().uuidString)/ICS3U", isDirectory: true)
        try UndoRestoreFromBackupStepTests.copy(fixture.courseURL, to: staged)
        let step: UndoRestoreBackupStep = UndoRestoreBackupStep(
            courseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL,
            backupURL: fixture.zipURL, archiveURL: archiveURL, mode: .shadow
        )
        step.unpacked = staged.deletingLastPathComponent()
        step.payload = staged
        try step.begin()
        let leftOutZip: URL = try XCTUnwrap(step.leftOutZip, "the left-out items were held")
        XCTAssertTrue(exists(leftOutZip))

        step.finish(restored: false, stoppedPartWay: true)

        XCTAssertFalse(exists(leftOutZip), "no list will release it, so it goes at once")
    }
}
