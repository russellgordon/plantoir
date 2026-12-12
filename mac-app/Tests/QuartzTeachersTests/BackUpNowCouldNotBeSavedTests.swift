import XCTest
@testable import QuartzTeachers

/// A Back Up Now that fails for a reason with no more specific sentence says
/// "The backup could not be saved." with Russell's approved message (#785
/// MP3, his ruling 9 of 2026-12-07, approved as written). A failure that
/// names a picture or a count keeps its own sentence and today's title.
@MainActor
final class BackUpNowCouldNotBeSavedTests: XCTestCase {

    // MARK: - Stored properties

    /// The backups folder a test made read-only, given its permissions back
    /// in `tearDown` so the fixture can be removed.
    var folderMadeReadOnly: URL?

    // MARK: - Setting up

    override func setUp() async throws {
        try await super.setUp()
        CourseActivity.reset()
        folderMadeReadOnly = nil
    }

    override func tearDown() async throws {
        if let folder = folderMadeReadOnly {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder.path)
        }
        CourseActivity.reset()
        try await super.tearDown()
    }

    // MARK: - Functions

    private func makeWorkspace() throws -> (root: URL, workspace: WorkspaceModel, course: Course) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let trailFolder: URL = made.root.appendingPathComponent("trail")
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        let root: URL = made.root
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousTrail
            }
            try? FileManager.default.removeItem(at: root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Original.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        return (made.root, workspace, try XCTUnwrap(found))
    }

    /// Every file under a folder, by its path inside it, with its bytes.
    private func snapshot(of folder: URL) throws -> [String: Data] {
        var files: [String: Data] = [:]
        let basePath: String = folder.standardizedFileURL.path
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return files
        }
        for case let fileURL as URL in walker {
            let values: URLResourceValues = try fileURL.resourceValues(forKeys: [.isRegularFileKey])
            if values.isRegularFile == true {
                let fullPath: String = fileURL.standardizedFileURL.path
                let relativePath: String = String(fullPath.dropFirst(basePath.count))
                files[relativePath] = try Data(contentsOf: fileURL)
            }
        }
        return files
    }

    // MARK: - The door

    /// A backups folder that cannot be written: the zip fails with the
    /// system's own error, which is the plain failure.
    func testAPlainFailureSaysTheApprovedTitleAndMessageAndChangesNothing() async throws {
        let (root, workspace, course) = try makeWorkspace()
        let backupsFolder: URL = root.appendingPathComponent("courses")
            .appendingPathComponent("_backups").appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: backupsFolder, withIntermediateDirectories: true)
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: backupsFolder.path)
        folderMadeReadOnly = backupsFolder
        let before: [String: Data] = try snapshot(of: course.directoryURL)
        XCTAssertFalse(before.isEmpty)

        await workspace.backUp(course)

        XCTAssertEqual(workspace.backupProblemTitle, "The backup could not be saved.")
        XCTAssertEqual(
            workspace.backupProblem,
            "Your course has not been changed. This can happen when the working folder is busy syncing "
            + "or cannot be reached. Try again in a moment. If it happens again, check that the working "
            + "folder is available."
        )
        XCTAssertEqual(workspace.backupProblemTitle, SharedMediaWording.backupCouldNotBeSavedTitle)
        XCTAssertEqual(workspace.backupProblem, SharedMediaWording.backupCouldNotBeSaved)
        let after: [String: Data] = try snapshot(of: course.directoryURL)
        XCTAssertEqual(after, before, "the course's files are byte for byte as they were")
    }

    // MARK: - The rule

    func testThePlainFailuresAreTheStoresCouldNotSaveAndAnyOtherError() {
        XCTAssertTrue(CourseArchiver.isAPlainBackUpFailure(SharedMediaStore.Problem.couldNotSave("zip exited 15")))
        let systemError: NSError = NSError(
            domain: "CourseArchiver", code: 15,
            userInfo: [NSLocalizedDescriptionKey: "Could not write the archive: zip I/O error"]
        )
        XCTAssertTrue(CourseArchiver.isAPlainBackUpFailure(systemError))
        XCTAssertFalse(CourseArchiver.isAPlainBackUpFailure(SharedMediaStore.Problem.mediaUnreadable("Media/a.png")))
        XCTAssertFalse(CourseArchiver.isAPlainBackUpFailure(SharedMediaStore.Problem.mediaHasTooManyEntries(200_000)))
    }

    /// The door's own words, through the function the door calls: a plain
    /// failure gets the approved pair.
    func testTheDoorsWordsForAPlainFailureAreTheApprovedPair() {
        let alert: (title: String, message: String) = CourseArchiver.alertForAFailedBackUpNow(
            courseCode: "ICS3U", displayCode: "ICS3U",
            error: SharedMediaStore.Problem.couldNotSave("zip exited 15")
        )
        XCTAssertEqual(alert.title, SharedMediaWording.backupCouldNotBeSavedTitle)
        XCTAssertEqual(alert.message, SharedMediaWording.backupCouldNotBeSaved)
    }

    // MARK: - The guard

    /// A failure that names a picture or a count keeps its own sentence and
    /// "Could not back up ICS3U", through the function the door calls. Back
    /// Up Now's whole zip never uses the picture store, so no teacher (and
    /// no fixture) reaches a store refusal through the door; the rule is
    /// tested on its own.
    func testAFailureNamingAPictureOrACountKeepsItsOwnSentenceAndTitle() {
        let picture: SharedMediaStore.Problem = SharedMediaStore.Problem.mediaUnreadable("Media/a.png")
        let pictureAlert: (title: String, message: String) = CourseArchiver.alertForAFailedBackUpNow(
            courseCode: "ICS3U", displayCode: "ICS3U", error: picture
        )
        XCTAssertEqual(pictureAlert.title, "Could not back up ICS3U")
        XCTAssertEqual(pictureAlert.message, picture.localizedDescription)

        let count: SharedMediaStore.Problem = SharedMediaStore.Problem.mediaHasTooManyEntries(200_000)
        let countAlert: (title: String, message: String) = CourseArchiver.alertForAFailedBackUpNow(
            courseCode: "ICS3U", displayCode: "ICS3U", error: count
        )
        XCTAssertEqual(countAlert.title, "Could not back up ICS3U")
        XCTAssertEqual(countAlert.message, count.localizedDescription)
    }
}
