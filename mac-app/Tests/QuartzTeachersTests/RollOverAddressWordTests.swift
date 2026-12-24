import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The short word that gives a section rolled over twice in one calendar year
/// a Cloudflare website of its own (#915): the rule from the contract
/// (`subjectMenus.rollOverSheet.addressWord`), the sheet, the rollover's one
/// step with its Undo, and an assistant's way of asking. What `deploy.py`
/// does with the name is `scripts/test_deploy_cloudflare_project.py`.
@MainActor
final class RollOverAddressWordTests: XCTestCase {

    // MARK: - Stored properties

    private var listFolder: URL!

    // MARK: - Set up and tear down

    override func setUp() async throws {
        try await super.setUp()
        listFolder = FileManager.default.temporaryDirectory.appendingPathComponent("word-\(UUID().uuidString)")
        UndoJournalLocation.folderOverride = listFolder
        UndoContractReplay.registerTheFrontPageMaintainer()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
        SectionMenuActivity.reset()
        try await super.tearDown()
    }

    // MARK: - The contract

    func testWhatTheBoxKeepsIsTheContracts() throws {
        let rule: [String: Any] = try RollOverAddressWordTests.rule()
        XCTAssertEqual(rule["longest"] as? Int, RollOverAddressWord.longestWord)
        let cases: [[String: String]] = try XCTUnwrap(rule["settledCases"] as? [[String: String]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for contractCase in cases {
            let typed: String = try XCTUnwrap(contractCase["typed"])
            XCTAssertEqual(RollOverAddressWord.settled(typed), contractCase["word"], typed)
        }
    }

    func testTheNameTheAddressAndAUsedWordAreTheContracts() throws {
        let cases: [[String: Any]] = try XCTUnwrap(RollOverAddressWordTests.rule()["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            var kept: [RollOverAddressWord.Kept] = []
            for record in try XCTUnwrap(contractCase["kept"] as? [[String: String]], why) {
                kept.append(RollOverAddressWord.Kept(name: try XCTUnwrap(record["name"]), word: record["word"] ?? ""))
            }
            let question: RollOverAddressWord.Question = RollOverAddressWord.Question(
                kept: kept,
                stem: RollOverFromTheMenu.cloudflareNameStem(
                    courseCode: try XCTUnwrap(contractCase["courseCode"] as? String),
                    section: try XCTUnwrap(contractCase["section"] as? Int),
                    year: try XCTUnwrap(contractCase["year"] as? Int)
                ),
                word: try XCTUnwrap(contractCase["word"] as? String)
            )
            XCTAssertEqual(question.isUsed, contractCase["used"] as? Bool, why)
            XCTAssertEqual(question.goesOn, contractCase["name"] is String, why)
            if let name = contractCase["name"] as? String {
                XCTAssertEqual(question.name, name, why)
                XCTAssertLessThanOrEqual(question.name.count, RollOverAddressWord.longestName, why)
            }
            if let address = contractCase["address"] as? String {
                XCTAssertEqual(question.address, address, why)
            }
        }
    }

    // MARK: - The sheet

    /// Continue waits for a word that no website of the section has, and only
    /// under a new address.
    func testTheSheetWaitsForAWord() throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: made.course, sectionNumber: 1, title: "", item: .rollOverToANewYear
        )
        model.rollOver = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: CalendarDay.today())
        XCTAssertEqual(model.rollOver.website, .asked)
        XCTAssertFalse(model.rollOver.asksForAWord, "nothing chosen yet")
        model.rollOver.answer = .keepTheSameWebsite
        XCTAssertFalse(model.rollOver.asksForAWord)
        XCTAssertTrue(model.defaultButtonIsEnabled)
        XCTAssertNil(model.rollOver.wordSent)
        model.rollOver.answer = .startANewWebsite
        XCTAssertTrue(model.rollOver.asksForAWord)
        XCTAssertFalse(model.defaultButtonIsEnabled, "no word yet")
        model.rollOver.word?.word = "fall"
        XCTAssertTrue(model.defaultButtonIsEnabled)
        XCTAssertEqual(model.rollOver.wordSent, "fall")

        // Deployed under the sheet with that very word: looked at again.
        try write(name: oldName + "-fall", word: "fall", to: "section1.json", in: made.course)
        let now: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: CalendarDay.today()
        )
        XCTAssertTrue(model.rollOver.theAddressChanged(now: now))
        XCTAssertEqual(model.rollOver.word?.word, "fall", "what was typed stays")
        XCTAssertEqual(model.rollOver.word?.isUsed, true)
        XCTAssertFalse(model.defaultButtonIsEnabled)
    }

    /// Next year's address is its own, and Netlify asks for the whole name.
    func testNoWordIsAskedForWhenTheAddressIsNew() throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        let january: CalendarDay = try XCTUnwrap(CalendarDay(text: "\(CalendarDay.today().year + 1)-01-04"))
        let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: january)
        XCTAssertEqual(choice.website, .asked)
        XCTAssertNil(choice.word)
        let onNetlify: Course = try RollOverFromTheMenuTests.deployingTo("netlify", made.course)
        XCTAssertNil(RollOverFromTheMenu.wordQuestion(forSection: 1, in: onNetlify, today: CalendarDay.today()))
    }

    /// The box holds only what an address can, as it is typed.
    func testTheBoxSettlesInsideTheChange() throws {
        var word: String = ""
        let entry: AddressWordEntry = AddressWordEntry(word: Binding(get: { return word }, set: { typed in word = typed }))
        let field: NSTextField = NSTextField(string: "")
        field.delegate = entry
        for (typed, settled) in [("F", "f"), ("f!", "f"), ("f a", "fa"), ("", "")] {
            field.stringValue = typed
            entry.controlTextDidChange(Notification(name: NSControl.textDidChangeNotification, object: field))
            XCTAssertEqual(field.stringValue, settled, typed)
            XCTAssertEqual(word, settled, typed)
        }
    }

    /// Drawn as the sheet draws it: choosing A new address puts the keyboard
    /// in the box, what is typed is settled there, and the button follows.
    func testTypingInTheSheet() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: made.course, sectionNumber: 1, title: "Roll over ICS3U Section 1",
            item: .rollOverToANewYear
        )
        model.rollOver = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: CalendarDay.today())
        let host: SheetHost = SheetHost(SectionVerbSheet(model: model, pressDefault: {}, cancel: {}))
        defer {
            host.close()
        }
        model.rollOver.answer = .startANewWebsite
        await host.settle()
        let sheet: NSWindow = try XCTUnwrap(host.sheet)
        let editor: NSTextView = try XCTUnwrap(sheet.firstResponder as? NSTextView, "the box has the keyboard")
        for typed in ["F", "a", " ", "L", "l"] {
            editor.insertText(typed, replacementRange: editor.selectedRange())
        }
        await host.settle()
        XCTAssertEqual(editor.string, "fall")
        XCTAssertEqual(model.rollOver.word?.word, "fall")
        XCTAssertTrue(model.defaultButtonIsEnabled)
        // In the middle, the insertion point stays where the teacher is.
        editor.setSelectedRange(NSRange(location: 1, length: 0))
        editor.insertText("X", replacementRange: editor.selectedRange())
        XCTAssertEqual(editor.string, "fxall")
        XCTAssertEqual(editor.selectedRange().location, 2)
    }

    // MARK: - The rollover

    /// One step: the old record set aside, the name left for the deploy, and
    /// one Undo that takes both back.
    func testTheWordIsLeftForTheDeployAndUndoTakesItBack() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let waiting: URL = RollOverAddressWord.waitingURL(forSection: 1, in: made.course.directoryURL)
        let record: URL = waiting.deletingLastPathComponent().appendingPathComponent("section1.json")
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", word: "fall", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverStartedANewWebsiteFromTheMenu()), outcome.summary)
        XCTAssertFalse(FileManager.default.fileExists(atPath: record.path))
        let left: [String: String] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: waiting)) as? [String: String]
        )
        XCTAssertEqual(left, ["name": oldName + "-fall", "word": "fall"])

        // Not deployed yet: rolling over again asks nothing and keeps it.
        let again: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: CalendarDay.today()
        )
        XCTAssertEqual(again.website, .notDeployedYet)
        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall")

        let list: UndoJournal = UndoJournal(folderURL: listFolder)
        while FileManager.default.fileExists(atPath: waiting.path) {
            let undone: UndoOutcome = list.undoNewest(resolveRoot: { _ in return made.root })
            guard case .undone = undone else {
                return XCTFail("Undo did not take the word back: \(undone)")
            }
        }
        XCTAssertTrue(FileManager.default.fileExists(atPath: record.path), "the old website's record came back with it")
    }

    /// Two rollovers in one year, a deploy after each: three websites.
    func testRolledOverTwiceInOneYear() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        var names: Set<String> = [oldName]
        for word in ["fall", "late"] {
            _ = await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", word: word, planning: false)
            )
            let name: String = try XCTUnwrap(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL))
            XCTAssertTrue(names.insert(name).inserted, "\(name) is an old website's")
            try write(name: name, word: word, to: "section1.json", in: made.course)
        }
        XCTAssertEqual(names, [oldName, oldName + "-fall", oldName + "-late"])
    }

    /// A call from the menu whose word is used, or missing, changes nothing.
    func testTheMenuNeverStartsAWebsiteWithoutAWord() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        try write(name: oldName + "-fall", word: "fall", to: "section1.previous-2026-01-01_000000.json", in: made.course)
        for word in ["fall", nil] {
            let outcome: AssistToolOutcome = await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", word: word, planning: false)
            )
            XCTAssertEqual(outcome.summary, AssistWording.menuRollOverWordUsed)
            XCTAssertNil(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL))
        }
    }

    /// A name no longer needed goes with the next rollover to a new address.
    func testAnOldWordGoesWhenNoneIsNeeded() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let lastYear: String = "ics3u-s1-\(CalendarDay.today().year - 1)-lastname"
        try write(name: lastYear + "-fall", word: "fall", to: "section1.json", in: made.course)
        try write(name: lastYear + "-fall", word: "fall", to: "section1.address.json", in: made.course)
        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertNil(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL))
    }

    // MARK: - The assistants

    /// Neither assistant starts a website the deploy would not make: the word
    /// is asked for, and the sentence that answers it works.
    func testAnAssistantAsksForTheWord() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try deployedThisYear(surface: surface)
            _ = RollOverFromTheMenuTests.countCopies(of: made)
            var turn: [String: Any] = ["rollover": "yes", "website": "new"]
            for tool in ["plan_re_date_classes", "re_date_classes", "plan_re_date_classes"] {
                let asked: AssistToolOutcome = await AssistFixture.run(tool, with: turn, on: made.runner)
                let said: String = asked.forTheCard + asked.summary
                XCTAssertTrue(said.contains(AssistWording.menuRollOverWordLabel + "."), said)
                XCTAssertTrue(said.contains(AssistWording.rolloverWebsiteNotDecided), said)
                XCTAssertFalse(said.contains(AssistToolRunner.menuRolloverStartsANewWebsite), said)
                XCTAssertEqual(RollOverFromTheMenu.website(forSection: 1, in: made.course, today: CalendarDay.today()), .asked)
            }
            let sentence: String = AssistCardCommand.rollOverOntoANewWebsite + ", Fall."
            let command: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(sentence))
            for (key, value) in command.arguments {
                turn[key] = value
            }
            XCTAssertEqual(turn[RollOverAddressWord.argument] as? String, "fall")
            let done: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: turn, on: made.runner)
            XCTAssertTrue(done.summary.contains(AssistWording.rolloverIsOnANewWebsite), done.summary)
            XCTAssertEqual(
                RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall"
            )
            try write(name: oldName + "-fall", word: "fall", to: "section1.json", in: made.course)
            let used: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: turn, on: made.runner)
            XCTAssertTrue(used.summary.contains(AssistWording.menuRollOverWordUsed), used.summary)
        }
    }

    // MARK: - Functions

    private var oldName: String {
        return "ics3u-s1-\(CalendarDay.today().year)-lastname"
    }

    private static func rule() throws -> [String: Any] {
        let sheet: [String: Any] = try XCTUnwrap(try SubjectMenuRulesTests.section()["rollOverSheet"] as? [String: Any])
        return try XCTUnwrap(sheet["addressWord"] as? [String: Any])
    }

    /// A section that needs re-dating, deployed to Cloudflare this year.
    private func deployedThisYear(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(
            withMarker: false, surface: surface, for: self
        )
        addTeardownBlock {
            try? FileManager.default.removeItem(at: made.root)
        }
        let course: Course = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
        try write(name: oldName, word: "", to: "section1.json", in: course)
        return (root: made.root, course: course, runner: made.runner, siteWork: made.siteWork)
    }

    private func write(name: String, word: String, to file: String, in course: Course) throws {
        let folder: URL = course.directoryURL.appendingPathComponent(".cloudflare_sites")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try RollOverAddressWord.waitingText(word: word, name: name).write(
            to: folder.appendingPathComponent(file), atomically: true, encoding: .utf8
        )
    }
}
