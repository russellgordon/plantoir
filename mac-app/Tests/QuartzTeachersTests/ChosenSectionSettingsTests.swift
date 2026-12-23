import AppKit
import Observation
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Course Settings shows one group of section settings, and it always belongs
/// to the section named in the "Settings for" pop-up button (#986).
///
/// Each test draws the real page (`CourseDetailContent`) in a real window
/// beyond every display, chooses sections through the real pop-up button, and
/// reads what is there from the window's accessibility tree.
@MainActor
final class ChosenSectionSettingsTests: XCTestCase {

    // MARK: - Types

    /// What the page is showing, changed by a test as the app would.
    @Observable
    final class Shown {

        // MARK: - Stored properties

        var course: Course
        var planning: Bool = false

        // MARK: - Initializer

        init(course: Course) {
            self.course = course
        }
    }

    /// The course's page, with a plain stand-in for the Planning tab.
    struct Page: View {

        // MARK: - Stored properties

        let session: CourseSettingsSession
        let shown: Shown

        // MARK: - Body

        var body: some View {
            CourseDetailContent(course: shown.course, session: session, showsPlanning: shown.planning) {
                Color.white
            }
        }
    }

    // MARK: - Stored properties

    private var rootURL: URL!

    /// This class's own Undo list and trail, never the account's.
    private var listFolder: URL!
    private var previousStore: ProblemReportStore?

    /// What writes each hosted page's changes, waited for before the folders go.
    private var autosaves: [SettingsAutosave] = []

    /// The window under test, and a title no other window has.
    private var hostedWindow: NSWindow?
    private let uniqueTitle: String = "chosen-section-\(UUID().uuidString)"

    // MARK: - Computed properties

    /// The title the window is read by, put back each time: the page names
    /// its window after the course, and the tree reads a subtitle as part of
    /// the title.
    private var windowTitle: String {
        hostedWindow?.title = uniqueTitle
        hostedWindow?.subtitle = ""
        return uniqueTitle
    }

    // MARK: - Functions

