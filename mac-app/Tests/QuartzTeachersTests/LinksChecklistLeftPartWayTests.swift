import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Publish in Links to Hidden Pages, stopped when only some of its pages were
/// published (#1184, ruling 225.G2): Publish Pages' own title, table and three
/// buttons, a step of the same sheet. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenPuttingBackFails`.
@MainActor
final class LinksChecklistLeftPartWayTests: XCTestCase {

    // MARK: - Types

    /// A section with hidden pages, and the sheet's model on them.
    private struct Laid {

        // MARK: - Stored properties

        let made: AssistFixture.Made
        let urls: [String: URL]
        let model: LinksChecklistSheetModel
    }

    // MARK: - Stored properties

    private static let aClass: String = "section1/All Classes/Unit 2, Day 5"
    private static let aPage: String = "Concepts/Published Once"
    private static let everyPage: [String] = ["Class Notes", "Published Once", "Unit 2, Day 5", "Worksheet"]
    private static let onlySome: String = "Only some of the pages you ticked were published."

    private var roots: [URL] = []
    private var hosts: [SheetHost] = []
    private var previousCopyMaker: (@MainActor (Course, URL, BackupOccasion) async throws -> URL)?

    // MARK: - Set up

    override func setUp() async throws {
        useThrowawayTrail(prefix: "links-left-part-way-trail")
        previousCopyMaker = LinksChecklistPublisher.copyMaker
        LinksChecklistPublisher.copyMaker = { (_: Course, folder: URL, _: BackupOccasion) -> URL in
            return folder
        }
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
        if let previousCopyMaker {
            LinksChecklistPublisher.copyMaker = previousCopyMaker
        }
        UndoJournalLocation.folderOverride = nil
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        CourseActivity.reset()
    }

    // MARK: - Tests: the table

    /// The title, a row for every page the press was publishing, those a
    /// ticked class brings among them and the front page not, and no alert.
    /// Return is Finish: every page is published, the sheet goes, and so does
    /// the line about the hidden pages.
    func testOnlySomeOfThePagesIsTheTableAndReturnFinishes() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        XCTAssertGreaterThan(hiddenPagesOnTheLine(laid), 0)
        let host: SheetHost = sheet(of: laid.model)
        await publishStoppedPartWay(laid)
        await host.settle()
        XCTAssertEqual(laid.model.title, LinksChecklistLeftPartWayTests.onlySome)
        XCTAssertNil(host.sheet?.attachedSheet, "an alert over the sheet")
        let table: NSTableView = try XCTUnwrap(pagesTable(in: host), "no table of pages")
        XCTAssertEqual(table.numberOfRows, 4)
        XCTAssertNil(banner(of: laid), "the banner is shown before Not Now")
        let left: ChangeLeftPartWay = try theChange(of: laid.model)
        var names: [String] = []
        for row in left.pageRows {
            names.append(row.page)
            XCTAssertEqual(row.says, try isPublished(row.page, laid) ? "Published" : "Hidden", row.page)
        }
        XCTAssertEqual(names, LinksChecklistLeftPartWayTests.everyPage)
        XCTAssertEqual(try publishedPages(laid).count, 1)
        XCTAssertEqual(left.factsUnderTheTable, [FactsQuestionRow(
            label: "Likely cause", value: "The drive was disconnected, or another program changed a page"
        )])

