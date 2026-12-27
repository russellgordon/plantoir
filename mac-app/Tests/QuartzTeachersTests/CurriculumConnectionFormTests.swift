import XCTest
@testable import QuartzTeachers

/// The form a course's Curriculum connections take, and the shipped text
/// Plantoir writes in that form (GitHub issue #1070).
///
/// The cases are `contracts/shared-rules.json` →
/// `curriculumRules.connectionForms`, which setup runs too
/// (`scripts/test_folded_curriculum_connection.py` and
/// `scripts/test_new_course_connections_folded.py`). A folder added in Course
/// Settings is `course-management.json` → `foldersAddedLater.foldedCases`
/// (`CourseManagementContractTests`) and `FolderScaffoldTests`.
@MainActor
final class CurriculumConnectionFormTests: XCTestCase {

    // MARK: - Functions

    /// `curriculumRules.connectionForms`, read from the repository.
    private func connectionForms() throws -> [String: Any] {
        let url: URL = FolderIdentityTests.repositoryRoot().appendingPathComponent("contracts/shared-rules.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let rules: [String: Any] = try XCTUnwrap(all["curriculumRules"] as? [String: Any])
        return try XCTUnwrap(rules["connectionForms"] as? [String: Any])
    }

    /// The form a course's settings give, with `stored` under the setting's
    /// key, or with no key at all when `stored` is nil.
    private func form(stored: Any?) -> CurriculumConnectionForm {
        var values: [String: Any] = ["course_code": "ICS3U"]
        if let stored {
            values["curriculum_connections"] = stored
        }
        return CourseConfiguration(values: values, lastSavedData: Data()).curriculumConnections
    }

    /// The page with its connection folded and its markers gone, as a page
    /// Plantoir has written. A page with no markers is given them first: only
    /// a shipped page is ever folded this way, and it always has them.
    private func foldedAndWritten(_ page: String) -> String {
        var marked: String = page
        if !page.contains(FolderScaffold.curriculumBlockStart) {
            marked = FolderScaffold.curriculumBlockStart + "\n" + page
                + FolderScaffold.curriculumBlockEnd + "\n"
        }
        let folded: String = CurriculumConnectionForm.folded.applied(toShippedPage: marked)
        return FolderScaffold.removingCurriculumMarkers(from: folded, keepingContent: true)
    }

    // MARK: - The setting

    func testTheSettingIsReadAsTheContractSays() throws {
        let setting: [String: Any] = try XCTUnwrap(try connectionForms()["setting"] as? [String: Any])
        XCTAssertEqual(setting["key"] as? String, "curriculum_connections")

        var knownValues: [String] = []
        for known in CurriculumConnectionForm.allCases {
            knownValues.append(known.rawValue)
        }
        let contractValues: [String] = try XCTUnwrap(setting["values"] as? [String])
        XCTAssertEqual(knownValues, contractValues)
        for value in contractValues {
            XCTAssertEqual(form(stored: value).rawValue, value)
        }

        let absentMeans: String = try XCTUnwrap(setting["absentMeans"] as? String)
        XCTAssertEqual(form(stored: nil).rawValue, absentMeans)
        XCTAssertEqual(form(stored: "a word from a newer Plantoir").rawValue, absentMeans)
        XCTAssertEqual(form(stored: true).rawValue, absentMeans)
        XCTAssertEqual(form(stored: NSNull()).rawValue, absentMeans)
    }

    // MARK: - The two texts

    /// Every page of `mapCases`, and the two texts themselves: the page
    /// written listed in full is the contract's listed text, and the same
    /// page folded is the contract's box, to the byte.
    func testEveryMapCaseIsWrittenInBothForms() throws {
        let forms: [String: Any] = try connectionForms()
        var cases: [[String: Any]] = try XCTUnwrap(forms["mapCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6, "mapCases has shrunk")
        cases.append([
            "name": "the two texts of the rule",
            "listedInFull": try XCTUnwrap(forms["listedInFull"] as? String),
            "foldedIntoABox": try XCTUnwrap(forms["foldedIntoABox"] as? String),
        ])
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let listed: String = try XCTUnwrap(testCase["listedInFull"] as? String)
            let folded: String = try XCTUnwrap(testCase["foldedIntoABox"] as? String)

            XCTAssertEqual(CurriculumConnectionForm.listed.applied(toShippedPage: listed), listed, name)
            XCTAssertEqual(
                foldedAndWritten(listed),
                FolderScaffold.removingCurriculumMarkers(from: folded, keepingContent: true),
                name
            )
        }
    }

    // MARK: - A shipped page

    /// Every `turnCases` row, which setup's `fold_curriculum_connections`
    /// runs too, and folding twice gives the same page as folding once.
    func testEveryTurnCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try connectionForms()["turnCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7, "turnCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let text: String = try XCTUnwrap(testCase["text"] as? String)
            let expected: String = try XCTUnwrap(testCase["folded"] as? String)

            let folded: String = CurriculumConnectionForm.folded.applied(toShippedPage: text)
            XCTAssertEqual(folded, expected, name)
            XCTAssertEqual(CurriculumConnectionForm.folded.applied(toShippedPage: folded), expected, name)
            XCTAssertEqual(CurriculumConnectionForm.listed.applied(toShippedPage: text), text, name)
        }
    }

    /// Every `installCases` row, which setup's `strip_curriculum_blocks` runs
    /// too: an empty line takes a marker's place where the marker was all
    /// that kept a box apart from the words beside it.
    func testEveryInstallCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try connectionForms()["installCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5, "installCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let text: String = try XCTUnwrap(testCase["text"] as? String)
            XCTAssertEqual(
                FolderScaffold.removingCurriculumMarkers(from: text, keepingContent: true),
                testCase["withCurriculum"] as? String, name
            )
            XCTAssertEqual(
                FolderScaffold.removingCurriculumMarkers(from: text, keepingContent: false),
                testCase["withoutCurriculum"] as? String, name
            )
        }
    }

