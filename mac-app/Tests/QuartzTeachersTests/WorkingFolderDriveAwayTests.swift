import AppKit
import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

/// From the moment Plantoir sees that the working folder's drive is gone until
/// it is back, every command that needs the folder is greyed, and the ones
/// that do not are not (#1068, ruling 225.5; `contracts/shared-rules.json` →
/// `subjectMenus.whileTheFolderIsAway`). The rule itself is replayed by
/// `SubjectMenuRulesTests`; this class judges the fact it is handed, and the
/// buttons and the band that read it.
@MainActor
final class WorkingFolderDriveAwayTests: XCTestCase {

    // MARK: - Types

    /// Which drives are connected, as a test says, and how often it was asked.
    final class Drives: Sendable {

        // MARK: - Stored properties

        private let away: Mutex<Set<String>> = Mutex([])
        private let askedOnTheMainThread: Mutex<Bool> = Mutex(false)
        private let held: Mutex<Bool> = Mutex(false)

        // MARK: - Computed properties

        var wasAskedOnTheMainThread: Bool {
            return askedOnTheMainThread.withLock { wasAsked in
                return wasAsked
            }
        }

        // MARK: - Functions

        func set(_ path: String, away isAway: Bool) {
            away.withLock { paths in
                if isAway {
                    paths.insert(path)
                } else {
                    paths.remove(path)
                }
            }
        }

        func hold(_ isHeld: Bool) {
            held.withLock { value in
                value = isHeld
            }
        }

        /// Blocks its own thread while held, as a drive that has stopped
        /// answering does. The limit is only so that a wrong build fails.
        func isConnected(_ path: String) -> Bool {
            if Thread.isMainThread {
                askedOnTheMainThread.withLock { wasAsked in
                    wasAsked = true
                }
            }
            let isAway: Bool = away.withLock { paths in
                return paths.contains(path)
            }
            let limit: Date = Date(timeIntervalSinceNow: 5)
            while Date() < limit {
                let isHeld: Bool = held.withLock { value in
                    return value
                }
                if !isHeld {
                    break
                }
                Thread.sleep(forTimeInterval: 0.01)
            }
            return !isAway
        }
    }

    /// What a window does as its folder's drive goes and comes back.
    struct FollowsTheDrive: View {

        // MARK: - Stored properties

        let workspace: WorkspaceModel

        // MARK: - Body

