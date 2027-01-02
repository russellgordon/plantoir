import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

/// A course whose materials cannot be copied: greyed beforehand, with the
/// reason in place, and the alert when it is found only at the copy (#1257,
/// ruling 384; `contracts/course-management.json` → `backups.materials`).
@MainActor
final class MaterialsHoldTests: XCTestCase {

    // MARK: - Types

    /// What the disk is asked, and what it says, from any thread.
    final class Disk: Sendable {

        // MARK: - Stored properties

        let hold: Mutex<MaterialsHold?> = Mutex(nil)
        let asked: Mutex<Int> = Mutex(0)

        // MARK: - Functions

        func answer() -> MaterialsHold? {
            asked.withLock { count in
                count += 1
            }
            return hold.withLock { value in
                return value
            }
        }

        func says(_ newHold: MaterialsHold?) {
            hold.withLock { value in
                value = newHold
            }
        }
    }

    /// Where each long piece of a restore was done.
    final class WorkSeen: Sendable {

        // MARK: - Stored properties

        private let onTheMainThread: Mutex<[RestoreSeam.Work: Bool]> = Mutex([:])

        // MARK: - Initializer

        init() {
            RestoreSeam.whenItBegins.value = { (work: RestoreSeam.Work) in
                self.onTheMainThread.withLock { found in
                    found[work] = Thread.isMainThread || found[work] == true
                }
            }
        }

        // MARK: - Functions

        func expect(_ works: [RestoreSeam.Work], file: StaticString = #filePath, line: UInt = #line) {
            let found: [RestoreSeam.Work: Bool] = onTheMainThread.withLock { value in
                return value
            }
            for work in works {
                XCTAssertEqual(found[work], false, "\(work) on the window's own thread, or not done", file: file, line: line)
            }
        }
    }

    /// The archive selected in the sidebar.
    @Observable
    @MainActor
    final class SelectedArchive {

        // MARK: - Stored properties

        var item: ArchivedItem

        // MARK: - Initializer

        init(_ item: ArchivedItem) {
            self.item = item
        }
    }

    /// The line where the window has it, as the selection changes.
    struct SelectedArchiveLine: View {

        // MARK: - Stored properties

        let selected: SelectedArchive
        let courseThere: URL
        let look: @Sendable (ArchivedItem, URL) async -> URL?

        // MARK: - Body

        var body: some View {
            ArchivedItemLine(item: selected.item, courseThere: courseThere, usualLine: "the usual line", look: look)
        }
    }

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory

    private var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Computed properties

    private var workingFolder: URL {
        return root.appendingPathComponent("Teaching", isDirectory: true)
    }

    private var coursesURL: URL {
        return workingFolder.appendingPathComponent("courses", isDirectory: true)
    }

    private var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    private var materialsURL: URL {
        return workingFolder.appendingPathComponent("Handouts", isDirectory: true)
    }

    private var quiz: URL {
        return materialsURL.appendingPathComponent("Unit 2 Quiz.pdf")
    }

    // MARK: - Set up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("materials-hold-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = root.appendingPathComponent("list")
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        CourseActivity.reset()
        try writeTheCourse(sections: [1, 2])
        try write("quiz", to: quiz)
        for launcher in ["preview.sh", "deploy.sh"] {
            try write("#!/bin/bash\n", to: workingFolder.appendingPathComponent(launcher))
        }
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The words

