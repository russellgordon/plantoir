import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// "Did you mean ICS2O, with the letter O?" in New Course (#1019, ruling
/// 127): `course-management.json` → `courseCode.didYouMean`, and the real
/// panel, drawn off the screen.
@MainActor
final class CourseCodeSlipTests: XCTestCase {

    // MARK: - Stored properties

    /// The panel's window and typing, as the reference panel's tests have them.
    let panel: ReferencePanelTypingTests = ReferencePanelTypingTests()

    // MARK: - Setting up

    override func setUp() async throws {
        try await panel.setUp()
    }

    override func tearDown() async throws {
        try await panel.tearDown()
    }

    // MARK: - Helpers

    static func rules() throws -> [String: Any] {
        let contract: [String: Any] = try UndoReferenceGroupsTests.contract("course-management.json")
        let courseCode: [String: Any] = try XCTUnwrap(contract["courseCode"] as? [String: Any])
        return try XCTUnwrap(courseCode["didYouMean"] as? [String: Any])
    }

    /// The titles of the offer's button as VoiceOver is given it: SwiftUI
    /// draws it with no `NSButton`.
    func offers(in window: NSWindow) -> [String] {
        var titles: [String] = []
        for element in AccessibilityTree(ofWindowTitled: window.title).elements where element.identifier == "useTheCodeMeantButton" {
            titles.append(contentsOf: element.names)
        }
        return titles
    }

    /// Types into the code box and hands back the window and the box.
    func panelWithTyped(_ text: String) throws -> (window: NSWindow, box: NSTextField) {
        let window: NSWindow = panel.shown(startsForReference: false)
        window.title = "course-code-slip-\(UUID().uuidString)"
        panel.wait("the panel is drawn", until: {
            return panel.textBoxes(in: window).count >= 2
        })
        let box: NSTextField = try XCTUnwrap(panel.textBoxes(in: window).first)
        XCTAssertTrue(window.makeFirstResponder(box))
        let editor: NSTextView = try XCTUnwrap(box.currentEditor() as? NSTextView)
        panel.type(text, into: editor, in: window)
        return (window, box)
    }

    // MARK: - The contract

    func testEveryCaseOfTheContract() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CourseCodeSlipTests.rules()["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 20)
        for testCase in cases {
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            let province: String = try XCTUnwrap(testCase["province"] as? String)
            let slip: CourseCodeSlip? = CourseCodeSlip.found(in: typed, province: province)
            let what: String = "typed “\(typed)”, \(province)"
            XCTAssertEqual(slip?.code, testCase["expectCode"] as? String, what)
            XCTAssertEqual(slip?.sentence, testCase["expectSentence"] as? String, what)
            XCTAssertEqual(slip?.buttonTitle, testCase["expectButton"] as? String, what)
        }
    }

    func testTheRulesListsAreTheContracts() throws {
        let rules: [String: Any] = try CourseCodeSlipTests.rules()
        var swaps: [[String]] = []
        for pair in CourseCodeSlip.swaps {
            swaps.append([String(pair[0]), String(pair[1])])
        }
        XCTAssertEqual(swaps, rules["swaps"] as? [[String]])
        XCTAssertEqual(CourseCodeSlip.formerCodes, rules["formerCodes"] as? [String])
    }

    func testTheCodeIsInBold() throws {
        let slip: CourseCodeSlip = CourseCodeSlip(code: "ICS2O", character: "O")
        let shown: AttributedString = slip.sentenceWithTheCodeInBold
        XCTAssertEqual(String(shown.characters), slip.sentence)
        let bold: Range<AttributedString.Index> = try XCTUnwrap(shown.range(of: "ICS2O"))
        XCTAssertEqual(shown[bold].inlinePresentationIntent, .stronglyEmphasized)
    }

    // MARK: - The panel

    func testUseThisCodePutsItInTheBoxAndTheOfferGoes() throws {
        let shown: (window: NSWindow, box: NSTextField) = try panelWithTyped("ics20")
        defer { shown.window.close() }
        panel.wait("the button is there", until: { return offers(in: shown.window) == ["Use ICS2O"] })
        XCTAssertEqual(shown.box.stringValue, "ics20", "nothing changes the code by itself")
        _ = AccessibilityTree.press(identifiedAs: "useTheCodeMeantButton", inWindowTitled: shown.window.title)
        panel.wait("the box holds the code meant", until: { return shown.box.stringValue == "ICS2O" })
        panel.wait("the offer is gone", until: { return offers(in: shown.window).isEmpty })
    }

    func testTypingOnTakesTheOfferAwayAndChangesNothing() throws {
        let shown: (window: NSWindow, box: NSTextField) = try panelWithTyped("MPMID")
        defer { shown.window.close() }
        panel.wait("the button is there", until: { return offers(in: shown.window) == ["Use MPM1D"] })
        let editor: NSTextView = try XCTUnwrap(shown.box.currentEditor() as? NSTextView)
        editor.insertText("X", replacementRange: editor.selectedRange())
        panel.wait("the offer is gone", until: { return offers(in: shown.window).isEmpty })
        XCTAssertEqual(editor.string, "MPMIDX")
    }
}
