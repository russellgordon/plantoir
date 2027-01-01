import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #997, part of the HIG review (#975): Tab in the class-dates box (ruling
/// Q-C) and the Settings panes' sizes (D42). The sidebar's two findings are
/// read off the accessibility tree in `AccessibilityTreeTests`, and the
/// Publish Pages picker's in `PageTablesSheetTests`.
@MainActor
final class LayoutAndSmallBehaviourTests: XCTestCase {

    // MARK: - Functions

    /// Every text view in a view tree that is not a field editor.
    static func textViews(in view: NSView) -> [NSTextView] {
        var found: [NSTextView] = []
        if let textView = view as? NSTextView, !textView.isFieldEditor {
            found.append(textView)
        }
        for subview in view.subviews {
            for inner in textViews(in: subview) {
                found.append(inner)
            }
        }
        return found
    }

    /// Every scroll view in a view tree.
    static func scrollViews(in view: NSView) -> [NSScrollView] {
        var found: [NSScrollView] = []
        if let scrollView = view as? NSScrollView {
            found.append(scrollView)
        }
        for subview in view.subviews {
            for inner in scrollViews(in: subview) {
                found.append(inner)
            }
        }
        return found
    }

    /// A Tab key press, or Shift-Tab, as the keyboard delivers it.
    static func tabKey(shifted: Bool, in window: NSWindow) throws -> NSEvent {
        var flags: NSEvent.ModifierFlags = []
        if shifted {
            flags = [.shift]
        }
        let characters: String = shifted ? "\u{19}" : "\t"
        return try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: NSPoint.zero, modifierFlags: flags, timestamp: ProcessInfo.processInfo.systemUptime,
            windowNumber: window.windowNumber, context: nil, characters: characters,
            charactersIgnoringModifiers: characters, isARepeat: false, keyCode: 48
        ))
    }

    /// The size a pane takes, laid out at `width`, on a screen that allows
    /// it `tallest` points.
    static func fittedSize(of pane: some View, width: CGFloat, tallest: CGFloat = 4000) -> NSSize {
        let hostingView: NSHostingView = NSHostingView(rootView: AnyView(pane.settingsPaneFitsItsContent(width: width, tallest: tallest)))
        hostingView.frame = NSRect(x: 0, y: 0, width: width, height: 2000)
        hostingView.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
        hostingView.layoutSubtreeIfNeeded()
        return hostingView.fittingSize
    }

    /// The scroll view that holds a pane's form: the one with the tallest
    /// document.
    static func formScrollView(in view: NSView) -> NSScrollView? {
        var tallestScrollView: NSScrollView?
        var tallestHeld: CGFloat = -1
        for scrollView in scrollViews(in: view) {
            let held: CGFloat = scrollView.documentView?.frame.height ?? 0
            if held > tallestHeld {
                tallestHeld = held
                tallestScrollView = scrollView
            }
        }
        return tallestScrollView
    }

    /// A window's frame as an assistive app is told frames: screen points
    /// with the origin at the top left of the main display.
    static func topLeftFrame(of window: NSWindow) -> CGRect {
        var mainHeight: CGFloat = 0
        if let first = NSScreen.screens.first {
            mainHeight = first.frame.height
        }
        let frame: NSRect = window.frame
        return CGRect(x: frame.minX, y: mainHeight - frame.maxY, width: frame.width, height: frame.height)
    }

    // MARK: - Tab in the class-dates box (ruling Q-C)

    /// Tab leaves the dates box for the next control, and Shift-Tab for the
    /// one before, and neither types a tab character into the dates. Before
    /// #997 the box was a `TextEditor`, which typed a tab and kept the focus.
    func testTabAndShiftTabLeaveTheDatesBoxAndTypeNothing() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let host: TableHost = TableHost(
            SectionScheduleSheet(course: made.course, sectionNumber: 1), size: NSSize(width: 600, height: 620)
        )
        defer {
            host.close()
        }
        host.pump(0.4)
        let content: NSView = try XCTUnwrap(host.window.contentView)
        let boxes: [NSTextView] = LayoutAndSmallBehaviourTests.textViews(in: content)
        XCTAssertEqual(boxes.count, 1, "the sheet should hold one dates box")
        let box: NSTextView = try XCTUnwrap(boxes.first)
        XCTAssertTrue(host.window.firstResponder === box, "the dates box does not have the focus as the sheet opens")
        box.string = "2026-09-08"
        box.setSelectedRange(NSRange(location: 10, length: 0))

        XCTAssertTrue(host.window.makeFirstResponder(box))
        box.keyDown(with: try LayoutAndSmallBehaviourTests.tabKey(shifted: false, in: host.window))
        host.pump(0.1)
        XCTAssertEqual(box.string, "2026-09-08", "Tab typed into the dates box")
        XCTAssertFalse(host.window.firstResponder === box, "Tab left the focus in the dates box")
        print("LayoutAndSmallBehaviourTests: Tab moved to \(String(describing: host.window.firstResponder))")

        XCTAssertTrue(host.window.makeFirstResponder(box))
        box.keyDown(with: try LayoutAndSmallBehaviourTests.tabKey(shifted: true, in: host.window))
        host.pump(0.1)
        XCTAssertEqual(box.string, "2026-09-08", "Shift-Tab typed into the dates box")
        XCTAssertFalse(host.window.firstResponder === box, "Shift-Tab left the focus in the dates box")

        // Return still starts a new line: the box is for one date per line.
        XCTAssertTrue(host.window.makeFirstResponder(box))
        box.insertNewline(nil)
        XCTAssertEqual(box.string, "2026-09-08\n")
    }

    /// What is typed reaches the sheet: the box's text is the binding's.
    func testWhatIsTypedInTheDatesBoxReachesTheBinding() throws {
        var typed: String = ""
        let binding: Binding<String> = Binding(get: { return typed }, set: { (text: String) in typed = text })
        let host: TableHost = TableHost(
            ClassDatesTextBox(text: binding, accessibilityName: AccessibilityNames.classDates(), identifier: "datesBox"),
            size: NSSize(width: 400, height: 200)
        )
        defer {
            host.close()
        }
        host.pump(0.2)
        let box: NSTextView = try XCTUnwrap(LayoutAndSmallBehaviourTests.textViews(in: try XCTUnwrap(host.window.contentView)).first)
        XCTAssertTrue(host.window.makeFirstResponder(box))
        box.insertText("2026-09-08", replacementRange: NSRange(location: NSNotFound, length: 0))
        host.pump(0.1)
        XCTAssertEqual(typed, "2026-09-08")
    }

    // MARK: - The dates box: paste, undo, the route picker, the verb sheet

    /// A box on its own, bound to `typed`, with its text view.
    static func hostedBox(_ binding: Binding<String>) throws -> (host: TableHost, box: NSTextView) {
        let host: TableHost = TableHost(
            ClassDatesTextBox(text: binding, accessibilityName: AccessibilityNames.classDates(), identifier: "datesBox"),
            size: NSSize(width: 400, height: 200)
        )
        host.pump(0.2)
        let box: NSTextView = try XCTUnwrap(LayoutAndSmallBehaviourTests.textViews(in: try XCTUnwrap(host.window.contentView)).first)
        return (host, box)
    }

    /// Every segmented control in a view tree.
    static func segmentedControls(in view: NSView) -> [NSSegmentedControl] {
        var found: [NSSegmentedControl] = []
        if let control = view as? NSSegmentedControl {
            found.append(control)
        }
        for subview in view.subviews {
            for inner in segmentedControls(in: subview) {
                found.append(inner)
            }
        }
        return found
    }

    /// Several lines pasted at once arrive whole, one date per line, in the
    /// binding. Pasted from a pasteboard of the test's own, read the way
    /// Paste reads the general one, so the person's clipboard is untouched.
    func testPastingSeveralLinesReachesTheBinding() throws {
        var typed: String = ""
        let binding: Binding<String> = Binding(get: { return typed }, set: { (text: String) in typed = text })
        let hosted = try LayoutAndSmallBehaviourTests.hostedBox(binding)
        defer {
            hosted.host.close()
        }
        let pasteboard: NSPasteboard = NSPasteboard(name: NSPasteboard.Name("LayoutAndSmallBehaviourTests-\(UUID().uuidString)"))
        defer {
            pasteboard.releaseGlobally()
        }
        let column: String = "Date\n2026-09-08\n2026-09-10\n\n2026-09-14"
        pasteboard.clearContents()
        pasteboard.setString(column, forType: .string)
        XCTAssertTrue(hosted.host.window.makeFirstResponder(hosted.box))
        XCTAssertTrue(hosted.box.readSelection(from: pasteboard, type: .string), "the box would not paste text")
        hosted.host.pump(0.1)
        XCTAssertEqual(hosted.box.string, column)
        XCTAssertEqual(typed, column, "the pasted lines did not reach the binding")
        XCTAssertEqual(typed.components(separatedBy: "\n").count, 5)
    }

    /// Undo and Redo inside the box change the binding as well as the box.
    func testUndoAndRedoInTheDatesBoxReachTheBinding() throws {
        var typed: String = ""
        let binding: Binding<String> = Binding(get: { return typed }, set: { (text: String) in typed = text })
        let hosted = try LayoutAndSmallBehaviourTests.hostedBox(binding)
        defer {
            hosted.host.close()
        }
        XCTAssertTrue(hosted.host.window.makeFirstResponder(hosted.box))
        // Pasted text already in the box, then a line typed: Undo takes the
        // typing back and leaves what was there, and Redo puts it back.
        hosted.box.string = "2026-09-08"
        binding.wrappedValue = "2026-09-08"
        hosted.box.setSelectedRange(NSRange(location: 10, length: 0))
        hosted.box.insertText("\n2026-09-10", replacementRange: NSRange(location: NSNotFound, length: 0))
        hosted.host.pump(0.1)
        XCTAssertEqual(typed, "2026-09-08\n2026-09-10")
        let undoManager: UndoManager = try XCTUnwrap(hosted.box.undoManager, "the box has no undo manager")
        XCTAssertTrue(undoManager.canUndo, "typing in the box left nothing to undo")

        undoManager.undo()
        hosted.host.pump(0.1)
        XCTAssertEqual(hosted.box.string, "2026-09-08", "Undo did not take back the typed line")
        XCTAssertEqual(typed, "2026-09-08", "Undo changed the box but not the binding")

        XCTAssertTrue(undoManager.canRedo)
        undoManager.redo()
        hosted.host.pump(0.1)
        XCTAssertEqual(hosted.box.string, "2026-09-08\n2026-09-10", "Redo did not put the typed line back")
        XCTAssertEqual(typed, "2026-09-08\n2026-09-10", "Redo changed the box but not the binding")
    }

    /// The box takes the focus when the sheet opens on it, and not when the
    /// route picker is moved off Typed and back onto it: the keyboard stays
    /// where it was (#997). Before, the new box took the focus as it was
    /// drawn, so arrowing from Upload to Typed pulled the keyboard out of
    /// the picker.
    func testChoosingTypedAgainLeavesTheFocusWhereItWas() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let host: TableHost = TableHost(
            SectionScheduleSheet(course: made.course, sectionNumber: 1), size: NSSize(width: 600, height: 620)
        )
        defer {
            host.close()
        }
        host.pump(0.4)
        let content: NSView = try XCTUnwrap(host.window.contentView)
        let firstBox: NSTextView = try XCTUnwrap(LayoutAndSmallBehaviourTests.textViews(in: content).first)
        XCTAssertTrue(host.window.firstResponder === firstBox, "the box does not have the focus as the sheet opens on it")
        let picker: NSSegmentedControl = try XCTUnwrap(LayoutAndSmallBehaviourTests.segmentedControls(in: content).first, "no route picker")
        XCTAssertEqual(picker.segmentCount, SectionScheduleSheet.Route.allCases.count)

        // The focus goes to the picker where it can take it (Keyboard
        // Navigation on); otherwise it is left on nothing in the sheet.
        if !host.window.makeFirstResponder(picker) {
            XCTAssertTrue(host.window.makeFirstResponder(nil))
        }
        let before: NSResponder? = host.window.firstResponder
        for segment in [1, 0] {
            picker.selectedSegment = segment
            _ = picker.sendAction(picker.action, to: picker.target)
            host.pump(0.3)
        }
        let boxes: [NSTextView] = LayoutAndSmallBehaviourTests.textViews(in: content)
        XCTAssertEqual(boxes.count, 1, "Typed is not showing its box again")
        let secondBox: NSTextView = try XCTUnwrap(boxes.first)
        XCTAssertFalse(secondBox === firstBox, "the route picker did not draw a new box (nothing was tested)")
        print("LayoutAndSmallBehaviourTests: after Upload and back to Typed the focus is on \(String(describing: host.window.firstResponder)), was \(String(describing: before))")
        XCTAssertFalse(host.window.firstResponder === secondBox, "choosing Typed again pulled the focus into the box")
        XCTAssertTrue(host.window.firstResponder === before, "the focus moved when Typed was chosen again")
    }

    /// The box inside Add Class, Make Room and Roll Over: with no class
    /// dates on file, each opens `SectionVerbSheet` on its Class Dates
    /// stage (`askForDatesFirst`), and that sheet's box takes the focus as
    /// it opens, and Tab and Shift-Tab leave it and type nothing.
    func testTheBoxInTheVerbSheetTakesTheFocusAndTabLeavesIt() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .classDates, course: made.course, sectionNumber: 1, title: "", item: .classDates
        )
        model.reason = AssistWording.datesForTheNextPage(noun: made.course.configuration.classNoun)
        let host: SheetHost = SheetHost(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}))
        defer {
            host.close()
        }
        let sheet: NSWindow = try XCTUnwrap(host.sheet, "the verb sheet did not open")
        let boxes: [NSTextView] = LayoutAndSmallBehaviourTests.textViews(in: try XCTUnwrap(sheet.contentView))
        XCTAssertEqual(boxes.count, 1, "the verb sheet's Class Dates stage should hold one dates box")
        let box: NSTextView = try XCTUnwrap(boxes.first)
        XCTAssertTrue(sheet.firstResponder === box, "the box does not have the focus as the verb sheet opens")
        box.insertText("2026-09-08", replacementRange: NSRange(location: NSNotFound, length: 0))

        box.keyDown(with: try LayoutAndSmallBehaviourTests.tabKey(shifted: false, in: sheet))
        host.pump(0.1)
        XCTAssertEqual(box.string, "2026-09-08", "Tab typed into the box")
        XCTAssertFalse(sheet.firstResponder === box, "Tab left the focus in the box")
        let afterTab: NSResponder? = sheet.firstResponder
        XCTAssertTrue(afterTab is NSText, "Tab went to \(String(describing: afterTab)), not to the Where these came from field")

        XCTAssertTrue(sheet.makeFirstResponder(box))
        box.keyDown(with: try LayoutAndSmallBehaviourTests.tabKey(shifted: true, in: sheet))
        host.pump(0.1)
        XCTAssertEqual(box.string, "2026-09-08", "Shift-Tab typed into the box")
        XCTAssertFalse(sheet.firstResponder === box, "Shift-Tab left the focus in the box")
    }

    // MARK: - The Settings panes' sizes (D42)

    /// Each pane is as tall as what it holds, so the window, which takes the
    /// chosen pane's size, is small for Preview and Obsidian and tall enough
    /// for Assistant. Before #997 every pane opened at 560 x 648. Every pane
    /// is measured and printed, Deploying with its Stopping section (#988)
    /// and Other Assistants included.
    func testEachSettingsPaneIsAsTallAsWhatItHolds() {
        let assistant: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: AssistantSettingsView(), width: SettingsPane.assistant.width)
        let preview: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: PreviewSettingsView(), width: SettingsPane.preview.width)
        let obsidian: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: ObsidianSettingsView(), width: SettingsPane.obsidian.width)
        let deploying: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: DeployingSettingsView(), width: SettingsPane.deploying.width)
        let otherAssistants: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: OtherAssistantsSettingsView(), width: SettingsPane.otherAssistants.width)
        print("LayoutAndSmallBehaviourTests: Settings panes' own heights: Assistant \(assistant.height), Preview \(preview.height), Obsidian \(obsidian.height), Deploying \(deploying.height), Other Assistants \(otherAssistants.height)")
        for size in [assistant, preview, obsidian, deploying, otherAssistants] {
            XCTAssertGreaterThan(size.height, 100, "a pane folded to nothing")
        }
        XCTAssertEqual(assistant.width, 650)
        XCTAssertEqual(preview.width, 540)
        XCTAssertEqual(obsidian.width, 580)
        XCTAssertEqual(deploying.width, 540)
        XCTAssertEqual(otherAssistants.width, 560)
        XCTAssertLessThan(preview.height, 300, "Preview is mostly empty space")
        XCTAssertLessThan(obsidian.height, 300, "Obsidian is mostly empty space")
        XCTAssertGreaterThan(assistant.height, preview.height + 100, "the panes share one height")
    }

    /// The whole Settings view takes the chosen pane's width and height,
    /// so the window opens at the size of the pane last used and changes
    /// with the pane (#1028). The tab bar's own edge is the same for every
    /// pane, so sizes are compared with the Preview pane's.
    func testTheSettingsViewIsTheSizeOfTheChosenPane() throws {
        // A store of the test's own, never the settings of the Plantoir
        // installed on this computer (#1270).
        let defaults: UserDefaults = TestDefaults.make()
        SettingsPane.select(.preview, in: defaults)
        let preview: NSSize = LayoutAndSmallBehaviourTests.settingsViewSize(choosingFrom: defaults)
        SettingsPane.select(.assistant, in: defaults)
        let assistant: NSSize = LayoutAndSmallBehaviourTests.settingsViewSize(choosingFrom: defaults)
        SettingsPane.select(.preview, in: defaults)
        let previewAgain: NSSize = LayoutAndSmallBehaviourTests.settingsViewSize(choosingFrom: defaults)
        print("LayoutAndSmallBehaviourTests: the Settings view is \(preview) on Preview and \(assistant) on Assistant")
        XCTAssertEqual(assistant.width - preview.width, 110, accuracy: 0.5, "the Settings view is not as wide as the chosen pane")
        XCTAssertGreaterThan(assistant.height, preview.height + 100, "the Settings view is not as tall as the chosen pane")
        XCTAssertEqual(previewAgain, preview, "coming back to a pane did not bring back its size")
    }

    /// The size the whole Settings view asks for, on the pane now chosen.
    static func settingsViewSize(choosingFrom defaults: UserDefaults) -> NSSize {
        let hostingView: NSHostingView = NSHostingView(rootView: PlantoirSettingsView(store: defaults))
        hostingView.layoutSubtreeIfNeeded()
        return hostingView.fittingSize
    }

    /// Every pane asks for a whole number of points in height. A window is
    /// whole points tall and rounds down, so the Obsidian pane, asking for
    /// 151.5 at its own width, came up half a point short of what it holds
    /// and kept a scroll bar (#1028, seen in the running app).
    func testEverySettingsPaneAsksForWholePoints() {
        let heights: [String: CGFloat] = [
            "General": LayoutAndSmallBehaviourTests.exactHeight(of: GeneralSettingsView(), width: SettingsPane.general.width),
            "Assistant": LayoutAndSmallBehaviourTests.exactHeight(of: AssistantSettingsView(), width: SettingsPane.assistant.width),
            "Preview": LayoutAndSmallBehaviourTests.exactHeight(of: PreviewSettingsView(), width: SettingsPane.preview.width),
            "Obsidian": LayoutAndSmallBehaviourTests.exactHeight(of: ObsidianSettingsView(), width: SettingsPane.obsidian.width),
            "Deploying": LayoutAndSmallBehaviourTests.exactHeight(of: DeployingSettingsView(), width: SettingsPane.deploying.width),
            "Backups": LayoutAndSmallBehaviourTests.exactHeight(of: BackupsSettingsView(), width: SettingsPane.backups.width),
            "Other Assistants": LayoutAndSmallBehaviourTests.exactHeight(of: OtherAssistantsSettingsView(), width: SettingsPane.otherAssistants.width),
            "a view 151.5 points tall": LayoutAndSmallBehaviourTests.exactHeight(of: Color.clear.frame(height: 151.5), width: 580),
        ]
        print("LayoutAndSmallBehaviourTests: exact heights \(heights)")
        for (name, height) in heights {
            // Backups is one row, 78 pt (#1063), and so is General (#851).
            XCTAssertGreaterThan(height, name == "Backups" || name == "General" ? 70 : 100, "\(name) folded to nothing")
            XCTAssertEqual(height, height.rounded(.up), "\(name) asks for part of a point")
        }
        XCTAssertEqual(heights["a view 151.5 points tall"], 152)
    }

    /// The height a pane asks for, before AppKit rounds it.
    static func exactHeight(of pane: some View, width: CGFloat) -> CGFloat {
        let controller: NSHostingController = NSHostingController(rootView: pane.settingsPaneFitsItsContent(width: width, tallest: 4000))
        controller.view.layoutSubtreeIfNeeded()
        return controller.sizeThatFits(in: NSSize(width: width, height: 4000)).height
    }

    /// At its own size the Assistant pane shows everything it holds without
    /// scrolling, where at 560 it scrolled.
    func testTheAssistantPaneDoesNotScrollAtItsOwnSize() throws {
        let size: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: AssistantSettingsView(), width: SettingsPane.assistant.width)
        let host: TableHost = TableHost(AssistantSettingsView().settingsPaneFitsItsContent(width: SettingsPane.assistant.width, tallest: 4000), size: size)
        defer {
            host.close()
        }
        host.pump(0.4)
        let scrollViews: [NSScrollView] = LayoutAndSmallBehaviourTests.scrollViews(in: try XCTUnwrap(host.window.contentView))
        XCTAssertFalse(scrollViews.isEmpty, "the pane's form has no scroll view to read")
        for scrollView in scrollViews {
            let held: CGFloat = scrollView.documentView?.frame.height ?? 0
            let shown: CGFloat = scrollView.contentView.bounds.height
            print("LayoutAndSmallBehaviourTests: Assistant pane at \(size) holds \(held) pt and shows \(shown) pt")
            XCTAssertLessThanOrEqual(held, shown + 1, "the Assistant pane scrolls at its own size \(size)")
        }
    }

    /// A pane taller than the screen allows is held to what it allows, and
    /// its form scrolls to its last control. The first version of #997 let
    /// the 674 pt Assistant pane run past a short screen (1280 x 800 with
    /// the Dock, or a scaled 1024 x 640) with no way to its bottom, where
    /// the last download's button (Download, or Remove…) is.
    func testATallPaneScrollsToItsLastControlOnAShortScreen() throws {
        let own: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: AssistantSettingsView(), width: SettingsPane.assistant.width)
        let tallest: CGFloat = 400
        XCTAssertGreaterThan(own.height, tallest + 100, "the Assistant pane is not tall enough to test this with")
        let held: NSSize = LayoutAndSmallBehaviourTests.fittedSize(of: AssistantSettingsView(), width: SettingsPane.assistant.width, tallest: tallest)
        print("LayoutAndSmallBehaviourTests: the Assistant pane, \(own.height) pt of content, is held to \(held.height) pt")
        XCTAssertEqual(held.height, tallest, accuracy: 1, "the pane is not held to what the screen allows")

        let host: TableHost = TableHost(AssistantSettingsView().settingsPaneFitsItsContent(width: SettingsPane.assistant.width, tallest: tallest), size: held)
        defer {
            host.close()
        }
        let title: String = "settings-pane-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.5)
        let scrollView: NSScrollView = try XCTUnwrap(
            LayoutAndSmallBehaviourTests.formScrollView(in: try XCTUnwrap(host.window.contentView)),
            "the pane's form has no scroll view"
        )
        let document: NSView = try XCTUnwrap(scrollView.documentView)
        let shown: CGFloat = scrollView.contentView.bounds.height
        print("LayoutAndSmallBehaviourTests: held at \(tallest) pt the form holds \(document.frame.height) pt and shows \(shown) pt")
        XCTAssertGreaterThan(document.frame.height, shown + 100, "the form does not hold more than it shows, so nothing scrolls")

        // To the end, as a teacher scrolls: the last control is then on show.
        var end: NSPoint = NSPoint(x: 0, y: 0)
        if document.isFlipped {
            end = NSPoint(x: 0, y: document.frame.height - shown)
        }
        document.scroll(end)
        host.pump(0.5)
        let visible: NSRect = document.visibleRect
        if document.isFlipped {
            XCTAssertEqual(visible.maxY, document.frame.height, accuracy: 1, "the form did not scroll to its end")
        } else {
            XCTAssertEqual(visible.minY, 0, accuracy: 1, "the form did not scroll to its end")
        }

        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(read.foundTheWindow, "the hosted window is not in the accessibility tree")
        let lastTier: AssistModelTier = try XCTUnwrap(AssistModelTier.allCases.last)
        let suffix: String = lastTier.rawValue.prefix(1).uppercased() + lastTier.rawValue.dropFirst()
        var lastControl: AccessibilityTree.Element?
        for prefix in ["assistantDownload", "assistantRemove", "assistantStopDownload"] {
            if let found = read.elements(identifiedAs: prefix + suffix).first {
                lastControl = found
            }
        }
        let control: AccessibilityTree.Element = try XCTUnwrap(lastControl, "the last download's button is not in the window after scrolling: \(read.described())")
        let windowFrame: CGRect = LayoutAndSmallBehaviourTests.topLeftFrame(of: host.window)
        print("LayoutAndSmallBehaviourTests: the last control \(control.identifier) at \(control.frame), window \(windowFrame)")
        XCTAssertTrue(windowFrame.contains(control.frame), "the last control \(control.identifier) is not on show after scrolling to the end")
    }

    /// What the cap allows on the short screens the review named. 1280 x
    /// 800 with the Dock shows about 705 pt; a scaled 1024 x 640 about
    /// 560 pt; on either the Assistant pane's 674 pt of content and the
    /// window around it do not fit, so the pane is held and scrolls.
    func testThePaneCapLeavesRoomForTheWindowAroundIt() {
        let laptop: CGFloat = SettingsPaneHeight.tallest(onScreenShowing: 705)
        let scaled: CGFloat = SettingsPaneHeight.tallest(onScreenShowing: 560)
        print("LayoutAndSmallBehaviourTests: pane cap \(laptop) pt at 705 visible, \(scaled) pt at 560 visible, \(SettingsPaneHeight.tallestOnTheShortestScreen(SettingsWindowPlacement.connectedScreens())) pt on this Mac's shortest screen")
        XCTAssertEqual(laptop + SettingsPaneHeight.windowChrome + SettingsPaneHeight.screenMargin * 2, 705, accuracy: 0.5)
        XCTAssertLessThan(scaled + SettingsPaneHeight.windowChrome, 560)
        XCTAssertLessThan(laptop, 674, "the Assistant pane would run off a 1280 x 800 screen")
        XCTAssertEqual(SettingsPaneHeight.tallest(onScreenShowing: 100), SettingsPaneHeight.fewest)
    }

    /// A laptop's 1280 x 800 screen with the Dock (705 pt visible) whose
    /// visible area starts at `corner`, and a tall 2560 x 1440 display
    /// (1415 pt visible) beside it.
    static func laptopScreen(at corner: NSPoint) -> SettingsScreenArea {
        return SettingsScreenArea(
            frame: NSRect(x: corner.x, y: corner.y - 70, width: 1280, height: 800),
            visibleFrame: NSRect(x: corner.x, y: corner.y, width: 1280, height: 705)
        )
    }

    static func tallScreen(at corner: NSPoint) -> SettingsScreenArea {
        return SettingsScreenArea(
            frame: NSRect(x: corner.x, y: corner.y, width: 2560, height: 1440),
            visibleFrame: NSRect(x: corner.x, y: corner.y, width: 2560, height: 1415)
        )
    }

    /// A window that is never shown, at the frame the unit host pins it to
    /// (every window sits beyond the displays there, `UnitTestHostWindows`),
    /// so the pretend displays are laid out around wherever that is.
    static func pinnedWindow() -> NSWindow {
        let window: NSWindow = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 400), styleMask: [.titled], backing: .buffered, defer: true)
        window.isReleasedWhenClosed = false
        return window
    }

    /// The cap comes from the Settings window's OWN screen (#997, D42, the
    /// second and third reviews): Settings left on the laptop while the
    /// main window is on a tall display gets the laptop's cap, smaller than
    /// the tall display's. The displays are handed in, the tall one first
    /// (where the menu bar is), and the placement chooses among them by
    /// where the window is; a placement that read the key window's screen,
    /// `NSScreen.main`, or the first display, gets another cap and fails.
    func testThePaneCapComesFromTheSettingsWindowsOwnScreen() {
        let center: NotificationCenter = NotificationCenter()
        let window: NSWindow = LayoutAndSmallBehaviourTests.pinnedWindow()
        let frame: NSRect = window.frame
        let laptop: SettingsScreenArea = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: frame.minX - 100, y: frame.minY - 100))
        let tall: SettingsScreenArea = LayoutAndSmallBehaviourTests.tallScreen(at: NSPoint(x: laptop.frame.maxX, y: laptop.frame.minY))
        let placement: SettingsWindowPlacement = SettingsWindowPlacement(center: center, screens: {
            return [tall, laptop]
        })
        let laptopsCap: CGFloat = SettingsPaneHeight.tallest(onScreenShowing: laptop.visibleFrame.height)
        let tallCap: CGFloat = SettingsPaneHeight.tallest(onScreenShowing: tall.visibleFrame.height)
        XCTAssertEqual(placement.tallest, laptopsCap, accuracy: 0.5, "before it has a window, the cap is not the shortest screen's")

        placement.watch(window)
        print("LayoutAndSmallBehaviourTests: Settings at \(window.frame) on the laptop \(laptop.frame): \(placement.tallest) pt, the tall display's cap \(tallCap) pt")
        XCTAssertEqual(placement.tallest, laptopsCap, accuracy: 0.5, "the cap is not the laptop's, where the Settings window is")
        XCTAssertLessThan(placement.tallest, tallCap)
        XCTAssertLessThan(placement.tallest + SettingsPaneHeight.windowChrome, laptop.visibleFrame.height)
    }

    /// The cap is worked out again when the Settings window's screen
    /// changes, and when a screen's visible area changes (the Dock shown
    /// or moved), each on the notification AppKit posts; another window's
    /// notification changes nothing. The window is across two displays
    /// side by side and the one holding most of it decides.
    func testThePaneCapFollowsTheWindowsScreenWhenItChanges() {
        let center: NotificationCenter = NotificationCenter()
        let window: NSWindow = LayoutAndSmallBehaviourTests.pinnedWindow()
        let frame: NSRect = window.frame
        // Most of the window on the tall display, to the laptop's right.
        var laptop: SettingsScreenArea = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: frame.minX + 100 - 1280, y: frame.minY - 100))
        var tall: SettingsScreenArea = LayoutAndSmallBehaviourTests.tallScreen(at: NSPoint(x: frame.minX + 100, y: laptop.frame.minY))
        let placement: SettingsWindowPlacement = SettingsWindowPlacement(center: center, screens: {
            return [tall, laptop]
        })
        placement.watch(window)
        XCTAssertEqual(placement.tallest, SettingsPaneHeight.tallest(onScreenShowing: 1415), accuracy: 0.5, "the cap is not the tall display's, which holds most of the window")

        // The displays rearranged so most of it is on the laptop.
        laptop = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: frame.maxX - 100 - 1280, y: frame.minY - 100))
        tall = LayoutAndSmallBehaviourTests.tallScreen(at: NSPoint(x: frame.maxX - 100, y: laptop.frame.minY))
        center.post(name: NSWindow.didChangeScreenNotification, object: window)
        XCTAssertEqual(placement.tallest, SettingsPaneHeight.tallest(onScreenShowing: 705), accuracy: 0.5, "the cap did not follow the window to the laptop's screen")

        // The Dock hidden: the laptop shows 775 pt.
        var shown: NSRect = laptop.visibleFrame
        shown.size.height = 775
        laptop.visibleFrame = shown
        center.post(name: NSApplication.didChangeScreenParametersNotification, object: nil)
        XCTAssertEqual(placement.tallest, SettingsPaneHeight.tallest(onScreenShowing: 775), accuracy: 0.5, "the cap did not follow the screen's visible area")

        let otherWindow: NSWindow = LayoutAndSmallBehaviourTests.pinnedWindow()
        laptop = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: frame.minX + 100 - 1280, y: frame.minY - 100))
        tall = LayoutAndSmallBehaviourTests.tallScreen(at: NSPoint(x: frame.minX + 100, y: laptop.frame.minY))
        center.post(name: NSWindow.didChangeScreenNotification, object: otherWindow)
        XCTAssertEqual(placement.tallest, SettingsPaneHeight.tallest(onScreenShowing: 775), accuracy: 0.5, "another window's move changed the Settings pane's cap")
    }

    /// The cap leaves room for the title area THIS window really has
    /// (#1025): another version of macOS may draw it shorter or taller than
    /// the 88 pt measured on macOS 26, so once the window is shown its own
    /// is read. Of the two windows here one has a title area shorter than
    /// that number and one taller; each gets a cap that, with its title
    /// area and the margins, fills the 705 pt exactly.
    func testThePaneCapLeavesRoomForTheTitleAreaTheWindowReallyHas() {
        for titleArea: CGFloat in [52, 120] {
            let center: NotificationCenter = NotificationCenter()
            let window: TitleAreaWindow = TitleAreaWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 400), styleMask: [.titled], backing: .buffered, defer: true)
            window.isReleasedWhenClosed = false
            window.titleArea = titleArea
            let frame: NSRect = window.frame
            let laptop: SettingsScreenArea = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: frame.minX - 100, y: frame.minY - 100))
            let placement: SettingsWindowPlacement = SettingsWindowPlacement(center: center, screens: {
                return [laptop]
            })
            placement.watch(window)
            XCTAssertLessThanOrEqual(placement.tallest, SettingsPaneHeight.tallest(onScreenShowing: 705), "before the window is shown, a title area without its pane buttons made the pane too tall")

            center.post(name: NSWindow.didBecomeKeyNotification, object: window)
            print("LayoutAndSmallBehaviourTests: title area \(titleArea) pt, cap \(placement.tallest) pt")
            XCTAssertEqual(placement.tallest + titleArea + SettingsPaneHeight.screenMargin * 2, 705, accuracy: 0.5, "the cap does not leave room for a title area of \(titleArea) pt")
        }
    }

    /// The title area is read off a real window as AppKit draws it: its
    /// frame less its content.
    func testTheTitleAreaIsTheWindowsFrameLessItsContent() {
        let window: NSWindow = LayoutAndSmallBehaviourTests.pinnedWindow()
        let content: NSRect = window.contentRect(forFrameRect: window.frame)
        XCTAssertGreaterThan(window.frame.height, content.height, "the window has no title bar, so this proves nothing")
        XCTAssertEqual(SettingsPaneHeight.titleArea(of: window), window.frame.height - content.height, accuracy: 0.5)
    }

    /// A window that says its title area is as tall as a test asks, as
    /// another version of macOS might draw it.
    final class TitleAreaWindow: NSWindow {

        // MARK: - Stored properties

        var titleArea: CGFloat = 0

        // MARK: - Computed properties

        override var contentLayoutRect: NSRect {
            return NSRect(x: 0, y: 0, width: frame.width, height: frame.height - titleArea)
        }
    }

    /// The origin rule, from the frames before and after a resize: a
    /// growing resize that pushes the bottom past the visible area moves
    /// the window up just far enough; a resize that did not grow it, or
    /// grew it with its bottom still on the screen, does not.
    func testOnlyAResizeThatGrewTheWindowPastTheBottomMovesIt() {
        let visible: NSRect = LayoutAndSmallBehaviourTests.laptopScreen(at: NSPoint(x: 0, y: 70)).visibleFrame
        let before: NSRect = NSRect(x: 100, y: 150, width: 560, height: 488)
        let grown: NSRect = NSRect(x: 100, y: 150 - 112, width: 560, height: 600)
        XCTAssertEqual(SettingsPaneHeight.originAfterResize(from: before, to: grown, visible: visible, shownAreas: [visible]), NSPoint(x: 100, y: 70))

        let grownOnScreen: NSRect = NSRect(x: 100, y: 150 - 50, width: 560, height: 538)
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: before, to: grownOnScreen, visible: visible, shownAreas: [visible]))

        let leftLow: NSRect = NSRect(x: 100, y: -100, width: 560, height: 300)
        let shrunk: NSRect = NSRect(x: 100, y: -50, width: 560, height: 250)
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: leftLow, to: shrunk, visible: visible, shownAreas: [visible]), "a resize that did not grow the window moved it")
        let leftLowAndGrown: NSRect = NSRect(x: 100, y: -300, width: 560, height: 500)
        XCTAssertEqual(SettingsPaneHeight.originAfterResize(from: leftLow, to: leftLowAndGrown, visible: visible, shownAreas: [visible]), NSPoint(x: 100, y: -100), "a window left low was not put back where the person left its bottom")

        let tallerThanTheScreen: NSRect = NSRect(x: 100, y: 150 - 412, width: 560, height: 900)
        let highest: NSPoint? = SettingsPaneHeight.originAfterResize(from: before, to: tallerThanTheScreen, visible: visible, shownAreas: [visible])
        XCTAssertEqual(highest?.y ?? 0, visible.maxY - 900, accuracy: 0.5, "the title bar was pushed above the screen")
    }

    /// The same rule across the screen (#1028): a wider pane that pushes
    /// the window's right edge out of sight moves it left just far enough,
    /// and nothing else moves it sideways.
    func testOnlyAWideningPastTheRightEdgeMovesTheWindowLeft() {
        let visible: NSRect = NSRect(x: 0, y: 70, width: 1280, height: 705)
        let before: NSRect = NSRect(x: 720, y: 300, width: 540, height: 300)
        let widened: NSRect = NSRect(x: 720, y: 300, width: 600, height: 300)
        XCTAssertEqual(SettingsPaneHeight.originAfterResize(from: before, to: widened, visible: visible, shownAreas: [visible]), NSPoint(x: 680, y: 300))

        // Taller as well, past the bottom: both edges come back at once.
        let widerAndTaller: NSRect = NSRect(x: 720, y: 0, width: 600, height: 600)
        XCTAssertEqual(SettingsPaneHeight.originAfterResize(from: before, to: widerAndTaller, visible: visible, shownAreas: [visible]), NSPoint(x: 680, y: 70))

        let withRoom: NSRect = NSRect(x: 400, y: 300, width: 540, height: 300)
        let widenedWithRoom: NSRect = NSRect(x: 400, y: 300, width: 600, height: 300)
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: withRoom, to: widenedWithRoom, visible: visible, shownAreas: [visible]), "a window with room to widen was moved")

        let leftFarRight: NSRect = NSRect(x: 900, y: 300, width: 600, height: 300)
        let narrowed: NSRect = NSRect(x: 900, y: 300, width: 540, height: 300)
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: leftFarRight, to: narrowed, visible: visible, shownAreas: [visible]), "a window that got narrower was moved")
        XCTAssertEqual(SettingsPaneHeight.originAfterResize(from: narrowed, to: leftFarRight, visible: visible, shownAreas: [visible]), NSPoint(x: 840, y: 300), "a window left past the right edge was not put back where the person left that edge")

        // A display beside this one shows the right edge, so nothing is hidden.
        let beside: NSRect = NSRect(x: 1280, y: 0, width: 1920, height: 1055)
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: before, to: widened, visible: visible, shownAreas: [visible, beside]), "a window whose right edge is on the next display was moved")
    }

    /// What a wider pane moved the window left by is given back when a
    /// narrower one is chosen, unless the person has moved the window
    /// since (#1028), as it is for height.
    func testAWindowMovedLeftGoesBackWhenTheNextPaneIsNarrower() {
        let visible: NSRect = NSRect(x: 0, y: 0, width: 1280, height: 900)
        let placed: NSRect = NSRect(x: 720, y: 300, width: 540, height: 300)
        let widened: NSRect = NSRect(x: 720, y: 100, width: 600, height: 500)
        var lift: SettingsWindowLift = SettingsWindowLift()
        for _ in 1...2 {
            XCTAssertEqual(lift.origin(afterResizeFrom: placed, to: widened, visible: visible, shownAreas: [visible]), NSPoint(x: 680, y: 100))
            let moved: NSRect = NSRect(x: 680, y: 100, width: 600, height: 500)
            let narrowed: NSRect = NSRect(x: 680, y: 300, width: 540, height: 300)
            XCTAssertEqual(lift.origin(afterResizeFrom: moved, to: narrowed, visible: visible, shownAreas: [visible]), NSPoint(x: 720, y: 300), "the window did not go back where the person put it")
        }

        XCTAssertNotNil(lift.origin(afterResizeFrom: placed, to: widened, visible: visible, shownAreas: [visible]))
        lift.personMovedTheWindow()
        let dragged: NSRect = NSRect(x: 500, y: 100, width: 600, height: 500)
        let narrowedAfter: NSRect = NSRect(x: 500, y: 300, width: 540, height: 300)
        XCTAssertNil(lift.origin(afterResizeFrom: dragged, to: narrowedAfter, visible: visible, shownAreas: [visible]), "the window went sideways after the person moved it")
    }

    /// A person's placement survives every pane change (#997, the fourth
    /// review): what a taller pane lifted the window by is given back when
    /// a shorter pane shrinks it, so the same pane lands in the same place
    /// each time. Before, Short at y = 30, Tall, Short again ended 451 pt
    /// higher; and a window left low at y = -120 went to -120 for the first
    /// Tall and to the visible bottom for the second.
    func testWhatATallerPaneLiftedIsGivenBackWhenItShrinks() {
        let visible: NSRect = NSRect(x: 0, y: 0, width: 1280, height: 900)
        let short: CGFloat = 300
        let tall: CGFloat = 781
        var lift: SettingsWindowLift = SettingsWindowLift()

        func paneChange(_ frame: NSRect, toHeight height: CGFloat) -> NSRect {
            let resized: NSRect = NSRect(x: frame.minX, y: frame.maxY - height, width: frame.width, height: height)
            if let origin = lift.origin(afterResizeFrom: frame, to: resized, visible: visible, shownAreas: [visible]) {
                return NSRect(origin: origin, size: resized.size)
            }
            return resized
        }

        let placed: NSRect = NSRect(x: 100, y: 30, width: 560, height: short)
        let tallOnce: NSRect = paneChange(placed, toHeight: tall)
        XCTAssertEqual(tallOnce.minY, 0, accuracy: 0.5, "the tall pane was not lifted onto the screen")
        let shortAgain: NSRect = paneChange(tallOnce, toHeight: short)
        XCTAssertEqual(shortAgain.minY, 30, accuracy: 0.5, "the short pane did not go back where the person put it")
        let tallTwice: NSRect = paneChange(shortAgain, toHeight: tall)
        XCTAssertEqual(tallTwice.minY, tallOnce.minY, accuracy: 0.5, "the same pane landed in two places")

        lift = SettingsWindowLift()
        let leftLow: NSRect = NSRect(x: 100, y: -120, width: 560, height: short)
        let lowTall: NSRect = paneChange(leftLow, toHeight: tall)
        XCTAssertEqual(lowTall.minY, -120, accuracy: 0.5)
        let lowShort: NSRect = paneChange(lowTall, toHeight: short)
        XCTAssertEqual(lowShort.minY, -120, accuracy: 0.5, "the short pane did not go back where the person left it")
        let lowTallTwice: NSRect = paneChange(lowShort, toHeight: tall)
        XCTAssertEqual(lowTallTwice.minY, -120, accuracy: 0.5, "the same pane landed in two places for a window left low")
    }

    /// Once the person moves the window, where it is is theirs: nothing
    /// lifted is given back on the next shrink. A move that kept the size
    /// is the person's; a pane change, which moves the origin AND changes
    /// the size, is not.
    func testAPersonsMoveClearsWhatWasLifted() {
        let visible: NSRect = NSRect(x: 0, y: 0, width: 1280, height: 900)
        var lift: SettingsWindowLift = SettingsWindowLift()
        let placed: NSRect = NSRect(x: 100, y: 30, width: 560, height: 300)
        let grown: NSRect = NSRect(x: 100, y: 30 - 481, width: 560, height: 781)
        XCTAssertNotNil(lift.origin(afterResizeFrom: placed, to: grown, visible: visible, shownAreas: [visible]))
        XCTAssertEqual(lift.owed, 451, accuracy: 0.5)

        let lifted: NSRect = NSRect(x: 100, y: 0, width: 560, height: 781)
        let dragged: NSRect = NSRect(x: 300, y: -40, width: 560, height: 781)
        XCTAssertTrue(SettingsPaneHeight.isThePersonsMove(from: lifted, to: dragged))
        XCTAssertFalse(SettingsPaneHeight.isThePersonsMove(from: placed, to: grown), "a pane change was taken for the person's move")
        XCTAssertFalse(SettingsPaneHeight.isThePersonsMove(from: lifted, to: lifted))
        lift.personMovedTheWindow()
        let shrunk: NSRect = NSRect(x: 300, y: -40 + 481, width: 560, height: 300)
        XCTAssertNil(lift.origin(afterResizeFrom: dragged, to: shrunk, visible: visible, shownAreas: [visible]), "a lift was given back after the person moved the window")
    }

    /// Two displays stacked: the upper one holds most of the window and its
    /// bottom hangs onto the lower one's visible area. A taller pane hides
    /// nothing there, so the window is not lifted (the fourth review found
    /// a 300 pt jump: y = 760, 500 tall, grown to y = 460, 800 tall, moved
    /// back to 760). The bottom counts as on show in ANY display's visible
    /// area.
    func testABottomOnTheDisplayBelowIsOnShow() {
        let lower: NSRect = NSRect(x: 0, y: 70, width: 1280, height: 730)
        let upper: NSRect = NSRect(x: 0, y: 800, width: 1920, height: 1055)
        let before: NSRect = NSRect(x: 200, y: 760, width: 560, height: 500)
        let after: NSRect = NSRect(x: 200, y: 460, width: 560, height: 800)
        XCTAssertTrue(SettingsPaneHeight.bottomIsShown(of: after, on: [upper, lower]))
        XCTAssertNil(SettingsPaneHeight.originAfterResize(from: before, to: after, visible: upper, shownAreas: [upper, lower]), "a window whose bottom is on the display below was lifted")

        // Beside the lower display, not over it: the bottom is out of sight.
        let besideTheLower: NSRect = NSRect(x: 1400, y: 460, width: 400, height: 800)
        XCTAssertFalse(SettingsPaneHeight.bottomIsShown(of: besideTheLower, on: [upper, lower]))
    }

    /// A shown window and a placement watching it, with one pretend display
    /// laid out around the window. In the unit host every window is pinned
    /// beyond the displays, at an origin worked out from its size that keeps
    /// its TOP edge where it was as it grows, as a taller pane does; so the
    /// window is shown where it is pinned and the display is laid around it,
    /// `bottomAboveTheVisibleArea` points below the window's bottom (a
    /// negative number puts the window's bottom below the visible area, as
    /// a person who left it low does). The window records each origin it is
    /// asked to move to. The real `didResizeNotification` and
    /// `didMoveNotification` are relayed to the placement's own center, so
    /// the test can post focus and screen changes without telling the whole
    /// host app that its screens changed.
    @MainActor
    final class ShownSettingsWindow {

        // MARK: - Stored properties

        let window: OriginRecordingWindow

        let placement: SettingsWindowPlacement

        let center: NotificationCenter = NotificationCenter()

        var relays: [NSObjectProtocol] = []

        let visible: NSRect

        // MARK: - Initializer

        init(bottomAboveTheVisibleArea: CGFloat) {
            window = OriginRecordingWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 400), styleMask: [.titled], backing: .buffered, defer: false)
            window.isReleasedWhenClosed = false
            window.animationBehavior = .none
            window.orderFrontRegardless()
            let frame: NSRect = window.frame
            let visibleArea: NSRect = NSRect(x: frame.minX - 200, y: frame.minY - bottomAboveTheVisibleArea, width: 1280, height: 705)
            visible = visibleArea
            let screen: SettingsScreenArea = SettingsScreenArea(
                frame: NSRect(x: visibleArea.minX, y: visibleArea.minY - 70, width: 1280, height: 800),
                visibleFrame: visibleArea
            )
            placement = SettingsWindowPlacement(center: center, screens: {
                return [screen]
            })
            for name in [NSWindow.didResizeNotification, NSWindow.didMoveNotification] {
                let relay: NSObjectProtocol = NotificationCenter.default.addObserver(forName: name, object: window, queue: nil) { [center] notification in
                    center.post(name: notification.name, object: notification.object)
                }
                relays.append(relay)
            }
            placement.watch(window)
            window.askedOrigins = []
        }

        // MARK: - Functions

        /// Resized by AppKit to `height`, keeping its top edge, as a pane
        /// change resizes the Settings window.
        func resize(toHeight height: CGFloat) {
            let frame: NSRect = window.frame
            window.setFrame(NSRect(x: frame.minX, y: frame.maxY - height, width: frame.width, height: height), display: false)
        }

        func close() {
            for relay in relays {
                NotificationCenter.default.removeObserver(relay)
            }
            window.close()
        }
    }

    /// A window that keeps every origin it is asked to move to. The unit
    /// host pins every window beyond the displays (`UnitTestHostWindows`),
    /// so the frame cannot show a move; the asked origin can.
    final class OriginRecordingWindow: NSWindow {

        // MARK: - Stored properties

        var askedOrigins: [NSPoint] = []

        // MARK: - Functions

        override func setFrameOrigin(_ point: NSPoint) {
            askedOrigins.append(point)
            super.setFrameOrigin(point)
        }
    }

    /// A shown Settings window on a screen, grown by a taller pane so its
    /// bottom runs past the visible area, is moved up onto it, just far
    /// enough: its bottom to the visible bottom.
    func testAGrowingResizeThatPushesTheBottomOffTheScreenMovesTheWindowUp() throws {
        let shown: ShownSettingsWindow = ShownSettingsWindow(bottomAboveTheVisibleArea: 100)
        defer {
            shown.close()
        }
        XCTAssertTrue(shown.window.isVisible, "the window is not shown, so nothing about the move is tested")
        XCTAssertEqual(shown.window.frame.minY - shown.visible.minY, 100, accuracy: 0.5)
        shown.resize(toHeight: 700)
        XCTAssertEqual(shown.window.frame.height, 700, accuracy: 0.5)
        print("LayoutAndSmallBehaviourTests: grown to \(shown.window.frame) on \(shown.visible), asked to move to \(shown.window.askedOrigins)")
        let moved: NSPoint = try XCTUnwrap(shown.window.askedOrigins.last, "a taller pane pushed the window's bottom off the screen and it was not moved")
        XCTAssertEqual(shown.window.askedOrigins.count, 1, "the window was moved more than once for one resize")
        XCTAssertEqual(moved.y, shown.visible.minY, accuracy: 0.5)
        XCTAssertEqual(moved.x, shown.window.frame.minX, accuracy: 0.5)
    }

    /// A Settings window the person left low, its bottom below the visible
    /// area, stays where they put it when it becomes key, when the screens
    /// change, and when it is resized without growing. (The second version
    /// moved it on every one of these, so it snapped back on every click.)
    func testAWindowThePersonLeftLowIsLeftAlone() {
        let shown: ShownSettingsWindow = ShownSettingsWindow(bottomAboveTheVisibleArea: -150)
        defer {
            shown.close()
        }
        XCTAssertTrue(shown.window.isVisible, "the window is not shown, so nothing about the move is tested")
        shown.center.post(name: NSWindow.didBecomeKeyNotification, object: shown.window)
        XCTAssertEqual(shown.window.askedOrigins, [], "a window left low was moved when it became key")
        shown.center.post(name: NSApplication.didChangeScreenParametersNotification, object: nil)
        XCTAssertEqual(shown.window.askedOrigins, [], "a window left low was moved when the screens changed")
        shown.center.post(name: NSWindow.didChangeScreenNotification, object: shown.window)
        XCTAssertEqual(shown.window.askedOrigins, [], "a window left low was moved when its screen changed")
        shown.resize(toHeight: 300)
        XCTAssertEqual(shown.window.frame.height, 300, accuracy: 0.5)
        XCTAssertEqual(shown.window.askedOrigins, [], "a window left low was moved by a resize that did not grow it")
    }

    /// A pane changed while Settings is closed (a course's Open Settings…
    /// asks for Deploying) resizes the window before it is shown again. It
    /// is kept on the screen then too (#1028).
    func testAPaneChangedWhileSettingsIsClosedKeepsTheWindowOnTheScreen() throws {
        let shown: ShownSettingsWindow = ShownSettingsWindow(bottomAboveTheVisibleArea: 100)
        defer {
            shown.close()
        }
        shown.center.post(name: NSWindow.didBecomeKeyNotification, object: shown.window)
        shown.window.orderOut(nil)
        XCTAssertFalse(shown.window.isVisible, "the window is still shown, so nothing about a closed one is tested")
        shown.resize(toHeight: 700)
        let moved: NSPoint = try XCTUnwrap(shown.window.askedOrigins.last, "a taller pane chosen while Settings was closed pushed its bottom off the screen and it was not moved")
        XCTAssertEqual(moved.y, shown.visible.minY, accuracy: 0.5)
    }

    /// Before it is shown for the first time the window has no place of the
    /// person's to keep: AppKit is still making it, so it is not moved.
    func testASettingsWindowNotYetShownIsNotMoved() {
        let shown: ShownSettingsWindow = ShownSettingsWindow(bottomAboveTheVisibleArea: 100)
        defer {
            shown.close()
        }
        shown.window.orderOut(nil)
        shown.resize(toHeight: 700)
        XCTAssertEqual(shown.window.askedOrigins, [], "a window not yet shown was moved")
    }
}
