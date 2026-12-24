import XCTest
@testable import QuartzTeachers

/// The limit on what a working folder's backups use (#1063): the contract's
/// `backups.spaceLimit`, and the pass that keeps to it.
@MainActor
final class BackupSpaceLimitTests: BackupSpaceTestCase {

    // MARK: - Types

    /// A drive with no Trash, as FileManager reports one.
    nonisolated struct NoTrash: UndoTrashing {

        // MARK: - Functions

        func moveToTrash(_ url: URL) throws -> URL {
            throw CocoaError(.featureUnsupported)
        }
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
        let button: [String: Any] = try XCTUnwrap(pane["showAllBackups"] as? [String: Any])
        XCTAssertEqual(button["title"] as? String, BackupSpaceWording.showAllBackupsButton)
    }

    // MARK: - The pass

    /// Real files (sparse, so nothing is written), two courses, the real
    /// measuring: the oldest goes to the Trash, and is told on the trail
    /// without a size.
    func testAPassMovesTheOldestToTheTrashAndTheRestFit() async throws {
        let oldest: URL = try makeBackup("MPM2D_backup_2026-08-30_120000_menu-section1.zip", course: "MPM2D", megabytes: 400)
        let teachers: URL = try makeBackup("ICS3U_backup_2026-08-01_120000.zip", course: "ICS3U", megabytes: 300)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 400)
        let settings: AppSettings = makeSettings()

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
        let older: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 900)
        let pressed: URL = try makeBackup("ICS3U_backup_2026-09-02_120000.zip", course: "ICS3U", megabytes: 300)

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: pressed, for: .teacherPressedBackUp, coursesDirectoryURL: courses, settings: makeSettings()
        ).value

        XCTAssertEqual(outcome.moved, [])
        XCTAssertTrue(FileManager.default.fileExists(atPath: older.path))
    }

    func testADriveWithNoTrashLosesNothing() async throws {
        UndoTrashLocation.override = NoTrash()
        let older: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 900)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 300)

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: newest, for: .beforeAnAction, coursesDirectoryURL: courses, settings: makeSettings()
        ).value

        XCTAssertTrue(outcome.hasNoTrash)
        XCTAssertTrue(FileManager.default.fileExists(atPath: older.path))
        XCTAssertEqual(BackupSpaceKeeper.trailLine(for: outcome), "moved no backups to the Trash: this drive has no Trash")
    }

    func testABackupAnOpenConversationCanRestoreFromStays() async throws {
        let held: URL = try makeBackup("ICS3U_backup_2026-09-01_120000_assistant-section1.zip", course: "ICS3U", megabytes: 500)
        let next: URL = try makeBackup("ICS3U_backup_2026-09-02_120000_assistant-section1.zip", course: "ICS3U", megabytes: 500)
        let newest: URL = try makeBackup("ICS3U_backup_2026-09-03_120000_menu-section1.zip", course: "ICS3U", megabytes: 100)
        let folderPath: String = courses.deletingLastPathComponent().path
        AssistActivity.begin(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        AssistActivity.holdBackups(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1) {
            return [held]
        }

        let outcome: BackupSpaceKeeper.Outcome = await BackupSpaceKeeper.start(
            after: newest, for: .menu(sectionNumber: 1, inMenu: .section), coursesDirectoryURL: courses, settings: makeSettings()
        ).value

        XCTAssertEqual(outcome.moved.count, 1)
        XCTAssertEqual(outcome.moved.first?.lastPathComponent, next.lastPathComponent)
        XCTAssertTrue(FileManager.default.fileExists(atPath: held.path))
    }

    // MARK: - The one alert

    func testWhenTheAlertIsDue() throws {
        let alert: [String: Any] = try XCTUnwrap(try spaceLimit()["alert"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(alert["dueCases"] as? [[String: Any]])
        XCTAssertGreaterThan(cases.count, 5)
        for each in cases {
            let limit: BackupSpaceLimit = try XCTUnwrap(BackupSpaceLimit(rawValue: each["limit"] as? String ?? ""))
            var entries: [BackupSpace.Entry] = []
            for (key, isTheTeachers) in ["teachersOwn": true, "plantoirs": false] {
                entries.append(BackupSpace.Entry(
                    fileURL: URL(fileURLWithPath: "/nowhere/\(key).zip"), backedUpAt: Date(), isTheTeachers: isTheTeachers,
                    bytes: try XCTUnwrap(each[key] as? NSNumber).int64Value, pictures: [:]
                ))
            }
            XCTAssertEqual(
                BackupSpace.isAlertDue(entries, limit: limit), each["expectDue"] as? Bool, each["name"] as? String ?? "?"
            )
        }
    }

    /// Ruling 181: already over the limit, the alert comes first and nothing
    /// goes; the next backup after the answer makes the room; and the alert
    /// never comes back.
    func testTheAlertComesFirstAndNothingGoesUntilTheNextBackup() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        let second: URL = try makeAssistants(day: 2, megabytes: 900)
        let model: WorkspaceModel = openAWindow()
        let settings: AppSettings = makeSettings(told: false)

        let first: BackupSpaceKeeper.Outcome = await startPass(after: second, settings: settings).value
        XCTAssertEqual(first.moved, [])
        XCTAssertTrue(isThere(oldest))
        XCTAssertEqual(model.backupSpaceNotice, BackupSpaceNotice(inUse: 1_600_000_000, limit: .gigabytes1))

        model.backupSpaceNotice = nil
        settings.hasBeenToldAboutBackupSpace = true
        let next: BackupSpaceKeeper.Outcome = await startPass(after: second, settings: settings).value
        XCTAssertEqual(next.moved.count, 1)
        XCTAssertTrue(isInTheTrash(oldest))
        XCTAssertNil(model.backupSpaceNotice, "told a second time")
    }

    /// Answered while the pass measured: that backup was saved before the
    /// answer, so it still removes nothing.
    func testABackupSavedBeforeTheAnswerRemovesNothing() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        let second: URL = try makeAssistants(day: 2, megabytes: 700)
        let settings: AppSettings = makeSettings(told: false)
        BackupSpaceKeeper.onceMeasuredForTests = {
            settings.hasBeenToldAboutBackupSpace = true
        }

        _ = await startPass(after: second, settings: settings).value

        XCTAssertTrue(isThere(oldest))
    }

    /// No window on the folder, so nobody could be told: nothing goes, and
    /// the alert stays owed.
    func testWithNoWindowToTellNothingGoes() async throws {
        let oldest: URL = try makeAssistants(day: 1, megabytes: 700)
        let second: URL = try makeAssistants(day: 2, megabytes: 700)
        let settings: AppSettings = makeSettings(told: false)

        _ = await startPass(after: second, settings: settings).value

        XCTAssertTrue(isThere(oldest))
        XCTAssertFalse(settings.storedToldAboutBackupSpace)
    }

    /// Only the teacher's choice in the menu is written on the trail, never
    /// an Undo of it.
    func testOnlyAChoiceInTheMenuIsOnTheTrail() throws {
        let settings: AppSettings = makeSettings()
        settings.backupSpaceLimit = .gigabytes5
        XCTAssertFalse(trailText().contains(BackupsSettingsView.limitChangedWords))
        BackupsSettingsView.choose(.gigabytes2, in: settings)
        XCTAssertEqual(settings.storedBackupSpaceLimitNow, .gigabytes2)
        XCTAssertTrue(trailText().contains(BackupsSettingsView.limitChangedWords))
    }

    // MARK: - The pane

    func testThePaneNamesTheFolderInFrontOnlyWhenTwoAreOpen() throws {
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

    private func trailText() -> String {
        var text: String = ""
        let folder: URL = rootURL.appendingPathComponent("trail")
        for name in (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [] {
            text += (try? String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8)) ?? ""
        }
        return text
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
            bytes: try XCTUnwrap(backup["bytes"] as? NSNumber).int64Value, pictures: pictures,
            listIsUnreadable: backup["listUnreadable"] as? Bool ?? false
        )
    }
}
