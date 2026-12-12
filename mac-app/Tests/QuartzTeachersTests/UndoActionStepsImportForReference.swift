import XCTest
@testable import QuartzTeachers

/// U4c-11 of #899: Import for Reference, recorded from the real code
/// (`ReferenceImporter.importCourses`, the call the sheet makes) into
/// `undo-action-steps.json`, after Keep a Copy.
///
/// One import of two courses from last year's folder is two steps, in the
/// order they landed. The shelf holds a placement left behind for the first
/// course's folder name, so its arrival with no group clears it; the second
/// course's folder name has none, so its step is the take-in alone.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `importForReference` (ICS3U-2025: one `editJSON` of the shelf's
    /// `["placements", "ICS3U-2025"]`, then one `createTree`) and
    /// `importForReferenceSecondCourse` (ICS4U-2025: one `createTree`), both
    /// made by the sheet with the action `importForReference`.
    func recordTheImportForReferenceActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        addTeardownBlock {
            TemporaryFolders.unlockAndRemove(root)
        }
        let trailFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-action-import-trail-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: trailFolder, withIntermediateDirectories: true)
        TemporaryFolders.removeWhenThisTestEnds(trailFolder)
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)

        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courses.appendingPathComponent(".internal", isDirectory: true), withIntermediateDirectories: true
        )
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [ReferenceShelf.MadeGroup(id: "g-0000c0de", name: "From colleagues")]
        arrangement.placements["ICS3U-2025"] = "g-0000c0de"
        try ReferenceShelf.encoded(arrangement).write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: courses))

        // Last year's folder, outside the working folder.
        let oldFolder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-action-import-source-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(oldFolder)
        try UndoActionStepsTests.writeOldCourse("ICS3U", in: oldFolder.appendingPathComponent("courses"))
        try UndoActionStepsTests.writeOldCourse("ICS4U", in: oldFolder.appendingPathComponent("courses"))

        let outcome: ReferenceImportSource.Outcome = ReferenceImportSource.resolve(
            chosen: oldFolder, workingFolderURL: root, leavingBehind: ReferenceImporter.leftBehindNames
        )
        guard case .found(let source) = outcome else {
            XCTFail("last year's folder was refused: \(outcome)")
            return []
        }
        var requests: [ReferenceImporter.Request] = []
        for course in source.courses {
            requests.append(ReferenceImporter.Request(course: course, schoolYear: 2025))
        }
        XCTAssertEqual(requests.count, 2)

        return try await recordSteps(["importForReference", "importForReferenceSecondCourse"], root: root) {
            let outcomes: [ReferenceImporter.Outcome] = await ReferenceImporter.importCourses(
                requests,
                into: courses,
                existingFolderNames: [],
                alreadyShelved: [],
                from: source.rootURL,
                progress: { _ in }
            )
            XCTAssertEqual(outcomes.count, 2)
            for outcome in outcomes {
                guard case .imported = outcome else {
                    return XCTFail("a course was not imported: \(outcomes)")
                }
            }
        }
    }

    /// A small course in last year's folder: one section page, one concept
    /// page and its settings.
    static func writeOldCourse(_ code: String, in coursesFolder: URL) throws {
        let courseURL: URL = coursesFolder.appendingPathComponent(code, isDirectory: true)
        let files: [(path: String, text: String)] = [
            ("section1/index.md", "# \(code), section 1\n"),
            ("Concepts/Loops.md", "A loop repeats work.\n"),
        ]
        for file in files {
            let url: URL = courseURL.appendingPathComponent(file.path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try file.text.write(to: url, atomically: true, encoding: .utf8)
        }
        let values: [String: Any] = [
            "course_code": code,
            "course_name": "Last year's \(code)",
            "section_numbers": [1],
            "num_sections": 1,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: values, options: [.sortedKeys])
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
    }
}
