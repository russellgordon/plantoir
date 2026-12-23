import XCTest
@testable import QuartzTeachers

/// Classes ▸ Roll Over to a New Year… (#897 piece B): the rollover the
/// built-in assistant's window asks about in words, run from the Section
/// menu through the same tool call, its website question asked in the sheet.
///
/// What is pinned here, beside the window's own rollover tests
/// (`RolloverWebsiteTests`, which stay on `.local` and unchanged):
/// - the website rule, from the contract (`subjectMenus.rollOverSheet`);
/// - the sheet cannot be sent with the question unanswered, and sends only
///   "new" or "same";
/// - from the menu the whole rollover is ONE undo entry, in both branches,
///   with a copy of the course saved first in both (the plan review's
///   amendments 10 and 11), while the window keeps its two entries;
/// - every marker goes with "new" and stays with "same";
/// - the menu's sentences where the window's speak as a conversation or call
///   a folder a website (amendments 12 and 13).
@MainActor
final class RollOverFromTheMenuTests: XCTestCase {

    // MARK: - Set up and tear down

    override func tearDown() async throws {
        SectionMenuActivity.reset()
        try await super.tearDown()
    }

    // MARK: - The contract

    /// Every case of `subjectMenus.rollOverSheet`: which website line the
    /// sheet draws, and what the call carries.
    func testTheWebsiteRuleIsTheContracts() throws {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let sheet: [String: Any] = try XCTUnwrap(section["rollOverSheet"] as? [String: Any])
        let websites: [String: Any] = try XCTUnwrap(sheet["websites"] as? [String: Any])
        var appWebsites: Set<String> = []
        for website in RollOverFromTheMenu.Website.allCases {
            appWebsites.insert(website.rawValue)
        }
        XCTAssertEqual(Set(websites.keys), appWebsites)
        let cases: [[String: Any]] = try XCTUnwrap(sheet["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        var seen: Set<String> = []
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            let facts: [String: Bool] = try XCTUnwrap(contractCase["facts"] as? [String: Bool], why)
            let website: RollOverFromTheMenu.Website = RollOverFromTheMenu.website(
                sectionIsPinned: try XCTUnwrap(facts["sectionIsPinned"], why),
                hasAHostedDestination: try XCTUnwrap(facts["hasAHostedDestination"], why),
                aNewWebsiteWouldReuseItsAddress: try XCTUnwrap(facts["aNewWebsiteWouldReuseItsAddress"], why)
            )
            seen.insert(website.rawValue)
            XCTAssertEqual(website.rawValue, contractCase["website"] as? String, why)
            var answer: RollOverFromTheMenu.Answer? = nil
            if let spelled = contractCase["answer"] as? String {
                answer = try XCTUnwrap(RollOverFromTheMenu.Answer(rawValue: spelled), why)
            }
            let sent: String? = RollOverFromTheMenu.websiteSent(website, answer: answer)
            XCTAssertEqual(sent, contractCase["websiteSent"] as? String, why)
        }
        XCTAssertEqual(seen, appWebsites, "every website the sheet can draw has a case")
    }

    /// Every case of `subjectMenus.rollOverSheet.cloudflareAddressReuse`:
    /// whether a new Cloudflare website this year would get a name a record
    /// already holds (the implementation review's W1).
    func testTheCloudflareNameRuleIsTheContracts() throws {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let sheet: [String: Any] = try XCTUnwrap(section["rollOverSheet"] as? [String: Any])
        let reuse: [String: Any] = try XCTUnwrap(sheet["cloudflareAddressReuse"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(reuse["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            let answer: Bool = RollOverFromTheMenu.aNewWebsiteWouldReuseItsAddress(
                keptNames: try XCTUnwrap(contractCase["keptNames"] as? [String], why),
                courseCode: try XCTUnwrap(contractCase["courseCode"] as? String, why),
                section: try XCTUnwrap(contractCase["section"] as? Int, why),
                year: try XCTUnwrap(contractCase["year"] as? Int, why)
            )
            XCTAssertEqual(answer, try XCTUnwrap(contractCase["wouldReuse"] as? Bool, why), why)
        }
    }

    /// The item is live exactly where Re-date Classes… is, in every case of
    /// the menu's contract.
    func testTheItemIsLiveWhereReDateIs() throws {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let cases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        var checked: Int = 0
        for contractCase in cases {
            let enabled: [String] = try XCTUnwrap(contractCase["enabled"] as? [String])
            XCTAssertEqual(
                enabled.contains("rollOverToANewYear"), enabled.contains("reDateClasses"),
                contractCase["why"] as? String ?? ""
            )
            checked += 1
        }
        XCTAssertGreaterThanOrEqual(checked, 20)
        XCTAssertEqual(SectionVerbs.menuPath(of: .rollOverToANewYear, noun: .class), "Classes ▸ Roll Over to a New Year…")
    }

    // MARK: - The sheet

    /// Asked and unanswered: Continue cannot be pressed. Answered: the call
    /// carries exactly the answer, as a rollover.
    func testTheSheetSendsNothingUntilTheQuestionIsAnswered() throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: true, surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let model: SectionVerbSheetModel = SectionVerbSheetModel(
            kind: .rollOver, course: made.course, sectionNumber: 1, title: "", item: .rollOverToANewYear
        )
        model.rollOver = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        )
        XCTAssertEqual(model.rollOver.website, .asked)
        XCTAssertNil(model.rollOver.answer, "the question guesses neither answer")
        XCTAssertFalse(model.defaultButtonIsEnabled)
        for answer in RollOverFromTheMenu.Answer.allCases {
            model.rollOver.answer = answer
            XCTAssertTrue(model.defaultButtonIsEnabled)
            let website: String = try XCTUnwrap(model.rollOver.websiteSent)
            XCTAssertEqual(website, answer.rawValue)
            let call: AssistToolCall = SectionVerbs.rollOver(course: "ICS3U", section: 1, website: website, planning: false)
            let arguments: [String: Any] = try XCTUnwrap(
                try JSONSerialization.jsonObject(with: Data(call.function.arguments.utf8)) as? [String: Any]
            )
            XCTAssertEqual(call.function.name, "re_date_classes")
            XCTAssertEqual(arguments["rollover"] as? String, "yes")
            XCTAssertEqual(arguments["website"] as? String, answer.rawValue)
        }
    }

    /// No marker on a web host: no question, and "new". Only a folder: no
    /// question, and "same" (amendment 12: never "had not been deployed").
    func testNoWebsiteMeansNoQuestion() throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: false, surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let today: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(forSection: 1, in: made.course, today: today)
        XCTAssertEqual(choice.website, .notDeployedYet)
        XCTAssertEqual(choice.websiteSent, "new")

        let folderCourse: Course = try RollOverFromTheMenuTests.deployingToAFolder(made.course)
        choice = RollOverFromTheMenu.choice(forSection: 1, in: folderCourse, today: today)
        XCTAssertEqual(choice.website, .deploysToAFolder)
        XCTAssertEqual(choice.websiteSent, "same")

        // The legacy marker of a host the course no longer deploys to counts
        // as no marker (#960); on a course that deploys to Netlify it pins.
        try RollOverFromTheMenuTests.writeLegacyMarker(in: folderCourse)
        XCTAssertFalse(DeployCommand.sectionIsPinned(forSection: 1, in: folderCourse))
        choice = RollOverFromTheMenu.choice(forSection: 1, in: folderCourse, today: today)
        XCTAssertEqual(choice.website, .deploysToAFolder)
        XCTAssertEqual(choice.websiteSent, "same")
        let netlifyCourse: Course = try RollOverFromTheMenuTests.deployingTo("netlify", made.course)
        choice = RollOverFromTheMenu.choice(forSection: 1, in: netlifyCourse, today: today)
        XCTAssertEqual(choice.website, .asked)
        XCTAssertNil(choice.websiteSent)
    }

