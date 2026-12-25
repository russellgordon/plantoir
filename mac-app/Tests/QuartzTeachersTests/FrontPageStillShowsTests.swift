import Foundation
import XCTest
@testable import QuartzTeachers

/// Pages were published or hidden, and the section's front page could not
/// follow (#1175, rulings 222.3 and 223.5): the teacher is told which class
/// it still shows and how to put it right, and Try Again changes the front
/// page only. Real pages, a front page really locked.
/// `StoppedChangeAlertTests` presses the alert's own buttons.
///
/// MUST FAIL with silence at either caller, "Nothing was changed." said, a
/// second Undo step, "already published" while the front page is behind, the
/// class named from the plan, or "published" said of a hide.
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

    private func change(_ name: String) -> FrontPageStillShows.Change? {
        switch name {
        case "onePublished":
            return .published(isSeveral: false)
        case "severalPublished":
            return .published(isSeveral: true)
        case "oneHidden":
            return .hidden(isSeveral: false)
        case "severalHidden":
            return .hidden(isSeveral: true)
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

    // MARK: - Tests: the contract

    /// Every sentence of the contract for a publish and a hide.
    func testTheWordsAreTheContracts() throws {
        let rule: [String: Any] = try rule()
        XCTAssertEqual(rule["title"] as? String, FrontPageStillShows.Wording.title(class: "{class}"))
        XCTAssertEqual(rule["doneButton"] as? String, FrontPageStillShows.Wording.doneButton)
        XCTAssertEqual(rule["tryAgainButton"] as? String, FrontPageStillShows.Wording.tryAgainButton)
        let sentences: [String: [String: Any]] = try XCTUnwrap(rule["sentences"] as? [String: [String: Any]])
        let steps: [String: Any] = try XCTUnwrap(rule["steps"] as? [String: Any])
        let lockedSteps: [String: String] = try XCTUnwrap(steps["locked"] as? [String: String])
        let readOnlySteps: [String: String] = try XCTUnwrap(steps["readOnly"] as? [String: String])
        for name in ["onePublished", "severalPublished", "oneHidden", "severalHidden"] {
            let said: [String: Any] = try XCTUnwrap(sentences[name], name)
            let change: FrontPageStillShows.Change = try XCTUnwrap(change(name))
            let forLocked: [String: String] = try XCTUnwrap(said["locked"] as? [String: String])
            XCTAssertEqual(behind(change, .locked).paragraphsUnderTheTitle, [forLocked["mac"], lockedSteps["mac"]], name)
            XCTAssertEqual(
                behind(change, .readOnly).paragraphsUnderTheTitle, [said["readOnly"] as? String, readOnlySteps["mac"]], name
            )
            XCTAssertEqual(behind(change, .notTold).paragraphsUnderTheTitle.first, said["anyOther"] as? String, name)
        }
    }

    /// Every Mac case of the contract, whole.
    func testEveryCaseSaysTheContractsWords() throws {
        var casesRun: Int = 0
        for each in try XCTUnwrap(rule()["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(each["change"] as? String)
            guard let change = change(name), each["platform"] as? String != "windows" else {
                continue
            }
            casesRun += 1
            let problems: [String: UndoWriteProblem] = ["locked": .locked, "readOnly": .readOnly, "anyOther": .notTold]
            let cause: String = try XCTUnwrap(each["cause"] as? String)
            let said: FrontPageStillShows = behind(change, try XCTUnwrap(problems[cause], cause))
            XCTAssertEqual([said.title] + said.paragraphsUnderTheTitle, each["sheet"] as? [String], "\(name) \(cause)")
            XCTAssertEqual(said.asSentences, each["asAnAssistant"] as? String, "\(name) \(cause)")
        }
        XCTAssertEqual(casesRun, 7)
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

        let stillBehind: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind)
        XCTAssertEqual(stillBehind, behind, "still locked, the same is said again")

        try unlock(frontPage(of: made.course))
        let now: FrontPageStillShows? = await made.runner.tryTheFrontPageAgain(behind)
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
            ("publish_pages", ["pages": ["Unit 1, Day 2"]], "The page was published, but the front page is locked."),
            ("publish_pages", ["pages": ["Unit 1"]], "The pages were published, but the front page is locked."),
            ("publish_class_on", ["date": "2026-09-14"], "The page was published, but the front page is locked."),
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
                XCTAssertEqual(plan.forTheCard, title, what)

                try unlock(frontPage(of: made.course))
                let steps: Int = try stepsOnTheList()
                let planned: AssistToolOutcome = await AssistFixture.run("plan_publish_pages", with: asked, on: made.runner)
                XCTAssertTrue(planned.isPlan, what)
                XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 1]]"), "a plan wrote")

                let done: AssistToolOutcome = await AssistFixture.run("publish_pages", with: asked, on: made.runner)
                XCTAssertTrue(done.summary.contains("already been published"), "\(what): \(done.summary)")
                XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"), what)
                XCTAssertEqual(otherPages(of: made.course), written, what)
                XCTAssertEqual(try stepsOnTheList(), steps, what)
            }
        }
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
}
