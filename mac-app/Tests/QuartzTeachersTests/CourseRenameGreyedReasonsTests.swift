import XCTest
@testable import QuartzTeachers

/// During a course rename, the two greyed places that are not menu items say
/// the course's line too (Russell, 2026-12-12, round 6 Q4: "the same words
/// everywhere"): the hover tip on a section's greyed Preview and Deploy, and
/// the line beside a greyed control in Course Settings. During a Rename
/// folder they keep the folder's line. The reason comes from the one rule
/// the menus use (`SidebarView.renameMenuReason`, #899 pm-5).
@MainActor
final class CourseRenameGreyedReasonsTests: XCTestCase {

    // MARK: - Stored properties

    private let folderPath: String = "/tmp/plantoir-n2b-working-folder"

    // MARK: - Functions

    override func tearDown() {
        CourseActivity.reset()
        super.tearDown()
    }

    /// Preview and Deploy's hover tip. MUST FAIL with the folder's line kept
    /// during a course rename.
    func testPreviewAndDeploySayTheCoursesLineDuringACourseRename() throws {
        let duringACourseRename: String? = SectionDetailView.greyedReason(
            folderReadinessReason: nil, renamingAFolder: true, renamingTheCourse: true
        )
        XCTAssertEqual(duringACourseRename, "Available once the course rename has finished")
        XCTAssertEqual(
            SectionDetailView.deployHelp(folderReadinessReason: duringACourseRename, heldElsewhere: false, courseCode: "ICS3U"),
            "Available once the course rename has finished"
        )
        XCTAssertEqual(
            SectionDetailView.greyedReason(folderReadinessReason: nil, renamingAFolder: true, renamingTheCourse: false),
            CourseActivity.availableOnceTheFolderIsRenamed
        )
        XCTAssertEqual(
            SectionDetailView.greyedReason(folderReadinessReason: "Getting ready", renamingAFolder: true, renamingTheCourse: true),
            "Getting ready"
        )
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(
            contentsOf: views.appendingPathComponent("Section").appendingPathComponent("SectionDetailView.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(
            source.contains("renamingTheCourse: workspace.courseRenameTarget(course.code) != nil"),
            "The section's greyed reason does not ask whether the course itself is being renamed."
        )
    }

    /// The line beside a greyed control, read from the real claims. MUST FAIL
    /// with the folder's line kept during a course rename.
    func testCourseSettingsSaysTheCoursesLineDuringACourseRename() throws {
        let courseRename: CourseActivity.FolderRenameRecord? = CourseActivity.beginCourseRename(
            folderPath: folderPath, from: "ICS3U", to: "ICS4U"
        )
        XCTAssertNotNil(courseRename)
        XCTAssertEqual(
            CourseSettingsView.whyAControlWaitsForTheRename(folderPath: folderPath, courseCode: "ICS3U"),
            "Available once the course rename has finished"
        )
        if let courseRename {
            CourseActivity.endFolderRename(courseRename)
        }
        let folderRename: CourseActivity.FolderRenameRecord? = CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        XCTAssertNotNil(folderRename)
        XCTAssertEqual(
            CourseSettingsView.whyAControlWaitsForTheRename(folderPath: folderPath, courseCode: "ICS3U"),
            CourseActivity.availableOnceTheFolderIsRenamed
        )
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let source: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings").appendingPathComponent("CourseSettingsView.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(
            source.contains("return whyAControlWaitsForTheRename(folderPath: course.workingFolderPath, courseCode: course.code)"),
            "The line beside the Unit word's Rename… does not use the rename's reason."
        )
        XCTAssertFalse(
            source.contains("Text(CourseActivity.availableOnceTheFolderIsRenamed)"),
            "A line in Course Settings still says the folder's line whatever is renamed."
        )
    }
}