    /// The sheet asks the same question the release does (#899 U4c-10,
    /// the U4 plan's LOW 3): a Netlify record no deploy goes on with a site
    /// from (it does not parse, or it names no site) pins nothing, so the
    /// sheet does not offer to keep a website the release would then say is
    /// not there; a record that names a site pins the section, and one that
    /// cannot be read at all still does (cannot tell now). MUST FAIL with
    /// `sectionIsPinned` asking only whether a marker file is on disk.
    func testTheSheetAndTheReleaseAgreeOnWhetherThereIsAWebsite() throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: false, surface: .menu)
        defer {
            try? FileManager.default.setAttributes(
                [.posixPermissions: 0o644],
                ofItemAtPath: DeployCommand.currentNetlifyRecordURL(forSection: 1, in: made.course.directoryURL).path
            )
            try? FileManager.default.removeItem(at: made.root)
        }
        let marker: URL = DeployCommand.currentNetlifyRecordURL(forSection: 1, in: made.course.directoryURL)
        try FileManager.default.createDirectory(at: marker.deletingLastPathComponent(), withIntermediateDirectories: true)
        let noSite: [String] = ["{}", "[]", "null", "not json", "{\"name\": \"x\"}"]
        for text in noSite {
            try text.write(to: marker, atomically: true, encoding: .utf8)
            XCTAssertFalse(DeployCommand.sectionIsPinned(forSection: 1, in: made.course), "\(text) pins the section")
        }
        try "{\"id\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
        XCTAssertTrue(DeployCommand.sectionIsPinned(forSection: 1, in: made.course))
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
        XCTAssertTrue(DeployCommand.sectionIsPinned(forSection: 1, in: made.course), "an unreadable record no longer pins")
    }

    /// The dates line, and the line when they have all passed.
    func testTheDatesLineSaysWhenTheDatesAreOld() throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let early: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        )
        XCTAssertEqual(
            early.datesLine,
            AssistWording.menuRollOverDates(first: "2026-09-08 (Tuesday)", last: "2026-09-10 (Thursday)"),
            "the days are written as the re-date's plan writes them (the review's M3)"
        )
        XCTAssertFalse(early.datesAreOld)
        XCTAssertTrue(RollOverFromTheMenu.datesAreOld(
            last: try XCTUnwrap(CalendarDay(text: "2026-09-10")), today: try XCTUnwrap(CalendarDay(text: "2026-09-11"))
        ))
    }

    // MARK: - One change, from the menu

    /// "new" from the menu, with a Netlify, a Cloudflare and a legacy marker
    /// and a deploy scheduled from this folder: every marker moved aside, the
    /// schedule turned off, a copy saved first, and ONE undo entry, which
    /// one Undo Last Change takes back whole (the dates and the markers).
    /// Red before #897 piece B: two entries, and one undo left the dates.
    ///
    /// The legacy marker DIFFERS from the Netlify record (Russell's ruling of
    /// 2026-11-20, evening, on #899 U3b): a deploy reads only the current
    /// record, so the stale leftover is never a reason to refuse. It is
    /// brought out of the built output into `.netlify_sites` (as
    /// `section1.from-built-output.json`) and set aside in the rollover's
    /// own change, so a later deploy cannot migrate it back in; the one undo
    /// puts it back byte for byte beside the current record, where no deploy
    /// reads it, never into the built output.
    func testANewWebsiteFromTheMenuIsOneChange() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let copies: CopiesSaved = RollOverFromTheMenuTests.countCopies(of: made)
        var markers: [URL] = try RollOverFromTheMenuTests.writeEveryMarker(in: made.course)
        let legacy: URL = markers.removeLast()
        let legacyBytes: Data = try Data(contentsOf: legacy)
        XCTAssertNotEqual(legacyBytes, try Data(contentsOf: markers[0]), "a current record and a DIFFERENT legacy one")
        let broughtIn: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.from-built-output.json")
        let plistURL: URL = ScheduledDeploy.plistURL(courseCode: made.course.code, sectionNumber: 1, inWorkingFolder: made.root)
        try RolloverWebsiteTests.writeAgent(
            courseCode: made.course.code, sectionNumber: 1, workingFolder: made.root, at: plistURL
        )
        let page: URL = made.course.directoryURL.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md")
        let pageBefore: String = try String(contentsOf: page, encoding: .utf8)

        let changesBefore: Int = made.runner.changeCount
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(made.runner.changeCount, changesBefore + 1, "one rollover, one undo entry: \(outcome.summary)")
        XCTAssertEqual(copies.count, 1)
        // Saved by the menu, for section 1, never as the teacher's own (785b-4).
        for occasion in copies.occasions {
            guard case .menu(let sectionNumber, _) = occasion else {
                XCTFail("the menu's copy is saved as \(occasion)")
                continue
            }
            XCTAssertEqual(sectionNumber, 1)
        }
        for marker in markers {
            XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), marker.path)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: legacy.path), "the leftover is gone from the built output")
        XCTAssertFalse(FileManager.default.fileExists(atPath: broughtIn.path), "and set aside")
        XCTAssertFalse(FileManager.default.fileExists(atPath: plistURL.path), "the schedule must really be off")
        XCTAssertNotEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "the page was not re-dated")
        XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(outcome.summary), outcome.summary)

        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(made.runner.changeCount, changesBefore)
        XCTAssertEqual(try String(contentsOf: page, encoding: .utf8), pageBefore, "one undo takes the dates back too")
        for marker in markers {
            XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "one undo puts \(marker.lastPathComponent) back")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: legacy.path), "never back in the built output")
        XCTAssertEqual(try Data(contentsOf: broughtIn), legacyBytes, "the leftover back byte for byte, beside the current record")
    }

    /// The same case with the legacy record holding the Netlify record's
    /// OWN bytes, as a deploy's migration that stopped before removing it
    /// leaves them (put back after the re-review's round, which had turned
    /// the case above into a different leftover): it says what the current
    /// record says, so the bring-in only removes it, and the one undo puts
    /// the Netlify record back in its current place, never the legacy one in
    /// the built output and never a leftover beside it.
    func testANewWebsiteFromTheMenuWithTheSameRecordInTheBuiltOutputIsOneChange() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        var markers: [URL] = try RollOverFromTheMenuTests.writeEveryMarker(in: made.course)
        let legacy: URL = markers.removeLast()
        try Data(contentsOf: markers[0]).write(to: legacy)
        let broughtIn: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.from-built-output.json")

        let changesBefore: Int = made.runner.changeCount
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(made.runner.changeCount, changesBefore + 1, "one rollover, one undo entry: \(outcome.summary)")
        for marker in markers {
            XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), marker.path)
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: legacy.path), "the finished migration's leftover is removed")
        XCTAssertFalse(FileManager.default.fileExists(atPath: broughtIn.path), "never brought in as a leftover")

        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(made.runner.changeCount, changesBefore)
        for marker in markers {
            XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "one undo puts \(marker.lastPathComponent) back")
        }
        XCTAssertFalse(FileManager.default.fileExists(atPath: legacy.path), "the record stays in its current place")
        XCTAssertFalse(FileManager.default.fileExists(atPath: broughtIn.path))
    }

    /// A new website from the menu on Cloudflare, rolled over from last
    /// year's: the finished line promises no question about a name, which
    /// Cloudflare never asks (the Fable sweep's T1). The window's line, run
    /// on the same section, is its own sentence, unchanged. Red before: the
    /// menu said the window's sentence, which says Plantoir will ask.
    func testANewWebsiteFromTheMenuPromisesNoQuestionAboutItsName() async throws {
        for surface in [AssistToolRunner.Surface.menu, AssistToolRunner.Surface.local] {
            let made = try AssistFixture.makeSectionNeedingReDating(withMarker: false, surface: surface, for: self)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            _ = RollOverFromTheMenuTests.countCopies(of: made)
            let course: Course = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
            let marker: URL = try RollOverFromTheMenuTests.writeCloudflareMarker(
                named: "ics3u-s1-2025", file: "section1.json", in: course
            )
            if surface == .menu {
                let september: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
                XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: course, today: september).website, .asked)
            }
            let outcome: AssistToolOutcome = await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
            )
            XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), "\(surface): the marker was not moved aside")
            XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverIsOnANewWebsite), outcome.summary)
            if surface == .menu {
                XCTAssertTrue(
                    outcome.summary.contains(AssistWording.rolloverANewWebsiteIsMadeAtTheNextDeploy), outcome.summary
                )
                XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(outcome.summary), outcome.summary)
            } else {
                XCTAssertFalse(
                    outcome.summary.contains(AssistWording.rolloverANewWebsiteIsMadeAtTheNextDeploy), outcome.summary
                )
            }
        }
        XCTAssertFalse(AssistWording.rolloverANewWebsiteIsMadeAtTheNextDeploy.contains("ask"), "Cloudflare asks for no name")
    }

    /// "same" from the menu: every marker of a host the course deploys to
    /// stays where it is (one of a host it does not is set aside, #960:
    /// `RollOverRecordsTests`).
    func testKeepingTheWebsiteFromTheMenuLeavesEveryMarker() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        _ = try RollOverFromTheMenuTests.deployingTo("netlify", made.course, alsoTo: "cloudflare_pages")
        try made.course.configuration.reloadFromDisk(url: made.course.configFileURL)
        let markers: [URL] = try RollOverFromTheMenuTests.writeEveryMarker(in: made.course)
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverKeptTheSameWebsite), outcome.summary)
        for marker in markers {
            XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), marker.path)
        }
    }

    /// Dates already right (the teacher ran Re-date Classes… first): a copy
    /// is still saved first, and the record and the website are one entry
    /// (amendments 10 and 11). Red before: no copy, and two entries.
    func testARolloverWhoseDatesAreAlreadyRightSavesACopyAndIsOneChange() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let copies: CopiesSaved = RollOverFromTheMenuTests.countCopies(of: made)
        _ = await made.runner.run(call: SectionVerbs.reDateClasses(course: "ICS3U", section: 1, planning: false))
        XCTAssertEqual(copies.count, 1)
        try RollOverFromTheMenuTests.writePublishedRecord(in: made.course)

        let changesBefore: Int = made.runner.changeCount
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertTrue(
            outcome.summary.contains(AssistWording.everyPageIsAlreadyOnItsDay(course: "ICS3U", section: 1)), outcome.summary
        )
        XCTAssertEqual(copies.count, 2, "a copy of the course is saved before this change too")
        XCTAssertEqual(made.runner.changeCount, changesBefore + 1)
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: made.course.directoryURL, section: 1), [])

        _ = await made.runner.run(call: SectionVerbs.call("undo_last_change", [:]))
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: made.course.directoryURL, section: 1), ["Concepts/Worksheet"])
        XCTAssertTrue(FileManager.default.fileExists(
            atPath: made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json").path
        ))
    }

    /// The window's rollover keeps its two entries (amendment 1): the menu's
    /// fold is the menu's.
    func testTheWindowsRolloverIsUnchanged() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let changesBefore: Int = made.runner.changeCount
        _ = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertEqual(made.runner.changeCount, changesBefore + 2)
    }

    // MARK: - The menu's sentences

    /// A section that deploys to a folder keeps it, and is told so in a
    /// sentence that does not call a folder a website (amendment 12).
    func testAFolderSectionIsToldItsFolderIsUnchanged() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: false, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        _ = try RollOverFromTheMenuTests.deployingToAFolder(made.course)
        let plan: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: true)
        )
        XCTAssertTrue(plan.isPlan, plan.summary)
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverDeploysToAFolder), plan.forTheCard)
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverPlanSetsTheRecordAside), plan.forTheCard)
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverDeploysToAFolderFromTheMenu), outcome.summary)
        XCTAssertFalse(outcome.summary.contains(AssistWording.rolloverKeptTheSameWebsite), outcome.summary)
    }

    /// A record that cannot be read: the menu says it could not tell, in
    /// Russell's words of 2026-12-12 (round 2, "Without the file's name"),
    /// and the record stays where it is (#899 night-2). MUST FAIL with the
    /// read failure in `stillPinned`, or with the assistant's words.
    func testARecordThatCannotBeReadSaysItCouldNotTellInTheMenusVoice() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        let marker: URL = made.course.directoryURL.appendingPathComponent(".netlify_sites/section1.json")
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
        XCTAssertTrue(DeployCommand.sectionIsPinned(forSection: 1, in: made.course))
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverCouldNotTellFromTheMenu), outcome.summary)
        XCTAssertFalse(outcome.summary.contains("moved off"), outcome.summary)
        XCTAssertFalse(outcome.summary.contains(AssistWording.rolloverCouldNotTell), outcome.summary)
        XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(outcome.summary), outcome.summary)
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "The record must stay where it is.")
    }

    /// Guard (#899 night-2): a record that was read and could not be moved
    /// still says today's sentence, in the menu's voice; one that could not
    /// be read says "could not tell". MUST FAIL with a move failure routed
    /// to "could not tell".
    func testARecordThatCouldNotBeMovedStillSaysItCouldNotBeMovedOff() {
        let movedNot: DeployCommand.SiteRelease = DeployCommand.SiteRelease(
            keptFiles: [], savedFiles: [], stillPinned: [".netlify_sites/section1.json"], couldNotRead: []
        )
        XCTAssertEqual(
            AssistToolRunner.whatTheUnreleasedRecordsSay(movedNot, fromTheMenu: true),
            AssistWording.rolloverCouldNotStartANewWebsiteFromTheMenu(stillPinned: ".netlify_sites/section1.json")
        )
        XCTAssertEqual(
            AssistToolRunner.whatTheUnreleasedRecordsSay(movedNot, fromTheMenu: false),
            AssistWording.rolloverCouldNotStartANewWebsite(stillPinned: ".netlify_sites/section1.json")
        )
    }

    /// The menu's plan for "same" says what it does to the website, which
    /// the window's card for that answer does not (amendment 14).
    func testThePlanForTheSameWebsiteSaysSo() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let plan: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: true)
        )
        XCTAssertTrue(plan.isPlan, plan.summary)
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverPlanKeepsTheWebsite), plan.forTheCard)
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverPlanSetsTheRecordAside), plan.forTheCard)
        XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(plan.forTheCard), plan.forTheCard)
    }

    // MARK: - A new website that would not be new (W1)

    /// Deployed to Cloudflare in February 2026 and rolled over in September
    /// 2026: a new website would be given February's name and replace it.
    /// The sheet asks nothing and sends "same", the plan and the finished
    /// line say why, and the marker stays where deploying reads it.
    func testACloudflareSectionFromEarlierThisYearIsNotOfferedANewWebsite() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: false, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let course: Course = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
        let marker: URL = try RollOverFromTheMenuTests.writeCloudflareMarker(
            named: "ics3u-s1-2026-lastname", file: "section1.json", in: course
        )
        let september: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(forSection: 1, in: course, today: september)
        XCTAssertEqual(choice.website, .aNewWebsiteWouldReuseItsAddress)
        XCTAssertEqual(choice.websiteSent, "same")
        XCTAssertEqual(
            RollOverFromTheMenu.counts(choice.website, sent: "same"),
            "website: kept, a new one would have the same address"
        )

        // A new calendar year names a new website: asked again.
        let january: CalendarDay = try XCTUnwrap(CalendarDay(text: "2027-01-04"))
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: course, today: january).website, .asked)

        let plan: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: true)
        )
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverANewWebsiteWouldReuseItsAddress), plan.forTheCard)
        XCTAssertFalse(plan.forTheCard.contains(AssistWording.menuRollOverPlanKeepsTheWebsite), plan.forTheCard)

        // Even a "new" (a deploy between opening the sheet and pressing Roll
        // Over) does not move the marker onto a name the deploy would reuse.
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.menuRollOverANewWebsiteWouldReuseItsAddress), outcome.summary)
        XCTAssertFalse(outcome.summary.contains(AssistWording.rolloverKeptTheSameWebsite), outcome.summary)
        XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "the marker deploying reads stays")
        XCTAssertFalse(MenuVoiceTests.speaksAsAConversation(outcome.summary), outcome.summary)
    }

    /// Rolled onto a new website once this year and not deployed since: only
    /// the set-aside record holds this year's name, and it still counts.
    func testASetAsideRecordFromThisYearCountsToo() throws {
        let made = try AssistFixture.makeRunner(hasDeployedBefore: false, surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        let course: Course = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
        try RollOverFromTheMenuTests.writeCloudflareMarker(
            named: "ics3u-s1-2026-lastname", file: "section1.previous-20260901T120000Z.json", in: course
        )
        XCTAssertFalse(DeployCommand.sectionIsPinned(forSection: 1, in: course))
        let today: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: course, today: today).website, .aNewWebsiteWouldReuseItsAddress)
        // On Netlify the same record says nothing: its names are not by year.
        let onNetlify: Course = try RollOverFromTheMenuTests.deployingTo("netlify", course)
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: onNetlify, today: today).website, .notDeployedYet)
        // The reuse sentence's way forward: from January a new website is
        // started again (wording.menuRollOverANewWebsiteWouldReuseItsAddress).
        let january: CalendarDay = try XCTUnwrap(CalendarDay(text: "2027-01-04"))
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: course, today: january).website, .notDeployedYet)
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: course, today: january).websiteSent, "new")
    }

    // MARK: - "Not on a website at the moment" (W2)

    /// The sentence is drawn for Cloudflare never deployed and for a course
    /// that deploys to a folder and a web host; it promises no question
    /// about a name, and the finished line from the menu is the same.
    func testNotDeployedYetIsTrueForCloudflareAndForAFolderWithAHost() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: false, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        let today: CalendarDay = try XCTUnwrap(CalendarDay(text: "2026-09-08"))
        let cloudflare: Course = try RollOverFromTheMenuTests.deployingTo("cloudflare_pages", made.course)
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: cloudflare, today: today).website, .notDeployedYet)
        let folderAndHost: Course = try RollOverFromTheMenuTests.deployingTo(
            "local_folder", made.course, alsoTo: "netlify"
        )
        XCTAssertEqual(RollOverFromTheMenu.choice(forSection: 1, in: folderAndHost, today: today).website, .notDeployedYet)
        XCTAssertFalse(AssistWording.menuRollOverNotDeployedYet.contains("asks"), "Cloudflare asks for no name")
        XCTAssertFalse(AssistWording.menuRollOverNotDeployedYet.contains("not been deployed"), "a folder half has been")

        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "new", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.menuRollOverNotDeployedYet), outcome.summary)
        XCTAssertFalse(outcome.summary.contains(AssistWording.rolloverHadNoWebsiteYet), outcome.summary)
    }

    /// A course that deploys only to a folder, with a marker an old web host
    /// left: no question (#960), and "same" is said as the folder's line, never "the same
    /// website as last year" (the review's M2).
    func testSameOnAFolderCourseWithAnOldMarkerSaysFolder() async throws {
        let made = try AssistFixture.makeSectionNeedingReDating(withMarker: true, surface: .menu, for: self)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        _ = RollOverFromTheMenuTests.countCopies(of: made)
        _ = try RollOverFromTheMenuTests.deployingToAFolder(made.course)
        let plan: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: true)
        )
        XCTAssertTrue(plan.forTheCard.contains(AssistWording.menuRollOverDeploysToAFolder), plan.forTheCard)
        XCTAssertFalse(plan.forTheCard.contains(AssistWording.menuRollOverPlanKeepsTheWebsite), plan.forTheCard)
        let outcome: AssistToolOutcome = await made.runner.run(
            call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: false)
        )
        XCTAssertTrue(outcome.summary.contains(AssistWording.rolloverDeploysToAFolderFromTheMenu), outcome.summary)
    }

    // MARK: - Functions

    /// The course, saved as deploying to `type` (and `alsoTo`, when given),
    /// and read back.
    static func deployingTo(_ type: String, _ course: Course, alsoTo additional: String? = nil) throws -> Course {
        let configURL: URL = course.directoryURL.appendingPathComponent("course_config.json")
        var values: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: configURL)) as? [String: Any]
        )
        values["deploy_target"] = type
        if type == "local_folder" {
            values["deploy_folder_path"] = course.directoryURL.deletingLastPathComponent().path + "/deployed"
        }
        if let additional {
            values["additional_deploy_targets"] = [["type": additional, "path": ""]]
        } else {
            values.removeValue(forKey: "additional_deploy_targets")
        }
        try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted]).write(to: configURL)
        return Course(code: course.code, directoryURL: course.directoryURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }

    /// A Cloudflare record for Section 1 holding `name`, as `deploy.py`
    /// writes one.
    @discardableResult
    static func writeCloudflareMarker(named name: String, file: String, in course: Course) throws -> URL {
        let marker: URL = course.directoryURL.appendingPathComponent(".cloudflare_sites").appendingPathComponent(file)
        try FileManager.default.createDirectory(at: marker.deletingLastPathComponent(), withIntermediateDirectories: true)
        try "{\"name\": \"\(name)\", \"id\": \"x\", \"subdomain\": \"\(name).pages.dev\"}".write(
            to: marker, atomically: true, encoding: .utf8
        )
        return marker
    }

    /// How many copies the runner saved before a change.
    final class CopiesSaved {

        // MARK: - Stored properties

        var count: Int = 0
        var occasions: [BackupOccasion] = []
    }

    /// Counts the copies the runner saves before a change, without zipping.
    static func countCopies(of made: AssistFixture.Made) -> CopiesSaved {
        let copies: CopiesSaved = CopiesSaved()
        made.runner.backUpACourse = { (course: Course, coursesDirectoryURL: URL, occasion: BackupOccasion) in
            copies.count += 1
            copies.occasions.append(occasion)
            let saved: URL = coursesDirectoryURL.appendingPathComponent("_backups")
                .appendingPathComponent("\(course.code)-\(UUID().uuidString).zip")
            try FileManager.default.createDirectory(
                at: saved.deletingLastPathComponent(), withIntermediateDirectories: true
            )
            try Data().write(to: saved)
            return saved
        }
        return copies
    }

    /// A Netlify, a Cloudflare and a legacy marker for Section 1.
    static func writeEveryMarker(in course: Course) throws -> [URL] {
        var written: [URL] = []
        for folder in [".netlify_sites", ".cloudflare_sites"] {
            let marker: URL = course.directoryURL.appendingPathComponent(folder).appendingPathComponent("section1.json")
            try FileManager.default.createDirectory(at: marker.deletingLastPathComponent(), withIntermediateDirectories: true)
            // Each names its site (`id`), as a real record does: a record
            // naming none is not a website (#899 U3b, round four).
            try "{\"id\":\"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
            written.append(marker)
        }
        written.append(try writeLegacyMarker(in: course))
        return written
    }

    @discardableResult
    static func writeLegacyMarker(in course: Course) throws -> URL {
        let marker: URL = DeployCommand.legacyMarkerURL(forSection: 1, in: course)
        try FileManager.default.createDirectory(at: marker.deletingLastPathComponent(), withIntermediateDirectories: true)
        try "{\"site_id\":\"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
        return marker
    }

    static func writePublishedRecord(in course: Course) throws {
        let folder: URL = PublishedPagesRecord.folderURL(courseDirectory: course.directoryURL, section: 1)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try "{\"places\": [\"Concepts/Worksheet\"]}".write(
            to: folder.appendingPathComponent("20260601T120000Z-netlify.json"), atomically: true, encoding: .utf8
        )
    }

    /// The course, saved as deploying only to a folder, and read back.
    static func deployingToAFolder(_ course: Course) throws -> Course {
        let configURL: URL = course.directoryURL.appendingPathComponent("course_config.json")
        var values: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: configURL)) as? [String: Any]
        )
        values["deploy_target"] = "local_folder"
        values["deploy_folder_path"] = course.directoryURL.deletingLastPathComponent().path + "/deployed"
        try JSONSerialization.data(withJSONObject: values, options: [.prettyPrinted]).write(to: configURL)
        return Course(code: course.code, directoryURL: course.directoryURL, configuration: try CourseConfiguration(contentsOf: configURL))
    }
}
