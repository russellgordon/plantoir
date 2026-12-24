import AppKit
import XCTest
@testable import QuartzTeachers

/// What a teacher is shown about how long backups stay (#1063, page nine of
/// 2026-12-23): one backup's rows, All Backups' Kept column, the button in
/// Settings > Backups that opens All Backups, and the activity record's line
/// for a pass that could not tell which backups are still needed.
@MainActor
final class BackupsShownTests: BackupSpaceTestCase {

    // MARK: - One backup's pane

    func testTheRowsOfOneBackupsPane() throws {
        let words: [String: Any] = try howLongItStays()
        let cases: [[String: Any]] = try XCTUnwrap(words["paneRowsCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4)
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let noun: ClassNoun = try XCTUnwrap(ClassNoun(rawValue: each["noun"] as? String ?? ""), name)
            let backup: BackupItem = try item(named: name)
            var shown: [[String]] = []
            for row in backup.paneRows(noun: noun) {
                shown.append([row.label, row.value])
            }
            var expected: [[String]] = []
            for row in try XCTUnwrap(each["rows"] as? [[String]]) {
                expected.append([row[0], row[1].replacingOccurrences(of: "{WHEN}", with: backup.whenDescription)])
            }
            XCTAssertEqual(shown, expected, name)
        }
    }

    // MARK: - All Backups

    func testHowLongEachKindStaysInThePaneAndInTheList() throws {
        let words: [String: Any] = try howLongItStays()
        XCTAssertEqual(words["label"] as? String, BackupItem.keptLabel)
        let inThePane: [String: String] = try XCTUnwrap(words["inThePane"] as? [String: String])
        let inAllBackups: [String: String] = try XCTUnwrap(words["inAllBackups"] as? [String: String])
        let names: [String: String] = [
            "teacher": "ICS3U_backup_2026-08-11_221530.zip",
            "assistant": "ICS3U_backup_2026-08-11_221530_assistant-section1.zip",
            "menu": "ICS3U_backup_2026-08-11_221530_menu-section1.zip",
        ]
        for (maker, name) in names {
            let backup: BackupItem = try item(named: name)
            XCTAssertEqual(backup.keptDescription, inThePane[maker], maker)
            XCTAssertEqual(backup.keptInBrief, inAllBackups[maker], maker)
        }
    }

    // MARK: - Settings > Backups

    func testTheButtonIsGreyWithNoFolderOrNoBackups() throws {
        XCTAssertFalse(BackupsSettingsView.canShowAllBackups(of: nil))
        // Without it the folder is not a working folder, and lists nothing.
        try Data("#!/bin/bash\n".utf8).write(to: rootURL.appendingPathComponent("preview.sh"))
        let model: WorkspaceModel = openAWindow()
        XCTAssertFalse(BackupsSettingsView.canShowAllBackups(
            of: BackupsSettingsView.frontFolder(front: model, among: [model])
        ))

        _ = try makeAssistants(day: 1, megabytes: 1)
        model.reloadCourses()

        XCTAssertTrue(BackupsSettingsView.canShowAllBackups(
            of: BackupsSettingsView.frontFolder(front: model, among: [model])
        ))
    }

    func testTheButtonOpensAllBackupsInTheFoldersWindow() throws {
        _ = try makeAssistants(day: 1, megabytes: 1)
        let model: WorkspaceModel = openAWindow()
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100), styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        defer {
            window.close()
        }
        model.window = window
        model.isShowingBackups = false
        XCTAssertFalse(window.isVisible)

        BackupsSettingsView.showAllBackups(in: model)

        XCTAssertEqual(model.selection, .allBackups)
        XCTAssertTrue(model.isShowingBackups, "the Backups group is closed over the selected row")
        XCTAssertTrue(window.isVisible, "the folder's window did not come forward")
    }

    // MARK: - The activity record

    /// Page eight, decision 5: over the limit, and who holds a backup cannot
    /// be told.
    func testAPassThatCannotTellSaysSo() async throws {
        let older: URL = try makeAssistants(day: 1, megabytes: 700)
        let newest: URL = try makeAssistants(day: 2, megabytes: 700)
        try makeTheFoldersIdentifierUnreadable()

        let outcome: BackupSpaceKeeper.Outcome = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertTrue(isThere(older))
        XCTAssertEqual(
            BackupSpaceKeeper.trailLine(for: outcome),
            "moved no backups to the Trash: Plantoir could not tell which backups are still needed"
        )
    }

    func testAPassThatHadNothingToMoveSaysNothing() async throws {
        let teachers: URL = try makeBackup("ICS3U_backup_2026-08-01_120000.zip", course: "ICS3U", megabytes: 100)
        let newest: URL = try makeAssistants(day: 2, megabytes: 700)
        try makeTheFoldersIdentifierUnreadable()

        let outcome: BackupSpaceKeeper.Outcome = await startPass(after: newest, settings: makeSettings()).value

        XCTAssertTrue(isThere(teachers))
        XCTAssertNil(BackupSpaceKeeper.trailLine(for: outcome), "it was under the limit")
    }

    // MARK: - Helpers

    /// Then who holds a backup cannot be told.
    private func makeTheFoldersIdentifierUnreadable() throws {
        let identifier: URL = FolderIdentityFile.fileURL(forWorkingFolder: rootURL)
        try FileManager.default.createDirectory(at: identifier.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("no identifier\n".utf8).write(to: identifier)
    }

    private func howLongItStays() throws -> [String: Any] {
        return try XCTUnwrap(try backupsContract()["howLongItStays"] as? [String: Any])
    }

    private func item(named name: String) throws -> BackupItem {
        return try XCTUnwrap(
            BackupItem.from(fileURL: URL(fileURLWithPath: "/nowhere/\(name)"), courseCode: "ICS3U"), name
        )
    }
}
