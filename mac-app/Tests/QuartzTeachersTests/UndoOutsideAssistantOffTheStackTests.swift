import XCTest
@testable import QuartzTeachers

/// An outside assistant's change (Claude, Codex or Copilot, through
/// `--mcp-stdio`) is not a step on the working folder's Undo list (#899 M7,
/// Round 27 numbers 3 and 5): it is written through the same door, staged
/// and swapped in whole, and appends nothing to the list; its own
/// `undo_last_change` takes it back as released, from the conversation's
/// history; and Edit ▸ Undo of a teacher's earlier step whose file it
/// changed is the ordinary "changed since".
@MainActor
final class UndoOutsideAssistantOffTheStackTests: XCTestCase {

    // MARK: - Stored properties

    var roots: [URL] = []

    var previousTrail: ProblemReportStore = ActivityTrail.store

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        UndoKillPoints.fileInUseAtSwap = nil
        ActivityTrail.store = previousTrail
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - Helpers

    /// A working folder with two unpublished classes, an outside
    /// assistant's runner over it, and the folder's list in a folder of its
    /// own.
    func makeFolder() throws -> (made: AssistFixture.Made, list: URL) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        roots.append(made.root)
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "One.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "false", date: "2026-09-10", body: "Two.", in: made.course)
        try DuplicateAsNextClassTests.rememberTimetable(
            ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16"], in: made.course
        )
        let list: URL = made.root.appendingPathComponent("list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = list
        return (made: made, list: list)
    }

    /// The teacher's own runner over the same working folder (the
    /// assistant window): a change from it is a step.
    func teacherRunner(over root: URL) -> AssistToolRunner {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.chooseWorkspace(at: root)
        return AssistToolRunner(
            workspace: workspace,
            siteWork: StubSiteWork(),
            today: { return CalendarDay(year: 2026, month: 9, day: 8)! },
            launchControl: SilentLaunchControl(),
            surface: .local
        )
    }

    /// Every file in the list's folder, by its path inside it, with its
    /// bytes: the list exactly as it is.
    func listAsItIs(_ list: URL) -> [String: Data] {
        var files: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(at: list, includingPropertiesForKeys: nil) else {
            return files
        }
        for case let url as URL in walker {
            var isFolder: ObjCBool = false
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue {
                let inside: String = String(url.standardizedFileURL.path.dropFirst(list.standardizedFileURL.path.count))
                files[inside] = (try? Data(contentsOf: url)) ?? Data()
            }
        }
        return files
    }

    func pageText(_ title: String, in course: Course) throws -> String {
        return try String(contentsOf: AssistFixture.pageURL(of: title, in: course), encoding: .utf8)
    }

    /// How Edit ▸ Undo judges the newest step on the list now.
    func judgedUndo(_ list: URL, root: URL) throws -> (seq: Int, judged: UndoMenuReading.Judged) {
        let journal: UndoJournal = UndoJournal(folderURL: list)
        let fold: UndoFold = try journal.read()
        let seq: Int = fold.highestSeq
        let record: UndoStepRecord = try XCTUnwrap(fold.records[seq])
        let judged: UndoMenuReading.Judged = UndoMenuReading.judge(
            record.step, direction: .backward, journal: journal,
            resolveRoot: { (_: UndoWorkingFolder) -> URL? in return root },
            places: UndoAppPreferences(store: TestDefaults.makeStore())
        )
        return (seq: seq, judged: judged)
    }

    // MARK: - Tests

    /// Row 1. An outside Publish Pages publishes the page and leaves the
    /// list exactly as it was: a teacher's step on it stays the newest, and
    /// not one byte is added. MUST FAIL with the outside change appending a
    /// step.
    func testAnOutsidePublishLeavesTheListAsItWas() async throws {
        let folder: (made: AssistFixture.Made, list: URL) = try makeFolder()
        let teacher: AssistToolRunner = teacherRunner(over: folder.made.root)
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 1"]], on: teacher)
        let listBefore: [String: Data] = listAsItIs(folder.list)
        XCTAssertFalse(listBefore.isEmpty, "the teacher's step was not recorded")

        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: folder.made.runner
        )

