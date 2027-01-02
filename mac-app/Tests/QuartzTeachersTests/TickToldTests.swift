import AppKit
import ApplicationServices
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// What a screen reader user is given for the ticks of the Problems tab
/// (#778) and of Publish Pages… and Hide Pages… (#900), with no screen
/// reader running (#1217): each box's name, its value, and that the system
/// WAS TOLD when the tick changed (`ToldWatcher`). These are Plantoir's own
/// views in a window off every display.
@MainActor
final class TickToldTests: XCTestCase {

    // MARK: - Stored properties

    var roots: [URL] = []
    var host: TableHost? = nil
    var watchers: [ToldWatcher] = []

    static let unitBox: String = "sectionVerbGroup-unit 1"
    static let dayTwo: String = "section1/All Classes/Unit 1, Day 2"

    // MARK: - Set up

    override func setUp() async throws {
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        for watcher in watchers {
            watcher.stop()
        }
        watchers = []
        host?.close()
        host = nil
        SectionProblems.shared.reset()
        SectionProblems.shared.acknowledgementFolder = ProblemsAcknowledgements.folder()
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - The Problems tab (#778)

    /// Each row's box is named for its row: the kind and the page, and where
    /// another row has both the same, the whole place and what is wrong, as
    /// Windows' boxes are (`RowsWithTheSameShortNameAreToldApart`).
    func testEachProblemsBoxIsNamedForItsRow() throws {
        try showProblems()
        let expected: [String: [String]] = [
            "problemTick-a": ["Include: GeoGebra sketch, Unit 1/Circles, sketch 1, Did not open on the website"],
            "problemTick-b": ["Include: GeoGebra sketch, Unit 1/Circles, sketch 2, Did not open on the website"],
            "problemTick-c": ["Include: Self-check question, Unit 1/Quiz"],
            // Two kinds with one label, on one page.
            "problemTick-d": ["Include: Self-check question, Unit 2/Quiz, line 3, No right answer marked, line 3"],
            "problemTick-e": ["Include: Self-check question, Unit 2/Quiz, line 9, Reads differently, line 9"],
            // On no page, and called the same: what went wrong names the file.
            "problemTick-f": ["Include: File too large, Whole section, Too large for Cloudflare Pages, “one.mp4” is too large."],
            "problemTick-g": ["Include: File too large, Whole section, Too large for Cloudflare Pages, “two.mp4” is too large."],
            "problemTick-h": ["Include: Video, Unit 1/Lesson, video 1, Did not load on the website"],
            "problemTick-i": ["Include: Video, Unit 1/Lesson, video 2, Did not load on the website"],
        ]
        let window: NSWindow = try XCTUnwrap(host?.window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        for (identifier, names) in expected {
            let box: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: identifier))
            XCTAssertEqual(box.role, "AXCheckBox")
            XCTAssertEqual(box.names, names, identifier)
        }
    }

    /// A refusal by the system stops the test: it is never read as "nobody
    /// was told". Here the element is another program's.
    func testARefusedWatcherThrows() {
        XCTAssertThrowsError(try ToldWatcher(AXUIElementCreateApplication(1)))
    }

    /// A row's cells are given in the order the columns stand: the box, the
    /// kind, the page, the problem, and when it was first found.
    func testAProblemsRowIsGivenInOrder() throws {
        try showProblems()
        let box: ToldWatcher = try watch("problemTick-c")
        let found: Date = try XCTUnwrap(try TickToldTests.record().rows.first?.firstSeen)
        XCTAssertEqual(try ToldWatcher.contents(ofTheRowOf: box.element), [
            "AXCheckBox", "Self-check question", "Unit 1/Quiz", "No right answer marked, line 2",
            ProblemsTableView.dateText(found),
        ])
    }

    /// Space on the chosen row ticks and unticks it (ruling 365.4), as in
    /// Publish Pages… and on a PC: told each time, through the row's own box.
    func testSpaceOnAProblemsRowIsTold() throws {
        try showProblems()
        let table: NSTableView = try XCTUnwrap(host?.tables().first)
        for row in [1, 0] {
            host?.select(row: row, in: table)
            let box: ToldWatcher = try watch(theBoxInTheRow: row)
            XCTAssertEqual(box.value, "1")
            XCTAssertTrue(box.isTold { host?.pressSpace() }, "Space on row \(row) unticked nothing, or told nobody")
            XCTAssertEqual(box.value, "0")
            XCTAssertTrue(box.isTold { host?.pressSpace() }, "Space on row \(row) ticked nothing, or told nobody")
            XCTAssertEqual(box.value, "1")
        }
    }

    /// Space held down ticks once: the key's repeats change nothing.
    func testSpaceHeldDownTicksOnce() throws {
        try showProblems()
        let table: NSTableView = try XCTUnwrap(host?.tables().first)
        host?.select(row: 0, in: table)
        let box: ToldWatcher = try watch(theBoxInTheRow: 0)
        XCTAssertEqual(box.value, "1")
        // Three repeats: were each of them a tick, the box would be as it was.
        XCTAssertTrue(box.isTold { host?.hold(keyCode: 49, characters: " ", repeats: 3) })
        XCTAssertEqual(box.value, "0", "a repeat of the key changed the tick")
    }

    /// With the keyboard on the row's box, Space is the box's own: it ticks
    /// or unticks once, and the list does not take it back again.
    func testSpaceOnTheBoxItselfTicksOnce() throws {
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        try showProblems()
        let table: NSTableView = try XCTUnwrap(host?.tables().first)
        host?.select(row: 0, in: table)
        host?.press(keyCode: 48, characters: "\t")
        let focused: NSView = try XCTUnwrap(host?.window.firstResponder as? NSView)
        XCTAssertTrue(focused !== table && focused.isDescendant(of: table), "the box has the keyboard")
        let box: ToldWatcher = try watch(theBoxInTheRow: 0)
        XCTAssertTrue(box.isTold { host?.pressSpace() })
        XCTAssertEqual(box.value, "0")
    }

    /// A problem's box unticked and ticked again: told each time, and the
    /// value read afterwards is the new one.
    func testTickingAProblemIsTold() throws {
        try showProblems()
        let box: ToldWatcher = try watch("problemTick-a")
        XCTAssertEqual(box.value, "1", "a problem does not start ticked")
        XCTAssertTrue(box.isTold { press(box) }, "nobody was told the problem was unticked")
        XCTAssertEqual(box.value, "0")
        XCTAssertTrue(box.isTold { press(box) }, "nobody was told the problem was ticked")
        XCTAssertEqual(box.value, "1")
    }

    /// The watcher itself: a box nothing touches tells nobody, so "told" in
    /// the other tests means the change was. Says too whether this program
    /// had Accessibility permission. The watcher does not need it: the tests
    /// pass on a Mac where this program has none (2027-01-01).
    func testAnUntouchedBoxTellsNobody() throws {
        print("TickToldTests: Accessibility permission \(AXIsProcessTrusted()), VoiceOver running \(NSWorkspace.shared.isVoiceOverEnabled)")
        try showProblems()
        let untouched: ToldWatcher = try watch("problemTick-b")
        let pressed: ToldWatcher = try watch("problemTick-a")
        XCTAssertFalse(untouched.isTold { press(pressed) }, "a box nobody touched says it changed")
        XCTAssertEqual(untouched.value, "1")
        XCTAssertEqual(pressed.count.current(), 1, "the box that was pressed told nobody")
    }

    // MARK: - Publish Pages… and Hide Pages… (#900)

    /// A unit's box by its own press and by Space on its row, folded and
    /// unfolded: told each time, off and on.
    func testTickingAUnitIsTold() throws {
        for publishing in [true, false] {
            let model: SectionVerbSheetModel = try showPages(publishing: publishing)
            let table: NSTableView = try XCTUnwrap(host?.tables().first)
            let unit: ToldWatcher = try watch(TickToldTests.unitBox)
            for unfolded in [false, true] {
                let when: String = "publishing \(publishing), unfolded \(unfolded)"
                model.openGroups = unfolded ? [.group("unit 1")] : []
                host?.pump()
                XCTAssertEqual(table.numberOfRows, unfolded ? 5 : 2, when)
                XCTAssertEqual(unit.value, "0", when)
                XCTAssertTrue(unit.isTold { press(unit) }, "nobody was told the unit was ticked, \(when)")
                XCTAssertEqual(unit.value, "1", when)
                XCTAssertTrue(unit.isTold { press(unit) }, "nobody was told the unit was unticked, \(when)")
                XCTAssertEqual(unit.value, "0", when)
                host?.select(row: 0, in: table)
                XCTAssertTrue(unit.isTold { host?.pressSpace() }, "Space on the row ticked the unit and told nobody, \(when)")
                XCTAssertEqual(unit.value, "1", when)
                XCTAssertTrue(unit.isTold { host?.pressSpace() }, "Space on the row unticked the unit and told nobody, \(when)")
                XCTAssertEqual(unit.value, "0", when)
            }
            host?.close()
        }
    }

    /// A page's own box, by its press and by Space on its row: told.
    func testTickingAPageIsTold() throws {
        for publishing in [true, false] {
            let model: SectionVerbSheetModel = try showPages(publishing: publishing)
            model.openGroups = [.group("unit 1")]
            host?.pump()
            let table: NSTableView = try XCTUnwrap(host?.tables().first)
            let page: ToldWatcher = try watch("sectionVerbRow-" + TickToldTests.dayTwo)
            XCTAssertEqual(page.value, "0")
            XCTAssertTrue(page.isTold { press(page) }, "nobody was told the page was ticked, publishing \(publishing)")
            XCTAssertEqual(page.value, "1")
            host?.select(row: 2, in: table)
            XCTAssertTrue(page.isTold { host?.pressSpace() }, "Space on the row unticked the page and told nobody, publishing \(publishing)")
            XCTAssertEqual(page.value, "0")
            host?.close()
        }
    }

    /// One page ticked makes its unit part-ticked, which nobody pressed: the
    /// unit's box is told, and its value is 2, mixed.
    func testAUnitTickedInPartIsTold() throws {
        for publishing in [true, false] {
            let model: SectionVerbSheetModel = try showPages(publishing: publishing)
            model.openGroups = [.group("unit 1")]
            host?.pump()
            let unit: ToldWatcher = try watch(TickToldTests.unitBox)
            let page: ToldWatcher = try watch("sectionVerbRow-" + TickToldTests.dayTwo)
            XCTAssertTrue(unit.isTold { press(page) }, "nobody was told the unit is ticked in part, publishing \(publishing)")
            XCTAssertEqual(unit.value, "2", "a unit ticked in part is not mixed")
            host?.close()
        }
    }

    /// Each box is named for its page, unit or folder, once; and a unit's ROW
    /// holds the count beside the box (ruling 350.6), which is told when it
    /// changes. Whether VoiceOver speaks it on arriving is not shown here.
    func testTheRowsNamesAndTheUnitsCount() throws {
        for publishing in [true, false] {
            let model: SectionVerbSheetModel = try showPages(publishing: publishing)
            model.openGroups = [.group("unit 1")]
            host?.pump()
            let window: NSWindow = try XCTUnwrap(host?.window)
            let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
            XCTAssertEqual(tree.element(identifiedAs: TickToldTests.unitBox)?.names, ["Unit 1"])
            XCTAssertEqual(tree.element(identifiedAs: "sectionVerbGroup-folder Concepts")?.names, ["Concepts"])
            XCTAssertEqual(tree.element(identifiedAs: "sectionVerbRow-" + TickToldTests.dayTwo)?.names, ["Unit 1, Day 2"])

            let unit: ToldWatcher = try watch(TickToldTests.unitBox)
            let page: ToldWatcher = try watch("sectionVerbRow-" + TickToldTests.dayTwo)
            let texts: [AXUIElement] = try ToldWatcher.texts(inTheRowOf: unit.element)
            XCTAssertEqual(ToldWatcher.words(of: texts), ["0 of 3 ticked"], "the unit's row does not hold its count")
            XCTAssertEqual(tree.element(identifiedAs: TickToldTests.unitBox)?.role, "AXCheckBox")
            XCTAssertEqual(tree.element(identifiedAs: "sectionVerbRow-" + TickToldTests.dayTwo)?.role, "AXCheckBox")
            let count: ToldWatcher = try watch(XCTUnwrap(texts.first))
            XCTAssertTrue(count.isTold { press(page) }, "nobody was told the count changed, publishing \(publishing)")
            XCTAssertEqual(count.value, "1 of 3 ticked")
            host?.close()
        }
    }

    // MARK: - Helpers

    /// The Problems tab of a section whose last build met three problems.
    func showProblems() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        let answers: URL = made.root.appendingPathComponent("answers", isDirectory: true)
        SectionProblems.shared.acknowledgementFolder = answers
        let record: SectionProblemsRecord = try TickToldTests.record()
        let view: some View = ProblemsTableView(
            course: made.course, sectionNumber: 1, folder: made.root, record: record, others: [],
            repair: { (_: SiteHealthFinding) in }
        ).environment(WorkspaceModel(defaults: TestDefaults.make()))
        show(view, size: NSSize(width: 1100, height: 700))
    }

