import XCTest
@testable import QuartzTeachers

/// U4c-5 of #899: a course's own folder (a `createTree` whose path is
/// exactly `courses/<name>`) is listed without `.merged_output` at its top,
/// the site a preview or deploy build makes there. It is never walked,
/// never hashed, holds no blob, and goes with the folder when the folder is
/// taken out. Every reader of the listing uses the same rule, read from the
/// op's path alone; anything else in the course is listed as before.
///
/// Riding: row 1's review LOWs. A staged file removed after planning is a
/// change since, not "could not record"; a placed folder that cannot be
/// read after the take-in rename is "cannot tell now", not changed.
///
/// Every test runs the door LIVE (`JournaledStep.modeOverride`), as U7 will.
@MainActor
final class UndoCourseListingTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// A folder made unreadable by a test, given back its permissions in
    /// `tearDown` so it can be removed.
    var lockedOut: [URL] = []

    static let placePath: String = "courses/ICS3U"

    static let builtSite: [String: Data] = [
        ".merged_output/index.html": Data("<html>built site</html>\n".utf8),
        ".merged_output/section1/page.html": Data("<html>built page</html>\n".utf8),
    ]

    // MARK: - Computed properties

    var coursesFolder: URL {
        return root.appendingPathComponent("courses", isDirectory: true)
    }

    var place: URL {
        return coursesFolder.appendingPathComponent("ICS3U", isDirectory: true)
    }

    var staged: URL {
        return coursesFolder.appendingPathComponent(".ICS3U.setup-staging", isDirectory: true)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-course-listing-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-course-listing-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: coursesFolder, withIntermediateDirectories: true)
        UndoJournalLocation.folderOverride = listFolder
        JournaledStep.modeOverride = .live
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
    }

    override func tearDown() async throws {
        for folder in lockedOut {
            chmod(folder.path, 0o755)
        }
        lockedOut = []
        UndoKillPoints.hook = nil
        UndoJournalLocation.folderOverride = nil
        JournaledStep.modeOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal(processIsAlive: Bool = true) -> UndoJournal {
        if processIsAlive {
            return UndoJournal(folderURL: listFolder)
        }
        return UndoJournal(folderURL: listFolder, processIsAlive: { _ in false })
    }

    /// The course setup.sh would build, three files in two folders.
    static let courseFiles: [String: Data] = [
        "course_config.json": Data("{\"course_code\": \"ICS3U\"}\n".utf8),
        "section1/index.md": Data("# Section 1\n".utf8),
        "Concepts/Loops.md": Data("Loops repeat.\n".utf8),
    ]

    func write(_ files: [String: Data], in folder: URL) throws {
        for (path, data) in files {
            let url: URL = folder.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try data.write(to: url)
        }
    }

    func newStep() -> JournaledStep {
        return JournaledStep(
            courseCode: "ICS3U", courseDirectory: place, section: nil,
            maker: UndoStepMaker.sheet("newCourse"), holds: "course"
        )
    }

    /// The course taken in from its staged folder as one step.
    func takeInTheCourse(with extra: [String: Data] = [:]) throws {
        try write(UndoCourseListingTests.courseFiles, in: staged)
        try write(extra, in: staged)
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        try step.make()
    }

    func records() throws -> [UndoStepRecord] {
        var found: [UndoStepRecord] = []
        for (_, record) in try journal().read().records {
            found.append(record)
        }
        return found
    }

    /// The listing the only step's only `createTree` recorded.
    func recordedListing() throws -> UndoTreeListing {
        let stepRecords: [UndoStepRecord] = try records()
        XCTAssertEqual(stepRecords.count, 1)
        let ops: [UndoOp] = try XCTUnwrap(stepRecords.first).step.ops
        XCTAssertEqual(ops.count, 1)
        let listingSha: String = try XCTUnwrap(ops.first?.listingSha)
        let listingData: Data = try XCTUnwrap(journal().readBlob(sha: listingSha))
        return try XCTUnwrap(UndoTreeListing.parse(listingData))
    }

    func listedPaths(_ listing: UndoTreeListing) -> [String] {
        var paths: [String] = []
        for folder in listing.folders {
            paths.append(folder)
        }
        for file in listing.files {
            paths.append(file.path)
        }
        return paths
    }

    // MARK: - The built site is left out

    /// 1. A staged course with a `.merged_output` of two files at its top is
    /// taken in: the recorded listing names neither the folder nor its
    /// files, and neither file's bytes are in the content store. The built
    /// site goes in with the folder by the rename. MUST FAIL before U4c-5.
    func testTheBuiltSiteAtACoursesTopIsNotListedOrStored() throws {
        try takeInTheCourse(with: UndoCourseListingTests.builtSite)

        let listing: UndoTreeListing = try recordedListing()
        for path in listedPaths(listing) {
            XCTAssertFalse(path.hasPrefix(UndoTreeListing.builtSiteName), "\(path) is listed")
        }
        XCTAssertEqual(listing.files.count, UndoCourseListingTests.courseFiles.count)
        for (path, data) in UndoCourseListingTests.builtSite {
            XCTAssertNil(journal().readBlob(sha: UndoHash.sha256(of: data)), "\(path) is in the content store")
            XCTAssertEqual(try Data(contentsOf: place.appendingPathComponent(path)), data, "\(path) did not go in with the folder")
        }
    }

    /// 2. A course taken in, then previewed (a `.merged_output` made inside
    /// it): Undo is not refused as changed since, and leaves nothing at the
    /// place and nothing aside. MUST FAIL before U4c-5 (changed since).
    func testABuiltSiteMadeSinceDoesNotStopTheUndo() throws {
        try takeInTheCourse()
        try write(UndoCourseListingTests.builtSite, in: place)
        let workingRoot: URL = root

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))

        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the course")
        XCTAssertFalse(UndoContractReplay.staysBeside(root), "Undo left a folder aside")
    }

    /// 3. A course taken in, then a page added beside its built site: changed
    /// since, as before, and the course is left as it is.
    func testAPageAddedBesideTheBuiltSiteIsStillAChange() throws {
        try takeInTheCourse()
        try write(UndoCourseListingTests.builtSite, in: place)
        let lesson: URL = place.appendingPathComponent("section1/lesson.md")
        try Data("A lesson.\n".utf8).write(to: lesson)
        let workingRoot: URL = root

        let result: UndoOutcome = journal().undoNewest(resolveRoot: { _ in workingRoot })

        guard case .refused(.changedSince, _) = result else {
            return XCTFail("not refused as changed since: \(result)")
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: lesson.path), "the lesson was taken out")
    }

    /// 4. `.merged_output` deeper down in a course is listed like any folder.
    func testTheSameNameDeeperDownIsListed() throws {
        let deeper: [String: Data] = ["section1/.merged_output/page.html": Data("<html>a teacher's</html>\n".utf8)]
        try takeInTheCourse(with: deeper)

        let paths: [String] = listedPaths(try recordedListing())
        XCTAssertTrue(paths.contains("section1/.merged_output"), "the folder deeper down is not listed")
        XCTAssertTrue(paths.contains("section1/.merged_output/page.html"), "its file is not listed")
    }

    /// 5. A tree that is not a course's own folder (Add folder's, at
    /// `courses/ICS3U/Some Folder`) with `.merged_output` at its top: listed.
    func testATreeThatIsNotACoursesFolderListsTheName() throws {
        try write(UndoCourseListingTests.courseFiles, in: place)
        let someFolder: URL = place.appendingPathComponent("Some Folder", isDirectory: true)
        let stagedFolder: URL = place.appendingPathComponent(".Some Folder.staging", isDirectory: true)
        try write(["notes.md": Data("Notes.\n".utf8)], in: stagedFolder)
        try write(UndoCourseListingTests.builtSite, in: stagedFolder)
        let step: JournaledStep = newStep()

        try step.takeInTree(from: stagedFolder, at: someFolder)
        try step.make()

        let paths: [String] = listedPaths(try recordedListing())
        XCTAssertTrue(paths.contains(".merged_output"), "the folder is not listed")
        for (path, _) in UndoCourseListingTests.builtSite {
            XCTAssertTrue(paths.contains(path), "\(path) is not listed")
        }
    }

    // MARK: - Recovery reads by the same rule

    /// 6. An Undo of a course holding a built site, cut short after its
    /// `undoing` line and before its swap: recovery judges the folder by
    /// the same listing, finds the course still made, and settles the step
    /// as done; a later Undo then takes it out. MUST FAIL if recovery lists
    /// the built site.
    func testRecoveryJudgesACourseByTheSameListing() async throws {
        try takeInTheCourse()
        try write(UndoCourseListingTests.builtSite, in: place)
        let workingRoot: URL = root
        UndoKillPoints.hook = { point in
            return point == .afterUndoing
        }
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .stoppedByATest)
        UndoKillPoints.hook = nil

        await UndoRecovery.recoverAndRederive(journal(processIsAlive: false), resolveRoot: { _ in workingRoot })

        XCTAssertEqual(try journal().read().records[1]?.phase, .done)
        XCTAssertTrue(FileManager.default.fileExists(atPath: place.appendingPathComponent("section1/index.md").path))
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in workingRoot }), .undone(seq: 1))
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "Undo left the course")
    }

    // MARK: - Row 1's review LOWs

    /// 7. LOW 1: a staged file removed after planning refuses the step as a
    /// change since, never as "could not record". MUST FAIL before U4c-5.
    func testAStagedFileRemovedAfterPlanningIsAChangeSince() throws {
        try write(UndoCourseListingTests.courseFiles, in: staged)
        let step: JournaledStep = newStep()
        try step.takeInTree(from: staged, at: place)
        try FileManager.default.removeItem(at: staged.appendingPathComponent("Concepts/Loops.md"))

        XCTAssertThrowsError(try step.make()) { error in
            guard case JournaledStepError.refused(let refusal, _) = error else {
                return XCTFail("not refused: \(error)")
            }
            XCTAssertEqual(refusal, .changedSince(firstPath: UndoCourseListingTests.placePath, others: 0))
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the place was taken")
    }

    /// 8. LOW 2: a placed folder that cannot be read after the take-in rename
    /// is "cannot tell now", and goes back under its staged name. MUST FAIL
    /// before U4c-5 (changed since).
    func testAPlacedFolderThatCannotBeReadIsCannotTellNow() throws {
        try write(UndoCourseListingTests.courseFiles, in: staged)
        guard case .tree(let listing, _) = UndoTreeReading.read(at: staged) else {
            return XCTFail("the staged folder could not be listed")
        }
        let shut: URL = staged.appendingPathComponent("section1", isDirectory: true)
        XCTAssertEqual(chmod(shut.path, 0o000), 0)
        lockedOut = [shut, place.appendingPathComponent("section1", isDirectory: true)]
        let target: UndoSwapTarget = UndoSwapTarget(
            url: place, relativePath: UndoCourseListingTests.placePath,
            change: .takeInTree(from: staged, listingSha: listing.sha, rule: .courseFolder)
        )

        let result: UndoSwapResult = UndoSwap.swap([target], label: "1-apply")

        XCTAssertEqual(result, .refused(.cannotTellNow(path: UndoCourseListingTests.placePath)))
        XCTAssertTrue(FileManager.default.fileExists(atPath: staged.path), "the staged folder is not back under its name")
        XCTAssertFalse(FileManager.default.fileExists(atPath: place.path), "the folder stayed at its place")
    }
}
