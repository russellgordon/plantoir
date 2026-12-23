import XCTest
@testable import QuartzTeachers

/// What the limit on backup space (#1063) never removes
/// (`backups.spaceLimit.neverRemoved`), one guard to a test. In each, only
/// that guard stands between the backup and the Trash: the held one is the
/// oldest, there is a newer one, and the rest would fit without it.
@MainActor
final class BackupSpaceHoldsTests: BackupSpaceTestCase {

    // MARK: - Stored properties

    private var other: Process?

    // MARK: - Setting up

    override func tearDown() async throws {
        if let other, other.isRunning {
            other.terminate()
            other.waitUntilExit()
        }
        other = nil
        try await super.tearDown()
    }

    // MARK: - Something in this app holds it

    func testABackupBeingRestoredStays() async throws {
        let restoring: URL = try makeAssistants(day: 1, megabytes: 700)
        CourseActivity.beginRestore(folderPath: rootURL.path, courseCode: "ICS3U")
        try await assertStays(restoring, newestCourse: "MPM2D")
    }

    func testABackupOfACourseBeingCopiedStays() async throws {
        let copied: URL = try makeAssistants(day: 1, megabytes: 700)
        CourseActivity.beginCopy(folderPath: rootURL.path, courseCode: "ICS3U")
        try await assertStays(copied, newestCourse: "MPM2D")
    }

    func testABackupBeingReadStays() async throws {
        let read: URL = try makeAssistants(day: 1, megabytes: 700)
        BackupsInUse.begin(read)
        defer {
            BackupsInUse.end(read)
        }
        try await assertStays(read)
    }

