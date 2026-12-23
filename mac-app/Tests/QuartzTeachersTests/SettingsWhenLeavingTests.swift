import AppKit
import Observation
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Text still being typed in Course Settings is written when the teacher
/// leaves: the window closed, another app brought to the front, Plantoir
/// quit, or the page gone (#986 c; `contracts/shared-rules.json` →
/// `savingSettings.whenAChangeIsWritten.leaving`).
@MainActor
final class SettingsWhenLeavingTests: XCTestCase {

    // MARK: - Types

    /// What the window shows, changed by a test as the sidebar would.
    @Observable
    final class Shown {

        // MARK: - Stored properties

        var course: Course?

        // MARK: - Initializer

        init(course: Course?) {
            self.course = course
        }
    }

    struct Page: View {

        // MARK: - Stored properties

        let shown: Shown

        let session: CourseSettingsSession

        // MARK: - Body

        var body: some View {
            if let course = shown.course {
                CourseSettingsView(course: course, session: session)
                    .id(course.code)
            }
        }
    }

    /// A write held open until the test lets it end.
    @MainActor
    final class HeldWrite {

        // MARK: - Stored properties

        var events: [String] = []

        let hasBegun: XCTestExpectation = XCTestExpectation(description: "the write has begun")

        private var held: CheckedContinuation<Void, Never>? = nil

        // MARK: - Functions

        func write() async -> SettingsAutosave.Outcome {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                held = continuation
                hasBegun.fulfill()
            }
            events.append("written")
            return .done
        }

