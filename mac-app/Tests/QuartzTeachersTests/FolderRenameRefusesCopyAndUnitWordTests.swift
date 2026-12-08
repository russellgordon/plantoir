import XCTest
@testable import QuartzTeachers

/// While a Rename folder's claim holds a course, Copy a Page INTO that course
/// and Rename Unit Word of that course are refused before anything is
/// planned to be written, backed up or written, with
/// `CourseActivity.folderRenameIsUnderWay(course:)`; the rename is asked
/// before the deploy or busy question at each place (#1065, the Mac half of
/// #899's ruling of 2026-12-06).
///
/// Every claim is taken in `CourseActivity` exactly as the rename sheet takes
/// it, on a scratch working folder this class makes and removes.
@MainActor
final class FolderRenameRefusesCopyAndUnitWordTests: XCTestCase {

    // MARK: - Stored properties

    var scratchFolderURL: URL?

    // MARK: - Functions: set up

    override func setUp() async throws {
        CourseActivity.reset()
        let made: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("FolderRenameRefuses-\(UUID().uuidString)")
        try FileManager.default.createDirectory(
            at: made.appendingPathComponent("courses/ICS3U"), withIntermediateDirectories: true
        )
        scratchFolderURL = made
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        if let scratchFolderURL {
            try? FileManager.default.removeItem(at: scratchFolderURL)
        }
        scratchFolderURL = nil
    }

    // MARK: - Functions: Copy a Page

    /// RED on the tests-first commit, where the destination is asked only
    /// whether it deploys.
    func testCopyAPageIntoACourseBeingRenamedIsRefusedWithTheRenameSentence() throws {
        let folderPath: String = try XCTUnwrap(scratchFolderURL).path
        let destination: Course = try taughtCourseICS3U()
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: destination.displayCode)
        let deploySentence: String = CopyPageWording.thatCourseIsDeployingRightNow(course: destination.displayCode)

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        XCTAssertEqual(
            CopyPageSheet.whyTheDestinationWaits(workspacePath: folderPath, destination: destination),
            renameSentence,
            "a rename alone"
        )

        CourseActivity.beginPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(
            CopyPageSheet.whyTheDestinationWaits(workspacePath: folderPath, destination: destination),
            renameSentence,
            "a rename and a deploy: the rename is asked first"
        )

        CourseActivity.endFolderRename(claim)
        XCTAssertEqual(
            CopyPageSheet.whyTheDestinationWaits(workspacePath: folderPath, destination: destination),
            deploySentence,
            "a deploy alone"
        )

