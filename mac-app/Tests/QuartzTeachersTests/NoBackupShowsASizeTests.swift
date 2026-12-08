import XCTest
@testable import QuartzTeachers

/// No backup shows a size (#785, 785b-7).
///
/// Russell, 2026-12-07: "Don't show backup sizes at all. Remember the Time
/// Machine model: don't expose complexity that doesn't help the user. That
/// info is not useful to the user." Nowhere a teacher looks — a Backups list,
/// a total, a delete question, a tooltip, the trail — names what a backup
/// takes, and nothing measures the backups to show them.
@MainActor
final class NoBackupShowsASizeTests: XCTestCase {

    // MARK: - Stored properties

    /// The scratch working folder, removed afterwards (never a real one).
    private var rootURL: URL?

    // MARK: - Setting up

    override func tearDown() async throws {
        if let rootURL {
            try? FileManager.default.removeItem(at: rootURL)
        }
        rootURL = nil
        try await super.tearDown()
    }

    // MARK: - No backup shows a size (785b-7)

    /// The delete-several question says the backups go for good, and never
    /// what they take.
    func testTheDeleteQuestionNamesNoSize() throws {
        let root: URL = try makeWorkingFolder()
        // Each zip is 5 MB on disk, so a size, if one were shown, would read
        // "5 MB" for one and "10 MB" for both (785b-7 review 1, LOW 5: with
        // 1-byte zips those two asserts could not fail).
        _ = try makeBackup(named: "ICS3U_backup_2026-09-01_120000.zip", course: "ICS3U", in: root, bytes: 5_000_000)
        _ = try makeBackup(named: "ICS3U_backup_2026-09-02_120000.zip", course: "ICS3U", in: root, bytes: 5_000_000)
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)

        let message: String = WorkspaceModel.deleteConfirmation(
            for: model.backupItems,
            heldPaths: [],
            active: nil
        )

