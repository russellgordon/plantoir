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

    /// The panel in a window off screen; with `listsAreOpen`, "Folders and
    /// files" is open from the start.
    func shown(startsForReference: Bool, listsAreOpen: Bool = false) -> NSWindow {
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let size: NSSize = NSSize(width: 800, height: 1600)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        let panel = NewCourseWizardView(startsForReference: startsForReference).environment(workspace)
        if listsAreOpen {
            window.contentView = NSHostingView(rootView: panel.disclosureGroupStyle(OpenDisclosureGroupStyle()))
        } else {
            window.contentView = NSHostingView(rootView: panel)
        }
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
    func referenceBox(in window: NSWindow) -> NSSwitch? {
        var boxesPassed: Int = 0
        for control in controls(in: window) {
            if control is NSTextField {
                boxesPassed += 1
            } else if let box = control as? NSSwitch, boxesPassed == 1 {
                return box
            }
        }
        return nil
    }

    /// "This is a club": the first switch below the name box.
    func clubBox(in window: NSWindow) -> NSSwitch? {
        var boxesPassed: Int = 0
        for control in controls(in: window) {
            if control is NSTextField {
                boxesPassed += 1
            } else if let box = control as? NSSwitch, boxesPassed >= 2 {
                return box
            }
        }
        return nil
    }

    func isKeptForReference(in window: NSWindow) -> Bool? {
        guard let box = referenceBox(in: window) else {
            return nil
        }
        return box.state == .on
    }

    func isAClub(in window: NSWindow) -> Bool? {
        guard let box = clubBox(in: window) else {
            return nil
        }
        return box.state == .on
    }

    /// Replaces what the code box holds with `text`, one key at a time, each
    /// once the panel has read the one before: the empty name box shows the
    /// name of the code the panel has read.
    func type(_ text: String, into editor: NSTextView, in window: NSWindow) {
        editor.selectAll(nil)
        for character in text {
            editor.insertText(String(character), replacementRange: editor.selectedRange())
            let soFar: String = editor.string
            let shownName: String = CourseConfiguration.courseNameWhenEmpty(courseCode: CourseCodeRule.normalized(soFar))
            wait("the panel has read \(soFar)", until: {
                return textBoxes(in: window)[1].placeholderString == shownName
            })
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
    func testTypingInTheReferencePanelLeavesTheTwoBoxesAlone() throws {
        try checkTheTypingCases(openedFrom: "newReferenceCourse", count: 3)
    }

    /// In New Course the club box follows the code. MUST FAIL, some runs in
    /// a hundred, with the tick a copy kept by `.onChange(of: courseCode)`,
    /// which SwiftUI can drop (#1146).
    func testTypingInNewCourseMovesTheClubBox() throws {
        try checkTheTypingCases(openedFrom: "newCourse", count: 2)
    }

    func checkTheTypingCases(openedFrom panel: String, count: Int) throws {
        let cases: [[String: Any]] = try ReferencePanelTypingTests.typingCases()
        XCTAssertEqual(cases.count, 5, "a case was added or lost; the README census counts them")
        var checked: Int = 0
        for testCase in cases {
            let opened: String = try XCTUnwrap(testCase["opened"] as? String)
            if opened != panel {
                continue
            }
            checked += 1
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
                type(text, into: editor, in: window)
                XCTAssertEqual(editor.string, text, label)
            }
            let lastTyped: String = try XCTUnwrap(typed.last)
            let hasReadyMadePages: Bool = ExampleContentCatalog.hasContent(forCode: lastTyped)
            let expectClub: Bool = try XCTUnwrap(testCase["expectClub"] as? Bool)
            let expectForReference: Bool = try XCTUnwrap(testCase["expectForReference"] as? Bool)

            wait("\(label): This is a club is \(expectClub)", until: { return isAClub(in: window) == expectClub })
            if hasReadyMadePages {
                wait("\(label): the reference box is offered", until: { return referenceBox(in: window) != nil })
                XCTAssertEqual(isKeptForReference(in: window), expectForReference, "\(label): Keep this course for reference")
            } else {
                XCTAssertNil(isKeptForReference(in: window), "\(label): no pages to keep, so the box is not offered")
            }
        }
        XCTAssertEqual(checked, count, "cases for \(panel)")
    }

    // MARK: - What is below the code

    /// #1176: `wizard.belowTheCode.cases`, in the real panel, read at the
    /// name box and at "This is a club", the first two parts below the code.
    /// MUST FAIL with `.disabled(!hasChosenCourse)` taken off Basics' group.
    func testWhatIsBelowTheCodeIsGreyedUntilACodeIsTyped() throws {
        let rules: [String: Any] = try UndoReferenceGroupsTests.contract("shared-rules.json")
        let wizard: [String: Any] = try XCTUnwrap(rules["wizard"] as? [String: Any])
        let belowTheCode: [String: Any] = try XCTUnwrap(wizard["belowTheCode"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(belowTheCode["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 6, "a case was added or lost; the README census counts them")
        for testCase in cases {
            let typed: [String] = try XCTUnwrap(testCase["typed"] as? [String])
            let expectGreyed: Bool = try XCTUnwrap(testCase["expectGreyed"] as? Bool)
            let window: NSWindow = shown(startsForReference: false)
            defer {
                window.orderOut(nil)
                window.contentView = nil
                window.close()
            }
            wait("\(typed): the boxes are drawn", until: { return textBoxes(in: window).count >= 2 })
            XCTAssertTrue(window.makeFirstResponder(textBoxes(in: window).first))
            let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
            for text in typed {
                if text.isEmpty {
                    editor.selectAll(nil)
                    editor.insertText("", replacementRange: editor.selectedRange())
                } else {
                    type(text, into: editor, in: window)
                }
            }
            wait("\(typed): below the code is greyed: \(expectGreyed)", until: {
                let boxes: [NSTextField] = textBoxes(in: window)
                guard boxes.count >= 2, let club = clubBox(in: window) else {
                    return false
                }
                return boxes[1].isEnabled == !expectGreyed && club.isEnabled == !expectGreyed
            })
            XCTAssertEqual(textBoxes(in: window).first?.isEnabled, true, "\(typed): the code box is never greyed")
        }
    }

    // MARK: - The teacher's own tick

    /// A teacher who ticks "This is a club" clears the reference box, in
    /// either panel: a club is never kept for reference. The reference box
    /// is off the panel while the club box is ticked, so it is read once the
    /// club box is unticked again.
    func testATeachersOwnClubTickStillClearsTheReferenceBox() throws {
        for startsForReference in [true, false] {
            let label: String = startsForReference ? "New Reference Course" : "New Course"
            let window: NSWindow = shown(startsForReference: startsForReference)
            defer {
                window.orderOut(nil)
                window.contentView = nil
                window.close()
            }
            wait("\(label): the boxes are drawn", until: { return textBoxes(in: window).count >= 2 })
            XCTAssertTrue(window.makeFirstResponder(textBoxes(in: window).first))
            type("SCH3U", into: try XCTUnwrap(window.firstResponder as? NSTextView), in: window)
            wait("\(label): the reference box is offered", until: { return referenceBox(in: window) != nil })
            if !startsForReference {
                try XCTUnwrap(referenceBox(in: window)).performClick(nil)
            }
            wait("\(label): kept for reference", until: { return isKeptForReference(in: window) == true })

            try XCTUnwrap(clubBox(in: window)).performClick(nil)
            wait("\(label): a club, and the reference box is gone", until: {
                return isAClub(in: window) == true && referenceBox(in: window) == nil
            })
            try XCTUnwrap(clubBox(in: window)).performClick(nil)
            wait("\(label): not a club, and the reference box is back", until: {
                return isAClub(in: window) == false && referenceBox(in: window) != nil
            })

            XCTAssertEqual(isKeptForReference(in: window), false, label)
        }
    }

    /// Unticked by the teacher for CODING, the club box stays off whatever is
    /// typed next, CODING again included; ticked by the teacher for a
    /// course's code, it stays on. MUST FAIL with the box following the code
    /// after the teacher has touched it.
    func testATeachersOwnClubChoiceSurvivesMoreTyping() throws {
        let choices: [(first: String, isAClubBefore: Bool, thenTyped: [String])] = [
            (first: "CODING", isAClubBefore: true, thenTyped: ["ROBOTS", "AMU3M", "CODING"]),
            (first: "AMU3M", isAClubBefore: false, thenTyped: ["CODING", "SCH3U", "AMU3M"]),
        ]
        for choice in choices {
            let window: NSWindow = shown(startsForReference: false)
            defer {
                window.orderOut(nil)
                window.contentView = nil
                window.close()
            }
            wait("\(choice.first): the boxes are drawn", until: { return textBoxes(in: window).count >= 2 })
            XCTAssertTrue(window.makeFirstResponder(textBoxes(in: window).first))
            let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
            type(choice.first, into: editor, in: window)
            wait("\(choice.first): the box follows the code", until: { return isAClub(in: window) == choice.isAClubBefore })

            try XCTUnwrap(clubBox(in: window)).performClick(nil)
            wait("\(choice.first): the teacher's press is taken", until: { return isAClub(in: window) == !choice.isAClubBefore })

            for text in choice.thenTyped {
                type(text, into: editor, in: window)
                XCTAssertEqual(editor.string, text)
                XCTAssertEqual(isAClub(in: window), !choice.isAClubBefore, "\(choice.first), pressed, then \(text)")
            }
        }
    }

    /// The same rule asked directly, `ClubCodeRule.isTicked`.
    func testTheTickIsTheTeachersOwnElseTheCodes() {
        for cameForReference in [true, false] {
            for code in ["", "chem", "CODING", "SCH3U"] {
                XCTAssertTrue(ClubCodeRule.isTicked(code: code, teachersChoice: true, cameForReference: cameForReference), code)
                XCTAssertFalse(ClubCodeRule.isTicked(code: code, teachersChoice: false, cameForReference: cameForReference), code)
            }
        }
        XCTAssertTrue(ClubCodeRule.isTicked(code: "CODING", teachersChoice: nil, cameForReference: false))
        XCTAssertFalse(ClubCodeRule.isTicked(code: "SCH3U", teachersChoice: nil, cameForReference: false))
        XCTAssertFalse(ClubCodeRule.isTicked(code: "CODING", teachersChoice: nil, cameForReference: true))
    }

    // MARK: - The folders

    /// How many folders the panel's "Shared folders" list shows: the first
    /// table down the panel. Nil while no table is drawn.
    func sharedFoldersShown(in window: NSWindow) -> Int? {
        var tables: [NSTableView] = []
        gatherTables(in: window.contentView, into: &tables)
        var topmost: NSTableView? = nil
        var top: CGFloat = -CGFloat.greatestFiniteMagnitude
        for table in tables {
            let tableTop: CGFloat = table.convert(table.bounds, to: nil).maxY
            if tableTop > top {
                top = tableTop
                topmost = table
            }
        }
        return topmost?.numberOfRows
    }

    func gatherTables(in view: NSView?, into found: inout [NSTableView]) {
        for child in view?.subviews ?? [] {
            if let table = child as? NSTableView {
                found.append(table)
            }
            gatherTables(in: child, into: &found)
        }
    }

    /// The panel's own scroll view: the tallest in the window.
    func panelScroller(in view: NSView?) -> NSScrollView? {
        var tallest: NSScrollView? = view as? NSScrollView
        for child in view?.subviews ?? [] {
            if let found = panelScroller(in: child), found.frame.height > (tallest?.frame.height ?? 0) {
                tallest = found
            }
        }
        return tallest
    }

    /// Scrolls the panel a little further down: a form draws a row only as
    /// it comes near.
    func scrollDown(in window: NSWindow) {
        guard let scroller = panelScroller(in: window.contentView), let page = scroller.documentView else {
            return
        }
        let clip: NSClipView = scroller.contentView
        let lowest: CGFloat = max(0, page.frame.height - clip.bounds.height)
        var place: NSPoint = clip.bounds.origin
        if page.isFlipped {
            place.y = min(lowest, place.y + 100)
        } else {
            place.y = max(0, place.y - 100)
        }
        clip.scroll(to: place)
        scroller.reflectScrolledClipView(clip)
    }

    /// The folder list follows the code as it is typed: the general folders,
    /// music's, and each after the other. Neither code has ready-made pages.
    /// The names are drawn text, so the rows are counted, and the counts are
    /// checked to differ. MUST FAIL with nothing offering the subject's
    /// folders when the code changes.
    func testTheSubjectsFoldersFollowTyping() throws {
        let general: Int = try XCTUnwrap(SkeletonCatalog.family(forCode: "ABC1D")).sharedFolders.count
        let music: Int = try XCTUnwrap(SkeletonCatalog.family(forCode: "AMU3M")).sharedFolders.count
        XCTAssertNotEqual(general, music)
        XCTAssertNotEqual(general, WizardDefaults.sharedFolders.count)
        XCTAssertNotEqual(music, WizardDefaults.sharedFolders.count)
        let cases: [(typed: [String], folders: Int)] = [
            (typed: ["ABC1D"], folders: general),
            (typed: ["ABC1D", "AMU3M"], folders: music),
            (typed: ["AMU3M", "ABC1D"], folders: general),
        ]
        for testCase in cases {
            let window: NSWindow = shown(startsForReference: false, listsAreOpen: true)
            defer {
                window.orderOut(nil)
                window.contentView = nil
                window.close()
            }
            wait("\(testCase.typed): the boxes are drawn", until: { return textBoxes(in: window).count >= 2 })
            XCTAssertTrue(window.makeFirstResponder(textBoxes(in: window).first))
            let editor: NSTextView = try XCTUnwrap(window.firstResponder as? NSTextView)
            for text in testCase.typed {
                type(text, into: editor, in: window)
            }
            wait("\(testCase.typed): \(testCase.folders) folders are shown", until: {
                let folders: Int? = sharedFoldersShown(in: window)
                if folders == nil {
                    scrollDown(in: window)
                }
                return folders == testCase.folders
            })
        }
    }

    // MARK: - No notification to miss

    /// Nothing in the wizard's files hangs on SwiftUI noticing that the code
    /// or the club tick changed: it can miss one (#1146), which the tests
    /// above would catch only some of the time. MUST FAIL with an
    /// `.onChange(of: courseCode)` or `.onChange(of: isClubCourse)` put back.
    func testNothingInTheWizardWaitsToBeToldTheCodeChanged() throws {
        let watched: NSRegularExpression = try NSRegularExpression(
            pattern: "(onChange\\(\\s*of:|onReceive\\(|task\\(\\s*id:)\\s*(self\\.)?"
                + "(courseCode|typedCode|normalizedCourseCode|hasAShortLabelBox|isClubCourse|teachersClubChoice)\\b"
        )
        let folder: URL = TextFieldStyleScanTests.viewsURL().appendingPathComponent("Wizard")
        var filesRead: [String] = []
        for file in UserFacingLabelWordsTests.swiftFiles(under: folder) {
            var code: String = ""
            for line in try String(contentsOf: file, encoding: .utf8).components(separatedBy: "\n") {
                if !line.trimmingCharacters(in: .whitespaces).hasPrefix("//") {
                    code += line + "\n"
                }
            }
            let everything: NSRange = NSRange(location: 0, length: (code as NSString).length)
            XCTAssertNil(watched.firstMatch(in: code, range: everything), file.lastPathComponent)
            filesRead.append(file.lastPathComponent)
        }
        XCTAssertTrue(filesRead.contains("NewCourseWizardView.swift"))
        XCTAssertTrue(filesRead.contains("CourseCodePickerView.swift"))
        let broken: String = ".onChange(of: courseCode) {"
        XCTAssertNotNil(watched.firstMatch(in: broken, range: NSRange(location: 0, length: (broken as NSString).length)))
    }
}
