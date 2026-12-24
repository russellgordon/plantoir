import XCTest
@testable import QuartzTeachers

/// Which website records say there is a website to keep at a rollover: one of
/// a host the course no longer deploys to counts as no record, is set aside
/// on either answer, and is never called last year's website (#960). And what
/// a rollover says when last year's record of published pages cannot be
/// changed (#958). The cases are `subjectMenus.rollOverSheet`'s.
@MainActor
final class RollOverRecordsTests: XCTestCase {

    // MARK: - Stored properties

    /// The rollover's own fixture: a section on a Netlify website, with a
    /// list of its own.
    private let rollovers: UndoRolloverStepTests = UndoRolloverStepTests()

    /// What a record this test writes names.
    private let lastYear: String = "{\"id\": \"last-year\", \"name\": \"last-year\"}"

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

    /// One block of `subjectMenus.rollOverSheet`, and its cases.
    private func block(_ name: String) throws -> (rule: [String: Any], cases: [[String: Any]]) {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let sheet: [String: Any] = try XCTUnwrap(section["rollOverSheet"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(sheet[name] as? [String: Any], name)
        return (rule, try XCTUnwrap(rule["cases"] as? [[String: Any]], name))
    }

    /// A sentence of `assist-wording.json`, by key.
    private func sentence(_ key: String) throws -> String {
        let file: URL = AssistContractTests.contractsFolder().appendingPathComponent("assist-wording.json")
        let whole: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        let wording: [String: Any] = try XCTUnwrap(whole["wording"] as? [String: Any])
        return try XCTUnwrap(wording[key] as? String, key)
    }

    /// Makes the fixture's course deploy to `destinations`, the primary
    /// first, in the file and in the copy the runner holds.
    private func deploy(_ made: AssistFixture.Made, to destinations: [String]) throws {
        _ = try RollOverFromTheMenuTests.deployingTo(
            destinations[0], made.course, alsoTo: destinations.count > 1 ? destinations[1] : nil
        )
        try made.course.configuration.reloadFromDisk(url: made.course.configFileURL)
    }

    /// Where the record a case names is kept.
    private func place(of record: String, in course: Course) throws -> URL {
        if record == "legacyNetlify" {
            return DeployCommand.legacyMarkerURL(forSection: 1, in: course)
        }
        return try XCTUnwrap(DeployCommand.firstDeployMarkerURL(forSection: 1, in: course, destinationType: record), record)
    }

    /// Leaves exactly `records` on disk for the section.
    private func leaveOnly(_ records: [String], in made: AssistFixture.Made) throws {
        try FileManager.default.removeItem(at: made.root.appendingPathComponent(UndoRolloverStepTests.markerPath))
        for record in records {
            let url: URL = try place(of: record, in: made.course)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try lastYear.write(to: url, atomically: true, encoding: .utf8)
        }
    }

    private func roll(
        _ made: AssistFixture.Made, _ surface: AssistToolRunner.Surface, website: String?, planning: Bool = false
    ) async -> AssistToolOutcome {
        if surface == .menu {
            return await made.runner.run(
                call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: website ?? "same", planning: planning)
            )
        }
        var arguments: [String: Any] = ["rollover": "yes"]
        if let website {
            arguments["website"] = website
        }
        return await AssistFixture.run(planning ? "plan_re_date_classes" : "re_date_classes", with: arguments, on: made.runner)
    }

    // MARK: - A host the course no longer deploys to (#960)

    /// Every case of `recordsThatCount`: whether the record counts, which
    /// records "same" sets aside from each surface, and that Undo puts every
    /// one back.
    func testWhichRecordsCountAndGoIsTheContracts() async throws {
        let cases: [[String: Any]] = try block("recordsThatCount").cases
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        for contractCase in cases {
            for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
                let why: String = "\(surface): " + (try XCTUnwrap(contractCase["why"] as? String))
                rollovers.freshList()
                let made: AssistFixture.Made = try rollovers.section(surface: surface)
                defer {
                    try? FileManager.default.removeItem(at: made.root)
                }
                let records: [String] = try XCTUnwrap(contractCase["records"] as? [String], why)
                let goes: [String] = try XCTUnwrap(contractCase["setAsideOnSame"] as? [String], why)
                try deploy(made, to: try XCTUnwrap(contractCase["destinations"] as? [String], why))
                try leaveOnly(records, in: made)
                XCTAssertEqual(
                    DeployCommand.sectionIsPinned(forSection: 1, in: made.course), contractCase["sectionIsPinned"] as? Bool, why
                )
                let said: AssistToolOutcome = await roll(made, surface, website: "same")
                for record in records {
                    let stays: Bool = FileManager.default.fileExists(atPath: try place(of: record, in: made.course).path)
                    XCTAssertEqual(stays, !goes.contains(record), "\(why) \(record): \(said.summary)")
                }
                if surface == .mcp {
                    // An outside assistant's undo is its own list (#959).
                    _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
                } else {
                    XCTAssertEqual(try rollovers.journal().read().records.count, 1, "one rollover, one step: \(why)")
                    XCTAssertEqual(
                        rollovers.journal().undoNewest(resolveRoot: { _ in made.root }), .undone(seq: 1, leftApart: []), why
                    )
                }
                for record in records {
                    // The older record is brought into the course's folder
                    // before the step, so Undo puts it back there.
                    let back: URL = try place(of: record == "legacyNetlify" && goes.contains(record) ? "netlify" : record, in: made.course)
                    XCTAssertEqual(try? String(contentsOf: back, encoding: .utf8), lastYear, "back: \(why) \(record)")
                }
            }
        }
    }

