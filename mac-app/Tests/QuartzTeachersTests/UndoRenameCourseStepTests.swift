import XCTest
@testable import QuartzTeachers

/// U4d-6 of #899: Rename Course lands as ONE step (`CourseRenamer.rename`):
/// the course's folder a folder move from `courses/<OLD>` to
/// `courses/<NEW>`, then `course_code` an `editJSON` named at its new place
/// (`undoJournal.opKinds.wholeOps`), then each scheduled publish of the
/// course an `external` op to nil, standing apart; whole or absent. The
/// built site outside the working folder is no op, and goes with the
/// folder before the step is closed (#1158).
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7
/// will, with the list in a folder of its own, launchd a fake and the
/// scheduled publishes in folders of the test's own.
@MainActor
final class UndoRenameCourseStepTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    /// The settings as the teacher's own hand left them: four-space
    /// indents and their own key order.
    static let settingsText: String = "{\n    \"course_name\": \"A Course\",\n    \"course_code\": \"ICS3U\",\n"
        + "    \"section_numbers\": [1, 2],\n    \"num_sections\": 2\n}\n"

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-rename-course-\(UUID().uuidString)", isDirectory: true)
        listFolder = root.appendingPathComponent("list", isDirectory: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = root.appendingPathComponent("builds")
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("LaunchAgents"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("scheduled"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        CourseRenamer.stepIsPlanned = nil
        UndoKillPoints.hook = nil
        UndoScheduledDeploys.runnerOverride.value = nil
        CourseActivity.reset()
        FolderRenameRun.quitIsGoingAhead = false
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: root.appendingPathComponent("courses").path)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - The fixture

    var coursesURL: URL {
        return root.appendingPathComponent("courses")
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// ICS3U with two sections, a page and the teacher's own settings.
    func makeCourse(keptForReference: Bool = false) throws -> Course {
        let folderName: String = keptForReference ? "ICS3U-2025-2026" : "ICS3U"
        let courseURL: URL = coursesURL.appendingPathComponent(folderName)
        try FileManager.default.createDirectory(at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true)
        try Data("---\ntitle: Unit 1, Day 1\n---\nBody.\n".utf8)
            .write(to: courseURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md"))
        var text: String = UndoRenameCourseStepTests.settingsText
        if keptForReference {
            text = text.replacingOccurrences(of: "\"num_sections\": 2", with: "\"num_sections\": 2,\n    \"kept_for_reference\": true")
        }
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        try Data(text.utf8).write(to: configURL)
        return Course(code: folderName, directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }

    /// A publish set for later for `section`, at `moment`, in this working
    /// folder, with its wrapper script: its label.
    func scheduleADeploy(section: Int, at moment: Date) throws -> String {
        let label: String = ScheduledDeploy.agentLabel(courseCode: "ICS3U", sectionNumber: section, workingFolder: root)
        let plist: [String: Any] = [
            "Label": label,
            "WorkingDirectory": root.path,
            "ProgramArguments": [
                "/Applications/Plantoir.app/Contents/MacOS/Plantoir",
                ScheduledDeploy.runFlag,
                ScheduledDeploy.scriptURL(label: label).path,
                ScheduledDeploy.sectionFlag,
                root.path,
                "ICS3U",
                "\(section)",
            ],
            "EnvironmentVariables": [ScheduledDeploy.scheduledForKey: ISO8601DateFormatter().string(from: moment)],
        ]
        try PropertyListSerialization.data(fromPropertyList: plist, format: .xml, options: 0)
            .write(to: ScheduledDeploy.plistURL(label: label))
        try "#!/bin/bash\necho deploy\n".write(to: ScheduledDeploy.scriptURL(label: label), atomically: true, encoding: .utf8)
        return label
    }

    func rename(_ course: Course, to code: String, runner: LaunchControlRunning = FakeLaunchControl()) async throws -> CourseRenamer.Outcome {
        return try await CourseRenamer.rename(
            course, to: code, coursesDirectoryURL: coursesURL, existingCodes: [course.code], runner: runner
        )
    }

    func settings(of code: String) -> String? {
        return try? String(contentsOf: coursesURL.appendingPathComponent("\(code)/course_config.json"), encoding: .utf8)
    }

    /// Every file under the courses folder, by its path, with its bytes.
    func snapshot() -> [String: Data] {
        var files: [String: Data] = [:]
        let base: String = coursesURL.path + "/"
        guard let walker = FileManager.default.enumerator(at: coursesURL, includingPropertiesForKeys: nil) else {
            return files
        }
        for case let url as URL in walker {
            if url.path.contains("/courses/.internal/") {
                // The working folder's own identity, which the list writes;
                // not a course's.
                continue
            }
            if let data = try? Data(contentsOf: url), !url.hasDirectoryPath {
                files[String(url.path.dropFirst(base.count))] = data
            }
        }
        return files
    }

    func steps() throws -> [UndoStepRecord] {
        var records: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            records.append(record)
        }
        return records
    }

    // MARK: - Tests

    /// ONE step: the folder's move, then `course_code` an editJSON at the
    /// new place; the folder at the new name with the new code, every other
    /// member and the teacher's spacing as before. MUST FAIL before U4d-6,
    /// which wrote the settings and moved the folder outside the door.
    func testARenameIsOneStepOfTheMoveThenTheCode() async throws {
        let course: Course = try makeCourse()
        let outcome: CourseRenamer.Outcome = try await rename(course, to: "ICS4U")
        XCTAssertEqual(outcome.newCode, "ICS4U")
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1)
        let record: UndoStepRecord = try XCTUnwrap(records.first)
        XCTAssertEqual(record.phase, .done)
        XCTAssertEqual(record.step.action?.key, "renameCourse")
        XCTAssertEqual(record.step.madeBy, "menu")
        XCTAssertEqual(record.step.course, "ICS4U")
        XCTAssertNil(record.step.section)
        var kinds: [String] = []
        for op in record.step.ops {
            kinds.append(op.kind)
        }
        XCTAssertEqual(kinds, ["move", "editJSON"])
        XCTAssertEqual(record.step.ops[0].from, "courses/ICS3U")
        XCTAssertEqual(record.step.ops[0].to, "courses/ICS4U")
        XCTAssertNotNil(record.step.ops[0].listingSha)
        XCTAssertEqual(record.step.ops[1].path, "courses/ICS4U/course_config.json")
        XCTAssertEqual(record.step.ops[1].keyPath ?? [], ["course_code"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent("ICS3U").path))
        XCTAssertEqual(
            settings(of: "ICS4U"),
            UndoRenameCourseStepTests.settingsText.replacingOccurrences(of: "\"ICS3U\"", with: "\"ICS4U\"")
        )
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: coursesURL.appendingPathComponent("ICS4U/section1/All Classes/Unit 1, Day 1.md").path
        ))
        XCTAssertEqual(course.configuration.courseCode, "ICS4U", "the app's copy follows the file")
    }

    /// Two scheduled sections: the same step holds both schedules'
    /// external ops to nil, standing apart, and the outcome names both.
    func testTwoScheduledPublishesAreInTheSameStepAndNamedAsTurnedOff() async throws {
        let course: Course = try makeCourse()
        let first: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let second: String = try scheduleADeploy(section: 2, at: Date().addingTimeInterval(7 * 86_400))
        let outcome: CourseRenamer.Outcome = try await rename(course, to: "ICS4U")
        XCTAssertEqual(outcome.stoppedScheduledSections.sorted(), [1, 2])
        XCTAssertEqual(outcome.unstoppedScheduledSections, [])
        let records: [UndoStepRecord] = try steps()
        XCTAssertEqual(records.count, 1)
        var targets: [String] = []
        for op in records.first?.step.ops ?? [] where op.knownKind == .external {
            targets.append(op.target ?? "")
            XCTAssertNil(op.valueAfter)
            XCTAssertTrue(op.standsApart)
        }
        XCTAssertEqual(targets.sorted(), [UndoScheduledDeploys.target(label: first), UndoScheduledDeploys.target(label: second)].sorted())
        XCTAssertFalse(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: first).path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: second).path))
    }

    /// A schedule whose files cannot be read now: left out of the step, the
    /// rename lands, and the outcome names it as not turned off.
    func testAScheduleThatCannotBeReadIsLeftOutAndNamedAsNotTurnedOff() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let script: URL = ScheduledDeploy.scriptURL(label: label)
        try FileManager.default.removeItem(at: script)
        try FileManager.default.createDirectory(at: script, withIntermediateDirectories: true)
        let outcome: CourseRenamer.Outcome = try await rename(course, to: "ICS4U")
        XCTAssertEqual(outcome.newCode, "ICS4U")
        XCTAssertEqual(outcome.stoppedScheduledSections, [])
        XCTAssertEqual(outcome.unstoppedScheduledSections, [1])
        for op in try steps().first?.step.ops ?? [] {
            XCTAssertNotEqual(op.knownKind, .external)
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: label).path))
        XCTAssertNotNil(settings(of: "ICS4U"))
    }

    /// Whole or absent: something at the new name by the time the step is
    /// made refuses it all. Nothing moved, `course_code` unchanged, no
    /// schedule touched, the built site where it was, and the error is
    /// today's folderCouldNotBeMoved.
    func testSomethingAtTheNewNameAfterThePlanRefusesTheWholeRename() async throws {
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let oldBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3U")
        try FileManager.default.createDirectory(at: oldBuild, withIntermediateDirectories: true)
        try Data("site".utf8).write(to: oldBuild.appendingPathComponent("index.html"))
        let before: [String: Data] = snapshot()
        let inTheWay: URL = coursesURL.appendingPathComponent("ICS4U")
        CourseRenamer.stepIsPlanned = {
            try? FileManager.default.createDirectory(at: inTheWay, withIntermediateDirectories: true)
        }
        do { let error: Error = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
            guard case .folderCouldNotBeMoved = error as? CourseRenamer.Problem else {
                return XCTFail("\(error)")
            }
        }
        try FileManager.default.removeItem(at: inTheWay)
        XCTAssertEqual(snapshot(), before)
        XCTAssertEqual(course.configuration.courseCode, "ICS3U")
        XCTAssertTrue(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: label).path))
        XCTAssertTrue(FileManager.default.fileExists(atPath: oldBuild.appendingPathComponent("index.html").path))
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS4U").path
        ))
    }

    /// The refusals decided today, before planning: no step, no byte
    /// changed, today's errors.
    func testTodaysRefusalsMakeNoStepAndChangeNothing() async throws {
        let course: Course = try makeCourse()
        let before: [String: Data] = snapshot()

        do { let error: Error = await errorThrown(by: { _ = try await rename(course, to: "ICS4U!") })
            XCTAssertEqual(
                (error as? CourseRenamer.Problem)?.errorDescription,
                CourseCodeRule.problem("ICS4U!", existingCodes: ["ICS3U"])
            )
        }
        let same: CourseRenamer.Outcome = try await rename(course, to: "ics3u")
        XCTAssertEqual(same.newCode, "ICS3U")
        try FileManager.default.createDirectory(at: coursesURL.appendingPathComponent("ICS4U"), withIntermediateDirectories: true)
        do { let error: Error = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
            XCTAssertEqual(
                (error as? CourseRenamer.Problem)?.errorDescription,
                "There is already something called ICS4U in this working folder."
            )
        }
        try FileManager.default.removeItem(at: coursesURL.appendingPathComponent("ICS4U"))

        let reference: Course = try makeCourse(keptForReference: true)
        XCTAssertTrue(reference.isKeptForReference)
        let withReference: [String: Data] = snapshot()
        do { let error: Error = await errorThrown(by: { _ = try await rename(reference, to: "ICS2O") })
            XCTAssertTrue(error is ReferenceCourseIsFrozen, "\(error)")
        }
        XCTAssertEqual(snapshot(), withReference)
        var withoutReference: [String: Data] = [:]
        for (path, data) in withReference where !path.contains("ICS3U-2025-2026/") {
            withoutReference[path] = data
        }
        XCTAssertEqual(withoutReference, before)
        XCTAssertEqual(try steps().count, 0)
    }

    /// Undo puts the folder back at the old name with the old code and sets
    /// each schedule again while its moment is ahead (one whose moment has
    /// gone by left apart and named); Redo makes the rename again, byte for
    /// byte.
    func testUndoThenRedoPutsTheCourseAndItsSchedulesBackAndRedoesItByteForByte() async throws {
        let course: Course = try makeCourse()
        let ahead: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let goneBy: String = try scheduleADeploy(section: 2, at: Date().addingTimeInterval(86_400))
        let aheadPlist: Data = try Data(contentsOf: ScheduledDeploy.plistURL(label: ahead))
        let before: [String: Data] = snapshot()
        _ = try await rename(course, to: "ICS4U")
        let after: [String: Data] = snapshot()

        let launchd: FakeLaunchControl = FakeLaunchControl()
        let later: Date = Date().addingTimeInterval(3 * 86_400)
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: launchd, now: { later }))
        XCTAssertEqual(
            journal().undoNewest(resolveRoot: { _ in self.root }, places: places),
            .undone(seq: 1, leftApart: [UndoScheduledDeploys.target(label: goneBy)])
        )
        XCTAssertEqual(snapshot(), before)
        XCTAssertEqual(settings(of: "ICS3U"), UndoRenameCourseStepTests.settingsText)
        XCTAssertEqual(try Data(contentsOf: ScheduledDeploy.plistURL(label: ahead)), aheadPlist)
        XCTAssertFalse(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: goneBy).path))
        XCTAssertEqual(launchd.bootstrappedURLs, [ScheduledDeploy.plistURL(label: ahead)])

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places), .redone(seq: 1))
        XCTAssertEqual(snapshot(), after)
        XCTAssertFalse(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: ahead).path))
    }

    /// #1193: once a Rename Course is undone, its Redo waits, greyed with
    /// its title, while the old code is deployed; a deploy under neither
    /// code leaves it live. MUST FAIL with the step holding its new code
    /// alone.
    func testRedoIsGreyedWhileTheOldCodeIsDeployed() async throws {
        let course: Course = try makeCourse()
        let workingRoot: URL = root
        _ = try await rename(course, to: "ICS4U")
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))

        CourseActivity.beginPublish(folderPath: root.path, courseCode: "ICS3U", sectionNumber: 1)
        let whileDeploying: UndoAvailability = journal().availability(
            .forward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in workingRoot }
        )
        guard case .heldElsewhere(let record) = whileDeploying else {
            return XCTFail("Redo is not greyed: \(whileDeploying)")
        }
        XCTAssertEqual(record.step.seq, 1, "the answer names the step")

        CourseActivity.reset()
        CourseActivity.beginPublish(folderPath: root.path, courseCode: "SNC2D", sectionNumber: 1)
        let afterwards: UndoAvailability = journal().availability(
            .forward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: { _ in workingRoot }
        )
        guard case .step = afterwards else {
            return XCTFail("Redo is not live again: \(afterwards)")
        }
    }

    /// #1193: a recovery that may move a Rename Course holds both codes.
    /// MUST FAIL with the step holding its new code alone.
    func testRecoveryOfAStoppedRenameHoldsBothCodes() async throws {
        let course: Course = try makeCourse()
        let workingRoot: URL = root
        UndoKillPoints.hook = { point in point == .beforeApplied }
        _ = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
        UndoKillPoints.hook = nil
        let later: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        let leases: [UndoStepLease] = await UndoRecoveryLeases.leasesOfWhatItMayMove(
            later, resolveRoot: { _ in workingRoot }, settlingStepsLeftHere: false
        )
        var held: [String] = []
        for lease in leases {
            XCTAssertNil(lease.section, "the whole course")
            held.append(lease.courseCode)
        }
        XCTAssertEqual(held.sorted(), ["ICS3U", "ICS4U"])
    }

    /// The built site outside the working folder moves only when the step
    /// landed.
    func testTheBuiltSiteMovesWhenTheStepLands() async throws {
        let course: Course = try makeCourse()
        let oldBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3U")
        try FileManager.default.createDirectory(at: oldBuild, withIntermediateDirectories: true)
        try Data("site".utf8).write(to: oldBuild.appendingPathComponent("index.html"))
        _ = try await rename(course, to: "ICS4U")
        let newBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS4U")
        XCTAssertEqual(try Data(contentsOf: newBuild.appendingPathComponent("index.html")), Data("site".utf8))
        XCTAssertFalse(FileManager.default.fileExists(atPath: oldBuild.path))
    }

    /// #1074 (Russell, pm round 4): Undo Rename Course carries the built
    /// site back to the old code's place, the link in the course folder
    /// pointing at it; Redo carries it forward again, as the rename does.
    /// MUST FAIL with the Undo move left out, or with the codes not swapped
    /// on Undo.
    func testUndoAndRedoCarryTheBuiltSiteWithTheCourse() async throws {
        let course: Course = try makeCourse()
        let oldBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3U")
        let newBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3UE")
        try FileManager.default.createDirectory(at: oldBuild, withIntermediateDirectories: true)
        try Data("site".utf8).write(to: oldBuild.appendingPathComponent("index.html"))
        _ = try await rename(course, to: "ICS3UE")
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl(), now: { Date() }))

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places), .undone(seq: 1))
        XCTAssertEqual(try? Data(contentsOf: oldBuild.appendingPathComponent("index.html")), Data("site".utf8))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newBuild.path))
        let linkBack: URL = BuildOutputLocation.linkURL(courseDirectory: coursesURL.appendingPathComponent("ICS3U"))
        XCTAssertEqual(try? FileManager.default.destinationOfSymbolicLink(atPath: linkBack.path), oldBuild.path)

        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places), .redone(seq: 1))
        XCTAssertEqual(try? Data(contentsOf: newBuild.appendingPathComponent("index.html")), Data("site".utf8))
        XCTAssertFalse(FileManager.default.fileExists(atPath: oldBuild.path))
        let linkForward: URL = BuildOutputLocation.linkURL(courseDirectory: coursesURL.appendingPathComponent("ICS3UE"))
        XCTAssertEqual(try? FileManager.default.destinationOfSymbolicLink(atPath: linkForward.path), newBuild.path)
    }

    /// GUARD (#1074): with no built site, Undo and Redo of the rename both
    /// land and make no site at either code's place.
    func testWithNoBuiltSiteUndoAndRedoLandAndMakeNoSite() async throws {
        let course: Course = try makeCourse()
        _ = try await rename(course, to: "ICS3UE")
        let oldBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3U")
        let newBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS3UE")
        try? FileManager.default.removeItem(at: newBuild)
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl(), now: { Date() }))

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: oldBuild.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newBuild.path))
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: oldBuild.path))
        XCTAssertFalse(FileManager.default.fileExists(atPath: newBuild.path))
    }

    // MARK: - Stopped part way (#1158)

    /// The built site of `code`, its one page and one kept GeoGebra copy, and
    /// the course's link pointing at it, as a preview leaves them.
    func previewed(_ course: Course) throws {
        let build: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: course.code)
        try BuildOutputLocation.ensureLink(courseDirectory: course.directoryURL, workingFolderURL: root)
        try Data("site".utf8).write(to: build.appendingPathComponent("index.html"))
        let copies: URL = build.appendingPathComponent(BuildOutputLocation.keptCopiesFolderName)
        try FileManager.default.createDirectory(at: copies, withIntermediateDirectories: true)
        try Data("sketch".utf8).write(to: copies.appendingPathComponent("a.ggb"))
    }

    /// The course and its built site are both under `code`, and nothing of
    /// either is under `otherCode`. Asked again after what the app does when
    /// it reads the folder next, which clears a site its course's link does
    /// not point at.
    func assertTheCourseAndItsSiteAreUnder(_ code: String, not otherCode: String, _ moment: String) throws {
        let courseURL: URL = coursesURL.appendingPathComponent(code)
        let build: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: code)
        XCTAssertNotNil(settings(of: code), "the course is not under \(code), \(moment)")
        XCTAssertFalse(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent(otherCode).path), moment)
        XCTAssertEqual(
            try? FileManager.default.destinationOfSymbolicLink(atPath: BuildOutputLocation.linkURL(courseDirectory: courseURL).path),
            build.path, "the course's link, \(moment)"
        )
        XCTAssertEqual(
            try BuildOutputLocation.ensureLink(courseDirectory: courseURL, workingFolderURL: root), .alreadyLinked, moment
        )
        XCTAssertEqual(try? Data(contentsOf: build.appendingPathComponent("index.html")), Data("site".utf8), moment)
        XCTAssertEqual(
            try? Data(contentsOf: build.appendingPathComponent(BuildOutputLocation.keptCopiesFolderName + "/a.ggb")),
            Data("sketch".utf8), moment
        )
        XCTAssertFalse(
            FileManager.default.fileExists(
                atPath: BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: otherCode).path
            ), moment
        )
    }

    /// Plantoir opened again after it stopped: the list's own recovery.
    func openAgain() async {
        let workingRoot: URL = root
        let later: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        await UndoRecovery.recoverAndRederive(later, resolveRoot: { _ in workingRoot })
    }

    /// A rename stopped at every moment it can be, then Plantoir opened
    /// again: the course and its built site are under the same code. MUST
    /// FAIL with the site moved only once the step is closed, or left out of
    /// recovery.
    func testARenameStoppedAtAnyMomentLeavesTheCourseAndItsSiteTogether() async throws {
        let moments: [(point: UndoKillPoint, endsUnder: String)] = [
            (.afterBegin, "ICS3U"),
            (.beforeSwap(0), "ICS3U"),
            (.beforeApplied, "ICS4U"),
            (.whileTheBuiltSiteMoves, "ICS4U"),
            (.afterTheBuiltSiteMoved, "ICS4U"),
        ]
        for moment in moments {
            try await tearDown()
            try await setUp()
            let course: Course = try makeCourse()
            try previewed(course)
            UndoKillPoints.hook = { reached in reached == moment.point }
            var wasStopped: Bool = false
            do {
                _ = try await rename(course, to: "ICS4U")
            } catch {
                wasStopped = true
            }
            UndoKillPoints.hook = nil
            XCTAssertTrue(wasStopped, "the rename never reached \(moment.point)")
            await openAgain()
            let other: String = moment.endsUnder == "ICS4U" ? "ICS3U" : "ICS4U"
            try assertTheCourseAndItsSiteAreUnder(moment.endsUnder, not: other, "stopped at \(moment.point)")
        }
    }

    /// An Undo, then a Redo, each stopped once the course's folder has moved
    /// and again once its site has: opened again, the two are together, and
    /// the other direction still carries both. MUST FAIL with the site moved
    /// only once the Undo is closed, or left out of recovery.
    func testAnUndoOrRedoOfARenameStoppedAtAnyMomentLeavesTheTwoTogether() async throws {
        let moments: [(undo: UndoKillPoint, redo: UndoKillPoint)] = [
            (.beforeUndone, .beforeRedone),
            (.whileTheBuiltSiteMoves, .whileTheBuiltSiteMoves),
            (.afterTheBuiltSiteMoved, .afterTheBuiltSiteMoved),
        ]
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        for moment in moments {
            try await tearDown()
            try await setUp()
            let course: Course = try makeCourse()
            try previewed(course)
            _ = try await rename(course, to: "ICS4U")
            try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "renamed")

            UndoKillPoints.hook = { reached in reached == moment.undo }
            XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places), .stoppedByATest)
            UndoKillPoints.hook = nil
            await openAgain()
            try assertTheCourseAndItsSiteAreUnder("ICS3U", not: "ICS4U", "Undo stopped at \(moment.undo)")

            UndoKillPoints.hook = { reached in reached == moment.redo }
            XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places), .stoppedByATest)
            UndoKillPoints.hook = nil
            await openAgain()
            try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "Redo stopped at \(moment.redo)")

            XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places), .undone(seq: 1))
            try assertTheCourseAndItsSiteAreUnder("ICS3U", not: "ICS4U", "the Undo after it")
        }
    }

    /// Stopped inside the site's own move, and recovery stopped there too:
    /// opened once more, recovery still carries the site, over one left at
    /// that place by an earlier course. MUST FAIL with the site moved before
    /// the link is pointed at its new place, or the earlier site kept.
    func testRecoveryStoppedInsideTheSitesMoveIsFinishedByTheNext() async throws {
        let course: Course = try makeCourse()
        try previewed(course)
        let newBuild: URL = BuildOutputLocation.buildFolder(forWorkingFolder: root, courseCode: "ICS4U")
        try FileManager.default.createDirectory(at: newBuild, withIntermediateDirectories: true)
        try Data("an earlier course".utf8).write(to: newBuild.appendingPathComponent("index.html"))
        UndoKillPoints.hook = { reached in reached == .whileTheBuiltSiteMoves }
        do {
            _ = try await rename(course, to: "ICS4U")
            XCTFail("the rename was not stopped")
        } catch {
            // Stopped, as asked.
        }
        await openAgain()
        XCTAssertEqual(try steps().first?.phase, .begun, "recovery closed the step before the site had moved")
        UndoKillPoints.hook = nil
        await openAgain()
        XCTAssertEqual(try steps().first?.phase, .done)
        try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "stopped twice inside the site's move")
    }

    /// Settings no member edit can name (the code written twice) are planned
    /// whole, so the step holds no `course_code` edit: the site is carried
    /// by the rename, its Undo and its Redo all the same. MUST FAIL with the
    /// site carried only beside a `course_code` edit.
    func testTheSiteGoesWithACourseWhoseSettingsAreWrittenWhole() async throws {
        let courseURL: URL = coursesURL.appendingPathComponent("ICS3U")
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        let configURL: URL = courseURL.appendingPathComponent("course_config.json")
        let text: String = "{\"course_code\": \"ICS3U\", \"course_code\": \"ICS3U\", \"course_name\": \"A Course\", \"section_numbers\": [1]}\n"
        try Data(text.utf8).write(to: configURL)
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: try CourseConfiguration(contentsOf: configURL))
        try previewed(course)
        _ = try await rename(course, to: "ICS4U")
        for record in try steps() {
            for op in record.step.ops {
                XCTAssertNotEqual(op.kind, UndoOpKind.editJSON.rawValue, "the settings were not written whole")
            }
        }
        try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "renamed")
        let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl()))
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: places), .undone(seq: 1))
        try assertTheCourseAndItsSiteAreUnder("ICS3U", not: "ICS4U", "undone")
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: places), .redone(seq: 1))
        try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "redone")
    }

    // MARK: - With a deploy set for later (#1158, #1180)

    /// Plantoir opened again as the app opens it, by the places the app
    /// itself passes: none named.
    func openAgainAsTheAppDoes() async {
        let workingRoot: URL = root
        let later: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
        await UndoLaunchRecovery.recover(later, resolveRoot: { _ in workingRoot })
    }

    /// The places the Edit menu passes, its web host one that is never asked.
    func menuPlaces() -> UndoMovePlaces {
        return UndoMovePlaces(website: FakeWebsiteHost())
    }

    /// A rename, its Undo and its Redo, of a course with a deploy set for
    /// later, each stopped at every moment and opened again as the app does:
    /// the course, its site, its link and its deploy for later agree, and
    /// the list is kept. MUST FAIL with recovery, or the Edit menu, unable
    /// to read a deploy set for later.
    func testWithADeploySetForLaterEveryStopLeavesAllOfItTogether() async throws {
        let points: [(rename: UndoKillPoint, undo: UndoKillPoint, redo: UndoKillPoint)] = [
            (.beforeApplied, .beforeUndone, .beforeRedone),
            (.whileTheBuiltSiteMoves, .whileTheBuiltSiteMoves, .whileTheBuiltSiteMoves),
            (.afterTheBuiltSiteMoved, .afterTheBuiltSiteMoved, .afterTheBuiltSiteMoved),
        ]
        for point in points {
            try await tearDown()
            try await setUp()
            UndoScheduledDeploys.runnerOverride.value = FakeLaunchControl()
            let course: Course = try makeCourse()
            try previewed(course)
            let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
            let plistURL: URL = ScheduledDeploy.plistURL(label: label)
            let plist: Data = try Data(contentsOf: plistURL)

            UndoKillPoints.hook = { reached in reached == point.rename }
            _ = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
            UndoKillPoints.hook = nil
            await openAgainAsTheAppDoes()
            try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "the rename stopped at \(point.rename)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path), "\(point.rename)")

            UndoKillPoints.hook = { reached in reached == point.undo }
            XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .stoppedByATest)
            UndoKillPoints.hook = nil
            await openAgainAsTheAppDoes()
            try assertTheCourseAndItsSiteAreUnder("ICS3U", not: "ICS4U", "the Undo stopped at \(point.undo)")
            XCTAssertEqual(try? Data(contentsOf: plistURL), plist, "\(point.undo)")

            UndoKillPoints.hook = { reached in reached == point.redo }
            XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .stoppedByATest)
            UndoKillPoints.hook = nil
            await openAgainAsTheAppDoes()
            try assertTheCourseAndItsSiteAreUnder("ICS4U", not: "ICS3U", "the Redo stopped at \(point.redo)")
            XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path), "\(point.redo)")
            XCTAssertEqual(try steps().first?.phase, .done)
        }
    }

    /// The Edit menu's own places: Undo Rename Course sets the deploy for
    /// later again and names nothing as left apart; Redo takes it off. MUST
    /// FAIL with the menu's places unable to read it.
    func testTheEditMenusUndoSetsTheDeployForLaterAgainAndRedoTakesItOff() async throws {
        UndoScheduledDeploys.runnerOverride.value = FakeLaunchControl()
        let course: Course = try makeCourse()
        let label: String = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
        let plistURL: URL = ScheduledDeploy.plistURL(label: label)
        let plist: Data = try Data(contentsOf: plistURL)
        _ = try await rename(course, to: "ICS4U")
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .undone(seq: 1))
        XCTAssertEqual(try? Data(contentsOf: plistURL), plist)
        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .redone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path))
    }

    /// Recovery that puts the course's folder BACK, once its site was on
    /// its way or had gone: the site and the link go back too. (A step with
    /// something recovery cannot read is put back; the deploy for later is
    /// that here, through places that cannot read one.) For the rename, its
    /// Undo and its Redo. MUST FAIL with the site carried only for a step
    /// recovery finishes.
    func testRecoveryThatPutsTheFolderBackPutsTheSiteAndLinkBackToo() async throws {
        for point in [UndoKillPoint.beforeApplied, .whileTheBuiltSiteMoves, .afterTheBuiltSiteMoved] {
            for work in ["rename", "undo", "redo"] {
                try await tearDown()
                try await setUp()
                UndoScheduledDeploys.runnerOverride.value = FakeLaunchControl()
                let course: Course = try makeCourse()
                try previewed(course)
                _ = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(7 * 86_400))
                var stopsAt: UndoKillPoint = point
                if point == .beforeApplied && work == "undo" {
                    stopsAt = .beforeUndone
                } else if point == .beforeApplied && work == "redo" {
                    stopsAt = .beforeRedone
                }
                let stopping: UndoKillPoint = stopsAt
                if work == "rename" {
                    UndoKillPoints.hook = { reached in reached == stopping }
                    _ = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
                } else {
                    _ = try await rename(course, to: "ICS4U")
                    if work == "undo" {
                        UndoKillPoints.hook = { reached in reached == stopping }
                        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .stoppedByATest)
                    } else {
                        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .undone(seq: 1))
                        UndoKillPoints.hook = { reached in reached == stopping }
                        XCTAssertEqual(journal().redoNewest(resolveRoot: { _ in self.root }, places: menuPlaces()), .stoppedByATest)
                    }
                }
                UndoKillPoints.hook = nil
                let folderNow: URL = root
                let later: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
                await UndoRecovery.recoverAndRederive(
                    later, resolveRoot: { _ in folderNow }, places: UndoAppPreferences()
                )
                let isBackUnder: String = work == "undo" ? "ICS4U" : "ICS3U"
                let other: String = work == "undo" ? "ICS3U" : "ICS4U"
                try assertTheCourseAndItsSiteAreUnder(isBackUnder, not: other, "the \(work) stopped at \(stopping) and put back")
            }
        }
    }

    /// Two deploys set for later, the rename stopped before each of its
    /// changes in turn, and Plantoir opened again once their moments have
    /// gone by: the course and its site are together under one code and the
    /// list is kept. MUST FAIL with a deploy whose moment has gone by
    /// stopping the rest from going back.
    func testAMomentGoneByNeverStopsTheRestGoingBack() async throws {
        var stops: Int = 0
        for index in 0...6 {
            try await tearDown()
            try await setUp()
            let course: Course = try makeCourse()
            try previewed(course)
            _ = try scheduleADeploy(section: 1, at: Date().addingTimeInterval(86_400))
            _ = try scheduleADeploy(section: 2, at: Date().addingTimeInterval(86_400))
            UndoKillPoints.hook = { reached in reached == .beforeSwap(index) }
            var wasStopped: Bool = true
            do {
                _ = try await rename(course, to: "ICS4U")
                wasStopped = false
            } catch {
                stops += 1
            }
            UndoKillPoints.hook = nil
            if !wasStopped {
                continue
            }
            let later: Date = Date().addingTimeInterval(3 * 86_400)
            let places: UndoAppPlaces = UndoAppPlaces(schedules: UndoScheduledDeploys(runner: FakeLaunchControl(), now: { later }))
            let workingRoot: URL = root
            let list: UndoJournal = UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
            await UndoRecovery.recoverAndRederive(list, resolveRoot: { _ in workingRoot }, places: places)
            try assertTheCourseAndItsSiteAreUnder("ICS3U", not: "ICS4U", "stopped before change \(index)")
            XCTAssertNotEqual(try journal().read().records[1]?.phase, .interrupted, "change \(index)")
        }
        XCTAssertGreaterThanOrEqual(stops, 3, "the rename was not stopped between its changes")
    }

    // MARK: - Off the main actor, and claimed while it works (#899 pm-5)

    /// The window never freezes: while a course with many pages renames, a
    /// heartbeat on the main actor keeps beating, and the step lands as
    /// before. MUST FAIL with the step planned or made on the main actor.
    func testTheMainActorKeepsBeatingWhileACourseRenames() async throws {
        let course: Course = try makeCourse()
        let pages: URL = course.directoryURL.appendingPathComponent("section1/All Classes")
        for number in 1...400 {
            try Data("Page \(number).\n".utf8).write(to: pages.appendingPathComponent("Page \(number).md"))
        }
        let heart: Heartbeat = Heartbeat()
        let beating: Task<Void, Never> = Task { @MainActor in
            while !heart.stopped {
                heart.beats += 1
                await Task.yield()
            }
        }
        await Task.yield()
        let before: Int = heart.beats
        CourseRenamer.stepIsPlanned = {
            MainActor.assumeIsolated {
                heart.whenPlanned = heart.beats
            }
        }

        let outcome: CourseRenamer.Outcome = try await rename(course, to: "ICS4U")

        let after: Int = heart.beats
        heart.stopped = true
        await beating.value
        XCTAssertGreaterThan(heart.whenPlanned, before, "the main actor was held while the step was planned")
        XCTAssertGreaterThan(after, heart.whenPlanned, "the main actor was held while the step was made")
        XCTAssertEqual(outcome.newCode, "ICS4U")
        XCTAssertTrue(FileManager.default.fileExists(atPath: coursesURL.appendingPathComponent("ICS4U/section1/All Classes/Page 400.md").path))
        XCTAssertEqual(try steps().count, 1)
    }

    /// While the step is made, the course is claimed under its old code and
    /// its new one, and a quit waits; after it, neither claim is left. MUST
    /// FAIL with the claim under the old code only, or not given back.
    func testTheCourseIsClaimedUnderBothCodesAndQuitWaitsWhileItRenames() async throws {
        let course: Course = try makeCourse()
        let folder: String = root.path
        var claimedOld: Bool = false
        var claimedNew: Bool = false
        var quitWaits: Bool = false
        CourseRenamer.stepIsPlanned = {
            MainActor.assumeIsolated {
                claimedOld = CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS3U")
                claimedNew = CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS4U")
                quitWaits = AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans()
                FolderRenameRun.quitIsGoingAhead = false
            }
        }

        _ = try await rename(course, to: "ICS4U")

        XCTAssertTrue(claimedOld, "claimed under the old code")
        XCTAssertTrue(claimedNew, "claimed under the new code")
        XCTAssertTrue(quitWaits, "a quit waits for the rename")
        XCTAssertFalse(CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS3U"))
        XCTAssertFalse(CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS4U"))
        XCTAssertFalse(CourseActivity.anyFolderRenameSwapIsUnderWay)
    }

    /// A refused rename (the code already taken; a folder that cannot be
    /// judged) gives the claim back and says today's sentence. Green before
    /// and after pm-5; MUST FAIL with the claim kept on a refusal.
    func testARefusedRenameGivesTheClaimBack() async throws {
        let course: Course = try makeCourse()
        let folder: String = root.path
        try FileManager.default.createDirectory(at: coursesURL.appendingPathComponent("ICS4U"), withIntermediateDirectories: true)
        let taken: Error = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
        XCTAssertEqual((taken as? CourseRenamer.Problem)?.errorDescription, "There is already something called ICS4U in this working folder.")
        XCTAssertFalse(CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS3U"))
        try FileManager.default.removeItem(at: coursesURL.appendingPathComponent("ICS4U"))

        let locked: URL = course.directoryURL.appendingPathComponent("section1")
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: locked.path)
        let unjudged: Error = await errorThrown(by: { _ = try await rename(course, to: "ICS4U") })
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: locked.path)
        guard case .folderCouldNotBeMoved = unjudged as? CourseRenamer.Problem else {
            return XCTFail("\(unjudged)")
        }
        XCTAssertFalse(CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS3U"))
        XCTAssertFalse(CourseActivity.courseIsRenamingAFolder(folderPath: folder, courseCode: "ICS4U"))
        XCTAssertFalse(CourseActivity.anyFolderRenameSwapIsUnderWay)
        XCTAssertEqual(try steps().count, 0)
    }
}

/// A count the main actor bumps while it is free (#899 pm-5).
@MainActor
final class Heartbeat {

    // MARK: - Stored properties

    var beats: Int = 0
    var stopped: Bool = false
    var whenPlanned: Int = 0
}
