import XCTest
@testable import QuartzTeachers

/// A box `withObservationTracking`'s `@Sendable` change handler can write to.
private final class RenameNoticeBox: @unchecked Sendable {

    // MARK: - Stored properties

    var happened: Bool = false
}

/// The menu bar greys Get Ready for the Start of the Year…, its Undo,
/// Publish Pages That Links Lead To… and Copy a Page… while a Rename Folder
/// holds the selected course (#1067, Russell 2026-12-07: "Yes, grey them
/// too."). The rule itself is replayed from the contract by
/// `SubjectMenuRulesTests`; this class judges the FACT the sidebar hands it:
/// `folderRenameUnderWay` is read off the rename's own claim, so it follows
/// `CourseActivity.store` (observable) and turns off the moment the claim ends.
@MainActor
final class FolderRenameGreysMenuBarTests: XCTestCase {

    // MARK: - Functions: set up

    override func setUp() async throws {
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
    }

    // MARK: - Functions: the fact

    /// The question the sidebar asks is true while the claim is held and
    /// false again once it ends.
    func testTheRenameFactFollowsTheClaim() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        XCTAssertFalse(workspace.isRenamingAFolder("ICS3U"), "no rename yet")

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(RestoreDuringAFolderRenameTests.claim(workspace))
        XCTAssertTrue(workspace.isRenamingAFolder("ICS3U"), "the claim holds the course")
        XCTAssertTrue(workspace.longChangeIsUnderWay("ICS3U"), "the question the menu bar asks covers a rename")

        CourseActivity.endFolderRename(claim)
        XCTAssertFalse(workspace.isRenamingAFolder("ICS3U"), "live again the moment the rename ends")
    }

    /// The menu bar redraws when the rename begins and when it ends: reading
    /// the fact the sidebar hands it registers a dependency on the claim, so
    /// a change is announced at once. Judged with `withObservationTracking`,
    /// the mechanism SwiftUI itself uses, with no wait and no poll: the
    /// change handler runs synchronously as the claim changes.
    func testReadingTheFactRedrawsWhenTheClaimBeginsAndEnds() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)

        let noticedTheStart: RenameNoticeBox = RenameNoticeBox()
        withObservationTracking {
            _ = workspace.longChangeIsUnderWay("ICS3U")
        } onChange: {
            noticedTheStart.happened = true
        }
        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(RestoreDuringAFolderRenameTests.claim(workspace))
        XCTAssertTrue(noticedTheStart.happened, "the menu bar is told when the rename begins")

        let noticedTheEnd: RenameNoticeBox = RenameNoticeBox()
        withObservationTracking {
            _ = workspace.longChangeIsUnderWay("ICS3U")
        } onChange: {
            noticedTheEnd.happened = true
        }
        CourseActivity.endFolderRename(claim)
        XCTAssertTrue(noticedTheEnd.happened, "the menu bar is told the moment the rename ends")
    }

    /// The sidebar sets the fact from that question, for the selected
    /// course or the selected section's course, beside `deploying`; never
    /// from `structuralHold`, which a preview and an outside assistant also
    /// set and which leaves the four live.
    func testTheSidebarSetsTheFactFromTheRenameItself() throws {
        let sidebar: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("SidebarView.swift"), encoding: .utf8
        )
        let body: String = try XCTUnwrap(
            FolderRenameRefusesLinksAndGetReadyTests.functionBody(
                in: sidebar, startingAt: "var menuCommands: SidebarMenuCommands {"
            )
        )
        let courseBlock: String = try XCTUnwrap(
            FolderRenameRefusesLinksAndGetReadyTests.functionBody(
                in: body, startingAt: "if let course = workspace.selectedCourse {"
            )
        )
        XCTAssertTrue(
            courseBlock.contains("situation.folderRenameUnderWay = workspace.longChangeIsUnderWay(course.code)"),
            "the menu bar's situation reads the rename's claim, and a restore's (#899 u7-23): \(courseBlock)"
        )
    }
}
