import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #996: the main window's title is the section as a teacher says it, or the
/// working folder's name when no course or section is selected.
@MainActor
final class MainWindowTitleTests: XCTestCase {

    // MARK: - Stored properties

    /// Folders to remove after each test.
    var foldersToRemove: [URL] = []

    // MARK: - Functions

    override func tearDown() async throws {
        for folder in foldersToRemove {
            try? FileManager.default.removeItem(at: folder)
        }
        foldersToRemove = []
    }

    /// `publishedFreshness.windowTitle` in the contract.
    private func contractCases(_ list: String) throws -> [[String: Any]] {
        let file: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("contracts/app-rules.json")
        let whole: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        let freshness: [String: Any] = try XCTUnwrap(whole["publishedFreshness"] as? [String: Any])
        let title: [String: Any] = try XCTUnwrap(freshness["windowTitle"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(title[list] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        return cases
    }

    /// A working folder called `name`, holding the fixture's course.
    private func workingFolder(named name: String) throws -> URL {
        let materialized: URL = try FixtureWorkspace.materialize()
        let parent: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("window-title-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: parent, withIntermediateDirectories: true)
        foldersToRemove.append(parent)
        let folder: URL = parent.appendingPathComponent(name, isDirectory: true)
        try FileManager.default.moveItem(at: materialized, to: folder)
        return folder
    }

    /// Runs the main run loop until `condition` holds: a wait for SwiftUI to
    /// apply a change, never a fixed pause.
    private func runUntil(timeout: TimeInterval = 20, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    /// The main window's own view in a real window, whose title SwiftUI sets
    /// from the view's as it does for the app's window group.
    private func window(showing workspace: WorkspaceModel) -> NSWindow {
        let size: NSSize = NSSize(width: 1100, height: 720)
        let window: OffScreenWindow = OffScreenWindow(
            contentRect: NSRect(origin: TableHost.offScreenOrigin(for: size), size: size),
            styleMask: [.titled, .resizable],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSHostingView<AnyView> = NSHostingView(
            rootView: AnyView(MainWindowView().environment(workspace))
        )
        host.sceneBridgingOptions = [.title]
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        return window
    }

    private func checkTitle(_ expected: String, of window: NSWindow, _ what: String) {
        _ = runUntil { window.title == expected }
        XCTAssertEqual(window.title, expected, what)
    }

    // MARK: - The contract's cases

    func testASectionIsNamedAsATeacherSaysIt() throws {
        for testCase in try contractCases("sectionCases") {
            let shown: String = try XCTUnwrap(testCase["courseShown"] as? String)
            let expected: String = try XCTUnwrap(testCase["expectTitle"] as? String)
            let title: String = MainWindowTitle.section(
                courseShown: shown,
                sectionNumber: try XCTUnwrap(testCase["sectionNumber"] as? Int),
                hasUnpublishedEdits: try XCTUnwrap(testCase["hasUnpublishedEdits"] as? Bool)
            )
            XCTAssertEqual(title, expected)
        }
    }

    func testWithNothingSelectedTheTitleIsTheFoldersName() throws {
        for testCase in try contractCases("selectionCases") {
            let expected: String = try XCTUnwrap(testCase["expectTitle"] as? String)
            var folder: URL?
            if let name = testCase["workingFolder"] as? String {
                folder = try workingFolder(named: name)
            }
            XCTAssertEqual(MainWindowTitle.noneSelected(workingFolder: folder), expected)
        }
    }

    // MARK: - The real window

    func testTheWindowNamesTheSectionAndMarksItEdited() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: folder.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = folder
        workspace.courses = courses
        workspace.selection = .section(course.code, 1)
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("\(course.code) Section 1", of: window, "a section never deployed")

        // Deployed, then a page added: the marker follows the new name.
        workspace.selection = nil
        checkTitle("Teaching", of: window, "nothing selected")
        XCTAssertTrue(SectionPublishState.recordPublish(
            courseDirectory: course.directoryURL, sectionNumber: 1,
            fingerprint: SectionPublishState.fingerprint(courseDirectory: course.directoryURL, sectionNumber: 1),
            destinations: ["netlify"]
        ))
        try "New".write(
            to: course.directoryURL.appendingPathComponent("section1/Added after the deploy.md"),
            atomically: true, encoding: .utf8
        )
        workspace.selection = .section(course.code, 1)
        checkTitle("\(course.code) Section 1 — Edited", of: window, "a section with a page added since")
    }

    func testAReferenceCoursesSectionIsNamedByItsCodeWithoutTheYear() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let coursesFolder: URL = folder.appendingPathComponent("courses")
        let first: Course = try XCTUnwrap(try WorkspaceModel.discoverCourses(in: coursesFolder).first)
        let code: String = first.code
        try FileManager.default.moveItem(
            at: first.directoryURL, to: coursesFolder.appendingPathComponent("\(code)-2025")
        )
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: coursesFolder)
        let course: Course = try XCTUnwrap(courses.first)
        course.configuration.keptForReference = true
        XCTAssertEqual(course.code, "\(code)-2025")
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = folder
        workspace.courses = courses
        workspace.selection = .section(course.code, 1)
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("\(code) Section 1", of: window, "a reference course's section")
    }

    /// The contract's course cases, each in a window of its own.
    func testASelectedCourseIsNamedByItsCodeAsShown() throws {
        for testCase in try contractCases("courseCases") {
            let courseFolder: String = try XCTUnwrap(testCase["courseFolder"] as? String)
            let shown: String = try XCTUnwrap(testCase["courseShown"] as? String)
            let expected: String = try XCTUnwrap(testCase["expectTitle"] as? String)
            let folder: URL = try workingFolder(named: "Teaching")
            let coursesFolder: URL = folder.appendingPathComponent("courses")
            let first: Course = try XCTUnwrap(try WorkspaceModel.discoverCourses(in: coursesFolder).first)
            if first.code != courseFolder {
                try FileManager.default.moveItem(
                    at: first.directoryURL, to: coursesFolder.appendingPathComponent(courseFolder)
                )
            }
            let courses: [Course] = try WorkspaceModel.discoverCourses(in: coursesFolder)
            var found: Course?
            for candidate in courses {
                if candidate.code == courseFolder {
                    found = candidate
                }
            }
            let course: Course = try XCTUnwrap(found)
            course.configuration.values["course_code"] = shown
            course.configuration.keptForReference = try XCTUnwrap(testCase["keptForReference"] as? Bool)
            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.workspaceURL = folder
            workspace.courses = courses
            workspace.selection = .course(course.code)
            let window: NSWindow = window(showing: workspace)
            defer {
                window.contentView = nil
                window.close()
            }
            checkTitle(expected, of: window, "the course in \(courseFolder)")
        }
    }

    /// "Course Not Found" and its like: what was selected has gone.
    func testASelectionNoLongerThereSaysTheFoldersName() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let selections: [(name: String, selection: SidebarSelection)] = [
            (name: "a course that is gone", selection: .course("GONE1")),
            (name: "a section whose course is gone", selection: .section("GONE1", 1)),
        ]
        for (name, selection) in selections {
            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.workspaceURL = folder
            workspace.courses = try WorkspaceModel.discoverCourses(in: folder.appendingPathComponent("courses"))
            workspace.selection = selection
            let window: NSWindow = window(showing: workspace)
            defer {
                window.contentView = nil
                window.close()
            }
            checkTitle("Teaching", of: window, name)
            XCTAssertEqual(workspace.selection, selection, "\(name) is still what is selected")
        }
    }

    func testTheWindowNamesTheFolderWheneverNoCourseOrSectionIsSelected() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let archive: ArchivedItem = ArchivedItem(
            courseCode: "ICS3U", sectionNumber: nil, archivedAt: Date(),
            fileURL: folder.appendingPathComponent("ICS3U 2026-12-01.zip")
        )
        let backup: BackupItem = BackupItem(
            courseCode: "ICS3U", backedUpAt: Date(),
            fileURL: folder.appendingPathComponent("ICS3U backup 2026-12-01.zip"), maker: .teacher
        )
        let selections: [(name: String, selection: SidebarSelection?)] = [
            (name: "nothing", selection: nil),
            (name: "an archive", selection: .archived(archive.id)),
            (name: "a backup", selection: .backup(backup.id)),
            (name: "All Backups", selection: .allBackups),
            (name: "a group of reference courses", selection: .referenceGroup("other")),
        ]
        for (name, selection) in selections {
            let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
            workspace.workspaceURL = folder
            workspace.courses = try WorkspaceModel.discoverCourses(in: folder.appendingPathComponent("courses"))
            workspace.archivedItems = [archive]
            workspace.backupItems = [backup]
            workspace.selection = selection
            let window: NSWindow = window(showing: workspace)
            defer {
                window.contentView = nil
                window.close()
            }
            checkTitle("Teaching", of: window, name)
            XCTAssertEqual(workspace.selection, selection, "\(name) is still what is selected")
            XCTAssertEqual(workspace.archivedItems.count, 1, "the archive is still there to show")
            XCTAssertEqual(workspace.backupItems.count, 1, "the backup is still there to show")
        }
    }

    /// The same window, its folder renamed in the Finder and opened again.
    func testARenamedWorkingFolderIsNamedByItsNewName() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = folder
        workspace.courses = try WorkspaceModel.discoverCourses(in: folder.appendingPathComponent("courses"))
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("Teaching", of: window, "before the rename")
        let renamed: URL = folder.deletingLastPathComponent().appendingPathComponent("Teaching 2027", isDirectory: true)
        try FileManager.default.moveItem(at: folder, to: renamed)
        workspace.workspaceURL = renamed
        checkTitle("Teaching 2027", of: window, "after the rename")
    }

    /// A folder with no courses yet has a page of its own.
    func testAFolderWithNoCoursesIsNamedToo() throws {
        let folder: URL = try workingFolder(named: "Teaching")
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: folder.appendingPathComponent("courses"))
        for course in courses {
            try FileManager.default.removeItem(at: course.directoryURL)
        }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = folder
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("Teaching", of: window, "no courses yet")
        XCTAssertTrue(workspace.courses.isEmpty)
    }

    func testAWindowThatLosesItsFolderSaysTheAppsNameAgain() throws {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = try workingFolder(named: "Teaching")
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("Teaching", of: window, "with its folder")
        workspace.workspaceURL = nil
        checkTitle("Plantoir", of: window, "with no folder")
    }

    /// A window of the test's own that never had a folder.
    func testWithNoFolderOpenTheTitleIsTheAppsName() throws {
        XCTAssertEqual(MainWindowTitle.noneSelected(workingFolder: nil), "Plantoir")
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        XCTAssertNil(workspace.workspaceURL)
        let window: NSWindow = window(showing: workspace)
        defer {
            window.contentView = nil
            window.close()
        }
        checkTitle("Plantoir", of: window, "no folder yet")
    }
}
