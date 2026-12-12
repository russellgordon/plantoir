import XCTest
@testable import QuartzTeachers

/// U4c-11 of #899: Import for Reference lands EACH course it brings in as
/// its own ONE step, through U4c-9's landing (`ReferenceShelfStore.landAsOneStep`):
/// the staged course (copied or built, marked and locked inside its hidden
/// staged folder, none of it a step) taken in at `courses/<folder>`, plus its
/// shelf arrival with no group. An import of two courses is two steps, in the
/// order they landed. A refused or stopped course leaves no step.
///
/// The list is a folder of the test's own, in live mode, so the real door
/// records the steps.
@MainActor
final class UndoReferenceImportStepTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")
    var workingFolderURL: URL = URL(fileURLWithPath: "/")
    var coursesDirectoryURL: URL = URL(fileURLWithPath: "/")
    var oldFolderURL: URL = URL(fileURLWithPath: "/")
    var listFolderURL: URL = URL(fileURLWithPath: "/")

    // MARK: - Setting up

    /// A working folder, last year's folder of two courses (ICS3U and
    /// ICS4U), the trail and the list, all under a throwaway root.
    func prepare() throws {
        rootURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("undo-reference-import-\(UUID().uuidString)")
        workingFolderURL = rootURL.appendingPathComponent("workspace")
        coursesDirectoryURL = workingFolderURL.appendingPathComponent("courses")
        oldFolderURL = rootURL.appendingPathComponent("Class Websites")
        listFolderURL = rootURL.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesDirectoryURL, withIntermediateDirectories: true)
        try UndoActionStepsTests.writeOldCourse("ICS3U", in: oldFolderURL.appendingPathComponent("courses"))
        try UndoActionStepsTests.writeOldCourse("ICS4U", in: oldFolderURL.appendingPathComponent("courses"))

        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolderURL
        JournaledStep.modeOverride = .live
        let root: URL = rootURL
        addTeardownBlock {
            MainActor.assumeIsolated {
                ActivityTrail.store = previousStore
                UndoJournalLocation.folderOverride = nil
                JournaledStep.modeOverride = nil
                ReferenceShelfStore.lockTakenHook = nil
                ReferenceLock.clearLock(at: root)
            }
            try? FileManager.default.removeItem(at: root)
        }
    }

    // MARK: - Helpers

    /// A shelf file holding one made group and a placement LEFT BEHIND for
    /// ICS3U-2025 (a course of that name was removed once), so the first
    /// course's arrival with no group changes the shelf.
    func writeShelfWithAStalePlacement() throws {
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [ReferenceShelf.MadeGroup(id: "g-00000001", name: "From colleagues")]
        arrangement.placements["ICS3U-2025"] = "g-00000001"
        try ReferenceShelf.encoded(arrangement).write(
            to: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        )
    }

    /// Imports every course in last year's folder under 2025.
    func importBoth() async throws -> [ReferenceImporter.Outcome] {
        let outcome: ReferenceImportSource.Outcome = ReferenceImportSource.resolve(
            chosen: oldFolderURL, workingFolderURL: workingFolderURL, leavingBehind: ReferenceImporter.leftBehindNames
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
        return await ReferenceImporter.importCourses(
            requests,
            into: coursesDirectoryURL,
            existingFolderNames: [],
            alreadyShelved: [],
            from: source.rootURL,
            progress: { _ in }
        )
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        return try UndoReferenceImportStepTests.steps(in: listFolderURL)
    }

    /// Every step on a list, oldest first.
    static func steps(in listFolder: URL) throws -> [UndoStepRecord] {
        if !FileManager.default.fileExists(atPath: listFolder.path) {
            return []
        }
        let fold: UndoFold = try UndoJournal(folderURL: listFolder).read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The paths of a step's `createTree` ops, in op order.
    static func trees(in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == .createTree {
            result.append(op.path ?? "")
        }
        return result
    }

    /// Checks a step is ONE import of one course: made by the sheet as
    /// `importForReference`, a course step, its one `createTree` at its
    /// folder, closed applied.
    static func assertOneImportStep(_ record: UndoStepRecord, folder: String, file: StaticString = #filePath, line: UInt = #line) {
        XCTAssertEqual(record.step.course, folder, file: file, line: line)
        XCTAssertNil(record.step.section, file: file, line: line)
        XCTAssertEqual(record.step.holds, "course", file: file, line: line)
        XCTAssertEqual(record.step.madeBy, "sheet", file: file, line: line)
        XCTAssertEqual(record.step.action?.key, "importForReference", file: file, line: line)
        XCTAssertEqual(record.phase, .done, file: file, line: line)
        XCTAssertEqual(UndoReferenceImportStepTests.trees(in: record), ["courses/" + folder], file: file, line: line)
    }

    /// The names in the courses folder a landing or its Undo could leave
    /// behind: a `-gone` folder, a staged folder.
    func leftovers() throws -> [String] {
        var result: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: coursesDirectoryURL.path) {
            if name.contains("-gone") || name.hasPrefix(".plantoir-") {
                result.append(name)
            }
        }
        return result
    }

    /// The shelf file, parsed (an `editJSON` puts a member back in the
    /// member rule's layout, so it is compared member by member).
    func parsedShelf() throws -> NSDictionary? {
        let data: Data = try Data(contentsOf: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL))
        return try JSONSerialization.jsonObject(with: data) as? NSDictionary
    }

    // MARK: - Two courses, two steps

    /// 1. An import of two courses from a working folder: two steps, each one
    /// `createTree` at its folder (the first with its arrival, the shelf
    /// holding a placement left for its name), in landing order; both
    /// courses locked at their places. MUST FAIL with `land` keeping
    /// `moveItem`.
    func testAnImportOfTwoCoursesIsTwoStepsInLandingOrder() async throws {
        try prepare()
        try writeShelfWithAStalePlacement()

        let outcomes: [ReferenceImporter.Outcome] = try await importBoth()
        XCTAssertEqual(outcomes.count, 2)

        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 2, "\(records.count) steps, not two")
        guard records.count == 2 else {
            return
        }
        UndoReferenceImportStepTests.assertOneImportStep(records[0], folder: "ICS3U-2025")
        UndoReferenceImportStepTests.assertOneImportStep(records[1], folder: "ICS4U-2025")
        var firstShelfKeyPaths: [[String]] = []
        for op in records[0].step.ops where op.knownKind == .editJSON {
            XCTAssertEqual(op.path, ReferenceShelfStore.stepPath)
            firstShelfKeyPaths.append(op.keyPath ?? [])
        }
        XCTAssertEqual(firstShelfKeyPaths, [["placements", "ICS3U-2025"]])
        XCTAssertEqual(records[1].step.ops.count, 1, "the second course's step holds more than its take-in")

        for folder in ["ICS3U-2025", "ICS4U-2025"] {
            let page: URL = coursesDirectoryURL.appendingPathComponent(folder).appendingPathComponent("section1/index.md")
            XCTAssertTrue(ReferenceLock.isLocked(page), "\(folder) is not locked")
        }
        XCTAssertEqual(try leftovers(), [])
    }

    /// 2. Undo once: only the second course is gone; Undo again: both gone
    /// and the shelf as before the import; Redo twice: both back. MUST FAIL
    /// with both courses planned into one step.
    func testEachUndoTakesBackOneCourse() async throws {
        try prepare()
        try writeShelfWithAStalePlacement()
        let shelfBefore: NSDictionary? = try parsedShelf()

        _ = try await importBoth()

        let journal: UndoJournal = UndoJournal(folderURL: listFolderURL)
        let workingRoot: URL = workingFolderURL
        let first: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
        let second: URL = coursesDirectoryURL.appendingPathComponent("ICS4U-2025")

        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 2))
        XCTAssertTrue(FileManager.default.fileExists(atPath: first.path), "the first course went with the second")
        XCTAssertFalse(FileManager.default.fileExists(atPath: second.path), "the second course is still there")

        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: first.path), "the first course is still there")
        XCTAssertNotNil(shelfBefore)
        XCTAssertEqual(try parsedShelf(), shelfBefore, "the shelf is not as it was before the import")
        XCTAssertEqual(try leftovers(), [])

        XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 2))
        for folder in [first, second] {
            XCTAssertTrue(
                FileManager.default.fileExists(atPath: folder.appendingPathComponent("section1/index.md").path),
                "\(folder.lastPathComponent) is not back"
            )
            let configuration: CourseConfiguration = try CourseConfiguration(
                contentsOf: folder.appendingPathComponent("course_config.json")
            )
            XCTAssertTrue(configuration.keptForReference)
        }
        XCTAssertEqual(try leftovers(), [])
    }

    // MARK: - Refused and stopped

    /// 4. Something arrives at the second course's folder after the up-front
    /// check, by the time its landing runs: no step for it, its staged folder
    /// gone, its "not imported" line written, and the first course landed as
    /// one step. MUST FAIL with a refused landing leaving its staged folder.
    func testARefusedLandingLeavesNoStepAndTheOtherCourseLands() async throws {
        try prepare()
        // A shelf, so the shelf's lock is taken at each landing.
        try writeShelfWithAStalePlacement()
        let place: URL = coursesDirectoryURL.appendingPathComponent("ICS4U-2025")
        let staged: URL = coursesDirectoryURL.appendingPathComponent(ReferenceStaging.stagingName(for: "ICS4U-2025"))
        ReferenceShelfStore.lockTakenHook = {
            // Only once the second course is staged and about to land.
            if FileManager.default.fileExists(atPath: staged.path) && !FileManager.default.fileExists(atPath: place.path) {
                try? FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
                try? Data("someone else's\n".utf8).write(to: place.appendingPathComponent("note.md"))
            }
        }

        let outcomes: [ReferenceImporter.Outcome] = try await importBoth()
        ReferenceShelfStore.lockTakenHook = nil

        XCTAssertEqual(outcomes.count, 2)
        if outcomes.count == 2 {
            guard case .imported = outcomes[0] else {
                return XCTFail("the first course was not imported: \(outcomes)")
            }
            guard case .notImported(let course, _) = outcomes[1] else {
                return XCTFail("the second course was not refused: \(outcomes)")
            }
            XCTAssertEqual(course, "ICS4U")
        }
        var made: [UndoStepRecord] = []
        for record in try steps() where record.phase != .failed {
            made.append(record)
        }
        XCTAssertEqual(made.count, 1, "\(made.count) steps to undo, not one")
        if let only = made.first {
            UndoReferenceImportStepTests.assertOneImportStep(only, folder: "ICS3U-2025")
        }
        XCTAssertEqual(try String(contentsOf: place.appendingPathComponent("note.md"), encoding: .utf8), "someone else's\n")
        XCTAssertEqual(try leftovers(), [], "the refused course's staged folder was left behind")
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: true).contains("could not import ICS4U for reference"),
            "the refused course left no line on the trail"
        )
    }

    /// 5. A stopped import: no step for the course that was being staged,
    /// and nothing at its place.
    func testAStoppedImportLeavesNoStep() async throws {
        try prepare()
        let outcome: ReferenceImportSource.Outcome = ReferenceImportSource.resolve(
            chosen: oldFolderURL, workingFolderURL: workingFolderURL, leavingBehind: ReferenceImporter.leftBehindNames
        )
        guard case .found(let source) = outcome else {
            return XCTFail("last year's folder was refused: \(outcome)")
        }
        let found: ReferenceImportSource.FoundCourse = try XCTUnwrap(source.courses.first)
        let coursesDirectoryURL: URL = self.coursesDirectoryURL
        let sourceRoot: URL = source.rootURL

        // Cancelled before it can run: the copy checks before every file.
        let run: Task<[ReferenceImporter.Outcome], Never> = Task { @MainActor in
            return await ReferenceImporter.importCourses(
                [ReferenceImporter.Request(course: found, schoolYear: 2025)],
                into: coursesDirectoryURL,
                existingFolderNames: [],
                alreadyShelved: [],
                from: sourceRoot,
                progress: { _ in }
            )
        }
        run.cancel()
        let outcomes: [ReferenceImporter.Outcome] = await run.value

        XCTAssertEqual(outcomes, [ReferenceImporter.Outcome.stopped])
        XCTAssertEqual(try steps().count, 0, "a stopped import left a step")
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: coursesDirectoryURL.appendingPathComponent(found.courseCode + "-2025").path
        ))
        XCTAssertEqual(try leftovers(), [])
    }
}