    func testEveryWordIsTheContracts() throws {
        let wording: [String: Any] = try self.wording()
        let greyed: [String: Any] = try XCTUnwrap(wording["greyed"] as? [String: Any])
        for hold in [MaterialsHold.driveIsNotConnected, .holdsTheCourses] {
            let button: [String: String] = try XCTUnwrap(greyed["removeButton"] as? [String: String])
            XCTAssertEqual(hold.removeButtonHelp(course: "{CODE}"), button[hold.rawValue])
            let line: [String: String] = try XCTUnwrap(greyed["restoreLine"] as? [String: String])
            XCTAssertEqual(hold.restoreLine(course: "{CODE}"), line[hold.rawValue])
        }
        let notCopied: [String: Any] = try XCTUnwrap(wording["notCopied"] as? [String: Any])
        let titles: [String: String] = try XCTUnwrap(notCopied["titles"] as? [String: String])
        XCTAssertEqual(MaterialsNotCopied.Wording.notRemovedTitle(course: "{CODE}"), titles["removeCourse"])
        XCTAssertEqual(MaterialsNotCopied.Wording.notBackedUpTitle(course: "{CODE}"), titles["backUpNow"])
        XCTAssertEqual(RestoreWholeCourseWording.notRestoredTitle(course: "{CODE}"), titles["restore"])
        XCTAssertEqual(MaterialsNotCopied.Wording.groupNotRemovedTitle(group: "{GROUP}"), titles["removeGroup"])
        let reasons: [(key: String, reason: MaterialsNotCopied)] = [
            ("driveIsNotConnected", .driveIsNotConnected(folder: "/Volumes/Teaching/{FOLDER}")),
            ("fileCouldNotBeRead", .couldNotBeRead(file: "{FILE}", folder: "/Users/teacher/{FOLDER}")),
            ("aFileCouldNotBeRead", .couldNotBeRead(file: nil, folder: "/Users/teacher/{FOLDER}")),
        ]
        for (key, reason) in reasons {
            let alert: StoppedChange = StoppedChange.materialsNotCopied(reason, title: "")
            XCTAssertEqual(alert.paragraphs, notCopied[key] as? [String], key)
            XCTAssertEqual(alert.leaveButton, notCopied["cancelButton"] as? String)
            XCTAssertEqual(alert.tryAgainButton, notCopied["tryAgainButton"] as? String)
        }
        XCTAssertEqual(
            RestoreWholeCourseWording.archiveHoldsOtherMaterials(folder: "{FOLDER}"), wording["archivePage"] as? String
        )
    }

    // MARK: - What is known beforehand

    func testWhatHoldsACourse() throws {
        let cases: [(folder: String, hold: MaterialsHold?)] = [
            ("Handouts", nil),
            ("Gone", nil),
            ("/Volumes/no-drive-1257/Handouts", .driveIsNotConnected),
            (workingFolder.path, .holdsTheCourses),
            (root.path, .holdsTheCourses),
            (coursesURL.path, .holdsTheCourses),
            (courseURL.path + "/Handouts", nil),
        ]
        for (folder, hold) in cases {
            try record(folder)
            XCTAssertEqual(MaterialsInAZip.hold(ofCourseAt: courseURL), hold, folder)
        }
    }

    /// The last answer stands while the disk is asked again, and a question
    /// put meanwhile is asked after it.
    func testALookAsksAgainWhenItWasAskedMeanwhile() async throws {
        let disk: Disk = Disk()
        disk.says(.driveIsNotConnected)
        let looks: MaterialsLooks = MaterialsLooks(holdOnDisk: { _ in return disk.answer() })
        looks.look(atCourse: courseURL)
        XCTAssertNil(looks.hold(ofCourseAt: courseURL), "the answer arrives later")
        try await wait("the answer", until: { return looks.hold(ofCourseAt: courseURL) == .driveIsNotConnected })
        XCTAssertEqual(disk.asked.withLock { count in return count }, 1)
        disk.says(nil)
        looks.look(atCourse: courseURL)
        looks.look(atCourse: courseURL)
        looks.look(atCourse: courseURL)
        XCTAssertEqual(looks.hold(ofCourseAt: courseURL), .driveIsNotConnected, "the last answer stands")
        try await wait("the drive is back", until: { return looks.hold(ofCourseAt: courseURL) == nil })
        XCTAssertEqual(disk.asked.withLock { count in return count }, 3, "once more for all that was asked meanwhile")
    }

    /// Greyed for this course at every door that copies it, and back when
    /// another folder is chosen.
    func testTheCommandsThatCopyTheCourseWait() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let archive: ArchivedItem = try await anArchive(in: workspace)
        workspace.selection = SidebarSelection.course("ICS3U")
        XCTAssertTrue(workspace.mayBeCopiedNow("ICS3U"))
        XCTAssertFalse(workspace.restoreOfABackupWaits("ICS3U"))
        XCTAssertFalse(workspace.restoreFromArchivedWaits(archive))
        XCTAssertEqual(workspace.removeButtonHelp, "Remove the selected course, section, or group")