    // MARK: - A teacher's own page

    /// The text as its bytes: `String`'s own `==` calls two spellings of one
    /// letter the same, and these cases are held to the byte.
    private func bytes(_ text: String) -> [UInt8] {
        return Array(text.utf8)
    }

    private func assertSame(_ text: String, _ expected: String, _ name: String, line: UInt = #line) {
        XCTAssertEqual(bytes(text), bytes(expected), "\(name): \(text.debugDescription)", line: line)
    }

    private func rewrite() throws -> [String: Any] {
        return try XCTUnwrap(try connectionForms()["rewrite"] as? [String: Any])
    }

    /// Both ways, and each twice over.
    private func assertTurnsBothWays(listed: String, folded: String, _ name: String) {
        assertSame(CurriculumConnectionForm.folded.rewriting(listed), folded, name + ", folded")
        assertSame(CurriculumConnectionForm.folded.rewriting(folded), folded, name + ", folded twice")
        assertSame(CurriculumConnectionForm.listed.rewriting(folded), listed, name + ", listed in full")
        assertSame(CurriculumConnectionForm.listed.rewriting(listed), listed, name + ", listed twice")
    }

    /// Every heading of `printablePages.curriculumConnection.headings`, and
    /// every title of a box in `callouts`: the handout's own test of the
    /// words, asked of the app's.
    func testTheWordsOfAHeadingAreJudgedAsTheHandoutJudgesThem() throws {
        let printed: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["printablePages", "curriculumConnection"])
        XCTAssertEqual(CurriculumConnectionForm.headingWords, printed["headingWords"] as? [String])
        let cases: [[String: Any]] = try XCTUnwrap(printed["headings"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8, "headings has shrunk")
        for testCase in cases {
            let heading: String = try XCTUnwrap(testCase["heading"] as? String)
            XCTAssertEqual(
                CurriculumConnectionForm.namesAConnection(heading), testCase["curriculum"] as? Bool, heading
            )
        }
        let boxes: [[String: Any]] = try XCTUnwrap(printed["callouts"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(boxes.count, 5, "callouts has shrunk")
        for testCase in boxes {
            let title: String = try XCTUnwrap(testCase["title"] as? String)
            XCTAssertEqual(CurriculumConnectionForm.namesAConnection(title), testCase["curriculum"] as? Bool, title)
        }
    }

    /// Every `rewrite.cases` row: a page of a teacher's own, in both forms.
    func testEveryRewriteCaseTurnsBothWaysToTheByte() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rewrite()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 58, "rewrite.cases has shrunk")
        for testCase in cases {
            assertTurnsBothWays(
                listed: try XCTUnwrap(testCase["listed"] as? String),
                folded: try XCTUnwrap(testCase["folded"] as? String),
                try XCTUnwrap(testCase["name"] as? String)
            )
        }
    }

