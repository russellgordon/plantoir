import XCTest
@testable import QuartzTeachers

/// The limit on what a working folder's backups use (#1063): the contract's
/// `backups.spaceLimit`, and the pass that keeps to it.
@MainActor
final class BackupSpaceLimitTests: XCTestCase {

    // MARK: - Types

    /// A drive with no Trash, as FileManager reports one.
    nonisolated struct NoTrash: UndoTrashing {

        // MARK: - Functions

        func moveToTrash(_ url: URL) throws -> URL {
            throw CocoaError(.featureUnsupported)
        }
    }

    // MARK: - Stored properties

    private var rootURL: URL?

    // MARK: - Setting up

    override func tearDown() async throws {
        UndoTrashLocation.override = nil
        AssistActivity.store.active = nil
        AssistActivity.store.heldBackups = nil
        if let rootURL {
            try? FileManager.default.removeItem(at: rootURL)
        }
        rootURL = nil
        try await super.tearDown()
    }

    // MARK: - The contract

    func testWhichBackupsTheLimitRemoves() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try spaceLimit()["removeCases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 9)
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let limit: BackupSpaceLimit = try XCTUnwrap(BackupSpaceLimit(rawValue: each["limit"] as? String ?? ""))
            var entries: [BackupSpace.Entry] = []
            var held: Set<String> = []
            for backup in try XCTUnwrap(each["backups"] as? [[String: Any]]) {
                let entry: BackupSpace.Entry = try entry(from: backup)
                entries.append(entry)
                if backup["held"] as? Bool == true || entry.fileURL.lastPathComponent == each["justMade"] as? String {
                    held.insert(BackupSpace.comparablePath(entry.fileURL))
                }
            }

            let decision: BackupSpace.Decision = BackupSpace.decide(entries, limit: limit, heldPaths: held)

            var removed: [String] = []
            for entry in decision.toRemove {
                removed.append(entry.fileURL.lastPathComponent)
            }
            XCTAssertEqual(removed, each["expectRemoved"] as? [String], name)
            XCTAssertEqual(decision.fits, each["fits"] as? Bool, name)
            XCTAssertEqual(BackupSpace.inUse(entries), (each["expectInUse"] as? NSNumber)?.int64Value, name)
            if let own = each["expectTeachersOwn"] as? NSNumber {
                XCTAssertEqual(BackupSpace.inUseByTheTeachersOwn(entries), own.int64Value, name)
                XCTAssertNotNil(BackupsSettingsView.overTheLimit(entries: entries, limit: limit), name)
            } else {
                XCTAssertNil(BackupsSettingsView.overTheLimit(entries: entries, limit: limit), name)
            }
        }
    }

    func testTheChoicesTheWordsAndTheSizes() throws {
        let contract: [String: Any] = try spaceLimit()
        XCTAssertEqual(contract["key"] as? String, AppSettings.backupSpaceLimitKey)
        XCTAssertEqual(contract["default"] as? String, BackupSpaceLimit.reading(stored: nil).rawValue)
        XCTAssertEqual(BackupSpaceLimit.reading(stored: "3GB"), .gigabytes1)
        let choices: [[String: Any]] = try XCTUnwrap(contract["choices"] as? [[String: Any]])
        XCTAssertEqual(choices.count, BackupSpaceLimit.allCases.count)
        for (index, limit) in BackupSpaceLimit.allCases.enumerated() where index < choices.count {
            XCTAssertEqual(choices[index]["stored"] as? String, limit.rawValue)
            XCTAssertEqual(choices[index]["title"] as? String, limit.title)
            XCTAssertEqual((choices[index]["bytes"] as? NSNumber)?.int64Value, limit.bytes)
        }
        for sizeCase in try XCTUnwrap((contract["sizeWords"] as? [String: Any])?["cases"] as? [[Any]]) {
            let bytes: Int64 = try XCTUnwrap(sizeCase[0] as? NSNumber).int64Value
            XCTAssertEqual(BackupSpaceWording.size(bytes), sizeCase[1] as? String, "\(bytes)")
        }

        let alert: [String: Any] = try XCTUnwrap(contract["alert"] as? [String: Any])
        XCTAssertEqual(alert["title"] as? String, BackupSpaceWording.alertTitle)
        XCTAssertEqual(alert["buttons"] as? [String], [BackupSpaceWording.notNowButton, BackupSpaceWording.openSettingsButton])
        XCTAssertEqual(alert["toldKey"] as? String, AppSettings.toldAboutBackupSpaceKey)
        let message: String = try XCTUnwrap(alert["message"] as? String)
            .replacingOccurrences(of: "{used}", with: "820 MB").replacingOccurrences(of: "{limit}", with: "1 GB")
        let second: String = try XCTUnwrap(alert["second"] as? String)
        XCTAssertEqual(BackupSpaceWording.alertMessage(inUse: 820_000_000, limit: .gigabytes1), message + "\n\n" + second)

        let pane: [String: Any] = try XCTUnwrap(contract["pane"] as? [String: Any])
        XCTAssertEqual(pane["title"] as? String, BackupSpaceWording.paneTitle)
        XCTAssertEqual(
            (pane["uses"] as? String)?.replacingOccurrences(of: "{used}", with: "640 MB"),
            BackupSpaceWording.uses(640_000_000)
        )
        XCTAssertEqual(
            (pane["over"] as? String)?.replacingOccurrences(of: "{teachers}", with: "1.1 GB"),
            BackupSpaceWording.overTheLimit(teachersOwn: 1_100_000_000)
        )
    }

    // MARK: - The pass

    /// Real files (sparse, so nothing is written), two courses, the real
    /// measuring: the oldest goes to the Trash, and is told on the trail
    /// without a size.
    func testAPassMovesTheOldestToTheTrashAndTheRestFit() async throws {
        let courses: URL = try makeCourses()
        let trash: URL = try useAFolderTrash()
        let oldest: URL = try makeBackup("MPM2D_backup_2026-08-30_120000_menu-section1.zip", course: "MPM2D", megabytes: 400, in: courses)
        let teachers: URL = try makeBackup("ICS3U_backup_2026-08-01_120000.zip", course: "ICS3U", megabytes: 300, in: courses)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 400, in: courses)
        let settings: AppSettings = try makeSettings()

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: newest, for: .assistant(sectionNumber: 1), coursesDirectoryURL: courses, settings: settings
        ).value

        XCTAssertFalse(FileManager.default.fileExists(atPath: oldest.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: trash.appendingPathComponent(oldest.lastPathComponent).path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: teachers.path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: newest.path))
        XCTAssertEqual(outcome.inUse, 700_000_000)
        XCTAssertEqual(
            BackupSpaceKeeper.trailLine(for: outcome),
            "moved 1 backup Plantoir made to the Trash to stay under the limit: \(oldest.lastPathComponent)"
        )
    }

    func testABackUpTheTeacherPressedRemovesNothing() async throws {
        let courses: URL = try makeCourses()
        _ = try useAFolderTrash()
        let older: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 900, in: courses)
        let pressed: URL = try makeBackup("ICS3U_backup_2026-09-02_120000.zip", course: "ICS3U", megabytes: 300, in: courses)

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: pressed, for: .teacherPressedBackUp, coursesDirectoryURL: courses, settings: try makeSettings()
        ).value

        XCTAssertEqual(outcome.moved, [])
        XCTAssertTrue(FileManager.default.fileExists(atPath: older.path))
    }

    func testADriveWithNoTrashLosesNothing() async throws {
        let courses: URL = try makeCourses()
        UndoTrashLocation.override = NoTrash()
        let older: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 900, in: courses)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 300, in: courses)

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: newest, for: .beforeAnAction, coursesDirectoryURL: courses, settings: try makeSettings()
        ).value

        XCTAssertTrue(outcome.hasNoTrash)
        XCTAssertTrue(FileManager.default.fileExists(atPath: older.path))
        XCTAssertEqual(BackupSpaceKeeper.trailLine(for: outcome), "moved no backups to the Trash: this drive has no Trash")
    }

    func testABackupAnOpenConversationCanRestoreFromStays() async throws {
        let courses: URL = try makeCourses()
        _ = try useAFolderTrash()
        let held: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 500, in: courses)
        let next: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 500, in: courses)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-03_120000_menu-section1.zip", course: "ICS3U", megabytes: 100, in: courses)
        let folderPath: String = courses.deletingLastPathComponent().path
        AssistActivity.begin(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        AssistActivity.holdBackups(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1) {
            return [held]
        }

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: newest, for: .menu(sectionNumber: 1, inMenu: .section), coursesDirectoryURL: courses, settings: try makeSettings()
        ).value

        XCTAssertEqual(outcome.moved.count, 1)
        XCTAssertEqual(outcome.moved.first?.lastPathComponent, next.lastPathComponent)
        XCTAssertTrue(FileManager.default.fileExists(atPath: held.path))
    }

    // MARK: - The one alert

    func testTheAlertIsDueOnceAtEightyPerCent() async throws {
        XCTAssertFalse(BackupSpaceKeeper.isClose(799_999_999, to: .gigabytes1))
        XCTAssertTrue(BackupSpaceKeeper.isClose(800_000_000, to: .gigabytes1))
        XCTAssertFalse(BackupSpaceKeeper.isClose(9_000_000_000, to: .none))

        let courses: URL = try makeCourses()
        let backup: URL = try makeBackup("ICS3U_backup_2026-09-01_120000.zip", course: "ICS3U", megabytes: 820, in: courses)
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: courses.deletingLastPathComponent())
        WorkspaceModel.registerWindowModel(model)
        defer {
            WorkspaceModel.unregisterWindowModel(model)
        }
        let settings: AppSettings = try makeSettings()

        _ = await BackupSpaceKeeper.start(
            after: backup, for: .teacherPressedBackUp, coursesDirectoryURL: courses, settings: settings
        ).value
        XCTAssertEqual(model.backupSpaceNotice, BackupSpaceNotice(inUse: 820_000_000, limit: .gigabytes1))

        model.backupSpaceNotice = nil
        settings.hasBeenToldAboutBackupSpace = true
        _ = await BackupSpaceKeeper.start(
            after: backup, for: .teacherPressedBackUp, coursesDirectoryURL: courses, settings: settings
        ).value
        XCTAssertNil(model.backupSpaceNotice, "told a second time")
    }

    // MARK: - The pane

    func testThePaneNamesTheFolderInFrontOnlyWhenTwoAreOpen() throws {
        let courses: URL = try makeCourses()
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: courses.deletingLastPathComponent())
        let second: URL = courses.deletingLastPathComponent().appendingPathComponent("Second")
        try FileManager.default.createDirectory(
            at: second.appendingPathComponent("courses"), withIntermediateDirectories: true
        )
        let other: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        other.chooseWorkspace(at: second)

        XCTAssertNil(BackupsSettingsView.frontFolder(front: nil, among: []))
        XCTAssertNil(BackupsSettingsView.frontFolder(front: model, among: [model, model])?.name)
        XCTAssertEqual(BackupsSettingsView.frontFolder(front: other, among: [model, other])?.name, "Second")
    }

    // MARK: - Helpers

    private func spaceLimit() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/course-management.json")
        let whole: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let backups: [String: Any] = try XCTUnwrap(whole["backups"] as? [String: Any])
        return try XCTUnwrap(backups["spaceLimit"] as? [String: Any])
    }

    private func entry(from backup: [String: Any]) throws -> BackupSpace.Entry {
        let name: String = try XCTUnwrap(backup["name"] as? String)
        let code: String = try XCTUnwrap(name.components(separatedBy: "_").first)
        let url: URL = URL(fileURLWithPath: "/nowhere/courses/_backups/\(code)/\(name)")
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: url, courseCode: code), name)
        var pictures: [String: Int64] = [:]
        for (checksum, size) in backup["pictures"] as? [String: NSNumber] ?? [:] {
            pictures[checksum] = size.int64Value
        }
        return BackupSpace.Entry(
            fileURL: url, backedUpAt: item.backedUpAt, isTheTeachers: item.maker == .teacher,
            bytes: try XCTUnwrap(backup["bytes"] as? NSNumber).int64Value, pictures: pictures
        )
    }

    private func makeCourses() throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("BackupSpaceLimitTests-\(UUID().uuidString)", isDirectory: true)
        rootURL = root
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        try FileManager.default.createDirectory(at: courses, withIntermediateDirectories: true)
        return courses
    }

    private func useAFolderTrash() throws -> URL {
        let trash: URL = try XCTUnwrap(rootURL).appendingPathComponent("Trash", isDirectory: true)
        UndoTrashLocation.override = UndoFolderTrash(folder: trash)
        return trash
    }

    private func makeBackup(_ name: String, course: String, megabytes: UInt64, in courses: URL) throws -> URL {
        let folder: URL = courses.appendingPathComponent("_backups/\(course)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent(name)
        XCTAssertTrue(FileManager.default.createFile(atPath: url.path, contents: nil))
        let handle: FileHandle = try FileHandle(forWritingTo: url)
        try handle.truncate(atOffset: megabytes * 1_000_000)
        try handle.close()
        return url
    }

    private func makeSettings() throws -> AppSettings {
        return AppSettings(store: .suite(name: "BackupSpaceLimitTests-\(UUID().uuidString)"))
    }
}