        CourseActivity.endPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertNil(
            CopyPageSheet.whyTheDestinationWaits(workspacePath: folderPath, destination: destination),
            "neither"
        )
    }

    /// A GUARD, green on the base once the function exists: the sheet's
    /// refusal asks the function, and `copy()` asks the refusal again before
    /// it backs up or copies.
    func testCopyAPageAsksTheDestinationAgainBeforeItBacksUpOrCopies() throws {
        let source: String = try viewSource("CopyPage/CopyPageSheet.swift")

        let refusalBody: String = try XCTUnwrap(
            FolderRenameRefusesCopyAndUnitWordTests.text(in: source, from: "var refusal: String? {", to: "var canCopy: Bool {"),
            "the sheet no longer has its refusal"
        )
        XCTAssertTrue(refusalBody.contains("CopyPageSheet.whyTheDestinationWaits("), refusalBody)
        XCTAssertFalse(refusalBody.contains("coursePublishIsRunning"), refusalBody)

        let copyBody: String = try XCTUnwrap(
            FolderRenameRefusesCopyAndUnitWordTests.text(in: source, from: "func copy() {", to: "func copyAnother() {"),
            "the sheet no longer has copy()"
        )
        let askAgain: Range<String.Index> = try XCTUnwrap(copyBody.range(of: "if let refusal {"), copyBody)
        let backingUp: Range<String.Index> = try XCTUnwrap(copyBody.range(of: "CoursePageCopier.backingUp("), copyBody)
        let copying: Range<String.Index> = try XCTUnwrap(copyBody.range(of: "CoursePageCopier.copying("), copyBody)
        XCTAssertLessThan(askAgain.lowerBound, backingUp.lowerBound, "asked again before the backup")
        XCTAssertLessThan(askAgain.lowerBound, copying.lowerBound, "asked again before the copy")
    }

    /// RED on the tests-first commit of #1067 M3, where the source is never
    /// asked: a rename that holds the course a page comes FROM refuses the
    /// copy with the rename sentence, naming the source.
    func testCopyAPageOutOfACourseBeingRenamedIsRefusedWithTheRenameSentence() throws {
        let folderPath: String = try XCTUnwrap(scratchFolderURL).path
        let source: Course = try taughtCourseICS3U()
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: source.displayCode)

        let otherClaim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "MPM2D")
        )
        XCTAssertNil(
            CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: source),
            "a rename of another course"
        )
        CourseActivity.endFolderRename(otherClaim)

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        XCTAssertEqual(
            CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: source),
            renameSentence,
            "a rename of the source"
        )

        CourseActivity.endFolderRename(claim)
        XCTAssertNil(
            CopyPageSheet.whyTheSourceWaits(workspacePath: folderPath, source: source),
            "after the rename ends"
        )
    }

    /// RED on the base of #1067 M3: the sheet's refusal asks the source
    /// first, before "no pages to copy", and still asks the destination.
    func testCopyAPageAsksTheSourceFirst() throws {
        let source: String = try viewSource("CopyPage/CopyPageSheet.swift")
        let refusalBody: String = try XCTUnwrap(
            FolderRenameRefusesCopyAndUnitWordTests.text(in: source, from: "var refusal: String? {", to: "var canCopy: Bool {"),
            "the sheet no longer has its refusal"
        )
        let askSource: Range<String.Index> = try XCTUnwrap(
            refusalBody.range(of: "CopyPageSheet.whyTheSourceWaits("), refusalBody
        )
        let noPages: Range<String.Index> = try XCTUnwrap(refusalBody.range(of: "picker.pages.isEmpty"), refusalBody)
        XCTAssertLessThan(askSource.lowerBound, noPages.lowerBound, "the source is asked first")
        XCTAssertTrue(refusalBody.contains("CopyPageSheet.whyTheDestinationWaits("), refusalBody)
    }

    // MARK: - Functions: Rename Unit Word

    /// RED on the tests-first commit, where only `courseIsBusy` is asked.
    func testRenameUnitWordOnACourseBeingRenamedIsRefusedWithTheRenameSentence() throws {
        let folderPath: String = try XCTUnwrap(scratchFolderURL).path
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: "ICS3U")
        let busySentence: String = UnitWordRenameWording.problemBusy(courseCode: "ICS3U")

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        XCTAssertEqual(
            UnitWordRenameSheet.busyProblem(courseCode: "ICS3U", displayCode: "ICS3U", workingFolderPath: folderPath),
            renameSentence,
            "a rename alone"
        )

        CourseActivity.beginPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertEqual(
            UnitWordRenameSheet.busyProblem(courseCode: "ICS3U", displayCode: "ICS3U", workingFolderPath: folderPath),
            renameSentence,
            "a rename and a deploy: the rename is asked first"
        )

        CourseActivity.endFolderRename(claim)
        XCTAssertEqual(
            UnitWordRenameSheet.busyProblem(courseCode: "ICS3U", displayCode: "ICS3U", workingFolderPath: folderPath),
            busySentence,
            "a deploy alone"
        )

        CourseActivity.endPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        XCTAssertNil(
            UnitWordRenameSheet.busyProblem(courseCode: "ICS3U", displayCode: "ICS3U", workingFolderPath: folderPath),
            "neither"
        )
    }

    /// A GUARD: the press of Rename asks `busyProblem` before the sheet
    /// starts renaming, plans, backs up or writes.
    func testRenameUnitWordAsksBeforeAnythingIsWritten() throws {
        let source: String = try viewSource("CourseSettings/UnitWordRenameSheet.swift")
        let body: String = try XCTUnwrap(
            FolderRenameRefusesCopyAndUnitWordTests.text(in: source, from: "func performRename() async {", to: nil),
            "the sheet no longer has performRename()"
        )
        let asked: Range<String.Index> = try XCTUnwrap(body.range(of: "UnitWordRenameSheet.busyProblem("), body)
        let laterSteps: [String] = [
            "isRenaming = true",
            "UnitWordRenamer.plan(",
            "CourseArchiver.backUpCourse(",
            "UnitWordRenamer.carryOut("
        ]
        for step in laterSteps {
            let found: Range<String.Index> = try XCTUnwrap(body.range(of: step), step)
            XCTAssertLessThan(asked.lowerBound, found.lowerBound, "busyProblem is asked before \(step)")
        }
    }

    // MARK: - Functions: helpers

    /// A taught course ICS3U in the scratch folder, as the sheet's source
    /// and destination lists hold it.
    func taughtCourseICS3U() throws -> Course {
        let folderURL: URL = try XCTUnwrap(scratchFolderURL)
        let configuration: CourseConfiguration = CourseConfiguration(
            values: ["course_code": "ICS3U", "section_numbers": [1]],
            lastSavedData: Data()
        )
        return Course(
            code: "ICS3U",
            directoryURL: folderURL.appendingPathComponent("courses/ICS3U"),
            configuration: configuration
        )
    }

    func viewSource(_ relativePath: String) throws -> String {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        return try String(contentsOf: views.appendingPathComponent(relativePath), encoding: .utf8)
    }

    /// The text between `start` and `end` (or the end of the file).
    static func text(in source: String, from start: String, to end: String?) -> String? {
        guard let opening = source.range(of: start) else {
            return nil
        }
        let rest: Substring = source[opening.upperBound...]
        guard let end else {
            return String(rest)
        }
        guard let closing = rest.range(of: end) else {
            return nil
        }
        return String(rest[..<closing.lowerBound])
    }
}
