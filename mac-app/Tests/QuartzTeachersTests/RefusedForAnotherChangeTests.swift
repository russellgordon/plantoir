import XCTest
@testable import QuartzTeachers

/// #899 u7-22 (Round 15 rulings 2 and 3, Round 18): an action refused
/// because the Undo list is held by another change says that action's own
/// sentence, names filled in, then "Wait a moment for it to finish, then try
/// again." as a second short paragraph; never "The file couldn’t be saved.".
/// The list is made busy by holding its lock, never by a sleep.
@MainActor
final class RefusedForAnotherChangeTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let settingsText: String = "{\n    \"course_name\": \"A Course\",\n    \"course_code\": \"ICS3U\",\n"
        + "    \"section_numbers\": [1, 2],\n    \"num_sections\": 2\n}\n"

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var courseURL: URL {
        return coursesURL.appendingPathComponent("ICS3U", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("refused-for-another-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("refused-for-another-list-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesURL, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent("trail"))
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("LaunchAgents"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("scheduled"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        ActivityTrail.store = previousTrail
        CourseActivity.reset()
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    /// ICS3U with two sections, a page in each.
    func makeCourse() throws -> Course {
        for section in [1, 2] {
            let folder: URL = courseURL.appendingPathComponent("section\(section)/All Classes")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data("---\ntitle: Unit 1, Day \(section)\n---\nBody \(section).\n".utf8)
                .write(to: folder.appendingPathComponent("Unit 1, Day \(section).md"))
        }
        try Data(RefusedForAnotherChangeTests.settingsText.utf8)
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        return loadCourse()
    }

    func loadCourse() -> Course {
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let configuration: CourseConfiguration = (try? CourseConfiguration(contentsOf: configURL))
            ?? CourseConfiguration(values: [:], lastSavedData: Data())
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    /// Holds the list's lock through a second open of its lock file, as
    /// another change being made holds it. Closing the descriptor lets go.
    func holdTheListsLock() throws -> Int32 {
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let lockURL: URL = UndoJournal(folderURL: listFolder).lockFileURL
        let descriptor: Int32 = open(lockURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")
        return descriptor
    }

    func pageNames(inSection section: Int) -> [String] {
        let folder: URL = courseURL.appendingPathComponent("section\(section)/All Classes")
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        return names.sorted()
    }

    // MARK: - Tests: the words

    /// Every key of `undo.wording.refusedForAnotherChange`, read by name, is
    /// the Swift sentence with its placeholders. MUST FAIL with any changed.
    func testTheContractsKeysAreTheSwiftSentences() throws {
        let rules: [String: Any] = try UndoContractReplay.contract("shared-rules.json")
        let undo: [String: Any] = try XCTUnwrap(rules["undo"] as? [String: Any])
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let refused: [String: Any] = try XCTUnwrap(wording["refusedForAnotherChange"] as? [String: Any])
        var contract: [String: String] = [:]
        for (key, value) in refused where key != "note" {
            contract[key] = value as? String
        }
        let ours: [String: String] = [
            "waitAMoment": RefusedForAnotherChange.waitAMoment,
            "addSection": RefusedForAnotherChange.addSection(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "unitWord": RefusedForAnotherChange.unitWord(course: "{CODE}"),
            "restoreSection": RefusedForAnotherChange.restoreSection(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "restoreCourse": RefusedForAnotherChange.restoreCourse(course: "{CODE}"),
            "renameCourse": RefusedForAnotherChange.renameCourse(course: "{CODE}"),
            "removeCourse": RefusedForAnotherChange.removeCourse(course: "{CODE}"),
            "removeSection": RefusedForAnotherChange.removeSection(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "copyPage": RefusedForAnotherChange.copyPage(page: "{page}", course: "{CODE}"),
            "newCourse": RefusedForAnotherChange.newCourse(course: "{CODE}"),
            "deployLaterSet": RefusedForAnotherChange.deployLaterSet(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "deployLaterCancelled": RefusedForAnotherChange.deployLaterCancelled(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "timetable": RefusedForAnotherChange.timetable(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "restoreCourseTrailLine": RefusedForAnotherChange.restoreCourseTrailLine(course: "{CODE}"),
            "restoreSectionTrailLine": RefusedForAnotherChange.restoreSectionTrailLine(section: 0, course: "{CODE}")
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
        ]
        XCTAssertEqual(ours, contract)
    }

    /// Ruling 2's own example, letter for letter, as two short paragraphs
    /// with a blank line between them. MUST FAIL as one paragraph.
    func testRulingTwosExampleIsTwoParagraphs() {
        let said: String = RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U"))
        XCTAssertEqual(
            said,
            "Section 3 could not be added because another change to ICS3U is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
    }

    /// One function tells the case, by type, never by text.
    func testTheCaseIsToldByItsTypeOnly() {
        XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(JournaledStepError.anotherChangeIsUnderWay))
        XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(UndoRestoreSetAside.TheListIsBusy()))
        XCTAssertFalse(RefusedForAnotherChange.isAnotherChangeUnderWay(JournaledStepError.couldNotRecordTheStep))
        XCTAssertFalse(RefusedForAnotherChange.isAnotherChangeUnderWay(JournaledStepError.notMade))
        let lookalike: NSError = NSError(
            domain: "test", code: 1,
            userInfo: [NSLocalizedDescriptionKey: RefusedForAnotherChange.restoreCourse(course: "ICS3U")]
        )
        XCTAssertFalse(RefusedForAnotherChange.isAnotherChangeUnderWay(lookalike))
    }

    /// Delete Backup keeps round 11's words.
    func testDeleteBackupKeepsRoundElevensSentence() {
        XCTAssertEqual(
            BackupDeleteWording.notMovedForAMoment(thing: "backup", count: 1, action: "Delete Backup"),
            "Another change was still being saved, so the backup was left where it was. Try Delete Backup again in a moment."
        )
    }

    // MARK: - Tests: each action with the list held

    /// Add Section: the sheet's warning slot reads the error's description.
    func testAddSectionSaysItsSentence() throws {
        let course: Course = try makeCourse()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        XCTAssertThrowsError(try SectionAdder.addSection(3, to: course)) { error in
            XCTAssertEqual(
                error.localizedDescription,
                RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U"))
            )
        }
        XCTAssertEqual(loadCourse().sectionNumbers, [1, 2])
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("section3").path))
    }

    /// Rename Course: the sheet reads the error's description; the code
    /// before the rename.
    func testRenameCourseSaysItsSentence() async throws {
        let course: Course = try makeCourse()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        do {
            _ = try await CourseRenamer.rename(
                course, to: "ICS4U", coursesDirectoryURL: coursesURL, existingCodes: ["ICS3U"],
                runner: SilentLaunchControl()
            )
            XCTFail("the rename went ahead")
        } catch {
            XCTAssertEqual(
                error.localizedDescription,
                RefusedForAnotherChange.said(RefusedForAnotherChange.renameCourse(course: "ICS3U"))
            )
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent("ICS4U").path))
    }

    /// Remove Course: the remove alert's problem.
    func testRemoveCourseSaysItsSentence() async throws {
        let course: Course = try makeCourse()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeCourse(
            course, coursesDirectoryURL: coursesURL, runner: SilentLaunchControl()
        )
        XCTAssertFalse(result.didRemove)
        XCTAssertEqual(result.problem, RefusedForAnotherChange.said(RefusedForAnotherChange.removeCourse(course: "ICS3U")))
        XCTAssertEqual(pageNames(inSection: 1), ["Unit 1, Day 1.md"])
    }

    /// Remove Section: the remove alert's problem.
    func testRemoveSectionSaysItsSentence() async throws {
        let course: Course = try makeCourse()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        let result: ScheduledDeployCleanup.RemovalResult = await ScheduledDeployCleanup.removeSection(
            2, from: course, coursesDirectoryURL: coursesURL, runner: SilentLaunchControl()
        )
        XCTAssertFalse(result.didRemove)
        XCTAssertEqual(
            result.problem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.removeSection(section: 2, course: "ICS3U"))
        )
        XCTAssertEqual(pageNames(inSection: 2), ["Unit 1, Day 2.md"])
        XCTAssertEqual(loadCourse().sectionNumbers, [1, 2])
    }

    /// The unit word: its sheet reads the problem's sentence.
    func testTheUnitWordSaysItsSentence() async throws {
        let course: Course = try makeCourse()
        let plan: UnitWordRenamePlan = UnitWordRenamer.plan(from: "Unit", to: "Module", in: course)
        XCTAssertTrue(plan.canProceed, "\(plan.problems)")
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        do {
            _ = try await UnitWordRenamer.carryOut(plan, in: course, backupURL: root.appendingPathComponent("backup.zip"))
            XCTFail("the unit word was changed")
        } catch let problem as UnitWordRenameProblem {
            XCTAssertEqual(
                problem.sentence,
                RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: "ICS3U"))
            )
        }
        XCTAssertEqual(pageNames(inSection: 1), ["Unit 1, Day 1.md"])
    }

    /// The timetable sheet says Round 18's sentence for this problem, and
    /// every other surface reads it as the old "could not be saved".
    func testTheTimetableSheetSaysItsSentence() {
        let problem: SectionTimetableStore.Problem = .refusedForAnotherChange("ICS3U", 2, "said")
        XCTAssertEqual(
            SectionScheduleSheet.sentence(for: problem, noun: .class),
            RefusedForAnotherChange.said(RefusedForAnotherChange.timetable(section: 2, course: "ICS3U"))
        )
        XCTAssertEqual(
            problem.localizedDescription,
            SectionTimetableStore.Problem.couldNotWrite("ICS3U", 2, "said").localizedDescription
        )
    }

    /// Restore from Backup, whole course: the swap's busy list says Round
    /// 15's sentence, and the trail ruling 3's line in place of "a file could
    /// not be moved"; a restore refused for another reason keeps its line.
    func testAWholeCourseRestoreFromABackupSaysItsSentenceAndRulingThreesLine() {
        let problem: CourseRestorer.Problem = WholeCourseRestore.problem(
            for: .anotherChangeIsUnderWay, courseCode: "ICS3U", courseURL: courseURL, archived: false
        )
        XCTAssertEqual(
            problem.localizedDescription,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U"))
        )
        WholeCourseRestore.noteLeftAsItWas(
            RestoreSwap.Failure.anotherChangeIsUnderWay, courseCode: "ICS3U", backupFileName: "ICS3U backup.zip"
        )
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U")), trail)
        XCTAssertFalse(trail.contains(WholeCourseRestore.DidNotGoAhead.aMoveFailed.rawValue), trail)
        WholeCourseRestore.noteLeftAsItWas(
            RestoreSwap.Failure.leftAsItWas(reason: "x", lockedItem: nil, courseFolderIsLocked: false, newcomersKeptAt: nil),
            courseCode: "ICS3U", backupFileName: "ICS3U backup.zip"
        )
        let after: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(after.contains(WholeCourseRestore.DidNotGoAhead.aMoveFailed.rawValue), after)
    }

    /// Copy a Page: the result list's line for a page not copied for this
    /// reason.
    func testCopyAPageSaysItsSentence() {
        let skip: CopySkip = CopySkip(name: "Unit 1, Day 2", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U")
        XCTAssertEqual(
            CopyPageSheet.plainSentence(for: skip),
            RefusedForAnotherChange.said(RefusedForAnotherChange.copyPage(page: "Unit 1, Day 2", course: "ICS3U"))
        )
    }
}
