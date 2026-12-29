import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// What VoiceOver is handed, read from the app's real views (#993, the
/// Mac HIG review's findings D16 to D20, D40, D41, and the first review's
/// findings): each view hosted in an off-screen window and read through the
/// accessibility API an assistive app uses (`AccessibilityTree`). A control
/// with no name, or one that says its name twice, fails here, where reading
/// the source could not tell (Add a Section's stepper read "Section number,
/// Section number" with every naming modifier in its place).
///
/// Apple's VoiceOver guidance: "Provide alternative labels for all key
/// interface elements"; its Accessibility guidance: "Convey information
/// with more than color alone."
@MainActor
final class AccessibilityTreeTests: XCTestCase {

    // MARK: - Functions

    /// Hosts `view` off screen in a window with a title no other window
    /// has, and reads its tree.
    func tree<Content: View>(of view: Content, size: NSSize = NSSize(width: 600, height: 520)) throws -> AccessibilityTree {
        let host: TableHost = TableHost(view, size: size)
        defer {
            host.close()
        }
        let title: String = "accessibility-tree-\(UUID().uuidString)"
        host.window.title = title
        host.pump(0.4)
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)
        let read: AccessibilityTree = AccessibilityTree(ofWindowTitled: title)
        XCTAssertTrue(read.foundTheWindow, "the hosted window is not in the accessibility tree")
        return read
    }

    /// Fails with every control in the tree that has no name or says one
    /// twice.
    func assertEveryControlIsNamedOnce(in tree: AccessibilityTree, file: StaticString = #filePath, line: UInt = #line) {
        let faults: [String] = tree.controlsNotNamedOnce()
        XCTAssertEqual(faults, [], "controls not named exactly once:\n\(faults.joined(separator: "\n"))", file: file, line: line)
    }

    /// The reader itself sees both faults: a stepper given its title as a
    /// label too (as Add a Section's was) is named twice, and a text field
    /// with only a placeholder has no name. Without this, a reader that
    /// found nothing would pass every test below.
    func testTheReaderCatchesADoubledAndAMissingName() throws {
        let faulty: some View = VStack {
            Stepper("Section number", onIncrement: {}, onDecrement: {})
                .labelsHidden()
                .accessibilityLabel(Text("Section number"))
                .accessibilityIdentifier("doubledStepper")
            TextField("Filter", text: .constant(""))
                .accessibilityIdentifier("unnamedField")
        }
        let read: AccessibilityTree = try tree(of: faulty)
        let faults: [String] = read.controlsNotNamedOnce()
        var sawTheDoubledStepper: Bool = false
        var sawTheUnnamedField: Bool = false
        for fault in faults {
            if fault.contains("doubledStepper") {
                sawTheDoubledStepper = true
            }
            if fault.contains("unnamedField") && fault.hasPrefix("no name") {
                sawTheUnnamedField = true
            }
        }
        XCTAssertTrue(sawTheDoubledStepper, "a stepper named twice was not caught:\n\(read.described())")
        XCTAssertTrue(sawTheUnnamedField, "a field with no name was not caught:\n\(read.described())")
    }

    /// The tab bar's group is named, by the title it is given: the window's
    /// (D16). Before #993 the radio group had no name at all.
    func testTheTabBarIsNamedByTheTitleItIsGiven() throws {
        let tabs: DetailTabs<Int> = DetailTabs(
            tabs: [(tab: 1, title: "Website"), (tab: 2, title: "Coverage")],
            selection: .constant(1), name: "EXC2O Section 1", identifier: "sectionTabs"
        )
        let read: AccessibilityTree = try tree(of: tabs)
        let bar: AccessibilityTree.Element = try XCTUnwrap(read.element(identifiedAs: "sectionTabs"))
        XCTAssertEqual(bar.role, "AXRadioGroup")
        XCTAssertEqual(bar.names, ["EXC2O Section 1"])
        assertEveryControlIsNamedOnce(in: read)
    }

    /// The emoji field takes its row's label (D40) and the palette button is
    /// named in words (D18), not "face.smiling".
    func testTheEmojiFieldAndButtonAreNamed() throws {
        let field: some View = Form {
            EmojiChoiceField(label: "Emoji", emoji: .constant("📚"))
        }
        let read: AccessibilityTree = try tree(of: field)
        XCTAssertEqual(read.element(identifiedAs: "emojiChoiceField")?.names, ["Emoji"])
        XCTAssertEqual(read.element(identifiedAs: "emojiPaletteButton")?.names, [AccessibilityNames.chooseEmoji])
        assertEveryControlIsNamedOnce(in: read)
    }

    /// Add a Section: the number field is named by the words printed beside
    /// it, and its stepper says that name once (D18, the first review).
    func testAddASectionNamesTheNumberOnce() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let read: AccessibilityTree = try tree(of: AddSectionSheet(course: made.course, onAdd: { (_: Int) in }))
        XCTAssertEqual(read.element(identifiedAs: "addSectionNumberField")?.names, [AccessibilityNames.sectionNumber])
        XCTAssertEqual(read.element(identifiedAs: "addSectionStepper")?.names, [AccessibilityNames.sectionNumber])
        assertEveryControlIsNamedOnce(in: read)
    }

    /// The Class Dates sheet's typing area (D41) and its "Where these came
    /// from" field (the first review) are named; the field's placeholder
    /// alone gave it no name.
    func testTheClassDatesSheetsFieldsAreNamed() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let read: AccessibilityTree = try tree(of: SectionScheduleSheet(course: made.course, sectionNumber: 1))
        XCTAssertEqual(read.element(identifiedAs: "sectionScheduleTypedField")?.names, [AccessibilityNames.classDates()])
        XCTAssertEqual(read.element(identifiedAs: "sectionScheduleSourceField")?.names, ["Where these came from"])
        assertEveryControlIsNamedOnce(in: read)
    }

    /// Class Dates opens with its title and no sentence that explains, on
    /// both steps, in a course and in a club; the line that says which
    /// command asked for the dates stays (ruling 225.4).
    func testClassDatesHasNoSentenceThatExplains() throws {
        for noun in [ClassNoun.class, ClassNoun.meeting] {
            let made: AssistFixture.Made = try AssistFixture.makeClub(noun: noun)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            let plan: RememberTimetablePlan = try SectionTimetableStore.planRememberTimetable(
                dates: ["2026-09-08", "2026-09-10"], source: "block H", forSection: 1, in: made.course
            )
            let steps: [RememberTimetablePlan?] = [nil, plan]
            for step in steps {
                for reason in ["", AssistWording.datesForTheNextPage(noun: noun)] {
                    let name: String = "\(noun), \(step == nil ? "first" : "second") step, reason [\(reason)]"
                    let read: AccessibilityTree = try tree(
                        of: SectionScheduleSheet(course: made.course, sectionNumber: 1, reason: reason, plan: step)
                    )
                    XCTAssertEqual(
                        read.element(identifiedAs: "sectionScheduleTitle")?.names,
                        ["When does \(made.course.displayCode) section 1 meet?"], name
                    )
                    let everything: String = read.described()
                    for sentence in ["Give Plantoir the", "kept inside the course folder", "backup, archive and restore"] {
                        XCTAssertFalse(everything.contains(sentence), "\(name): \(everything)")
                    }
                    var reasonsRead: [String] = []
                    for element in read.elements(identifiedAs: "sectionScheduleReason") {
                        reasonsRead.append(element.value)
                    }
                    XCTAssertEqual(reasonsRead, reason.isEmpty ? [] : [reason], name)
                }
            }
        }
    }

    /// With no line under it the title sits in the band every other sheet's
    /// title has, so nothing is left where the sentence was; with a reason
    /// the sheet is taller by that line's block and by nothing else.
    func testClassDatesLeavesNoGapWhereTheSentenceWas() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let plain: SectionScheduleSheet = SectionScheduleSheet(course: made.course, sectionNumber: 1)
        let asked: SectionScheduleSheet = SectionScheduleSheet(
            course: made.course, sectionNumber: 1, reason: AssistWording.datesForTheNextPage()
        )
        let title: String = "When does \(made.course.displayCode) section 1 meet?"
        let band: CGFloat = PageTablesSheetTests.fittingSize(of: SheetTitle(title).frame(width: 560)).height
        let titleAndReason: CGFloat = PageTablesSheetTests.fittingSize(
            of: SheetTitle(title, explanation: { asked.header }).frame(width: 560)
        ).height
        XCTAssertEqual(band, 52)
        XCTAssertEqual(
            PageTablesSheetTests.fittingSize(of: plain).height - band,
            PageTablesSheetTests.fittingSize(of: asked).height - titleAndReason,
            accuracy: 0.5
        )
    }

    /// The Class Dates sheet's second step is rows, each read out with its
    /// label, and none of an assistant's sentences (ruling 222.12). With
    /// nothing to change it is one sentence and no rows.
    func testTheClassDatesSheetsSecondStepIsRows() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let section: [String: Any] = try ScheduleRulesContractTests.section("rowsBeforeRemembering")
        for testCase in try XCTUnwrap(section["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let plan: RememberTimetablePlan = try ScheduleRulesContractTests.plan(in: testCase)
            let read: AccessibilityTree = try tree(
                of: SectionScheduleSheet(course: made.course, sectionNumber: 1, plan: plan)
            )
            var spoken: [String] = []
            for element in read.elements(identifiedAs: "sectionSchedulePlanRow") {
                spoken.append(element.value)
            }
            var expected: [String] = []
            for row in testCase["expectRows"] as? [[String: String]] ?? [] {
                expected.append("\(row["label"] ?? ""), \(row["value"] ?? "")")
            }
            XCTAssertEqual(spoken, expected, name)
            XCTAssertEqual(read.elements(identifiedAs: "sectionSchedulePlan").count, expected.isEmpty ? 1 : 0, name)
            let everything: String = read.described()
            for sentence in ["Remember \(plan.dates.count) class date", "Where they came from:", "This replaces the "] {
                XCTAssertFalse(everything.contains(sentence), "\(name): \(everything)")
            }
            for button in ["sectionScheduleBackButton", "sectionScheduleCancelButton"] {
                XCTAssertEqual(read.element(identifiedAs: button)?.enabled, "1", "\(name): \(button)")
            }
            // Greyed when it would do nothing.
            XCTAssertEqual(
                read.element(identifiedAs: "sectionScheduleRememberButton")?.enabled, expected.isEmpty ? "0" : "1", name
            )
        }
    }

    /// The third blank's switch in Course Settings says the course's own
    /// word (#1031, ruling 221.15): the switch itself, not only the sketch
    /// below it.
    func testThePrintingSwitchSaysTheCoursesOwnWord() throws {
        for (noun, word) in [("class", CourseSettingsWording.printingBlankClassNumber),
                             ("meeting", CourseSettingsWording.printingBlankClassNumberForAMeeting)] {
            let configuration: CourseConfiguration = CourseConfiguration(
                values: ["class_noun": noun], lastSavedData: Data()
            )
            let printing: some View = Form {
                PrintSettingsView(configuration: configuration, displayedCourseCode: "CODING")
            }
            let read: AccessibilityTree = try tree(of: printing)
            XCTAssertEqual(read.element(identifiedAs: "printBlank_class_number")?.names, [word], noun)
        }
    }

    /// Publish Pages: the table of pages (D41) and Find a Page, whose
    /// placeholder alone gave it no name, are named.
    func testThePagePickerSheetIsNamed() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = PageTablesSheetTests.pickerModel(course: made.course, classes: 3, pages: 2)
        let read: AccessibilityTree = try tree(of: SectionVerbSheet(model: model, pressDefault: {}, cancel: {}))
        XCTAssertEqual(read.element(identifiedAs: "sectionVerbSheetPickerTable")?.names, [AccessibilityNames.pagesTable])
        XCTAssertEqual(read.element(identifiedAs: "sectionVerbSheetSearch")?.names, [AssistWording.menuFindAPage])
        assertEveryControlIsNamedOnce(in: read)
    }

    /// The spinner a restored window shows while its folder opens is named
    /// (D18); a bare `ProgressView` gave VoiceOver nothing.
    func testTheRestoringFolderSpinnerIsNamed() throws {
        let read: AccessibilityTree = try tree(of: RestoringFolderPlaceholder())
        let spinner: AccessibilityTree.Element = try XCTUnwrap(read.element(identifiedAs: "restoringFolderPlaceholder"))
        XCTAssertEqual(spinner.role, "AXBusyIndicator")
        XCTAssertEqual(spinner.names, [AccessibilityNames.openingFolder])
    }

    /// Copy a Page's problem line (D19) has the red mark before its words
    /// (ruling 282.2), so it is told apart by more than its red, and VoiceOver
    /// is handed the words alone, not the symbol's name.
    func testCopyAPageProblemLineIsNotColourAlone() throws {
        let sheet: String = try AccessibilityNamesTests.source("Views/CopyPage/CopyPageSheet.swift")
        XCTAssertNotNil(
            sheet.range(of: "StatusColour.blocking.sentence(problem)"),
            "Copy a Page's problem line is not drawn as a line that failed"
        )

        let words: String = "A page called Unit 1 is already there."
        let read: AccessibilityTree = try tree(of: StatusColour.blocking.sentence(words).accessibilityIdentifier("copyPageProblem"))
        let line: AccessibilityTree.Element = try XCTUnwrap(read.element(identifiedAs: "copyPageProblem"))
        XCTAssertEqual(line.value, words, "VoiceOver is not handed the sentence's words alone")
        XCTAssertTrue(line.label.isEmpty || line.label == words, "the line carries a name besides its words: \(line.label)")

        // The mark is drawn: the sentence is wider than its words alone.
        let sentenceWidth: CGFloat = NSHostingView(rootView: StatusColour.blocking.sentence(words).fixedSize()).fittingSize.width
        let wordsWidth: CGFloat = NSHostingView(rootView: Text(words).fixedSize()).fittingSize.width
        XCTAssertGreaterThan(sentenceWidth, wordsWidth + 8, "no mark is drawn before the words")
    }

    /// VoiceOver is handed the words of a line that failed, and not the mark.
    func testTheMarkOfALineThatFailedIsNotRead() throws {
        let words: String = "The dates could not be read."
        let read: AccessibilityTree = try tree(of: FailedLine(words: words).accessibilityIdentifier("sectionScheduleFailure"))
        let line: AccessibilityTree.Element = try XCTUnwrap(read.element(identifiedAs: "sectionScheduleFailure"))
        XCTAssertTrue(line.value == words || line.label == words, "\(line.value) \(line.label)")
        XCTAssertFalse("\(line.value) \(line.label)".contains("xclamation"))
    }

    /// VoiceOver is handed the title and the sentence of a part that cannot
    /// be shown, and nothing else (#1229). It does not see whether the mark is
    /// hidden: this view's icon is not in the tree even with a name (measured
    /// 2026-12-28). `ProblemMarksTests` reads that from the source.
    func testAPartThatCannotBeShownIsReadByItsTitleAndSentence() throws {
        let title: String = PlanningWording.cannotShowTitle
        let words: String = MachineWord.filling(PlanningWording.cannotShowDescription)
        let read: AccessibilityTree = try tree(of: CannotBeShownView(title: title, description: words))
        var heard: [String] = []
        for element in read.elements {
            for said in [element.label, element.value] {
                if !said.isEmpty {
                    heard.append(said)
                }
            }
        }
        XCTAssertTrue(heard.contains(title), read.described())
        XCTAssertTrue(heard.contains(words), read.described())
        // The window this test makes to read the view in has a name of its own.
        for said in heard where !said.hasPrefix("accessibility-tree-") {
            XCTAssertTrue(said == title || said == words, "VoiceOver also hears \(said)")
        }
    }

    // MARK: - The sidebar (#997)

    /// The help tags in a sidebar `width` points wide (228, the sidebar's
    /// default) holding one course code's label.
    func helpTags(ofCourseCode code: String, width: CGFloat = 228) throws -> (helps: [String], described: String) {
        // A plain row, because inside the sidebar's folding course row the
        // label is merged into one heading and this reader does not find its
        // help tag there (measured 2026-11-20). The real row was proven by
        // the second review of #997: the folding row's heading carries the
        // help text for a truncated code, a real hover drew the tooltip, and
        // a code that fits has none.
        let row: some View = List {
            CourseCodeLabel(code: code)
        }
        .listStyle(.sidebar)
        let read: AccessibilityTree = try tree(of: row, size: NSSize(width: width, height: 200))
        var helps: [String] = []
        for element in read.elements {
            if !element.help.isEmpty {
                helps.append(element.help)
            }
        }
        return (helps, read.described())
    }

    /// A course code cut short in its row carries its whole code as a help
    /// tag (D44), so it can still be read: a 12-character code, the most a
    /// code may have, in a row 140 points wide, where it is cut short.
    func testATruncatedCourseCodeShowsItsWholeCodeOnHover() throws {
        let code: String = "WWWWWWWWWWWW"
        let read = try helpTags(ofCourseCode: code, width: 140)
        XCTAssertTrue(read.helps.contains(code), "no help tag carries the cut-short code \(code); help tags: \(read.helps)\n\(read.described)")
    }

    /// A code that fits is not repeated in a tag over itself (D44): the
    /// HIG's expansion tooltip is for clipped or truncated text.
    func testACourseCodeThatFitsHasNoHelpTag() throws {
        let made = try AssistFixture.makeRunner(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let code: String = made.course.displayCode
        let read = try helpTags(ofCourseCode: code)
        XCTAssertFalse(read.helps.contains(code), "the code \(code) fits, yet carries a help tag; help tags: \(read.helps)\n\(read.described)")
    }
}
