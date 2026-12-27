import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The re-date table, the last step of Roll Over… and the sheet when it
/// could not be done (#1118, #957, #958; ruling 200).
@MainActor
final class RollOverLastStepTests: XCTestCase {

    // MARK: - Stored properties

    private let rollovers: UndoRolloverStepTests = UndoRolloverStepTests()

    // MARK: - Set up and tear down

    override func setUp() async throws {
        try await super.setUp()
        try await rollovers.setUp()
    }

    override func tearDown() async throws {
        try await rollovers.tearDown()
        try await super.tearDown()
    }

    // MARK: - Functions

    private func block(_ name: String) throws -> [String: Any] {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let sheet: [String: Any] = try XCTUnwrap(section["rollOverSheet"] as? [String: Any])
        return try XCTUnwrap(sheet[name] as? [String: Any], name)
    }

    /// A sentence of the contract, its placeholders filled in.
    private func sentence(_ key: String, _ domain: RollOverCustomDomain.Question? = nil) throws -> String {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-wording.json")
        let whole: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        let wording: [String: Any] = try XCTUnwrap(whole["wording"] as? [String: Any])
        var said: String = try XCTUnwrap(wording[key] as? String, key)
        if let domain {
            said = said.replacingOccurrences(of: "{address}", with: domain.address)
            said = said.replacingOccurrences(of: "{service}", with: domain.service)
            said = said.replacingOccurrences(
                of: "{domain}", with: domain.choice == .change ? domain.newDomain : domain.domain
            )
        }
        return said
    }

    private func day(_ text: String) throws -> CalendarDay {
        return try XCTUnwrap(CalendarDay(text: text))
    }

    private func move(
        _ title: String, _ from: String?, _ to: String, _ reason: ReDatedPage.Reason, unpublishes: Bool = false
    ) throws -> ReDatedPage {
        var earlier: CalendarDay? = nil
        if let from {
            earlier = try day(from)
        }
        return ReDatedPage(
            title: title, fileURL: URL(fileURLWithPath: "/nowhere/\(title).md"), isSectionLocal: true,
            from: earlier, to: try day(to), reason: reason, unpublishes: unpublishes
        )
    }

    private func plan(_ moves: [ReDatedPage], spare: Int = 0, overflowing: Int = 0) throws -> SectionReDatePlan {
        return SectionReDatePlan(
            courseCode: "ICS3U", sectionNumber: 1, classCount: 4, firstDay: try day("2026-09-08"),
            lastDay: try day("2026-09-10"), spareDates: spare, overflowing: overflowing, moves: moves
        )
    }

    // MARK: - The table

    func testTheTableOpensByNewDateWithTheClassFirstOnItsDay() throws {
        let made: SectionReDatePlan = try plan([
            try move("Unit 1, Day 1", "2025-09-04", "2026-09-08", .aClass),
            try move("Unit 1, Day 2", "2025-09-05", "2026-09-09", .aClass),
            try move("Unit 1, Day 4", "2025-09-09", "2026-09-10", .aClass, unpublishes: true),
            try move("Key Links", "2025-09-04", "2026-09-08", .yearRound),
            try move("Course Outline", nil, "2026-09-08", .yearRound),
            try move("Variables", "2025-09-05", "2026-09-09", .broughtBy("Unit 1, Day 2")),
        ], overflowing: 1)
        let table: ReDateTable = try XCTUnwrap(made.tabulated(noun: .class))
        var drawn: [[String]] = []
        for row in table.rows {
            drawn.append([row.title, row.dateNow, row.newDate, row.why])
        }
        XCTAssertEqual(drawn, [
            ["Unit 1, Day 1", "2025-09-04", "2026-09-08", ""],
            ["Key Links", "2025-09-04", "2026-09-08", "the first day of class"],
            ["Course Outline", "no date", "2026-09-08", "Key Links points at it"],
            ["Unit 1, Day 2", "2025-09-05", "2026-09-09", ""],
            ["Variables", "2025-09-05", "2026-09-09", "with “Unit 1, Day 2”"],
            ["Unit 1, Day 4", "2025-09-09", "2026-09-10", "is hidden from students because it has no class date"],
        ])
        XCTAssertEqual(table.sentences.count, 3)
        XCTAssertEqual(table.sentences.last, "6 pages would move.")
        XCTAssertFalse(table.sentences.joined().contains("re-dating onto"), "the title says it")
        XCTAssertTrue(made.describe().hasSuffix(table.note))

        let club: ReDateTable = try XCTUnwrap(made.tabulated(noun: .meeting))
        XCTAssertEqual(club.rows[1].why, "the first meeting day")
        XCTAssertEqual(club.rows[5].why, "is hidden from students because it has no meeting date")
        XCTAssertNil(try plan([]).tabulated(noun: .class))
    }

