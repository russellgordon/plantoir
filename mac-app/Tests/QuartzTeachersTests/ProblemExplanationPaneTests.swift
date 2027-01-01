import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The Problems tab's list and the explanation under it (#1235, ruling 306),
/// in a window off every display: which row is chosen, what the explanation
/// then reads out, and that Edit ▸ Copy has somewhere to go.
@MainActor
final class ProblemExplanationPaneTests: XCTestCase {

    // MARK: - Stored properties

    var host: TableHost? = nil

    // MARK: - Set up

    override func setUp() async throws {
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        host?.close()
        host = nil
        SectionProblems.shared.reset()
        SectionProblems.shared.acknowledgementFolder = ProblemsAcknowledgements.folder()
    }

    // MARK: - Tests

    /// The first row is chosen when the tab opens, the arrow keys choose
    /// another, and the explanation is read as one: the bold sentence, the
    /// place, each paragraph, then Last found, which is no longer a column.
    func testTheExplanationFollowsTheChosenRow() throws {
        let table: NSTableView = try showTheTab()
        var columns: [String] = []
        for column in table.tableColumns {
            columns.append(column.title)
        }
        XCTAssertEqual(columns, ["Include", "Kind", "Page", "Problem", "First found"])
        XCTAssertEqual(table.selectedRow, 0, "the first row is chosen as the tab opens")
        try assertTheExplanationReads(["Wrong a.", "Unit 1/Day 1, line 1", "Cause a", "Do a.", "Last found "])

        XCTAssertTrue(try XCTUnwrap(host).window.makeFirstResponder(table))
        host?.press(keyCode: 125, characters: "\u{F701}")
        XCTAssertEqual(table.selectedRow, 1)
        try assertTheExplanationReads(["Wrong b.", "Unit 1/Day 2, line 2", "Do b.", "Last found "])
    }

    /// A click below the last row takes the choice away in any Mac table;
    /// here the row stays chosen, so the explanation is never empty.
    func testAClickBelowTheRowsLeavesTheRowChosen() throws {
        let table: NSTableView = try showTheTab()
        host?.select(row: 1, in: table)
        table.deselectAll(nil)
        host?.pump()
        XCTAssertEqual(table.selectedRow, 1)
        try assertTheExplanationReads(["Wrong b."])
    }

    /// Edit ▸ Copy goes up from what has the keyboard until something takes
    /// it: with the list focused, something does. Nothing is copied here.
    func testCopyIsAnsweredWhileTheListHasTheKeyboard() throws {
        let table: NSTableView = try showTheTab()
        host?.select(row: 0, in: table)
        XCTAssertTrue(copyIsAnswered(from: table))
    }

    /// The Tab key goes from the list on to the explanation, and Edit ▸ Copy
    /// is answered there too.
    func testTheTabKeyGoesOnToTheExplanation() throws {
        let table: NSTableView = try showTheTab()
        host?.select(row: 0, in: table)
        let window: NSWindow = try XCTUnwrap(host?.window)
        // With "Keyboard navigation" off in System Settings, Tab stops at
        // text boxes and lists only, in every app.
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        let split: NSSplitView = try XCTUnwrap(splitView(holding: table))
        let pane: NSRect = split.convert(split.arrangedSubviews[1].frame, to: nil)
        for _ in 1...8 {
            host?.press(keyCode: 48, characters: "\t")
            guard let first = window.firstResponder as? NSView else {
                continue
            }
            if first.convert(first.bounds, to: nil) == pane {
                XCTAssertTrue(copyIsAnswered(from: first))
                return
            }
        }
        XCTFail("the Tab key never reached the explanation")
    }

    /// Every column is in sight in a window of ordinary width.
    func testTheListFitsAcrossTheTab() throws {
        let table: NSTableView = try showTheTab()
        var widths: [CGFloat] = []
        for column in table.tableColumns {
            widths.append(column.width)
        }
        XCTAssertLessThanOrEqual(table.frame.width, 900, "\(widths)")
        host?.close()
        let wide: NSTableView = try showTheTab(width: 1300)
        widths = []
        for column in wide.tableColumns {
            widths.append(column.width)
        }
        print("WIDE \(wide.frame.width) \(widths)")
    }