        var body: some View {
            Text("window").onChange(of: workspace.folderIsAway) {
                workspace.theFoldersDriveWentOrCameBack()
            }
        }
    }

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "folder-drive-away-trail")
        CourseActivity.reset()
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        SectionProblems.shared.reset()
        CourseActivity.reset()
    }

    /// Lets what was asked arrive until `condition` holds.
    private func runUntil(_ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    /// A window's model on a working folder, its section selected, and the
    /// drives it asks.
    private func aWorkspace(on root: URL, asking drives: Drives) -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.driveLooks = DeployFolderLooks(folderIsUsable: { path in
            return drives.isConnected(path)
        })
        workspace.workspaceURL = root
        workspace.reloadCourses(keepingUnsavedEdits: true)
        workspace.selection = SidebarSelection.section("ICS3U", 1)
        return workspace
    }

    /// The window on screen, opened on a folder of this test's own, so that no
    /// other class need have opened one. The drives are handed in first: the
    /// window reads them as the folder is set.
    private func theWindowOnAFolder(asking drives: Drives) throws -> WorkspaceModel {
        let workspace: WorkspaceModel = try XCTUnwrap(
            WorkspaceModel.windowModels.first, "No window model registered; the interface is not on screen"
        )
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let ownLooks: DeployFolderLooks = workspace.driveLooks
        addTeardownBlock { @MainActor in
            workspace.driveLooks = ownLooks
        }
        workspace.driveLooks = DeployFolderLooks(folderIsUsable: { path in
            return drives.isConnected(path)
        })
        workspace.chooseWorkspace(at: made.root)
        removeWhenTestEndsAfterTheWindowLetsGo(made.root)
        return workspace
    }

    private func situation(of workspace: WorkspaceModel) -> SubjectMenuRules.Situation {
        return MenuSituation.assemble(workspace: workspace, sidebar: nil, site: nil, previewController: nil)
    }

    // MARK: - The question the drive is asked

    /// A drive that is not there, and nothing else: a folder merely moved,
    /// renamed or deleted keeps its commands, whose press says why.
    func testOnlyAMissingDriveCountsAsAway() throws {
        let looks: DeployFolderLooks = DeployFolderLooks.workingFolderDrives
        let onAMissingDrive: String = "/Volumes/No Such Drive \(UUID().uuidString)/Teaching"
        let gone: String = FileManager.default.temporaryDirectory
            .appendingPathComponent("no-such-folder-\(UUID().uuidString)").path
        looks.look(atFolder: onAMissingDrive)
        looks.look(atFolder: gone)
        XCTAssertFalse(looks.driveIsAway(ofFolder: onAMissingDrive), "nothing is said before the first answer")
        XCTAssertTrue(runUntil { looks.usableFolders[onAMissingDrive] != nil && looks.usableFolders[gone] != nil })
        XCTAssertTrue(looks.driveIsAway(ofFolder: onAMissingDrive))
        XCTAssertFalse(looks.driveIsAway(ofFolder: gone), "a folder that has moved is not a drive that is gone")
    }

    // MARK: - The menus

    /// Grey once the drive is seen to have gone, live by itself once it is
    /// back, at each of the events a window hears; never asked on the window's
    /// own thread.
    func testTheMenusFollowTheDriveAtEachEvent() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = aWorkspace(on: made.root, asking: drives)
        let host: TableHost = TableHost(Text("window").modifier(LooksAgainAtDeployFolders {
            workspace.lookAtTheFoldersDrive()
        }))
        defer {
            host.close()
        }
        let workspaceCentre: NotificationCenter = NSWorkspace.shared.notificationCenter
        // The system's own listeners need the window that became key.
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 100, height: 100), styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        let events: [(NotificationCenter, Notification.Name, NSWindow?)] = [
            (NotificationCenter.default, NSWindow.didBecomeKeyNotification, window),
            (workspaceCentre, NSWorkspace.didMountNotification, nil),
            (workspaceCentre, NSWorkspace.didUnmountNotification, nil),
        ]
        XCTAssertTrue(SubjectMenuRules.enabledItems(situation(of: workspace)).contains(.newCourse))
        for (centre, name, sender) in events {
            drives.set(made.root.path, away: true)
            centre.post(name: name, object: sender)
            XCTAssertTrue(runUntil { workspace.folderIsAway }, "gone, after \(name.rawValue)")
            XCTAssertEqual(
                SubjectMenuRules.enabledItems(situation(of: workspace)), [.openWorkingFolder, .openRecent], name.rawValue
            )

            drives.set(made.root.path, away: false)
            centre.post(name: name, object: sender)
            XCTAssertTrue(runUntil { !workspace.folderIsAway }, "back, after \(name.rawValue)")
            XCTAssertTrue(SubjectMenuRules.enabledItems(situation(of: workspace)).contains(.newCourse), name.rawValue)
        }
        XCTAssertFalse(drives.wasAskedOnTheMainThread, "a drive that has stopped answering would hold the window")
    }

    /// The window opened another folder while the first one's drive was not
    /// answering: the late answer is about a folder it no longer has.
    func testALateAnswerForAnotherFolderIsNotUsed() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = aWorkspace(on: made.root, asking: drives)
        drives.hold(true)
        defer {
            drives.hold(false)
        }
        let first: String = "/Volumes/School/Teaching"
        drives.set(first, away: true)
        workspace.workspaceURL = URL(fileURLWithPath: first)
        workspace.lookAtTheFoldersDrive()
        workspace.workspaceURL = made.root
        drives.hold(false)
        XCTAssertTrue(runUntil { workspace.driveLooks.driveIsAway(ofFolder: first) }, "the late answer arrives")
        XCTAssertFalse(workspace.folderIsAway)
    }

    /// A menu drawn before the drive went is asked again at the press.
    func testAPressIsAskedAgain() throws {
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = try theWindowOnAFolder(asking: drives)
        let window: NSWindow = try XCTUnwrap(workspace.window, "the interface is not on screen")
        let folder: URL = try XCTUnwrap(workspace.workspaceURL)
        XCTAssertNil(MenuRoute.interceptForTests)
        var ran: [SubjectMenuRules.Item] = []
        let pressed: [SubjectMenuRules.Item] = [.newCourse, .deploy, .openWorkingFolder, .openRecent]
        drives.set(folder.path, away: true)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { workspace.folderIsAway })
        for item in pressed {
            MenuRoute.run(item, in: window) {
                ran.append(item)
            }
        }
        XCTAssertEqual(ran, [.openWorkingFolder, .openRecent])

        drives.set(folder.path, away: false)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { !workspace.folderIsAway })
        ran = []
        for item in pressed {
            MenuRoute.run(item, in: window) {
                ran.append(item)
            }
        }
        XCTAssertEqual(ran, pressed, "the drive is back")
    }

    // MARK: - The buttons and the band

    /// What the sidebar, the panes, All Backups and the band ask.
    func testWhatWaitsForAChangeWaitsForTheDriveToo() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = aWorkspace(on: made.root, asking: drives)
        func check(_ what: String, waits: Bool) {
            XCTAssertEqual(workspace.copyOrRemovalWaits("ICS3U"), waits, what)
            XCTAssertEqual(workspace.restoreOfABackupWaits("ICS3U"), waits, what)
            XCTAssertEqual(workspace.restoreFromArchivedWaits("ICS3U"), waits, what)
            XCTAssertEqual(workspace.startOfYearGroupWaits("ICS3U"), waits, what)
            XCTAssertEqual(workspace.sectionFunctionsWait("ICS3U", section: 1), waits, what)
            XCTAssertEqual(workspace.referenceGroupsMayChange, !waits, what)
        }
        check("connected", waits: false)
        drives.set(made.root.path, away: true)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { workspace.folderIsAway })
        check("away", waits: true)
        drives.set(made.root.path, away: false)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { !workspace.folderIsAway })
        check("back", waits: false)
    }

    /// The hidden pages' line stays while the course's folder is not there to
    /// be read, whether or not the drive has been looked at, and is read again
    /// once it is.
    func testTheHiddenPagesLineStaysWhileTheFolderIsGone() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let offer: URL = LinksChecklistOffer.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: offer.deletingLastPathComponent(), withIntermediateDirectories: true)
        let pages: [[String: Any]] = [[
            "place": "Concepts/Loops", "title": "Loops", "group": "notReachedByAClass", "ticked": true,
            "why": "noClassToDateFrom", "linkedFrom": ["Concepts/Lists"],
        ]]
        let written: [String: Any] = ["version": 1, "course": "ICS3U", "section": 1, "buildId": "b1", "pages": pages]
        try JSONSerialization.data(withJSONObject: written).write(to: offer, options: .atomic)
        func count() -> Int {
            return SectionProblems.shared.hiddenPagesCount(folder: made.root, courseCode: "ICS3U", sectionNumber: 1)
        }
        SectionProblems.shared.reloadTheHiddenPages(folder: made.root, course: made.course, sectionNumber: 1)
        XCTAssertEqual(count(), 1)

        let elsewhere: URL = made.root.deletingLastPathComponent()
            .appendingPathComponent("unplugged-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.moveItem(at: made.root, to: elsewhere)
        SectionProblems.shared.reloadTheHiddenPages(folder: made.root, course: made.course, sectionNumber: 1)
        XCTAssertEqual(count(), 1, "a folder that cannot be read says nothing about the line")

        try FileManager.default.moveItem(at: elsewhere, to: made.root)
        try FileManager.default.removeItem(at: offer)
        SectionProblems.shared.reloadTheHiddenPages(folder: made.root, course: made.course, sectionNumber: 1)
        XCTAssertEqual(count(), 0, "read again once the folder is back")
    }

    /// New Course… or Copy a Page… cancelled while the drive is away reads
    /// the folder again: the list stays, and is read once the drive is back.
    func testTheListStaysWhileTheDriveIsAwayAndIsReadOnceItIsBack() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = aWorkspace(on: made.root, asking: drives)
        let host: TableHost = TableHost(FollowsTheDrive(workspace: workspace))
        defer {
            host.close()
        }
        XCTAssertEqual(codes(of: workspace), ["ICS3U"])
        let courses: URL = made.root.appendingPathComponent("courses", isDirectory: true)
        let elsewhere: URL = made.root.deletingLastPathComponent()
            .appendingPathComponent("unplugged-\(UUID().uuidString)", isDirectory: true)

        drives.set(made.root.path, away: true)
        try FileManager.default.moveItem(at: made.root, to: elsewhere)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { workspace.folderIsAway })
        workspace.reloadCourses()
        XCTAssertEqual(codes(of: workspace), ["ICS3U"], "every course vanished with the drive")
        XCTAssertFalse(workspace.workspaceIsUnrecognized)
        XCTAssertFalse(workspace.workspaceCanBeInitialized)

        try FileManager.default.moveItem(at: elsewhere, to: made.root)
        try FileManager.default.copyItem(
            at: courses.appendingPathComponent("ICS3U"), to: courses.appendingPathComponent("ICS4U")
        )
        drives.set(made.root.path, away: false)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { codes(of: workspace).count == 2 }, "the reading owed was not made")
    }

    /// Read before the drive was found gone, the folder shows no courses:
    /// they come back by themselves with the drive.
    func testAListLostBeforeTheLookComesBackWithTheDrive() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = aWorkspace(on: made.root, asking: drives)
        let host: TableHost = TableHost(FollowsTheDrive(workspace: workspace))
        defer {
            host.close()
        }
        let elsewhere: URL = made.root.deletingLastPathComponent()
            .appendingPathComponent("unplugged-\(UUID().uuidString)", isDirectory: true)
        drives.set(made.root.path, away: true)
        try FileManager.default.moveItem(at: made.root, to: elsewhere)
        workspace.reloadCourses()
        XCTAssertEqual(codes(of: workspace), [])
        XCTAssertTrue(runUntil { workspace.folderIsAway }, "a reading that found no folder looks at its drive")

        try FileManager.default.moveItem(at: elsewhere, to: made.root)
        drives.set(made.root.path, away: false)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { codes(of: workspace) == ["ICS3U"] }, "the courses did not come back with the drive")
    }

    private func codes(of workspace: WorkspaceModel) -> [String] {
        var codes: [String] = []
        for course in workspace.courses {
            codes.append(course.code)
        }
        return codes
    }

    /// Edit ▸ Undo and Redo are judged again both ways.
    func testUndoIsJudgedAgainWhenTheDriveGoesAndIsBack() throws {
        XCTAssertTrue(UndoMenuState.refreshPoints.contains(UndoMenuReading.folderDriveChanged))
        let drives: Drives = Drives()
        let workspace: WorkspaceModel = try theWindowOnAFolder(asking: drives)
        let folder: URL = try XCTUnwrap(workspace.workspaceURL)
        let judged: Mutex<Int> = Mutex(0)
        let listener: any NSObjectProtocol = NotificationCenter.default.addObserver(
            forName: UndoMenuReading.folderDriveChanged, object: nil, queue: nil
        ) { _ in
            judged.withLock { count in
                count += 1
            }
        }
        defer {
            NotificationCenter.default.removeObserver(listener)
        }
        func times() -> Int {
            return judged.withLock { count in
                return count
            }
        }
        drives.set(folder.path, away: true)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { times() == 1 }, "not judged again when the drive went")
        drives.set(folder.path, away: false)
        workspace.lookAtTheFoldersDrive()
        XCTAssertTrue(runUntil { times() == 2 }, "not judged again when the drive was back")
    }

    /// Read from the source, since no control can be clicked in a window that
    /// is never on screen: each button and row menu asks the one fact.
    func testEachButtonAsksWhetherTheDriveIsThere() throws {
        let tests: SectionProblemsTests = SectionProblemsTests()
        let expected: [(String, String, Int)] = [
            ("App/WindowRootView.swift", "workspace.lookAtTheFoldersDrive()", 2),
            ("App/WindowRootView.swift", "workspace.theFoldersDriveWentOrCameBack()", 1),
            ("Views/SidebarView.swift", ".disabled(workspace.folderIsGettingReady || workspace.folderIsAway)", 1),
            // A course, a backup, an archive, and a reference course's two rows.
            ("Views/SidebarView.swift", "if !workspace.folderIsAway {", 5),
            ("Views/SidebarView.swift", "if workspace.folderIsAway {", 1),
            ("Views/SidebarView.swift", "situation.folderIsAway = workspace.folderIsAway", 1),
            ("Views/MainWindowView.swift", ".disabled(workspace.folderIsAway)", 2),
            ("Views/MainWindowView.swift", ".prominentButton(isEnabled: !workspace.folderIsAway)", 1),
            ("Views/Section/SectionDetailView.swift", "|| workspace.folderIsGettingReady || workspace.folderIsAway)", 1),
            ("Views/Section/SectionDetailView.swift", ".disabled(!FolderActions.obsidianIsInstalled || workspace.folderIsAway)", 1),
            ("Views/CourseSettings/CourseDetailView.swift", ".disabled(!FolderActions.obsidianIsInstalled || workspace.folderIsAway)", 1),
            ("Views/Section/SectionDetailFindings.swift", "canDismissHiddenPages: !workspace.folderIsAway,", 1),
            ("Views/Section/SectionFindingsBand.swift", ".disabled(!canDismissHiddenPages)", 1),
            // Set School Year…, on a reference course's page.
            ("Views/MainWindowView.swift", "folderIsAway: workspace.folderIsAway", 1),
            ("Views/CourseSettings/ReferenceCourseSummaryView.swift", ".disabled(folderIsAway)", 1),
            // Make the Map and Make the Map Again.
            ("Views/Section/SectionDetailCoverage.swift", "|| workspace.folderIsGettingReady || workspace.folderIsAway),", 1),
            // Put Everything Back and Finish.
            ("Views/Section/ChangeLeftPartWayNoticeView.swift", "canBeSettledNow(change) && !workspace.folderIsAway,", 1),
            // Fix with…, and a row's own repair.
            ("Views/Section/ProblemsTableView.swift", "hasRows: hasRows) || workspace.folderIsAway)", 1),
            ("Views/Section/ProblemsTableView.swift", ".disabled(workspace.folderIsAway)", 1),
            // The unit word's Rename…, and How I Teach.
            ("Views/CourseSettings/CourseSettingsView.swift", "unitWordRenameWaits != nil || folderIsAway)", 1),
            ("Views/CourseSettings/CourseSettingsView.swift", "howITeachWait.isWaiting || folderIsAway)", 1),
            // Plan a Unit with…, one for each assistant, and what shares a plan.
            ("Views/Planning/PlanningTabView.swift", ".disabled(workspace.folderIsAway)", 3),
            ("Views/Planning/PlanningTabView.swift", "folderIsAway: workspace.folderIsAway)", 1),
            ("Views/Planning/PlanShareBar.swift", "return folderIsAway || planRunner.runner.isRunning", 1),
        ]
        for (file, text, times) in expected {
            let source: String = try tests.readSource("QuartzTeachers/" + file)
            XCTAssertEqual(source.components(separatedBy: text).count - 1, times, "\(file): \(text)")
        }
    }
}
