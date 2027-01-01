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

    /// The day the fixture's runner reads, so "this year" is the same year in
    /// the records, the names expected and the rollover, whenever this runs.
    private let today: CalendarDay = AssistFixture.pinnedDay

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

    func testAFullBoxTheSentenceAndTheExampleAreTheContracts() throws {
        let rule: [String: Any] = try RollOverAddressWordTests.rule()
        let full: [[String: String]] = try XCTUnwrap(rule["fullCases"] as? [[String: String]])
        XCTAssertGreaterThanOrEqual(full.count, 4)
        for contractCase in full {
            let why: String = try XCTUnwrap(contractCase["why"])
            let kept: (before: String, after: String) = RollOverAddressWord.settled(
                before: try XCTUnwrap(contractCase["before"]), after: try XCTUnwrap(contractCase["after"])
            )
            XCTAssertEqual(kept.before, contractCase["isBefore"], why)
            XCTAssertEqual(kept.after, contractCase["isAfter"], why)
        }
        let saidCases: [[String: Any]] = try XCTUnwrap(rule["saidCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(saidCases.count, 6)
        for contractCase in saidCases {
            let said: String = try XCTUnwrap(contractCase["said"] as? String)
            let command: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(said), said)
            XCTAssertEqual(command.arguments["website"], "new", said)
            XCTAssertEqual(command.arguments[RollOverAddressWord.argument], contractCase["word"] as? String, said)
        }
        XCTAssertEqual(rule["exampleWords"] as? [String], RollOverAddressWord.examples)
        let examples: [[String: Any]] = try XCTUnwrap(rule["exampleCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(examples.count, 4)
        for contractCase in examples {
            var kept: [RollOverAddressWord.Kept] = []
            for record in try XCTUnwrap(contractCase["kept"] as? [[String: String]]) {
                kept.append(RollOverAddressWord.Kept(name: try XCTUnwrap(record["name"]), word: record["word"] ?? ""))
            }
            XCTAssertEqual(
                RollOverAddressWord.example(kept: kept, stem: try XCTUnwrap(contractCase["stem"] as? String)),
                contractCase["example"] as? String
            )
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
        model.rollOver = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: today)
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
            forSection: 1, in: made.course, today: today
        )
        XCTAssertTrue(model.rollOver.theAddressChanged(now: now))
        XCTAssertEqual(model.rollOver.word?.word, "fall", "what was typed stays")
        XCTAssertEqual(model.rollOver.word?.isUsed, true)
        XCTAssertFalse(model.defaultButtonIsEnabled)
    }

    /// Next year's address is its own, and Netlify asks for the whole name.
    func testNoWordIsAskedForWhenTheAddressIsNew() throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        let january: CalendarDay = try XCTUnwrap(CalendarDay(text: "\(today.year + 1)-01-04"))
        let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: january)
        XCTAssertEqual(choice.website, .asked)
        XCTAssertNil(choice.word)
        let onNetlify: Course = try RollOverFromTheMenuTests.deployingTo("netlify", made.course)
        XCTAssertNil(RollOverFromTheMenu.wordQuestion(forSection: 1, in: onNetlify, today: today))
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
            kind: .rollOver, course: made.course, sectionNumber: 1, title: AssistWording.menuRollOverTitle(course: "ICS3U", section: "1"),
            item: .rollOverToANewYear
        )
        model.rollOver = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: today)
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

        // Full: a letter more is refused where it is typed, and nothing the
        // teacher typed earlier goes.
        for typed in ["b", "c", "d", "e", "f", "g", "h"] {
            editor.insertText(typed, replacementRange: editor.selectedRange())
        }
        XCTAssertEqual(editor.string, "fxbcdefghall")
        editor.insertText("z", replacementRange: editor.selectedRange())
        XCTAssertEqual(editor.string, "fxbcdefghall")
        XCTAssertEqual(editor.selectedRange().location, 9)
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

        let undone: UndoOutcome = UndoJournal(folderURL: listFolder).undoNewest(resolveRoot: { _ in return made.root })
        guard case .undone = undone else {
            return XCTFail("Undo did not take the rollover back: \(undone)")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: waiting.path), "one Undo takes the word back")
        XCTAssertTrue(FileManager.default.fileExists(atPath: record.path), "with the old website's record")
    }

    /// Not deployed yet: rolling over again asks nothing and keeps the word.
    func testAWaitingWordIsKept() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        for word in ["fall", nil] {
            _ = await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", word: word, planning: false)
            )
            XCTAssertEqual(
                RollOverFromTheMenu.website(forSection: 1, in: made.course, today: today), .notDeployedYet
            )
            XCTAssertEqual(
                RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall"
            )
        }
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
        let lastYear: String = "ics3u-s1-\(today.year - 1)-lastname"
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
        // Russell's words, ruling 209.5.
        let ruled: String = "The new website needs a short word to tell it from the old one, such as “fall”.\n\n"
            + "To choose it, say “roll this section over onto a new website, fall”.\n\n"
            + "Until then, this section still deploys to the old website."
        // Russell's words, ruling 211.6.
        let ruledForAUsedWord: String = "This section already has a website with that word. Choose another.\n\n"
            + "To choose it, say “roll this section over onto a new website, winter”.\n\n"
            + "Until then, this section still deploys to the old website."
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try deployedThisYear(surface: surface)
            _ = RollOverFromTheMenuTests.countCopies(of: made)
            var turn: [String: Any] = ["rollover": "yes", "website": "new"]
            for tool in ["plan_re_date_classes", "re_date_classes", "plan_re_date_classes"] {
                let asked: AssistToolOutcome = await AssistFixture.run(tool, with: turn, on: made.runner)
                let said: String = asked.forTheCard + asked.summary
                XCTAssertTrue(said.contains(ruled), said)
                XCTAssertFalse(said.contains(AssistWording.menuRollOverWordLabel), said)
                XCTAssertFalse(said.contains(AssistWording.rolloverWebsiteNotDecided), said)
                XCTAssertFalse(said.contains(AssistToolRunner.menuRolloverStartsANewWebsite), said)
                XCTAssertEqual(RollOverFromTheMenu.website(forSection: 1, in: made.course, today: today), .asked)
            }
            let sentence: String = AssistCardCommand.rollOverOntoANewWebsite + ", Fall."
            let command: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(sentence))
            for (key, value) in command.arguments {
                turn[key] = value
            }
            XCTAssertEqual(turn[RollOverAddressWord.argument] as? String, "fall")
            let done: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: turn, on: made.runner)
            XCTAssertTrue(done.summary.contains(AssistWording.rolloverStartedANewWebsiteFromTheMenu()), done.summary)
            XCTAssertFalse(done.summary.contains("will ask what to call"), "the word has named it: \(done.summary)")
            XCTAssertEqual(
                RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall"
            )
            try write(name: oldName + "-fall", word: "fall", to: "section1.json", in: made.course)
            let used: AssistToolOutcome = await AssistFixture.run("re_date_classes", with: turn, on: made.runner)
            XCTAssertTrue(used.summary.hasSuffix(ruledForAUsedWord), used.summary)
            XCTAssertFalse(used.summary.contains(AssistWording.rolloverWebsiteNotDecided), used.summary)
            XCTAssertFalse(used.summary.contains(sentence.dropLast().lowercased()), "the used word is offered again")
        }
    }

    /// Said to a section that is on no website now: the same, since the word
    /// has named the next one.
    func testAnAssistantsWordOnASectionOnNoWebsite() async throws {
        for surface in [AssistToolRunner.Surface.local, .mcp] {
            let made: AssistFixture.Made = try setAsideThisYear(surface: surface)
            let done: AssistToolOutcome = await AssistFixture.run(
                "re_date_classes", with: ["rollover": "yes", "website": "new", "address_word": "fall"], on: made.runner
            )
            XCTAssertTrue(done.summary.contains(AssistWording.menuRollOverNotDeployedYet), done.summary)
            XCTAssertFalse(done.summary.contains(AssistWording.rolloverHadNoWebsiteYet), done.summary)
            XCTAssertEqual(
                RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall"
            )
        }
    }

    /// Courtesy is never the word.
    func testPleaseIsNotAWord() throws {
        let opening: String = AssistCardCommand.rollOverOntoANewWebsite
        let please: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(opening + ", please"))
        XCTAssertNil(please.arguments[RollOverAddressWord.argument])
        XCTAssertEqual(please.arguments["website"], "new")
        let noSpace: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(opening + ",please"))
        XCTAssertNil(noSpace.arguments[RollOverAddressWord.argument])
        for said in [", fall, please", ", fall please.", ",fall,please"] {
            let both: AssistCardCommand = try XCTUnwrap(AssistCardCommand.matching(opening + said))
            XCTAssertEqual(both.arguments[RollOverAddressWord.argument], "fall", said)
        }
    }

    // MARK: - On no website, with an old one of this year

    /// Rolled over earlier this year, not deployed since, no name waiting: the
    /// next deploy would go on with the old website, so the question is asked,
    /// read from the disk. The custom domain chosen in the sheet is carried out.
    func testASetAsideRecordFromThisYearIsAskedAbout() async throws {
        let made: AssistFixture.Made = try setAsideThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let config: URL = made.course.configFileURL
        var values: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: config)) as? [String: Any]
        )
        values["custom_domains"] = ["sections": ["section1": ["cloudflare_pages": "ics3u.example.ca"]]]
        try JSONSerialization.data(withJSONObject: values).write(to: config)
        try made.course.configuration.reloadFromDisk(url: config)
        XCTAssertFalse(DeployCommand.sectionIsPinned(forSection: 1, in: made.course))
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: today
        )
        XCTAssertEqual(choice.website, .asked)
        choice.answer = .startANewWebsite
        XCTAssertTrue(choice.asksForAWord)
        choice.word?.word = "fall"
        XCTAssertEqual(choice.domainsAskedAbout.count, 1)

        let outcome: AssistToolOutcome = await made.runner.run(call: SectionVerbs.rollOver(
            course: "ICS3U", section: 1, website: "new", word: choice.wordSent, domains: choice.domainsSent, planning: false
        ))
        XCTAssertTrue(outcome.summary.contains(AssistWording.menuRollOverNotDeployedYet), outcome.summary)
        XCTAssertEqual(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), oldName + "-fall")
        try made.course.configuration.reloadFromDisk(url: config)
        XCTAssertEqual(
            made.course.configuration.customDomain(forSection: 1, destinationType: "cloudflare_pages"), "",
            "Remove it was chosen, and it is still there"
        )
    }

    /// Moved off Cloudflare and rolled over at the same address: the word goes
    /// with the old record, so a deploy to Cloudflare added back in a later
    /// year is never sent to the old website by its name.
    func testTheWordGoesWithARecordOfAHostNotInUse() async throws {
        for surface in [AssistToolRunner.Surface.menu, .local] {
            let made: AssistFixture.Made = try deployedThisYear(surface: surface)
            _ = RollOverFromTheMenuTests.countCopies(of: made)
            try write(name: oldName + "-fall", word: "fall", to: "section1.json", in: made.course)
            try write(name: oldName + "-fall", word: "fall", to: "section1.address.json", in: made.course)
            // Still on Cloudflare: it stays.
            _ = await AssistFixture.run("re_date_classes", with: ["rollover": "yes", "website": "same"], on: made.runner)
            XCTAssertNotNil(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL))
            _ = try RollOverFromTheMenuTests.deployingTo("local_folder", made.course)
            _ = await AssistFixture.run("re_date_classes", with: ["rollover": "yes", "website": "same"], on: made.runner)
            XCTAssertNil(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL), "\(surface)")
        }
    }

    /// A copy kept for reference does not hold the live section's next name.
    func testAReferenceCopyHasNoNameWaiting() throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        try write(name: oldName + "-fall", word: "fall", to: "section1.address.json", in: made.course)
        let copy: URL = made.root.appendingPathComponent("ICS3U-2025")
        try FileManager.default.copyItem(at: made.course.directoryURL, to: copy)
        _ = try ReferenceCopier.makeIntoAReferenceCourse(at: copy, schoolYear: 2025)
        XCTAssertNil(RollOverAddressWord.waitingName(forSection: 1, in: copy))
        XCTAssertNotNil(RollOverAddressWord.waitingName(forSection: 1, in: made.course.directoryURL))
    }

    /// #669: a section on GitHub Pages is asked for a word as one on
    /// Cloudflare is, sees its own address, and the name is left for the
    /// deploy in GitHub's own folder.
    func testAGitHubSectionIsAskedForAWordAndTheNameIsLeftForItsDeploy() async throws {
        let made: AssistFixture.Made = try deployedThisYear(surface: .menu)
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let course: Course = try RollOverFromTheMenuTests.deployingTo("github_pages", made.course)
        try FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(".cloudflare_sites"))
        let folder: URL = course.directoryURL.appendingPathComponent(".github_sites")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try Data("{\"name\": \"\(oldName)\", \"owner\": \"Quill\", \"id\": 7}".utf8)
            .write(to: folder.appendingPathComponent("section1.json"))
        var question: RollOverAddressWord.Question = try XCTUnwrap(
            RollOverFromTheMenu.wordQuestion(forSection: 1, in: course, today: today)
        )
        XCTAssertEqual(question.address, "quill.github.io/" + oldName + "-…")
        question.word = "fall"
        XCTAssertEqual(question.address, "quill.github.io/" + oldName + "-fall")
        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", word: "fall", planning: false)
        )
        let waiting: URL = folder.appendingPathComponent("section1.address.json")
        let left: [String: String] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: waiting)) as? [String: String]
        )
        XCTAssertEqual(left, ["name": oldName + "-fall", "word": "fall"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: folder.appendingPathComponent("section1.json").path))
        XCTAssertEqual(
            RollOverFromTheMenu.website(forSection: 1, in: course, today: today), .notDeployedYet
        )
    }

    // MARK: - Functions

    /// The same, its record set aside earlier this year and no name waiting.
    private func setAsideThisYear(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try deployedThisYear(surface: surface)
        let folder: URL = made.course.directoryURL.appendingPathComponent(".cloudflare_sites")
        try FileManager.default.moveItem(
            at: folder.appendingPathComponent("section1.json"),
            to: folder.appendingPathComponent("section1.previous-2026-01-05_120000.json")
        )
        return made
    }

    private var oldName: String {
        return "ics3u-s1-\(today.year)-lastname"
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
