import AppKit
import XCTest
@testable import QuartzTeachers

/// #899 M4 (Round 26): when Edit ▸ Undo or Redo moves a step, every open
/// window on that step's working folder reads again what a folder reload
/// reads (sidebar, courses and sections, each course's settings unless that
/// window's copy holds unsaved edits, the page on screen), with nothing to
/// close, reopen or click; the step's course is selected only in the window
/// the command was chosen in; no other window is brought forward; the
/// preview is not rebuilt. Two models on one folder, no window shown.
@MainActor
final class UndoEveryWindowShowsItTests: XCTestCase {

    // MARK: - Stored properties

    var roots: [URL] = []

    var windows: [NSWindow] = []

    var previews: [PreviewLeases.Lease] = []

    // MARK: - Setting up

    override func tearDown() async throws {
        for lease in previews {
            PreviewLeases.release(lease)
        }
        previews = []
        CourseActivity.reset()
        for window in windows {
            window.orderOut(nil)
        }
        windows = []
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - Helpers

    /// A working folder `reloadCourses` reads, holding ICS3U with the name
    /// and sections given.
    func workingFolder(courseName: String, sections: [Int]) throws -> URL {
        let root: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("every-window-\(UUID().uuidString)", isDirectory: true)
        roots.append(root)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses/ICS3U", isDirectory: true), withIntermediateDirectories: true)
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        try writeSettings(in: root, courseName: courseName, sections: sections)
        return root
    }

    /// The course's settings file as a Save or an Undo leaves it.
    func writeSettings(in root: URL, courseName: String, sections: [Int], showReadingTime: Bool = false) throws {
        let values: [String: Any] = [
            "course_code": "ICS3U", "course_name": courseName, "section_numbers": sections, "show_reading_time": showReadingTime,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: root.appendingPathComponent("courses/ICS3U/course_config.json"))
    }

    /// A window's model on `root`, its courses read.
    func aWindowModel(on root: URL) -> WorkspaceModel {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        return model
    }

    /// A window that is never shown, as the model's own.
    func aWindow(for model: WorkspaceModel) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100),
            styleMask: [.titled], backing: .buffered, defer: true
        )
        window.isReleasedWhenClosed = false
        windows.append(window)
        model.window = window
        return window
    }

    func ics3u(in model: WorkspaceModel) throws -> Course {
        for course in model.courses where course.code == "ICS3U" {
            return course
        }
        throw XCTSkip("ICS3U not read")
    }

    func folderPath(_ root: URL) -> String? {
        return UndoMenuFront.canonicalFolderPath(of: root)
    }

    // MARK: - Tests

    /// (1) Undo of a Save Course Settings made in A, chosen in B: A's
    /// settings on screen hold the old value at once. MUST FAIL with only
    /// the chosen window read again.
    func testAnUndoChosenInBShowsTheOldSettingsInA() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        XCTAssertEqual(try ics3u(in: a).configuration.courseName, "Saved Name")
        // The Undo puts the file back as it was before the Save.
        try writeSettings(in: root, courseName: "Old Name", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        XCTAssertEqual(try ics3u(in: a).configuration.courseName, "Old Name")
        XCTAssertEqual(try ics3u(in: b).configuration.courseName, "Old Name")
    }

    /// (2) A holds unsaved edits of the course's settings: they are kept,
    /// on the same object the form edits, and the saved file is the undone
    /// one (#265). MUST FAIL with the reload made over unsaved edits.
    func testUnsavedEditsInTheOtherWindowAreKept() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let edited: Course = try ics3u(in: a)
        edited.configuration.courseName = "Typed, not saved"
        XCTAssertTrue(edited.configuration.hasUnsavedChanges)
        try writeSettings(in: root, courseName: "Old Name", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        let shown: Course = try ics3u(in: a)
        XCTAssertTrue(shown === edited)
        XCTAssertEqual(shown.configuration.courseName, "Typed, not saved")
        XCTAssertTrue(shown.configuration.hasUnsavedChanges)
        let onDisk: CourseConfiguration = try CourseConfiguration(contentsOf: root.appendingPathComponent("courses/ICS3U/course_config.json"))
        XCTAssertEqual(onDisk.courseName, "Old Name")
        XCTAssertEqual(try ics3u(in: b).configuration.courseName, "Old Name")
    }

    /// (2b) A holds an unsaved edit of one setting, and the Undo takes back
    /// another: A keeps the typing AND shows the undone setting, on the same
    /// object (the review of M4, MEDIUM 1). MUST FAIL with the whole old
    /// copy kept.
    func testAnUnsavedEditOfAnotherKeyIsKeptAndTheUndoIsShown() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        try writeSettings(in: root, courseName: "Saved Name", sections: [1], showReadingTime: true)
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let edited: Course = try ics3u(in: a)
        XCTAssertTrue(edited.configuration.showReadingTime)
        edited.configuration.courseName = "Typed, not saved"
        // The Undo of the Save that turned reading time on.
        try writeSettings(in: root, courseName: "Saved Name", sections: [1], showReadingTime: false)
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        let shown: Course = try ics3u(in: a)
        XCTAssertTrue(shown === edited)
        XCTAssertEqual(shown.configuration.courseName, "Typed, not saved")
        XCTAssertFalse(shown.configuration.showReadingTime)
        XCTAssertTrue(shown.configuration.hasUnsavedChanges)
    }

    /// (2c) Undo of Add Section while A holds an unsaved edit of the course:
    /// A's sidebar lists the sections as the file now does, the typing kept.
    /// MUST FAIL with the whole old copy kept.
    func testAnUndoOfAddSectionShowsInAWindowWithUnsavedEdits() throws {
        let root: URL = try workingFolder(courseName: "Course", sections: [1, 2])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let edited: Course = try ics3u(in: a)
        edited.configuration.courseName = "Typed, not saved"
        try writeSettings(in: root, courseName: "Course", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        let shown: Course = try ics3u(in: a)
        XCTAssertTrue(shown === edited)
        XCTAssertEqual(shown.configuration.sectionNumbers, [1])
        XCTAssertEqual(shown.configuration.courseName, "Typed, not saved")
    }

    /// (3) Undo of Add Section: both sidebars list the sections as before.
    /// MUST FAIL with the other window skipped.
    func testAnUndoOfAddSectionShowsInBothSidebars() throws {
        let root: URL = try workingFolder(courseName: "Course", sections: [1, 2])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        XCTAssertEqual(try ics3u(in: a).configuration.sectionNumbers, [1, 2])
        try writeSettings(in: root, courseName: "Course", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: a, in: [a, b])
        XCTAssertEqual(try ics3u(in: a).configuration.sectionNumbers, [1])
        XCTAssertEqual(try ics3u(in: b).configuration.sectionNumbers, [1])
    }

    /// (4) No other window is brought forward, nor the chosen one ordered
    /// (the window the teacher is in stays in front). MUST FAIL with
    /// `makeKeyAndOrderFront` on a window on the folder.
    func testNoWindowIsBroughtForward() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let windowA: NSWindow = aWindow(for: a)
        let windowB: NSWindow = aWindow(for: b)
        try writeSettings(in: root, courseName: "Old Name", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        XCTAssertFalse(windowA.isVisible)
        XCTAssertFalse(windowB.isVisible)
    }

    /// (5) The step's course is selected only in the window the command
    /// was chosen in. MUST FAIL with the course selected in every window.
    func testTheCourseIsSelectedOnlyInTheChosenWindow() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        a.selection = SidebarSelection.section("ICS3U", 1)
        b.selection = nil
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        XCTAssertEqual(b.selection, SidebarSelection.course("ICS3U"))
        XCTAssertEqual(a.selection, SidebarSelection.section("ICS3U", 1))
    }

    /// (6) The preview is not rebuilt (Round 26): a preview up in A stays
    /// as it was, and no preview build starts. MUST FAIL with a preview
    /// build begun for the course.
    func testThePreviewIsNotRebuilt() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let lease: PreviewLeases.Lease = try PreviewLeases.lease(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1)
        previews.append(lease)
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: "ICS3U", chosenIn: b, in: [a, b])
        XCTAssertEqual(PreviewLeases.active, [lease])
        XCTAssertTrue(CourseActivity.activePreviewBuilds.isEmpty)
    }

    /// (7) Each window on the folder is told the result was shown, so a
    /// page that reads files itself (the Planning tab) reads them again; a
    /// window on another folder is not. MUST FAIL with the count not moved.
    func testEveryWindowOnTheFolderIsToldAndNoOther() throws {
        let root: URL = try workingFolder(courseName: "Saved Name", sections: [1])
        let other: URL = try workingFolder(courseName: "Elsewhere", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        let c: WorkspaceModel = aWindowModel(on: other)
        try writeSettings(in: other, courseName: "Changed outside", sections: [1])
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: nil, chosenIn: b, in: [a, b, c])
        XCTAssertEqual(a.undoResultsShown, 1)
        XCTAssertEqual(b.undoResultsShown, 1)
        XCTAssertEqual(c.undoResultsShown, 0)
        XCTAssertEqual(try ics3u(in: c).configuration.courseName, "Elsewhere")
    }

    /// (8) A course the Undo took away (Undo New Course) is selected in no
    /// window: neither shows "Course Not Found".
    func testACourseTakenAwayIsSelectedNowhere() throws {
        let root: URL = try workingFolder(courseName: "New", sections: [1])
        let a: WorkspaceModel = aWindowModel(on: root)
        let b: WorkspaceModel = aWindowModel(on: root)
        a.selection = SidebarSelection.course("ICS3U")
        b.selection = SidebarSelection.course("ICS3U")
        try FileManager.default.removeItem(at: root.appendingPathComponent("courses/ICS3U"))
        WorkspaceModel.showTheResult(ofStepInFolderAt: folderPath(root), course: nil, chosenIn: b, in: [a, b])
        XCTAssertNil(a.selection)
        XCTAssertNil(b.selection)
    }
}
