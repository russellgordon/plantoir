import XCTest
@testable import QuartzTeachers

/// What the teacher can do while a whole course is being restored, now that
/// the window goes on meanwhile (#1257): quit, open another working folder,
/// look at the archive, and type in another course's Course Settings. Each
/// restore is held open on its own thread, on an event, while the test acts.
@MainActor
final class RestoreUnderWayTests: XCTestCase {

    // MARK: - Types

    /// The three ways a whole course comes back.
    enum Door: CaseIterable {
        case backup
        case archiveOverTheCourse
        case archiveOfARemovedCourse
    }

    // MARK: - Stored properties

    private var fixture: WholeCourseFixture!

    /// Another working folder, holding MPM2D only.
    private var otherFolder: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        fixture = try WholeCourseFixture()
        let root: URL = fixture.rootURL
        otherFolder = root.appendingPathComponent("Other")
        for folder in [root, otherFolder] {
            try WholeCourseFixture.write(
                "{\"course_code\": \"MPM2D\", \"course_name\": \"Mathematics\", \"section_numbers\": [1], \"num_sections\": 1}",
                to: folder.appendingPathComponent("courses/MPM2D/course_config.json")
            )
        }
        try WholeCourseFixture.write("#!/bin/bash\n", to: otherFolder.appendingPathComponent("preview.sh"))
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list")
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        RestoreSeam.whenItBegins.value = nil
        FolderRenameRun.quitIsGoingAhead = false
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        fixture.tearDown()
    }

    // MARK: - Quitting

    /// The quit waits for the restore of a removed course, and the course is
    /// back when it goes on. MUST FAIL with the restore left out of what the
    /// quit asks, or out of what it waits for.
    func testAQuitWaitsForARestoreToFinish() async throws {
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let hold: RenameHold = holdTheRestore(at: .unpacking)
        let restoring: Task<Void, Never> = try await begin(.archiveOfARemovedCourse, in: workspace)
        await fulfillment(of: [hold.reached], timeout: 30)

        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the restore")
        let settings: URL = fixture.courseURL.appendingPathComponent("course_config.json")
        let quit: Task<Bool, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            return CourseActivity.activeRestores.isEmpty && FileManager.default.fileExists(atPath: settings.path)
        }
        // Until the quit's wait is registered: a bound on turns, not a time.
        var turns: Int = 0
        while CourseActivity.store.restoreWaiters.isEmpty && turns < 10_000 {
            await Task.yield()
            turns += 1
        }
        XCTAssertEqual(CourseActivity.store.restoreWaiters.count, 1, "the quit is not waiting for the restore")
        hold.open()
        let wasRestored: Bool = await quit.value
        XCTAssertTrue(wasRestored, "the quit went on before the course was back")
        await restoring.value
        XCTAssertFalse(CourseActivity.anyRestoreHoldsAQuit)
    }

    /// While the course as it is is being zipped first, the quit asks about
    /// that copy, as about any copy, and does not wait.
    func testAQuitAsksAboutTheCopyMadeFirstAndDoesNotWaitForIt() {
        let folderPath: String = fixture.rootURL.path
        CourseActivity.beginRestore(folderPath: folderPath, courseCode: "ICS3U")
        XCTAssertTrue(CourseActivity.anyRestoreHoldsAQuit)
        CourseActivity.beginCopy(folderPath: folderPath, courseCode: "ICS3U")
        XCTAssertFalse(CourseActivity.anyRestoreHoldsAQuit)
        XCTAssertEqual(QuitConfirmation.workUnderWay(), "saving a copy of ICS3U")
        CourseActivity.endCopy(folderPath: folderPath, courseCode: "ICS3U")
        XCTAssertTrue(CourseActivity.anyRestoreHoldsAQuit)
        CourseActivity.endRestore(folderPath: folderPath, courseCode: "ICS3U")
        XCTAssertFalse(CourseActivity.anyRestoreHoldsAQuit)
    }

    /// Once a quit has gone ahead no restore begins, and each is grey.
    func testNoRestoreBeginsWhileAQuitGoesAhead() async throws {
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let archive: ArchivedItem = try await anArchive(in: workspace)
        XCTAssertFalse(workspace.restoreFromArchivedWaits(archive))
        XCTAssertFalse(workspace.restoreOfABackupWaits("ICS3U"))
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        _ = AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans()

        XCTAssertTrue(workspace.restoreFromArchivedWaits(archive))
        XCTAssertTrue(workspace.restoreOfABackupWaits("ICS3U"))
        let begun: Task<Void, Never>? = workspace.restore(archive)
        XCTAssertNil(begun)
        await begun?.value
        await workspace.restoreOverWhatIsThere(archive)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before)
    }

    // MARK: - Another working folder opened meanwhile

    /// The course comes back in the folder it was restored in, and the window,
    /// which shows another by then, says and selects nothing.
    func testAWindowOnAnotherFolderSelectsNothing() async throws {
        for door in Door.allCases {
            try await startAgain()
            let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
            let hold: RenameHold = holdTheRestore(at: .unpacking)
            let restoring: Task<Void, Never> = try await begin(door, in: workspace)
            await fulfillment(of: [hold.reached], timeout: 30)
            workspace.chooseWorkspace(at: otherFolder)
            workspace.selection = SidebarSelection.course("MPM2D")
            hold.open()
            await restoring.value

            XCTAssertEqual(workspace.selection, SidebarSelection.course("MPM2D"), "\(door)")
            XCTAssertNil(workspace.backupProblem, "\(door)")
            XCTAssertNil(workspace.restoreProblem, "\(door)")
            XCTAssertTrue(fixture.trailText().contains("restored ICS3U (ICS3U) from"), "\(door): " + fixture.trailText())
        }
    }

    /// A restore that stops says nothing in a window on another folder.
    func testAWindowOnAnotherFolderIsToldOfNoFailure() async throws {
        for door in Door.allCases {
            try await startAgain()
            let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
            // The last moment the zip can be spoiled before it is unpacked.
            let hold: RenameHold = holdTheRestore(at: .unpacking)
            let zip: URL = try await zipToRestore(door, in: workspace)
            let restoring: Task<Void, Never> = try await begin(door, in: workspace)
            await fulfillment(of: [hold.reached], timeout: 30)
            try Data("not a zip".utf8).write(to: zip)
            workspace.chooseWorkspace(at: otherFolder)
            workspace.selection = SidebarSelection.course("MPM2D")
            hold.open()
            await restoring.value

            XCTAssertNil(workspace.backupProblem, "\(door)")
            XCTAssertNil(workspace.restoreProblem, "\(door)")
            XCTAssertEqual(workspace.selection, SidebarSelection.course("MPM2D"), "\(door)")
            XCTAssertFalse(fixture.trailText().contains("restored ICS3U (ICS3U) from"), "\(door)")
        }
    }

    /// The course moved to Archived first is the one of the folder the restore
    /// began in, and the refusals are asked of that folder: a deploy begun
    /// there stops the restore.
    func testTheCopyAndTheRefusalsAreOfTheFolderTheRestoreBeganIn() async throws {
        for door in [Door.backup, Door.archiveOverTheCourse] {
            try await startAgain()
            let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
            let folderPath: String = fixture.rootURL.path
            let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
            _ = try await zipToRestore(door, in: workspace)
            let archivesBefore: Int = try archivesOfTheCourse()
            let hold: RenameHold = holdTheRestore(at: .counting)
            let restoring: Task<Void, Never> = try await begin(door, in: workspace)
            await fulfillment(of: [hold.reached], timeout: 30)
            workspace.chooseWorkspace(at: otherFolder)
            CourseActivity.beginPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
            hold.open()
            await restoring.value
            CourseActivity.endPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)

            XCTAssertEqual(try archivesOfTheCourse(), archivesBefore + 1, "\(door): the course was not archived first")
            XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "\(door): restored under a deploy")
            XCTAssertNil(workspace.backupProblem, "\(door)")
            XCTAssertNil(workspace.restoreProblem, "\(door)")
        }
    }

    // MARK: - Delete Archive

    /// Grey at the archive's page and in the menu bar while the archive is
    /// being read, and live again afterwards.
    func testDeleteArchiveIsGreyWhileItsCourseIsBeingRestored() async throws {
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let archive: ArchivedItem = try await anArchive(in: workspace)
        workspace.selection = SidebarSelection.archived(archive.id)
        let host: TableHost = TableHost(MainWindowView().environment(workspace), size: NSSize(width: 1000, height: 650))
        defer { host.close() }
        let title: String = "restore-under-way-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        XCTAssertEqual(isLive("deleteArchivedButton", in: host, titled: title), true)
        XCTAssertFalse(workspace.deleteArchiveWaits(archive))

        CourseActivity.beginRestore(folderPath: fixture.rootURL.path, courseCode: "ICS3U")
        host.pump(0.4)
        XCTAssertEqual(isLive("deleteArchivedButton", in: host, titled: title), false, "live while the archive is read")
        XCTAssertTrue(workspace.deleteArchiveWaits(archive))
        CourseActivity.endRestore(folderPath: fixture.rootURL.path, courseCode: "ICS3U")
        host.pump(0.4)
        XCTAssertEqual(isLive("deleteArchivedButton", in: host, titled: title), true)
    }

    // MARK: - Course Settings typed meanwhile

    /// What is typed in another course's settings during a restore stays; the
    /// restored course shows the settings that came back, whatever had been
    /// typed in it.
    func testSettingsTypedInAnotherCourseStay() async throws {
        for door in Door.allCases {
            try await startAgain()
            let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
            _ = try await zipToRestore(door, in: workspace)
            let hold: RenameHold = holdTheRestore(at: .unpacking)
            let restoring: Task<Void, Never> = try await begin(door, in: workspace)
            await fulfillment(of: [hold.reached], timeout: 30)
            let other: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("MPM2D", in: workspace))
            other.configuration.courseName = "Typed"
            WholeCourseRestoreDoorTests.course("ICS3U", in: workspace)?.configuration.courseName = "Typed"
            hold.open()
            await restoring.value

            XCTAssertNil(workspace.backupProblem, "\(door)")
            XCTAssertNil(workspace.restoreProblem, "\(door)")
            XCTAssertEqual(
                WholeCourseRestoreDoorTests.course("MPM2D", in: workspace)?.configuration.courseName, "Typed", "\(door)"
            )
            let restored: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace), "\(door)")
            XCTAssertNotEqual(restored.configuration.courseName, "Typed", "\(door): not the settings that came back")
        }
    }

    // MARK: - Refused between its two halves

    /// Refused once the backup is unpacked, on the door the app uses: the
    /// course is unchanged, nothing stays staged, and the next restore goes
    /// ahead. MUST FAIL with the staging folder not put away.
    func testARefusalBetweenTheHalvesLeavesNothingBehind() async throws {
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        let courses: URL = fixture.coursesDirectoryURL
        let archiveBegan: Date = Date()
        let archive: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: courses)
        var stagedWhenAsked: Int = 0
        do {
            _ = try await CourseRestorer.restoreBackupOffTheMainActor(
                item, coursesDirectoryURL: courses, archiveURL: archive, archiveBegan: archiveBegan,
                beforeTheSwap: { (_: URL) throws in
                    stagedWhenAsked = self.fixture.leftInRestoring()
                    throw CourseRestorer.Problem.refused("Not now.")
                }
            )
            XCTFail("the restore went ahead")
        } catch {
            XCTAssertEqual(error.localizedDescription, "Not now.")
        }
        XCTAssertEqual(stagedWhenAsked, 1, "asked once the backup is unpacked")
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before)
        XCTAssertEqual(fixture.leftInRestoring(), 0, "the unpacked backup is left behind")
        XCTAssertEqual(try UndoJournal(folderURL: fixture.rootURL.appendingPathComponent("list")).read().records.count, 0)

        await workspace.restoreBackup(item)
        XCTAssertNil(workspace.backupProblem, workspace.backupProblem ?? "")
        XCTAssertNotEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), before, "the second restore")
    }

    // MARK: - Helpers

    /// A fresh folder for the next door of a test that goes through them all.
    private func startAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    /// Holds the first restore to reach `work`, on its own thread.
    private func holdTheRestore(at work: RestoreSeam.Work) -> RenameHold {
        let hold: RenameHold = RenameHold(reached: XCTestExpectation(description: "the restore reached \(work)"))
        addTeardownBlock {
            hold.open()
        }
        RestoreSeam.whenItBegins.value = { (begun: RestoreSeam.Work) in
            if begun == work {
                hold.arrive()
            }
        }
        return hold
    }

    /// What `begin` restores from, made now when it is an archive.
    private func zipToRestore(_ door: Door, in workspace: WorkspaceModel) async throws -> URL {
        switch door {
        case .backup:
            return fixture.zipURL
        case .archiveOverTheCourse:
            return try await anArchive(in: workspace).fileURL
        case .archiveOfARemovedCourse:
            let archive: ArchivedItem = try await anArchive(in: workspace)
            try FileManager.default.removeItem(at: fixture.courseURL)
            workspace.reloadCourses()
            return archive.fileURL
        }
    }

    /// Begins a restore as the app does, and gives back its task.
    private func begin(_ door: Door, in workspace: WorkspaceModel) async throws -> Task<Void, Never> {
        if door == .backup {
            let item: BackupItem = try WholeCourseRestoreDoorTests.backup(fixture)
            return Task {
                await workspace.restoreBackup(item)
            }
        }
        if workspace.archivedItems.isEmpty {
            _ = try await zipToRestore(door, in: workspace)
        }
        return try XCTUnwrap(workspace.restore(try XCTUnwrap(workspace.archivedItems.first)), "\(door): nothing began")
    }

    private func anArchive(in workspace: WorkspaceModel) async throws -> ArchivedItem {
        let course: Course = try XCTUnwrap(WholeCourseRestoreDoorTests.course("ICS3U", in: workspace))
        _ = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        workspace.reloadCourses()
        return try XCTUnwrap(workspace.archivedItems.first)
    }

    private func archivesOfTheCourse() throws -> Int {
        let folder: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        if !FileManager.default.fileExists(atPath: folder.path) {
            return 0
        }
        var archives: Int = 0
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) where name.hasSuffix(".zip") {
            archives += 1
        }
        return archives
    }

    private func isLive(_ identifier: String, in host: TableHost, titled title: String) -> Bool? {
        // The page names its window after what is selected.
        host.window.title = title
        host.window.subtitle = ""
        guard let control = AccessibilityTree.firstElement(identifiedAs: identifier, inWindowTitled: title) else {
            return nil
        }
        return control.enabled == "1"
    }
}