        let held: [(folder: String, hold: MaterialsHold)] = [
            ("/Volumes/no-drive-1257/Handouts", .driveIsNotConnected), (workingFolder.path, .holdsTheCourses),
        ]
        for (folder, hold) in held {
            try record(folder)
            workspace.reloadCourses()
            try await wait("the look finds it", until: { return workspace.materialsHold(ofCourse: "ICS3U") == hold })
            XCTAssertFalse(workspace.mayBeCopiedNow("ICS3U"))
            XCTAssertFalse(workspace.copyOrRemovalWaits("ICS3U"), "what makes no copy of the course goes on")
            XCTAssertTrue(workspace.restoreOfABackupWaits("ICS3U"))
            XCTAssertTrue(workspace.restoreFromArchivedWaits(archive))
            XCTAssertEqual(workspace.materialsHold(onRestoring: archive), hold)
            XCTAssertFalse(workspace.restoreOfABackupWaits("ICS4U"), "a course that is not there is not archived first")
            XCTAssertEqual(workspace.removeButtonHelp, hold.removeButtonHelp(course: "ICS3U"))
            var situation: SubjectMenuRules.Situation = SubjectMenuRules.Situation()
            workspace.putTheHolds(of: "ICS3U", into: &situation)
            XCTAssertTrue(situation.materialsHeld)
        }
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        XCTAssertEqual(
            workspace.removeButtonHelp, "Remove the selected course, section, or group", "a section of two is archived alone"
        )
        try record("Handouts")
        workspace.lookAtTheMaterials()
        try await wait("they come back", until: { return workspace.mayBeCopiedNow("ICS3U") })
        XCTAssertFalse(workspace.restoreOfABackupWaits("ICS3U"))
        XCTAssertFalse(workspace.restoreFromArchivedWaits(archive))
    }

    /// An archive of a course that is gone archives nothing first.
    func testAnArchiveOfACourseThatIsGoneIsNotHeld() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let archive: ArchivedItem = try await anArchive(in: workspace)
        try record("/Volumes/no-drive-1257/Handouts")
        try FileManager.default.removeItem(at: courseURL)
        workspace.reloadCourses()
        XCTAssertNil(workspace.materialsHold(onRestoring: archive))
        XCTAssertFalse(workspace.restoreFromArchivedWaits(archive))
    }

    /// An archive of a course kept for reference comes back beside the course
    /// of its code, which is then not archived.
    func testAnArchiveKeptForReferenceIsNotHeld() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let settings: URL = courseURL.appendingPathComponent("course_config.json")
        let live: Data = try Data(contentsOf: settings)
        try write("{\"course_code\": \"ICS3U\", \"section_numbers\": [1], \"kept_for_reference\": true}", to: settings)
        let archive: ArchivedItem = try await anArchive(in: workspace)
        try live.write(to: settings)
        try record("/Volumes/no-drive-1257/Handouts")
        workspace.reloadCourses()
        try await wait("the course is held", until: { return workspace.materialsHold(ofCourse: "ICS3U") != nil })
        try await wait("the archive is known", until: { return workspace.materialsHold(onRestoring: archive) == nil })
        XCTAssertFalse(workspace.restoreFromArchivedWaits(archive))
    }

    // MARK: - Found only at the copy

    /// Back Up Now: the file is named, and Try Again backs up once it opens.
    func testBackUpNowSaysWhichFileAndTriesAgain() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        try close(quiz)
        await workspace.backUp(try course(in: workspace))
        try expectStopped(workspace, title: "backUpNow")
        XCTAssertNil(workspace.backupProblem)
        XCTAssertEqual(workspace.backupItems.count, 0)
        try open(quiz)
        workspace.tryTheStoppedCommandAgain()
        try await wait("the backup is made", until: { return workspace.backupItems.count == 1 })
        XCTAssertNil(workspace.commandStoppedByTheFolder)
    }

    /// Remove Course, by the sidebar's door.
    func testRemoveCourseSaysWhichFileAndTriesAgain() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        try close(quiz)
        var shown: Int = 0
        let result: ScheduledDeployCleanup.RemovalResult? = await workspace.remove(
            CourseRemoval(courseCode: "ICS3U", sectionNumber: nil), openVaultPaths: [], runner: FakeLaunchControl(),
            showAgain: { (again: ScheduledDeployCleanup.RemovalResult?) in
                shown += again?.didRemove == true ? 1 : 0
            }
        )
        XCTAssertEqual(result?.didRemove, false)
        XCTAssertNil(result?.problem)
        try expectStopped(workspace, title: "removeCourse")
        try open(quiz)
        workspace.tryTheStoppedCommandAgain()
        try await wait("the course is removed", until: { return shown == 1 })
        XCTAssertEqual(workspace.courses.count, 0)
        XCTAssertEqual(workspace.archivedItems.count, 1)
    }

    /// Both restores, which archive the course that is there first.
    func testARestoreSaysWhichFileAndTriesAgain() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        await workspace.backUp(try course(in: workspace))
        let backup: BackupItem = try XCTUnwrap(workspace.backupItems.first)
        let archive: ArchivedItem = try await anArchive(in: workspace)
        try close(quiz)

        await workspace.restoreBackup(backup)
        try expectStopped(workspace, title: "restore")
        XCTAssertNil(workspace.backupProblem)
        XCTAssertEqual(workspace.archivedItems.count, 1)
        workspace.leaveTheCommandTheFolderStopped()

        workspace.restore(archive)
        try await wait("the restore stops", until: { return workspace.commandStoppedByTheFolder != nil })
        try expectStopped(workspace, title: "restore")
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.archivedItems.count, 1)
        workspace.leaveTheCommandTheFolderStopped()

        let ofOneSection: URL = try await CourseArchiver.backUpCourse(
            try course(in: workspace), coursesDirectoryURL: coursesURL, for: .menu(sectionNumber: 1, inMenu: .section)
        )
        await workspace.restoreOneSection(
            1, from: try XCTUnwrap(BackupItem.from(fileURL: ofOneSection, courseCode: "ICS3U"))
        )
        try expectStopped(workspace, title: "restore")
        XCTAssertNil(workspace.backupProblem)
        workspace.leaveTheCommandTheFolderStopped()

        await workspace.restoreBackup(backup)
        try open(quiz)
        workspace.tryTheStoppedCommandAgain()
        try await wait("the course is archived first, and restored", until: {
            return workspace.archivedItems.count == 2 && !workspace.restoreOfABackupWaits("ICS3U")
        })
        XCTAssertNil(workspace.commandStoppedByTheFolder)
    }

    /// The drive goes between the click and the copy.
    func testADriveThatGoesIsSaidAndGreys() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        // None has been made with these looks before the stop.
        workspace.materialsLooks = MaterialsLooks()
        try record("/Volumes/no-drive-1257/Handouts")
        await workspace.backUp(try course(in: workspace))
        let said: StoppedChange = try XCTUnwrap(workspace.commandStoppedByTheFolder)
        XCTAssertEqual(said.title, "ICS3U was not backed up.")
        XCTAssertEqual(
            said.paragraphs,
            MaterialsNotCopied.driveIsNotConnected(folder: "/Volumes/no-drive-1257/Handouts").paragraphs
        )
        try await wait("the command greys", until: { return !workspace.mayBeCopiedNow("ICS3U") })
    }

    /// A folder found only then to hold the courses greys the command, and
    /// its reason shows in place: no alert.
    func testAFolderThatHoldsTheCoursesGreysAndSaysNothing() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        workspace.materialsLooks = MaterialsLooks()
        try record(workingFolder.path)
        await workspace.backUp(try course(in: workspace))
        XCTAssertNil(workspace.commandStoppedByTheFolder)
        XCTAssertNil(workspace.backupProblem)
        XCTAssertEqual(workspace.backupItems.count, 0)
        try await wait("the command greys", until: {
            return workspace.materialsHold(ofCourse: "ICS3U") == .holdsTheCourses
        })
    }

    // MARK: - In the window

    /// The − button is greyed and says why under the pointer, and the pages
    /// of a backup and an archive say it under a greyed Restore.
    func testTheWindowGreysAndSaysWhy() async throws {
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "no window")
        workspace.chooseWorkspace(at: workingFolder)
        await workspace.backUp(try course(in: workspace))
        let archive: ArchivedItem = try await anArchive(in: workspace)
        let backup: BackupItem = try XCTUnwrap(workspace.backupItems.first)
        defer { workspace.selection = nil }
        let pages: [(selection: SidebarSelection, button: String)] = [
            (SidebarSelection.course("ICS3U"), "removeSelectedButton"),
            (SidebarSelection.archived(archive.id), "restoreArchivedButton"),
            (SidebarSelection.backup(backup.id), "restoreBackupButton"),
        ]
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
        for (selection, button) in pages {
            workspace.selection = selection
            try await wait("\(button) is live", until: { return AccessibilityInspector.isEnabled(identifier: button) })
        }
        // Recorded by an assistant: seen when a window comes to the front. The
        // page of the backup is showing, which has no Materials row to look.
        try record("/Volumes/no-drive-1257/Handouts")
        NotificationCenter.default.post(
            name: NSWindow.didBecomeKeyNotification, object: try XCTUnwrap(workspace.window)
        )
        let hold: MaterialsHold = .driveIsNotConnected
        for (selection, button) in pages.reversed() {
            workspace.selection = selection
            try await wait("\(button) says why", until: {
                if button == "removeSelectedButton" {
                    return element(button)?.help == hold.removeButtonHelp(course: "ICS3U")
                }
                // Both pages have the same line, so its own button is there too.
                return element(button) != nil && theWindowsSay(hold.restoreLine(course: "ICS3U"))
            })
            XCTAssertFalse(AccessibilityInspector.isEnabled(identifier: button), button)
        }
    }

    /// The only section: removing it removes the course, so it waits too.
    func testTheOnlySectionIsHeldAsItsCourseIs() async throws {
        try writeTheCourse(sections: [1])
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first, "no window")
        workspace.chooseWorkspace(at: workingFolder)
        defer { workspace.selection = nil }
        workspace.expandedCourseCodes.insert("ICS3U")
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(workspace.window)
        try await wait("the button is live", until: {
            return AccessibilityInspector.isEnabled(identifier: "removeSelectedButton")
        })
        try record("/Volumes/no-drive-1257/Handouts")
        workspace.lookAtTheMaterials()
        let words: String = MaterialsHold.driveIsNotConnected.removeButtonHelp(course: "ICS3U")
        try await wait("the button says why", until: { return element("removeSelectedButton")?.help == words })
        XCTAssertFalse(AccessibilityInspector.isEnabled(identifier: "removeSelectedButton"))
    }

    /// The page of an archive that holds materials not in the folder there:
    /// how to get them, until the folder is renamed.
    func testAnArchivesPageSaysHowToGetItsMaterials() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let archive: ArchivedItem = try await anArchive(in: workspace)
        try write("another", to: quiz)
        let host: TableHost = TableHost(
            ArchivedItemLine(item: archive, courseThere: courseURL, usualLine: "the usual line"),
            size: NSSize(width: 600, height: 300)
        )
        defer { host.close() }
        host.window.title = "materials-\(UUID().uuidString)"
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let line: String = RestoreWholeCourseWording.archiveHoldsOtherMaterials(folder: "Handouts")
        try await wait("the line", until: { return shows(line, in: host) })
        try FileManager.default.moveItem(at: materialsURL, to: workingFolder.appendingPathComponent("Older"))
        NotificationCenter.default.post(name: NSWindow.didBecomeKeyNotification, object: host.window)
        try await wait("the usual line again", until: { return shows("the usual line", in: host) })
    }

    /// An archive selected after another has its own usual line at once, and
    /// not the line of the one before it while it is still being looked at.
    func testAnArchivesPageNeverShowsTheLineOfTheOneBefore() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let first: ArchivedItem = try await anArchive(in: workspace)
        let second: ArchivedItem = ArchivedItem(
            courseCode: first.courseCode, sectionNumber: nil, archivedAt: first.archivedAt,
            fileURL: first.fileURL.deletingLastPathComponent().appendingPathComponent("another.zip")
        )
        let selected: SelectedArchive = SelectedArchive(first)
        let folder: URL = materialsURL
        let firstURL: URL = first.fileURL
        let secondsDisk: Disk = Disk()
        let never: AsyncStream<Void> = AsyncStream { _ in }
        let host: TableHost = TableHost(
            SelectedArchiveLine(selected: selected, courseThere: courseURL, look: { item, _ in
                if await item.fileURL == firstURL {
                    return folder
                }
                _ = secondsDisk.answer()
                // Ends only when the view goes.
                for await _ in never {}
                return nil
            }),
            size: NSSize(width: 600, height: 300)
        )
        defer { host.close() }
        host.window.title = "materials-\(UUID().uuidString)"
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let line: String = RestoreWholeCourseWording.archiveHoldsOtherMaterials(folder: "Handouts")
        try await wait("the line", until: { return shows(line, in: host) })
        selected.item = second
        try await wait("the second is looked at", until: {
            host.pump()
            return secondsDisk.asked.withLock { count in
                return count > 0
            }
        })
        XCTAssertFalse(shows(line, in: host), "the line of the archive before")
        XCTAssertTrue(shows("the usual line", in: host))
    }

    /// An archive is unpacked once: its zip moved away, the folder is still
    /// compared with what it holds, as often as the folder changes.
    func testAnArchiveIsUnpackedOnce() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let archive: ArchivedItem = try await anArchive(in: workspace)
        let archived: ArchivedMaterials = ArchivedMaterials()
        let asItWas: URL? = await archived.folderKept(byRestoring: archive, over: courseURL)
        XCTAssertNil(asItWas, "the folder holds all of it")
        try FileManager.default.moveItem(at: archive.fileURL, to: root.appendingPathComponent("away.zip"))
        // As long as the one archived, so that only what is in it differs.
        try write("quit", to: quiz)
        let changed: URL? = await archived.folderKept(byRestoring: archive, over: courseURL)
        XCTAssertEqual(changed?.path, materialsURL.path, "a changed file")
        try write("quiz", to: quiz)
        let changedBack: URL? = await archived.folderKept(byRestoring: archive, over: courseURL)
        XCTAssertNil(changedBack, "the same again")
        try FileManager.default.removeItem(at: quiz)
        let deleted: URL? = await archived.folderKept(byRestoring: archive, over: courseURL)
        XCTAssertEqual(deleted?.path, materialsURL.path, "a deleted file")
    }

    // MARK: - The window goes on

    /// Restoring a course that was removed: nothing long is done on the
    /// thread the window needs.
    func testBringingACourseBackDoesNotStopTheWindow() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        _ = try await CourseArchiver.archiveAndRemoveCourse(try course(in: workspace), coursesDirectoryURL: coursesURL)
        workspace.reloadCourses()
        let archive: ArchivedItem = try XCTUnwrap(workspace.archivedItems.first)
        let seen: WorkSeen = WorkSeen()
        defer { RestoreSeam.whenItBegins.value = nil }
        let task: Task<Void, Never>? = workspace.restore(archive)
        XCTAssertTrue(workspace.isBeingRestored("ICS3U"), "a second press finds it held")
        XCTAssertNil(workspace.restore(archive), "a second press begins nothing")
        await task?.value
        XCTAssertFalse(workspace.isBeingRestored("ICS3U"))
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertEqual(workspace.courses.count, 1)
        seen.expect([.unpacking, .comparing])
    }

    /// The same when the course is there and is archived first.
    func testRestoringOverACourseDoesNotStopTheWindow() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        let archive: ArchivedItem = try await anArchive(in: workspace)
        let seen: WorkSeen = WorkSeen()
        defer { RestoreSeam.whenItBegins.value = nil }
        await workspace.restore(archive)?.value
        XCTAssertNil(workspace.restoreProblem)
        XCTAssertFalse(FileManager.default.fileExists(atPath: archive.fileURL.path), "restored")
        seen.expect([.counting, .unpacking, .comparing])
    }

    /// The same from Backups.
    func testRestoringABackupDoesNotStopTheWindow() async throws {
        let workspace: WorkspaceModel = openWorkspace()
        await workspace.backUp(try course(in: workspace))
        let backup: BackupItem = try XCTUnwrap(workspace.backupItems.first)
        let seen: WorkSeen = WorkSeen()
        defer { RestoreSeam.whenItBegins.value = nil }
        await workspace.restoreBackup(backup)
        XCTAssertNil(workspace.backupProblem)
        XCTAssertEqual(workspace.archivedItems.count, 1, "restored")
        seen.expect([.counting, .unpacking, .comparing])
    }

    // MARK: - Helpers

    private func wording() throws -> [String: Any] {
        let repositoryRoot: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
        let data: Data = try Data(contentsOf: repositoryRoot.appendingPathComponent("contracts/course-management.json"))
        let contract: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        let backups: [String: Any] = try XCTUnwrap(contract["backups"] as? [String: Any])
        let materials: [String: Any] = try XCTUnwrap(backups["materials"] as? [String: Any])
        return try XCTUnwrap(materials["wording"] as? [String: Any])
    }

    /// The window's alert names the file, under the title for this command.
    private func expectStopped(_ workspace: WorkspaceModel, title: String) throws {
        let notCopied: [String: Any] = try XCTUnwrap(try wording()["notCopied"] as? [String: Any])
        let titles: [String: String] = try XCTUnwrap(notCopied["titles"] as? [String: String])
        let said: StoppedChange = try XCTUnwrap(workspace.commandStoppedByTheFolder, "nothing is said")
        XCTAssertEqual(said.title, titles[title]?.replacingOccurrences(of: "{CODE}", with: "ICS3U"))
        XCTAssertEqual(said.paragraphs, [
            "Plantoir could not read “Unit 2 Quiz.pdf” in its materials folder, “Handouts”.",
            "Check that the file opens, then choose Try Again.",
        ])
    }

    private func openWorkspace() -> WorkspaceModel {
        return UndoReferenceShelfStepTests.loadedWorkspace(at: workingFolder)
    }

    private func course(in workspace: WorkspaceModel) throws -> Course {
        return try XCTUnwrap(workspace.courses.first)
    }

    /// An archive of the course, which stays where it is.
    private func anArchive(in workspace: WorkspaceModel) async throws -> ArchivedItem {
        _ = try await CourseArchiver.archiveCourse(try course(in: workspace), coursesDirectoryURL: coursesURL)
        workspace.reloadCourses()
        return try XCTUnwrap(workspace.archivedItems.first)
    }

    private func writeTheCourse(sections: [Int]) throws {
        try write(
            "{\"course_code\": \"ICS3U\", \"course_name\": \"Computer Science\", \"section_numbers\": \(sections), "
                + "\"num_sections\": \(sections.count)}",
            to: courseURL.appendingPathComponent("course_config.json")
        )
        for section in sections {
            try write("class", to: courseURL.appendingPathComponent("section\(section)/index.md"))
        }
        try record("Handouts")
    }

    private func record(_ folder: String) throws {
        try write("{\"folder\": \"\(folder)\"}", to: MaterialsFolder.fileURL(courseDirectory: courseURL))
    }

    private func write(_ text: String, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    private func close(_ file: URL) throws {
        try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: file.path)
    }

    private func open(_ file: URL) throws {
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: file.path)
    }

    private func element(_ identifier: String) -> AccessibilityTree.Element? {
        let application: AXUIElement = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
        for window in AccessibilityTree.elementList(of: application, attribute: kAXWindowsAttribute) {
            if let found = AccessibilityTree.firstElement(identifiedAs: identifier, under: window, parentRole: "", depth: 0) {
                return found
            }
        }
        return nil
    }

    /// The windows alone: the menu bar, with the system's own menus, is long.
    private func theWindowsSay(_ words: String) -> Bool {
        let application: AXUIElement = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
        var found: [AccessibilityTree.Element] = []
        for window in AccessibilityTree.elementList(of: application, attribute: kAXWindowsAttribute) {
            AccessibilityTree.collect(window, parentRole: "", into: &found, depth: 0)
        }
        for element in found {
            if element.value == words || element.names.contains(words) {
                return true
            }
        }
        return false
    }

    private func shows(_ words: String, in host: TableHost) -> Bool {
        host.pump()
        return says(words, in: AccessibilityTree(ofWindowTitled: host.window.title))
    }

    private func says(_ words: String, in tree: AccessibilityTree) -> Bool {
        for element in tree.elements {
            if element.value == words || element.names.contains(words) {
                return true
            }
        }
        return false
    }

    /// Ends as soon as it is so.
    private func wait(_ what: String, until isSo: () -> Bool) async throws {
        let end: Date = Date(timeIntervalSinceNow: 15)
        while !isSo() {
            if Date() > end {
                XCTFail("never: " + what)
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
    }
}