    override func setUp() async throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("chosen-section-\(UUID().uuidString)", isDirectory: true)
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("chosen-section-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        for autosave in autosaves {
            await autosave.untilEverythingIsWritten()
        }
        autosaves = []
        UndoJournalLocation.folderOverride = nil
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: rootURL)
    }

    /// An invented course with these sections, read from its settings file.
    private func makeCourse(sections: [Int]) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: try XCTUnwrap(rootURL))
        course.configuration.setSectionNumbers(sections)
        course.configuration.deployTarget = "netlify"
        _ = try course.configuration.write(to: course.configFileURL)
        return try readAgain(course)
    }

    /// The same course as a new object, as Edit > Undo and Redo leave it.
    private func readAgain(_ course: Course) throws -> Course {
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        return Course(code: course.code, directoryURL: course.directoryURL, configuration: loaded)
    }

    /// The page in a window tall enough for the whole form.
    private func host(_ shown: Shown, _ session: CourseSettingsSession) throws -> TableHost {
        let host: TableHost = TableHost(Page(session: session, shown: shown), size: NSSize(width: 760, height: 4200))
        hostedWindow = host.window
        autosaves.append(session.autosave(for: shown.course))
        host.pump(0.3)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        return host
    }

    /// Runs the main run loop until `condition` holds or `timeout` passes.
    private func runUntil(timeout: TimeInterval = 5, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    private func allViews(under view: NSView) -> [NSView] {
        var found: [NSView] = [view]
        for child in view.subviews {
            found.append(contentsOf: allViews(under: child))
        }
        return found
    }

    /// The pop-up buttons whose shown choice is a section.
    private func sectionButtons(in host: TableHost) -> [NSPopUpButton] {
        var found: [NSPopUpButton] = []
        guard let content = host.window.contentView else {
            return found
        }
        for view in allViews(under: content) {
            if let button = view as? NSPopUpButton, let title = button.titleOfSelectedItem, title.hasPrefix("Section ") {
                found.append(button)
            }
        }
        return found
    }

    /// Chooses a section as a click on the button's menu does.
    private func choose(_ section: Int, in host: TableHost, file: StaticString = #filePath, line: UInt = #line) throws {
        let button: NSPopUpButton = try XCTUnwrap(sectionButtons(in: host).first, "no Settings for button", file: file, line: line)
        let menu: NSMenu = try XCTUnwrap(button.menu, file: file, line: line)
        let index: Int = button.indexOfItem(withTitle: "Section \(section)")
        XCTAssertGreaterThanOrEqual(index, 0, "the button does not list Section \(section): \(button.itemTitles)", file: file, line: line)
        if index < 0 {
            return
        }
        menu.performActionForItem(at: index)
        XCTAssertTrue(runUntil { sectionsWithSettings() == [section] },
                      "choosing Section \(section) shows the settings of \(sectionsWithSettings())", file: file, line: line)
    }

    private func tree() -> AccessibilityTree {
        return AccessibilityTree(ofWindowTitled: windowTitle)
    }

    /// The sections whose settings are in the window, one entry for each set.
    private func sectionsWithSettings() -> [Int] {
        var sections: [Int] = []
        let prefix: String = "gradeInTitleToggle-section"
        for element in tree().elements {
            if element.identifier.hasPrefix(prefix), let number = Int(element.identifier.dropFirst(prefix.count)) {
                sections.append(number)
            }
        }
        return sections
    }

    /// The field holding `text`, found by what it shows.
    private func field(showing text: String, in host: TableHost) -> NSTextField? {
        guard let content = host.window.contentView else {
            return nil
        }
        for view in allViews(under: content) {
            if let field = view as? NSTextField, field.isEditable, field.stringValue == text {
                return field
            }
        }
        return nil
    }

    private func domain(_ course: Course, _ section: Int) -> String {
        return course.configuration.customDomain(forSection: section, destinationType: "netlify")
    }

    /// Clicks the middle of a section's preview with the mouse's own two events.
    private func clickThePreview(ofSection section: Int, in host: TableHost) throws {
        let preview: AccessibilityTree.Element = try XCTUnwrap(
            tree().element(identifiedAs: "sectionPreview-section\(section)"), "no preview for Section \(section)"
        )
        let primaryHeight: CGFloat = try XCTUnwrap(NSScreen.screens.first).frame.height
        let middle: NSPoint = host.window.convertPoint(
            fromScreen: NSPoint(x: preview.frame.midX, y: primaryHeight - preview.frame.midY)
        )
        for type in [NSEvent.EventType.leftMouseDown, NSEvent.EventType.leftMouseUp] {
            let event: NSEvent = try XCTUnwrap(NSEvent.mouseEvent(
                with: type, location: middle, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                windowNumber: host.window.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1
            ))
            host.window.sendEvent(event)
        }
    }

    /// Runs the main run loop until nothing is being written and nothing waits.
    private func waitUntilWritten(_ autosave: SettingsAutosave) {
        let written: XCTestExpectation = expectation(description: "everything is written")
        Task { @MainActor in
            await autosave.untilEverythingIsWritten()
            written.fulfill()
        }
        wait(for: [written], timeout: 10)
    }

    /// The settings each Undo step changed, oldest step first.
    private func settingsOfEachStep() throws -> [[String]] {
        let journal: UndoJournal = UndoJournal(folderURL: try XCTUnwrap(listFolder))
        var keysBySequence: [Int: [String]] = [:]
        for (_, record) in try journal.read().records {
            var keys: [String] = []
            for op in record.step.ops {
                keys.append(op.keyPath?.first ?? "")
            }
            keysBySequence[record.step.seq] = keys
        }
        var ordered: [[String]] = []
        for sequence in keysBySequence.keys.sorted() {
            ordered.append(keysBySequence[sequence] ?? [])
        }
        return ordered
    }

    // MARK: - Tests

    func testTheWordsAreTheContracts() throws {
        let block: [String: Any] = try SharedRulesContractTests.section("courseSettingsWording")
        XCTAssertEqual(CourseSettingsWording.sectionSettingsHeader, block["sectionSettingsHeader"] as? String)
        XCTAssertEqual(CourseSettingsWording.settingsForLabel, block["settingsForLabel"] as? String)
    }

    func testACourseWithOneSectionStillHasTheButton() throws {
        let shown: Shown = Shown(course: try makeCourse(sections: [1]))
        let host: TableHost = try host(shown, CourseSettingsSession())
        defer {
            host.close()
        }
        let buttons: [NSPopUpButton] = sectionButtons(in: host)
        XCTAssertEqual(buttons.count, 1, "one Settings for button")
        XCTAssertEqual(buttons.first?.itemTitles, ["Section 1"])
        XCTAssertEqual(sectionsWithSettings(), [1], tree().described())
    }

    func testSixSectionsShareOneSetOfSettingsAndTheButtonChoosesWhose() throws {
        let shown: Shown = Shown(course: try makeCourse(sections: [1, 2, 3, 4, 5, 6]))
        let host: TableHost = try host(shown, CourseSettingsSession())
        defer {
            host.close()
        }
        XCTAssertEqual(sectionsWithSettings(), [1], "one set of settings, the first section's")
        let button: NSPopUpButton = try XCTUnwrap(sectionButtons(in: host).first, "no Settings for button")
        XCTAssertEqual(button.itemTitles, ["Section 1", "Section 2", "Section 3", "Section 4", "Section 5", "Section 6"])
        let content: NSView = try XCTUnwrap(host.window.contentView)
        let frame: NSRect = button.convert(button.bounds, to: nil)
        XCTAssertTrue(content.convert(content.bounds, to: nil).contains(frame), "the button is outside the window: \(frame)")
        XCTAssertGreaterThan(button.visibleRect.width, 40, "the button can be seen")
        XCTAssertFalse(button.isHiddenOrHasHiddenAncestor)
        XCTAssertEqual(tree().element(identifiedAs: "settingsForSection")?.names, [CourseSettingsWording.settingsForLabel])

        try choose(4, in: host)
        XCTAssertEqual(sectionButtons(in: host).first?.titleOfSelectedItem, "Section 4")
        XCTAssertFalse(shown.course.configuration.hasUnsavedChanges, "choosing a section changes no setting")
    }

    /// Choosing a section is a look at it: no setting changes, nothing is
    /// written, and Edit > Undo has nothing new.
    func testChoosingASectionWritesNothing() throws {
        let course: Course = try makeCourse(sections: [1, 2])
        let before: Data = try Data(contentsOf: course.configFileURL)
        let host: TableHost = try host(Shown(course: course), CourseSettingsSession())
        defer {
            host.close()
        }
        try choose(2, in: host)
        try choose(1, in: host)
        XCTAssertFalse(course.configuration.hasUnsavedChanges, "a setting changed")
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before, "the settings file was written")
        let journal: UndoJournal = UndoJournal(folderURL: try XCTUnwrap(listFolder))
        XCTAssertEqual(try journal.read().records.count, 0, "an Undo step was made")
    }

    func testAChangeLandsOnTheChosenSectionOnly() throws {
        let shown: Shown = Shown(course: try makeCourse(sections: [1, 2, 3]))
        let host: TableHost = try host(shown, CourseSettingsSession())
        defer {
            host.close()
        }
        try choose(3, in: host)
        _ = AccessibilityTree.press(identifiedAs: "gradeInTitleToggle-section3", inWindowTitled: windowTitle)
        XCTAssertTrue(runUntil { !shown.course.configuration.showsGradeInTitle(forSection: 3) }, "Section 3's switch is off")
        XCTAssertTrue(shown.course.configuration.showsGradeInTitle(forSection: 1))
        XCTAssertTrue(shown.course.configuration.showsGradeInTitle(forSection: 2))
    }

    /// The one danger of sharing one set of controls: words typed for one
    /// section, still being edited, landing on the next one chosen.
    func testADomainBeingTypedStaysWithTheSectionItWasTypedFor() throws {
        let course: Course = try makeCourse(sections: [1, 2])
        course.configuration.setCustomDomain("one.example.ca", forSection: 1, destinationType: "netlify")
        course.configuration.setCustomDomain("two.example.ca", forSection: 2, destinationType: "netlify")
        let session: CourseSettingsSession = CourseSettingsSession()
        session.showsAdvancedSectionSettings = true
        let host: TableHost = try host(Shown(course: course), session)
        defer {
            host.close()
        }
        XCTAssertTrue(runUntil { field(showing: "one.example.ca", in: host) != nil }, "Section 1's domain is shown")
        let typedInto: NSTextField = try XCTUnwrap(field(showing: "one.example.ca", in: host))
        XCTAssertTrue(host.window.makeFirstResponder(typedInto))
        let editor: NSTextView = try XCTUnwrap(host.window.firstResponder as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("typed.example.ca", replacementRange: editor.selectedRange())
        XCTAssertTrue(runUntil { domain(course, 1) == "typed.example.ca" })

        try choose(2, in: host)
        XCTAssertTrue(runUntil { field(showing: "two.example.ca", in: host) != nil }, "Section 2's own domain is shown")
        XCTAssertNil(field(showing: "typed.example.ca", in: host), "the words typed for Section 1 are not shown for Section 2")
        XCTAssertEqual(domain(course, 1), "typed.example.ca")
        XCTAssertEqual(domain(course, 2), "two.example.ca")

        // Keys that follow, and an undo of the typing, reach neither section.
        XCTAssertFalse(host.window.firstResponder is NSTextView, "the edit ended with the change of section")
        editor.insertText("MORE", replacementRange: editor.selectedRange())
        host.window.undoManager?.undo()
        host.pump(0.3)
        XCTAssertEqual(domain(course, 2), "two.example.ca")

        try choose(1, in: host)
        XCTAssertTrue(runUntil { field(showing: domain(course, 1), in: host) != nil }, "Section 1 shows its own domain again")
        XCTAssertEqual(domain(course, 2), "two.example.ca")
    }

    /// Typed for Section 1 and never left: choosing Section 2 with the
    /// "Settings for" button ends the edit, as one Undo step of Section 1's.
    /// MUST FAIL for a domain field that lost `writtenWhenTheEditEnds`.
    func testADomainBeingTypedIsOneStepForItsOwnSectionWhenTheButtonChoosesAnother() throws {
        try checkADomainBeingTypedIsOneStep { host in
            try choose(2, in: host)
        }
    }

    /// The same, choosing Section 2 with a click on its preview, which leaves
    /// the keyboard in the field until the field goes.
    func testADomainBeingTypedIsOneStepForItsOwnSectionWhenAPreviewIsClicked() throws {
        try checkADomainBeingTypedIsOneStep { host in
            try clickThePreview(ofSection: 2, in: host)
        }
    }

    private func checkADomainBeingTypedIsOneStep(chooseSectionTwo: (TableHost) throws -> Void) throws {
        let start: Course = try makeCourse(sections: [1, 2])
        start.configuration.setCustomDomain("one.example.ca", forSection: 1, destinationType: "netlify")
        start.configuration.setCustomDomain("two.example.ca", forSection: 2, destinationType: "netlify")
        _ = try start.configuration.write(to: start.configFileURL)
        let course: Course = try readAgain(start)
        let before: Data = try Data(contentsOf: course.configFileURL)
        let session: CourseSettingsSession = CourseSettingsSession()
        session.showsAdvancedSectionSettings = true
        let host: TableHost = try host(Shown(course: course), session)
        defer {
            host.close()
        }
        let autosave: SettingsAutosave = session.autosave(for: course)
        XCTAssertTrue(runUntil { field(showing: "one.example.ca", in: host) != nil }, "Section 1's domain is shown")
        let typedInto: NSTextField = try XCTUnwrap(field(showing: "one.example.ca", in: host))
        XCTAssertTrue(host.window.makeFirstResponder(typedInto))
        XCTAssertTrue(runUntil { autosave.keysBeingTyped == ["custom_domains"] }, "the domain waits for its edit to end")
        let editor: NSTextView = try XCTUnwrap(host.window.firstResponder as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("typed.example.ca", replacementRange: editor.selectedRange())
        XCTAssertTrue(runUntil { domain(course, 1) == "typed.example.ca" })
        autosave.valuesChanged()
        waitUntilWritten(autosave)
        XCTAssertEqual(try settingsOfEachStep(), [], "a keystroke was written")
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before, "a keystroke reached the file")

        try chooseSectionTwo(host)
        XCTAssertTrue(runUntil { sectionsWithSettings() == [2] }, "Section 2 is shown, not \(sectionsWithSettings())")
        XCTAssertTrue(runUntil { autosave.keysBeingTyped.isEmpty }, "the edit ended with the change of section")
        waitUntilWritten(autosave)
        XCTAssertEqual(try settingsOfEachStep(), [["custom_domains"]], "one step, the domain's")
        let written: CourseConfiguration = try CourseConfiguration(contentsOf: course.configFileURL)
        XCTAssertEqual(written.customDomain(forSection: 1, destinationType: "netlify"), "typed.example.ca")
        XCTAssertEqual(written.customDomain(forSection: 2, destinationType: "netlify"), "two.example.ca")
        XCTAssertTrue(runUntil { field(showing: "two.example.ca", in: host) != nil }, "Section 2's own domain is shown")
        XCTAssertEqual(sectionsWithSettings(), [2], "Section 2 is still chosen")
    }

    /// The emoji field keeps what is typed in a state of its own, so it is
    /// the other field that could carry one section's edit to the next.
    func testAnEmojiFieldLeftEmptyChangesNeitherSection() throws {
        let course: Course = try makeCourse(sections: [1, 2])
        course.configuration.setEmoji("🎨", forSection: 1)
        course.configuration.setEmoji("🔬", forSection: 2)
        let host: TableHost = try host(Shown(course: course), CourseSettingsSession())
        defer {
            host.close()
        }
        let emojiField: NSTextField = try XCTUnwrap(field(showing: "🎨", in: host), "Section 1's emoji is shown")
        XCTAssertTrue(host.window.makeFirstResponder(emojiField))
        let editor: NSTextView = try XCTUnwrap(host.window.firstResponder as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("", replacementRange: editor.selectedRange())
        host.pump(0.2)

        try choose(2, in: host)
        XCTAssertTrue(runUntil { field(showing: "🔬", in: host) != nil }, "Section 2's emoji is shown")
        XCTAssertEqual(course.configuration.emoji(forSection: 1), "🎨")
        XCTAssertEqual(course.configuration.emoji(forSection: 2), "🔬")
    }

    func testRemovingTheChosenSectionGoesToTheFirstLeftAndAddingOneDoesNotMove() throws {
        let shown: Shown = Shown(course: try makeCourse(sections: [2, 3, 4]))
        let session: CourseSettingsSession = CourseSettingsSession()
        let host: TableHost = try host(shown, session)
        defer {
            host.close()
        }
        XCTAssertEqual(sectionsWithSettings(), [2], "it opens on the first section")
        shown.course.configuration.setSectionNumbers([1, 2, 3, 4])
        XCTAssertTrue(runUntil { sectionButtons(in: host).first?.itemTitles.first == "Section 1" }, "the added section is listed")
        XCTAssertEqual(sectionsWithSettings(), [2], "adding a section moves nothing")

        try choose(4, in: host)
        shown.course.configuration.setSectionNumbers([1, 2, 3])
        XCTAssertTrue(runUntil { sectionsWithSettings() == [1] }, "the first section left, not \(sectionsWithSettings())")
        XCTAssertEqual(sectionButtons(in: host).first?.titleOfSelectedItem, "Section 1")
        shown.course.configuration.setSectionNumbers([1, 2, 3, 4])
        XCTAssertTrue(runUntil { sectionButtons(in: host).first?.itemTitles.count == 4 })
        XCTAssertEqual(sectionsWithSettings(), [1], "and it stays there when the section comes back")
    }

    func testThePlanningTabAndBackKeepsTheChoice() throws {
        let shown: Shown = Shown(course: try makeCourse(sections: [1, 2, 3]))
        let host: TableHost = try host(shown, CourseSettingsSession())
        defer {
            host.close()
        }
        try choose(2, in: host)
        shown.planning = true
        XCTAssertTrue(runUntil { sectionsWithSettings().isEmpty })
        shown.planning = false
        XCTAssertTrue(runUntil { sectionsWithSettings() == [2] }, "Section 2 is still chosen, not \(sectionsWithSettings())")
    }

    /// Edit > Undo reads the course again: the same section stays chosen, and
    /// the controls show and change the course as it is now.
    func testTheCourseReadAgainKeepsTheChoiceAndIsTheOneChanged() throws {
        let first: Course = try makeCourse(sections: [1, 2])
        first.configuration.setEmoji("🎨", forSection: 2)
        let shown: Shown = Shown(course: first)
        let session: CourseSettingsSession = CourseSettingsSession()
        let host: TableHost = try host(shown, session)
        defer {
            host.close()
        }
        try choose(2, in: host)
        XCTAssertTrue(runUntil { field(showing: "🎨", in: host) != nil })

        let second: Course = try readAgain(first)
        second.configuration.setEmoji("🔬", forSection: 2)
        shown.course = second
        XCTAssertTrue(runUntil { field(showing: "🔬", in: host) != nil }, "the settings as read again are shown")
        XCTAssertEqual(sectionsWithSettings(), [2])
        _ = AccessibilityTree.press(identifiedAs: "gradeInTitleToggle-section2", inWindowTitled: windowTitle)
        XCTAssertTrue(runUntil { !second.configuration.showsGradeInTitle(forSection: 2) }, "the course read again is changed")
        XCTAssertTrue(first.configuration.showsGradeInTitle(forSection: 2), "and not the one it replaced")
        autosaves.append(session.autosave(for: second))
    }

    /// The colour swatches and the headline sample are gone from Course
    /// Settings; the code font keeps its sample. The swatches are hidden from
    /// VoiceOver, so their absence is read from the space between the rows.
    func testOnlyTheCodeFontHasASample() throws {
        let course: Course = try makeCourse(sections: [1])
        course.configuration.setColourSchemeID(try XCTUnwrap(ColourSchemeCatalog.schemes.first).id, forSection: 1)
        let host: TableHost = try host(Shown(course: course), CourseSettingsSession())
        defer {
            host.close()
        }
        let read: AccessibilityTree = tree()
        XCTAssertEqual(read.elements(identifiedAs: "fontPairingPreview").count, 0, "the headline sample is still there")
        XCTAssertGreaterThan(read.elements(identifiedAs: "codeFontPreview").count, 0, "the code font's sample is gone")
        var schemeRow: CGRect? = nil
        var fontsRow: CGRect? = nil
        for element in read.elements(withRole: "AXPopUpButton") {
            if element.names.contains("Colour scheme") {
                schemeRow = element.frame
            }
            if element.names.contains("Header & body fonts") {
                fontsRow = element.frame
            }
        }
        let space: CGFloat = try XCTUnwrap(fontsRow).minY - XCTUnwrap(schemeRow).maxY
        XCTAssertGreaterThanOrEqual(space, 0)
        XCTAssertLessThan(space, 32, "something is drawn between the colour scheme and the fonts")
    }

    /// The new-course sheet has no previews of its own, so it keeps both.
    func testTheNewCourseSheetsPickersKeepTheirSamples() throws {
        let schemeID: String = try XCTUnwrap(ColourSchemeCatalog.schemes.first).id
        let pickers = Form {
            ColourSchemePickerView(selectedSchemeID: .constant(schemeID))
            FontChoiceEditorView(choice: .constant(FontChoice(dictionary: [:])))
        }
        .formStyle(.grouped)
        let host: TableHost = TableHost(pickers, size: NSSize(width: 640, height: 560))
        hostedWindow = host.window
        defer {
            host.close()
        }
        host.pump(0.3)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let read: AccessibilityTree = tree()
        XCTAssertGreaterThan(read.elements(identifiedAs: "fontPairingPreview").count, 0)
        XCTAssertGreaterThan(read.elements(identifiedAs: "codeFontPreview").count, 0)
        var rows: [CGRect] = []
        for element in read.elements(withRole: "AXPopUpButton") {
            rows.append(element.frame)
        }
        XCTAssertEqual(rows.count, 3)
        XCTAssertGreaterThan(rows[1].minY - rows[0].maxY, 40, "the swatches are drawn under the colour scheme")
    }
}
