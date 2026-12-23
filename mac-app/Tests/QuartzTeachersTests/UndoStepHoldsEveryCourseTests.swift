import XCTest
@testable import QuartzTeachers

/// #1127: a step with no course whose `removeTree` ops take out several
/// courses holds every one of them, all or none, while it is undone, redone
/// or recovered, and every reference course its Undo brings back is locked
/// again before the courses are let go. Remove Group makes such a step
/// (`RemoveGroupTests`); these tests build it by hand, as Remove Course
/// builds its own: each course archived first, then one step through `JournaledStep`, on real
/// folders with the list in a folder of its own.
@MainActor
final class UndoStepHoldsEveryCourseTests: XCTestCase {

    // MARK: - Stored properties

    static let firstCode: String = "ICS3U-2025"

    static let secondCode: String = "ICS4U-2025"

    static let keptCode: String = "MPM2D"

    static let pagePaths: [String] = ["section1/index.md", "Lessons/Lesson.md"]

    var root: URL = FileManager.default.temporaryDirectory

    var listFolder: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore?

    // MARK: - Computed properties

    var coursesURL: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-holds-every-course-\(unique)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-holds-every-course-list-\(unique)", isDirectory: true)
        try ReferenceReplacerTests.writeCourse(at: folder(of: UndoStepHoldsEveryCourseTests.firstCode), reference: true, says: "first")
        try ReferenceReplacerTests.writeCourse(at: folder(of: UndoStepHoldsEveryCourseTests.secondCode), reference: true, says: "second")
        try ReferenceReplacerTests.writeCourse(at: folder(of: UndoStepHoldsEveryCourseTests.keptCode), reference: false, says: "kept")
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        ReferenceLock.lock(courseDirectory: folder(of: UndoStepHoldsEveryCourseTests.firstCode))
        ReferenceLock.lock(courseDirectory: folder(of: UndoStepHoldsEveryCourseTests.secondCode))
        ActivityTrail.store = ProblemReportStore(folderURL: listFolder.appendingPathComponent("trail"))
        UndoJournalLocation.folderOverride = listFolder
        BuildOutputLocation.buildsRootOverride = listFolder.appendingPathComponent("builds")
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
    }

    override func tearDown() async throws {
        UndoKillPoints.hook = nil
        CourseActivity.reset()
        WorkLeaseRegistry.reconcile()
        UndoJournalLocation.folderOverride = nil
        BuildOutputLocation.buildsRootOverride = nil
        if let previousTrail {
            ActivityTrail.store = previousTrail
        }
        ReferenceLock.clearLock(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Functions: helpers

    func folder(of code: String) -> URL {
        return coursesURL.appendingPathComponent(code, isDirectory: true)
    }

    func isThere(_ code: String) -> Bool {
        return FileManager.default.fileExists(atPath: folder(of: code).path)
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    /// The list as the next launch reads it: the process that made the step
    /// is gone.
    func journalOfTheNextLaunch() -> UndoJournal {
        return UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
    }

    func resolve() -> @Sendable (UndoWorkingFolder) -> URL? {
        let workingRoot: URL = root
        return { _ in workingRoot }
    }

    /// Both courses taken out in ONE step with no course, each held by its
    /// own archive, as a group's removal will be.
    func removeBothCourses() async throws {
        let step: JournaledStep = JournaledStep(
            workingFolder: root, maker: UndoStepMaker(madeBy: "menu", action: "removeReferenceGroup")
        )
        for code in [UndoStepHoldsEveryCourseTests.firstCode, UndoStepHoldsEveryCourseTests.secondCode] {
            let course: Course = try XCTUnwrap(
                ReferenceReplacer.courseOnTheShelf(folderName: code, coursesDirectoryURL: coursesURL)
            )
            let archiveURL: URL = try await CourseArchiver.archiveCourse(course, coursesDirectoryURL: coursesURL)
            _ = try CourseArchiver.takeOut(
                folder(of: code), heldBy: archiveURL, rule: .courseFolder, workingFolderURL: root, into: step
            )
            _ = try CourseArchiver.holdTheArchiveForItsMove(archiveURL, workingFolderURL: root, into: step)
        }
        try await step.makeOffTheMainActor()
    }

    func move(_ direction: UndoDirection) async -> UndoOutcome {
        return await UndoLeaseTaking.move(direction, in: journal(), resolveRoot: resolve(), places: UndoMemoryPlaces())
    }

    /// Every file of both courses, by its path inside `courses`, with its bytes.
    func snapshotOfBoth() throws -> [String: Data] {
        var files: [String: Data] = [:]
        for code in [UndoStepHoldsEveryCourseTests.firstCode, UndoStepHoldsEveryCourseTests.secondCode] {
            for path in try FileManager.default.subpathsOfDirectory(atPath: folder(of: code).path) {
                let url: URL = folder(of: code).appendingPathComponent(path)
                var isAFolder: ObjCBool = false
                _ = FileManager.default.fileExists(atPath: url.path, isDirectory: &isAFolder)
                if !isAFolder.boolValue && url.lastPathComponent != ".DS_Store" {
                    files[code + "/" + path] = try Data(contentsOf: url)
                }
            }
        }
        return files
    }

    /// The courses a window lists once it has read the folder again.
    func coursesReadFromDisk() -> [String] {
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        var codes: [String] = []
        for course in model.courses {
            codes.append(course.code)
        }
        return codes.sorted()
    }

    func everyPageIsLocked(_ code: String) -> Bool {
        for path in UndoStepHoldsEveryCourseTests.pagePaths {
            if !ReferenceLock.isLocked(folder(of: code).appendingPathComponent(path)) {
                return false
            }
        }
        return true
    }

    /// Records, at each point `points` names, whether another program asking
    /// to build either course is told it is held.
    func watchBothCourses(at isThePoint: @escaping @Sendable (UndoKillPoint) -> Bool) -> (first: UndoLeaseSeen, second: UndoLeaseSeen) {
        let first: UndoLeaseSeen = UndoLeaseSeen()
        let second: UndoLeaseSeen = UndoLeaseSeen()
        let courses: URL = coursesURL
        let firstCode: String = UndoStepHoldsEveryCourseTests.firstCode
        let secondCode: String = UndoStepHoldsEveryCourseTests.secondCode
        UndoKillPoints.hook = { point in
            if isThePoint(point) {
                first.record(!WorkLeaseFiles.heldElsewhere(courseCode: firstCode, coursesDirectory: courses, ownPID: 0).isEmpty)
                second.record(!WorkLeaseFiles.heldElsewhere(courseCode: secondCode, coursesDirectory: courses, ownPID: 0).isEmpty)
            }
            return false
        }
        return (first, second)
    }

    func nothingIsHeld() -> Bool {
        for code in [UndoStepHoldsEveryCourseTests.firstCode, UndoStepHoldsEveryCourseTests.secondCode] {
            if !WorkLeaseFiles.heldElsewhere(courseCode: code, coursesDirectory: coursesURL, ownPID: 0).isEmpty {
                return false
            }
        }
        return UndoHoldsInThisCopy.now().held.isEmpty
    }

    // MARK: - Functions: tests, one step

    /// One step takes both courses out; one Undo brings both back byte for
    /// byte and one Redo takes both out again, as a window reads the folder.
    func testOneUndoAndOneRedoMoveBothCourses() async throws {
        let before: [String: Data] = try snapshotOfBoth()
        let all: [String] = [
            UndoStepHoldsEveryCourseTests.firstCode, UndoStepHoldsEveryCourseTests.secondCode, UndoStepHoldsEveryCourseTests.keptCode,
        ]
        try await removeBothCourses()
        XCTAssertEqual(coursesReadFromDisk(), [UndoStepHoldsEveryCourseTests.keptCode])
        XCTAssertEqual(try journal().read().records.count, 1)
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(try snapshotOfBoth(), before)
        XCTAssertEqual(coursesReadFromDisk(), all.sorted())
        let redone: UndoOutcome = await move(.forward)
        XCTAssertEqual(redone, .redone(seq: 1))
        XCTAssertEqual(coursesReadFromDisk(), [UndoStepHoldsEveryCourseTests.keptCode])
    }

    // MARK: - Functions: tests, the hold

    /// Redo is greyed, naming its step, while the second course is being
    /// deployed, and offered once the deploy ends.
    func testRedoIsGreyedWhileTheSecondCourseIsHeld() async throws {
        try await removeBothCourses()
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        CourseActivity.beginPublish(folderPath: root.path, courseCode: UndoStepHoldsEveryCourseTests.secondCode, sectionNumber: 1)
        guard case .heldElsewhere(let record) = journal().availability(.forward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: resolve()) else {
            return XCTFail("Redo is offered while the second course is being deployed")
        }
        XCTAssertEqual(record.step.seq, 1)
        let refused: UndoOutcome = await move(.forward)
        XCTAssertEqual(refused, .anotherChangeIsUnderWay)
        XCTAssertTrue(isThere(UndoStepHoldsEveryCourseTests.firstCode))
        XCTAssertTrue(isThere(UndoStepHoldsEveryCourseTests.secondCode))
        CourseActivity.endPublish(folderPath: root.path, courseCode: UndoStepHoldsEveryCourseTests.secondCode, sectionNumber: 1)
        guard case .step = journal().availability(.forward, inThisCopy: UndoHoldsInThisCopy.now(), resolveRoot: resolve()) else {
            return XCTFail("Redo is still greyed once the deploy has ended")
        }
    }

    /// Both courses are held while the Undo moves, and both let go after.
    func testBothCoursesAreHeldWhileTheUndoRunsAndLetGoAfter() async throws {
        try await removeBothCourses()
        let seen = watchBothCourses(at: { point in point == .afterTheCheck })
        let undone: UndoOutcome = await move(.backward)
        UndoKillPoints.hook = nil
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertEqual(seen.first.all, [true])
        XCTAssertEqual(seen.second.all, [true])
        XCTAssertTrue(nothingIsHeld())
    }

    // MARK: - Functions: tests, recovery

    /// The step dies with the first course set aside and the second not:
    /// the next launch puts both back, holding both while it does.
    func testKilledBetweenTheTwoCoursesTheNextLaunchPutsBothBackHoldingBoth() async throws {
        let before: [String: Data] = try snapshotOfBoth()
        let firstFolder: String = folder(of: UndoStepHoldsEveryCourseTests.firstCode).path
        let secondFolder: String = folder(of: UndoStepHoldsEveryCourseTests.secondCode).path
        UndoKillPoints.hook = { point in
            if case .beforeSwap = point {
                return !FileManager.default.fileExists(atPath: firstFolder) && FileManager.default.fileExists(atPath: secondFolder)
            }
            return false
        }
        do {
            try await removeBothCourses()
            XCTFail("the step was not stopped between the two courses")
        } catch {
            XCTAssertEqual(error as? JournaledStepError, .stoppedByATest)
        }
        UndoKillPoints.hook = nil
        XCTAssertFalse(isThere(UndoStepHoldsEveryCourseTests.firstCode))
        XCTAssertTrue(isThere(UndoStepHoldsEveryCourseTests.secondCode))

        // What launch recovery and a website's recovery both take.
        let leases: [UndoStepLease] = await UndoRecoveryLeases.leasesOfWhatItMayMove(
            journalOfTheNextLaunch(), resolveRoot: resolve(), settlingStepsLeftHere: false
        )
        var held: [String] = []
        for lease in leases {
            XCTAssertNil(lease.section, "the whole course")
            held.append(lease.courseCode)
        }
        XCTAssertEqual(held.sorted(), [UndoStepHoldsEveryCourseTests.firstCode, UndoStepHoldsEveryCourseTests.secondCode])

        let seen = watchBothCourses(at: { point in point == .afterRecoveryTidied })
        await UndoRecoveryLeases.recoverHolding(journalOfTheNextLaunch(), resolveRoot: resolve(), places: UndoMemoryPlaces())
        UndoKillPoints.hook = nil

        XCTAssertEqual(try journal().read().records[1]?.phase, .rolledBack)
        XCTAssertEqual(try snapshotOfBoth(), before)
        XCTAssertEqual(seen.first.all, [true])
        XCTAssertEqual(seen.second.all, [true])
        XCTAssertTrue(nothingIsHeld())
    }

    /// Its Redo dies between the two courses: both are there again and Redo
    /// still takes both out.
    func testARedoKilledBetweenTheTwoCoursesIsPutBackWhole() async throws {
        try await removeBothCourses()
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        let before: [String: Data] = try snapshotOfBoth()
        let firstFolder: String = folder(of: UndoStepHoldsEveryCourseTests.firstCode).path
        let secondFolder: String = folder(of: UndoStepHoldsEveryCourseTests.secondCode).path
        UndoKillPoints.hook = { point in
            if case .beforeSwap = point {
                return FileManager.default.fileExists(atPath: firstFolder) != FileManager.default.fileExists(atPath: secondFolder)
            }
            return false
        }
        let stopped: UndoOutcome = await move(.forward)
        UndoKillPoints.hook = nil
        XCTAssertEqual(stopped, .stoppedByATest)
        XCTAssertNotEqual(isThere(UndoStepHoldsEveryCourseTests.firstCode), isThere(UndoStepHoldsEveryCourseTests.secondCode))

        await UndoRecoveryLeases.recoverHolding(journalOfTheNextLaunch(), resolveRoot: resolve(), places: UndoMemoryPlaces())

        XCTAssertEqual(try snapshotOfBoth(), before)
        XCTAssertEqual(try journal().read().records[1]?.phase, .undone)
        let redone: UndoOutcome = await move(.forward)
        XCTAssertEqual(redone, .redone(seq: 1))
        XCTAssertEqual(coursesReadFromDisk(), [UndoStepHoldsEveryCourseTests.keptCode])
    }

    // MARK: - Functions: tests, locked again

    /// Undo brings both reference courses back locked, the walk made off the
    /// main thread, before the courses are let go; the ordinary course is
    /// not touched.
    func testUndoLocksEveryReferenceCourseItBringsBack() async throws {
        try await removeBothCourses()
        ReferenceLock.lastPassRanOnTheMainThread = nil
        let undone: UndoOutcome = await move(.backward)
        XCTAssertEqual(undone, .undone(seq: 1))
        XCTAssertTrue(everyPageIsLocked(UndoStepHoldsEveryCourseTests.firstCode), "the first course came back unlocked")
        XCTAssertTrue(everyPageIsLocked(UndoStepHoldsEveryCourseTests.secondCode), "the second course came back unlocked")
        XCTAssertEqual(ReferenceLock.lastPassRanOnTheMainThread, false)
        XCTAssertFalse(everyPageIsLocked(UndoStepHoldsEveryCourseTests.keptCode))
    }
}
