import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The box for a club's short label takes no 13th character (Round 43 ruling
/// 74; `contracts/shared-rules.json` → `clubShortLabel`). The window tests
/// type into the real Course Settings form and the real New Course window.
@MainActor
final class ClubShortLabelTests: XCTestCase {

    // MARK: - Stored properties

    private var rootURL: URL!
    private var previousStore: ProblemReportStore?

    // MARK: - Functions

    override func setUp() async throws {
        rootURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("club-short-label-\(UUID().uuidString)", isDirectory: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
    }

    override func tearDown() async throws {
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        try? FileManager.default.removeItem(at: rootURL)
    }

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

    private func editableField(under view: NSView, showing text: String) -> NSTextField? {
        if let field = view as? NSTextField, field.isEditable, field.stringValue == text {
            return field
        }
        for child in view.subviews {
            if let found = editableField(under: child, showing: text) {
                return found
            }
        }
        return nil
    }

    private func show(_ view: some View) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -6000, y: -6000, width: 800, height: 1600),
            styleMask: [.titled, .resizable], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSView = NSHostingView(rootView: view)
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        return window
    }

    private func editableFields(under view: NSView) -> [NSTextField] {
        var found: [NSTextField] = []
        if let field = view as? NSTextField, field.isEditable {
            found.append(field)
        }
        for child in view.subviews {
            found.append(contentsOf: editableFields(under: child))
        }
        return found
    }

    /// Types into the box that shows `text`, one character at a time and in
    /// its middle, then pastes, reading the box itself each time.
    private func checkTheBox(showing text: String, in window: NSWindow, line: UInt = #line) throws {
        var found: NSTextField? = nil
        XCTAssertTrue(runUntil {
            found = editableField(under: window.contentView!, showing: text)
            return found != nil
        }, "no box shows “\(text)”", line: line)
        let field: NSTextField = try XCTUnwrap(found, line: line)
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView, line: line)

        editor.selectAll(nil)
        for character in "Robotics Clubs" {
            editor.insertText(String(character), replacementRange: editor.selectedRange())
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTAssertTrue(runUntil(timeout: 2) { editor.string == "Robotics Clu" }, "typed: the box holds “\(editor.string)”", line: line)

        editor.setSelectedRange(NSRange(location: 3, length: 0))
        editor.insertText("X", replacementRange: editor.selectedRange())
        XCTAssertTrue(runUntil(timeout: 2) { editor.string == "Robotics Clu" }, "in the middle: the box holds “\(editor.string)”", line: line)
        XCTAssertEqual(editor.selectedRange(), NSRange(location: 3, length: 0), "the caret stays where the teacher put it", line: line)

        editor.selectAll(nil)
        editor.insertText("Debating and Chess", replacementRange: editor.selectedRange())
        XCTAssertTrue(runUntil(timeout: 2) { editor.string == "Debating and" }, "pasted: the box holds “\(editor.string)”", line: line)
    }

    // MARK: - Tests

    func testEveryCaseOfTheContract() throws {
        let rule: [String: Any] = try SharedRulesContractTests.section("clubShortLabel")
        XCTAssertEqual(rule["limit"] as? Int, ClubShortLabel.limit)
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 6)
        for one in cases {
            let name: String = try XCTUnwrap(one["name"] as? String)
            let held: String = ClubShortLabel.held(
                typed: try XCTUnwrap(one["typed"] as? String, name), insteadOf: try XCTUnwrap(one["had"] as? String, name)
            )
            XCTAssertEqual(held, one["holds"] as? String, name)
        }
    }

    /// A character made of several code points is taken whole or not at all.
    func testACharacterIsNeverCut() {
        let family: String = "\u{1F468}\u{200D}\u{1F469}\u{200D}\u{1F467}"
        XCTAssertEqual(ClubShortLabel.held(typed: "Families" + family, insteadOf: "Families"), "Families")
        XCTAssertEqual(ClubShortLabel.held(typed: "Family " + family, insteadOf: "Family "), "Family " + family)
    }

    /// Pasting over everything takes the first 12, though both texts end alike.
    func testWhatIsPastedOverEverythingIsTakenFromItsStart() {
        XCTAssertEqual(
            ClubShortLabel.held(typed: "Robotics Club", insteadOf: "Chess Club", afterTheCaret: ""), "Robotics Clu"
        )
        XCTAssertEqual(ClubShortLabel.held(typed: "Robotics and Codings", insteadOf: "Robotics and Coding"), "Robotics and Coding")
    }

    /// In a label from the file that is already too long, one letter may
    /// still be typed over another, and nothing is lost to typing that
    /// cannot fit.
    func testTypingOverALetterOfALongLabelLosesNothing() {
        XCTAssertEqual(
            ClubShortLabel.held(typed: "robotics and Coding", insteadOf: "Robotics and Coding", afterTheCaret: "obotics and Coding"),
            "robotics and Coding"
        )
        XCTAssertEqual(
            ClubShortLabel.held(typed: "Aerobotics and Coding", insteadOf: "Robotics and Coding", afterTheCaret: "obotics and Coding"),
            "Robotics and Coding"
        )
    }

    /// Edit > Undo in the box still takes back what was typed before the
    /// character that was not taken.
    func testUndoInTheBoxGetsPastWhatWasNotTaken() throws {
        let made: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        made.configuration.setCourseCode("CODING")
        made.configuration.customShortName = "Mine"
        let window: NSWindow = show(CourseDetailContent(
            course: made, session: CourseSettingsSession(), showsPlanning: false
        ) {
            Color.white
        })
        defer {
            window.close()
        }
        var found: NSTextField? = nil
        XCTAssertTrue(runUntil {
            found = editableField(under: window.contentView!, showing: "Mine")
            return found != nil
        })
        let field: NSTextField = try XCTUnwrap(found)
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        for character in "Robotics Clubs" {
            editor.insertText(String(character), replacementRange: editor.selectedRange())
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        XCTAssertEqual(editor.string, "Robotics Clu")
        let undo: UndoManager = try XCTUnwrap(editor.undoManager)
        var seen: [String] = []
        for _ in 1...6 where undo.canUndo {
            undo.undo()
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.05))
            seen.append(editor.string)
        }
        XCTAssertTrue(seen.contains("Mine"), "Undo never got back to what was there: \(seen)")
    }

    /// One more character in a full box is never in the box's Undo either:
    /// nothing Undo or Redo does shows a 13th.
    func testUndoInAFullBoxNeverBringsBackWhatWasNotTaken() throws {
        let made: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        made.configuration.setCourseCode("CODING")
        made.configuration.customShortName = "Robotics Clu"
        let window: NSWindow = show(CourseDetailContent(
            course: made, session: CourseSettingsSession(), showsPlanning: false
        ) {
            Color.white
        })
        defer {
            window.close()
        }
        var found: NSTextField? = nil
        XCTAssertTrue(runUntil {
            found = editableField(under: window.contentView!, showing: "Robotics Clu")
            return found != nil
        })
        let field: NSTextField = try XCTUnwrap(found)
        XCTAssertTrue(window.makeFirstResponder(field))
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.setSelectedRange(NSRange(location: 12, length: 0))
        editor.insertText("b", replacementRange: editor.selectedRange())
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
        XCTAssertEqual(editor.string, "Robotics Clu")
        let undo: UndoManager = try XCTUnwrap(editor.undoManager)
        if undo.canUndo {
            undo.undo()
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
        }
        XCTAssertEqual(editor.string, "Robotics Clu", "after Undo")
        if undo.canRedo {
            undo.redo()
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
        }
        XCTAssertEqual(editor.string, "Robotics Clu", "after Redo")
    }

    func testTheBoxInCourseSettings() throws {
        let made: Course = try CourseSettingsGestureScript.makeCourse(in: rootURL)
        made.configuration.setCourseCode("CODING")
        made.configuration.customShortName = "Mine"
        let session: CourseSettingsSession = CourseSettingsSession()
        let window: NSWindow = show(CourseDetailContent(course: made, session: session, showsPlanning: false) {
            Color.white
        })
        defer {
            window.close()
        }
        try checkTheBox(showing: "Mine", in: window)
        XCTAssertEqual(made.configuration.customShortName, "Debating and")
    }

    /// A course's settings holding only what a case of the contract gives.
    private func configuration(holding values: [String: Any]) -> CourseConfiguration {
        return CourseConfiguration(values: values, lastSavedData: Data())
    }

    /// Which courses have the box in Course Settings, and what it is called
    /// (rulings 233.6, 237.6 and 239.9, #1185): every case of the contract.
    func testWhichCoursesHaveTheBoxIsTheContracts() throws {
        let rule: [String: Any] = try SharedRulesContractTests.section("clubShortLabel")
        let shownWhen: [String: Any] = try XCTUnwrap(rule["shownWhen"] as? [String: Any])
        let names: [String: String] = try XCTUnwrap(shownWhen["names"] as? [String: String])
        let cases: [[String: Any]] = try XCTUnwrap(shownWhen["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 20)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let values: [String: Any] = try XCTUnwrap(testCase["config"] as? [String: Any])
            let made: CourseConfiguration = configuration(holding: values)
            let hasTheBox: Bool = try XCTUnwrap(testCase["expect"] as? Bool)
            XCTAssertEqual(made.hasAShortLabelBox, hasTheBox, name)
            if hasTheBox {
                let called: String = try XCTUnwrap(testCase["called"] as? String, name)
                XCTAssertEqual(ClubShortLabel.boxName(onAClub: made.isAClub), try XCTUnwrap(names[called]), name)
            }
        }
    }

    /// What the website shows beside the emoji (ruling 237.4, #1185), which
    /// the small preview in Course Settings says too: every case.
    func testWhatThePreviewShowsBesideTheEmojiIsTheContracts() throws {
        let rule: [String: Any] = try SharedRulesContractTests.section("clubShortLabel")
        let onTheWebsite: [String: Any] = try XCTUnwrap(rule["onTheWebsite"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(onTheWebsite["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 17)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let values: [String: Any] = try XCTUnwrap(testCase["config"] as? [String: Any])
            let look: SectionPreviewLook = SectionPreviewLook(
                configuration: configuration(holding: values), sectionNumber: 1
            )
            XCTAssertEqual(look.siteTitle, "📚 \(try XCTUnwrap(testCase["expect"] as? String)) S1", name)
        }
    }

    /// Course Settings draws the box for a club with a three-letter code, and
    /// for a course that has a label its website shows. Clearing the label does not take the
    /// box away while the form is open.
    func testCourseSettingsOffersTheShortLabelWhereTheWebsiteShowsIt() throws {
        for code in ["CHS", "AP1", "ESLAO"] {
            let isRecorded: Bool = code == "CHS"
            let made: Course = try CourseSettingsGestureScript.makeCourse(
                in: rootURL.appendingPathComponent(code, isDirectory: true)
            )
            made.configuration.setCourseCode(code)
            if isRecorded {
                made.configuration.values["class_page_scheme"] = "numbered"
            }
            made.configuration.courseName = "The club's name"
            made.configuration.customShortName = "Mine"
            let window: NSWindow = show(CourseDetailContent(
                course: made, session: CourseSettingsSession(), showsPlanning: false
            ) {
                Color.white
            })
            defer {
                window.close()
            }
            let content: NSView = try XCTUnwrap(window.contentView)
            var found: NSTextField? = nil
            XCTAssertTrue(runUntil {
                found = editableField(under: content, showing: "Mine")
                return found != nil
            }, "\(code): no box for the short label")
            let field: NSTextField = try XCTUnwrap(found)
            made.configuration.customShortName = ""
            XCTAssertTrue(runUntil { field.stringValue.isEmpty }, "\(code): the box was not cleared")
            made.configuration.courseName = "Another name"
            XCTAssertTrue(runUntil {
                return editableField(under: content, showing: "Another name") != nil
            }, "\(code): the form was not drawn again")
            XCTAssertNotNil(field.window, "\(code): clearing the label took the box away")
        }
    }

    /// The New Course window asks the same question of what is chosen there:
    /// "This is a club" is enough, whatever the code.
    func testTheNewCourseWindowOffersTheShortLabelWhileThisIsAClubIsOn() {
        XCTAssertTrue(NewCourseWizardView(courseCode: "CHS", isClubCourse: true).hasAShortLabelBox)
        XCTAssertFalse(NewCourseWizardView(courseCode: "CHS", isClubCourse: false).hasAShortLabelBox)
        XCTAssertFalse(NewCourseWizardView(courseCode: "CHS").hasAShortLabelBox)
        XCTAssertTrue(NewCourseWizardView(courseCode: "CODING", isClubCourse: false).hasAShortLabelBox, "as before")
        XCTAssertFalse(NewCourseWizardView(courseCode: "ICS3U").hasAShortLabelBox)
    }

    /// A club's code with a grade in it: made with the switch off, its
    /// website shows the code whatever is typed (ruling 239.9).
    func testTheNewCourseWindowOffersACodeWithAGradeInItTheShortLabelOnlyAsAClub() {
        XCTAssertTrue(NewCourseWizardView(courseCode: "ROBOT12", isClubCourse: true).hasAShortLabelBox)
        XCTAssertFalse(NewCourseWizardView(courseCode: "ROBOT12", isClubCourse: false).hasAShortLabelBox)
    }

    /// A course whose website never shows a label has no box for one (#1185),
    /// though a label is saved: British Columbia's have no digit in fourth
    /// place and were offered it, as was a club never recorded as one with a
    /// grade in its code (ruling 239.9).
    func testCourseSettingsOffersNoShortLabelWhereTheWebsiteNeverShowsOne() throws {
        for code in ["MTEL-12", "ICS3U", "ROBOT12"] {
            let made: Course = try CourseSettingsGestureScript.makeCourse(
                in: rootURL.appendingPathComponent(code, isDirectory: true)
            )
            made.configuration.setCourseCode(code)
            made.configuration.courseName = "The course's name"
            made.configuration.customShortName = "Mine"
            let window: NSWindow = show(CourseDetailContent(
                course: made, session: CourseSettingsSession(), showsPlanning: false
            ) {
                Color.white
            })
            defer {
                window.close()
            }
            let content: NSView = try XCTUnwrap(window.contentView)
            XCTAssertTrue(runUntil {
                return editableField(under: content, showing: "The course's name") != nil
            }, "\(code): the form never showed its first box")
            XCTAssertNil(editableField(under: content, showing: "Mine"), "\(code) is offered a club's short label")
        }
    }

    /// The third box down, once a club's code is typed: the code, the name,
    /// the short label.
    func testTheBoxInTheNewCourseWindow() throws {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = rootURL
        let window: NSWindow = show(NewCourseWizardView().environment(workspace))
        defer {
            window.contentView = nil
            window.close()
        }
        let content: NSView = try XCTUnwrap(window.contentView)
        let codeField: NSTextField = try XCTUnwrap(editableFields(under: content).first)
        XCTAssertTrue(window.makeFirstResponder(codeField))
        let codeEditor: NSTextView = try XCTUnwrap(codeField.currentEditor() as? NSTextView)
        codeEditor.insertText("CODING", replacementRange: codeEditor.selectedRange())
        XCTAssertTrue(runUntil {
            let boxes: [NSTextField] = editableFields(under: content)
            // The box under the name was the section numbers, "1", until then.
            return boxes.count > 2 && boxes[1].placeholderString == "CODING" && boxes[2].stringValue.isEmpty
        }, "the window never took the code")
        let label: NSTextField = editableFields(under: content)[2]
        XCTAssertTrue(window.makeFirstResponder(label))
        let editor: NSTextView = try XCTUnwrap(label.currentEditor() as? NSTextView)
        editor.insertText("Mine", replacementRange: editor.selectedRange())
        XCTAssertTrue(runUntil { label.stringValue == "Mine" })
        try checkTheBox(showing: "Mine", in: window)
    }
}
