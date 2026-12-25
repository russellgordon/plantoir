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

    // MARK: - Types

    /// Whether the sheet was closed.
    private final class Closed {

        // MARK: - Stored properties

        var isPressed: Bool = false
    }

    /// One of the eight changes, as it is asked for.
    private struct Asked {

        // MARK: - Stored properties

        let tool: String
        let arguments: [String: Any]
        let surface: AssistToolRunner.Surface
        var startsPublished: Bool = false
        let title: String

        /// The rows but the last, which never changes.
        let rows: [String]
    }

    // MARK: - Stored properties

    private static let makeRoom: Asked = Asked(
        tool: "make_room_for_classes", arguments: ["unit": 1, "atDay": 2, "howMany": 1], surface: .menu,
        title: "Room was only partly made for classes.", rows: ["Done: 1 page", "Still to do: 2 pages"]
    )

    private static let everyOtherChange: [Asked] = [
        Asked(
            tool: "publish_pages", arguments: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], surface: .menu,
            title: "Only some of the pages you ticked were published.",
            rows: ["Published: 1 page", "Hidden: 1 page"]
        ),
        Asked(
            tool: "unpublish_pages", arguments: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], surface: .menu,
            startsPublished: true, title: "Only some of the pages you ticked were hidden.",
            rows: ["Hidden: 1 page", "Published: 1 page"]
        ),
        Asked(
            tool: "publish_pages", arguments: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], surface: .local,
            title: "Only some of the pages you named were published.",
            rows: ["Published: 1 page", "Hidden: 1 page"]
        ),
        Asked(
            tool: "unpublish_pages", arguments: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], surface: .local,
            startsPublished: true, title: "Only some of the pages you named were hidden.",
            rows: ["Hidden: 1 page", "Published: 1 page"]
        ),
        Asked(
            tool: "add_next_class", arguments: ["duplicate": "Unit 1, Day 1"], surface: .local,
            title: "The page was only partly duplicated.", rows: ["Done: 1 page", "Still to do: 2 pages"]
        ),
        makeRoom,
        Asked(
            tool: "re_date_classes", arguments: [:], surface: .menu,
            title: "Only some of the classes were re-dated.", rows: ["Done: 1 page", "Still to do: 2 pages"]
        ),
        Asked(
            tool: "add_next_class", arguments: ["unit": "2", "days": 3], surface: .local,
            title: "The classes were only partly added.", rows: ["Done: 1 page", "Still to do: 2 pages"]
        ),
    ]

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
            "onlySomeTickedPublished": ChangeLeftPartWay.Wording.onlySomeTickedPublished,
            "onlySomeTickedHidden": ChangeLeftPartWay.Wording.onlySomeTickedHidden,
            "onlySomeNamedPublished": ChangeLeftPartWay.Wording.onlySomeNamedPublished,
            "onlySomeNamedHidden": ChangeLeftPartWay.Wording.onlySomeNamedHidden,
            "onlyPartlyDuplicated": ChangeLeftPartWay.Wording.onlyPartlyDuplicated,
            "roomOnlyPartlyMade": ChangeLeftPartWay.Wording.roomOnlyPartlyMade(nouns: "{nouns}"),
            "onlySomeReDated": ChangeLeftPartWay.Wording.onlySomeReDated(nouns: "{nouns}"),
            "onlyPartlyAdded": ChangeLeftPartWay.Wording.onlyPartlyAdded(noun: "{noun}"),
            "severalOnlyPartlyAdded": ChangeLeftPartWay.Wording.severalOnlyPartlyAdded(nouns: "{nouns}"),
            "canPutBackOrFinish": ChangeLeftPartWay.Wording.canPutBackOrFinish,
            "published": ChangeLeftPartWay.Wording.published,
            "hidden": ChangeLeftPartWay.Wording.hidden,
            "pageColumn": ChangeLeftPartWay.Wording.pageColumn,
            "nowColumn": ChangeLeftPartWay.Wording.nowColumn,
            "done": ChangeLeftPartWay.Wording.done,
            "stillToDo": ChangeLeftPartWay.Wording.stillToDo,
            "likelyCause": ChangeLeftPartWay.Wording.likelyCause,
            "couldNotFinishPublishing": ChangeLeftPartWay.Wording.couldNotFinishPublishing("{page}"),
            "couldNotFinishHiding": ChangeLeftPartWay.Wording.couldNotFinishHiding("{page}"),
            "driveDisconnected": ChangeLeftPartWay.Wording.driveDisconnected,
            "driveOrAnotherProgram": ChangeLeftPartWay.Wording.driveOrAnotherProgram,
            "notNowButton": ChangeLeftPartWay.Wording.notNowButton,
            "putEverythingBackButton": ChangeLeftPartWay.Wording.putEverythingBackButton,
            "finishButton": ChangeLeftPartWay.Wording.finishButton,
        ]
        XCTAssertEqual(mine, words)
        let banner: [String: Any] = try XCTUnwrap(rules()["banner"] as? [String: Any])
        XCTAssertEqual(ChangesLeftPartWay.shared.keepsTryingEvery, .seconds(try XCTUnwrap(banner["keepsTryingEverySeconds"] as? Int)))
    }

    /// The contract's rows for every change, each page counted and none named
    /// (ruling 225.8).
    func testTheRowsAreTheContracts() throws {
        let words: [String: String] = try XCTUnwrap(rules()["wording"] as? [String: String])
        let rows: [String: Any] = try XCTUnwrap(rules()["rows"] as? [String: Any])
        let unit: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
            what: "Unit 3", isSeveral: false, isAWholeUnit: true
        )
        let changes: [String: SaveThatStopped.Change] = [
            "published": .published(unit), "hidden": .hidden(unit), "madeReady": .madeReady(course: "ICS3U", section: 1),
            "duplicated": .duplicated, "madeRoom": .madeRoom, "reDated": .reDated, "added": .added(count: 1),
        ]
        XCTAssertEqual(rows.count, changes.count + 1, "a change in the contract's rows is not checked here")
        let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing(done: ["a/One.md"], stillToDo: ["a/Two.md"])
        for (key, change) in changes {
            var expected: [String] = []
            for word in try XCTUnwrap(rows[key] as? [String]) {
                expected.append(try XCTUnwrap(words[word]))
            }
            var labels: [String] = []
            for row in ChangeLeftPartWay.rows(of: change, standing: standing) {
                labels.append(row.label)
                if row.label != ChangeLeftPartWay.Wording.likelyCause {
                    XCTAssertEqual(row.value, "1 page", "\(key): \(row.label)")
                }
            }
            XCTAssertEqual(labels, expected, key)
        }
    }

    /// Every change left part way has its own title (rulings 223.6 and
    /// 223.8), in the course's own word: the contract's own cases.
    func testEveryChangeHasItsOwnTitle() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["titleCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 25)
        for testCase in cases {
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let noun: ClassNoun = (testCase["noun"] as? String) == "meeting" ? .meeting : .class
            let pagesChanged: [String] = testCase["pagesChanged"] as? [String] ?? []
            XCTAssertEqual(
                ChangeLeftPartWay.title(of: try change(of: testCase), noun: noun, pagesChanged: pagesChanged), expected
            )
        }
    }

    /// A page with a new name is two files and one page: the contract's own
    /// cases, laid out on the disk.
    func testPagesAreCountedOnceEach() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["countCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let folder: URL = FileManager.default.temporaryDirectory
                .appendingPathComponent("left-part-way-count-\(UUID().uuidString)", isDirectory: true)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            roots.append(folder)
            var changes: [UndoFileChange] = []
            for file in try XCTUnwrap(testCase["files"] as? [[String: Any]]) {
                let path: String = try XCTUnwrap(file["file"] as? String)
                var before: Data?
                if let text = file["before"] as? String {
                    before = Data(text.utf8)
                }
                var after: Data?
                if let text = file["after"] as? String {
                    after = Data(text.utf8)
                }
                var change: UndoFileChange = UndoFileChange(relativePath: path, before: before, after: after)
                change.newPlace = file["newName"] as? String
                changes.append(change)
                if let now = file["now"] as? String {
                    try now.write(to: folder.appendingPathComponent(path), atomically: true, encoding: .utf8)
                }
            }
            let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.standing(of: changes, keptOriginals: [], root: folder)
            XCTAssertEqual(standing.done.count, testCase["done"] as? Int, name)
            XCTAssertEqual(standing.stillToDo.count, testCase["stillToDo"] as? Int, name)
        }
    }

    /// What an assistant is told, from the contract's own cases.
    func testAsSentencesIsTheContracts() async throws {
        let block: [String: Any] = try XCTUnwrap(rules()["asSentences"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3)
        for testCase in cases {
            let isOutside: Bool = try XCTUnwrap(testCase["outside"] as? Bool)
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aUnitHalfDone(surface: isOutside ? .mcp : .menu)
            _ = await publishTheUnit(made)
            let left: UndoLeftPartWay = try XCTUnwrap(
                UndoLeftPartWay.newest(course: made.course.code, section: 1, inWorkingFolderAt: made.root)
            )
            let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing(
                done: pages(try XCTUnwrap(testCase["done"] as? Int), named: "Done"),
                stillToDo: pages(try XCTUnwrap(testCase["toDo"] as? Int), named: "To Do")
            )
            let said: ChangeLeftPartWay = ChangeLeftPartWay(
                try change(of: testCase), noun: .class, left: left, standing: standing
            )
            XCTAssertEqual(said.asSentences, testCase["expect"] as? String)
        }
        XCTAssertGreaterThanOrEqual(cases.count, 7)
    }

    /// One page alone, for an assistant: its title names it, and it has the
    /// likely cause and no count.
    /// A guard: it had no count before the pages were counted either.
    func testOnePageAloneIsNotCounted() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local)
        roots.append(made.root)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Day 1.", in: made.course)
        // One of the step's two files goes in, and nothing goes back.
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        let step: JournaledStep = JournaledStep(course: made.course, section: 1, maker: UndoStepMaker.sheet("publishPages"))
        step.write("New.", to: AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course))
        step.write("{}", to: made.course.directoryURL.appendingPathComponent("a-record.json"))
        do {
            try await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                try await step.makeTryingAgain()
            }
            XCTFail("the step went in")
        } catch {
            let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(what: "Unit 1, Day 1", isSeveral: false)
            let left: ChangeLeftPartWay = try XCTUnwrap(
                ChangeLeftPartWay.from(error, change: .published(asked), course: made.course, section: 1)
            )
            XCTAssertEqual(
                left.asSentences,
                "Plantoir could not finish publishing “Unit 1, Day 1”. "
                    + "Plantoir can put everything back as it was, or finish the job. "
                    + "Likely cause: The drive was disconnected."
            )
            XCTAssertFalse(left.isSaidInATable)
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

    // MARK: - Tests: every other change, on a real course

    /// The eight changes of rulings 223.6 and 223.8 stopped part of the way:
    /// the title, the rows, and what each button leaves. Put Everything Back
    /// leaves every page as it was, none new among them and none under
    /// another name; Finish leaves the pages of a change that never stopped.
    func testEveryOtherChangeIsPutBackOrFinished() async throws {
        for asked in ChangeLeftPartWayTests.everyOtherChange {
            for wish in [UndoSettleWish.everythingBack, .everythingMade] {
                let name: String = "\(asked.title) \(wish)"
                UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
                let made: AssistFixture.Made = try aSectionToChange(surface: asked.surface, days: [1, 2, 3], published: asked.startsPublished)
                let before: [String: Data] = try pages(of: made)
                let left: ChangeLeftPartWay = try await stoppedPartWay(asked, on: made, swap: 1, putBack: 0)
                XCTAssertEqual(left.title, asked.title, name)
                XCTAssertEqual(rowsSaid(by: left), asked.rows, name)
                let isAPublishOrAHide: Bool = asked.tool == "publish_pages" || asked.tool == "unpublish_pages"
                XCTAssertEqual(left.isSaidInATable, isAPublishOrAHide, name)
                XCTAssertNotEqual(try pages(of: made), before, "\(name): nothing was done")

                let stillLeft: ChangeLeftPartWay?
                var expected: [String: Data] = before
                if wish == .everythingBack {
                    stillLeft = await ChangesLeftPartWay.shared.putEverythingBack(left)
                } else {
                    stillLeft = await ChangesLeftPartWay.shared.finish(left)
                    UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
                    let whole: AssistFixture.Made = try aSectionToChange(surface: asked.surface, days: [1, 2, 3], published: asked.startsPublished)
                    _ = await AssistFixture.run(asked.tool, with: asked.arguments, on: whole.runner)
                    expected = try pages(of: whole)
                    XCTAssertNotEqual(expected, before, "\(name): the change changes nothing")
                }
                XCTAssertNil(stillLeft, name)
                let after: [String: Data] = try pages(of: made)
                XCTAssertEqual(after.keys.sorted(), expected.keys.sorted(), name)
                XCTAssertEqual(after, expected, name)
                XCTAssertNil(banner(of: made), "\(name): the banner stays")
                ChangesLeftPartWay.shared.forgetAll()
            }
        }
    }

    /// The numbers of a unit have a gap, so Make Room takes a file away: Day
    /// 4 becomes Day 5. Stopped with the page under both names, it is one
    /// page, still to do.
    func testAPageUnderBothItsNamesIsCountedOnce() async throws {
        let asked: Asked = ChangeLeftPartWayTests.makeRoom
        for wish in [UndoSettleWish.everythingBack, .everythingMade] {
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aSectionToChange(surface: asked.surface, days: [1, 2, 4], published: false)
            let before: [String: Data] = try pages(of: made)
            // Day 5 is written and Day 4 taken away; Day 4 is put back, and
            // Day 5 cannot be.
            let left: ChangeLeftPartWay = try await stoppedPartWay(asked, on: made, swap: 2, putBack: 0)
            let names: [String] = try names(in: made)
            XCTAssertTrue(names.contains("Unit 1, Day 4.md") && names.contains("Unit 1, Day 5.md"), "\(names)")
            XCTAssertEqual(rowsSaid(by: left), ["Still to do: 3 pages"])
            if wish == .everythingBack {
                let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
                XCTAssertNil(stillLeft)
                XCTAssertEqual(try pages(of: made), before)
            } else {
                let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.finish(left)
                XCTAssertNil(stillLeft)
                XCTAssertEqual(try self.names(in: made), ["Unit 1, Day 1.md", "Unit 1, Day 2.md", "Unit 1, Day 3.md", "Unit 1, Day 5.md"])
            }
            ChangesLeftPartWay.shared.forgetAll()
        }
    }

    /// A club reads its own word, on the alert and the banner; the model
    /// reads the class form.
    func testAClubReadsItsOwnWord() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeClub(noun: .meeting)
        roots.append(made.root)
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
        }
        XCTAssertTrue(outcome.summary.hasPrefix("Only some of the meetings were re-dated. Plantoir can"), outcome.summary)
        XCTAssertTrue(outcome.detail.hasPrefix("Only some of the classes were re-dated. Plantoir can"), outcome.detail)
        let left: ChangeLeftPartWay = try XCTUnwrap(banner(of: made))
        XCTAssertEqual(left.title, "Only some of the meetings were re-dated.")
        XCTAssertEqual(left.asItStandsNow().title, left.title)
        XCTAssertEqual(left.notMade.title, "The meetings were not re-dated.")
    }

    /// The step cannot be found again: the title alone, and never that
    /// nothing was changed or a hidden file's name.
    func testAStepThatCannotBeFoundAgainSaysItsTitleAlone() async throws {
        let asked: Asked = ChangeLeftPartWayTests.makeRoom
        let made: AssistFixture.Made = try aSectionToChange(surface: .menu, days: [1, 2, 3], published: false)
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        // The list cannot be read once the step is to be looked for.
        UndoKillPoints.putBackFailsAt = { (index: Int) -> Bool in
            UndoKillPoints.readOfTheListFails = { () -> Bool in return true }
            return index == 0
        }
        defer { UndoKillPoints.readOfTheListFails = nil }
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run(asked.tool, with: asked.arguments, on: made.runner)
        }
        XCTAssertNil(outcome.leftPartWay)
        XCTAssertEqual(outcome.summary, "Room was only partly made for classes.")
    }

    /// Plantoir's own tries tidy away the hidden file that held what a page
    /// held before: the error, whose words a change with no title still says,
    /// never names a file that is gone, and its step is still found.
    func testNoHiddenFileThatIsGoneIsNamed() async throws {
        let made: AssistFixture.Made = try aSectionToChange(surface: .menu, days: [1, 2, 3], published: false)
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        let step: JournaledStep = JournaledStep(course: made.course, section: 1, maker: UndoStepMaker.sheet("publishPages"))
        for day in [1, 2] {
            step.write("New \(day).", to: folder.appendingPathComponent("Unit 1, Day \(day).md"))
        }
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        do {
            try await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
                try await step.makeTryingAgain()
            }
            XCTFail("the step went in")
        } catch {
            guard case JournaledStepError.leftPartWay(_, _, let named) = error else {
                return XCTFail("\(error)")
            }
            let there: [String] = try names(in: made)
            for name in named {
                XCTAssertTrue(there.contains(name), "gone: \(name)")
            }
            XCTAssertTrue(named.isEmpty, "the tries no longer tidy it away: \(named)")
            XCTAssertFalse(error.localizedDescription.contains("hidden file"), error.localizedDescription)
            XCTAssertNotNil(ChangeLeftPartWay.from(error, change: .reDated, course: made.course, section: 1))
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
            outcome.detail.hasPrefix("Only some of Unit 1 was published. Plantoir can put everything back as it was, or finish the job. Published: 1 page. Hidden: 2 pages. Likely cause: "),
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
        let said: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNotNil(said?.anotherProgramsVersion)
        XCTAssertNil(banner(of: made))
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
        XCTAssertTrue(outcome.detail.hasPrefix("Only some of Unit 1 was published. Published: 1 page. Hidden: 2 pages. Likely cause: "), outcome.detail)
        XCTAssertNil(banner(of: made))
    }

    // MARK: - Tests: a later change of the same pages

    /// What the teacher does after Not Now is the newer wish, and is never
    /// taken back: the contract's own cases.
    func testALaterChangeIsNeverTakenBack() async throws {
        let block: [String: Any] = try XCTUnwrap(rules()["aLaterChange"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
            let outcome: AssistToolOutcome = await publishTheUnit(made)
            let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, "\(name): \(outcome.detail)")
            ChangesLeftPartWay.shared.keepsTryingEvery = .seconds(30)
            ChangesLeftPartWay.shared.notNow(left)
            StartOfYearLeftPartWayTests.Door.open()

            let then: [String: [Int]] = try XCTUnwrap(testCase["then"] as? [String: [Int]])
            for (what, days) in then {
                var pages: [String] = []
                for day in days {
                    pages.append("Unit 1, Day \(day)")
                }
                let tool: String = what == "publish" ? "publish_pages" : "unpublish_pages"
                let later: AssistToolOutcome = await AssistFixture.run(tool, with: ["pages": pages], on: made.runner)
                XCTAssertNil(later.leftPartWay, name)
                XCTAssertNil(later.saveStopped, name)
            }
            switch testCase["press"] as? String {
            case "aTry":
                ChangesLeftPartWay.shared.keepsTryingEvery = .milliseconds(20)
                ChangesLeftPartWay.shared.notNow(left)
            case "putEverythingBack":
                _ = await ChangesLeftPartWay.shared.putEverythingBack(left)
            case "finish":
                _ = await ChangesLeftPartWay.shared.finish(left)
            default:
                XCTFail("\(name): nothing pressed")
            }
            let isGone: Bool = await until { return banner(of: made) == nil }
            XCTAssertTrue(isGone, "\(name): the banner stays")
            XCTAssertEqual(try publishedDays(made), testCase["expectPublished"] as? [Int], name)
            let fold: UndoFold = try UndoJournalLocation.theOneListOfATest().read()
            XCTAssertTrue(fold.inFlight.isEmpty, "\(name): a step is still in flight")
            var done: Int = 0
            for record in fold.stepsOnTheList where record.phase == .done {
                done += 1
            }
            XCTAssertEqual(done, testCase["steps"] as? Int, name)
            let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
            for file in try FileManager.default.contentsOfDirectory(atPath: folder.path) {
                XCTAssertFalse(file.contains(UndoSwap.stagedMarker), "\(name): left hidden: \(file)")
            }
            ChangesLeftPartWay.shared.forgetAll()
        }
        XCTAssertTrue(
            ActivityTrail.store.activityText(includingPrompts: false).contains("because a later change took its place; it is not judged again")
        )
    }

    /// Hiding is the same: only some of the unit was hidden, and some of its
    /// pages, the one already hidden among them, are hidden again.
    func testHidingSomeOfThePagesAgainKeepsTheOneHiddenFirst() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        StartOfYearLeftPartWayTests.Door.open()
        _ = await publishTheUnit(made)
        XCTAssertEqual(try publishedDays(made), [1, 2, 3])
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run("unpublish_pages", with: ["pages": ["Unit 1"]], on: made.runner)
        }
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        let stillPublished: [Int] = try publishedDays(made)
        XCTAssertEqual(stillPublished.count, 2)
        ChangesLeftPartWay.shared.notNow(left)
        StartOfYearLeftPartWayTests.Door.open()

        // The page already hidden, and one that is not.
        var pages: [String] = []
        for day in [1, 2, 3] where !stillPublished.contains(day) {
            pages.append("Unit 1, Day \(day)")
        }
        let alsoHidden: Int = try XCTUnwrap(stillPublished.first)
        let staysPublished: Int = try XCTUnwrap(stillPublished.last)
        pages.append("Unit 1, Day \(alsoHidden)")
        _ = await AssistFixture.run("unpublish_pages", with: ["pages": pages], on: made.runner)
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(stillLeft)
        XCTAssertEqual(try publishedDays(made), [staysPublished])
    }

    /// The sheet's own look says a page is published already, and there is
    /// no Go to press: that answer holds too.
    func testAPageTheSheetSaysIsPublishedStaysPublished() async throws {
        for pages in [["Unit 1, Day 1"], ["Unit 1"]] {
            UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
            let left: ChangeLeftPartWay = try await partWay(made)
            ChangesLeftPartWay.shared.notNow(left)
            StartOfYearLeftPartWayTests.Door.open()
            if pages == ["Unit 1"] {
                // The two others are published by hand, so the unit is.
                for day in [2, 3] {
                    let page: URL = AssistFixture.pageURL(of: "Unit 1, Day \(day)", in: made.course)
                    let text: String = try String(contentsOf: page, encoding: .utf8)
                    let shown: (text: String, outcome: FrontmatterWriteOutcome) = AssistPageVisibility.setting(
                        published: true, in: text, forSection: 1, isSectionLocal: true
                    )
                    try shown.text.write(to: page, atomically: true, encoding: .utf8)
                }
            }
            let published: [Int] = try publishedDays(made)
            let look: AssistToolOutcome = await AssistFixture.run("plan_publish_pages", with: ["pages": pages], on: made.runner)
            XCTAssertTrue(look.detail.contains("already been published"), look.detail)
            let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
            XCTAssertNil(stillLeft)
            XCTAssertEqual(try publishedDays(made), published)
            ChangesLeftPartWay.shared.forgetAll()
        }
    }

    /// What the later step found right is in its begin, so it holds whoever
    /// settles the first one; with nothing left part way it is not written.
    func testALaterStepSaysWhatItFoundRight() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let left: ChangeLeftPartWay = try await partWay(made)
        ChangesLeftPartWay.shared.notNow(left)
        StartOfYearLeftPartWayTests.Door.open()
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], on: made.runner)
        let later: UndoStepRecord = try XCTUnwrap(UndoJournalLocation.theOneListOfATest().read().stepsOnTheList.last)
        let found: [String] = try XCTUnwrap(later.step.foundRight)
        XCTAssertEqual(found.count, 1)
        XCTAssertTrue(found[0].hasSuffix("/Unit 1, Day 1.md"), found[0])
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(stillLeft)

        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]], on: made.runner)
        let last: UndoStepRecord = try XCTUnwrap(UndoJournalLocation.theOneListOfATest().read().stepsOnTheList.last)
        XCTAssertGreaterThan(last.step.seq, later.step.seq)
        XCTAssertNil(last.step.foundRight)
        XCTAssertEqual(try publishedDays(made), [1, 2, 3])
    }

    /// A try put Day 1 back while the later command was saving its copy of
    /// the course: Day 1 was asked for, so it is written with the others.
    func testAPageHiddenSinceItWasFoundRightIsWritten() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let left: ChangeLeftPartWay = try await partWay(made)
        let graph: AssistSectionGraph = AssistSectionGraph.read(forSection: 1, in: made.course, workspaceURL: made.root)
        let plan: AssistPublishPlan = AssistPublishPlanner.planPublishing(
            titles: ["Unit 1, Day 1", "Unit 1, Day 2"], onOrAfter: nil, before: nil, graph: graph,
            classPages: ClassPages.list(forSection: 1, in: made.course), forSection: 1, in: made.course
        )
        StartOfYearLeftPartWayTests.Door.open()
        let stillLeft: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(stillLeft)
        XCTAssertEqual(try publishedDays(made), [])
        _ = try await AssistPublishPlanner.apply(plan, forSection: 1, in: made.course)
        XCTAssertEqual(try publishedDays(made), [1, 2])
    }

    /// Published again, and stopped part way again: the later one is settled
    /// first, and then nothing of either is left.
    func testTwoChangesLeftPartWayAreSettledTheLaterFirst() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let first: ChangeLeftPartWay = try await partWay(made)
        ChangesLeftPartWay.shared.notNow(first)
        StartOfYearLeftPartWayTests.Door.open()
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        let second: ChangeLeftPartWay = try await partWay(made)
        ChangesLeftPartWay.shared.notNow(second)
        XCTAssertEqual(try publishedDays(made), [1, 2])
        StartOfYearLeftPartWayTests.Door.open()

        let tooSoon: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(first)
        XCTAssertNotNil(tooSoon)
        XCTAssertEqual(try publishedDays(made), [1, 2])
        let laterOne: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(second)
        XCTAssertNil(laterOne)
        XCTAssertEqual(try publishedDays(made), [1])
        XCTAssertNotNil(banner(of: made))
        let earlierOne: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(first)
        XCTAssertNil(earlierOne)
        XCTAssertEqual(try publishedDays(made), [])
        XCTAssertNil(banner(of: made))
    }

    /// Plantoir is gone before any try: the next launch leaves the later
    /// change alone too.
    func testARecoveryAtTheNextLaunchLeavesTheLaterChange() async throws {
        // Recovery settles only a step whose front page it can keep true.
        UndoMaintainers.registerTheAppsFrontPage()
        defer { UndoMaintainers.forget("sectionFrontPage") }
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        _ = await publishTheUnit(made)
        StartOfYearLeftPartWayTests.Door.open()
        _ = await AssistFixture.run("publish_pages", with: ["pages": ["Unit 1, Day 2"]], on: made.runner)
        let list: UndoJournal = UndoJournalLocation.theOneListOfATest()
        let atLaunch: UndoJournal = UndoJournal(folderURL: list.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in false })
        let root: URL = made.root
        await UndoRecovery.recoverAndRederive(atLaunch, resolveRoot: { (_: UndoWorkingFolder) -> URL? in root })
        XCTAssertEqual(try publishedDays(made), [2])
    }

    /// Another window opening the folder put everything back: Finish has
    /// nothing to finish, and says that nothing was made.
    func testFinishAfterItWasPutBackElsewhereSaysSo() async throws {
        // Recovery settles only a step whose front page it can keep true.
        UndoMaintainers.registerTheAppsFrontPage()
        defer { UndoMaintainers.forget("sectionFrontPage") }
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        StartOfYearLeftPartWayTests.Door.open()
        await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (folder: UndoWorkingFolder) -> URL? in UndoReach.root(for: folder) },
            settlingStepsLeftHere: true
        )
        XCTAssertEqual(try publishedDays(made), [])
        let answered: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.finish(left)
        let said: StoppedChange = StoppedChange(try XCTUnwrap(answered, "Finish looks as if it worked"))
        XCTAssertEqual(said.title, "Unit 1 was not published.")
        XCTAssertEqual(said.paragraphs, ["Nothing was changed."])
        XCTAssertEqual(said.tryAgainButton, "Try Again")
        XCTAssertNil(said.leftPartWay)
    }

    /// Text edited on a page since does not move it to the other row.
    func testAPageEditedSinceStaysInItsRow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        let page: URL = AssistFixture.pageURL(of: "Unit 1, Day 1", in: made.course)
        let text: String = try String(contentsOf: page, encoding: .utf8)
        try (text + "\nA line more.\n").write(to: page, atomically: true, encoding: .utf8)
        XCTAssertEqual(left.asItStandsNow().rows, left.rows)
        XCTAssertEqual(left.asItStandsNow().pageRows, left.pageRows)
    }

    // MARK: - Tests: the alert

    /// The three buttons and their keys over Make Room for Classes…, whose
    /// pages are counted; Finish finishes, and the sheet goes.
    func testTheAlertHasItsThreeButtons() async throws {
        let asked: Asked = ChangeLeftPartWayTests.makeRoom
        let made: AssistFixture.Made = try aSectionToChange(surface: .menu, days: [1, 2, 3], published: false)
        let left: ChangeLeftPartWay = try await stoppedPartWay(asked, on: made, swap: 1, putBack: 0)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .makeRoom, course: made.course, sectionNumber: 1, title: "Make Room", item: .makeRoomForClasses
        )
        let closed: Closed = Closed()
        let host: SheetHost = sheet(of: model, closed: closed)
        model.show(finished: outcome(of: left))
        XCTAssertNil(ChangeLeftPartWayTests.pagesTable(in: host), "a counted change has a table")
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
        XCTAssertTrue(words.contains(asked.title), words)
        XCTAssertTrue(words.contains("Done: 1 page\n\nStill to do: 2 pages\n\nLikely cause: "), words)
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert), "no icon")
        // Finish pressed: the rest is made, and the sheet is let go.
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == "Finish" {
            button.performClick(nil)
        }
        let isClosed: Bool = await until { return closed.isPressed }
        XCTAssertTrue(isClosed, "the sheet stays")
        XCTAssertEqual(
            try names(in: made), ["Unit 1, Day 1.md", "Unit 1, Day 2.md", "Unit 1, Day 3.md", "Unit 1, Day 4.md"]
        )
    }

    // MARK: - Tests: the table of a publish or a hide (ruling 224.1)

    /// The contract's own cases: each page and what it is now, in the
    /// Finder's order over the whole table, two pages of one name included.
    func testTheTableIsTheContracts() async throws {
        let block: [String: Any] = try XCTUnwrap(rules()["table"] as? [String: Any])
        let most: [String: Any] = try XCTUnwrap(block["mostRowsShown"] as? [String: Any])
        XCTAssertEqual(PageListTable.mostRowsShown, most["mac"] as? Int)
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 3)
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let left: UndoLeftPartWay = try await partWay(made).left
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing()
            for page in try XCTUnwrap(testCase["done"] as? [String]) {
                standing.done.append("courses/ICS3U/A/\(page).md")
            }
            for page in try XCTUnwrap(testCase["toDo"] as? [String]) {
                standing.stillToDo.append("courses/ICS3U/B/\(page).md")
            }
            let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
                what: "Unit 3", isSeveral: false, isAWholeUnit: true
            )
            let isAHide: Bool = testCase["change"] as? String == "hidden"
            let said: ChangeLeftPartWay = try XCTUnwrap(ChangeLeftPartWay(
                isAHide ? .hidden(asked) : .published(asked), noun: .class, left: left, standing: standing
            ))
            var rows: [[String]] = []
            var places: Set<Int> = []
            for row in said.pageRows {
                rows.append([row.page, row.says])
                places.insert(row.id)
            }
            XCTAssertEqual(rows, testCase["expect"] as? [[String]], name)
            XCTAssertEqual(places.count, rows.count, "\(name): two rows are one to the table")
            XCTAssertTrue(said.isSaidInATable, name)
            XCTAssertEqual(said.factsUnderTheTable, [FactsQuestionRow(
                label: "Likely cause", value: "The drive was disconnected, or another program changed a page"
            )], name)
            // The counts are an assistant's: beside the table they are not
            // said. A guard: the names they replaced were not said here either.
            XCTAssertEqual(said.paragraphsUnderTheTitle, [
                "Plantoir can put everything back as it was, or finish the job.",
                "Likely cause: The drive was disconnected, or another program changed a page",
            ], name)
        }
    }

    /// The classes unticked at Deploy are hidden first (#475). That hide left
    /// part way is the same table, with its buttons, and nothing is deployed.
    func testAHideAtDeployLeftPartWayIsTheTableAndNothingIsDeployed() async throws {
        let made: AssistFixture.Made = try aSectionToChange(surface: .menu, days: [1, 2, 3], published: true)
        let asked: Asked = ChangeLeftPartWayTests.everyOtherChange[1]
        XCTAssertEqual(asked.tool, "unpublish_pages")
        let left: ChangeLeftPartWay = try await stoppedPartWay(asked, on: made, swap: 1, putBack: 0)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .laterClassesAtDeploy, course: made.course, sectionNumber: 1,
            title: AssistWording.laterClassesTitle(noun: .class), item: nil
        )
        var answers: [LaterClassesAnswer] = []
        model.answerAtDeploy = { (answer: LaterClassesAnswer) in
            answers.append(answer)
            model.answerAtDeploy = nil
        }
        let closed: Closed = Closed()
        let host: SheetHost = sheet(of: model, closed: closed)
        model.stage = .working
        model.showInTheTable(left)
        XCTAssertEqual(answers, [.cancelled], "the deploy still waits, or goes on")
        await host.settle()
        let table: NSTableView = try XCTUnwrap(ChangeLeftPartWayTests.pagesTable(in: host), "no table of pages")
        XCTAssertEqual(table.numberOfRows, 2)
        XCTAssertEqual(nowColumn(of: model), ["Hidden", "Published"])
        try press("\u{1b}", code: 53, in: host)
        XCTAssertTrue(closed.isPressed, "Escape did not leave")
        XCTAssertNotNil(banner(of: made), "no banner after Not Now")
        XCTAssertEqual(answers, [.cancelled])
    }

    /// The window at Deploy takes that way, before the answer as a sentence,
    /// and a hide left part way never counts as done.
    func testTheAnswerAtDeployShowsTheTable() throws {
        let window: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Section/SectionDetailVerbs.swift")
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: window, encoding: .utf8))
        let answer: String = try XCTUnwrap(code.components(separatedBy: "func answerAtDeploy(").last)
        XCTAssertTrue(answer.contains("var stillShowing: Bool = outcome.leftPartWay != nil"))
        let table: Range<String.Index> = try XCTUnwrap(answer.range(of: "model.showInTheTable(left)"), "no table at Deploy")
        let sentence: Range<String.Index> = try XCTUnwrap(answer.range(of: "model.body = outcome.summary"))
        XCTAssertLessThan(table.lowerBound, sentence.lowerBound)
    }

    /// A button that did not work: the same step again, still with no alert,
    /// its rows as the pages are now.
    func testAButtonThatDidNotWorkShowsTheRowsAsTheyAreNow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = publishPages(made)
        let host: SheetHost = sheet(of: model, closed: Closed())
        model.show(finished: outcome)
        await host.settle()
        XCTAssertEqual(nowColumn(of: model), ["Published", "Hidden", "Hidden"])
        let second: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
        let published: String = try String(contentsOf: second, encoding: .utf8)
            .replacingOccurrences(of: "publish: false", with: "publish: true")
        try published.write(to: second, atomically: true, encoding: .utf8)
        // The door is still shut.
        let hasWorked: Bool = await model.settle(try XCTUnwrap(model.leftPartWay), .everythingMade)
        XCTAssertFalse(hasWorked)
        await host.settle()
        XCTAssertEqual(nowColumn(of: model), ["Published", "Published", "Hidden"])
        XCTAssertNil(host.sheet?.attachedSheet, "an alert over the sheet")
        XCTAssertNil(banner(of: made))
    }

    /// The window closed while a button was at work, and it did not work.
    func testTheSheetGoneWhileAButtonWorksIsNotNow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = publishPages(made)
        model.show(finished: outcome)
        let left: ChangeLeftPartWay = try XCTUnwrap(model.leftPartWay)
        // Gone by the time the button's work is done.
        model.sheetHasGone = true
        let hasWorked: Bool = await model.settle(left, .everythingBack)
        XCTAssertFalse(hasWorked)
        XCTAssertNotNil(banner(of: made), "nothing says it any more")
        XCTAssertEqual(ChangesLeftPartWay.shared.waiting.count, 1)
    }

    /// Put back by another window: nothing is part way, so it is the
    /// ordinary alert over the choice, and never the table.
    func testPutBackElsewhereIsTheOrdinaryAlert() async throws {
        // Recovery settles only a step whose front page it can keep true.
        UndoMaintainers.registerTheAppsFrontPage()
        defer { UndoMaintainers.forget("sectionFrontPage") }
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = publishPages(made)
        model.show(finished: outcome)
        let left: ChangeLeftPartWay = try XCTUnwrap(model.leftPartWay)
        StartOfYearLeftPartWayTests.Door.open()
        await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (folder: UndoWorkingFolder) -> URL? in UndoReach.root(for: folder) },
            settlingStepsLeftHere: true
        )
        let hasWorked: Bool = await model.settle(left, .everythingMade)
        XCTAssertFalse(hasWorked)
        XCTAssertNil(model.leftPartWay)
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertEqual(model.stoppedChange?.title, "Unit 1 was not published.")
        model.theSheetWentAway()
        XCTAssertNil(banner(of: made), "a banner for a change that is put back")
    }

    /// Sixteen rows show, and a longer list scrolls inside the table, so the
    /// buttons stay on the smallest screen (`CopyPageChecklist.tallestSheet`). The plan shown again after the table is
    /// fitted to itself, and the wheel between them moves nothing.
    func testTheTableShowsSixteenRowsAndTheSheetComesBackToItsSize() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let left: UndoLeftPartWay = try await partWay(made).left
        var heights: [Int: CGFloat] = [:]
        for count in [5, 16, 17, 40] {
            let model: SectionVerbSheetModel = publishPages(made)
            model.show(finished: outcome(of: try change(of: count, left: left)))
            heights[count] = PageTablesSheetTests.fittingSize(
                of: SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
            ).height
        }
        print("ChangeLeftPartWayTests: the sheet's height by rows \(heights)")
        let five: CGFloat = try XCTUnwrap(heights[5])
        let tallest: CGFloat = try XCTUnwrap(heights[16])
        XCTAssertEqual(tallest - five, 11 * ListTableMetrics.rowHeight, accuracy: 0.5)
        XCTAssertEqual(try XCTUnwrap(heights[17]), tallest, accuracy: 0.5, "17 rows make the sheet taller than 16")
        XCTAssertLessThanOrEqual(try XCTUnwrap(heights[40]), CopyPageChecklist.tallestSheet)

        let model: SectionVerbSheetModel = publishPages(made)
        model.show(planned: AssistToolOutcome.planned("", plan: "the plan", table: AssistPlanTable(
            summary: "One page.",
            rows: [AssistPlanTable.Row(
                position: 1, title: "Unit 1, Day 1", folder: "All Classes",
                change: .willBecomeVisible, whatChanges: "will be visible"
            )],
            notes: []
        )))
        let host: SheetHost = sheet(of: model, closed: Closed())
        let sheet: NSWindow = try XCTUnwrap(host.sheet)
        let plan: CGFloat = sheet.contentLayoutRect.height
        model.stage = .working
        model.show(finished: outcome(of: try change(of: 16, left: left)))
        await host.settle()
        XCTAssertEqual(sheet.contentLayoutRect.height, tallest, accuracy: 0.5)
        let table: NSTableView = try XCTUnwrap(ChangeLeftPartWayTests.pagesTable(in: host))
        let scroll: NSScrollView = try XCTUnwrap(table.enclosingScrollView)
        XCTAssertTrue(scroll.contentView.documentVisibleRect.contains(table.rect(ofRow: 15)), "the sixteenth row is not in view")
        model.stage = .working
        await host.settle()
        XCTAssertEqual(sheet.contentLayoutRect.height, tallest, accuracy: 0.5, "the sheet shrank to the wheel")
        model.stage = .planned
        await host.settle()
        XCTAssertEqual(sheet.contentLayoutRect.height, plan, accuracy: 0.5, "the plan is left in the table's sheet")
        XCTAssertFalse(host.reachedAScreen, "the sheet reached a display")
    }

    /// A step of the same sheet, with no alert over it: a row for each page
    /// under Page and Now. Return is Finish, and the sheet goes.
    func testOnlySomeOfAUnitIsATableInTheSheet() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let closed: Closed = Closed()
        let model: SectionVerbSheetModel = publishPages(made)
        let host: SheetHost = sheet(of: model, closed: closed)
        model.show(finished: outcome)
        await host.settle()
        XCTAssertNil(host.sheet?.attachedSheet, "an alert over the sheet")
        let table: NSTableView = try XCTUnwrap(ChangeLeftPartWayTests.pagesTable(in: host), "no table of pages")
        XCTAssertEqual(table.numberOfRows, 3)
        XCTAssertNil(banner(of: made), "the banner is shown before Not Now")

        StartOfYearLeftPartWayTests.Door.open()
        try press("\r", code: 36, in: host)
        let isClosed: Bool = await until { return closed.isPressed }
        XCTAssertTrue(isClosed, "Return did not finish")
        XCTAssertEqual(try publishedDays(made), [1, 2, 3])
        host.presentation.isShown = false
        let isGone: Bool = await until { return model.sheetHasGone }
        XCTAssertTrue(isGone)
        XCTAssertNil(banner(of: made), "the banner stands though the change is made")
    }

    /// Escape is Not Now: nothing changes, and the banner stands.
    func testEscapeAtTheTableIsNotNow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let closed: Closed = Closed()
        let model: SectionVerbSheetModel = publishPages(made)
        let host: SheetHost = sheet(of: model, closed: closed)
        model.show(finished: outcome)
        await host.settle()
        try press("\u{1b}", code: 53, in: host)
        XCTAssertTrue(closed.isPressed, "Escape did not leave")
        XCTAssertNotNil(banner(of: made), "no banner after Not Now")
        XCTAssertEqual(try publishedDays(made), [1])
        host.presentation.isShown = false
        let isGone: Bool = await until { return model.sheetHasGone }
        XCTAssertTrue(isGone)
        XCTAssertEqual(ChangesLeftPartWay.shared.waiting.count, 1)
    }

    /// The sheet goes with its window, no button pressed: Not Now.
    func testTheSheetGoneWithoutAButtonIsNotNow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = publishPages(made)
        let host: SheetHost = sheet(of: model, closed: Closed())
        model.show(finished: outcome)
        await host.settle()
        XCTAssertNil(banner(of: made))
        host.presentation.isShown = false
        let isSaid: Bool = await until { return banner(of: made) != nil }
        XCTAssertTrue(isSaid, "the sheet went, and nothing says it any more")
        XCTAssertEqual(try publishedDays(made), [1])
    }

    /// The window itself closes, with the sheet still asked for.
    func testTheWindowClosedUnderTheTableIsNotNow() async throws {
        let made: AssistFixture.Made = try aUnitHalfDone(surface: .menu)
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        let model: SectionVerbSheetModel = publishPages(made)
        let host: SheetHost = sheet(of: model, closed: Closed())
        model.show(finished: outcome)
        await host.settle()
        XCTAssertNil(banner(of: made))
        host.window.close()
        let isSaid: Bool = await until { return banner(of: made) != nil }
        XCTAssertTrue(isSaid, "the window closed, and nothing says it any more")
    }

    // MARK: - Helpers

    /// What each row of the sheet's table says its page is now.
    private func nowColumn(of model: SectionVerbSheetModel) -> [String] {
        var said: [String] = []
        for row in model.leftPartWay?.pageRows ?? [] {
            said.append(row.says)
        }
        return said
    }

    /// A unit of `count` pages, the first published and the rest not.
    private func change(of count: Int, left: UndoLeftPartWay) throws -> ChangeLeftPartWay {
        let unit: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
            what: "Unit 3", isSeveral: false, isAWholeUnit: true
        )
        let standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing(
            done: pages(1, named: "Unit 3, Day"), stillToDo: pages(count - 1, named: "Unit 4, Day")
        )
        return try XCTUnwrap(ChangeLeftPartWay(.published(unit), noun: .class, left: left, standing: standing))
    }

    /// Publish Pages…, before anything is asked.
    private func publishPages(_ made: AssistFixture.Made) -> SectionVerbSheetModel {
        return SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1,
            title: AssistWording.menuPublishPagesTitle(course: "ICS3U", section: "1"), item: .publishPages
        )
    }

    private func sheet(of model: SectionVerbSheetModel, closed: Closed) -> SheetHost {
        let host: SheetHost = SheetHost(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                closed.isPressed = true
            }
        ))
        hosts.append(host)
        return host
    }

    private func outcome(of left: ChangeLeftPartWay) -> AssistToolOutcome {
        return AssistToolOutcome(
            summary: left.asSentences, detail: left.asSentences, shouldContinue: false, leftPartWay: left
        )
    }

    /// The table whose columns are Page and Now, if the sheet shows one.
    private static func pagesTable(in host: SheetHost) -> NSTableView? {
        for table in host.tables() where PageTablesSheetTests.titles(of: table) == ["Page", "Now"] {
            return table
        }
        return nil
    }

    /// One key, pressed and let go in the sheet.
    private func press(_ characters: String, code: UInt16, in host: SheetHost) throws {
        let sheet: NSWindow = try XCTUnwrap(host.sheet)
        for type in [NSEvent.EventType.keyDown, .keyUp] {
            sheet.sendEvent(try XCTUnwrap(NSEvent.keyEvent(
                with: type, location: .zero, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                windowNumber: sheet.windowNumber, context: nil,
                characters: characters, charactersIgnoringModifiers: characters, isARepeat: false, keyCode: code
            )))
        }
        host.pump()
    }

    /// The change a contract case names.
    private func change(of testCase: [String: Any]) throws -> SaveThatStopped.Change {
        let what: String = testCase["what"] as? String ?? ""
        let isAWholeUnit: Bool = testCase["isAWholeUnit"] as? Bool ?? false
        let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
            what: what, isSeveral: what.hasPrefix("The pages you"), isAWholeUnit: isAWholeUnit,
            isFromASheet: testCase["fromASheet"] as? Bool ?? false
        )
        let changes: [String: SaveThatStopped.Change] = [
            "published": .published(asked), "hidden": .hidden(asked), "madeReady": .madeReady(course: "ICS3U", section: 1),
            "duplicated": .duplicated, "madeRoom": .madeRoom, "reDated": .reDated,
            "added": .added(count: testCase["count"] as? Int ?? 1),
        ]
        return try XCTUnwrap(changes[try XCTUnwrap(testCase["change"] as? String)])
    }

    /// Unit 1's classes on days the section does not meet, and the days it does.
    private func aSectionToChange(surface: AssistToolRunner.Surface, days: [Int], published: Bool) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        try SectionTimetableStore.applyRememberTimetable(try SectionTimetableStore.planRememberTimetable(
            dates: ["2026-09-08", "2026-09-10", "2026-09-15", "2026-09-17", "2026-09-22", "2026-09-24", "2026-09-29", "2026-10-01"],
            source: "timetable.xlsx, block H", forSection: 1, in: made.course
        ))
        for day in days {
            try AssistFixture.write(
                page: "Unit 1, Day \(day)", publish: published ? "true" : "false",
                date: String(format: "2026-09-%02d", 11 + day), body: "Day \(day).", in: made.course
            )
        }
        return made
    }

    /// Asks for the change with a door that stops at `swap` and cannot put
    /// back `putBack`, and opens the door again.
    private func stoppedPartWay(
        _ asked: Asked, on made: AssistFixture.Made, swap: Int, putBack: Int
    ) async throws -> ChangeLeftPartWay {
        StartOfYearLeftPartWayTests.Door([
            "fileInUseAtSwap": swap, "putBackFailsAt": putBack, "everythingStaysInUse": true,
        ]).shut()
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run(asked.tool, with: asked.arguments, on: made.runner)
        }
        StartOfYearLeftPartWayTests.Door.open()
        XCTAssertTrue(outcome.summary.hasPrefix(asked.title), outcome.summary)
        return try XCTUnwrap(asked.surface == .menu ? outcome.leftPartWay : banner(of: made), outcome.summary)
    }

    private func rowsSaid(by left: ChangeLeftPartWay) -> [String] {
        var said: [String] = []
        for row in left.rows where row.label != "Likely cause" {
            said.append("\(row.label): \(row.value)")
        }
        return said
    }

    /// Every page of the course, by its place inside it.
    private func pages(of made: AssistFixture.Made) throws -> [String: Data] {
        let folder: String = made.course.directoryURL.standardizedFileURL.path
        var pages: [String: Data] = [:]
        for (path, data) in try StartOfYearLeftPartWayTests.everyFile(under: made.course.directoryURL) where path.contains("/section1/") {
            pages[String(path.dropFirst(folder.count))] = data
        }
        return pages
    }

    private func names(in made: AssistFixture.Made) throws -> [String] {
        return try FileManager.default.contentsOfDirectory(
            atPath: ClassPages.folderURL(forSection: 1, in: made.course).path
        ).sorted()
    }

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

    private func partWay(_ made: AssistFixture.Made) async throws -> ChangeLeftPartWay {
        let outcome: AssistToolOutcome = await publishTheUnit(made)
        return try XCTUnwrap(outcome.leftPartWay, outcome.detail)
    }

    private func publishedCount(_ made: AssistFixture.Made) throws -> Int {
        return try publishedDays(made).count
    }

    private func publishedDays(_ made: AssistFixture.Made) throws -> [Int] {
        var published: [Int] = []
        for day in 1...3 {
            let page: URL = AssistFixture.pageURL(of: "Unit 1, Day \(day)", in: made.course)
            if try String(contentsOf: page, encoding: .utf8).contains("publish: true") {
                published.append(day)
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
