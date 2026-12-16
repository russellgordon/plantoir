import XCTest
@testable import QuartzTeachers

/// u7-8 of #899 (U5; Russell, Round 10 of 2026-12-13, M5): Back Up Now is
/// NOT a step. After it the Undo list is exactly as it was before: the same
/// steps, the same newest, nothing cleared, not a byte of the list written.
/// Its writes (the new zip in Backups, and the prune of the oldest of the
/// assistant's and the Section menu's copies) are `notAStep` in the writer
/// scan. A backup no longer wanted is removed with Delete Backup, which
/// stays a step (U5b). The assistant's `back_up_course` tool makes the same
/// copy through the same door, so it is held to the same rule.
///
/// Two steps are put on the list first by Delete Backup (one step each),
/// in a scratch working folder with its own list and a fixture Trash.
@MainActor
final class UndoBackUpNowIsNotAStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var trashFolder: URL = URL(fileURLWithPath: "/")

    var runner: AssistToolRunner? = nil

    static let deletedNames: [String] = [
        "ICS3U_backup_2026-12-01_090000.zip",
        "ICS3U_backup_2026-12-02_090000.zip",
    ]

    // MARK: - Computed properties

    var backupsURL: URL {
        return root.appendingPathComponent("courses/_backups/ICS3U")
    }

    var journal: UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        let made: (root: URL, course: Course, runner: AssistToolRunner, siteWork: StubSiteWork) = try AssistFixture.makeRunner()
        root = made.root
        runner = made.runner
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-back-up-now-list-\(unique)")
        trashFolder = FileManager.default.temporaryDirectory.appendingPathComponent("undo-back-up-now-trash-\(unique)")
        try FileManager.default.createDirectory(at: trashFolder, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: backupsURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        UndoTrashLocation.override = UndoFixtureTrash(folder: trashFolder)
        JournaledStep.modeOverride = .live
    }

    override func tearDown() async throws {
        _ = await SharedMediaSweeping.lastStarted?.value
        runner = nil
        UndoJournalLocation.folderOverride = nil
        UndoTrashLocation.override = nil
        JournaledStep.modeOverride = nil
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: trashFolder)
    }

    // MARK: - Functions: helpers

    /// A backup name's stamp that many days back from now, spelled by the
    /// app's own writer, as `BackupTests` spells it.
    static func stamp(daysAgo: Int) -> String {
        let secondsPerDay: TimeInterval = 24 * 60 * 60
        return ArchiveStamp.text(for: Date().addingTimeInterval(-secondsPerDay * TimeInterval(daysAgo)))
    }

    func openModel() -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        return model
    }

    /// Two steps on the list: each of two backups deleted with Delete
    /// Backup, one step each.
    func putTwoStepsOnTheList(_ model: WorkspaceModel) throws {
        for name in UndoBackUpNowIsNotAStepTests.deletedNames {
            try Data("PK \(name)\n".utf8).write(to: backupsURL.appendingPathComponent(name))
        }
        model.reloadCourses()
        for name in UndoBackUpNowIsNotAStepTests.deletedNames {
            var match: BackupItem? = nil
            for item in model.backupItems where item.fileURL.lastPathComponent == name {
                match = item
            }
            model.requestDeleteBackup(try XCTUnwrap(match, "\(name) is not in Backups"))
        }
    }

    /// Every file of the list's folder, by name, with its bytes: a step, a
    /// `cleared` line or any other line written changes it.
    func everyByteOfTheList() throws -> [String: Data] {
        var files: [String: Data] = [:]
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: listFolder.path)) ?? []
        for name in names {
            let fileURL: URL = listFolder.appendingPathComponent(name)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: fileURL.path, isDirectory: &isFolder) && !isFolder.boolValue {
                files[name] = try Data(contentsOf: fileURL)
            }
        }
        return files
    }

    func stepNumbers() throws -> [Int] {
        var numbers: [Int] = []
        for record in try journal.read().stepsOnTheList {
            numbers.append(record.step.seq)
        }
        return numbers
    }

    func backupNames() -> [String] {
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: backupsURL.path)) ?? []
        var zips: [String] = []
        for name in names where name.hasSuffix(".zip") {
            zips.append(name)
        }
        zips.sort()
        return zips
    }

    func theCourse(in model: WorkspaceModel) throws -> Course {
        var match: Course? = nil
        for course in model.courses where course.code == "ICS3U" {
            match = course
        }
        return try XCTUnwrap(match, "the course is not in the window")
    }

    /// Back Up Now with two steps on the list, in the mode given: the list
    /// is not touched, and the backup is made.
    func checkBackUpNowLeavesTheListAsItWas(mode: UndoMode) async throws {
        JournaledStep.modeOverride = mode
        let model: WorkspaceModel = openModel()
        try putTwoStepsOnTheList(model)
        let numbersBefore: [Int] = try stepNumbers()
        let listBefore: [String: Data] = try everyByteOfTheList()
        let backupsBefore: [String] = backupNames()

        await model.backUp(try theCourse(in: model))

        XCTAssertNil(model.backupProblem)
        XCTAssertEqual(backupNames().count, backupsBefore.count + 1, "Back Up Now made its backup")
        XCTAssertEqual(try stepNumbers(), numbersBefore, "the same steps, the same newest")
        XCTAssertEqual(try everyByteOfTheList(), listBefore, "no step, no cleared line, nothing written to the list")
    }

    // MARK: - Functions: 1 and 2, the list as it was

    /// 1. Live: Back Up Now with two steps on the list leaves the list
    /// exactly as it was. MUST FAIL with Back Up Now recorded as a step, or
    /// a `cleared` line written.
    func testBackUpNowMakesNoStepAndClearsNothingLive() async throws {
        try await checkBackUpNowLeavesTheListAsItWas(mode: .live)
        XCTAssertEqual(try stepNumbers().count, 2)
    }

    /// 2. Shadow (the switch off): the same.
    func testBackUpNowMakesNoStepAndClearsNothingInShadow() async throws {
        try await checkBackUpNowLeavesTheListAsItWas(mode: .shadow)
    }

    // MARK: - Functions: 3, the prune

    /// 3. Seven of the assistant's copies already in Backups: Back Up Now's
    /// prune deletes the two oldest, and still nothing is recorded.
    func testThePruneDeletesAndStillNothingIsRecorded() async throws {
        let model: WorkspaceModel = openModel()
        try putTwoStepsOnTheList(model)
        var assistantNames: [String] = []
        var daysAgo: Int = 1
        while daysAgo <= CourseArchiver.mostBackupsKept + 2 {
            let name: String = "ICS3U_backup_\(UndoBackUpNowIsNotAStepTests.stamp(daysAgo: daysAgo))_assistant-section1.zip"
            try Data("PK \(name)\n".utf8).write(to: backupsURL.appendingPathComponent(name))
            assistantNames.append(name)
            daysAgo += 1
        }
        let listBefore: [String: Data] = try everyByteOfTheList()

        await model.backUp(try theCourse(in: model))

        var assistantLeft: Int = 0
        for name in assistantNames where FileManager.default.fileExists(atPath: backupsURL.appendingPathComponent(name).path) {
            assistantLeft += 1
        }
        XCTAssertEqual(assistantLeft, CourseArchiver.mostBackupsKept, "the prune deleted the oldest")
        XCTAssertEqual(try everyByteOfTheList(), listBefore, "the prune recorded nothing")
    }

    // MARK: - Functions: 4, the assistant's tool

    /// 4. The assistant's `back_up_course` makes the same copy through the
    /// same door: no step either.
    func testTheAssistantsBackUpMakesNoStep() async throws {
        let model: WorkspaceModel = openModel()
        try putTwoStepsOnTheList(model)
        let listBefore: [String: Data] = try everyByteOfTheList()
        let backupsBefore: Int = backupNames().count

        let outcome: AssistToolOutcome = await AssistFixture.run("back_up_course", with: [:], on: try XCTUnwrap(runner))

        XCTAssertTrue(outcome.summary.hasPrefix("Backed up ICS3U to ICS3U_backup_"), outcome.summary)
        XCTAssertEqual(backupNames().count, backupsBefore + 1)
        XCTAssertEqual(try everyByteOfTheList(), listBefore, "no step, no cleared line")
    }

    // MARK: - Functions: 5, the writer scan

    /// 5. The writer scan says the back-up writes are not a step: the
    /// `CourseArchiver.swift` entry is `notAStep` and names Back Up Now.
    /// MUST FAIL with the entry put back to `waitsFor: U5` for Back Up Now.
    func testTheScanSaysBackUpNowIsNotAStep() throws {
        let entry: (calls: Int, reason: String) = try XCTUnwrap(UndoWriterScanTests.allowed["Models/CourseArchiver.swift"])
        XCTAssertTrue(entry.reason.hasPrefix("notAStep:"), entry.reason)
        XCTAssertTrue(entry.reason.contains("Back Up Now"), entry.reason)
        XCTAssertFalse(entry.reason.contains("waitsFor"), entry.reason)
    }

    // MARK: - Functions: 6, the contract

    /// 6. `undo.stepCases`' row `backUpNow`: no step, nothing cleared, run
    /// here (`UndoContractReplay` passes it to this class).
    func testTheContractRowSaysNoStep() async throws {
        let undo: [String: Any] = try UndoContractReplay.undoBlock()
        let cases: [[String: Any]] = undo["stepCases"] as? [[String: Any]] ?? []
        var rows: [[String: Any]] = []
        for row in cases where (row["step"] as? String) == "backUpNow" {
            rows.append(row)
        }
        XCTAssertEqual(rows.count, 1, "one backUpNow row")
        let row: [String: Any] = try XCTUnwrap(rows.first)
        XCTAssertEqual(row["undo"] as? String, "noStep")
        XCTAssertEqual(row["listAfter"] as? String, "asItWas")
        try await checkBackUpNowLeavesTheListAsItWas(mode: .live)
    }
}
