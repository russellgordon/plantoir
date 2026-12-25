import Synchronization
import XCTest
@testable import QuartzTeachers

/// A change of several pages that could not be saved (#1068, places 4, 5, 6
/// and 8; page four, drawings 25 and 26): every page is as it was, and the
/// teacher is told what was not done and which page stood in the way, with
/// Try Again. The words and cases are `shared-rules.json` →
/// `undo.savesOfSeveralPages`.
@MainActor
final class SaveThatStoppedTests: XCTestCase {

    // MARK: - Stored properties

    private var roots: [URL] = []

    /// Pages a test locked, unlocked again before their folder is removed.
    private var lockedPages: [URL] = []
    private var previousTrail: ProblemReportStore = ActivityTrail.store

    /// Tries that do not make a test wait three seconds.
    private let brief: JournaledStep.Patience = JournaledStep.Patience(
        tryFor: .milliseconds(60), between: .milliseconds(10)
    )

    // MARK: - Set up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
    }

    override func tearDown() async throws {
        UndoKillPoints.fileInUseAtSwap = nil
        UndoKillPoints.stagingWriteFailsAt = nil
        ActivityTrail.store = previousTrail
        for page in lockedPages {
            try? RollOverLastStepTests.putRight(page)
        }
        lockedPages = []
        for root in roots {
            try? FileManager.default.removeItem(at: root)
        }
        roots = []
    }

    // MARK: - Helpers

    private func rules() throws -> [String: Any] {
        return try XCTUnwrap(UndoContractReplay.undoBlock()["savesOfSeveralPages"] as? [String: Any])
    }

    private func keep(_ made: AssistFixture.Made) {
        roots.append(made.root)
        ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
    }

    /// Three classes of Unit 1 on the class days before two more.
    private func aSection(surface: AssistToolRunner.Surface) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: surface)
        keep(made)
        try AssistFixture.keepScheduledPublishingInside(made.root, for: self)
        let days: [String] = ["2026-09-08", "2026-09-10", "2026-09-14"]
        for number in 1...3 {
            try AssistFixture.write(
                page: "Unit 1, Day \(number)", publish: "false", date: days[number - 1], body: "Body.", in: made.course
            )
        }
        try DuplicateAsNextClassTests.rememberTimetable(days + ["2026-09-16", "2026-09-18"], in: made.course)
        return made
    }

    /// Every page of the course, by its path.
    private func pages(of course: Course) -> [String: Data] {
        var held: [String: Data] = [:]
        let walk: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: course.directoryURL, includingPropertiesForKeys: nil
        )
        while let url = walk?.nextObject() as? URL {
            if url.pathExtension == "md", let data = try? Data(contentsOf: url) {
                held[url.path] = data
            }
        }
        return held
    }

    // MARK: - The contract

    func testTheWordingIsTheContracts() throws {
        let wording: [String: String] = try XCTUnwrap(rules()["wording"] as? [String: String])
        let said: [String: String] = [
            "onePublished": SaveThatStopped.Wording.published("{what}", several: false),
            "severalPublished": SaveThatStopped.Wording.published("{what}", several: true),
            "oneHidden": SaveThatStopped.Wording.hidden("{what}", several: false),
            "severalHidden": SaveThatStopped.Wording.hidden("{what}", several: true),
            "pagesYouTicked": SaveThatStopped.Wording.pagesYouTicked,
            "pagesYouNamed": SaveThatStopped.Wording.pagesYouNamed,
            "classesYouUnticked": SaveThatStopped.Wording.classesYouUnticked(nouns: "{nouns}"),
            "duplicated": SaveThatStopped.Wording.duplicated,
            "madeRoom": SaveThatStopped.Wording.madeRoom(nouns: "{nouns}"),
            "reDated": SaveThatStopped.Wording.reDated(nouns: "{nouns}"),
            "added": SaveThatStopped.Wording.added(noun: "{noun}"),
            "severalAdded": SaveThatStopped.Wording.severalAdded(nouns: "{nouns}"),
            "madeReady": SaveThatStopped.Wording.madeReady(course: "{course}", section: "{section}"),
            "nothingChanged": SaveThatStopped.Wording.nothingChanged,
            "inUse": SaveThatStopped.Wording.inUse,
            "inUseBy": SaveThatStopped.Wording.inUseBy(page: "{page}", program: "{program}"),
            "couldNotBeSaved": SaveThatStopped.Wording.couldNotBeSaved,
            "frontPage": SaveThatStopped.Wording.frontPage,
            "cancelButton": SaveThatStopped.Wording.cancelButton,
            "tryAgainButton": SaveThatStopped.Wording.tryAgainButton,
            // Its shape is pinned by `sentenceCases`.
            "asSentences": "{title} {nothingChanged} {label}: {value}.",
        ]
        XCTAssertEqual(said, wording)
    }

    func testEveryTitleNamesWhatWasAskedFor() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .menu)
        keep(made)
        for title in ["Unit 3, Day 1", "Unit 3, Day 2", "Unit 3, Day 3", "Unit 4, Day 1"] {
            try AssistFixture.write(page: title, publish: "false", body: "Body.", in: made.course)
        }
        let classes: [ClassPageSummary] = ClassPages.list(forSection: 1, in: made.course)
        XCTAssertEqual(classes.count, 4)
        let cases: [[String: Any]] = try XCTUnwrap(rules()["whatCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 13)
        // A numbered course: every page of it reads as unit 1 inside Plantoir.
        let numbered: ClassPageNaming = ClassPageNaming(word: "Meeting", scheme: .numbered)
        var meetings: [ClassPageSummary] = []
        for number in 1...3 {
            meetings.append(ClassPageSummary(
                title: "Meeting \(number)", fileURL: AssistFixture.pageURL(of: "Meeting \(number)", in: made.course),
                date: nil, naming: numbered
            ))
        }
        var numberedCases: Int = 0
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let isNumbered: Bool = each["numbered"] as? Bool ?? false
            if isNumbered {
                numberedCases += 1
            }
            var files: [URL] = []
            for title in try XCTUnwrap(each["pages"] as? [String]) {
                files.append(AssistFixture.pageURL(of: title, in: made.course))
            }
            let from: String = try XCTUnwrap(each["from"] as? String)
            let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.whatWasAsked(
                for: files, classes: isNumbered ? meetings : classes, unitWord: isNumbered ? "Meeting" : "Unit",
                fromASheet: from != "assistant", untickedAtDeploy: from == "deploy",
                noun: each["noun"] as? String == "meeting" ? .meeting : .class
            )
            XCTAssertEqual(asked.what, each["expect"] as? String, name)
            XCTAssertEqual(asked.isSeveral, each["several"] as? Bool, name)
        }
        XCTAssertGreaterThan(numberedCases, 0)
    }

    func testTheRowNamesAPageAndNeverAHiddenFile() throws {
        let cases: [[String: Any]] = try XCTUnwrap(rules()["rowCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for each in cases {
            let name: String = try XCTUnwrap(each["name"] as? String)
            let row: FactsQuestionRow? = SaveThatStopped.row(
                forPath: try XCTUnwrap(each["path"] as? String), program: each["program"] as? String
            )
            let expected: [String: String]? = each["expect"] as? [String: String]
            XCTAssertEqual(row?.label, expected?["label"], name)
            XCTAssertEqual(row?.value, expected?["value"], name)
        }
    }

    func testAnAssistantSaysTheSameFacts() throws {
        let cases: [[String: String]] = try XCTUnwrap(rules()["sentenceCases"] as? [[String: String]])
        XCTAssertGreaterThanOrEqual(cases.count, 2)
        for each in cases {
            var row: FactsQuestionRow?
            if let label = each["label"], let value = each["value"] {
                row = FactsQuestionRow(label: label, value: value)
            }
            let stopped: SaveThatStopped = SaveThatStopped(title: try XCTUnwrap(each["title"]), row: row)
            XCTAssertEqual(stopped.asSentences, each["expect"])
        }
    }

    func testWhatIsTriedAgainIsTheContracts() throws {
        let retry: [String: Any] = try XCTUnwrap(rules()["retry"] as? [String: Any])
        let patience: JournaledStep.Patience = JournaledStep.Patience.aFewSeconds
        XCTAssertEqual(patience.tryFor, .seconds(try XCTUnwrap(retry["forSeconds"] as? Int)))
        XCTAssertEqual(patience.between, .milliseconds(try XCTUnwrap(retry["everyMilliseconds"] as? Int)))
        XCTAssertEqual(JournaledStep.patience, patience, "a task that says nothing is patient")
        let cases: [[String: Any]] = try XCTUnwrap(retry["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9)
        for each in cases {
            let name: String = try XCTUnwrap(each["refusal"] as? String)
            let refusal: UndoRefusal
            switch name {
            case "fileIsInUse":
                refusal = .fileIsInUse(path: "a.md")
            case "cannotTellNow":
                refusal = .cannotTellNow(path: "a.md")
            case "couldNotWrite":
                var problem: UndoWriteProblem = .notTold
                if each["because"] as? String == "readOnly" {
                    problem = .readOnly
                }
                if each["because"] as? String == "locked" {
                    problem = .locked
                }
                refusal = .couldNotWrite(path: "a.md", diskIsFull: each["diskIsFull"] as? Bool ?? false, problem: problem)
            case "anotherChange":
                // Not a refusal of the door's here: it is never caught to be
                // tried again (`RefusedForAnotherChangeTests` holds the list).
                XCTAssertEqual(each["triedAgain"] as? Bool, false, name)
                continue
            case "changedSince":
                refusal = .changedSince(firstPath: "a.md", others: 0)
            case "contentMissing":
                refusal = .contentMissing(path: "a.md")
            default:
                return XCTFail("a refusal this test does not know: \(name)")
            }
            XCTAssertEqual(JournaledStep.mayPassByItself(refusal), each["triedAgain"] as? Bool, name)
        }
    }

    // MARK: - Tried again by itself

    /// A page held for two tries and then let go: the teacher sees nothing,
    /// and the change is one entry to undo.
    func testAPageLetGoAMomentLaterIsPublishedWithNothingSaid() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let tries: SaveTries = SaveTries()
        UndoKillPoints.fileInUseAtSwap = { (index: Int) -> Bool in
            return index == 1 && tries.countOne() <= 2
        }
        let patient: JournaledStep.Patience = JournaledStep.Patience(tryFor: .seconds(20), between: .milliseconds(10))
        let depth: Int = made.runner.changeCount
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(patient) {
            return await AssistFixture.run(
                "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], on: made.runner
            )
        }
        XCTAssertNil(outcome.saveStopped, outcome.summary)
        XCTAssertEqual(tries.count, 3, "two refused, one that went in")
        XCTAssertEqual(made.runner.changeCount, depth + 1)
        for title in ["Unit 1, Day 1", "Unit 1, Day 2"] {
            let text: String = try String(contentsOf: AssistFixture.pageURL(of: title, in: made.course), encoding: .utf8)
            XCTAssertNotEqual(PageVisibilityReader.answer(in: text, forSection: 1), .hidden, title)
        }
    }

    // MARK: - Each place, with a page that is never let go

    /// Runs `call` with the page at `index` held, and checks that no page
    /// changed, nothing joined Undo, and what is said is `title` with a page.
    private func assertStops(
        _ tool: String, with arguments: [String: Any], title: String, held index: Int = 0,
        surface: AssistToolRunner.Surface = .menu, file: StaticString = #filePath, line: UInt = #line
    ) async throws {
        let made: AssistFixture.Made = try aSection(surface: surface)
        if tool == "unpublish_pages" {
            for number in 1...3 {
                try AssistFixture.write(page: "Unit 1, Day \(number)", publish: "true", body: "Body.", in: made.course)
            }
        }
        let before: [String: Data] = pages(of: made.course)
        let depth: Int = made.runner.changeCount
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == index }
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(brief) {
            return await AssistFixture.run(tool, with: arguments, on: made.runner)
        }
        UndoKillPoints.fileInUseAtSwap = nil
        let stopped: SaveThatStopped = try XCTUnwrap(outcome.saveStopped, "\(tool): \(outcome.summary)", file: file, line: line)
        XCTAssertEqual(stopped.title, title, file: file, line: line)
        XCTAssertEqual(stopped.row?.label, "Could not be saved", file: file, line: line)
        XCTAssertEqual(outcome.summary, stopped.asSentences, file: file, line: line)
        XCTAssertEqual(pages(of: made.course), before, "\(tool) left a page changed", file: file, line: line)
        XCTAssertEqual(made.runner.changeCount, depth, "\(tool) left something to undo", file: file, line: line)

        // Try Again, the page let go: the same request goes in.
        let again: AssistToolOutcome = await AssistFixture.run(tool, with: arguments, on: made.runner)
        XCTAssertNil(again.saveStopped, again.summary, file: file, line: line)
        XCTAssertNotEqual(pages(of: made.course), before, "\(tool): Try Again did nothing", file: file, line: line)
    }

    func testAUnitThatWasNotPublishedSaysSo() async throws {
        try await assertStops(
            "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2", "Unit 1, Day 3"]],
            title: "Unit 1 was not published.", held: 1
        )
        try await assertStops("publish_pages", with: ["pages": "Unit 1"], title: "Unit 1 was not published.", held: 2, surface: .local)
    }

    func testPagesThatWereNotPublishedOrHiddenSaySo() async throws {
        try await assertStops(
            "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]],
            title: "The pages you ticked were not published.", held: 1
        )
        try await assertStops(
            "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]],
            title: "The pages you named were not published.", held: 1, surface: .local
        )
        try await assertStops(
            "unpublish_pages", with: ["pages": ["Unit 1, Day 2", "Unit 1, Day 3"]],
            title: "The pages you ticked were not hidden.", held: 1
        )
    }

    func testRoomThatWasNotMadeSaysSo() async throws {
        try await assertStops(
            "make_room_for_classes", with: ["unit": 1, "atDay": 2], title: "Room was not made for classes.", held: 1
        )
    }

    func testAClassThatWasNotAddedSaysSo() async throws {
        try await assertStops("add_next_class", with: [:], title: "The class was not added.")
    }

    /// Several asked for at once are "The classes" (ruling 220.3).
    /// MUST FAIL with "The class was not added."
    func testClassesThatWereNotAddedTogetherSaySo() async throws {
        try await assertStops(
            "add_classes", with: ["unit": 1, "howMany": 2], title: "The classes were not added.", surface: .local
        )
        for each in try XCTUnwrap(rules()["addedCases"] as? [[String: Any]]) {
            let noun: ClassNoun = each["noun"] as? String == "meeting" ? .meeting : .class
            let count: Int = try XCTUnwrap(each["count"] as? Int)
            XCTAssertEqual(SaveThatStopped.Change.added(count: count).title(noun: noun), each["expect"] as? String)
        }
    }

    // MARK: - A full disk (ruling 220.1)

    /// Both cases of the contract: the disk full at a page, met through
    /// Publish Pages, and at the Undo list, when there is no page to name.
    /// MUST FAIL with the row kept, on the sheet or from an assistant.
    func testAFullDiskSaysSoInPlaceOfTheRow() async throws {
        let rule: [String: Any] = try XCTUnwrap(rules()["aFullDisk"] as? [String: Any])
        let sentences: [String: String] = try XCTUnwrap(rule["sentences"] as? [String: String])
        let sentence: String = try XCTUnwrap(sentences["mac"])
        let forAnAssistant: String = try XCTUnwrap((rule["asAnAssistant"] as? [String: String])?["mac"])
        var casesRun: [String] = []
        for each in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            let stoppedBy: String = try XCTUnwrap(each["stoppedBy"] as? String)
            casesRun.append(stoppedBy)
            let made: AssistFixture.Made = try aSection(surface: .menu)
            let before: [String: Data] = pages(of: made.course)
            let stopped: SaveThatStopped
            if stoppedBy == "page" {
                UndoKillPoints.stagingWriteFailsAt = { (index: Int) -> Bool in return index == 1 }
                let outcome: AssistToolOutcome = await AssistFixture.run(
                    "publish_pages", with: ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], on: made.runner
                )
                UndoKillPoints.stagingWriteFailsAt = nil
                stopped = try XCTUnwrap(outcome.saveStopped, outcome.summary)
                XCTAssertEqual(outcome.summary, stopped.asSentences)
            } else {
                stopped = try XCTUnwrap(SaveThatStopped.from(
                    NoRoomToRecordTheStep(),
                    change: .published(SaveThatStopped.WhatWasAsked(what: "The pages you ticked", isSeveral: true)),
                    course: "ICS3U", workingFolder: made.root
                ))
            }
            XCTAssertEqual(stopped.title, "The pages you ticked were not published.", stoppedBy)
            XCTAssertEqual(stopped.howToPutItRight, sentence, stoppedBy)
            XCTAssertEqual(stopped.row != nil, each["row"] as? Bool, stoppedBy)
            XCTAssertFalse(stopped.isForAnotherChange, stoppedBy)
            // An assistant has no Try Again: its own sentence, never the row.
            XCTAssertEqual(
                stopped.asSentences, "The pages you ticked were not published. Nothing was changed. " + forAnAssistant, stoppedBy
            )
            XCTAssertEqual(pages(of: made.course), before, stoppedBy)
        }
        XCTAssertEqual(casesRun, ["page", "theList"])
    }

    // MARK: - Another change still being made (ruling 220.2)

    /// Every sentence of the contract, then the wait, and nothing else.
    /// MUST FAIL with any of the four said as its title, or with a busy list
    /// naming the course.
    func testAnotherChangeStillBeingMadeSaysItsOwnSentence() throws {
        let rule: [String: Any] = try XCTUnwrap(rules()["anotherChange"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 24)
        for each in cases {
            let expected: String = try XCTUnwrap(each["expect"] as? String)
            let asked: SaveThatStopped.WhatWasAsked = SaveThatStopped.WhatWasAsked(
                what: each["what"] as? String ?? "", isSeveral: each["several"] as? Bool ?? false
            )
            let change: SaveThatStopped.Change
            switch each["change"] as? String {
            case "published":
                change = .published(asked)
            case "hidden":
                change = .hidden(asked)
            case "duplicated":
                change = .duplicated
            case "madeReady":
                change = .madeReady(course: "ICS3U", section: 1)
            case "madeRoom":
                change = .madeRoom(section: 1)
            case "reDated":
                change = .reDated(section: 1)
            case "added":
                change = .added(count: try XCTUnwrap(each["count"] as? Int))
            default:
                return XCTFail("a change this test does not know: \(expected)")
            }
            let error: JournaledStepError = each["listIsBusy"] as? Bool == true ? .theListIsBusy : .anotherChangeIsUnderWay
            let stopped: SaveThatStopped = try XCTUnwrap(SaveThatStopped.from(
                error, change: change, noun: each["noun"] as? String == "meeting" ? .meeting : .class,
                course: "ICS3U", workingFolder: URL(fileURLWithPath: "/")
            ))
            XCTAssertTrue(stopped.isForAnotherChange, expected)
            XCTAssertEqual(stopped.title, expected)
            XCTAssertEqual(stopped.asSentences, expected + "\n\nWait a moment for it to finish, then try again.")
            XCTAssertNil(stopped.row, expected)
            XCTAssertNil(stopped.howToPutItRight, expected)
        }
    }

    func testAClassThatWasNotDuplicatedSaysSo() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let before: [String: Data] = pages(of: made.course)
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 0 }
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(brief) {
            return await made.runner.run(call: SectionVerbs.duplicateAsNextClass(
                course: "ICS3U", section: 1, sourcePath: "section1/All Classes/Unit 1, Day 1.md", planning: false
            ))
        }
        UndoKillPoints.fileInUseAtSwap = nil
        XCTAssertEqual(outcome.saveStopped?.title, "The page was not duplicated.", outcome.summary)
        XCTAssertEqual(pages(of: made.course), before)
    }

    func testClassesThatWereNotReDatedSaySo() async throws {
        let made: AssistFixture.Made = try AssistFixture.makeSectionNeedingReDating(surface: .menu, for: self)
        keep(made)
        let before: [String: Data] = pages(of: made.course)
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 0 }
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(brief) {
            return await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
        }
        UndoKillPoints.fileInUseAtSwap = nil
        XCTAssertEqual(outcome.saveStopped?.title, "The classes were not re-dated.", outcome.summary)
        XCTAssertEqual(pages(of: made.course), before)
    }

    // MARK: - A page that is itself locked or read-only (ruling 216)

    private func rollOversRule() throws -> [String: Any] {
        let menus: [String: Any] = try XCTUnwrap(
            UndoContractReplay.contract("shared-rules.json")["subjectMenus"] as? [String: Any]
        )
        let sheet: [String: Any] = try XCTUnwrap(menus["rollOverSheet"] as? [String: Any])
        let stops: [String: Any] = try XCTUnwrap(sheet["whenItCannotFinish"] as? [String: Any])
        return try XCTUnwrap(stops["aPageLockedOrReadOnly"] as? [String: Any])
    }

    /// The contract's sentence for a Mac page that is `cause`.
    private func sentence(for cause: String, page: String) throws -> String {
        let sentences: [String: [String: String]] = try XCTUnwrap(
            rollOversRule()["sentences"] as? [String: [String: String]]
        )
        let key: String = try XCTUnwrap(sentences[cause]?["mac"], cause)
        let wording: [String: Any] = try XCTUnwrap(
            UndoContractReplay.contract("assist-wording.json")["wording"] as? [String: Any]
        )
        return try XCTUnwrap(wording[key] as? String, key).replacingOccurrences(of: "{page}", with: page)
    }

    /// The contract's sentence for a Mac page that is `cause`: `says` is
    /// `aPage` or `theFrontPage`, on the sheet or from an assistant.
    private func sentence(for cause: String, of says: String, page: String, asAnAssistant: Bool) throws -> String {
        if says == "aPage" && !asAnAssistant {
            return try sentence(for: cause, page: page)
        }
        let rule: [String: Any] = try XCTUnwrap(rules()["aPageLockedOrReadOnly"] as? [String: Any])
        let place: [String: Any] = asAnAssistant ? try XCTUnwrap(rule["asAnAssistant"] as? [String: Any]) : rule
        let sentences: [String: [String: String]] = try XCTUnwrap(place[says] as? [String: [String: String]], says)
        return try XCTUnwrap(sentences[cause]?["mac"], cause).replacingOccurrences(of: "{page}", with: page)
    }

    /// Locks `page` as Get Info does, until the test ends.
    private func lock(_ page: URL) throws {
        lockedPages.append(page)
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
    }

    private func unlock(_ page: URL) throws {
        try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: page.path)
    }

    /// Every Mac case of the contract, on a real page: the sheet says which
    /// it is and how to put it right, and with that done Try Again goes in.
    /// MUST FAIL with the cause not told.
    func testAPageLockedOrReadOnlySaysWhichAndHowToPutItRight() async throws {
        XCTAssertNotNil(try rules()["aPageLockedOrReadOnly"])
        let pagesAsked: [String: Any] = ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]]
        var casesRun: Int = 0
        for contractCase in try XCTUnwrap(rollOversRule()["cases"] as? [[String: Any]]) {
            guard contractCase["platform"] as? String == "mac" else {
                continue
            }
            casesRun += 1
            let how: String = try XCTUnwrap(contractCase["page"] as? String)
            let made: AssistFixture.Made = try aSection(surface: .menu)
            let page: URL = AssistFixture.pageURL(of: "Unit 1, Day 2", in: made.course)
            let before: [String: Data] = pages(of: made.course)
            switch how {
            case "locked":
                try lock(page)
            case "deniedByItsAccessList":
                lockedPages.append(page)
                try RollOverLastStepTests.setMyOwnAccess(to: page, "deny:write,delete")
            case "readOnlyPermissions":
                try FileManager.default.setAttributes([.posixPermissions: 0o444], ofItemAtPath: page.path)
            default:
                XCTFail("a case this test cannot make: \(how)")
            }
            let outcome: AssistToolOutcome = await AssistFixture.run("publish_pages", with: pagesAsked, on: made.runner)
            guard let cause = contractCase["cause"] as? String else {
                XCTAssertNil(outcome.saveStopped, "\(how): \(outcome.summary)")
                continue
            }
            let stopped: SaveThatStopped = try XCTUnwrap(outcome.saveStopped, "\(how): \(outcome.summary)")
            XCTAssertEqual(stopped.title, "The pages you ticked were not published.", how)
            XCTAssertEqual(stopped.howToPutItRight, try sentence(for: cause, page: "Unit 1, Day 2"), how)
            XCTAssertEqual(
                outcome.summary,
                "The pages you ticked were not published. Nothing was changed. "
                    + (try sentence(for: cause, of: "aPage", page: "Unit 1, Day 2", asAnAssistant: true)), how
            )
            XCTAssertEqual(pages(of: made.course), before, how)

            if cause == "locked" {
                try unlock(page)
            } else {
                try RollOverLastStepTests.setMyOwnAccess(to: page, "allow:read,write")
            }
            let again: AssistToolOutcome = await AssistFixture.run("publish_pages", with: pagesAsked, on: made.runner)
            XCTAssertNil(again.saveStopped, "\(how): \(again.summary)")
            XCTAssertNotEqual(pages(of: made.course), before, how)
        }
        XCTAssertEqual(casesRun, 3)
    }

    /// Every case of the contract, on a page really made locked, then
    /// read-only (rulings 221.6 and 221.7): the section's front page is named
    /// as the Finder shows it, a page the teacher named Front page as itself,
    /// and an assistant is told to ask again, never to choose Try Again.
    /// MUST FAIL with the front page told by its words, with one ending said
    /// in both places, or with the row kept for an assistant.
    func testAPageIsNamedAsTheFinderShowsItAndAnAssistantSaysWhatToDo() throws {
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .local)
        keep(made)
        let rule: [String: Any] = try XCTUnwrap(rules()["aPageLockedOrReadOnly"] as? [String: Any])
        let cases: [[String: String]] = try XCTUnwrap(rule["cases"] as? [[String: String]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        var frontPages: Int = 0
        for each in cases {
            let why: String = try XCTUnwrap(each["why"])
            let path: String = try XCTUnwrap(each["path"])
            let says: String = try XCTUnwrap(each["says"])
            if says == "theFrontPage" {
                frontPages += 1
            }
            let page: URL = made.root.appendingPathComponent(path)
            try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("Body.".utf8).write(to: page)
            for cause in ["locked", "readOnly"] {
                let problem: UndoWriteProblem
                if cause == "locked" {
                    problem = .locked
                    try lock(page)
                } else {
                    problem = .readOnly
                    lockedPages.append(page)
                    try RollOverLastStepTests.setMyOwnAccess(to: page, "deny:write,delete")
                }
                let stopped: SaveThatStopped = try XCTUnwrap(SaveThatStopped.from(
                    JournaledStepError.refused(.couldNotWrite(path: path, problem: problem), fileName: page.lastPathComponent),
                    change: .published(SaveThatStopped.WhatWasAsked(what: "Unit 3", isSeveral: false)),
                    course: "ICS3U", workingFolder: made.root
                ))
                let name: String = each["page"] ?? ""
                XCTAssertEqual(
                    stopped.howToPutItRight, try sentence(for: cause, of: says, page: name, asAnAssistant: false),
                    "\(why) \(cause)"
                )
                XCTAssertEqual(
                    stopped.asSentences,
                    "Unit 3 was not published. Nothing was changed. "
                        + (try sentence(for: cause, of: says, page: name, asAnAssistant: true)),
                    "\(why) \(cause)"
                )
                try RollOverLastStepTests.putRight(page)
            }
        }
        XCTAssertGreaterThan(frontPages, 0)
    }

    /// The section's own index.md, really locked, met by making room, which
    /// follows the class the front page shows to its new name: from the menu, from the assistant's window and from
    /// an outside assistant, the model and the teacher told alike; and once
    /// it is unlocked the same request goes in.
    func testALockedFrontPageIsNamedAsItsFile() async throws {
        let surfaces: [AssistToolRunner.Surface] = [.menu, .local, .mcp]
        let room: [String: Any] = ["unit": 1, "atDay": 2]
        for surface in surfaces {
            let made: AssistFixture.Made = try aSection(surface: surface)
            let frontPage: URL = SectionIndexPointer.indexURL(forSection: 1, in: made.course)
            try "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n![[Unit 1, Day 3]]\n"
                .write(to: frontPage, atomically: true, encoding: .utf8)
            let before: [String: Data] = pages(of: made.course)
            try lock(frontPage)
            let outcome: AssistToolOutcome = await AssistFixture.run("make_room_for_classes", with: room, on: made.runner)
            let stopped: SaveThatStopped = try XCTUnwrap(outcome.saveStopped, "\(surface): \(outcome.summary)")
            XCTAssertEqual(
                stopped.howToPutItRight, try sentence(for: "locked", of: "theFrontPage", page: "", asAnAssistant: false), "\(surface)"
            )
            let said: String = "Room was not made for classes. Nothing was changed. "
                + (try sentence(for: "locked", of: "theFrontPage", page: "", asAnAssistant: true))
            XCTAssertEqual(outcome.summary, said, "\(surface)")
            XCTAssertEqual(outcome.detail, said, "\(surface)")
            XCTAssertEqual(pages(of: made.course), before, "\(surface)")

            try unlock(frontPage)
            let again: AssistToolOutcome = await AssistFixture.run("make_room_for_classes", with: room, on: made.runner)
            XCTAssertNil(again.saveStopped, "\(surface): \(again.summary)")
            XCTAssertNotEqual(pages(of: made.course), before, "\(surface)")
        }
    }

    /// Hide, Make Room and Re-date, each stopped by a locked page, and each
    /// done by Try Again once it is unlocked.
    func testEachChangeStoppedByALockedPageSaysHowToUnlockIt() async throws {
        let changes: [(tool: String, arguments: [String: Any], page: String)] = [
            ("unpublish_pages", ["pages": ["Unit 1, Day 1", "Unit 1, Day 2"]], "Unit 1, Day 2"),
            ("make_room_for_classes", ["unit": 1, "atDay": 2], "Unit 1, Day 2"),
            ("re_date_classes", [:], "Unit 1, Day 1"),
        ]
        for change in changes {
            let made: AssistFixture.Made
            if change.tool == "re_date_classes" {
                made = try AssistFixture.makeSectionNeedingReDating(surface: .menu, for: self)
                keep(made)
            } else {
                made = try aSection(surface: .menu)
            }
            if change.tool == "unpublish_pages" {
                for number in 1...3 {
                    try AssistFixture.write(page: "Unit 1, Day \(number)", publish: "true", body: "Body.", in: made.course)
                }
            }
            let page: URL = AssistFixture.pageURL(of: change.page, in: made.course)
            let before: [String: Data] = pages(of: made.course)
            try lock(page)
            let outcome: AssistToolOutcome = await AssistFixture.run(change.tool, with: change.arguments, on: made.runner)
            let stopped: SaveThatStopped = try XCTUnwrap(outcome.saveStopped, "\(change.tool): \(outcome.summary)")
            XCTAssertEqual(stopped.howToPutItRight, try sentence(for: "locked", page: change.page), change.tool)
            XCTAssertEqual(pages(of: made.course), before, change.tool)

            try unlock(page)
            let again: AssistToolOutcome = await AssistFixture.run(change.tool, with: change.arguments, on: made.runner)
            XCTAssertNil(again.saveStopped, "\(change.tool): \(again.summary)")
            XCTAssertNotEqual(pages(of: made.course), before, change.tool)
        }
    }

    /// The links checklist and Get Ready for the Start of the Year, the same.
    func testTheTwoOtherSheetsSayHowToUnlockAPage() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let checklist: AssistFixture.Made = try AssistFixture.makeRunner()
        keep(checklist)
        _ = try LinksChecklistTests.layOut(testCase, made: checklist)
        let sheet: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: checklist.course, sectionNumber: 1, workspaceURL: checklist.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        sheet.ticked = ["Concepts/Glossary"]
        let glossary: URL = checklist.course.directoryURL.appendingPathComponent("Concepts/Glossary.md")
        try lock(glossary)
        await sheet.publish()
        guard case .saveStopped(let notPublished) = sheet.stage else {
            return XCTFail("not stopped: \(sheet.stage)")
        }
        XCTAssertEqual(notPublished.howToPutItRight, try sentence(for: "locked", page: "Glossary"))
        try unlock(glossary)
        await sheet.publish()
        guard case .done = sheet.stage else {
            return XCTFail("Try Again did not publish: \(sheet.stage)")
        }

        let year: [String: Any] = try XCTUnwrap((StartOfYearTests.rules("startOfYear")["cases"] as? [[String: Any]])?.first)
        let made: AssistFixture.Made = try AssistFixture.makeRunner(surface: .mcp)
        keep(made)
        let laidOut: [String: URL] = try StartOfYearTests.layOut(
            try XCTUnwrap(year["pages"] as? [[String: Any]]), in: made.course
        )
        let planned: String = try XCTUnwrap((year["expectDraft"] as? [String])?.first)
        let page: URL = try XCTUnwrap(laidOut[planned])
        let model: StartOfYearSheetModel = StartOfYearSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root
        )
        model.load()
        try lock(page)
        await model.goAhead()
        guard case .saveStopped(let notReady, _) = model.stage else {
            return XCTFail("not stopped: \(model.stage)")
        }
        XCTAssertEqual(
            notReady.howToPutItRight,
            try sentence(for: "locked", page: page.deletingPathExtension().lastPathComponent)
        )
        try unlock(page)
        await model.tryAgain()
        guard case .done = model.stage else {
            return XCTFail("Try Again did not make it ready: \(model.stage)")
        }
    }

    /// A page neither locked nor read-only, whatever the system refused,
    /// keeps the row.
    func testAnyOtherCauseKeepsTheRow() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let path: String = "courses/ICS3U/section1/All Classes/Unit 1, Day 2.md"
        let refusals: [UndoRefusal] = [
            .couldNotWrite(path: path, problem: .locked), .couldNotWrite(path: path, problem: .readOnly),
            .couldNotWrite(path: path), .fileIsInUse(path: path),
        ]
        for refusal in refusals {
            let stopped: SaveThatStopped = try XCTUnwrap(SaveThatStopped.from(
                JournaledStepError.refused(refusal, fileName: "a page"), change: .duplicated,
                course: "ICS3U", workingFolder: made.root
            ))
            XCTAssertNil(stopped.howToPutItRight, "\(refusal)")
            XCTAssertEqual(
                stopped.asSentences, "The page was not duplicated. Nothing was changed. Could not be saved: Unit 1, Day 2."
            )
            XCTAssertEqual(stopped.row, FactsQuestionRow(label: "Could not be saved", value: "Unit 1, Day 2"))
        }
    }

    /// The model reads the class form, the teacher the course's own word.
    func testAClubSaysItsOwnWord() {
        let error: JournaledStepError = JournaledStepError.refused(.fileIsInUse(path: "a.md"), fileName: "a.md")
        let titles: [(change: SaveThatStopped.Change, title: String)] = [
            (.madeRoom(section: 1), "Room was not made for meetings."),
            (.reDated(section: 1), "The meetings were not re-dated."),
            (.added(count: 1), "The meeting was not added."),
        ]
        for each in titles {
            XCTAssertEqual(SaveThatStopped.from(error, change: each.change, noun: .meeting, course: "ICS3U", workingFolder: URL(fileURLWithPath: "/"))?.title, each.title)
        }
    }

    /// Left part way, a page does hold the new content: never said here.
    func testAStepLeftPartWayIsNeverSaidAsNothingChanged() {
        let error: JournaledStepError = JournaledStepError.leftPartWay(
            .fileIsInUse(path: "a.md"), fileName: "a.md", keptOriginals: []
        )
        XCTAssertNil(SaveThatStopped.from(error, change: .added(count: 1), course: "ICS3U", workingFolder: URL(fileURLWithPath: "/")))
        XCTAssertNil(SaveThatStopped.from(JournaledStepError.couldNotFinish(seq: 1, fileName: "a.md"), change: .added(count: 1), course: "ICS3U", workingFolder: URL(fileURLWithPath: "/")))
    }

    // MARK: - One copy of the course for the whole chain of attempts

    /// Try Again uses the copy the stopped attempt saved; a change begun
    /// afresh saves its own, and so does Try Again when that copy has gone.
    func testTryAgainFromTheMenuSavesNoSecondCopy() async throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let verbs: SectionVerbs = SectionVerbs(folderPath: made.root.path, siteWork: StubSiteWork())
        var copies: [URL] = []
        verbs.toolRunner.backUpACourse = { (_: Course, folder: URL, _: BackupOccasion) in
            let copy: URL = folder.appendingPathComponent("copy \(copies.count + 1).zip")
            try Data("a copy".utf8).write(to: copy)
            copies.append(copy)
            return copy
        }
        func publish(isTryingAgain: Bool) async -> AssistToolOutcome {
            return await JournaledStep.$patience.withValue(brief) {
                return await verbs.perform(
                    SectionVerbs.publishPages(
                        course: "ICS3U", section: 1,
                        names: ["section1/All Classes/Unit 1, Day 1", "section1/All Classes/Unit 1, Day 2"], planning: false
                    ),
                    item: .publishPages, courseCode: "ICS3U", sectionNumber: 1, isTryingAgain: isTryingAgain
                )
            }
        }
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 1 }
        let first: AssistToolOutcome = await publish(isTryingAgain: false)
        XCTAssertNotNil(first.saveStopped, first.summary)
        XCTAssertEqual(copies.count, 1)
        _ = await publish(isTryingAgain: true)
        XCTAssertEqual(copies.count, 1, "Try Again saved another copy")
        _ = await publish(isTryingAgain: false)
        XCTAssertEqual(copies.count, 2, "a change begun afresh saves its own")
        try FileManager.default.removeItem(at: try XCTUnwrap(copies.last))
        UndoKillPoints.fileInUseAtSwap = nil
        let last: AssistToolOutcome = await publish(isTryingAgain: true)
        XCTAssertNil(last.saveStopped, last.summary)
        XCTAssertEqual(copies.count, 3, "the copy had gone")
    }

    /// Every page of a numbered course reads as unit 1 inside Plantoir: no
    /// title names a unit it does not have.
    func testEveryPageOfANumberedCourseIsNeverCalledAUnit() async throws {
        let made: AssistFixture.Made = try aSection(surface: .local)
        made.course.configuration.unitWord = "Meeting"
        made.course.configuration.classPageScheme = .numbered
        try made.course.configuration.write(
            to: made.course.directoryURL.appendingPathComponent("course_config.json")
        )
        for number in 1...3 {
            try AssistFixture.write(
                page: "Meeting \(number)", publish: "false", date: "2026-09-1\(number)", body: "Body.", in: made.course
            )
        }
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 1 }
        let outcome: AssistToolOutcome = await JournaledStep.$patience.withValue(brief) {
            return await AssistFixture.run(
                "publish_pages", with: ["pages": ["Meeting 1", "Meeting 2", "Meeting 3"]], on: made.runner
            )
        }
        XCTAssertEqual(outcome.saveStopped?.title, "The pages you named were not published.", outcome.summary)
    }

    // MARK: - The sheets

    /// A plan that differs only in its table is shown before it is carried out.
    func testAPlanWhoseTableChangedWasNotShown() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "Publish Pages", item: .publishPages
        )
        let read: AssistToolOutcome = AssistToolOutcome.planned(
            "", plan: "the plan", table: AssistPlanTable(summary: "one page", rows: [], notes: [])
        )
        let changed: AssistToolOutcome = AssistToolOutcome.planned(
            "", plan: "the plan", table: AssistPlanTable(summary: "two pages", rows: [], notes: [])
        )
        model.show(planned: read)
        XCTAssertTrue(model.hasShown(read))
        XCTAssertFalse(model.hasShown(changed))
    }

    /// The Section menu's sheet: the plan is kept to compare the next one
    /// with, and shown again behind the alert that offers Try Again.
    func testTheMenusSheetOffersTryAgain() throws {
        let made: AssistFixture.Made = try aSection(surface: .menu)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .publishPages, course: made.course, sectionNumber: 1, title: "Publish Pages", item: .publishPages
        )
        model.show(planned: AssistToolOutcome.planned("", plan: "the plan"))
        let plan: String = model.body
        model.stage = .working
        let stopped: SaveThatStopped = SaveThatStopped(
            title: "Unit 1 was not published.", row: FactsQuestionRow(label: "Could not be saved", value: "Unit 1, Day 2")
        )
        model.show(finished: AssistToolOutcome(
            summary: stopped.asSentences, detail: stopped.asSentences, shouldContinue: false, saveStopped: stopped
        ))
        XCTAssertEqual(model.saveStopped, stopped)
        XCTAssertEqual(model.body, plan)
        XCTAssertEqual(model.stage, .planned)
        XCTAssertEqual(model.stoppedChange?.title, "Unit 1 was not published.")
        XCTAssertEqual(model.stoppedChange?.tryAgainButton, "Try Again")
        XCTAssertEqual(model.stoppedChange?.leaveButton, "Cancel")

        // Another change still being made: the same two buttons (ruling 220.2).
        let waiting: SaveThatStopped = SaveThatStopped(
            title: "Unit 1 could not be published because another change to ICS3U is still being made.",
            row: nil, isForAnotherChange: true
        )
        model.show(finished: AssistToolOutcome(
            summary: waiting.asSentences, detail: waiting.asSentences, shouldContinue: false, saveStopped: waiting
        ))
        XCTAssertEqual(model.saveStopped, waiting)
        XCTAssertEqual(model.body, plan)
        XCTAssertEqual(model.stage, .planned)
        XCTAssertEqual(model.stoppedChange?.title, waiting.title)
        XCTAssertEqual(model.stoppedChange?.tryAgainButton, "Try Again")

        model.show(finished: AssistToolOutcome.refused("Another sentence."))
        XCTAssertNil(model.saveStopped)
        XCTAssertEqual(model.body, "Another sentence.")
        XCTAssertEqual(model.defaultButtonTitle, AssistWording.menuDoneButton)
    }

    /// The links checklist: the ticks stand, and Try Again publishes them.
    func testTheLinksChecklistTriesAgain() async throws {
        let testCase: [String: Any] = try LinksChecklistTests.publishCase("iv-e.")
        let made: AssistFixture.Made = try AssistFixture.makeRunner()
        keep(made)
        _ = try LinksChecklistTests.layOut(testCase, made: made)
        let model: LinksChecklistSheetModel = LinksChecklistSheetModel(
            course: made.course, sectionNumber: 1, workspaceURL: made.root,
            offer: try LinksChecklistTests.offer(from: try XCTUnwrap(testCase["offer"] as? [[String: Any]])),
            answered: nil, occasion: .fromTheBand
        )
        model.ticked = ["Concepts/Glossary"]
        let copyMaker: @MainActor (Course, URL, BackupOccasion) async throws -> URL = LinksChecklistPublisher.copyMaker
        defer { LinksChecklistPublisher.copyMaker = copyMaker }
        var copies: Int = 0
        LinksChecklistPublisher.copyMaker = { (_: Course, folder: URL, _: BackupOccasion) in
            copies += 1
            let copy: URL = folder.appendingPathComponent("copy \(copies).zip")
            try Data("a copy".utf8).write(to: copy)
            return copy
        }
        let before: [String: Data] = pages(of: made.course)
        UndoKillPoints.fileInUseAtSwap = { (swap: Int) -> Bool in return swap == 0 }
        await JournaledStep.$patience.withValue(brief) {
            await model.publish()
        }
        UndoKillPoints.fileInUseAtSwap = nil
        guard case .saveStopped(let stopped) = model.stage else {
            return XCTFail("not stopped: \(model.stage)")
        }
        XCTAssertEqual(stopped.title, "The pages you ticked were not published.")
        XCTAssertEqual(pages(of: made.course), before)
        await model.publish()
        guard case .done = model.stage else {
            return XCTFail("Try Again did not publish: \(model.stage)")
        }
        XCTAssertEqual(copies, 1, "Try Again saved another copy")
        XCTAssertNotEqual(pages(of: made.course), before)
    }
}

/// How often the door was asked, counted on the door's own thread.
nonisolated final class SaveTries: Sendable {

    // MARK: - Stored properties

    private let made: Mutex<Int> = Mutex(0)

    // MARK: - Computed properties

    var count: Int {
        return made.withLock { (held: inout Int) -> Int in
            return held
        }
    }

    // MARK: - Functions

    func countOne() -> Int {
        return made.withLock { (held: inout Int) -> Int in
            held += 1
            return held
        }
    }
}
