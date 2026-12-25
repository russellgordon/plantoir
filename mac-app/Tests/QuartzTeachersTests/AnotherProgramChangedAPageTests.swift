import AppKit
import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

/// Another program saved a page at the moment Plantoir did (#1068; rulings
/// 223.7, 223.9 and 224.G1 to 224.G3): the teacher is told once, with the
/// page's name and a button that shows it, or for several pages a table. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenAnotherProgramChangedAPage`.
@MainActor
final class AnotherProgramChangedAPageTests: XCTestCase {

    // MARK: - Types

    /// How often the sheet was closed.
    private final class Closed {

        // MARK: - Stored properties

        var times: Int = 0
    }

    /// What Show in Finder was asked to show.
    private final class Shown {

        // MARK: - Stored properties

        var names: [String] = []
    }

    // MARK: - Stored properties

    private static let cause: String =
        "Likely cause: Obsidian, or a sync service such as iCloud Drive, saved the page at the same moment"
    private static let keptRow: String =
        "Also kept: “Unit 1, Day 1 (kept by Undo)”, the page as the other program saved it"

    private var roots: [URL] = []
    private var hosts: [SheetHost] = []
    private var lockedPages: [URL] = []
    private var listFolder: URL = URL(fileURLWithPath: "/")

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "another-program-trail")
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("another-program-list-\(UUID().uuidString)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        openTheDoor()
        FolderActions.showInFinderRecorder = nil
        ChangesLeftPartWay.shared.forgetAll()
        for host in hosts {
            if let sheet = host.sheet, let alert = sheet.attachedSheet {
                sheet.endSheet(alert)
            }
            host.close()
        }
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        for page in lockedPages {
            try? setLocked(false, page)
        }
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        CourseActivity.reset()
    }

    // MARK: - Tests: the words

    func testTheWordsAreTheContracts() throws {
        let words: [String: String] = try XCTUnwrap(rules()["wording"] as? [String: String])
        let mine: [String: String] = [
            "reachedAsPublished": AnotherProgramChangedAPage.Wording.reachedAsPublished("{page}"),
            "reachedAsHidden": AnotherProgramChangedAPage.Wording.reachedAsHidden("{page}"),
            "openItInObsidian": AnotherProgramChangedAPage.Wording.openItInObsidian,
            "changedAtTheSameMoment": AnotherProgramChangedAPage.Wording.changedAtTheSameMoment("{page}"),
            "showButton": AnotherProgramChangedAPage.Wording.showButton,
            "okButton": AnotherProgramChangedAPage.Wording.okButton,
        ]
        XCTAssertEqual(mine, words)
        let several: [String: Any] = try XCTUnwrap(rules()["severalVersionsKept"] as? [String: Any])
        XCTAssertNil(several["appliesOn"], "it is said on both platforms")
        XCTAssertEqual(AnotherProgramChangedAPage.Wording.keptBesideYours, several["sentence"] as? String)
        XCTAssertEqual(AnotherProgramChangedAPage.Wording.alsoKeptColumn, several["column"] as? String)
    }

    /// Whether another program wrote is read from what is kept beside the page.
    func testWhatIsKeptBesideThePageDecides() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["onePageCases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 4)
        let folder: URL = try aFolder()
        let change: UndoFileChange = UndoFileChange(
            relativePath: "Day 1.md", before: Data("before".utf8), after: Data("after".utf8)
        )
        let name: String = ".Day 1.md" + UndoSwap.stagedMarker + "1-0-orig"
        let contents: [String: String] = [
            "whatThePageHeldBefore": "before", "theSameAsThePublishedPage": "after", "somethingElse": "another program's",
        ]
        for testCase in cases {
            let kept: String = try XCTUnwrap(testCase["keptBesideThePage"] as? String)
            var names: [String] = []
            if kept != "nothing" {
                try XCTUnwrap(contents[kept], kept).write(
                    to: folder.appendingPathComponent(name), atomically: true, encoding: .utf8
                )
                names.append(name)
            }
            XCTAssertEqual(
                UndoLeftPartWay.anotherProgramWrote(names, beside: change, root: folder), testCase["says"] as? Bool, kept
            )
        }
    }

    // MARK: - Tests: one page alone (rulings 223.7 and 224.G2)

    /// Published, or hidden, as one step on the Undo list, and said once: the
    /// answer behind the alert does not say it again.
    func testOnePageSaysAnotherChangeReachedIt() async throws {
        for publishes in [true, false] {
            let made: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: !publishes)
            race(into: "Unit 1, Day 1.md")
            let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: publishes, on: made)
            let said: AnotherProgramChangedAPage = try XCTUnwrap(outcome.anotherProgramChanged, outcome.detail)
            XCTAssertEqual(
                said.title,
                "Another change reached “Unit 1, Day 1” as it was \(publishes ? "published" : "hidden")."
            )
            XCTAssertEqual(said.paragraphsUnderTheTitle, [
                "Open it in Obsidian to check it.",
                AnotherProgramChangedAPageTests.cause, AnotherProgramChangedAPageTests.keptRow,
            ])
            XCTAssertNil(outcome.leftPartWay)
            XCTAssertNil(outcome.saveStopped)
            XCTAssertFalse(outcome.summary.contains("Another change"), outcome.summary)
            XCTAssertEqual(try isPublished("Unit 1, Day 1", in: made), publishes)
            XCTAssertTrue(try text(of: "Unit 1, Day 1 (kept by Undo)", in: made).contains("Edited in Obsidian"))
            try noHiddenFileIsLeft(in: made)
            XCTAssertEqual(try UndoJournalLocation.theOneListOfATest().read().stepsOnTheList.count, 1)
        }
    }

    /// Asked for as a unit whose other classes were published already: one
    /// page is changed, so it is that page's message.
    func testAUnitWithOnePageLeftToPublishNamesThePage() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1, 2], published: true)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "Day 1.", in: made.course)
        race(into: "Unit 1, Day 1.md")
        let outcome: AssistToolOutcome = await change(["Unit 1"], publishes: true, on: made)
        XCTAssertEqual(
            outcome.anotherProgramChanged?.title, "Another change reached “Unit 1, Day 1” as it was published.", outcome.detail
        )
    }

    /// Both programs saved the same page: nothing is kept, and no row says so.
    func testNothingKeptHasNoRowForIt() async throws {
        let pattern: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: false)
        _ = await change(["Unit 1, Day 1"], publishes: true, on: pattern)
        let asPublished: String = try text(of: "Unit 1, Day 1", in: pattern)

        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: false)
        race(into: "Unit 1, Day 1.md", saving: asPublished)
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
        let said: AnotherProgramChangedAPage = try XCTUnwrap(outcome.anotherProgramChanged, outcome.detail)
        XCTAssertEqual(
            said.paragraphsUnderTheTitle, ["Open it in Obsidian to check it.", AnotherProgramChangedAPageTests.cause]
        )
        XCTAssertEqual(said.filesToShow.count, 1)
        try noHiddenFileIsLeft(in: made)
    }

    /// A class and the page it links to are two pages: the change is left
    /// part way, as for any other of several.
    func testAClassWithALinkedPageIsTwoPages() async throws {
        // Either page first: which one the step names first is not said.
        for raced in ["Unit 1, Day 1.md", "Watt.md"] {
            let made: AssistFixture.Made = try aSection(surface: .menu, days: [], published: false)
            try "---\ntitle: Watt\npublishForSection1: false\ncreatedSection1: 2026-02-01T07:00:00.000-0400\n---\n\nA watt.\n"
                .write(to: made.course.directoryURL.appendingPathComponent("Concepts/Watt.md"), atomically: true, encoding: .utf8)
            try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "See [[Watt]].", in: made.course)
            try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "Two.", in: made.course)
            race(into: raced)
            let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
            XCTAssertNil(outcome.anotherProgramChanged)
            XCTAssertEqual(
                outcome.leftPartWay?.title, "Only some of the pages you ticked were published.", outcome.detail
            )
        }
    }

    /// An assistant, in the window or in another app, reads the same facts
    /// after its answer.
    func testAnAssistantReadsSentences() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try aSection(surface: surface, days: [1], published: false)
            race(into: "Unit 1, Day 1.md")
            let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
            XCTAssertNil(outcome.anotherProgramChanged)
            let sentences: String = "Another change reached “Unit 1, Day 1” as it was published. "
                + "Open it in Obsidian to check it. \(AnotherProgramChangedAPageTests.cause). "
                + "\(AnotherProgramChangedAPageTests.keptRow)."
            XCTAssertTrue(outcome.detail.hasSuffix(sentences), outcome.detail)
            XCTAssertTrue(outcome.summary.hasSuffix(sentences), outcome.summary)
            XCTAssertEqual(try isPublished("Unit 1, Day 1", in: made), true)
            try noHiddenFileIsLeft(in: made)
        }
    }

    /// The alert over Publish Pages…: OK is the default, Show in Finder shows
    /// the page with the version kept, and the sheet keeps its answer.
    func testTheAlertOverTheSheetShowsThePage() async throws {
        let shown: Shown = Shown()
        FolderActions.showInFinderRecorder = { (files: [URL]) in
            for file in files {
                shown.names.append(file.lastPathComponent)
            }
        }
        let closed: Closed = Closed()
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: false)
        race(into: "Unit 1, Day 1.md")
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
        let (model, host): (SectionVerbSheetModel, SheetHost) = aSheet(on: made, closed: closed)
        model.show(finished: outcome)
        let alert: NSWindow = try await theAlert(of: host, default: "OK")
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["OK": "\r", "Show in Finder": ""])
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("Another change reached “Unit 1, Day 1” as it was published."), words)
        XCTAssertNotNil(AlertIconShownTests.icon(in: alert), "no icon")
        press("Show in Finder", in: alert)
        let isShown: Bool = await until { return !shown.names.isEmpty }
        XCTAssertTrue(isShown)
        XCTAssertEqual(shown.names, ["Unit 1, Day 1.md", "Unit 1, Day 1 (kept by Undo).md"])
        XCTAssertEqual(closed.times, 0, "the sheet went with its answer")
        XCTAssertEqual(model.stage, .finished)
        XCTAssertNil(model.stoppedChange, "it would be said again")
    }

    // MARK: - Tests: a locked front page as well (#1175)

    /// Another program saved the one page, and the front page could not
    /// follow: the front page's message, its Done, then the other one, whose
    /// OK leaves the answer. MUST FAIL with the second message dropped.
    func testALockedFrontPageAndAnotherProgramsChangeAreBothRead() async throws {
        for publishes in [true, false] {
            let closed: Closed = Closed()
            let (made, outcome): (AssistFixture.Made, AssistToolOutcome) = try await bothHappen(publishes: publishes)
            let (model, host): (SectionVerbSheetModel, SheetHost) = aSheet(on: made, closed: closed)
            model.show(finished: outcome)
            let first: NSWindow = try await theAlert(of: host, default: "Try Again")
            let firstWords: String = StoppedChangeAlertTests.words(in: first).joined(separator: "|")
            XCTAssertTrue(firstWords.contains("The section’s front page still shows"), firstWords)
            XCTAssertFalse(firstWords.contains("Another change"), firstWords)

            press("Done", in: first)
            let second: NSWindow = try await theAlert(of: host, default: "OK")
            try theOtherProgramIsSaid(in: second, publishes: publishes)
            XCTAssertEqual(closed.times, 0, "the sheet went with its answer")

            press("OK", in: second)
            let isRead: Bool = await until { return model.stoppedChange == nil && host.sheet?.attachedSheet == nil }
            XCTAssertTrue(isRead, "a message is still up")
            XCTAssertEqual(model.stage, .finished)
            XCTAssertEqual(model.body, outcome.summary)
            XCTAssertEqual(closed.times, 0, "the sheet went with its answer")
        }
    }

    /// Try Again says the front page again while it is locked, and the other
    /// message comes once it has worked. MUST FAIL with Try Again forgetting it.
    func testTheOtherProgramIsSaidOnceTryAgainHasWorked() async throws {
        let closed: Closed = Closed()
        let (made, outcome): (AssistFixture.Made, AssistToolOutcome) = try await bothHappen(publishes: true)
        let (model, host): (SectionVerbSheetModel, SheetHost) = aSheet(on: made, closed: closed, tryAgain: {
            (model: SectionVerbSheetModel) in
            guard let behind = model.stoppedChange?.frontPage else {
                return
            }
            Task { @MainActor in
                await model.tryTheFrontPageAgain(behind) {
                    return await made.runner.tryTheFrontPageAgain(behind)
                }
            }
        })
        model.show(finished: outcome)
        let firstStop: StoppedChange = try XCTUnwrap(model.stoppedChange)
        press("Try Again", in: try await theAlert(of: host, default: "Try Again"))
        let isSaidAgain: Bool = await until {
            guard let stop = model.stoppedChange else {
                return false
            }
            return stop != firstStop
        }
        XCTAssertTrue(isSaidAgain, "still locked, and nothing says so")
        XCTAssertNotNil(model.stoppedChange?.frontPage, "the other message came before the front page's was over")

        let again: NSWindow = try await theAlert(of: host, default: "Try Again")
        try setLocked(false, SectionIndexPointer.indexURL(forSection: 1, in: made.course))
        press("Try Again", in: again)
        let last: NSWindow = try await theAlert(of: host, default: "OK")
        try theOtherProgramIsSaid(in: last, publishes: true)
        XCTAssertTrue(
            try String(contentsOf: SectionIndexPointer.indexURL(forSection: 1, in: made.course), encoding: .utf8)
                .contains("![[Unit 1, Day 2]]")
        )
        press("OK", in: last)
        let isRead: Bool = await until { return model.stoppedChange == nil }
        XCTAssertTrue(isRead)
        XCTAssertEqual(model.body, outcome.summary)
    }

    /// The window closed under the front page's message: nobody is there to
    /// be told of the other. MUST FAIL with an alert left for a sheet that has gone.
    func testTheWindowClosedUnderTheFirstMessageSaysNoSecond() async throws {
        let (made, outcome): (AssistFixture.Made, AssistToolOutcome) = try await bothHappen(publishes: true)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "", item: .publishPages
        )
        model.show(finished: outcome)
        XCTAssertNotNil(model.stoppedChange?.frontPage)
        model.theSheetWentAway()
        XCTAssertNil(model.stoppedChange)
    }

    // MARK: - Tests: one page alone that Plantoir could not finish (ruling 224.G3)

    /// The drive went as the page went in: no other program wrote, so the
    /// title says what Plantoir could not do, with the three ways out.
    func testADisconnectedDriveIsNotAnotherProgram() async throws {
        for publishes in [true, false] {
            for wish in [UndoSettleWish.everythingBack, .everythingMade] {
                let made: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: !publishes)
                theDriveGoes()
                let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: publishes, on: made)
                XCTAssertNil(outcome.anotherProgramChanged)
                let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
                XCTAssertEqual(
                    left.title, "Plantoir could not finish \(publishes ? "publishing" : "hiding") “Unit 1, Day 1”."
                )
                XCTAssertEqual(left.paragraphsUnderTheTitle, [
                    "Plantoir can put everything back as it was, or finish the job.",
                    "Likely cause: The drive was disconnected",
                ])
                let stopped: StoppedChange = StoppedChange(left)
                XCTAssertEqual([stopped.leaveButton, stopped.tryAgainButton], ["Not Now", "Finish"])

                try theDriveIsBack(in: made)
                let stillLeft: ChangeLeftPartWay? = wish == .everythingMade
                    ? await ChangesLeftPartWay.shared.finish(left) : await ChangesLeftPartWay.shared.putEverythingBack(left)
                XCTAssertNil(stillLeft)
                XCTAssertEqual(try isPublished("Unit 1, Day 1", in: made), publishes == (wish == .everythingMade))
                try noHiddenFileIsLeft(in: made)
            }
        }
    }

    /// An assistant's reads the same, and the section's banner has the title.
    func testTheBannerOfOnePageHasItsTitle() async throws {
        let made: AssistFixture.Made = try aSection(surface: .local, days: [1], published: false)
        theDriveGoes()
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
        XCTAssertTrue(outcome.detail.hasPrefix(
            "Plantoir could not finish publishing “Unit 1, Day 1”. "
                + "Plantoir can put everything back as it was, or finish the job. Likely cause: The drive was disconnected."
        ), outcome.detail)
        XCTAssertEqual(banner(of: made)?.title, "Plantoir could not finish publishing “Unit 1, Day 1”.")
    }

    // MARK: - Tests: after a button (ruling 223.9)

    /// Either button of the table: the version kept is said once, never the
    /// table again, and OK closes the sheet.
    func testAButtonSaysWhichVersionWasKept() async throws {
        for button in ["Put Everything Back", "Finish"] {
            let closed: Closed = Closed()
            let made: AssistFixture.Made = try aSection(surface: .menu, days: [1, 2, 3], published: false)
            race(into: "Unit 1, Day 1.md")
            let outcome: AssistToolOutcome = await change(["Unit 1"], publishes: true, on: made)
            XCTAssertNotNil(outcome.leftPartWay, outcome.detail)
            openTheDoor()
            let (model, host): (SectionVerbSheetModel, SheetHost) = aSheet(on: made, closed: closed)
            model.show(finished: outcome)
            // The three buttons are the table's own (ruling 224.1).
            let left: ChangeLeftPartWay = try XCTUnwrap(model.leftPartWay, "no table")
            let hasNothingToSay: Bool = await model.settle(left, button == "Finish" ? .everythingMade : .everythingBack)
            XCTAssertFalse(hasNothingToSay, button)
            // It has worked, so "Only some of Unit 1" is over, though the
            // change handed back still has its page rows.
            XCTAssertTrue(left.isSaidInATable)
            XCTAssertNil(model.leftPartWay, "the table again, though nothing is left part way")
            XCTAssertFalse(model.waitsForAnAnswer, button)
            let second: NSWindow = try await theAlert(of: host, default: "OK")
            XCTAssertEqual(StoppedChangeAlertTests.keys(in: second), ["OK": "\r", "Show in Finder": ""], button)
            let words: String = StoppedChangeAlertTests.words(in: second).joined(separator: "|")
            XCTAssertTrue(words.contains("Another program changed “Unit 1, Day 1” at the same moment."), words)
            XCTAssertTrue(words.contains(AnotherProgramChangedAPageTests.keptRow), words)
            XCTAssertFalse(words.contains("Open it in Obsidian"), words)
            XCTAssertEqual(closed.times, 0, button)
            press("OK", in: second)
            let isClosed: Bool = await until { return closed.times > 0 }
            XCTAssertTrue(isClosed, button)
            XCTAssertEqual(closed.times, 1, button)
            XCTAssertNil(host.sheet?.attachedSheet, "said twice")
            XCTAssertNil(banner(of: made), button)
            XCTAssertEqual(try isPublished("Unit 1, Day 3", in: made), button == "Finish")
        }
    }

    /// Plantoir's own tries leave such a change alone, since nobody would be
    /// told; the banner's button then says it, showing the version kept.
    func testPlantoirsOwnTryKeepsNothingUnsaid() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1, 2, 3], published: false)
        race(into: "Unit 1, Day 1.md")
        let outcome: AssistToolOutcome = await change(["Unit 1"], publishes: true, on: made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        openTheDoor()
        ChangesLeftPartWay.shared.keepsTryingEvery = .milliseconds(20)
        ChangesLeftPartWay.shared.notNow(left)
        // A stretch in which some fifteen tries are made.
        try await Task.sleep(for: .milliseconds(300))
        let standing: ChangeLeftPartWay = try XCTUnwrap(banner(of: made), "put back with nothing said")
        XCTAssertFalse(try names(in: made).contains("Unit 1, Day 1 (kept by Undo).md"))
        // Never more than one of the two at work: the button waits its turn.
        ChangesLeftPartWay.shared.keepsTryingEvery = .seconds(30)
        let canPress: Bool = await until { return ChangesLeftPartWay.shared.canBeSettledNow(standing) }
        XCTAssertTrue(canPress)
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(standing)
        let said: AnotherProgramChangedAPage = try XCTUnwrap(after?.anotherProgramsVersion)
        XCTAssertEqual(said.title, "Another program changed “Unit 1, Day 1” at the same moment.")
        XCTAssertEqual(said.paragraphsUnderTheTitle, [AnotherProgramChangedAPageTests.keptRow])
        XCTAssertEqual(said.filesToShow.count, 1)
        XCTAssertEqual(said.filesToShow.first?.lastPathComponent, "Unit 1, Day 1 (kept by Undo).md")
        XCTAssertNil(banner(of: made))
    }

    // MARK: - Tests: closed by something other than a button (ruling 223.9)

    /// Not Now, then another window opens the working folder, which settles
    /// the step: the version has its name at once, Plantoir's own try leaves
    /// the telling to the banner's button, and the button tells it, once.
    func testAnotherWindowOpeningTheFolderKeepsTheVersionInSight() async throws {
        UndoMaintainers.registerTheAppsFrontPage()
        defer {
            UndoMaintainers.forget("sectionFrontPage")
        }
        for wish in [UndoSettleWish.everythingBack, .everythingMade] {
            let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteInto()
            let root: URL = made.root
            ChangesLeftPartWay.shared.notNow(left)
            let settled: Int = await UndoRecovery.recoverAndRederive(
                UndoJournalLocation.theOneListOfATest(), resolveRoot: { (_: UndoWorkingFolder) in root },
                settlingStepsLeftHere: true
            )
            XCTAssertEqual(settled, 1)
            try theVersionIsInSight(in: made)
            try await theBannerTellsItOnce(wish, in: made)
        }
    }

    /// The unit is published again while the banner stands, which closes the
    /// first change; so does asking again for the page it had done alone.
    func testPublishedAgainKeepsTheVersionInSight() async throws {
        for pages in [["Unit 1"], ["Unit 1, Day 1"]] {
            for wish in [UndoSettleWish.everythingBack, .everythingMade] {
                let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteInto()
                ChangesLeftPartWay.shared.notNow(left)
                _ = await change(pages, publishes: true, on: made)
                try theVersionIsInSight(in: made)
                try await theBannerTellsItOnce(wish, in: made)
                XCTAssertTrue(try isPublished("Unit 1, Day 1", in: made), "the later change was taken back")
                XCTAssertEqual(
                    try isPublished("Unit 1, Day 3", in: made), pages == ["Unit 1"] || wish == .everythingMade
                )
            }
        }
    }

    /// Only some of the unit is published again: the version beside that page
    /// is in sight at once, and the rest waits for a button.
    func testSomeOfItPublishedAgainStillWaitsForTheButton() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1, 2, 3], published: false)
        race(into: "Unit 1, Day 2.md")
        let outcome: AssistToolOutcome = await change(["Unit 1"], publishes: true, on: made)
        openTheDoor()
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        ChangesLeftPartWay.shared.notNow(left)
        _ = await change(["Unit 1, Day 2"], publishes: true, on: made)
        let silently: [UndoKeptVersion]? = await left.left.settleOffTheMainActor(.everythingBack, silently: true)
        XCTAssertNil(silently, "Plantoir's own try spoke for the button")
        let standing: ChangeLeftPartWay = try XCTUnwrap(banner(of: made))
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(standing)
        XCTAssertEqual(
            after?.anotherProgramsVersion?.title, "Another program changed “Unit 1, Day 2” at the same moment."
        )
        try noHiddenFileIsLeft(in: made)
        XCTAssertTrue(try isPublished("Unit 1, Day 2", in: made))
        XCTAssertFalse(try isPublished("Unit 1, Day 1", in: made))
    }

    /// A page changed by hand meanwhile stops the put-back, and the step is
    /// closed for it: the version beside the other page is in sight as well.
    func testAStepClosedForAPageInTheWayKeepsTheVersionInSight() async throws {
        UndoMaintainers.registerTheAppsFrontPage()
        defer {
            UndoMaintainers.forget("sectionFrontPage")
        }
        let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteInto()
        let root: URL = made.root
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "later", body: "Day 2, by hand.", in: made.course)
        ChangesLeftPartWay.shared.notNow(left)
        _ = await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (_: UndoWorkingFolder) in root },
            settlingStepsLeftHere: true
        )
        XCTAssertTrue(try UndoJournalLocation.theOneListOfATest().read().inFlight.isEmpty)
        try theVersionIsInSight(in: made)
        try await theBannerTellsItOnce(.everythingBack, in: made)
    }

    /// What Plantoir itself kept is not another program's: nothing is said of
    /// a drive that went, whoever closes the step.
    func testADriveThatWentIsNotSaidAsAnotherProgram() async throws {
        UndoMaintainers.registerTheAppsFrontPage()
        defer {
            UndoMaintainers.forget("sectionFrontPage")
        }
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1], published: false)
        let root: URL = made.root
        theDriveGoes()
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
        let left: ChangeLeftPartWay = try XCTUnwrap(outcome.leftPartWay, outcome.detail)
        try theDriveIsBack(in: made)
        ChangesLeftPartWay.shared.notNow(left)
        _ = await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (_: UndoWorkingFolder) in root },
            settlingStepsLeftHere: true
        )
        try noHiddenFileIsLeft(in: made)
        XCTAssertFalse(try names(in: made).contains("Unit 1, Day 1 (kept by Undo).md"))
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
        XCTAssertNil(after)
    }

    // MARK: - Tests: the banner's own alert

    /// The banner has gone by the time there is something to say, so the
    /// alert comes up from a stack with nothing in it.
    func testTheAlertOfABannerThatHasGone() async throws {
        let state: BannerState = BannerState()
        let host: SheetHost = SheetHost(BannerLikeTheSections(state: state))
        hosts.append(host)
        await host.settle()
        state.hasBanner = false
        await host.settle()
        let page: URL = URL(fileURLWithPath: "/x/Unit 1, Day 1 (kept by Undo).md")
        state.stopped = StoppedChange(AnotherProgramChangedAPage(
            moment: .afterAButton, page: "Unit 1, Day 1", pageURL: page, versionsKept: [page]
        ))
        let alert: NSWindow = try await theAlert(of: host, default: "OK")
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains(AnotherProgramChangedAPageTests.keptRow), words)
        press("OK", in: alert)
        let isLetGo: Bool = await until { return state.stopped == nil }
        XCTAssertTrue(isLetGo)
    }

    /// Both buttons of the banner say it: read from the view's own source.
    func testBothButtonsOfTheBannerSayIt() throws {
        let file: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Section/ChangeLeftPartWayNoticeView.swift")
        let code: String = try String(contentsOf: file, encoding: .utf8)
        XCTAssertTrue(code.contains("sayWhatWasKept(await ChangesLeftPartWay.shared.putEverythingBack(change))"))
        XCTAssertTrue(code.contains("sayWhatWasKept(await ChangesLeftPartWay.shared.finish(change))"))
        XCTAssertTrue(code.contains(".stoppedChangeAlert(anotherProgramsChange"))
        XCTAssertTrue(code.contains("if kept.isSaidInATable {\n            versionsKept = kept"))
        XCTAssertTrue(code.contains(".versionsKeptSheet($versionsKept"))
    }

    // MARK: - Tests: versions of several pages (ruling 224.G1)

    /// How many in the title, and a row for each by its own name, in the
    /// Finder's order (`severalVersionsKept`).
    func testVersionsOfSeveralPagesAreTheContractsTable() throws {
        let several: [String: Any] = try XCTUnwrap(rules()["severalVersionsKept"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(several["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            var kept: [UndoKeptVersion] = []
            for name in try XCTUnwrap(testCase["kept"] as? [String]) {
                kept.append(aVersion(named: name, ofPage: kept.count))
            }
            let said: AnotherProgramChangedAPage = try XCTUnwrap(
                AnotherProgramChangedAPage(keptAfterAButton: kept), "nothing is said"
            )
            XCTAssertTrue(said.isSaidInATable)
            XCTAssertEqual(said.title, testCase["expectTitle"] as? String)
            var rows: [String] = []
            for row in said.tableRows {
                rows.append(row.page)
                XCTAssertEqual(row.says, "")
            }
            XCTAssertEqual(rows, testCase["expectRows"] as? [String])
            XCTAssertEqual(said.filesToShow.count, kept.count)
        }
        XCTAssertNil(AnotherProgramChangedAPage(keptAfterAButton: []))
    }

    /// One page is 223.9's message: also beside a kept file that is no page.
    func testOnePageIsNeverATable() throws {
        let page: UndoKeptVersion = aVersion(named: "Unit 1, Day 1 (kept by Undo)", ofPage: 1)
        let record: UndoKeptVersion = UndoKeptVersion(
            page: nil, relativePath: "dates.json", fileURL: URL(fileURLWithPath: "/x/dates.json"),
            kept: URL(fileURLWithPath: "/x/dates (kept by Undo).json")
        )
        let said: AnotherProgramChangedAPage = try XCTUnwrap(AnotherProgramChangedAPage(keptAfterAButton: [record, page]))
        XCTAssertFalse(said.isSaidInATable)
        XCTAssertEqual(said.title, "Another program changed “Page 1” at the same moment.")
        XCTAssertEqual(said.paragraphsUnderTheTitle, [AnotherProgramChangedAPageTests.keptRow])
        XCTAssertEqual(said.tableRows, [])
        XCTAssertNil(AnotherProgramChangedAPage(keptAfterAButton: [record]))
        let second: UndoKeptVersion = aVersion(named: "Unit 1, Day 1 (kept by Undo) 2", ofPage: 1)
        let twice: AnotherProgramChangedAPage = try XCTUnwrap(AnotherProgramChangedAPage(keptAfterAButton: [page, second]))
        XCTAssertFalse(twice.isSaidInATable, "one page counted as two")
    }

    /// Either button of the sheet: the next step of the same sheet, with no
    /// alert over it, said once. Return is OK, and the sheet closes.
    func testAButtonShowsTheVersionsOfTwoPagesInTheSheet() async throws {
        for wish in [UndoSettleWish.everythingBack, .everythingMade] {
            let closed: Closed = Closed()
            let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteIntoTwice()
            let (model, host): (SectionVerbSheetModel, SheetHost) = aSheet(on: made, closed: closed)
            model.showInTheTable(left)
            await host.settle()
            let hasNothingToSay: Bool = await model.settle(left, wish)
            XCTAssertFalse(hasNothingToSay, "nothing is said of two versions kept")
            await host.settle()
            let kept: AnotherProgramChangedAPage = try XCTUnwrap(model.versionsKept, "no step says it")
            XCTAssertEqual(kept.title, "Another program changed 2 pages at the same moment.")
            let table: NSTableView = try XCTUnwrap(versionsTable(in: host.sheet), "no table")
            XCTAssertEqual(table.numberOfRows, 2)
            XCTAssertNil(host.sheet?.attachedSheet, "an alert over the sheet as well")
            XCTAssertNil(model.stoppedChange, "said twice")
            XCTAssertNil(model.leftPartWay)
            XCTAssertNil(banner(of: made))
            XCTAssertEqual(closed.times, 0)
            try pressReturn(in: XCTUnwrap(host.sheet))
            let isClosed: Bool = await until { return closed.times > 0 }
            XCTAssertTrue(isClosed, "Return is not OK")
            XCTAssertEqual(closed.times, 1)
            XCTAssertNil(banner(of: made), "a banner for a change that is settled")
            XCTAssertEqual(try isPublished("Unit 1, Day 3", in: made), wish == .everythingMade)
            let again: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(left)
            XCTAssertNil(again?.anotherProgramsVersion, "told a second time")
            try noHiddenFileIsLeft(in: made)
        }
    }

    /// From the banner no sheet is open, so it is one of its own; Plantoir's
    /// own try says nothing and leaves it for the button.
    func testTheBannerShowsTheVersionsOfTwoPagesInASheet() async throws {
        let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteIntoTwice()
        ChangesLeftPartWay.shared.notNow(left)
        let standing: ChangeLeftPartWay = try XCTUnwrap(banner(of: made))
        let silently: [UndoKeptVersion]? = await standing.left.settleOffTheMainActor(.everythingBack, silently: true)
        XCTAssertNil(silently, "Plantoir's own try spoke for the button")
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(standing)
        let kept: AnotherProgramChangedAPage = try XCTUnwrap(after?.anotherProgramsVersion, "the button says nothing")
        XCTAssertTrue(kept.isSaidInATable)
        XCTAssertNil(banner(of: made))

        let state: BannerState = BannerState()
        state.hasBanner = false
        let host: SheetHost = SheetHost(BannerLikeTheSections(state: state))
        hosts.append(host)
        await host.settle()
        state.versionsKept = kept
        let isUp: Bool = await until { return self.versionsTable(in: host.sheet?.attachedSheet) != nil }
        XCTAssertTrue(isUp, "no sheet with the table")
        let sheet: NSWindow = try XCTUnwrap(host.sheet?.attachedSheet)
        XCTAssertEqual(versionsTable(in: sheet)?.numberOfRows, 2)
        try pressReturn(in: sheet)
        let isLetGo: Bool = await until { return state.versionsKept == nil && state.timesGone > 0 }
        XCTAssertTrue(isLetGo, "Return is not OK")
        XCTAssertEqual(state.timesGone, 1)
    }

    /// Show in Finder selects them all, and closes; one that has gone is left
    /// out, and with every one gone nothing is shown.
    func testShowInFinderSelectsEveryVersionStillThere() async throws {
        let shown: Shown = Shown()
        FolderActions.showInFinderRecorder = { (files: [URL]) in
            for file in files {
                shown.names.append(file.lastPathComponent)
            }
        }
        FolderActions.goneRecorder = { (names: [String]) in
            XCTFail("a sentence of one page's for \(names)")
        }
        defer {
            FolderActions.goneRecorder = nil
        }
        let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteIntoTwice()
        let after: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.finish(left)
        let kept: AnotherProgramChangedAPage = try XCTUnwrap(after?.anotherProgramsVersion)
        let closed: Closed = Closed()
        let buttons: VersionsKeptButtons = VersionsKeptButtons(kept: kept, close: {
            closed.times += 1
        })
        var stillThere: [String] = ["Unit 1, Day 1 (kept by Undo).md", "Unit 1, Day 2 (kept by Undo).md"]
        while true {
            shown.names = []
            closed.times = 0
            buttons.pressShowInFinder()
            XCTAssertEqual(shown.names.sorted(), stillThere)
            XCTAssertEqual(closed.times, 1)
            guard let next = stillThere.first else {
                break
            }
            stillThere.removeFirst()
            try FileManager.default.removeItem(
                at: ClassPages.folderURL(forSection: 1, in: made.course).appendingPathComponent(next)
            )
        }
    }

    // MARK: - Tests: a hidden file's name

    /// Two pages of one file name in two folders: a file still beside one of
    /// them is still there.
    func testAFileBesideOneOfTwoPagesIsStillThere() throws {
        let folder: URL = try aFolder()
        let name: String = ".index.md" + UndoSwap.stagedMarker + "1-0-orig"
        var changes: [UndoFileChange] = []
        for part in ["One", "Two"] {
            try FileManager.default.createDirectory(
                at: folder.appendingPathComponent(part), withIntermediateDirectories: true
            )
            changes.append(UndoFileChange(
                relativePath: "\(part)/index.md", before: Data("before".utf8), after: Data("after".utf8)
            ))
        }
        let kept: URL = folder.appendingPathComponent("One").appendingPathComponent(name)
        try "before".write(to: kept, atomically: true, encoding: .utf8)
        XCTAssertEqual(UndoLeftPartWay.stillThere([name], beside: changes, root: folder), [name])
        try FileManager.default.removeItem(at: kept)
        XCTAssertEqual(UndoLeftPartWay.stillThere([name], beside: changes, root: folder), [])
    }

    // MARK: - Helpers

    /// Unit 1 published, another program saving Day 1 as it went in: only
    /// Day 1 is done, with the other program's version hidden beside it.
    private func aUnitAnotherProgramWroteInto() async throws -> (AssistFixture.Made, ChangeLeftPartWay) {
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [1, 2, 3], published: false)
        race(into: "Unit 1, Day 1.md")
        let outcome: AssistToolOutcome = await change(["Unit 1"], publishes: true, on: made)
        openTheDoor()
        return (made, try XCTUnwrap(outcome.leftPartWay, outcome.detail))
    }

    /// The same, with another program's version beside Day 2 as well.
    private func aUnitAnotherProgramWroteIntoTwice() async throws -> (AssistFixture.Made, ChangeLeftPartWay) {
        let (made, left): (AssistFixture.Made, ChangeLeftPartWay) = try await aUnitAnotherProgramWroteInto()
        try AnotherProgramChangedAPageTests.keepAVersion(
            beside: AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course), of: left
        )
        return (made, left)
    }

    /// Another program's version of `page`, hidden beside it under the name
    /// the step of `left` gives one.
    static func keepAVersion(beside page: URL, of left: ChangeLeftPartWay) throws {
        let name: String = "." + page.lastPathComponent + UndoSwap.stagedMarker + "\(left.left.seq)-9-orig"
        try "Another program's words.\n".write(
            to: page.deletingLastPathComponent().appendingPathComponent(name), atomically: true, encoding: .utf8
        )
    }

    private func aVersion(named name: String, ofPage number: Int) -> UndoKeptVersion {
        return UndoKeptVersion(
            page: "Page \(number)", relativePath: "\(number).md", fileURL: URL(fileURLWithPath: "/x/\(number).md"),
            kept: URL(fileURLWithPath: "/x/\(name).md")
        )
    }

    /// The table whose one column is Also kept, if `window` shows it.
    private func versionsTable(in window: NSWindow?) -> NSTableView? {
        guard let content = window?.contentView else {
            return nil
        }
        var views: [NSView] = [content]
        while let view = views.popLast() {
            if let table = view as? NSTableView, PageTablesSheetTests.titles(of: table) == ["Also kept"] {
                return table
            }
            views.append(contentsOf: view.subviews)
        }
        return nil
    }

    private func pressReturn(in window: NSWindow) throws {
        for type in [NSEvent.EventType.keyDown, .keyUp] {
            window.sendEvent(try XCTUnwrap(NSEvent.keyEvent(
                with: type, location: .zero, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                windowNumber: window.windowNumber, context: nil,
                characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36
            )))
        }
    }

    private func theVersionIsInSight(in made: AssistFixture.Made) throws {
        XCTAssertTrue(
            try names(in: made).contains("Unit 1, Day 1 (kept by Undo).md"),
            "the other program's version is only in a hidden file"
        )
        try noHiddenFileIsLeft(in: made)
        XCTAssertTrue(try text(of: "Unit 1, Day 1 (kept by Undo)", in: made).contains("Edited in Obsidian"))
    }

    /// Plantoir's own try leaves the banner standing; the button tells it.
    private func theBannerTellsItOnce(_ wish: UndoSettleWish, in made: AssistFixture.Made) async throws {
        let standing: ChangeLeftPartWay = try XCTUnwrap(banner(of: made), "the banner went with nothing said")
        let silently: [UndoKeptVersion]? = await standing.left.settleOffTheMainActor(.everythingBack, silently: true)
        XCTAssertNil(silently, "Plantoir's own try let the change go with nothing said")
        let after: ChangeLeftPartWay? = wish == .everythingMade
            ? await ChangesLeftPartWay.shared.finish(standing) : await ChangesLeftPartWay.shared.putEverythingBack(standing)
        let said: AnotherProgramChangedAPage = try XCTUnwrap(after?.anotherProgramsVersion, "the button says nothing")
        XCTAssertEqual(said.title, "Another program changed “Unit 1, Day 1” at the same moment.")
        XCTAssertEqual(said.filesToShow.first?.lastPathComponent, "Unit 1, Day 1 (kept by Undo).md")
        XCTAssertNil(banner(of: made))
        let again: ChangeLeftPartWay? = await ChangesLeftPartWay.shared.putEverythingBack(standing)
        XCTAssertNil(again?.anotherProgramsVersion, "said twice")
    }

    private func rules() throws -> [String: Any] {
        let saves: [String: Any] = try XCTUnwrap(UndoContractReplay.undoBlock()["savesOfSeveralPages"] as? [String: Any])
        return try XCTUnwrap(saves["whenAnotherProgramChangedAPage"] as? [String: Any])
    }

    private func aFolder() throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("another-program-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        roots.append(folder)
        return folder
    }

    /// A section with Unit 1's days, and an Undo list of its own.
    private func aSection(surface: AssistToolRunner.Surface, days: [Int], published: Bool) throws -> AssistFixture.Made {
        UndoJournalLocation.folderOverride = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        roots.append(made.root)
        for day in days {
            try AssistFixture.write(
                page: "Unit 1, Day \(day)", publish: published ? "true" : "false", body: "Day \(day).", in: made.course
            )
        }
        return made
    }

    /// Unit 1, Day 2 published, or hidden, as another program saves it, with
    /// the front page locked on the class it should no longer show.
    private func bothHappen(publishes: Bool) async throws -> (AssistFixture.Made, AssistToolOutcome) {
        openTheDoor()
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [], published: false)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "true", date: "2026-09-08", body: "One.", in: made.course)
        try AssistFixture.write(
            page: "Unit 1, Day 2", publish: publishes ? "false" : "true", date: "2026-09-10", body: "Two.", in: made.course
        )
        let frontPage: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
        let shown: String = publishes ? "Unit 1, Day 1" : "Unit 1, Day 2"
        try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n\n![[\(shown)]]\n"
            .write(to: frontPage, atomically: true, encoding: .utf8)
        lockedPages.append(frontPage)
        try setLocked(true, frontPage)
        race(into: "Unit 1, Day 2.md")
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 2"], publishes: publishes, on: made)
        XCTAssertNotNil(outcome.frontPageStillShows, outcome.detail)
        XCTAssertNotNil(outcome.anotherProgramChanged, outcome.detail)
        return (made, outcome)
    }

    /// The second message, with its own words and buttons.
    private func theOtherProgramIsSaid(in alert: NSWindow, publishes: Bool) throws {
        XCTAssertEqual(StoppedChangeAlertTests.keys(in: alert), ["OK": "\r", "Show in Finder": ""])
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(
            words.contains("Another change reached “Unit 1, Day 2” as it was \(publishes ? "published" : "hidden")."), words
        )
    }

    /// Locks a page as Get Info does, or unlocks it.
    private func setLocked(_ isLocked: Bool, _ page: URL) throws {
        try FileManager.default.setAttributes([.immutable: isLocked], ofItemAtPath: page.path)
    }

    private func change(_ pages: [String], publishes: Bool, on made: AssistFixture.Made) async -> AssistToolOutcome {
        return await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            return await AssistFixture.run(
                publishes ? "publish_pages" : "unpublish_pages", with: ["pages": pages], on: made.runner
            )
        }
    }

    /// The next swap of the file meets another program saving it in the same
    /// instant, and cannot be put back: a line more, or `text` whole.
    private func race(into fileName: String, saving text: String? = nil) {
        guard let text else {
            UndoUITestSeam.installIfAsked(arguments: [RealHome.stateDirectoryFlag, "/x", UndoUITestSeam.flag, fileName])
            return
        }
        UndoKillPoints.beforeTheRename = { (_: Int, url: URL) in
            guard url.lastPathComponent == fileName, let handle = try? FileHandle(forWritingTo: url) else {
                return
            }
            try? handle.truncate(atOffset: 0)
            try? handle.write(contentsOf: Data(text.utf8))
            try? handle.close()
        }
        UndoKillPoints.putBackFailsAt = { (_: Int) -> Bool in true }
    }

    /// The page goes in, then what it held cannot be read and nothing more
    /// can be saved.
    private func theDriveGoes() {
        StartOfYearLeftPartWayTests.Door.theDriveGoes()
    }

    private func theDriveIsBack(in made: AssistFixture.Made) throws {
        openTheDoor()
        let folder: URL = ClassPages.folderURL(forSection: 1, in: made.course)
        for name in try names(in: made) {
            try FileManager.default.setAttributes(
                [.posixPermissions: 0o644], ofItemAtPath: folder.appendingPathComponent(name).path
            )
        }
    }

    private func openTheDoor() {
        UndoKillPoints.beforeTheRename = nil
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.putBackFailsAt = nil
    }

    private func names(in made: AssistFixture.Made) throws -> [String] {
        return try FileManager.default.contentsOfDirectory(
            atPath: ClassPages.folderURL(forSection: 1, in: made.course).path
        ).sorted()
    }

    private func noHiddenFileIsLeft(in made: AssistFixture.Made) throws {
        for name in try names(in: made) {
            XCTAssertFalse(name.contains(UndoSwap.stagedMarker), "left hidden: \(name)")
        }
    }

    private func text(of page: String, in made: AssistFixture.Made) throws -> String {
        return try String(contentsOf: AssistFixture.pageURL(of: page, in: made.course), encoding: .utf8)
    }

    private func isPublished(_ page: String, in made: AssistFixture.Made) throws -> Bool {
        return try text(of: page, in: made).contains("publish: true")
    }

    private func banner(of made: AssistFixture.Made) -> ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: made.root.path, courseCode: made.course.code, sectionNumber: 1
        )
    }

    private func aSheet(
        on made: AssistFixture.Made, closed: Closed,
        tryAgain: @escaping (SectionVerbSheetModel) -> Void = { (_: SectionVerbSheetModel) in }
    ) -> (SectionVerbSheetModel, SheetHost) {
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1,
            title: AssistWording.menuPublishPagesTitle(course: "ICS3U", section: "1"), item: .publishPages
        )
        let host: SheetHost = SheetHost(SectionVerbSheet(
            model: model,
            pressDefault: {
            },
            cancel: {
                closed.times += 1
            },
            tryAgain: {
                tryAgain(model)
            }
        ))
        hosts.append(host)
        return (model, host)
    }

    /// The alert over the sheet, once `title` has the default button's key.
    private func theAlert(of host: SheetHost, default title: String) async throws -> NSWindow {
        let isUp: Bool = await until {
            guard let alert = host.sheet?.attachedSheet else {
                return false
            }
            return StoppedChangeAlertTests.keys(in: alert)[title] == "\r"
        }
        XCTAssertTrue(isUp, "no alert, or \(title) is not its default")
        return try XCTUnwrap(host.sheet?.attachedSheet)
    }

    private func press(_ title: String, in alert: NSWindow) {
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == title {
            button.performClick(nil)
        }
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

/// What the section's page holds for its banner's alert.
@Observable
@MainActor
private final class BannerState {

    // MARK: - Stored properties

    var hasBanner: Bool = true
    var stopped: StoppedChange?
    var versionsKept: AnotherProgramChangedAPage?
    var timesGone: Int = 0
}

/// The banner's stack with its alert, arranged as `changeLeftPartWayNotice`.
private struct BannerLikeTheSections: View {

    // MARK: - Stored properties

    @Bindable var state: BannerState

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            VStack(spacing: 0) {
                if state.hasBanner {
                    Text("The banner")
                }
            }
            .stoppedChangeAlert(state.stopped, leave: {
                state.stopped = nil
            }, tryAgain: {
            })
            .versionsKeptSheet($state.versionsKept, whenGone: {
                state.timesGone += 1
            })
            Text("The section")
                .frame(width: 400, height: 300)
        }
    }
}
