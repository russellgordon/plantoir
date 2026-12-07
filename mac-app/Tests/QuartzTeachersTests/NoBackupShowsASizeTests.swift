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
        _ = try makeBackup(named: "ICS3U_backup_2026-09-01_120000.zip", course: "ICS3U", in: root)
        _ = try makeBackup(named: "ICS3U_backup_2026-09-02_120000.zip", course: "ICS3U", in: root)
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.chooseWorkspace(at: root)

        let message: String = WorkspaceModel.deleteConfirmation(
            for: model.backupItems,
            heldPaths: [],
            active: nil
        )

        let together: String = ByteCountFormatter.string(fromByteCount: 10_000_000, countStyle: .file)
        let one: String = ByteCountFormatter.string(fromByteCount: 1_000_000, countStyle: .file)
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

    private func makeBackup(named name: String, course: String, in root: URL) throws -> URL {
        let folder: URL = root.appendingPathComponent("courses/_backups/\(course)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let url: URL = folder.appendingPathComponent(name)
        FileManager.default.createFile(atPath: url.path, contents: Data([0]))
        return url
    }
}
