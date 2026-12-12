import XCTest
@testable import QuartzTeachers

/// U4d-2 of #899: Add Section, recorded from the real code
/// (`SectionAdder.addSection`, the call `AddSectionSheet` makes) into
/// `undo-action-steps.json`, after Copy a Page.
///
/// Section 2 added to a course with section 1 (its landing page and one
/// class page) and one course-level page carrying section 1's keys: one
/// step of the new section's folder (`createTree`), the course-level page
/// given its keys (`writeFile`) and the section numbers (`editJSON`),
/// made by the sheet.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `addSection`: one made folder, one page given keys, the settings.
    @MainActor
    func recordTheAddSectionActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let pages: [(String, String)] = [
            ("section1/index.md", "---\ntitle: Grade 11 Introduction to Computer Science, Section 1\n"
                + "created: 2026-08-10T14:30:00.000-0400\npublish: true\n---\n# Most Recent Class\n"),
            ("section1/All Classes/Unit 1, Day 1.md", "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n"),
            ("Concepts/Loops.md", "---\ntitle: Loops\ncreatedSection1: 2026-09-08T07:00:00.000-0400\n"
                + "publishForSection1: false\n---\nBody.\n"),
        ]
        for (path, text) in pages {
            let url: URL = courseURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        let course: Course = Course(
            code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)
        )
        let recorded: Recorded = try await record("addSection", root: root) {
            try SectionAdder.addSection(2, to: course, created: "2026-09-08T07:00:00.000-0400")
        }
        return [recorded]
    }
}
