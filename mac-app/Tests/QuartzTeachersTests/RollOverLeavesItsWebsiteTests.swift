import XCTest
@testable import QuartzTeachers

/// What a rollover onto a new website leaves behind, and which records say
/// there is a website to leave: the section's own address goes with the
/// website it was for (#957), and a record of a host the course no longer
/// deploys to counts as no record (#960). Also what a fragment of last
/// year's published-pages record that cannot be moved does today (#958).
@MainActor
final class RollOverLeavesItsWebsiteTests: XCTestCase {

    // MARK: - Stored properties

    /// The rollover's own fixture: a section on a Netlify website, with a
    /// list of its own.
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

    /// Writes `values` into the course's settings file, beside what it holds.
    private func write(_ values: [String: Any], into course: Course) throws {
        var held: [String: Any] = try settings(of: course)
        for (key, value) in values {
            held[key] = value
        }
        try JSONSerialization.data(withJSONObject: held, options: [.prettyPrinted]).write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
    }

    private func settings(of course: Course) throws -> [String: Any] {
        return try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: course.configFileURL)) as? [String: Any]
        )
    }

    /// Whether two `custom_domains` values are the same, nil being absent.
    private func assertDomains(_ found: Any?, _ expected: Any?, _ why: String) {
        XCTAssertEqual(found as? NSDictionary, expected as? NSDictionary, why)
    }

    private let addresses: [String: Any] = [
        "sections": [
            "section1": ["netlify": "ics3u.school.ca", "cloudflare_pages": "cf.school.ca"],
            "section2": ["netlify": "two.school.ca"],
        ],
    ]

    // MARK: - The section's own address (#957)

    /// Every case of `file-formats.json` → `customDomainSetAside`.
    func testWhichAddressesAreSetAsideIsTheContracts() throws {
        let rule: [String: Any] = try FileFormatsContractTests.section("customDomainSetAside")
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 10)
        for contractCase in cases {
            let name: String = try XCTUnwrap(contractCase["name"] as? String)
            let after: [String: Any] = CourseConfiguration.settingTheAddressesAside(
                in: try XCTUnwrap(contractCase["config"] as? [String: Any], name),
                forSection: 1,
                websitesLeft: try XCTUnwrap(contractCase["websitesLeft"] as? [String], name)
            )
            assertDomains(after["custom_domains"], contractCase["expect"], name)
        }
    }

    /// From the menu, the window and an outside assistant: a new website
    /// takes the address of the website it leaves out of the settings, in
    /// the rollover's one step, and Edit ▸ Undo puts the settings back byte
    /// for byte. The Cloudflare address, whose website was never made, stays.
    func testANewWebsiteSetsTheSectionsAddressAsideAndUndoPutsItBack() async throws {
        for surface in [AssistToolRunner.Surface.menu, AssistToolRunner.Surface.local] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: surface)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            try write(["custom_domains": addresses], into: made.course)
            let before: Data = try Data(contentsOf: made.course.configFileURL)
            let said: AssistToolOutcome = await rollovers.rollOver(made, surface: surface)
            assertDomains(try settings(of: made.course)["custom_domains"], [
                "sections": [
                    "section1": ["cloudflare_pages": "cf.school.ca"],
                    "section2": ["netlify": "two.school.ca"],
                ],
                "set_aside": ["section1": ["netlify": "ics3u.school.ca"]],
            ], said.summary)
            let fold: UndoFold = try rollovers.journal().read()
            XCTAssertEqual(fold.records.count, 1, "one rollover, one step")
            XCTAssertEqual(rollovers.journal().undoNewest(resolveRoot: { _ in made.root }), .undone(seq: 1, leftApart: []))
            XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), before)
        }
    }

    /// The same when the dates are already right, which has its own path.
    func testTheAddressIsSetAsideWhenNoDateChanges() async throws {
        for surface in [AssistToolRunner.Surface.menu, AssistToolRunner.Surface.local] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: surface)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            _ = await AssistFixture.run("re_date_classes", with: [:], on: made.runner)
            try write(["custom_domains": addresses], into: made.course)
            _ = await rollovers.rollOver(made, surface: surface)
            XCTAssertEqual(
                made.course.configuration.customDomain(forSection: 1, destinationType: "netlify"), "",
                "this copy of the settings follows the file"
            )
            let written: CourseConfiguration = try CourseConfiguration(contentsOf: made.course.configFileURL)
            XCTAssertEqual(written.customDomain(forSection: 1, destinationType: "netlify"), "")
            XCTAssertEqual(written.customDomain(forSection: 2, destinationType: "netlify"), "two.school.ca")
        }
    }

    /// An outside assistant's own undo (`undo_last_change`) puts it back too.
    func testAnOutsideAssistantsUndoPutsTheAddressBack() async throws {
        let made: AssistFixture.Made = try rollovers.section(surface: .mcp)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try write(["custom_domains": addresses], into: made.course)
        let before: Data = try Data(contentsOf: made.course.configFileURL)
        _ = await rollovers.rollOver(made, surface: .mcp)
        XCTAssertNotEqual(try Data(contentsOf: made.course.configFileURL), before)
        _ = await AssistFixture.run("undo_last_change", with: [:], on: made.runner)
        XCTAssertEqual(try Data(contentsOf: made.course.configFileURL), before)
        XCTAssertNotNil(rollovers.text(UndoRolloverStepTests.markerPath, in: made), "with last year's record")
    }

    /// Keeping the same website keeps its address.
    func testKeepingTheWebsiteKeepsItsAddress() async throws {
        let made: AssistFixture.Made = try rollovers.section(surface: .menu)
        defer {
            try? FileManager.default.removeItem(at: made.root)
        }
        try write(["custom_domains": addresses], into: made.course)
        _ = await made.runner.run(call: SectionVerbs.rollOver(course: "ICS3U", section: 1, website: "same", planning: false))
        assertDomains(try settings(of: made.course)["custom_domains"], addresses, "kept")
    }

    // MARK: - A host the course no longer deploys to (#960)

    /// Every case of `rollOverSheet.recordsThatCount`.
    func testWhichRecordsCountIsTheContracts() throws {
        let section: [String: Any] = try SubjectMenuRulesTests.section()
        let sheet: [String: Any] = try XCTUnwrap(section["rollOverSheet"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(sheet["recordsThatCount"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for contractCase in cases {
            let why: String = try XCTUnwrap(contractCase["why"] as? String)
            let made = try AssistFixture.makeRunner(hasDeployedBefore: false, surface: .menu)
            defer {
                try? FileManager.default.removeItem(at: made.root)
            }
            let destinations: [String] = try XCTUnwrap(contractCase["destinations"] as? [String], why)
            let course: Course = try RollOverFromTheMenuTests.deployingTo(
                destinations[0], made.course, alsoTo: destinations.count > 1 ? destinations[1] : nil
            )
            for record in try XCTUnwrap(contractCase["records"] as? [String], why) {
                if record == "legacyNetlify" {
                    try RollOverFromTheMenuTests.writeLegacyMarker(in: course)
                    continue
                }
                let marker: URL = try XCTUnwrap(
                    DeployCommand.firstDeployMarkerURL(forSection: 1, in: course, destinationType: record), why
                )
                try FileManager.default.createDirectory(at: marker.deletingLastPathComponent(), withIntermediateDirectories: true)
                try "{\"id\": \"last-year\", \"name\": \"last-year\"}".write(to: marker, atomically: true, encoding: .utf8)
            }
            XCTAssertEqual(
                DeployCommand.sectionIsPinned(forSection: 1, in: course), contractCase["sectionIsPinned"] as? Bool, why
            )
        }
    }

    /// Moved from Netlify to Cloudflare: the sheet asks nothing and sends
    /// "new"; the old record is set aside with the rest, and one that cannot
    /// be read is not said to tie the section to a website.
    func testACourseThatMovedToCloudflareIsNotOfferedLastYearsNetlifyWebsite() async throws {
        for readable in [true, false] {
            rollovers.freshList()
            let made: AssistFixture.Made = try rollovers.section(surface: .menu)
            let marker: URL = made.root.appendingPathComponent(UndoRolloverStepTests.markerPath)
            defer {
                try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: marker.path)
                try? FileManager.default.removeItem(at: made.root)
            }
            try write(["deploy_target": "cloudflare_pages"], into: made.course)
            if !readable {
                try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: marker.path)
            }
            let choice: RollOverFromTheMenu.Choice = RollOverFromTheMenu.choice(
                forSection: 1, in: made.course, today: try XCTUnwrap(CalendarDay(text: "2026-09-08"))
            )
            XCTAssertEqual(choice.website, .notDeployedYet)
            XCTAssertEqual(choice.websiteSent, "new")
            let said: AssistToolOutcome = await rollovers.rollOver(made, surface: .menu)
            XCTAssertFalse(said.summary.contains(AssistWording.rolloverKeptTheSameWebsite), said.summary)
            if readable {
                XCTAssertFalse(FileManager.default.fileExists(atPath: marker.path), "set aside with the rest")
                XCTAssertEqual(rollovers.keptMarkers(in: made).count, 1)
            } else {
                XCTAssertTrue(said.summary.contains(AssistWording.menuRollOverNotDeployedYet), said.summary)
            }
        }
    }

    // MARK: - Last year's published-pages record (#958)

    /// A LOCKED fragment is never skipped: the rollover is one step, so it is
    /// refused whole and nothing is changed (since #899 U3b). A fragment that
    /// cannot be read is skipped, and is not counted while it cannot be.
    func testAFragmentThatCannotBeMovedNeverLeavesLastYearsPagesCounted() async throws {
        let locked: AssistFixture.Made = try rollovers.section(surface: .menu)
        let fragment: URL = locked.root.appendingPathComponent(UndoRolloverStepTests.fragmentPath)
        defer {
            try? FileManager.default.setAttributes([.immutable: false], ofItemAtPath: fragment.path)
            try? FileManager.default.removeItem(at: locked.root)
        }
        try FileManager.default.setAttributes([.immutable: true], ofItemAtPath: fragment.path)
        let settingsBefore: Data = try Data(contentsOf: locked.course.configFileURL)
        let refused: AssistToolOutcome = await rollovers.rollOver(locked, surface: .menu)
        XCTAssertNotNil(rollovers.text(UndoRolloverStepTests.markerPath, in: locked), refused.summary)
        XCTAssertEqual(rollovers.fragmentsSetAside(in: locked), 0)
        XCTAssertEqual(try Data(contentsOf: locked.course.configFileURL), settingsBefore)

        rollovers.freshList()
        let unreadable: AssistFixture.Made = try rollovers.section(surface: .menu)
        let closed: URL = unreadable.root.appendingPathComponent(UndoRolloverStepTests.fragmentPath)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o644], ofItemAtPath: closed.path)
            try? FileManager.default.removeItem(at: unreadable.root)
        }
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: closed.path)
        let made: AssistToolOutcome = await rollovers.rollOver(unreadable, surface: .menu)
        XCTAssertNil(rollovers.text(UndoRolloverStepTests.markerPath, in: unreadable), made.summary)
        XCTAssertEqual(PublishedPagesRecord.places(courseDirectory: unreadable.course.directoryURL, section: 1), [])
    }
}
