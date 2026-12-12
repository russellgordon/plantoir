import XCTest
@testable import QuartzTeachers

/// U4c-10 of #899: Keep a Copy for Reference lands the copy as ONE step
/// through U4c-9's landing (`ReferenceShelfStore.landAsOneStep`): the staged
/// copy (copied, its site markers released, marked and locked, all inside
/// the hidden staged folder, none of it a step) taken in at
/// `courses/<folder>`, with its shelf arrival with no group. The live course
/// it was copied from is never written: not by the copy, not by the release
/// of site markers, not by the step, not by its Undo or Redo.
///
/// The list is a folder of the test's own, in live mode, so the real door
/// records the step.
extension ReferenceCopierTests {

    // MARK: - Helpers

    /// The list's folder for this test, live; put back at teardown.
    func useAListOfItsOwn() -> URL {
        let listFolder: URL = workingFolderURL.deletingLastPathComponent().appendingPathComponent("list", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        addTeardownBlock {
            UndoJournalLocation.folderOverride = nil
            JournaledStep.modeOverride = nil
            ReferenceShelfStore.lockTakenHook = nil
        }
        return listFolder
    }

    /// Every step on the list, oldest first.
    func steps(in listFolder: URL) throws -> [UndoStepRecord] {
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

    /// A shelf file holding one made group and a placement LEFT BEHIND for
    /// the folder name the copy will be given (a course of that name was
    /// removed once), so the arrival with no group changes the shelf.
    func writeShelfWithAStalePlacement(for folderName: String) throws {
        try FileManager.default.createDirectory(
            at: coursesDirectoryURL.appendingPathComponent(".internal"), withIntermediateDirectories: true
        )
        var arrangement: ReferenceShelf.Arrangement = ReferenceShelf.Arrangement()
        arrangement.groups = [ReferenceShelf.MadeGroup(id: "g-00000001", name: "From colleagues")]
        arrangement.placements[folderName] = "g-00000001"
        try ReferenceShelf.encoded(arrangement).write(
            to: ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        )
    }

    /// The live course as it is now, every file's bytes kept, by the
    /// course-folder rule (its built site at the top is not walked).
    func listing(of course: Course) -> UndoTreeReading {
        return UndoTreeReading.read(at: course.directoryURL, rule: .courseFolder, keepingContents: true)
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

    // MARK: - One step

    /// 1. A live course with two sections, one deployed: ONE step, made by
    /// the sheet as `keepACopyForReference`, holding one `createTree` at
    /// `courses/<folder>` and the shelf arrival (one `editJSON` of
    /// `["placements", "<folder>"]`); the copy locked, its markers released
    /// in the copy only. MUST FAIL with the landing replaced by `moveItem`,
    /// or the arrival written outside the step.
    func testKeepACopyIsOneStepWithItsArrival() throws {
        try prepare()
        let listFolder: URL = useAListOfItsOwn()
        let live: Course = try makeLiveCourse(code: "ICS3U", sections: [1, 2])
        // Only section 1 has deployed.
        try FileManager.default.removeItem(
            at: live.directoryURL.appendingPathComponent(".netlify_sites/section2.json")
        )
        try writeShelfWithAStalePlacement(for: "ICS3U-2025")

        try ReferenceCopier.keepACopy(
            of: live, named: "ICS3U-2025", schoolYear: 2025, coursesDirectoryURL: coursesDirectoryURL
        )

        let records: [UndoStepRecord] = try steps(in: listFolder)
        XCTAssertEqual(records.count, 1, "\(records.count) steps, not one")
        let record: UndoStepRecord = try XCTUnwrap(records.last)
        XCTAssertEqual(record.step.course, "ICS3U-2025")
        XCTAssertNil(record.step.section)
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.action?.key, "keepACopyForReference")
        XCTAssertEqual(record.phase, .done)
        var trees: [String] = []
        var shelfKeyPaths: [[String]] = []
        for op in record.step.ops {
            if op.knownKind == .createTree {
                trees.append(op.path ?? "")
            } else if op.knownKind == .editJSON {
                XCTAssertEqual(op.path, ReferenceShelfStore.stepPath)
                shelfKeyPaths.append(op.keyPath ?? [])
            }
        }
        XCTAssertEqual(trees, ["courses/ICS3U-2025"])
        XCTAssertEqual(shelfKeyPaths, [["placements", "ICS3U-2025"]])
        XCTAssertEqual(record.step.ops.count, 2)

        let copyURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
        XCTAssertTrue(ReferenceLock.isLocked(copyURL.appendingPathComponent("section1/index.md")), "the copy is not locked")
        let copyMarkers: [String] = try FileManager.default.contentsOfDirectory(
            atPath: copyURL.appendingPathComponent(".netlify_sites").path
        )
        XCTAssertFalse(copyMarkers.contains("section1.json"), "the copy still points at last year's site")
        XCTAssertTrue(
            FileManager.default.fileExists(atPath: live.directoryURL.appendingPathComponent(".netlify_sites/section1.json").path),
            "the live course's marker was released"
        )
        let arrangement: ReferenceShelf.Arrangement = ReferenceShelfStore.read(inCoursesDirectory: coursesDirectoryURL).arrangement
        XCTAssertNil(arrangement.placements["ICS3U-2025"], "a copy lands by its school year")
        XCTAssertEqual(try leftovers(), [])
    }

    // MARK: - The live course

    /// 2. The live course's listing, every file's bytes included, is the
    /// same before Keep a Copy, after it, after Undo and after Redo. MUST
    /// FAIL with the site markers released on the live course.
    func testTheLiveCourseIsNeverWritten() throws {
        try prepare()
        let listFolder: URL = useAListOfItsOwn()
        let live: Course = try makeLiveCourse(code: "ICS3U", sections: [1, 2])
        try writeShelfWithAStalePlacement(for: "ICS3U-2025")
        let before: UndoTreeReading = listing(of: live)
        XCTAssertNotNil(before.listingSha, "the live course could not be listed")

        try ReferenceCopier.keepACopy(
            of: live, named: "ICS3U-2025", schoolYear: 2025, coursesDirectoryURL: coursesDirectoryURL
        )
        XCTAssertEqual(listing(of: live), before, "Keep a Copy wrote the live course")

        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let workingRoot: URL = workingFolderURL
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertEqual(listing(of: live), before, "Undo wrote the live course")

        XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        XCTAssertEqual(listing(of: live), before, "Redo wrote the live course")
    }

    // MARK: - Undo and Redo

    /// 3. Undo leaves no copy, no `-gone`, no staged folder and the shelf as
    /// it was; Redo makes the copy again (unlocked until upkeep relocks it:
    /// U4c-4's note).
    func testUndoTakesTheCopyAwayAndRedoMakesItAgain() throws {
        try prepare()
        let listFolder: URL = useAListOfItsOwn()
        let live: Course = try makeLiveCourse(code: "ICS3U", sections: [1])
        try writeShelfWithAStalePlacement(for: "ICS3U-2025")
        let shelfURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        let shelfBefore: Data = try Data(contentsOf: shelfURL)

        try ReferenceCopier.keepACopy(
            of: live, named: "ICS3U-2025", schoolYear: 2025, coursesDirectoryURL: coursesDirectoryURL
        )
        let copyURL: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let workingRoot: URL = workingFolderURL

        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: copyURL.path), "the copy is still there")
        XCTAssertEqual(try leftovers(), [])
        // Member by member, as an `editJSON` puts a member back (its layout
        // is the member rule's, not the old bytes).
        let shelfNow: NSDictionary? = try JSONSerialization.jsonObject(with: Data(contentsOf: shelfURL)) as? NSDictionary
        let shelfThen: NSDictionary? = try JSONSerialization.jsonObject(with: shelfBefore) as? NSDictionary
        XCTAssertNotNil(shelfNow)
        XCTAssertEqual(shelfNow, shelfThen, "the shelf is not as it was")

        XCTAssertEqual(journal.redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        XCTAssertTrue(FileManager.default.fileExists(atPath: copyURL.appendingPathComponent("section1/index.md").path))
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: copyURL.appendingPathComponent("course_config.json")
        )
        XCTAssertTrue(configuration.keptForReference)
        XCTAssertEqual(try leftovers(), [])
    }

