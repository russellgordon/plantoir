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

    /// The menu reads the rename where it reads the deploy, and each of the
    /// three items is greyed by the one reason; the deploy's line is shown
    /// only through the function.
    func testTheSectionMenuGreysTheThreeByTheOneReason() throws {
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertTrue(body.contains("SidebarView.whyTheStartOfYearGroupWaits("), body)
        XCTAssertTrue(body.contains("renaming: workspace.isRenamingAFolder(course.code)"), body)
        XCTAssertTrue(body.contains("deploying: isBeingDeployed(course)"), body)
        XCTAssertTrue(
            FolderRenameGreysRowMenuTests.withSpacesCollapsed(body).contains("if let reason { Text(reason) }"), body
        )

        let identifiers: [String] = [
            "\"startOfYear-\\(course.code)-section\\(sectionNumber)\"",
            "\"startOfYearUndo-\\(course.code)-section\\(sectionNumber)\"",
            "\"linksChecklist-\\(course.code)-section\\(sectionNumber)\"",
        ]
        for identifier in identifiers {
            guard let found = body.range(of: ".accessibilityIdentifier(" + identifier + ")") else {
                XCTFail("no item \(identifier) in startOfYearItems")
                continue
            }
            let before: String = String(body[..<found.lowerBound]).trimmingCharacters(in: .whitespacesAndNewlines)
            let lastLine: Substring = before.split(separator: "\n").last ?? ""
            XCTAssertEqual(
                lastLine.trimmingCharacters(in: .whitespaces), ".disabled(reason != nil)",
                "the item \(identifier) is greyed by the one reason"
            )
        }
    }

    /// The deploy's line is no longer shown directly in the section menu's
    /// group: only the function answers it, so the rename line can take its
    /// place.
    func testTheDeployLineIsNotShownBesideTheReason() throws {
        let body: String = try FolderRenameGreysRowMenuTests.startOfYearItemsBody()
        XCTAssertFalse(body.contains("CourseActivity.availableOnceDeployCompleted"), body)
    }

    // MARK: - Functions: helpers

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
