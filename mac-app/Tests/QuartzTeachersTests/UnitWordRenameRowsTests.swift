import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The dialog that renames a course's word for a unit says its facts in rows
/// that follow what is typed, and in no paragraph (ruling 225.1; #1001). The
/// words and the cases are `shared-rules.json` →
/// `specialNames.renameUnitWord.rows`, which Windows runs too.
///
/// MUST FAIL with a paragraph back in the sheet, without the "Not changed"
/// row, with a "Links" row and no page to rename, and with rows that do not
/// follow the box.
@MainActor
final class UnitWordRenameRowsTests: XCTestCase {

    // MARK: - Helpers

    private func contractRows() throws -> [String: Any] {
        let section: [String: Any] = try SharedRulesContractTests.section("specialNames")
        let rename: [String: Any] = try XCTUnwrap(section["renameUnitWord"] as? [String: Any])
        return try XCTUnwrap(rename["rows"] as? [String: Any])
    }

    /// The sheet as it stands once the pages have been looked over. It is
    /// measured before the run loop turns, so the sheet's own look over the
    /// course's pages, which would replace what it is given, cannot have begun.
    private func height(
        word: String, pages: Int, sections: [Int], links: Int, interruptedTarget: String? = nil
    ) throws -> CGFloat {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        let sheet: UnitWordRenameSheet = UnitWordRenameSheet(
            course: made.course, onRenamed: { (_: String) in }, proposedWord: word,
            survey: UnitWordSurvey(pages: pages, sections: sections, links: links),
            interruptedTarget: interruptedTarget
        )
        let hostingView: NSHostingView = NSHostingView(rootView: sheet)
        hostingView.frame = NSRect(x: 0, y: 0, width: 460, height: 2000)
        hostingView.layoutSubtreeIfNeeded()
        return hostingView.fittingSize.height
    }

    /// What VoiceOver says for each row, top to bottom.
    private func spokenRows(in tree: AccessibilityTree) -> [String] {
        var spoken: [String] = []
        for row in tree.elements(identifiedAs: "unitWordRenameRow") {
            spoken.append(row.names.first ?? row.value)
        }
        return spoken
    }

    private func spoken(_ rows: [FactsQuestionRow]) -> [String] {
        var words: [String] = []
        for row in rows {
            words.append("\(row.label), \(row.value)")
        }
        return words
    }

    /// The hosted sheet's tree, read again until its rows are `expected` or
    /// a failure's bound has passed.
    private func tree(of host: TableHost, saying expected: [String]) -> AccessibilityTree {
        let end: Date = Date(timeIntervalSinceNow: 20)
        var read: AccessibilityTree = AccessibilityTree(ofWindowTitled: host.window.title)
        while spokenRows(in: read) != expected && Date() < end {
            host.pump(0.1)
            read = AccessibilityTree(ofWindowTitled: host.window.title)
        }
        return read
    }

    private func box(in host: TableHost) throws -> NSTextField {
        for view in StoppedChangeAlertTests.views(in: host.window) {
            if let field = view as? NSTextField, field.isEditable {
                return field
            }
        }
        return try XCTUnwrap(nil as NSTextField?, "no box in the Rename sheet")
    }

    // MARK: - Tests

    func testTheLabelsAndTheFixedValuesAreTheContracts() throws {
        let rows: [String: Any] = try contractRows()
        let labels: [String: String] = try XCTUnwrap(rows["labels"] as? [String: String])
        XCTAssertEqual(labels, [
            "classPages": UnitWordRenameWording.classPagesLabel,
            "newNames": UnitWordRenameWording.newNamesLabel,
            "newClassPages": UnitWordRenameWording.newClassPagesLabel,
            "links": UnitWordRenameWording.linksLabel,
            "notChanged": UnitWordRenameWording.notChangedLabel,
        ])
        let values: [String: String] = try XCTUnwrap(rows["values"] as? [String: String])
        XCTAssertEqual(values["pagesNone"], UnitWordRenameWording.none)
        XCTAssertEqual(values["linksNone"], UnitWordRenameWording.none)
        XCTAssertEqual(values["notChanged"], UnitWordRenameWording.notChanged)
        XCTAssertEqual(
            values["links"]?.replacingOccurrences(of: "{count}", with: "12"),
            UnitWordRenameWording.linksToChange(count: 12)
        )
    }

    func testTheRowsAreTheContractsInEveryCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try contractRows()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let survey: UnitWordSurvey = UnitWordSurvey(
                pages: try XCTUnwrap(testCase["pages"] as? Int, name),
                sections: try XCTUnwrap(testCase["sections"] as? [Int], name),
                links: try XCTUnwrap(testCase["links"] as? Int, name)
            )
            var expected: [FactsQuestionRow] = []
            for row in try XCTUnwrap(testCase["rows"] as? [[String: String]], name) {
                expected.append(FactsQuestionRow(
                    label: try XCTUnwrap(row["label"], name), value: try XCTUnwrap(row["value"], name)
                ))
            }
            let rows: [FactsQuestionRow] = UnitWordRenameWording.rows(
                for: survey, currentWord: try XCTUnwrap(testCase["word"] as? String, name),
                typed: try XCTUnwrap(testCase["typed"] as? String, name)
            )
            XCTAssertEqual(rows, expected, name)
        }
    }

    /// The real sheet over a real course: its rows, each read as label and
    /// value; the word typed goes into them and moves none of them; and there
    /// is nothing else to read but the title, the box's label and a refusal.
    func testTheSheetsRowsFollowTheBoxAndStayWhereTheyAre() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        let classes: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes")
        for title in ["Unit 1, Day 1", "Unit 1, Day 2"] {
            try Data("---\ntitle: \(title)\n---\n\nSee [[Unit 1, Day 1]].\n".utf8)
                .write(to: classes.appendingPathComponent(title + ".md"))
        }
        let survey: UnitWordSurvey = UnitWordRenamer.survey(facts: UnitWordRenamer.facts(for: made.course))
        XCTAssertGreaterThanOrEqual(survey.pages, 2)
        XCTAssertGreaterThanOrEqual(survey.links, 2)

        let host: TableHost = TableHost(
            UnitWordRenameSheet(course: made.course, onRenamed: { (_: String) in }), size: NSSize(width: 460, height: 560)
        )
        defer {
            host.close()
        }
        host.window.title = "unit-word-rows-\(UUID().uuidString)"
        host.pump()
        try AccessibilityInspector.skipUnlessTheWindowCanBeRead(host.window)

        let asOpened: [String] = spoken(UnitWordRenameWording.rows(for: survey, currentWord: "Unit", typed: "Unit"))
        let opened: AccessibilityTree = tree(of: host, saying: asOpened)
        XCTAssertEqual(spokenRows(in: opened), asOpened, opened.described())

        let box: NSTextField = try box(in: host)
        XCTAssertTrue(host.window.makeFirstResponder(box))
        let editor: NSTextView = try XCTUnwrap(box.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText("Module", replacementRange: editor.selectedRange())

        let asTyped: [String] = spoken(UnitWordRenameWording.rows(for: survey, currentWord: "Unit", typed: "Module"))
        XCTAssertNotEqual(asTyped, asOpened)
        let typed: AccessibilityTree = tree(of: host, saying: asTyped)
        XCTAssertEqual(spokenRows(in: typed), asTyped, typed.described())

        let rowsBefore: [AccessibilityTree.Element] = opened.elements(identifiedAs: "unitWordRenameRow")
        let rowsAfter: [AccessibilityTree.Element] = typed.elements(identifiedAs: "unitWordRenameRow")
        if rowsBefore.count == rowsAfter.count {
            for index in 0..<rowsBefore.count {
                XCTAssertEqual(
                    rowsBefore[index].frame.minY, rowsAfter[index].frame.minY, accuracy: 0.5,
                    "row \(index + 1) moved as the word was typed"
                )
            }
        }

        let otherWords: Set<String> = [
            UnitWordRenameWording.sheetTitle(for: "Unit"), UnitWordRenameWording.fieldLabel, host.window.title,
        ]
        for element in typed.elements(withRole: "AXStaticText") {
            let said: String = element.names.first ?? element.value
            XCTAssertTrue(
                asTyped.contains(said) || otherWords.contains(said) || otherWords.contains(element.value),
                "the sheet also says: \(said) \(element.value)"
            )
        }
    }

    /// Three rows, four, and the most the sheet can be asked to say: every
    /// row is given its room, and the sheet stays within the 620 points a
    /// 13-inch screen leaves it.
    func testTheSheetFitsWithThreeRowsAndWithTheMostItCanSay() throws {
        let three: CGFloat = try height(word: "Module", pages: 0, sections: [], links: 0)
        let four: CGFloat = try height(word: "Module", pages: 48, sections: [1, 2], links: 36)
        let most: CGFloat = try height(
            word: "Investigation of the World", pages: 1200, sections: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12],
            links: 4000, interruptedTarget: "Investigation of the World"
        )
        XCTAssertGreaterThan(three, 160, "the rows have collapsed")
        XCTAssertGreaterThan(four, three + 10, "the fourth row has no room")
        XCTAssertGreaterThan(most, four + 40, "a long value is cut off")
        XCTAssertLessThanOrEqual(most, 620)
        print("Rename sheet heights: three rows \(three), four \(four), the most \(most)")
    }
}
