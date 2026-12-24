import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The three places #1147 asks about, where a stored copy followed a value
/// through `onChange`, which SwiftUI can drop.
@MainActor
final class OneStoredValueTests: XCTestCase {

    // MARK: - Types

    @Observable
    final class Choice {
        var emoji: String = "📚"
    }

    struct Page: View {

        // MARK: - Stored properties

        @Bindable var choice: Choice

        // MARK: - Body

        var body: some View {
            EmojiChoiceField(label: "Header emoji", emoji: $choice.emoji)
                .frame(width: 400, height: 60)
        }
    }

    // MARK: - Functions

    /// The real field, typed into: one emoji afterwards, the one that is
    /// saved, and an entry that is no emoji is gone from the box at once.
    func testTheEmojiBoxShowsTheEmojiThatIsSaved() async throws {
        let choice: Choice = Choice()
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 60), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: Page(choice: choice))
        window.layoutIfNeeded()
        defer { window.close() }
        let field: NSTextField = try XCTUnwrap(theField(in: window.contentView))
        XCTAssertEqual(field.stringValue, "📚", "from its first drawing")

        // Two changes in one turn, as a reload and an Undo can make.
        choice.emoji = "🔬"
        choice.emoji = "🚀"
        await expect(field, shows: "🚀", saved: choice)

        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        type("🧪", at: editor)
        await expect(field, shows: "🧪", saved: choice)
        type("a", at: editor)
        await expect(field, shows: "🧪", saved: choice)
        type("b", at: editor)
        await expect(field, shows: "🧪", saved: choice)
        editor.selectAll(nil)
        editor.insertText("", replacementRange: editor.selectedRange())
        await expect(field, shows: "", saved: choice, as: "🧪")
        // A choice made elsewhere while the box is empty shows at once.
        choice.emoji = "📐"
        await expect(field, shows: "📐", saved: choice)
    }

    /// Keys that come quickly: an emoji, then a letter before the box has been
    /// drawn, or while it is being drawn. The box never keeps the letter. MUST
    /// FAIL when the box is put back to one emoji by an `onChange`, which
    /// SwiftUI drops when one drawing changes it several times.
    func testFastTypingLeavesOnlyTheSavedEmojiInTheBox() async throws {
        let choice: Choice = Choice()
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 60), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: Page(choice: choice))
        window.layoutIfNeeded()
        defer { window.close() }
        let field: NSTextField = try XCTUnwrap(theField(in: window.contentView))
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        var leftWrong: [String] = []
        for round in 0..<60 {
            let next: String = round % 2 == 0 ? "🧪" : "🚀"
            type(next, at: editor)
            if round % 3 == 1 {
                await Task.yield()
            }
            if round % 3 == 2 {
                turnTheRunLoopOnce()
            }
            type("a", at: editor)
            for _ in 0..<5 {
                await Task.yield()
                turnTheRunLoopOnce()
            }
            if field.stringValue != next || choice.emoji != next {
                leftWrong.append("round \(round): the box shows \(field.stringValue), \(choice.emoji) is saved")
            }
        }
        XCTAssertEqual(leftWrong, [])
    }

    /// Undo and Redo in the box: what it shows is what is saved.
    func testUndoInTheEmojiBoxLeavesTheSavedEmojiInIt() async throws {
        let choice: Choice = Choice()
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 60), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: Page(choice: choice))
        window.layoutIfNeeded()
        defer { window.close() }
        let field: NSTextField = try XCTUnwrap(theField(in: window.contentView))
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        type("🧪", at: editor)
        type("a", at: editor)
        let undoManager: UndoManager = try XCTUnwrap(editor.undoManager)
        for step in ["undo", "undo", "redo"] {
            if step == "undo" && undoManager.canUndo {
                undoManager.undo()
            }
            if step == "redo" && undoManager.canRedo {
                undoManager.redo()
            }
            if !field.stringValue.isEmpty {
                XCTAssertEqual(field.stringValue, choice.emoji, step)
            }
        }
    }

    /// What the smiley button does before the palette opens: the box has the
    /// keyboard and is empty, the saved emoji stays, and leaving the box
    /// without choosing shows it again.
    func testTheBoxWaitsEmptyForThePaletteAndShowsTheSavedEmojiWhenLeft() async throws {
        let choice: Choice = Choice()
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 60), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: Page(choice: choice))
        window.layoutIfNeeded()
        defer { window.close() }
        let field: NSTextField = try XCTUnwrap(theField(in: window.contentView))
        let entry: EmojiEntry = try XCTUnwrap(field.delegate as? EmojiEntry)
        entry.waitForANewEmoji()
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView, "the box has the keyboard")
        XCTAssertEqual(field.stringValue, "")
        XCTAssertEqual(choice.emoji, "📚")
        type("🔬", at: editor)
        XCTAssertEqual(field.stringValue, "🔬")
        XCTAssertEqual(choice.emoji, "🔬")
        entry.waitForANewEmoji()
        XCTAssertEqual(field.stringValue, "")
        XCTAssertTrue(window.makeFirstResponder(nil))
        XCTAssertEqual(field.stringValue, "🔬")
        XCTAssertEqual(choice.emoji, "🔬")
    }

    /// Copy a Page keeps one record of the chosen course, and no box of the
    /// two is moved by `onChange`.
    func testTheCopyPageFoldersAreTheChosenCoursesOwn() throws {
        let tests: SectionProblemsTests = SectionProblemsTests()
        let sheet: String = try tests.readSource("QuartzTeachers/Views/CopyPage/CopyPageSheet.swift")
        XCTAssertFalse(sheet.contains("@State var destinationCode"))
        XCTAssertFalse(sheet.contains(".onChange(of: destinationCode)"))
        XCTAssertTrue(sheet.contains("return destinationFacts?.code ?? \"\""))
        XCTAssertTrue(sheet.contains("return destinationFacts?.sharedFolderNames ?? []"))
    }

    /// A switch turned just before the window closes, the page goes away or
    /// the app quits is written, with no look from the form in between. MUST
    /// FAIL with only a typed setting finished on the way out.
    func testALastChangeIsWrittenThoughTheFormNeverLooked() async throws {
        UndoJournalLocation.folderOverride = scratchFolder()
        defer { UndoJournalLocation.folderOverride = nil }
        for (index, way) in ["the window closes or the app quits", "the page goes away"].enumerated() {
            let course: Course = try CourseSettingsGestureScript.makeCourse(in: scratchFolder())
            let session: CourseSettingsSession = CourseSettingsSession()
            let autosave: SettingsAutosave = session.autosave(for: course)
            course.configuration.values["footer_html"] = "Last \(index)"
            if index == 0 {
                autosave.finishWhatIsBeingTyped()
            } else {
                session.thePageIsGoingAway()
            }
            await autosave.untilEverythingIsWritten()
            let data: Data = try Data(contentsOf: course.configFileURL)
            let onDisk: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
            XCTAssertEqual(onDisk["footer_html"] as? String, "Last \(index)", way)
        }
    }

    /// A setting changed, then put back while that change is still being
    /// written, just before the window closes or the page goes away: the file
    /// ends as the screen does. MUST FAIL when the way out only asks whether
    /// the settings differ from the file, which still holds what they were
    /// put back to.
    func testASettingPutBackWhileItIsBeingWrittenIsPutBackInTheFile() async throws {
        UndoJournalLocation.folderOverride = scratchFolder()
        defer { UndoJournalLocation.folderOverride = nil }
        for (index, way) in ["the window closes or the app quits", "the page goes away"].enumerated() {
            let course: Course = try CourseSettingsGestureScript.makeCourse(in: scratchFolder())
            let session: CourseSettingsSession = CourseSettingsSession()
            let autosave: SettingsAutosave = session.autosave(for: course)
            let before: String? = course.configuration.values["footer_html"] as? String
            course.configuration.values["footer_html"] = "Changed"
            autosave.valuesChanged()
            course.configuration.values["footer_html"] = before
            if index == 0 {
                autosave.finishWhatIsBeingTyped()
            } else {
                session.thePageIsGoingAway()
            }
            await autosave.untilEverythingIsWritten()
            let data: Data = try Data(contentsOf: course.configFileURL)
            let onDisk: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
            XCTAssertEqual(onDisk["footer_html"] as? String, before, way)
            XCTAssertEqual(course.configuration.values["footer_html"] as? String, before, way)
        }
    }

    private func scratchFolder() -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("one-stored-value-\(UUID().uuidString)", isDirectory: true)
        TemporaryFolders.removeWhenThisTestEnds(folder)
        return folder
    }

    private func type(_ text: String, at editor: NSTextView) {
        let end: Int = (editor.string as NSString).length
        editor.insertText(text, replacementRange: NSRange(location: end, length: 0))
    }

    private func expect(_ field: NSTextField, shows text: String, saved choice: Choice, as saved: String? = nil) async {
        let latest: Date = Date().addingTimeInterval(3)
        while field.stringValue != text && Date() < latest {
            await Task.yield()
            turnTheRunLoopOnce()
        }
        XCTAssertEqual(field.stringValue, text)
        XCTAssertEqual(choice.emoji, saved ?? text)
    }

    private func turnTheRunLoopOnce() {
        _ = RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.01))
    }

    private func theField(in view: NSView?) -> NSTextField? {
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                return field
            }
            if let found = theField(in: child) {
                return found
            }
        }
        return nil
    }
}
