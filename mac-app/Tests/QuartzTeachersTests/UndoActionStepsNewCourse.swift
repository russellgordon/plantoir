import XCTest
@testable import QuartzTeachers

/// U4c-7 of #899: New Course and Install Example Course recorded from the
/// real code into `undo-action-steps.json`, after the Course Settings
/// actions.
///
/// Setup itself needs the container (`NewCourseCreatorIntegrationTests`
/// says why), so each recording runs the creator's own preparation and
/// finish around it (`prepareTheStagedCourse` or `claimForTheExample`, then
/// `finishTheRun`, which lands the course through `land`), with the files
/// setup would write put into the staged folder by the test.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `newCourse` (one `createTree` at `courses/ICS3U`, its settings
    /// written by the preparation) and `installExampleCourse` (one
    /// `createTree` at the code the run named).
    func recordTheNewCourseActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []

        let newRoot: URL = try UndoActionStepsTests.settingsRoot()
        let newCourses: URL = newRoot.appendingPathComponent("courses", isDirectory: true)
        try FileManager.default.createDirectory(at: newCourses, withIntermediateDirectories: true)
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
        ]
        recorded.append(try await record("newCourse", root: newRoot) {
            let preparation: NewCourseCreator.Preparation = NewCourseCreator.prepareTheStagedCourse(
                configuration: configuration, courseCode: "ICS3U", coursesDirectoryURL: newCourses
            )
            guard case .ready(let run) = preparation else {
                return XCTFail("newCourse: not prepared: \(preparation)")
            }
            try UndoActionStepsTests.writeWhatSetUpWrites(into: run.stagingURL)
            let finished: NewCourseCreator.Finished = NewCourseCreator.finishTheRun(
                run, setupSucceeded: true, wasStopped: false, landsAs: "ICS3U", action: "newCourse",
                trailLine: { landedCode in
                    return "created \(landedCode) with empty folders"
                }
            )
            XCTAssertEqual(finished, .landed("ICS3U"))
        })

        let exampleRoot: URL = try UndoActionStepsTests.settingsRoot()
        let exampleCourses: URL = exampleRoot.appendingPathComponent("courses", isDirectory: true)
        try FileManager.default.createDirectory(at: exampleCourses, withIntermediateDirectories: true)
        recorded.append(try await record("installExampleCourse", root: exampleRoot) {
            let preparation: NewCourseCreator.Preparation = NewCourseCreator.claimForTheExample(
                coursesDirectoryURL: exampleCourses
            )
            guard case .ready(let run) = preparation else {
                return XCTFail("installExampleCourse: not claimed: \(preparation)")
            }
            try UndoActionStepsTests.writeWhatSetUpWrites(into: run.stagingURL)
            let namedCode: String? = NewCourseCreator.exampleCourseCode(in: "EXAMPLE_COURSE_CODE=EXC2O\n")
            let finished: NewCourseCreator.Finished = NewCourseCreator.finishTheRun(
                run, setupSucceeded: true, wasStopped: false, landsAs: namedCode, action: "installExampleCourse",
                trailLine: { landedCode in
                    return "created \(landedCode) from the ready-made pages written for it"
                }
            )
            XCTAssertEqual(finished, .landed("EXC2O"))
        })

        return recorded
    }

    /// Two pages in two folders, as setup would leave them in the staged
    /// folder.
    static func writeWhatSetUpWrites(into stagingURL: URL) throws {
        let pages: [(path: String, text: String)] = [
            ("section1/index.md", "# Section 1\n"),
            ("Concepts/Loops.md", "A loop repeats work.\n"),
        ]
        for page in pages {
            let url: URL = stagingURL.appendingPathComponent(page.path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try page.text.write(to: url, atomically: true, encoding: .utf8)
        }
    }
}
