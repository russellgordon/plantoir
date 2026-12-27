import Synchronization
import XCTest
@testable import QuartzTeachers

/// Get Ready for the Start of the Year, only some of it done (#1068, page
/// four, drawing 26b): the sheet says so with Not Now, Put Everything Back
/// and Finish, and each does exactly that. The cases are `shared-rules.json`
/// → `startOfYear.leftPartWayCases`, run from the JSON.
@MainActor
final class StartOfYearLeftPartWayTests: XCTestCase {

    // MARK: - Types

    /// The door of a contract case, made to fail as it says.
    struct Door {

        // MARK: - Stored properties

        let heldOpen: Int?
        let cannotPutBack: Int?
        let everythingStaysInUse: Bool

        // MARK: - Initializer

        init(_ door: [String: Any]) {
            heldOpen = door["fileInUseAtSwap"] as? Int
            cannotPutBack = door["putBackFailsAt"] as? Int
            everythingStaysInUse = door["everythingStaysInUse"] as? Bool ?? false
        }

        // MARK: - Functions

        func shut() {
            let hasStopped: Mutex<Bool> = Mutex(false)
            let heldOpen: Int? = self.heldOpen
            let cannotPutBack: Int? = self.cannotPutBack
            let staysInUse: Bool = everythingStaysInUse
            UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
                return hasStopped.withLock { (stopped: inout Bool) -> Bool in
                    if stopped && staysInUse {
                        return true
                    }
                    if index == heldOpen {
                        stopped = true
                        return true
                    }
                    return false
                }
            }
            UndoKillPoints.putBackFailsAt = { (index: Int) -> Bool in
                return index == cannotPutBack
            }
        }