    /// A byte-order mark is kept both ways. `JSONSerialization` drops one at
    /// the start of a string, so the contract's own case reaches
    /// `testEveryRewriteCase…` without it, and it is put on here.
    func testAByteOrderMarkIsKeptBothWays() {
        assertTurnsBothWays(
            listed: "\u{FEFF}Words.\n\n## Curriculum connection\n\n![[A1.1]]\n",
            folded: "\u{FEFF}Words.\n\n> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n",
            "a byte-order mark"
        )
    }

    /// Every `rewrite.oneWayCases` row, and the same again changes nothing.
    func testEveryOneWayRewriteCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try rewrite()["oneWayCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15, "rewrite.oneWayCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let chosen: String = try XCTUnwrap(testCase["chosen"] as? String)
            let form: CurriculumConnectionForm = try XCTUnwrap(CurriculumConnectionForm(rawValue: chosen))
            let after: String = try XCTUnwrap(testCase["after"] as? String)
            assertSame(form.rewriting(try XCTUnwrap(testCase["text"] as? String)), after, name)
            assertSame(form.rewriting(after), after, name + ", twice")
        }
    }

    /// Where the end is marked and where it is not (`rewrite.theMark`), as
    /// the rule written out in Python gives each: code is something the
    /// website shows; words straight under a box are the teacher's own, marked
    /// with no empty line above them too, and folded again they stand under a
    /// line of one space, outside the box; an end marker with nothing under it
    /// is the teacher's own; and one that is there already ends the teacher's
    /// words too. Windows pins the same four.
    func testTheEndIsMarkedOnlyWhereTheRuleSays() {
        let box: String = "> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n"
        let heading: String = "## Curriculum connection\n\n![[A1.1]]\n"
        let end: String = "%%curriculum-end%%\n"
        let code: String = "\n```\nprint(1)\n```\n"
        let listed: CurriculumConnectionForm = .listed
        let folded: CurriculumConnectionForm = .folded
        assertTurnsBothWays(listed: heading + end + code, folded: box + code, "code under a box")
        assertSame(listed.rewriting(box + "Words.\n"), heading + end + "Words.\n", "words straight under a box")
        assertTurnsBothWays(
            listed: heading + end + "Words.\n", folded: box + " \nWords.\n", "words straight under the end mark"
        )
        assertSame(folded.rewriting(heading + end), box + end, "an end marker with nothing under it")
        assertSame(
            listed.rewriting(box + "\nWords.\n" + end), heading + "\nWords.\n" + end, "words with an end marker under them"
        )
    }

    /// The assistant's own end marker closes its start marker, so folding
    /// leaves it, with the teacher's words under it or not.
    func testTheAssistantsOwnEndMarkerStaysOnFolding() {
        assertTurnsBothWays(
            listed: "%%curriculum-start%%\n## Curriculum connection\n\n![[A1.1]]\n%%curriculum-end%%\n\nBring a sample.\n",
            folded: "%%curriculum-start%%\n> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n%%curriculum-end%%\n\nBring a sample.\n",
            "words under the assistant's end marker"
        )
    }

    /// `mapCases` are pages in both forms too, but for the one shown as code,
    /// which the rewrite leaves alone.
    func testEveryMapCaseTurnsBothWaysButTheOneShownAsCode() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try connectionForms()["mapCases"] as? [[String: Any]])
        var shownAsCode: Int = 0
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let listed: String = try XCTUnwrap(testCase["listedInFull"] as? String)
            let folded: String = try XCTUnwrap(testCase["foldedIntoABox"] as? String)
            if listed.hasPrefix("```") {
                shownAsCode += 1
                assertSame(CurriculumConnectionForm.folded.rewriting(listed), listed, name)
                assertSame(CurriculumConnectionForm.listed.rewriting(folded), folded, name)
                continue
            }
            assertTurnsBothWays(listed: listed, folded: folded, name)
        }
        XCTAssertEqual(shownAsCode, 1)
    }
}
