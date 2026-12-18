import XCTest
@testable import QuartzTeachers

/// #899 u7-6b-2: Restore Section N from Restore from Backup… is ONE step,
/// all or none: one `replaceContents` at `courses/<CODE>/section<N>` (the
/// section's folder and its files outside it; before: the safety archive the
/// menu made first, with what it leaves out inside the section held; after:
/// the backup), then the shared pages' per-section lines, planned before the
/// swap and written exactly as planned. Undo and Redo byte for byte; a kill
/// at any moment leaves all or none; the assistant window's own restore is
/// one step too since M6, under its own key.
@MainActor
final class UndoRestoreSectionStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var fixtures: [OneSectionFixture] = []

    static let handSpacedConfig: String = """
    {
      "course_code" :  "ICS3U",
        "course_name": "One Section Restore Test Course",
      "section_numbers": [ 1, 2 ],
      "per_section_folders": [ "All Classes" ]
    }

    """

    static let accentedPage: String = "Résumé du cours.md"

    static func accentedText(_ value: String) -> String {
        return "---\r\ntitle: Résumé\r\npublishForSection2: " + value + "\r\n---\r\nPartagé.\r\n"
    }

    static let checklist: String = ".publish_state/section2.links-checklist.json"

    static let leftOutPage: String = "section2/node_modules/pkg/index.js"

    // MARK: - Setting up

    override func setUp() async throws {
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-restore-section-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        for fixture in fixtures {
            fixture.tearDown()
        }
        fixtures = []
        try? FileManager.default.removeItem(at: listFolder)
    }

    func setUpAgain() async throws {
        try await tearDown()
        try await setUp()
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func root(_ fixture: OneSectionFixture) -> URL {
        return fixture.coursesDirectoryURL.deletingLastPathComponent()
    }

    /// A course backed up by the Section menu for Section 2, then changed:
    /// Section 2 ruined, its class dates moved, its key flipped on the
    /// outline and on an accented CR LF page, a shared page made since, a
    /// left-out folder inside the section, the links checklist written; and
    /// the safety archive made, as the menu makes it before the restore.
    func makeCourse() async throws -> (fixture: OneSectionFixture, item: BackupItem, archive: URL) {
        let fixture: OneSectionFixture = try OneSectionFixture()
        fixtures.append(fixture)
        try fixture.write(UndoRestoreSectionStepTests.handSpacedConfig, to: fixture.outside("course_config.json"))
        try fixture.write(UndoRestoreSectionStepTests.accentedText("false"), to: fixture.outside(UndoRestoreSectionStepTests.accentedPage))
        try fixture.write("{\"days\":[\"2025-09-04\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        let item: BackupItem = try await fixture.backUp()

        try fixture.write("ruined", to: fixture.page(in: 2))
        try fixture.write("{\"days\":[\"2026-09-03\"]}", to: fixture.outside(".internal/timetable/section2.json"))
        try fixture.write(
            "---\ntitle: Course Outline\npublishForSection1: true\npublishForSection2: true\n---\nThe outline every section shares.",
            to: fixture.outlineURL
        )
        try fixture.write(UndoRestoreSectionStepTests.accentedText("true"), to: fixture.outside(UndoRestoreSectionStepTests.accentedPage))
        try fixture.write("---\ntitle: Made Since\npublish: true\n---\nNew.", to: fixture.outside("Made Since.md"))
        try fixture.write("left out\n", to: fixture.outside(UndoRestoreSectionStepTests.leftOutPage))
        try fixture.write("{\"offer\": true}\n", to: fixture.outside(UndoRestoreSectionStepTests.checklist))
        let archive: URL = try await CourseArchiver.archiveCourse(fixture.course, coursesDirectoryURL: fixture.coursesDirectoryURL)
        return (fixture, item, archive)
    }

    @discardableResult
    func restore(
        _ made: (fixture: OneSectionFixture, item: BackupItem, archive: URL),
        hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks.real
    ) throws -> OneSectionRestore.Outcome {
        return try CourseRestorer.restoreSectionFromTheMenu(
            2, from: made.item, coursesDirectoryURL: made.fixture.coursesDirectoryURL,
            safetyArchive: made.archive, hooks: hooks
        )
    }

    func stepsOnTheList() throws -> [UndoStepRecord] {
        return try journal().read().stepsOnTheList
    }

    func undo(_ fixture: OneSectionFixture) -> UndoOutcome {
        let workingRoot: URL = root(fixture)
        return journal().undoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func redo(_ fixture: OneSectionFixture) -> UndoOutcome {
        let workingRoot: URL = root(fixture)
        return journal().redoNewest(resolveRoot: { _ in workingRoot }, places: UndoMemoryPlaces())
    }

    func relative(_ url: URL, under root: URL) -> String {
        let prefix: String = root.standardizedFileURL.resolvingSymlinksInPath().path + "/"
        let full: String = url.standardizedFileURL.resolvingSymlinksInPath().path
        return full.hasPrefix(prefix) ? String(full.dropFirst(prefix.count)) : full
    }

    func withoutTheChecklist(_ snapshot: [String: Data]) -> [String: Data] {
        var result: [String: Data] = snapshot
        result[UndoRestoreSectionStepTests.checklist] = nil
        return result
    }

    /// A step in flight, as a process stopped in it, writing `paths`.
    func beginAStep(writing paths: [String], root: URL) throws -> Int {
        let id: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
        let folder: UndoWorkingFolder = UndoWorkingFolder(id: id, pathAtTheTime: root.path)
        let list: UndoJournal = journal()
        return try list.withLock { (writer: UndoJournalWriter) -> Int in
            let seq: Int = writer.fold.highestSeq + 1
            var ops: [UndoOp] = []
            for path in paths {
                ops.append(UndoOp(kind: "writeFile", path: path))
            }
            let step: UndoStep = UndoStep(
                seq: seq, madeAt: "2026-12-15T00:00:00Z", action: nil, madeBy: nil, workingFolder: folder,
                course: "ICS3U", section: 2, actionClass: nil, holds: nil, ops: ops
            )
            try writer.append(UndoEventLine(seq: seq, event: .begin, step: step, process: list.process))
            return seq
        }
    }

    // MARK: - Tests: the step

    /// One step, its ops in order: the section's `replaceContents` (before:
    /// the safety archive, with the left-out folder inside the section held;
    /// after: the backup; `outside` the restore's own list), then each
    /// shared page the restore rewrote.
    func testRestoreSectionIsOneStepWithItsOpsInOrder() async throws {
        let made = try await makeCourse()
        let workingRoot: URL = root(made.fixture)

        let outcome: OneSectionRestore.Outcome = try restore(made)

        XCTAssertEqual(outcome.pagesMadeSinceHidden, 1, "the count told to the teacher comes from the plan")
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1, "one step, never two or none")
        let step: UndoStep = try XCTUnwrap(steps.first).step
        XCTAssertEqual(step.action?.key, "restoreFromBackup")
        XCTAssertEqual(step.holds, "section")
        XCTAssertEqual(step.section, 2)
        let first: UndoOp = try XCTUnwrap(step.ops.first)
        XCTAssertEqual(first.knownKind, .replaceContents)
        XCTAssertEqual(first.path, "courses/ICS3U/section2")
        XCTAssertEqual(first.outside, UndoReplaceContents.outsidePaths(courseCode: "ICS3U", section: 2))
        XCTAssertEqual(first.contentsBefore?.zip, relative(made.archive, under: workingRoot), "before is the safety archive")
        XCTAssertEqual(first.contentsAfter?.zip, relative(made.item.fileURL, under: workingRoot), "after is the backup")
        XCTAssertNotNil(first.leftOut, "the left-out folder inside the section is held")
        var pagePaths: Set<String> = []
        var index: Int = 0
        for op in step.ops {
            if index > 0 {
                XCTAssertNotEqual(op.knownKind, .replaceContents, "the section's op comes first, alone")
                pagePaths.insert(op.path ?? "")
            }
            index += 1
        }
        XCTAssertEqual(pagePaths, [
            "courses/ICS3U/Course Outline.md",
            "courses/ICS3U/" + UndoRestoreSectionStepTests.accentedPage,
            "courses/ICS3U/Made Since.md",
        ])
    }

    /// Undo brings the whole course back byte for byte (the accented CR LF
    /// page, the hand-spaced settings, the left-out folder inside the
    /// section) but the links checklist, which the restore throws away on
    /// Undo and on Redo alike; Redo puts the restore back byte for byte.
    func testUndoAndRedoAreByteForByte() async throws {
        let made = try await makeCourse()
        let asItWas: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        try restore(made)
        let restored: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        XCTAssertNil(restored[UndoRestoreSectionStepTests.checklist], "the restore threw the checklist away")
        let seq: Int = try XCTUnwrap(try stepsOnTheList().first).step.seq

        try made.fixture.write("{\"offer\": true}\n", to: made.fixture.outside(UndoRestoreSectionStepTests.checklist))
        XCTAssertEqual(undo(made.fixture), .undone(seq: seq))
        let undone: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        XCTAssertNil(undone[UndoRestoreSectionStepTests.checklist], "Undo discards the checklist")
        XCTAssertEqual(undone, withoutTheChecklist(asItWas), "the course exactly as before the restore")
        XCTAssertEqual(
            undone["course_config.json"], Data(UndoRestoreSectionStepTests.handSpacedConfig.utf8), "the settings' own spacing"
        )

        try made.fixture.write("{\"offer\": true}\n", to: made.fixture.outside(UndoRestoreSectionStepTests.checklist))
        XCTAssertEqual(redo(made.fixture), .redone(seq: seq))
        let redone: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
        XCTAssertNil(redone[UndoRestoreSectionStepTests.checklist], "Redo discards the checklist")
        XCTAssertEqual(redone, restored, "the restore again, byte for byte")
    }

    /// A shared page edited since the restore: Undo is not made, and the
    /// course is left exactly as it is.
    func testASharedPageEditedSinceGreysUndo() async throws {
        let made = try await makeCourse()
        try restore(made)
        let edited: String = "---\ntitle: Course Outline\npublishForSection1: true\npublishForSection2: maybe\n---\nEdited."
        try made.fixture.write(edited, to: made.fixture.outlineURL)
        let now: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)

        let outcome: UndoOutcome = undo(made.fixture)

        if case .undone = outcome {
            XCTFail("an edited shared page was undone over")
        }
        XCTAssertEqual(try OneSectionFixture.snapshot(of: made.fixture.courseURL), now, "nothing written")
    }

    /// The review of u7-6b-1, LOW 1: the step is judged on the same list of
    /// outside files the swap moves; a step naming another list cannot be
    /// told, so it greys.
    func testAStepNamingAnotherOutsideListCannotBeTold() async throws {
        let made = try await makeCourse()
        try restore(made)
        let op: UndoOp = try XCTUnwrap(try stepsOnTheList().first?.step.ops.first)
        XCTAssertEqual(UndoReplaceContents.state(of: op, root: root(made.fixture)), .after)

        var shorter: UndoOp = op
        var outside: [String] = op.outside ?? []
        outside.removeLast()
        shorter.outside = outside

        XCTAssertEqual(UndoReplaceContents.state(of: shorter, root: root(made.fixture)), .cannotTell)
    }

    /// The step is kept off the restore's own set-aside; another step in
    /// flight in the section is set aside as before.
    func testTheStepIsNotSetAsideByItsOwnRestore() async throws {
        let made = try await makeCourse()
        let other: Int = try beginAStep(writing: ["courses/ICS3U/section2/index.md"], root: root(made.fixture))

        try restore(made)

        let fold: UndoFold = try journal().read()
        XCTAssertEqual(fold.records[other]?.phase, .interrupted, "the other step in flight is set aside")
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1)
        XCTAssertEqual(steps.first?.step.action?.key, "restoreFromBackup", "the restore's own step stays on the list")
        // Set aside by its own restore, the step would carry the section's
        // files as set aside (a filesReplacedByARestore line), so recovery
        // would never judge or write them.
        XCTAssertEqual(steps.first?.setAsidePaths ?? ["no step"], [], "none of the step's own files is set aside")
    }

    /// The assistant window's Restore Section N is ONE step since #899 M6
    /// (Round 27 number 1), its own key, and the step in flight in the
    /// section is set aside as before, but never its own.
    func testTheAssistantsRestoreIsOneStepAndSetsAsideAsBefore() async throws {
        let made = try await makeCourse()
        let other: Int = try beginAStep(writing: ["courses/ICS3U/section2/index.md"], root: root(made.fixture))

        _ = try CourseRestorer.restoreSectionSayingWhatWasKept(
            2, from: made.item, coursesDirectoryURL: made.fixture.coursesDirectoryURL
        )

        let fold: UndoFold = try journal().read()
        XCTAssertEqual(fold.records[other]?.phase, .interrupted, "set aside as before")
        let steps: [UndoStepRecord] = try stepsOnTheList()
        XCTAssertEqual(steps.count, 1, "one step")
        XCTAssertEqual(steps.first?.step.action?.key, UndoRestoreSectionStep.assistantWindowActionKey)
        XCTAssertEqual(steps.first?.setAsidePaths ?? ["no step"], [], "none of the step's own files is set aside")
    }

    /// Through the workspace, the way the alert calls it: the archive the
    /// menu makes first is the step's before side.
    func testTheMenusArchiveIsTheStepsBeforeSide() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousTrail
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Original.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        let course: Course = try XCTUnwrap(found)
        let coursesURL: URL = made.root.appendingPathComponent("courses")
        let backupURL: URL = try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: coursesURL, for: .menu(sectionNumber: 1, inMenu: .section)
        )
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))
        try "Changed since.".write(to: AssistFixture.pageURL(of: "Unit 1, Day 1", in: course), atomically: true, encoding: .utf8)

        await workspace.restoreOneSection(1, from: item)

        let archived: [ArchivedItem] = WorkspaceModel.findArchivedItems(in: coursesURL)
        XCTAssertEqual(archived.count, 1)
        let step: UndoStep = try XCTUnwrap(try stepsOnTheList().first).step
        XCTAssertEqual(step.action?.key, "restoreFromBackup")
        let before: String = try XCTUnwrap(step.ops.first?.contentsBefore?.zip)
        XCTAssertTrue(before.hasSuffix("/" + (archived.first?.fileURL.lastPathComponent ?? "-")), before)
    }

    /// Restore Section from Restore from Backup… while another change holds
    /// the Undo list's lock, through the workspace as the menu calls it: the
    /// sentence that names no course, then "Wait a moment…", and Round 18's
    /// trail line; nothing in the course moved and no step was made. MUST
    /// FAIL with the step's begin rethrowing the list's raw answer (the
    /// teacher would read a Cocoa "error 0." sentence).
    func testRestoreSectionWithTheListHeldSaysTheSentenceThatNamesNoCourse() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        defer {
            ActivityTrail.store = previousTrail
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Original.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        let course: Course = try XCTUnwrap(found)
        let coursesURL: URL = made.root.appendingPathComponent("courses")
        let backupURL: URL = try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: coursesURL, for: .menu(sectionNumber: 1, inMenu: .section)
        )
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))
        let pageURL: URL = AssistFixture.pageURL(of: "Unit 1, Day 1", in: course)
        try "Changed since.".write(to: pageURL, atomically: true, encoding: .utf8)

        // Another change holds the list, as a restore of another course or a
        // second window holds it: through a second open of its lock file.
        try FileManager.default.createDirectory(at: listFolder, withIntermediateDirectories: true)
        let lockURL: URL = journal().lockFileURL
        let descriptor: Int32 = open(lockURL.path, O_RDWR | O_CREAT | O_CLOEXEC, 0o644)
        XCTAssertGreaterThanOrEqual(descriptor, 0)
        XCTAssertEqual(flock(descriptor, LOCK_EX | LOCK_NB), 0, "the test holds the list's lock")
        await workspace.restoreOneSection(1, from: item)
        close(descriptor)

        XCTAssertEqual(
            workspace.backupProblem,
            RefusedForAnotherChange.said(RefusedForAnotherChange.restoreSection(section: 1, course: "ICS3U", listIsBusy: true))
        )
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(
            trail.contains(RefusedForAnotherChange.restoreSectionTrailLine(section: 1, course: "ICS3U", listIsBusy: true)), trail
        )
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "Changed since.", "nothing moved")
        XCTAssertEqual(try stepsOnTheList().count, 0, "no step")
    }

    /// Restore Section from Restore from Backup… with an Undo list that
    /// cannot be written (not held: a full disk, a list folder that cannot
    /// take a file), through the workspace as the menu calls it: the
    /// teacher reads what every other action says when the list cannot take
    /// a step, never that another change was still being made; the trail
    /// says nothing was changed; nothing in the course moved and no step.
    /// MUST FAIL with the begin's "could not record" sent to the busy reason.
    func testRestoreSectionWithTheListUnwritableSaysTheListsOwnLine() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        let previousTrail: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        let previousHook: (@Sendable (String, String, Int?, UndoUnrecordedChange, String) -> Void)? = UndoTrailHook.couldNotRecordLine
        let changes: UndoSeam<[UndoUnrecordedChange]> = UndoSeam([])
        UndoTrailHook.couldNotRecordLine = { (_: String, _: String, _: Int?, change: UndoUnrecordedChange, _: String) in
            changes.change { (all: inout [UndoUnrecordedChange]) -> Void in
                all.append(change)
            }
        }
        defer {
            ActivityTrail.store = previousTrail
            UndoTrailHook.couldNotRecordLine = previousHook
            try? FileManager.default.removeItem(at: made.root)
        }
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Original.", in: made.course)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        var found: Course? = nil
        for candidate in workspace.courses where candidate.code == "ICS3U" {
            found = candidate
        }
        let course: Course = try XCTUnwrap(found)
        let coursesURL: URL = made.root.appendingPathComponent("courses")
        let backupURL: URL = try await CourseArchiver.backUpCourse(
            course, coursesDirectoryURL: coursesURL, for: .menu(sectionNumber: 1, inMenu: .section)
        )
        let item: BackupItem = try XCTUnwrap(BackupItem.from(fileURL: backupURL, courseCode: "ICS3U"))
        let pageURL: URL = AssistFixture.pageURL(of: "Unit 1, Day 1", in: course)
        try "Changed since.".write(to: pageURL, atomically: true, encoding: .utf8)

        // A file where the list's folder should be: nothing holds the list,
        // and it cannot be written.
        try? FileManager.default.removeItem(at: listFolder)
        try Data("not a folder".utf8).write(to: listFolder)
        await workspace.restoreOneSection(1, from: item)
        try FileManager.default.removeItem(at: listFolder)

        let said: String = try XCTUnwrap(workspace.backupProblem)
        XCTAssertFalse(said.contains(RestoreSwap.listBusyReason), said)
        XCTAssertEqual(said, JournaledStepError.couldNotRecordTheStep.localizedDescription)
        XCTAssertEqual(changes.value, [.nothingWasChanged], "the trail says nothing was changed")
        XCTAssertEqual(try String(contentsOf: pageURL, encoding: .utf8), "Changed since.", "nothing moved")
        XCTAssertEqual(try stepsOnTheList().count, 0, "no step")
    }

    /// The step's begin answers as the other ops doors do (#899 u7-22): a
    /// held list is the case that names no course; a step of the same
    /// course left part way names the course; anything else the begin
    /// throws is "could not record".
    func testTheBeginsRefusalsAreTheOtherDoorsOwn() {
        let busy: Error = UndoRestoreSectionStep.refusal(for: UndoJournalError.lockBusy)
        XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(busy))
        XCTAssertTrue(RefusedForAnotherChange.listIsBusy(busy))

        let partWay: Error = UndoRestoreSectionStep.refusal(for: UndoJournalError.notTheNewestStep(7))
        XCTAssertTrue(RefusedForAnotherChange.isAnotherChangeUnderWay(partWay))
        XCTAssertFalse(RefusedForAnotherChange.listIsBusy(partWay), "a step of this course: the sentence names the course")

        let unwritable: Error = UndoRestoreSectionStep.refusal(for: UndoJournalError.couldNotSync(5))
        XCTAssertEqual(unwritable as? JournaledStepError, JournaledStepError.couldNotRecordTheStep)
        XCTAssertFalse(RefusedForAnotherChange.isAnotherChangeUnderWay(unwritable))

        // From the begin, any other error is the list's (the u7-6b2 fix
        // review, LOW 1): the section's own planning never comes here.
        let other: Error = UndoRestoreSectionStep.refusal(for: CocoaError(.fileWriteOutOfSpace))
        XCTAssertEqual(other as? JournaledStepError, JournaledStepError.couldNotRecordTheStep)
    }

    // MARK: - Tests: a kill

    /// A kill at every moment of the restore (the step begun, each move,
    /// the commit, each shared page written, all of them written), then the
    /// settle and recovery at a launch: no step and the course as it was,
    /// or the step and the course restored. The record names the step.
    func testAKillAtEveryMomentIsAllOrNone() async throws {
        var killPoint: Int = 0
        var momentsSeen: Int = 1
        var pageMoments: Int = 0
        while killPoint < momentsSeen {
            try await setUpAgain()
            let made = try await makeCourse()
            let workingRoot: URL = root(made.fixture)
            let asItWas: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
            let killed: URL = workingRoot.deletingLastPathComponent()
                .appendingPathComponent("killed-\(UUID().uuidString)", isDirectory: true)
            defer { try? FileManager.default.removeItem(at: killed) }
            let list: URL = listFolder
            let point: Int = killPoint
            let seen: LockedValue<Int> = LockedValue(0)
            let recordNamedTheStep: LockedValue<Bool> = LockedValue(false)
            let pagesWritten: LockedValue<Int> = LockedValue(0)
            let coursesURL: URL = made.fixture.coursesDirectoryURL
            let killHere: @Sendable () throws -> Void = { () throws in
                if seen.value == point {
                    try UndoRestoreFromBackupStepTests.copy(workingRoot, to: killed.appendingPathComponent("root"))
                    try UndoRestoreFromBackupStepTests.copy(list, to: killed.appendingPathComponent("list"))
                }
                seen.change { (count: inout Int) -> Void in
                    count += 1
                }
            }
            let hooks: CourseRestorer.SectionSwapHooks = CourseRestorer.SectionSwapHooks(
                move: { (source: URL, destination: URL) throws in
                    let fold: UndoFold? = try? UndoJournal(folderURL: list).read()
                    for record in fold?.inFlight ?? [] where record.step.action?.key == "restoreFromBackup" {
                        let stepID: String = "\((try? UndoJournal(folderURL: list).computerID()) ?? "")-\(record.step.seq)"
                        if UndoRestoreFromBackupStepTests.aRestoreRecordNames(stepID, coursesDirectoryURL: coursesURL) {
                            recordNamedTheStep.value = true
                        }
                    }
                    try killHere()
                    try FileManager.default.moveItem(at: source, to: destination)
                },
                reached: { (moment: CourseRestorer.SwapPoint) throws in
                    switch moment {
                    case .stepBegun, .committed, .perSectionKeysPutBack:
                        try killHere()
                    case .aSharedPageWritten:
                        pagesWritten.change { (count: inout Int) -> Void in
                            count += 1
                        }
                        try killHere()
                    case .staged, .setAside:
                        break
                    }
                }
            )
            try restore(made, hooks: hooks)
            momentsSeen = seen.value
            pageMoments = pagesWritten.value
            XCTAssertTrue(recordNamedTheStep.value, "the restore's record carries the step")

            let killedRoot: URL = killed.appendingPathComponent("root")
            let killedCourses: URL = killedRoot.appendingPathComponent("courses")
            try UndoRestoreFromBackupStepTests.makeEveryRestoreRecordsOwnerGone(coursesDirectoryURL: killedCourses)
            let gone: UndoProcess = UndoProcess(host: "", pid: 2_000_000_005, name: "gone", started: "1.000000")
            let killedList: UndoJournal = UndoJournal(
                folderURL: killed.appendingPathComponent("list"), process: gone, processIsAlive: { _ in false }
            )
            try killedList.withLock { writer in
                _ = UndoRecovery.run(writer, resolveRoot: { _ in killedRoot })
            }
            let killedCourse: [String: Data] = try OneSectionFixture.snapshot(of: killedCourses.appendingPathComponent("ICS3U"))
            let restoredNow: [String: Data] = try OneSectionFixture.snapshot(of: made.fixture.courseURL)
            let onTheList: [UndoStepRecord] = try killedList.read().stepsOnTheList
            if onTheList.isEmpty {
                XCTAssertEqual(killedCourse, asItWas, "kill at moment \(point): no step, so the course as it was")
            } else {
                XCTAssertEqual(onTheList.count, 1, "kill at moment \(point)")
                XCTAssertEqual(killedCourse, restoredNow, "kill at moment \(point): the step, so the course restored")
            }
            killPoint += 1
        }
        XCTAssertEqual(pageMoments, 3, "a kill between the shared pages' writes too")
        XCTAssertGreaterThan(momentsSeen, 8, "kills at the begin, the moves, the commit and the pages")
    }
}
