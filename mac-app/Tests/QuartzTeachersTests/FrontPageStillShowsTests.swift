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

    /// Publish Class for a Date, where the front page was refused: an
    /// assistant's plan says the front page, and asking again, from the menu
    /// too, puts it right.
    func testAClassForADateAskedForAgainTriesTheFrontPage() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp, .menu] {
            let made: AssistFixture.Made = try aSection(surface: surface)
            let asked: [String: Any] = ["date": "2026-09-14"]
            try lock(frontPage(of: made.course))
            _ = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            let plan: AssistToolOutcome = await AssistFixture.run("plan_publish_class_on", with: asked, on: made.runner)
            XCTAssertTrue(plan.isPlan, "\(surface)")
            if surface != .menu {
                XCTAssertEqual(plan.forTheCard, title, "\(surface)")
            }
            try unlock(frontPage(of: made.course))
            _ = await AssistFixture.run("publish_class_on", with: asked, on: made.runner)
            XCTAssertTrue(try text(of: frontPage(of: made.course)).contains("![[Unit 1, Day 3]]"), "\(surface)")
        }
    }

    // MARK: - Tests: Deploy

    /// The classes unticked at Deploy are hidden and the front page is
    /// locked: kept by the section's run while it deploys, and handed over
    /// once when the deploy is over.
    func testARunKeepsTheFrontPageUntilItsDeployIsOver() {
        let left: FrontPageStillShows = behind(.hidden(isSeveral: true), .locked)
        let run: SectionDeployRun = SectionDeployRun()
        run.keepTheFrontPage(leftBehind: left, aDeployFollows: true)
        XCTAssertNil(run.frontPageToShow, "said before the deploy began")
        run.isPreparing = true
        run.noteTheDeployIsOver()
        XCTAssertNil(run.frontPageToShow, "said while another deploy of the section runs")
        run.isPreparing = false
        XCTAssertEqual(run.frontPageToShow, left)
        run.noteTheFrontPageShown()
        XCTAssertNil(run.frontPageToShow, "said twice")

        run.keepTheFrontPage(leftBehind: left, aDeployFollows: false)
        XCTAssertEqual(run.frontPageToShow, left, "nothing is deployed, so there is nothing to wait for")
        run.keepTheFrontPage(leftBehind: nil, aDeployFollows: false)
        XCTAssertNil(run.frontPageToShow, "the front page followed this time")
    }

    /// Looked at again before it is said: still behind only while the page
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

    /// Deploy's own path: the hide's answer is read before the deploy goes
    /// ahead, and every way out of the deploy lets it be said.
    func testDeployHandsOverWhatTheHideSaid() throws {
        let verbs: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailVerbs.swift"
        ))
        let answer: String = try DeployAsksAboutLaterClassesTests.body(of: "    func answerAtDeploy(", in: verbs)
        let kept: String = "keepTheFrontPage(leftBehind: outcome.frontPageStillShows, aDeployFollows: !stillShowing)"
        let keeps: Range<String.Index> = try XCTUnwrap(answer.range(of: kept))
        let worked: Range<String.Index> = try XCTUnwrap(answer.range(of: "?(.goAhead)", options: .backwards))
        XCTAssertLessThan(keeps.lowerBound, worked.lowerBound)
        let view: String = DeployAsksAboutLaterClassesTests.codeOnly(try DeployAsksAboutLaterClassesTests.source(
            "mac-app/QuartzTeachers/Views/Section/SectionDetailView.swift"
        ))
        let deploy: String = try DeployAsksAboutLaterClassesTests.body(of: "    func deployAndWait(", in: view)
        let over: Range<String.Index> = try XCTUnwrap(deploy.range(of: "run.noteTheDeployIsOver()"))
        let firstWayOut: Range<String.Index> = try XCTUnwrap(deploy.range(of: "SectionDetailView.deployIsUnderWay("))
        XCTAssertLessThan(over.lowerBound, firstWayOut.lowerBound, "a deploy refused early never says it")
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
