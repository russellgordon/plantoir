import XCTest
@testable import QuartzTeachers

/// U4d-10a of #899: one press of a Site Health repair, recorded from the
/// real code (`SiteHealthRepair.outcome(ofRepairing:in:occasion:)`, the call
/// `SectionDetailView` makes) into `undo-action-steps.json`, after the
/// figure add-ons.
///
/// A course missing its `Media` folder and section 1's front page, both put
/// back in one press: one step of the made folder (`createTree`) and the
/// new front page (`writeFile` with no before), made by the sheet.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `repairSiteHealth`: one made folder and one new page.
    @MainActor
    func recordTheSiteHealthRepairActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let classes: URL = courseURL.appendingPathComponent("section1/All Classes/index.md")
        try FileManager.default.createDirectory(at: classes.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("---\ntitle: All Classes\n---\n".utf8).write(to: classes)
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
        var findings: [SiteHealthFinding] = []
        for name in ["mediaFolderMissing", "sectionIndexMissing"] {
            findings.append(SiteHealthFinding(
                name: name, sentence: "Something is wrong.", detail: "More about it.",
                fixable: true, course: "ICS3U", section: 1
            ))
        }
        let recorded: Recorded = try await record("repairSiteHealth", root: root) {
            _ = SiteHealthRepair.outcome(ofRepairing: findings, in: course)
        }
        return [recorded]
    }
}
