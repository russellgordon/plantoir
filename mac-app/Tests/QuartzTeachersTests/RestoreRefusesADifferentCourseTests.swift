import XCTest
@testable import QuartzTeachers

/// #912 n1a (Russell, round 8 Q11 of 2026-12-12): restoring ICS3U from a
/// backup that holds a DIFFERENT course is refused with the approved 2a
/// alert, before anything changes, for the whole course and for Restore
/// Section N alike; a backup of ICS3U made under its older code before a
/// Rename Course still restores as it always has.
@MainActor
final class RestoreRefusesADifferentCourseTests: XCTestCase {

    // MARK: - Functions: the fixture's backup made into another course's

    /// Replaces the fixture's zip with one holding only HIST2O, a whole
    /// course whose settings say HIST2O, under ICS3U's backup name: what a
    /// teacher has after copying another course's backup into ICS3U's
    /// folder and renaming the file.
    static func makeTheBackupHoldOnlyHIST2O(_ fixture: WholeCourseFixture) throws {
        let other: URL = fixture.rootURL.appendingPathComponent("other")
        let course: URL = other.appendingPathComponent("HIST2O")
        try WholeCourseFixture.writeCourse(at: course, tag: "OTHER")
        let settings: [String: Any] = ["course_code": "HIST2O", "course_name": "OTHER course", "section_numbers": [1]]
        try JSONSerialization.data(withJSONObject: settings).write(to: course.appendingPathComponent("course_config.json"))
        try FileManager.default.removeItem(at: fixture.zipURL)
        try WholeCourseRestoreDoorTests.runZip(["-r", "-q", "-X", fixture.zipURL.path, "HIST2O"], in: other)
    }

    /// Whether anything is left in the folder restores stage in.
    static func somethingIsStaged(_ fixture: WholeCourseFixture) -> Bool {
        let fileManager: FileManager = FileManager.default
        let names: [String] = (try? fileManager.contentsOfDirectory(atPath: fixture.coursesDirectoryURL.path)) ?? []
        for name in names where name != "ICS3U" && name != "_backups" {
            let inside: [String] = (try? fileManager.contentsOfDirectory(
                atPath: fixture.coursesDirectoryURL.appendingPathComponent(name).path
            )) ?? []
            if !inside.isEmpty {
                return true
            }
        }
        return false
    }

    // MARK: - Functions: refused

    /// The whole course: refused with the 2a alert, ICS3U byte for byte as
    /// it was, nothing staged left behind.
    func testRestoringICS3UFromABackupOfHIST2OIsRefused() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try RestoreRefusesADifferentCourseTests.makeTheBackupHoldOnlyHIST2O(fixture)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.backupHoldsNoCopy(course: "ICS3U"))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "ICS3U is byte for byte as it was")
        XCTAssertFalse(
            FileManager.default.fileExists(atPath: fixture.coursesDirectoryURL.appendingPathComponent("HIST2O").path),
            "no HIST2O appears"
        )
        XCTAssertFalse(RestoreRefusesADifferentCourseTests.somethingIsStaged(fixture), "nothing staged is left")
    }

    /// Restore Section 1 of ICS3U from the same backup: the same refusal,
    /// in the same words, and the course as it was.
    func testRestoringSectionOneOfICS3UFromABackupOfHIST2OIsRefused() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try RestoreRefusesADifferentCourseTests.makeTheBackupHoldOnlyHIST2O(fixture)
        let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        var thrown: Error?
        do {
            _ = try CourseRestorer.restoreSectionFromTheMenu(1, from: item, coursesDirectoryURL: fixture.coursesDirectoryURL)
        } catch {
            thrown = error
        }

        let error: Error = try XCTUnwrap(thrown, "Restore Section 1 is refused")
        XCTAssertEqual(
            WorkspaceModel.backupCouldNotBeOpenedMessage(error, courseCode: "ICS3U"),
            RestoreWholeCourseWording.backupHoldsNoCopy(course: "ICS3U")
        )
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "ICS3U is byte for byte as it was")
        XCTAssertFalse(RestoreRefusesADifferentCourseTests.somethingIsStaged(fixture), "nothing staged is left")
    }

    // MARK: - Functions: the contract's rule

    /// Every `differentCourseCases` row through the one rule, by name.
    func testEveryDifferentCourseCase() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["differentCourseCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7, "differentCourseCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expectedCode: String = try XCTUnwrap(testCase["expectedCode"] as? String)
            let folderName: String = try XCTUnwrap(testCase["folderName"] as? String)
            let settingsCode: String? = testCase["settingsCode"] as? String
            let refused: Bool = try XCTUnwrap(testCase["refused"] as? Bool)
            XCTAssertEqual(
                RestoreSwap.holdsADifferentCourse(folderName: folderName, settingsCode: settingsCode, expectedCode: expectedCode),
                refused,
                name
            )
        }
    }

    // MARK: - Functions: still restores (guards)

    /// A backup of ICS3U itself restores, as it always has.
    func testABackupOfICS3UStillRestores() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNil(workspace.backupProblem)
        let frontPage: String = try String(contentsOf: fixture.courseURL.appendingPathComponent("index.md"), encoding: .utf8)
        XCTAssertEqual(frontPage, "BACKUP front page\n")
    }

    /// A backup filed under ICS3U, made before the course was renamed to
    /// ICS4U by Rename Course, still restores: it is a copy of the course
    /// as it stood when it was called ICS3U, and restores under that code
    /// as it always has (`CourseRenamer`'s own note).
    func testABackupMadeBeforeARenameCourseStillRestores() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let fileManager: FileManager = FileManager.default
        let filedUnder: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        try fileManager.createDirectory(at: filedUnder, withIntermediateDirectories: true)
        let backupURL: URL = filedUnder.appendingPathComponent(fixture.zipURL.lastPathComponent)
        try fileManager.moveItem(at: fixture.zipURL, to: backupURL)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        _ = try await CourseRenamer.rename(
            course, to: "ICS4U", coursesDirectoryURL: fixture.coursesDirectoryURL, existingCodes: ["ICS3U"],
            runner: SilentLaunchControl()
        )
        workspace.reloadCourses()
        XCTAssertTrue(fileManager.fileExists(atPath: backupURL.path), "the backup stays filed under its old code")
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))

        await workspace.restoreBackup(item)

        XCTAssertNil(workspace.backupProblem)
        let restored: URL = fixture.coursesDirectoryURL.appendingPathComponent("ICS3U/index.md")
        XCTAssertEqual(try String(contentsOf: restored, encoding: .utf8), "BACKUP front page\n")
        let renamed: URL = fixture.coursesDirectoryURL.appendingPathComponent("ICS4U/index.md")
        XCTAssertEqual(try String(contentsOf: renamed, encoding: .utf8), "LIVE front page\n", "ICS4U is left alone")
    }
}