        func letItEnd() {
            held?.resume()
            held = nil
        }
    }

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var session: CourseSettingsSession = CourseSettingsSession()

    var window: NSWindow? = nil

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("leaving-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("leaving-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
    }

    override func tearDown() async throws {
        FolderRenameRun.quitIsGoingAhead = false
        window?.orderOut(nil)
        window?.close()
        window = nil
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func stepCount() throws -> Int {
        return try UndoJournal(folderURL: listFolder).read().records.count
    }

    func onDisk(_ course: Course) throws -> CourseConfiguration {
        return try CourseConfiguration(contentsOf: course.configFileURL)
    }

    func makeCourse(with settings: [String: Any]) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let read: Data = try Data(contentsOf: course.configFileURL)
        var whole: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: read) as? [String: Any])
        for (key, value) in settings {
            whole[key] = value
        }
        let data: Data = try JSONSerialization.data(withJSONObject: whole, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        return course
    }

    /// Lets the window draw until `isTrue`, or fails after ten seconds.
    func wait(_ what: String, until isTrue: () throws -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if try isTrue() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: " + what)
    }

    func textField(holding text: String, in view: NSView?) -> NSTextField? {
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable, field.stringValue == text {
                return field
            }
            if let found = textField(holding: text, in: child) {
                return found
            }
        }
        return nil
    }

    func show(_ shown: Shown) -> NSWindow {
        let size: NSSize = NSSize(width: 900, height: 5000)
        let made: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .closable, .resizable],
            backing: .buffered, defer: false
        )
        made.isReleasedWhenClosed = false
        made.animationBehavior = .none
        made.contentView = NSHostingView(
            rootView: Page(shown: shown, session: session).disclosureGroupStyle(OpenDisclosureGroupStyle())
        )
        made.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        made.orderFrontRegardless()
        window = made
        return made
    }

    /// Types over what a real field holds, and leaves the keyboard in it.
    @discardableResult
    func type(
        _ text: String, over earlier: String, key: String, of course: Course, in window: NSWindow
    ) async throws -> NSTextView {
        try await wait("the field is drawn", until: { return textField(holding: earlier, in: window.contentView) != nil })
        let field: NSTextField = try XCTUnwrap(textField(holding: earlier, in: window.contentView))
        XCTAssertTrue(window.makeFirstResponder(field))
        let autosave: SettingsAutosave = session.autosave(for: course)
        try await wait("the field has the keyboard", until: { return autosave.keysBeingTyped == [key] })
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        let was: Any? = course.configuration.values[key]
        editor.selectAll(nil)
        editor.insertText(text, replacementRange: editor.selectedRange())
        try await wait("the form has it", until: {
            return !CourseConfiguration.sameValue(course.configuration.values[key], was)
        })
        XCTAssertEqual(try stepCount(), 0, "the premise: nothing is written while it is typed")
        return editor
    }

    func switchToAnotherApp() {
        AppDelegate().applicationDidResignActive(Notification(name: NSApplication.didResignActiveNotification))
    }

    // MARK: - The page going away

    /// Another course, the Planning tab, another working folder: the form
    /// leaves the window.
    func testThePageGoingAwayWritesWhatIsTyped() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let shown: Shown = Shown(course: course)
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: show(shown))
        shown.course = nil
        try await wait("the file has it", until: { return try onDisk(course).courseName == "Robots" })
        XCTAssertEqual(try stepCount(), 1)
    }

    // MARK: - Closing the window

    func testClosingTheWindowWritesWhatIsTyped() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let window: NSWindow = show(Shown(course: course))
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: window)
        window.close()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course).courseName, "Robots")
        XCTAssertEqual(try stepCount(), 1)
    }

    /// Another window's close is no end to this one's edit.
    func testAnotherWindowClosingEndsNothing() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: show(Shown(course: course)))
        let other: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 50, height: 50), styleMask: [.titled], backing: .buffered, defer: false
        )
        other.isReleasedWhenClosed = false
        other.close()
        XCTAssertEqual(session.autosave(for: course).keysBeingTyped, ["course_name"])
        XCTAssertEqual(try stepCount(), 0)
    }

    // MARK: - Another app

    /// The keyboard stays in the field, and what is typed after coming back
    /// is a step of its own.
    func testSwitchingAppWritesWhatIsTypedAndTheFieldGoesOn() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let window: NSWindow = show(Shown(course: course))
        let editor: NSTextView = try await type("Robots", over: "Robotics", key: "course_name", of: course, in: window)
        let autosave: SettingsAutosave = session.autosave(for: course)
        switchToAnotherApp()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course).courseName, "Robots")
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertTrue(window.firstResponder === editor, "the keyboard is still in the field")
        XCTAssertEqual(autosave.keysBeingTyped, ["course_name"])

        editor.insertText("!", replacementRange: NSRange(location: (editor.string as NSString).length, length: 0))
        try await wait("the form has it", until: { return course.configuration.courseName == "Robots!" })
        XCTAssertEqual(try stepCount(), 1, "a keystroke was written")
        window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try onDisk(course).courseName == "Robots!" })
        XCTAssertEqual(try stepCount(), 2)
    }

    /// The rule at the end of an edit is the one used: a web address that
    /// cannot be one goes back, and nothing is written; one that can is
    /// written for the section it was typed for.
    func testSwitchingAppPutsAnAddressRightForItsOwnSection() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "section_numbers": [1, 2],
            "custom_domains": ["sections": [
                "section1": ["netlify": "one.school.ca"], "section2": ["netlify": "two.school.ca"],
            ]],
        ])
        session.chosenSection = 2
        let window: NSWindow = show(Shown(course: course))
        let editor: NSTextView = try await type("two", over: "two.school.ca", key: "custom_domains", of: course, in: window)
        let autosave: SettingsAutosave = session.autosave(for: course)
        switchToAnotherApp()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(course.configuration.customDomain(forSection: 2, destinationType: "netlify"), "two.school.ca")
        XCTAssertEqual(try stepCount(), 0)

        XCTAssertEqual(editor.string, "two", "what is half typed stays in the field while the keyboard is there")
        editor.selectAll(nil)
        editor.insertText("new.school.ca", replacementRange: editor.selectedRange())
        try await wait("the form has it", until: {
            return course.configuration.customDomain(forSection: 2, destinationType: "netlify") == "new.school.ca"
        })
        switchToAnotherApp()
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course).customDomain(forSection: 2, destinationType: "netlify"), "new.school.ca")
        XCTAssertEqual(try onDisk(course).customDomain(forSection: 1, destinationType: "netlify"), "one.school.ca")
        XCTAssertEqual(try stepCount(), 1)
    }

    // MARK: - Quitting

    /// The quit's own decision and its own wait, as `AppDelegate` runs them:
    /// when the wait ends, the file has it. An emptied name is put right.
    func testQuittingWritesWhatIsTypedBeforeItReplies() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        try await type("", over: "Robotics", key: "course_name", of: course, in: show(Shown(course: course)))
        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "the quit does not wait for the write")
        await AppDelegate.waitForWorkUnderWay()
        XCTAssertEqual(try onDisk(course).courseName, "Intro to Comp Sci")
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertFalse(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans(), "nothing is left to wait for")
    }

    /// The last window closed and Plantoir quit at once: the page is gone,
    /// its write is not.
    func testQuittingWaitsForTheWriteOfAPageAlreadyClosed() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let window: NSWindow = show(Shown(course: course))
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: window)
        window.close()
        window.contentView = nil
        session = CourseSettingsSession()
        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans())
        await AppDelegate.waitForWorkUnderWay()
        XCTAssertEqual(try onDisk(course).courseName, "Robots")
    }

    /// The reply comes after the write ends, never before.
    func testTheQuitWaitsForAWriteHeldOpen() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let held: HeldWrite = HeldWrite()
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (_: SettingsAutosave.Change) in return await held.write() },
            couldNotBeWritten: { (_: any Error) in }
        )
        autosave.editBegan(field: UUID(), key: "course_name")
        course.configuration.courseName = "Robots"
        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans())
        await fulfillment(of: [held.hasBegun], timeout: 10)
        let quit: Task<Void, Never> = Task { @MainActor in
            await AppDelegate.waitForWorkUnderWay()
            held.events.append("replied")
        }
        // A turn of the main actor behind the quit's: one that did not wait
        // has replied by now.
        await Task { @MainActor in }.value
        XCTAssertEqual(held.events, [])
        held.letItEnd()
        await quit.value
        XCTAssertEqual(held.events, ["written", "replied"])
    }

    func testAQuitWithNothingTypedDoesNotWait() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let window: NSWindow = show(Shown(course: course))
        try await wait("the form is drawn", until: { return textField(holding: "Robotics", in: window.contentView) != nil })
        XCTAssertFalse(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans())
        XCTAssertEqual(try stepCount(), 0)
    }

    /// A write that fails does not hold the quit; the trail says it.
    func testAWriteThatFailsLetsTheQuitGoAhead() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: show(Shown(course: course)))
        try FileManager.default.removeItem(at: course.configFileURL)
        XCTAssertTrue(AppDelegate.quitWaitsAfterHaltingWhatOnlyPlans())
        await AppDelegate.waitForWorkUnderWay()
        var trail: String = ""
        let files: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: root.appendingPathComponent(".trail"), includingPropertiesForKeys: nil
        )) ?? []
        for file in files {
            trail += (try? String(contentsOf: file, encoding: .utf8)) ?? ""
        }
        XCTAssertTrue(trail.contains("could not save the settings for " + course.code))
    }

    // MARK: - The courses read again

    /// Another working folder with a course of the same code: what was typed
    /// is the earlier course's, and never reaches the other.
    func testAnotherWorkingFoldersCourseNeverTakesWhatWasTyped() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let shown: Shown = Shown(course: course)
        let window: NSWindow = show(shown)
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: window)
        let other: Course = try CourseSettingsGestureScript.makeCourse(in: root.appendingPathComponent("Other"))
        XCTAssertEqual(other.code, course.code, "the premise: the same page")
        let othersName: String = other.configuration.courseName
        shown.course = other
        try await wait("the earlier course has it", until: { return try onDisk(course).courseName == "Robots" })
        window.makeFirstResponder(nil)
        await session.autosave(for: other).untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(other).courseName, othersName)
    }

    /// Any reading of the courses gives the page a new `Course`: what was
    /// half typed is put into it, on screen and in the file, as one step.
    func testTheCoursesReadAgainKeepWhatIsTyped() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Robotics"])
        let shown: Shown = Shown(course: course)
        let window: NSWindow = show(shown)
        try await type("Robots", over: "Robotics", key: "course_name", of: course, in: window)
        let again: Course = try XCTUnwrap(WorkspaceModel.discoverCourses(in: course.directoryURL.deletingLastPathComponent()).first)
        XCTAssertFalse(again === course, "the premise: another object")
        shown.course = again
        try await wait("the form shows the new course", until: { return session.writesFor(again) })
        window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try onDisk(course).courseName == "Robots" })
        XCTAssertEqual(again.configuration.courseName, "Robots")
        try await wait("the field shows it", until: { return textField(holding: "Robots", in: window.contentView) != nil })
        await session.autosave(for: again).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1)
    }
}
