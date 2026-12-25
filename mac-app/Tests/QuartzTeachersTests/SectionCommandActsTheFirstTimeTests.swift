import AppKit
import ApplicationServices
import XCTest
@testable import QuartzTeachers

/// A section's menu command acts the first time it is chosen (#523).
///
/// The Section and Classes menus used to call a closure the section window
/// had published. A focused value that compares equal to the one before it is
/// not published again, and two sections in the same state compared equal, so
/// after moving from one section to another the menu still held the FIRST
/// section's closure. Publish Pages… then opened its sheet on a window that
/// was no longer on screen, and the teacher saw nothing happen.
///
/// With two windows in the same state it was the other window's closure, so
/// a Course or Section command acted in the window behind.
///
/// The tests that press the real menu bar skip, and say so, when the hosted
/// app cannot be made frontmost, because its menus have no window to read
/// then (#315, #846). `testNoMenuCommandRunsWhatAViewPublished` never skips.
@MainActor
final class SectionCommandActsTheFirstTimeTests: XCTestCase {

    // MARK: - Functions

    func settle(seconds: Double = 0.8) async {
        try? await Task.sleep(for: .seconds(seconds))
    }

    /// The menu holding an item with this title, and the item's place in it.
    func place(ofItemTitled title: String, inMenu menuName: String) -> (menu: NSMenu, index: Int)? {
        guard let menu = MenuBarTreeTests.topMenu(named: menuName) else {
            return nil
        }
        // What opening the menu does: its items are drawn again.
        _ = MenuBarTreeTests.visibleItems(of: menu)
        let index: Int = menu.indexOfItem(withTitle: title)
        if index < 0 {
            return nil
        }
        return (menu, index)
    }

    func bringToTheFront(_ window: NSWindow) async {
        NSApp.activate(ignoringOtherApps: true)
        if !NSApp.isActive {
            let application: AXUIElement = AXUIElementCreateApplication(getpid())
            AXUIElementSetAttributeValue(application, kAXFrontmostAttribute as CFString, kCFBooleanTrue)
        }
        window.makeKeyAndOrderFront(nil)
        await settle()
    }

    func closeTheSheet(of window: NSWindow) async {
        if let sheet = window.attachedSheet {
            _ = AccessibilityInspector.press(identifier: "sectionVerbSheetCancel")
            await settle()
            if sheet.sheetParent != nil {
                window.endSheet(sheet)
                await settle(seconds: 0.3)
            }
        }
    }

    // MARK: - Tests

    /// Section 1 is shown, then Section 2, and Publish Pages… is the first
    /// thing chosen there. MUST FAIL when the menu runs what a section window
    /// published rather than asking the window that shows the selection.
    func testPublishPagesOpensOnTheSectionJustSelected() async throws {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        guard let workspace = WorkspaceModel.windowModels.first, let window = workspace.window else {
            XCTFail("No window model registered; the interface is not on screen")
            return
        }
        workspace.chooseWorkspace(at: fixtureURL)
        await settle()
        let course: Course = try XCTUnwrap(workspace.teachingCourses.first)
        XCTAssertGreaterThanOrEqual(course.sectionNumbers.count, 2, "the fixture has two sections")
        defer {
            workspace.selection = nil
        }

        for sectionNumber in [1, 2] {
            workspace.selection = SidebarSelection.section(course.code, sectionNumber)
            await bringToTheFront(window)
            try choose("Publish Pages…", inMenu: "Section", for: window)
            await settle()
            XCTAssertNotNil(window.attachedSheet, "Publish Pages… opened nothing on Section \(sectionNumber), the first time it was chosen there")
            if window.attachedSheet != nil {
                try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
                let title: String = AssistWording.menuPublishPagesTitle(course: course.displayCode, section: String(sectionNumber))
                XCTAssertTrue(AccessibilityInspector.collectAllLabels().contains(title), "the sheet is for Section \(sectionNumber)")
            }
            await closeTheSheet(of: window)
            XCTAssertNil(window.attachedSheet, "the sheet was closed again")
        }
    }

    /// Every command of the two menus that a section window answers is asked
    /// of the section selected when it is chosen.
    func testACommandIsAskedOfTheSectionSelectedWhenItIsChosen() async throws {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        addTeardownBlock {
            try? FileManager.default.removeItem(at: fixtureURL)
        }
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: fixtureURL)
        await settle()
        let course: Course = try XCTUnwrap(workspace.teachingCourses.first)

        for sectionNumber in [1, 2] {
            workspace.selection = SidebarSelection.section(course.code, sectionNumber)
            workspace.askTheSelectedSection(for: .publishPages)
            let request: SectionVerbRequest = try XCTUnwrap(workspace.sectionVerbRequest)
            XCTAssertEqual(request.item, .publishPages)
            XCTAssertEqual(request.courseCode, course.code)
            XCTAssertEqual(request.sectionNumber, sectionNumber)
            XCTAssertEqual(request.from, .sectionMenu, "Open in Browser's trail line says where it was chosen")
        }

