import XCTest
@testable import QuartzTeachers

/// A section's record of its problems, its Problems tab, its marker and its
/// alert (GitHub #717).
///
/// The rules are `contracts/shared-rules.json` → `sectionProblems`, walked
/// here as data: `rowState.cases` (a shared page fixed in another section,
/// and every way that must NOT clear it), `sectionMarker.cases` and
/// `alert.cases`; the wording and the retyped lists pinned to it key by
/// key; the store's key, ticks, tab and answers; and the view's half by a
/// source scan. The record itself is written by the shared Python
/// (`scripts/test_section_problems.py` runs its `rowCases`).
///
/// Serial with the other classes that reset process-wide statics: the scheme
/// runs test classes one at a time.
@MainActor
final class SectionProblemsTests: XCTestCase {

    // MARK: - Stored properties

    var answers: URL = FileManager.default.temporaryDirectory

    // MARK: - Set up

    override func setUp() async throws {
        SectionProblems.shared.reset()
        answers = try makeFolder("answers")
        SectionProblems.shared.acknowledgementFolder = answers
    }

    override func tearDown() async throws {
        SectionProblems.shared.reset()
        SectionProblems.shared.acknowledgementFolder = ProblemsAcknowledgements.folder()
    }

    // MARK: - The contract's cases

