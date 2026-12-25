import AppKit
import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

/// Another program saved a page at the moment Plantoir did (#1068; rulings
/// 223.7, 223.9, 224.G2 and 224.G3): the teacher is told once, with the
/// page's name and a button that shows it. `shared-rules.json` →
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
        let made: AssistFixture.Made = try aSection(surface: .menu, days: [], published: false)
        try "---\ntitle: Watt\npublishForSection1: false\ncreatedSection1: 2026-02-01T07:00:00.000-0400\n---\n\nA watt.\n"
            .write(to: made.course.directoryURL.appendingPathComponent("Concepts/Watt.md"), atomically: true, encoding: .utf8)
        try AssistFixture.write(page: "Unit 1, Day 1", publish: "false", body: "See [[Watt]].", in: made.course)
        try AssistFixture.write(page: "Unit 1, Day 2", publish: "true", body: "Two.", in: made.course)
        race(into: "Unit 1, Day 1.md")
        let outcome: AssistToolOutcome = await change(["Unit 1, Day 1"], publishes: true, on: made)
        XCTAssertNil(outcome.anotherProgramChanged)
        XCTAssertEqual(
            outcome.leftPartWay?.title, "Only some of the pages you ticked were published.", outcome.detail
        )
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

    /// Either button, in the alert: the version kept is said once, and OK
    /// closes the sheet.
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
            let first: NSWindow = try await theAlert(of: host, default: "Finish")
            press(button, in: first)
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

    /// Both buttons of the banner say it: read from the view's own source.
    func testBothButtonsOfTheBannerSayIt() throws {
        let file: URL = AlertLookTests.appFolder().appendingPathComponent("Views/Section/ChangeLeftPartWayNoticeView.swift")
        let code: String = try String(contentsOf: file, encoding: .utf8)
        XCTAssertTrue(code.contains("sayWhatWasKept(await ChangesLeftPartWay.shared.putEverythingBack(change))"))
        XCTAssertTrue(code.contains("sayWhatWasKept(await ChangesLeftPartWay.shared.finish(change))"))
        XCTAssertTrue(code.contains(".stoppedChangeAlert(anotherProgramsChange"))
    }

    /// Two versions kept have no words here: ruling 224.G1's table.
    func testTwoVersionsKeptAreNotSaidAsOne() {
        var kept: [UndoKeptVersion] = []
        for day in 1...2 {
            kept.append(UndoKeptVersion(
                page: "Unit 1, Day \(day)", relativePath: "\(day).md", fileURL: URL(fileURLWithPath: "/x/\(day).md"),
                kept: URL(fileURLWithPath: "/x/\(day) (kept by Undo).md")
            ))
        }
        XCTAssertNil(AnotherProgramChangedAPage(keptAfterAButton: kept))
        XCTAssertNotNil(AnotherProgramChangedAPage(keptAfterAButton: [kept[0]]))
        XCTAssertNil(AnotherProgramChangedAPage(keptAfterAButton: []))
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
        let isGone: Mutex<Bool> = Mutex(false)
        UndoKillPoints.beforeTheRename = { (_: Int, url: URL) in
            try? FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: url.path)
            isGone.withLock { (gone: inout Bool) in
                gone = true
            }
        }
        UndoKillPoints.fileInUseAtSwap = { (_: Int) -> Bool in
            return isGone.withLock { (gone: inout Bool) -> Bool in
                return gone
            }
        }
        UndoKillPoints.putBackFailsAt = { (_: Int) -> Bool in true }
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

    private func aSheet(on made: AssistFixture.Made, closed: Closed) -> (SectionVerbSheetModel, SheetHost) {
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