    /// The invariant "same" is for: last year on Netlify, this year in a
    /// folder, Netlify added back in the spring. The deploy then has no
    /// record to go on with, so it asks, and last year's website stays.
    func testAddingTheOldHostBackNeverReplacesLastYearsWebsite() async throws {
        for datesAlreadyRight in [false, true] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            if datesAlreadyRight {
                _ = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            }
            try deploy(made, to: ["local_folder"])
            let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
                forSection: 1, in: made.course, today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
            )
            XCTAssertEqual(choice.website, .deploysToAFolder)
            XCTAssertEqual(choice.websiteSent, "same")
            let said: AssistToolOutcome = await roll(made, .menu, website: choice.websiteSent)
            XCTAssertTrue(said.summary.contains(try sentence("rolloverDeploysToAFolderFromTheMenu")), said.summary)
            try deploy(made, to: ["local_folder", "netlify"])
            XCTAssertFalse(DeployCommand.hasDeployedBefore(section: 1, in: made.course, destinationType: "netlify"))
            XCTAssertNil(DeployCommand.netlifySiteADeployGoesOnWith(forSection: 1, in: made.course))
            XCTAssertEqual(rollovers.keptMarkers(in: made).count, 1, "kept, so last year's website can be gone back to")
        }
    }

    /// Moved from Netlify to Cloudflare: the sheet asks nothing and sends
    /// "new"; the old record goes with the rest, and one that cannot be read
    /// is not said to tie the section to a website.
    func testACourseThatMovedToCloudflareIsNotOfferedLastYearsNetlifyWebsite() async throws {
        for readable in [true, false] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            let marker: URL = made.root.appendingPathComponent(UndoRolloverStepTests.markerPath)
            defer {
                try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
                try? FileManager.default.removeItem(at: made.root)
            }
            try deploy(made, to: ["cloudflare_pages"])
            if !readable {
                try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
            }
            let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
                forSection: 1, in: made.course, today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
            )
            XCTAssertEqual(choice.website, .notDeployedYet)
            XCTAssertEqual(choice.websiteSent, "new")
            let said: AssistToolOutcome = await roll(made, .menu, website: "new")
            if readable {
                XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), "set aside with the rest")
                XCTAssertEqual(rollovers.keptMarkers(in: made).count, 1)
            } else {
                XCTAssertTrue(said.summary.contains(try sentence("menuRollOverNotDeployedYet")), said.summary)
            }
        }
    }

    /// An older Netlify record that cannot be read never stops the rollover
    /// of a course that is not on Netlify, on either answer.
    func testAnUnreadableOlderRecordOfAHostNotInUseNeverStopsTheRollover() async throws {
        for website in ["new", "same"] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            try deploy(made, to: ["cloudflare_pages"])
            try leaveOnly(["legacyNetlify"], in: made)
            let legacy: URL = DeployCommand.legacyMarkerURL(forSection: 1, in: made.course)
            defer {
                try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: legacy.path)
                try? FileManager.default.removeItem(at: made.root)
            }
            try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: legacy.path)
            let said: AssistToolOutcome = await roll(made, .menu, website: website)
            XCTAssertEqual(rollovers.fragmentsSetAside(in: made), 1, "rolled over: \(said.summary)")
            XCTAssertFalse(said.summary.contains(".netlify_site"), said.summary)
        }
    }

    /// Every case of `recordsThatCount.whenARecordCannotGo`, from each
    /// surface: one that cannot be read is left and the section rolls over;
    /// a locked one stops the rollover, and nothing is changed.
    func testARecordOfAHostNotInUseThatCannotGoIsTheContracts() async throws {
        let rule: [String: Any] = try block("recordsThatCount").rule
        let cases: [[String: Any]] = try XCTUnwrap(rule["whenARecordCannotGo"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        for contractCase in cases {
            for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
                let why: String = "\(surface): " + (try XCTUnwrap(contractCase["why"] as? String))
                rollovers.freshList()
                let made: AssistFixture.Made = try rollovers.section(surface: surface)
                let record: String = try XCTUnwrap(contractCase["record"] as? String, why)
                try deploy(made, to: try XCTUnwrap(contractCase["destinations"] as? [String], why))
                try leaveOnly([record], in: made)
                let marker: URL = try place(of: record, in: made.course)
                defer {
                    try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: marker.path)
                    try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
                    try? FileManager.default.removeItem(at: made.root)
                }
                if contractCase["state"] as? String == "locked" {
                    try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: marker.path)
                } else {
                    try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
                }
                let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
                let said: AssistToolOutcome = await roll(made, surface, website: contractCase["website"] as? String)
                let rollsOver: Bool = try XCTUnwrap(contractCase["rollsOver"] as? Bool, why)
                XCTAssertTrue(FileManager.default.fileExists(atPath: marker.path), "\(why): \(said.summary)")
                XCTAssertEqual(rollovers.fragmentsSetAside(in: made), rollsOver ? 1 : 0, "\(why): \(said.summary)")
                XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made) != page, rollsOver, why)
                XCTAssertEqual(said.summary.hasPrefix("Nothing was changed"), !rollsOver, "\(why): \(said.summary)")
            }
        }
    }

    /// Every case of `theAssistantsWindow`, from the window and for an
    /// outside assistant: the reply, and the plan's line where the dates are
    /// already right.
    func testWhatTheAssistantSaysIsTheContracts() async throws {
        let cases: [[String: Any]] = try block("theAssistantsWindow").cases
        XCTAssertGreaterThanOrEqual(cases.count, 12)
        for contractCase in cases {
            for surface in [AssistToolRunner.Surface.local, .mcp] {
                let why: String = "\(surface): " + (try XCTUnwrap(contractCase["why"] as? String))
                rollovers.freshList()
                let made: AssistFixture.Made = try rollovers.section(surface: surface)
                defer {
                    try? FileManager.default.removeItem(at: made.root)
                }
                let destinations: [String] = try XCTUnwrap(contractCase["destinations"] as? [String], why)
                let records: [String] = try XCTUnwrap(contractCase["records"] as? [String], why)
                let answer: String? = contractCase["answer"] as? String
                let expected: String = try sentence(try XCTUnwrap(contractCase["says"] as? String, why))
                try deploy(made, to: destinations)
                try leaveOnly(records, in: made)
                let said: AssistToolOutcome = await roll(made, surface, website: answer)
                XCTAssertTrue(said.summary.contains(expected), "\(why) said: \(said.summary)")
                for key in ["rolloverKeptTheSameWebsite", "rolloverWebsiteQuestion", "rolloverWebsiteNotDecided"] {
                    let belongs: Bool = destinations == ["netlify"] && records == ["netlify"]
                    if !belongs {
                        XCTAssertFalse(said.summary.contains(try sentence(key)), "\(why) said: \(said.summary)")
                    }
                }
                // The dates are right by now: the plan's line.
                if let planLine = contractCase["planLine"] as? String {
                    let plan: AssistToolOutcome = await roll(made, surface, website: answer, planning: true)
                    XCTAssertTrue(plan.isPlan, "\(why) plan: \(plan.summary)")
                    XCTAssertTrue(plan.forTheCard.contains(try sentence(planLine)), "\(why) plan: \(plan.forTheCard)")
                }
            }
        }
    }

    // MARK: - Last year's published-pages record (#958)

    /// Every case of `whenTheRecordCannotBeUpdated`: the whole reply is the
    /// ruled sentence, from each surface, whether or not a date changes, and
    /// nothing of the course's folder is changed.
    func testARecordThatCannotBeUpdatedStopsTheRolloverInPlainWords() async throws {
        let (rule, cases) = try block("whenTheRecordCannotBeUpdated")
        let named: String = try XCTUnwrap(rule["says"] as? String)
        let expected: String = try sentence(named.replacingOccurrences(of: "wording.", with: ""))
        XCTAssertGreaterThanOrEqual(cases.count, 2)
        for contractCase in cases {
            let locked: String = try XCTUnwrap(contractCase["locked"] as? String)
            for surface in [AssistToolRunner.Surface.menu, .local, .mcp] {
                for datesAlreadyRight in [false, true] {
                    let why: String = "\(locked), \(surface), dates already right: \(datesAlreadyRight)"
                    rollovers.freshList()
                    let made: AssistFixture.Made = try rollovers.section(surface: surface)
                    if datesAlreadyRight {
                        _ = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
                    }
                    let fragment: URL = made.root.appendingPathComponent(UndoRolloverStepTests.fragmentPath)
                    let held: URL = locked == "aFileOfTheRecord" ? fragment : fragment.deletingLastPathComponent()
                    defer {
                        try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: held.path)
                        try? FileManager.default.removeItem(at: made.root)
                    }
                    try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: held.path)
                    let page: String? = rollovers.text(UndoRolloverStepTests.pagePath, in: made)
                    let said: AssistToolOutcome = await roll(made, surface, website: "new")
                    XCTAssertEqual(said.summary, expected, why)
                    XCTAssertEqual(said.detail, expected, why)
                    XCTAssertEqual(rollovers.text(UndoRolloverStepTests.pagePath, in: made), page, why)
                    XCTAssertEqual(rollovers.text(UndoRolloverStepTests.markerPath, in: made), UndoRolloverStepTests.lastYear, why)
                    XCTAssertEqual(rollovers.fragmentsSetAside(in: made), 0, why)
                    XCTAssertTrue(FileManager.default.fileExists(atPath: fragment.path), why)
                }
            }
        }
    }
}
