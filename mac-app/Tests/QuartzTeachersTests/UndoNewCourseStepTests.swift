import XCTest
@testable import QuartzTeachers

/// U4c-7 of #899: New Course and Install Example Course each land as ONE
/// step.
///
/// - The course is built in a hidden staged folder the app claimed
///   (`ReferenceStaging.claim`), with its `course_config.json` written THERE,
///   never under `courses/<CODE>`; setup runs into it with
///   `--staging-folder`.
/// - Only a run that succeeded is taken in at `courses/<CODE>`: one
///   `createTree` by row 1's `takeInTree`, maker `wizard`, action
///   `newCourse` or `installExampleCourse`, `holds: course`, no section.
/// - A failed, stopped or refused run leaves nothing at `courses/<CODE>`
///   and no staged folder; the claim is given back however it ended.
/// - The `courseCreated` trail line is written after the step, with
///   today's words, and only for a course that landed.
///
/// Setup itself needs the container (`NewCourseCreatorIntegrationTests`
/// says why), so these drive the creator's own halves around it: the
/// preparation `createCourse` makes before the run, and the finish it makes
/// after, with the run's outcome given; the files setup would write are
/// written into the staged folder by the test. Every test runs the door
/// LIVE (`JournaledStep.modeOverride`), as U7 will.
@MainActor
final class UndoNewCourseStepTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    static let configuration: [String: Any] = [
        "course_code": "ics3u",
        "course_name": "Introduction to Computer Science",
        "section_numbers": [1],
        "num_sections": 1,
    ]

    /// What setup would add to the staged course, by path inside it.
    static let setUpFiles: [String: Data] = [
        "section1/index.md": Data("# Section 1\n".utf8),
        "Concepts/Loops.md": Data("Loops repeat.\n".utf8),
    ]

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("ICS3U", isDirectory: true)
    }

    /// The line `createCourse` writes for this configuration.
    var expectedLine: String {
        return NewCourseCreator.startingContentLine(
            courseCode: "ICS3U", takesExampleContent: false, usesSkeleton: false, skeletonSubject: nil
        )
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-new-course-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-new-course-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func records() throws -> [UndoStepRecord] {
        var found: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            found.append(record)
        }
        return found
    }

    /// Every file under a folder and its bytes, by its path inside.
    func filesInside(_ folder: URL) throws -> [String: Data] {
        var found: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let item = walker.nextObject() as? String {
            let url: URL = folder.appendingPathComponent(item)
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue {
                found[item] = try Data(contentsOf: url)
            }
        }
        return found
    }

    /// The staged folders left in `courses/`.
    func stagedFolders() throws -> [String] {
        var found: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: coursesFolder.path) {
            if ReferenceStaging.isStagingName(name) {
                found.append(name)
            }
        }
        return found
    }

    /// Whether the claim on `claimName` is still held: in this process's
    /// set, or by a lease file.
    func claimIsHeld(_ claimName: String) -> Bool {
        let key: String = ReferenceStaging.claimKey(for: claimName, inCoursesDirectory: coursesFolder)
        if ReferenceStaging.claimedStagingKeys.contains(key) {
            return true
        }
        let lease: URL = ReferenceStaging.activityDirectory(inCoursesDirectory: coursesFolder)
            .appendingPathComponent(ReferenceStaging.leaseName(for: claimName))
        return FileManager.default.fileExists(atPath: lease.path)
    }

    /// `createCourse`'s preparation: the claim and the settings written.
    func prepareTheCourse() throws -> NewCourseCreator.StagedRun {
        let preparation: NewCourseCreator.Preparation = NewCourseCreator.prepareTheStagedCourse(
            configuration: UndoNewCourseStepTests.configuration, courseCode: "ICS3U",
            coursesDirectoryURL: coursesFolder
        )
        guard case .ready(let run) = preparation else {
            XCTFail("not prepared: \(preparation)")
            throw CocoaError(.featureUnsupported)
        }
        return run
    }

    /// What setup writes, written into the staged folder.
    func runSetUp(into run: NewCourseCreator.StagedRun) throws {
        for (path, data) in UndoNewCourseStepTests.setUpFiles {
            let url: URL = run.stagingURL.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
    }

    func finish(
        _ run: NewCourseCreator.StagedRun, succeeded: Bool, landsAs code: String? = "ICS3U",
        action: String = "newCourse"
    ) -> NewCourseCreator.Finished {
        let expected: String = expectedLine
        return NewCourseCreator.finishTheRun(
            run, setupSucceeded: succeeded, wasStopped: false, landsAs: code, action: action,
            trailLine: { _ in
                return expected
            }
        )
    }

    // MARK: - Landed as one step

    /// 1. The landing of a staged course: one step, one `createTree` at
    /// `courses/ICS3U`, maker `wizard`, action `newCourse`, `holds: course`,
    /// no section; the course at its place, its settings written by the
    /// preparation; nothing staged left; the claim given back. MUST FAIL
    /// before U4c-7 (no staged preparation, no step).
    func testAStagedCourseLandsAsOneStep() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the preparation wrote under the course's code")
        try runSetUp(into: run)

        XCTAssertEqual(finish(run, succeeded: true), .landed("ICS3U"))

        let landed: [String: Data] = try filesInside(place)
        XCTAssertNotNil(landed["course_config.json"], "the settings did not land with the course")
        for (path, data) in UndoNewCourseStepTests.setUpFiles {
            XCTAssertEqual(landed[path], data, "\(path) did not land")
        }
        XCTAssertEqual(try stagedFolders(), [], "a staged folder was left")
        XCTAssertFalse(claimIsHeld(run.claimName), "the claim was not given back")

        let stepRecords: [UndoStepRecord] = try records()
        XCTAssertEqual(stepRecords.count, 1)
        let record: UndoStepRecord = try XCTUnwrap(stepRecords.first)
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.madeBy, "wizard")
        XCTAssertEqual(record.step.action?.key, "newCourse")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(record.step.course, "ICS3U")
        XCTAssertNil(record.step.section)
        XCTAssertEqual(record.step.ops.count, 1)
        XCTAssertEqual(record.step.ops.first?.knownKind, .createTree)
        XCTAssertEqual(record.step.ops.first?.path, "courses/ICS3U")
    }

    // MARK: - Nothing left when it does not land

    /// 2. A run that failed: nothing at `courses/ICS3U`, no staged folder, no
    /// step, no `courseCreated` line, the claim given back.
    func testAFailedRunLeavesNothing() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        try runSetUp(into: run)

        XCTAssertEqual(finish(run, succeeded: false), .notLanded)

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "a failed run left a course")
        XCTAssertEqual(try stagedFolders(), [], "a failed run left its staged folder")
        XCTAssertEqual(try records().count, 0, "a failed run left a step")
        XCTAssertFalse(ActivityTrail.store.activityText(includingPrompts: false).contains(expectedLine), "a failed run said a course was made")
        XCTAssertFalse(claimIsHeld(run.claimName), "the claim was not given back")
    }

    /// 2b. A run the teacher stopped is tidied the same way.
    func testAStoppedRunLeavesNothing() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        try runSetUp(into: run)
        let expected: String = expectedLine

        let finished: NewCourseCreator.Finished = NewCourseCreator.finishTheRun(
            run, setupSucceeded: true, wasStopped: true, landsAs: "ICS3U", action: "newCourse",
            trailLine: { _ in
                return expected
            }
        )

        XCTAssertEqual(finished, .notLanded)
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path))
        XCTAssertEqual(try stagedFolders(), [])
        XCTAssertEqual(try records().count, 0)
    }

    /// 3. Something already at `courses/ICS3U` when the landing runs
    /// (another window made the same code): refused with the wizard's own
    /// code-taken sentence, what is there untouched, the staged folder
    /// removed, no step, no `courseCreated` line.
    func testSomethingAlreadyAtThePlaceRefusesTheLanding() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        try runSetUp(into: run)
        let theirs: URL = place.appendingPathComponent("theirs.md")
        try FileManager.default.createDirectory(at: place, withIntermediateDirectories: true)
        try Data("theirs\n".utf8).write(to: theirs)

        let finished: NewCourseCreator.Finished = finish(run, succeeded: true)

        XCTAssertEqual(finished, .refused(CourseCodeRule.Trouble.alreadyTaken("ICS3U").sentence))
        XCTAssertEqual(try filesInside(place), ["theirs.md": Data("theirs\n".utf8)])
        XCTAssertEqual(try stagedFolders(), [], "a refused landing left its staged folder")
        for record in try records() {
            XCTAssertNotEqual(record.phase, .done, "a refused landing left a step to undo")
        }
        XCTAssertFalse(ActivityTrail.store.activityText(includingPrompts: false).contains(expectedLine), "a refused landing said a course was made")
        XCTAssertFalse(claimIsHeld(run.claimName))
    }

    // MARK: - A second window making the same course (#899 night-5)

    /// The course code written into a staged course's settings.
    func stagedCourseCode(_ run: NewCourseCreator.StagedRun) throws -> String? {
        let data: Data = try Data(contentsOf: run.stagingURL.appendingPathComponent("course_config.json"))
        let settings: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        return settings["course_code"] as? String
    }

    /// N5-1. Another window is making ICS3U: this one lands, the Finder's
    /// way, as "ICS3U 2", folder and course code both, and nothing is
    /// refused.
    func testASecondWindowsCourseLandsAsICS3U2() throws {
        XCTAssertEqual(ReferenceStaging.claim("ICS3U", inCoursesDirectory: coursesFolder), .claimed)
        defer {
            ReferenceStaging.giveBack("ICS3U", inCoursesDirectory: coursesFolder)
        }
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        XCTAssertEqual(run.claimName, "ICS3U 2")
        XCTAssertEqual(try stagedCourseCode(run), "ICS3U 2", "the course code is not the name it lands under")
        try runSetUp(into: run)

        XCTAssertEqual(finish(run, succeeded: true, landsAs: run.claimName), .landed("ICS3U 2"))
        let landedURL: URL = coursesFolder.appendingPathComponent("ICS3U 2")
        XCTAssertTrue(FileManager.default.fileExists(atPath: landedURL.appendingPathComponent("course_config.json").path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the other window's place was taken")
        XCTAssertFalse(claimIsHeld("ICS3U 2"))
    }

    /// N5-2. "ICS3U" is being made and a folder "ics3u 2" is already there
    /// (any case, as the Finder counts): the next free name is "ICS3U 3".
    func testTheNextFreeNameSkipsAClaimAndAFolder() throws {
        XCTAssertEqual(ReferenceStaging.claim("ICS3U", inCoursesDirectory: coursesFolder), .claimed)
        defer {
            ReferenceStaging.giveBack("ICS3U", inCoursesDirectory: coursesFolder)
        }
        try FileManager.default.createDirectory(
            at: coursesFolder.appendingPathComponent("ics3u 2"), withIntermediateDirectories: true
        )
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        XCTAssertEqual(run.claimName, "ICS3U 3")
        XCTAssertEqual(try stagedCourseCode(run), "ICS3U 3")
        ReferenceStaging.remove(at: run.stagingURL)
        ReferenceStaging.giveBack(run.claimName, inCoursesDirectory: coursesFolder)
    }

    /// N5-5. No clash: the course is claimed and written as typed.
    func testNoClashLandsAsTyped() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        XCTAssertEqual(run.claimName, "ICS3U")
        XCTAssertEqual(try stagedCourseCode(run), "ics3u")
        ReferenceStaging.remove(at: run.stagingURL)
        ReferenceStaging.giveBack(run.claimName, inCoursesDirectory: coursesFolder)
    }

    // MARK: - The example course

    /// 4. The example lands as `installExampleCourse`, at the code the run's
    /// output named, from a staged folder claimed under a name no course
    /// code can have.
    func testTheExampleLandsAtTheCodeTheRunNamed() throws {
        let preparation: NewCourseCreator.Preparation = NewCourseCreator.claimForTheExample(
            coursesDirectoryURL: coursesFolder
        )
        guard case .ready(let run) = preparation else {
            return XCTFail("not claimed: \(preparation)")
        }
        XCTAssertTrue(run.claimName.hasPrefix("example_"))
        XCTAssertNotNil(CourseCodeRule.trouble(run.claimName, existingCodes: []), "the claim's name could be a course code's")
        XCTAssertEqual(try filesInside(run.stagingURL), [:], "the example's staged folder is not empty")
        try runSetUp(into: run)
        let transcript: String = "ℹ️ A course named EXC2O already exists. Using QRS2O instead.\nEXAMPLE_COURSE_CODE=QRS2O\n"
        let code: String? = NewCourseCreator.exampleCourseCode(in: transcript)

        XCTAssertEqual(finish(run, succeeded: true, landsAs: code, action: "installExampleCourse"), .landed("QRS2O"))

        let landedAt: URL = coursesFolder.appendingPathComponent("QRS2O")
        XCTAssertEqual(try filesInside(landedAt), UndoNewCourseStepTests.setUpFiles)
        XCTAssertEqual(try stagedFolders(), [])
        XCTAssertFalse(claimIsHeld(run.claimName))
        let record: UndoStepRecord = try XCTUnwrap(try records().first)
        XCTAssertEqual(record.step.action?.key, "installExampleCourse")
        XCTAssertEqual(record.step.madeBy, "wizard")
        XCTAssertEqual(record.step.holds, "course")
        XCTAssertEqual(record.step.course, "QRS2O")
        XCTAssertEqual(record.step.ops.first?.path, "courses/QRS2O")
    }

    /// 4b. An example run whose output names no code installs nothing.
    func testAnExampleRunThatNamedNoCodeLeavesNothing() throws {
        let preparation: NewCourseCreator.Preparation = NewCourseCreator.claimForTheExample(
            coursesDirectoryURL: coursesFolder
        )
        guard case .ready(let run) = preparation else {
            return XCTFail("not claimed: \(preparation)")
        }
        try runSetUp(into: run)

        XCTAssertEqual(finish(run, succeeded: true, landsAs: nil, action: "installExampleCourse"), .notLanded)

        XCTAssertEqual(try stagedFolders(), [])
        XCTAssertEqual(try records().count, 0)
    }

    // MARK: - Undo and Redo

    /// 5. Undo leaves nothing at `courses/ICS3U`; Redo makes it again with
    /// identical bytes.
    func testUndoTakesTheCourseAwayAndRedoMakesItAgain() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        try runSetUp(into: run)
        XCTAssertEqual(finish(run, succeeded: true), .landed("ICS3U"))
        let landed: [String: Data] = try filesInside(place)
        let workingRoot: URL = root

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the course")
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Undo left a staged name")

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in workingRoot }), .redone(seq: 1))
        XCTAssertEqual(try filesInside(place), landed)
    }

    // MARK: - The trail

    /// 6. The `courseCreated` line: not written by the preparation (before
    /// the run), written once the step is applied, with today's words.
    func testTheCourseCreatedLineIsWrittenAfterTheStep() throws {
        let run: NewCourseCreator.StagedRun = try prepareTheCourse()
        XCTAssertFalse(ActivityTrail.store.activityText(includingPrompts: false).contains("created ICS3U"), "the line was written before the run")
        try runSetUp(into: run)
        var stepsWhenTheLineWasMade: Int = -1
        let expected: String = expectedLine
        let journalFolder: URL = listFolder

        let finished: NewCourseCreator.Finished = NewCourseCreator.finishTheRun(
            run, setupSucceeded: true, wasStopped: false, landsAs: "ICS3U", action: "newCourse",
            trailLine: { landedCode in
                var applied: Int = 0
                for (_, record) in (try? UndoJournal(folderURL: journalFolder).read().records) ?? [:] {
                    if record.phase == .done {
                        applied += 1
                    }
                }
                stepsWhenTheLineWasMade = applied
                XCTAssertEqual(landedCode, "ICS3U")
                return expected
            }
        )

        XCTAssertEqual(finished, .landed("ICS3U"))
        XCTAssertEqual(stepsWhenTheLineWasMade, 1, "the line was made before the step was applied")
        XCTAssertEqual(expected, "created ICS3U with empty folders")
        let text: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(text.contains(" · " + expected), "the line is not on the trail: \(text)")
    }
}