        XCTAssertTrue(outcome.detail.contains("Done:"), outcome.detail)
        XCTAssertTrue(try pageText("Unit 1, Day 2", in: folder.made.course).contains("publish: true"))
        XCTAssertEqual(listAsItIs(folder.list), listBefore, "the outside change wrote to the Undo list")
        XCTAssertEqual(try UndoJournal(folderURL: folder.list).read().highestSeq, 1)
    }

    /// An outside change in a folder with no list yet makes none.
    func testAnOutsideChangeMakesNoList() async throws {
        let folder: (made: AssistFixture.Made, list: URL) = try makeFolder()
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 1"]], on: folder.made.runner)
        XCTAssertTrue(try pageText("Unit 1, Day 1", in: folder.made.course).contains("publish: true"))
        XCTAssertEqual(listAsItIs(folder.list), [:])
    }

    /// Row 2. Its `undo_last_change` takes it back as released, from the
    /// conversation's own history, and the list is still as it was. MUST
    /// FAIL with the history record dropped.
    func testItsOwnUndoTakesItBack() async throws {
        let folder: (made: AssistFixture.Made, list: URL) = try makeFolder()
        let textBefore: String = try pageText("Unit 1, Day 1", in: folder.made.course)
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 1"]], on: folder.made.runner)
        XCTAssertNotNil(folder.made.runner.lastChange, "the conversation's history holds nothing to take back")

        let undone: AssistToolOutcome = await AssistFixture.run("undo_last_change", with: [:], on: folder.made.runner)

        XCTAssertEqual(try pageText("Unit 1, Day 1", in: folder.made.course), textBefore, undone.detail)
        XCTAssertNil(folder.made.runner.lastChange)
        XCTAssertEqual(listAsItIs(folder.list), [:])
    }

    /// Row 3. After an outside change to a page, Edit ▸ Undo of the
    /// teacher's earlier step that made that page is greyed as changed
    /// since; after an outside change to another page it is still offered.
    /// MUST FAIL with the content check skipped.
    func testEditUndoOfAPageTheOutsideAssistantChangedIsChangedSince() async throws {
        let folder: (made: AssistFixture.Made, list: URL) = try makeFolder()
        let teacher: AssistToolRunner = teacherRunner(over: folder.made.root)
        let classes: URL = ClassPages.folderURL(forSection: 1, in: folder.made.course)
        _ = await AssistFixture.run("add_next_class", with: [:], on: teacher)
        var madeTitle: String? = nil
        for name in try FileManager.default.contentsOfDirectory(atPath: classes.path) where name.hasSuffix(".md") {
            let title: String = String(name.dropLast(3))
            if title != "Unit 1, Day 1" && title != "Unit 1, Day 2" {
                madeTitle = title
            }
        }
        let made: String = try XCTUnwrap(madeTitle, "the teacher's Add Next Class made no page")
        XCTAssertEqual(try judgedUndo(folder.list, root: folder.made.root).judged, .goesAhead)

        // Another page: the teacher's step is still offered.
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: folder.made.runner)
        XCTAssertTrue(try pageText("Unit 1, Day 2", in: folder.made.course).contains("publish: true"))
        let offered: (seq: Int, judged: UndoMenuReading.Judged) = try judgedUndo(folder.list, root: folder.made.root)
        XCTAssertEqual(offered.seq, 1)
        XCTAssertEqual(offered.judged, .goesAhead)

        // The page the step made: changed since.
        _ = await AssistFixture.run("publish_pages", with: ["pages": [made]], on: folder.made.runner)
        XCTAssertTrue(try pageText(made, in: folder.made.course).contains("publish: true"))
        let greyed: (seq: Int, judged: UndoMenuReading.Judged) = try judgedUndo(folder.list, root: folder.made.root)
        XCTAssertEqual(greyed.seq, 1)
        XCTAssertEqual(greyed.judged, .changedSince)
    }

    /// Row 4. A half-written outside change never lands: with the second
    /// page in use at the swap, neither page changes, and the list is still
    /// as it was. MUST FAIL with the pages written one by one.
    func testAHalfWrittenOutsideChangeNeverLands() async throws {
        let folder: (made: AssistFixture.Made, list: URL) = try makeFolder()
        let before: [String] = [
            try pageText("Unit 1, Day 1", in: folder.made.course),
            try pageText("Unit 1, Day 2", in: folder.made.course),
        ]
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in return index == 1 }
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], on: folder.made.runner
        )
        UndoKillPoints.fileInUseAtSwap = nil

        XCTAssertTrue(outcome.detail.hasPrefix("Unit 1 was not published. Nothing was changed. Could not be saved: Unit 1, Day "), outcome.detail)
        let after: [String] = [
            try pageText("Unit 1, Day 1", in: folder.made.course),
            try pageText("Unit 1, Day 2", in: folder.made.course),
        ]
        XCTAssertEqual(after, before, "part of the outside change landed")
        XCTAssertEqual(listAsItIs(folder.list), [:])
        XCTAssertNil(folder.made.runner.lastChange)
    }
}
