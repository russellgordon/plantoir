import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #1144: what typing in the code box does to "This is a club" and "Keep
/// this course for reference", in the real New Course panel, drawn off the
/// screen. Runs `shared-rules.json` → `wizard.clubToggle.typingCases`.
@MainActor
final class ReferencePanelTypingTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = FileManager.default.temporaryDirectory

    // MARK: - Setting up

    override func setUp() async throws {
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("reference-panel-typing-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: root.appendingPathComponent("courses"), withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// Runs the main run loop until `isTrue`, or fails after ten seconds.
    func wait(_ what: String, until isTrue: () -> Bool) {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if isTrue() {
                return
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTFail("never happened: " + what)
    }

    func shown(startsForReference: Bool) -> NSWindow {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let size: NSSize = NSSize(width: 800, height: 1600)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(
            rootView: NewCourseWizardView(startsForReference: startsForReference).environment(workspace)
        )
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        return window
    }

    /// The panel's switches and the boxes a teacher can type in, down the
    /// window: the first box is the course code's, the second its name's.
    func controls(in window: NSWindow) -> [NSControl] {
        var found: [NSControl] = []
        gather(in: window.contentView, into: &found)
        found.sort { first, second in
            return first.convert(first.bounds, to: nil).midY > second.convert(second.bounds, to: nil).midY
        }
        return found
    }

    func gather(in view: NSView?, into found: inout [NSControl]) {
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                found.append(field)
            } else if let control = child as? NSSwitch {
                found.append(control)
            }
            gather(in: child, into: &found)
        }
    }

    func textBoxes(in window: NSWindow) -> [NSTextField] {
        var boxes: [NSTextField] = []
        for control in controls(in: window) {
            if let field = control as? NSTextField {
                boxes.append(field)
            }
        }
        return boxes
    }

    /// "Keep this course for reference": the switch between the code box and
    /// the name box. Nil when it is not on the panel.
    func isKeptForReference(in window: NSWindow) -> Bool? {
        var boxesPassed: Int = 0
        for control in controls(in: window) {
            if control is NSTextField {
                boxesPassed += 1
            } else if let box = control as? NSSwitch, boxesPassed == 1 {
                return box.state == .on
            }
        }
        return nil
    }

    /// "This is a club": the first switch below the name box.
    func isAClub(in window: NSWindow) -> Bool? {
        var boxesPassed: Int = 0
        for control in controls(in: window) {
            if control is NSTextField {
                boxesPassed += 1
            } else if let box = control as? NSSwitch, boxesPassed >= 2 {
                return box.state == .on
            }
        }
        return nil
    }

    /// Replaces what the code box holds with `text`, one key at a time.
    func type(_ text: String, into editor: NSTextView) {
        editor.selectAll(nil)
        for character in text {
            editor.insertText(String(character), replacementRange: editor.selectedRange())
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
    }

    static func typingCases() throws -> [[String: Any]] {
        let rules: [String: Any] = try UndoReferenceGroupsTests.contract("shared-rules.json")
        let wizard: [String: Any] = try XCTUnwrap(rules["wizard"] as? [String: Any])
        let club: [String: Any] = try XCTUnwrap(wizard["clubToggle"] as? [String: Any])
        let typing: [String: Any] = try XCTUnwrap(club["typingCases"] as? [String: Any])
        return try XCTUnwrap(typing["cases"] as? [[String: Any]])
    }

    // MARK: - The contract's cases

    /// The reference box is drawn only for a code with ready-made pages: it
    /// is read where it is drawn, and its absence is checked where not.
    func testTypingACodeLeavesTheTwoBoxesAsTheContractSays() throws {
        let cases: [[String: Any]] = try ReferencePanelTypingTests.typingCases()
        XCTAssertEqual(cases.count, 5, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let opened: String = try XCTUnwrap(testCase["opened"] as? String)
            let typed: [String] = try XCTUnwrap(testCase["typed"] as? [String])
            let label: String = "\(opened), \(typed)"
            let window: NSWindow = shown(startsForReference: opened == "newReferenceCourse")
            defer {
                window.orderOut(nil)
                window.contentView = nil
                window.close()
            }
            wait("\(label): the boxes are drawn", until: { return textBoxes(in: window).count >= 2 })
            XCTAssertTrue(window.makeFirstResponder(textBoxes(in: window).first))
            let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
            for text in typed {
                type(text, into: editor)
                XCTAssertEqual(editor.string, text, label)
                // The empty name box shows the name of the code the panel
                // has read, so this is the panel having taken the typing in.
                let shownName: String = CourseConfiguration.courseNameWhenEmpty(courseCode: CourseCodeRule.normalized(text))
                wait("\(label): the panel has read \(text)", until: {
                    return textBoxes(in: window)[1].placeholderString == shownName
                })
            }
            let lastTyped: String = try XCTUnwrap(typed.last)
            let hasReadyMadePages: Bool = ExampleContentCatalog.hasContent(forCode: lastTyped)
            let expectClub: Bool = try XCTUnwrap(testCase["expectClub"] as? Bool)
            let expectForReference: Bool = try XCTUnwrap(testCase["expectForReference"] as? Bool)

            XCTAssertEqual(isAClub(in: window), expectClub, "\(label): This is a club")
            if hasReadyMadePages {
                XCTAssertEqual(isKeptForReference(in: window), expectForReference, "\(label): Keep this course for reference")
            } else {
                XCTAssertNil(isKeptForReference(in: window), "\(label): no pages to keep, so the box is not offered")
            }
        }
    }
}