    /// Two rows of one kind on one page with one short name, and one alone.
    static func record() throws -> SectionProblemsRecord {
        let rows: [[String: Any]] = [
            ["id": "a", "kind": "sketchNotOpenOnTheWebsite", "page": "Unit 1/Circles", "name": "Did not open on the website",
             "place": "Unit 1/Circles, sketch 1", "whatWentWrong": "Wrong a.", "whatToDo": "Do a.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "b", "kind": "sketchNotOpenOnTheWebsite", "page": "Unit 1/Circles", "name": "Did not open on the website",
             "place": "Unit 1/Circles, sketch 2", "whatWentWrong": "Wrong b.", "whatToDo": "Do b.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "c", "kind": "quizzesNotReady", "page": "Unit 1/Quiz", "name": "No right answer marked, line 2",
             "place": "Unit 1/Quiz, line 2", "whatWentWrong": "Wrong c.", "whatToDo": "Do c.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "d", "kind": "quizzesNotReady", "page": "Unit 2/Quiz", "name": "No right answer marked, line 3",
             "place": "Unit 2/Quiz, line 3", "whatWentWrong": "Wrong d.", "whatToDo": "Do d.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "e", "kind": "quizzesReadDifferently", "page": "Unit 2/Quiz", "name": "Reads differently, line 9",
             "place": "Unit 2/Quiz, line 9", "whatWentWrong": "Wrong e.", "whatToDo": "Do e.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "f", "kind": "filesTooLargeForCloudflare", "page": "", "name": "Too large for Cloudflare Pages",
             "place": "Whole section", "whatWentWrong": "“one.mp4” is too large.", "whatToDo": "Do f.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "g", "kind": "filesTooLargeForCloudflare", "page": "", "name": "Too large for Cloudflare Pages",
             "place": "Whole section", "whatWentWrong": "“two.mp4” is too large.", "whatToDo": "Do g.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "h", "kind": "videoNotLoadedOnTheWebsite", "page": "Unit 1/Lesson", "name": "Did not load on the website",
             "place": "Unit 1/Lesson, video 1", "whatWentWrong": "A YouTube video did not load.", "whatToDo": "Do h.", "firstSeen": "2026-11-01T13:00:00Z"],
            ["id": "i", "kind": "videoNotLoadedOnTheWebsite", "page": "Unit 1/Lesson", "name": "Did not load on the website",
             "place": "Unit 1/Lesson, video 2", "whatWentWrong": "A YouTube video did not load.", "whatToDo": "Do i.", "firstSeen": "2026-11-01T13:00:00Z"],
        ]
        let written: [String: Any] = [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
            "occasion": "preview", "rows": rows,
        ]
        return try XCTUnwrap(SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written)))
    }

    /// Publish Pages… or Hide Pages… with Unit 1's three classes and two
    /// other pages, every group folded and nothing ticked.
    func showPages(publishing: Bool) throws -> SectionVerbSheetModel {
        let made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        let model: SectionVerbSheetModel = TickToldTests.pagesModel(course: made.course, publishing: publishing)
        let sheet: SectionVerbSheet = SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
        show(sheet, size: PageTablesSheetTests.fittingSize(of: sheet))
        return model
    }

    static func pagesModel(course: Course, publishing: Bool) -> SectionVerbSheetModel {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: publishing ? .publishPages : .hidePages, course: course, sectionNumber: 1,
            title: publishing ? "Publish" : "Hide", item: publishing ? .publishPages : .hidePages
        )
        model.pageRows = PageTickTreeTests.unitModel(course: course, classes: 3, pages: 2).pageRows
        return model
    }

    /// The box in the Problems list's row at `row`, as the list is sorted now.
    func watch(theBoxInTheRow row: Int) throws -> ToldWatcher {
        let window: NSWindow = try XCTUnwrap(host?.window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        var identifiers: [String] = []
        for element in tree.elements where element.identifier.hasPrefix("problemTick-") {
            identifiers.append(element.identifier)
        }
        return try watch(identifiers[row])
    }

    func show(_ view: some View, size: NSSize) {
        let made: TableHost = TableHost(view, size: size)
        made.window.title = "TickToldTests-\(UUID().uuidString)"
        host = made
    }

    func watch(_ identifier: String) throws -> ToldWatcher {
        let window: NSWindow = try XCTUnwrap(host?.window)
        return try watch(ToldWatcher.element(identifiedAs: identifier, in: window))
    }

    func watch(_ element: AXUIElement) throws -> ToldWatcher {
        let watcher: ToldWatcher = try ToldWatcher(element)
        watchers.append(watcher)
        return watcher
    }

    /// The press an assistive app makes.
    func press(_ watcher: ToldWatcher) {
        XCTAssertEqual(AXUIElementPerformAction(watcher.element, kAXPressAction as CFString), .success)
    }
}