    /// Both panes are really shown, the list above, each with room.
    func testTheListStandsAboveTheExplanation() throws {
        let table: NSTableView = try showTheTab()
        let split: NSSplitView = try XCTUnwrap(splitView(holding: table))
        XCTAssertFalse(split.isVertical, "one above the other")
        XCTAssertEqual(split.arrangedSubviews.count, 2)
        let list: NSRect = split.arrangedSubviews[0].frame
        let explanation: NSRect = split.arrangedSubviews[1].frame
        XCTAssertGreaterThanOrEqual(list.height, 130)
        XCTAssertGreaterThanOrEqual(explanation.height, 180)
        XCTAssertGreaterThan(list.height, explanation.height)

        // An ordinary problem is whole there without scrolling.
        let window: NSWindow = try XCTUnwrap(host?.window)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        let text: AccessibilityTree.Element = try XCTUnwrap(
            AccessibilityTree(ofWindowTitled: window.title).element(identifiedAs: "problemExplanation")
        )
        XCTAssertLessThanOrEqual(text.frame.height, explanation.height, "the words are \(text.frame.height) high")
        XCTAssertGreaterThan(text.frame.height, 100)
    }

    // MARK: - Helpers

    func showTheTab(width: CGFloat = 900) throws -> NSTableView {
        let made = try AssistFixture.makeRunner(surface: .menu)
        SectionProblems.shared.acknowledgementFolder = made.root.appendingPathComponent("answers", isDirectory: true)
        let rows: [[String: Any]] = [
            ["id": "a", "kind": "circuitsNotReady", "page": "Unit 1/Day 1", "name": "File not found, line 1",
             "place": "Unit 1/Day 1, line 1", "whatWentWrong": "Wrong a.", "likelyCause": "Cause a: it isn’t beside the page, in the course folder or in Media. It may have been renamed or moved.", "whatToDo": "Do a.",
             "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"],
            ["id": "b", "kind": "quizzesNotReady", "page": "Unit 1/Day 2", "name": "No right answer marked, line 2",
             "place": "Unit 1/Day 2, line 2", "whatWentWrong": "Wrong b.", "whatToDo": "Do b.",
             "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"],
        ]
        let written: [String: Any] = [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
            "occasion": "preview", "rows": rows,
        ]
        let record: SectionProblemsRecord = try XCTUnwrap(
            SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written))
        )
        let view: some View = ProblemsTableView(
            course: made.course, sectionNumber: 1, folder: made.root, record: record, others: [],
            repair: { (_: SiteHealthFinding) in }
        ).environment(WorkspaceModel(defaults: TestDefaults.make()))
        let shown: TableHost = TableHost(view, size: NSSize(width: width, height: 560))
        shown.window.title = "ProblemExplanationPaneTests-\(UUID().uuidString)"
        shown.pump()
        host = shown
        return try XCTUnwrap(shown.tables().first)
    }

    /// The one element that is the explanation says `pieces`, in that order.
    func assertTheExplanationReads(_ pieces: [String], line: UInt = #line) throws {
        let window: NSWindow = try XCTUnwrap(host?.window)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        let element: AccessibilityTree.Element = try XCTUnwrap(
            tree.element(identifiedAs: "problemExplanation"), tree.described(), line: line
        )
        let said: String = element.label.isEmpty ? element.value : element.label
        var rest: Substring = Substring(said)
        for piece in pieces {
            guard let found = rest.range(of: piece) else {
                XCTFail("\(piece) is not read, in order, in: \(said)", line: line)
                return
            }
            rest = rest[found.upperBound...]
        }
    }

    func copyIsAnswered(from first: NSResponder) -> Bool {
        var responder: NSResponder? = first
        while let asked = responder {
            if asked.responds(to: #selector(NSText.copy(_:))) {
                let item: NSMenuItem = NSMenuItem(title: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "")
                if let validator = asked as? any NSMenuItemValidation {
                    return validator.validateMenuItem(item)
                }
                if let validator = asked as? any NSUserInterfaceValidations {
                    return validator.validateUserInterfaceItem(item)
                }
                return true
            }
            responder = asked.nextResponder
        }
        return false
    }

    func splitView(holding view: NSView) -> NSSplitView? {
        var above: NSView? = view.superview
        while let candidate = above {
            if let split = candidate as? NSSplitView {
                return split
            }
            above = candidate.superview
        }
        return nil
    }
}
