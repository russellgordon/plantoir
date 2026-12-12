import XCTest
@testable import QuartzTeachers

/// U4d-5 of #899: a preview's found folders, recorded from the real code
/// (`PreviewSettingsStep.land(line:in:by:)`, which the Preview button's and
/// the assistant's runner hand the build's `PLANTOIR_PREFLIGHT_CHANGES:`
/// line to) into `undo-action-steps.json`, after the unit-word rename.
///
/// A course whose build found a `Quizzes` folder and gave an excluded
/// folder its note: one step of the settings' two members (`editJSON`)
/// and the folder's page (a write planned from the bytes the build read).
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `previewFoundFolders`: two settings members and one folder note.
    @MainActor
    func recordThePreviewFoundFoldersActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let courseURL: URL = root.appendingPathComponent("courses/ICS3U", isDirectory: true)
        let page: String = "---\ntitle: Old Tests\n---\nKept for me.\n"
        let pageURL: URL = courseURL.appendingPathComponent("Old Tests/index.md")
        try FileManager.default.createDirectory(at: pageURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(page.utf8).write(to: pageURL)
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "shared_folders": ["Concepts"],
            "expandable": ["Concepts"],
        ]
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        let report: [String: Any] = [
            "config": [
                "readSha": PreviewSettingsStep.sha256Hex(data),
                "members": [
                    "shared_folders": ["before": ["Concepts"], "after": ["Concepts", "Quizzes"]],
                    "expandable": ["before": ["Concepts"], "after": ["Concepts", "Quizzes"]],
                ] as [String: Any],
            ] as [String: Any],
            "pages": [
                [
                    "path": "Old Tests/index.md",
                    "readSha": PreviewSettingsStep.sha256Hex(Data(page.utf8)),
                    "from": Data(page.utf8).count,
                    "remove": 0,
                    "insert": "\nThis folder is not on the website.\n",
                ],
            ],
        ]
        let json: Data = try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys])
        let line: String = PreviewSettingsStep.markerPrefix + " " + String(decoding: json, as: UTF8.self)
        let course: Course = Course(
            code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)
        )
        let recorded: Recorded = try await record("previewFoundFolders", root: root) {
            let made: Bool = PreviewSettingsStep.land(
                line: line, in: course, by: UndoStepMaker.sheet("previewFoundFolders")
            )
            XCTAssertTrue(made, "the preview's found folders made no step")
        }
        return [recorded]
    }
}
