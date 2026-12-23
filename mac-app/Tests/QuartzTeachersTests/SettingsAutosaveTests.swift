import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #986 a: a finished change in Course Settings is in `course_config.json`
/// at once, as one Undo step, with no Save pressed; a half-typed value never
/// is (`contracts/shared-rules.json` → `savingSettings.whenAChangeIsWritten`).
///
/// The model half drives `SettingsAutosave` as the form does. The window
/// half draws the real form, and a real text field, off the screen.
@MainActor
final class SettingsAutosaveTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    /// What the page keeps, held here as the page holds it.
    var session: CourseSettingsSession = CourseSettingsSession()

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("autosave-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("autosave-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func stepCount() throws -> Int {
        return try journal().read().records.count
    }

    /// The settings each step changed, oldest step first.
    func settingsOfEachStep() throws -> [[String]] {
        let fold: UndoFold = try journal().read()
        var bySequence: [Int: [String]] = [:]
        for (_, record) in fold.records {
            var keys: [String] = []
            for op in record.step.ops {
                keys.append(op.keyPath?.first ?? "")
            }
            bySequence[record.step.seq] = keys
        }
        var ordered: [[String]] = []
        for sequence in bySequence.keys.sorted() {
            ordered.append(bySequence[sequence] ?? [])
        }
        return ordered
    }

    func onDisk(_ course: Course) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: course.configFileURL)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    /// The file as `course` has it now, with one setting given a value (or
    /// taken away), and the copy read from it again.
    func start(_ course: Course, with key: String, as value: Any?) throws {
        var whole: [String: Any] = try onDisk(course)
        whole[key] = value
        let data: Data = try JSONSerialization.data(withJSONObject: whole, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
    }

    func trailLines(containing text: String) -> Int {
        var count: Int = 0
        let files: [URL] = (try? FileManager.default.contentsOfDirectory(
            at: root.appendingPathComponent(".trail"), includingPropertiesForKeys: nil
        )) ?? []
        for file in files {
            let whole: String = (try? String(contentsOf: file, encoding: .utf8)) ?? ""
            count += whole.components(separatedBy: text).count - 1
        }
        return count
    }

    func rule() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appendingPathComponent("contracts/shared-rules.json")
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any])
    }

    /// Runs the main run loop until `isTrue`, or fails after ten seconds.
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

    /// An autosave whose writes are the real ones, except that the first
    /// `failures` of them fail.
    func autosave(for course: Course, failing failures: Int, told: @escaping @MainActor () -> Void) -> SettingsAutosave {
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var left: Int = failures
        return SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                if left > 0 {
                    left -= 1
                    return .failed(CocoaError(.fileWriteOutOfSpace))
                }
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in told() }
        )
    }

    // MARK: - The contract's cases

    /// Each kind of control reaches the file when the contract says, as one
    /// step, and Undo gives the setting back, absent when it was absent.
    func testEachKindOfControlIsWrittenWhenItsChangeIsFinished() async throws {
        let saving: [String: Any] = try XCTUnwrap(try rule()["savingSettings"] as? [String: Any])
        let when: [String: Any] = try XCTUnwrap(saving["whenAChangeIsWritten"] as? [String: Any])
        XCTAssertEqual(when["footerPauseSeconds"] as? Int, SettingsAutosave.footerPauseSeconds)
        let cases: [[String: Any]] = try XCTUnwrap(when["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 9)
        for (index, one) in cases.enumerated() {
            let name: String = try XCTUnwrap(one["control"] as? String)
            let key: String = try XCTUnwrap(one["key"] as? String)
            let course: Course = try CourseSettingsGestureScript.makeCourse(in: root.appendingPathComponent(String(index)))
            try start(course, with: key, as: one["before"])
            let page: CourseSettingsSession = CourseSettingsSession()
            let autosave: SettingsAutosave = page.autosave(for: course)
            let stepsBefore: Int = try stepCount()

            let field: UUID = UUID()
            let isTyped: Bool = one["writtenWhen"] as? String != "changed"
            if isTyped {
                autosave.editBegan(field: field, key: key)
            }
            course.configuration.values[key] = one["after"]
            autosave.valuesChanged()
            await autosave.untilEverythingIsWritten()

            if isTyped {
                XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["before"]), name + ": a keystroke was written")
                XCTAssertEqual(try stepCount(), stepsBefore, name)
                autosave.editEnded(field: field)
                await autosave.untilEverythingIsWritten()
            }
            XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["after"]), name + ": not in the file")
            XCTAssertEqual(try stepCount(), stepsBefore + 1, name)

            let courseRoot: URL = root.appendingPathComponent(String(index))
            guard case .undone = journal().undoNewest(resolveRoot: { _ in courseRoot }) else {
                XCTFail(name + ": not undone")
                continue
            }
            XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)[key], one["before"]), name + ": not put back")
        }
    }

    func testTheAlertsWordsAreTheContracts() throws {
        let words: [String: Any] = try XCTUnwrap(try rule()["courseSettingsWording"] as? [String: Any])
        let title: String = try XCTUnwrap(words["couldNotBeSavedTitle"] as? String)
        XCTAssertEqual(CourseSettingsWording.couldNotBeSavedTitle(course: "ICS3U"), title.replacingOccurrences(of: "{course}", with: "ICS3U"))
        XCTAssertEqual(CourseSettingsWording.couldNotBeSavedMessage, words["couldNotBeSavedMessage"] as? String)
    }

    // MARK: - Typing

    /// Another setting changed while a name is half typed is written; the
    /// name is not, and is still in the field. Leaving the field writes it.
    func testAHalfTypedNameWaitsWhileASwitchIsWritten() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Intro"
        autosave.valuesChanged()
        course.configuration.showReadingTime = !course.configuration.showReadingTime
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()

        XCTAssertEqual(try settingsOfEachStep(), [["show_reading_time"]])
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Introduction to Computer Science")
        XCTAssertEqual(course.configuration.courseName, "Intro", "what is typed stays in the field")

        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "Intro")
        XCTAssertEqual(try settingsOfEachStep(), [["show_reading_time"], ["course_name"]])
    }

    /// The footer box is written once its pause has passed, and not when
    /// more typing cut the pause short.
    func testTheFooterIsWrittenAfterAPause() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var isCutShort: Bool = true
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in return await form.writeAFinishedChange(change) },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") },
            pause: {
                if isCutShort {
                    throw CancellationError()
                }
            }
        )
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "footer_html")
        course.configuration.footerHTML = "<p>"
        autosave.valuesChanged()
        await autosave.editMayPause(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0)

        isCutShort = false
        course.configuration.footerHTML = "<p>CC</p>"
        autosave.valuesChanged()
        await autosave.editMayPause(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["footer_html"] as? String, "<p>CC</p>")
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertEqual(trailLines(containing: "<p>"), 0, "the trail holds what was typed")
        XCTAssertEqual(trailLines(containing: "changed: footer_html"), 1)
    }

    // MARK: - Order

    /// Two quick changes are two steps in order, and so is one setting
    /// changed twice; a change made during a write is written after it.
    func testQuickChangesAreStepsInOrder() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var writesUnderWay: Int = 0
        var wasEverDoubled: Bool = false
        var changeDuringTheFirst: (() -> Void)? = nil
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                writesUnderWay += 1
                wasEverDoubled = wasEverDoubled || writesUnderWay > 1
                changeDuringTheFirst?()
                changeDuringTheFirst = nil
                let outcome: SettingsAutosave.Outcome = await form.writeAFinishedChange(change)
                writesUnderWay -= 1
                return outcome
            },
            couldNotBeWritten: { (_: any Error) in XCTFail("not written") }
        )
        changeDuringTheFirst = {
            course.configuration.locale = "fr-CA"
            autosave.valuesChanged()
        }
        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        course.configuration.hiddenItems = []
        autosave.valuesChanged()
        await autosave.untilEverythingIsWritten()

        XCTAssertEqual(try settingsOfEachStep(), [["hidden"], ["hidden"], ["locale"]])
        XCTAssertFalse(wasEverDoubled)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], [])
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        XCTAssertFalse(course.configuration.hasUnsavedChanges)
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 3))
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 2))
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
    }

    /// A change made while the course is being restored waits for the
    /// restore to end, and is then written.
    func testAChangeWaitsForARestoreToEnd() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let autosave: SettingsAutosave = session.autosave(for: course)
        CourseActivity.beginRestore(folderPath: course.workingFolderPath, courseCode: course.code)
        course.configuration.hiddenItems = ["Media"]
        autosave.valuesChanged()
        for _ in 0..<20 {
            await Task.yield()
        }
        XCTAssertEqual(try stepCount(), 0)
        CourseActivity.endRestore(folderPath: course.workingFolderPath, courseCode: course.code)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try settingsOfEachStep(), [["hidden"]])
    }

    // MARK: - One action, one step

    /// Removing a folder takes it off its list, into `excluded_items` and
    /// out of the marks pool: one step, and Undo gives the file back byte
    /// for byte.
    func testRemovingAFolderIsOneStepAndUndoGivesTheFileBack() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        try start(course, with: "graded_folders", as: ["Tests"])
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        // A file already in the list's own spelling, so bytes can be compared.
        course.configuration.locale = "fr-CA"
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        let before: [String: Any] = try onDisk(course)
        let stepsBefore: Int = try stepCount()

        course.configuration.sharedFolders = ["Concepts", "Curriculum", "Tasks"]
        form.folderWasRemoved("Tests", scope: .shared)
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()

        XCTAssertEqual(try stepCount(), stepsBefore + 1)
        XCTAssertEqual(try settingsOfEachStep().last, ["excluded_items", "graded_folders", "shared_folders"])
        guard case .undone = journal().undoNewest(resolveRoot: { _ in self.root }) else {
            return XCTFail("not undone")
        }
        XCTAssertEqual(NSDictionary(dictionary: try onDisk(course)), NSDictionary(dictionary: before))
    }

    /// One switch, undone: the file is what it was, byte for byte.
    func testUndoOfASwitchGivesTheFileBackByteForByte() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let before: Data = try Data(contentsOf: course.configFileURL)
        course.configuration.includesCoverageNotes = !course.configuration.includesCoverageNotes
        course.configuration.showReadingTime = !course.configuration.showReadingTime
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertNotEqual(try Data(contentsOf: course.configFileURL), before)
        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
    }

    /// Nothing changed, or changed and changed back before it was written:
    /// no step, no trail line.
    func testNoChangeIsNoStepAndNoTrailLine() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let before: Data = try Data(contentsOf: course.configFileURL)
        let autosave: SettingsAutosave = session.autosave(for: course)
        let field: UUID = UUID()
        autosave.valuesChanged()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName += "s"
        autosave.valuesChanged()
        course.configuration.courseName = "Introduction to Computer Science"
        autosave.valuesChanged()
        autosave.fieldWasLeft(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), before)
        XCTAssertEqual(try stepCount(), 0)
        XCTAssertEqual(trailLines(containing: "saved the settings"), 0)
    }

    // MARK: - Failing

    /// Fails once: written by the second try, nothing said. Fails twice: said
    /// once, the change stays on screen, and the next change carries it.
    func testAFailureIsTriedOnceMoreAndThenSaid() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        var timesTold: Int = 0
        let once: SettingsAutosave = autosave(for: course, failing: 1, told: { timesTold += 1 })
        course.configuration.hiddenItems = ["Media"]
        once.valuesChanged()
        await once.untilEverythingIsWritten()
        XCTAssertEqual(timesTold, 0)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])

        let twice: SettingsAutosave = autosave(for: course, failing: 2, told: { timesTold += 1 })
        course.configuration.hiddenItems = []
        twice.valuesChanged()
        await twice.untilEverythingIsWritten()
        XCTAssertEqual(timesTold, 1)
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], ["Media"])
        XCTAssertEqual(course.configuration.hiddenItems, [], "the change stays on screen")

        course.configuration.locale = "fr-CA"
        twice.valuesChanged()
        await twice.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["hidden"] as? [String], [])
        XCTAssertEqual(try onDisk(course)["locale"] as? String, "fr-CA")
        XCTAssertEqual(timesTold, 1)
    }

    /// The page's own autosave raises the page's alert when the folder
    /// cannot be written in.
    func testAFileThatCannotBeWrittenRaisesTheAlert() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let folder: String = course.directoryURL.path
        try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: folder)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: folder)
        }
        course.configuration.hiddenItems = ["Media"]
        session.autosave(for: course).valuesChanged()
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertTrue(session.couldNotBeSaved)
        XCTAssertNil(session.saveProblem, "said once, by the alert")
        XCTAssertEqual(trailLines(containing: "tried twice"), 1)
    }

    // MARK: - In a window

    func shown<Page: View>(_ page: Page) -> NSWindow {
        let size: NSSize = NSSize(width: 900, height: 900)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(rootView: page)
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        return window
    }

    func textFields(in view: NSView?) -> [NSTextField] {
        var found: [NSTextField] = []
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                found.append(field)
            }
            found += textFields(in: child)
        }
        return found
    }

    /// The real form notices a control's change by itself, with no call in
    /// the control, and writes it.
    func testTheFormWritesAChangeByItself() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        course.configuration.hiddenItems = ["Media"]
        try await wait("the file has it", until: { return try onDisk(course)["hidden"] as? [String] == ["Media"] })
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertFalse(session.didJustSave, "nothing says Saved")
    }

    /// The real course name field: a keystroke is not written, leaving the
    /// field is.
    func testTypingInTheRealFieldIsWrittenWhenItIsLeft() async throws {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("the form is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        var nameField: NSTextField? = nil
        for field in textFields(in: window.contentView) {
            if field.stringValue == "Introduction to Computer Science" {
                nameField = field
            }
        }
        let field: NSTextField = try XCTUnwrap(nameField)
        XCTAssertTrue(window.makeFirstResponder(field))
        try await Task.sleep(for: .milliseconds(200))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("Intro", replacementRange: editor.selectedRange())
        try await wait("the model has it", until: { return course.configuration.courseName == "Intro" })
        try await Task.sleep(for: .milliseconds(300))
        await session.autosave(for: course).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 0, "a keystroke was written")

        window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try onDisk(course)["course_name"] as? String == "Intro" })
        XCTAssertEqual(try stepCount(), 1)
    }
}
