import XCTest
@testable import QuartzTeachers

/// Delete Archive moves the archive to the Trash as ONE Undo step, nothing
/// asked (#899 U5c, Russell's round 6 Q2). Every test works in a scratch
/// working folder, with its own Undo list and a fixture Trash folder: no
/// test ever puts anything into, or takes anything out of, the real Trash.
@MainActor
final class UndoDeleteArchiveStepTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    var previousStore: ProblemReportStore = ActivityTrail.store

    static let archiveName: String = "ICS3U-section2_2026-12-01_090000.zip"

    // MARK: - Computed properties

    var root: URL {
        return scratchURL.appendingPathComponent("folder", isDirectory: true)
    }

    var trashFolder: URL {
        return scratchURL.appendingPathComponent("Trash", isDirectory: true)
    }

    var journal: UndoJournal {
        return UndoJournal(folderURL: scratchURL.appendingPathComponent("undo", isDirectory: true))
    }

    // MARK: - Functions

    override func setUp() async throws {
        scratchURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("UndoDeleteArchiveStepTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses/_backups/ICS3U"), withIntermediateDirectories: true
        )
        FileManager.default.createFile(atPath: root.appendingPathComponent("preview.sh").path, contents: Data())
        UndoJournalLocation.folderOverride = scratchURL.appendingPathComponent("undo", isDirectory: true)
        UndoTrashLocation.override = UndoFixtureTrash(folder: trashFolder)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousStore
        UndoJournalLocation.folderOverride = nil
        UndoTrashLocation.override = nil
        try? FileManager.default.removeItem(at: scratchURL)
    }

    /// The archive lines the trail holds, without their time stamps.
    func archiveTrailLines() -> [String] {
        var found: [String] = []
        for line in ActivityTrail.store.activityText(includingPrompts: true).components(separatedBy: "\n") {
            guard let range = line.range(of: " · ") else {
                continue
            }
            let what: String = String(line[range.upperBound...])
            if what.contains("archive of") {
                found.append(what)
            }
        }
        return found
    }

    func makeArchive() throws -> URL {
        let url: URL = root.appendingPathComponent("courses/_backups/ICS3U/\(UndoDeleteArchiveStepTests.archiveName)")
        try Data("PK \(UndoDeleteArchiveStepTests.archiveName)\n".utf8).write(to: url)
        return url
    }

    func openModel() -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        return model
    }

    func archive(in model: WorkspaceModel) throws -> ArchivedItem {
        var match: ArchivedItem? = nil
        for item in model.archivedItems where item.fileURL.lastPathComponent == UndoDeleteArchiveStepTests.archiveName {
            match = item
        }
        return try XCTUnwrap(match, "the archive is not in the list")
    }

    func listed(in model: WorkspaceModel) -> Bool {
        for item in model.archivedItems where item.fileURL.lastPathComponent == UndoDeleteArchiveStepTests.archiveName {
            return true
        }
        return false
    }

    func steps() throws -> [UndoStepRecord] {
        return try journal.read().stepsOnTheList
    }

    /// (1) Delete Archive: one step, the file in the fixture Trash, the
    /// row gone, nothing asked and no alert.
    func testDeleteArchiveIsOneStepAndGoesToTheTrash() throws {
        let zip: URL = try makeArchive()
        let model: WorkspaceModel = openModel()
        model.deleteArchive(try archive(in: model))
        XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path))
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: trashFolder.appendingPathComponent(UndoDeleteArchiveStepTests.archiveName).path
        ), "the archive is in the Trash, not deleted for good")
        XCTAssertFalse(listed(in: model))
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1)
        XCTAssertEqual(records.first?.step.action?.key, "deleteArchive")
        XCTAssertEqual(records.first?.step.ops.count, 1)
        XCTAssertEqual(records.first?.step.ops.first?.kind, "trash")
        XCTAssertNil(model.backupProblem)
        XCTAssertNil(model.archiveDeleteForGoodRequest, "nothing asked")
    }

    /// (2) Undo puts it back byte for byte.
    func testUndoPutsTheArchiveBackByteForByte() throws {
        let zip: URL = try makeArchive()
        let before: Data = try Data(contentsOf: zip)
        let model: WorkspaceModel = openModel()
        model.deleteArchive(try archive(in: model))
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: zip), before)
    }

    /// (3) A drive with no Trash: U5b's question, with the archive's file
    /// name; Delete removes it for good with no step; Cancel leaves it.
    func testADriveWithNoTrashAsksAndDeleteRemovesItWithNoStep() throws {
        let zip: URL = try makeArchive()
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteArchiveStepTests.archiveName,
            error: CocoaError(.featureUnsupported)
        )
        let model: WorkspaceModel = openModel()
        let item: ArchivedItem = try archive(in: model)
        model.deleteArchive(item)
        XCTAssertEqual(model.archiveDeleteForGoodRequest, ArchivesToDeleteForGood(items: [item], groupName: ""))
        XCTAssertEqual(
            model.archiveDeleteForGoodRequest?.questionTitle,
            BackupDeleteWording.noTrashTitle(fileName: UndoDeleteArchiveStepTests.archiveName)
        )
        XCTAssertEqual(
            model.archiveDeleteForGoodRequest?.questionMessage,
            "This drive has no Trash, so Undo can\u{2019}t bring the archive back.\n\nIt will be deleted immediately."
        )
        XCTAssertNil(model.backupProblem, "the question, not a failure")
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))

        model.deleteArchivesForGood(ArchivesToDeleteForGood(items: [item], groupName: ""))
        XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path))
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: trashFolder.appendingPathComponent(UndoDeleteArchiveStepTests.archiveName).path
        ))
        XCTAssertEqual(try steps().count, 0)
        XCTAssertFalse(listed(in: model))
        XCTAssertNil(model.archiveDeleteForGoodRequest)
    }

    /// (4) Any other failure (no permission): today's alert, nothing asked.
    func testAPermissionErrorShowsTodaysAlertAndAsksNothing() throws {
        let zip: URL = try makeArchive()
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteArchiveStepTests.archiveName,
            error: CocoaError(.fileWriteNoPermission)
        )
        let model: WorkspaceModel = openModel()
        model.deleteArchive(try archive(in: model))
        XCTAssertNil(model.archiveDeleteForGoodRequest)
        XCTAssertEqual(model.backupProblemTitle, BackupProblemTitle.deletingArchive)
        XCTAssertEqual(model.backupProblem, CocoaError(.fileWriteNoPermission).localizedDescription)
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))
        XCTAssertEqual(try steps().count, 0)
    }

    /// (5) The trail line says the archive was moved to the Trash, and
    /// the no-Trash delete says deleted.
    func testTheTrailLineSaysMovedToTheTrash() throws {
        _ = try makeArchive()
        let model: WorkspaceModel = openModel()
        model.deleteArchive(try archive(in: model))
        XCTAssertEqual(
            archiveTrailLines(),
            ["moved the archive of ICS3U Section 2 to the Trash: \(UndoDeleteArchiveStepTests.archiveName)"]
        )
    }

    /// (6) The no-Trash delete leaves "deleted", not "moved".
    func testTheNoTrashDeleteSaysDeleted() throws {
        _ = try makeArchive()
        let model: WorkspaceModel = openModel()
        model.deleteArchivesForGood(ArchivesToDeleteForGood(items: [try archive(in: model)], groupName: ""))
        XCTAssertEqual(
            archiveTrailLines(),
            ["deleted the archive of ICS3U Section 2: \(UndoDeleteArchiveStepTests.archiveName)"]
        )
    }

    /// (7) The step cannot be written down: the archive stays, and the
    /// alert says Russell's ruled sentence (round 11, 2026-12-13).
    func testAStepThatCannotBeWrittenDownSaysSoAndHowToRecover() throws {
        let zip: URL = try makeArchive()
        let blocker: URL = scratchURL.appendingPathComponent("blocker")
        try Data("not a folder\n".utf8).write(to: blocker)
        UndoJournalLocation.folderOverride = blocker.appendingPathComponent("undo", isDirectory: true)
        let model: WorkspaceModel = openModel()
        model.deleteArchive(try archive(in: model))
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))
        let expected: String = try UndoDeleteBackupStepTests.notMovedSentence(
            "couldNotRecord", count: 1, thing: "archive", action: "Delete Archive"
        )
        XCTAssertEqual(
            expected,
            "Another change was still being saved, so the archive was left where it was. Try Delete Archive again in a moment."
        )
        XCTAssertEqual(model.backupProblem, expected)
        // The refused-before-the-trash path names the archive too (a refusal
        // a test cannot make without a damaged list; read from the source).
        let source: String = try String(
            contentsOf: UndoDeleteBackupStepTests.repositoryRoot()
                .appendingPathComponent("mac-app/QuartzTeachers/Models/WorkspaceModel.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(source.contains(
            "showArchiveProblem(WorkspaceModel.whyNotMoved(refusal: refused.refusal, thing: \"archive\", count: 1, action: action))"
        ))
    }

    /// (8) No confirmation is left in the views, and the titles have no
    /// ellipsis (HIG, Menus).
    func testNoConfirmationAndNoEllipsis() throws {
        let views: URL = UndoDeleteBackupStepTests.repositoryRoot().appendingPathComponent("mac-app/QuartzTeachers")
        let sidebar: String = try String(contentsOf: views.appendingPathComponent("Views/SidebarView.swift"), encoding: .utf8)
        let window: String = try String(contentsOf: views.appendingPathComponent("Views/MainWindowView.swift"), encoding: .utf8)
        let menus: String = try String(contentsOf: views.appendingPathComponent("App/SubjectMenus.swift"), encoding: .utf8)
        XCTAssertFalse(sidebar.contains("Delete this archive of"))
        XCTAssertFalse(sidebar.contains("This deletes the archive for good"))
        for source in [sidebar, window, menus] {
            XCTAssertFalse(source.contains("Delete Archive\u{2026}"))
        }
        XCTAssertTrue(menus.contains("item(deleteArchiveTitle, .deleteArchive, enabled)"))
        XCTAssertEqual(BackupDeleteWording.deleteArchivesCommand(count: 1), "Delete Archive")
    }
}