    /// Re-date Classes… is given its rows from the menu; an assistant is not.
    func testOnlyTheMenuIsGivenTheTable() async throws {
        for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: surface)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            let planned: AssistToolOutcome = await AssistFixture.run("plan_re_date_classes", with: [:], on: made.runner)
            XCTAssertTrue(planned.isPlan, planned.summary)
            XCTAssertEqual(planned.reDateTable != nil, surface == .menu, "\(surface)")
            XCTAssertTrue(planned.otherChanges.isEmpty, "\(surface)")
        }
    }

    // MARK: - The other changes

    func testARowForEachOtherChangeIsTheContracts() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try block("lastStep")["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            var facts: RollOverLastStep.Facts = RollOverLastStep.Facts()
            facts.website = try XCTUnwrap(RollOverFromTheMenu.Website(rawValue: contractCase["website"] as? String ?? ""), why)
            facts.startsANewWebsite = try XCTUnwrap(contractCase["startsANewWebsite"] as? Bool, why)
            facts.aDeployIsScheduled = try XCTUnwrap(contractCase["aDeployIsScheduled"] as? Bool, why)
            facts.hasARecordOfPublishedPages = try XCTUnwrap(contractCase["hasARecordOfPublishedPages"] as? Bool, why)
            for named in try XCTUnwrap(contractCase["domains"] as? [[String: String]], why) {
                facts.domains.append(RollOverCustomDomain.Question(
                    destination: try XCTUnwrap(named["destination"]), domain: try XCTUnwrap(named["domain"]),
                    choice: try XCTUnwrap(RollOverCustomDomain.Choice(rawValue: named["choice"] ?? "")),
                    typed: named["typed"] ?? ""
                ))
            }
            var expected: [FactsQuestionRow] = []
            var domainsLeft: [RollOverCustomDomain.Question] = facts.domains
            for row in try XCTUnwrap(contractCase["rows"] as? [[String]], why) {
                var domain: RollOverCustomDomain.Question? = nil
                if row[0].hasPrefix("rollOverDomainLabel") {
                    domain = domainsLeft.removeFirst()
                }
                expected.append(FactsQuestionRow(label: try sentence(row[0], domain), value: try sentence(row[1], domain)))
            }
            let noun: ClassNoun = contractCase["club"] as? Bool == true ? .meeting : .class
            let rows: [FactsQuestionRow] = RollOverLastStep.rows(facts, noun: noun)
            XCTAssertEqual(rows, expected, why)
            var identities: Set<String> = []
            for row in rows {
                identities.insert(row.id)
            }
            XCTAssertEqual(identities.count, rows.count, "\(why): two rows would be drawn as one")
        }
    }

    /// Read from the disk, both where dates move and where none does.
    func testThePlanFromTheMenuHoldsEveryChange() async throws {
        for datesAlreadyRight in [false, true] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            if datesAlreadyRight {
                _ = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            }
            _ = try rollovers.scheduleADeploy(in: made, at: Date().addingTimeInterval(7 * 86_400))
            let planned: AssistToolOutcome = await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: true)
            )
            XCTAssertTrue(planned.isPlan, planned.summary)
            XCTAssertEqual(planned.reDateTable == nil, datesAlreadyRight)
            XCTAssertEqual(planned.otherChanges, [
                FactsQuestionRow(label: "Website", value: "A new address. The old website stays as it is"),
                FactsQuestionRow(label: "Scheduled deploy", value: "Turned off"),
                FactsQuestionRow(label: "Published pages", value: "The old record is set aside"),
            ])
        }
    }

    /// A deploy set for later, then the course moved to another web host:
    /// the rollover turns it off, so it has a row.
    func testADeploySetBeforeTheCourseMovedHostsIsARow() async throws {
        rollovers.freshList()
        let made: AssistFixture.Made = try rollovers.section(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = try rollovers.scheduleADeploy(in: made, at: Date().addingTimeInterval(7 * 86_400))
        _ = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
        try made.course.configuration.reloadFromDisk(url: made.course.configFileURL)
        let planned: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: true)
        )
        let scheduled: FactsQuestionRow = FactsQuestionRow(label: "Scheduled deploy", value: "Turned off")
        XCTAssertTrue(planned.otherChanges.contains(scheduled), "\(planned.otherChanges)")
        let done: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertTrue(done.summary.contains(AssistWording.rolloverTurnedOffTheScheduledPublish), done.summary)
    }

    /// With no website's record to leave, nothing turns the deploy off, so
    /// it has no row.
    func testADeploySetForASectionNeverOnAWebsiteHasNoRow() async throws {
        rollovers.freshList()
        let made: AssistFixture.Made = try rollovers.section(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try FileManager.default.removeItem(at: made.root.appendingPathComponent(UndoRolloverStepTests.markerPath))
        let label: String = try rollovers.scheduleADeploy(in: made, at: Date().addingTimeInterval(7 * 86_400))
        let planned: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: true)
        )
        XCTAssertEqual(planned.otherChanges.first?.value, AssistWording.menuRollOverNoWebsiteYetValue)
        XCTAssertFalse(planned.otherChanges.contains(FactsQuestionRow(label: "Scheduled deploy", value: "Turned off")))
        let done: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertFalse(done.summary.contains(AssistWording.rolloverTurnedOffTheScheduledPublish), done.summary)
        XCTAssertTrue(FileManager.default.fileExists(atPath: ScheduledDeploy.plistURL(label: label).path))
    }

    // MARK: - Back

    func testBackFromTheLastStepKeepsEveryChoiceAndLetsThePlanGo() async throws {
        let model: SectionVerbSheetModel = try await modelAtTheLastStep(pages: 3, otherChanges: 2)
        model.rollOver.website = .asked
        model.rollOver.answer = .startANewWebsite
        model.rollOver.domains = [
            RollOverCustomDomain.Question(destination: "netlify", domain: "ics3u.example.ca", choice: .keep, isAnswered: true)
        ]
        model.rollOver.domainShowing = "netlify"
        model.pendingCall = SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        XCTAssertTrue(model.canGoBack)
        model.goBack()
        XCTAssertEqual(model.stage, .choosing)
        XCTAssertNil(model.pendingCall)
        XCTAssertFalse(model.showsItsChangesAsRows)
        XCTAssertEqual(model.rollOver.domainShowing, "netlify", "the step shown before the last")
        XCTAssertEqual(model.rollOver.domains.first?.choice, .keep)
        XCTAssertEqual(model.rollOver.answer, .startANewWebsite)
        XCTAssertTrue(model.canGoBack)
        model.goBack()
        XCTAssertNil(model.rollOver.domainShowing)
        XCTAssertFalse(model.canGoBack, "nothing comes before the first step")
    }

    // MARK: - It could not be done

    /// Every file that can hold a rollover up, locked in turn.
    func testAHeldFileStopsTheRolloverAndTheSheetSaysWhich() async throws {
        let rule: [String: Any] = try block("whenItCannotFinish")
        let sentences: [String: [String]] = try XCTUnwrap(rule["sentences"] as? [String: [String]])
        XCTAssertEqual(sentences.count, RollOverLastStep.Record.allCases.count)
        for record in RollOverLastStep.Record.allCases {
            let keys: [String] = try XCTUnwrap(sentences[record.rawValue], record.rawValue)
            let stop: RollOverLastStep.Stop = RollOverLastStep.Stop(
                record: record, page: record == .aPage ? "Unit 1, Day 3" : ""
            )
            let said: String = try sentence(keys[0]).replacingOccurrences(of: "{page}", with: "Unit 1, Day 3")
            XCTAssertEqual(stop.sentence(for: record, noun: .class), said)
            if record == .classesKeptPublished {
                XCTAssertEqual(stop.sentence(for: record, noun: .meeting), try sentence(keys[0] + "ForAMeeting"))
            } else {
                XCTAssertEqual(stop.sentence(for: record, noun: .meeting), said)
            }
            XCTAssertEqual(stop.likelyCause(for: record), try sentence(keys[1]))
        }
        for contractCase in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            let held: String = try XCTUnwrap(contractCase["held"] as? String)
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            let kept: URL = ClassesDatedLater.KeptRecord.fileURL(courseDirectory: made.course.directoryURL, section: 1)
            try "{}\n".write(to: kept, atomically: true, encoding: .utf8)
            let fragment: URL = made.root.appendingPathComponent(UndoRolloverStepTests.fragmentPath)
            let places: [String: URL] = [
                "theWebsiteRecord": made.root.appendingPathComponent(UndoRolloverStepTests.markerPath),
                "aFileOfPublishedPages": fragment,
                "theFolderOfPublishedPages": fragment.deletingLastPathComponent(),
                "theAnswers": LinksChecklistAnswered.fileURL(courseDirectory: made.course.directoryURL, section: 1),
                "theClassesKept": kept,
                "aClassPage": made.root.appendingPathComponent(UndoRolloverStepTests.pagePath),
            ]
            let place: URL = try XCTUnwrap(places[held], held)
            defer {
                try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: place.path)
                try? FileManager.default.removeItem(at: made.root)
            }
            try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: place.path)
            let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
            let call: AssistToolCall = SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
            let stopped: AssistToolOutcome = await made.runner.run(call: call)
            print("RollOverLastStepTests: held \(held): \(stopped.summary)")
            let record: String = try XCTUnwrap(contractCase["record"] as? String, held)
            XCTAssertEqual(stopped.rollOverStoppedAt?.record?.rawValue, record, "\(held): \(stopped.summary)")
            XCTAssertEqual(stopped.rollOverStoppedAt?.page, held == "aClassPage" ? "Unit 1, Day 1" : "", held)
            // An assistant names the teacher's own page (ruling 222.15).
            let opening: String = held == "aClassPage"
                ? "ICS3U Section 1 was not rolled over, and your pages are as they were." : "Nothing was changed"
            XCTAssertTrue(stopped.summary.hasPrefix(opening), "\(held): \(stopped.summary)")
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, held)
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.markerPath, in: made), UndoRolloverStepTests.lastYear, held)
            XCTAssertEqual(rollovers.fragmentsSetAside(in: made), 0, held)
            XCTAssertTrue(FileManager.default.fileExists(atPath: kept.path), held)

            // Let go, the same call goes through: what Try Again relies on.
            try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: place.path)
            let second: AssistToolOutcome = await made.runner.run(call: call)
            XCTAssertNil(second.rollOverStoppedAt, held)
            XCTAssertNotEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, "\(held): \(second.summary)")
        }
    }

    /// Every Mac case of `aPageLockedOrReadOnly` (ruling 216), on a real
    /// page: the sheet says which it is and how to put it right, never that
    /// another program may be using it, and with that done the same call
    /// goes through. MUST FAIL with the cause not told.
    func testAPageLockedOrReadOnlySaysWhichAndHowToPutItRight() async throws {
        let rule: [String: Any] = try XCTUnwrap(try block("whenItCannotFinish")["aPageLockedOrReadOnly"] as? [String: Any])
        let sentences: [String: [String: String]] = try XCTUnwrap(rule["sentences"] as? [String: [String: String]])
        var casesRun: Int = 0
        for contractCase in try XCTUnwrap(rule["cases"] as? [[String: Any]]) {
            guard contractCase["platform"] as? String == "mac" else {
                continue
            }
            casesRun += 1
            let how: String = try XCTUnwrap(contractCase["page"] as? String)
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            let place: URL = made.root.appendingPathComponent(UndoRolloverStepTests.pagePath)
            defer {
                try? RollOverLastStepTests.putRight(place)
                try? FileManager.default.removeItem(at: made.root)
            }
            let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
            switch how {
            case "locked":
                try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: place.path)
            case "deniedByItsAccessList":
                try RollOverLastStepTests.setMyOwnAccess(to: place, "deny:write,delete")
            case "readOnlyPermissions":
                try FileManager.default.setAttributes([.posixPermissions: 0o444], ofItemAtPath: place.path)
            default:
                XCTFail("a case this test cannot make: \(how)")
            }
            let call: AssistToolCall = SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
            let said: AssistToolOutcome = await made.runner.run(call: call)
            guard let cause = contractCase["cause"] as? String else {
                XCTAssertNil(said.rollOverStoppedAt, "\(how): \(said.summary)")
                XCTAssertNotEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, "\(how): \(said.summary)")
                continue
            }
            let stop: RollOverLastStep.Stop = try XCTUnwrap(said.rollOverStoppedAt, "\(how): \(said.summary)")
            XCTAssertEqual(stop.record, .aPage, how)
            XCTAssertEqual(stop.problem?.rawValue, cause, how)
            let key: String = try XCTUnwrap(sentences[cause]?["mac"], cause)
            let expected: String = try sentence(key).replacingOccurrences(of: "{page}", with: "Unit 1, Day 1")
            XCTAssertEqual(stop.paragraphs(noun: .class), [expected], how)
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, how)

            if cause == "locked" {
                // Nothing of Plantoir's is left in the teacher's folder,
                // however often it is tried.
                XCTAssertEqual(try leftBeside(place), [], "after the first stop")
                let again: AssistToolOutcome = await made.runner.run(call: call)
                XCTAssertEqual(again.rollOverStoppedAt, stop)
                XCTAssertEqual(try leftBeside(place), [], "after Try Again")
                try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: place.path)
            } else {
                // What the sentence says: the teacher's own name set to Read & Write.
                try RollOverLastStepTests.setMyOwnAccess(to: place, "allow:read,write")
            }
            let second: AssistToolOutcome = await made.runner.run(call: call)
            XCTAssertNil(second.rollOverStoppedAt, "\(how): \(second.summary)")
            XCTAssertNotEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, "\(how): \(second.summary)")
        }
        XCTAssertEqual(casesRun, 3)
    }

    /// The words about another program stay when the page itself is neither
    /// locked nor read-only, whatever the system refused. MUST FAIL with the
    /// refusal alone deciding.
    func testAPageThatIsNeitherKeepsTheWordsAboutAnotherProgram() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("neither-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let page: URL = folder.appendingPathComponent("Unit 1, Day 3.md")
        try "Body.\n".write(to: page, atomically: true, encoding: .utf8)
        defer {
            try? RollOverLastStepTests.putRight(page)
            try? FileManager.default.removeItem(at: folder)
        }
        for problem in [UndoWriteProblem.locked, .readOnly, .notTold] {
            let error: JournaledStepError = .refused(.couldNotWrite(path: "a.md", problem: problem), fileName: "a page")
            XCTAssertNil(RollOverLastStep.problem(of: page, error: error), "\(problem)")
        }
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: page.path)
        let inUse: JournaledStepError = .refused(.fileIsInUse(path: "a.md"), fileName: "a page")
        XCTAssertNil(RollOverLastStep.problem(of: page, error: inUse))
        let stop: RollOverLastStep.Stop = RollOverLastStep.Stop(record: .aPage, page: "Unit 1, Day 3")
        XCTAssertEqual(stop.paragraphs(noun: .class), [
            try sentence("rollOverStoppedAtAPage").replacingOccurrences(of: "{page}", with: "Unit 1, Day 3")
                + " " + (try sentence("rollOverMayBeUsingIt")),
            try sentence("rollOverWaitAndTryAgain"),
        ])
    }

    /// What a stopped step left in the page's folder.
    private func leftBeside(_ page: URL) throws -> [String] {
        var left: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: page.deletingLastPathComponent().path) {
            if name.contains(".plantoir-undo-") {
                left.append(name)
            }
        }
        return left
    }

    /// The access list of `file`, made one line for this account's own name.
    static func setMyOwnAccess(to file: URL, _ access: String) throws {
        let words: String = "!#acl 1\nuser::\(NSUserName()):\(getuid()):\(access)\n"
        let list: acl_t = try XCTUnwrap(acl_from_text(words), "the access list could not be made")
        defer {
            acl_free(UnsafeMutableRawPointer(list))
        }
        XCTAssertEqual(acl_set_file(file.path, ACL_TYPE_EXTENDED, list), 0, "errno \(errno)")
    }

    /// Unlocked, with no access list and the plain permissions.
    static func putRight(_ file: URL) throws {
        try FileManager.default.setAttributes([.immutable: false], ofItemAtPath: file.path)
        if let empty = acl_init(1) {
            acl_set_file(file.path, ACL_TYPE_EXTENDED, empty)
            acl_free(UnsafeMutableRawPointer(empty))
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: file.path)
    }

    /// Another section's record, and a step left part way, are not this sheet.
    /// A page is named only when the rollover would give it a new date, and
    /// never for a full disk, which names nothing (ruling 222.1).
    func testNothingElseIsTakenForAHeldRecord() throws {
        let concept: String = "courses/ICS3U/Concepts/Variables.md"
        let pages: [ReDatedPage] = [ReDatedPage(
            title: "Variables", fileURL: URL(fileURLWithPath: "/nowhere/" + concept), isSectionLocal: false,
            from: nil, to: try day("2026-09-08"), reason: .broughtBy("Unit 1, Day 1"), unpublishes: false
        )]
        let rows: [(refusal: UndoRefusal, stop: RollOverLastStep.Stop?)] = [
            (.fileIsInUse(path: concept), RollOverLastStep.Stop(record: .aPage, page: "Variables")),
            (.couldNotWrite(path: concept), RollOverLastStep.Stop(record: .aPage, page: "Variables")),
            (.couldNotWrite(path: concept, diskIsFull: true), RollOverLastStep.Stop.aFullDisk),
            (.fileIsInUse(path: "courses/ICS3U/Concepts/Loops.md"), nil),
        ]
        for row in rows {
            let error: JournaledStepError = .refused(row.refusal, fileName: "a page")
            XCTAssertEqual(RollOverLastStep.whatStopped(error, section: 1, pages: pages), row.stop, "\(row.refusal)")
        }
        XCTAssertNil(RollOverLastStep.record(atPath: "courses/ICS3U/.publish_state/section10.published-pages/a.json", section: 1))
        XCTAssertNil(RollOverLastStep.record(atPath: "courses/ICS3U/course_config.json", section: 1))
        let partWay: JournaledStepError = .leftPartWay(
            .fileIsInUse(path: "courses/ICS3U/.publish_state/section1.published-pages/a.json"),
            fileName: "a.json", keptOriginals: []
        )
        XCTAssertNil(RollOverLastStep.whatStopped(partWay, section: 1, pages: pages))
    }

    /// The lines about a rollover's website say "old", from the menu and
    /// from an assistant (ruling 209.24F).
    func testTheActivityRecordSaysOldAndNeverLastYears() async throws {
        let words: [String: Any] = try block("activityRecord")
        let kept: String = try XCTUnwrap(words["keptTheWebsite"] as? String)
        let started: String = try XCTUnwrap(words["startedANewWebsite"] as? String)
        XCTAssertEqual(RollOverLastStep.TrailWords.keptTheWebsite, kept)
        XCTAssertEqual(
            RollOverLastStep.TrailWords.startedANewWebsite(keptAt: ["a", "b"]),
            started.replacingOccurrences(of: "{places}", with: "a, b")
        )
        XCTAssertEqual(RollOverLastStep.TrailWords.puttingTheRecordBack, words["puttingTheRecordBack"] as? String)
        // A record that could not be put back: kept here, never said (ruling 211.26I).
        let moved: [String: Any] = try XCTUnwrap(words["aRecordStillMoved"] as? [String: Any])
        typealias Stopped = AssistToolRunner.RolloverStoppedAfterARecordMoved
        XCTAssertEqual(Stopped.activityRecordLine(moved: "{moved}"), moved["line"] as? String)
        XCTAssertEqual(Stopped.recordStillMoved(legacy: "{legacy}", place: "{place}"), moved["record"] as? String)
        XCTAssertEqual(Stopped.leftoverStillMoved(legacy: "{legacy}", place: "{place}"), moved["leftover"] as? String)
        XCTAssertEqual(Stopped.unreadableStillMoved(current: "{current}", aside: "{aside}"), moved["unreadable"] as? String)
        let previousTrail: ProblemReportStore = ActivityTrail.store
        defer {
            ActivityTrail.store = previousTrail
        }
        for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: surface)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            ActivityTrail.store = ProblemReportStore(folderURL: made.root.appendingPathComponent("trail"))
            for website in ["same", "new"] {
                _ = await made.runner.run(
                    call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: website, planning: false)
                )
            }
            let lines: String = ActivityTrail.store.activityText(includingPrompts: true)
            XCTAssertTrue(lines.contains(kept), "\(surface): \(lines)")
            XCTAssertTrue(lines.contains(started.replacingOccurrences(of: "{places}", with: "")), "\(surface): \(lines)")
            XCTAssertFalse(lines.contains("last year"), "\(surface): \(lines)")
        }
    }

    func testTryAgainCarriesOutOnlyThePlanTheTeacherRead() async throws {
        rollovers.freshList()
        let made: AssistFixture.Made = try rollovers.section(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: made.course, sectionNumber: 1, title: "", item: .rollOverToANewYear
        )
        let planCall: AssistToolCall = SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: true)
        model.show(planned: await made.runner.run(call: planCall))
        model.show(finished: AssistToolOutcome(
            summary: "Nothing was changed.", detail: "", shouldContinue: false, rollOverStoppedAt: RollOverLastStep.Stop(record: .publishedPages)
        ))
        XCTAssertEqual(model.stage, .planned)
        XCTAssertEqual(model.stoppedChange?.tryAgainButton, "Try Again")
        XCTAssertEqual(model.stoppedChange?.leaveButton, "Done")
        let unchanged: AssistToolOutcome = await made.runner.run(call: planCall)
        XCTAssertTrue(model.hasShown(unchanged), "nothing changed meanwhile")

        // A page written since: the plan differs, so it is shown again.
        let page: URL = made.root.appendingPathComponent(UndoRolloverStepTests.pagePath)
        let text: String = try String(contentsOf: page, encoding: .utf8)
        try text.replacingOccurrences(of: "date: 2020-01-15", with: "created: 2020-01-16T09:00:00-04:00").write(
            to: page, atomically: true, encoding: .utf8
        )
        let changed: AssistToolOutcome = await made.runner.run(call: planCall)
        XCTAssertFalse(model.hasShown(changed))

        model.show(finished: AssistToolOutcome.refused("Something else."))
        XCTAssertNil(model.rollOverStoppedAt)
        XCTAssertEqual(model.body, "Something else.")
        XCTAssertEqual(model.defaultButtonTitle, AssistWording.menuDoneButton)
    }

    // MARK: - Heights

    private func modelAtTheLastStep(
        pages: Int, otherChanges: Int, kind: SectionVerbSheetModel.Kind = .rollOver
    ) async throws -> SectionVerbSheetModel {
        let made: AssistFixture.Made = try rollovers.section(surface: .menu)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: made.root)
        }
        var moves: [ReDatedPage] = []
        for number in 0..<pages {
            moves.append(try move("Unit 1, Day \(number + 1)", "2025-09-04", "2026-09-08", .aClass))
        }
        var rows: [FactsQuestionRow] = [
            FactsQuestionRow(label: "Website", value: AssistWording.menuRollOverNewAddressValue),
            FactsQuestionRow(label: "Custom domain on Cloudflare", value: AssistWording.menuRollOverDomainKeptValue(
                domain: "computerscience.yourschool.ca", service: "Cloudflare"
            )),
            FactsQuestionRow(label: "Custom domain on Netlify", value: AssistWording.menuRollOverDomainKeptValue(
                domain: "computerscience.yourschool.ca", service: "Netlify"
            )),
            FactsQuestionRow(label: "Scheduled deploy", value: AssistWording.menuRollOverTurnedOff),
            FactsQuestionRow(label: "Published pages", value: AssistWording.menuRollOverRecordSetAside),
        ]
        rows.removeLast(rows.count - otherChanges)
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: kind, course: made.course, sectionNumber: 1,
            title: AssistWording.menuRollOverTitle(course: "ICS3U", section: "1"), item: .rollOverToANewYear
        )
        model.show(planned: AssistToolOutcome.planned(
            "", plan: "", reDateTable: try plan(moves, spare: 0, overflowing: 3).tabulated(noun: .class), otherChanges: rows
        ))
        return model
    }

    /// The tallest of each fits a 13-inch screen, and its table is not
    /// squeezed to do it.
    func testTheTallestSheetsStayOnTheScreen() async throws {
        let reDate: SectionVerbSheetModel = try await modelAtTheLastStep(pages: 30, otherChanges: 0, kind: .reDateClasses)
        let rollOver: SectionVerbSheetModel = try await modelAtTheLastStep(pages: 30, otherChanges: 5)
        for model in [reDate, rollOver] {
            let sheet: SectionVerbSheet = SectionVerbSheet(model: model, pressDefault: {}, cancel: {})
            let height: CGFloat = PageTablesSheetTests.fittingSize(of: sheet).height
            let table: CGFloat = sheet.reDateTableHeight(try XCTUnwrap(model.reDateTable))
            print("RollOverLastStepTests: \(model.kind) \(height) pt, table \(table), against \(CopyPageChecklist.tallestSheet)")
            XCTAssertLessThanOrEqual(height, CopyPageChecklist.tallestSheet, "\(model.kind)")
            XCTAssertGreaterThanOrEqual(height, table + 150, "\(model.kind): the words around the table collapsed")
        }
    }
}
