import XCTest
@testable import QuartzTeachers

/// While a Rename Folder holds a course, a section's right-click menu greys
/// Get Ready for the Start of the Year…, its Undo and Publish Pages That
/// Links Lead To…, with "Available once the folder rename has finished"
/// beneath them; the rename is asked before the deploy, and the group comes
/// back the moment the rename ends (#1067, Russell 2026-12-07: "Yes, grey
/// them too."). The line itself is the contract's
/// `undo.wording.renameFolderUnderWayMenuReason`, pinned already by
/// `UndoSweepFindingsTests.testTheRenameUnderWaySentencesAreTheContracts`.
@MainActor
final class FolderRenameGreysRowMenuTests: XCTestCase {

    // MARK: - Functions

    /// A rename alone greys the group with the rename line.
    func testARenameGreysTheGroupWithTheRenameLine() {
        let reason: String? = SidebarView.whyTheStartOfYearGroupWaits(renaming: true, deploying: false)
        XCTAssertEqual(reason, CourseActivity.availableOnceTheFolderIsRenamed)
    }

    /// A rename and a deploy at once: the rename is asked first, as the
    /// course row's own hold reason asks it (`structuralHoldReason`).
    func testTheRenameIsAskedBeforeTheDeploy() {
        let reason: String? = SidebarView.whyTheStartOfYearGroupWaits(renaming: true, deploying: true)
        XCTAssertEqual(reason, CourseActivity.availableOnceTheFolderIsRenamed)
    }

    /// GUARD (green on the base): a deploy alone keeps its own line.
    func testADeployAloneKeepsTheDeployLine() {
        let reason: String? = SidebarView.whyTheStartOfYearGroupWaits(renaming: false, deploying: true)
        XCTAssertEqual(reason, CourseActivity.availableOnceDeployCompleted)
    }

    /// GUARD (green on the base): neither, and nothing is greyed.
    func testNeitherGreysNothing() {
        let reason: String? = SidebarView.whyTheStartOfYearGroupWaits(renaming: false, deploying: false)
        XCTAssertNil(reason)
    }

    /// The menu reads the rename where it reads the deploy, and the one
    /// reason leaves the whole group out, unsaid (#1014).
    func testTheSectionMenuLeavesTheGroupOutByTheOneReason() throws {
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertTrue(body.contains("SidebarView.whyTheStartOfYearGroupWaits("), body)
        XCTAssertTrue(body.contains("renaming: workspace.isRenamingAFolder(course.code)"), body)
        XCTAssertTrue(body.contains("deploying: isBeingDeployed(course)"), body)
        XCTAssertFalse(body.contains("Text("), body)
        let condition: Range<String.Index> = try XCTUnwrap(body.range(of: "if reason == nil {"), body)
        let identifiers: [String] = [
            "\"startOfYear-\\(course.code)-section\\(sectionNumber)\"",
            "\"linksChecklist-\\(course.code)-section\\(sectionNumber)\"",
        ]
        for identifier in identifiers {
            let item: Range<String.Index> = try XCTUnwrap(body.range(of: ".accessibilityIdentifier(" + identifier + ")"), identifier)
            XCTAssertLessThan(condition.lowerBound, item.lowerBound, identifier)
        }
    }

    /// The deploy's line is no longer shown directly in the section menu's
    /// group: only the function answers it, so the rename line can take its
    /// place.
    func testTheDeployLineIsNotShownBesideTheReason() throws {
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertFalse(body.contains("CourseActivity.availableOnceDeployCompleted"), body)
    }

    /// A course's right-click menu leaves Copy a Page… out while a Rename
    /// Folder, a restore (#899 u7-23) or a Unit word rename holds the course,
    /// read where the row reads it (#1067 M4), and gives no reason (#1014:
    /// prototype page four, 2026-12-23, over the line of 2026-12-11).
    func testCopyAPageIsLeftOutDuringTheRename() throws {
        let body: String = try FolderRenameGreysRowMenuTests.copyAPageItemBody()
        XCTAssertTrue(body.contains("let renaming: Bool = workspace.isRenamingAFolder(course.code)"), body)
        XCTAssertTrue(
            FolderRenameGreysRowMenuTests.withSpacesCollapsed(body).contains(
                "if !renaming && !restoring && !renamingTheWord { Button(CopyPageWording.menuItem"
            ),
            body
        )
        XCTAssertFalse(body.contains("Text("), body)
    }

    /// While the COURSE is being renamed (#899 pm-5, Russell's words of
    /// 2026-12-12), the reason is the course's line, not the folder's. MUST FAIL with the folder's line kept.
    func testACourseRenameGivesTheMenuTheCoursesLine() throws {
        XCTAssertEqual(SidebarView.renameMenuReason(renamingTheCourse: true), "Available once the course rename has finished")
        XCTAssertEqual(SidebarView.renameMenuReason(renamingTheCourse: false), CourseActivity.availableOnceTheFolderIsRenamed)
        XCTAssertEqual(
            SidebarView.whyTheStartOfYearGroupWaits(renaming: true, renamingTheCourse: true, deploying: true),
            CourseActivity.availableOnceTheCourseIsRenamed
        )
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertTrue(body.contains("renamingTheCourse: workspace.courseRenameTarget(course.code) != nil"), body)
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