    /// The assistant's window closed while its Restore Section runs: the
    /// restore holds the backup, not the window, and lets go when it ends.
    func testTheAssistantsRestoreHoldsItsBackupWhenTheWindowCloses() async throws {
        let copy: URL = try makeAssistants(day: 1, megabytes: 700)
        let newest: URL = try makeAssistants(day: 2, course: "MPM2D", megabytes: 600)
        AssistActivity.begin(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
        AssistActivity.holdBackups(folderPath: rootURL.path, courseCode: "ICS3U", sectionNumber: 1) {
            return [copy]
        }
        let session: AssistSession = AssistSession(courseCode: "ICS3U", sectionNumber: 1, workingFolder: rootURL)
        var wasThereAfterThePass: Bool?
        session.putTheSectionBack = { _, _ in
            session.finish()
            XCTAssertNil(AssistActivity.active, "the window's claim has gone")
            _ = await self.startPass(after: newest, settings: self.makeSettings()).value
            wasThereAfterThePass = self.isThere(copy)
            throw CocoaError(.fileReadUnknown)
        }

        let restore: Task<Void, Never> = try XCTUnwrap(session.restoreSection(from: copy))
        // Still the turn of the press: the restore's own task has not begun.
        XCTAssertTrue(BackupsInUse.paths.contains(BackupSpace.comparablePath(copy)), "not held from the press")
        await restore.value

        XCTAssertEqual(wasThereAfterThePass, true, "moved to the Trash while it was being read")
        XCTAssertFalse(BackupsInUse.paths.contains(BackupSpace.comparablePath(copy)), "held after the restore ended")
    }

    /// From the press in the Restore question, before the restore runs.
    func testARestoreHoldsItsBackupFromThePress() throws {
        let pressed: URL = try makeAssistants(day: 1, megabytes: 1)
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: pressed, courseCode: "ICS3U"))
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.startRestoring(item, section: nil)
        XCTAssertTrue(BackupsInUse.paths.contains(BackupSpace.comparablePath(pressed)))
    }

    func testABackupARestoreQuestionIsAboutStays() async throws {
        let asked: URL = try makeAssistants(day: 1, megabytes: 700)
        let model: WorkspaceModel = openAWindow()
        model.backupRestoreRequest = try XCTUnwrap(BackupItem.from(fileURL: asked, courseCode: "ICS3U"))
        try await assertStays(asked)
    }

    /// Taken hold of while the pass measured: asked afterwards, so it stays.
    func testAHoldTakenDuringTheMeasuringCounts() async throws {
        let taken: URL = try makeAssistants(day: 1, megabytes: 700)
        BackupSpaceKeeper.onceMeasuredForTests = {
            BackupsInUse.begin(taken)
        }
        defer {
            BackupsInUse.end(taken)
        }
        try await assertStays(taken)
    }

    /// The conversation holds its copy in the turn the copy ends in: a task
    /// already waiting for the main actor sees it held.
    func testAConversationHoldsItsCopyAtOnce() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let copy: URL = try makeAssistants(day: 1, megabytes: 1)
        var heldInTheNextTurn: [URL] = []
        var nextTurn: Task<Void, Never>?
        made.runner.backUpACourse = { _, _, _ in
            nextTurn = Task { @MainActor in
                heldInTheNextTurn = made.runner.backupsThisConversationMade
            }
            return copy
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "One.", in: made.course)
        _ = await AssistFixture.run("publish_pages", with: ["pages": "Unit 1, Day 1"], on: made.runner)
        await nextTurn?.value
        XCTAssertEqual(heldInTheNextTurn, [copy])
    }

    // MARK: - The Undo list

    func testABackupAStepOnTheUndoListNamesStays() async throws {
        let named: URL = try makeAssistants(day: 1, megabytes: 500)
        let next: URL = try makeAssistants(day: 2, megabytes: 500)
        let newest: URL = try makeAssistants(day: 3, megabytes: 100)
        try recordAStep(naming: named)

        XCTAssertEqual(UndoHeldByZip.zipsTheListMayNeed(root: rootURL)?.count, 1, "the list reads")

        let outcome: BackupSpaceKeeper.Outcome = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertTrue(isThere(named))
        XCTAssertEqual(outcome.moved.first?.lastPathComponent, next.lastPathComponent, "the list was read, and only it is held")
    }

    /// A list that cannot be read holds everything.
    func testAnUndoListThatCannotBeReadHoldsEverything() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        try recordAStep(naming: try makeAssistants(day: 2, megabytes: 1))
        let list: UndoJournal = UndoJournal(folderURL: try XCTUnwrap(UndoJournalLocation.folderOverride))
        let segment: URL = list.segmentURL(number: try XCTUnwrap(try list.segmentNumbers().last))
        let handle: FileHandle = try FileHandle(forWritingTo: segment)
        try handle.seekToEnd()
        try handle.write(contentsOf: Data("not a line this version knows\n".utf8))
        try handle.close()
        try await assertStays(oldest)
    }

    func testAFolderIdentifierThatCannotBeReadHoldsEverything() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        let identifier: URL = FolderIdentityFile.fileURL(forWorkingFolder: rootURL)
        try FileManager.default.createDirectory(at: identifier.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("no identifier\n".utf8).write(to: identifier)
        try await assertStays(oldest)
    }

    // MARK: - Another program

    func testABackupAnotherSessionRecordedStays() async throws {
        let recorded: URL = try makeAssistants(day: 1, megabytes: 700)
        try writeOthers("ICS3U.held-backup.\(try otherProgram())", recorded.path)
        try await assertStays(recorded)
    }

    /// Made since the session began, and not recorded.
    func testABackupMadeSinceAnotherSessionBeganStays() async throws {
        let unrecorded: URL = try makeAssistants(day: 5, megabytes: 700)
        try writeOthersLease(kind: "assist", taken: "2026-09-04T00:00:00.0000000Z")
        try await assertStays(unrecorded, newestDay: 9)
    }

    func testABackupOfACourseAnotherProgramIsWritingStays() async throws {
        let restoring: URL = try makeAssistants(day: 1, megabytes: 700)
        try writeOthersLease(kind: "build", taken: "2026-09-04T00:00:00.0000000Z")
        try await assertStays(restoring, newestCourse: "MPM2D")
    }

    func testWhatCannotBeReadOfAnotherProgramHoldsEverything() async throws {
        let oldest: URL = try makeAssistants(day: 1, course: "MPM2D", megabytes: 700)
        let pid: Int32 = try otherProgram()
        let unreadable: URL = activityFolder.appendingPathComponent("ICS3U.held-backup.\(pid)")
        try FileManager.default.createDirectory(at: unreadable, withIntermediateDirectories: true)
        try await assertStays(oldest, newestCourse: "MPM2D")
        try FileManager.default.removeItem(at: unreadable)

        try writeOthersLease(kind: "assist", taken: "some time ago")
        try await assertStays(oldest, newestCourse: "MPM2D")
    }

    /// The process an outside assistant talks to cannot see what the app's
    /// windows hold, so it removes nothing at all.
    func testTheProcessAnOutsideAssistantTalksToRemovesNothing() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        AssistMCPServer.isServing = true
        try await assertStays(oldest)
    }

    // MARK: - The newest, and passes close together

    /// Another was just made, yet the newest is not it.
    func testTheNewestStaysThoughAnotherWasJustMade() async throws {
        let justMade: URL = try makeAssistants(day: 1, megabytes: 600)
        let newest: URL = try makeAssistants(day: 2, course: "MPM2D", megabytes: 600)

        _ = await startPass(after: justMade, settings: makeSettings()).value

        XCTAssertTrue(isThere(newest))
        XCTAssertTrue(isThere(justMade))
    }

    func testTwoSavedTogetherNeverLeaveNone() async throws {
        let first: URL = try makeAssistants(day: 1, megabytes: 600)
        let second: URL = try makeAssistants(day: 2, course: "MPM2D", megabytes: 600)
        let settings: AppSettings = makeSettings()

        let one: Task<BackupSpaceKeeper.Outcome, Never> = startPass(after: first, settings: settings)
        let two: Task<BackupSpaceKeeper.Outcome, Never> = startPass(after: second, settings: settings)
        _ = await one.value
        _ = await two.value

        XCTAssertTrue(isThere(second))
    }

    /// One whose own pass has not run yet is kept by the pass before it.
    func testABackupWaitingForItsOwnPassStays() async throws {
        let waiting: URL = try makeAssistants(day: 1, megabytes: 700)
        let older: URL = try makeAssistants(day: 2, megabytes: 1)
        _ = try makeAssistants(day: 3, megabytes: 600)
        let settings: AppSettings = makeSettings()

        let one: Task<BackupSpaceKeeper.Outcome, Never> = startPass(after: older, settings: settings)
        let two: Task<BackupSpaceKeeper.Outcome, Never> = startPass(after: waiting, settings: settings)
        _ = await one.value
        _ = await two.value

        XCTAssertTrue(isThere(waiting))
    }

    func testThePassesOfOneFolderRunOneAfterAnother() async throws {
        let backup: URL = try makeAssistants(day: 1, megabytes: 1)
        let settings: AppSettings = makeSettings()
        var underWay: [Int] = []
        BackupSpaceKeeper.onceMeasuredForTests = {
            underWay.append(BackupSpaceKeeper.passesUnderWay)
        }

        var passes: [Task<BackupSpaceKeeper.Outcome, Never>] = []
        for _ in 1...3 {
            passes.append(startPass(after: backup, settings: settings))
        }
        for pass in passes {
            _ = await pass.value
        }

        XCTAssertEqual(underWay, [1, 1, 1])
        XCTAssertEqual(BackupSpace.lastMeasuredOnTheMainThread.value, false, "the measuring held up the window")
    }

    /// Deleted by the teacher while the pass measured: no longer counted.
    func testABackupDeletedDuringTheMeasuringIsNotCounted() async throws {
        let deleted: URL = try makeBackup("ICS3U_backup_2026-08-01_120000.zip", course: "ICS3U", megabytes: 600)
        let oldest: URL = try makeAssistants(day: 1, megabytes: 300)
        let newest: URL = try makeAssistants(day: 2, megabytes: 300)
        BackupSpaceKeeper.onceMeasuredForTests = {
            try? FileManager.default.removeItem(at: deleted)
        }

        let outcome: BackupSpaceKeeper.Outcome = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertTrue(isThere(oldest))
        XCTAssertEqual(outcome.inUse, 600_000_000)
    }

    // MARK: - The pictures of a removed backup

    /// Held as Delete Backup holds them, so the backup can come back whole:
    /// still there after the day an unneeded picture waits, gone once the
    /// 61 days are over.
    func testARemovedBackupsPicturesAreHeldAsDeleteBackupHoldsThem() async throws {
        let small: (zip: URL, picture: URL) = try makeSmallBackup()
        let newest: URL = try makeAssistants(day: 2, megabytes: 500)
        let sweepsBefore: Int = SharedMediaSweeping.startCount

        _ = await startPass(after: newest, settings: makeSettings()).value
        await SharedMediaSweeping.lastStarted?.value

        XCTAssertTrue(isInTheTrash(small.zip))
        XCTAssertEqual(SharedMediaSweeping.startCount, sweepsBefore + 1)
        sweep(daysFromNow: 3)
        sweep(daysFromNow: 60)
        XCTAssertTrue(isThere(small.picture))
        sweep(daysFromNow: 62)
        sweep(daysFromNow: 64)
        XCTAssertFalse(isThere(small.picture), "held longer than a Delete Backup")
    }

    /// No hold, no move.
    func testABackupWhosePicturesCannotBeHeldStays() async throws {
        let small: (zip: URL, picture: URL) = try makeSmallBackup()
        let newest: URL = try makeAssistants(day: 2, megabytes: 500)
        let lists: URL = SharedMediaStore(coursesDirectoryURL: courses).listsURL
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: lists.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: lists.path)
        }

        let outcome: BackupSpaceKeeper.Outcome = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertTrue(isThere(small.zip))
        XCTAssertEqual(outcome.couldNotMove, 1)
    }

    /// The Trash refused: the hold goes with it.
    func testAMoveThatFailsLetsItsPicturesGo() async throws {
        _ = try makeSmallBackup()
        let newest: URL = try makeAssistants(day: 2, megabytes: 500)
        UndoTrashLocation.override = BackupSpaceLimitTests.NoTrash()

        _ = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertEqual(try holds(), [])
    }

    // MARK: - Helpers

    /// Makes a newer backup that leaves the folder over the limit, runs its
    /// pass, and asserts that `held` stayed.
    private func assertStays(
        _ held: URL, newestCourse: String = "ICS3U", newestDay: Int = 8, line: UInt = #line
    ) async throws {
        let newest: URL = try makeAssistants(day: newestDay, course: newestCourse, megabytes: 600)
        _ = await startPass(after: newest, settings: makeSettings()).value
        XCTAssertTrue(isThere(held), "moved to the Trash", line: line)
    }

    private func recordAStep(naming zip: URL) throws {
        guard case .file(let identity) = UndoFileIdentity.read(atPath: zip.path) else {
            return XCTFail("the zip's identity did not read")
        }
        let sha: String = UndoHash.sha256(of: Data("a listing".utf8))
        var op: UndoOp = UndoOp(kind: UndoOpKind.removeTree.rawValue, path: "courses/ICS3U")
        op.listingSha = sha
        op.blobs = [sha]
        op.heldBy = UndoHeldBy(
            zip: "courses/_backups/ICS3U/" + zip.lastPathComponent, identity: identity, inZip: "ICS3U"
        )
        let journal: UndoJournal = try UndoJournalLocation.standardJournal(forWorkingFolderAt: rootURL)
        let folderID: String = try FolderIdentityFile.identifier(forWorkingFolder: rootURL)
        try journal.withLock { writer in
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-16T00:00:00Z", action: UndoAction(key: "removeCourse", arguments: [:]),
                madeBy: "menu", workingFolder: UndoWorkingFolder(id: folderID, pathAtTheTime: rootURL.path), course: "ICS3U",
                section: nil, actionClass: "A", holds: "course", ops: [op]
            )
            try writer.append(UndoEventLine(seq: 1, event: .begin, step: step, process: journal.process))
            try writer.append(UndoEventLine(seq: 1, event: .applied))
            try writer.sync()
        }
    }

    /// Another program, a real process the liveness reader can see.
    private func otherProgram() throws -> Int32 {
        if let other {
            return other.processIdentifier
        }
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/sleep")
        process.arguments = ["120"]
        try process.run()
        other = process
        return process.processIdentifier
    }

    private func writeOthers(_ name: String, _ text: String) throws {
        try FileManager.default.createDirectory(at: activityFolder, withIntermediateDirectories: true)
        try Data(text.utf8).write(to: activityFolder.appendingPathComponent(name))
    }

    private func writeOthersLease(kind: String, taken: String) throws {
        let pid: Int32 = try otherProgram()
        let start: String = ProcessLiveness.startTime(ofProcess: pid) ?? ""
        try writeOthers(
            WorkLeaseFiles.fileName(courseCode: "ICS3U", kind: kind, pid: pid), "\(pid)\nsleep\n\(taken)\n\(start)\n"
        )
    }

    /// A small backup of 1 September: 100 MB, and one picture in the store
    /// listed as 600 MB.
    private func makeSmallBackup() throws -> (zip: URL, picture: URL) {
        let name: String = "ICS3U_backup_2026-09-01_120000_assistant-section1_shared-media.zip"
        let zip: URL = try makeBackup(name, course: "ICS3U", megabytes: 100)
        let checksum: String = String(repeating: "a", count: 64)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)
        let picture: URL = store.fileURL(forChecksum: checksum)
        try FileManager.default.createDirectory(at: picture.deletingLastPathComponent(), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: store.listsURL, withIntermediateDirectories: true)
        try Data("picture".utf8).write(to: picture)
        let list: SharedMediaList = SharedMediaList(
            course: "ICS3U", backupName: name, writtenAt: Date(), host: SharedMediaStore.thisComputer,
            media: [SharedMediaList.MediaFile(
                path: "Media/a.png", sha256: checksum, size: 600_000_000, modified: Date(), mode: 0o644
            )],
            folders: []
        )
        try list.encoded().write(to: store.listsURL.appendingPathComponent("backup-\(name).json"))
        return (zip, picture)
    }

    private func sweep(daysFromNow days: Double) {
        let then: Date = Date().addingTimeInterval(days * 86_400)
        SharedMediaStore(coursesDirectoryURL: courses, clock: { then }).sweep()
    }

    private func holds() throws -> [String] {
        let lists: URL = SharedMediaStore(coursesDirectoryURL: courses).listsURL
        var found: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: lists.path) where name.hasPrefix("undo-") {
            found.append(name)
        }
        return found
    }
}
