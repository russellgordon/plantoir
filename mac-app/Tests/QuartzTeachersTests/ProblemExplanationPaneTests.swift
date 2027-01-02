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
    var shownRecord: ShownRecord? = nil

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

    /// The Tab key goes from the list on to the explanation, where nothing
    /// takes Edit ▸ Copy from the app either.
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
                assertNothingAnswersCopy(from: first)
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
        assertNothingAnswersCopy(from: table)
        let delegate: NSObjectProtocol = try XCTUnwrap(NSApp.delegate)
        let target: NSObjectProtocol = try XCTUnwrap(NSApp.target(forAction: #selector(NSText.copy(_:))) as? NSObjectProtocol)
        XCTAssertTrue(target.isEqual(delegate), "\(target)")
        XCTAssertTrue(delegate.responds(to: #selector(NSMenuItemValidation.validateMenuItem(_:))))
        let item: NSMenuItem = NSMenuItem(title: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "")
        XCTAssertFalse(AppDelegate().validateMenuItem(item), "no Plantoir window has the keyboard in the test host")
    }

    /// With the section's window in front, the app's delegate says yes to
    /// Edit ▸ Copy and copies the chosen problem. The test host never has a
    /// window in front, so this one is named, and a pasteboard of its own.
    func testTheAppCopiesTheChosenProblemOfTheWindowInFront() throws {
        _ = try showTheTab()
        let window: NSWindow = try XCTUnwrap(host?.window)
        let model: WorkspaceModel = try XCTUnwrap(workspace)
        let pasteboard: NSPasteboard = NSPasteboard.withUniqueName()
        WorkspaceModel.registerWindowModel(model)
        CopyTheChosenProblem.windowInFront = { () -> NSWindow? in
            return window
        }
        CopyTheChosenProblem.pasteboard = pasteboard
        defer {
            CopyTheChosenProblem.windowInFront = CopyTheChosenProblem.theKeyWindow
            CopyTheChosenProblem.pasteboard = .general
            WorkspaceModel.unregisterWindowModel(model)
            pasteboard.releaseGlobally()
        }
        let item: NSMenuItem = NSMenuItem(title: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "")
        XCTAssertTrue(AppDelegate().validateMenuItem(item))
        AppDelegate().copy(item)
        let copied: String = try XCTUnwrap(pasteboard.string(forType: .string))
        XCTAssertTrue(copied.contains("Wrong a."), copied)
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
                let button: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "problemRepair-m"))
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

    /// Nothing is cut in any column, from the smallest window with the widest
    /// sidebar up: every kind, page, problem and date, and the repair button's
    /// title. Words with no room beside them go on to another line, and the
    /// row is high enough for them. Measured on macOS 26, the words have the
    /// whole width of the column, and the button's title the whole of the
    /// button: neither keeps anything clear at its sides.
    func testNothingIsCutInAnyColumn() throws {
        let sidebar: CGFloat = WindowChrome.sidebarIdealWidth + WindowChrome.splitViewGutter
        let usual: CGFloat = WindowChrome.minimumWindowWidth - sidebar
        for width in [WindowChrome.narrowestDetailColumn, usual, 972] {
            let table: NSTableView = try showTheTab(
                size: NSSize(width: width, height: 560), withARepair: true, longNames: true
            )
            var widths: [CGFloat] = []
            for column in table.tableColumns {
                widths.append(column.width)
            }
            print("COLUMNS at \(width): table \(table.frame.width), \(widths)")
            XCTAssertLessThanOrEqual(table.frame.width, width, "the list is wider than the tab at \(width)")
            // As the list opens: sorted by kind.
            var rows: [SectionProblemRow] = try XCTUnwrap(shownRecord).record.rows
            rows.sort { (first: SectionProblemRow, second: SectionProblemRow) in
                return SectionProblemsWording.label(ofKind: first.kind) < SectionProblemsWording.label(ofKind: second.kind)
            }
            XCTAssertEqual(table.numberOfRows, rows.count)
            for (place, row) in rows.enumerated() {
                let height: CGFloat = table.rect(ofRow: place).height
                let kind: String = SectionProblemsWording.label(ofKind: row.kind)
                for word in kind.split(separator: " ") {
                    XCTAssertLessThanOrEqual(size(of: String(word)).width, widths[1] - 8, "\(word) is broken at \(width)")
                }
                let button: NSRect? = row.fixable ? try repairButtonFrame(ofRow: row.id, in: table) : nil
                let problem: String = row.name
                var heights: [CGFloat] = [
                    size(of: kind, in: widths[1]).height,
                    size(of: SectionProblemsWording.pageColumn(for: row, section: 1), in: widths[2]).height,
                    size(of: ProblemsTableView.dateText(try XCTUnwrap(row.firstSeen)), in: widths[4]).height,
                ]
                var problemHeight: CGFloat = size(of: problem, in: widths[3]).height
                if let button {
                    let frame: NSRect = button
                    let cell: NSRect = table.frameOfCell(atColumn: 3, row: place)
                    XCTAssertTrue(cell.insetBy(dx: -1, dy: -1).contains(frame), "the button \(frame) is outside \(cell) at \(width)")
                    let title: NSSize = size(of: "Put the Media folder back", in: frame.width, points: NSFont.smallSystemFontSize)
                    XCTAssertGreaterThanOrEqual(frame.height, title.height, "the button's title is cut at \(width): \(frame)")
                    print("BUTTON at \(width): \(frame) in \(cell), title \(title)")
                    let isUnderTheWords: Bool = frame.minX - cell.minX < 20
                    if isUnderTheWords {
                        problemHeight += frame.height
                    } else {
                        problemHeight = size(of: problem, in: frame.minX - cell.minX - 8).height
                    }
                }
                heights.insert(problemHeight, at: 2)
                for (column, needed) in heights.enumerated() {
                    XCTAssertGreaterThanOrEqual(height, needed, "\(row.page), \(problem) at \(width): \(heights)")
                    // What the cell itself asks for: a taller neighbour must
                    // not hide words that are cut.
                    let cell: NSView = try XCTUnwrap(table.view(atColumn: column + 1, row: place, makeIfNecessary: true))
                    XCTAssertGreaterThanOrEqual(
                        cell.fittingSize.height, needed, "column \(column + 1) of \(row.page), \(problem) at \(width)"
                    )
                }
            }
            host?.close()
        }
    }

    /// The window made narrower while the tab shows: the Page column keeps
    /// room for its longest word, as it has when the tab opens at that width.
    /// It was narrowed with the others, and broke "Photosynthesis" in two.
    /// The room does not come out of the problem's own column, which keeps
    /// 160 points for its repair button: made wider and narrower again, the
    /// table shared the loss out and left it 140.
    func testNoWordOfAPageIsBrokenWhenTheWindowIsMadeNarrower() throws {
        let sidebar: CGFloat = WindowChrome.sidebarIdealWidth + WindowChrome.splitViewGutter
        let table: NSTableView = try showTheTab(
            size: NSSize(width: 972, height: 560), withARepair: true, pages: ["Concepts/Photosynthesis", "Concepts/Biodiversity"]
        )
        let needed: CGFloat = size(of: "Photosynthesis").width
        let smallestWindow: CGFloat = WindowChrome.minimumWindowWidth - sidebar
        for width in [972, 800, smallestWindow, WindowChrome.narrowestDetailColumn, 700, 972, smallestWindow] {
            shownRecord?.width = width
            host?.pump()
            if width < smallestWindow {
                // The widest sidebar in the smallest window: no room for both.
                continue
            }
            XCTAssertLessThanOrEqual(table.frame.width, width, "the list is wider than the tab at \(width)")
            XCTAssertGreaterThanOrEqual(table.tableColumns[2].width, needed, "“Photosynthesis” is broken at \(width)")
            var widths: [CGFloat] = []
            for column in table.tableColumns {
                widths.append(column.width)
            }
            XCTAssertGreaterThanOrEqual(widths[3], 160, "the problem's column at \(width), of \(widths)")
        }
    }

    /// How much room `words` take in a column `width` wide.
    func size(of words: String, in width: CGFloat = 10_000, points: CGFloat = NSFont.systemFontSize) -> NSSize {
        return (words as NSString).boundingRect(
            with: NSSize(width: width, height: 10_000), options: [.usesLineFragmentOrigin],
            attributes: [.font: NSFont.systemFont(ofSize: points)]
        ).size
    }

    /// Where a row's repair button is, in the table's own measure. Found by
    /// its identifier: a button with a shape is no `NSButton` here.
    func repairButtonFrame(ofRow id: String, in table: NSTableView) throws -> NSRect {
        let window: NSWindow = try XCTUnwrap(host?.window)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        let found: NSRect = try XCTUnwrap(tree.element(identifiedAs: "problemRepair-\(id)")).frame
        // Accessibility measures down from the top of the first display.
        let top: CGFloat = try XCTUnwrap(NSScreen.screens.first).frame.maxY
        let onScreen: NSRect = NSRect(x: found.minX, y: top - found.maxY, width: found.width, height: found.height)
        return table.convert(window.convertFromScreen(onScreen), from: nil)
    }

    /// All the way round and back: Shift+Tab stops where Tab did, in the
    /// opposite order, and passes nothing by.
    func testShiftTabGoesRoundAsTabDoes() throws {
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for row in [0, 1] {
            let table: NSTableView = try showTheTab(underATabBar: true)
            host?.select(row: row, in: table)
            let onward: [ObjectIdentifier] = try placesRound(from: table, shift: false)
            var back: [ObjectIdentifier] = try placesRound(from: table, shift: true)
            XCTAssertGreaterThanOrEqual(onward.count, 4, "the box, the explanation, the tabs, the list")
            back.removeLast()
            let opposite: [ObjectIdentifier] = back.reversed() + [ObjectIdentifier(table)]
            XCTAssertEqual(opposite, onward, "from row \(row)")
            // And from the box, as after a click on a row and one Tab.
            host?.press(keyCode: 48, characters: "\t")
            XCTAssertTrue(hasTheKeyboardInARow(of: table))
            pressShiftTab()
            XCTAssertTrue(host?.window.firstResponder === table, "from the box to the list")
            pressShiftTab()
            let before: NSView = try XCTUnwrap(host?.window.firstResponder as? NSView)
            XCTAssertEqual(ObjectIdentifier(before), onward[onward.count - 2], "from the list to what stands before it")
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

    /// Shift+Tab goes back out of the chosen row too, past the list (the
    /// review of #1235's window mends, LOW 1).
    func testShiftTabLeavesTheChosenRow() throws {
        let table: NSTableView = try showTheTab()
        let window: NSWindow = try XCTUnwrap(host?.window)
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for row in [0, 1] {
            if row != table.selectedRow {
                table.selectRowIndexes(IndexSet(integer: row), byExtendingSelection: false)
                host?.pump()
            }
            var isInTheRow: Bool = false
            for _ in 1...12 where !isInTheRow {
                host?.press(keyCode: 48, characters: "\t")
                let first: NSView = try XCTUnwrap(window.firstResponder as? NSView)
                isInTheRow = first !== table && first.isDescendant(of: table)
            }
            XCTAssertTrue(isInTheRow, "the box in row \(row) is reached")
            // The way BACK: the list, then the window's last control, since
            // nothing stands before the list. Never the explanation, which is
            // the way on.
            pressShiftTab()
            XCTAssertTrue(window.firstResponder === table, "Shift+Tab from row \(row) goes to the list")
            pressShiftTab()
            let before: NSView = try XCTUnwrap(window.firstResponder as? NSView)
            let pane: NSView = try XCTUnwrap(splitView(holding: table)).arrangedSubviews[1]
            XCTAssertFalse(before.isDescendant(of: table), "Shift+Tab goes back past row \(row)")
            XCTAssertFalse(before.isDescendant(of: pane), "Shift+Tab from row \(row) went on, not back")
        }
    }

    /// Coming back from the explanation, Shift+Tab goes into the chosen row
    /// first and then to the list.
    func testShiftTabComesBackIntoTheRowFromTheExplanation() throws {
        let table: NSTableView = try showTheTab()
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for row in [0, 1] {
            host?.select(row: row, in: table)
            try pressTabUntilTheExplanation(from: table)
            pressShiftTab()
            XCTAssertTrue(hasTheKeyboardInARow(of: table), "Shift+Tab from the explanation goes to row \(row)")
            pressShiftTab()
            XCTAssertTrue(host?.window.firstResponder === table, "and then to the list")
        }
    }

    /// A row with its repair button has two stops, both ways.
    func testTheKeyboardWalksARowWithARepairButton() throws {
        let table: NSTableView = try showTheTab(withARepair: true)
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        var repairRow: Int = -1
        for row in 0..<table.numberOfRows {
            host?.select(row: row, in: table)
            host?.press(keyCode: 48, characters: "\t")
            let box: NSResponder? = host?.window.firstResponder
            host?.press(keyCode: 48, characters: "\t")
            if hasTheKeyboardInARow(of: table) && host?.window.firstResponder !== box {
                repairRow = row
                break
            }
        }
        XCTAssertGreaterThanOrEqual(repairRow, 0, "no row has a second stop")
        // The keyboard is on the repair button, where Space is the button's.
        host?.pressSpace()
        XCTAssertEqual(shownRecord?.repairs, 1, "Space on the button did not press it once")
        // On, and then all the way back.
        host?.press(keyCode: 48, characters: "\t")
        XCTAssertFalse(hasTheKeyboardInARow(of: table), "Tab goes on from the button")
        pressShiftTab()
        let button: NSResponder? = host?.window.firstResponder
        XCTAssertTrue(hasTheKeyboardInARow(of: table))
        pressShiftTab()
        XCTAssertTrue(hasTheKeyboardInARow(of: table), "Shift+Tab from the button goes to the box")
        XCTAssertFalse(host?.window.firstResponder === button)
        pressShiftTab()
        XCTAssertTrue(host?.window.firstResponder === table, "and then to the list")
    }

    /// Space on a row that has a repair button ticks the row, and never
    /// presses the button (#1277): beside the problem's name, and where the
    /// button is words alone. AppKit's own list answers Space by pressing the
    /// first button it finds in the chosen row, once the row's buttons take
    /// the keyboard, as they do with VoiceOver on.
    func testSpaceOnARowNeverPressesItsRepairButton() throws {
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for width in [972, WindowChrome.narrowestDetailColumn] {
            let table: NSTableView = try showTheTab(size: NSSize(width: width, height: 560), withARepair: true)
            let window: NSWindow = try XCTUnwrap(host?.window)
            try AccessibilityInspector.skipUnlessTheWindowCanBeRead(window)
            // Kind sorts Media folder between Circuit and Self-check question.
            host?.select(row: 1, in: table)
            for expected in ["0", "1"] {
                host?.pressSpace()
                XCTAssertEqual(shownRecord?.repairs, 0, "Space on the row pressed its repair button at \(width)")
                XCTAssertTrue(window.firstResponder === table, "the keyboard left the list at \(width)")
                let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
                let box: AccessibilityTree.Element = try XCTUnwrap(tree.element(identifiedAs: "problemTick-m"))
                XCTAssertEqual(box.value, expected, "at \(width)")
            }
            host?.close()
        }
    }

    /// The rows change while the chosen row's box has the keyboard, as when
    /// a preview finishes, and the box is ticked from the keyboard: Tab still
    /// goes on, and Shift+Tab still goes back.
    func testTheRowsChangeWhileTheBoxHasTheKeyboard() throws {
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
        for goesOn in [true, false] {
            let table: NSTableView = try showTheTab()
            host?.select(row: 0, in: table)
            host?.press(keyCode: 48, characters: "\t")
            XCTAssertTrue(hasTheKeyboardInARow(of: table))
            host?.pressSpace()
            let more: SectionProblemsRecord = try XCTUnwrap(
                SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written(rows: rows(more: "", withARepair: true))))
            )
            XCTAssertNotEqual(more.rows.count, table.numberOfRows)
            shownRecord?.record = more
            host?.pump()
            XCTAssertEqual(table.numberOfRows, more.rows.count, "the list has the new rows")
            XCTAssertTrue(hasTheKeyboardInARow(of: table), "the box kept the keyboard")
            if goesOn {
                try pressTabUntilTheExplanation(from: table)
            } else {
                pressShiftTab()
                XCTAssertTrue(host?.window.firstResponder === table, "Shift+Tab goes back to the list")
            }
            host?.close()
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

    /// Every stop from the list until the keyboard is at the list again.
    func placesRound(from table: NSTableView, shift: Bool) throws -> [ObjectIdentifier] {
        var places: [ObjectIdentifier] = []
        for _ in 1...20 where places.last != ObjectIdentifier(table) {
            if shift {
                pressShiftTab()
            } else {
                host?.press(keyCode: 48, characters: "\t")
            }
            places.append(ObjectIdentifier(try XCTUnwrap(host?.window.firstResponder)))
        }
        XCTAssertEqual(places.last, ObjectIdentifier(table), "the list is reached again")
        return places
    }

    func pressShiftTab() {
        host?.press(keyCode: 48, characters: "\u{19}", modifiers: .shift)
    }

    func hasTheKeyboardInARow(of table: NSTableView) -> Bool {
        guard let focused = host?.window.firstResponder as? NSView else {
            return false
        }
        return focused !== table && focused.isDescendant(of: table)
    }

    /// At most four presses: a row has two stops at the most.
    func pressTabUntilTheExplanation(from table: NSTableView, line: UInt = #line) throws {
        let pane: NSView = try XCTUnwrap(splitView(holding: table)).arrangedSubviews[1]
        var isThere: Bool = false
        for _ in 1...4 where !isThere {
            host?.press(keyCode: 48, characters: "\t")
            let focused: NSView = try XCTUnwrap(host?.window.firstResponder as? NSView)
            isThere = focused.isDescendant(of: pane)
        }
        XCTAssertTrue(isThere, "Tab goes on to the explanation", line: line)
    }

    /// The problems a build writes: two, or with one whose row has a button
    /// that puts it right.
    func rows(more: String, withARepair: Bool) -> [[String: Any]] {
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
                "id": "m", "kind": "mediaFolderMissing", "page": "", "name": "Media folder missing",
                "place": "Whole course", "whatWentWrong": "Wrong m.", "whatToDo": "Do m.", "fixable": true,
                "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z",
            ])
        }
        return rows
    }

    func written(rows: [[String: Any]]) -> [String: Any] {
        return [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
            "occasion": "preview", "rows": rows,
        ]
    }

    func showTheTab(
        longWords: Bool = false, size: NSSize = NSSize(width: 900, height: 560), underATabBar: Bool = false,
        withARepair: Bool = false, longNames: Bool = false, pages: [String] = []
    ) throws -> NSTableView {
        let made = try AssistFixture.makeRunner(surface: .menu)
        SectionProblems.shared.acknowledgementFolder = made.root.appendingPathComponent("answers", isDirectory: true)
        let more: String = longWords ? String(repeating: " And then do this as well, on the page.", count: 40) : ""
        var shownRows: [[String: Any]] = rows(more: more, withARepair: withARepair)
        if longNames {
            shownRows[0]["kind"] = "figuresCouldNotBeDrawn"
            shownRows[0]["page"] = "Concepts/Charging by induction"
            shownRows[1]["kind"] = "linksIntoHiddenPages"
            shownRows[1]["page"] = "Portfolios/Semester 1/What I learned about moving charges"
            shownRows[1]["name"] = "Leads to Portfolios/Semester 1/What I learned about moving charges and magnetic fields"
        }
        for (index, page) in pages.enumerated() {
            shownRows[index]["page"] = page
        }
        let written: [String: Any] = written(rows: shownRows)
        let record: SectionProblemsRecord = try XCTUnwrap(
            SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written))
        )
        let shownNow: ShownRecord = ShownRecord(record)
        shownRecord = shownNow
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
                ProblemsOfAShownRecord(shown: shownNow, course: made.course, folder: made.root)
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

    /// Nothing from `first` up to the window takes Edit ▸ Copy.
    func assertNothingAnswersCopy(from first: NSResponder, line: UInt = #line) {
        var responder: NSResponder? = first
        while let asked = responder {
            XCTAssertFalse(asked.responds(to: #selector(NSText.copy(_:))), "\(type(of: asked))", line: line)
            responder = asked.nextResponder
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

/// The record the tab shows, which a test can change as a new build does.
@MainActor
@Observable
final class ShownRecord {

    // MARK: - Stored properties

    var record: SectionProblemsRecord
    var repairs: Int = 0

    /// How wide the tab is made, or as wide as the window.
    var width: CGFloat? = nil

    // MARK: - Initializer

    init(_ record: SectionProblemsRecord) {
        self.record = record
    }
}

/// The Problems tab over a record that can change.
struct ProblemsOfAShownRecord: View {

    // MARK: - Stored properties

    let shown: ShownRecord
    let course: Course
    let folder: URL

    // MARK: - Body

    var body: some View {
        ProblemsTableView(
            course: course, sectionNumber: 1, folder: folder, record: shown.record, others: [],
            repair: { (_: SiteHealthFinding) in
                shown.repairs += 1
            }
        )
        .frame(width: shown.width)
    }
}
