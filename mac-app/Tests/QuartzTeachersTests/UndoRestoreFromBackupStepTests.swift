import XCTest
@testable import QuartzTeachers

/// #899 u7-5b: Restore for a whole-course backup is ONE step, all or none:
/// one `replaceContents` at `courses/<CODE>` whose `before` is the safety
/// archive the restore makes first (with what that archive leaves out held)
/// and whose `after` is the backup, plus the store's hold for a small
/// backup's pictures; the restore's own record names the step. Undo brings
/// the course back exactly; Redo restores it again; the backup stays in
/// Backups and the safety archive in Archived either way.
@MainActor
final class UndoRestoreFromBackupStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var fixtures: [WholeCourseFixture] = []

    // MARK: - Setting up

    override func setUp() async throws {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-restore-backup-list-\(UUID().uuidString)", isDirectory: true)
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

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// A course with a backup beside it, and in the course what every
    /// archive leaves out: a `.git` below the top, `node_modules`, and
    /// Plantoir's own Obsidian add-ons.
    func makeFixture() throws -> WholeCourseFixture {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        fixtures.append(fixture)
        try giveTheCourseWhatArchivesLeaveOut(fixture.courseURL)
        return fixture
    }

    func carriedAddOns() throws -> URL {
        let resources: URL = try XCTUnwrap(Bundle.main.resourceURL)
        return resources.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName, isDirectory: true)
    }

    func write(_ files: [String: Data], into folder: URL) throws {
        for (path, data) in files {
            let fileURL: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: fileURL)
        }
    }

    func giveTheCourseWhatArchivesLeaveOut(_ courseURL: URL) throws {
        let carried: URL = try carriedAddOns()
        let pluginsURL: URL = courseURL.appendingPathComponent(".obsidian/plugins", isDirectory: true)
        for addOn in ObsidianFigureAddOns.pinned {
            let folder: ObsidianFigureAddOns.FolderInMemory = try XCTUnwrap(
                ObsidianFigureAddOns.carriedFolder(of: addOn, in: carried), "the app carries \(addOn.id)"
            )
            try write(folder.files, into: pluginsURL.appendingPathComponent(addOn.id, isDirectory: true))
        }
        try write([
            "section1/.git/HEAD": Data("ref: refs/heads/section\n".utf8),
            "section1/node_modules/left-pad/index.js": Data("module.exports = 1;\n".utf8),
        ], into: courseURL)
    }

    func open(_ fixture: WholeCourseFixture) throws -> WorkspaceModel {
        return try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
    }

    func stepsOnTheList() throws -> [UndoStepRecord] {
        return try journal().read().stepsOnTheList
    }

    func replaceContents(in record: UndoStepRecord) -> [UndoOp] {
        var found: [UndoOp] = []
        for op in record.step.ops where op.knownKind == .replaceContents {
            found.append(op)
        }
        return found
    }

    func storeHolds(in record: UndoStepRecord) -> [UndoOp] {
        var found: [UndoOp] = []
        for op in record.step.ops where op.knownKind == .storeHeld {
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

    /// The path of a file inside the working folder, as a step names it.
    func relative(_ url: URL, under root: URL) -> String {
        let prefix: String = root.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        let full: String = url.standardizedFileURL.resolvingSymlinksInPath().path
        return full.hasPrefix(prefix) ? String(full.dropFirst(prefix.count)) : full
    }

    /// The safety archives of ICS3U in the backups folder (Archived lists them).
    func safetyArchives(_ fixture: WholeCourseFixture) -> [String] {
        let folder: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U", isDirectory: true)
        var names: [String] = []
        for name in (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [] where name.hasSuffix(".zip") {
            names.append(name)
        }
        return names
    }

    // MARK: - Tests

    /// (1) One step: one `replaceContents` at the course (before: the
    /// safety archive, with what it leaves out held; after: the backup).
    func testRestoreIsOneStep() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        // What backups leave out is kept in Backups and said, as before
        // (the restore's own keeping); not a refusal.
        XCTAssertFalse((workspace.backupProblem ?? "").contains("could not"), workspace.backupProblem ?? "")
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1, "one step, never two or none")
        let record: UndoStepRecord = try XCTUnwrap(steps.first)
        XCTAssertEqual(record.step.action?.key, "restoreFromBackup")
        XCTAssertEqual(record.step.holds, "course")
        let ops: [UndoOp] = replaceContents(in: record)
        XCTAssertEqual(ops.count, 1, "one replaceContents")
        let op: UndoOp = try XCTUnwrap(ops.first)
        XCTAssertEqual(op.path, "courses/ICS3U")
        let before: UndoContentsSide = try XCTUnwrap(op.contentsBefore)
        let after: UndoContentsSide = try XCTUnwrap(op.contentsAfter)
        XCTAssertEqual(after.zip, relative(fixture.zipURL, under: fixture.rootURL), "after is the backup")
        let archives: [String] = safetyArchives(fixture)
        XCTAssertEqual(archives.count, 1, "one safety archive made first")
        XCTAssertEqual(before.zip, "courses/_backups/ICS3U/" + (archives.first ?? ""), "before is the safety archive")
        XCTAssertNotNil(op.leftOut, "what the archive leaves out (a .git below the top, node_modules) is held")
        XCTAssertTrue(storeHolds(in: record).isEmpty, "a whole backup holds no pictures")
    }

    /// (1) A small backup: its pictures are held by the step (`storeHeld`).
    func testASmallBackupsPicturesAreHeldByTheStep() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let small: URL = try smallBackup(of: fixture)
        let workspace: WorkspaceModel = try open(fixture)

        await workspace.restoreBackup(try XCTUnwrap(BackupItem.from(fileURL: small, courseCode: "ICS3U")))

        XCTAssertFalse((workspace.backupProblem ?? "").contains("could not"), workspace.backupProblem ?? "")
        let record: UndoStepRecord = try XCTUnwrap(try stepsOnTheList().first)
        XCTAssertEqual(storeHolds(in: record).count, 1, "the small backup's pictures are held")
        XCTAssertEqual(replaceContents(in: record).count, 1)
        let lists: URL = SharedMediaStore(coursesDirectoryURL: fixture.coursesDirectoryURL).filesURL
            .deletingLastPathComponent().appendingPathComponent("lists", isDirectory: true)
        let seq: Int = record.step.seq
        let holdName: String = "undo-\(try journal().computerID())-\(seq).json"
        XCTAssertTrue(FileManager.default.fileExists(atPath: lists.appendingPathComponent(holdName).path), "the hold is written")
    }

    /// (2) Undo: the course exactly as it was before the restore, a `.git`
    /// below the top and Plantoir's add-ons included, in the same folder.
    func testUndoBringsTheCourseBackExactly() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let folderNumber: UInt64 = fileNumber(of: fixture.courseURL)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        XCTAssertNotEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), asItWas, "the restore changed the course")
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), asItWas, "the course exactly as before")
        XCTAssertEqual(fileNumber(of: fixture.courseURL), folderNumber, "the course folder itself never moved")
    }

    /// (3) Redo: the course's contents are the backup's again.
    func testRedoRestoresItAgain() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let restored: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertEqual(redo(root: fixture.rootURL), .redone(seq: seq))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), restored, "the backup's contents again")
    }

    /// (4) The backup stays in Backups and the safety archive in Archived,
    /// after the restore, after Undo and after Redo.
    func testTheBackupAndTheSafetyArchiveStayEitherWay() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        let backupBytes: Data = try Data(contentsOf: fixture.zipURL)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let archives: [String] = safetyArchives(fixture)
        XCTAssertEqual(archives.count, 1)
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "after the restore")
        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "after Undo")
        XCTAssertEqual(safetyArchives(fixture), archives, "the safety archive stays after Undo")
        XCTAssertEqual(redo(root: fixture.rootURL), .redone(seq: seq))
        XCTAssertEqual(try Data(contentsOf: fixture.zipURL), backupBytes, "after Redo")
        XCTAssertEqual(safetyArchives(fixture), archives, "the safety archive stays after Redo")
    }

    /// (5) The step is written before the restore's first move, and the
    /// restore's own record names it; a kill at each move of the swap,
    /// settled and recovered, leaves either no step and the course as it
    /// was, or the step and the course restored.
    func testKilledAtEachMoveIsAllOrNone() async throws {
        var killPoint: Int = 0
        var movesInTheSwap: Int = 1
        while killPoint < movesInTheSwap {
            try await setUpAgain()
            let fixture: WholeCourseFixture = try makeFixture()
            let workspace: WorkspaceModel = try open(fixture)
            let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
            let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
            let archiveBegan: Date = Date()
            let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
            let killed: URL = fixture.rootURL.deletingLastPathComponent()
                .appendingPathComponent("killed-\(UUID().uuidString)", isDirectory: true)
            defer { try? FileManager.default.removeItem(at: killed) }
            var movesSeen: Int = 0
            var stepInFlightAtTheFirstMove: Bool = false
            var recordNamedTheStep: Bool = false
            let list: URL = listFolder
            let real: RestoreSwap.Hooks = RestoreSwap.Hooks.real
            let point: Int = killPoint
            // A kill at every record write and removal too (the review of
            // u7-5b, LOW 2): between the step's start and `swapping`, and
            // between `done` and the close, as well as at each move.
            var movedYet: Bool = false
            let hooks: RestoreSwap.Hooks = RestoreSwap.Hooks(
                step: { (name: String) throws in
                    if movesSeen == point {
                        try UndoRestoreFromBackupStepTests.copy(fixture.rootURL, to: killed.appendingPathComponent("root"))
                        try UndoRestoreFromBackupStepTests.copy(list, to: killed.appendingPathComponent("list"))
                    }
                    movesSeen += 1
                    try real.step(name)
                },
                move: { (source: URL, destination: URL) throws in
                    if !movedYet {
                        movedYet = true
                        let fold: UndoFold? = try? UndoJournal(folderURL: list).read()
                        for record in fold?.inFlight ?? [] where record.step.action?.key == "restoreFromBackup" {
                            stepInFlightAtTheFirstMove = true
                            let stepID: String = "\((try? UndoJournal(folderURL: list).computerID()) ?? "")-\(record.step.seq)"
                            recordNamedTheStep = UndoRestoreFromBackupStepTests.aRestoreRecordNames(
                                stepID, coursesDirectoryURL: fixture.coursesDirectoryURL
                            )
                        }
                    }
                    if movesSeen == point {
                        // The kill: the disk and the list exactly as they
                        // are at this move, copied aside.
                        try UndoRestoreFromBackupStepTests.copy(fixture.rootURL, to: killed.appendingPathComponent("root"))
                        try UndoRestoreFromBackupStepTests.copy(list, to: killed.appendingPathComponent("list"))
                    }
                    movesSeen += 1
                    try real.move(source, destination)
                },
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
            movesInTheSwap = movesSeen
            XCTAssertTrue(stepInFlightAtTheFirstMove, "the step's begin is on the list before the first move")
            XCTAssertGreaterThan(movesInTheSwap, 4, "kills at the records and removals as well as the moves")
            XCTAssertTrue(recordNamedTheStep, "the restore's record carries the step")

            // Recovery in the killed copy, the process gone.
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
            let killedCourse: [String: Data] = try WholeCourseFixture.snapshot(of: killedCourses.appendingPathComponent("ICS3U"))
            let onTheList: [UndoStepRecord] = try killedList.read().stepsOnTheList
            let restoredNow: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
            if onTheList.isEmpty {
                XCTAssertEqual(killedCourse, asItWas, "kill at point \(point): no step, so the course as it was")
            } else {
                XCTAssertEqual(onTheList.count, 1, "kill at move \(point)")
                XCTAssertEqual(killedCourse, restoredNow, "kill at move \(point): the step, so the course restored")
            }
            killPoint += 1
        }
        XCTAssertGreaterThan(movesInTheSwap, 1, "the swap has moves to kill at")
    }

    /// (6) A page edited after the restore: Undo greyed.
    func testAPageEditedAfterTheRestoreGreysUndo() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let record: UndoStepRecord = try XCTUnwrap(try stepsOnTheList().first)
        XCTAssertTrue(UndoReplaceContents.isAvailable(record.step, direction: .backward, root: fixture.rootURL))

        try WholeCourseFixture.write("Edited since\n", to: fixture.courseURL.appendingPathComponent("Concepts/Edited since.md"))

        XCTAssertFalse(UndoReplaceContents.isAvailable(record.step, direction: .backward, root: fixture.rootURL), "greyed")
    }

    /// (7) The backup deleted after Undo: Redo greyed.
    func testTheBackupDeletedAfterUndoGreysRedo() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let record: UndoStepRecord = try XCTUnwrap(try stepsOnTheList().first)
        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: record.step.seq))
        XCTAssertTrue(UndoReplaceContents.isAvailable(record.step, direction: .forward, root: fixture.rootURL))

        try FileManager.default.removeItem(at: fixture.zipURL)

        XCTAssertFalse(UndoReplaceContents.isAvailable(record.step, direction: .forward, root: fixture.rootURL), "greyed")
    }

    /// (8) A backup of a different course: refused before anything, no step.
    func testABackupOfADifferentCourseIsRefusedWithNoStep() async throws {
        let fixture: WholeCourseFixture = try makeFixture()
        let zipURL: URL = try WholeCourseRestoreDoorTests.zipOfTwoOtherCourses(
            fixture, named: "ICS3U_backup_2026-11-14_101500.zip"
        )
        let workspace: WorkspaceModel = try open(fixture)
        let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        await workspace.restoreBackup(try XCTUnwrap(BackupItem.from(fileURL: zipURL, courseCode: "ICS3U")))

        XCTAssertNotNil(workspace.backupProblem, "refused")
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), asItWas, "nothing moved")
        XCTAssertEqual(try stepsOnTheList().count, 0, "no step")
    }

    /// The review of u7-5a, L1: what an Undo or Redo of the restore keeps
    /// in Backups writes the restore's own `course restore kept files`
    /// line, so nothing of the teacher's stays hidden with nothing said.
    func testWhatARedoKeepsInBackupsIsOnTheTrail() async throws {
        UndoTrail.install()
        let fixture: WholeCourseFixture = try makeFixture()
        let workspace: WorkspaceModel = try open(fixture)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq
        let line: String = "a whole-course restore kept files instead of removing them"
        let afterTheRestore: Int = WholeCourseRestoreDoorTests.timesSaid(line, in: fixture.trailText())

        XCTAssertEqual(undo(root: fixture.rootURL), .undone(seq: seq))
        XCTAssertEqual(redo(root: fixture.rootURL), .redone(seq: seq))

        // Redo's restore keeps `section1/node_modules`, which neither zip
        // holds (Undo put it back from the leftOut zip).
        XCTAssertGreaterThan(
            WholeCourseRestoreDoorTests.timesSaid(line, in: fixture.trailText()), afterTheRestore, fixture.trailText()
        )
    }

    // MARK: - Helpers: kills and small backups

    func setUpAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    /// A small backup of the fixture's backup contents with a picture whose
    /// bytes are in the shared store.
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
        return written.zipURL
    }

    /// Whether a restore record under the courses folder names `stepID`.
    nonisolated static func aRestoreRecordNames(_ stepID: String, coursesDirectoryURL: URL) -> Bool {
        let restoring: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
        for name in (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? [] {
            let recordURL: URL = restoring.appendingPathComponent(name).appendingPathComponent(RestoreSwap.recordName)
            if let record = RestoreSwap.readRecord(at: recordURL), record.journalStep == stepID {
                return true
            }
        }
        return false
    }

    /// Every restore record under the courses folder, its owner made a
    /// process that has gone, as a kill leaves it.
    static func makeEveryRestoreRecordsOwnerGone(coursesDirectoryURL: URL) throws {
        let restoring: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
        for name in (try? FileManager.default.contentsOfDirectory(atPath: restoring.path)) ?? [] {
            let recordURL: URL = restoring.appendingPathComponent(name).appendingPathComponent(RestoreSwap.recordName)
            guard var record = RestoreSwap.readRecord(at: recordURL) else {
                continue
            }
            record.owner = try StagedRestore.goneOwner()
            try RestoreSwap.writeRecord(record, to: recordURL, flushes: false)
        }
    }

    /// A copy of a folder, links kept as links.
    nonisolated static func copy(_ folder: URL, to destination: URL) throws {
        try FileManager.default.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
        let ditto: Process = Process()
        ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        ditto.arguments = [folder.path, destination.path]
        try ditto.run()
        ditto.waitUntilExit()
    }
}
