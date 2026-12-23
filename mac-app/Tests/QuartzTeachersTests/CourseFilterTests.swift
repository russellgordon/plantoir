import XCTest
@testable import QuartzTeachers

/// The sidebar's filter field.
final class CourseFilterTests: XCTestCase {

    // MARK: - Functions

    @MainActor
    func makeWorkspaceWithCourses() throws -> WorkspaceModel {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        var courses: [Course] = []
        let entries: [(code: String, name: String)] = [
            (code: "ICS3U", name: "Intro to Comp Sci"),
            (code: "MPM2D", name: "Principles of Mathematics"),
            (code: "CODING", name: "Coding Club"),
        ]
        for entry in entries {
            let values: [String: Any] = ["course_code": entry.code, "course_name": entry.name]
            let data: Data = try JSONSerialization.data(withJSONObject: values)
            let configuration: CourseConfiguration = CourseConfiguration(values: values, lastSavedData: data)
            courses.append(
                Course(
                    code: entry.code,
                    directoryURL: URL(fileURLWithPath: "/tmp/courses/\(entry.code)"),
                    configuration: configuration
                )
            )
        }
        workspace.courses = courses
        return workspace
    }

    /// A course with no name is found by the name that is shown for it.
    @MainActor
    func testACourseWithNoNameIsFoundByTheNameShown() throws {
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.courses[0].configuration.courseName = ""
        workspace.filterText = "comp sci"
        XCTAssertEqual(workspace.filteredCourses.count, 1)
        XCTAssertEqual(workspace.filteredCourses.first?.code, "ICS3U")
    }

    @MainActor
    func testEmptyFilterShowsEverything() throws {
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.filterText = "   "
        XCTAssertEqual(workspace.filteredCourses.count, 3)
    }

    @MainActor
    func testFilterMatchesCodeCaseInsensitively() throws {
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.filterText = "ics3"
        XCTAssertEqual(workspace.filteredCourses.map(\.code), ["ICS3U"])
    }

    @MainActor
    func testFilterMatchesNamesEvenMidWord() throws {
        // "ics" is inside "Mathematics" — matching names anywhere is
        // deliberate, so a teacher can find a course by subject.
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.filterText = "ics"
        XCTAssertEqual(workspace.filteredCourses.map(\.code), ["ICS3U", "MPM2D"])
    }

    @MainActor
    func testFilterAlsoMatchesTheCourseName() throws {
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.filterText = "club"
        XCTAssertEqual(workspace.filteredCourses.map(\.code), ["CODING"])
    }

    @MainActor
    func testFilterWithNoMatchesShowsNothing() throws {
        let workspace: WorkspaceModel = try makeWorkspaceWithCourses()
        workspace.filterText = "zzz"
        XCTAssertTrue(workspace.filteredCourses.isEmpty)
    }
}

/// Saying so when the filter hides everything.
final class FilterEmptyStateTests: XCTestCase {

    // MARK: - Functions

    @MainActor
    func testAFilterThatMatchesNothingSaysSo() {
        XCTAssertTrue(SidebarView.showsNoFilterMatches(courseCount: 3, matchCount: 0, filterText: "MPM2D"))
    }

    @MainActor
    func testNothingIsSaidWhileTheFilterIsEmpty() {
        XCTAssertFalse(SidebarView.showsNoFilterMatches(courseCount: 3, matchCount: 3, filterText: ""))
        XCTAssertFalse(SidebarView.showsNoFilterMatches(courseCount: 3, matchCount: 0, filterText: "   "),
                       "Spaces are not a search")
    }

    @MainActor
    func testNothingIsSaidWhenThereAreNoCoursesAtAll() {
        // The window's own empty state explains that case, and two messages
        // saying different things about the same emptiness would be worse.
        XCTAssertFalse(SidebarView.showsNoFilterMatches(courseCount: 0, matchCount: 0, filterText: "MPM2D"))
    }

    @MainActor
    func testNothingIsSaidWhileMatchesExist() {
        XCTAssertFalse(SidebarView.showsNoFilterMatches(courseCount: 3, matchCount: 1, filterText: "ICS"))
    }
}
