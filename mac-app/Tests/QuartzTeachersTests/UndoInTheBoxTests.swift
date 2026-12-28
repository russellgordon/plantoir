import AppKit
import ObjectiveC
import Observation
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Edit > Undo and Redo while typing in a settings box (#1131): what the box
/// shows is what the form holds and what is written to the file. The boxes
/// are the real ones, in the real Course Settings form and the real New
/// Course window, drawn off the screen.
@MainActor
final class UndoInTheBoxTests: XCTestCase {

    // MARK: - Types

    /// One box of Course Settings, by its setting and the text it starts with.
    struct Box {

        // MARK: - Stored properties

        let key: String

        let holds: String
    }

    /// In the app's own window, Undo in a field reaches the window's undo
    /// manager. A bare `NSWindow` does so only with a delegate that gives it
    /// one, set once the form is in it (measured on macOS 26.6 against the
    /// app's window): without this, the tests of Undo from another box would
    /// pass with the footer's typing left behind.
    @MainActor
    final class UndoOfTheWindow: NSObject, NSWindowDelegate {

        // MARK: - Stored properties

        let undoManager: UndoManager = UndoManager()

        // MARK: - Functions

        func windowWillReturnUndoManager(_ window: NSWindow) -> UndoManager? {
            return undoManager
        }
    }

    /// Counts the "text changed" notices a box gives.
    @MainActor
    final class NoticeCounter: NSObject {

        // MARK: - Stored properties

        var total: Int = 0

        // MARK: - Functions

        @objc func count(_ notification: Notification) {
            total += 1
        }
    }

    /// Whether the sidebar's rename field is open beside the form.
    @Observable
    final class Renaming {

        // MARK: - Stored properties

        var isOpen: Bool = false
    }

    /// The form with the sidebar's own rename field beside it.
    struct FormBesideTheRenameField: View {

        // MARK: - Stored properties

        let course: Course

        let session: CourseSettingsSession

        let renaming: Renaming

        // MARK: - Body

        var body: some View {
            HStack(alignment: .top) {
                if renaming.isOpen {
                    CourseCodeField(course: course)
                        .frame(width: 200)
                }
                CourseSettingsView(course: course, session: session)
                    .disclosureGroupStyle(OpenDisclosureGroupStyle())
            }
        }
    }

    /// What the Class Dates box is given.
    @Observable
    final class Dates {

        // MARK: - Stored properties

        var typed: String = ""
    }

    struct DatesPage: View {

        // MARK: - Stored properties

        @Bindable var dates: Dates

        // MARK: - Body

        var body: some View {
            ClassDatesTextBox(text: $dates.typed, accessibilityName: "Dates", identifier: "datesBox")
        }
    }

    // MARK: - Stored properties

    static let courseName: Box = Box(key: "course_name", holds: "Robotics")
    static let shortLabel: Box = Box(key: "custom_short_name", holds: "Robo")
    static let schoolName: Box = Box(key: "print_school_name", holds: "Our School")
    static let webAddress: Box = Box(key: "custom_domains", holds: "robots.example.com")
    static let footer: Box = Box(key: "footer_html", holds: "Our footer")

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var session: CourseSettingsSession = CourseSettingsSession()

    /// Kept here, since a window holds its delegate weakly.
    var undoOfTheWindow: UndoOfTheWindow? = nil

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-in-the-box-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("undo-in-the-box-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
        undoOfTheWindow = UndoOfTheWindow()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func stepCount() throws -> Int {
        return try UndoJournal(folderURL: listFolder).read().records.count
    }

    /// Runs the main run loop until `isTrue`, or fails after ten seconds.
    func wait(_ what: String, until isTrue: () throws -> Bool) throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if try isTrue() {
                return
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTFail("never happened: " + what)
    }

    func waitForEveryWrite() throws {
        try wait("every write ends", until: { return !SettingsAutosave.anyIsWriting })
    }

    func shown<Page: View>(_ page: Page, size: NSSize) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(rootView: page)
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        window.delegate = undoOfTheWindow
        return window
    }

    /// The boxes a teacher can type in, down the window: fields, and text
    /// boxes such as the footer's.
    func boxes(in view: NSView?) -> [NSView] {
        var found: [NSView] = []
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                found.append(field)
            } else if let box = child as? NSTextView, box.isEditable, !box.isFieldEditor {
                found.append(box)
            }
            found += boxes(in: child)
        }
        return found
    }

    func text(of box: NSView) -> String {
        if let field = box as? NSTextField {
            return field.stringValue
        }
        return (box as? NSTextView)?.string ?? ""
    }

    /// A club with every box of Course Settings filled in, as its file has it.
    func makeClub(shortLabel: String = UndoInTheBoxTests.shortLabel.holds) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let data: Data = try Data(contentsOf: course.configFileURL)
        var whole: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        whole["course_code"] = "ROBOT"
        whole["deploy_target"] = "netlify"
        whole[UndoInTheBoxTests.courseName.key] = UndoInTheBoxTests.courseName.holds
        whole[UndoInTheBoxTests.shortLabel.key] = shortLabel
        whole[UndoInTheBoxTests.schoolName.key] = UndoInTheBoxTests.schoolName.holds
        whole[UndoInTheBoxTests.footer.key] = UndoInTheBoxTests.footer.holds
        whole[UndoInTheBoxTests.webAddress.key] = ["sections": ["section1": ["netlify": UndoInTheBoxTests.webAddress.holds]]]
        let filledIn: Data = try JSONSerialization.data(withJSONObject: whole, options: [.prettyPrinted, .sortedKeys])
        try filledIn.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        return course
    }

    func settingsForm(of course: Course) -> NSWindow {
        return shown(
            CourseSettingsView(course: course, session: session).disclosureGroupStyle(OpenDisclosureGroupStyle()),
            size: NSSize(width: 900, height: 5000)
        )
    }

    func value(of box: Box, in configuration: CourseConfiguration) -> String? {
        if box.key == UndoInTheBoxTests.webAddress.key {
            return configuration.customDomain(forSection: 1, destinationType: "netlify")
        }
        return configuration.values[box.key] as? String
    }

    func valueInTheFile(of box: Box, for course: Course) throws -> String? {
        return value(of: box, in: try CourseConfiguration(contentsOf: course.configFileURL))
    }

    /// The box itself, once it is drawn with the text it starts with.
    func drawn(_ box: Box, in window: NSWindow) throws -> NSView {
        var found: NSView? = nil
        try wait(box.key + " is drawn", until: {
            for candidate in boxes(in: window.contentView) {
                if text(of: candidate) == box.holds {
                    found = candidate
                }
            }
            return found != nil
        })
        return try XCTUnwrap(found, box.key)
    }

    /// Gives the box the keyboard and hands over what is typed into.
    func startTyping(in box: Box, of course: Course, in window: NSWindow) throws -> NSTextView {
        XCTAssertTrue(window.makeFirstResponder(try drawn(box, in: window)))
        let autosave: SettingsAutosave = session.autosave(for: course)
        try wait(box.key + " has the keyboard", until: { return autosave.keysBeingTyped == [box.key] })
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView, box.key)
        editor.setSelectedRange(NSRange(location: (editor.string as NSString).length, length: 0))
        return editor
    }

    /// Types `typed` as one thing Undo takes back.
    func type(_ typed: String, into editor: NSTextView) throws {
        try asOneUndo(in: editor) {
            for character in typed {
                editor.insertText(String(character), replacementRange: editor.selectedRange())
            }
        }
    }

    /// AppKit groups what one key event changes. A test has no key event, so
    /// the group is made here.
    func asOneUndo(in editor: NSTextView, _ edit: () -> Void) throws {
        let undoManager: UndoManager = try XCTUnwrap(editor.undoManager)
        XCTAssertEqual(undoManager.groupingLevel, 0, "a group was left open")
        undoManager.groupsByEvent = false
        undoManager.beginUndoGrouping()
        edit()
        editor.breakUndoCoalescing()
        undoManager.endUndoGrouping()
        undoManager.groupsByEvent = true
    }

    /// Return, as a window offers it to its default button.
    func pressReturn(in window: NSWindow) throws -> Bool {
        let event: NSEvent = try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
            windowNumber: window.windowNumber, context: nil,
            characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36
        ))
        return window.performKeyEquivalent(with: event)
    }

    /// What Edit > Undo and Edit > Redo send to the box with the keyboard.
    func choose(_ action: String, in editor: NSTextView) {
        XCTAssertTrue(editor.tryToPerform(Selector((action + ":")), with: nil), "nothing takes \(action)")
    }

    /// Types "a", then "b", and takes the "b" back.
    func typeTwiceAndUndoOnce(in box: Box, of course: Course, in window: NSWindow) throws -> NSTextView {
        let editor: NSTextView = try startTyping(in: box, of: course, in: window)
        try type("a", into: editor)
        try type("b", into: editor)
        try wait(box.key + ": the form has the typing", until: {
            return value(of: box, in: course.configuration) == box.holds + "ab"
        })
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, box.holds + "a", box.key + ": the box after Undo")
        return editor
    }

    func leave(_ box: Box, of course: Course, in window: NSWindow) throws {
        XCTAssertTrue(window.makeFirstResponder(nil))
        let autosave: SettingsAutosave = session.autosave(for: course)
        try wait(box.key + " is left", until: { return autosave.fieldsBeingEdited.isEmpty })
        try waitForEveryWrite()
    }

    /// Undo, then leaving the box: the form and the file have what it shows,
    /// as one step.
    func checkUndoThenLeave(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        _ = try typeTwiceAndUndoOnce(in: box, of: course, in: window)
        XCTAssertEqual(value(of: box, in: course.configuration), box.holds + "a", "the form after Undo", line: line)
        try leave(box, of: course, in: window)
        XCTAssertEqual(try valueInTheFile(of: box, for: course), box.holds + "a", "the file", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    /// Undo, Redo, then leaving the box.
    func checkRedoThenLeave(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try typeTwiceAndUndoOnce(in: box, of: course, in: window)
        XCTAssertEqual(value(of: box, in: course.configuration), box.holds + "a", "the form after Undo", line: line)
        choose("redo", in: editor)
        XCTAssertEqual(editor.string, box.holds + "ab", "the box after Redo", line: line)
        XCTAssertEqual(value(of: box, in: course.configuration), box.holds + "ab", "the form after Redo", line: line)
        try leave(box, of: course, in: window)
        XCTAssertEqual(try valueInTheFile(of: box, for: course), box.holds + "ab", "the file", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    /// Undo all the way back, then leaving the box: nothing to write.
    func checkUndoToTheStoredText(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let before: Data = try Data(contentsOf: course.configFileURL)
        let editor: NSTextView = try typeTwiceAndUndoOnce(in: box, of: course, in: window)
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, box.holds, "the box after the second Undo", line: line)
        try leave(box, of: course, in: window)
        XCTAssertEqual(value(of: box, in: course.configuration), box.holds, "the form", line: line)
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before, "the file was written", line: line)
        XCTAssertEqual(try stepCount(), 0, "a step for nothing", line: line)
    }

    // MARK: - Undo, then leave

    func testUndoInTheCourseNameBox() throws {
        try checkUndoThenLeave(UndoInTheBoxTests.courseName)
    }

    func testUndoInTheShortLabelBox() throws {
        try checkUndoThenLeave(UndoInTheBoxTests.shortLabel)
    }

    func testUndoInTheSchoolNameBox() throws {
        try checkUndoThenLeave(UndoInTheBoxTests.schoolName)
    }

    func testUndoInASectionsWebAddressBox() throws {
        try checkUndoThenLeave(UndoInTheBoxTests.webAddress)
    }

    /// The footer is a `TextEditor`, not a `borderedTextField()`.
    func testUndoInTheFooterBox() throws {
        try checkUndoThenLeave(UndoInTheBoxTests.footer)
    }

    // MARK: - Undo as soon as the box is entered

    /// Typing and Undo before the run loop turns once, so before SwiftUI has
    /// heard that the box has the keyboard (#1137).
    func checkUndoStraightAfterEntering(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        XCTAssertTrue(window.makeFirstResponder(try drawn(box, in: window)), line: line)
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView, box.key)
        let autosave: SettingsAutosave = session.autosave(for: course)
        XCTAssertEqual(autosave.keysBeingTyped, [], "SwiftUI has already heard, so this checks nothing", line: line)
        editor.setSelectedRange(NSRange(location: (editor.string as NSString).length, length: 0))
        try type("a", into: editor)
        try type("b", into: editor)
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, box.holds + "a", "the box after Undo", line: line)
        try wait(box.key + " has the keyboard", until: { return autosave.keysBeingTyped == [box.key] })
        XCTAssertEqual(editor.string, box.holds + "a", "the box once SwiftUI has heard", line: line)
        XCTAssertEqual(value(of: box, in: course.configuration), box.holds + "a", "the form after Undo", line: line)
        try leave(box, of: course, in: window)
        XCTAssertEqual(try valueInTheFile(of: box, for: course), box.holds + "a", "the file", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    func testUndoStraightAfterEnteringTheCourseNameBox() throws {
        try checkUndoStraightAfterEntering(UndoInTheBoxTests.courseName)
    }

    func testUndoStraightAfterEnteringAWebAddressBox() throws {
        try checkUndoStraightAfterEntering(UndoInTheBoxTests.webAddress)
    }

    func testUndoStraightAfterEnteringTheFooterBox() throws {
        try checkUndoStraightAfterEntering(UndoInTheBoxTests.footer)
    }

    // MARK: - One notice for one Undo

    /// Every box in a window shares the window's one listener: an Undo gives
    /// the box one notice, not one for each box in the form (#1137).
    func testOneUndoGivesOneNotice() throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try startTyping(in: UndoInTheBoxTests.courseName, of: course, in: window)
        try type("a", into: editor)
        let notices: NoticeCounter = NoticeCounter()
        NotificationCenter.default.addObserver(
            notices, selector: #selector(NoticeCounter.count), name: NSText.didChangeNotification, object: editor
        )
        choose("undo", in: editor)
        XCTAssertEqual(notices.total, 1)
    }

    /// A text view that looks after its own Undo (Class Dates), in a window
    /// whose only box is a field, keeps its typing when it is left.
    func testATextViewThatDidNotAskKeepsItsTypingWhenLeft() throws {
        let window: NSWindow = shown(
            TextField("A field", text: Binding.constant("")).borderedTextField(), size: NSSize(width: 300, height: 200)
        )
        defer {
            window.orderOut(nil)
            window.close()
        }
        try wait("the field is drawn", until: { return !boxes(in: window.contentView).isEmpty })
        let box: NSTextView = NSTextView(frame: NSRect(x: 0, y: 0, width: 200, height: 60))
        box.allowsUndo = true
        window.contentView?.addSubview(box)
        XCTAssertTrue(window.makeFirstResponder(box))
        try type("a", into: box)
        XCTAssertTrue(window.makeFirstResponder(nil))
        XCTAssertEqual(box.undoManager?.canUndo, true)
    }

    // MARK: - Redo, then leave

    func testRedoInTheCourseNameBox() throws {
        try checkRedoThenLeave(UndoInTheBoxTests.courseName)
    }

    func testRedoInTheShortLabelBox() throws {
        try checkRedoThenLeave(UndoInTheBoxTests.shortLabel)
    }

    func testRedoInASectionsWebAddressBox() throws {
        try checkRedoThenLeave(UndoInTheBoxTests.webAddress)
    }

    func testRedoInTheFooterBox() throws {
        try checkRedoThenLeave(UndoInTheBoxTests.footer)
    }

    // MARK: - A short label longer than the box takes

    /// An older label may be longer than 12. Undo gives back a letter, or
    /// everything, deleted from it; Redo takes it away again.
    func testUndoGivesBackWhatWasDeletedFromALongShortLabel() throws {
        let long: String = "Robotics and Coding"
        let box: Box = Box(key: UndoInTheBoxTests.shortLabel.key, holds: long)
        let course: Course = try makeClub(shortLabel: long)
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let before: Data = try Data(contentsOf: course.configFileURL)
        let editor: NSTextView = try startTyping(in: box, of: course, in: window)
        for left in ["Robotics and Codin", ""] {
            if left.isEmpty {
                editor.selectAll(nil)
            }
            try asOneUndo(in: editor) {
                editor.deleteBackward(nil)
            }
            try wait("“\(left)” is in the form", until: { return value(of: box, in: course.configuration) == left })
            choose("undo", in: editor)
            XCTAssertEqual(editor.string, long, "the box after Undo of “\(left)”")
            XCTAssertEqual(value(of: box, in: course.configuration), long, "the form after Undo of “\(left)”")
            choose("redo", in: editor)
            XCTAssertEqual(editor.string, left, "the box after Redo")
            XCTAssertEqual(value(of: box, in: course.configuration), left, "the form after Redo")
            choose("undo", in: editor)
            XCTAssertEqual(editor.string, long, "the box after the second Undo of “\(left)”")
        }
        try leave(box, of: course, in: window)
        XCTAssertEqual(value(of: box, in: course.configuration), long)
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
        XCTAssertEqual(try stepCount(), 0)
    }

    // MARK: - Undo back to what is stored

    func testUndoToTheStoredCourseNameWritesNothing() throws {
        try checkUndoToTheStoredText(UndoInTheBoxTests.courseName)
    }

    func testUndoToTheStoredWebAddressWritesNothing() throws {
        try checkUndoToTheStoredText(UndoInTheBoxTests.webAddress)
    }

    func testUndoToTheStoredFooterWritesNothing() throws {
        try checkUndoToTheStoredText(UndoInTheBoxTests.footer)
    }

    // MARK: - Undo with the keyboard in another box

    /// Edit > Undo and Redo over this test's list, for the box with the
    /// keyboard in `window`.
    func editMenu(for course: Course, in window: NSWindow) -> EditUndoCommandsModel {
        let folder: URL = root
        let folderPath: String = UndoMenuFront.canonicalFolderPath(of: folder) ?? folder.path
        let resolveRoot: @Sendable (UndoWorkingFolder) -> URL? = { (_: UndoWorkingFolder) -> URL? in
            return folder
        }
        let state: UndoMenuState = UndoMenuState(
            journal: UndoJournal(folderURL: listFolder),
            frontWindow: { return UndoMenuFront(workingFolderPath: folderPath, courseCode: course.code) },
            holdsInThisCopy: { return UndoHoldsInThisCopy.nothing },
            resolveRoot: resolveRoot
        )
        return EditUndoCommandsModel(
            menuState: state,
            focus: { return EditUndoFocus.reading(firstResponder: window.firstResponder, sheetOrAlertIsOpen: false) },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(direction, in: journal, named: named, resolveRoot: resolveRoot)
            },
            typing: { (direction: UndoDirection) in
                window.firstResponder?.tryToPerform(Selector((direction == .backward ? "undo:" : "redo:")), with: nil)
            },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in
                // What the app's open windows do after a step moves.
                try? course.configuration.reloadFromDisk(url: course.configFileURL)
            },
            say: { (sentence: String) in
                XCTFail("said: " + sentence)
            }
        )
    }

    func refresh(_ menu: EditUndoCommandsModel) throws {
        var isDone: Bool = false
        Task { @MainActor in
            await menu.menuState.refresh()
            isDone = true
        }
        try wait("the menu is read again", until: { return isDone })
    }

    func choose(_ direction: UndoDirection, from menu: EditUndoCommandsModel) throws {
        var isDone: Bool = false
        Task { @MainActor in
            await menu.choose(direction)
            isDone = true
        }
        try wait("the menu's item has run", until: { return isDone })
    }

    func checkTheFormAndTheFileHave(_ expected: String, in box: Box, shownBy view: NSView, of course: Course, _ when: String, line: UInt) throws {
        try wait("\(box.key) shows “\(expected)” \(when)", until: { return text(of: view) == expected })
        XCTAssertEqual(value(of: box, in: course.configuration), expected, "\(box.key): the form \(when)", line: line)
        XCTAssertEqual(try valueInTheFile(of: box, for: course), expected, "\(box.key): the file \(when)", line: line)
    }

    /// Once a box is left, what was typed in it is one step on the working
    /// folder's list, and Undo in the next box never takes it back letter by
    /// letter. The list's step is offered once no box has the keyboard
    /// (#989: in a box, Undo is of its own typing).
    func checkUndoFromAnotherBox(typedIn first: Box, thenIn second: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let menu: EditUndoCommandsModel = editMenu(for: course, in: window)
        let firstView: NSView = try drawn(first, in: window)
        let secondView: NSView = try drawn(second, in: window)
        let firstEditor: NSTextView = try startTyping(in: first, of: course, in: window)
        try type("a", into: firstEditor)
        let typed: String = first.holds + "a"
        try wait("the form has the typing", until: { return value(of: first, in: course.configuration) == typed })
        XCTAssertEqual(menu.item(.backward).route, .typing, "Undo is of the typing while the box has the keyboard", line: line)

        // At once, before the form hears that the keyboard has moved.
        XCTAssertTrue(window.makeFirstResponder(secondView))
        let secondEditor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        XCTAssertEqual(menu.item(.backward).route, .greyed, "the box just reached has nothing to undo", line: line)
        choose("undo", in: secondEditor)
        try wait("the typing is written", until: { return try valueInTheFile(of: first, for: course) == typed })
        try waitForEveryWrite()
        choose("undo", in: secondEditor)
        try checkTheFormAndTheFileHave(typed, in: first, shownBy: firstView, of: course, "after Undo in the other box", line: line)
        try checkTheFormAndTheFileHave(second.holds, in: second, shownBy: secondView, of: course, "after Undo in it", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)

        try leave(second, of: course, in: window)
        try refresh(menu)
        let item: EditUndoItem = menu.item(.backward)
        XCTAssertEqual(item.route, .theList, line: line)
        XCTAssertEqual(item.title, "Undo Save Course Settings", line: line)
        try choose(.backward, from: menu)
        try checkTheFormAndTheFileHave(first.holds, in: first, shownBy: firstView, of: course, "after the step is undone", line: line)
        try checkTheFormAndTheFileHave(second.holds, in: second, shownBy: secondView, of: course, "after the step is undone", line: line)
        try refresh(menu)
        XCTAssertNotEqual(menu.item(.backward).route, .theList, "it was one step", line: line)
    }

    func testUndoInCourseNameAfterTypingInTheFooter() throws {
        try checkUndoFromAnotherBox(typedIn: UndoInTheBoxTests.footer, thenIn: UndoInTheBoxTests.courseName)
    }

    func testUndoInCourseNameAfterTypingInSchoolName() throws {
        try checkUndoFromAnotherBox(typedIn: UndoInTheBoxTests.schoolName, thenIn: UndoInTheBoxTests.courseName)
    }

    func testUndoInTheFooterAfterTypingInCourseName() throws {
        try checkUndoFromAnotherBox(typedIn: UndoInTheBoxTests.courseName, thenIn: UndoInTheBoxTests.footer)
    }

    /// Leaving the footer takes out its own typing alone: another's action in
    /// the window's undo manager stays.
    func testLeavingTheFooterKeepsAnothersUndo() throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try startTyping(in: UndoInTheBoxTests.footer, of: course, in: window)
        let undoManager: UndoManager = try XCTUnwrap(editor.undoManager)
        XCTAssertTrue(undoManager === window.undoManager, "the footer's typing is in the window's undo manager")
        let another: NSObject = NSObject()
        try asOneUndo(in: editor) {
            undoManager.registerUndo(withTarget: another) { (_: NSObject) in
            }
        }
        try type("a", into: editor)
        try leave(UndoInTheBoxTests.footer, of: course, in: window)
        XCTAssertTrue(undoManager.canUndo, "the other action is still there")
        undoManager.undo()
        XCTAssertEqual(editor.string, UndoInTheBoxTests.footer.holds + "a", "and it is not the footer's typing")
        XCTAssertFalse(undoManager.canUndo)
    }

    // MARK: - The footer left by a control that moves the keyboard itself

    /// The app's own main window, off every display in the tests, or a skip
    /// when this session has none (#315), as `UnitTestHostWindowsTests` does.
    func appWindow() throws -> NSWindow {
        for window in NSApp.windows where window.frameAutosaveName.hasPrefix("main-AppWindow") {
            return window
        }
        throw XCTSkip("No main window in this host (a hidden or locked session, #315).")
    }

    /// Types in the footer, leaves it by `leaveTheFooter`, which has SwiftUI
    /// move the keyboard (`@FocusState`), and chooses Undo where it lands.
    func checkUndoAfterSwiftUIMovesTheKeyboard(line: UInt = #line, by leaveTheFooter: (Renaming) throws -> Void) throws {
        let window: NSWindow = try appWindow()
        let content: NSView = try XCTUnwrap(window.contentView)
        let course: Course = try makeClub()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let renaming: Renaming = Renaming()
        let page: NSView = NSHostingView(
            rootView: FormBesideTheRenameField(course: course, session: session, renaming: renaming).environment(workspace)
        )
        page.frame = NSRect(x: 0, y: 0, width: 1100, height: 5000)
        content.addSubview(page)
        defer {
            window.makeFirstResponder(nil)
            page.removeFromSuperview()
        }
        let footer: Box = UndoInTheBoxTests.footer
        let courseName: Box = UndoInTheBoxTests.courseName
        let footerView: NSView = try drawn(footer, in: window)
        let courseNameView: NSView = try drawn(courseName, in: window)
        let menu: EditUndoCommandsModel = editMenu(for: course, in: window)
        try type("a", into: try startTyping(in: footer, of: course, in: window))
        let typed: String = footer.holds + "a"
        try wait("the form has the typing", until: { return value(of: footer, in: course.configuration) == typed })
        XCTAssertEqual(menu.item(.backward).route, .typing, line: line)

        try leaveTheFooter(renaming)
        try wait("a field has the keyboard", until: {
            return (window.firstResponder as? NSTextView)?.isFieldEditor == true
        })
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        XCTAssertNotEqual(menu.item(.backward).route, .typing, "the footer's typing can still be undone", line: line)
        choose("undo", in: editor)
        try wait("the typing is written", until: { return try valueInTheFile(of: footer, for: course) == typed })
        try waitForEveryWrite()
        choose("undo", in: editor)
        try checkTheFormAndTheFileHave(typed, in: footer, shownBy: footerView, of: course, "after Undo", line: line)
        try checkTheFormAndTheFileHave(courseName.holds, in: courseName, shownBy: courseNameView, of: course, "after Undo", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    /// The smiley button beside Header emoji gives its field the keyboard.
    func testUndoAfterLeavingTheFooterByTheEmojiButton() throws {
        // The button also opens the system's emoji palette, which no test
        // may leave on a screen.
        let palette: Method = try XCTUnwrap(
            class_getInstanceMethod(NSApplication.self, #selector(NSApplication.orderFrontCharacterPalette(_:)))
        )
        let opensNothing: @convention(block) (NSApplication, Any?) -> Void = { (_: NSApplication, _: Any?) in
        }
        let asBefore: IMP = method_setImplementation(palette, imp_implementationWithBlock(opensNothing))
        defer {
            // The button has opened it by the time its press returns.
            method_setImplementation(palette, asBefore)
        }
        try checkUndoAfterSwiftUIMovesTheKeyboard(by: { (_: Renaming) in
            try wait("the emoji button is pressed", until: { return AccessibilityInspector.press(identifier: "emojiPaletteButton") })
        })
    }

    /// The sidebar's rename field takes the keyboard as it appears.
    func testUndoAfterLeavingTheFooterForTheRenameField() throws {
        try checkUndoAfterSwiftUIMovesTheKeyboard(by: { (renaming: Renaming) in
            renaming.isOpen = true
        })
    }

    // MARK: - Undo, then leave the form

    /// Closing the window with the keyboard still in the box.
    func checkUndoThenCloseTheWindow(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        _ = try typeTwiceAndUndoOnce(in: box, of: course, in: window)
        window.close()
        try waitForEveryWrite()
        XCTAssertEqual(try valueInTheFile(of: box, for: course), box.holds + "a", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    /// What a quit calls, with the keyboard still in the box
    /// (`AppDelegate.applicationShouldTerminate`).
    func checkUndoThenQuit(_ box: Box, line: UInt = #line) throws {
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        _ = try typeTwiceAndUndoOnce(in: box, of: course, in: window)
        SettingsAutosave.finishWhatIsBeingTypedEverywhere()
        try waitForEveryWrite()
        XCTAssertEqual(try valueInTheFile(of: box, for: course), box.holds + "a", line: line)
        XCTAssertEqual(try stepCount(), 1, line: line)
    }

    func testUndoThenCloseTheWindow() throws {
        try checkUndoThenCloseTheWindow(UndoInTheBoxTests.courseName)
    }

    func testUndoInTheFooterThenCloseTheWindow() throws {
        try checkUndoThenCloseTheWindow(UndoInTheBoxTests.footer)
    }

    func testUndoThenQuit() throws {
        try checkUndoThenQuit(UndoInTheBoxTests.schoolName)
    }

    func testUndoInTheFooterThenQuit() throws {
        try checkUndoThenQuit(UndoInTheBoxTests.footer)
    }

    // MARK: - Undo never asks for text that is gone (#1155)

    /// One box, in a window of its own.
    struct OneBoxPage: View {

        // MARK: - Stored properties

        @State var name: String = ""

        // MARK: - Body

        var body: some View {
            TextField("", text: $name)
                .borderedTextField()
                .frame(width: 300)
        }
    }

    /// The one box of a window, once it is drawn.
    func theOnlyBox(in window: NSWindow) throws -> NSView {
        try wait("the box is drawn", until: { return !boxes(in: window.contentView).isEmpty })
        return try XCTUnwrap(boxes(in: window.contentView).first)
    }

    /// Runs the main actor's other work until `isTrue`, so that a closed
    /// window is really let go of.
    func waitForTheMainActor(_ what: String, until isTrue: @escaping () -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if isTrue() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: " + what)
    }

    /// Opens a window, types in its box, and closes it with the keyboard
    /// still in the box. Hands back who can say whether the window is gone.
    func closeAWindowBeingTypedIn() throws -> () -> Bool {
        let window: NSWindow = shown(OneBoxPage(), size: NSSize(width: 400, height: 200))
        let field: NSView = try theOnlyBox(in: window)
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        editor.insertText("ics3u.school.ca", replacementRange: editor.selectedRange())
        window.orderOut(nil)
        window.close()
        return { [weak window] in
            return window == nil
        }
    }

    /// SwiftUI's fields share one field editor in every window. The typing of
    /// a box whose window went with the edit unfinished is not the next box's
    /// to undo.
    func testABoxHasNoUndoOfTheTypingInAClosedWindow() async throws {
        let isGone: () -> Bool = try closeAWindowBeingTypedIn()
        try await waitForTheMainActor("the first window is let go of", until: isGone)

        let window: NSWindow = shown(OneBoxPage(), size: NSSize(width: 400, height: 200))
        defer {
            window.makeFirstResponder(nil)
            window.orderOut(nil)
            window.close()
        }
        let field: NSView = try theOnlyBox(in: window)
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        XCTAssertEqual(editor.undoManager?.canUndo, false, "there is something to undo before the first letter")
        try type("Robotics", into: editor)
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "")
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "")
    }

    /// A field that types into the window's own undo manager, as a field may
    /// ask to.
    final class FieldWithTheWindowsUndo: NSTextField {

        // MARK: - Functions

        @objc(undoManagerForTextView:)
        func undoManagerOfTheWindow(for textView: NSTextView) -> UndoManager? {
            return window?.undoManager
        }
    }

    /// The window's own Undo holds other work: entering a field that uses it
    /// leaves it alone.
    func testEnteringAFieldKeepsTheWindowsOwnUndo() throws {
        let window: NSWindow = shown(OneBoxPage(), size: NSSize(width: 400, height: 200))
        defer {
            window.makeFirstResponder(nil)
            window.orderOut(nil)
            window.close()
        }
        _ = try theOnlyBox(in: window)
        let field: FieldWithTheWindowsUndo = FieldWithTheWindowsUndo(string: "x")
        window.contentView?.addSubview(field)
        let windowsUndo: UndoManager = try XCTUnwrap(window.undoManager)
        windowsUndo.registerUndo(withTarget: self) { (_: UndoInTheBoxTests) in }

        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        XCTAssertTrue(editor.isFieldEditor)
        XCTAssertTrue(editor.undoManager === windowsUndo, "the field has an Undo of its own, so this checks nothing")
        XCTAssertTrue(windowsUndo.canUndo, "the window's own Undo was emptied")
    }

    /// A suggested name pressed while the name is being typed is one more
    /// step in the box: Undo and Redo go through it, and never raise.
    func testUndoAfterASuggestedNameIsPressed() throws {
        let suggested: String = try XCTUnwrap(CourseNameCatalog.names(forCode: "SCH3U")).short
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let window: NSWindow = shown(
            NewCourseWizardView(courseCode: "SCH3U").environment(workspace), size: NSSize(width: 800, height: 1600)
        )
        window.title = "New Course " + root.lastPathComponent
        defer {
            window.makeFirstResponder(nil)
            window.orderOut(nil)
            window.contentView = nil
            window.close()
        }
        let placeholder: String = CourseConfiguration.courseNameWhenEmpty(courseCode: "SCH3U")
        var nameBox: NSTextField? = nil
        try wait("the name box is drawn", until: {
            for box in boxes(in: window.contentView) {
                if let field = box as? NSTextField, field.placeholderString == placeholder {
                    nameBox = field
                }
            }
            return nameBox != nil
        })
        XCTAssertTrue(window.makeFirstResponder(nameBox))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        try type("My own name", into: editor)
        // The form redraws between a teacher's typing and a click. A press
        // before it has is one change with the typing, and the box is not
        // redrawn for it. The heading in the fonts' preview has the name.
        try wait("the form has drawn the typed name", until: {
            let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
            for preview in tree.elements(identifiedAs: "fontPairingPreview") {
                if preview.value.contains("My own name") {
                    return true
                }
            }
            return false
        })
        try wait("the suggestion can be pressed", until: {
            return AccessibilityTree.press(identifiedAs: "suggestedShortNameButton", inWindowTitled: window.title) == [.success]
        })
        try wait("the box has the suggested name", until: { return editor.string == suggested })
        XCTAssertTrue(window.firstResponder === editor, "the box lost the keyboard, so this checks nothing")

        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "My own name")
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "")
        choose("redo", in: editor)
        XCTAssertEqual(editor.string, "My own name")
        choose("redo", in: editor)
        XCTAssertEqual(editor.string, suggested)
    }

    /// The footer changed by something else while it is being typed in: the
    /// typing is gone, so neither Undo nor Redo has any of it.
    func checkTheFooterSetByCode(thenChoose action: String, line: UInt = #line) throws {
        let footer: Box = UndoInTheBoxTests.footer
        let course: Course = try makeClub()
        let window: NSWindow = settingsForm(of: course)
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try typeTwiceAndUndoOnce(in: footer, of: course, in: window)
        course.configuration.footerHTML = "x"
        try wait("the box shows the new footer", until: { return editor.string == "x" })
        choose(action, in: editor)
        XCTAssertEqual(editor.string, "x", "the box", line: line)
        XCTAssertEqual(course.configuration.footerHTML, "x", "the form", line: line)

        try type("yz", into: editor)
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "x", "what is typed after it can be undone", line: line)
    }

    func testUndoAfterTheFooterIsSetByCode() throws {
        try checkTheFooterSetByCode(thenChoose: "undo")
    }

    func testRedoAfterTheFooterIsSetByCode() throws {
        try checkTheFooterSetByCode(thenChoose: "redo")
    }

    /// The Class Dates box, whose text view is Plantoir's own.
    func testUndoAfterTheDatesBoxIsSetByCode() throws {
        let dates: Dates = Dates()
        let window: NSWindow = shown(DatesPage(dates: dates), size: NSSize(width: 400, height: 200))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try XCTUnwrap(try theOnlyBox(in: window) as? NSTextView)
        XCTAssertTrue(window.makeFirstResponder(editor))
        try type("2027-02-01", into: editor)
        dates.typed = "x"
        try wait("the box shows the new dates", until: { return editor.string == "x" })
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "x")
    }

    // MARK: - New Course

    /// Create Course, by Return with the keyboard still in the name box after
    /// an Undo, makes the course with the name the box shows. The folder's
    /// setup script is a stand-in that keeps what it was given.
    ///
    /// A course's code, so what is made is a course (a club's would tick the
    /// club box, #1146). It is there from the start, never typed: typing one
    /// opens the list of codes, which has Return while it is open.
    func testNewCourseIsCreatedWithWhatTheBoxShows() throws {
        let given: URL = root.appendingPathComponent("given.json")
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
        let script: URL = root.appendingPathComponent("setup.sh")
        let lines: String = "#!/bin/bash\ncd \"" + root.path + "\"\n"
            + "find courses -name course_config.json -exec cp {} given.json \\;\nexit 1\n"
        try lines.write(to: script, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let window: NSWindow = shown(
            NewCourseWizardView(courseCode: "ABC1D").environment(workspace), size: NSSize(width: 800, height: 1600)
        )
        defer {
            window.orderOut(nil)
            window.contentView = nil
            window.close()
        }
        var nameBox: NSTextField? = nil
        try wait("the name box is drawn", until: {
            for box in boxes(in: window.contentView) {
                if let field = box as? NSTextField, field.placeholderString == "ABC1D" {
                    nameBox = field
                }
            }
            return nameBox != nil
        })
        XCTAssertTrue(window.makeFirstResponder(nameBox))
        let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
        try type("Robotics", into: editor)
        try type(" Club", into: editor)
        choose("undo", in: editor)
        XCTAssertEqual(editor.string, "Robotics")
        try wait("Create Course takes Return", until: { return try pressReturn(in: window) })
        try wait("the setup was given a course", until: { return FileManager.default.fileExists(atPath: given.path) })
        try wait("its settings are whole", until: { return (try? CourseConfiguration(contentsOf: given)) != nil })
        XCTAssertEqual(try CourseConfiguration(contentsOf: given).courseName, "Robotics")
    }
}
