import XCTest
@testable import QuartzTeachers

/// While a Rename Folder holds a course, a section's right-click menu leaves
/// out Get Ready for the Start of the Year… and Publish Pages That Links Lead
/// To…, and a course's leaves out Copy a Page…; they come back the moment the
/// rename ends (#1067, #1014). `RowMenusLeaveOutTests` opens the menus.
@MainActor
final class FolderRenameGreysRowMenuTests: XCTestCase {

    // MARK: - Functions

    /// The section's menu leaves the whole group out by the one answer that
    /// dims the menu bar's item (`startOfYearGroupWaits`: a rename, a
    /// restore, an Undo, a deploy), and says nothing (#1014).
    func testTheSectionMenuLeavesTheGroupOutByTheOneAnswer() throws {
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertFalse(body.contains("Text("), body)
        let condition: Range<String.Index> = try XCTUnwrap(
            body.range(of: "if !workspace.startOfYearGroupWaits(course.code) {"), body
        )
        let identifiers: [String] = [
            "\"startOfYear-\\(course.code)-section\\(sectionNumber)\"",
            "\"linksChecklist-\\(course.code)-section\\(sectionNumber)\"",
        ]
        for identifier in identifiers {
            let item: Range<String.Index> = try XCTUnwrap(body.range(of: ".accessibilityIdentifier(" + identifier + ")"), identifier)
            XCTAssertLessThan(condition.lowerBound, item.lowerBound, identifier)
        }
    }

    /// A course's right-click menu leaves Copy a Page… out while a rename, a
    /// restore, or an Undo holds the course, read where the row reads it
    /// (#1067 M4), and gives no reason (#1014: prototype page four,
    /// 2026-12-23, over the line of 2026-12-11).
    func testCopyAPageIsLeftOutDuringTheRename() throws {
        let body: String = try FolderRenameGreysRowMenuTests.copyAPageItemBody()
        XCTAssertTrue(
            FolderRenameGreysRowMenuTests.withSpacesCollapsed(body).contains(
                "if !workspace.longChangeIsUnderWay(course.code) && !workspace.isBeingUndone(course.code) { "
                + "Button(CopyPageWording.menuItem"
            ),
            body
        )
        XCTAssertFalse(body.contains("Text("), body)
    }

    /// While the COURSE is being renamed (#899 pm-5, Russell's words of
    /// 2026-12-12), the line beside a greyed control is the course's, not the
    /// folder's. MUST FAIL with the folder's line kept.
    func testACourseRenameGivesTheCoursesLine() {
        XCTAssertEqual(SidebarView.renameMenuReason(renamingTheCourse: true), "Available once the course rename has finished")
        XCTAssertEqual(SidebarView.renameMenuReason(renamingTheCourse: false), CourseActivity.availableOnceTheFolderIsRenamed)
    }

    /// GUARD (green on the base): the live course row and a reference
    /// course's row both draw Copy a Page… through `copyAPageItem`, and no
    /// other Copy a Page… button is drawn in the sidebar.
    func testBothCourseRowsGoThroughCopyAPageItem() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let calls: Int = source.components(separatedBy: "copyAPageItem(course: course, row: row)").count - 1
        XCTAssertEqual(calls, 2, "the live row and the reference row")
        let buttons: Int = source.components(separatedBy: "Button(CopyPageWording.menuItem").count - 1
        XCTAssertEqual(buttons, 1, "the one Copy a Page… button lives in copyAPageItem")
    }

    // MARK: - Functions: helpers

    /// The body of `copyAPageItem`, found by matching its braces.
    static func copyAPageItemBody() throws -> String {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let body: String = SheetConventionScanTests.functionBody(named: "copyAPageItem", in: source)
        if body.isEmpty {
            XCTFail("copyAPageItem was not found in SidebarView.swift")
        }
        return body
    }

    /// The body of `startOfYearItems`, found by matching its braces, so a
    /// reindent of the sidebar does not break the scan.
    static func startOfYearItemsBody() throws -> String {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let body: String = SheetConventionScanTests.functionBody(named: "startOfYearItems", in: source)
        if body.isEmpty {
            XCTFail("startOfYearItems was not found in SidebarView.swift")
        }
        return body
    }

    /// The text with every run of spaces, tabs and line breaks made one
    /// space, so a comparison does not depend on indentation.
    static func withSpacesCollapsed(_ text: String) -> String {
        var collapsed: String = ""
        var lastWasSpace: Bool = false
        for character in text {
            if character.isWhitespace {
                if !lastWasSpace {
                    collapsed.append(" ")
                }
                lastWasSpace = true
            } else {
                collapsed.append(character)
                lastWasSpace = false
            }
        }
        return collapsed
    }
}
