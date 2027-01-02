import XCTest
@testable import QuartzTeachers

/// A whole-course restore through the SAME entries the menus call (#909,
/// after the implementation review): `WorkspaceModel.restoreBackup` for
/// Restore from Backup…, and `WorkspaceModel.restore(_:)` for File ▸
/// Restore from Archive, each on a temporary working folder.
///
/// Why this file exists: the review's W1 found that every whole-course
/// restore from Backups refused itself with `anotherRestoreUnderWay`, after
/// its archive was made, because the third refusal counted the restore's
/// own record. Every contract case injected the refusal, and every engine
/// test called `CourseRestorer.restoreBackup` below the door, so nothing ran
/// the door end to end. The reference replacer's path, the third door, is
/// `ReferenceReplacerTests` (the test that restores ICS3U-2025 from its
/// backup and `testEveryWholeCourseRestoreLeavesOneLine`), which go red the
/// same way.
@MainActor
final class WholeCourseRestoreDoorTests: XCTestCase {

    // MARK: - Functions: the doors

    /// Restore from Backup…, end to end: the course IS the backup's
    /// afterwards, with nothing staged and the one line on the trail. MUST
    /// FAIL on 7769cb7a7, where the third refusal found this restore's own
    /// record (W1).
    func testRestoreFromBackupsThroughTheMenusEntryPutsTheBackupBack() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        // A page the backup does not have, so "the backup's, byte for byte"
        // is checked both ways (the fix review's m-2): nothing of the course
        // as it was is left beside the backup's files.
        try WholeCourseFixture.write("LIVE only\n", to: fixture.courseURL.appendingPathComponent("Concepts/Made since.md"))
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let liveGit: Data = try Data(contentsOf: fixture.courseURL.appendingPathComponent(".git/HEAD"))

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
        XCTAssertEqual(
            try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupWithWhatIsKeptInPlace(liveGit: liveGit),
            "the course is the backup's, every file and nothing else"
        )
        XCTAssertEqual(
            try fixture.keptIn(folderStartingWith: "ICS3U not in the archive "), [:],
            "the archive holds the course as it was; nothing else is kept"
        )
        XCTAssertEqual(fixture.leftInRestoring(), 0, "nothing is left staged")
        XCTAssertTrue(fixture.trailText().contains("restored ICS3U (ICS3U) from \(fixture.zipURL.lastPathComponent)"), fixture.trailText())
        XCTAssertFalse(fixture.trailText().contains("did not go ahead"), fixture.trailText())
    }

    /// File ▸ Restore from Archive, end to end: a whole course archived and
    /// removed comes back, staged, and the archive is used up.
    func testRestoreFromArchiveThroughTheMenusEntryPutsTheCourseBack() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        try FileManager.default.removeItem(at: fixture.courseURL)
        workspace.reloadCourses()
        let archived: ArchivedItem = try XCTUnwrap(ArchivedItem.from(fileURL: archiveURL, courseCode: "ICS3U"))

        await workspace.restore(archived)?.value

        XCTAssertNil(workspace.restoreProblem, workspace.restoreProblem ?? "")
        var archivedFiles: [String: Data] = live
        archivedFiles[".git/HEAD"] = nil
        XCTAssertEqual(
            try WholeCourseFixture.snapshot(of: fixture.courseURL), archivedFiles,
            "the course is as it was archived, every file and nothing else (an archive leaves out .git)"
        )
        XCTAssertFalse(RestoreSwap.itemExists(at: archiveURL), "the archive is used up")
        XCTAssertEqual(fixture.leftInRestoring(), 0)
    }

    /// A course kept for reference, restored from Backups through the door:
    /// the backup's, and locked again afterwards.
    func testAReferenceCourseRestoredFromBackupsIsTheBackupsAndLockedAgain() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture(reference: true)
        defer { fixture.tearDown() }
        _ = ReferenceLock.lock(courseDirectory: fixture.courseURL)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)

        let liveGit: Data = try Data(contentsOf: fixture.courseURL.appendingPathComponent(".git/HEAD"))

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
        // The whole course, both ways (the fix review's m-2: this read one
        // page), and every page of it locked again.
        XCTAssertEqual(
            try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupWithWhatIsKeptInPlace(liveGit: liveGit)
        )
        for path in fixture.backupFiles.keys where path.hasSuffix(".md") {
            XCTAssertTrue(
                ReferenceLock.isLocked(fixture.courseURL.appendingPathComponent(path)),
                "\(path): the restored reference course is locked again"
            )
        }
    }

    // MARK: - Functions: what is said and recorded

    /// I4: a refused restore leaves a line naming the refusal and when it
    /// was asked. MUST FAIL on 7769cb7a7, which wrote nothing.
    func testARefusedRestoreLeavesALine() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try PreviewLeases.lease(folderPath: fixture.rootURL.path, courseCode: "ICS3U", sectionNumber: 1)
        defer { PreviewLeases.reset() }

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertNotNil(workspace.backupProblem)
        let line: String = "a whole-course restore from \(fixture.zipURL.lastPathComponent) did not go ahead, and the course was left as it was: "
            + WholeCourseRestore.DidNotGoAhead.busy.rawValue + ", asked " + WholeCourseRestore.AskedWhen.beforeTheArchive.rawValue
        XCTAssertTrue(fixture.trailText().contains(line), fixture.trailText())
        XCTAssertEqual(LogRedactor.redacting(line), line)
    }

    /// I2 through the reading: another computer's unfinished restore, with
    /// the course missing its settings here, is said once per opening of
    /// the window, and nothing is moved by it.
    func testAnotherComputersUnfinishedRestoreIsSaidOncePerOpening() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(
            fixture, phase: .swapping, movesMade: 2, computer: "ANOTHER-COMPUTER",
            writtenAt: Date().addingTimeInterval(-86_400)
        )
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        workspace.reloadCourses()
        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.unfinishedOnAnotherComputer(course: "ICS3U"))
        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.didNotFinishTitle)
        workspace.backupProblem = nil
        workspace.reloadCourses()
        XCTAssertNil(workspace.backupProblem, "said once per opening")
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "nothing moved")
    }

    /// M-e: what a settle says is added to a problem already showing,
    /// never dropped (the settle has already acted). MUST FAIL on
    /// 7769cb7a7, which dropped it.
    func testWhatTheSettleSaysIsAddedToAProblemAlreadyShowing() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)
        workspace.backupProblem = "SHOWING ALREADY"

        workspace.reloadCourses()

        XCTAssertEqual(
            workspace.backupProblem,
            "SHOWING ALREADY\n\n" + RestoreWholeCourseWording.didNotFinish(course: "ICS3U")
                + "\n\n" + RestoreWholeCourseWording.didNotFinishCause
        )
    }

    // MARK: - Functions: the likely cause, said once at the end (#873 R1m)

    /// Russell's ruling 1 (2026-12-07): one unfinished restore of this
    /// computer, settled at the next reading, ends the alert with the
    /// likely cause, once, after a blank line.
    func testOneSettledRestoreEndsWithTheLikelyCauseOnce() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.didNotFinishTitle)
        XCTAssertEqual(
            shown,
            RestoreWholeCourseWording.didNotFinish(course: "ICS3U") + "\n\n" + RestoreWholeCourseWording.didNotFinishCause
        )
        XCTAssertEqual(WholeCourseRestoreDoorTests.timesSaid(RestoreWholeCourseWording.didNotFinishCause, in: shown), 1)
    }

    /// Two folders settled in one reading: the cause is said once, at the
    /// very end, never once per folder.
    func testTwoSettledFoldersSayTheLikelyCauseOnceAtTheEnd() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)
        // A second folder with no record, two days old, holding files set
        // aside: settled as setAsideFilesKept (RestoreSettle.decide).
        let staging: URL = RestoreSwap.restoringFolder(fixture.coursesDirectoryURL).appendingPathComponent(UUID().uuidString)
        try WholeCourseFixture.write("{}", to: staging.appendingPathComponent("backup/ICS3U/course_config.json"))
        try WholeCourseFixture.write("tonight's marking\n", to: staging.appendingPathComponent("as-it-was/section2/page.md"))
        let twoDaysAgo: Date = Date().addingTimeInterval(-2 * 86_400)
        try FileManager.default.setAttributes([.modificationDate: twoDaysAgo], ofItemAtPath: staging.path)

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertTrue(shown.contains(RestoreWholeCourseWording.didNotFinish(course: "ICS3U")), shown)
        XCTAssertTrue(shown.contains(RestoreWholeCourseWording.setAsideFilesKept(course: "ICS3U")), shown)
        XCTAssertTrue(shown.hasSuffix("\n\n" + RestoreWholeCourseWording.didNotFinishCause), shown)
        XCTAssertEqual(WholeCourseRestoreDoorTests.timesSaid(RestoreWholeCourseWording.didNotFinishCause, in: shown), 1)
    }

    // MARK: - Functions: files a restore set aside (#873 R2m, ruling 2)

    /// A folder with no record, two days old, whose unpack names ICS3U:
    /// the teacher reads the approved four sentences for ICS3U, no path,
    /// and the folder they name is where the files are.
    func testSetAsideFilesAreToldInTheApprovedWordsForTheCourse() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let staging: URL = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertTrue(shown.contains(RestoreWholeCourseWording.setAsideFilesKept(course: "ICS3U")), shown)
        XCTAssertFalse(shown.contains("/"), shown)
        XCTAssertFalse(shown.contains("_backups"), shown)
        XCTAssertFalse(shown.contains(".internal"), shown)
        XCTAssertFalse(shown.contains(staging.lastPathComponent), shown)
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        let kept: URL = try XCTUnwrap(WholeCourseRestoreDoorTests.onlyItem(in: shelf, startingWith: "Files a restore set aside "))
        XCTAssertEqual(
            try Data(contentsOf: kept.appendingPathComponent("as-it-was/section2/page.md")), Data("tonight's marking\n".utf8)
        )
    }

    /// Ruling 2, question 1: no course can be told from the folder. The
    /// message says "a course" in place of ABC; the files are in the
    /// backups folder itself.
    func testSetAsideFilesOfNoKnownCourseSayACourse() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: nil)

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertTrue(shown.contains(RestoreWholeCourseWording.setAsideFilesKeptCourseUnknown), shown)
        XCTAssertFalse(shown.contains("/"), shown)
        XCTAssertFalse(shown.contains("ICS3U"), shown)
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups")
        let kept: URL = try XCTUnwrap(WholeCourseRestoreDoorTests.onlyItem(in: shelf, startingWith: "Files a restore set aside "))
        XCTAssertTrue(RestoreSwap.itemExists(at: kept.appendingPathComponent("as-it-was/section2/page.md")))
    }

    /// Ruling 2, question 2: a kept folder of this computer's own record
    /// keeps its name "ABC before a restore" and the date, and the
    /// message names that folder. (On the Mac a record that does not read
    /// is left alone, so this is asked of the sentence directly.)
    func testSetAsideFilesOfThisComputersRecordNameItsOwnFolder() throws {
        let outcome: RestoreSettle.Settled = RestoreSettle.Settled(
            course: "ICS3U", backup: "ICS3U.zip", from: RestoreSwap.Source.backups, found: "swapping", action: .keep,
            says: .setAsideFilesKept, keptAt: "courses/_backups/ICS3U/ICS3U before a restore 2026-12-07_031500",
            holdsSomethingToOpen: true, newcomersKeptAt: nil
        )
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }

        let said: String? = WholeCourseRestore.sentence(for: outcome, coursesDirectoryURL: fixture.coursesDirectoryURL)

        XCTAssertEqual(said, RestoreWholeCourseWording.setAsideFilesKeptBeforeARestore(course: "ICS3U"))
    }

    /// The guard: a kept folder holding no file at all, only hidden empty
    /// folders, says nothing about files set aside.
    func testSetAsideFolderHoldingNoFileSaysNothing() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let staging: URL = RestoreSwap.restoringFolder(fixture.coursesDirectoryURL).appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(
            at: staging.appendingPathComponent("as-it-was/.obsidian"), withIntermediateDirectories: true
        )
        let twoDaysAgo: Date = Date().addingTimeInterval(-2 * 86_400)
        try FileManager.default.setAttributes([.modificationDate: twoDaysAgo], ofItemAtPath: staging.path)

        workspace.reloadCourses()

        let shown: String = workspace.backupProblem ?? ""
        XCTAssertFalse(shown.contains("Files a restore set aside"), shown)
    }

    /// A staging folder with no record, two days old, holding a section's
    /// set-aside page, and (when a code is given) an unpack of that course.
    static func unrecordedFolder(in fixture: WholeCourseFixture, unpackOf course: String?) throws -> URL {
        let staging: URL = RestoreSwap.restoringFolder(fixture.coursesDirectoryURL).appendingPathComponent(UUID().uuidString)
        if let course {
            try WholeCourseFixture.write("{}", to: staging.appendingPathComponent("backup/\(course)/course_config.json"))
        }
        try WholeCourseFixture.write("tonight's marking\n", to: staging.appendingPathComponent("as-it-was/section2/page.md"))
        let twoDaysAgo: Date = Date().addingTimeInterval(-2 * 86_400)
        try FileManager.default.setAttributes([.modificationDate: twoDaysAgo], ofItemAtPath: staging.path)
        return staging
    }

    /// Each folder's path with links resolved, so a temporary folder reached
    /// through /var and through /private/var compare equal.
    static func paths(_ folders: [URL]) -> [String] {
        var result: [String] = []
        for folder in folders {
            result.append(folder.resolvingSymlinksInPath().standardizedFileURL.path)
        }
        return result
    }

    /// The one item in a folder whose name starts so, or nil.
    static func onlyItem(in folder: URL, startingWith prefix: String) throws -> URL? {
        var found: [URL] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) where name.hasPrefix(prefix) {
            found.append(folder.appendingPathComponent(name))
        }
        if found.count != 1 {
            return nil
        }
        return found[0]
    }

    /// The same in the M-e shape: added after a problem already showing,
    /// under that problem's title, the cause once, after the settle's
    /// sentences.
    func testTheLikelyCauseEndsWhatIsAddedToAProblemAlreadyShowing() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)
        workspace.backupProblemTitle = "TITLE ALREADY"
        workspace.backupProblem = "SHOWING ALREADY"

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertEqual(workspace.backupProblemTitle, "TITLE ALREADY")
        XCTAssertTrue(shown.hasPrefix("SHOWING ALREADY\n\n" + RestoreWholeCourseWording.didNotFinish(course: "ICS3U")), shown)
        XCTAssertTrue(shown.hasSuffix(RestoreWholeCourseWording.didNotFinish(course: "ICS3U") + "\n\n"
                                      + RestoreWholeCourseWording.didNotFinishCause), shown)
        XCTAssertEqual(WholeCourseRestoreDoorTests.timesSaid(RestoreWholeCourseWording.didNotFinishCause, in: shown), 1)
    }

    /// Nothing settled: no alert at all, so nothing says the cause.
    func testNothingSettledShowsNoAlert() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)

        workspace.reloadCourses()

        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
    }

    /// Ruling 10 (2026-12-07 evening): an alert whose only sentence is
    /// about another computer's restore never says this computer's cause.
    func testAnotherComputersRestoreAloneNeverSaysTheLikelyCause() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(
            fixture, phase: .swapping, movesMade: 2, computer: "ANOTHER-COMPUTER",
            writtenAt: Date().addingTimeInterval(-86_400)
        )

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the other computer's sentence is shown")
        XCTAssertFalse(shown.contains(RestoreWholeCourseWording.didNotFinishCause), shown)
    }

    /// I1 and the fix review's I-b, the way out: restoring again over a
    /// course folder with no settings (what a stop leaves) keeps what is in
    /// it first, since no archive covers a folder the sidebar does not
    /// list; in a folder named for what it is, not a stop's; and the
    /// teacher is told where. The confirmation said it "moves to Archived";
    /// it says what happens. MUST FAIL on db38ed112: no sentence, the
    /// stop's name, and the Archived paragraph.
    func testRestoringAgainOverAFolderWithNoSettingsKeepsWhatIsInIt() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try FileManager.default.removeItem(at: fixture.courseURL.appendingPathComponent("course_config.json"))
        try WholeCourseFixture.write("written after the stop\n", to: fixture.courseURL.appendingPathComponent("Concepts/After the stop.md"))
        var asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let liveGit: Data? = asItWas[".git/HEAD"]
        asItWas[".git/HEAD"] = nil
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        XCTAssertNil(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace), "a folder with no settings is not a course")
        let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
        XCTAssertEqual(workspace.courseBeforeARestore(of: item), .folderNotListed)

        await workspace.restoreBackup(item)

        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), fixture.backupWithWhatIsKeptInPlace(liveGit: liveGit))
        XCTAssertEqual(try fixture.everythingKept(), asItWas, "everything that was in the folder is kept, and nothing else")
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: shelf.path)
        XCTAssertEqual(names.count, 1)
        let keptName: String = names.first ?? ""
        XCTAssertTrue(keptName.hasPrefix("ICS3U as it was before restoring again "), keptName)
        XCTAssertFalse(keptName.hasPrefix("ICS3U before a restore"), "never the stop's own name")
        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.restoredTitle(course: "ICS3U"))
        XCTAssertEqual(
            workspace.backupProblem,
            RestoreWholeCourseWording.keptWhatWasInTheFolder(course: "ICS3U", keptAt: "courses/_backups/ICS3U/" + keptName)
        )
        XCTAssertNil(BackupItem.from(fileURL: shelf.appendingPathComponent(keptName), courseCode: "ICS3U"), "it is not a backup")
        XCTAssertTrue(fixture.trailText().contains("a whole-course restore kept files instead of removing them"), fixture.trailText())
    }

    /// I-b: the confirmation says what truly happens, by the same test the
    /// door makes before it archives.
    func testTheConfirmationSaysWhatHappensToTheCourseAsItIs() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
        XCTAssertEqual(workspace.courseBeforeARestore(of: item), .listed)
        try FileManager.default.removeItem(at: fixture.courseURL)
        workspace.reloadCourses()
        XCTAssertEqual(workspace.courseBeforeARestore(of: item), .noFolder)
        workspace.backupRestoreRequest = item
        for row in try XCTUnwrap(workspace.backupRestoreQuestion).question.rows {
            XCTAssertNotEqual(row.label, "ICS3U as it is now", "nothing is there, so there is no row")
        }
    }

    // MARK: - Functions: Show in Finder on the set-aside alert (#873 R3m, rulings 3 and 8)

    /// The alert that says files were set aside carries the folder it
    /// names beside its sentence: the folder that is on disk under
    /// `courses/_backups/ICS3U/`, so Show in Finder is shown and reveals it.
    func testSetAsideAlertCarriesTheFolderItNames() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")

        workspace.reloadCourses()

        let shown: String = try XCTUnwrap(workspace.backupProblem, "the alert is shown")
        XCTAssertTrue(shown.contains(RestoreWholeCourseWording.setAsideFilesKept(course: "ICS3U")), shown)
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        let kept: URL = try XCTUnwrap(WholeCourseRestoreDoorTests.onlyItem(in: shelf, startingWith: "Files a restore set aside "))
        XCTAssertEqual(WholeCourseRestoreDoorTests.paths(workspace.setAsideFoldersShown), WholeCourseRestoreDoorTests.paths([kept]))
        XCTAssertTrue(workspace.showsSetAsideFolderButton, "Show in Finder is beside OK")
    }

    /// Russell's answer to R3m's question 2: two restores cut short that
    /// both set files aside, in one opening: both folders are carried, to
    /// be shown selected together.
    func testTwoSetAsideFoldersAreBothCarried() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")

        workspace.reloadCourses()

        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        var kept: [URL] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: shelf.path) where name.hasPrefix("Files a restore set aside") {
            kept.append(shelf.appendingPathComponent(name))
        }
        XCTAssertEqual(kept.count, 2)
        XCTAssertEqual(
            Set(WholeCourseRestoreDoorTests.paths(workspace.setAsideFoldersShown)), Set(WholeCourseRestoreDoorTests.paths(kept))
        )
    }

    /// The guard: an alert that says only didNotFinish carries no folder,
    /// so it has OK alone, as before.
    func testDidNotFinishAloneCarriesNoFolder() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)

        workspace.reloadCourses()

        XCTAssertNotNil(workspace.backupProblem, "the alert is shown")
        XCTAssertEqual(workspace.setAsideFoldersShown, [])
        XCTAssertFalse(workspace.showsSetAsideFolderButton, "OK alone")
    }

    /// Closing the alert clears the folder with it, so no later alert
    /// shows a Show in Finder button for files it does not mention.
    func testClosingTheAlertClearsTheFolder() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")
        workspace.reloadCourses()
        XCTAssertFalse(workspace.setAsideFoldersShown.isEmpty, "carried first")

        workspace.backupProblem = nil

        XCTAssertEqual(workspace.setAsideFoldersShown, [])
        XCTAssertFalse(workspace.showsSetAsideFolderButton)
    }

    /// The press: Show in Finder reveals exactly the folders the alert
    /// carried, each selected in its parent (`FolderActions.showInFinder`),
    /// never opened.
    func testShowInFinderRevealsTheSetAsideFolders() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: "ICS3U")
        workspace.reloadCourses()
        let carried: [URL] = workspace.setAsideFoldersShown
        XCTAssertFalse(carried.isEmpty, "carried first")
        var revealed: [[URL]] = []
        FolderActions.revealRecorder = { (folders: [URL]) in
            revealed.append(folders)
        }
        defer { FolderActions.revealRecorder = nil }

        FolderActions.showSetAsideFolders(carried)

        XCTAssertEqual(revealed, [carried])
    }

    // MARK: - Functions: Check Again on another computer's restore (#873 R10m, ruling 10)

    /// (a) The alert that says another computer's restore has not finished
    /// offers Check Again beside OK, and the mark goes with the alert.
    func testAnotherComputersRestoreAlertOffersCheckAgain() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unfinishedElsewhere(fixture)

        workspace.reloadCourses()

        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.unfinishedOnAnotherComputer(course: "ICS3U"))
        XCTAssertTrue(workspace.offersCheckAgain, "Check Again is beside OK")
        workspace.backupProblem = nil
        XCTAssertFalse(workspace.offersCheckAgain, "cleared with the alert")
    }

    /// (b) The guard: an alert that says only this computer's didNotFinish
    /// does not offer Check Again; its buttons are as before.
    func testDidNotFinishAloneDoesNotOfferCheckAgain() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try StagedRestore.make(fixture, phase: .swapping, movesMade: 2)

        workspace.reloadCourses()

        XCTAssertNotNil(workspace.backupProblem, "the alert is shown")
        XCTAssertFalse(workspace.offersCheckAgain, "OK alone")
    }

    /// (c) Check Again after the other computer has finished (its record
    /// gone, the course's settings back): the look is File ▸ Reload
    /// Courses, so ICS3U is in the sidebar, and nothing more is said.
    func testCheckAgainAfterTheOtherComputerFinishedShowsTheCourse() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let settings: Data = try Data(contentsOf: fixture.courseURL.appendingPathComponent("course_config.json"))
        let staged: StagedRestore = try WholeCourseRestoreDoorTests.unfinishedElsewhere(fixture)
        workspace.reloadCourses()
        XCTAssertNil(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace), "missing while unfinished")

        // The other computer finishes: its settings are in the course
        // folder and its record is gone.
        try settings.write(to: fixture.courseURL.appendingPathComponent("course_config.json"))
        try FileManager.default.removeItem(at: staged.stagingURL)
        workspace.checkAgainWhenTheAlertCloses()
        workspace.closeBackupProblem()

        XCTAssertNotNil(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace), "ICS3U appears")
        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
    }

    /// (d) Russell's answer to question 1: Check Again while the other
    /// computer's restore is still unfinished shows the same alert again,
    /// with Check Again, and ICS3U stays out of the sidebar.
    func testCheckAgainWhileStillUnfinishedShowsTheSameAlertAgain() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unfinishedElsewhere(fixture)
        workspace.reloadCourses()
        let first: String? = workspace.backupProblem
        let firstTitle: String = workspace.backupProblemTitle

        workspace.checkAgainWhenTheAlertCloses()
        workspace.closeBackupProblem()

        XCTAssertEqual(workspace.backupProblem, first)
        XCTAssertEqual(workspace.backupProblemTitle, firstTitle)
        XCTAssertTrue(workspace.offersCheckAgain)
        XCTAssertNil(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        // OK, by contrast, closes it, and the next reading of this opening
        // does not say it again.
        workspace.closeBackupProblem()
        workspace.reloadCourses()
        XCTAssertNil(workspace.backupProblem, "OK does not look again")
    }

    /// (e) The order the window runs: Check Again's action first, then the
    /// alert's closing (the binding's set(false), `closeBackupProblem`).
    /// What the look says is written after the closing has cleared the
    /// alert, so the closing never clears it. A cut-short restore that
    /// appears only after the alert was first shown is found by the look and
    /// said too, so the closing cannot be keeping the old text alone.
    func testWhatCheckAgainsLookSaysOutlivesTheClosing() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        _ = try WholeCourseRestoreDoorTests.unfinishedElsewhere(fixture)
        workspace.reloadCourses()
        let firstSaid: String = workspace.backupProblem ?? ""
        XCTAssertFalse(firstSaid.contains(RestoreWholeCourseWording.setAsideFilesKeptCourseUnknown), "not yet there")

        // Found only by the look Check Again makes.
        _ = try WholeCourseRestoreDoorTests.unrecordedFolder(in: fixture, unpackOf: nil)
        workspace.checkAgainWhenTheAlertCloses()
        XCTAssertNotNil(workspace.backupProblem, "the action alone does not close the alert")
        workspace.closeBackupProblem()

        let lookSaid: String = workspace.backupProblem ?? ""
        XCTAssertTrue(
            lookSaid.contains(RestoreWholeCourseWording.unfinishedOnAnotherComputer(course: "ICS3U")), lookSaid
        )
        XCTAssertTrue(lookSaid.contains(RestoreWholeCourseWording.setAsideFilesKeptCourseUnknown), lookSaid)
    }

    // MARK: - Functions: what the teacher is told (785b-6b, #785 pm-3)

    /// Some of a small backup's pictures could not be found: the restore
    /// goes ahead, and the teacher sees one dialog (#785 pm-3): Russell's
    /// title and message, and a table with one row per missing picture, its
    /// folder inside Media and its name. No sentence the teacher reads names
    /// a picture, and the backup alert is not shown. The trail keeps the
    /// count only.
    func testTheMissingPicturesAreRowsOfTheDialogNeverASentence() async throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try FileManager.default.removeItem(at: small.store.fileURL(forChecksum: SmallBackupFixture.checksum(SmallBackupFixture.graph)))
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png"))
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: small.fixture)

        await workspace.restoreBackup(try small.item())

        let report: PicturesMissingReport = try XCTUnwrap(workspace.picturesMissingAfterARestore, "the dialog is shown")
        XCTAssertEqual(report.title, RestoreWholeCourseWording.picturesMissingTitle)
        XCTAssertEqual(report.message, RestoreWholeCourseWording.picturesMissing)
        XCTAssertEqual(report.pictures, ["unit 2/graph.png"], "one row, its folder inside Media and its name")
        XCTAssertNil(report.keptFiles, "nothing was kept")
        XCTAssertNil(workspace.backupProblem, "one dialog: the backup alert is not shown as well")
        let read: [String] = [report.title, report.message, workspace.backupProblemTitle, workspace.backupProblem ?? ""]
        for sentence in read {
            XCTAssertFalse(sentence.contains("graph"), "a sentence names the picture: \(sentence)")
        }
        XCTAssertEqual(try Data(contentsOf: small.fixture.courseURL.appendingPathComponent("Media/diagram.png")), SmallBackupFixture.diagram)
        let trail: String = small.fixture.trailText()
        XCTAssertTrue(trail.contains("1 of 2 Media files could not be found"), trail)
        XCTAssertFalse(trail.contains("graph"), "no picture's name on the trail: \(trail)")
        XCTAssertFalse(trail.contains("diagram"), "no picture's name on the trail: \(trail)")
    }

    /// A restore that kept files AND could not find a picture shows one
    /// dialog (Russell's round 5 Q4): its kept-files paragraph is the kept
    /// sentence, and the backup alert is not shown as well.
    func testKeptFilesAndAMissingPictureShowOneDialog() async throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try FileManager.default.removeItem(at: small.store.fileURL(forChecksum: SmallBackupFixture.checksum(SmallBackupFixture.graph)))
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png"))
        // A folder with no settings: what is in it is kept (I-b).
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("course_config.json"))
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: small.fixture)

        await workspace.restoreBackup(try small.item())

        let report: PicturesMissingReport = try XCTUnwrap(workspace.picturesMissingAfterARestore, "the dialog is shown")
        XCTAssertEqual(report.pictures, ["unit 2/graph.png"])
        let shelf: URL = small.fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        var keptName: String = ""
        for name in try FileManager.default.contentsOfDirectory(atPath: shelf.path) where name.hasPrefix("ICS3U as it was before restoring again ") {
            keptName = name
        }
        XCTAssertFalse(keptName.isEmpty, "what was in the folder is kept")
        XCTAssertEqual(
            report.keptFiles,
            RestoreWholeCourseWording.keptWhatWasInTheFolder(course: "ICS3U", keptAt: "courses/_backups/ICS3U/" + keptName)
        )
        XCTAssertNil(workspace.backupProblem, "one dialog: the backup alert is not shown as well")
    }

    /// A guard: every picture found, so there is no dialog, and the restored
    /// alert is shown only when something was kept, as before.
    func testAllPicturesPutBackSaysNothingAboutPictures() async throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: small.fixture)

        await workspace.restoreBackup(try small.item())

        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
        XCTAssertNil(workspace.picturesMissingAfterARestore, "every picture was found")
        XCTAssertEqual(try Data(contentsOf: small.fixture.courseURL.appendingPathComponent("Media/unit 2/graph.png")), SmallBackupFixture.graph)
    }

    /// A guard: a restore that keeps files and finds every picture shows the
    /// restored alert and its sentence, as before #785 pm-3, and no dialog.
    func testKeptFilesWithEveryPictureFoundShowTheRestoredAlert() async throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try FileManager.default.removeItem(at: small.fixture.courseURL.appendingPathComponent("course_config.json"))
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: small.fixture)

        await workspace.restoreBackup(try small.item())

        XCTAssertNil(workspace.picturesMissingAfterARestore, "every picture was found")
        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.restoredTitle(course: "ICS3U"))
        let said: String = try XCTUnwrap(workspace.backupProblem, "the restored alert is shown")
        XCTAssertTrue(said.hasPrefix("What was in the ICS3U folder before the restore is kept"), said)
    }

    /// The text Copy List puts on the clipboard: every row's folder inside
    /// Media and name, one per line, in the table's order.
    func testTheCopiedListIsEveryRowOnePerLine() {
        let report: PicturesMissingReport = PicturesMissingReport(
            picturesInTheCourse: ["Media/a.png", "Media/unit 2/graph.png", "Media/unit 3/x/y.png"], keptFiles: nil
        )
        XCTAssertEqual(report.listToCopy, "a.png\nunit 2/graph.png\nunit 3/x/y.png")
    }

    /// A file named like a small backup that is not a zip: the alert says
    /// Russell's title and message (#785 MP2, ruling 9 of 2026-12-07), never
    /// the unpacker's own words (which begin with the backup's real path);
    /// those go to the trail. Nothing in the course has changed.
    func testAnUnreadableBackupIsNotNamedByTheUnpackersWords() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let notAZip: URL = fixture.zipURL.deletingLastPathComponent()
            .appendingPathComponent("ICS3U_backup_2026-12-06_101500_menu-section1_shared-media.zip")
        try Data("this is not a zip file\n".utf8).write(to: notAZip)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: notAZip, courseCode: "ICS3U"))
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        await workspace.restoreBackup(item)

        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        let said: String = try XCTUnwrap(workspace.backupProblem, "the restore is refused in words")
        XCTAssertEqual(said, RestoreWholeCourseWording.backupCouldNotBeOpened)
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "the course is byte for byte as it was")
        let neverShown: [String] = ["/", "_backups", "_shared-media", "ditto", "PKZip"]
        for word in neverShown {
            XCTAssertFalse(said.contains(word), "no \(word) in: \(said)")
        }
        var leftLine: String = ""
        for line in fixture.trailText().components(separatedBy: "\n") where line.contains("did not go ahead") {
            leftLine = line
        }
        XCTAssertTrue(leftLine.contains(notAZip.lastPathComponent), fixture.trailText())
        XCTAssertTrue(leftLine.contains("ditto"), "the unpacker's words are on the trail: \(fixture.trailText())")
    }

    // MARK: - Functions: three backups that cannot be read (#785 night-1, pm round 2)

    /// (a) A backup holding two other courses and no copy of ICS3U: Russell's
    /// title and his message for it; the course is as it was.
    func testABackupHoldingNoCopyOfTheCourseSaysSo() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let other: URL = fixture.rootURL.appendingPathComponent("other")
        try WholeCourseFixture.writeCourse(at: other.appendingPathComponent("HIST2O"), tag: "OTHER")
        try WholeCourseFixture.writeCourse(at: other.appendingPathComponent("MPM2D"), tag: "OTHER")
        try FileManager.default.removeItem(at: fixture.zipURL)
        try WholeCourseRestoreDoorTests.runZip(["-r", "-q", "-X", fixture.zipURL.path, "HIST2O", "MPM2D"], in: other)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.backupHoldsNoCopy(course: "ICS3U"))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "the course is byte for byte as it was")
    }

    /// (b) A backup whose course settings are not JSON.
    func testABackupWhoseSettingsCannotBeReadSaysSo() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture(backupSettingsUnreadable: true)
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)

        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))

        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.backupSettingsUnreadable(course: "ICS3U"))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "the course is byte for byte as it was")
    }

    /// (c) A small backup whose list of pictures is not JSON.
    func testASmallBackupWhosePictureListCannotBeReadSaysSo() async throws {
        let small: SmallBackupFixture = try SmallBackupFixture()
        defer { small.fixture.tearDown() }
        try WholeCourseRestoreDoorTests.replaceInsideZip(small.zipURL, entry: SharedMediaList.nameInsideTheZip, with: "not a list")
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: small.fixture)
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: small.fixture.courseURL)

        await workspace.restoreBackup(try small.item())

        XCTAssertEqual(workspace.backupProblemTitle, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        XCTAssertEqual(workspace.backupProblem, RestoreWholeCourseWording.backupPictureListUnreadable(course: "ICS3U"))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: small.fixture.courseURL), before, "the course is byte for byte as it was")
    }

    /// Guard: Import for Reference from a small backup whose list cannot be
    /// read keeps today's sentence; the ruling is for restores only.
    func testTheReferenceDoorKeepsItsOwnListSentence() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let opened: URL = fixture.rootURL.appendingPathComponent("opened")
        try WholeCourseFixture.writeCourse(at: opened.appendingPathComponent("ICS3U"), tag: "OPENED")
        try Data("not a list".utf8).write(to: opened.appendingPathComponent(SharedMediaList.nameInsideTheZip))
        let zipURL: URL = fixture.rootURL.appendingPathComponent(SmallBackupFixture.zipName)

        let said: String? = ReferenceZipSource.putPicturesBack(
            from: zipURL, openedInto: opened, courseFolderURL: opened.appendingPathComponent("ICS3U")
        )

        XCTAssertEqual(said, SharedMediaStore.Problem.listUnreadable(SmallBackupFixture.zipName).localizedDescription)
    }

    // MARK: - Functions: Restore from Archived keeps its own words (#785 night-1, review M1)

    /// An archived section whose zip holds no folder for it: Archived says
    /// what it said before night-1, never a backup's words.
    func testAnArchivedSectionWithNoFolderKeepsTheArchivesWords() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let archiveURL: URL = try WholeCourseRestoreDoorTests.zipOfTwoOtherCourses(
            fixture, named: "ICS3U-section2_" + ArchiveStamp.text(for: Date()) + ".zip"
        )
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let archived: ArchivedItem = try XCTUnwrap(ArchivedItem.from(fileURL: archiveURL, courseCode: "ICS3U"))
        XCTAssertEqual(archived.sectionNumber, 2)

        await workspace.restore(archived)?.value

        XCTAssertEqual(workspace.restoreProblem, "The archive could not be opened: it does not contain section2")
    }

    /// An archived course whose zip holds no copy of it.
    func testAnArchivedCourseWithNoCopyKeepsTheArchivesWords() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try FileManager.default.removeItem(at: fixture.courseURL)
        let archiveURL: URL = try WholeCourseRestoreDoorTests.zipOfTwoOtherCourses(
            fixture, named: "ICS3U_" + ArchiveStamp.text(for: Date()) + ".zip"
        )
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let archived: ArchivedItem = try XCTUnwrap(ArchivedItem.from(fileURL: archiveURL, courseCode: "ICS3U"))

        await workspace.restore(archived)?.value

        XCTAssertEqual(workspace.restoreProblem, "The archive could not be opened: it does not contain ICS3U")
    }

    /// An archived course whose settings inside cannot be read.
    func testAnArchivedCourseWhoseSettingsCannotBeReadKeepsTheArchivesWords() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        try FileManager.default.removeItem(at: fixture.courseURL)
        workspace.reloadCourses()
        try WholeCourseRestoreDoorTests.replaceInsideZip(archiveURL, entry: "ICS3U/course_config.json", with: "not settings")
        let archived: ArchivedItem = try XCTUnwrap(ArchivedItem.from(fileURL: archiveURL, courseCode: "ICS3U"))

        await workspace.restore(archived)?.value

        XCTAssertEqual(workspace.restoreProblem, "The archive could not be opened: its course settings could not be read")
        // `course restore left as it was` (#909 I4), as before u7-4.
        let line: String = "a whole-course restore from \(archiveURL.lastPathComponent) did not go ahead, and the course was left as it was: "
            + WholeCourseRestore.DidNotGoAhead.unreadable.rawValue
        XCTAssertTrue(fixture.trailText().contains(line), fixture.trailText())
    }

    // MARK: - Helpers

    /// A zip in the fixture's root holding HIST2O and MPM2D and nothing else.
    static func zipOfTwoOtherCourses(_ fixture: WholeCourseFixture, named name: String) throws -> URL {
        let other: URL = fixture.rootURL.appendingPathComponent("other-\(UUID().uuidString)")
        try WholeCourseFixture.writeCourse(at: other.appendingPathComponent("HIST2O"), tag: "OTHER")
        try WholeCourseFixture.writeCourse(at: other.appendingPathComponent("MPM2D"), tag: "OTHER")
        let zipURL: URL = fixture.rootURL.appendingPathComponent(name)
        try runZip(["-r", "-q", "-X", zipURL.path, "HIST2O", "MPM2D"], in: other)
        return zipURL
    }

    /// Runs /usr/bin/zip with `arguments` from `folder`.
    static func runZip(_ arguments: [String], in folder: URL) throws {
        let zip: Process = Process()
        zip.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        zip.arguments = arguments
        zip.currentDirectoryURL = folder
        try zip.run()
        zip.waitUntilExit()
        XCTAssertEqual(zip.terminationStatus, 0, "zip \(arguments)")
    }

    /// Replaces the file at `entry` inside the zip with `text`.
    static func replaceInsideZip(_ zipURL: URL, entry: String, with text: String) throws {
        let folder: URL = FileManager.default.temporaryDirectory.appendingPathComponent("n1-\(UUID().uuidString)")
        defer { try? FileManager.default.removeItem(at: folder) }
        let file: URL = folder.appendingPathComponent(entry)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: file)
        try runZip(["-q", "-X", zipURL.path, entry], in: folder)
    }

    /// A window's model on the fixture's working folder.
    static func openWorkspace(on fixture: WholeCourseFixture) throws -> WorkspaceModel {
        // What makes a folder a working folder to `reloadCourses`.
        try Data("#!/bin/bash\n".utf8).write(to: fixture.rootURL.appendingPathComponent("preview.sh"))
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: fixture.rootURL)
        workspace.reloadCourses()
        return workspace
    }

    static func backup(_ fixture: WholeCourseFixture) throws -> BackupItem {
        return try XCTUnwrap(BackupItem.from(fileURL: fixture.zipURL, courseCode: "ICS3U"))
    }

    static func course(_ code: String, in workspace: WorkspaceModel) -> Course? {
        for course in workspace.courses where course.code == code {
            return course
        }
        return nil
    }

    /// Another computer's restore of ICS3U, a day old and cut short with
    /// the course's settings moved out, as in
    /// `testAnotherComputersUnfinishedRestoreIsSaidOncePerOpening`.
    static func unfinishedElsewhere(_ fixture: WholeCourseFixture) throws -> StagedRestore {
        return try StagedRestore.make(
            fixture, phase: .swapping, movesMade: 2, computer: "ANOTHER-COMPUTER",
            writtenAt: Date().addingTimeInterval(-86_400)
        )
    }

    /// How many times `sentence` appears in `text`.
    static func timesSaid(_ sentence: String, in text: String) -> Int {
        var count: Int = 0
        var searchRange: Range<String.Index> = text.startIndex..<text.endIndex
        while let found = text.range(of: sentence, range: searchRange) {
            count += 1
            searchRange = found.upperBound..<text.endIndex
        }
        return count
    }
}
