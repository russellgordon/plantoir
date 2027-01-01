import XCTest
@testable import QuartzTeachers

/// Classes ▸ Roll Over…'s second step, the custom domain (#957): the
/// teacher's choice is the only thing that changes it, it is in the
/// rollover's one Undo step, and it goes with the website's record. The cases
/// are `subjectMenus.rollOverSheet.customDomain`'s.
@MainActor
final class RollOverCustomDomainTests: XCTestCase {

    // MARK: - Stored properties

    private let rollovers: UndoRolloverStepTests = UndoRolloverStepTests()

    private let domains: [String: Any] = [
        "sections": [
            "section1": ["netlify": "old.example-school.ca"], "section2": ["netlify": "two.example-school.ca"],
        ],
    ]

    // MARK: - Set up

    override func setUp() async throws {
        try await super.setUp()
        try await rollovers.setUp()
    }

    override func tearDown() async throws {
        try await rollovers.tearDown()
        try await super.tearDown()
    }

    // MARK: - Helpers

    private func contract() throws -> [String: Any] {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("shared-rules.json")
        let whole: [String: Any] = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any])
        let menus: [String: Any] = try XCTUnwrap(whole["subjectMenus"] as? [String: Any])
        let sheet: [String: Any] = try XCTUnwrap(menus["rollOverSheet"] as? [String: Any])
        return try XCTUnwrap(sheet["customDomain"] as? [String: Any])
    }

    private func cases(_ name: String) throws -> [[String: Any]] {
        let listed: [[String: Any]] = try XCTUnwrap(try contract()[name] as? [[String: Any]])
        XCTAssertFalse(listed.isEmpty)
        return listed
    }

    private func put(_ values: [String: Any], into course: Course) throws {
        var held: [String: Any] = try XCTUnwrap(
            JSONSerialization.jsonObject(with: Data(contentsOf: course.configFileURL)) as? [String: Any]
        )
        for (key, value) in values {
            held[key] = value
        }
        try JSONSerialization.data(withJSONObject: held, options: [.prettyPrinted]).write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
    }

    private func settings(_ data: Data) throws -> NSDictionary {
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? NSDictionary)
    }

    private func onDisk(_ course: Course, _ section: Int) throws -> String {
        return try CourseConfiguration(contentsOf: course.configFileURL)
            .customDomain(forSection: section, destinationType: "netlify")
    }

    private func made(surface: AssistToolRunner.Surface = .menu) throws -> AssistFixture.Made {
        let made: AssistFixture.Made = try rollovers.section(surface: surface)
        addTeardownBlock { try? FileManager.default.removeItem(at: made.root) }
        try put(["custom_domains": domains], into: made.course)
        return made
    }

    private func rollOver(
        _ made: AssistFixture.Made, _ answer: [String: String]?, planning: Bool = false
    ) async -> AssistToolOutcome {
        var sent: [String: [String: String]] = [:]
        if let answer {
            sent["netlify"] = answer
            sent["netlify"]?["was"] = answer["was"] ?? "old.example-school.ca"
        }
        return await made.runner.run(call: SectionVerbs.rollOver(
            course: "ICS3U", section: 1, website: "new", domains: sent, planning: planning
        ))
    }

    /// Every domain that is not empty, so "" and absent compare the same.
    private func withoutEmpties(_ domains: [String: Any]) -> NSDictionary {
        var kept: [String: [String: String]] = [:]
        let sections: [String: Any] = domains["sections"] as? [String: Any] ?? [:]
        for (section, value) in sections {
            if let bare = value as? String {
                kept[section] = ["bare": bare]
            }
            for (host, domain) in value as? [String: String] ?? [:] where !domain.isEmpty {
                kept[section, default: [:]][host] = domain
            }
        }
        return kept as NSDictionary
    }

    // MARK: - The contract's cases

    func testWhichDomainsAreAskedAboutIsTheContracts() throws {
        for contractCase in try cases("asksCases") {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            let destinations: [String] = try XCTUnwrap(contractCase["destinations"] as? [String], why)
            var additional: [[String: String]] = []
            for destination in destinations.dropFirst() {
                additional.append(["type": destination])
            }
            let configuration: CourseConfiguration = CourseConfiguration(values: [
                "deploy_target": destinations[0], "additional_deploy_targets": additional,
                "custom_domains": ["sections": ["section1": try XCTUnwrap(contractCase["domains"] as? [String: Any], why)]],
            ], lastSavedData: Data())
            for destination in destinations.dropFirst() {
                var isThere: Bool = false
                for listed in configuration.allDeployDestinations where listed.type == destination {
                    isThere = true
                }
                XCTAssertTrue(isThere, "the case's second host is not in the settings: " + why)
            }
            let asked: [RollOverCustomDomain.Question] = RollOverFromTheMenu.domainsAskedAbout(
                try XCTUnwrap(RollOverFromTheMenu.Website(rawValue: try XCTUnwrap(contractCase["website"] as? String))),
                answer: RollOverFromTheMenu.Answer(rawValue: contractCase["answer"] as? String ?? ""),
                domains: RollOverCustomDomain.questions(forSection: 1, in: configuration)
            )
            var hosts: [String] = []
            for question in asked {
                hosts.append(question.destination)
                XCTAssertEqual(question.choice, .remove, why)
                let other: String = question.service == "Netlify" ? "Cloudflare" : "Netlify"
                for choice in RollOverCustomDomain.Choice.allCases {
                    XCTAssertFalse(question.line(under: choice).contains(other), why)
                }
            }
            XCTAssertEqual(hosts, contractCase["asks"] as? [String], why)
        }
    }

    func testWhenTheStepGoesOnIsTheContracts() throws {
        for contractCase in try cases("goesOnCases") {
            var question: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a.b")
            question.choice = try XCTUnwrap(RollOverCustomDomain.Choice(rawValue: contractCase["choice"] as? String ?? ""))
            question.typed = try XCTUnwrap(contractCase["typed"] as? String)
            XCTAssertEqual(question.goesOn, contractCase["goesOn"] as? Bool, "\(contractCase)")
        }
    }

    func testABoxIsMarkedForASpaceAtOnceAndOtherwiseWhenItIsLeft() {
        var question: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a.b")
        question.choice = .change
        XCTAssertFalse(question.isMarked(boxWasLeft: true), "an empty box is not wrong")
        question.typed = "ics3u 2027.school.ca"
        XCTAssertTrue(question.isMarked(boxWasLeft: false))
        question.typed = "https://"
        XCTAssertFalse(question.isMarked(boxWasLeft: false))
        XCTAssertTrue(question.isMarked(boxWasLeft: true), "Continue is grey, so the box says why")
        question.typed = "ics3u"
        XCTAssertFalse(question.isMarked(boxWasLeft: false))
        XCTAssertTrue(question.isMarked(boxWasLeft: true))
    }

    func testWhatEachChoiceDoesToTheSettingsIsTheContracts() throws {
        for contractCase in try cases("settingsCases") {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            let values: [String: Any] = [
                "deploy_target": "netlify", "custom_domains": try XCTUnwrap(contractCase["before"], why),
            ]
            let choices: [String: Any] = try XCTUnwrap(contractCase["choices"] as? [String: Any], why)
            var answers: [RollOverCustomDomain.Question] = []
            for (host, answer) in choices {
                let given: [String: String] = try XCTUnwrap(answer as? [String: String], why)
                var question: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: host, domain: "any.where")
                question.choice = try XCTUnwrap(RollOverCustomDomain.Choice(rawValue: given["choice"] ?? ""), why)
                question.typed = given["domain"] ?? ""
                answers.append(question)
            }
            let after: [String: Any] = RollOverCustomDomain.carryingOut(answers, forSection: 1, in: values)
            XCTAssertEqual(
                withoutEmpties(try XCTUnwrap(after["custom_domains"] as? [String: Any], why)),
                withoutEmpties(try XCTUnwrap(contractCase["after"] as? [String: Any], why)), why
            )
        }
    }

    // MARK: - The sheet's steps

    func testTheStepsGoForwardAndBackWithEveryChoiceKept() throws {
        let made: AssistFixture.Made = try made()
        let before: Data = try Data(contentsOf: made.course.configFileURL)
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
            forSection: 1, in: made.course, today: AssistFixture.pinnedDay
        )
        XCTAssertFalse(choice.goesOn)
        choice.answer = .keepTheSameWebsite
        XCTAssertFalse(choice.anotherDomainFollows, "the same address: no second step")
        choice.answer = .startANewWebsite
        XCTAssertTrue(choice.anotherDomainFollows)
        choice.showTheNextDomain()
        XCTAssertEqual(choice.domainShowing, "netlify")
        XCTAssertTrue(choice.goesOn, "Remove it is already chosen")
        XCTAssertFalse(choice.anotherDomainFollows)
        choice.domains[0].choice = .change
        XCTAssertFalse(choice.goesOn)
        choice.domains[0].typed = "new.example-school.ca"
        XCTAssertTrue(choice.goesOn)
        choice.goBack()
        XCTAssertNil(choice.domainShowing)
        XCTAssertEqual(choice.answer, .startANewWebsite)
        XCTAssertEqual(choice.domains[0].typed, "new.example-school.ca")
        XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), before)
    }

    // MARK: - The rollover

    func testEachChoiceIsCarriedOutAndOneUndoPutsTheDomainBack() async throws {
        let rows: [(answer: [String: String], after: String)] = [
            (["choice": "remove"], ""), (["choice": "keep"], "old.example-school.ca"),
            (["choice": "change", "domain": "new.example-school.ca"], "new.example-school.ca"),
        ]
        for row in rows {
            rollovers.freshList()
            let made: AssistFixture.Made = try made()
            let before: Data = try Data(contentsOf: made.course.configFileURL)
            let plan: AssistToolOutcome = await rollOver(made, row.answer, planning: true)
            XCTAssertTrue(plan.isPlan, plan.summary)
            var domainRows: [String] = []
            for change in plan.otherChanges where change.label == AssistWording.rollOverDomainLabel {
                domainRows.append(change.value)
            }
            XCTAssertEqual(domainRows.count, 1, "\(plan.otherChanges)")
            let named: String = row.after.isEmpty ? "Removed. " : row.after
            XCTAssertTrue(domainRows.first?.hasPrefix(named) == true, "\(domainRows)")
            XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), before, "a plan writes nothing")
            let said: AssistToolOutcome = await rollOver(made, row.answer)
            XCTAssertEqual(try onDisk(made.course, 1), row.after, said.summary)
            XCTAssertEqual(try onDisk(made.course, 2), "two.example-school.ca")
            let after: Data = try Data(contentsOf: made.course.configFileURL)
            XCTAssertEqual(rollovers.journal().undoNewest(resolveRoot: { _ in made.root }), .undone(seq: 1, leftApart: []))
            XCTAssertEqual(try settings(try Data(contentsOf: made.course.configFileURL)), try settings(before))
            XCTAssertEqual(rollovers.journal().redoNewest(resolveRoot: { _ in made.root }), .redone(seq: 1))
            XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), after)
        }
    }

    func testAnAssistantNeverGuessesAndNothingIsChanged() async throws {
        for surface in [AssistToolRunner.Surface.local, AssistToolRunner.Surface.mcp] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made(surface: surface)
            let before: Data = try Data(contentsOf: made.course.configFileURL)
            let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
            for tool in ["plan_re_date_classes", "re_date_classes"] {
                let said: AssistToolOutcome = await AssistFixture.run(
                    tool, with: ["rollover": "yes", "website": "new", "custom_domains": ["netlify": ["choice": "remove"]]],
                    on: made.runner
                )
                XCTAssertEqual(said.summary, AssistWording.rollOverDomainNeedsTheMenu(), "\(surface) \(tool)")
            }
            XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), before)
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page)
            XCTAssertEqual(rollovers.text(UndoRolloverStepTests.markerPath, in: made), UndoRolloverStepTests.lastYear)
        }
    }

    func testWhenAnAssistantNeedsTheMenuIsTheContracts() throws {
        for contractCase in try cases("assistantsCases") {
            XCTAssertEqual(
                RollOverCustomDomain.anAssistantNeedsTheMenu(
                    website: try XCTUnwrap(RollOverFromTheMenu.Website(rawValue: contractCase["website"] as? String ?? "")),
                    answer: contractCase["answer"] as? String ?? "",
                    hasADomain: try XCTUnwrap(contractCase["hasADomain"] as? Bool)
                ),
                contractCase["needsTheMenu"] as? Bool, "\(contractCase)"
            )
        }
    }

    /// Everything a rollover can change, as it is on the disk.
    private func everything(_ made: AssistFixture.Made) throws -> [String] {
        return [
            String(decoding: try Data(contentsOf: made.course.configFileURL), as: UTF8.self),
            rollovers.text(UndoRolloverStepTests.pagePath, in: made) ?? "none",
            rollovers.text(UndoRolloverStepTests.markerPath, in: made) ?? "none",
            rollovers.text(UndoRolloverStepTests.fragmentPath, in: made) ?? "none",
            rollovers.text("courses/ICS3U/.cloudflare_sites/section1.json", in: made) ?? "none",
        ]
    }

    /// A teacher says "roll this section over", then one of the sentences the
    /// assistant offers: nothing is moved before the refusal, on any turn.
    func testAnAssistantIsRefusedOnItsFirstTurnBeforeAnythingMoves() async throws {
        for surface in [AssistToolRunner.Surface.local, AssistToolRunner.Surface.mcp] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made(surface: surface)
            let before: [String] = try everything(made)
            for turn in [["rollover": "yes"], ["rollover": "yes", "website": "new"]] {
                for tool in ["plan_re_date_classes", "re_date_classes"] {
                    let said: AssistToolOutcome = await AssistFixture.run(tool, with: turn, on: made.runner)
                    XCTAssertEqual(said.summary, AssistWording.rollOverDomainNeedsTheMenu(), "\(surface) \(tool) \(turn)")
                    XCTAssertEqual(try everything(made), before, "\(surface) \(tool) \(turn)")
                }
            }
            let kept: AssistToolOutcome = await AssistFixture.run(
                "re_date_classes", with: ["rollover": "yes", "website": "same"], on: made.runner
            )
            XCTAssertTrue(kept.summary.contains(AssistWording.rolloverKeptTheSameWebsite), "the same address needs no answer")
            XCTAssertEqual(try onDisk(made.course, 1), "old.example-school.ca")
        }
    }

    /// Started in February, rolled over in September: the Cloudflare name is
    /// from this calendar year.
    func testAnAssistantIsRefusedWhenTheCloudflareNameIsFromThisYear() async throws {
        let year: Int = AssistFixture.pinnedDay.year
        for surface in [AssistToolRunner.Surface.local, AssistToolRunner.Surface.mcp] {
            for alone in [true, false] {
                rollovers.freshList()
                let made: AssistFixture.Made = try made(surface: surface)
                var settings: [String: Any] = [
                    "custom_domains": ["sections": ["section1": [
                        "netlify": "old.example-school.ca", "cloudflare_pages": "cloud.example-school.ca",
                    ]]],
                ]
                if alone {
                    settings["deploy_target"] = "cloudflare_pages"
                } else {
                    settings["additional_deploy_targets"] = [["type": "cloudflare_pages"]]
                }
                try put(settings, into: made.course)
                _ = try RollOverFromTheMenuTests.writeCloudflareMarker(
                    named: "ics3u-s1-\(year)-lastname", file: "section1.previous-\(year)-02-05_120000.json",
                    in: made.course
                )
                XCTAssertEqual(
                    RollOverFromTheMenu.website(forSection: 1, in: made.course, today: AssistFixture.pinnedDay),
                    .asked
                )
                let before: [String] = try everything(made)
                for turn in [["rollover": "yes"], ["rollover": "yes", "website": "new"]] {
                    for tool in ["plan_re_date_classes", "re_date_classes"] {
                        let said: AssistToolOutcome = await AssistFixture.run(tool, with: turn, on: made.runner)
                        XCTAssertEqual(said.summary, AssistWording.rollOverDomainNeedsTheMenu(), "\(surface) \(alone) \(tool) \(turn)")
                        XCTAssertEqual(try everything(made), before, "\(surface) \(alone) \(tool) \(turn)")
                    }
                }
            }
        }
    }

    // MARK: - The settings changed under the sheet

    func testAnAnswerAboutAnotherDomainIsNeverCarriedOut() async throws {
        let made: AssistFixture.Made = try made()
        let before: [String] = try everything(made)
        _ = await rollOver(made, ["choice": "remove", "was": "earlier.example-school.ca"])
        XCTAssertEqual(try everything(made), before)
    }

    func testADomainChangedUnderTheSheetIsAskedAboutAgain() {
        let a: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a.school.ca")
        let b: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "cloudflare_pages", domain: "b.school.ca")
        let newA: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a2.school.ca")
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.Choice()
        choice.answer = .startANewWebsite
        choice.domains = [a, b]
        choice.showTheNextDomain()
        choice.showTheNextDomain()
        choice.domains[1].choice = .keep
        XCTAssertFalse(choice.mustLookAgain(atThePlan: true, now: [a, b]), "nothing changed")
        var changed: RollOverFromTheMenu.Choice = choice
        XCTAssertTrue(changed.mustLookAgain(atThePlan: true, now: [newA, b]))
        XCTAssertEqual(changed.domainShowing, "netlify")
        XCTAssertEqual(changed.domains[0].domain, "a2.school.ca")
        XCTAssertEqual(changed.domains[1].choice, .keep, "the other answer stays")
        var gone: RollOverFromTheMenu.Choice = choice
        XCTAssertTrue(gone.mustLookAgain(atThePlan: true, now: []), "the list says something untrue")
        XCTAssertNil(gone.domainShowing)
        var passed: RollOverFromTheMenu.Choice = choice
        XCTAssertTrue(passed.mustLookAgain(atThePlan: false, now: [newA, b]))
        XCTAssertEqual(passed.domainShowing, "netlify")
        var ahead: RollOverFromTheMenu.Choice = choice
        ahead.domainShowing = nil
        XCTAssertFalse(ahead.mustLookAgain(atThePlan: false, now: [newA, b]), "its step is still to come")
        XCTAssertEqual(ahead.domains[0].domain, "a2.school.ca")
        var same: RollOverFromTheMenu.Choice = choice
        same.answer = .keepTheSameWebsite
        XCTAssertFalse(same.mustLookAgain(atThePlan: true, now: [newA, b]), "no domain is asked about")
    }

    /// Two services, and Course Settings empties a domain while its step is
    /// showing: the other is still asked about, and never answered for the
    /// teacher.
    func testADomainIsNeverAnsweredWithoutItsStepBeingShown() {
        let a: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a.school.ca")
        let b: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "cloudflare_pages", domain: "b.school.ca")
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.Choice()
        choice.answer = .startANewWebsite
        choice.domains = [a, b]
        choice.showTheNextDomain()
        XCTAssertTrue(choice.mustLookAgain(atThePlan: false, now: [b]), "the second domain has not been asked about")
        XCTAssertEqual(choice.domainShowing, "cloudflare_pages")
        XCTAssertEqual(choice.domainsAskedAbout.count, 1)
        choice.domains[0].choice = .keep
        XCTAssertFalse(choice.mustLookAgain(atThePlan: false, now: [b]), "asked about now")
        XCTAssertFalse(choice.anotherDomainFollows)
        XCTAssertFalse(choice.mustLookAgain(atThePlan: true, now: [b]))
        XCTAssertEqual(choice.domainsSent["cloudflare_pages"]?["choice"], "keep")
        // The first comes back, before the one answered: only it is asked.
        XCTAssertTrue(choice.mustLookAgain(atThePlan: true, now: [a, b]))
        XCTAssertEqual(choice.domainShowing, "netlify")
        XCTAssertEqual(choice.domains[1].choice, .keep)
        // Every domain emptied while a step shows: nothing is left to ask.
        XCTAssertFalse(choice.mustLookAgain(atThePlan: false, now: []))
        XCTAssertNil(choice.domainShowing)
        XCTAssertFalse(choice.anotherDomainFollows)
    }

    /// The box on screen is drawn once more after its domain has gone: it
    /// finds its own service or nothing, never another's place in the list.
    func testAStepsBoxFindsItsDomainByItsService() {
        let a: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "netlify", domain: "a.school.ca")
        let b: RollOverCustomDomain.Question = RollOverCustomDomain.Question(destination: "cloudflare_pages", domain: "b.school.ca")
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.Choice()
        choice.domains = [b]
        XCTAssertNil(choice.question(forService: "netlify"))
        var typedLate: RollOverCustomDomain.Question = a
        typedLate.choice = .change
        choice.take(typedLate)
        XCTAssertEqual(choice.domains, [b])
        var answered: RollOverCustomDomain.Question = b
        answered.choice = .keep
        choice.take(answered)
        XCTAssertEqual(choice.question(forService: "cloudflare_pages")?.choice, .keep)
    }

    func testBackGoesOneDomainAtATimeWithEveryChoiceKept() {
        var choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.Choice()
        choice.answer = .startANewWebsite
        choice.domains = [
            RollOverCustomDomain.Question(destination: "netlify", domain: "a.school.ca"),
            RollOverCustomDomain.Question(destination: "cloudflare_pages", domain: "b.school.ca"),
        ]
        choice.showTheNextDomain()
        choice.domains[0].choice = .keep
        choice.showTheNextDomain()
        choice.domains[1].choice = .change
        XCTAssertFalse(choice.anotherDomainFollows)
        choice.goBack()
        XCTAssertEqual(choice.domainShowing, "netlify")
        choice.goBack()
        XCTAssertNil(choice.domainShowing)
        XCTAssertEqual(choice.domains[0].choice, .keep)
        XCTAssertEqual(choice.domains[1].choice, .change)
    }

    func testSettingsThatCannotBeReadStopTheRollover() throws {
        let made: AssistFixture.Made = try made()
        let file: String = made.course.configFileURL.path
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: file)
        defer { try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: file) }
        let planned: AssistToolRunner.PlannedWebsite = made.runner.planTheWebsite(
            ["rollover": "yes", "website": "new",
             "custom_domains": ["netlify": ["choice": "remove", "was": "old.example-school.ca"]]],
            course: made.course, sectionNumber: 1,
            into: made.runner.rolloverStep(for: made.course, sectionNumber: 1)
        )
        XCTAssertNotNil(planned.refusedBeforeTheStep)
    }

    // MARK: - Undo after a deploy

    func testTheDomainAndTheRecordMoveTogetherAfterTheQuestion() async throws {
        for deletes in [true, false] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made()
            _ = await rollOver(made, ["choice": "change", "domain": "new.example-school.ca"])
            try deploySince(made)
            let step: UndoStep = try XCTUnwrap(try rollovers.journal().read().records[1]?.step)
            _ = rollovers.journal().undoNewest(resolveRoot: { _ in made.root })
            _ = await UndoNewWebsiteAfterRollOver.afterTheUndo(
                step: step, leftApart: [UndoRolloverStepTests.markerPath], root: made.root, course: "ICS3U", section: 1,
                ask: { _, _ in return deletes }, tellNotDeleted: { _, _ in return false }, host: DeletingHost()
            )
            _ = rollovers.journal().redoNewest(resolveRoot: { _ in made.root })
            XCTAssertEqual(try onDisk(made.course, 1), "new.example-school.ca", "Redo, deletes: \(deletes)")
            XCTAssertEqual(
                rollovers.text(UndoRolloverStepTests.markerPath, in: made), deletes ? nil : UndoRolloverStepTests.thisYear
            )
            _ = rollovers.journal().undoNewest(resolveRoot: { _ in made.root })
            XCTAssertEqual(
                try onDisk(made.course, 1), deletes ? "old.example-school.ca" : "new.example-school.ca", "Undo again"
            )
        }
    }

    func testAfterADeployAnUndoLeavesTheDomainWithTheNewWebsite() async throws {
        for answer in [["choice": "remove"], ["choice": "change", "domain": "new.example-school.ca"]] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made()
            _ = await rollOver(made, answer)
            let chosen: String = try onDisk(made.course, 1)
            try deploySince(made)
            let step: UndoStep = try XCTUnwrap(try rollovers.journal().read().records[1]?.step)
            XCTAssertEqual(
                rollovers.journal().undoNewest(resolveRoot: { _ in made.root }),
                .undone(seq: 1, leftApart: [UndoRolloverStepTests.markerPath])
            )
            XCTAssertEqual(try onDisk(made.course, 1), chosen, "the new website keeps what was chosen for it")
            // Delete Website: the old website's record goes back, and its
            // domain with it.
            try RollOverCustomDomain.putBack(with: step, destination: "netlify", forSection: 1, root: made.root)
            XCTAssertEqual(try onDisk(made.course, 1), "old.example-school.ca")
            XCTAssertEqual(try onDisk(made.course, 2), "two.example-school.ca")
        }
    }

    func testDeleteWebsitePutsTheDomainBackAndKeepWebsiteLeavesIt() async throws {
        for deletes in [true, false] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made()
            _ = await rollOver(made, ["choice": "remove"])
            try deploySince(made)
            let step: UndoStep = try XCTUnwrap(try rollovers.journal().read().records[1]?.step)
            _ = rollovers.journal().undoNewest(resolveRoot: { _ in made.root })
            let answer: UndoNewWebsiteAfterRollOver.Answer = await UndoNewWebsiteAfterRollOver.afterTheUndo(
                step: step, leftApart: [UndoRolloverStepTests.markerPath], root: made.root, course: "ICS3U", section: 1,
                ask: { _, _ in return deletes }, tellNotDeleted: { _, _ in return false }, host: DeletingHost()
            )
            XCTAssertEqual(answer, deletes ? .deleted : .kept)
            XCTAssertEqual(try onDisk(made.course, 1), deletes ? "old.example-school.ca" : "")
        }
    }

    private func deploySince(_ made: AssistFixture.Made) throws {
        try UndoRolloverStepTests.thisYear.write(
            to: made.root.appendingPathComponent(UndoRolloverStepTests.markerPath), atomically: true, encoding: .utf8
        )
    }

    // MARK: - Course Settings open meanwhile

    /// Another window's Course Settings, open on the same file.
    func testThisSectionsOwnBoxHalfTypedNeverBringsTheOldDomainBack() async throws {
        for row in [(typed: "half", after: ""), (typed: "ha lf.ca", after: ""), (typed: "own.example.ca", after: "own.example.ca")] {
            rollovers.freshList()
            let made: AssistFixture.Made = try made()
            let other: Course = Course(
                code: made.course.code, directoryURL: made.course.directoryURL,
                configuration: try CourseConfiguration(contentsOf: made.course.configFileURL)
            )
            let model: WorkspaceModel = WorkspaceModel(defaults: try XCTUnwrap(UserDefaults(suiteName: "RollOverCustomDomainTests")))
            model.courses = [other]
            let autosave: SettingsAutosave = CourseSettingsSession().autosave(for: other)
            let field: UUID = UUID()
            autosave.editBegan(field: field, key: "custom_domains")
            other.configuration.setCustomDomain(row.typed, forSection: 1, destinationType: "netlify")
            autosave.valuesChanged()
            _ = await rollOver(made, ["choice": "remove"])
            WorkspaceModel.followTheFile(at: made.course.configFileURL, except: made.course.configuration, in: [model])
            autosave.valuesChanged()
            autosave.fieldWasLeft(field: field)
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(try onDisk(made.course, 1), row.after, row.typed)
            XCTAssertEqual(other.configuration.customDomain(forSection: 1, destinationType: "netlify"), row.after, row.typed)
        }
    }

    private func settingsOpen(whileTyping typed: String?, focus: Bool) async throws {
        let made: AssistFixture.Made = try made()
        let other: Course = Course(
            code: made.course.code, directoryURL: made.course.directoryURL,
            configuration: try CourseConfiguration(contentsOf: made.course.configFileURL)
        )
        let model: WorkspaceModel = WorkspaceModel(defaults: try XCTUnwrap(UserDefaults(suiteName: "RollOverCustomDomainTests")))
        model.courses = [other]
        let autosave: SettingsAutosave = CourseSettingsSession().autosave(for: other)
        let field: UUID = UUID()
        if focus {
            autosave.editBegan(field: field, key: "custom_domains")
        }
        if let typed {
            other.configuration.setCustomDomain(typed, forSection: 2, destinationType: "netlify")
            autosave.valuesChanged()
        }
        let said: AssistToolOutcome = await rollOver(made, ["choice": "remove"])
        XCTAssertEqual(try onDisk(made.course, 1), "", said.summary)
        WorkspaceModel.followTheFile(at: made.course.configFileURL, except: made.course.configuration, in: [model])
        autosave.valuesChanged()
        if focus {
            autosave.fieldWasLeft(field: field)
        }
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(other.configuration.customDomain(forSection: 1, destinationType: "netlify"), "", "on screen")
        XCTAssertEqual(try onDisk(made.course, 1), "", "in the file, once the box is left")
        XCTAssertEqual(try onDisk(made.course, 2), typed ?? "two.example-school.ca", "what was typed is kept")
        let second: UUID = UUID()
        autosave.editBegan(field: second, key: "custom_domains")
        other.configuration.setCustomDomain("later.example-school.ca", forSection: 2, destinationType: "netlify")
        autosave.valuesChanged()
        autosave.fieldWasLeft(field: second)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(made.course, 2), "later.example-school.ca")
        XCTAssertEqual(try onDisk(made.course, 1), "", "in the file, after the next edit")
    }

    func testSettingsOpenWithNoCursorNeverBringTheOldDomainBack() async throws {
        try await settingsOpen(whileTyping: nil, focus: false)
    }

    func testSettingsOpenWithTheCursorInADomainBoxNeverBringTheOldDomainBack() async throws {
        try await settingsOpen(whileTyping: nil, focus: true)
    }

    func testSettingsOpenWithADomainHalfTypedNeverBringTheOldDomainBack() async throws {
        try await settingsOpen(whileTyping: "half.example-school.ca", focus: true)
    }
}

/// A host that deletes whatever it is asked to.
private struct DeletingHost: UndoWebsiteHost, Sendable {

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return .notAnswered
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return false
    }

    func whyTheSiteWasNotDeleted(destination: String, site: String) async -> String? {
        return nil
    }
}
