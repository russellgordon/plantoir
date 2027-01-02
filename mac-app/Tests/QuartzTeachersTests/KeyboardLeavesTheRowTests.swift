import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The Tab key goes into a list's chosen row and out of it again, and
/// Shift+Tab goes back out, in every list whose rows hold a control (#1260).
///
/// AppKit links a chosen row's views in a ring of their own, so without
/// `KeepsTheKeyLoopWhole` the keyboard could not leave the row. Each list here
/// is the app's own, in a window off every display, walked with real key
/// presses. The Problems tab's walks are in `ProblemExplanationPaneTests`.
@MainActor
final class KeyboardLeavesTheRowTests: XCTestCase {

    // MARK: - Types

    /// Where the keyboard is, seen from the list.
    enum Place: String {
        case row
        case table
        case above
        case below
        /// The list's own scrolling area, which AppKit makes a stop.
        case scrollArea
        /// The list's scroll bar, which AppKit makes a stop on a Mac that
        /// always shows scroll bars (found 2027-01-01; it is not Plantoir's,
        /// and it was there before the helper).
        case scrollBar
        case nowhere
    }

    /// A list between two buttons, so there is somewhere to go either way.
    struct BetweenTwoButtons<Content: View>: View {

        // MARK: - Stored properties

        let list: Content

        // MARK: - Body

        var body: some View {
            VStack(spacing: 20) {
                Button("Before") {}
                list
                Button("After") {}
            }
            .padding()
        }
    }

    // MARK: - Stored properties

    var roots: [URL] = []
    var host: TableHost? = nil

    // MARK: - Set up

    override func setUp() async throws {
        try XCTSkipUnless(NSApp.isFullKeyboardAccessEnabled, "Keyboard navigation is off on this Mac")
    }

    override func tearDown() async throws {
        host?.close()
        host = nil
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - The sheets

    /// Publish Pages… and Hide Pages…: a unit's row, and a page's in it.
    func testThePagesToTick() throws {
        for publishing in [true, false] {
            let made = try AssistFixture.makeRunner(surface: .menu)
            roots.append(made.root)
            let model: SectionVerbSheetModel = TickToldTests.pagesModel(course: made.course, publishing: publishing)
            model.openGroups = [.group("unit 1")]
            let sheet: SectionVerbSheet = SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
            let shown: TableHost = TableHost(sheet, size: PageTablesSheetTests.fittingSize(of: sheet))
            host = shown
            XCTAssertEqual(try XCTUnwrap(shown.tables().first).numberOfRows, 5)
            try walk(shown, rows: [0, 2, 1], name: "pages to tick, publishing \(publishing)")

            // With the keyboard on a page's own box, Space ticks it once.
            let table: NSTableView = try XCTUnwrap(shown.tables().first)
            shown.select(row: 2, in: table)
            XCTAssertEqual(press(shift: false, in: shown, table: table, until: .row), [.row])
            let tickedBefore: Int = model.ticked.count
            shown.pressSpace()
            XCTAssertEqual(abs(model.ticked.count - tickedBefore), 1, "Space on the box, publishing \(publishing)")
            shown.close()
        }
    }

    /// The question at Deploy about classes dated later.
    func testTheLaterClasses() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        let model: SectionVerbSheetModel = try PageTablesSheetTests.laterClassesModel(course: made.course)
        let sheet: SectionVerbSheet = SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
        let shown: TableHost = TableHost(sheet, size: PageTablesSheetTests.fittingSize(of: sheet))
        host = shown
        try walk(shown, rows: [0, 1, 0], name: "later classes", hasSomethingAbove: false)
    }

    // MARK: - Course Settings and the New Course wizard

