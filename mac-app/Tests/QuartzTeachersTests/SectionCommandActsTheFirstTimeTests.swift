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
/// The first test presses the real menu item in the real window. It skips,
/// and says so, when the hosted app cannot be made frontmost, because its
/// menus have no window to read then (#315, #846).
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
            let found = try XCTUnwrap(place(ofItemTitled: "Publish Pages…", inMenu: "Section"))
            guard NSApp.isActive, window.isKeyWindow, found.menu.item(at: found.index)?.isEnabled == true else {
                throw XCTSkip("The hosted window is not frontmost in this run (#315, #846), so its focused values never reached the menu bar. Section \(sectionNumber); active \(NSApp.isActive), key window \(window.isKeyWindow), item live \(String(describing: found.menu.item(at: found.index)?.isEnabled)).")
            }
            found.menu.performActionForItem(at: found.index)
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
}
