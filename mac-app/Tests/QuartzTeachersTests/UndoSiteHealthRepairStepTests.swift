import XCTest
@testable import QuartzTeachers

/// U4d-10a of #899: one press of a Site Health repair
/// (`SiteHealthRepair.outcome(ofRepairing:in:occasion:)`, through `repair`)
/// lands every repair it makes as ONE step, whole or absent, planned before
/// anything is written.
///
/// A missing `Media` folder is a made folder (`createTree`) holding nothing;
/// a missing section front page is a new file (`writeFile` with no before)
/// at `section<N>/index.md`, or, when the section's folder is missing too,
/// one made folder `section<N>` holding it. What is already fine, a folder
/// called `index.md` in the way, a section the settings do not list and a
/// course kept for reference are decided before planning and plan nothing.
/// The `folderProblemRepaired` trail lines are written after the step.
///
/// The course sits in `courses/` of a working folder of its own, with the
/// list in a folder of its own and the door live, so every step is
/// recorded and can be read back, undone and redone.
@MainActor
final class UndoSiteHealthRepairStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var madeFolders: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// Today's front page text for the course these tests build.
    let frontPage: String = "---\ntitle: Introduction to Computer Science\n---\n"

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var mediaURL: URL {
        return courseURL.appendingPathComponent("Media", isDirectory: true)
    }

    var configURL: URL {
        return courseURL.appendingPathComponent("course_config.json")
    }

    func indexURL(_ sectionNumber: Int) -> URL {
        return courseURL.appendingPathComponent("section\(sectionNumber)/index.md")
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        JournaledStep.modeOverride = .live
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-site-health-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-site-health-list-\(unique)", isDirectory: true)
        madeFolders.append(root)
        madeFolders.append(listFolder)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        SiteHealthRepair.afterThePlan = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        for folder in madeFolders {
            try? FileManager.default.removeItem(at: folder)
        }
    }

    // MARK: - Helpers

    /// A course `ICS3U` with sections 1 and 2, each with its folder and an
    /// `All Classes` page but no front page; no `Media` folder.
    func buildCourse(keptForReference: Bool = false) throws -> Course {
        var configuration: [String: Any] = [
            "course_code": "ICS3U", "course_name": "Introduction to Computer Science",
            "section_numbers": [1, 2], "num_sections": 2,
            "shared_folders": [], "per_section_folders": ["All Classes"],
            "shared_files": [], "per_section_files": [],
        ]
        if keptForReference {
            configuration["kept_for_reference"] = true
        }
        let data: Data = try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: configURL)
        for sectionNumber in [1, 2] {
            let page: URL = courseURL.appendingPathComponent("section\(sectionNumber)/All Classes/index.md")
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("---\ntitle: All Classes\n---\n".utf8).write(to: page)
        }
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: configURL)
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: loaded)
    }

    func finding(_ name: String, section: Int = 1) -> SiteHealthFinding {
        return SiteHealthFinding(
            name: name, sentence: "Something is wrong.", detail: "More about it.",
            fixable: true, course: "ICS3U", section: section
        )
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// Every step on the list, oldest first.
    func steps() throws -> [UndoStepRecord] {
        guard FileManager.default.fileExists(atPath: listFolder.path) else {
            return []
        }
        let fold: UndoFold = try journal().read()
        var records: [UndoStepRecord] = []
        for (_, record) in fold.records {
            records.append(record)
        }
        records.sort { first, second in
            return first.step.seq < second.step.seq
        }
        return records
    }

    /// The one step on the list, failing when there is not exactly one.
    func theOneStep(file: StaticString = #filePath, line: UInt = #line) throws -> UndoStepRecord {
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1, "steps on the list", file: file, line: line)
        return try XCTUnwrap(records.last, file: file, line: line)
    }

    /// The paths of the ops of one kind, in op order.
    func paths(of kind: UndoOpKind, in record: UndoStepRecord) -> [String] {
        var result: [String] = []
        for op in record.step.ops where op.knownKind == kind {
            result.append(op.path ?? "")
        }
        result.sort()
        return result
    }

    /// Every folder and every file's bytes under a folder, by path inside it.
    func tree(at folder: URL) -> (folders: [String], files: [String: Data]) {
        var folders: [String] = []
        var files: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return (folders, files)
        }
        while let relative = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(relative)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) {
                if isFolder.boolValue {
                    folders.append(relative)
                } else {
                    files[relative] = (try? Data(contentsOf: url)) ?? Data()
                }
            }
        }
        folders.sort()
        return (folders, files)
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    func results(of attempts: [SiteHealthRepair.Attempt]) -> [SiteHealthRepair.Result] {
        var found: [SiteHealthRepair.Result] = []
        for attempt in attempts {
            found.append(attempt.result)
        }
        return found
    }

    func undo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .undone = outcome else {
            XCTFail("Undo came to \(outcome)", file: file, line: line)
            return
        }
    }

    func redo(file: StaticString = #filePath, line: UInt = #line) {
        let workingFolder: URL = root
        let outcome: UndoOutcome = journal().redoNewest(resolveRoot: { _ in workingFolder }, places: UndoMemoryPlaces())
        guard case .redone = outcome else {
            XCTFail("Redo came to \(outcome)", file: file, line: line)
            return
        }
    }

    // MARK: - 1: the Media folder

    /// 1. A course missing `Media`: one step, made by the sheet as
    /// `repairSiteHealth`, holding the course, with no section: one
    /// `createTree` of an empty `Media`; the outcome in today's words.
    func testAMissingMediaFolderIsOneStepOfAnEmptyFolder() throws {
        let course: Course = try buildCourse()
        let outcome: SiteHealthRepair.Outcome? = SiteHealthRepair.outcome(
            ofRepairing: [finding("mediaFolderMissing")], in: course
        )
        XCTAssertEqual(outcome?.headline, "Put the Media folder back.")
        XCTAssertEqual(outcome?.canRebuild, true)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "repairSiteHealth")
        XCTAssertEqual(record.step.madeBy, "sheet")
        XCTAssertEqual(record.step.course, "ICS3U")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertNil(record.step.section)
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/Media"])
        XCTAssertEqual(paths(of: .writeFile, in: record), [])
        let made: (folders: [String], files: [String: Data]) = tree(at: mediaURL)
        XCTAssertEqual(made.folders, [])
        XCTAssertEqual(made.files.count, 0)
        XCTAssertTrue(trailText().contains("ICS3U · put the Media folder back"), trailText())
    }

    // MARK: - 2: a front page

    /// 2. A section missing its front page: one step, one new file at
    /// `section<N>/index.md` holding today's text, named for its section.
    func testAMissingFrontPageIsOneNewFile() throws {
        let course: Course = try buildCourse()
        let attempts: [SiteHealthRepair.Attempt] = SiteHealthRepair.repair(
            [finding("sectionIndexMissing", section: 2)], in: course
        )
        XCTAssertEqual(results(of: attempts), [.restored])

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(record.step.action?.key, "repairSiteHealth")
        XCTAssertEqual(record.step.section, 2)
        XCTAssertEqual(paths(of: .writeFile, in: record), ["courses/ICS3U/section2/index.md"])
        XCTAssertEqual(paths(of: .createTree, in: record), [])
        for op in record.step.ops where op.knownKind == .writeFile {
            XCTAssertNil(op.before, "a new file has no before")
        }
        XCTAssertEqual(try String(contentsOf: indexURL(2), encoding: .utf8), frontPage)
        XCTAssertTrue(trailText().contains("put the front page back"), trailText())
    }

    /// 2b. With the section's folder missing too: one made folder
    /// `section<N>` holding the front page.
    func testWithTheSectionFolderMissingTooItIsOneMadeFolder() throws {
        let course: Course = try buildCourse()
        try FileManager.default.removeItem(at: courseURL.appendingPathComponent("section2"))
        SiteHealthRepair.repair([finding("sectionIndexMissing", section: 2)], in: course)

        let record: UndoStepRecord = try theOneStep()
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/section2"])
        XCTAssertEqual(paths(of: .writeFile, in: record), [])
        let made: (folders: [String], files: [String: Data]) = tree(at: courseURL.appendingPathComponent("section2"))
        XCTAssertEqual(made.folders, [])
        XCTAssertEqual(made.files, ["index.md": Data(frontPage.utf8)])
    }

    // MARK: - 3: one press, one step

    /// 3. Both findings in one press: ONE step holding both, with no section.
    func testBothRepairsInOnePressAreOneStep() throws {
        let course: Course = try buildCourse()
        let outcome: SiteHealthRepair.Outcome? = SiteHealthRepair.outcome(
            ofRepairing: [finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1)], in: course
        )
        XCTAssertEqual(
            outcome?.headline, SiteHealthRepair.whatWasPutBack(["mediaFolderMissing", "sectionIndexMissing"])
        )

        let record: UndoStepRecord = try theOneStep()
        XCTAssertNil(record.step.section)
        XCTAssertEqual(paths(of: .createTree, in: record), ["courses/ICS3U/Media"])
        XCTAssertEqual(paths(of: .writeFile, in: record), ["courses/ICS3U/section1/index.md"])
        XCTAssertTrue(FileManager.default.fileExists(atPath: mediaURL.path))
        XCTAssertEqual(try String(contentsOf: indexURL(1), encoding: .utf8), frontPage)
    }

    // MARK: - 4: whole or absent

    /// 4. A file appears at the front page's place after the plan: nothing
    /// is written, `Media` included; both repairs `.failed`, the outcome
    /// says "Could not put … back", and no line says a repair landed.
    func testAPlaceTakenAfterThePlanWritesNothing() throws {
        let course: Course = try buildCourse()
        let theirs: String = "---\ntitle: Mine\n---\nWelcome!\n"
        let index: URL = indexURL(1)
        SiteHealthRepair.afterThePlan = {
            try? Data(theirs.utf8).write(to: index)
        }
        let attempts: [SiteHealthRepair.Attempt] = SiteHealthRepair.repair(
            [finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1)], in: course
        )
        XCTAssertEqual(results(of: attempts), [.failed, .failed])
        XCTAssertFalse(FileManager.default.fileExists(atPath: mediaURL.path), "Media was made outside the step")
        XCTAssertEqual(try String(contentsOf: index, encoding: .utf8), theirs, "the teacher's page was written over")
        XCTAssertFalse(trailText().contains("put the Media folder back"), trailText())
        XCTAssertFalse(trailText().contains("put the front page back"), trailText())
        for record in try steps() {
            XCTAssertNotEqual(record.phase, .done, "a refused step was closed as made")
        }

        // The Media folder's place taken, by a folder holding a picture.
        let picture: URL = mediaURL.appendingPathComponent("picture.png")
        SiteHealthRepair.afterThePlan = {
            try? FileManager.default.createDirectory(at: picture.deletingLastPathComponent(), withIntermediateDirectories: true)
            try? Data("png".utf8).write(to: picture)
        }
        try FileManager.default.removeItem(at: index)
        let outcome: SiteHealthRepair.Outcome? = SiteHealthRepair.outcome(
            ofRepairing: [finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1)], in: course
        )
        XCTAssertEqual(outcome?.headline, "Plantoir could not put that back.")
        XCTAssertEqual(outcome?.detail, SiteHealthRepair.couldNotExplanation)
        XCTAssertEqual(outcome?.canRebuild, false)
        XCTAssertFalse(FileManager.default.fileExists(atPath: index.path), "the front page landed without Media")
        XCTAssertEqual(try Data(contentsOf: picture), Data("png".utf8), "the teacher's picture was touched")
    }

    // MARK: - 5: decided before planning

    /// 5. Already fine, a folder called `index.md`, an unlisted section and a
    /// course kept for reference: no step, no byte changed, today's results.
    func testWhatIsDecidedBeforePlanningMakesNoStep() throws {
        let course: Course = try buildCourse()
        try FileManager.default.createDirectory(at: mediaURL, withIntermediateDirectories: true)
        try Data(frontPage.utf8).write(to: indexURL(1))
        try FileManager.default.createDirectory(at: indexURL(2), withIntermediateDirectories: true)
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)

        let attempts: [SiteHealthRepair.Attempt] = SiteHealthRepair.repair(
            [
                finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1),
                finding("sectionIndexMissing", section: 2), finding("sectionIndexMissing", section: 9),
            ],
            in: course
        )
        XCTAssertEqual(
            results(of: attempts),
            [.alreadyFine, .alreadyFine, .blockedByAFolderWhereTheFrontPageBelongs(section: 2), .failed]
        )
        XCTAssertEqual(try steps().count, 0)
        let after: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(after.folders, before.folders)
        XCTAssertEqual(after.files.count, before.files.count)
        for (path, data) in before.files {
            XCTAssertEqual(after.files[path], data, "\(path) changed")
        }
    }

    /// 5b. A course kept for reference: no attempts, no step, nothing made.
    func testACourseKeptForReferencePlansNothing() throws {
        let course: Course = try buildCourse(keptForReference: true)
        let attempts: [SiteHealthRepair.Attempt] = SiteHealthRepair.repair(
            [finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1)], in: course
        )
        XCTAssertTrue(attempts.isEmpty)
        XCTAssertFalse(SiteHealthRepair.restoreMediaFolder(in: course))
        XCTAssertFalse(SiteHealthRepair.restoreSectionIndex(forSection: 1, in: course))
        XCTAssertEqual(try steps().count, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: mediaURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: indexURL(1).path))
    }

    // MARK: - 6: Undo and Redo

    /// 6. Undo takes both repairs away exactly; Redo puts them back byte for
    /// byte.
    func testUndoTakesTheRepairsAwayAndRedoPutsThemBack() throws {
        let course: Course = try buildCourse()
        try FileManager.default.removeItem(at: courseURL.appendingPathComponent("section2"))
        let before: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        SiteHealthRepair.repair(
            [finding("mediaFolderMissing"), finding("sectionIndexMissing", section: 1),
             finding("sectionIndexMissing", section: 2)],
            in: course
        )
        let repaired: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(try theOneStep().phase, .done)

        undo()
        let undone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(undone.folders, before.folders)
        XCTAssertEqual(undone.files, before.files, "Undo did not take the repairs away exactly")

        redo()
        let redone: (folders: [String], files: [String: Data]) = tree(at: courseURL)
        XCTAssertEqual(redone.folders, repaired.folders)
        XCTAssertEqual(redone.files, repaired.files, "Redo did not put the repairs back byte for byte")
    }
}
