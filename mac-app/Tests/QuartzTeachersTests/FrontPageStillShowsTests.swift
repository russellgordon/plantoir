import Foundation
import XCTest
@testable import QuartzTeachers

/// Pages were published or hidden, and the section's front page could not
/// follow (#1175, rulings 222.3, 223.4 and 223.5), or Re-date Classes, Roll
/// Over or Get Ready moved them: the teacher is told which class it still
/// shows and how to put it right, and Try Again changes the front page only. Real pages, a front page really locked.
/// `StoppedChangeAlertTests` presses the alert's own buttons.
///
/// MUST FAIL with silence at either caller, "Nothing was changed." said, a
/// second Undo step, "already published" while the front page is behind, the
/// class named from the plan, "published" said of a hide, "re-dated" said of
/// a rollover, or "classes" in a club.
@MainActor
final class FrontPageStillShowsTests: XCTestCase {

    // MARK: - Stored properties

    private var roots: [URL] = []
    private var locked: [URL] = []
    private var listFolder: URL = URL(fileURLWithPath: "/")

    private let title: String = "The section’s front page still shows “Unit 1, Day 1”."

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "front-page-still-shows-trail")
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("front-page-still-shows-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoKillPoints.beforeTheRename = nil
        UndoKillPoints.putBackFailsAt = nil
        UndoJournalLocation.folderOverride = nil
        UndoContractReplay.registerTheFrontPageMaintainer()
        for place in locked {
            try? unlock(place)
        }
        for root in roots + [listFolder] {
            try? FileManager.default.removeItem(at: root)
        }
        CourseActivity.reset()
    }

    // MARK: - Helpers

    /// Unit 1, Days 1 to 3, Day 1 published and on the front page.
    private func aSection(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        let days: [String] = ["2026-09-08", "2026-09-10", "2026-09-14"]
        for number in 1...3 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: number == 1 ? "true" : "false", date: days[number - 1],
                body: "Body.", in: made.course
            )
        }
        try writeTheFrontPage(showing: "Unit 1, Day 1", dated: "2026-09-08", in: made.course)
        return made
    }

    private func writeTheFrontPage(showing title: String, dated day: String, in course: Course) throws {
        try "---\ntitle: Section 1\npublish: true\ncreated: \(day)T07:00:00.000-0400\n---\n# Most Recent Class\n\n![[\(title)]]\n"
            .write(to: frontPage(of: course), atomically: true, encoding: .utf8)
    }

    private func frontPage(of course: Course) -> URL {
        return SectionIndexPointer.indexURL(forSection: 1, in: course)
    }

    private func text(of url: URL) throws -> String {
        return try String(contentsOf: url, encoding: .utf8)
    }

    /// Locks a page or a folder as Get Info does, until the test ends.
    private func lock(_ place: URL) throws {
        locked.append(place)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: place.path)
    }

    private func unlock(_ place: URL) throws {
        try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: place.path)
    }

    /// Every page of the course but the front page, by its path.
    private func otherPages(of course: Course) -> [String: Data] {
        var held: [String: Data] = [:]
        let walk: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: course.directoryURL, includingPropertiesForKeys: nil
        )
        while let url = walk?.nextObject() as? URL {
            if url.pathExtension == "md", url.lastPathComponent != "index.md", let data = try? Data(contentsOf: url) {
                held[url.path] = data
            }
        }
        return held
    }

    private func stepsOnTheList() throws -> Int {
        return try UndoJournalLocation.theOneListOfATest().read().stepsOnTheList.count
    }

    private func rule() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.contract("class-planning.json", ["sectionIndexPointer", "whenItCannotFollow"])
    }

    private func change(
        _ name: String, noun: ClassNoun = .class, page: String = "Unit 3, Day 3"
    ) -> FrontPageStillShows.Change? {
        switch name {
        case "onePublished":
            return .onePublished(page: page)
        case "severalPublished":
            return .severalPublished
        case "oneHidden":
            return .hidden(isSeveral: false)
        case "severalHidden":
            return .hidden(isSeveral: true)
        case "reDated":
            return .reDated(noun: noun)
        case "rolledOver":
            return .rolledOver(course: "ICS3U")
        case "madeReady":
            return .madeReady(course: "ICS3U")
        default:
            return nil
        }
    }

    private func behind(
        _ change: FrontPageStillShows.Change, _ problem: UndoWriteProblem
    ) -> FrontPageStillShows {
        return FrontPageStillShows(
            change: change, stillShows: "Unit 3, Day 1", problem: problem, courseCode: "ICS3U", sectionNumber: 1
        )
    }

    /// A contract sentence with its page, course, section and noun.
    private func filled(_ sentence: String?, noun: ClassNoun, page: String = "Unit 3, Day 3") -> String? {
        return sentence?
            .replacingOccurrences(of: "{page}", with: page)
            .replacingOccurrences(of: "{nouns}", with: noun.plural)
            .replacingOccurrences(of: "{course}", with: "ICS3U")
            .replacingOccurrences(of: "{section}", with: "1")
    }

    /// `sentences` of the contract, for a front page that is locked.
    private func sentenceWhenLocked(_ change: String, page: String = "") throws -> String {
        let sentences: [String: [String: Any]] = try XCTUnwrap(rule()["sentences"] as? [String: [String: Any]])
        let forLocked: [String: String] = try XCTUnwrap(sentences[change]?["locked"] as? [String: String], change)
        return try XCTUnwrap(filled(forLocked["mac"], noun: .class, page: page), change)
    }

    /// `askedAgain.nowShows` of the contract: the whole answer once the front
    /// page has gone in.
    private func nowShows(_ className: String) throws -> String {
        let askedAgain: [String: Any] = try XCTUnwrap(rule()["askedAgain"] as? [String: Any])
        return try XCTUnwrap(askedAgain["nowShows"] as? String)
            .replacingOccurrences(of: "{class}", with: className)
    }

    /// `askedAgain.wouldShow` of the contract: the plan.
    private func wouldShow(_ className: String, insteadOf shown: String) throws -> String {
        let askedAgain: [String: Any] = try XCTUnwrap(rule()["askedAgain"] as? [String: Any])
        return try XCTUnwrap(askedAgain["wouldShow"] as? String)
            .replacingOccurrences(of: "{class}", with: className)
            .replacingOccurrences(of: "{shown}", with: shown)
    }

    // MARK: - Tests: the contract

    /// Every sentence of the contract, for each change.
    func testTheWordsAreTheContracts() throws {
        let rule: [String: Any] = try rule()
        XCTAssertEqual(rule["title"] as? String, FrontPageStillShows.Wording.title(class: "{class}"))
        XCTAssertEqual(rule["doneButton"] as? String, FrontPageStillShows.Wording.doneButton)
        XCTAssertEqual(rule["tryAgainButton"] as? String, FrontPageStillShows.Wording.tryAgainButton)
        let sentences: [String: [String: Any]] = try XCTUnwrap(rule["sentences"] as? [String: [String: Any]])
        let steps: [String: Any] = try XCTUnwrap(rule["steps"] as? [String: Any])
        let lockedSteps: [String: String] = try XCTUnwrap(steps["locked"] as? [String: String])
        let readOnlySteps: [String: String] = try XCTUnwrap(steps["readOnly"] as? [String: String])
        XCTAssertEqual(sentences.count, 7)
        for (name, said) in sentences {
            for noun in [ClassNoun.class, .meeting] {
                let change: FrontPageStillShows.Change = try XCTUnwrap(change(name, noun: noun), name)
                let forLocked: [String: String] = try XCTUnwrap(said["locked"] as? [String: String])
                XCTAssertEqual(
                    behind(change, .locked).paragraphsUnderTheTitle,
                    [filled(forLocked["mac"], noun: noun), lockedSteps["mac"]], name
                )
                XCTAssertEqual(
                    behind(change, .readOnly).paragraphsUnderTheTitle,
                    [filled(said["readOnly"] as? String, noun: noun), readOnlySteps["mac"]], name
                )
                XCTAssertEqual(
                    behind(change, .notTold).paragraphsUnderTheTitle.first,
                    filled(said["anyOther"] as? String, noun: noun), name
                )
            }
        }
    }

    /// Every Mac case of the contract, whole.
    func testEveryCaseSaysTheContractsWords() throws {
        var casesRun: Int = 0
        for each in try XCTUnwrap(rule()["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(each["change"] as? String)
            let noun: ClassNoun = each["nouns"] as? String == "meetings" ? .meeting : .class
            let page: String = each["page"] as? String ?? ""
            XCTAssertEqual(name == "onePublished", !page.isEmpty, "only one page published is named")
            guard let change = change(name, noun: noun, page: page), each["platform"] as? String != "windows" else {
                continue
            }
            casesRun += 1
            let problems: [String: UndoWriteProblem] = ["locked": .locked, "readOnly": .readOnly, "anyOther": .notTold]
            let cause: String = try XCTUnwrap(each["cause"] as? String)
            let said: FrontPageStillShows = behind(change, try XCTUnwrap(problems[cause], cause))
            XCTAssertEqual([said.title] + said.paragraphsUnderTheTitle, each["sheet"] as? [String], "\(name) \(cause)")
            XCTAssertEqual(said.asSentences, each["asAnAssistant"] as? String, "\(name) \(cause)")
        }
        XCTAssertEqual(casesRun, 10)
    }

    /// Every case of `askedAgain`, run whole: refused first, then the plan
    /// and the answer of the same thing asked for again, with the front page
    /// unlocked meanwhile or still locked (rulings 227.3 and 227.4).
    func testEveryAskedAgainCaseSaysTheContractsWords() async throws {
        let askedAgain: [String: Any] = try XCTUnwrap(rule()["askedAgain"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(askedAgain["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 3)
        for each in cases {
            let shown: String = try XCTUnwrap(each["shown"] as? String)
            let newClass: String = try XCTUnwrap(each["class"] as? String)
            let canBeWritten: Bool = try XCTUnwrap(each["canBeWritten"] as? Bool)
            let isAHide: Bool = each["change"] as? String == "oneHidden"
            for surface in [AssistToolRunner.Surface.local, .mcp] {
                let what: String = "\(surface) \(each)"
                let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
                roots.append(made.root)
                try AssistFixture.write(
                    page: "Unit 3, Day 1", publish: "true", date: "2026-09-08", body: "Body.", in: made.course
                )
                try AssistFixture.write(
                    page: "Unit 3, Day 3", publish: isAHide ? "true" : "false", date: "2026-09-14", body: "Body.",
                    in: made.course
                )
                try writeTheFrontPage(showing: shown, dated: isAHide ? "2026-09-14" : "2026-09-08", in: made.course)
                try lock(frontPage(of: made.course))
                let tool: String = isAHide ? "unpublish_pages" : "publish_pages"
                let asked: [String: Any] = ["pages": ["Unit 3, Day 3"]]
                let first: AssistToolOutcome = await AssistFixture.run(tool, with: asked, on: made.runner)
                let refusal: String = try XCTUnwrap(rule()["title"] as? String)
                    .replacingOccurrences(of: "{class}", with: shown) + howToUnlockIt
                XCTAssertTrue(first.summary.hasSuffix("\n\n" + refusal), "\(what): \(first.summary)")

                if canBeWritten {
                    try unlock(frontPage(of: made.course))
                }
                let plan: AssistToolOutcome = await AssistFixture.run("plan_" + tool, with: asked, on: made.runner)
                XCTAssertTrue(plan.isPlan, what)
                XCTAssertEqual(plan.forTheCard, each["plan"] as? String, what)
                let answer: AssistToolOutcome = await AssistFixture.run(tool, with: asked, on: made.runner)
                XCTAssertEqual(answer.summary, each["answer"] as? String ?? refusal, what)
                XCTAssertEqual(answer.detail, each["answer"] as? String ?? refusal, what)
                XCTAssertTrue(
                    try text(of: frontPage(of: made.course)).contains("![[\(canBeWritten ? newClass : shown)]]"), what
                )
            }
        }
    }

    /// The steps are the ones another change stopped by the front page gives,
    /// without their first sentence.
    func testTheStepsAreTheOnesOfASaveThatStopped() throws {
        let shared: [String: Any] = try WorkLeaseLivenessTests.sharedRules(
            ["undo", "savesOfSeveralPages", "aPageLockedOrReadOnly"]
        )
        let steps: [String: Any] = try XCTUnwrap(rule()["steps"] as? [String: Any])
        let assistants: [String: Any] = try XCTUnwrap(steps["asAnAssistant"] as? [String: Any])
        let sharedAssistants: [String: Any] = try XCTUnwrap(shared["asAnAssistant"] as? [String: Any])
        let first: [String: String] = [
            "locked": "The section’s front page is locked. ", "readOnly": "The section’s front page is read-only. ",
        ]
        for (ours, theirs) in [(steps, shared), (assistants, sharedAssistants)] {
            let whole: [String: [String: String]] = try XCTUnwrap(theirs["theFrontPage"] as? [String: [String: String]])
            for cause in ["locked", "readOnly"] {
                for (platform, step) in try XCTUnwrap(ours[cause] as? [String: String]) {
                    XCTAssertEqual((first[cause] ?? "") + step, whole[cause]?[platform], "\(cause) \(platform)")
                }
            }
        }
    }

    // MARK: - Tests: the menu

    /// Publish Pages…: the pages go out, the sheet is told the class the
    /// front page's own line names, and Try Again writes the front page alone
    /// and makes no second step.
    func testAPublishSaysTheFrontPageIsBehindAndTryAgainChangesOnlyThat() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let before: String = try text(of: frontPage(of: made.course))
        try lock(frontPage(of: made.course))
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner
        )
        XCTAssertEqual(outcome.summary, "Published 2 pages.")
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
        XCTAssertNil(outcome.saveStopped)
        XCTAssertEqual(behind.title, title)
        XCTAssertEqual(behind.paragraphsUnderTheTitle.first, "The pages were published, but the front page is locked.")
        XCTAssertTrue(try text(of: AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)).contains("publish: true"))
        XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "a locked page is never unlocked")
        let pages: [String: Data] = otherPages(of: made.course)
        XCTAssertEqual(try stepsOnTheList(), 1)

        let stillBehind: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind).stillBehind
        XCTAssertEqual(stillBehind, behind, "still locked, the same is said again")

        try unlock(frontPage(of: made.course))
        let now: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind).stillBehind
        XCTAssertNil(now)
        XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"))
        XCTAssertEqual(otherPages(of: made.course), pages, "Try Again wrote a page")
        XCTAssertEqual(try stepsOnTheList(), 1, "Try Again made a second step")

        UndoMaintainers.registerTheAppsFrontPage()
        let root: URL = made.root
        let undone: UndoOutcome = await UndoJournalLocation.theOneListOfATest().undoNewestAndRederive(
            resolveRoot: { (_: UndoWorkingFolder) -> URL? in return root }
        )
        guard case .undone = undone else {
            return XCTFail("\(undone)")
        }
        XCTAssertTrue(try text(of: AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)).contains("publish: false"))
        XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "Undo left the front page ahead")
    }

    /// One page, a whole unit, a class by its date, and a hide: each says
    /// what was really done.
    func testEachWayOfPublishingAndHidingSaysWhatWasDone() async throws {
        let ways: [(tool: String, arguments: [String: Any], sentence: String)] = [
            ("publish_pages", ["pages": ["Unit 1, Day 2"]],
             try sentenceWhenLocked("onePublished", page: "Unit 1, Day 2")),
            ("publish_pages", ["pages": ["Unit 1"]], try sentenceWhenLocked("severalPublished")),
            ("publish_class_on", ["date": "2026-09-14"],
             try sentenceWhenLocked("onePublished", page: "Unit 1, Day 3")),
        ]
        for way in ways {
            let made: AssistFixture.Made = try aSection(surface: .menu)
            try lock(frontPage(of: made.course))
            let outcome: AssistToolOutcome = await AssistFixture.run(way.tool, with: way.arguments, on: made.runner)
            let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, "\(way) \(outcome.summary)")
            XCTAssertEqual(behind.title, title)
            XCTAssertEqual(behind.paragraphsUnderTheTitle.first, way.sentence)
        }
    }

    /// One page of a unit was still hidden: the unit is published by that one
    /// page, which is the one named. MUST FAIL when the unit's own pages are
    /// counted in place of the ones that moved.
    func testAUnitWithOnePageLeftToPublishNamesThatPage() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-10", body: "Body.", in: made.course)
        try lock(frontPage(of: made.course))
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1"]], on: made.runner
        )
        XCTAssertEqual(
            outcome.frontPageStillShows?.paragraphsUnderTheTitle.first,
            try sentenceWhenLocked("onePublished", page: "Unit 1, Day 3")
        )
    }

    /// A class whose title on the site is not its file's name is named by its
    /// file, published by itself, in a unit, and when asked for again.
    func testTheOnePageIsNamedByItsFile() async throws {
        let sentence: String = try sentenceWhenLocked("onePublished", page: "Unit 1, Day 3")
        for asked in ["Unit 1, Day 3", "Unit 1"] {
            let made: AssistFixture.Made = try aSection(surface: .menu)
            try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-10", body: "Body.", in: made.course)
            let page: URL = AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)
            try text(of: page).replacingOccurrences(of: "title: Unit 1, Day 3", with: "title: Loops")
                .write(to: page, atomically: true, encoding: .utf8)
            try lock(frontPage(of: made.course))
            let first: AssistToolOutcome = await AssistFixture.run("publish_pages", with: ["pages": [asked]], on: made.runner)
            XCTAssertEqual(first.frontPageStillShows?.paragraphsUnderTheTitle.first, sentence, asked)
            let again: AssistToolOutcome = await AssistFixture.run(
                "publish_class_on", with: ["date": "2026-09-14"], on: made.runner
            )
            XCTAssertEqual(again.frontPageStillShows?.paragraphsUnderTheTitle.first, sentence, "\(asked), again")
        }
    }

    /// Hide Pages, one page and a whole unit.
    func testAHideSaysHidden() async throws {
        let ways: [(pages: [String], sentence: String)] = [
            (["Unit 1, Day 3"], "The page was hidden, but the front page is locked."),
            (["Unit 1"], "The pages were hidden, but the front page is locked."),
        ]
        for way in ways {
            let made: AssistFixture.Made = try aSection(surface: .menu)
            for number in 2...3 {
                try AssistFixture.write(
                    page: "Unit 1, Day \(number)", publish: "true", date: "2026-09-1\(number)", body: "Body.", in: made.course
                )
            }
            // A class of another unit stays, for the front page to follow.
            try AssistFixture.write(page: "Unit 2, Day 1", publish: "true", date: "2026-09-02", body: "Body.", in: made.course)
            try writeTheFrontPage(showing: "Unit 1, Day 3", dated: "2026-09-13", in: made.course)
            try lock(frontPage(of: made.course))
            let outcome: AssistToolOutcome = await AssistFixture.run(
                "unpublish_pages", with: ["pages": way.pages], on: made.runner
            )
            let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, "\(way) \(outcome.summary)")
            XCTAssertEqual(behind.title, "The section’s front page still shows “Unit 1, Day 3”.")
            XCTAssertEqual(behind.paragraphsUnderTheTitle.first, way.sentence)
        }
    }

    /// Not locked and still not changed: never said to be locked, and the
    /// likely cause is there (ruling 223.5). The folder it is in will take no
    /// change, which is no fault of the page.
    func testAnyOtherCauseIsNeverCalledLocked() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        try lock(frontPage(of: made.course).deletingLastPathComponent())
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner
        )
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
        XCTAssertEqual(behind.paragraphsUnderTheTitle, [
            "The pages were published, but the front page could not be changed.",
            "Likely cause: Another program, such as Obsidian or one that syncs your files, was using the page",
        ])
    }

    /// A page this teacher's own account may not change is read-only.
    func testAReadOnlyFrontPageSaysSo() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let page: URL = frontPage(of: made.course)
        try RollOverLastStepTests.setMyOwnAccess(to: page, "deny:write,delete")
        defer {
            try? RollOverLastStepTests.putRight(page)
        }
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner
        )
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
        XCTAssertEqual(
            behind.paragraphsUnderTheTitle.first, "The pages were published, but the front page is read-only."
        )
    }

    /// Nothing is said when the front page follows, or shows the right class
    /// already and only its date is behind.
    func testNothingIsSaidWhenTheFrontPageShowsTheRightClass() async throws {
        let follows: AssistFixture.Made = try aSection(surface: .menu)
        let followed: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: follows.runner
        )
        XCTAssertNil(followed.frontPageStillShows)
        XCTAssertTrue(try text(of: frontPage(of: follows.course)).contains("![[Unit 1, Day 2]]"))

        let ahead: AssistFixture.Made = try aSection(surface: .menu)
        try writeTheFrontPage(showing: "Unit 1, Day 2", dated: "2026-09-01", in: ahead.course)
        try lock(frontPage(of: ahead.course))
        let onlyTheDate: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: ahead.runner
        )
        XCTAssertNil(onlyTheDate.frontPageStillShows)
        XCTAssertEqual(onlyTheDate.summary, "Published 1 page.")
    }

    // MARK: - Tests: an assistant

    /// From an assistant: the answer, then the front page, to the model and
    /// the teacher alike; asked again it is never "already published" while
    /// the front page is behind; and once unlocked, asking again changes the
    /// front page and nothing else.
    func testAnAssistantSaysItAndAskingAgainTriesTheFrontPage() async throws {
        let surfaces: [AssistToolRunner.Surface] = [.local, .mcp]
        let asks: [[String]] = [["Unit 1, Day 2", "Unit 1, Day 3"], ["Unit 1"]]
        for surface in surfaces {
            for pages in asks {
                let what: String = "\(surface) \(pages)"
                let made: AssistFixture.Made = try aSection(surface: surface)
                let asked: [String: Any] = ["pages": pages]
                try lock(frontPage(of: made.course))
                let behind: String = title + " It is locked. To unlock it, select “index” in the section’s folder in the "
                    + "Finder, choose File ▸ Get Info, and clear the Locked checkbox. Then ask again."
                let first: AssistToolOutcome = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
                XCTAssertTrue(first.summary.hasSuffix("\n\n" + behind), "\(what): \(first.summary)")
                XCTAssertTrue(first.detail.hasSuffix("\n\n" + behind), "\(what): \(first.detail)")
                XCTAssertFalse(first.summary.contains("Nothing was changed."), what)
                XCTAssertNil(first.frontPageStillShows, what)
                let written: [String: Data] = otherPages(of: made.course)

                let again: AssistToolOutcome = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
                XCTAssertEqual(again.summary, behind, what)
                XCTAssertEqual(again.detail, behind, what)

                let plan: AssistToolOutcome = await AssistFixture.run("plan_publish_pages", with: asked, on: made.runner)
                XCTAssertTrue(plan.isPlan, "\(what): \(plan.summary)")
                XCTAssertEqual(plan.forTheCard, try wouldShow("Unit 1, Day 3", insteadOf: "Unit 1, Day 1"), what)

                try unlock(frontPage(of: made.course))
                let steps: Int = try stepsOnTheList()
                let planned: AssistToolOutcome = await AssistFixture.run("plan_publish_pages", with: asked, on: made.runner)
                XCTAssertTrue(planned.isPlan, what)
                XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"), "a plan wrote")

                let done: AssistToolOutcome = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
                XCTAssertEqual(done.summary, try nowShows("Unit 1, Day 3"), what)
                XCTAssertEqual(done.detail, try nowShows("Unit 1, Day 3"), what)
                XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"), what)
                XCTAssertEqual(otherPages(of: made.course), written, what)
                XCTAssertEqual(try stepsOnTheList(), steps, what)
            }
        }
    }

    /// Another program saved the one page published at the same moment, and
    /// the front page is locked: an assistant says both, first what became
    /// of the page, then, after a blank line, the front page.
    func testAnAssistantSaysAnotherProgramsChangeBeforeTheFrontPage() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aSection(surface: surface)
            try lock(frontPage(of: made.course))
            UndoUITestSeam.installIfAsked(
                arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, "Unit 1, Day 3.md"]
            )
            let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                return await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 3"]], on: made.runner)
            }
            let both: String = "Another change reached “Unit 1, Day 3” as it was published. "
                + "Open it in Obsidian to check it. "
                + "Likely cause: Obsidian, or a sync service such as iCloud Drive, saved the page at the same moment. "
                + "Also kept: “Unit 1, Day 3 (kept by Undo)”, the page as the other program saved it."
                + "\n\n" + title + " It is locked. To unlock it, select “index” in the section’s folder in the "
                + "Finder, choose File ▸ Get Info, and clear the Locked checkbox. Then ask again."
            XCTAssertTrue(outcome.summary.hasSuffix(" " + both), "\(surface): \(outcome.summary)")
            XCTAssertTrue(outcome.detail.hasSuffix("\n\n" + both), "\(surface): \(outcome.detail)")
            XCTAssertNil(outcome.anotherProgramChanged, "\(surface)")
            XCTAssertNil(outcome.frontPageStillShows, "\(surface)")
        }
    }

    // MARK: - Tests: a front page nothing left behind

    /// Unit 1, Days 1 to 3 published ahead, Day 4 hidden, and today's class,
    /// Day 2, on the front page, as Show on Front Page leaves it.
    private func aTermPublishedAhead(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try aSection(surface: surface)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", date: "2026-09-10", body: "Body.", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 3", publish: "true", date: "2026-09-14", body: "Body.", in: made.course)
        try AssistFixture.write(page: "Unit 2, Day 1", publish: "false", date: "2026-09-16", body: "Body.", in: made.course)
        try writeTheFrontPage(showing: "Unit 1, Day 2", dated: "2026-09-10", in: made.course)
        return made
    }

    /// Asked for what is done already, with no front page refused before:
    /// that is the whole answer, and the front page stays on today's class,
    /// from an assistant and from the menu. MUST FAIL when the front page is
    /// tried whenever it shows another class than the newest.
    func testAskingForWhatIsDoneLeavesTheFrontPageOnTodaysClass() async throws {
        let surfaces: [AssistToolRunner.Surface] = [.local, .mcp, .menu]
        let asks: [(tool: String, arguments: [String: Any])] = [
            ("publish_pages", ["pages": ["Unit 1, Day 3"]]),
            ("publish_pages", ["pages": ["Unit 1"]]),
            ("publish_class_on", ["date": "2026-09-14"]),
            ("unpublish_pages", ["pages": ["Unit 2, Day 1"]]),
            ("unpublish_pages", ["pages": ["Unit 2"]]),
        ]
        for surface in surfaces {
            for ask in asks {
                let what: String = "\(surface) \(ask)"
                let made: AssistFixture.Made = try aTermPublishedAhead(surface: surface)
                let before: String = try text(of: frontPage(of: made.course))
                let planned: AssistToolOutcome = await AssistFixture.run(
                    "plan_" + ask.tool, with: ask.arguments, on: made.runner
                )
                XCTAssertFalse(planned.forTheCard.contains("still shows"), "\(what): \(planned.forTheCard)")
                if ask.tool != "publish_class_on" {
                    XCTAssertFalse(planned.isPlan, "\(what): a card to agree to, with nothing to do")
                }
                let done: AssistToolOutcome = await AssistFixture.run(ask.tool, with: ask.arguments, on: made.runner)
                XCTAssertTrue(done.summary.contains("already"), "\(what): \(done.summary)")
                XCTAssertFalse(done.summary.contains("front page"), "\(what): \(done.summary)")
                XCTAssertNil(done.frontPageStillShows, what)
                XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "\(what): the front page moved")
            }
        }
    }

    /// The front page was refused, and the teacher has since put another
    /// class on it: that class is hers, and it is not moved.
    func testAFrontPageTheTeacherHasSinceChangedIsNotMoved() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp, .menu] {
            let made: AssistFixture.Made = try aSection(surface: surface)
            try lock(frontPage(of: made.course))
            _ = await AssistFixture.run(
                "publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner
            )
            try unlock(frontPage(of: made.course))
            try writeTheFrontPage(showing: "Unit 1, Day 2", dated: "2026-09-10", in: made.course)
            let before: String = try text(of: frontPage(of: made.course))
            let done: AssistToolOutcome = await AssistFixture.run(
                "publish_class_on", with: ["date": "2026-09-14"], on: made.runner
            )
            XCTAssertTrue(done.summary.contains("already"), "\(surface): \(done.summary)")
            XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "\(surface)")
        }
    }

    /// Publish Class for a Date, where the front page was refused: its plan
    /// says what the front page would show, in the menu's own sheet too and
    /// with no table there, and asking again puts it right and says so.
    func testAClassForADateAskedForAgainTriesTheFrontPage() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp, .menu] {
            let made: AssistFixture.Made = try aSection(surface: surface)
            let asked: [String: Any] = ["date": "2026-09-14"]
            try lock(frontPage(of: made.course))
            _ = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            let plan: AssistToolOutcome = await AssistFixture.run("plan_publish_class_on", with: asked, on: made.runner)
            XCTAssertTrue(plan.isPlan, "\(surface)")
            XCTAssertEqual(plan.forTheCard, try wouldShow("Unit 1, Day 3", insteadOf: "Unit 1, Day 1"), "\(surface)")
            XCTAssertNil(plan.planTable, "\(surface)")
            let refused: AssistToolOutcome = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            if surface == .menu {
                XCTAssertEqual(
                    refused.frontPageStillShows?.paragraphsUnderTheTitle.first,
                    try sentenceWhenLocked("onePublished", page: "Unit 1, Day 3")
                )
            } else {
                XCTAssertEqual(refused.summary, title + howToUnlockIt, "\(surface)")
            }
            try unlock(frontPage(of: made.course))
            let done: AssistToolOutcome = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            XCTAssertEqual(done.summary, try nowShows("Unit 1, Day 3"), "\(surface)")
            XCTAssertEqual(done.detail, try nowShows("Unit 1, Day 3"), "\(surface)")
            XCTAssertNil(done.frontPageStillShows, "\(surface)")
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"), "\(surface)")
        }
    }

    /// Try Again in the sheet, once the front page is unlocked. After Publish
    /// Class for a Date asked for again, with nothing else to change, the
    /// answer is what the front page shows now, never "already published";
    /// after a first publish it is that publish's own; and put right by hand
    /// meanwhile, "already" stays.
    func testTryAgainThatWorksEndsOnTheRightAnswer() async throws {
        let asked: [String: Any] = ["date": "2026-09-14"]
        for way in ["the first time", "asked again", "put right by hand"] {
            let made: AssistFixture.Made = try aSection(surface: .menu)
            try lock(frontPage(of: made.course))
            var outcome: AssistToolOutcome = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            let firstAnswer: String = outcome.summary
            if way != "the first time" {
                outcome = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            }
            let sheet: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .publishClass, course: made.course, sectionNumber: 1, title: "", item: .publishClassForADate
            )
            sheet.show(finished: outcome)
            // Still locked, then unlocked.
            for isUnlocked in [false, true] {
                let behind: FrontPageStillShows = try XCTUnwrap(sheet.stoppedChange?.frontPage, way)
                if isUnlocked {
                    try unlock(frontPage(of: made.course))
                    if way == "put right by hand" {
                        try writeTheFrontPage(showing: "Unit 1, Day 3", dated: "2026-09-14", in: made.course)
                    }
                }
                await sheet.tryTheFrontPageAgain(behind) {
                    return await made.runner.tryTheFrontPageAgain(behind)
                }
            }
            XCTAssertNil(sheet.stoppedChange, way)
            XCTAssertEqual(sheet.stage, .finished, way)
            var answer: String = firstAnswer
            if way == "asked again" {
                answer = try nowShows("Unit 1, Day 3")
            } else if way == "put right by hand" {
                answer = AssistWording.alreadyPublishedOne
            }
            XCTAssertEqual(sheet.body, answer, way)
        }
    }

    /// The front page was refused, and somebody has put the right class on it
    /// since: nothing was left to change, so the ordinary plan and the
    /// ordinary answer are given, from every surface.
    func testAFrontPagePutRightByHandGetsTheOrdinaryAnswer() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp, .menu] {
            let made: AssistFixture.Made = try aSection(surface: surface)
            let asked: [String: Any] = ["date": "2026-09-14"]
            try lock(frontPage(of: made.course))
            _ = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            try unlock(frontPage(of: made.course))
            try writeTheFrontPage(showing: "Unit 1, Day 3", dated: "2026-09-14", in: made.course)
            let plan: AssistToolOutcome = await AssistFixture.run("plan_publish_class_on", with: asked, on: made.runner)
            XCTAssertFalse(plan.forTheCard.contains("front page"), "\(surface): \(plan.forTheCard)")
            XCTAssertEqual(plan.planTable != nil, surface == .menu, "\(surface)")
            let done: AssistToolOutcome = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            XCTAssertEqual(done.summary, AssistWording.alreadyPublishedOne, "\(surface)")
        }
    }

    /// Publish Pages from the menu keeps its own answer before anything is
    /// agreed to: only Publish Class for a Date plans the front page there.
    func testPublishPagesFromTheMenuStillSaysAlreadyPublished() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let asked: [String: Any] = ["pages": ["Unit 1, Day 3"]]
        try lock(frontPage(of: made.course))
        _ = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
        let plan: AssistToolOutcome = await AssistFixture.run("plan_publish_pages", with: asked, on: made.runner)
        XCTAssertFalse(plan.isPlan)
        XCTAssertEqual(plan.summary, AssistWording.alreadyPublishedOne)
    }

    // MARK: - Tests: Re-date Classes, Roll Over and Get Ready (ruling 223.4)

    private let howToUnlockIt: String = " It is locked. To unlock it, select “index” in the section’s folder in the "
        + "Finder, choose File ▸ Get Info, and clear the Locked checkbox. Then ask again."

    /// Four published classes and two class dates, so a re-date hides Days 3
    /// and 4, with Day 4 on the front page. It is on a website of last year.
    private func aSectionToReDate(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(
            withMarker: true, surface: surface, for: self
        )
        roots.append(made.root)
        try UndoRolloverStepTests.lastYear.write(
            to: made.root.appendingPathComponent(UndoRolloverStepTests.markerPath), atomically: true, encoding: .utf8
        )
        for number in 1...4 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: "true", date: "2025-09-1\(number)", body: "Body.", in: made.course
            )
        }
        try writeTheFrontPage(showing: "Unit 1, Day 4", dated: "2025-09-14", in: made.course)
        return made
    }

    /// Runs Re-date Classes… or Roll Over… as the menu's sheet does.
    private func reDate(_ made: AssistFixture.Made, rolling: Bool) async -> AssistToolOutcome {
        if rolling {
            return await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
            )
        }
        return await made.runner.run(call: SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false))
    }

    /// Undo from the Edit menu, front page and all.
    private func undoTheNewest(in made: AssistFixture.Made) async throws {
        UndoMaintainers.registerTheAppsFrontPage()
        let root: URL = made.root
        let undone: UndoOutcome = await UndoJournalLocation.theOneListOfATest().undoNewestAndRederive(
            resolveRoot: { (_: UndoWorkingFolder) -> URL? in return root }
        )
        guard case .undone = undone else {
            return XCTFail("\(undone)")
        }
    }

    /// From the menu: each says its own change, over the answer it gives
    /// anyway (what became of the website, for Roll Over); Try Again writes
    /// the front page alone and makes no second step; Undo puts it back.
    func testAReDateAndARolloverEachSayTheirOwnChange() async throws {
        let ways: [(rolling: Bool, sentence: String)] = [
            (false, "The classes were re-dated, but the front page is locked."),
            (true, "ICS3U Section 1 was rolled over, but the front page is locked."),
        ]
        for way in ways {
            let follows: AssistToolOutcome = await reDate(try aSectionToReDate(surface: .menu), rolling: way.rolling)
            XCTAssertNil(follows.frontPageStillShows)

            let made: AssistFixture.Made = try aSectionToReDate(surface: .menu)
            let before: String = try text(of: frontPage(of: made.course))
            let stepsBefore: Int = try stepsOnTheList()
            try lock(frontPage(of: made.course))
            let outcome: AssistToolOutcome = await reDate(made, rolling: way.rolling)
            let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
            XCTAssertEqual(behind.title, "The section’s front page still shows “Unit 1, Day 4”.")
            XCTAssertEqual(behind.paragraphsUnderTheTitle.first, way.sentence)
            XCTAssertEqual(outcome.summary, follows.summary, "the change's own answer is not all there")
            XCTAssertEqual(outcome.summary.contains("website"), way.rolling, "the website is lost: \(outcome.summary)")
            XCTAssertEqual(try stepsOnTheList(), stepsBefore + 1)
            let sheet: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: way.rolling ? .rollOver : .reDateClasses, course: made.course, sectionNumber: 1, title: "",
                item: way.rolling ? .rollOverToANewYear : .reDateClasses
            )
            sheet.show(finished: outcome)
            XCTAssertEqual(sheet.stage, .finished)
            XCTAssertEqual(sheet.body, follows.summary)
            XCTAssertEqual(sheet.stoppedChange?.closesItsSheet, false)

            let pages: [String: Data] = otherPages(of: made.course)
            let stillBehind: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind).stillBehind
            XCTAssertEqual(stillBehind, behind)
            try unlock(frontPage(of: made.course))
            let now: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind).stillBehind
            XCTAssertNil(now)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 2]]"))
            XCTAssertEqual(otherPages(of: made.course), pages, "Try Again wrote a page")
            XCTAssertEqual(try stepsOnTheList(), stepsBefore + 1, "Try Again made a second step")

            try await undoTheNewest(in: made)
            XCTAssertTrue(try text(of: AssistFixture.pageURL(of: "Unit 1, Day 4", in: made.course)).contains("publish: true"))
            XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "Undo left the front page ahead")
        }
    }

    /// The folder will take no change, which is no fault of the page: never
    /// said to be locked.
    func testAReDateAndARolloverStoppedByAnotherCauseAreNeverCalledLocked() async throws {
        let ways: [(rolling: Bool, sentence: String)] = [
            (false, "The classes were re-dated, but the front page could not be changed."),
            (true, "ICS3U Section 1 was rolled over, but the front page could not be changed."),
        ]
        for way in ways {
            let made: AssistFixture.Made = try aSectionToReDate(surface: .menu)
            try lock(frontPage(of: made.course).deletingLastPathComponent())
            let outcome: AssistToolOutcome = await reDate(made, rolling: way.rolling)
            let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
            XCTAssertEqual(behind.paragraphsUnderTheTitle, [
                way.sentence,
                "Likely cause: Another program, such as Obsidian or one that syncs your files, was using the page",
            ])
        }
    }

    /// Re-date Classes left the front page behind and Done was pressed; Roll
    /// Over, chosen next in the same window, finds the dates right and
    /// changes the website. Still locked, it says so over the website's
    /// answer; unlocked, the front page follows and joins the re-date, which
    /// is what Undo takes it back with.
    func testARollOverWithTheDatesRightTriesTheFrontPageLeftBehind() async throws {
        let made: AssistFixture.Made = try aSectionToReDate(surface: .menu)
        let before: String = try text(of: frontPage(of: made.course))
        try lock(frontPage(of: made.course))
        let reDated: AssistToolOutcome = await reDate(made, rolling: false)
        XCTAssertNotNil(reDated.frontPageStillShows)
        let steps: Int = try stepsOnTheList()

        let outcome: AssistToolOutcome = await reDate(made, rolling: true)
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
        XCTAssertEqual(behind.title, "The section’s front page still shows “Unit 1, Day 4”.")
        XCTAssertEqual(
            behind.paragraphsUnderTheTitle.first, "ICS3U Section 1 was rolled over, but the front page is locked."
        )
        XCTAssertTrue(outcome.summary.contains("website"), "the website is lost: \(outcome.summary)")
        XCTAssertEqual(try stepsOnTheList(), steps + 1)

        let second: AssistFixture.Made = try aSectionToReDate(surface: .menu)
        try lock(frontPage(of: second.course))
        _ = await reDate(second, rolling: false)
        try unlock(frontPage(of: second.course))
        let stepsBefore: Int = try stepsOnTheList()
        let followed: AssistToolOutcome = await reDate(second, rolling: true)
        XCTAssertNil(followed.frontPageStillShows)
        XCTAssertEqual(followed.summary, outcome.summary)
        XCTAssertTrue(try text(of: frontPage(of: second.course)).contains("![[Unit 1, Day 2]]"))
        XCTAssertEqual(try stepsOnTheList(), stepsBefore + 1, "the front page made a step of its own")

        try await undoTheNewest(in: second)
        XCTAssertTrue(
            try text(of: frontPage(of: second.course)).contains("![[Unit 1, Day 2]]"), "the classes are still re-dated"
        )
        try await undoTheNewest(in: second)
        XCTAssertEqual(try text(of: frontPage(of: second.course)), before, "Undo left the front page ahead")
    }

    /// An assistant's rollover asked for again and refused changes nothing,
    /// the front page included; once it can be made, the front page follows.
    func testAnAssistantsRefusedRolloverLeavesTheFrontPageAlone() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aSectionToReDate(surface: surface)
            try lock(frontPage(of: made.course))
            _ = await AssistFixture.run("re_date_classes", with: ["rollover": "yes"], on: made.runner)
            try unlock(frontPage(of: made.course))
            let before: String = try text(of: frontPage(of: made.course))
            try RollOverFromTheMenuTests.writePublishedRecord(in: made.course)
            let record: URL = PublishedPagesRecord.folderURL(courseDirectory: made.course.directoryURL, section: 1)
            try lock(record)

            let answer: [String: Any] = ["rollover": "yes", "website": "same"]
            let refused: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: answer, on: made.runner)
            XCTAssertEqual(refused.summary, AssistWording.rolloverCouldNotUpdateThePublishedPagesRecord, "\(surface)")
            XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "\(surface): the front page was changed")

            try unlock(record)
            let done: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: answer, on: made.runner)
            XCTAssertTrue(done.summary.contains("website"), "\(surface): \(done.summary)")
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 2]]"), "\(surface)")
        }
    }

    /// A club's meetings were re-dated.
    func testAClubReadsMeetings() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        roots.append(made.root)
        try AssistFixture.setClubNaming(.meeting, in: made.course)
        try SectionTimetableStore.applyRememberTimetable(try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10", "2026-09-14", "2026-09-16"], source: "timetable.xlsx, block H",
            forSection: 1, in: made.course
        ))
        for number in 1...4 {
            try AssistFixture.write(
                page: "Week \(number)", publish: "true", date: "2025-09-1\(number)", body: "Body.", in: made.course
            )
        }
        try writeTheFrontPage(showing: "Week 1", dated: "2025-09-11", in: made.course)
        try lock(frontPage(of: made.course))
        let outcome: AssistToolOutcome = await reDate(made, rolling: false)
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows, outcome.summary)
        XCTAssertEqual(behind.title, "The section’s front page still shows “Week 1”.")
        XCTAssertEqual(behind.paragraphsUnderTheTitle.first, "The meetings were re-dated, but the front page is locked.")
    }

    /// From an assistant, a re-date: under its answer; asked again, the
    /// front page is tried before "already"; once unlocked it follows.
    func testAnAssistantsReDateAskedAgainTriesTheFrontPage() async throws {
        let behind: String = "The section’s front page still shows “Unit 1, Day 4”."
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aSectionToReDate(surface: surface)
            try lock(frontPage(of: made.course))
            let first: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            XCTAssertTrue(first.summary.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(first.summary)")
            XCTAssertTrue(first.detail.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(first.detail)")
            let pages: [String: Data] = otherPages(of: made.course)
            let steps: Int = try stepsOnTheList()

            let plan: AssistToolOutcome = await AssistFixture.run("plan_re_date_classes", with: [:], on: made.runner)
            XCTAssertTrue(plan.isPlan, "\(surface): \(plan.summary)")
            XCTAssertEqual(plan.forTheCard, try wouldShow("Unit 1, Day 2", insteadOf: "Unit 1, Day 4"), "\(surface)")
            let again: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            XCTAssertEqual(again.summary, behind + howToUnlockIt, "\(surface)")
            XCTAssertEqual(again.detail, behind + howToUnlockIt, "\(surface)")

            try unlock(frontPage(of: made.course))
            let done: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            XCTAssertEqual(done.summary, try nowShows("Unit 1, Day 2"), "\(surface)")
            XCTAssertEqual(done.detail, try nowShows("Unit 1, Day 2"), "\(surface)")
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 2]]"), "\(surface)")
            XCTAssertEqual(otherPages(of: made.course), pages, "\(surface)")
            XCTAssertEqual(try stepsOnTheList(), steps, "\(surface)")
        }
    }

    /// From an assistant, a rollover: the website is asked about or settled
    /// in every answer, and the front page is said after it. The answer to
    /// the website question tries the front page too.
    func testAnAssistantsRolloverSaysTheWebsiteAndTheFrontPage() async throws {
        let behind: String = "The section’s front page still shows “Unit 1, Day 4”."
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aSectionToReDate(surface: surface)
            try lock(frontPage(of: made.course))
            let first: AssistToolOutcome = await AssistFixture.run(
                "re_date_classes", with: ["rollover": "yes"], on: made.runner
            )
            XCTAssertTrue(first.summary.contains(AssistCardCommand.rollOverOntoANewWebsite), "\(surface): \(first.summary)")
            XCTAssertTrue(first.summary.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(first.summary)")

            let answer: [String: Any] = ["rollover": "yes", "website": "same"]
            let plan: AssistToolOutcome = await AssistFixture.run("plan_re_date_classes", with: answer, on: made.runner)
            XCTAssertTrue(plan.isPlan, "\(surface)")
            XCTAssertEqual(
                plan.forTheCard,
                try wouldShow("Unit 1, Day 2", insteadOf: "Unit 1, Day 4")
                    + "\n\nKeep deploying this section to the old website.",
                "\(surface)"
            )

            let second: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: answer, on: made.runner)
            XCTAssertTrue(second.summary.contains("website"), "\(surface): the website is lost: \(second.summary)")
            XCTAssertTrue(second.summary.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(second.summary)")
            XCTAssertFalse(second.summary.contains("already on the day"), "\(surface): \(second.summary)")
            XCTAssertFalse(second.detail.contains("already on the day"), "\(surface): \(second.detail)")

            try unlock(frontPage(of: made.course))
            let third: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: answer, on: made.runner)
            XCTAssertTrue(third.summary.contains("website"), "\(surface): the website is lost: \(third.summary)")
            for said in [third.summary, third.detail] {
                XCTAssertTrue(said.hasSuffix("\n\n" + (try nowShows("Unit 1, Day 2"))), "\(surface): \(said)")
                XCTAssertFalse(said.contains("already on the day"), "\(surface): \(said)")
            }
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 2]]"), "\(surface)")
        }
    }

    /// Days 1 to 3 published, and Day 3 on the front page.
    private func aYearToGetReady(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try aSection(surface: surface)
        for number in 2...3 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: "true", date: "2026-09-1\(number)", body: "Body.", in: made.course
            )
        }
        try writeTheFrontPage(showing: "Unit 1, Day 3", dated: "2026-09-13", in: made.course)
        return made
    }

    private func getReady(
        _ made: AssistFixture.Made, verbs: SectionVerbs? = nil, windowHasClosed: Bool = false
    ) async -> StartOfYearSheetModel {
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            windowsVerbs: { return verbs },
            scheduledDeploy: { (_: Course, _: Int, _: URL) in return nil }
        )
        model.load()
        if windowHasClosed {
            model.theSheetWentAway()
        }
        await model.goAhead()
        return model
    }

    /// Get Ready's sheet: done, with the front page over the answer; Try
    /// Again writes the front page alone, starts a running preview again once
    /// it was written, and makes no second step; Undo puts it back.
    func testGetReadySaysTheFrontPageIsBehindAndTryAgainChangesOnlyThat() async throws {
        let made: AssistFixture.Made = try aYearToGetReady(surface: .mcp)
        FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1, running: true)
        let before: String = try text(of: frontPage(of: made.course))
        try lock(frontPage(of: made.course))
        let model: StartOfYearSheetModel = await getReady(made)
        guard case .done = model.stage else {
            return XCTFail("not done: \(model.stage)")
        }
        let first: StoppedChange = try XCTUnwrap(model.stoppedChange)
        XCTAssertEqual(first.title, "The section’s front page still shows “Unit 1, Day 3”.")
        XCTAssertEqual(
            first.paragraphs.first, "ICS3U Section 1 is ready for the start of the year, but the front page is locked."
        )
        let pages: [String: Data] = otherPages(of: made.course)
        XCTAssertEqual(try stepsOnTheList(), 1)

        await model.tryAgain()
        let second: StoppedChange = try XCTUnwrap(model.stoppedChange, "still locked, the same is said again")
        XCTAssertNotEqual(second, first)
        XCTAssertEqual(second.frontPage, first.frontPage)
        XCTAssertEqual(FakePreview.shared.events, ["stop-begins", "stop-ends", "start"], "nothing new to show")

        try unlock(frontPage(of: made.course))
        await model.tryAgain()
        XCTAssertNil(model.stoppedChange)
        guard case .done = model.stage else {
            return XCTFail("the answer is gone: \(model.stage)")
        }
        XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"))
        XCTAssertEqual(otherPages(of: made.course), pages, "Try Again wrote a page")
        XCTAssertEqual(try stepsOnTheList(), 1, "Try Again made a second step")
        XCTAssertEqual(
            FakePreview.shared.events, ["stop-begins", "stop-ends", "start", "stop-begins", "stop-ends", "start"]
        )

        try await undoTheNewest(in: made)
        XCTAssertTrue(try text(of: AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)).contains("publish: true"))
        XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "Undo left the front page ahead")
    }

    /// Try Again while a folder is being renamed, the course is being
    /// deployed or a backup of it is being saved: the front page follows, and
    /// the running preview, which could not start again, is not stopped.
    func testTryAgainLeavesThePreviewRunningWhileItCouldNotStartAgain() async throws {
        for underWay in ["a folder rename", "a deploy", "a copy"] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: .mcp)
            FakePreview.shared.register(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1, running: true)
            try lock(frontPage(of: made.course))
            let model: StartOfYearSheetModel = await getReady(made)
            XCTAssertNotNil(model.stoppedChange, underWay)
            let events: [String] = FakePreview.shared.events
            try unlock(frontPage(of: made.course))

            switch underWay {
            case "a folder rename":
                XCTAssertNotNil(CourseActivity.beginFolderRename(folderPath: made.root.path, courseCode: "ICS3U"))
            case "a deploy":
                CourseActivity.beginPublish(folderPath: made.root.path, courseCode: "ICS3U", sectionNumber: 1)
            default:
                CourseActivity.beginCopy(folderPath: made.root.path, courseCode: "ICS3U")
            }
            await model.tryAgain()
            XCTAssertNil(model.stoppedChange, underWay)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"), underWay)
            XCTAssertEqual(FakePreview.shared.events, events, "\(underWay): the preview was stopped")
            CourseActivity.reset()
        }
    }

    /// The window remembers a front page Get Ready was refused, so its next
    /// command tries it; and forgets it once Try Again has put it right.
    func testTheWindowRemembersTheFrontPageGetReadyLeftBehind() async throws {
        let firstDay: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        for triedAgain in [false, true] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: .menu)
            let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: made.siteWork)
            let behind: String = try text(of: frontPage(of: made.course))
            try lock(frontPage(of: made.course))
            let model: StartOfYearSheetModel = await getReady(made, verbs: verbs)
            XCTAssertNotNil(model.stoppedChange)
            try unlock(frontPage(of: made.course))
            if triedAgain {
                await model.tryAgain()
                XCTAssertNil(model.stoppedChange)
                // The teacher then puts the later class back on it herself.
                try behind.write(to: frontPage(of: made.course), atomically: true, encoding: .utf8)
            }
            let said: AssistToolOutcome = await verbs.perform(
                SectionVerbs.publishClass(course: "ICS3U", section: 1, on: firstDay, planning: false),
                item: .publishClassForADate, courseCode: "ICS3U", sectionNumber: 1
            )
            let answer: String = triedAgain ? AssistWording.alreadyPublishedOne : try nowShows("Unit 1, Day 1")
            XCTAssertEqual(said.summary, answer)
            let shown: String = triedAgain ? "![[Unit 1, Day 3]]" : "![[Unit 1, Day 1]]"
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains(shown), "tried again: \(triedAgain)")
        }
    }

    /// The sheet the sidebar opens is given its own window's commands.
    func testTheSidebarGivesGetReadyItsWindowsCommands() throws {
        let sidebar: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/SidebarView.swift"
        ))
        let sheet: Range<String.Index> = try XCTUnwrap(sidebar.range(of: "StartOfYearSheetModel("))
        let next: Range<String.Index> = try XCTUnwrap(sidebar.range(of: ".sheet(item: $scheduleRequest)"))
        XCTAssertTrue(
            sidebar[sheet.lowerBound..<next.lowerBound].contains("windowsVerbs: { return workspace.sectionVerbs() }")
        )
    }

    /// Any other cause; and with the first class hidden there is no class
    /// for the front page to show, so nothing is said.
    func testGetReadySaysAnyOtherCauseAndNothingWithNoClassToShow() async throws {
        let made: AssistFixture.Made = try aYearToGetReady(surface: .mcp)
        try lock(frontPage(of: made.course).deletingLastPathComponent())
        let model: StartOfYearSheetModel = await getReady(made)
        XCTAssertEqual(model.stoppedChange?.paragraphs, [
            "ICS3U Section 1 is ready for the start of the year, but the front page could not be changed.",
            "Likely cause: Another program, such as Obsidian or one that syncs your files, was using the page",
        ])

        let noClass: AssistFixture.Made = try aYearToGetReady(surface: .mcp)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", date: "2026-09-08", body: "Body.", in: noClass.course)
        try lock(frontPage(of: noClass.course))
        let quiet: StartOfYearSheetModel = await getReady(noClass)
        guard case .done = quiet.stage else {
            return XCTFail("not done: \(quiet.stage)")
        }
        XCTAssertNil(quiet.stoppedChange)
    }

    /// The trail says that nothing was changed only when nothing was: not
    /// where Get Ready asked for again changed the front page.
    func testTheTrailDoesNotSayNothingWasChangedWhenTheFrontPageWas() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: surface)
            try lock(frontPage(of: made.course))
            let source: String = surface == .mcp ? "mcp" : "assistant"
            let line: String = ActivityTrail.startOfYearNotDoneLine(source: source, reason: "nothingToDo")
            var linesExpected: Int = 0
            for step in ["made ready", "still refused", "changed", "nothing left"] {
                if step == "changed" {
                    try unlock(frontPage(of: made.course))
                }
                let planned: AssistToolOutcome = await AssistFixture.run(
                    "plan_prepare_for_start_of_year", with: [:], on: made.runner
                )
                var code: String = StartOfYearPlanner.planCode(in: planned.detail) ?? ""
                if code.isEmpty {
                    guard case .success(let plan) = StartOfYearPlanner.plan(
                        forSection: 1, in: made.course, workspaceURL: made.root, today: made.runner.today,
                        scheduledDeploy: nil
                    ) else {
                        return XCTFail("\(surface) \(step): no plan")
                    }
                    code = plan.fingerprint
                }
                _ = await AssistFixture.run("prepare_for_start_of_year", with: ["planCode": code], on: made.runner)
                if step == "still refused" || step == "nothing left" {
                    linesExpected += 1
                }
                let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
                XCTAssertEqual(
                    trail.components(separatedBy: line).count - 1, linesExpected, "\(surface) \(step): \(trail)"
                )
            }
        }
    }

    /// From an assistant: under the answer; asked again, its plan carries a
    /// code, and the front page is tried before "nothing to do".
    func testAnAssistantsGetReadyAskedAgainTriesTheFrontPage() async throws {
        let behind: String = "The section’s front page still shows “Unit 1, Day 3”."
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: surface)
            try lock(frontPage(of: made.course))
            let planned: AssistToolOutcome = await AssistFixture.run("plan_prepare_for_start_of_year", with: [:], on: made.runner)
            let code: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: planned.detail))
            let first: AssistToolOutcome = await AssistFixture.run(
                "prepare_for_start_of_year", with: ["planCode": code], on: made.runner
            )
            XCTAssertTrue(first.summary.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(first.summary)")
            XCTAssertTrue(first.detail.hasSuffix("\n\n" + behind + howToUnlockIt), "\(surface): \(first.detail)")
            let steps: Int = try stepsOnTheList()

            let plan: AssistToolOutcome = await AssistFixture.run("plan_prepare_for_start_of_year", with: [:], on: made.runner)
            XCTAssertTrue(plan.isPlan, "\(surface): \(plan.summary)")
            XCTAssertEqual(
                plan.forTheCard, try wouldShow("Unit 1, Day 1", insteadOf: "Unit 1, Day 3"),
                "\(surface): the teacher's card is the sentence alone"
            )
            let secondCode: String = try XCTUnwrap(StartOfYearPlanner.planCode(in: plan.detail), "\(surface): no code")
            let again: AssistToolOutcome = await AssistFixture.run(
                "prepare_for_start_of_year", with: ["planCode": secondCode], on: made.runner
            )
            XCTAssertEqual(again.summary, behind + howToUnlockIt, "\(surface)")

            try unlock(frontPage(of: made.course))
            let done: AssistToolOutcome = await AssistFixture.run(
                "prepare_for_start_of_year", with: ["planCode": secondCode], on: made.runner
            )
            XCTAssertEqual(done.summary, try nowShows("Unit 1, Day 1"), "\(surface)")
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"), "\(surface)")
            XCTAssertEqual(try stepsOnTheList(), steps, "\(surface)")
        }
    }

    // MARK: - Tests: Deploy

    /// Every Mac case of `atDeploy`, whole, with its buttons: Cancel in place
    /// of Done, and the sheet goes with it.
    func testAtDeployTheContractsWordsAndButtons() throws {
        let atDeploy: [String: Any] = try XCTUnwrap(rule()["atDeploy"] as? [String: Any])
        XCTAssertEqual(atDeploy["cancelButton"] as? String, FrontPageStillShows.Wording.cancelButton)
        var casesRun: Int = 0
        for each in try XCTUnwrap(atDeploy["cases"] as? [[String: Any]]) where each["platform"] as? String != "windows" {
            let name: String = try XCTUnwrap(each["change"] as? String)
            XCTAssertEqual(each["cause"] as? String, "locked")
            let said: StoppedChange = StoppedChange(holdingTheDeploy: FrontPageStillShows(
                change: try XCTUnwrap(change(name)), stillShows: try XCTUnwrap(each["shows"] as? String),
                problem: .locked, courseCode: "ICS3U", sectionNumber: 1
            ))
            XCTAssertEqual([said.title] + said.paragraphs, each["sheet"] as? [String], name)
            XCTAssertEqual([said.leaveButton, said.tryAgainButton], each["buttons"] as? [String], name)
            XCTAssertTrue(said.closesItsSheet, name)
            casesRun += 1
        }
        XCTAssertEqual(casesRun, 2)
        XCTAssertFalse(StoppedChange(behind(.severalPublished, .locked)).closesItsSheet, "Publish Pages… lost its answer")
    }

    /// Looked at again: still behind only while the page
    /// shows the class it named and that is not the newest visible one.
    func testAFrontPageLeftBehindIsLookedAtAgain() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let left: FrontPageStillShows = FrontPageStillShows(
            change: .hidden(isSeveral: false), stillShows: "Unit 1, Day 1", problem: .locked,
            courseCode: "ICS3U", sectionNumber: 1
        )
        XCTAssertEqual(SectionIndexPointer.lookAgain(at: left, in: made.course), .noLongerBehind, "the right class")
        for number in 2...3 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: "true", date: "2026-09-1\(number)", body: "Body.", in: made.course
            )
        }
        XCTAssertEqual(SectionIndexPointer.lookAgain(at: left, in: made.course), .stillBehind)
        try writeTheFrontPage(showing: "Unit 1, Day 2", dated: "2026-09-12", in: made.course)
        XCTAssertEqual(SectionIndexPointer.lookAgain(at: left, in: made.course), .noLongerBehind, "another class chosen since")
    }

    /// A page that cannot be read tells nothing either way.
    func testAFrontPageThatCannotBeReadIsNotTakenForOnePutRight() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let place: String = frontPage(of: made.course).path
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: place)
        let left: FrontPageStillShows = behind(.hidden(isSeveral: false), .locked)
        XCTAssertEqual(SectionIndexPointer.lookAgain(at: left, in: made.course), .couldNotBeRead)
    }

    /// An outside assistant's own undo takes the front page back with the
    /// pages, though it followed them later.
    func testAnOutsideAssistantsUndoTakesTheFrontPageBackToo() async throws {
        let made: AssistFixture.Made = try aSection(surface: .mcp)
        let before: String = try text(of: frontPage(of: made.course))
        let asked: [String: Any] = ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]]
        try lock(frontPage(of: made.course))
        _ = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
        try unlock(frontPage(of: made.course))
        _ = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
        XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"))
        XCTAssertEqual(made.runner.changeCount, 1)
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertTrue(try text(of: AssistFixture.pageURL(of: "Unit 1, Day 3", in: made.course)).contains("publish: false"))
        XCTAssertEqual(try text(of: frontPage(of: made.course)), before)
    }

    // MARK: - Tests: left behind, and put right at the next preview or deploy

    /// What the course remembers, or nil.
    private func remembered(in course: Course) -> String? {
        return FrontPageLeftBehind.refusedWith(courseDirectory: course.directoryURL, section: 1)
    }

    /// Unit 3, Day 1 published and on the front page, and Day 3 hidden.
    private func aUnitWithDayThreeHidden(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        let pages: [(title: String, publish: String, date: String)] = [
            ("Unit 3, Day 1", "true", "2026-09-08"), ("Unit 3, Day 2", "true", "2026-09-04"),
            ("Unit 3, Day 3", "false", "2026-09-14"),
        ]
        for page in pages {
            try AssistFixture.write(
                page: page.title, publish: page.publish, date: page.date, body: "Body.", in: made.course
            )
        }
        try writeTheFrontPage(showing: "Unit 3, Day 1", dated: "2026-09-08", in: made.course)
        return made
    }

    /// Publishes with the front page locked: from an assistant, or from the
    /// menu's sheet, whose alert's Done is then pressed.
    private func leaveTheFrontPageBehind(
        in made: AssistFixture.Made, verbs: SectionVerbs? = nil, publishing pages: [String] = ["Unit 3, Day 3"]
    ) async throws {
        try lock(frontPage(of: made.course))
        let outcome: AssistToolOutcome = await AssistFixture.run("publish_pages", with: ["pages": pages], on: made.runner)
        guard outcome.frontPageStillShows != nil else {
            return
        }
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "", item: .publishPages
        )
        model.show(finished: outcome)
        XCTAssertNil(remembered(in: made.course), "remembered before Done")
        model.leaveTheStop(verbs)
        XCTAssertNil(model.stoppedChange)
        XCTAssertEqual(model.stage, .finished, "Done took the answer away")
    }

    private func linesOfAFrontPagePutRight() -> [String] {
        var lines: [String] = []
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        for line in trail.components(separatedBy: "\n") where line.contains("changed a front page left behind") {
            lines.append(line)
        }
        return lines
    }

    /// The trail's lines that the front page still shows another class.
    static func linesOfAFrontPageStillShowing() -> [String] {
        var lines: [String] = []
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        for line in trail.components(separatedBy: "\n") where line.contains("front page still shows “") {
            lines.append(line)
        }
        return lines
    }

    /// The line `activityTrail.mustRecord` has for the message (ruling 222.3's
    /// own sentence): once from the menu's sheet, once more for its Try Again
    /// refused, and once from either assistant. MUST FAIL with no line.
    func testTheMessageIsOnTheTrailEachTimeItIsSaid() async throws {
        let events: [[String: Any]] = try XCTUnwrap(
            try SharedRulesContractTests.section("activityTrail")["mustRecord"] as? [[String: Any]]
        )
        var line: String = ""
        for each in events
        where each["event"] as? String == ActivityTrail.Event.frontPageStillShowsAnotherClass.rawValue {
            line = try XCTUnwrap(each["line"] as? String)
        }
        let expected: String = line
            .replacingOccurrences(of: "{course}/{section}", with: "ICS3U/1")
            .replacingOccurrences(of: "{shown}", with: "Unit 3, Day 1")
        XCTAssertFalse(expected.isEmpty, "not in the contract")
        for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
            let before: Int = FrontPageStillShowsTests.linesOfAFrontPageStillShowing().count
            try lock(frontPage(of: made.course))
            let outcome: AssistToolOutcome = await AssistFixture.run(
                "publish_pages", with: ["pages": ["Unit 3, Day 3"]], on: made.runner
            )
            if surface == .menu {
                XCTAssertEqual(FrontPageStillShowsTests.linesOfAFrontPageStillShowing().count, before, "before it is said")
                let model: SectionVerbSheetModel = SectionVerbSheetModel(
                    kind: .publishPages, course: made.course, sectionNumber: 1, title: "", item: .publishPages
                )
                model.show(finished: outcome)
                XCTAssertEqual(FrontPageStillShowsTests.linesOfAFrontPageStillShowing().count, before + 1, "the sheet")
                let behind: FrontPageStillShows = try XCTUnwrap(model.stoppedChange?.frontPage)
                await model.tryTheFrontPageAgain(behind) {
                    return await made.runner.tryTheFrontPageAgain(behind)
                }
                XCTAssertNotNil(model.stoppedChange?.frontPage, "Try Again was not refused")
            }
            let lines: [String] = FrontPageStillShowsTests.linesOfAFrontPageStillShowing()
            XCTAssertEqual(lines.count, before + (surface == .menu ? 2 : 1), "\(surface): \(lines)")
            XCTAssertTrue(lines.last?.hasSuffix(expected) == true, "\(surface): \(lines)")
        }
    }

    /// The window closed while the change, or Try Again, was at work: no
    /// message comes up, so there is no line. MUST FAIL with the line written
    /// all the same.
    func testNoLineWhenTheWindowHasClosed() async throws {
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
        try lock(frontPage(of: made.course))
        let outcome: AssistToolOutcome = await AssistFixture.run(
            "publish_pages", with: ["pages": ["Unit 3, Day 3"]], on: made.runner
        )
        let behind: FrontPageStillShows = try XCTUnwrap(outcome.frontPageStillShows)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "", item: .publishPages
        )
        model.theSheetWentAway()
        model.show(finished: outcome)
        await model.tryTheFrontPageAgain(behind) {
            return await made.runner.tryTheFrontPageAgain(behind)
        }
        XCTAssertEqual(FrontPageStillShowsTests.linesOfAFrontPageStillShowing(), [])
    }

    /// Get Ready's sheet has the line too, and none with its window closed.
    func testGetReadysMessageIsOnTheTrailUnlessItsWindowHasClosed() async throws {
        for hasClosed in [false, true] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: .menu)
            try lock(frontPage(of: made.course))
            let before: Int = FrontPageStillShowsTests.linesOfAFrontPageStillShowing().count
            let model: StartOfYearSheetModel = await getReady(made, windowHasClosed: hasClosed)
            XCTAssertNotNil(model.stoppedChange?.frontPage)
            let lines: [String] = FrontPageStillShowsTests.linesOfAFrontPageStillShowing()
            XCTAssertEqual(lines.count - before, hasClosed ? 0 : 1, "closed: \(hasClosed): \(lines)")
        }
    }

    /// Every case of `afterDone`: refused, left, then the next preview, deploy
    /// or scheduled deploy (rulings 227.5, 230.1 and 230.2).
    func testEveryAfterDoneCaseLeavesWhatTheContractSays() async throws {
        let afterDone: [String: Any] = try XCTUnwrap(rule()["afterDone"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(afterDone["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 9)
        for each in cases {
            let what: String = "\(each)"
            let isAnAssistants: Bool = each["leftBy"] as? String == "assistant"
            let surfaces: [AssistToolRunner.Surface] = isAnAssistants ? [.local, .mcp] : [.menu]
            for surface in surfaces {
                let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
                let linesBefore: Int = linesOfAFrontPagePutRight().count
                try await leaveTheFrontPageBehind(in: made)
                let refusedWith: String = try XCTUnwrap(each["refusedWith"] as? String)
                XCTAssertEqual(remembered(in: made.course), refusedWith, what)

                try unlock(frontPage(of: made.course))
                let showsAtTheNext: String = try XCTUnwrap(each["showsAtTheNext"] as? String)
                if showsAtTheNext != refusedWith {
                    try writeTheFrontPage(showing: showsAtTheNext, dated: "2026-09-04", in: made.course)
                }
                if each["canBeWritten"] as? Bool == false {
                    try lock(frontPage(of: made.course))
                }
                let steps: Int = try stepsOnTheList()
                let pages: [String: Data] = otherPages(of: made.course)
                if each["next"] as? String == "scheduledDeploy" {
                    ScheduledDeploy.putTheFrontPageRight(
                        section: (courseDirectory: made.course.directoryURL, courseCode: "ICS3U", sectionNumber: 1)
                    )
                } else {
                    FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
                }

                let showsAfter: String = try XCTUnwrap(each["showsAfter"] as? String)
                XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[\(showsAfter)]]"), what)
                let isStillRemembered: Bool = remembered(in: made.course) != nil
                XCTAssertEqual(isStillRemembered, each["remembered"] as? Bool, what)
                XCTAssertEqual(try stepsOnTheList(), steps, "\(what): an Undo step of its own")
                XCTAssertEqual(otherPages(of: made.course), pages, "\(what): a page was written")
                let lines: [String] = linesOfAFrontPagePutRight()
                XCTAssertEqual(lines.count - linesBefore, showsAfter == showsAtTheNext ? 0 : 1, what)
                if showsAfter != showsAtTheNext {
                    XCTAssertTrue(lines.last?.hasSuffix(
                        "ICS3U/1 · changed a front page left behind — \(showsAfter) in place of \(refusedWith)"
                    ) == true, "\(lines)")
                }
            }
        }
    }

    /// The record's place, keys and bytes, which Windows reads and writes too.
    func testTheRecordIsTheContracts() async throws {
        let format: [String: Any] = try WorkLeaseLivenessTests.contract("file-formats.json", ["frontPageLeftBehind"])
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
        try await leaveTheFrontPageBehind(in: made)
        let place: URL = FrontPageLeftBehind.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        let path: String = try XCTUnwrap(format["path"] as? String)
            .replacingOccurrences(of: "<CODE>", with: "ICS3U").replacingOccurrences(of: "<N>", with: "1")
        XCTAssertTrue(place.path.hasSuffix("/" + path), place.path)
        XCTAssertEqual(
            try text(of: place), "{\n  \"refusedWith\" : \"Unit 3, Day 1\",\n  \"version\" : 1\n}"
        )
        let written: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: place)) as? [String: Any]
        )
        let keys: [String: Any] = try XCTUnwrap(format["keys"] as? [String: Any])
        XCTAssertEqual(Set(written.keys), Set(keys.keys))
        // As Windows' other records are written: other spacing, a version in
        // quotes and a line end.
        try "{\r\n  \"version\": \"1\",\r\n  \"refusedWith\": \"Unit 3, Day 2\"\r\n}\r\n"
            .write(to: place, atomically: true, encoding: .utf8)
        XCTAssertEqual(remembered(in: made.course), "Unit 3, Day 2")
    }

    /// Get Ready's own Done, with its window's commands and without.
    func testGetReadysDoneIsRememberedToo() async throws {
        for hasVerbs in [true, false] {
            let made: AssistFixture.Made = try aYearToGetReady(surface: .menu)
            let verbs: SectionVerbs? = hasVerbs ? SectionVerbs(folderPath: made.root.path, siteWork: made.siteWork) : nil
            try lock(frontPage(of: made.course))
            let model: StartOfYearSheetModel = await getReady(made, verbs: verbs)
            XCTAssertNil(remembered(in: made.course), "remembered before Done")
            model.letGoOfTheStop()
            XCTAssertNil(model.stoppedChange)
            XCTAssertEqual(remembered(in: made.course), "Unit 1, Day 3", "its window's commands: \(hasVerbs)")
            try unlock(frontPage(of: made.course))
            FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"))
            XCTAssertNil(remembered(in: made.course))
        }
    }

    /// The window closed with the message up counts as Done; with the message
    /// that holds a deploy up it is the deploy's Cancel, and nothing is kept.
    func testTheSheetGoneWithItsMessageUpRemembersTheFrontPage() async throws {
        for holdsTheDeploy in [false, true] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
            try lock(frontPage(of: made.course))
            let outcome: AssistToolOutcome = await AssistFixture.run(
                "publish_pages", with: ["pages": ["Unit 3, Day 3"]], on: made.runner
            )
            let model: SectionVerbSheetModel = SectionVerbSheetModel(
                kind: .publishPages, course: made.course, sectionNumber: 1, title: "", item: .publishPages
            )
            model.show(finished: outcome)
            XCTAssertNotNil(model.stoppedChange?.frontPage)
            model.stoppedChange?.holdsTheDeploy = holdsTheDeploy
            XCTAssertNil(remembered(in: made.course))
            model.theSheetWentAway()
            XCTAssertEqual(
                remembered(in: made.course), holdsTheDeploy ? nil : "Unit 3, Day 1", "holds the deploy: \(holdsTheDeploy)"
            )
        }
    }

    /// The same for Get Ready's sheet, which is told when it goes.
    func testGetReadysSheetGoneWithItsMessageUpRemembersTheFrontPage() async throws {
        let made: AssistFixture.Made = try aYearToGetReady(surface: .menu)
        try lock(frontPage(of: made.course))
        let model: StartOfYearSheetModel = await getReady(made)
        XCTAssertNotNil(model.stoppedChange?.frontPage)
        XCTAssertNil(remembered(in: made.course))
        model.theSheetWentAway()
        XCTAssertEqual(remembered(in: made.course), "Unit 1, Day 3")
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/StartOfYearSheet.swift"
        ))
        XCTAssertTrue(view.contains("ToldWhenItsSheetGoes("), "nothing tells the sheet that it has gone")
        XCTAssertTrue(view.contains("theSheetWentAway: model.theSheetWentAway"))
    }

    /// A later change that the front page follows forgets it.
    func testAFrontPageThatFollowsALaterChangeIsForgotten() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        try await leaveTheFrontPageBehind(in: made, publishing: ["Unit 1, Day 2"])
        XCTAssertEqual(remembered(in: made.course), "Unit 1, Day 1")
        try unlock(frontPage(of: made.course))
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 3"]], on: made.runner)
        XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"))
        XCTAssertNil(remembered(in: made.course))
    }

    /// Undo of the change it was refused after forgets it, so a class the
    /// teacher has on the front page stays.
    func testUndoOfTheChangeForgetsTheFrontPage() async throws {
        for surface in [AssistToolRunner.Surface.menu, .local] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
            try await leaveTheFrontPageBehind(in: made)
            XCTAssertEqual(remembered(in: made.course), "Unit 3, Day 1", "\(surface)")
            try await undoTheNewest(in: made)
            XCTAssertNil(remembered(in: made.course), "\(surface)")
            try unlock(frontPage(of: made.course))
            // Published by hand in Obsidian, with the older class kept there.
            try AssistFixture.write(
                page: "Unit 3, Day 3", publish: "true", date: "2026-09-14", body: "Body.", in: made.course
            )
            FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 3, Day 1]]"), "\(surface)")
        }
    }

    /// Put right at a preview, then the change undone: the front page goes
    /// back with the pages, from the Edit menu and from an outside assistant.
    func testUndoAfterItWasPutRightPutsTheFrontPageBack() async throws {
        for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
            let before: String = try text(of: frontPage(of: made.course))
            try await leaveTheFrontPageBehind(in: made)
            try unlock(frontPage(of: made.course))
            FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 3, Day 3]]"), "\(surface)")
            if surface == .mcp {
                _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
            } else {
                try await undoTheNewest(in: made)
            }
            XCTAssertTrue(
                try text(of: AssistFixture.pageURL(of: "Unit 3, Day 3", in: made.course)).contains("publish: false")
            )
            XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "\(surface)")
        }
    }

    /// An outside assistant's own undo forgets it, for the change it was
    /// refused after and no other.
    func testAnOutsideAssistantsUndoForgetsTheFrontPage() async throws {
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .mcp)
        try await leaveTheFrontPageBehind(in: made)
        XCTAssertEqual(remembered(in: made.course), "Unit 3, Day 1")
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertNil(remembered(in: made.course))
    }

    /// Cancel at Deploy takes back a hide that nothing was remembered of: a
    /// front page an earlier change left behind is still remembered.
    func testAHideTakenBackAtDeployKeepsWhatAnEarlierChangeLeft() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        try await leaveTheFrontPageBehind(in: made, publishing: ["Unit 1, Day 2", "Unit 1, Day 3"])
        _ = await AssistFixture.run("unpublish_pages", with: ["pages": ["Unit 1, Day 3"]], on: made.runner)
        XCTAssertEqual(remembered(in: made.course), "Unit 1, Day 1")
        UndoMaintainers.registerTheAppsFrontPage()
        let list: UndoJournal = try UndoJournalLocation.theOneListOfATest()
        let hide: Int = try XCTUnwrap(list.read().stepsOnTheList.last?.step.seq)
        let root: URL = made.root
        let outcome: UndoOutcome = await list.undoNewestAndRederive(
            judged: .takingBack(hide), resolveRoot: { (_: UndoWorkingFolder) -> URL? in return root }
        )
        guard case .undone = outcome else {
            return XCTFail("\(outcome)")
        }
        XCTAssertEqual(remembered(in: made.course), "Unit 1, Day 1")
    }

    /// Put right at a preview, and an older class then put back by the
    /// teacher: the same conversation, or window, asked again leaves it.
    func testWhatAConversationWasRefusedIsForgottenOnceItHasGoneIn() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp, .menu] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
            let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: made.siteWork)
            let before: String = try text(of: frontPage(of: made.course))
            let day: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-14"))
            let call: AssistToolCall = SectionVerbs.publishClass(course: "ICS3U", section: 1, on: day, planning: false)
            if surface == .menu {
                try lock(frontPage(of: made.course))
                let outcome: AssistToolOutcome = await verbs.perform(
                    call, item: .publishClassForADate, courseCode: "ICS3U", sectionNumber: 1
                )
                verbs.leaveTheFrontPageBehind(try XCTUnwrap(outcome.frontPageStillShows))
            } else {
                try await leaveTheFrontPageBehind(in: made)
            }
            try unlock(frontPage(of: made.course))
            FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
            try before.write(to: frontPage(of: made.course), atomically: true, encoding: .utf8)
            let again: AssistToolOutcome
            if surface == .menu {
                again = await verbs.perform(call, item: .publishClassForADate, courseCode: "ICS3U", sectionNumber: 1)
            } else {
                again = await made.runner.run(call: call)
            }
            XCTAssertTrue(again.summary.contains("already"), "\(surface): \(again.summary)")
            XCTAssertEqual(try text(of: frontPage(of: made.course)), before, "\(surface)")
        }
    }

    /// A front page that cannot be read tells nothing: it is tried again the
    /// time after.
    func testAFrontPageThatCannotBeReadIsStillRemembered() async throws {
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
        try await leaveTheFrontPageBehind(in: made)
        let place: URL = frontPage(of: made.course)
        try unlock(place)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: place.path)
        FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
        XCTAssertEqual(remembered(in: made.course), "Unit 3, Day 1")
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: place.path)
        FrontPageLeftBehind.putRight(forSection: 1, in: made.course)
        XCTAssertTrue(try text(of: place).contains("![[Unit 3, Day 3]]"))
    }

    /// A record that names no class is of no use, so it goes, and the front
    /// page is left alone. One that cannot be read just now is kept.
    func testARecordThatNamesNoClassIsRemoved() async throws {
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
        try await leaveTheFrontPageBehind(in: made)
        try unlock(frontPage(of: made.course))
        let before: String = try text(of: frontPage(of: made.course))
        let record: URL = FrontPageLeftBehind.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: record.path)
        XCTAssertFalse(FrontPageLeftBehind.putRight(forSection: 1, in: made.course))
        XCTAssertTrue(FileManager.default.fileExists(atPath: record.path))
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: record.path)
        for unusable in ["not a record", "{\"version\": 1}"] {
            try Data(unusable.utf8).write(to: record)
            XCTAssertFalse(FrontPageLeftBehind.putRight(forSection: 1, in: made.course))
            XCTAssertFalse(FileManager.default.fileExists(atPath: record.path), unusable)
        }
        XCTAssertEqual(try text(of: frontPage(of: made.course)), before)
    }

    /// A course kept for reference is never written, neither its front page
    /// nor what is remembered.
    func testACourseKeptForReferenceIsNeverWritten() async throws {
        let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: .menu)
        try await leaveTheFrontPageBehind(in: made)
        try unlock(frontPage(of: made.course))
        let settings: URL = made.course.directoryURL.appendingPathComponent("course_config.json")
        var values: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: settings)) as? [String: Any]
        )
        values["kept_for_reference"] = true
        try JSONSerialization.data(withJSONObject: values).write(to: settings)
        let kept: Course = Course(
            code: "ICS3U", directoryURL: made.course.directoryURL,
            configuration: try CourseConfiguration(contentsOf: settings)
        )
        XCTAssertTrue(kept.isKeptForReference)
        let before: String = try text(of: frontPage(of: kept))
        FrontPageLeftBehind.putRight(forSection: 1, in: kept)
        XCTAssertEqual(try text(of: frontPage(of: kept)), before)
        XCTAssertEqual(remembered(in: kept), "Unit 3, Day 1", "the reference course's folder was written")
        XCTAssertFalse(FrontPageLeftBehind.remember(refusedWith: "Unit 3, Day 2", forSection: 1, in: kept))
        XCTAssertEqual(remembered(in: kept), "Unit 3, Day 1")
    }

    /// Rebuild Preview, asked for, changes it before the site is built.
    func testARebuildAskedForPutsTheFrontPageRightFirst() async throws {
        for surface in [AssistToolRunner.Surface.mcp, .menu] {
            let made: AssistFixture.Made = try aUnitWithDayThreeHidden(surface: surface)
            try await leaveTheFrontPageBehind(in: made)
            try unlock(frontPage(of: made.course))
            let place: URL = frontPage(of: made.course)
            var shownAtTheBuild: String = ""
            made.siteWork.whenARebuildStarts = {
                shownAtTheBuild = (try? String(contentsOf: place, encoding: .utf8)) ?? ""
            }
            _ = await AssistFixture.run("rebuild_preview", with: [:], on: made.runner)
            XCTAssertTrue(shownAtTheBuild.contains("![[Unit 3, Day 3]]"), "\(surface): \(shownAtTheBuild)")
        }
    }

    /// Where it is put right: at the Preview button before today's class is
    /// asked about, at a rebuild asked for, and at Deploy once nothing can
    /// refuse it and before what to build is decided. Never in the start every
    /// preview Plantoir begins by itself goes through.
    func testItIsPutRightOnlyWhereTheTeacherPreviewsOrDeploys() throws {
        let putRight: String = "FrontPageLeftBehind.putRight("
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        ))
        func isBefore(_ first: String, _ second: String, in body: String) throws -> Bool {
            let one: Range<String.Index> = try XCTUnwrap(body.range(of: first), "no \(first)")
            let other: Range<String.Index> = try XCTUnwrap(body.range(of: second), "no \(second)")
            return one.lowerBound < other.lowerBound
        }
        XCTAssertEqual(view.components(separatedBy: putRight).count - 1, 2)
        let rightBefore: String = "putTheFrontPageRightBeforeAPreview()"
        let looks: String = try DeployAsksAboutLaterClassesTests.body(of: "func \(rightBefore)", in: view)
        XCTAssertTrue(try isBefore("guard frontPageQuestionMayBeAsked()", putRight, in: looks))
        let press: String = try DeployAsksAboutLaterClassesTests.body(of: "func pressPreview(opensAt:", in: view)
        XCTAssertTrue(try isBefore(rightBefore, "todaysClassOffer()", in: press))
        // Preview Again is pressed too: after a repair, and in Course Settings.
        let repair: String = try DeployAsksAboutLaterClassesTests.body(of: "func rebuildAfterRepair()", in: view)
        XCTAssertTrue(try isBefore("await stopPreviewAndWait()", rightBefore, in: repair))
        XCTAssertTrue(try isBefore(rightBefore, "startPreview()", in: repair))
        XCTAssertTrue(view.contains("putTheFrontPageRight: { \(rightBefore) }"))
        XCTAssertEqual(
            view.components(separatedBy: rightBefore).count - 1, 4,
            "declared once, and called at the button, after a repair and for Course Settings"
        )
        let settings: String = try DeployAsksAboutLaterClassesTests.body(
            of: "func previewAgain(sections:",
            in: DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
                "mac-app/QuartzTeachers/Views/CourseSettings/CourseSettingsView.swift"
            ))
        )
        XCTAssertTrue(try isBefore("await controller.stopPreview()", "controller.putTheFrontPageRight()", in: settings))
        XCTAssertTrue(try isBefore("controller.putTheFrontPageRight()", "controller.startPreview()", in: settings))
        let deploy: String = try DeployAsksAboutLaterClassesTests.body(of: "func deployAndWait(", in: view)
        XCTAssertTrue(try isBefore("WorkLeaseRegistry.claimAPublish(", putRight, in: deploy))
        XCTAssertTrue(try isBefore("if run.runner.isRunning", putRight, in: deploy))
        XCTAssertTrue(try isBefore(putRight, "BuildFreshness.whyRebuild(", in: deploy))

        let runner: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Models/Assist/AssistToolRunner.swift"
        ))
        let beforeEachCall: [String] = Array(runner.components(separatedBy: putRight).dropLast())
        XCTAssertEqual(beforeEachCall.count, 2, "a window's preview and the one with no window")
        for before in beforeEachCall {
            XCTAssertTrue(
                before.trimmingCharacters(in: .whitespacesAndNewlines).hasSuffix("if !afterAChange {"),
                "a preview that follows a change is not one the teacher asked for"
            )
        }
    }
}
