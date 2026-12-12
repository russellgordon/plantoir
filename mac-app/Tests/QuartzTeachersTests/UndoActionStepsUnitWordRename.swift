import XCTest
@testable import QuartzTeachers

/// U4d-3 of #899: the unit-word rename, recorded from the real code
/// (`UnitWordRenamer.rename`, which carries out the plan as the sheet's
/// `carryOut` does) into `undo-action-steps.json`, after Add Section.
///
/// "Unit" renamed to "Module" in a course with one class page in section 1
/// and a shared page linking at it: one step of the page's move to its new
/// name, its new title named at the new name after the move, the shared
/// page's link, and `unit_word` (`editJSON`), made by the sheet.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `renameUnitWord`: one move, the page's new text, a link, the word.
    @MainActor
    func recordTheUnitWordRenameActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let coursesURL: URL = root.appendingPathComponent("courses", isDirectory: true)
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
        let pages: [(String, String)] = [
            ("section1/All Classes/Unit 1, Day 1.md", "---\ntitle: Unit 1, Day 1\npublish: true\n---\n## Agenda\n"),
            ("Concepts/Loops.md", "---\ntitle: Loops\n---\nTaught in [[Unit 1, Day 1]].\n"),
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
            "shared_folders": ["Concepts"],
            "per_section_files": [],
        ]
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        let course: Course = Course(
            code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)
        )
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        let recorded: Recorded = try await record("renameUnitWord", root: root) {
            try await UnitWordRenamer.rename(plan, in: course, coursesDirectoryURL: coursesURL)
        }
        return [recorded]
    }
}
