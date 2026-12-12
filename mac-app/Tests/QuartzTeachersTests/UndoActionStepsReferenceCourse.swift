import XCTest
@testable import QuartzTeachers

/// U4c-9 of #899: a reference course made in the New Course wizard,
/// recorded from the real code into `undo-action-steps.json`, after the
/// Reference Courses shelf's group changes.
///
/// Setup itself needs the container (`ReferenceCreationTests` says why), so
/// the recording runs the wizard's own preparation and finish around it
/// (`ReferenceCreation.prepare`, then `ReferenceCreation.finish`, which
/// lands the course and its shelf arrival through
/// `ReferenceShelfStore.landAsOneStep`), with the files setup would write
/// put into the staged folder by the test. The entry is named
/// `newCourseForReference` beside U4c-7's `newCourse`; its action key is
/// `newCourse`, because the teacher chose New Course (ruling 5 of
/// 2026-12-11).
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `newCourseForReference`: one `editJSON` of the shelf's
    /// `["placements", "ICS3U-2026"]` and one `createTree` at
    /// `courses/ICS3U-2026`, the course locked, made by the wizard.
    func recordTheReferenceCourseActions() async throws -> [Recorded] {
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
        try ReferenceShelf.encoded(arrangement).write(to: ReferenceShelfStore.fileURL(inCoursesDirectory: courses))

        recorded.append(try await record("newCourseForReference", root: root) {
            let prepared: ReferenceCreation.Prepared = try ReferenceCreation.prepare(
                configuration: [
                    "course_code": "ICS3U",
                    "course_name": "Introduction to Computer Science",
                    "section_numbers": [1],
                    "num_sections": 1,
                ],
                schoolYear: 2026, coursesDirectoryURL: courses, existingFolderNames: [], shelved: [],
                madeGroupID: "g-0000c0de"
            )
            try UndoActionStepsTests.writeWhatSetUpWrites(into: prepared.stagingURL)
            try Data("---\ntitle: Variables\n---\nA ready-made page.\n".utf8)
                .write(to: prepared.stagingURL.appendingPathComponent("Concepts/Variables.md"))
            let made: ReferenceCopier.Made = try ReferenceCreation.finish(
                prepared, setupSucceeded: true, wasStopped: false,
                transcript: "📖 \(ReferenceCreation.pagesInstalledMarker): 1 page",
                madeBy: NewCourseCreator.referenceCourseMaker
            )
            XCTAssertEqual(made.folderName, "ICS3U-2026")
        })

        return recorded
    }
}
