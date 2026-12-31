import XCTest
@testable import QuartzTeachers

/// #1194: when Plantoir itself changes a page that is as it came, the page is
/// still as it came after, in the same step; one the teacher changed is left
/// (`contracts/file-formats.json` → `pagesAsTheyCame.whoWritesIt`).
///
/// The working folder and its Undo list are in folders of their own.
@MainActor
final class PagesAsTheyCameRenewalTests: XCTestCase {

    // MARK: - Stored properties

    private var root: URL = FileManager.default.temporaryDirectory
    private var listFolder: URL = FileManager.default.temporaryDirectory
    private var previousTrail: ProblemReportStore = ActivityTrail.store

    private static let recordPath: String = "courses/ICS3U/.internal/pages-as-they-came.json"

    private static let loops: String = "---\ntitle: Loops\nprintable: true\n---\n"
        + "First met in [[Unit 1, Day 1]]. Then try [[Tasks/Quiz 1]].\n\n## Curriculum connection\n\n![[A1.1]]\n"

    private static let dayOne: String = PagesAsTheyCameRenewalTests.classPage(1, "See [[Unit 1, Day 1]].")

    // MARK: - Computed properties

    private var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    private var loopsURL: URL {
        return courseURL.appendingPathComponent("Concepts/Loops.md")
    }

    private var recordURL: URL {
        return PagesAsTheyCame.recordURL(inCourseAt: courseURL)
    }

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        CourseActivity.reset()
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("as-they-came-\(UUID().uuidString)", isDirectory: true)
        listFolder = root.appendingPathExtension("list")
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathExtension("trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        if let id = FolderIdentityFile.existingIdentifier(forWorkingFolder: root) {
            try? FileManager.default.removeItem(at: OutsideUndoLists.folderURL(forWorkingFolderID: id))
        }
        for folder in [root, listFolder, root.appendingPathExtension("trail")] {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    private static func classPage(_ day: Int, _ words: String) -> String {
        return "---\ntitle: Unit 1, Day \(day)\npublish: true\ncreated: 2026-09-0\(day)T07:00:00.000-0400\n---\n\(words)\n"
    }

    private func put(_ text: String, at path: String, in folder: URL? = nil) throws {
        let file: URL = (folder ?? courseURL).appendingPathComponent(path)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: file)
    }

    private func digests(of pages: [String]) throws -> Set<String> {
        var found: Set<String> = []
        for page in pages {
            found.insert(try XCTUnwrap(PagesAsTheyCame.digest(of: Data(page.utf8))))
        }
        return found
    }

    /// Gives a course the record of one that came with `pages`.
    private func record(_ pages: [String], in folder: URL? = nil) throws {
        let held: Data = try XCTUnwrap(PagesAsTheyCame.adding(try digests(of: pages), to: nil))
        try put(String(decoding: held, as: UTF8.self), at: ".internal/pages-as-they-came.json", in: folder)
    }

    /// A course that came with `Loops` and `Unit 1, Day 1`, which are now as
    /// given.
    private func makeCourse(
        loops: String = loops, dayOne: String = dayOne, form: CurriculumConnectionForm = .listed
    ) throws -> Course {
        let settings: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Computer Science", "section_numbers": [1], "num_sections": 1,
            "per_section_folders": ["All Classes", "Tasks"], "per_section_files": ["Notes.md"],
            "shared_folders": ["Concepts"], CurriculumConnectionForm.settingKey: form.rawValue,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: settings, options: [.prettyPrinted, .sortedKeys])
        try put(String(decoding: data, as: UTF8.self), at: "course_config.json")
        try put(loops, at: "Concepts/Loops.md")
        try put(dayOne, at: "section1/All Classes/Unit 1, Day 1.md")
        try put("Quiz.\n", at: "section1/Tasks/Quiz 1.md")
        try record([PagesAsTheyCameRenewalTests.loops, PagesAsTheyCameRenewalTests.dayOne])
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    private func isAsItCame(_ path: String, in folder: URL? = nil) throws -> Bool {
        let course: URL = folder ?? courseURL
        let known: Set<String> = PagesAsTheyCame.digests(in: try? Data(contentsOf: PagesAsTheyCame.recordURL(inCourseAt: course)))
        return PagesAsTheyCame.isAsItCame(try Data(contentsOf: course.appendingPathComponent(path)), digests: known)
    }

    private func words(at url: URL) throws -> String {
        return try String(contentsOf: url, encoding: .utf8)
    }

