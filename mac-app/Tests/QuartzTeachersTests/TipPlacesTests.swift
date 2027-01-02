import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Each tip at its place (#851), drawn by the app's own views in a window
/// off the screen, and read as VoiceOver reads it. What decides whether a tip
/// comes is `TipsContractTests`'; this is where it comes, that it stays, and
/// what takes it away.
@MainActor
final class TipPlacesTests: XCTestCase {

    // MARK: - Types

    /// What a test's window shows, changed as the teacher changes it.
    @Observable
    final class Shown {

        // MARK: - Stored properties

        var tabs: [(tab: Int, title: String)] = [(tab: 1, title: "Website"), (tab: 2, title: "Coverage")]
        var page: Bool = true
        var sheet: Bool = false
        var words: String = ""
        var boxHasFocus: Bool = false
        var columns: NavigationSplitViewVisibility = .detailOnly
    }

    /// The foot of the sidebar in a split view, as the main window has it.
    struct SplitPage: View {

        // MARK: - Stored properties

        @Bindable var shown: Shown

        // MARK: - Body

        var body: some View {
            NavigationSplitView(columnVisibility: $shown.columns) {
                VStack {
                    Spacer()
                    TipsAtTheFootOfTheSidebar()
                }
            } detail: {
                Color.white
            }
        }
    }

    /// Has no split view until it is laid out, and then one whose sidebar is
    /// hidden: what a window of SwiftUI's does as it opens (measured).
    final class MakesAHiddenSidebarWhenLaidOut: NSView {

        // MARK: - Stored properties

        private var controller: NSSplitViewController?

        // MARK: - Functions

        override func layout() {
            super.layout()
            if controller != nil {
                return
            }
            let made: NSSplitViewController = NSSplitViewController()
            let sidebar: NSSplitViewItem = NSSplitViewItem(sidebarWithViewController: MakesAHiddenSidebarWhenLaidOut.page())
            sidebar.isCollapsed = true
            made.addSplitViewItem(sidebar)
            made.addSplitViewItem(NSSplitViewItem(viewController: MakesAHiddenSidebarWhenLaidOut.page()))
            controller = made
            addSubview(made.view)
        }

        private static func page() -> NSViewController {
            let page: NSViewController = NSViewController()
            page.view = NSView(frame: NSRect(x: 0, y: 0, width: 200, height: 200))
            return page
        }
    }

    /// Hears a notification until it is stopped.
    @MainActor
    final class NotificationWatcher: NSObject {

        // MARK: - Stored properties

        private let heard: (Notification) -> Void

        // MARK: - Initializer

        init(_ name: Notification.Name, heard: @escaping (Notification) -> Void) {
            self.heard = heard
            super.init()
            NotificationCenter.default.addObserver(self, selector: #selector(hear(_:)), name: name, object: nil)
        }

        // MARK: - Functions

        @objc func hear(_ notification: Notification) {
            heard(notification)
        }

        func stop() {
            NotificationCenter.default.removeObserver(self)
        }
    }

    /// The tab bar both detail pages use, with a tip at its second tab.
    struct TabPage: View {

        // MARK: - Stored properties

        @Bindable var shown: Shown
        let tip: PlantoirTip
        @FocusState private var boxIsFocused: Bool

        // MARK: - Initializer

        init(shown: Shown, tip: PlantoirTip) {
            self.shown = shown
            self.tip = tip
        }

        // MARK: - Body

        var body: some View {
            VStack {
                if shown.page {
                    DetailTabs(
                        tabs: shown.tabs, selection: .constant(1), name: "EXC2O Section 1", identifier: "tabsUnderTest",
                        tabWithATip: (tab: 2, tip: tip)
                    )
                }
                TextField("A box on the page", text: $shown.words)
                    .focused($boxIsFocused)
                    .onChange(of: boxIsFocused) {
                        shown.boxHasFocus = boxIsFocused
                    }
                Spacer()
            }
            .sheet(isPresented: $shown.sheet) {
                Text("A sheet").frame(width: 200, height: 100)
            }
        }
    }

    /// A button on a window's toolbar, as the section's are.
    struct ToolbarPage: View {

        // MARK: - Stored properties

        let tip: PlantoirTip

        // MARK: - Body

        var body: some View {
            Color.white
                .toolbar {
                    ToolbarItem(placement: .primaryAction) {
                        Button("Open", systemImage: "globe") {}
                            .accessibilityIdentifier("toolbarButtonUnderTest")
                            .tipPlace(tip)
                    }
                }
        }
    }

    /// Which course's section a window shows.
    @Observable
    final class ShownCourse {

        // MARK: - Stored properties

        var window: SubjectTips.Window

        // MARK: - Initializer

        init(code: String) {
            window = SubjectTips.Window(
                courseCode: code, classPageScheme: .unitDay, isKeptForReference: false,
                locale: "en-US", selected: .section, obsidianIsInstalled: true
            )
        }
    }

    /// Open in Obsidian as the section's toolbar has it: the handout tip's
    /// place, and the place of the course's own tip.
    struct ObsidianButtonPage: View {

        // MARK: - Stored properties

        let shown: ShownCourse

        // MARK: - Body

        var body: some View {
            Color.white
                .toolbar {
                    ToolbarItem(placement: .primaryAction) {
                        Button("Open in Obsidian", systemImage: "square.and.pencil") {}
                            .tipPlace(.printAPageAsAHandout)
                            .subjectTipPlace(in: shown.window)
                    }
                }
        }
    }

    // MARK: - Stored properties

    /// Made in `setUp`, so the store belongs to the test that is running.
    var suiteName: String = ""
    let folder: URL = FileManager.default.temporaryDirectory
        .appendingPathComponent("tip-places-\(UUID().uuidString)", isDirectory: true)
    var screens: [ScreenUnderTest] = []
    var fixtures: [URL] = []

    /// The window the teacher is at; nil for whichever is frontmost, since no
    /// window of a test is ever the key window.
    var windowInFront: NSWindow?

    // MARK: - Functions

    override func setUp() async throws {
        useThrowawayTrail(prefix: "tip-places-trail")
        suiteName = TestDefaults.makeStoreName()
        UndoJournalLocation.folderOverride = folder
    }

    override func tearDown() async throws {
        for screen in screens {
            screen.close()
        }
        UndoJournalLocation.folderOverride = nil
        for made in fixtures + [folder] {
            try? FileManager.default.removeItem(at: made)
        }
        TestDefaults.removeStore(named: suiteName)
    }

    /// A model for which `tip` alone is left to see, or for which nothing is
    /// seen.
    func model(
        leaving tip: PlantoirTip?, newTeacher: Bool = false,
        isUsedInPages: @escaping @Sendable (PageUses.Reading) async -> Bool = PageUses.isUsedReadOffTheMainThread
    ) throws -> TipsModel {
        let defaults: UserDefaults = TestDefaults.open(.suite(name: suiteName))
        defaults.set(newTeacher ? "2.0.0" : "1.9.0", forKey: TipsModel.firstReleaseKey)
        defaults.removeObject(forKey: TipsModel.lastShownKey)
        var seen: [String] = []
        for other in PlantoirTip.allCases {
            if let tip, other != tip {
                seen.append(other.rawValue)
            }
        }
        defaults.set(seen, forKey: TipsModel.seenKey)
        let store: PreferenceStore = .suite(name: suiteName)
        return TipsModel(
            store: store, settings: AppSettings(store: store, windows: { UndoMenuWindows.none }),
            runningRelease: "2.0.0", heldForThisRun: false,
            isInFront: { [weak self] (window: NSWindow) in
                guard let front = self?.windowInFront else {
                    return self?.isAScreen(window) ?? false
                }
                return window === front
            },
            isUsedInPages: isUsedInPages
        )
    }

    /// Shows `view` in a window of its own, with its workspace and its tips.
    func show(_ view: some View, workspace: WorkspaceModel, model: TipsModel) -> ScreenUnderTest {
        let screen: ScreenUnderTest = ScreenUnderTest(showing: view.environment(workspace).environment(model))
        screens.append(screen)
        workspace.window = screen.window
        model.askSoon()
        return screen
    }

    /// Whether this is a test's own window, not a popover or the host's.
    func isAScreen(_ window: NSWindow) -> Bool {
        for screen in screens {
            if screen.window === window {
                return true
            }
        }
        return false
    }

    func emptyWorkspace() -> WorkspaceModel {
        return WorkspaceModel(defaults: TestDefaults.make())
    }

    func tree(_ screen: ScreenUnderTest) -> AccessibilityTree {
        // A page with a subtitle, as the course's settings have, is read by
        // the two together.
        return AccessibilityTree(ofWindowTitled: screen.window.accessibilityTitle() ?? screen.window.title)
    }

    func isDrawn(_ tip: PlantoirTip, on screen: ScreenUnderTest) -> Bool {
        return !tree(screen).elements(identifiedAs: "tip-\(tip.rawValue)").isEmpty
    }

    /// Waits for the tip, and checks VoiceOver has its words.
    func assertDrawnAndRead(
        _ tip: PlantoirTip, on screen: ScreenUnderTest, file: StaticString = #filePath, line: UInt = #line
    ) {
        screen.wait("\(tip.rawValue) is drawn", file: file, line: line) {
            return isDrawn(tip, on: screen)
        }
        let read: String = tree(screen).described()
        XCTAssertTrue(read.contains(tip.title), "VoiceOver has no title:\n\(read)", file: file, line: line)
        XCTAssertTrue(read.contains(tip.text), "VoiceOver has no text:\n\(read)", file: file, line: line)
    }

    /// Lets everything already asked for happen, for a check that nothing
    /// came.
    func settle() {
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.5))
    }

    // MARK: - Tests: the sidebar

    /// The real sidebar over a real working folder.
    func sidebar(_ model: TipsModel) throws -> (screen: ScreenUnderTest, workspace: WorkspaceModel, courseCode: String) {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        fixtures.append(made.root)
        let workspace: WorkspaceModel = emptyWorkspace()
        workspace.chooseWorkspace(at: made.root)
        let screen: ScreenUnderTest = show(SidebarView(), workspace: workspace, model: model)
        return (screen: screen, workspace: workspace, courseCode: made.course.code)
    }

    func testTheNewTeachersTipIsAtTheAddButton() throws {
        let model: TipsModel = try model(leaving: nil, newTeacher: true)
        let made = try sidebar(model)
        assertDrawnAndRead(.newToPlantoir, on: made.screen)
        XCTAssertEqual(model.showing, .newToPlantoir)
    }

    func testTheHelpTipIsAtTheFootOfTheSidebar() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let made = try sidebar(model)
        assertDrawnAndRead(.findAnswersInHelp, on: made.screen)
        let read: AccessibilityTree = tree(made.screen)
        let tip: CGRect = try XCTUnwrap(read.elements(identifiedAs: "tip-findAnswersInHelp").first).frame
        let button: CGRect = try XCTUnwrap(read.elements(identifiedAs: "addCourseButton").first).frame
        let lastRow: CGRect = try XCTUnwrap(read.elements(withRole: "AXRow").last).frame
        XCTAssertLessThanOrEqual(tip.maxY, button.minY, "above + and −: \(tip) \(button)")
        XCTAssertGreaterThanOrEqual(tip.minY, lastRow.maxY - 1, "under the courses, not over them: \(tip) \(lastRow)")
    }

    /// Only while a section is selected, and it goes when none is.
    func testTheReviseTipComesWithASectionAndGoesWithIt() throws {
        let model: TipsModel = try model(leaving: .revisePagesWithAnAssistant)
        let made = try sidebar(model)
        settle()
        XCTAssertNil(model.showing, "no section is selected")
        made.workspace.selection = .section(made.courseCode, 1)
        assertDrawnAndRead(.revisePagesWithAnAssistant, on: made.screen)
        made.workspace.selection = .course(made.courseCode)
        made.screen.wait("the tip goes with its place") {
            return model.showing == nil && !isDrawn(.revisePagesWithAnAssistant, on: made.screen)
        }
    }

    // MARK: - Tests: the tabs

    /// Both tabs' tips. Where a popover lands is not asked: AppKit moves one
    /// whose window is off every screen. `testWhereTheTabIs` has the point.
    func testATabsTipIsAtItsTab() throws {
        for tip in [PlantoirTip.planYourUnits, PlantoirTip.seeWhatYourCourseCovers] {
            let model: TipsModel = try model(leaving: tip)
            let screen: ScreenUnderTest = show(TabPage(shown: Shown(), tip: tip), workspace: emptyWorkspace(), model: model)
            assertDrawnAndRead(tip, on: screen)
        }
    }

    /// `DetailTabs` points at the middle of the tab wherever it is, and at
    /// none that is not in the bar.
    func testWhereTheTabIs() {
        let three: DetailTabs<Int> = DetailTabs(
            tabs: [(tab: 1, title: "a"), (tab: 2, title: "b"), (tab: 3, title: "c")], selection: .constant(1),
            name: "x", identifier: "x", tabWithATip: (tab: 3, tip: .planYourUnits)
        )
        XCTAssertEqual(three.pointOfTheTip.x, 5.0 / 6.0, accuracy: 0.001)
        XCTAssertEqual(three.pointOfTheTip.y, 1)
        let without: DetailTabs<Int> = DetailTabs(
            tabs: [(tab: 1, title: "a")], selection: .constant(1),
            name: "x", identifier: "x", tabWithATip: (tab: 2, tip: .planYourUnits)
        )
        XCTAssertNil(without.positionOfTheTip)
    }

    func testNoTipWhileItsTabIsNotInTheBarAndItGoesWithTheTab() throws {
        let model: TipsModel = try model(leaving: .seeWhatYourCourseCovers)
        let shown: Shown = Shown()
        shown.tabs = [(tab: 1, title: "Website")]
        let screen: ScreenUnderTest = show(
            TabPage(shown: shown, tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        settle()
        XCTAssertNil(model.showing)
        XCTAssertFalse(model.seen.contains(PlantoirTip.seeWhatYourCourseCovers.rawValue), "it still comes in its turn")
        shown.tabs = [(tab: 1, title: "Website"), (tab: 2, title: "Coverage")]
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        shown.tabs = [(tab: 1, title: "Website")]
        screen.wait("the tip goes with its tab") {
            return model.showing == nil
        }
    }

    // MARK: - Tests: the toolbar

    /// The model shows the tip at a button on a window's toolbar, so the
    /// button's place is told and is in this window. Whether it is DRAWN is
    /// not asked: AppKit puts up no popover from the toolbar of a window off
    /// every screen (measured). On screen it does: the notes' picture.
    func testTheToolbarsTipsAreAtTheirButtons() throws {
        for tip in [PlantoirTip.printAPageAsAHandout, PlantoirTip.seeTheWebsiteInYourFolder] {
            let model: TipsModel = try model(leaving: tip)
            let workspace: WorkspaceModel = emptyWorkspace()
            let screen: ScreenUnderTest = ScreenUnderTest(showing: EmptyView())
            screens.append(screen)
            let host: NSHostingView = NSHostingView(
                rootView: ToolbarPage(tip: tip).environment(workspace).environment(model)
            )
            host.sceneBridgingOptions = [.toolbars]
            screen.window.contentView = host
            workspace.window = screen.window
            windowInFront = screen.window
            model.askSoon()
            screen.wait("the tip is at the button on the toolbar") {
                return model.showing == tip && model.placeShowing != nil
            }
        }
    }

    // MARK: - Tests: one after the other

    /// 237.1: the first alone, and when it is closed the one about turning
    /// tips off opens in the same place, at once. Nothing follows that one.
    func assertOneAfterTheOther(
        _ first: PlantoirTip, on screen: ScreenUnderTest, model: TipsModel,
        file: StaticString = #filePath, line: UInt = #line
    ) throws {
        assertDrawnAndRead(first, on: screen, file: file, line: line)
        XCTAssertFalse(isDrawn(.tipsCanBeTurnedOff, on: screen), "never two at once", file: file, line: line)
        XCTAssertFalse(model.seen.contains(PlantoirTip.tipsCanBeTurnedOff.rawValue), file: file, line: line)
        let place: UUID = try XCTUnwrap(model.placeShowing, file: file, line: line)
        try pressClose(of: first, on: screen)
        assertDrawnAndRead(.tipsCanBeTurnedOff, on: screen, file: file, line: line)
        screen.wait("the first has gone", file: file, line: line) {
            return !isDrawn(first, on: screen)
        }
        XCTAssertEqual(model.placeShowing, place, "in the same place", file: file, line: line)
        model.close(.tipsCanBeTurnedOff, .closed)
        screen.wait("the second goes, and nothing follows", file: file, line: line) {
            return model.showing == nil && !isDrawn(.tipsCanBeTurnedOff, on: screen)
        }
    }

    func testTheSecondOpensWhereTheFirstWasAtATab() throws {
        let model: TipsModel = try model(leaving: nil)
        let screen: ScreenUnderTest = show(
            TabPage(shown: Shown(), tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        try assertOneAfterTheOther(.seeWhatYourCourseCovers, on: screen, model: model)
    }

    func testTheSecondOpensWhereTheFirstWasInTheSidebar() throws {
        let model: TipsModel = try model(leaving: nil)
        let made = try sidebar(model)
        try assertOneAfterTheOther(.findAnswersInHelp, on: made.screen, model: model)
    }

    /// The page left before the first is closed: nothing follows.
    func testNothingFollowsWhenThePageIsLeft() throws {
        let model: TipsModel = try model(leaving: nil)
        let shown: Shown = Shown()
        let screen: ScreenUnderTest = show(
            TabPage(shown: shown, tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        shown.page = false
        screen.wait("the tip goes with its page") {
            return model.showing == nil
        }
        XCTAssertFalse(model.seen.contains(PlantoirTip.tipsCanBeTurnedOff.rawValue))
    }

    /// Escape, with the keyboard in a box on the page: Tab does not reach a
    /// tip that points.
    func testEscapeClosesATipThatPointsAndTheOtherFollows() throws {
        let model: TipsModel = try model(leaving: nil)
        let workspace: WorkspaceModel = emptyWorkspace()
        let shown: Shown = Shown()
        let screen: ScreenUnderTest = show(
            TabPage(shown: shown, tip: .seeWhatYourCourseCovers).modifier(EscapeClosesTheTip(workspace: workspace)),
            workspace: workspace, model: model
        )
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        let content: NSView = try XCTUnwrap(screen.window.contentView)
        let box: NSTextField = try XCTUnwrap(textField(under: content))
        XCTAssertTrue(screen.window.makeFirstResponder(box))
        // SwiftUI hands Escape on only once it knows where the focus is.
        screen.wait("SwiftUI knows the box has the focus") {
            return shown.boxHasFocus
        }
        let escape: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
            windowNumber: screen.window.windowNumber, context: nil, characters: "\u{1b}",
            charactersIgnoringModifiers: "\u{1b}", isARepeat: false, keyCode: 53
        ))
        screen.window.sendEvent(escape)
        XCTAssertEqual(model.showing, .tipsCanBeTurnedOff)
        assertDrawnAndRead(.tipsCanBeTurnedOff, on: screen)
        XCTAssertNil(model.tipThatPoints(in: emptyWorkspace()), "not from another window")
    }

    func textField(under view: NSView) -> NSTextField? {
        if let field = view as? NSTextField, field.isEditable {
            return field
        }
        for child in view.subviews {
            if let found = textField(under: child) {
                return found
            }
        }
        return nil
    }

    // MARK: - Tests: what takes a tip away

    /// The close button takes it away and it does not come back; Show Tips
    /// Again brings it back, drawn: TipKit never draws a closed tip twice, so
    /// this is red with one TipKit id for every showing.
    func testTheCloseButtonTakesItAwayAndShowTipsAgainBringsItBack() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let made = try sidebar(model)
        assertDrawnAndRead(.findAnswersInHelp, on: made.screen)
        try pressClose(of: .findAnswersInHelp, on: made.screen)
        made.screen.wait("the close button closes it") {
            return model.showing == nil && !isDrawn(.findAnswersInHelp, on: made.screen)
        }
        model.askSoon()
        settle()
        XCTAssertNil(model.showing, "it does not come back")

        model.showTipsAgain()
        assertDrawnAndRead(.findAnswersInHelp, on: made.screen)
    }

    /// Presses TipKit's own close button: the first button inside the tip,
    /// for a tip that has none of its own.
    func pressClose(of tip: PlantoirTip, on screen: ScreenUnderTest) throws {
        let application: AXUIElement = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
        for window in AccessibilityTree.elementList(of: application, attribute: kAXWindowsAttribute) {
            if AccessibilityTree.text(of: window, attribute: kAXTitleAttribute) != screen.window.title {
                continue
            }
            var tips: [AXUIElement] = []
            AccessibilityTree.collectElements(
                identifiedAs: "tip-\(tip.rawValue)", under: window, into: &tips, depth: 0
            )
            if let drawn = tips.first, let button = firstButton(under: drawn) {
                XCTAssertEqual(AXUIElementPerformAction(button, kAXPressAction as CFString), .success)
                return
            }
        }
        XCTFail("no close button:\n\(tree(screen).described())")
    }

    func firstButton(under node: AXUIElement) -> AXUIElement? {
        if AccessibilityTree.text(of: node, attribute: kAXRoleAttribute) == "AXButton" {
            return node
        }
        for child in AccessibilityTree.elementList(of: node, attribute: kAXChildrenAttribute) {
            if let found = firstButton(under: child) {
                return found
            }
        }
        return nil
    }

    /// The page it is on goes, and so does it; nothing else takes it away:
    /// not another ask, though it is seen by then.
    func testItStaysUntilItsPlaceGoes() throws {
        let model: TipsModel = try model(leaving: .seeWhatYourCourseCovers)
        let shown: Shown = Shown()
        let screen: ScreenUnderTest = show(
            TabPage(shown: shown, tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        model.askNow(now: Date(timeIntervalSinceNow: 60 * 60 * 48))
        settle()
        XCTAssertEqual(model.showing, .seeWhatYourCourseCovers)
        shown.page = false
        screen.wait("the tip goes with its place") {
            return model.showing == nil
        }
    }

    /// A click anywhere else closes nothing: the popover is not transient,
    /// and a click sent through the app leaves both tips. The behaviour is
    /// what is red without `.interactiveDismissDisabled()`; the notes have the
    /// same click closing a plain popover on screen.
    func testAClickElsewhereClosesNothing() throws {
        var popover: NSPopover?
        let watcher: NotificationWatcher = NotificationWatcher(NSPopover.didShowNotification) { notification in
            popover = notification.object as? NSPopover
        }
        defer {
            watcher.stop()
        }
        let model: TipsModel = try model(leaving: nil)
        let screen: ScreenUnderTest = show(
            TabPage(shown: Shown(), tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        // Read once it is drawn: SwiftUI opens every popover as transient.
        screen.wait("the popover has opened") {
            return popover != nil
        }
        XCTAssertEqual(popover?.behavior, .applicationDefined, "a transient one goes at any click")
        for type in [NSEvent.EventType.leftMouseDown, NSEvent.EventType.leftMouseUp] {
            let event: NSEvent = try XCTUnwrap(NSEvent.mouseEvent(
                with: type, location: NSPoint(x: 40, y: 40), modifierFlags: [],
                timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: screen.window.windowNumber,
                context: nil, eventNumber: 0, clickCount: 1, pressure: 1
            ))
            NSApp.sendEvent(event)
        }
        settle()
        XCTAssertEqual(model.showing, .seeWhatYourCourseCovers)
        XCTAssertTrue(isDrawn(.seeWhatYourCourseCovers, on: screen))
        // Nor the one that follows, in the same popover.
        model.close(.seeWhatYourCourseCovers, .closed)
        assertDrawnAndRead(.tipsCanBeTurnedOff, on: screen)
        XCTAssertEqual(popover?.behavior, .applicationDefined)
    }

    /// 237.3: its feature used, it goes, and the other follows.
    func testUsingTheFeatureTakesItsTipAway() throws {
        let model: TipsModel = try model(leaving: nil)
        let screen: ScreenUnderTest = show(
            TabPage(shown: Shown(), tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
        model.noteUse(ofTheFeatureOf: .seeWhatYourCourseCovers)
        XCTAssertEqual(model.showing, .tipsCanBeTurnedOff)
        screen.wait("its tip goes") {
            return !isDrawn(.seeWhatYourCourseCovers, on: screen)
        }
        assertDrawnAndRead(.tipsCanBeTurnedOff, on: screen)
    }

    func testTurningTipsOffTakesItOffTheScreen() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let made = try sidebar(model)
        assertDrawnAndRead(.findAnswersInHelp, on: made.screen)
        GeneralSettingsView.isOn(model).wrappedValue = false
        made.screen.wait("the tip goes") {
            return !isDrawn(.findAnswersInHelp, on: made.screen)
        }
    }

    // MARK: - Tests: when none comes

    /// Behind a sheet nothing is ready; it comes when the sheet has gone.
    func testNoTipBehindASheet() throws {
        let model: TipsModel = try model(leaving: .seeWhatYourCourseCovers)
        let shown: Shown = Shown()
        shown.page = false
        let screen: ScreenUnderTest = show(
            TabPage(shown: shown, tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        shown.sheet = true
        screen.wait("the sheet is up") {
            return screen.window.attachedSheet != nil
        }
        shown.page = true
        settle()
        XCTAssertNil(model.showing, "behind a sheet")
        shown.sheet = false
        screen.wait("the sheet has gone") {
            return screen.window.attachedSheet == nil
        }
        model.askSoon()
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: screen)
    }

    /// The whole main window with the tip at the foot of its sidebar: the
    /// split view keeps the window's height and the courses are in view. A
    /// split view taller than its window has the sidebar's top and foot
    /// outside it, and the teacher sees an empty column (#1283).
    func testTheCoursesStayInViewWithATipAtTheFootOfTheSidebar() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        fixtures.append(made.root)
        let workspace: WorkspaceModel = emptyWorkspace()
        workspace.chooseWorkspace(at: made.root)
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        // The frame the app's own window group gives its contents.
        let page: some View = MainWindowView().frame(
            minWidth: WindowChrome.minimumWindowWidth, idealWidth: 1100, maxWidth: .infinity,
            minHeight: WindowChrome.minimumWindowHeight, idealHeight: 720, maxHeight: .infinity
        )
        let screen: ScreenUnderTest = show(page, workspace: workspace, model: model)
        screen.window.setContentSize(NSSize(width: 900, height: 620))
        assertDrawnAndRead(.findAnswersInHelp, on: screen)
        settle()

        let content: NSView = try XCTUnwrap(screen.window.contentView)
        let split: NSSplitView = try XCTUnwrap(splitView(under: content))
        XCTAssertLessThanOrEqual(split.frame.height, content.frame.height, "the split view is taller than its window")
        let inWindow: CGRect = content.convert(content.bounds, to: nil)
        let list: NSTableView = try XCTUnwrap(coursesList(under: content))
        XCTAssertGreaterThan(list.numberOfRows, 0, "the folder's course has no row")
        let firstRow: CGRect = list.convert(list.rect(ofRow: 0), to: nil)
        XCTAssertTrue(inWindow.contains(firstRow), "the first row is outside the window: \(firstRow) in \(inWindow)")
        let read: AccessibilityTree = tree(screen)
        let tip: CGRect = try XCTUnwrap(read.elements(identifiedAs: "tip-findAnswersInHelp").first).frame
        XCTAssertTrue((60...300).contains(tip.height), "the tip is as tall as its words: \(tip)")
    }

    /// With no tip to show, the foot of the sidebar takes none of the room
    /// the courses have.
    func testTheFootOfTheSidebarTakesNoRoomWithoutATip() throws {
        let model: TipsModel = try model(leaving: nil)
        let host: NSHostingController = NSHostingController(
            rootView: TipsAtTheFootOfTheSidebar().environment(emptyWorkspace()).environment(model)
        )
        XCTAssertEqual(host.sizeThatFits(in: NSSize(width: 220, height: 600)).height, 0)
    }

    func splitView(under view: NSView) -> NSSplitView? {
        if let split = view as? NSSplitView {
            return split
        }
        for child in view.subviews {
            if let found = splitView(under: child) {
                return found
            }
        }
        return nil
    }

    /// The first list under `view`, which in the main window is the courses'.
    func coursesList(under view: NSView) -> NSTableView? {
        if let list = view as? NSTableView {
            return list
        }
        for child in view.subviews {
            if let found = coursesList(under: child) {
                return found
            }
        }
        return nil
    }

    /// With the sidebar hidden its foot is not on screen: no tip comes there,
    /// and one that is there goes.
    func testNoTipInAHiddenSidebar() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let shown: Shown = Shown()
        let screen: ScreenUnderTest = show(SplitPage(shown: shown), workspace: emptyWorkspace(), model: model)
        settle()
        XCTAssertNil(model.showing, "the sidebar is hidden")
        shown.columns = .all
        assertDrawnAndRead(.findAnswersInHelp, on: screen)
        shown.columns = .detailOnly
        screen.wait("the tip goes with the sidebar") {
            return model.showing == nil
        }
    }

    /// The same window of SwiftUI's own, which makes its sidebar in the layout
    /// the ask brings and hides it after that: the tip does not come and go
    /// unread, and is there when the sidebar is shown.
    func testATipIsNotUsedUpWhileASidebarThatOpensHiddenIsMade() throws {
        try askBeforeTheFirstLayout(withAnotherAskComing: false)
    }

    /// The same with another ask already on its way, as when the pages have
    /// just been read.
    func testNorWithAnotherAskAlreadyComing() throws {
        try askBeforeTheFirstLayout(withAnotherAskComing: true)
    }

    private func askBeforeTheFirstLayout(withAnotherAskComing: Bool) throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let workspace: WorkspaceModel = emptyWorkspace()
        let shown: Shown = Shown()
        let page: some View = SplitPage(shown: shown).environment(workspace).environment(model)
        let screen: ScreenUnderTest = ScreenUnderTest(showing: page)
        screens.append(screen)
        workspace.window = screen.window
        if withAnotherAskComing {
            model.askSoon()
        }
        model.askNow()
        settle()
        XCTAssertTrue(SidebarVisibility.isHidden(in: screen.window), "the sidebar is made, and hidden")
        XCTAssertNil(model.showing, "the sidebar is hidden")
        XCTAssertFalse(model.seen.contains(PlantoirTip.findAnswersInHelp.rawValue), "it came and went unread")
        shown.columns = .all
        assertDrawnAndRead(.findAnswersInHelp, on: screen)
    }

    /// A window opening with its sidebar hidden, asked before its first
    /// layout has made the sidebar at all: no tip comes, and none is used up.
    func testNoTipBeforeAHiddenSidebarIsLaidOut() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let workspace: WorkspaceModel = emptyWorkspace()
        let screen: ScreenUnderTest = show(EmptyView(), workspace: workspace, model: model)
        // The ask the place brings is over first, in a window behind: with one
        // still coming, the ask below would leave the answer to it.
        let front: ScreenUnderTest = ScreenUnderTest(showing: EmptyView())
        screens.append(front)
        windowInFront = front.window
        model.placeIsHere(UUID(), for: .findAnswersInHelp, in: workspace, isReady: true)
        settle()
        windowInFront = screen.window
        screen.window.contentView = MakesAHiddenSidebarWhenLaidOut()
        XCTAssertFalse(SidebarVisibility.isHidden(in: screen.window), "there is no sidebar yet")
        model.askNow()
        XCTAssertTrue(SidebarVisibility.isHidden(in: screen.window), "the sidebar is made, and hidden")
        XCTAssertNil(model.showing, "the sidebar is hidden")
        XCTAssertFalse(model.seen.contains(PlantoirTip.findAnswersInHelp.rawValue), "it still comes in its turn")
    }

    /// None in a window behind; it comes when that window comes to the front.
    func testNoTipInAWindowBehind() throws {
        let model: TipsModel = try model(leaving: .seeWhatYourCourseCovers)
        let front: ScreenUnderTest = ScreenUnderTest(showing: EmptyView())
        screens.append(front)
        windowInFront = front.window
        let behind: ScreenUnderTest = show(
            TabPage(shown: Shown(), tip: .seeWhatYourCourseCovers), workspace: emptyWorkspace(), model: model
        )
        settle()
        XCTAssertNil(model.showing, "behind another window")
        XCTAssertFalse(model.seen.contains(PlantoirTip.seeWhatYourCourseCovers.rawValue))
        XCTAssertFalse(TipsModel.isInFront(behind.window), "the app's own answer, for a window that is not key")
        windowInFront = behind.window
        model.askSoon()
        assertDrawnAndRead(.seeWhatYourCourseCovers, on: behind)
    }

    /// Two windows: the tip is in one of them only.
    func testATipIsInOneWindowOnly() throws {
        let model: TipsModel = try model(leaving: .findAnswersInHelp)
        let first = try sidebar(model)
        assertDrawnAndRead(.findAnswersInHelp, on: first.screen)
        let second = try sidebar(model)
        settle()
        XCTAssertTrue(isDrawn(.findAnswersInHelp, on: first.screen))
        XCTAssertFalse(isDrawn(.findAnswersInHelp, on: second.screen))
    }

    // MARK: - Tests: the subject tips (#1194)

    /// Two places on one button, and the one not showing does not stop the
    /// other.
    func testASubjectTipIsAtTheSameButtonAsTheHandoutTip() throws {
        for tip in [PlantoirTip.printAPageAsAHandout, PlantoirTip.addAGeoGebraSketch] {
            let model: TipsModel = try model(leaving: tip)
            let page: ObsidianButtonPage = ObsidianButtonPage(shown: ShownCourse(code: "MPM2D"))
            let screen: ScreenUnderTest = show(page, workspace: emptyWorkspace(), model: model)
            assertDrawnAndRead(tip, on: screen)
        }
    }

    /// A mathematics tip does not stand at a drama section, and the drama
    /// course's own tip comes there.
    func testAnotherCourseBringsItsOwnTip() throws {
        let mathematics: TipsModel = try model(leaving: .addAGeoGebraSketch)
        let first: ShownCourse = ShownCourse(code: "MPM2D")
        let firstScreen: ScreenUnderTest = show(ObsidianButtonPage(shown: first), workspace: emptyWorkspace(), model: mathematics)
        assertDrawnAndRead(.addAGeoGebraSketch, on: firstScreen)
        first.window.courseCode = "ADA1O"
        firstScreen.wait("the tip goes with its course") {
            return mathematics.showing == nil && !isDrawn(.addAGeoGebraSketch, on: firstScreen)
        }

        let drama: TipsModel = try model(leaving: .putAVideoOnAPage)
        let second: ShownCourse = ShownCourse(code: "MPM2D")
        let secondScreen: ScreenUnderTest = show(ObsidianButtonPage(shown: second), workspace: emptyWorkspace(), model: drama)
        settle()
        XCTAssertNil(drama.showing, "a mathematics course has no such tip")
        second.window.courseCode = "ADA1O"
        assertDrawnAndRead(.putAVideoOnAPage, on: secondScreen)
    }

    /// The control stays a tip's place while it cannot be used: only whether
    /// the tip may come changes.
    func testTheControlOfATipStaysItsPlace() throws {
        var french: SubjectTips.Window = ShownCourse(code: "FSF1D").window
        french.selected = .courseSettings
        XCTAssertEqual(SubjectTips.tipWithItsPlaceReady(in: french), .showDatesInFrench)
        french.locale = "fr-FR"
        XCTAssertNil(SubjectTips.tipWithItsPlaceReady(in: french))
        XCTAssertEqual(SubjectTips.tipWithItsControlHere(in: french), .showDatesInFrench)
        var mathematics: SubjectTips.Window = ShownCourse(code: "MPM2D").window
        mathematics.obsidianIsInstalled = false
        XCTAssertNil(SubjectTips.tipWithItsPlaceReady(in: mathematics))
        XCTAssertEqual(SubjectTips.tipWithItsControlHere(in: mathematics), .addAGeoGebraSketch)
        mathematics.isKeptForReference = true
        XCTAssertNil(SubjectTips.tipWithItsControlHere(in: mathematics))
    }

    /// In the course's own settings, over the real form. Choosing French is
    /// its use, and what follows opens in the same place.
    func testShowDatesInFrenchIsAtLanguageAndRegionAndGoesWhenFrenchIsChosen() throws {
        let made = try AssistFixture.makeRunner()
        let course: Course = made.course
        course.configuration.values["course_code"] = "FSF1D"
        let model: TipsModel = try model(leaving: .showDatesInFrench)
        let screen: ScreenUnderTest = show(CourseSettingsView(course: course), workspace: emptyWorkspace(), model: model)
        assertDrawnAndRead(.showDatesInFrench, on: screen)
        let picker: Binding<String> = CourseSettingsView.chosenLocale(of: course.configuration, tips: model)
        picker.wrappedValue = "de-DE"
        XCTAssertEqual(model.showing, .showDatesInFrench, "German is not what it is about")
        picker.wrappedValue = "fr-FR"
        XCTAssertEqual(course.configuration.locale, "fr-FR")
        XCTAssertEqual(model.used, [PlantoirTip.showDatesInFrench.rawValue])
        screen.wait("the tip goes") {
            return model.showing == nil && !isDrawn(.showDatesInFrench, on: screen)
        }
    }

    /// What the tip points at is as wide as the pop-up, stands where the
    /// pop-up is, and reaches down past the caption, in the narrowest page a
    /// window allows as in a usual one.
    ///
    /// Read from the popover's own rectangle, not from where the tip is
    /// drawn: a test's windows are kept off the displays
    /// (`UnitTestHostWindows`), and macOS moves a popover it cannot fit on one.
    func testTheFrenchTipPointsAtThePopUpAndCoversNothingOfItsRow() throws {
        for width in [WindowChrome.narrowestDetailColumn, 760] {
            var popover: NSPopover?
            let watcher: NotificationWatcher = NotificationWatcher(NSPopover.didShowNotification) { notification in
                popover = notification.object as? NSPopover
            }
            defer {
                watcher.stop()
            }
            let made = try AssistFixture.makeRunner()
            fixtures.append(made.root)
            made.course.configuration.values["course_code"] = "FSF1D"
            let model: TipsModel = try model(leaving: .showDatesInFrench)
            let page: some View = CourseSettingsView(course: made.course).frame(width: width)
            let screen: ScreenUnderTest = show(page, workspace: emptyWorkspace(), model: model)
            assertDrawnAndRead(.showDatesInFrench, on: screen)
            screen.wait("the popover has opened") {
                return popover != nil
            }
            let pointsAt: CGRect = try XCTUnwrap(popover).positioningRect
            let shown: AccessibilityTree = tree(screen)
            let popUp: CGRect = try XCTUnwrap(shown.element(identifiedAs: "localePicker")).frame
            let caption: CGRect = try XCTUnwrap(shown.element(identifiedAs: "localeCaption")).frame
            // SwiftUI gives the rectangle in the window's content, from its
            // top left; the two frames are on the display, from its top left.
            let window: NSWindow = screen.window
            let contentHeight: CGFloat = try XCTUnwrap(window.contentView).frame.height
            let contentTop: CGFloat = try XCTUnwrap(NSScreen.screens.first).frame.maxY - window.frame.minY - contentHeight
            let middle: CGFloat = window.frame.minX + pointsAt.midX
            let foot: CGFloat = contentTop + pointsAt.maxY
            let measured: String = "page \(width), points at \(pointsAt), pop-up \(popUp), caption \(caption), window \(window.frame)"
            XCTAssertEqual(pointsAt.width, popUp.width, accuracy: 4, "not as wide as the pop-up: " + measured)
            XCTAssertEqual(middle, popUp.midX, accuracy: 2, "not at the pop-up: " + measured)
            XCTAssertEqual(foot, caption.maxY, accuracy: 1, "not at the caption's foot: " + measured)
            screen.close()
        }
    }

    /// 237.1 in the French tip's place, which stays when French is chosen.
    func testWhatFollowsTheFrenchTipOpensWhereItWas() throws {
        let made = try AssistFixture.makeRunner()
        let course: Course = made.course
        course.configuration.values["course_code"] = "FSF1D"
        _ = try model(leaving: .showDatesInFrench)
        let defaults: UserDefaults = TestDefaults.open(.suite(name: suiteName))
        var seen: [String] = defaults.stringArray(forKey: TipsModel.seenKey) ?? []
        seen.removeAll { (id: String) in id == PlantoirTip.tipsCanBeTurnedOff.rawValue }
        defaults.set(seen, forKey: TipsModel.seenKey)
        let store: PreferenceStore = .suite(name: suiteName)
        let model: TipsModel = TipsModel(
            store: store, settings: AppSettings(store: store, windows: { UndoMenuWindows.none }),
            runningRelease: "2.0.0", heldForThisRun: false, isInFront: { [weak self] (window: NSWindow) in
                return self?.isAScreen(window) ?? false
            }
        )
        let screen: ScreenUnderTest = show(CourseSettingsView(course: course), workspace: emptyWorkspace(), model: model)
        assertDrawnAndRead(.showDatesInFrench, on: screen)
        CourseSettingsView.chosenLocale(of: course.configuration, tips: model).wrappedValue = "fr-FR"
        assertDrawnAndRead(.tipsCanBeTurnedOff, on: screen)
        settle()
        XCTAssertEqual(model.showing, .tipsCanBeTurnedOff)
    }

    // MARK: - Tests: used, read from the pages (#1194)

    /// Answers a reading of the pages as the test says, and counts them.
    actor Pages {

        // MARK: - Stored properties

        private(set) var readings: [PageUses.Reading] = []
        private var isUsed: Bool
        private var waiting: CheckedContinuation<Void, Never>?
        private var holdsTheNext: Bool = false

        // MARK: - Initializer

        init(isUsed: Bool) {
            self.isUsed = isUsed
        }

        // MARK: - Functions

        func answer(_ used: Bool) {
            isUsed = used
        }

        func holdTheNext() {
            holdsTheNext = true
        }

        func letGo() {
            waiting?.resume()
            waiting = nil
        }

        func read(_ reading: PageUses.Reading) async -> Bool {
            readings.append(reading)
            let answer: Bool = isUsed
            if holdsTheNext {
                holdsTheNext = false
                await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                    waiting = continuation
                }
            }
            return answer
        }
    }

    /// A window over a real working folder, with the button.
    func buttonOverAWorkingFolder(
        _ model: TipsModel, itsCourseIsKeptForReference: Bool = false
    ) throws -> (screen: ScreenUnderTest, workspace: WorkspaceModel, root: URL) {
        let defaults: UserDefaults = TestDefaults.open(.suite(name: suiteName))
        defaults.set(Date(timeIntervalSinceNow: -3600), forKey: TipsModel.countingBeganKey)
        let made = try AssistFixture.makeRunner()
        if itsCourseIsKeptForReference {
            made.course.configuration.values["kept_for_reference"] = true
            let settings: Data = try JSONSerialization.data(withJSONObject: made.course.configuration.values)
            try settings.write(to: made.course.configFileURL)
        }
        let workspace: WorkspaceModel = emptyWorkspace()
        workspace.chooseWorkspace(at: made.root)
        XCTAssertEqual(workspace.courses.count, 1)
        let page: ObsidianButtonPage = ObsidianButtonPage(shown: ShownCourse(code: "MPM2D"))
        return (screen: show(page, workspace: workspace, model: model), workspace: workspace, root: made.root)
    }

    /// Waits for work that is not on the main thread.
    func waitFor(_ what: String, _ isSo: @MainActor () async -> Bool) async {
        let end: Date = Date(timeIntervalSinceNow: 10)
        while Date() < end {
            if await isSo() {
                return
            }
            await Task.yield()
        }
        XCTFail("never: " + what)
    }

    /// The real reader over a real page: a sketch on a page keeps its tip
    /// away, and is kept as used.
    func testATipWhoseFeatureIsOnAPageDoesNotCome() throws {
        let model: TipsModel = try model(leaving: .addAGeoGebraSketch)
        let made = try buttonOverAWorkingFolder(model)
        let page: URL = made.root.appendingPathComponent("courses/ICS3U/Concepts/Sketch.md")
        try "```geogebra\nmaterial_id: abc\n```\n".write(to: page, atomically: true, encoding: .utf8)
        made.screen.wait("the pages are read") {
            return model.used == [PlantoirTip.addAGeoGebraSketch.rawValue]
        }
        settle()
        XCTAssertNil(model.showing)
        XCTAssertFalse(model.seen.contains(PlantoirTip.addAGeoGebraSketch.rawValue), "it never came")
    }

    /// Read once, then it comes; back at the window with the sketch made, it
    /// goes (237.3).
    func testATipNotUsedComesAndGoesWhenTheTeacherComesBackHavingUsedIt() async throws {
        let pages: Pages = Pages(isUsed: false)
        let model: TipsModel = try model(leaving: .addAGeoGebraSketch) { (reading: PageUses.Reading) in
            return await pages.read(reading)
        }
        let made = try buttonOverAWorkingFolder(model)
        await waitFor("the tip comes") { return model.showing == .addAGeoGebraSketch }
        let readings: [PageUses.Reading] = await pages.readings
        XCTAssertEqual(readings.count, 1, "read once before it comes")
        XCTAssertEqual(readings.first?.tip, .addAGeoGebraSketch)

        model.readThePagesAgain(for: emptyWorkspace())
        model.readThePagesAgain(for: made.workspace)
        await waitFor("the pages are read again") { return await pages.readings.count == 2 }
        XCTAssertEqual(model.showing, .addAGeoGebraSketch, "not used yet, so it stays")

        await pages.answer(true)
        await waitFor("the tip goes") {
            model.readThePagesAgain(for: made.workspace)
            return model.showing == nil
        }
        XCTAssertEqual(model.used, [PlantoirTip.addAGeoGebraSketch.rawValue])
    }

    /// What was read before Show Tips Again says nothing after it.
    func testAReadingBegunBeforeShowTipsAgainSaysNothing() async throws {
        let pages: Pages = Pages(isUsed: true)
        await pages.holdTheNext()
        let model: TipsModel = try model(leaving: .addAGeoGebraSketch) { (reading: PageUses.Reading) in
            return await pages.read(reading)
        }
        _ = try buttonOverAWorkingFolder(model)
        await waitFor("the pages are being read") { return await pages.readings.count == 1 }
        model.showTipsAgain()
        await pages.answer(false)
        await pages.letGo()
        await waitFor("the next is asked about") { return model.showing != nil }
        XCTAssertEqual(model.used, [])
        let readings: [PageUses.Reading] = await pages.readings
        XCTAssertGreaterThan(readings.count, 1)
        XCTAssertGreaterThan(readings[1].countingBegan, readings[0].countingBegan, "counting begins again")
    }

    /// `countsCases`: the pages of a course kept for reference do not count,
    /// so they are not read.
    func testACourseKeptForReferenceIsNotRead() async throws {
        let pages: Pages = Pages(isUsed: true)
        let model: TipsModel = try model(leaving: .addAGeoGebraSketch) { (reading: PageUses.Reading) in
            return await pages.read(reading)
        }
        _ = try buttonOverAWorkingFolder(model, itsCourseIsKeptForReference: true)
        await waitFor("the tip comes") { return model.showing == .addAGeoGebraSketch }
        let readings: [PageUses.Reading] = await pages.readings
        XCTAssertEqual(readings.count, 0)
    }

    /// Counting begins at the first launch with tips, once: no later launch
    /// moves it. Without it no page is ever read.
    func testCountingBeginsAtTheFirstLaunchWithTips() throws {
        let defaults: UserDefaults = TestDefaults.open(.suite(name: suiteName))
        defaults.removeObject(forKey: TipsModel.countingBeganKey)
        let before: Date = Date()
        TipsModel.recordTheFirstRelease(running: "2.0.0", defaults: defaults)
        let began: Date = try XCTUnwrap(
            defaults.object(forKey: TipsModel.countingBeganKey) as? Date, "counting did not begin"
        )
        XCTAssertGreaterThanOrEqual(began, before)
        XCTAssertLessThanOrEqual(began, Date())

        TipsModel.recordTheFirstRelease(running: "2.0.0", defaults: defaults)
        TipsModel.recordTheFirstRelease(running: "2.0.1", defaults: defaults)
        XCTAssertEqual(defaults.object(forKey: TipsModel.countingBeganKey) as? Date, began, "a later launch moved it")
    }

    /// French chosen for a new course is the use of that tip's feature;
    /// another language is not.
    func testFrenchChosenForANewCourseIsNoticed() throws {
        let model: TipsModel = try model(leaving: .showDatesInFrench)
        model.noteTheLanguage(ofANewCourse: "en-CA")
        XCTAssertEqual(model.used, [])
        model.noteTheLanguage(ofANewCourse: "fr")
        XCTAssertEqual(model.used, [PlantoirTip.showDatesInFrench.rawValue])
    }

    /// With tips off nothing is read, and French is not read from pages.
    func testNothingIsReadWithTipsOff() async throws {
        let pages: Pages = Pages(isUsed: false)
        let model: TipsModel = try model(leaving: .addAGeoGebraSketch) { (reading: PageUses.Reading) in
            return await pages.read(reading)
        }
        model.changeTheSwitch(to: false)
        _ = try buttonOverAWorkingFolder(model)
        settle()
        let readings: [PageUses.Reading] = await pages.readings
        XCTAssertEqual(readings.count, 0)
        XCTAssertFalse(PageUses.isReadFromPages(.showDatesInFrench))
    }

    // MARK: - Tests: the wiring

    func source(_ path: String) throws -> String {
        let root: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try String(contentsOf: root.appendingPathComponent("QuartzTeachers/" + path), encoding: .utf8)
    }

    /// Read from the source, because neither Obsidian, an assistant nor a
    /// deployed folder is on every Mac that runs this: each tip is at the
    /// place the contract names, and each feature's use is noticed where the
    /// teacher uses it. What is written on a page is read from the
    /// pages, when a window comes to the front.
    func testEachPlaceAndEachUseIsWhereTheContractSays() throws {
        let places: [(path: String, words: String)] = [
            ("Views/SidebarView.swift", ".tipPlace(.newToPlantoir"),
            ("Views/SidebarView.swift", "TipsAtTheFootOfTheSidebar()"),
            ("App/WindowRootView.swift", ".modifier(EscapeClosesTheTip(workspace: workspace))"),
            ("Views/CourseSettings/CourseDetailView.swift", "tabWithATip: (tab: .planning, tip: .planYourUnits)"),
            ("Views/Section/SectionDetailView.swift", "tabWithATip: (tab: .coverage, tip: .seeWhatYourCourseCovers)"),
            ("Views/Section/SectionDetailView.swift", """
                .accessibilityIdentifier("openInObsidianButton")
                                    .tipPlace(.printAPageAsAHandout, isReady: FolderActions.obsidianIsInstalled)
                                    .subjectTipPlace(in: SubjectTips.Window(course: course, selected: .section))
                """),
            ("Views/CourseSettings/CourseSettingsView.swift", """
                .subjectTipPlace(
                                        in: SubjectTips.Window(course: course, selected: .courseSettings),
                                        anchor: .rect(.rect(languageTipPointsAt))
                """),
            ("Views/CourseSettings/CourseSettingsView.swift", "selection: CourseSettingsView.chosenLocale("),
            ("Views/Wizard/NewCourseWizardView.swift", "TipsModel.shared.noteTheLanguage(ofANewCourse: locale)"),
            ("App/WindowRootView.swift", "TipsModel.shared.readThePagesAgain(for: workspace)"),
            ("Views/Section/SectionDetailView.swift", ".tipPlace(.seeTheWebsiteInYourFolder, isHere: previewURL == nil && deployedFolderIsReady)"),
        ]
        for place in places {
            XCTAssertEqual(try source(place.path).components(separatedBy: place.words).count, 2, place.words)
        }
        let uses: [(path: String, tip: PlantoirTip, times: Int)] = [
            ("App/PlantoirHelpPage.swift", .newToPlantoir, 1),
            ("Views/CourseSettings/CourseDetailView.swift", .planYourUnits, 1),
            ("Views/Section/SectionDetailCoverage.swift", .seeWhatYourCourseCovers, 1),
            ("App/PlantoirHelpCommand.swift", .findAnswersInHelp, 1),
            ("Views/SidebarView.swift", .revisePagesWithAnAssistant, 4),
            ("Views/Section/SectionDetailDeployedFolder.swift", .seeTheWebsiteInYourFolder, 2),
            ("Views/CourseSettings/CourseSettingsView.swift", .showDatesInFrench, 1),
        ]
        for use in uses {
            let words: String = "noteUse(ofTheFeatureOf: .\(use.tip.rawValue))"
            XCTAssertEqual(try source(use.path).components(separatedBy: words).count - 1, use.times, use.tip.rawValue)
        }
    }
}