        StartOfYearLeftPartWayTests.Door.open()
        try press("\r", code: 36, in: host)
        let isClosed: Bool = await until { return host.sheet == nil }
        XCTAssertTrue(isClosed, "Return did not finish")
        XCTAssertEqual(try publishedPages(laid), LinksChecklistLeftPartWayTests.everyPage)
        XCTAssertNotNil(LinksChecklistAnswered.read(courseDirectory: laid.made.course.directoryURL, section: 1))
        XCTAssertEqual(hiddenPagesOnTheLine(laid), 0, "the line stands though the list is answered")
        XCTAssertNil(banner(of: laid), "the banner stands though the change is made")
    }

    /// Put Everything Back: each page as it was, and the list not answered,
    /// so the line about the hidden pages stands again.
    func testPutEverythingBackBringsTheLineBack() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        let before: [String: Data] = try contents(laid)
        let line: Int = hiddenPagesOnTheLine(laid)
        await publishStoppedPartWay(laid)
        XCTAssertNotEqual(try contents(laid), before)
        StartOfYearLeftPartWayTests.Door.open()
        let hasWorked: Bool = await laid.model.settle(try theChange(of: laid.model), .everythingBack)
        XCTAssertTrue(hasWorked)
        XCTAssertEqual(try contents(laid), before)
        XCTAssertNil(LinksChecklistAnswered.read(courseDirectory: laid.made.course.directoryURL, section: 1))
        XCTAssertEqual(hiddenPagesOnTheLine(laid), line)
        laid.model.theSheetWentAway()
        XCTAssertNil(banner(of: laid), "a banner for a change that is put back")
    }

    /// Escape is Not Now: the sheet goes, and the banner stands.
    func testEscapeIsNotNow() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        let host: SheetHost = sheet(of: laid.model)
        await publishStoppedPartWay(laid)
        await host.settle()
        try press("\u{1b}", code: 53, in: host)
        let isClosed: Bool = await until { return host.sheet == nil }
        XCTAssertTrue(isClosed, "Escape did not leave")
        XCTAssertEqual(banner(of: laid)?.title, LinksChecklistLeftPartWayTests.onlySome)
        XCTAssertEqual(ChangesLeftPartWay.shared.waiting.count, 1)
        XCTAssertEqual(try publishedPages(laid).count, 1)
    }

    /// The window closes under the table, or while Publish is at work: Not
    /// Now, for there is nobody to ask.
    func testTheWindowClosedIsNotNow() async throws {
        let shown: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        let host: SheetHost = sheet(of: shown.model)
        await publishStoppedPartWay(shown)
        await host.settle()
        host.window.close()
        let isSaid: Bool = await until { return banner(of: shown) != nil }
        XCTAssertTrue(isSaid, "the window closed, and nothing says it any more")

        StartOfYearLeftPartWayTests.Door.open()
        ChangesLeftPartWay.shared.forgetAll()
        for ticks in [[LinksChecklistLeftPartWayTests.aClass], [LinksChecklistLeftPartWayTests.aPage]] {
            let gone: Laid = try lay(ticks)
            gone.model.theSheetWentAway()
            await publishStoppedPartWay(gone)
            XCTAssertNotNil(banner(of: gone), "nothing says it: \(ticks)")
            StartOfYearLeftPartWayTests.Door.open()
        }
    }

    /// While a button is at work the table stays, its buttons greyed, so the
    /// sheet does not change its size; one that did not work leaves the same
    /// table, its rows as the pages are now.
    func testTheTableStaysWhileAButtonWorks() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        let host: SheetHost = sheet(of: laid.model)
        await publishStoppedPartWay(laid)
        await host.settle()
        let height: CGFloat = try XCTUnwrap(host.sheet).frame.height
        let left: ChangeLeftPartWay = try theChange(of: laid.model)
        let holder: UndoLock = try UndoLock.take(
            at: UndoJournalLocation.theOneListOfATest().lockFileURL, waitingAtMost: 1
        )
        let settling: Task<Bool, Never> = Task { @MainActor in
            return await laid.model.settle(left, .everythingMade)
        }
        let isAtWork: Bool = await until { return laid.model.stage == .settling(left) }
        XCTAssertTrue(isAtWork, "\(laid.model.stage)")
        await host.settle()
        XCTAssertNotNil(pagesTable(in: host), "the table went while the button works")
        XCTAssertEqual(try XCTUnwrap(host.sheet).frame.height, height, accuracy: 0.5)
        try press("\u{1b}", code: 53, in: host)
        XCTAssertNotNil(host.sheet, "Not Now can be pressed while Finish works")
        XCTAssertNil(banner(of: laid))
        // Published by hand meanwhile; the door is still shut.
        let hidden: String = try XCTUnwrap(try hiddenPages(laid).first)
        let page: URL = try url(of: hidden, laid)
        try shownToStudents(page)
        holder.release()
        let hasWorked: Bool = await settling.value
        XCTAssertFalse(hasWorked)
        await host.settle()
        XCTAssertNil(host.sheet?.attachedSheet, "an alert over the sheet")
        for row in try theChange(of: laid.model).pageRows where row.page == hidden {
            XCTAssertEqual(row.says, "Published", "the rows are the old ones")
        }
    }

    /// No taller than any sheet may be, however many pages.
    func testTheTableKeepsItsButtonsOnTheSmallestScreen() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        await publishStoppedPartWay(laid)
        let left: UndoLeftPartWay = try theChange(of: laid.model).left
        var standing: UndoLeftPartWay.Standing = UndoLeftPartWay.Standing()
        for number in 1...40 {
            standing.stillToDo.append("courses/ICS3U/Page \(number).md")
        }
        let ticked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
            what: SaveThatStopped.Wording.pagesYouTicked, isSeveral: true
        )
        let long: ChangeLeftPartWay = ChangeLeftPartWay(.published(ticked), noun: .class, left: left, standing: standing)
        let height: CGFloat = PageTablesSheetTests.fittingSize(of: VStack(alignment: .leading, spacing: 12) {
            ChangeLeftPartWayStep(change: long)
            ChangeLeftPartWayButtons(notNow: {}, putEverythingBack: {}, finish: {})
        }.padding([.horizontal, .bottom], 20).sheetTitle(long.title).frame(width: 560)).height
        XCTAssertLessThanOrEqual(height, CopyPageChecklist.tallestSheet)
    }

    // MARK: - Tests: one page alone

    /// One page has no table: the alert over the list names it, with the
    /// same three buttons, and Finish publishes it.
    func testOnePageAloneIsTheAlert() async throws {
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aPage])
        let host: SheetHost = sheet(of: laid.model)
        await publishStoppedPartWay(laid)
        let isUp: Bool = await until {
            return StoppedChangeAlertTests.keysOverTheSheet(of: host)["Finish"] == "\r"
        }
        XCTAssertTrue(isUp, "no alert")
        XCTAssertEqual(
            StoppedChangeAlertTests.keysOverTheSheet(of: host),
            ["Not Now": "\u{1b}", "Put Everything Back": "", "Finish": "\r"]
        )
        let alert: NSWindow = try XCTUnwrap(host.sheet?.attachedSheet)
        let words: String = StoppedChangeAlertTests.words(in: alert).joined(separator: "|")
        XCTAssertTrue(words.contains("Plantoir could not finish publishing “Published Once”."), words)
        XCTAssertFalse(words.contains("1 page"), words)
        XCTAssertNil(pagesTable(in: host))
        StartOfYearLeftPartWayTests.Door.open()
        for button in StoppedChangeAlertTests.buttons(in: alert) where button.title == "Finish" {
            button.performClick(nil)
        }
        let isClosed: Bool = await until { return host.sheet == nil }
        XCTAssertTrue(isClosed, "the sheet stays")
        XCTAssertEqual(try publishedPages(laid), ["Published Once"])
        XCTAssertNil(banner(of: laid))
    }

    // MARK: - Tests: what else a button may have to say

    /// Another program's version of one page was kept: the alert. Of two
    /// pages: their own table, in this sheet.
    func testAnotherProgramsVersionsAreSaid() async throws {
        for pages in [1, 2] {
            let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
            await publishStoppedPartWay(laid)
            let left: ChangeLeftPartWay = try theChange(of: laid.model)
            for title in LinksChecklistLeftPartWayTests.everyPage.prefix(pages) {
                try AnotherProgramChangedAPageTests.keepAVersion(beside: try url(of: title, laid), of: left)
            }
            StartOfYearLeftPartWayTests.Door.open()
            let hasNothingToSay: Bool = await laid.model.settle(left, .everythingBack)
            XCTAssertFalse(hasNothingToSay, "\(pages)")
            if pages == 1 {
                XCTAssertEqual(
                    laid.model.stoppedChange?.title, "Another program changed “Class Notes” at the same moment."
                )
                XCTAssertEqual(laid.model.stage, .choosing)
            } else {
                XCTAssertEqual(laid.model.title, "Another program changed 2 pages at the same moment.")
                XCTAssertNil(laid.model.stoppedChange)
                let host: SheetHost = sheet(of: laid.model)
                await host.settle()
                XCTAssertEqual(host.tables().first?.numberOfRows, 2)
                try press("\r", code: 36, in: host)
                let isClosed: Bool = await until { return host.sheet == nil }
                XCTAssertTrue(isClosed, "OK did not close the sheet")
            }
            XCTAssertNil(banner(of: laid))
        }
    }

    /// Put back by another window meanwhile: nothing is part way, so it is
    /// the ordinary alert, and its Try Again publishes the ticked pages.
    func testPutBackElsewhereOffersTryAgain() async throws {
        UndoMaintainers.registerTheAppsFrontPage()
        defer {
            UndoMaintainers.forget("sectionFrontPage")
        }
        let laid: Laid = try lay([LinksChecklistLeftPartWayTests.aClass, LinksChecklistLeftPartWayTests.aPage])
        await publishStoppedPartWay(laid)
        let left: ChangeLeftPartWay = try theChange(of: laid.model)
        StartOfYearLeftPartWayTests.Door.open()
        let root: URL = laid.made.root
        await UndoRecovery.recoverAndRederive(
            UndoJournalLocation.theOneListOfATest(), resolveRoot: { (_: UndoWorkingFolder) -> URL? in return root },
            settlingStepsLeftHere: true
        )
        XCTAssertEqual(try publishedPages(laid), [])
        let hasWorked: Bool = await laid.model.settle(left, .everythingMade)
        XCTAssertFalse(hasWorked)
        XCTAssertEqual(laid.model.stoppedChange?.title, "The pages you ticked were not published.")
        XCTAssertEqual(laid.model.stoppedChange?.tryAgainButton, "Try Again")
        await laid.model.publish()
        guard case .done = laid.model.stage else {
            return XCTFail("Try Again did not publish: \(laid.model.stage)")
        }
        XCTAssertEqual(try publishedPages(laid), LinksChecklistLeftPartWayTests.everyPage)
    }

    /// The section reads its line again when the banner comes or goes,
    /// whoever settled the change: a button there, or Plantoir's own try.
    func testTheSectionReadsItsLineAgainWithTheBanner() throws {
        let file: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Section/ChangeLeftPartWayNoticeView.swift")
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
        let after: String = try XCTUnwrap(code.components(separatedBy: ".onChange(of: changeOnTheBanner?.id) {").last)
        XCTAssertNotEqual(after, code, "nothing follows the banner")
        let work: String = try XCTUnwrap(after.components(separatedBy: "}").first)
        XCTAssertTrue(work.contains("reloadTheHiddenPages()"), work)
    }

    // MARK: - Helpers

    /// Contract case iv-a, with these rows alone ticked.
    private func lay(_ ticks: [String]) throws -> Laid {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-a.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        roots.append(made.root)
        UndoJournalLocation.folderOverride = made.root.appendingPathComponent("the-undo-list", isDirectory: true)
        let urls: [String: URL] = try LinksChecklistTests.layOut(testCase, made: made)
        let rows: [[String: Any]] = try XCTUnwrap(testCase["offer"] as? [[String: Any]])
        // On the disk too, as the build leaves it for the section's line.
        var pages: [[String: Any]] = []
        for row in rows {
            var page: [String: Any] = row
            page["title"] = LinksChecklistOffer.name(ofPlace: row["place"] as? String ?? "")
            page["linkedFrom"] = ["Concepts/How Marks Work"]
            pages.append(page)
        }
        let file: URL = LinksChecklistOffer.fileURL(courseDirectory: made.course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: [
            "version": 1, "course": "ICS3U", "section": 1, "buildId": "b1", "pages": pages,
        ]).write(to: file)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: rows), answered: nil, occasion: .fromTheBand
        )
        model.ticked = Set(ticks)
        return Laid(made: made, urls: urls, model: model)
    }

    /// Publish with a door that lets the first file in, stops at the second,
    /// and stays shut.
    private func publishStoppedPartWay(_ laid: Laid) async {
        StartOfYearLeftPartWayTests.Door(["fileInUseAtSwap": 1, "putBackFailsAt": 0, "everythingStaysInUse": true]).shut()
        await JournaledStep.$patience.withValue(StartOfYearLeftPartWayTests.brief) {
            await laid.model.publish()
        }
    }

    private func theChange(of model: LinksChecklistSheetModel) throws -> ChangeLeftPartWay {
        guard case .leftPartWay(let left) = model.stage else {
            XCTFail("no table: \(model.stage)")
            throw CancellationError()
        }
        return left
    }

    private func sheet(of model: LinksChecklistSheetModel) -> SheetHost {
        let host: SheetHost = SheetHost(LinksChecklistSheet(model: model))
        hosts.append(host)
        return host
    }

    private func pagesTable(in host: SheetHost) -> NSTableView? {
        for table in host.tables() where PageTablesSheetTests.titles(of: table) == ["Page", "Now"] {
            return table
        }
        return nil
    }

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

    private func banner(of laid: Laid) -> ChangeLeftPartWay? {
        return ChangesLeftPartWay.shared.change(
            folderPath: laid.made.root.path, courseCode: laid.made.course.code, sectionNumber: 1
        )
    }

    /// How many hidden pages the section's line counts, read again.
    private func hiddenPagesOnTheLine(_ laid: Laid) -> Int {
        SectionProblems.shared.reloadTheHiddenPages(folder: laid.made.root, course: laid.made.course, sectionNumber: 1)
        return SectionProblems.shared.hiddenPagesCount(
            folder: laid.made.root, courseCode: laid.made.course.code, sectionNumber: 1
        )
    }

    private func url(of title: String, _ laid: Laid) throws -> URL {
        return try XCTUnwrap(laid.urls[title], title)
    }

    private func isPublished(_ title: String, _ laid: Laid) throws -> Bool {
        return try LinksChecklistTests.visible(try url(of: title, laid))
    }

    private func publishedPages(_ laid: Laid) throws -> [String] {
        var published: [String] = []
        for title in LinksChecklistLeftPartWayTests.everyPage {
            if try isPublished(title, laid) {
                published.append(title)
            }
        }
        return published
    }

    private func hiddenPages(_ laid: Laid) throws -> [String] {
        var hidden: [String] = []
        for title in LinksChecklistLeftPartWayTests.everyPage {
            if try !isPublished(title, laid) {
                hidden.append(title)
            }
        }
        return hidden
    }

    /// The step's own content of a page, as if it had gone in.
    private func shownToStudents(_ page: URL) throws {
        let text: String = try String(contentsOf: page, encoding: .utf8)
        let isAClass: Bool = page.lastPathComponent == "Unit 2, Day 5.md"
        let shown: (text: String, outcome: FrontmatterWriteOutcome) = AssistPageVisibility.setting(
            published: true, in: text, forSection: 1, isSectionLocal: isAClass
        )
        try shown.text.write(to: page, atomically: true, encoding: .utf8)
    }

    private func contents(_ laid: Laid) throws -> [String: Data] {
        var contents: [String: Data] = [:]
        for (title, url) in laid.urls {
            contents[title] = try Data(contentsOf: url)
        }
        return contents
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