    private func renameTheUnitWord(in course: Course) async throws {
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        _ = try await UnitWordRenamer.rename(
            plan, in: course, coursesDirectoryURL: root.appendingPathComponent("courses", isDirectory: true)
        )
        XCTAssertTrue(try words(at: loopsURL).contains("[[Module 1, Day 1]]"), "the link was not followed")
    }

    private func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = UndoJournal(folderURL: listFolder)
            .undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            return XCTFail("not undone: \(outcome)", file: file, line: line)
        }
    }

    /// Whether the one step on the list holds the record.
    private func theStepHoldsTheRecord() throws -> Bool {
        let fold: UndoFold = try UndoJournal(folderURL: listFolder).read()
        XCTAssertEqual(fold.records.count, 1, "steps on the list")
        for (_, record) in fold.records {
            for op in record.step.ops where op.path == PagesAsTheyCameRenewalTests.recordPath {
                return true
            }
        }
        return false
    }

    // MARK: - Tests: the word for a unit

    /// The page with a link and the class renamed are both as they came, and
    /// one Undo puts the record back with them.
    func testRenamingTheWordForAUnitLeavesPagesAsTheyCame() async throws {
        let course: Course = try makeCourse()
        let before: Data = try Data(contentsOf: recordURL)
        try await renameTheUnitWord(in: course)
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"), "the page with a link")
        XCTAssertTrue(try isAsItCame("section1/All Classes/Module 1, Day 1.md"), "the class renamed")
        XCTAssertTrue(try theStepHoldsTheRecord())

        undo()
        XCTAssertEqual(try Data(contentsOf: recordURL), before)
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"), "after Undo")
    }

    /// With nothing to add, the record is not in the step.
    func testAPageTheTeacherChangedStaysChanged() async throws {
        let course: Course = try makeCourse(
            loops: PagesAsTheyCameRenewalTests.loops.replacingOccurrences(of: "Then try", with: "Now try"),
            dayOne: PagesAsTheyCameRenewalTests.dayOne.replacingOccurrences(of: "See", with: "Read")
        )
        let before: Data = try Data(contentsOf: recordURL)
        try await renameTheUnitWord(in: course)
        XCTAssertFalse(try isAsItCame("Concepts/Loops.md"))
        XCTAssertEqual(try Data(contentsOf: recordURL), before)
        XCTAssertFalse(try theStepHoldsTheRecord())
    }

    func testACourseWithNoRecordIsGivenNoneByARename() async throws {
        let course: Course = try makeCourse()
        try FileManager.default.removeItem(at: recordURL)
        try await renameTheUnitWord(in: course)
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path))
    }

    /// The rename is made, and the record is as it was.
    func testARecordThatCannotBeWrittenStopsNothing() async throws {
        let course: Course = try makeCourse()
        let before: Data = try Data(contentsOf: recordURL)
        try FileManager.default.setAttributes([.posixPermissions: 0o444], ofItemAtPath: recordURL.path)
        try await renameTheUnitWord(in: course)
        XCTAssertEqual(try Data(contentsOf: recordURL), before)
    }

    // MARK: - Tests: the other steps

    func testRenamingAFolderLeavesPagesAsTheyCame() throws {
        _ = try makeCourse()
        try SpecialFolderRenamer.rename(
            "Tasks", to: "Assessments", scope: .perSection, courseDirectory: courseURL, sectionNumbers: [1]
        )
        XCTAssertTrue(try words(at: loopsURL).contains("[[Assessments/Quiz 1]]"))
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"))
        XCTAssertTrue(try theStepHoldsTheRecord())
    }

    /// A class whose link follows a renamed class is still as it came, and
    /// one the teacher wrote is not made so. The blank class put where a
    /// renamed one stood is a new page, never that one changed.
    func testMakingRoomLeavesPagesAsTheyCame() async throws {
        let came: String = PagesAsTheyCameRenewalTests.classPage(1, "Next: [[Unit 1, Day 2]].")
        let second: String = PagesAsTheyCameRenewalTests.classPage(2, "After it: [[Unit 1, Day 3]].")
        let course: Course = try makeCourse(dayOne: came)
        try put(second, at: "section1/All Classes/Unit 1, Day 2.md")
        try put(PagesAsTheyCameRenewalTests.classPage(3, "Mine. Before it: [[Unit 1, Day 2]]."),
                at: "section1/All Classes/Unit 1, Day 3.md")
        try record([came, second])
        let dates: [String] = ["2026-09-01", "2026-09-02", "2026-09-03", "2026-09-04", "2026-09-08"]
        let timetable: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: dates, source: "timetable.xlsx, block H", forSection: 1, in: course
        )
        try SectionTimetableStore.applyRememberTimetable(timetable)

        let plan: ClassInsertionPlan = try ClassInsertionPlanner.plan(unit: 1, atDay: 2, count: 1, forSection: 1, in: course)
        _ = try await ClassInsertionPlanner.apply(plan, in: course)

        let firstURL: URL = courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        XCTAssertTrue(try words(at: firstURL).contains("[[Unit 1, Day 3]]"))
        XCTAssertTrue(try isAsItCame("section1/All Classes/Unit 1, Day 1.md"), "the class with a link")
        XCTAssertTrue(try isAsItCame("section1/All Classes/Unit 1, Day 3.md"), "the class renamed")
        XCTAssertFalse(try isAsItCame("section1/All Classes/Unit 1, Day 4.md"), "a class the teacher wrote")
        XCTAssertFalse(try isAsItCame("section1/All Classes/Unit 1, Day 2.md"), "the new class")
    }

    /// The pages a new section is given from Plantoir's templates are added,
    /// also where the course had no record; Undo leaves none.
    func testAddingASectionAddsThePagesItIsGiven() throws {
        let course: Course = try makeCourse()
        try FileManager.default.removeItem(at: recordURL)
        try SectionAdder.addSection(2, to: course, created: "2026-09-08T07:00:00.000-0400")
        XCTAssertTrue(try isAsItCame("section2/index.md"), "the landing page")
        XCTAssertTrue(try isAsItCame("section2/Tasks/index.md"), "a folder's page")
        XCTAssertTrue(try isAsItCame("section2/Notes.md"), "a file of the section's own")

        undo()
        XCTAssertFalse(FileManager.default.fileExists(atPath: recordURL.path))
    }

    /// A page as it came in the course it is copied from is as it came in the
    /// one it is copied to; one the teacher wrote is not.
    func testACopiedPageIsAsItCameWhenItWasWhereItCameFrom() async throws {
        let sorting: String = "---\ntitle: Sorting\nprintable: true\n---\nSort these. See [[Mine]].\n"
        let courses: URL = root.appendingPathComponent("courses", isDirectory: true)
        let maker: CoursePageCopyTests = CoursePageCopyTests()
        let source: CopyCourseFacts = try maker.makeCourse(
            at: courses.appendingPathComponent("ICS4U-2025"), code: "ICS4U-2025", sections: [1],
            sharedFolders: ["Concepts"],
            pages: [("Concepts/Sorting.md", sorting), ("Concepts/Mine.md", "I wrote this.\n")], media: []
        )
        let destination: CopyCourseFacts = try maker.makeCourse(
            at: courses.appendingPathComponent("ICS4U"), code: "ICS4U", sections: [1],
            sharedFolders: ["Concepts"], pages: [], media: []
        )
        try record([sorting], in: source.directoryURL)
        for name in ["Sorting.md", "Mine.md"] {
            let outcome: CoursePageCopyOutcome = await CoursePageCopier.copying(CoursePageCopyRequest(
                source: source, page: CopyablePage(folderName: "Concepts", fileName: ExactName(name)),
                destination: destination, destinationFolderName: "Concepts"
            ))
            XCTAssertLessThanOrEqual(outcome.pagesCreated.count, 2)
        }
        XCTAssertTrue(try isAsItCame("Concepts/Sorting.md", in: destination.directoryURL))
        XCTAssertFalse(try isAsItCame("Concepts/Mine.md", in: destination.directoryURL))
    }

    // MARK: - Tests: the form of the curriculum connections

    /// Folding a whole course's connections leaves its pages as they came and
    /// writes nothing in the record, so a step made before it can still be
    /// undone: the change is outside Undo, and nothing would put the record
    /// back.
    func testChangingTheFormLeavesPagesAsTheyCameAndTheStepBeforeItUndoable() async throws {
        let course: Course = try makeCourse()
        try SectionAdder.addSection(2, to: course, created: "2026-09-08T07:00:00.000-0400")
        XCTAssertTrue(try theStepHoldsTheRecord())
        let before: Data = try Data(contentsOf: recordURL)

        _ = try await CurriculumConnectionChange.make(.folded, in: course)
        XCTAssertTrue(try words(at: loopsURL).contains("> [!INFO]- Curriculum connection"))
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"))
        XCTAssertEqual(try Data(contentsOf: recordURL), before)

        undo()
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section2").path))
    }

    /// A new course starts folded. A ready-made page with a `%%` note under
    /// its box is as it came once the course is listed in full, and once it is
    /// folded again, which takes the note into the box. One the teacher
    /// changed is not, in either form.
    func testACourseThatStartsFoldedHasItsPagesAsTheyCameOnceListedInFull() async throws {
        let came: String = "---\ntitle: Loops\nprintable: true\n---\nWords.\n\n"
            + "> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n\n%%\nCollect these on Friday.\n%%\n"
        let course: Course = try makeCourse(loops: came, form: .folded)
        try put(came.replacingOccurrences(of: "Words.", with: "My words."), at: "Concepts/Mine.md")
        try record([came])
        let before: Data = try Data(contentsOf: recordURL)
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"))
        XCTAssertFalse(try isAsItCame("Concepts/Mine.md"))

        _ = try await CurriculumConnectionChange.make(.listed, in: course)
        XCTAssertTrue(try words(at: loopsURL).contains("## Curriculum connection\n\n![[A1.1]]\n\n%%\n"))
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"), "listed in full")
        XCTAssertFalse(try isAsItCame("Concepts/Mine.md"), "the teacher's, listed in full")

        _ = try await CurriculumConnectionChange.make(.folded, in: course)
        XCTAssertTrue(try words(at: loopsURL).contains("> ![[A1.1]]\n>\n> %%\n"))
        XCTAssertTrue(try isAsItCame("Concepts/Loops.md"), "folded again")
        XCTAssertFalse(try isAsItCame("Concepts/Mine.md"), "the teacher's, folded again")
        XCTAssertEqual(try Data(contentsOf: recordURL), before)
    }

    // MARK: - Tests: the contract

    /// `eitherFormCases`, and every page of the rewrite's own cases, each form
    /// written and the other read.
    func testAPageIsAsItCameInEitherForm() throws {
        let formats: [String: Any] = try UndoContractReplay.contract("file-formats.json")
        let rules: [String: Any] = try XCTUnwrap(formats["pagesAsTheyCame"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rules["eitherFormCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11)
        for testCase in cases {
            let known: Set<String> = try digests(of: try XCTUnwrap(testCase["written"] as? [String]))
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            XCTAssertEqual(
                PagesAsTheyCame.isAsItCame(Data(page.utf8), digests: known), testCase["expect"] as? Bool,
                "\(testCase["name"] ?? "")"
            )
        }
        let rewrite: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["curriculumRules", "connectionForms", "rewrite"])
        for testCase in try XCTUnwrap(rewrite["cases"] as? [[String: Any]]) {
            let listed: String = try XCTUnwrap(testCase["listed"] as? String)
            let folded: String = try XCTUnwrap(testCase["folded"] as? String)
            let name: String = "\(testCase["name"] ?? "")"
            XCTAssertTrue(PagesAsTheyCame.isAsItCame(Data(folded.utf8), digests: try digests(of: [listed])), name)
            XCTAssertTrue(PagesAsTheyCame.isAsItCame(Data(listed.utf8), digests: try digests(of: [folded])), name)
        }
    }

    /// `changedByPlantoirCases`.
    func testAPagePlantoirChangesIsAsTheContractSays() throws {
        let formats: [String: Any] = try UndoContractReplay.contract("file-formats.json")
        let rules: [String: Any] = try XCTUnwrap(formats["pagesAsTheyCame"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rules["changedByPlantoirCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        for (index, testCase) in cases.enumerated() {
            let name: String = "\(testCase["name"] ?? "")"
            let course: URL = root.appendingPathComponent("case \(index)", isDirectory: true)
            let written: [String] = try XCTUnwrap(testCase["written"] as? [String])
            if !written.isEmpty {
                try record(written, in: course)
            }
            let held: Data? = try? Data(contentsOf: PagesAsTheyCame.recordURL(inCourseAt: course))
            let after: Data = Data(try XCTUnwrap(testCase["after"] as? String).utf8)
            let isExpected: Bool = try XCTUnwrap(testCase["expect"] as? Bool)

            var asTheyCame: PagesAsTheyCameInAStep = PagesAsTheyCameInAStep(courseFolder: course)
            asTheyCame.changed(from: Data(try XCTUnwrap(testCase["before"] as? String).utf8), to: after)
            let record: Data? = asTheyCame.recordAfter
            XCTAssertEqual(
                PagesAsTheyCame.isAsItCame(after, digests: PagesAsTheyCame.digests(in: record)), isExpected, name
            )
            XCTAssertEqual(record == held, !isExpected, name)
        }
    }
}
