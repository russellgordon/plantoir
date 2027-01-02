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

    /// The model of the window the tab is shown in.
    var workspace: WorkspaceModel? = nil

    // MARK: - Set up

    override func setUp() async throws {
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        host?.close()
        host = nil
        workspace = nil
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

    /// The Tab key goes from the list on to the explanation.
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
                return
            }
        }
        XCTFail("the Tab key never reached the explanation")
    }

    /// A row is chosen and explained as the tab opens, so Edit ▸ Copy copies
    /// it at once (ruling 306.4), before the list is clicked; then the row
    /// chosen next; and nothing once the tab has gone.
    func testCopyHasTheChosenProblemWhileTheTabShows() throws {
        let table: NSTableView = try showTheTab()
        let window: NSWindow = try XCTUnwrap(host?.window)
        let model: WorkspaceModel = try XCTUnwrap(workspace)
        let first: String = try XCTUnwrap(CopyTheChosenProblem.text(in: window, among: [model]))
        XCTAssertTrue(first.hasPrefix("Unit 1/Day 1, line 1"), first)
        XCTAssertTrue(first.contains("Wrong a."), first)

        host?.select(row: 1, in: table)
        let second: String = try XCTUnwrap(CopyTheChosenProblem.text(in: window, among: [model]))
        XCTAssertTrue(second.contains("Wrong b."), second)

        XCTAssertNil(CopyTheChosenProblem.text(in: nil, among: [model]), "no window has the keyboard")
        XCTAssertNil(CopyTheChosenProblem.text(in: NSWindow(), among: [model]), "another window has it")

        window.contentView = nil
        host?.pump()
        XCTAssertNil(CopyTheChosenProblem.text(in: window, among: [model]), "the tab has gone")
    }

    /// Behind a sheet Edit ▸ Copy is dimmed.
    func testCopyIsDimmedBehindASheet() throws {
        _ = try showTheTab()
        let window: NSWindow = try XCTUnwrap(host?.window)
        let model: WorkspaceModel = try XCTUnwrap(workspace)
        let sheet: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 200, height: 100), styleMask: [.titled], backing: .buffered, defer: false
        )
        sheet.isReleasedWhenClosed = false
        window.beginSheet(sheet)
        XCTAssertNil(CopyTheChosenProblem.text(in: window, among: [model]))
        window.endSheet(sheet)
        host?.pump()
        XCTAssertNotNil(CopyTheChosenProblem.text(in: window, among: [model]))
    }

    /// The visible Edit ▸ Copy ends at the app's delegate, the last that
    /// macOS asks, and the delegate dims it with nothing to copy. Nothing in
    /// the tab itself answers it.
    func testTheAppAnswersCopyLastAndNothingInTheTabDoes() throws {
        let table: NSTableView = try showTheTab()
        host?.select(row: 0, in: table)
        var responder: NSResponder? = table
        while let asked = responder {
            XCTAssertFalse(asked.responds(to: #selector(NSText.copy(_:))), "\(type(of: asked))")
            responder = asked.nextResponder
        }
        let delegate: NSObjectProtocol = try XCTUnwrap(NSApp.delegate)
        let target: NSObjectProtocol = try XCTUnwrap(NSApp.target(forAction: #selector(NSText.copy(_:))) as? NSObjectProtocol)
        XCTAssertTrue(target.isEqual(delegate), "\(target)")
        XCTAssertTrue(delegate.responds(to: #selector(NSMenuItemValidation.validateMenuItem(_:))))
        let item: NSMenuItem = NSMenuItem(title: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "")
        XCTAssertFalse(AppDelegate().validateMenuItem(item), "no Plantoir window has the keyboard in the test host")
    }

    /// What is copied, on a pasteboard of this test's own.
    func testTheTextTakesThePlaceOfWhatThePasteboardHeld() {
        let pasteboard: NSPasteboard = NSPasteboard.withUniqueName()
        pasteboard.setString("before", forType: .string)
        CopyTheChosenProblem.put("Unit 1/Day 1, line 1", on: pasteboard)
        XCTAssertEqual(pasteboard.string(forType: .string), "Unit 1/Day 1, line 1")
        pasteboard.releaseGlobally()
    }

    /// A problem's repair reads as a button: it is drawn with room round its
    /// words, none of them cut, whether its row is chosen or not (#1255). It
    /// stands beside the problem's name in an ordinary window, and under it
    /// in the smallest.
    func testTheRepairButtonHasAButtonsShape() throws {
        let words: NSSize = ("Put the Media folder back" as NSString).size(
            withAttributes: [.font: NSFont.systemFont(ofSize: NSFont.smallSystemFontSize)]
        )
        let smallest: CGFloat = WindowChrome.minimumWindowWidth - WindowChrome.sidebarIdealWidth - WindowChrome.splitViewGutter
        for width in [972, smallest] {
            let table: NSTableView = try showTheTab(size: NSSize(width: width, height: 560), withARepair: true)
            XCTAssertLessThanOrEqual(table.frame.width, width, "the list is wider than the tab at \(width)")
            let window: NSWindow = try XCTUnwrap(host?.window)
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
            for row in 0..<table.numberOfRows {
                host?.select(row: row, in: table)
                let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
                let button: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "problemRepair-c"))
                XCTAssertGreaterThanOrEqual(button.frame.width, words.width + 12, "at \(width), row \(row) chosen")
                XCTAssertGreaterThanOrEqual(button.frame.height, words.height + 4, "at \(width), row \(row) chosen")
            }
            // Kind sorts Media folder between Circuit and Self-check question.
            let rowHeight: CGFloat = table.rect(ofRow: 1).height
            if width == 972 {
                XCTAssertLessThan(rowHeight, 36, "beside the name")
            } else {
                XCTAssertGreaterThan(rowHeight, 40, "under the name")
            }
            host?.close()
        }
    }

    /// A problem longer than the pane is high is scrolled with the keyboard
    /// alone, and the next one chosen is shown from its top.
    func testALongExplanationScrollsFromTheKeyboard() throws {
        let table: NSTableView = try showTheTab(longWords: true)
        host?.select(row: 0, in: table)
        let window: NSWindow = try XCTUnwrap(host?.window)
        let pane: NSView = try XCTUnwrap(splitView(holding: table)).arrangedSubviews[1]
        let scroll: NSScrollView = try XCTUnwrap(scrollView(in: pane))
        let top: CGFloat = scroll.contentView.bounds.origin.y
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        var reached: Bool = false
        for _ in 1...8 where !reached {
            host?.press(keyCode: 48, characters: "\t")
            if let first = window.firstResponder as? NSView {
                reached = first.isDescendant(of: pane)
            }
        }
        XCTAssertTrue(reached)
        host?.press(keyCode: 125, characters: "\u{F701}")
        host?.pump(0.5)
        let afterDown: CGFloat = scroll.contentView.bounds.origin.y
        XCTAssertGreaterThan(afterDown, top, "Down")
        host?.press(keyCode: 121, characters: "\u{F72D}")
        host?.pump(0.5)
        XCTAssertGreaterThan(scroll.contentView.bounds.origin.y, afterDown, "Page Down")

        host?.select(row: 1, in: table)
        host?.pump(0.5)
        let paneNow: NSView = try XCTUnwrap(splitView(holding: table)).arrangedSubviews[1]
        let next: NSScrollView = try XCTUnwrap(scrollView(in: paneNow))
        XCTAssertEqual(next.contentView.bounds.origin.y, top, "the next problem from its top")
    }

    /// The keys stop at both ends, and any other key is left alone.
    func testTheKeysStopAtTheTopAndTheEnd() {
        var scrolled: ProblemExplanationPane.Scrolled = ProblemExplanationPane.Scrolled(
            top: 10, paneHeight: 180, wordsHeight: 400
        )
        XCTAssertEqual(scrolled.top(after: .downArrow), 30)
        XCTAssertEqual(scrolled.top(after: .upArrow), 0)
        XCTAssertEqual(scrolled.top(after: .pageDown), 170)
        XCTAssertEqual(scrolled.top(after: .pageUp), 0)
        XCTAssertEqual(scrolled.top(after: .end), 220)
        XCTAssertEqual(scrolled.top(after: .home), 0)
        XCTAssertNil(scrolled.top(after: .tab))
        scrolled.top = 210
        XCTAssertEqual(scrolled.top(after: .pageDown), 220)
        scrolled = ProblemExplanationPane.Scrolled(top: 0, paneHeight: 180, wordsHeight: 120)
        XCTAssertEqual(scrolled.top(after: .downArrow), 0, "words that fit do not move")
    }

    /// Every column is in sight in a window of ordinary width.
    func testTheListFitsAcrossTheTab() throws {
        let table: NSTableView = try showTheTab()
        var widths: [CGFloat] = []
        for column in table.tableColumns {
            widths.append(column.width)
        }
        XCTAssertLessThanOrEqual(table.frame.width, 900, "\(widths)")
    }

    /// At the smallest window, and at the sidebar's widest beside it, every
    /// column is in sight as the tab opens and no date is cut.
    func testEveryDateIsWholeInTheSmallestWindow() throws {
        let sidebar: CGFloat = WindowChrome.sidebarIdealWidth + WindowChrome.splitViewGutter
        for width in [WindowChrome.minimumWindowWidth - sidebar, WindowChrome.narrowestDetailColumn] {
            let table: NSTableView = try showTheTab(size: NSSize(width: width, height: 560))
            XCTAssertLessThanOrEqual(table.frame.width, width, "the list is wider than the tab at \(width)")
            let dates: NSTableColumn = try XCTUnwrap(table.tableColumns.last)
            // Two-digit day and hour: as long as a date gets in most months.
            for month in 1...12 {
                let parts: DateComponents = DateComponents(year: 2026, month: month, day: 28, hour: 12, minute: 48)
                let date: Date = try XCTUnwrap(Calendar.current.date(from: parts))
                let said: String = date.formatted(date: .abbreviated, time: .shortened)
                let needed: CGFloat = (said as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: NSFont.systemFontSize)]).width
                XCTAssertGreaterThanOrEqual(dates.width, needed, "\(said) at \(width)")
            }
            host?.close()
        }
    }

    /// In an ordinary window a problem's repair button is beside its name,
    /// and every kind is whole.
    func testARepairButtonIsBesideTheNameInAnOrdinaryWindow() throws {
        let table: NSTableView = try showTheTab(size: NSSize(width: 972, height: 560))
        XCTAssertGreaterThanOrEqual(table.tableColumns[3].width, 270)
        XCTAssertGreaterThanOrEqual(table.tableColumns[1].width, 130)
    }

    /// With three notices above it the tab has little height. The list and
    /// the explanation share what there is, and the tab bar stays whole.
    func testAShortWindowKeepsTheTabBarWhole() throws {
        for height in [420, 340] as [CGFloat] {
            let table: NSTableView = try showTheTab(size: NSSize(width: 672, height: height), underATabBar: true)
            let content: NSView = try XCTUnwrap(host?.window.contentView)
            let bar: NSSegmentedControl = try XCTUnwrap(segmentedControl(in: content))
            let split: NSSplitView = try XCTUnwrap(splitView(holding: table))
            let barFrame: NSRect = bar.convert(bar.bounds, to: nil)
            let splitFrame: NSRect = split.convert(split.bounds, to: nil)
            // The bar's own padding, and the sentence above the list.
            XCTAssertLessThanOrEqual(splitFrame.maxY, barFrame.minY - 30, "at \(height)")
            XCTAssertGreaterThanOrEqual(splitFrame.minY, 30, "the Fix with buttons, at \(height)")
            for pane in split.arrangedSubviews {
                XCTAssertGreaterThanOrEqual(pane.frame.height, 60, "at \(height)")
            }
            host?.close()
        }
    }

    /// The Tab key goes into the chosen row and out again, all the way round,
    /// from the moment the tab opens. AppKit links a row's views in a ring of
    /// their own when the choice changes, and Tab then never left the row.
    func testTheTabKeyNeverStaysInTheChosenRow() throws {
        let table: NSTableView = try showTheTab()
        let window: NSWindow = try XCTUnwrap(host?.window)
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for row in [0, 1, 0] {
            if row != table.selectedRow {
                // As a click does: another row is chosen while the keyboard is elsewhere.
                table.selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false)
                host?.pump()
            }
            var wasInTheRow: Bool = false
            var reachedTheExplanation: Bool = false
            for _ in 1...12 where !reachedTheExplanation {
                host?.press(keyCode: 48, characters: "\t")
                let first: NSView = try XCTUnwrap(window.firstResponder as? NSView)
                let pane: NSView = try XCTUnwrap(splitView(holding: table)).arrangedSubviews[1]
                if first !== table && first.isDescendant(of: table) {
                    wasInTheRow = true
                }
                reachedTheExplanation = first.isDescendant(of: pane)
            }
            XCTAssertTrue(wasInTheRow, "the box in row \(row) is reached")
            XCTAssertTrue(reachedTheExplanation, "Tab goes on from row \(row)")
        }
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

    func showTheTab(
        longWords: Bool = false, size: NSSize = NSSize(width: 900, height: 560), underATabBar: Bool = false,
        withARepair: Bool = false
    ) throws -> NSTableView {
        let made = try AssistFixture.makeRunner(surface: .menu)
        SectionProblems.shared.acknowledgementFolder = made.root.appendingPathComponent("answers", isDirectory: true)
        let more: String = longWords ? String(repeating: " And then do this as well, on the page.", count: 40) : ""
        var rows: [[String: Any]] = [
            ["id": "a", "kind": "circuitsNotReady", "page": "Unit 1/Day 1", "name": "File not found, line 1",
             "place": "Unit 1/Day 1, line 1", "whatWentWrong": "Wrong a.", "likelyCause": "Cause a: it isn’t beside the page, in the course folder or in Media. It may have been renamed or moved.", "whatToDo": "Do a." + more,
             "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"],
            ["id": "b", "kind": "quizzesNotReady", "page": "Unit 1/Day 2", "name": "No right answer marked, line 2",
             "place": "Unit 1/Day 2, line 2", "whatWentWrong": "Wrong b.", "whatToDo": "Do b." + more,
             "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"],
        ]
        if withARepair {
            rows.append([
                "id": "c", "kind": "mediaFolderMissing", "page": "", "name": "Media folder missing",
                "place": "Whole course", "whatWentWrong": "Wrong c.", "whatToDo": "Do c.", "fixable": true,
                "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z",
            ])
        }
        let written: [String: Any] = [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
            "occasion": "preview", "rows": rows,
        ]
        let record: SectionProblemsRecord = try XCTUnwrap(
            SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written))
        )
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace = model
        let view: some View = VStack(spacing: 0) {
            if underATabBar {
                DetailTabs(
                    tabs: [(tab: 0, title: "Website"), (tab: 1, title: "Problems")],
                    selection: .constant(1), name: "ICS3U Section 1", identifier: "tabs"
                )
            }
            TabArea {
                ProblemsTableView(
                    course: made.course, sectionNumber: 1, folder: made.root, record: record, others: [],
                    repair: { (_: SiteHealthFinding) in }
                )
            }
        }.environment(model)
        let shown: TableHost = TableHost(view, size: size)
        shown.window.title = "ProblemExplanationPaneTests-\(UUID().uuidString)"
        model.window = shown.window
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

    func scrollView(in view: NSView) -> NSScrollView? {
        if let found = view as? NSScrollView {
            return found
        }
        for subview in view.subviews {
            if let found = scrollView(in: subview) {
                return found
            }
        }
        return nil
    }

    func segmentedControl(in view: NSView) -> NSSegmentedControl? {
        if let found = view as? NSSegmentedControl {
            return found
        }
        for subview in view.subviews {
            if let found = segmentedControl(in: subview) {
                return found
            }
        }
        return nil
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