    /// Sidebar Visibility: two boxes in a row.
    func testSidebarVisibility() throws {
        let lists: ListBox = ListBox(["Tasks"], second: [])
        let list: some View = SidebarVisibilityTableView(
            allItems: ["Concepts", "Tasks", "Tests"], hidden: lists.binding, expandable: lists.secondBinding
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        try walk(shown, rows: [0, 2, 1], name: "sidebar visibility")
    }

    /// The folders that count for marks: a box, and beside one that must
    /// stay ticked only the button that says why.
    func testTheFoldersThatCount() throws {
        let members: ListBox = ListBox(["Tasks", "Tests"])
        let list: some View = MembershipToggleListView(
            title: "Marks", removalTrail: RemovalTrail.inCourseSettings(courseCode: "SNC4M", list: .marks),
            allItems: ["Concepts", "Tasks", "Tests"], members: members.binding,
            protection: { (folder: String) in
                return folder == "Tasks" ? .blocked(reason: "It is needed.") : .ordinary
            }
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        try walk(shown, rows: [0, 1, 2], name: "folders that count")
    }

    /// The course's folders: a rename pencil in each row, and the button that
    /// says why one cannot be removed. Shift+Tab from below comes back to the
    /// list, and not first to its row as in the other lists; Tab goes into it.
    func testTheCoursesFolders() throws {
        let folders: ListBox = ListBox(["All Classes", "Tasks", "Tests"])
        let list: some View = StringListEditorView(
            title: "Per-section folders",
            removalTrail: RemovalTrail.inCourseSettings(courseCode: "SNC4M", list: .perSectionFolders),
            items: folders.binding,
            protection: { (folder: String) in
                return folder == "All Classes" ? .blocked(reason: "It is needed.") : .ordinary
            },
            onRename: { (_: String, _: String) async -> RenameResult in
                return .renamed("")
            }
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        try walk(shown, rows: [1, 0, 2], name: "the course's folders", comesBackInto: .table)
    }

    /// My Progress's headings: a row holds a control only while it is being
    /// renamed, and then it is the box typed in.
    func testAHeadingBeingRenamed() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        made.course.configuration.includesMyProgress = true
        made.course.configuration.successCriteriaHeadings = ["First", "Second", "Third"]
        for forward in [true, false] {
            let list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()
            let shown: TableHost = TableHost(
                BetweenTwoButtons(list: MyProgressUnderTest(course: made.course, session: CourseSettingsSession(), list: list)),
                size: NSSize(width: 600, height: 560)
            )
            host = shown
            let table: NSTableView = try XCTUnwrap(shown.tables().first)
            shown.select(row: 1, in: table)
            list.rename("Second", in: made.course)
            shown.pump()
            XCTAssertEqual(place(in: shown, table: table), .row, "the box has the keyboard")
            let end: Place = forward ? .below : .above
            let passed: [Place] = press(shift: !forward, in: shown, table: table, until: end)
            XCTAssertEqual(passed.last, end, "renaming a heading, forward \(forward): \(said(passed))")
            shown.close()
        }
    }

    // MARK: - Space on a row's second control

    /// Space on the Expandable box ticks that box, and Hide stays as it was.
    func testSpaceOnTheExpandableBoxIsItsOwn() throws {
        let lists: ListBox = ListBox(["Tasks"], second: [])
        let list: some View = SidebarVisibilityTableView(
            allItems: ["Concepts", "Tasks", "Tests"], hidden: lists.binding, expandable: lists.secondBinding
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        try goToTheSecondControl(ofRow: 0, in: shown)
        shown.pressSpace()
        XCTAssertEqual(lists.names, ["Tasks"], "Space on Expandable changed Hide")
        XCTAssertEqual(lists.secondNames, ["Concepts"], "Space on Expandable did not tick it")
    }

    /// Space on a unit's triangle opens or closes the unit, and ticks nothing.
    func testSpaceOnAUnitsTriangleIsItsOwn() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        let model: SectionVerbSheetModel = TickToldTests.pagesModel(course: made.course, publishing: true)
        model.openGroups = [.group("unit 1")]
        let sheet: SectionVerbSheet = SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
        let shown: TableHost = TableHost(sheet, size: PageTablesSheetTests.fittingSize(of: sheet))
        host = shown
        let tickedBefore: Set<String> = model.ticked
        let table: NSTableView = try XCTUnwrap(shown.tables().first)
        shown.select(row: 0, in: table)
        // The triangle stands before the box or after it: whichever is a button.
        var triangle: NSButton? = nil
        for _ in 1...2 where triangle == nil {
            shown.press(keyCode: 48, characters: "\t")
            if let button = shown.window.firstResponder as? NSButton, !button.allowsMixedState {
                triangle = button
            }
        }
        XCTAssertNotNil(triangle, "the unit's row has no second stop")
        shown.pressSpace()
        XCTAssertEqual(model.ticked, tickedBefore, "Space on the triangle ticked the unit")
        XCTAssertEqual(model.openGroups, [], "Space on the triangle did not close the unit")
    }

    /// Space on "Why … can't be unticked" presses that button. What it does is
    /// taken out first: it would open a popover on the display.
    func testSpaceOnTheWhyButtonIsItsOwn() throws {
        let members: ListBox = ListBox(["Tasks", "Tests"])
        let list: some View = MembershipToggleListView(
            title: "Marks", removalTrail: RemovalTrail.inCourseSettings(courseCode: "SNC4M", list: .marks),
            allItems: ["Concepts", "Tasks", "Tests"], members: members.binding,
            protection: { (folder: String) in
                return folder == "Tasks" ? .blocked(reason: "It is needed.") : .ordinary
            }
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        let table: NSTableView = try XCTUnwrap(shown.tables().first)
        shown.select(row: 1, in: table)
        shown.press(keyCode: 48, characters: "\t")
        let why: NSButton = try XCTUnwrap(shown.window.firstResponder as? NSButton)
        let presses: PressCounter = PressCounter()
        why.target = presses
        why.action = #selector(PressCounter.pressed(_:))
        shown.pressSpace()
        XCTAssertEqual(presses.count, 1, "Space did not press the button")
        XCTAssertEqual(members.names, ["Tasks", "Tests"])
    }

    // MARK: - The helper

    /// What puts the links right is never a stop itself, and a screen reader
    /// is given nothing of it.
    func testTheHelperIsNoStopAndIsNotRead() throws {
        let lists: ListBox = ListBox(["Tasks"], second: [])
        let list: some View = SidebarVisibilityTableView(
            allItems: ["Concepts", "Tasks", "Tests"], hidden: lists.binding, expandable: lists.secondBinding
        )
        let shown: TableHost = TableHost(BetweenTwoButtons(list: list))
        host = shown
        let helper: KeyLoopPlace = try XCTUnwrap(self.helper(in: try XCTUnwrap(shown.window.contentView)))
        XCTAssertFalse(helper.acceptsFirstResponder)
        XCTAssertFalse(helper.canBecomeKeyView)
        XCTAssertFalse(helper.isAccessibilityElement())
        shown.select(row: 0, in: try XCTUnwrap(shown.tables().first))
        for shift in [false, true] {
            for _ in 1...10 {
                if shift {
                    shown.press(keyCode: 48, characters: "\u{19}", modifiers: .shift)
                } else {
                    shown.press(keyCode: 48, characters: "\t")
                }
                XCTAssertFalse(shown.window.firstResponder === helper)
            }
        }
    }

    // MARK: - Helpers

    func helper(in view: NSView) -> KeyLoopPlace? {
        if let helper = view as? KeyLoopPlace {
            return helper
        }
        for child in view.subviews {
            if let helper = self.helper(in: child) {
                return helper
            }
        }
        return nil
    }

    func goToTheSecondControl(ofRow row: Int, in shown: TableHost) throws {
        let table: NSTableView = try XCTUnwrap(shown.tables().first)
        shown.select(row: row, in: table)
        shown.press(keyCode: 48, characters: "\t")
        let first: NSResponder? = shown.window.firstResponder
        shown.press(keyCode: 48, characters: "\t")
        XCTAssertEqual(place(in: shown, table: table), .row)
        XCTAssertFalse(shown.window.firstResponder === first, "the row has one stop")
    }

    /// For each row in turn, chosen as a click chooses it: Tab goes into the
    /// row, and on to what stands below the list; Shift+Tab from there comes
    /// back into the row (or to the list, `comesBackInto`), then to the list,
    /// then to what stands above it.
    /// With nothing above it, Shift+Tab goes round to the window's last control.
    func walk(_ shown: TableHost, rows: [Int], name: String, hasSomethingAbove: Bool = true, comesBackInto: Place = .row) throws {
        let table: NSTableView = try XCTUnwrap(shown.tables().first)
        for row in rows {
            shown.select(row: row, in: table)
            let onward: [Place] = press(shift: false, in: shown, table: table, until: .below)
            XCTAssertEqual(onward.first, .row, "\(name), row \(row): Tab from the list, \(said(onward))")
            XCTAssertEqual(onward.last, .below, "\(name), row \(row): Tab never leaves, \(said(onward))")

            let end: Place = hasSomethingAbove ? .above : .below
            var back: [Place] = press(shift: true, in: shown, table: table, until: comesBackInto)
            XCTAssertEqual(back.last, comesBackInto, "\(name), row \(row): Shift+Tab from below, \(said(back))")
            if comesBackInto == .table {
                XCTAssertEqual(press(shift: false, in: shown, table: table, until: .row), [.row])
            } else {
                XCTAssertFalse(back.contains(.table), "\(name), row \(row): the list came before its row, \(said(back))")
            }
            back = press(shift: true, in: shown, table: table, until: end)
            XCTAssertEqual(back.last, end, "\(name), row \(row): Shift+Tab never leaves, \(said(back))")
            XCTAssertTrue(back.contains(.table), "\(name), row \(row): Shift+Tab passes the list by, \(said(back))")
            print("WALKED \(name), row \(row): Tab \(said(onward)); Shift+Tab \(said(back))")
        }
    }

    /// Presses Tab or Shift+Tab until the keyboard is at `end`, twelve times
    /// at most, and gives every place it was.
    func press(shift: Bool, in shown: TableHost, table: NSTableView, until end: Place) -> [Place] {
        var places: [Place] = []
        for _ in 1...12 where places.last != end {
            if shift {
                shown.press(keyCode: 48, characters: "\u{19}", modifiers: .shift)
            } else {
                shown.press(keyCode: 48, characters: "\t")
            }
            places.append(place(in: shown, table: table))
        }
        return places
    }

    func place(in shown: TableHost, table: NSTableView) -> Place {
        guard let focused = shown.window.firstResponder as? NSView else {
            return .nowhere
        }
        if focused === table {
            return .table
        }
        if focused.isDescendant(of: table) {
            return .row
        }
        if focused === table.enclosingScrollView || focused === table.enclosingScrollView?.contentView {
            return .scrollArea
        }
        if focused is NSScroller && focused.superview === table.enclosingScrollView {
            return .scrollBar
        }
        print("KEYBOARD at a \(type(of: focused))")
        let list: NSView = table.enclosingScrollView ?? table
        let listFrame: NSRect = list.convert(list.bounds, to: nil)
        let middle: CGFloat = focused.convert(focused.bounds, to: nil).midY
        if middle >= listFrame.maxY {
            return .above
        }
        if middle <= listFrame.minY {
            return .below
        }
        return .nowhere
    }

    func said(_ places: [Place]) -> String {
        var words: [String] = []
        for place in places {
            words.append(place.rawValue)
        }
        return words.joined(separator: ", ")
    }
}

/// Counts presses of a button whose own action must not run.
@MainActor
final class PressCounter: NSObject {

    // MARK: - Stored properties

    var count: Int = 0

    // MARK: - Functions

    @objc func pressed(_ sender: Any?) {
        count += 1
    }
}
