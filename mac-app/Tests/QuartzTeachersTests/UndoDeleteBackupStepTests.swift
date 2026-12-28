import XCTest
@testable import QuartzTeachers

/// Delete Backup moves each backup to the Trash as ONE Undo step, nothing
/// asked (#899 U5b, Russell's round 6 Q2). Every test works in a scratch
/// working folder, with its own Undo list and a fixture Trash folder: no
/// test ever puts anything into, or takes anything out of, the real Trash.
@MainActor
final class UndoDeleteBackupStepTests: XCTestCase {

    // MARK: - Stored properties

    var scratchURL: URL = URL(fileURLWithPath: NSTemporaryDirectory())

    static let firstName: String = "ICS3U_backup_2026-12-01_090000.zip"

    static let secondName: String = "ICS3U_backup_2026-12-02_090000.zip"

    static let thirdName: String = "ICS3U_backup_2026-12-03_090000.zip"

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
            .appendingPathComponent("UndoDeleteBackupStepTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses/_backups/ICS3U"), withIntermediateDirectories: true
        )
        FileManager.default.createFile(atPath: root.appendingPathComponent("preview.sh").path, contents: Data())
        UndoJournalLocation.folderOverride = scratchURL.appendingPathComponent("undo", isDirectory: true)
        UndoTrashLocation.override = UndoFixtureTrash(folder: trashFolder)
    }

    override func tearDown() async throws {
        _ = await SharedMediaSweeping.lastStarted?.value
        UndoJournalLocation.folderOverride = nil
        UndoTrashLocation.override = nil
        try? FileManager.default.removeItem(at: scratchURL)
    }

    func makeBackup(named name: String) throws -> URL {
        let url: URL = root.appendingPathComponent("courses/_backups/ICS3U/\(name)")
        try Data("PK \(name)\n".utf8).write(to: url)
        return url
    }

    func openModel() -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        return model
    }

    func item(named name: String, in model: WorkspaceModel) throws -> BackupItem {
        var match: BackupItem? = nil
        for item in model.backupItems where item.fileURL.lastPathComponent == name {
            match = item
        }
        return try XCTUnwrap(match, "\(name) is not in the list")
    }

    func listed(_ name: String, in model: WorkspaceModel) -> Bool {
        for item in model.backupItems where item.fileURL.lastPathComponent == name {
            return true
        }
        return false
    }

    func steps() throws -> [UndoStepRecord] {
        return try journal.read().stepsOnTheList
    }

    func opKinds(of record: UndoStepRecord) -> [String] {
        var kinds: [String] = []
        for op in record.step.ops {
            kinds.append(op.kind)
        }
        return kinds
    }

    func countOf(_ kind: String, in kinds: [String]) -> Int {
        var count: Int = 0
        for each in kinds where each == kind {
            count += 1
        }
        return count
    }

    /// (1) One backup: one step, the file in the Trash, the list without it.
    func testOneBackupIsOneStepAndGoesToTheTrash() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        let model: WorkspaceModel = openModel()
        model.requestDeleteBackup(try item(named: UndoDeleteBackupStepTests.firstName, in: model))
        XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path))
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: trashFolder.appendingPathComponent(UndoDeleteBackupStepTests.firstName).path
        ), "the backup is in the Trash, not deleted for good")
        XCTAssertFalse(listed(UndoDeleteBackupStepTests.firstName, in: model))
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1)
        XCTAssertEqual(records.first?.step.action?.key, "deleteBackup")
        XCTAssertNil(model.backupProblem)
    }

    /// (2) Undo puts it back byte for byte.
    func testUndoPutsTheBackupBackByteForByte() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        let before: Data = try Data(contentsOf: zip)
        let model: WorkspaceModel = openModel()
        model.requestDeleteBackup(try item(named: UndoDeleteBackupStepTests.firstName, in: model))
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: zip), before)
    }

    /// (3) Three backups: ONE step with three `trash` ops; Undo puts all back.
    func testThreeBackupsAreOneStepOfThreeTrashOps() throws {
        var zips: [URL] = []
        var names: [String] = [UndoDeleteBackupStepTests.firstName, UndoDeleteBackupStepTests.secondName]
        names.append(UndoDeleteBackupStepTests.thirdName)
        for name in names {
            zips.append(try makeBackup(named: name))
        }
        let model: WorkspaceModel = openModel()
        var chosen: [BackupItem] = []
        for name in names {
            chosen.append(try item(named: name, in: model))
        }
        model.deleteBackups(chosen, following: [])
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "one step for the whole delete")
        XCTAssertEqual(countOf("trash", in: opKinds(of: try XCTUnwrap(records.first))), 3)
        XCTAssertEqual(journal.undoNewest(), .undone(seq: 1))
        for zip in zips {
            XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))
        }
    }

    /// (4) One of three fails its trash call: the step holds the other two,
    /// and the failure sentence names the one.
    func testAFailedTrashCallLeavesItOutAndTheRestStillGo() throws {
        var names: [String] = [UndoDeleteBackupStepTests.firstName, UndoDeleteBackupStepTests.secondName]
        names.append(UndoDeleteBackupStepTests.thirdName)
        for name in names {
            _ = try makeBackup(named: name)
        }
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteBackupStepTests.secondName,
            error: CocoaError(.fileWriteNoPermission)
        )
        let model: WorkspaceModel = openModel()
        var chosen: [BackupItem] = []
        for name in names {
            chosen.append(try item(named: name, in: model))
        }
        let deletion: WorkspaceModel.BackupDeletion = model.deleteBackups(chosen, following: [])
        XCTAssertEqual(deletion.deleted.count, 2)
        XCTAssertEqual(deletion.failed.count, 1)
        XCTAssertEqual(countOf("trash", in: opKinds(of: try XCTUnwrap(try steps().first))), 2)
        XCTAssertTrue(model.backupProblem?.contains("1 backup could not be deleted") ?? false, model.backupProblem ?? "")
    }

    /// (5) A backup the open assistant conversation holds is refused at
    /// once: nothing moved, no step.
    func testABackupTheAssistantHoldsIsRefusedAtOnce() throws {
        let held: URL = try makeBackup(named: "ICS3U_backup_2026-12-04_090000_assistant-section2.zip")
        let model: WorkspaceModel = openModel()
        AssistActivity.begin(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 2)
        defer { AssistActivity.end(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 2) }
        AssistActivity.holdBackups(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 2) {
            return [held]
        }
        model.requestDeleteBackup(try item(named: held.lastPathComponent, in: model))
        XCTAssertTrue(FileManager.default.fileExists(atPath: held.path))
        XCTAssertNotNil(model.backupProblem)
        XCTAssertEqual(try steps().count, 0)
    }

    /// (6) A drive with no Trash: the question in the contract's words,
    /// which say why Undo cannot bring it back (ruling 281.4); Delete removes
    /// it for good with no step; Cancel leaves it.
    func testADriveWithNoTrashAsksAndSaysWhy() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteBackupStepTests.firstName,
            error: CocoaError(.featureUnsupported)
        )
        let model: WorkspaceModel = openModel()
        let backup: BackupItem = try item(named: UndoDeleteBackupStepTests.firstName, in: model)
        model.requestDeleteBackup(backup)
        XCTAssertEqual(model.backupDeleteForGoodRequest, backup)
        XCTAssertNil(model.backupProblem, "the question, not a failure")
        let words: [String: Any] = try UndoDeleteBackupStepTests.noTrashWords()
        XCTAssertEqual(
            BackupDeleteWording.noTrashTitle(fileName: UndoDeleteBackupStepTests.firstName),
            (words["title"] as? String)?.replacingOccurrences(of: "{fileName}", with: UndoDeleteBackupStepTests.firstName)
        )
        XCTAssertNil(words["message"], "what stands under the title is deletingForGood's")
        XCTAssertEqual(
            BackupDeleteWording.noTrashForOneBackup,
            "This drive has no Trash, so Undo can\u{2019}t bring the backup back.\n\nIt will be deleted immediately."
        )
        XCTAssertEqual(BackupDeleteWording.noTrashDelete, words["delete"] as? String)
        XCTAssertEqual(BackupDeleteWording.noTrashCancel, words["cancel"] as? String)

        // Cancel leaves it.
        model.backupDeleteForGoodRequest = nil
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))

        // Delete removes it for good, with no step.
        model.deleteBackupForGood(backup)
        XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path))
        XCTAssertEqual(try steps().count, 0)
        XCTAssertFalse(listed(UndoDeleteBackupStepTests.firstName, in: model))
    }

    /// (7) Any other failure (no permission): no question, today's failure.
    func testAPermissionErrorAsksNothing() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteBackupStepTests.firstName,
            error: CocoaError(.fileWriteNoPermission)
        )
        let model: WorkspaceModel = openModel()
        model.requestDeleteBackup(try item(named: UndoDeleteBackupStepTests.firstName, in: model))
        XCTAssertNil(model.backupDeleteForGoodRequest)
        XCTAssertTrue(model.backupProblem?.contains("1 backup could not be deleted") ?? false, model.backupProblem ?? "")
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path))
    }

    /// (8) A small backup's pictures are held under the step's id, and the
    /// sweep after keeps them.
    func testASmallBackupsPicturesAreHeldAndSurviveTheSweep() async throws {
        let name: String = "ICS3U_backup_2026-12-05_090000_menu-section1_shared-media.zip"
        let zip: URL = try makeBackup(named: name)
        let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: root.appendingPathComponent("courses"))
        let pictureBytes: Data = Data("a picture\n".utf8)
        let checksum: String = UndoHash.sha256(of: pictureBytes)
        let picture: URL = store.fileURL(forChecksum: checksum)
        try FileManager.default.createDirectory(at: picture.deletingLastPathComponent(), withIntermediateDirectories: true)
        try pictureBytes.write(to: picture)
        let list: SharedMediaList = SharedMediaList(
            course: "ICS3U", backupName: name, writtenAt: Date(), host: "test",
            media: [SharedMediaList.MediaFile(path: "Media/a.png", sha256: checksum, size: 10, modified: Date(), mode: 420)],
            folders: []
        )
        try FileManager.default.createDirectory(at: store.listsURL, withIntermediateDirectories: true)
        try list.encoded().write(to: store.listsURL.appendingPathComponent("backup-\(name).json"))
        let model: WorkspaceModel = openModel()
        model.requestDeleteBackup(try item(named: name, in: model))
        XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path))
        let record: UndoStepRecord = try XCTUnwrap(try steps().first)
        XCTAssertEqual(countOf("storeHeld", in: opKinds(of: record)), 1, "the step holds its pictures")
        let stepID: String = "\(try journal.computerID())-\(record.step.seq)"
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: store.listsURL.appendingPathComponent("undo-\(stepID).json").path
        ))
        _ = await SharedMediaSweeping.lastStarted?.value
        XCTAssertTrue(FileManager.default.fileExists(atPath: picture.path), "the sweep kept the held picture")
    }

    /// The trail's text while `body` runs, written to a throwaway trail.
    func trailWhile(_ body: () throws -> Void) rethrows -> String {
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchURL.appendingPathComponent("trail-" + UUID().uuidString))
        defer {
            ActivityTrail.store = previousStore
        }
        try body()
        return ActivityTrail.store.activityText(includingPrompts: false)
    }

    /// #1083 Piece 1, gap 3: a Delete Backup that moved nothing still
    /// leaves its 'backups deleted' line, naming the backup and the kind of
    /// error, never the system's own sentence. MUST FAIL with no line.
    func testADeleteThatMovedNothingSaysWhichAndTheKindOfError() throws {
        _ = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteBackupStepTests.firstName,
            error: CocoaError(.fileWriteNoPermission)
        )
        let model: WorkspaceModel = openModel()
        let backup: BackupItem = try item(named: UndoDeleteBackupStepTests.firstName, in: model)
        let trail: String = trailWhile {
            model.requestDeleteBackup(backup)
        }
        XCTAssertTrue(
            trail.contains("could not move 1 backup of ICS3U to the Trash: " + UndoDeleteBackupStepTests.firstName + ": NSCocoaErrorDomain 513"),
            trail
        )
    }

    /// #1083 Piece 1, gap 3: a backup already gone from the disk (deleted in
    /// the Finder) is said on the trail, though nothing is said to the
    /// teacher. MUST FAIL with no line.
    func testABackupAlreadyGoneIsSaidOnTheTrail() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        UndoTrashLocation.override = UndoOneFailingTrash(
            fixture: UndoFixtureTrash(folder: trashFolder), failing: UndoDeleteBackupStepTests.firstName,
            error: CocoaError(.fileNoSuchFile)
        )
        let model: WorkspaceModel = openModel()
        let backup: BackupItem = try item(named: UndoDeleteBackupStepTests.firstName, in: model)
        try FileManager.default.removeItem(at: zip)
        let trail: String = trailWhile {
            model.requestDeleteBackup(backup)
        }
        XCTAssertNil(model.backupProblem)
        XCTAssertTrue(trail.contains("1 backup of ICS3U was already gone: " + UndoDeleteBackupStepTests.firstName), trail)
    }

    /// (9) The trail line says the backup was moved to the Trash.
    func testTheTrailLineSaysMovedToTheTrash() throws {
        let one: WorkspaceModel.BackupDeletion = WorkspaceModel.BackupDeletion(
            deleted: [BackupItem(courseCode: "ICS3U", backedUpAt: Date(), fileURL: URL(fileURLWithPath: "/tmp/ICS3U 2026-12-01.zip"), maker: .teacher)],
            keptForTheAssistant: [], failed: []
        )
        XCTAssertEqual(
            WorkspaceModel.trailLine(for: one),
            "moved 1 backup of ICS3U to the Trash: ICS3U 2026-12-01.zip"
        )
        let forGood: WorkspaceModel.BackupDeletion = WorkspaceModel.BackupDeletion(
            deleted: [BackupItem(courseCode: "ICS3U", backedUpAt: Date(), fileURL: URL(fileURLWithPath: "/tmp/ICS3U 2026-12-01.zip"), maker: .teacher)],
            keptForTheAssistant: [], failed: [], deletedForGood: true
        )
        XCTAssertEqual(
            WorkspaceModel.trailLine(for: forGood),
            "deleted 1 backup of ICS3U: ICS3U 2026-12-01.zip"
        )
    }

    /// (10) The list cannot take the step: the backup stays, and the
    /// teacher reads Russell's ruled sentence (round 11, 2026-12-13), never
    /// Plantoir's internals and never "couldn't be saved".
    func testAStepThatCannotBeWrittenDownSaysSoAndHowToRecover() throws {
        let zip: URL = try makeBackup(named: UndoDeleteBackupStepTests.firstName)
        try blockTheUndoList()
        let model: WorkspaceModel = openModel()
        model.requestDeleteBackup(try item(named: UndoDeleteBackupStepTests.firstName, in: model))
        XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path), "left where it was")
        let expected: String = try UndoDeleteBackupStepTests.notMovedSentence(
            "couldNotRecord", count: 1, thing: "backup", action: "Delete Backup"
        )
        XCTAssertEqual(
            expected,
            "Another change was still being saved, so the backup was left where it was. Try Delete Backup again in a moment."
        )
        XCTAssertEqual(model.backupProblem, "1 backup could not be deleted: " + expected)
    }

    /// (11) Each reason an item was not moved is the contract's sentence,
    /// for one and for several, for a backup and for an archive.
    func testEachReasonNotMovedIsTheContractsSentence() throws {
        func said(_ key: String, _ count: Int, _ thing: String, _ action: String) throws -> String {
            return try UndoDeleteBackupStepTests.notMovedSentence(key, count: count, thing: thing, action: action)
        }
        for (count, thing, action) in [(1, "backup", "Delete Backup"), (3, "backup", "Delete 3 Backups"), (1, "archive", "Delete Archive"), (2, "archive", "Delete 2 Archives")] {
            XCTAssertEqual(
                WorkspaceModel.whyNotMoved(outcome: .couldNotRecordTheStep, thing: thing, count: count, action: action),
                try said("couldNotRecord", count, thing, action)
            )
            XCTAssertEqual(
                WorkspaceModel.whyNotMoved(outcome: .anotherChangeIsUnderWay, thing: thing, count: count, action: action),
                try said("anotherChangeIsUnderWay", count, thing, action)
            )
            XCTAssertNil(WorkspaceModel.whyNotMoved(outcome: .applied(seq: 1), thing: thing, count: count, action: action))
            XCTAssertEqual(
                WorkspaceModel.whyNotMoved(refusal: .cannotTellNow(path: "x.zip"), thing: thing, count: count, action: action),
                try said("couldNotReadIt", count, thing, action)
            )
            XCTAssertEqual(
                WorkspaceModel.whyNotMoved(refusal: .notReadable, thing: thing, count: count, action: action),
                try said("notAFileUndoCanBringBack", count, thing, action)
            )
            XCTAssertEqual(
                WorkspaceModel.whyNotMoved(
                    refusal: .changedSince(firstPath: "x.zip", others: 0), thing: thing, count: count, action: action
                ),
                CocoaError(.fileNoSuchFile).localizedDescription,
                "an item no longer there keeps the no-such-file sentence, which is true"
            )
        }
        XCTAssertEqual(
            try said("anotherChangeIsUnderWay", 3, "backup", "Delete 3 Backups"),
            "Another change was still being saved, so the backups were left where they were. Try Delete 3 Backups again in a moment."
        )
        XCTAssertEqual(
            try said("notAFileUndoCanBringBack", 1, "backup", "Delete Backup"),
            "The Trash on this drive could not take the backup in a way Undo can bring back, so it was left where it was. "
                + "To remove it, delete it in the Finder."
        )
        XCTAssertEqual(
            try said("couldNotReadIt", 1, "archive", "Delete Archive"),
            "Another change was still being saved, so the archive was left where it was. Try Delete Archive again in a moment."
        )
    }

    /// (14) Three backups whose step cannot be written down: all three stay,
    /// and the sentence follows the count and names the command as chosen.
    func testThreeBackupsNotMovedSayTheBackupsAndDeleteThreeBackups() throws {
        var names: [String] = [UndoDeleteBackupStepTests.firstName, UndoDeleteBackupStepTests.secondName]
        names.append(UndoDeleteBackupStepTests.thirdName)
        for name in names {
            _ = try makeBackup(named: name)
        }
        try blockTheUndoList()
        let model: WorkspaceModel = openModel()
        var chosen: [BackupItem] = []
        for name in names {
            chosen.append(try item(named: name, in: model))
        }
        model.deleteBackups(chosen, following: [])
        XCTAssertEqual(
            model.backupProblem,
            "3 backups could not be deleted: Another change was still being saved, so the backups were left where they were. "
                + "Try Delete 3 Backups again in a moment."
        )
    }

    /// (15) Some of a delete are not moved and some are not there at all:
    /// the sentence names the command for what was LEFT, never the count
    /// chosen (the am6 review, A LOW 1): "Delete 3 Backups" can no longer
    /// be chosen once one of the three is gone.
    func testTheCommandNamedIsForWhatWasLeft() throws {
        func reasonLeft(choosing count: Int) throws -> String {
            var names: [String] = [UndoDeleteBackupStepTests.firstName, UndoDeleteBackupStepTests.secondName]
            names.append(UndoDeleteBackupStepTests.thirdName)
            var zips: [URL] = []
            for name in names.prefix(count) {
                zips.append(try makeBackup(named: name))
            }
            let model: WorkspaceModel = openModel()
            var chosen: [BackupItem] = []
            for name in names.prefix(count) {
                chosen.append(try item(named: name, in: model))
            }
            // One of those chosen is gone before the delete runs; the rest
            // stay, because the list cannot take the step.
            try FileManager.default.removeItem(at: zips[0])
            try blockTheUndoList()
            let deletion: WorkspaceModel.BackupDeletion = model.deleteBackups(chosen, following: [])
            var found: String = ""
            for failure in deletion.failed where failure.reason.hasPrefix("Another change") {
                found = failure.reason
            }
            for zip in zips.dropFirst() {
                XCTAssertTrue(FileManager.default.fileExists(atPath: zip.path), "left where it was")
                try FileManager.default.removeItem(at: zip)
            }
            return found
        }
        XCTAssertEqual(
            try reasonLeft(choosing: 2),
            "Another change was still being saved, so the backup was left where it was. Try Delete Backup again in a moment."
        )
        XCTAssertEqual(
            try reasonLeft(choosing: 3),
            "Another change was still being saved, so the backups were left where they were. Try Delete 2 Backups again in a moment."
        )
    }

    /// (13) Three backups in one step, one of them since emptied from the
    /// Trash: the whole Undo is refused and nothing is put back (#899 U5b
    /// review, LOW 4).
    func testAThreeBackupStepWithOneEmptiedFromTheTrashRefusesTheWholeUndo() throws {
        var zips: [URL] = []
        var names: [String] = [UndoDeleteBackupStepTests.firstName, UndoDeleteBackupStepTests.secondName]
        names.append(UndoDeleteBackupStepTests.thirdName)
        for name in names {
            zips.append(try makeBackup(named: name))
        }
        let model: WorkspaceModel = openModel()
        var chosen: [BackupItem] = []
        for name in names {
            chosen.append(try item(named: name, in: model))
        }
        model.deleteBackups(chosen, following: [])
        XCTAssertEqual(try steps().count, 1)
        try FileManager.default.removeItem(at: trashFolder.appendingPathComponent(UndoDeleteBackupStepTests.secondName))
        let outcome: UndoOutcome = journal.undoNewest()
        // Refused by the check as changed since, before anything is put back:
        // never a rename tried and failed (which would say a file is in use).
        var isChangedSince: Bool = false
        if case .refused(.changedSince, _) = outcome {
            isChangedSince = true
        }
        XCTAssertTrue(isChangedSince, "an Undo with one backup emptied from the Trash must be refused whole as changed since: \(outcome)")
        for zip in zips {
            XCTAssertFalse(FileManager.default.fileExists(atPath: zip.path), "nothing put back: \(zip.lastPathComponent)")
        }
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: trashFolder.appendingPathComponent(UndoDeleteBackupStepTests.firstName).path
        ))
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: trashFolder.appendingPathComponent(UndoDeleteBackupStepTests.thirdName).path
        ))
    }

    /// (14) The no-Trash question's Delete is a plain button: the teacher
    /// chose Delete Backup (HIG, Alerts: the destructive style is for an
    /// action people didn't deliberately choose).
    func testTheNoTrashDeleteIsAPlainButton() throws {
        let words: [String: Any] = try UndoDeleteBackupStepTests.noTrashWords()
        XCTAssertEqual(words["deleteIsDestructive"] as? Bool, false)
        let sidebar: URL = UndoDeleteBackupStepTests.repositoryRoot()
            .appendingPathComponent("mac-app/QuartzTeachers/Views/SidebarView.swift")
        let source: String = try String(contentsOf: sidebar, encoding: .utf8)
        XCTAssertFalse(source.contains("Button(BackupDeleteWording.noTrashDelete, role: .destructive)"))
        XCTAssertTrue(source.contains("Button(BackupDeleteWording.noTrashDelete)"))
    }

    /// Makes the Undo list's folder impossible to create: a file sits
    /// where its parent folder would be.
    func blockTheUndoList() throws {
        let blocker: URL = scratchURL.appendingPathComponent("blocker")
        try Data("not a folder\n".utf8).write(to: blocker)
        UndoJournalLocation.folderOverride = blocker.appendingPathComponent("undo", isDirectory: true)
    }

    /// The repository's root folder, from this file's place.
    static func repositoryRoot() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent()
    }

    /// One reason's sentence from the contract, filled in.
    static func notMovedSentence(_ key: String, count: Int, thing: String, action: String) throws -> String {
        let words: [String: Any] = try notMovedWords()
        let forms: [String: Any] = try XCTUnwrap(words[key] as? [String: Any], key)
        let form: String = try XCTUnwrap(forms[count == 1 ? "one" : "several"] as? String)
        return form.replacingOccurrences(of: "{thing}", with: thing).replacingOccurrences(of: "{action}", with: action)
    }

    /// The reasons an item was not moved, from the contract.
    static func notMovedWords() throws -> [String: Any] {
        let url: URL = repositoryRoot().appendingPathComponent("contracts/course-management.json")
        let object: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
        let top: [String: Any] = try XCTUnwrap(object as? [String: Any])
        let delete: [String: Any] = try XCTUnwrap(top["deleteBackup"] as? [String: Any])
        return try XCTUnwrap(delete["notMoved"] as? [String: Any])
    }

    /// The no-Trash question's words, from the contract.
    static func noTrashWords() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appendingPathComponent("contracts/course-management.json")
        let object: Any = try JSONSerialization.jsonObject(with: try Data(contentsOf: url))
        let top: [String: Any] = try XCTUnwrap(object as? [String: Any])
        let delete: [String: Any] = try XCTUnwrap(top["deleteBackup"] as? [String: Any])
        return try XCTUnwrap(delete["noTrashQuestion"] as? [String: Any])
    }
}

/// The fixture Trash, failing one named file with a given error.
nonisolated struct UndoOneFailingTrash: UndoTrashing {

    // MARK: - Stored properties

    let fixture: UndoFixtureTrash

    let failing: String

    let error: CocoaError

    // MARK: - Functions

    func moveToTrash(_ url: URL) throws -> URL {
        if url.lastPathComponent == failing {
            throw error
        }
        return try fixture.moveToTrash(url)
    }
}
