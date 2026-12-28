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
        for (key, value) in refused where key != "note" && key != "whenTheListIsBusy" {
            contract[key] = value as? String
        }
        let ours: [String: String] = [
            "waitAMoment": RefusedForAnotherChange.waitAMoment,
            "addSection": RefusedForAnotherChange.addSection(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "unitWord": RefusedForAnotherChange.unitWord(course: "{CODE}", listIsBusy: false),
            "addClass": RefusedForAnotherChange.addClass(noun: .class, count: 1, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "The class ", with: "The {noun} "),
            "restoreSection": RefusedForAnotherChange.restoreSection(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "restoreCourse": RefusedForAnotherChange.restoreCourse(course: "{CODE}", listIsBusy: false),
            "renameCourse": RefusedForAnotherChange.renameCourse(course: "{CODE}", listIsBusy: false),
            "renameCourseWhenTheListIsBusy": RefusedForAnotherChange.renameCourse(course: "{CODE}", listIsBusy: true),
            "removeCourse": RefusedForAnotherChange.removeCourse(course: "{CODE}", listIsBusy: false),
            "removeGroup": RefusedForAnotherChange.removeGroup(group: "{group}", listIsBusy: false),
            "removeSection": RefusedForAnotherChange.removeSection(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "copyPage": RefusedForAnotherChange.copyPage(page: "{page}", course: "{CODE}", listIsBusy: false),
            "newCourse": RefusedForAnotherChange.newCourse(course: "{CODE}"),
            "deployLaterSet": RefusedForAnotherChange.deployLaterSet(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "deployLaterCancelled": RefusedForAnotherChange.deployLaterCancelled(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "timetable": RefusedForAnotherChange.timetable(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "restoreCourseTrailLine": RefusedForAnotherChange.restoreCourseTrailLine(course: "{CODE}", listIsBusy: false),
            "restoreSectionTrailLine": RefusedForAnotherChange.restoreSectionTrailLine(section: 0, course: "{CODE}", listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "restoreCourseTrailLineWhenTheListIsBusy": RefusedForAnotherChange.restoreCourseTrailLine(
                course: "{CODE}", listIsBusy: true
            ),
            "restoreSectionTrailLineWhenTheListIsBusy": RefusedForAnotherChange.restoreSectionTrailLine(
                section: 0, course: "{CODE}", listIsBusy: true
            ).replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "renameFolder": RefusedForAnotherChange.renameFolder(folder: "{folder}", course: "{CODE}", listIsBusy: false),
            "saveCourseSettings": RefusedForAnotherChange.saveCourseSettings(course: "{CODE}", listIsBusy: false),
            "redateClasses": RefusedForAnotherChange.redateClasses(section: 0, course: "{CODE}", noun: .class, listIsBusy: false)
                .replacingOccurrences(of: "Section 0", with: "Section {N}")
                .replacingOccurrences(of: "The classes ", with: "The {nouns} "),
            "makeRoomForClasses": RefusedForAnotherChange.makeRoomForClasses(
                section: 0, course: "{CODE}", noun: .class, listIsBusy: false
            ).replacingOccurrences(of: "Section 0", with: "Section {N}")
                .replacingOccurrences(of: "new classes ", with: "new {nouns} "),
            "publishPages": RefusedForAnotherChange.publishPages(what: "{what}", course: "{CODE}", listIsBusy: false),
            "hidePages": RefusedForAnotherChange.hidePages(what: "{what}", course: "{CODE}", listIsBusy: false),
            "duplicatePage": RefusedForAnotherChange.duplicatePage(course: "{CODE}", listIsBusy: false),
            "getReadyForTheStartOfTheYear": RefusedForAnotherChange.getReadyForTheStartOfTheYear(
                section: 0, course: "{CODE}", listIsBusy: false
            ).replacingOccurrences(of: "Section 0", with: "Section {N}"),
            "replaceReferenceCourse": RefusedForAnotherChange.replaceReferenceCourse(course: "{CODE}", listIsBusy: false),
            "endingForTheCourse": RefusedForAnotherChange.ending(course: "{CODE}", listIsBusy: false),
            "endingWhenTheListIsBusy": RefusedForAnotherChange.ending(course: "{CODE}", listIsBusy: true),
        ]
        XCTAssertEqual(ours, contract)
    }

    /// When the list is busy, the sentence never names a course: the lock
    /// is held for every course and working folder, so Plantoir cannot tell
    /// which course the other change is to. It ends as New Course's does.
    /// MUST FAIL with the course named.
    func testABusyListNamesNoCourse() {
        XCTAssertEqual(
            RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U", listIsBusy: true)),
            "Section 3 could not be added because another change is still being made.\n\n"
                + "Wait a moment for it to finish, then try again."
        )
        XCTAssertEqual(
            RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: true),
            "Restore of ICS3U not started: another change was still being made."
        )
        XCTAssertEqual(
            RefusedForAnotherChange.restoreSectionTrailLine(section: 3, course: "ICS3U", listIsBusy: true),
            "Restore of ICS3U Section 3 not started: another change was still being made."
        )
        XCTAssertEqual(
            RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: false),
            "Restore of ICS3U not started: another change to this course was still being made."
        )
    }

    /// Which ending: a held list is told from a step of the same course
    /// left part way, by type.
    func testTheBusyListIsToldFromTheCourseByItsType() {
        XCTAssertTrue(RefusedForAnotherChange.listIsBusy(JournaledStepError.theListIsBusy))
        XCTAssertTrue(RefusedForAnotherChange.listIsBusy(UndoRestoreSetAside.TheListIsBusy()))
        XCTAssertFalse(RefusedForAnotherChange.listIsBusy(JournaledStepError.anotherChangeIsUnderWay))
        XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(JournaledStepError.theListIsBusy))
        let course: Error = RefusedForAnotherChange.or(
            JournaledStepError.anotherChangeIsUnderWay,
            saying: { listIsBusy in RefusedForAnotherChange.addSection(section: 3, course: "ICS3U", listIsBusy: listIsBusy) }
        )
        XCTAssertEqual(
            course.localizedDescription,
            RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U", listIsBusy: false))
        )
    }

    /// Ruling 2's own example, letter for letter, as two short paragraphs
    /// with a blank line between them. MUST FAIL as one paragraph.
    func testRulingTwosExampleIsTwoParagraphs() {
        let said: String = RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U", listIsBusy: false))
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
            userInfo: [NSLocalizedDescriptionKey: RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: false)]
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
                RefusedForAnotherChange.said(RefusedForAnotherChange.addSection(section: 3, course: "ICS3U", listIsBusy: true))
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
                RefusedForAnotherChange.said(RefusedForAnotherChange.renameCourse(course: "ICS3U", listIsBusy: true))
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
        XCTAssertEqual(result.problem, RefusedForAnotherChange.said(RefusedForAnotherChange.removeCourse(course: "ICS3U", listIsBusy: true)))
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
            RefusedForAnotherChange.said(RefusedForAnotherChange.removeSection(section: 2, course: "ICS3U", listIsBusy: true))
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
                RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: "ICS3U", listIsBusy: true))
            )
        }
        XCTAssertEqual(pageNames(inSection: 1), ["Unit 1, Day 1.md"])
    }

    /// The timetable sheet and every other surface say Round 18's sentence
    /// for this problem: "Check that the working folder is available"
    /// (ruling 211.25A) would send a teacher to look at the wrong thing.
    func testTheTimetableSheetSaysItsSentence() {
        let problem: SectionTimetableStore.Problem = .refusedForAnotherChange("ICS3U", 2, "said", listIsBusy: true)
        XCTAssertEqual(
            SectionScheduleSheet.sentence(for: problem, noun: .class),
            RefusedForAnotherChange.said(RefusedForAnotherChange.timetable(section: 2, course: "ICS3U", listIsBusy: true))
        )
        XCTAssertEqual(
            problem.localizedDescription,
            RefusedForAnotherChange.said(RefusedForAnotherChange.timetable(section: 2, course: "ICS3U", listIsBusy: true))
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
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: true))
        )
        WholeCourseRestore.noteLeftAsItWas(
            RestoreSwap.Failure.anotherChangeIsUnderWay, courseCode: "ICS3U", backupFileName: "ICS3U backup.zip"
        )
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: true)), trail)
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
        let skip: CopySkip = CopySkip(name: "Unit 1, Day 2", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U", listIsBusy: true)
        XCTAssertEqual(
            CopyPageSheet.plainSentence(for: skip, noun: .class),
            RefusedForAnotherChange.said(RefusedForAnotherChange.copyPage(page: "Unit 1, Day 2", course: "ICS3U", listIsBusy: true))
        )
    }

    /// The timetable, saved with the list held: a step of one file, made
    /// through the files door (`JournaledWrite.perform(_:in:mode:)`), so a
    /// held lock there is read as the busy list too. MUST FAIL with that
    /// door's lockBusy read as could-not-record.
    func testTheTimetableSavedWithTheListHeldSaysItsSentence() throws {
        let course: Course = try makeCourse()
        let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08"], source: "", forSection: 2, in: course,
            today: try XCTUnwrap(CalendarDay(text: "2026-09-01"))
        )
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        XCTAssertThrowsError(try SectionTimetableStore.applyRememberTimetable(plan)) { error in
            XCTAssertEqual(
                SectionScheduleSheet.sentence(for: error, noun: .class),
                RefusedForAnotherChange.said(RefusedForAnotherChange.timetable(section: 2, course: "ICS3U", listIsBusy: true))
            )
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: plan.fileURL.path))
    }

    /// Restore Section from a backup with the list held: the window's
    /// sentence and Round 18's trail line, both naming no other course.
    func testRestoreSectionFromABackupSaysItsSentence() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        // A working folder that has had a step made in it, as any teacher's.
        _ = try FolderIdentityFile.identifier(forWorkingFolder: fixture.rootURL)
        let backup: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: fixture.zipURL, courseCode: "ICS3U"))
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        XCTAssertThrowsError(
            try CourseRestorer.restoreSection(1, from: backup, coursesDirectoryURL: fixture.coursesDirectoryURL)
        ) { error in
            XCTAssertEqual(
                error.localizedDescription,
                RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(section: 1, course: "ICS3U", listIsBusy: true))
            )
        }
        let trail: String = fixture.trailText()
        XCTAssertTrue(
            trail.contains(RefusedForAnotherChange.restoreSectionTrailLine(section: 1, course: "ICS3U", listIsBusy: true)), trail
        )
    }

    /// A one-section restore refused for another reason (the backup holds
    /// no such section) keeps its own words and writes no "not started" line.
    func testASectionRestoreRefusedForAnotherReasonKeepsItsLine() throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let backup: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: fixture.zipURL, courseCode: "ICS3U"))
        XCTAssertThrowsError(
            try CourseRestorer.restoreSection(9, from: backup, coursesDirectoryURL: fixture.coursesDirectoryURL)
        ) { error in
            XCTAssertFalse(error.localizedDescription.contains("another change"), error.localizedDescription)
        }
        XCTAssertFalse(fixture.trailText().contains("not started"), fixture.trailText())
    }

    /// New Course with the list held: Round 18's sentence, which names no
    /// course's other change.
    func testNewCourseSaysItsSentence() throws {
        let preparation: NewCourseCreator.Preparation = NewCourseCreator.prepareTheStagedCourse(
            configuration: UndoNewCourseStepTests.configuration, courseCode: "ICS3U", coursesDirectoryURL: coursesURL
        )
        guard case .ready(let run) = preparation else {
            XCTFail("not prepared: \(preparation)")
            return
        }
        for (path, data) in UndoNewCourseStepTests.setUpFiles {
            let url: URL = run.stagingURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }
        let finished: NewCourseCreator.Finished = NewCourseCreator.finishTheRun(
            run, setupSucceeded: true, wasStopped: false, landsAs: "ICS3U", action: "newCourse",
            trailLine: { (code: String) -> String in
                return "made " + code
            }
        )
        XCTAssertEqual(finished, .refused(RefusedForAnotherChange.said(RefusedForAnotherChange.newCourse(course: "ICS3U"))))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.path))
    }

    /// Deploy Later set, then cancelled, each with the list held.
    func testDeployLaterSetAndCancelledSayTheirSentences() throws {
        try "#!/usr/bin/env bash\nexit 0\n".write(
            to: root.appendingPathComponent(DeployCommand.scriptName), atomically: true, encoding: .utf8
        )
        let course: Course = try UndoActionStepsTests.courseToDeployLater(in: root)
        let when: Date = try XCTUnwrap(ISO8601DateFormatter().date(from: "2099-09-08T10:30:00Z"))
        let descriptor: Int32 = try holdTheListsLock()
        let setSaid: String? = ScheduledDeploy.scheduleDeploy(
            course: course, sectionNumber: 1, when: when, workspaceURL: root,
            cloudflareAccountID: "", maker: UndoStepMaker.sheet(ScheduledDeploy.setActionKey), runner: FakeLaunchControl()
        )
        XCTAssertEqual(
            setSaid,
            RefusedForAnotherChange.said(RefusedForAnotherChange.deployLaterSet(section: 1, course: "ICS3U", listIsBusy: true))
        )
        close(descriptor)
        XCTAssertNil(ScheduledDeploy.scheduleDeploy(
            course: course, sectionNumber: 1, when: when, workspaceURL: root,
            cloudflareAccountID: "", maker: UndoStepMaker.sheet(ScheduledDeploy.setActionKey), runner: FakeLaunchControl()
        ))
        let heldAgain: Int32 = try holdTheListsLock()
        defer { close(heldAgain) }
        let cancelSaid: String? = ScheduledDeploy.cancelScheduledDeploy(
            courseCode: "ICS3U", sectionNumber: 1, inWorkingFolder: root,
            maker: UndoStepMaker(madeBy: "menu", action: ScheduledDeploy.cancelActionKey), runner: FakeLaunchControl()
        )
        XCTAssertEqual(
            cancelSaid,
            RefusedForAnotherChange.said(RefusedForAnotherChange.deployLaterCancelled(section: 1, course: "ICS3U", listIsBusy: true))
        )
    }

    // MARK: - Tests: a whole-course Restore from Backup, through the teacher's route

    /// Restore from Backup of a whole course IN PLACE, begun while the
    /// list's lock is really held: the step's begin meets the held list
    /// before the swap, and the teacher reads u7-22's sentence, the trail
    /// ruling 3's line, never Cocoa's "error 0". Nothing moved. MUST FAIL
    /// with the begin's raw list error rethrown.
    func testAWholeCourseRestoreInPlaceWithTheListHeldSaysItsSentence() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        _ = try FolderIdentityFile.identifier(forWorkingFolder: fixture.rootURL)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let descriptor: Int32 = try holdTheListsLock()
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        close(descriptor)
        XCTAssertEqual(
            workspace.backupProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: true))
        )
        let trail: String = fixture.trailText()
        XCTAssertTrue(trail.contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: true)), trail)
        XCTAssertFalse(trail.contains(WholeCourseRestore.DidNotGoAhead.otherProblem.rawValue), trail)
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), asItWas, "nothing moved")
    }

    /// Restore from Backup of a course that is not there (an arrival),
    /// begun while the list's lock is really held: the same sentence and
    /// line, and no course arrives. MUST FAIL with the begin's raw list
    /// error rethrown.
    func testAWholeCourseArrivalWithTheListHeldSaysItsSentence() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        try FileManager.default.removeItem(at: fixture.courseURL)
        _ = try FolderIdentityFile.identifier(forWorkingFolder: fixture.rootURL)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let descriptor: Int32 = try holdTheListsLock()
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        close(descriptor)
        XCTAssertEqual(
            workspace.backupProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreCourse(course: "ICS3U", listIsBusy: true))
        )
        let trail: String = fixture.trailText()
        XCTAssertTrue(trail.contains(RefusedForAnotherChange.restoreCourseTrailLine(course: "ICS3U", listIsBusy: true)), trail)
        XCTAssertFalse(FileManager.default.fileExists(atPath: fixture.courseURL.path), "no course arrived")
    }

    /// Restore from Backup in place with a list that cannot be written (not
    /// held): the teacher reads what every action says when the list cannot
    /// take a step, never another change's sentence, and the trail says
    /// nothing was changed. MUST FAIL with the begin's raw list error rethrown.
    func testAWholeCourseRestoreWithAnUnwritableListSaysTheListsOwnLine() async throws {
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        _ = try FolderIdentityFile.identifier(forWorkingFolder: fixture.rootURL)
        let workspace: WorkspaceModel = try WholeCourseRestoreDoorTests.openWorkspace(on: fixture)
        let asItWas: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        let previousHook: (@Sendable (String, String, Int?, UndoUnrecordedChange, String) -> Void)? = UndoTrailHook.couldNotRecordLine
        let changes: UndoSeam<[UndoUnrecordedChange]> = UndoSeam([])
        UndoTrailHook.couldNotRecordLine = { (_: String, _: String, _: Int?, change: UndoUnrecordedChange, _: String) in
            changes.change { (all: inout [UndoUnrecordedChange]) in
                all.append(change)
            }
        }
        defer { UndoTrailHook.couldNotRecordLine = previousHook }
        try? FileManager.default.removeItem(at: listFolder)
        try Data("not a folder".utf8).write(to: listFolder)
        await workspace.restoreBackup(try WholeCourseRestoreDoorTests.backup(fixture))
        try FileManager.default.removeItem(at: listFolder)
        XCTAssertEqual(workspace.backupProblem, JournaledStepError.couldNotRecordTheStep.localizedDescription)
        XCTAssertEqual(changes.value, [.nothingWasChanged], "the trail says nothing was changed")
        XCTAssertEqual(try WholeCourseFixture.snapshot(of: fixture.courseURL), asItWas, "nothing moved")
    }

    // MARK: - Tests: Round 27 number 2, Round 23 numbers 1, 3 and 4 (#899 u7-24)

    /// ICS3U with a shared folder, Concepts, holding a page.
    func makeCourseWithASharedFolder() throws -> Course {
        let concepts: URL = courseURL.appendingPathComponent("Concepts")
        try FileManager.default.createDirectory(at: concepts, withIntermediateDirectories: true)
        try Data("---\ntitle: Loops\n---\nA loop.\n".utf8).write(to: concepts.appendingPathComponent("Loops.md"))
        for section in [1, 2] {
            try FileManager.default.createDirectory(
                at: courseURL.appendingPathComponent("section\(section)/All Classes"), withIntermediateDirectories: true
            )
        }
        let settings: String = "{\n    \"course_name\": \"A Course\",\n    \"course_code\": \"ICS3U\",\n"
            + "    \"section_numbers\": [1, 2],\n    \"num_sections\": 2,\n    \"shared_folders\": [\"Concepts\"]\n}\n"
        try Data(settings.utf8).write(to: courseURL.appendingPathComponent("course_config.json"))
        return loadCourse()
    }

    /// Renaming a special folder with the list held says Round 27's
    /// sentence, the folder named as the sidebar shows it, and renames
    /// nothing. MUST FAIL with the old "Nothing was changed" sentence.
    func testRenamingASpecialFolderSaysItsSentence() async throws {
        let course: Course = try makeCourseWithASharedFolder()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }

        let result: RenameResult = await CourseSettingsView(course: course).renameFolder("Concepts", to: "Ideas", scope: .shared)

        guard case RenameResult.failed(let said) = result else {
            return XCTFail("the rename was not refused: \(result)")
        }
        XCTAssertEqual(
            said,
            RefusedForAnotherChange.said(RefusedForAnotherChange.renameFolder(folder: "Concepts", course: "ICS3U", listIsBusy: true))
        )
        XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("Concepts/Loops.md").path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent("Ideas").path))
    }

    /// Course Settings' Save with the list held says Round 27's sentence
    /// beside Save, and the file is unchanged. MUST FAIL with "Could not
    /// save: …".
    func testCourseSettingsSaveSaysItsSentence() async throws {
        let course: Course = try makeCourse()
        let before: Data = try Data(contentsOf: course.configFileURL)
        let session: CourseSettingsSession = CourseSettingsSession()
        let view: CourseSettingsView = CourseSettingsView(course: course, session: session)
        course.configuration.hiddenItems = ["Media"]
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }

        await view.writeWhatChanged()

        XCTAssertEqual(
            session.saveProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.saveCourseSettings(course: "ICS3U", listIsBusy: true))
        )
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
    }

    /// Re-dating a section's classes with the list held: the teacher reads
    /// Round 27's sentence in the course's own class word; nothing is
    /// re-dated. MUST FAIL with "Nothing was changed: …".
    func testReDatingClassesSaysItsSentence() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(for: self)
        let page: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let before: Data = try Data(contentsOf: page)
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }

        let outcome: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)

        XCTAssertEqual(
            outcome.summary,
            RefusedForAnotherChange.said(RefusedForAnotherChange.redateClasses(
                section: 1, course: "ICS3U", noun: .class, listIsBusy: true
            ))
        )
        XCTAssertEqual(try Data(contentsOf: page), before, "a page was re-dated")
    }

    /// Making room for classes with the list held: Round 27's sentence;
    /// nothing is made. MUST FAIL with "Nothing was changed: …".
    func testMakingRoomForClassesSaysItsSentence() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(hasDeployedBefore: true, surface: .local)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        let pages: [(title: String, date: String)] = [
            ("Unit 1, Day 1", "2026-09-08"), ("Unit 1, Day 2", "2026-09-10"), ("Unit 1, Day 3", "2026-09-14"),
        ]
        for page in pages {
            try AssistFixture.write(page: page.title, publish: "false", date: page.date, body: "Body.", in: made.course)
        }
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16", "2026-09-18"], in: made.course
        )
        let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
        let namesBefore: [String] = try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }

        let outcome: AssistToolOutcome = await AssistFixture.run(
            "make_room_for_classes", with: ["unit": 1, "atDay": 2], on: made.runner
        )

        XCTAssertEqual(
            outcome.summary,
            RefusedForAnotherChange.said(RefusedForAnotherChange.makeRoomForClasses(
                section: 1, course: "ICS3U", noun: .class, listIsBusy: true
            ))
        )
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted(), namesBefore)
    }

    /// Add Class… (#1068): its own sentence, with the wait, and nothing made.
    func testAddingAClassSaysItsSentence() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(hasDeployedBefore: true, surface: .local)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "Body.", in: made.course)
        try DuplicateAsNextClassTests.rememberTimetable(["2026-09-08", "2026-09-10"], in: made.course)
        let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
        let namesBefore: [String] = try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted()
        let descriptor: Int32 = try holdTheListsLock()
        defer { close(descriptor) }

        let outcome: AssistToolOutcome = await AssistFixture.run("add_next_class", with: [:], on: made.runner)

        XCTAssertEqual(
            outcome.summary,
            RefusedForAnotherChange.said(RefusedForAnotherChange.addClass(noun: .class, count: 1, course: "ICS3U", listIsBusy: true))
        )
        XCTAssertEqual(outcome.saveStopped?.isForAnotherChange, true)
        XCTAssertEqual(try FileManager.default.contentsOfDirectory(atPath: classes.path).sorted(), namesBefore)
    }

    /// A club says its own word.
    func testTheReDateAndMakeRoomSentencesSayTheCoursesWord() {
        XCTAssertEqual(
            RefusedForAnotherChange.redateClasses(section: 2, course: "CLUB", noun: .meeting, listIsBusy: false),
            "The meetings in Section 2 could not be re-dated because another change to CLUB is still being made."
        )
        XCTAssertEqual(
            RefusedForAnotherChange.makeRoomForClasses(section: 2, course: "CLUB", noun: .meeting, listIsBusy: true),
            "Room for new meetings could not be made in Section 2 because another change is still being made."
        )
    }

    /// Copy a Page, several refused (Round 23 number 1): each page's line,
    /// then "Wait a moment…" once, after the last of them. MUST FAIL with
    /// the second paragraph said after every page.
    func testCopyAPageSeveralRefusedListsThemThenSaysWaitOnce() {
        let skipped: [CopySkip] = [
            CopySkip(name: "Unit 1, Day 1", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U", listIsBusy: true),
            CopySkip(name: "Unit 1, Day 2", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U", listIsBusy: true),
            CopySkip(name: "Unit 1, Day 3", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U", listIsBusy: true),
        ]
        XCTAssertEqual(CopyPageResultView.skipLines(for: skipped, couldNotBeRemoved: [], noun: .class), [
            RefusedForAnotherChange.copyPage(page: "Unit 1, Day 1", course: "ICS3U", listIsBusy: true),
            RefusedForAnotherChange.copyPage(page: "Unit 1, Day 2", course: "ICS3U", listIsBusy: true),
            RefusedForAnotherChange.copyPage(page: "Unit 1, Day 3", course: "ICS3U", listIsBusy: true),
            RefusedForAnotherChange.waitAMoment,
        ])
    }

    /// One page refused still reads as its two paragraphs, the wait straight
    /// after it, and a page skipped for another reason keeps its own
    /// sentence after them.
    func testCopyAPageOneRefusedBesideAnotherSkip() {
        let skipped: [CopySkip] = [
            CopySkip(name: "Unit 1, Day 2", reason: .aPageOfThatNameIsAlreadyHere),
            CopySkip(name: "Unit 1, Day 1", reason: .anotherChangeIsStillBeingMade, courseCode: "ICS3U", listIsBusy: false),
        ]
        XCTAssertEqual(CopyPageResultView.skipLines(for: skipped, couldNotBeRemoved: [], noun: .class), [
            RefusedForAnotherChange.copyPage(page: "Unit 1, Day 1", course: "ICS3U", listIsBusy: false),
            RefusedForAnotherChange.waitAMoment,
            CopyPageWording.aPageOfThatNameIsAlreadyHere(page: "Unit 1, Day 2"),
        ])
    }

    // MARK: - Tests: ruling 220.2, the sheets with Try Again (#1068)

    /// Publish, Hide and Duplicate with the list held: each its own sentence,
    /// naming no course, with Try Again, which goes in once the other change
    /// has finished. MUST FAIL with "Nothing was changed." said.
    func testPublishHideAndDuplicateSayTheirSentences() async throws {
        let ending: String = "because another change is still being made."
        let changes: [(call: AssistToolCall, expected: String, hidesFirst: Bool)] = [
            (SectionVerbs.publishPages(course: "ICS3U", section: 1, names: [
                "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2",
             ], planning: false), "The pages you ticked could not be published " + ending, true),
            (SectionVerbs.publishPages(course: "ICS3U", section: 1, names: [
                "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2", "section1/All Classes/Unit 1, Day 3",
             ], planning: false), "Unit 1 could not be published " + ending, true),
            (SectionVerbs.hidePages(course: "ICS3U", section: 1, names: [
                "section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2",
             ], planning: false), "The pages you ticked could not be hidden " + ending, false),
            (SectionVerbs.duplicateAsNextClass(
                course: "ICS3U", section: 1, sourcePath: "section1/All Classes/Unit 1, Day 1.md", planning: false
             ), "The page could not be duplicated " + ending, true),
        ]
        for change in changes {
            let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
            try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
            let days: [String] = ["2026-09-08", "2026-09-10", "2026-09-14"]
            for number in 1...3 {
                try AssistFixture.write(
                    page: "Unit 1, Day \(number)", publish: change.hidesFirst ? "false" : "true",
                    date: days[number - 1], body: "Body.", in: made.course
                )
            }
            try DuplicateAsNextClassTests.rememberTimetable(days + ["2026-09-16"], in: made.course)
            let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
            let before: [String: Data] = try contents(of: classes)

            let descriptor: Int32 = try holdTheListsLock()
            let outcome: AssistToolOutcome = await made.runner.run(call: change.call)
            close(descriptor)

            XCTAssertEqual(outcome.saveStopped?.title, change.expected, outcome.summary)
            XCTAssertEqual(outcome.saveStopped?.isForAnotherChange, true, change.expected)
            XCTAssertEqual(outcome.summary, RefusedForAnotherChange.said(change.expected))
            XCTAssertEqual(try contents(of: classes), before, change.expected)

            let again: AssistToolOutcome = await made.runner.run(call: change.call)
            XCTAssertNil(again.saveStopped, again.summary)
            XCTAssertNotEqual(try contents(of: classes), before, change.expected)
        }
    }

    // MARK: - Tests: ruling 223.10, Add Class, Re-date Classes and Make Room

    /// Three classes, hidden unless `publish` says so, and days to spare, on a
    /// menu runner of its own.
    private func aSectionToChange(publish: String = "false") throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        // A day later than the section's, so a re-date has something to move.
        let days: [String] = ["2026-09-09", "2026-09-11", "2026-09-15"]
        for number in 1...3 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: publish, date: days[number - 1], body: "Body \(number).", in: made.course
            )
        }
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16", "2026-09-18", "2026-09-22"], in: made.course
        )
        return made
    }

    /// Each with the list held: its own sentence and the wait, with Cancel and
    /// Try Again over the plan or the choice, and the same change made once,
    /// not twice, when it is tried again. MUST FAIL with Done alone, and with
    /// the title or "Nothing was changed." beside the sentence.
    func testAddClassReDateAndMakeRoomHaveTryAgain() async throws {
        let ending: String = "because another change is still being made."
        let changes: [(
            kind: SectionVerbSheetModel.Kind, plan: AssistToolCall?, call: AssistToolCall, expected: String, pagesMade: Int
        )] = [
            (.addClass, nil, SectionVerbs.addNextClass(course: "ICS3U", section: 1),
             "The class could not be added " + ending, 1),
            (.addClass, nil, SectionVerbs.addNextClassInANewUnit(course: "ICS3U", section: 1),
             "The class could not be added " + ending, 1),
            (.reDateClasses, SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: true),
             SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false),
             "The classes in Section 1 could not be re-dated " + ending, 0),
            (.makeRoom, SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 2, planning: true),
             SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 2, planning: false),
             "Room for new classes could not be made in Section 1 " + ending, 2),
        ]
        for change in changes {
            let made: AssistFixture.Made = try aSectionToChange()
            let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
            let before: [String: Data] = try contents(of: classes)
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: change.kind, course: made.course, sectionNumber: 1, title: "t", item: .addClass
            )
            if let plan = change.plan {
                let planned: AssistToolOutcome = await made.runner.run(call: plan)
                XCTAssertTrue(planned.isPlan, planned.summary)
                model.planningCall = plan
                model.show(planned: planned)
            }
            let tableRead: ReDateTable? = model.reDateTable
            let stageBefore: SectionVerbSheetModel.Stage = model.stage
            model.stage = .working

            let descriptor: Int32 = try holdTheListsLock()
            let outcome: AssistToolOutcome = await made.runner.run(call: change.call)
            close(descriptor)

            XCTAssertEqual(outcome.saveStopped?.title, change.expected, outcome.summary)
            XCTAssertEqual(outcome.saveStopped?.isForAnotherChange, true, change.expected)
            XCTAssertEqual(outcome.summary, RefusedForAnotherChange.said(change.expected))
            XCTAssertEqual(try contents(of: classes), before, change.expected)
            model.show(finished: outcome)
            XCTAssertEqual(model.stage, stageBefore, change.expected)
            XCTAssertEqual(model.reDateTable, tableRead, change.expected)
            XCTAssertEqual(model.stoppedChange?.title, change.expected)
            XCTAssertEqual(model.stoppedChange?.paragraphs, [RefusedForAnotherChange.waitAMoment], change.expected)
            XCTAssertEqual(model.stoppedChange?.leaveButton, "Cancel", change.expected)
            XCTAssertEqual(model.stoppedChange?.tryAgainButton, "Try Again", change.expected)

            if let plan = change.plan {
                let plannedAgain: AssistToolOutcome = await made.runner.run(call: plan)
                XCTAssertTrue(model.hasShown(plannedAgain), "the plan read is not the one Try Again compares with")
            }
            let again: AssistToolOutcome = await made.runner.run(call: change.call)
            XCTAssertNil(again.saveStopped, again.summary)
            let after: [String: Data] = try contents(of: classes)
            XCTAssertNotEqual(after, before, change.expected)
            XCTAssertEqual(after.count, before.count + change.pagesMade, "Try Again did not make the change once")
        }
    }

    /// A model reads the class form, and the teacher the course's own word.
    func testAnotherChangeInAClubSaysMeetingToTheTeacherAlone() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeClub(noun: .meeting)
        let descriptor: Int32 = try holdTheListsLock()
        let outcome: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
        close(descriptor)
        XCTAssertEqual(
            outcome.saveStopped?.title, "The meetings in Section 1 could not be re-dated because another change is still being made."
        )
        XCTAssertEqual(outcome.summary, outcome.saveStopped?.asSentences)
        XCTAssertEqual(outcome.detail, RefusedForAnotherChange.said(
            "The classes in Section 1 could not be re-dated because another change is still being made."
        ))
    }

    /// Add Class refused before anything is planned, the Unit word being
    /// renamed: the same message, and Try Again makes a backup of its own,
    /// never leaning on an earlier change's. MUST FAIL with Done alone, and
    /// with the earlier change's backup counted.
    func testAddClassWhileTheUnitWordIsRenamedHasTryAgain() async throws {
        let expected: String = "The class could not be added because another change to ICS3U is still being made."
        let calls: [AssistToolCall] = [
            SectionVerbs.addNextClass(course: "ICS3U", section: 1),
            SectionVerbs.addNextClassInANewUnit(course: "ICS3U", section: 1),
        ]
        for call in calls {
            let made: AssistFixture.Made = try aSectionToChange()
            let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
            let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
            var copies: Int = 0
            verbs.toolRunner.backUpACourse = { (_: Course, folder: URL, _: BackupOccasion) in
                copies += 1
                let copy: URL = folder.appendingPathComponent("copy \(copies).zip")
                try Data("a copy".utf8).write(to: copy)
                return copy
            }
            func add(isTryingAgain: Bool) async -> AssistToolOutcome {
                return await verbs.perform(
                    call, item: .addClass, courseCode: "ICS3U", sectionNumber: 1, isTryingAgain: isTryingAgain
                )
            }
            _ = await add(isTryingAgain: false)
            XCTAssertEqual(copies, 1)
            let before: [String: Data] = try contents(of: classes)

            let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
                CourseActivity.beginUnitWordRename(folderPath: made.course.workingFolderPath, courseCode: "ICS3U")
            )
            let stopped: AssistToolOutcome = await add(isTryingAgain: false)
            CourseActivity.endUnitWordRename(claim)
            XCTAssertEqual(stopped.saveStopped?.title, expected, stopped.summary)
            XCTAssertEqual(stopped.saveStopped?.isForAnotherChange, true)
            XCTAssertEqual(try contents(of: classes), before)
            XCTAssertEqual(copies, 1)

            let again: AssistToolOutcome = await add(isTryingAgain: true)
            XCTAssertNil(again.saveStopped, again.summary)
            XCTAssertEqual(copies, 2, "the class was added with no backup of its own")
            XCTAssertEqual(try contents(of: classes).count, before.count + 1, again.summary)
        }
    }

    /// Several classes asked for at once, at the change and while the Unit
    /// word is renamed (ruling 220.3). MUST FAIL with "The class could not be
    /// added": the count dropped, or written as 1.
    func testSeveralClassesWaitingAreCalledClasses() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "Body.", in: made.course)
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16"], in: made.course
        )
        let asked: [String: Any] = ["unit": 1, "howMany": 3]
        let descriptor: Int32 = try holdTheListsLock()
        let busy: AssistToolOutcome = await AssistFixture.run("add_classes", with: asked, on: made.runner)
        close(descriptor)
        XCTAssertEqual(busy.summary, RefusedForAnotherChange.said(
            "The classes could not be added because another change is still being made."
        ))

        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: made.course.workingFolderPath, courseCode: "ICS3U")
        )
        let planned: AssistToolOutcome = await AssistFixture.run("plan_add_classes", with: asked, on: made.runner)
        let added: AssistToolOutcome = await AssistFixture.run("add_classes", with: asked, on: made.runner)
        CourseActivity.endUnitWordRename(claim)
        for refused in [planned, added] {
            XCTAssertEqual(refused.summary, RefusedForAnotherChange.said(
                "The classes could not be added because another change to ICS3U is still being made."
            ))
        }
    }

    // MARK: - Tests: which copy of the course Try Again uses

    /// The contract's cases: what stops a change, how many times, and whether
    /// the one copy left is the first one saved.
    private func copyCases() throws -> [(stoppedBy: String, refusedTimes: Int, theFirstOne: Bool)] {
        let undo: [String: Any] = try XCTUnwrap(UndoContractReplay.contract("shared-rules.json")["undo"] as? [String: Any])
        let saves: [String: Any] = try XCTUnwrap(undo["savesOfSeveralPages"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(saves["theCopyOfTheCourse"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        var read: [(stoppedBy: String, refusedTimes: Int, theFirstOne: Bool)] = []
        for each in cases {
            XCTAssertEqual(try XCTUnwrap(each["expectCopies"] as? Int), 1)
            read.append((
                stoppedBy: try XCTUnwrap(each["stoppedBy"] as? String),
                refusedTimes: try XCTUnwrap(each["refusedTimes"] as? Int),
                theFirstOne: try XCTUnwrap(each["expectTheFirstOne"] as? Bool)
            ))
        }
        return read
    }

    /// The course's backups on the disk now, by name.
    private func backups(of course: Course) -> Set<String> {
        let folder: URL = course.directoryURL.deletingLastPathComponent().appendingPathComponent("_backups/\(course.code)")
        return Set((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? [])
    }

    /// Five earlier backups of the kind the menus save, as an afternoon's leave.
    private func layDownFiveEarlierBackups(of course: Course) throws -> Set<String> {
        let folder: URL = course.directoryURL.deletingLastPathComponent().appendingPathComponent("_backups/\(course.code)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        var names: Set<String> = []
        for day in 1...5 {
            let name: String = CourseArchiver.backupName(
                code: course.code, stamp: "2026-09-0\(day)_120000", for: .menu(sectionNumber: 1, inMenu: .section), inFolder: folder.path
            )
            try Data("an earlier backup".utf8).write(to: folder.appendingPathComponent(name))
            names.insert(name)
        }
        return names
    }

    /// Makes `change` while something stops it, which has gone by the time
    /// this returns.
    private func whileStopped(by stoppedBy: String, _ change: @MainActor () async -> Void) async throws {
        if stoppedBy == "aPageInUse" {
            let brief: JournaledStep.Patience = JournaledStep.Patience(tryFor: .milliseconds(60), between: .milliseconds(10))
            UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 0 }
            defer { UndoKillPoints.fileInUseAtSwap = nil }
            await JournaledStep.$patience.withValue(brief) {
                await change()
            }
        } else {
            let descriptor: Int32 = try holdTheListsLock()
            defer { close(descriptor) }
            await change()
        }
    }

    /// The menus: one backup belongs to the change however often it is
    /// refused, the newest after another change, and it pushes out one earlier
    /// backup, as any change does. MUST FAIL with the copy saved before the
    /// other change used by Try Again, and with it left beside the new one.
    func testTheMenusKeepOneBackupHoweverOftenAChangeIsRefused() async throws {
        let pages: [String] = ["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"]
        let publish: AssistToolCall = SectionVerbs.publishPages(course: "ICS3U", section: 1, names: pages, planning: false)
        let hide: AssistToolCall = SectionVerbs.hidePages(course: "ICS3U", section: 1, names: pages, planning: false)
        let everyCall: [AssistToolCall] = [
            publish, hide,
            SectionVerbs.duplicateAsNextClass(
                course: "ICS3U", section: 1, sourcePath: "section1/All Classes/Unit 1, Day 1.md", planning: false
            ),
            SectionVerbs.addNextClass(course: "ICS3U", section: 1),
            SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false),
            SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false),
        ]
        for run in try copyCases() {
            let calls: [AssistToolCall] = run.stoppedBy == "aPageInUse" ? [publish] : everyCall
            for (index, call) in calls.enumerated() {
                let place: String = "\(run.stoppedBy) \(run.refusedTimes), call \(index)"
                let made: AssistFixture.Made = try aSectionToChange(publish: calls.count > 1 && index == 1 ? "true" : "false")
                let earlier: Set<String> = try layDownFiveEarlierBackups(of: made.course)
                let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
                var first: Set<String> = []
                for attempt in 1...run.refusedTimes {
                    try await whileStopped(by: run.stoppedBy) {
                        let stopped: AssistToolOutcome = await verbs.perform(
                            call, item: .publishPages, courseCode: "ICS3U", sectionNumber: 1, isTryingAgain: attempt > 1
                        )
                        XCTAssertNotNil(stopped.saveStopped, "\(place): \(stopped.summary)")
                    }
                    let now: Set<String> = backups(of: made.course)
                    XCTAssertEqual(now.subtracting(earlier).count, 1, "\(place), after \(attempt)")
                    XCTAssertEqual(now.intersection(earlier).count, 4, "\(place), after \(attempt)")
                    if attempt == 1 {
                        first = now.subtracting(earlier)
                    }
                }
                let again: AssistToolOutcome = await verbs.perform(
                    call, item: .publishPages, courseCode: "ICS3U", sectionNumber: 1, isTryingAgain: true
                )
                XCTAssertNil(again.saveStopped, "\(place): \(again.summary)")
                let left: Set<String> = backups(of: made.course)
                XCTAssertEqual(left.subtracting(earlier).count, 1, place)
                XCTAssertEqual(left.subtracting(earlier) == first, run.theFirstOne, place)
                XCTAssertEqual(left.intersection(earlier).count, 4, place)
            }
        }
    }

    /// A new backup that cannot be saved leaves the old one, and the next Try
    /// Again replaces it. A change begun afresh leaves an earlier change's
    /// alone. MUST FAIL with the old one forgotten, or deleted first.
    func testTheOldBackupStaysUntilANewOneIsSaved() async throws {
        let made: AssistFixture.Made = try aSectionToChange()
        let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
        func add(isTryingAgain: Bool) async -> AssistToolOutcome {
            return await verbs.perform(
                SectionVerbs.addNextClass(course: "ICS3U", section: 1), item: .addClass,
                courseCode: "ICS3U", sectionNumber: 1, isTryingAgain: isTryingAgain
            )
        }
        try await whileStopped(by: "anotherChange") {
            _ = await add(isTryingAgain: false)
        }
        let first: Set<String> = backups(of: made.course)
        XCTAssertEqual(first.count, 1)

        let saves: @MainActor (Course, URL, BackupOccasion) async throws -> URL = verbs.toolRunner.backUpACourse
        verbs.toolRunner.backUpACourse = { (_: Course, _: URL, _: BackupOccasion) in
            throw CocoaError(.fileWriteUnknown)
        }
        let notBackedUp: AssistToolOutcome = await add(isTryingAgain: true)
        XCTAssertNotNil(notBackedUp.backupStopped, notBackedUp.summary)
        XCTAssertEqual(backups(of: made.course), first)

        verbs.toolRunner.backUpACourse = saves
        let added: AssistToolOutcome = await add(isTryingAgain: true)
        XCTAssertNil(added.saveStopped, added.summary)
        let second: Set<String> = backups(of: made.course)
        XCTAssertEqual(second.count, 1)
        XCTAssertNotEqual(second, first)

        _ = await add(isTryingAgain: false)
        XCTAssertEqual(backups(of: made.course).count, 2)
        XCTAssertTrue(second.isSubset(of: backups(of: made.course)), "an earlier change's backup was deleted")
    }

    /// The sheet says that it goes on with the change another one stopped, a
    /// changed plan shown first or not, until a stop of another kind.
    func testTheSheetRemembersThatAnotherChangeStoppedIt() async throws {
        let made: AssistFixture.Made = try aSectionToChange()
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .makeRoom, course: made.course, sectionNumber: 1, title: "t", item: .addClass
        )
        let plan: AssistToolCall = SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: true)
        model.show(planned: await made.runner.run(call: plan))
        try await whileStopped(by: "anotherChange") {
            model.show(finished: await made.runner.run(
                call: SectionVerbs.makeRoom(course: "ICS3U", section: 1, unit: 1, atDay: 2, howMany: 1, planning: false)
            ))
        }
        XCTAssertTrue(model.wasStoppedForAnotherChange)
        model.show(planned: await made.runner.run(call: plan))
        XCTAssertTrue(model.wasStoppedForAnotherChange, "the copy to replace was forgotten with a changed plan")
        model.show(finished: AssistToolOutcome(
            summary: "s", detail: "d", shouldContinue: false,
            saveStopped: SaveThatStopped(title: "The class was not added.", row: nil)
        ))
        XCTAssertFalse(model.wasStoppedForAnotherChange)
    }

    /// The links checklist, the same. MUST FAIL with the stopped press's copy
    /// used again, or left beside the new one.
    func testTheLinksChecklistKeepsOneBackupHoweverOftenItIsRefused() async throws {
        for run in try copyCases() {
            let place: String = "\(run.stoppedBy) \(run.refusedTimes)"
            let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
            let made: AssistFixture.Made = try AssistFixture.makeRunner()
            _ = try LinksChecklistTests.layOut(testCase, made: made)
            let earlier: Set<String> = try layDownFiveEarlierBackups(of: made.course)
            let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
                course: made.course, sectionNumber: 1, workspaceURL: made.root,
                offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
                answered: nil, occasion: .fromTheBand
            )
            model.ticked = ["Concepts/Glossary"]
            var first: Set<String> = []
            for attempt in 1...run.refusedTimes {
                try await whileStopped(by: run.stoppedBy) {
                    await model.publish()
                }
                guard case .saveStopped = model.stage else {
                    return XCTFail("\(place): not stopped: \(model.stage)")
                }
                let now: Set<String> = backups(of: made.course).subtracting(earlier)
                XCTAssertEqual(now.count, 1, place)
                if attempt == 1 {
                    first = now
                }
            }
            await model.publish()
            guard case .done = model.stage else {
                return XCTFail("\(place): Try Again did not publish: \(model.stage)")
            }
            let left: Set<String> = backups(of: made.course)
            XCTAssertEqual(left.subtracting(earlier).count, 1, place)
            XCTAssertEqual(left.subtracting(earlier) == first, run.theFirstOne, place)
            XCTAssertEqual(left.intersection(earlier).count, 4, place)
        }
    }

    /// Get Ready for the Start of the Year, whose backups nothing else clears.
    /// MUST FAIL with the stopped Go's copy used again, or left beside the new one.
    func testGetReadyKeepsOneBackupHoweverOftenItIsRefused() async throws {
        for run in try copyCases() {
            let place: String = "\(run.stoppedBy) \(run.refusedTimes)"
            let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
            let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
            _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
            let model: StartOfYearSheetModel = StartOfYearSheetModel(
                course: made.course, sectionNumber: 1, workspaceURL: made.root
            )
            model.load()
            var first: Set<String> = []
            for attempt in 1...run.refusedTimes {
                try await whileStopped(by: run.stoppedBy) {
                    if attempt == 1 {
                        await model.goAhead()
                    } else {
                        await model.tryAgain()
                    }
                }
                guard case .saveStopped = model.stage else {
                    return XCTFail("\(place): not stopped: \(model.stage)")
                }
                XCTAssertEqual(backups(of: made.course).count, 1, place)
                if attempt == 1 {
                    first = backups(of: made.course)
                }
            }
            await model.tryAgain()
            guard case .done = model.stage else {
                return XCTFail("\(place): Try Again did not make it ready: \(model.stage)")
            }
            XCTAssertEqual(backups(of: made.course).count, 1, place)
            XCTAssertEqual(backups(of: made.course) == first, run.theFirstOne, place)
        }
    }

    /// Get Ready's list, shown again because the other change altered a page,
    /// still knows the copy its next Go replaces: one backup, the new one.
    /// MUST FAIL with that copy forgotten when the list is shown again.
    func testGetReadysListShownAgainStillKnowsTheCopyToReplace() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        model.load()
        try await whileStopped(by: "anotherChange") {
            await model.goAhead()
        }
        guard case .saveStopped = model.stage else {
            return XCTFail("not stopped: \(model.stage)")
        }
        let first: Set<String> = backups(of: made.course)
        XCTAssertEqual(first.count, 1)

        try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", body: "Three.", in: made.course)
        await model.tryAgain()
        guard case .ready = model.stage else {
            return XCTFail("the list was not shown again: \(model.stage)")
        }
        XCTAssertEqual(model.notice, StartOfYearWording.changedSinceShown)
        XCTAssertEqual(backups(of: made.course), first)

        await model.goAhead()
        guard case .done = model.stage else {
            return XCTFail("Go did not make it ready: \(model.stage)")
        }
        let left: Set<String> = backups(of: made.course)
        XCTAssertEqual(left.count, 1)
        XCTAssertNotEqual(left, first)
    }

    /// A copy of a class, refused at its plan: the choice stays behind the
    /// message, and the plan, never shown yet, is shown before it is made.
    func testACopyRefusedAtItsPlanIsShownItsPlanByTryAgain() async throws {
        let made: AssistFixture.Made = try aSectionToChange()
        let source: String = "section1/All Classes/Unit 1, Day 1.md"
        let plan: AssistToolCall = SectionVerbs.duplicateAsNextClass(
            course: "ICS3U", section: 1, sourcePath: source, planning: true
        )
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .addClass, course: made.course, sectionNumber: 1, title: "t", item: .addClass
        )
        model.way = .asACopyOfAClass
        model.chosenSource = source
        model.planningCall = plan
        model.stage = .working
        let claim: CourseActivity.UnitWordRenameClaim = try XCTUnwrap(
            CourseActivity.beginUnitWordRename(folderPath: made.course.workingFolderPath, courseCode: "ICS3U")
        )
        let stopped: AssistToolOutcome = await made.runner.run(call: plan)
        CourseActivity.endUnitWordRename(claim)
        model.show(finished: stopped)
        XCTAssertEqual(
            model.stoppedChange?.title, "The class could not be added because another change to ICS3U is still being made."
        )
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertEqual(model.way, .asACopyOfAClass)
        XCTAssertEqual(model.chosenSource, source, "the class chosen was lost")
        XCTAssertFalse(model.hasNoPlanToTryAgain, "a copy would be made with no plan shown")
        let planned: AssistToolOutcome = await made.runner.run(call: plan)
        XCTAssertTrue(planned.isPlan, planned.summary)
        XCTAssertFalse(model.hasShown(planned), "a plan never shown would be carried out")
    }

    /// The links checklist and Get Ready for the Start of the Year, the same.
    func testTheLinksChecklistAndGetReadySayTheirSentences() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let checklist: AssistFixture.Made = try AssistFixture.makeRunner()
        _ = try LinksChecklistTests.layOut(testCase, made: checklist)
        let sheet: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: checklist.course, sectionNumber: 1, workspaceURL: checklist.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        sheet.ticked = ["Concepts/Glossary"]
        let held: Int32 = try holdTheListsLock()
        await sheet.publish()
        close(held)
        guard case .saveStopped(let notPublished) = sheet.stage else {
            return XCTFail("not stopped: \(sheet.stage)")
        }
        XCTAssertEqual(
            notPublished.asSentences,
            RefusedForAnotherChange.said("The pages you ticked could not be published because another change is still being made.")
        )
        await sheet.publish()
        guard case .done = sheet.stage else {
            return XCTFail("Try Again did not publish: \(sheet.stage)")
        }

        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        _ = try StartOfYearTests.layOut(try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course)
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        model.load()
        let heldAgain: Int32 = try holdTheListsLock()
        await model.goAhead()
        close(heldAgain)
        guard case .saveStopped(let notReady, _) = model.stage else {
            return XCTFail("not stopped: \(model.stage)")
        }
        XCTAssertEqual(
            notReady.asSentences,
            RefusedForAnotherChange.said(
                "ICS3U Section 1 could not be made ready for the start of the year because another change is still being made."
            )
        )
        await model.tryAgain()
        guard case .done = model.stage else {
            return XCTFail("Try Again did not make it ready: \(model.stage)")
        }
    }

    /// Every file in `folder`, by name.
    private func contents(of folder: URL) throws -> [String: Data] {
        var held: [String: Data] = [:]
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) {
            held[name] = try Data(contentsOf: folder.appendingPathComponent(name))
        }
        return held
    }

    /// The Unit word's "Rename…" (Round 23 number 4): greyed while the
    /// course is being renamed or restored, with the other controls'
    /// reason line; free otherwise. MUST FAIL with the button left free.
    func testTheUnitWordsRenameWaitsForARenameOrARestoreOfTheCourse() throws {
        let course: Course = try makeCourse()
        XCTAssertNil(CourseSettingsView.whyTheUnitWordRenameWaits(course: course))
        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginCourseRename(folderPath: course.workingFolderPath, from: "ICS3U", to: "ICS4U")
        )
        XCTAssertEqual(CourseSettingsView.whyTheUnitWordRenameWaits(course: course), CourseActivity.availableOnceTheCourseIsRenamed)
        CourseActivity.endFolderRename(claim)
        CourseActivity.beginRestore(folderPath: course.workingFolderPath, courseCode: "ICS3U")
        XCTAssertEqual(CourseSettingsView.whyTheUnitWordRenameWaits(course: course), CourseActivity.availableOnceTheCourseIsRestored)
        CourseActivity.reset()
        XCTAssertNil(CourseSettingsView.whyTheUnitWordRenameWaits(course: course))
    }

    /// The button reads that reason: greyed by it, and the line shown under it.
    func testTheUnitWordsRenameButtonIsGreyedByItsReason() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()
        let settings: String = try String(
            contentsOf: views.appendingPathComponent("CourseSettings/CourseSettingsView.swift"), encoding: .utf8
        )
        XCTAssertTrue(
            settings.contains(".disabled(configuration.classPageNaming.isNumbered || unitWordRenameWaits != nil || folderIsAway)"), "greyed"
        )
        XCTAssertTrue(settings.contains("Text(unitWordRenameWaits)"), "and says why")
    }
}
