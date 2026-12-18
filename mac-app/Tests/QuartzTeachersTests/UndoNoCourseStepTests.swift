import XCTest
@testable import QuartzTeachers

/// U4c-2 of #899: a change to a file of the working folder that belongs to
/// no course (today `courses/.internal/reference-shelf.json`, the Reference
/// Courses shelf's arrangement) is made through the door as ONE step whose
/// begin has no `course`, no `section` and no `holds`
/// (`undoJournal.stepKeys.holds`); it is recorded, read back, undone and
/// redone exactly as a course's step is, and nothing about it names or
/// depends on a course.
///
/// The planner is `JournaledStep(workingFolder:maker:)`: the working folder
/// is the URL given, never worked out from a course's folder.
@MainActor
final class UndoNoCourseStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var outsideFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var previousHook: (@Sendable (_ action: String, _ course: String, _ section: Int?, _ change: UndoUnrecordedChange, _ why: String) -> Void)?

    static let shelfPath: String = "courses/.internal/reference-shelf.json"

    static let shelfText: String = "{\n  \"groups\" : [],\n  \"placements\" : {},\n  \"version\" : 1\n}\n"

    static let shelfTextAfter: String = "{\n  \"groups\" : [],\n  \"noYearGroupName\" : \"Example courses\",\n  \"placements\" : {},\n  \"version\" : 1\n}\n"

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        previousHook = UndoTrailHook.couldNotRecordLine
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-no-course-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-no-course-\(unique)", isDirectory: true)
        outsideFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-no-course-outside-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses/.internal"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: outsideFolder, withIntermediateDirectories: true)
        try Data(UndoNoCourseStepTests.shelfText.utf8).write(to: shelfURL)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoTrailHook.couldNotRecordLine = previousHook
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: outsideFolder)
    }

    // MARK: - Helpers

    var shelfURL: URL {
        return root.appendingPathComponent(UndoNoCourseStepTests.shelfPath)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// A step with no course giving the group for courses with no school
    /// year a name: one member of the shelf's file, absent before.
    func shelfStep(at url: URL) throws -> JournaledStep {
        let step: JournaledStep = JournaledStep(workingFolder: root, maker: UndoStepMaker.sheet("renameReferenceGroup"))
        let read: Data = try Data(contentsOf: url)
        step.editJSON(
            at: url, read: read,
            members: [(keyPath: ["noYearGroupName"], before: nil, after: UndoJSON.string("Example courses"))],
            leaving: Data(UndoNoCourseStepTests.shelfTextAfter.utf8)
        )
        return step
    }

    /// The shelf's `noYearGroupName` now, or nil when absent.
    func noYearGroupName(at url: URL) throws -> String? {
        let data: Data = try Data(contentsOf: url)
        let object: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        return object["noYearGroupName"] as? String
    }

    func newestRecord() throws -> UndoStepRecord {
        let fold: UndoFold = try journal().read()
        var newest: UndoStepRecord? = nil
        for (_, record) in fold.records {
            if newest == nil || record.step.seq > (newest?.step.seq ?? 0) {
                newest = record
            }
        }
        return try XCTUnwrap(newest)
    }

    /// Catches every "could not record" line: its course, and what became
    /// of the change.
    func catchTheTrail() -> TrailCatch {
        let caught: TrailCatch = TrailCatch()
        UndoTrailHook.couldNotRecordLine = { action, course, section, change, why in
            caught.note(
                line: UndoTrail.couldNotRecordLine(action: action, course: course, section: section, change: change, why: why),
                course: course,
                change: change
            )
        }
        return caught
    }

    /// What the trail hook was given. The hook may run off the test's
    /// thread, so what it was given is kept under a lock (#1094).
    final class TrailCatch: Sendable {

        // MARK: - Stored properties

        private let storedLines: UndoSeam<[String]> = UndoSeam([])

        private let storedCourses: UndoSeam<[String]> = UndoSeam([])

        private let storedChanges: UndoSeam<[UndoUnrecordedChange]> = UndoSeam([])

        // MARK: - Computed properties

        var lines: [String] {
            return storedLines.value
        }

        var courses: [String] {
            return storedCourses.value
        }

        var changes: [UndoUnrecordedChange] {
            return storedChanges.value
        }

        // MARK: - Functions

        /// Keeps one line the hook was given. Each append happens under its
        /// own seam's lock, so two hooks at once lose nothing.
        func note(line: String, course: String, change: UndoUnrecordedChange) {
            storedLines.change { (all: inout [String]) -> Void in
                all.append(line)
            }
            storedCourses.change { (all: inout [String]) -> Void in
                all.append(course)
            }
            storedChanges.change { (all: inout [UndoUnrecordedChange]) -> Void in
                all.append(change)
            }
        }
    }

    // MARK: - Functions

    /// The step is made: the file holds the new member, and the step read
    /// back from the list has no `course`, no `section` and no `holds`, and
    /// ONE `editJSON` op named relative to the working folder given. MUST
    /// FAIL with the begin given `holds: "course"`, and with the working
    /// folder worked out as a course folder's grandparent.
    func testAShelfChangeIsOneStepWithNoCourseNoSectionAndNoHolds() throws {
        let step: JournaledStep = try shelfStep(at: shelfURL)

        try step.make()

        XCTAssertEqual(try noYearGroupName(at: shelfURL), "Example courses")
        let record: UndoStepRecord = try newestRecord()
        XCTAssertEqual(try journal().read().records.count, 1)
        XCTAssertNil(record.step.course, "a step with no course carries no course")
        XCTAssertNil(record.step.section, "a step with no course carries no section")
        XCTAssertNil(record.step.holds, "a step with no course takes no course's or section's lease")
        XCTAssertEqual(record.step.action?.key, "renameReferenceGroup")
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertEqual(record.step.ops.first?.knownKind, .editJSON)
        XCTAssertEqual(record.step.ops.first?.path, UndoNoCourseStepTests.shelfPath)
        XCTAssertEqual(record.step.ops.first?.keyPath, ["noYearGroupName"])
        XCTAssertNil(record.step.ops.first?.valueBefore)
    }

    /// Undo, then Redo, through the list's own calls: the file as before
    /// (the member absent again), then as after.
    func testAShelfChangeIsUndoneAndRedoneLikeAnyStep() throws {
        try shelfStep(at: shelfURL).make()

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        XCTAssertNil(try noYearGroupName(at: shelfURL), "Undo takes the member back to absent")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }), .redone(seq: 1))
        XCTAssertEqual(try noYearGroupName(at: shelfURL), "Example courses")
    }

}
