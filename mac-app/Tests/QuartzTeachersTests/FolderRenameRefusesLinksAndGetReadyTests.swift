import XCTest
@testable import QuartzTeachers

/// While a Rename folder's claim holds a course, the Links checklist offer,
/// Get Ready's Go and Get Ready's Undo on that course are refused before
/// anything is offered, noted, backed up, written or put back, with
/// `CourseActivity.folderRenameIsUnderWay(course:)`; the rename is asked
/// before the deploy question at each place (#1065, the Mac half of #899's
/// ruling of 2026-12-06).
///
/// Every claim is taken in `CourseActivity` exactly as the rename sheet takes
/// it, on scratch courses the fixtures make and remove.
@MainActor
final class FolderRenameRefusesLinksAndGetReadyTests: XCTestCase {

    // MARK: - Stored properties

    private var previousTrail: ProblemReportStore = ActivityTrail.store
    private var trailFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Functions: set up

    override func setUp() async throws {
        CourseActivity.reset()
        StartOfYearUndoRegistry.shared.forgetAll()
        previousTrail = ActivityTrail.store
        trailFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("folder-rename-links-trail-\(UUID().uuidString)")
        ActivityTrail.store = ProblemReportStore(folderURL: trailFolder)
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        StartOfYearUndoRegistry.shared.forgetAll()
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: trailFolder)
    }

    // MARK: - Functions: Get Ready's Go

    /// RED on the tests-first commit, where Go asks only about a deploy.
    func testGoIsRefusedWhileAFolderIsRenamedAndTheTrailSaysWhy() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let folderPath: String = made.root.path
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: "ICS3U")
        let before: String = try String(contentsOf: made.day2, encoding: .utf8)

        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        model.load()
        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        await model.goAhead()
        guard case .problem(let sentence) = model.stage else {
            return XCTFail("not refused: \(model.stage)")
        }
        XCTAssertEqual(sentence, renameSentence, "a rename alone")
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before, "nothing written")
        XCTAssertEqual(FolderRenameRefusesLinksAndGetReadyTests.zips(under: made.root.appendingPathComponent("courses")), [],
                       "nothing backed up")
        XCTAssertNil(StartOfYearUndoRegistry.shared.entry(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1),
                     "no undo held")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("nothing was changed (folderRenameUnderWay)"), trail)

        // A rename and a deploy: the rename is asked first.
        let both: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        both.load()
        CourseActivity.beginPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        await both.goAhead()
        CourseActivity.endPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        CourseActivity.endFolderRename(claim)
        guard case .problem(let bothSentence) = both.stage else {
            return XCTFail("not refused: \(both.stage)")
        }
        XCTAssertEqual(bothSentence, renameSentence, "a rename and a deploy: the rename is asked first")
        let bothTrail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertFalse(bothTrail.contains("(deployUnderWay)"), bothTrail)
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), before, "nothing written")
    }

    // MARK: - Functions: Get Ready's Undo

    /// RED on the tests-first commit, where the undo is offered and carried
    /// out during a rename.
    func testUndoIsRefusedWhileAFolderIsRenamedAndStaysHeld() async throws {
        let made = try StartOfYearTests.aSmallYear()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let folderPath: String = made.root.path
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: "ICS3U")

        let go: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .getReady
        )
        go.load()
        await go.goAhead()
        guard case .done = go.stage else {
            return XCTFail("Go did not finish: \(go.stage)")
        }
        let afterGo: String = try String(contentsOf: made.day2, encoding: .utf8)

        let openedBefore: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .undo
        )
        openedBefore.load()
        guard case .undoReady = openedBefore.stage else {
            return XCTFail("no undo offered before the rename: \(openedBefore.stage)")
        }

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        let openedDuring: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .undo
        )
        openedDuring.load()
        guard case .problem(let openingSentence) = openedDuring.stage else {
            return XCTFail("the undo was offered during a rename: \(openedDuring.stage)")
        }
        XCTAssertEqual(openingSentence, renameSentence, "opening")

        await openedBefore.undo()
        guard case .problem(let pressSentence) = openedBefore.stage else {
            return XCTFail("the undo ran during a rename: \(openedBefore.stage)")
        }
        XCTAssertEqual(pressSentence, renameSentence, "Put Them Back")
        XCTAssertEqual(try String(contentsOf: made.day2, encoding: .utf8), afterGo, "nothing put back")
        XCTAssertNotNil(StartOfYearUndoRegistry.shared.entry(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1),
                        "the undo stays held")

        CourseActivity.endFolderRename(claim)
        let openedAfter: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root, mode: .undo
        )
        openedAfter.load()
        guard case .undoReady = openedAfter.stage else {
            return XCTFail("no undo offered after the rename: \(openedAfter.stage)")
        }
    }

    // MARK: - Functions: the Links checklist

    /// RED on the tests-first commit, where Publish asks only about a deploy.
    func testPublishingTheLinksChecklistIsRefusedWhileAFolderIsRenamed() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-a.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        defer { try? FileManager.default.removeItem(at: made.root) }
        let folderPath: String = made.root.path
        let renameSentence: String = CourseActivity.folderRenameIsUnderWay(course: made.course.displayCode)
        let urls: [String: URL] = try LinksChecklistTests.layOut(testCase, made: made)
        var textsBefore: [String: String] = [:]
        for (title, url) in urls {
            textsBefore[title] = try String(contentsOf: url, encoding: .utf8)
        }
        let offer: LinksChecklistOffer = try LinksChecklistTests.offer(
            from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])
        )
        var ticked: Set<String> = []
        for place in testCase["tick"] as? [String] ?? [] {
            ticked.insert(place)
        }

        let claim: CourseActivity.FolderRenameRecord = try XCTUnwrap(
            CourseActivity.beginFolderRename(folderPath: folderPath, courseCode: "ICS3U")
        )
        let alone: LinksChecklistPublisher.Result = await LinksChecklistPublisher.publish(
            offer: offer, ticked: ticked, course: made.course, sectionNumber: 1, workspaceURL: made.root,
            shownComingWith: []
        )
        XCTAssertEqual(alone, .refused(renameSentence), "a rename alone")

        CourseActivity.beginPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        let both: LinksChecklistPublisher.Result = await LinksChecklistPublisher.publish(
            offer: offer, ticked: ticked, course: made.course, sectionNumber: 1, workspaceURL: made.root,
            shownComingWith: []
        )
        CourseActivity.endPublish(folderPath: folderPath, courseCode: "ICS3U", sectionNumber: 1)
        CourseActivity.endFolderRename(claim)
        XCTAssertEqual(both, .refused(renameSentence), "a rename and a deploy: the rename is asked first")

        for (title, url) in urls {
            XCTAssertEqual(try String(contentsOf: url, encoding: .utf8), textsBefore[title], "\(title) changed")
        }
        XCTAssertNil(LinksChecklistAnswered.read(courseDirectory: made.course.directoryURL, section: 1),
                     "an answered file was written")
    }

    /// RED on the tests-first commit: the menu and the section window's own
    /// offers ask the rename first (source reading, as
    /// `StartOfYearRestoreOfferTests` does).
    func testTheLinksChecklistIsNotOfferedWhileAFolderIsRenamed() throws {
        let views: URL = TextFieldStyleScanTests.viewsURL()

        let sidebar: String = try String(contentsOf: views.appendingPathComponent("SidebarView.swift"), encoding: .utf8)
        let menuBody: String = try XCTUnwrap(
            FolderRenameRefusesLinksAndGetReadyTests.functionBody(in: sidebar, startingAt: "func openTheLinksChecklist("),
            "the sidebar no longer has openTheLinksChecklist"
        )
        try FolderRenameRefusesLinksAndGetReadyTests.assert(
            "courseIsRenamingAFolder(", comesBefore: "coursePublishIsRunning(", in: menuBody
        )

        let section: String = try String(
            contentsOf: views.appendingPathComponent("Section/SectionDetailView.swift"), encoding: .utf8
        )
        let waitingBody: String = try XCTUnwrap(
            FolderRenameRefusesLinksAndGetReadyTests.functionBody(in: section, startingAt: "func linksChecklistWaiting("),
            "the section window no longer has linksChecklistWaiting"
        )
        try FolderRenameRefusesLinksAndGetReadyTests.assert(
            "courseIsRenamingAFolder(", comesBefore: "coursePublishIsRunning(", in: waitingBody
        )

        let presentBody: String = try XCTUnwrap(
            FolderRenameRefusesLinksAndGetReadyTests.functionBody(in: section, startingAt: "func presentLinksChecklist("),
            "the section window no longer has presentLinksChecklist"
        )
        try FolderRenameRefusesLinksAndGetReadyTests.assert(
            "courseIsRenamingAFolder(", comesBefore: "linksChecklistBuildsHandled.insert(", in: presentBody
        )
        try FolderRenameRefusesLinksAndGetReadyTests.assert(
            "courseIsRenamingAFolder(", comesBefore: "ActivityTrail.note(", in: presentBody
        )
    }

    // MARK: - Functions: the contract

    /// RED on the tests-first commit: the contract still says the Mac owes
    /// the reason, and the undo note does not name Get Ready's Undo.
    func testTheTrailReasonIsTheContracts() throws {
        let trail: [String: Any] = try StartOfYearTests.rules("activityTrail")
        let rows: [[String: Any]] = try XCTUnwrap(trail["mustRecord"] as? [[String: Any]])
        var carries: String? = nil
        for row in rows {
            if row["event"] as? String == "start of the year not done" {
                carries = row["carries"] as? String
            }
        }
        let found: String = try XCTUnwrap(carries, "no start of the year not done row")
        XCTAssertTrue(found.contains("folderRenameUnderWay"), found)
        XCTAssertFalse(found.contains("the Mac owes it"), found)

        let undo: [String: Any] = try StartOfYearTests.rules("undo")
        let wording: [String: Any] = try XCTUnwrap(undo["wording"] as? [String: Any])
        let note: String = try XCTUnwrap(wording["note"] as? String)
        XCTAssertTrue(note.contains("Get Ready's Undo"), note)
    }

    // MARK: - Functions: helpers

    /// Every zip under a folder, by path.
    static func zips(under folder: URL) -> [String] {
        var found: [String] = []
        guard let walk = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let path = walk.nextObject() as? String {
            if path.hasSuffix(".zip") {
                found.append(path)
            }
        }
        return found.sorted()
    }

    /// The text of a function from its declaration up to the next function
    /// declared at the same depth, or nil when it is not there.
    static func functionBody(in source: String, startingAt marker: String) -> String? {
        guard let start = source.range(of: marker) else {
            return nil
        }
        let rest: Substring = source[start.upperBound...]
        if let next = rest.range(of: "\n    func ") {
            return String(rest[..<next.lowerBound])
        }
        return String(rest)
    }

    static func assert(_ first: String, comesBefore second: String, in body: String) throws {
        let firstAt: Range<String.Index> = try XCTUnwrap(body.range(of: first), "\(first) is not asked: \(body)")
        let secondAt: Range<String.Index> = try XCTUnwrap(body.range(of: second), "\(second) is not there: \(body)")
        XCTAssertLessThan(firstAt.lowerBound, secondAt.lowerBound, "\(first) is asked after \(second): \(body)")
    }
}