        /// The drive goes as the first page goes in: the page is written,
        /// what it held cannot be read, and nothing more can be saved.
        static func theDriveGoes() {
            let isGone: Mutex<Bool> = Mutex(false)
            UndoKillPoints.beforeTheRename = { (_: Int, url: URL) in
                try? FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: url.path)
                isGone.withLock { (gone: inout Bool) in
                    gone = true
                }
            }
            UndoKillPoints.fileInUseAtSwap = { (_: Int) -> Bool in
                return isGone.withLock { (gone: inout Bool) -> Bool in
                    return gone
                }
            }
            UndoKillPoints.putBackFailsAt = { (_: Int) -> Bool in true }
        }

        static func open() {
            UndoKillPoints.fileInUseAtSwap = nil
            UndoKillPoints.putBackFailsAt = nil
        }
    }

    /// The copies Go saved.
    final class Copies {

        // MARK: - Stored properties

        var urls: [URL] = []
    }

    /// A course laid out as the contract's plain year, a window's model on
    /// it, and the sheet's model at its plan.
    struct Stopped {

        // MARK: - Stored properties

        let root: URL
        let course: Course
        let workspace: WorkspaceModel
        let model: StartOfYearSheetModel
        let copies: Copies
        let urls: [String: URL]
        let planned: [String]

        // MARK: - Functions

        /// Press Go with a door that stops part way and stays shut.
        @MainActor
        func goAhead() async throws {
            Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
            await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                await model.goAhead()
            }
            Door.open()
            guard case .leftPartWay = model.stage else {
                XCTFail("not left part way: \(model.stage)")
                return
            }
        }

        @MainActor
        func left() throws -> ChangeLeftPartWay {
            let said: ChangeLeftPartWay? = model.stoppedChange?.leftPartWay
            return try XCTUnwrap(said)
        }

        /// How many of the plan's pages read hidden.
        func hiddenCount() throws -> Int {
            var hidden: Int = 0
            for title in planned {
                let text: String = try String(contentsOf: try XCTUnwrap(urls[title]), encoding: .utf8)
                if PageVisibilityReader.answer(in: text, forSection: 1) == .hidden {
                    hidden += 1
                }
            }
            return hidden
        }
    }

    // MARK: - Stored properties

    static let brief: JournaledStep.Patience = JournaledStep.Patience(
        tryFor: .milliseconds(40), between: .milliseconds(10)
    )

    private var previousTrail: ProblemReportStore = ActivityTrail.store
    private var trailFolder: URL = URL(fileURLWithPath: "/")

    /// The Undo list of this test alone: a step left in flight on the list
    /// the whole suite shares would be closed by a later test's recovery.
    private var listFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        trailFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("start-of-year-left-trail-\(UUID().uuidString)")
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("start-of-year-left-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        Door.open()
        ChangesLeftPartWay.shared.forgetAll()
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: trailFolder)
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        FakePreview.shared.forget()
        SectionWindowControllers.shared.forgetAll()
        PreviewLeases.reset()
        CourseActivity.reset()
    }

    // MARK: - Tests

    func testStoppedPartWayCasesAsTheContractSays() async throws {
        let rules: [String: Any] = try StartOfYearTests.rules("startOfYear")
        let cases: [[String: Any]] = try XCTUnwrap(rules["leftPartWayCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            // Each case has a list of its own: one of them leaves its step.
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let stopped: Stopped = try makeAtItsPlan()
            defer { try? FileManager.default.removeItem(at: stopped.root) }
            let before: [String: Data] = try StartOfYearLeftPartWayTests.everyFile(under: stopped.course.directoryURL)

            Door(try XCTUnwrap(testCase["door"] as? [String: Any])).shut()
            await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                await stopped.model.goAhead()
            }
            Door.open()
            XCTAssertEqual(try stopped.hiddenCount(), testCase["expectInDraft"] as? Int, name)

            if (testCase["expect"] as? String) == "saveStopped" {
                guard case .saveStopped(let said, _) = stopped.model.stage else {
                    XCTFail("\(name): \(stopped.model.stage)")
                    continue
                }
                XCTAssertEqual(said.title, "ICS3U Section 1 was not made ready for the start of the year.", name)
                XCTAssertEqual(try StartOfYearLeftPartWayTests.everyFile(under: stopped.course.directoryURL), before, name)
                await stopped.model.tryAgain()
                guard case .done = stopped.model.stage else {
                    XCTFail("\(name): Try Again did not make it ready: \(stopped.model.stage)")
                    continue
                }
                XCTAssertEqual(stopped.copies.urls.count, 1, "\(name): Try Again saved another copy")
                continue
            }

            let left: ChangeLeftPartWay = try stopped.left()
            XCTAssertEqual(left.title, "ICS3U Section 1 is only partly ready for the start of the year.", name)
            XCTAssertEqual(left.paragraphsUnderTheTitle, [
                "Plantoir can put everything back as it was, or finish the job.",
                "Done: 1 page",
                "Still to do: 2 pages",
                "Likely cause: The drive was disconnected, or another program changed a page",
            ], name)
            XCTAssertFalse(StartOfYearTests.trail().contains("nothing was changed"), StartOfYearTests.trail())

            switch testCase["then"] as? String {
            case "notNow":
                ChangesLeftPartWay.shared.notNow(left)
                XCTAssertEqual(banner(of: stopped)?.title, left.title, name)
            case "putEverythingBack":
                await stopped.model.settle(left, .everythingBack)
                try assertSettled(stopped, name)
                XCTAssertEqual(try StartOfYearLeftPartWayTests.everyFile(under: stopped.course.directoryURL), before, name)
                XCTAssertEqual(try stepsMade(), 0, "\(name): a step is left on the list")
            case "finish":
                await stopped.model.settle(left, .everythingMade)
                try assertSettled(stopped, name)
                XCTAssertEqual(try stepsMade(), 1, "\(name): not one step")
            default:
                XCTFail("\(name): no button")
            }
            XCTAssertEqual(try stopped.hiddenCount(), testCase["expectInDraftAfter"] as? Int, name)
            ChangesLeftPartWay.shared.forgetAll()
        }
    }

    /// A button that cannot work says the same again, and works later.
    func testAButtonThatCannotWorkSaysItAgain() async throws {
        let stopped: Stopped = try makeAtItsPlan()
        defer { try? FileManager.default.removeItem(at: stopped.root) }
        try await stopped.goAhead()
        let first: StoppedChange = try XCTUnwrap(stopped.model.stoppedChange)
        UndoKillPoints.fileInUseAtSwap = { (_: Int) -> Bool in return true }
        await stopped.model.settle(try stopped.left(), .everythingMade)
        let second: StoppedChange = try XCTUnwrap(stopped.model.stoppedChange)
        XCTAssertNotEqual(first.id, second.id)
        XCTAssertEqual(first.paragraphs, second.paragraphs)
        XCTAssertEqual(try stopped.hiddenCount(), 1)
        Door.open()
        await stopped.model.settle(try stopped.left(), .everythingMade)
        try assertSettled(stopped, "Finish, the page let go")
        XCTAssertEqual(try stopped.hiddenCount(), 3)
    }

    /// Another program's versions of two pages were kept (ruling 224.G1): the
    /// sheet stays, with a table in place of the plan, and no alert.
    func testVersionsOfTwoPagesAreTheNextStepOfTheSheet() async throws {
        for wish in [UndoSettleWish.everythingBack, .everythingMade] {
            let stopped: Stopped = try makeAtItsPlan()
            defer { try? FileManager.default.removeItem(at: stopped.root) }
            try await stopped.goAhead()
            let left: ChangeLeftPartWay = try stopped.left()
            for title in stopped.planned.prefix(2) {
                try AnotherProgramChangedAPageTests.keepAVersion(beside: try XCTUnwrap(stopped.urls[title]), of: left)
            }
            await stopped.model.settle(left, wish)
            let kept: AnotherProgramChangedAPage = try XCTUnwrap(stopped.model.versionsKept, "\(stopped.model.stage)")
            XCTAssertEqual(stopped.model.title, "Another program changed 2 pages at the same moment.")
            XCTAssertEqual(kept.tableRows.count, 2)
            XCTAssertNil(stopped.model.stoppedChange, "said twice")
            XCTAssertNil(stopped.model.planShown)
            XCTAssertNil(banner(of: stopped))
            XCTAssertEqual(try stopped.hiddenCount(), wish == .everythingMade ? 3 : 0)
        }
    }

    /// The list cannot be read again once the step has stopped part way:
    /// there is nothing to put it right from, and "Nothing was changed." is
    /// still never said.
    func testAListThatCannotBeReadIsNeverNothingWasChanged() async throws {
        let stopped: Stopped = try makeAtItsPlan()
        defer { try? FileManager.default.removeItem(at: stopped.root) }
        Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        UndoKillPoints.putBackFailsAt = { (index: Int) -> Bool in
            UndoKillPoints.readOfTheListFails = { () -> Bool in return true }
            return index == 0
        }
        defer { UndoKillPoints.readOfTheListFails = nil }
        await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            await stopped.model.goAhead()
        }
        XCTAssertEqual(try stopped.hiddenCount(), 1)
        guard case .problem(let sentence) = stopped.model.stage else {
            XCTFail("\(stopped.model.stage)")
            return
        }
        XCTAssertEqual(sentence, "ICS3U Section 1 is only partly ready for the start of the year.")
        XCTAssertFalse(StartOfYearTests.trail().contains("nothing was changed"), StartOfYearTests.trail())
    }

    /// Not Now, then Get Ready pressed again and it goes in: nothing of it is
    /// taken back by a try.
    func testASecondGetReadyIsNeverTakenBack() async throws {
        let stopped: Stopped = try makeAtItsPlan()
        defer { try? FileManager.default.removeItem(at: stopped.root) }
        try await stopped.goAhead()
        XCTAssertEqual(try stopped.hiddenCount(), 1)
        let left: ChangeLeftPartWay = try stopped.left()
        ChangesLeftPartWay.shared.notNow(left)

        let again: StartOfYearSheetModel = StartOfYearSheetModel(
            course: stopped.course, sectionNumber: 1, workspaceURL: stopped.root,
            backUp: { (course: Course, folder: URL, occasion: BackupOccasion) in
                return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
            }
        )
        again.load()
        await again.goAhead()
        guard case .done = again.stage else {
            XCTFail("the second one did not go in: \(again.stage)")
            return
        }
        XCTAssertEqual(try stopped.hiddenCount(), 3)
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(stillLeft)
        XCTAssertEqual(try stopped.hiddenCount(), 3)
        XCTAssertEqual(try stepsMade(), 1)
        XCTAssertNil(banner(of: stopped))
    }

    /// The preview Go stopped waits for the answer, and Not Now starts it
    /// once.
    func testNotNowStartsThePreviewAgain() async throws {
        let stopped: Stopped = try makeAtItsPlan()
        defer { try? FileManager.default.removeItem(at: stopped.root) }
        let preview: FakePreview = FakePreview.shared
        preview.register(folderPath: stopped.root.path, courseCode: "ICS3U", sectionNumber: 1, holdingALease: true)
        try await stopped.goAhead()
        XCTAssertEqual(preview.events, ["stop-begins", "stop-ends"], "started before the answer")
        ChangesLeftPartWay.shared.notNow(try stopped.left())
        XCTAssertEqual(preview.events, ["stop-begins", "stop-ends", "start"])
    }

    // MARK: - Helpers

    private func banner(of stopped: Stopped) -> ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: stopped.root.path, courseCode: stopped.course.code, sectionNumber: 1
        )
    }

    private func assertSettled(_ stopped: Stopped, _ name: String) throws {
        guard case .settled = stopped.model.stage else {
            XCTFail("\(name): \(stopped.model.stage)")
            return
        }
        XCTAssertNil(stopped.model.stoppedChange, name)
        XCTAssertNil(banner(of: stopped), name)
        for path in try StartOfYearLeftPartWayTests.everyFile(under: stopped.course.directoryURL).keys {
            XCTAssertFalse(path.contains(UndoSwap.stagedMarker), "\(name): left \(path)")
        }
    }

    /// The steps Edit > Undo has.
    private func stepsMade() throws -> Int {
        let fold: UndoFold = try UndoJournalLocation.theOneListOfATest().read()
        XCTAssertTrue(fold.inFlight.isEmpty, "a step is still in flight")
        var made: Int = 0
        for record in fold.stepsOnTheList where record.phase == .done {
            made += 1
        }
        return made
    }

    func makeAtItsPlan() throws -> Stopped {
        let rules: [String: Any] = try StartOfYearTests.rules("startOfYear")
        let plainYear: [String: Any] = try XCTUnwrap((rules["cases"] as? [[String: Any]])?.first)
        XCTAssertEqual(plainYear["name"] as? String, "the plain year")
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        let urls: [String: URL] = try StartOfYearTests.layOut(
            try XCTUnwrap(plainYear["pages"] as? [[String: Any]]), in: made.course
        )
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: made.root)
        workspace.reloadCourses()
        let copies: Copies = Copies()
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            backUp: { (course: Course, folder: URL, occasion: BackupOccasion) in
                let copy: URL = try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: folder, for: occasion)
                copies.urls.append(copy)
                return copy
            }
        )
        model.load()
        guard case .ready = model.stage else {
            XCTFail("no plan: \(model.stage)")
            throw CancellationError()
        }
        return Stopped(
            root: made.root, course: made.course, workspace: workspace, model: model, copies: copies,
            urls: urls, planned: try XCTUnwrap(plainYear["expectDraft"] as? [String])
        )
    }

    /// Every regular file under `root`, by standardized path, with its bytes.
    static func everyFile(under root: URL) throws -> [String: Data] {
        var files: [String: Data] = [:]
        let enumerator: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: root, includingPropertiesForKeys: [.isRegularFileKey]
        )
        while let url = enumerator?.nextObject() as? URL {
            let values: URLResourceValues = try url.resourceValues(forKeys: [.isRegularFileKey])
            if values.isRegularFile == true {
                files[url.standardizedFileURL.path] = try Data(contentsOf: url)
            }
        }
        return files
    }
}