    /// `sectionProblems.rowState.cases`: a shared page's problem is "fixed in
    /// the source" only when another section's LATER build shows the page
    /// with no problem of that kind on it — never for a link, a reason about
    /// the machine, a page that section does not show, an older build, or a
    /// site-said kind before that section's site has said.
    func testRowStateCases() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["rowState"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let row: SectionProblemRow = SectionProblemRow(
                id: "here", kind: try XCTUnwrap(testCase["kind"] as? String),
                page: try XCTUnwrap(testCase["page"] as? String),
                reason: (testCase["reason"] as? String) ?? ""
            )
            let here: SectionProblemsRecord = record(builtAt: try XCTUnwrap(testCase["builtAt"] as? String), rows: [row])
            var others: [SectionProblemsRecord] = []
            for other in try XCTUnwrap(testCase["others"] as? [[String: Any]]) {
                var otherRows: [SectionProblemRow] = []
                for otherRow in (other["rows"] as? [[String: Any]]) ?? [] {
                    otherRows.append(SectionProblemRow(
                        id: "there", kind: try XCTUnwrap(otherRow["kind"] as? String),
                        page: try XCTUnwrap(otherRow["page"] as? String)
                    ))
                }
                others.append(record(
                    builtAt: try XCTUnwrap(other["builtAt"] as? String), rows: otherRows,
                    pagesShown: (other["pagesShown"] as? [String]) ?? [],
                    siteSaidComplete: (other["siteSaidComplete"] as? Bool) ?? false, section: 2
                ))
            }
            let state: SectionProblemsRules.RowState = SectionProblemsRules.state(of: row, in: here, others: others)
            XCTAssertEqual(state.rawValue, testCase["expect"] as? String, name)
        }
    }

    /// `sectionProblems.hiddenSince.cases` (#1222), through the store, a
    /// record on disk and the page itself: a link's row goes once the page it
    /// is on is hidden from the section, with no build. MUST FAIL with the
    /// record shown as the build wrote it.
    func testHiddenSinceCases() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["hiddenSince"] as? [String: Any])
        XCTAssertEqual(Set(try XCTUnwrap(rule["kinds"] as? [String])), SectionProblemsRules.goesWhenItsPageIsHidden)
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        let store: SectionProblems = SectionProblems.shared
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let sectionNumber: Int = try XCTUnwrap(testCase["section"] as? Int)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            let (workingFolder, course) = try makeCourse(sections: [1, 2])
            if let text = testCase["pageText"] as? String {
                try write(text, to: page, in: course)
            }
            try writeRecord(
                try recordOfOneRow(kind: try XCTUnwrap(testCase["kind"] as? String), page: page),
                course: course, section: sectionNumber
            )
            store.reload(folder: workingFolder, course: course)
            let listed: Bool = try XCTUnwrap(testCase["listed"] as? Bool)
            XCTAssertEqual(
                store.record(folder: workingFolder, courseCode: "MPM2D", sectionNumber: sectionNumber)?.rows.count,
                listed ? 1 : 0, name
            )
            XCTAssertEqual(
                store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: sectionNumber), listed, name
            )
            XCTAssertEqual(
                store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: sectionNumber),
                listed ? 1 : 0, name
            )
        }
    }

    /// A row the teacher answered, whose page was hidden and is shown again,
    /// comes back answered (`hiddenSince.rule`, #1222). MUST FAIL with an
    /// answer covering only the rows shown.
    func testARowBackFromAHiddenPageIsStillAnswered() throws {
        let (workingFolder, course) = try makeCourse(sections: [1])
        let page: String = "Exercises/Solving by Factoring"
        let shown: String = "---\npublishForSection1: true\n---\nSee [[Choosing a Method]].\n"
        let hidden: String = "---\npublishForSection1: false\n---\nSee [[Choosing a Method]].\n"
        let store: SectionProblems = SectionProblems.shared
        try write(shown, to: page, in: course)
        try writeRecord(try recordOfOneRow(kind: "linksIntoHiddenPages", page: page), course: course, section: 1)
        store.reload(folder: workingFolder, course: course)
        store.answer(with: "Dismiss", folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)

        // A later build finds the same link, nothing new, and the page is hidden.
        try writeRecord(
            try recordOfOneRow(kind: "linksIntoHiddenPages", page: page, buildId: "B2", isNew: false), course: course, section: 1
        )
        try write(hidden, to: page, in: course)
        store.reload(folder: workingFolder, course: course)
        XCTAssertFalse(store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1))

        try write(shown, to: page, in: course)
        store.reload(folder: workingFolder, course: course)
        XCTAssertTrue(store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1))
        XCTAssertEqual(store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), 0)
    }

    /// `sectionProblems.sectionMarker.cases`: the warning stays while the
    /// section's OWN record has a row, fixed in the source or not (ruling 11).
    func testSectionMarkerCases() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["sectionMarker"] as? [String: Any])
        for testCase in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var made: SectionProblemsRecord?
            if let states = testCase["rows"] as? [String] {
                var rows: [SectionProblemRow] = []
                for (index, _) in states.enumerated() {
                    rows.append(SectionProblemRow(id: "row\(index)", kind: "figuresCouldNotBeDrawn", page: "Unit 1/Graphs"))
                }
                made = record(builtAt: "2026-11-01T09:00:00Z", rows: rows)
            }
            XCTAssertEqual(SectionProblemsRules.markerShows(made), testCase["expect"] as? Bool, name)
        }
    }

    /// `sectionProblems.band.cases`, through the store and its answers file:
    /// a relaunch is a fresh read of the same file.
    func testBandCases() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["band"] as? [String: Any])
        let workingFolder: URL = try makeFolder("working")
        for testCase in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let newCount: Int = try XCTUnwrap(testCase["new"] as? Int)
            let goneCount: Int = try XCTUnwrap(testCase["gone"] as? Int)
            var newIDs: [String] = []
            var rows: [SectionProblemRow] = []
            for index in 0..<newCount {
                let id: String = "figuresCouldNotBeDrawn|p|tikz|k\(index)"
                newIDs.append(id)
                rows.append(SectionProblemRow(id: id, kind: "figuresCouldNotBeDrawn", page: "p"))
            }
            var goneIDs: [String] = []
            for index in 0..<goneCount {
                goneIDs.append("quizzesNotReady|p|\(index)")
            }
            let made: SectionProblemsRecord = record(
                builtAt: "2026-11-01T09:00:00Z", rows: rows, newIDs: newIDs, goneIDs: goneIDs, alertKey: "key-\(name)"
            )
            var answered: Set<String> = []
            if testCase["answered"] as? Bool == true {
                var kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: answers, forWorkingFolder: workingFolder)
                kept.remember(answered: made.alertKey, courseCode: "MPM2D", sectionNumber: 1)
                kept.write(in: answers, forWorkingFolder: workingFolder)
                // A relaunch, or a second marker of the same build: the
                // answers come from the FILE, not from this test's memory.
                answered = ProblemsAcknowledgements.read(in: answers, forWorkingFolder: workingFolder)
                    .answered(courseCode: "mpm2d", sectionNumber: 1)
            }
            let waiting: [String] = SectionProblemsRules.unansweredIDs(made, answered: answered, seen: [])
            XCTAssertEqual(!waiting.isEmpty, testCase["expect"] as? Bool, name)
        }
    }

    /// `sectionProblems.band.sequences`, through the store, the record on
    /// disk and the answers file: a line nobody answered stays, whichever
    /// build found the problems (Russell, R43-60), and only Show, Dismiss or
    /// a build without them takes it away.
    func testBandSequences() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["band"] as? [String: Any])
        let sequences: [[String: Any]] = try XCTUnwrap(rule["sequences"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(sequences.count, 8)
        let store: SectionProblems = SectionProblems.shared
        for sequence in sequences {
            let name: String = try XCTUnwrap(sequence["name"] as? String)
            let (workingFolder, course) = try makeCourse(sections: [1])
            var stepNumber: Int = 0
            for step in try XCTUnwrap(sequence["steps"] as? [[String: Any]]) {
                stepNumber += 1
                if let build = step["build"] as? String {
                    var rows: [[String: Any]] = []
                    for id in try XCTUnwrap(step["rows"] as? [String]) {
                        rows.append(["id": id, "kind": "figuresCouldNotBeDrawn", "page": "p"])
                    }
                    let object: [String: Any] = [
                        "version": 1, "course": "MPM2D", "section": 1, "buildId": build, "alertKey": build,
                        "rows": rows, "changed": ["new": try XCTUnwrap(step["new"] as? [String]), "gone": [String]()]
                    ]
                    let data: Data = try JSONSerialization.data(withJSONObject: object)
                    try writeRecord(try XCTUnwrap(String(data: data, encoding: .utf8)), course: course, section: 1)
                    store.reload(folder: workingFolder, course: course)
                } else if let press = step["press"] as? String {
                    store.answer(with: press, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)
                } else {
                    XCTAssertEqual(step["relaunch"] as? Bool, true, name)
                    store.reset()
                    store.reload(folder: workingFolder, course: course)
                }
                XCTAssertEqual(
                    store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1),
                    step["shows"] as? Int, "\(name), step \(stepNumber)"
                )
            }
        }
    }

    /// VoiceOver hears a line once: not again when the section is shown
    /// again, but again when its words change or it comes back.
    func testVoiceOverHearsALineOnce() throws {
        let folder: URL = try makeFolder("voiceover")
        let store: SectionProblems = SectionProblems.shared
        var told: [Bool] = []
        for sentence in ["Two.", "Two.", "Three.", nil, "Three."] as [String?] {
            told.append(store.isNewToVoiceOver(sentence, line: "problems", folder: folder, courseCode: "MPM2D", sectionNumber: 1))
        }
        XCTAssertEqual(told, [true, false, true, false, true])
        XCTAssertTrue(store.isNewToVoiceOver("Three.", line: "hidden pages", folder: folder, courseCode: "MPM2D", sectionNumber: 1))
    }

    // MARK: - Pinned to the contract

    /// The lists retyped in `SectionProblemsRules` are the contract's.
    func testTheRulesAreTheContracts() throws {
        let problems: [String: Any] = try section()
        let rule: [String: Any] = try XCTUnwrap(problems["rowState"] as? [String: Any])
        XCTAssertEqual(Set(try XCTUnwrap(rule["clearsAcrossSections"] as? [String])), SectionProblemsRules.clearsAcrossSections)
        let machine: [String: [String]] = try XCTUnwrap(rule["notAboutThePage"] as? [String: [String]])
        var retyped: [String: Set<String>] = [:]
        for (kind, reasons) in machine {
            retyped[kind] = Set(reasons)
        }
        XCTAssertEqual(retyped, SectionProblemsRules.notAboutThePage)
        var bySite: Set<String> = []
        var labels: [String: String] = [:]
        var scopes: [String: String] = [:]
        for kind in try XCTUnwrap(problems["kinds"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(kind["kind"] as? String)
            if kind["from"] as? String == "site" {
                bySite.insert(name)
            }
            labels[name] = kind["label"] as? String
            scopes[name] = kind["scope"] as? String
        }
        XCTAssertEqual(bySite, SectionProblemsRules.saidByTheSite)
        XCTAssertEqual(labels, SectionProblemsWording.kindLabels)
        XCTAssertEqual(scopes, SectionProblemsWording.kindScopes)
        let marker: [String: Any] = try XCTUnwrap(problems["marker"] as? [String: Any])
        XCTAssertEqual(marker["prefix"] as? String, SectionProblemsMarker.prefix)
        let band: [String: Any] = try XCTUnwrap(problems["band"] as? [String: Any])
        XCTAssertEqual(band["acknowledgedKept"] as? Int, ProblemsAcknowledgements.kept)
        let file: [String: Any] = try XCTUnwrap(problems["file"] as? [String: Any])
        XCTAssertEqual(file["name"] as? String, SectionProblemsRecord.fileName)
        XCTAssertEqual(file["version"] as? Int, SectionProblemsRecord.version)
    }

    /// Every sentence, key by key, each called with its `{placeholder}`.
    func testTheWordsAreTheContracts() throws {
        var words: [String: String] = try XCTUnwrap(try section()["words"] as? [String: String])
        // The column went with #1235 (ruling 306.3); the contract keeps its
        // word until Help's page and Windows no longer name it.
        words["columnLastFound"] = nil
        let said: [String: String] = [
            "tabWebsite": SectionProblemsWording.tabWebsite,
            "tabProblems": SectionProblemsWording.tabProblems,
            "columnIncluded": SectionProblemsWording.columnIncluded,
            "columnKind": SectionProblemsWording.columnKind,
            "columnPage": SectionProblemsWording.columnPage,
            "columnProblem": SectionProblemsWording.columnProblem,
            "columnFirstFound": SectionProblemsWording.columnFirstFound,
            "wholeSection": SectionProblemsWording.wholeSection,
            "wholeCourse": SectionProblemsWording.wholeCourse,
            "intro": SectionProblemsWording.intro(course: "{course}", section: "{section}"),
            "fixedInTheSource": SectionProblemsWording.fixedInTheSource,
            "bandOne": SectionProblemsWording.bandOne(course: "{course}", section: "{section}"),
            "bandSeveral": SectionProblemsWording.bandSeveral(count: "{count}", course: "{course}", section: "{section}"),
            "show": SectionProblemsWording.show,
            "dismiss": SectionProblemsWording.dismiss,
            "markerHelp": SectionProblemsWording.markerHelp,
        ]
        XCTAssertEqual(Set(said.keys), Set(words.keys), "every word in the contract has a Swift home, and no more")
        for (key, text) in said {
            XCTAssertEqual(text, words[key], key)
        }
        let parts: [String: Any] = try XCTUnwrap(try section()["problemParts"] as? [String: Any])
        XCTAssertEqual(SectionProblemsWording.lastFound(when: "{when}"), parts["lastFound"] as? String)
        let line: [String: Any] = try XCTUnwrap(parts["line"] as? [String: Any])
        XCTAssertEqual(SectionProblemsWording.nameWithItsLine(name: "{name}", line: "{line}"), line["line"] as? String)
    }

    /// Rule 1: nothing the tab, the marker or the alert says names the
    /// machinery.
    func testNothingSaidNamesTheMachinery() throws {
        let words: [String: String] = try XCTUnwrap(try section()["words"] as? [String: String])
        var texts: [String] = []
        for (_, text) in words {
            texts.append(text)
        }
        for (_, label) in SectionProblemsWording.kindLabels {
            texts.append(label)
        }
        for text in texts {
            for word in ["script", "Docker", "container", "toolchain", "Python", "JSON", "marker", "record"] {
                XCTAssertFalse(text.localizedCaseInsensitiveContains(word), "\(word) in: \(text)")
            }
        }
    }

    // MARK: - Reading what the build wrote

    /// The marker the contract's example prints, read the way the runner
    /// reads it — glued behind half a line, too (#153's rule).
    func testTheMarkerIsReadFromItsPrefixOnward() throws {
        let marker: [String: Any] = try XCTUnwrap(try section()["marker"] as? [String: Any])
        let example: String = try XCTUnwrap((marker["examples"] as? [String])?.first)
        let read: [SectionProblemsMarker] = SectionProblemsMarker.markers(in: "Building…" + example + "\nmore")
        XCTAssertEqual(read.count, 1)
        XCTAssertEqual(read.first?.course, "MPM2D")
        XCTAssertEqual(read.first?.section, 1)
        XCTAssertEqual(read.first?.rows, 3)
        XCTAssertEqual(read.first?.new, 1)
        XCTAssertTrue(BuildMarkerLine.isMachineLine(example), "the marker is kept out of the console")
    }

    /// A record in the shape `scripts/section_problems.py` writes is read
    /// whole; a different version, or nonsense, is no record.
    func testTheRecordIsReadAsTheBuildWritesIt() throws {
        let data: Data = Data(SectionProblemsTests.recordJSON.utf8)
        let read: SectionProblemsRecord = try XCTUnwrap(SectionProblemsRecord.parse(data))
        XCTAssertEqual(read.course, "MPM2D")
        XCTAssertEqual(read.section, 1)
        XCTAssertEqual(read.occasion, "preview")
        XCTAssertEqual(read.rows.count, 2)
        XCTAssertEqual(read.rows[0].kind, "figuresCouldNotBeDrawn")
        XCTAssertEqual(read.rows[0].page, "Unit 1/Graphs")
        XCTAssertEqual(read.rows[1].source, "deploy")
        XCTAssertTrue(read.rows[1].carried)
        XCTAssertNotNil(read.rows[0].firstSeen)
        XCTAssertEqual(read.newIDs, ["figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"])
        XCTAssertEqual(read.alertKey, "B2")
        XCTAssertEqual(SectionProblemsWording.pageColumn(for: read.rows[1], section: 1), SectionProblemsWording.wholeSection)
        XCTAssertNil(SectionProblemsRecord.parse(Data(SectionProblemsTests.recordJSON.replacingOccurrences(of: "\"version\": 1", with: "\"version\": 2").utf8)))
        XCTAssertNil(SectionProblemsRecord.parse(Data("{not".utf8)))
        XCTAssertEqual(SectionProblemsRecord.kind(ofID: "quizzesNotReady|Unit 1/Quiz|#2"), "quizzesNotReady")
        XCTAssertEqual(SectionProblemsRecord.kind(ofID: "mediaFolderMissing"), "mediaFolderMissing")
    }

    /// `sectionProblems.theFrontPage.cases` (ruling 274.5): the Page column
    /// calls the section's own front page "Front page", an index inside a
    /// folder keeps its place, and the row under it keeps its page.
    func testThePageColumnCallsTheFrontPageByItsName() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["theFrontPage"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            let number: Int = try XCTUnwrap(testCase["section"] as? Int)
            let written: [String: Any] = [
                "version": 1, "course": "MPM2D", "section": number, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
                "occasion": "preview",
                "rows": [["id": "pageSettingsUnreadable|\(page)", "kind": "pageSettingsUnreadable", "page": page, "item": "i"]],
            ]
            let data: Data = try JSONSerialization.data(withJSONObject: written)
            let read: SectionProblemsRecord = try XCTUnwrap(SectionProblemsRecord.parse(data))
            let (workingFolder, course): (URL, Course) = try makeCourse(sections: [number])
            let table: ProblemsTableView = ProblemsTableView(
                course: course, sectionNumber: number, folder: workingFolder, record: read, others: [],
                repair: { (_: SiteHealthFinding) in }
            )
            let tableRow: ProblemsTableRow = try XCTUnwrap(table.tableRows.first, name)
            XCTAssertEqual(tableRow.page, testCase["shows"] as? String, name)
            XCTAssertEqual(tableRow.row.page, page, name)
        }
    }

    /// `sectionProblems.spokenNames.cases`: what each row's tick box is
    /// called, and that no two rows of one list are called the same.
    func testNoTwoRowsOfAListShareASpokenName() throws {
        let rule: [String: Any] = try XCTUnwrap(try section()["spokenNames"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 2)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let number: Int = try XCTUnwrap(testCase["section"] as? Int)
            var rows: [[String: Any]] = try XCTUnwrap(testCase["rows"] as? [[String: Any]])
            var expected: [String: String] = [:]
            for index in rows.indices {
                rows[index]["id"] = "row \(index)"
                expected["row \(index)"] = "Include: " + (try XCTUnwrap(rows[index]["boxName"] as? String))
            }
            let written: [String: Any] = [
                "version": 1, "course": "MPM2D", "section": number, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
                "occasion": "preview", "rows": rows,
            ]
            let read: SectionProblemsRecord = try XCTUnwrap(
                SectionProblemsRecord.parse(JSONSerialization.data(withJSONObject: written))
            )
            let (workingFolder, course): (URL, Course) = try makeCourse(sections: [number])
            let table: ProblemsTableView = ProblemsTableView(
                course: course, sectionNumber: number, folder: workingFolder, record: read, others: [],
                repair: { (_: SiteHealthFinding) in }
            )
            var said: [String: String] = [:]
            var names: Set<String> = []
            for tableRow in table.tableRows {
                said[tableRow.id] = tableRow.tickName
                names.insert(tableRow.tickName)
            }
            XCTAssertEqual(said, expected, name)
            XCTAssertEqual(names.count, rows.count, "two rows are called the same: \(name)")
        }
    }

    /// Every row `problemParts` has (each kind's reasons, a plot's, the
    /// models', the circuits' and the website check's) goes from the record
    /// to the list as its short name, and to the explanation as its parts,
    /// whole and as written (#1235, rulings 306 and 313.4).
    func testEveryProblemIsNamedInTheListAndExplainedUnderIt() throws {
        let parts: [String: Any] = try XCTUnwrap(try section()["problemParts"] as? [String: Any])
        var written: [[String: Any]] = []
        var plots: Int = 0
        for (kind, value) in try XCTUnwrap(parts["kinds"] as? [String: [String: Any]]) {
            for table in ["rows", "rowsWhenNotKnown", "rowsWhenNothingWasSaid"] {
                for (reason, row) in (value[table] as? [String: [String: Any]]) ?? [:] {
                    written.append(rowWritten(kind: kind, reason: "\(table) \(reason)", parts: row))
                }
            }
            for (reason, held) in (value["plotRows"] as? [String: Any]) ?? [:] {
                // One row, or a list of them, each said under its own `if`.
                var list: [[String: Any]] = (held as? [[String: Any]]) ?? []
                if let only = held as? [String: Any] {
                    list = [only]
                }
                XCTAssertFalse(list.isEmpty, "plot \(reason)")
                plots += list.count
                for (index, row) in list.enumerated() {
                    written.append(rowWritten(kind: kind, reason: "plot \(reason) \(index)", parts: row))
                }
            }
        }
        let elsewhere: [String: Any] = try XCTUnwrap(parts["elsewhere"] as? [String: Any])
        for kind in ["modelsNotReady", "circuitsNotReady"] {
            let place: [String: Any] = try XCTUnwrap(elsewhere[kind] as? [String: Any])
            let keys: [String: String] = try XCTUnwrap(place["parts"] as? [String: String])
            let path: [Substring] = try XCTUnwrap(place["rows"] as? String).split(separator: ".")
            var found: [String: Any] = try SharedRulesContractTests.section(String(path[0]))
            for step in path.dropFirst() {
                found = try XCTUnwrap(found[String(step)] as? [String: Any], String(step))
            }
            for (reason, value) in found {
                guard let row = value as? [String: Any] else {
                    continue
                }
                var named: [String: Any] = [:]
                for (part, key) in keys {
                    named[part] = row[key]
                }
                written.append(rowWritten(kind: kind, reason: reason, parts: named))
            }
        }
        XCTAssertGreaterThanOrEqual(written.count, 170)
        XCTAssertGreaterThanOrEqual(plots, 45)

        let table: ProblemsTableView = try problemsTable(rows: written)
        XCTAssertEqual(table.tableRows.count, written.count)
        var shown: [String: ProblemsTableRow] = [:]
        for tableRow in table.tableRows {
            shown[tableRow.id] = tableRow
        }
        for row in written {
            let id: String = try XCTUnwrap(row["id"] as? String)
            let tableRow: ProblemsTableRow = try XCTUnwrap(shown[id], id)
            XCTAssertEqual(tableRow.problem, row["name"] as? String, id)
            XCTAssertEqual(tableRow.kindLabel, SectionProblemsWording.kindLabels[tableRow.row.kind], id)
            let explained: ProblemExplanation = ProblemExplanation(of: tableRow.row, page: tableRow.page, lastSeen: "now")
            XCTAssertEqual(explained.whatWentWrong, row["whatWentWrong"] as? String, id)
            XCTAssertEqual(explained.place, row["place"] as? String, id)
            var paragraphs: [String] = []
            if let cause = row["likelyCause"] as? String {
                paragraphs.append(cause)
            }
            paragraphs.append(try XCTUnwrap(row["whatToDo"] as? String, id))
            XCTAssertEqual(explained.paragraphs, paragraphs, id)
            XCTAssertEqual(explained.lastFound, "Last found now", id)
        }
    }

    /// Ruling 313.4's own rows: what the list says and, for the row chosen
    /// (the first, before any click), what stands under it. Last found is
    /// written as the First found column writes a time.
    func testTheChosenProblemIsExplainedAsTheRulingDrawsIt() throws {
        let parts: [String: Any] = try XCTUnwrap(try section()["problemParts"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(parts["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let paragraphs: [String] = try XCTUnwrap(testCase["paragraphs"] as? [String], name)
            var row: [String: Any] = [
                "id": "a", "kind": try XCTUnwrap(testCase["kind"] as? String, name), "page": "Unit 1/Day 1",
                "name": try XCTUnwrap(testCase["row"] as? String, name), "place": "Unit 1/Day 1, line 9",
                "whatWentWrong": try XCTUnwrap(testCase["whatWentWrong"] as? String, name),
                "whatToDo": try XCTUnwrap(paragraphs.last, name), "lastSeen": "2026-11-01T13:00:00Z",
            ]
            if paragraphs.count == 2 {
                row["likelyCause"] = paragraphs[0]
            }
            let table: ProblemsTableView = try problemsTable(rows: [row])
            XCTAssertEqual(table.tableRows.first?.problem, testCase["row"] as? String, name)
            let explained: ProblemExplanation = try XCTUnwrap(table.explanation, name)
            XCTAssertEqual(explained.whatWentWrong, testCase["whatWentWrong"] as? String, name)
            XCTAssertEqual(explained.place, "Unit 1/Day 1, line 9", name)
            XCTAssertEqual(explained.paragraphs, paragraphs, name)
            let when: Date = try XCTUnwrap(SectionProblemsRecord.date("2026-11-01T13:00:00Z"))
            XCTAssertEqual(explained.lastFound, "Last found " + ProblemsTableView.dateText(when), name)
        }
    }

    /// `problemParts.copied.cases` (ruling 306.4).
    func testCopyCopiesThePlaceAndEveryParagraph() throws {
        let parts: [String: Any] = try XCTUnwrap(try section()["problemParts"] as? [String: Any])
        let copied: [String: Any] = try XCTUnwrap(parts["copied"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(copied["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 2)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var row: [String: Any] = testCase
            row["id"] = "a"
            row["name"] = "a short name"
            row["lastSeen"] = "2026-11-01T13:00:00Z"
            let table: ProblemsTableView = try problemsTable(rows: [row])
            XCTAssertEqual(table.explanation?.copied, testCase["text"] as? String, name)
        }
        XCTAssertNil(try problemsTable(rows: []).explanation?.copied, "nothing chosen: Copy is dimmed")
    }

    /// One row is always chosen: the one wanted, else the one before, else
    /// the first.
    func testOneRowIsAlwaysChosen() {
        let listed: [String] = ["a", "b", "c"]
        XCTAssertEqual(ProblemsTableView.rowToChoose(wanted: nil, before: nil, listed: listed), "a")
        XCTAssertEqual(ProblemsTableView.rowToChoose(wanted: "c", before: "b", listed: listed), "c")
        XCTAssertEqual(ProblemsTableView.rowToChoose(wanted: nil, before: "b", listed: listed), "b", "a click below the rows")
        XCTAssertEqual(ProblemsTableView.rowToChoose(wanted: "gone", before: nil, listed: listed), "a", "a problem that left")
        XCTAssertNil(ProblemsTableView.rowToChoose(wanted: "a", before: nil, listed: []))
    }

    /// A row an earlier Plantoir wrote has no parts until the section's next
    /// preview or deploy (`problemParts.note`): nothing in the tab is empty.
    func testARowWithNoPartsSaysWhatItAlwaysSaid() throws {
        let table: ProblemsTableView = try problemsTable(rows: [[
            "id": "a", "kind": "figuresCouldNotBeDrawn", "page": "Unit 1/Graphs", "item": "the item",
            "sentence": "The sentence.", "detail": "The detail.",
        ]])
        XCTAssertEqual(table.tableRows.first?.problem, "the item")
        let explained: ProblemExplanation = try XCTUnwrap(table.explanation)
        XCTAssertEqual(explained.whatWentWrong, "The sentence.")
        XCTAssertEqual(explained.place, "Unit 1/Graphs")
        XCTAssertEqual(explained.paragraphs, ["The detail."])
        XCTAssertNil(explained.lastFound)
    }

    // MARK: - The store

    /// Read through the course's `.merged_output` link, under `SectionRuns`'
    /// key; one line until it is answered, still answered after a relaunch; ticks
    /// start included; the tab falls back to Website without problems.
    func testTheStoreReadsAnswersAndRemembers() throws {
        let (workingFolder, course) = try makeCourse(sections: [1, 2])
        try writeRecord(SectionProblemsTests.recordJSON, course: course, section: 1)
        let store: SectionProblems = SectionProblems.shared
        store.reload(folder: workingFolder, course: course)

        XCTAssertTrue(store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1))
        XCTAssertFalse(store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 2))
        XCTAssertTrue(store.hasProblems(folder: workingFolder, courseCode: "mpm2d", sectionNumber: 1),
                      "the course code is one course however it is cased")
        XCTAssertEqual(store.key(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1),
                       SectionRuns.key(folderPath: workingFolder.path, courseCode: "MPM2D", sectionNumber: 1),
                       "one spelling of the key, #706's")

        XCTAssertGreaterThan(store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), 0)
        store.answer(with: "Show", folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)
        XCTAssertEqual(store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), 0)
        XCTAssertTrue(store.hasProblems(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1),
                      "the sidebar's warning stays until the problems are fixed")
        store.reset()
        store.reload(folder: workingFolder, course: course)
        XCTAssertEqual(store.unansweredCount(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), 0,
                       "answered, then the app opened again: no line (plan review, HIGH 2)")

        let rowID: String = "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"
        XCTAssertTrue(store.isTicked(rowID, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), "ticked means included")
        store.setTicked(false, rowID: rowID, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)
        XCTAssertFalse(store.isTicked(rowID, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1))

        store.show(.problems, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)
        XCTAssertEqual(store.tab(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1), .problems)
        store.show(.problems, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 2)
        XCTAssertEqual(store.tab(folder: workingFolder, courseCode: "MPM2D", sectionNumber: 2), .website,
                       "a section with no problems shows its website")
    }

    /// The trail's line is written once per alert key — not again after a
    /// relaunch — and names kinds, never a page.
    func testTheTrailLineNamesKindsOnceAndNeverAPage() throws {
        let read: SectionProblemsRecord = try XCTUnwrap(SectionProblemsRecord.parse(Data(SectionProblemsTests.recordJSON.utf8)))
        let line: String = SectionProblemsRules.trailLine(for: read)
        XCTAssertEqual(line, "the preview found 1 new and 1 fewer problems (new: figuresCouldNotBeDrawn; gone: quizzesNotReady)")
        XCTAssertFalse(line.contains("Unit 1"), "never a page")
        let workingFolder: URL = try makeFolder("trail")
        SectionProblems.shared.noteOnTheTrailOnce(read, folder: workingFolder, courseCode: "MPM2D", sectionNumber: 1)
        let kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: answers, forWorkingFolder: workingFolder)
        XCTAssertEqual(kept.noted(courseCode: "MPM2D", sectionNumber: 1), ["B2"])
        XCTAssertEqual(ProblemsAcknowledgements.adding("x", to: Array(repeating: "y", count: 0)), ["x"])
        var many: [String] = []
        for index in 0..<30 {
            many = ProblemsAcknowledgements.adding("k\(index)", to: many)
        }
        XCTAssertEqual(many.count, ProblemsAcknowledgements.kept)
        XCTAssertEqual(many.last, "k29")
    }

    /// The trail event is the contract's.
    func testTheTrailEventIsNamedInTheContract() throws {
        let trail: [String: Any] = try SharedRulesContractTests.section("activityTrail")
        var events: [String] = []
        for entry in try XCTUnwrap(trail["mustRecord"] as? [[String: Any]]) {
            if let event = entry["event"] as? String {
                events.append(event)
            }
        }
        XCTAssertTrue(events.contains(ActivityTrail.Event.problemsChanged.rawValue))
    }

    // MARK: - The view

    /// The view's half, read from its source (#991): the band is in the one
    /// stack of notices, above the tabs; nothing a build, a deploy or an
    /// opened section does puts up an alert or the list of hidden pages; no
    /// `TabView` (since #793 the Problems tab is drawn instead of the site,
    /// not over it, and `SectionDetailStructureTests` proves the site keeps
    /// its page); and the sidebar shows ONE warning.
    func testNothingABuildFindsOpensByItself() throws {
        let view: String = try readSource("QuartzTeachers/Views/Section/SectionDetailView.swift")
        XCTAssertTrue(view.contains(".onChange(of: previewRunner.problemsMarkers.count)"))
        let token: Range<String.Index> = try XCTUnwrap(view.range(of: "            deployTokenEndNotice\n"))
        let band: Range<String.Index> = try XCTUnwrap(view.range(of: "            findingsBand\n"))
        let tabs: Range<String.Index> = try XCTUnwrap(view.range(of: "                DetailTabs("))
        XCTAssertLessThan(token.lowerBound, band.lowerBound)
        XCTAssertLessThan(band.lowerBound, tabs.lowerBound)

        // The list is put up in one place, the press of Review….
        let findings: String = try readSource("QuartzTeachers/Views/Section/SectionDetailFindings.swift")
        XCTAssertFalse(view.contains("linksChecklist = "), "something but a press opens the list")
        XCTAssertEqual(findings.components(separatedBy: "linksChecklist = ").count - 1, 1)
        XCTAssertTrue(try body(of: "func reviewTheHiddenPages(", in: findings).contains("linksChecklist = "))
        XCTAssertFalse(findings.contains("OutcomeIsUp"), "what a build found puts up an alert")
        // And only the band's button is given that press: nothing that reads
        // what a build found, or shows the section, may name it.
        var named: [String] = []
        for file in try everyViewSource() {
            for line in file.components(separatedBy: "\n") where line.contains("reviewTheHiddenPages") {
                named.append(line.trimmingCharacters(in: .whitespaces))
            }
        }
        // Its own two lines inside the function name it too: while the
        // folder's drive is away the press is kept, and made again when the
        // drive is back (#1068). That is still the same press.
        XCTAssertEqual(
            named.sorted(),
            [
                "&& workspace.stopsBecauseTheFolderIsAway(goingOnWith: reviewTheHiddenPages) {",
                "func reviewTheHiddenPages() {",
                "if workspace.stopsBecauseTheFolderIsAway(goingOnWith: reviewTheHiddenPages) {",
                "reviewHiddenPages: reviewTheHiddenPages,",
            ],
            "something but the press of Review… opens the list"
        )

        // The one alert left is a repair's outcome, after a press.
        XCTAssertEqual(view.components(separatedBy: "repairOutcomeIsUp = true").count - 1, 2)
        XCTAssertTrue(try body(of: "func repairFromTheProblemsTab(", in: view).contains("repairOutcomeIsUp = true"))
        XCTAssertTrue(try body(of: "func showAnythingWaiting(", in: view).contains("repairOutcomeIsUp = true"))

        // What waited under the list is asked for when it closes.
        XCTAssertTrue(try body(of: "func presentingTheSheets(", in: view).contains("showAnythingWaiting()"))

        let deploy: String = try body(of: "func takeWhatTheDeployLeft(", in: view)
        XCTAssertTrue(deploy.contains("reloadTheFindings()"), "a deploy's findings come to the band")
        XCTAssertFalse(view.contains("TabView"), "the site's web view never leaves its container")
        let sidebar: String = try readSource("QuartzTeachers/Views/SidebarView.swift")
        let label: String = try body(of: "struct SectionRowLabel: View {", in: sidebar)
        // Since #994 the glyph is drawn by its own view, so it can follow a
        // selected row's colour: ONE badge in the row, and ONE glyph in it.
        // The switch draws it for one mark at a time: a scheduled deploy that
        // did not get through, or problems in the section (ruling 278.2).
        XCTAssertEqual(label.components(separatedBy: "SectionRowProblemBadge(").count - 1, 2,
                       "a badge for a stopped deploy, and one for problems")
        XCTAssertTrue(label.contains("case .problems:\n            SectionRowProblemBadge(mark: .warning)"),
                      "problems in the section keep the triangle")
        XCTAssertEqual(label.components(separatedBy: "Image(systemName: \"exclamationmark.triangle").count - 1, 0,
                       "the row draws no warning glyph of its own beside the badge")
        let badge: String = try body(of: "struct SectionRowProblemBadge: View {", in: sidebar)
        XCTAssertEqual(badge.components(separatedBy: "Image(systemName: ").count - 1, 1,
                       "one warning glyph on a row")
    }

    /// #772: the warning's identifier names the course as well as the
    /// section, in Windows' form (#734), because the sidebar is one list of
    /// every course and two courses' Section 1 rows shared an identifier.
    func testTheWarningsIdentifierNamesTheCourse() throws {
        XCTAssertEqual(
            SidebarView.warningIdentifier(courseCode: "MPM2D", sectionNumber: 1, stoppedPublish: false),
            "problemsBadge-MPM2D-section1"
        )
        XCTAssertEqual(
            SidebarView.warningIdentifier(courseCode: "MPM2D", sectionNumber: 1, stoppedPublish: true),
            "stoppedPublishBadge-MPM2D-section1"
        )
        XCTAssertNotEqual(
            SidebarView.warningIdentifier(courseCode: "MPM2D", sectionNumber: 1, stoppedPublish: false),
            SidebarView.warningIdentifier(courseCode: "SCH3U", sectionNumber: 1, stoppedPublish: false),
            "two courses' Section 1 warnings are told apart"
        )
        XCTAssertEqual(
            SidebarView.clockIdentifier(courseCode: "MPM2D", sectionNumber: 1),
            "scheduledDeployBadge-MPM2D-section1"
        )
    }

    /// #772: the row takes both identifiers from the rules above, and no
    /// identifier in the sidebar names the section alone. Read from the
    /// source, so the old section-only form fails here rather than merely
    /// failing to compile.
    func testNoWarningIdentifierNamesTheSectionAlone() throws {
        let sidebar: String = try readSource("QuartzTeachers/Views/SidebarView.swift")
        let label: String = try body(of: "static func markIdentifier(", in: sidebar)
        XCTAssertTrue(label.contains("SidebarView.warningIdentifier("), "the warning takes its identifier from the rule")
        XCTAssertTrue(label.contains("SidebarView.clockIdentifier("), "the clock takes its identifier from the rule")
        XCTAssertFalse(sidebar.contains("\"problemsBadge-section"), "no identifier names the section alone")
        XCTAssertFalse(sidebar.contains("\"stoppedPublishBadge-section"), "no identifier names the section alone")
        XCTAssertFalse(sidebar.contains("\"scheduledDeployBadge-section"), "no identifier names the section alone")
    }

    /// #731 (implementation review H1): the add-ons offer's "Don't ask
    /// again" is presented from a view of its own, so it never reaches the
    /// Problems alert — where ticking it silently turned the offer off.
    /// There is ONE suppression toggle for it in the app's views, inside the
    /// offer's own host, and none in the section's view (the stop questions'
    /// box, #988, is the only other).
    func testEachSuppressionToggleIsTheAddOnsOffersOrTheStopQuestions() throws {
        let main: String = try readSource("QuartzTeachers/Views/MainWindowView.swift")
        let offer: String = try body(of: "private struct ObsidianAddOnsOfferDialog: ViewModifier {", in: main)
        let host: String = try body(of: "private var offerHost: some View {", in: offer)
        XCTAssertTrue(host.contains(".dialogSuppressionToggle("), "the offer keeps its box")
        XCTAssertTrue(host.contains("Color.clear.confirmationDialog("), "on a view of its own")
        let presenting: String = try body(of: "func body(content: Content) -> some View {", in: offer)
        XCTAssertFalse(presenting.contains("dialogSuppressionToggle"), "never on the window's content")
        XCTAssertTrue(presenting.contains("content.background {"))
        var toggles: Int = 0
        var stopQuestionToggles: Int = 0
        let views: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views")
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(at: views, includingPropertiesForKeys: nil)
        while let file = walker?.nextObject() as? URL {
            if file.pathExtension != "swift" {
                continue
            }
            let text: String = try String(contentsOf: file, encoding: .utf8)
            toggles += text.components(separatedBy: ".dialogSuppressionToggle(").count - 1
            if file.lastPathComponent == "TaskPanelParts.swift" {
                stopQuestionToggles += text.components(separatedBy: ".dialogSuppressionToggle(").count - 1
            }
        }
        // #988 added the second: the stop questions' "Don't ask again", on
        // the panel's Cancel button alone, so it reaches only the question
        // that button presents (`StopQuestionTests`).
        XCTAssertEqual(stopQuestionToggles, 1, "the stop questions' box is on the progress panel's Cancel")
        XCTAssertEqual(toggles, 2, "two suppression toggles in the app's views: the add-ons offer's and the stop questions'")
        let section: String = try readSource("QuartzTeachers/Views/Section/SectionDetailView.swift")
        XCTAssertFalse(section.contains("dialogSuppressionToggle"))
    }

    // MARK: - Helpers

    /// A row as the build writes it, with `parts` from the contract.
    func rowWritten(kind: String, reason: String, parts: [String: Any]) -> [String: Any] {
        var row: [String: Any] = parts
        row["id"] = "\(kind)|\(reason)"
        row["kind"] = kind
        row["page"] = "Unit 1/Day 1"
        row["reason"] = reason
        row["place"] = "Unit 1/Day 1, line 9"
        row["item"] = "the item"
        row["sentence"] = "the sentence"
        row["detail"] = "the detail"
        return row
    }

    /// The Problems tab of a section whose record holds `rows`.
    func problemsTable(rows: [[String: Any]]) throws -> ProblemsTableView {
        let written: [String: Any] = [
            "version": 1, "course": "MPM2D", "section": 1, "buildId": "B", "builtAt": "2026-11-01T13:00:00Z",
            "occasion": "preview", "rows": rows,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: written)
        let read: SectionProblemsRecord = try XCTUnwrap(SectionProblemsRecord.parse(data))
        let (workingFolder, course): (URL, Course) = try makeCourse(sections: [1])
        return ProblemsTableView(
            course: course, sectionNumber: 1, folder: workingFolder, record: read, others: [],
            repair: { (_: SiteHealthFinding) in }
        )
    }

    static let recordJSON: String = """
    {"version": 1, "course": "MPM2D", "section": 1, "buildId": "B2", "builtAt": "2026-11-01T13:00:00Z",
     "occasion": "preview", "pagesShown": ["Unit 1/Graphs"], "before": ["quizzesNotReady|Unit 1/Quiz|"],
     "siteSaidComplete": true, "alertKey": "B2",
     "changed": {"new": ["figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1"], "gone": ["quizzesNotReady|Unit 1/Quiz|"]},
     "rows": [
      {"id": "figuresCouldNotBeDrawn|Unit 1/Graphs|tikz|k1", "kind": "figuresCouldNotBeDrawn", "page": "Unit 1/Graphs",
       "reason": "undefinedCommand", "item": "“Unit 1/Graphs”, diagram 2, line 14: \\\\foo isn't a command LaTeX knows here",
       "sentence": "A diagram, graph or plot on “Unit 1/Graphs” in MPM2D Section 1 could not be drawn.", "detail": "d",
       "fixable": false, "prompt": "p", "from": "build", "firstSeen": "2026-11-01T13:00:00Z", "lastSeen": "2026-11-01T13:00:00Z"},
      {"id": "filesTooLargeForCloudflare|Media/talk.mp4", "kind": "filesTooLargeForCloudflare", "page": "",
       "reason": "", "item": "Media/talk.mp4 (40.0 MB)", "sentence": "s", "detail": "d", "fixable": false, "prompt": "p",
       "from": "deploy", "carried": true, "firstSeen": "2026-10-30T08:00:00Z", "lastSeen": "2026-10-30T08:00:00Z"}
     ]}
    """

    func section() throws -> [String: Any] {
        return try SharedRulesContractTests.section("sectionProblems")
    }

    func record(
        builtAt: String, rows: [SectionProblemRow], pagesShown: [String] = [], siteSaidComplete: Bool = true,
        section: Int = 1, newIDs: [String] = [], goneIDs: [String] = [], alertKey: String = "B"
    ) -> SectionProblemsRecord {
        return SectionProblemsRecord(
            course: "MPM2D", section: section, buildId: "B", builtAt: SectionProblemsRecord.date(builtAt),
            occasion: "preview", rows: rows, pagesShown: pagesShown, newIDs: newIDs, goneIDs: goneIDs,
            siteSaidComplete: siteSaidComplete, alertKey: alertKey
        )
    }

    func makeFolder(_ name: String) throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("SectionProblemsTests-\(name)-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: folder)
        }
        return folder
    }

    func makeCourse(sections: [Int]) throws -> (URL, Course) {
        let workingFolder: URL = try makeFolder("course")
        let courseURL: URL = workingFolder.appendingPathComponent("courses/MPM2D", isDirectory: true)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        let configuration: [String: Any] = [
            "course_code": "MPM2D", "course_name": "Maths", "section_numbers": sections, "num_sections": sections.count,
        ]
        let data: Data = try JSONSerialization.data(withJSONObject: configuration)
        try data.write(to: courseURL.appendingPathComponent("course_config.json"))
        let loaded: CourseConfiguration = try CourseConfiguration(contentsOf: courseURL.appendingPathComponent("course_config.json"))
        return (workingFolder, Course(code: "MPM2D", directoryURL: courseURL, configuration: loaded))
    }

    /// A page of the course by its place, without ".md".
    func write(_ text: String, to place: String, in course: Course) throws {
        let url: URL = course.directoryURL.appendingPathComponent(place + ".md")
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
    }

    /// The record of a build that found one problem, on `page`.
    func recordOfOneRow(kind: String, page: String, buildId: String = "B1", isNew: Bool = true) throws -> String {
        let id: String = "\(kind)|\(page)|Summaries/Choosing a Method"
        let object: [String: Any] = [
            "version": 1, "course": "MPM2D", "section": 1, "buildId": buildId, "alertKey": buildId,
            "rows": [["id": id, "kind": kind, "page": page]],
            "changed": ["new": isNew ? [id] : [String](), "gone": [String]()],
        ]
        return try XCTUnwrap(String(data: try JSONSerialization.data(withJSONObject: object), encoding: .utf8))
    }

    func writeRecord(_ text: String, course: Course, section: Int) throws {
        let url: URL = SectionProblemsRecord.url(courseFolder: course.directoryURL, sectionNumber: section)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    /// The source of every file under the app's `Views`.
    func everyViewSource() throws -> [String] {
        let views: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views")
        let walk: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(at: views, includingPropertiesForKeys: nil)
        )
        var sources: [String] = []
        for case let url as URL in walk where url.pathExtension == "swift" {
            sources.append(try String(contentsOf: url, encoding: .utf8))
        }
        XCTAssertGreaterThan(sources.count, 50)
        return sources
    }

    func readSource(_ relativePath: String) throws -> String {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent(relativePath)
        return try String(contentsOf: url, encoding: .utf8)
    }

    /// The text of the function starting at `signature`, to its closing brace
    /// at the same indent.
    func body(of signature: String, in source: String) throws -> String {
        let start: Range<String.Index> = try XCTUnwrap(source.range(of: signature), signature)
        var lineStart: String.Index = start.lowerBound
        while lineStart > source.startIndex && source[source.index(before: lineStart)] != "\n" {
            lineStart = source.index(before: lineStart)
        }
        var indent: String = ""
        for character in source[lineStart..<start.lowerBound] {
            if character != " " {
                break
            }
            indent.append(character)
        }
        let rest: Substring = source[start.lowerBound...]
        guard let end = rest.range(of: "\n" + indent + "}\n") else {
            return String(rest)
        }
        return String(rest[..<end.upperBound])
    }
}