// MARK: - The two older routes land as one step too

/// 3. An older-layout import lands as one step (the smallest fixture
/// `OlderLayoutImportTests` makes).
extension OlderLayoutImportTests {

    // MARK: - Functions

    func testAnOlderLayoutImportIsOneStep() async throws {
        try prepare()
        let listFolder: URL = rootURL.appendingPathComponent("list", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        addTeardownBlock {
            UndoJournalLocation.folderOverride = nil
            JournaledStep.modeOverride = nil
        }
        let made: (classURL: URL, sharedURL: URL) = try makeICS3U()

        let imported: (outcome: ReferenceImporter.Outcome, courseURL: URL) = try await importTheClass(made.classURL)

        let records: [UndoStepRecord] = try UndoReferenceImportStepTests.steps(in: listFolder)
        XCTAssertEqual(records.count, 1, "\(records.count) steps, not one")
        if let only = records.first {
            UndoReferenceImportStepTests.assertOneImportStep(only, folder: imported.courseURL.lastPathComponent)
        }
    }
}

/// 3. A website-checkout import lands as one step (the smallest fixture
/// `QuartzCheckoutImportTests` makes).
extension QuartzCheckoutImportTests {

    // MARK: - Functions

    func testAWebsiteCheckoutImportIsOneStep() async throws {
        try prepare()
        let listFolder: URL = rootURL.appendingPathComponent("list", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        addTeardownBlock {
            UndoJournalLocation.folderOverride = nil
            JournaledStep.modeOverride = nil
        }
        let websiteURL: URL = try makeWebsite(at: rootURL.appendingPathComponent("Documents/2024-25/ICS3U/S1"))

        let imported: (outcome: ReferenceImporter.Outcome, courseURL: URL) = try await importTheTicked(websiteURL)

        let records: [UndoStepRecord] = try UndoReferenceImportStepTests.steps(in: listFolder)
        XCTAssertEqual(records.count, 1, "\(records.count) steps, not one")
        if let only = records.first {
            UndoReferenceImportStepTests.assertOneImportStep(only, folder: imported.courseURL.lastPathComponent)
        }
    }
}