        let together: String = ByteCountFormatter.string(fromByteCount: 10_000_000, countStyle: .file)
        let one: String = ByteCountFormatter.string(fromByteCount: 5_000_000, countStyle: .file)
        XCTAssertFalse(message.contains("take"), message)
        XCTAssertFalse(message.contains(together), message)
        XCTAssertFalse(message.contains(one), message)
    }

    /// The trail names what went, by file name, and never what it took.
    func testTheDeletesTrailLineNamesNoSize() throws {
        let root: URL = try makeWorkingFolder()
        let zip: URL = try makeBackup(named: "ICS3U_backup_2026-09-01_120000.zip", course: "ICS3U", in: root)
        let scratch: URL = root.appendingPathComponent("trail", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratch)
        defer { ActivityTrail.store = previousStore }

        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)
        var listed: Bool = false
        for item in model.backupItems where item.fileURL.lastPathComponent == zip.lastPathComponent {
            listed = true
        }
        XCTAssertTrue(listed, "The backup is not in the list")
        model.deleteBackups(model.backupItems)

        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("deleted 1 backup of ICS3U: ICS3U_backup_2026-09-01_120000.zip"), trail)
    }

    /// No screen, and nothing that feeds one, names or measures a backup's
    /// size.
    func testNoScreenNamesABackupsSize() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let viewsFolder: URL = productFolder.appendingPathComponent("Views", isDirectory: true)
        var scannedFiles: [URL] = ActivityTrailWiringTests.swiftFiles(under: viewsFolder)
        scannedFiles.append(productFolder.appendingPathComponent("Models/WorkspaceModel.swift"))
        scannedFiles.append(productFolder.appendingPathComponent("Models/BackupRow.swift"))
        let forbiddenTokens: [String] = [
            "BackupSizes",
            "BackupSpace",
            "backupSizes",
            "MeasuringBackupSizes",
            "sizeDescription(of",
            "bytesForSorting",
            "TableColumn(\"Size\"",
            "keptFoldersTake",
            "backupSizeCouldNotBeRead",
            "These backups take",
            "they take",
            "\"It takes",
        ]
        var findings: [String] = []
        for fileURL in scannedFiles {
            let lines: [String] = try String(contentsOf: fileURL, encoding: .utf8).components(separatedBy: "\n")
            var lineNumber: Int = 0
            for line in lines {
                lineNumber += 1
                for token in forbiddenTokens where line.contains(token) {
                    findings.append("\(fileURL.lastPathComponent):\(lineNumber) holds \(token)")
                }
            }
        }

        let screensWithoutFormatter: [URL] = [
            viewsFolder.appendingPathComponent("AllBackupsView.swift"),
            viewsFolder.appendingPathComponent("SidebarView.swift"),
            viewsFolder.appendingPathComponent("MainWindowView.swift"),
            productFolder.appendingPathComponent("Models/BackupRow.swift"),
        ]
        for fileURL in screensWithoutFormatter {
            let lines: [String] = try String(contentsOf: fileURL, encoding: .utf8).components(separatedBy: "\n")
            var lineNumber: Int = 0
            for line in lines {
                lineNumber += 1
                if line.contains("ByteCountFormatter") {
                    findings.append("\(fileURL.lastPathComponent):\(lineNumber) holds ByteCountFormatter")
                }
            }
        }

        XCTAssertGreaterThan(scannedFiles.count, 10, "The scan read no views, so it checked nothing.")
        XCTAssertEqual(findings, [], findings.joined(separator: "\n"))
    }

    /// The contract carries no sentence about what backups take.
    func testTheContractCarriesNoBackupSizeSentence() throws {
        let contractsFolder: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts", isDirectory: true)

        let courseManagementURL: URL = contractsFolder.appendingPathComponent("course-management.json")
        let courseManagement: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: courseManagementURL)) as? [String: Any]
        )
        let backups: [String: Any] = try XCTUnwrap(courseManagement["backups"] as? [String: Any])
        XCTAssertNil(backups["sizeIsLogical"], "backups.sizeIsLogical is still in the contract")
        XCTAssertNil(backups["keptFoldersCounted"], "backups.keptFoldersCounted is still in the contract")
        let restore: [String: Any] = try XCTUnwrap(backups["restoreWholeCourse"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(restore["wording"] as? [String: Any])
        XCTAssertNil(wording["keptFoldersTake"], "restoreWholeCourse.wording.keptFoldersTake is still there")

        let sharedRulesURL: URL = contractsFolder.appendingPathComponent("shared-rules.json")
        let sharedRulesText: String = try String(contentsOf: sharedRulesURL, encoding: .utf8)
        var foundDeletedLine: Bool = false
        for line in sharedRulesText.components(separatedBy: "\n") {
            if line.contains("\"carries\"") && line.contains("how many were deleted") {
                foundDeletedLine = true
                XCTAssertFalse(line.contains("took together"), "The \"backups deleted\" line still carries a size")
            }
        }
        XCTAssertTrue(foundDeletedLine, "No \"backups deleted\" entry in shared-rules.json")

        let prunedWhy: String = try XCTUnwrap(backups["teacherBackupsPrunedWhy"] as? String)
        XCTAssertFalse(prunedWhy.contains("space is shown"), "backups.teacherBackupsPrunedWhy still says the space is shown")
    }

    // MARK: - No trail line names a size or how pictures are kept (785b-7, LOW 1)

    /// The activity trail is something a teacher can open, and a problem
    /// report carries it, so it follows the same rulings as the screens: no
    /// backup's size, no reference course's size, and no word of how
    /// pictures are kept (Russell, 2026-12-07). Each line keeps the course,
    /// the backup's file name, counts, and the seconds a copy took. The
    /// file name is taken out before the words are checked, because a
    /// file name such as `…_shared-media.zip` is the file's own name, not a
    /// sentence.
    func testNoTrailLineNamesASizeOrHowPicturesAreKept() throws {
        let smallBackupName: String = "ICS3U_backup_2026-09-01_120000_shared-media.zip"
        let assistantBackupName: String = "ICS3U_backup_2026-09-01_120000_assistant-section1.zip"
        let menuBackupName: String = "ICS3U_backup_2026-09-01_120000_menu-section1.zip"
        let replacedBackupName: String = "ICS3U-2025_backup_2026-09-01_120000_replaced.zip"
        let bigCount: Int64 = 4_100_000

        var lines: [String] = []
        lines.append(
            ActivityTrail.assistantBackedUpLine(fileName: assistantBackupName, seconds: 1.2)
        )
        lines.append(
            ActivityTrail.sectionMenuBackedUpLine(
                fileName: menuBackupName, seconds: 1.2, inMenu: .section, noun: .class
            )
        )
        lines.append(
            ActivityTrail.backupKeptItsMediaOnceLine(
                course: "ICS3U", backupFileName: smallBackupName, alreadyKept: 118, added: 2
            )
        )
        let swept: SharedMediaStore.SweepResult = SharedMediaStore.SweepResult(
            keptEverything: nil, filesDeleted: 3, bytesFreed: bigCount, listsRemoved: 2,
            filesFoundUnneededForTheFirstTime: 0, leftoversRemoved: 1
        )
        lines.append(ActivityTrail.sharedMediaSweptLine(swept))
        // The reasons in the shapes the store really gives them
        // (`SharedMediaStore.gatherSweepInputs`): a list by its place in
        // the store, a part of the store by its folder, or the system's
        // own words, which can name the store's folder (review 2, MEDIUM 1).
        let keptReasons: [SharedMediaSweepRule.KeptEverything] = [
            .aBackupCouldNotBeRead(smallBackupName),
            .aListCouldNotBeRead("lists/backup-" + smallBackupName + ".json"),
            .aListCouldNotBeRead("lists/undo-LATER-1.json"),
            .theStoreIsBusy,
            .theStoreCouldNotBeRead("lists"),
            .theStoreCouldNotBeRead("files/ab"),
            .theStoreCouldNotBeRead("_backups/ICS3U"),
            .theStoreCouldNotBeRead("pending"),
            .theStoreCouldNotBeRead("The folder “.shared-media” couldn’t be opened."),
        ]
        for reason in keptReasons {
            let keptAll: SharedMediaStore.SweepResult = SharedMediaStore.SweepResult(
                keptEverything: reason, filesDeleted: 0, bytesFreed: 0, listsRemoved: 0,
                filesFoundUnneededForTheFirstTime: 0
            )
            lines.append(ActivityTrail.sharedMediaSweptLine(keptAll))
        }
        let restoreRefused: String = ActivityTrail.courseRestoreLeftAsItWasLine(
            backup: smallBackupName, why: WholeCourseRestore.DidNotGoAhead.mediaNotPutBack.rawValue,
            detail: nil, asked: nil, newcomersKeptAt: nil
        )
        lines.append(restoreRefused)
        lines.append(
            ActivityTrail.backupMediaNotFoundLine(
                course: "ICS3U", backupFileName: smallBackupName, missing: 2, listed: 120
            )
        )
        let replaced: ReferenceReplacer.Replaced = ReferenceReplacer.Replaced(
            folderName: "ICS3U-2025", displayCode: "ICS3U", group: "2025–26", backupFileName: replacedBackupName
        )
        lines.append(
            ReferenceReplacer.trailLine(
                for: replaced, source: "a test course", sections: 2, files: 943, pages: 120,
                oldCopyIsGone: true
            )
        )

        let fileNames: [String] = [smallBackupName, assistantBackupName, menuBackupName, replacedBackupName]
        let forbiddenWords: [String] = [
            "MB", "KB", "bytes", "shared", "store", "once", "list", "sweep", "small backup",
            "files/", "_backups", "pending", ".json",
        ]
        var findings: [String] = []
        for line in lines {
            var words: String = line
            for fileName in fileNames {
                words = words.replacingOccurrences(of: fileName, with: "")
            }
            // "restore" holds "store" but names no way pictures are kept.
            words = words.replacingOccurrences(of: "restore", with: "")
            for word in forbiddenWords where words.localizedCaseInsensitiveContains(word) {
                findings.append("\"\(word)\" in: \(line)")
            }
        }
        XCTAssertEqual(lines.count, 16, "A line function was not called")
        XCTAssertEqual(findings, [], findings.joined(separator: "\n"))
    }

    /// A sweep that kept everything because something it keeps for backups
    /// could not be read says only that, naming no folder or file inside
    /// what Plantoir keeps (review 2, MEDIUM 1).
    func testASweepThatCouldNotReadSaysOnlyThatSomethingKeptForBackupsCouldNotBeRead() {
        let expected: String = "removed no pictures: something Plantoir keeps for backups could not be read"
        let reasons: [SharedMediaSweepRule.KeptEverything] = [
            .aListCouldNotBeRead("lists/undo-LATER-1.json"),
            .theStoreCouldNotBeRead("lists"),
            .theStoreCouldNotBeRead("The folder “.shared-media” couldn’t be opened."),
        ]
        for reason in reasons {
            let keptAll: SharedMediaStore.SweepResult = SharedMediaStore.SweepResult(
                keptEverything: reason, filesDeleted: 0, bytesFreed: 0, listsRemoved: 0,
                filesFoundUnneededForTheFirstTime: 0
            )
            XCTAssertEqual(ActivityTrail.sharedMediaSweptLine(keptAll), expected)
        }
    }

    /// A sweep writes its line only when pictures or leftovers went: one
    /// that removed only what it keeps for backups would read "removed 0
    /// pictures no backup needs", which tells a reader nothing (review 2,
    /// LOW 1).
    func testASweepWritesItsLineOnlyWhenPicturesOrLeftoversWent() {
        XCTAssertFalse(ActivityTrail.sweptLineIsWritten(filesDeleted: 0, leftoversRemoved: 0))
        XCTAssertTrue(ActivityTrail.sweptLineIsWritten(filesDeleted: 1, leftoversRemoved: 0))
        XCTAssertTrue(ActivityTrail.sweptLineIsWritten(filesDeleted: 0, leftoversRemoved: 1))
    }

    // MARK: - No reference door shows a course's size (785b-7)

    /// Import for Reference and Replace a Reference Course name no size of
    /// the course being copied, from any source (Russell, 2026-12-07:
    /// "Remove it too.").
    func testTheReferenceDoorsNameNoCourseSize() throws {
        let productFolder: URL = ActivityTrailWiringTests.productSourceFolderURL()
        let tokensByFile: [(path: String, tokens: [String])] = [
            (
                "Views/Wizard/ImportCoursesForReferenceSheet.swift",
                ["courseSummary(", "copiedSoFar(", "ByteCountFormatter", "ReferenceImportWording.size("]
            ),
            ("Models/ReferenceImportWording.swift", ["func courseSummary", "func copiedSoFar"]),
            ("Models/ReferenceReplaceWording.swift", ["size:", "ReferenceImportWording.size"]),
            ("Models/ReferenceReplacer.swift", ["size: size", "ReferenceImportWording.size(counted"]),
        ]
        var findings: [String] = []
        for entry in tokensByFile {
            let fileURL: URL = productFolder.appendingPathComponent(entry.path)
            let lines: [String] = try String(contentsOf: fileURL, encoding: .utf8).components(separatedBy: "\n")
            var lineNumber: Int = 0
            for line in lines {
                lineNumber += 1
                for token in entry.tokens where line.contains(token) {
                    findings.append("\(fileURL.lastPathComponent):\(lineNumber) holds \(token)")
                }
            }
        }
        XCTAssertEqual(findings, [], findings.joined(separator: "\n"))
    }

    /// The contract's Replace question carries no size, and the import
    /// sheet's two size sentences are marked as said on Windows only.
    func testTheContractCarriesNoReferenceCourseSize() throws {
        let sharedRulesURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let sharedRules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: sharedRulesURL)) as? [String: Any]
        )
        let referenceCourses: [String: Any] = try XCTUnwrap(sharedRules["referenceCourses"] as? [String: Any])
        let replacing: [String: Any] = try XCTUnwrap(referenceCourses["replacing"] as? [String: Any])
        let replacingWording: [String: Any] = try XCTUnwrap(replacing["wording"] as? [String: Any])
        let beingReplaced: String = try XCTUnwrap(replacingWording["beingReplacedValue"] as? String)
        XCTAssertFalse(beingReplaced.contains("{size}"), "replacing.wording.beingReplacedValue still carries a size")
        let replacingRule: String = try XCTUnwrap(replacingWording["rule"] as? String)
        XCTAssertFalse(replacingRule.contains("{size}"), "replacing.wording.rule still explains {size}")

        let importing: [String: Any] = try XCTUnwrap(referenceCourses["importing"] as? [String: Any])
        let importingWording: [String: Any] = try XCTUnwrap(importing["wording"] as? [String: Any])
        let importingRule: String = try XCTUnwrap(importingWording["rule"] as? String)
        XCTAssertTrue(
            importingRule.contains("courseSummary and copiedSoFar are said on Windows only"),
            "importing.wording.rule does not mark the two size sentences as Windows only"
        )
    }

    // MARK: - Helpers

    private func makeWorkingFolder() throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("no-backup-size-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: root.appendingPathComponent("courses/_backups"), withIntermediateDirectories: true
        )
        // A working folder is recognised by its launcher; without one the
        // folder is not read at all.
        FileManager.default.createFile(atPath: root.appendingPathComponent("preview.sh").path, contents: Data())
        rootURL = root
        return root
    }

    /// A stand-in backup of `bytes` bytes (one byte unless a test needs
    /// a size that would show).
    private func makeBackup(named name: String, course: String, in root: URL, bytes: Int = 1) throws -> URL {
        let folder: URL = root.appendingPathComponent("courses/_backups/\(course)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent(name)
        FileManager.default.createFile(atPath: url.path, contents: Data(count: bytes))
        return url
    }
}
