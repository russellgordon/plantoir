import XCTest
@testable import QuartzTeachers

/// U4d-5 of #899: a preview's step (action key `preview`, U7g's title Undo
/// Preview, U4d-5b2), recorded from the real code
/// (`PreviewSettingsStep.land(line:file:in:by:)`, which the Preview button's
/// and the assistant's runner hand the build's `PLANTOIR_PREFLIGHT_CHANGES:`
/// line and the run's report file to, U4d-P2) into `undo-action-steps.json`, after the unit-word rename.
///
/// Two recordings: a course whose build found a `Quizzes` folder and gave an
/// excluded folder its note (one step of the settings' two members,
/// `editJSON`, and the folder's page, a write planned from the bytes the
/// build read); and a front page dated and its title quoted in one preview
/// (U4d-5b2: one page, both changes, one splice).
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `preview`: two settings members and one folder note; then
    /// `previewDatedAndQuoted`: a front page dated and quoted.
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
        let file: URL = try UndoActionStepsTests.previewReportFile(report)
        let line: String = try UndoActionStepsTests.previewReportLine(for: file)
        let course: Course = Course(
            code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL)
        )
        let recorded: Recorded = try await record("preview", root: root) {
            let made: Bool = PreviewSettingsStep.land(
                line: line, file: file, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey)
            ) != nil
            XCTAssertTrue(made, "the preview's found folders made no step")
        }
        let dated: Recorded = try await recordTheFrontPageDatedAndQuoted(root: root, course: course)
        return [recorded, dated]
    }

    /// A front page whose unquoted title reads wrong and whose date differs
    /// from its class's: the build reports one entry for it, a splice from
    /// the bytes it read to the text both passes leave.
    @MainActor
    func recordTheFrontPageDatedAndQuoted(root: URL, course: Course) async throws -> Recorded {
        let frontPage: String = "---\ntitle: Week 1: Loops\ndate: 2026-09-10\n---\nWelcome back.\n"
        let frontURL: URL = course.directoryURL.appendingPathComponent("section1/index.md")
        try FileManager.default.createDirectory(at: frontURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(frontPage.utf8).write(to: frontURL)
        let removed: String = "Week 1: Loops\ndate: 2026-09-10"
        let report: [String: Any] = [
            "pages": [
                [
                    "path": "section1/index.md",
                    "readSha": PreviewSettingsStep.sha256Hex(Data(frontPage.utf8)),
                    "from": "---\ntitle: ".utf8.count,
                    "remove": removed.utf8.count,
                    "insert": "\"Week 1: Loops\"\ndate: 2026-09-12",
                ],
            ],
        ]
        let file: URL = try UndoActionStepsTests.previewReportFile(report)
        let line: String = try UndoActionStepsTests.previewReportLine(for: file)
        return try await record("previewDatedAndQuoted", root: root) {
            let made: Bool = PreviewSettingsStep.land(
                line: line, file: file, in: course, by: UndoStepMaker.sheet(PreviewSettingsStep.actionKey)
            ) != nil
            XCTAssertTrue(made, "the preview's dated and quoted front page made no step")
        }
    }

    /// Writes a preview's report as the build writes its file (U4d-P1), in
    /// a folder outside the recording's working folder, as the builds
    /// folder is.
    static func previewReportFile(_ report: [String: Any]) throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-action-steps-builds-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let file: URL = folder.appendingPathComponent(".preflight-changes-" + UUID().uuidString + ".json")
        let json: Data = try JSONSerialization.data(withJSONObject: report, options: [.sortedKeys])
        try json.write(to: file)
        return file
    }

    /// The line the build prints for `file`: its SHA-256 only.
    static func previewReportLine(for file: URL) throws -> String {
        let bytes: Data = try Data(contentsOf: file)
        return PreviewSettingsStep.markerPrefix + " {\"sha256\": \"" + PreviewSettingsStep.sha256Hex(bytes) + "\"}"
    }
}