        workspace.askTheSelectedSection(for: .preview, previewOpensAt: .lastViewed)
        XCTAssertEqual(workspace.sectionVerbRequest?.previewOpensAt, .lastViewed, "the Option alternate's start page travels with it")

        workspace.sectionVerbRequest = nil
        for selection in [SidebarSelection.course(course.code), SidebarSelection.section("NOTHERE", 1), nil] {
            workspace.selection = selection
            workspace.askTheSelectedSection(for: .publishPages)
            XCTAssertNil(workspace.sectionVerbRequest, "no section window is showing, so nothing is left waiting to run later")
        }
    }

    // MARK: - Two windows

    /// Chooses `title` in the real menu bar for `window`, which is in front.
    /// Skips when the app could not be put in front (#315, #846).
    func choose(_ title: String, inMenu menuName: String, for window: NSWindow) throws {
        let found = try XCTUnwrap(place(ofItemTitled: title, inMenu: menuName), "\(menuName) has no \(title)")
        if !NSApp.isActive {
            throw XCTSkip("Another app is in front, so the menu bar could not be read for this window (#315, #846).")
        }
        XCTAssertTrue(window.isKeyWindow, "the window is in front")
        XCTAssertEqual(found.menu.item(at: found.index)?.isEnabled, true, "\(title) is grey")
        found.menu.performActionForItem(at: found.index)
    }

    /// A second Plantoir window, opened by File > New Window and closed when
    /// the test ends.
    func openASecondWindow() async throws -> WorkspaceModel {
        let before: [WorkspaceModel] = WorkspaceModel.windowModels
        let file = try XCTUnwrap(place(ofItemTitled: "New Window", inMenu: "File"))
        file.menu.performActionForItem(at: file.index)
        let end: Date = Date(timeIntervalSinceNow: 5)
        while Date() < end {
            for model in WorkspaceModel.windowModels {
                var isNew: Bool = true
                for existing in before where existing === model {
                    isNew = false
                }
                if isNew, let window = model.window {
                    addTeardownBlock { @MainActor in
                        window.close()
                    }
                    return model
                }
            }
            await settle(seconds: 0.05)
        }
        throw XCTSkip("File > New Window opened no window in this run.")
    }

    func steps(ofFolder root: URL) throws -> [UndoStep] {
        guard let list = UndoJournalLocation.existingJournal(forWorkingFolderAt: root),
              FileManager.default.fileExists(atPath: list.folderURL.path) else {
            return []
        }
        var found: [UndoStep] = []
        for (_, record) in try list.read().records {
            found.append(record.step)
        }
        return found
    }

    /// Two windows on two working folders, each with Section 1 of its course
    /// selected, so what the menus show is the same for both. The other
    /// window was in front last. A Course command and a Section command each
    /// act in the FRONT window, and the removal's Undo step is in the front
    /// window's folder. MUST FAIL when the menu runs a closure a sidebar
    /// published: it was the other window's, which removed ITS section.
    func testWithTwoWindowsAMenuCommandActsInTheFrontWindow() async throws {
        let frontFolder: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(frontFolder)
        let otherFolder: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(otherFolder)
        let front: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        let frontWindow: NSWindow = try XCTUnwrap(front.window)
        front.chooseWorkspace(at: frontFolder)
        await bringToTheFront(frontWindow)
        let other: WorkspaceModel = try await openASecondWindow()
        let otherWindow: NSWindow = try XCTUnwrap(other.window)
        other.chooseWorkspace(at: otherFolder)
        await settle()
        defer {
            front.renamingCourseCode = nil
            other.renamingCourseCode = nil
            front.selection = nil
            other.selection = nil
        }
        let code: String = try XCTUnwrap(front.teachingCourses.first).code
        XCTAssertEqual(try XCTUnwrap(other.teachingCourses.first).code, code)
        front.selection = SidebarSelection.section(code, 1)
        other.selection = SidebarSelection.section(code, 1)
        await bringToTheFront(otherWindow)
        _ = place(ofItemTitled: "Rename", inMenu: "Course")
        await bringToTheFront(frontWindow)

        try choose("Rename", inMenu: "Course", for: frontWindow)
        await settle()
        XCTAssertEqual(front.renamingCourseCode, code, "Course > Rename begins in the front window")
        XCTAssertNil(other.renamingCourseCode, "Course > Rename began in the window behind")
        front.renamingCourseCode = nil
        other.renamingCourseCode = nil
        await settle()

        // The same again for a removal, which leaves an Undo step.
        await bringToTheFront(otherWindow)
        _ = place(ofItemTitled: "Remove Section", inMenu: "Section")
        await bringToTheFront(frontWindow)
        try choose("Remove Section", inMenu: "Section", for: frontWindow)
        let end: Date = Date(timeIntervalSinceNow: 10)
        while front.teachingCourses.first?.sectionNumbers.count == 2,
              other.teachingCourses.first?.sectionNumbers.count == 2, Date() < end {
            await settle(seconds: 0.05)
        }
        XCTAssertEqual(front.teachingCourses.first?.sectionNumbers, [2], "the front window's section is removed")
        XCTAssertEqual(other.teachingCourses.first?.sectionNumbers, [1, 2], "the window behind keeps its section")
        XCTAssertEqual(try steps(ofFolder: frontFolder).count, 1, "Undo in the front window offers it")
        XCTAssertEqual(try steps(ofFolder: frontFolder).first?.action?.key, CourseArchiver.removeSectionAction)
        XCTAssertEqual(try steps(ofFolder: otherFolder).count, 0, "nothing to undo in the other folder")
    }

    /// With the sidebar hidden, a command the sidebar answers still acts.
    func testACommandActsWithTheSidebarHidden() async throws {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        removeWhenTestEndsAfterTheWindowLetsGo(fixtureURL)
        let workspace: WorkspaceModel = try XCTUnwrap(WorkspaceModel.windowModels.first)
        let window: NSWindow = try XCTUnwrap(workspace.window)
        workspace.chooseWorkspace(at: fixtureURL)
        await settle()
        let code: String = try XCTUnwrap(workspace.teachingCourses.first).code
        workspace.selection = SidebarSelection.section(code, 1)
        await bringToTheFront(window)
        XCTAssertTrue(NSApp.sendAction(#selector(NSSplitViewController.toggleSidebar(_:)), to: nil, from: nil))
        await settle()
        defer {
            workspace.selection = nil
            NSApp.sendAction(#selector(NSSplitViewController.toggleSidebar(_:)), to: nil, from: nil)
        }
        try choose("Schedule Deploy…", inMenu: "Section", for: window)
        await settle()
        let sheet: NSWindow = try XCTUnwrap(window.attachedSheet, "Schedule Deploy… opened nothing with the sidebar hidden")
        XCTAssertTrue(sheet.isVisible)
        XCTAssertTrue(AccessibilityInspector.press(identifier: "scheduleDeployCancelButton"), "Cancel is in the sheet")
        await settle()
        XCTAssertNil(window.attachedSheet, "the sheet was closed again")
    }

    // MARK: - The route, read from the source

    /// What the views publish to the menu bar holds no closure, and no menu
    /// calls anything on it: every command is asked of the front window's
    /// model.
    func testNoMenuCommandRunsWhatAViewPublished() throws {
        let values: String = try SectionProblemsTests().readSource("QuartzTeachers/App/MenuCommandValues.swift")
        for name in ["SidebarMenuCommands", "SectionSiteCommands"] {
            let start: Range<String.Index> = try XCTUnwrap(values.range(of: "struct \(name): Equatable {"))
            let rest: Substring = values[start.upperBound...]
            let end: Range<String.Index> = try XCTUnwrap(rest.range(of: "\n}\n"))
            let body: Substring = rest[..<end.lowerBound]
            XCTAssertTrue(body.contains("var "), "\(name) was read")
            XCTAssertFalse(body.contains("->"), "\(name) publishes an action")
        }

        for file in ["SubjectMenus", "FileCommands", "ViewCommands"] {
            let source: String = try SectionProblemsTests().readSource("QuartzTeachers/App/\(file).swift")
            let call: NSRegularExpression = try NSRegularExpression(pattern: "\\b(sidebar|site)\\??\\.\\w+\\??\\(")
            let found: Int = call.numberOfMatches(in: source, range: NSRange(source.startIndex..., in: source))
            XCTAssertEqual(found, 0, "\(file) calls something a view published")
        }

        let menus: String = try SectionProblemsTests().readSource("QuartzTeachers/App/SubjectMenus.swift")
        XCTAssertEqual(menus.components(separatedBy: "workspace?.askTheSidebar(for: item)").count - 1, 2,
                       "the Course menu, and the Section menu for what the sidebar runs")
        XCTAssertEqual(menus.components(separatedBy: "workspace?.askTheSelectedSection(for:").count - 1, 2,
                       "Preview, and the rest of what the section window runs")
    }

    /// A command waits for this window's sidebar with the row it was chosen
    /// for.
    func testASidebarCommandNamesTheRowItWasChosenFor() {
        let front: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        let other: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        front.selection = SidebarSelection.section("ICS3U", 2)
        other.selection = SidebarSelection.section("ICS3U", 1)
        front.askTheSidebar(for: .removeSection)
        XCTAssertEqual(front.sidebarCommandRequest?.item, .removeSection)
        XCTAssertEqual(front.sidebarCommandRequest?.selection, SidebarSelection.section("ICS3U", 2))
        XCTAssertNil(other.sidebarCommandRequest)
    }
}
