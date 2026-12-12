import XCTest
@testable import QuartzTeachers

/// U4c-10 of #899: Keep a Copy for Reference, recorded from the real code
/// (`ReferenceCopier.keepACopy`, the call the sheet makes) into
/// `undo-action-steps.json`, after the wizard's reference course.
///
/// The live course has one section that has deployed (a site marker in
/// `.netlify_sites`), and the shelf holds a placement left behind for the
/// folder name the copy is given, so the arrival with no group clears it.
/// The moment is fixed, so the released marker's name is the same on every
/// run.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `keepACopyForReference`: one `editJSON` of the shelf's
    /// `["placements", "ICS3U-2025"]` and one `createTree` at
    /// `courses/ICS3U-2025`, the copy locked and its marker released in the
    /// copy only, made by the sheet.
    func recordTheKeepACopyActions() async throws -> [Recorded] {
        var recorded: [Recorded] = []

        let root: URL = try UndoActionStepsTests.settingsRoot()
        addTeardownBlock {
            TemporaryFolders.unlockAndRemove(root)
        }
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courses.appendingPathComponent(".internal", isDirectory: true), withIntermediateDirectories: true
        )
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [ReferenceShelf.MadeGroup(id: "g-0000c0de", name: "From colleagues")]
        arrangement.placements["ICS3U-2025"] = "g-0000c0de"
        try ReferenceShelf.encoded(arrangement).write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: courses))

        let liveURL: URL = courses.appendingPathComponent("ICS3U", isDirectory: true)
        let files: [(path: String, text: String)] = [
            ("section1/index.md", "# Section 1\n"),
            ("Concepts/Loops.md", "A loop repeats work.\n"),
            (".netlify_sites/section1.json", "{\"site_id\": \"real-site\"}\n"),
        ]
        for file in files {
            let url: URL = liveURL.appendingPathComponent(file.path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try file.text.write(to: url, atomically: true, encoding: .utf8)
        }
        let values: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "deploy_target": "netlify",
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.sortedKeys])
        try data.write(to: liveURL.appendingPathComponent("course_config.json"))
        let live: Course = Course(
            code: "ICS3U", directoryURL: liveURL, configuration: CourseConfiguration(values: values, lastSavedData: data)
        )
        let moment: Date = Date(timeIntervalSince1970: 1_756_728_000)

        recorded.append(try await record("keepACopyForReference", root: root) {
            let made: ReferenceCopier.Made = try ReferenceCopier.keepACopy(
                of: live, named: "ICS3U-2025", schoolYear: 2025, coursesDirectoryURL: courses, at: moment
            )
            XCTAssertEqual(made.folderName, "ICS3U-2025")
        })

        return recorded
    }
}
