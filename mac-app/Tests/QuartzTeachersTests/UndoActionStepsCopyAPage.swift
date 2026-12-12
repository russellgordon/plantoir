import XCTest
@testable import QuartzTeachers

/// U4d-1 of #899: Copy a Page, recorded from the real code
/// (`CoursePageCopier.copying`, the call `CopyPageSheet` makes) into
/// `undo-action-steps.json`, after Import for Reference.
///
/// One copy of last year's `Recursion`, which shows `Loops` inside it and
/// embeds one picture, into a course that has a Media folder: one step of
/// three new files (`writeFile` with no before), made by the sheet.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `copyAPage`: two pages and one picture, each a new file.
    func recordTheCopyAPageActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let builder: CoursePageCopyTests = CoursePageCopyTests()
        builder.scratch = root
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let source: CopyCourseFacts = try builder.makeCourse(
            at: courses.appendingPathComponent("ICS4U-2025"),
            code: "ICS4U-2025",
            sections: [1],
            sharedFolders: ["Concepts"],
            pages: [
                ("Concepts/Recursion.md", "# Recursion\n![[Loops]]\n![[one.png]]\n"),
                ("Concepts/Loops.md", "Loops repeat work.\n"),
            ],
            media: [("one.png", "PICTURE")]
        )
        let destination: CopyCourseFacts = try builder.makeCourse(
            at: courses.appendingPathComponent("ICS4U"),
            code: "ICS4U",
            sections: [1, 2],
            sharedFolders: ["Concepts"],
            pages: [],
            media: []
        )
        var request: CoursePageCopyRequest = CoursePageCopyRequest(
            source: source,
            page: CopyablePage(folderName: "Concepts", fileName: ExactName("Recursion.md")),
            destination: destination,
            destinationFolderName: "Concepts"
        )
        request.alsoCopiesLinkedPages = true
        let recorded: Recorded = try await record("copyAPage", root: root) {
            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(request)
            XCTAssertEqual(outcome.pagesCreated.count, 2, "copyAPage: \(outcome.skipped)")
            XCTAssertEqual(outcome.mediaCreated, 1)
        }
        return [recorded]
    }
}