    // MARK: - Refused

    /// 4. Something arrives at `courses/<folder>` after the up-front check,
    /// by the time the landing runs: refused with `couldNotCopy`, no step to
    /// undo, the live course untouched, the staged folder removed, the shelf
    /// unchanged.
    func testSomethingAtThePlaceAtLandingIsRefusedWhole() throws {
        try prepare()
        let listFolder: URL = useAListOfItsOwn()
        let live: Course = try makeLiveCourse(code: "ICS3U", sections: [1])
        try writeShelfWithAStalePlacement(for: "ICS3U-2025")
        let shelfURL: URL = ReferenceShelfStore.fileURL(inCoursesDirectory: coursesDirectoryURL)
        let shelfBefore: Data = try Data(contentsOf: shelfURL)
        let before: UndoTreeReading = listing(of: live)
        let place: URL = coursesDirectoryURL.appendingPathComponent("ICS3U-2025")
        ReferenceShelfStore.lockTakenHook = {
            try? FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
            try? Data("someone else's\n".utf8).write(to: place.appendingPathComponent("note.md"))
        }

        XCTAssertThrowsError(try ReferenceCopier.keepACopy(
            of: live, named: "ICS3U-2025", schoolYear: 2025, coursesDirectoryURL: coursesDirectoryURL
        )) { error in
            if case .couldNotCopy = error as? ReferenceCopier.Problem {
                return
            }
            XCTFail("not couldNotCopy: \(error)")
        }
        ReferenceShelfStore.lockTakenHook = nil

        for record in try steps(in: listFolder) {
            XCTAssertEqual(record.phase, .failed, "a refused landing left a step to undo")
        }
        let workingRoot: URL = workingFolderURL
        XCTAssertEqual(UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in workingRoot }), .nothingToUndo)
        XCTAssertEqual(try Data(contentsOf: shelfURL), shelfBefore, "the shelf changed")
        XCTAssertEqual(listing(of: live), before, "the live course was written")
        XCTAssertEqual(try String(contentsOf: place.appendingPathComponent("note.md"), encoding: .utf8), "someone else's\n")
        XCTAssertEqual(try leftovers(), [], "the staged folder was left behind")
    }
}
