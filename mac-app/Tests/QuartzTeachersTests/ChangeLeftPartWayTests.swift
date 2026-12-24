import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Only some of a change was made (#1068, page four, drawings 25b and 25c):
/// what the teacher reads, the banner that stays, and the tries Plantoir goes
/// on making. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenPuttingBackFails`.
@MainActor
final class ChangeLeftPartWayTests: XCTestCase {

    // MARK: - Stored properties

    private var roots: [URL] = []
    private var hosts: [SheetHost] = []
    private var listFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "left-part-way-trail")
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("left-part-way-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        StartOfYearLeftPartWayTests.Door.open()
        UndoKillPoints.beforeTheRename = nil
        ChangesLeftPartWay.shared.forgetAll()
        for host in hosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        CourseActivity.reset()
    }

    // MARK: - Tests: the words

    func testTheWordsAreTheContracts() throws {
        let words: [String: String] = try XCTUnwrap(rules()["wording"] as? [String: String])
        let mine: [String: String] = [
            "onlySomePublished": ChangeLeftPartWay.Wording.onlySomePublished("{what}"),
            "onlySomeHidden": ChangeLeftPartWay.Wording.onlySomeHidden("{what}"),
            "onlyPartlyReady": ChangeLeftPartWay.Wording.onlyPartlyReady(course: "{course}", section: "{section}"),
            "canPutBackOrFinish": ChangeLeftPartWay.Wording.canPutBackOrFinish,
            "published": ChangeLeftPartWay.Wording.published,
            "hidden": ChangeLeftPartWay.Wording.hidden,
            "done": ChangeLeftPartWay.Wording.done,
            "stillToDo": ChangeLeftPartWay.Wording.stillToDo,
            "likelyCause": ChangeLeftPartWay.Wording.likelyCause,
            "driveOrAnotherProgram": ChangeLeftPartWay.Wording.driveOrAnotherProgram,
            "notNowButton": ChangeLeftPartWay.Wording.notNowButton,
            "putEverythingBackButton": ChangeLeftPartWay.Wording.putEverythingBackButton,
            "finishButton": ChangeLeftPartWay.Wording.finishButton,
        ]
        XCTAssertEqual(mine, words)
        let banner: [String: Any] = try XCTUnwrap(rules()["banner"] as? [String: Any])
        XCTAssertEqual(ChangesLeftPartWay.shared.keepsTryingEvery, .seconds(try XCTUnwrap(banner["keepsTryingEverySeconds"] as? Int)))
    }

    func testTheRowsAndTheirPagesAreTheContracts() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["pageListCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        for testCase in cases {
            XCTAssertEqual(
                ChangeLeftPartWay.list(of: try XCTUnwrap(testCase["pages"] as? [String])), testCase["expect"] as? String
            )
        }
        let words: [String: String] = try XCTUnwrap(rules()["wording"] as? [String: String])
        let rows: [String: Any] = try XCTUnwrap(rules()["rows"] as? [String: Any])
        let unit: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
            what: "Unit 3", isSeveral: false, isAWholeUnit: true
        )
        let changes: [String: SaveThatStopped.Change] = [
            "published": .published(unit), "hidden": .hidden(unit), "madeReady": .madeReady(course: "ICS3U", section: 1),
        ]
        let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing(done: ["a/One.md"], stillToDo: ["a/Two.md"])
        for (key, change) in changes {
            var expected: [String] = []
            for word in try XCTUnwrap(rows[key] as? [String]) {
                expected.append(try XCTUnwrap(words[word]))
            }
            var labels: [String] = []
            for row in ChangeLeftPartWay.rows(of: change, standing: standing) {
                labels.append(row.label)
            }
            XCTAssertEqual(labels, expected, key)
        }
    }

    /// The changes with no title drawn keep the sentence they had.
    func testOnlyWhatIsDrawnIsSaid() {
        let one: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(what: "Unit 3, Day 1", isSeveral: false)
        let ticked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(what: "The pages you ticked", isSeveral: true)
        for change in [SaveThatStopped.Change.published(one), .hidden(ticked), .duplicated, .madeRoom, .reDated, .added(count: 1)] {
            XCTAssertNil(ChangeLeftPartWay.title(of: change))
        }
    }

    /// What an assistant is told, from the contract's own cases.
    func testAsSentencesIsTheContracts() async throws {
        let block: [String: Any] = try XCTUnwrap(rules()["asSentences"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 2)
        for testCase in cases {
            let isOutside: Bool = try XCTUnwrap(testCase["outside"] as? Bool)
            let made: AssistFixture.Made = try aUnitHalfDone(surface: isOutside ? .mcp : .menu)
            _ = await publishTheUnit(made)
            let left: UndoLeftPartWay = try XCTUnwrap(
                UndoLeftPartWay.newest(course: made.course.code, section: 1, inWorkingFolderAt: made.root)
            )
            XCTAssertEqual(testCase["change"] as? String, "madeReady")
            let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing(
                done: pages(try XCTUnwrap(testCase["done"] as? Int), named: "Done"),
                stillToDo: pages(try XCTUnwrap(testCase["toDo"] as? Int), named: "To Do")
            )
            let said: ChangeLeftPartWay? = ChangeLeftPartWay(
                .madeReady(course: "ICS3U", section: 1), left: left, standing: standing
            )
            XCTAssertEqual(said?.asSentences, testCase["expect"] as? String)
        }
    }

    func testMayPutBackSilentlyIsTheContracts() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["mayPutBackSilently"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3)
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("left-part-way-beside-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        roots.append(folder)
        let change: UndoFileChange = UndoFileChange(
            relativePath: "Day 1.md", before: Data("before".utf8), after: Data("after".utf8)
        )
        let name: String = ".Day 1.md" + UndoSwap.stagedMarker + "1-0-orig"
        let contents: [String: String] = ["whatThePageHeldBefore": "before", "somethingElse": "another program's"]
        for testCase in cases {
            let kept: String = try XCTUnwrap(testCase["keptBesideAPage"] as? String)
            var names: [String] = []
            if kept != "nothing" {
                let content: String = try XCTUnwrap(contents[kept], kept)
                try content.write(to: folder.appendingPathComponent(name), atomically: true, encoding: .utf8)
                names.append(name)
            }
            XCTAssertEqual(
                UndoLeftPartWay.holdsNothingElse(names, beside: [change], root: folder), testCase["expect"] as? Bool, kept
            )
        }
    }

    // MARK: - Tests: a whole unit, from the menu and from the assistant

    /// The menu's outcome carries it to the sheet; Finish makes one step.
    func testAUnitHalfPublishedIsFinishedFromTheMenu() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        XCTAssertEqual(left.title, "Only some of Unit 1 was published.")
        XCTAssertEqual(left.paragraphsUnderTheTitle, [
            "Plantoir can put everything back as it was, or finish the job.",
            "Published: Unit 1, Day 1",
            "Hidden: Unit 1, Day 2 and Day 3",
            "Likely cause: The drive was disconnected, or another program changed a page",
        ])
        XCTAssertNil(banner(of: made), "the banner is shown before Not Now")
        StartOfYearLeftPartWayTests.Door.open()
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.finish(left)
        XCTAssertNil(stillLeft)
        XCTAssertEqual(try publishedCount(made), 3)
        XCTAssertEqual(try XCTUnwrap(UndoJournalLocation.theOneListOfATest().read().inFlight).count, 0)
    }

    /// The window's assistant has no buttons: the banner is there at once,
    /// and Plantoir puts everything back by itself when it can.
    func testTheBannerStaysUntilPlantoirHasPutEverythingBack() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .local)
        ChangesLeftPartWay.shared.keepsTryingEvery = .milliseconds(30)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        XCTAssertNil(outcome.leftPartWay)
        XCTAssertTrue(
            outcome.detail.hasPrefix("Only some of Unit 1 was published. Plantoir can put everything back as it was, or finish the job. Published: Unit 1, Day 1."),
            outcome.detail
        )
        XCTAssertNotNil(banner(of: made), "no banner")
        try await Task.sleep(for: .milliseconds(300))
        XCTAssertNotNil(banner(of: made), "the banner went while nothing could be put back")
        XCTAssertEqual(try publishedCount(made), 1)

        StartOfYearLeftPartWayTests.Door.open()
        let isPutBack: Bool = await until { return banner(of: made) == nil }
        XCTAssertTrue(isPutBack, "Plantoir stopped trying")
        XCTAssertEqual(try publishedCount(made), 0)
    }

    /// Nothing is tried, and the two buttons are grey, while the course is
    /// being deployed.
    func testNothingIsPutBackDuringADeploy() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        StartOfYearLeftPartWayTests.Door.open()
        XCTAssertTrue(ChangesLeftPartWay.shared.canBeSettledNow(left))
        CourseActivity.beginPublish(folderPath: made.root.path, courseCode: made.course.code, sectionNumber: 1)
        XCTAssertFalse(ChangesLeftPartWay.shared.canBeSettledNow(left))
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNotNil(stillLeft)
        XCTAssertEqual(try publishedCount(made), 1)
        CourseActivity.endPublish(folderPath: made.root.path, courseCode: made.course.code, sectionNumber: 1)
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(after)
        XCTAssertEqual(try publishedCount(made), 0)
    }

    /// Another program saved a page at the moment of the stop: nothing is put
    /// back unsaid, and its version is kept where the teacher can see it.
    func testAnotherProgramsVersionIsKeptUnderANameToSee() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        StartOfYearLeftPartWayTests.Door.open()
        let raced: String = "Unit 1, Day 1.md"
        UndoUITestSeam.installIfAsked(arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, raced])
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        XCTAssertFalse(left.left.mayBePutBackSilently)
        UndoKillPoints.beforeTheRename = nil
        StartOfYearLeftPartWayTests.Door.open()
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(stillLeft)
        XCTAssertEqual(try publishedCount(made), 0)
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        let kept: String = try String(
            contentsOf: folder.appendingPathComponent("Unit 1, Day 1 (kept by Undo).md"), encoding: .utf8
        )
        XCTAssertTrue(kept.contains("Edited in Obsidian as the change went in."), kept)
        for name in try FileManager.default.contentsOfDirectory(atPath: folder.path) {
            XCTAssertFalse(name.contains(UndoSwap.stagedMarker), "left hidden: \(name)")
        }
    }

    /// An outside assistant has no list to put anything back from later.
    func testAnOutsideAssistantIsToldTheFactsAlone() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .mcp)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        XCTAssertTrue(outcome.detail.hasPrefix("Only some of Unit 1 was published. Published: Unit 1, Day 1. Hidden:"), outcome.detail)
        XCTAssertNil(banner(of: made))
    }

    // MARK: - Tests: the alert

    /// The three buttons and their keys over Publish Pages…; Return
    /// finishes, and the sheet goes.
    func testTheAlertHasItsThreeButtons() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1,
            title: AssistWording.menuPublishPagesTitle(course: "ICS3U", section: "1"), item: .publishPages
        )
        let host: SheetHost = SheetHost(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
            }
        ))
        hosts.append(host)
        model.show(finished: outcome)
        // Up, and past its opening: the default button gets its key last.
        let isUp: Bool = await until {
            guard let alert = host.sheet?.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert)["Finish"] == "\r"
        }
        XCTAssertTrue(isUp, "no alert, or Finish is not its default")
        let alert: NSWindow = try XCTUnwrap(host.sheet?.attachedSheet)
        let keys: [String: String] = StoppedChangeAlertTests.keys(in: alert)
        XCTAssertEqual(keys, ["Not Now": "\u{1b}", "Put Everything Back": "", "Finish": "\r"])
        // One above another (HIG, Alerts): the default at the top, and
        // Cancel's own at the bottom.
        var heights: [String: CGFloat] = [:]
        for button in StoppedChangeAlertTests.buttons(in: alert) {
            heights[button.title] = button.convert(button.bounds, to: nil).midY
        }
        let finish: CGFloat = try XCTUnwrap(heights["Finish"])
        let putBack: CGFloat = try XCTUnwrap(heights["Put Everything Back"])
        let notNow: CGFloat = try XCTUnwrap(heights["Not Now"])
        XCTAssertGreaterThan(finish, putBack)
        XCTAssertGreaterThan(putBack, notNow)
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("Only some of Unit 1 was published."), words)
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert), "no icon")
    }

    // MARK: - Helpers

    private func pages(_ count: Int, named name: String) -> [String] {
        var paths: [String] = []
        for number in 1...count {
            paths.append("courses/ICS3U/\(name) \(number).md")
        }
        return paths
    }

    private func rules() throws -> [String: Any] {
        let saves: [String: Any] = try XCTUnwrap(UndoContractReplay.undoBlock()["savesOfSeveralPages"] as? [String: Any])
        return try XCTUnwrap(saves["whenPuttingBackFails"] as? [String: Any])
    }

    /// Unit 1 with three hidden classes, and a door that stops at the second
    /// page and then stays shut.
    private func aUnitHalfDone(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        for day in 1...3 {
            try AssistFixture.write(page: "Unit 1, Day \(day)", publish: "false", body: "Day \(day).", in: made.course)
        }
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        return made
    }

    private func publishTheUnit(_ made: AssistFixture.Made) async -> AssistToolOutcome {
        return await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run(
                "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner
            )
        }
    }

    private func publishedCount(_ made: AssistFixture.Made) throws -> Int {
        var published: Int = 0
        for day in 1...3 {
            let page: URL = AssistFixture.pageURL(of: "Unit 1, Day \(day)", in: made.course)
            if try String(contentsOf: page, encoding: .utf8).contains("publish: true") {
                published += 1
            }
        }
        return published
    }

    private func banner(of made: AssistFixture.Made) -> ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: made.root.path, courseCode: made.course.code, sectionNumber: 1
        )
    }

    /// Looks until it is so, for five seconds at most.
    private func until(_ condition: () -> Bool) async -> Bool {
        let giveUpAt: Date = Date().addingTimeInterval(5)
        while Date() < giveUpAt {
            if condition() {
                return true
            }
            try? await Task.sleep(for: .milliseconds(20))
        }
        return condition()
    }
}
