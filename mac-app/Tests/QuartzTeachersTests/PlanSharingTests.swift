import XCTest
@testable import QuartzTeachers

/// Sharing a course's unit plans (#709): the share bar's rules, its words,
/// the launcher's arguments and the trail, every one from the contract
/// (contracts/shared-rules.json → unitPlanning.share; app-rules.json →
/// deployArguments.planShareCases; activityTrail.mustRecord). The shared
/// Python's half is scripts/test_unit_plan_site.py, test_share_plan.py and
/// test_deploy_sh_plans.py.
@MainActor
final class PlanSharingTests: XCTestCase {

    // MARK: - Stored properties

    private var previousStore: ProblemReportStore = ActivityTrail.store
    private var scratchFolderURL: URL = FileManager.default.temporaryDirectory

    // MARK: - Set up and tear down

    override func setUpWithError() throws {
        scratchFolderURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plan-sharing-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: scratchFolderURL, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: scratchFolderURL.appendingPathComponent("trail"))
    }

    override func tearDownWithError() throws {
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: scratchFolderURL)
    }

    // MARK: - Functions

    private static func contract(_ name: String) throws -> [String: Any] {
        let contracts: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts", isDirectory: true)
        let data: Data = try Data(contentsOf: contracts.appendingPathComponent(name + ".json"))
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private static func share() throws -> [String: Any] {
        let planning: [String: Any] = try XCTUnwrap(try contract("shared-rules")["unitPlanning"] as? [String: Any])
        return try XCTUnwrap(planning["share"] as? [String: Any])
    }

    private static func cases(_ key: String) throws -> [[String: Any]] {
        let section: [String: Any] = try XCTUnwrap(try share()[key] as? [String: Any])
        return try XCTUnwrap(section["cases"] as? [[String: Any]])
    }

    /// A case's `marker`: true, false, or JSON null.
    private static func markerValue(_ testCase: [String: Any]) -> Bool? {
        return testCase["marker"] as? Bool
    }

    private func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    // MARK: - Tests: the contract's words and cases

    /// One answer key is said as one, several with their number (ruling
    /// 211.F6).
    func testOneAnswerKeyIsSaidAsOne() {
        XCTAssertEqual(PlanSharingWording.answerKeysLeftOutLine(count: 1), PlanSharingWording.answerKeysLeftOutOne)
        XCTAssertTrue(PlanSharingWording.answerKeysLeftOutLine(count: 2).hasPrefix("2 answer keys left out."))
        XCTAssertEqual(PlanSharingWording.answerKeysRow(count: 1), PlanSharingWording.answerKeysRowValueOne)
        XCTAssertEqual(PlanSharingWording.answerKeysRow(count: 3), "Includes 3 answer keys")
    }

    func testEveryWordIsTheContractsOwn() throws {
        let words: [String: String] = try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
        XCTAssertEqual(Set(words.keys), Set(PlanSharingWording.byKey.keys))
        for (key, value) in PlanSharingWording.byKey {
            XCTAssertEqual(words[key], value, key)
        }
    }

    func testTheWordsNameNoMachinery() {
        for (key, value) in PlanSharingWording.byKey {
            if key == "netlifyTeacher" {
                // The one sentence that names the Cloudflare token the
                // launcher asks for, as the deploy sheet's own steps do.
                continue
            }
            for word in ["token", "worker", " api", "script", "container", "docker"] {
                XCTAssertFalse(value.lowercased().contains(word), "\(key) says \(word)")
            }
        }
    }

    func testEveryModeCase() throws {
        for testCase in try PlanSharingTests.cases("modeCases") {
            let flag: String? = testCase["flag"] as? String
            XCTAssertEqual(
                PlanSharing.isProtected(markerAskedForProtection: PlanSharingTests.markerValue(testCase), flag: flag),
                testCase["protected"] as? Bool,
                "\(testCase)"
            )
        }
    }

    func testEveryWarningCase() throws {
        for testCase in try PlanSharingTests.cases("warningCases") {
            let choice: PlanSharing.Choice = try XCTUnwrap(PlanSharing.Choice(rawValue: try XCTUnwrap(testCase["choice"] as? String)))
            XCTAssertEqual(
                PlanSharing.warns(markerAskedForProtection: PlanSharingTests.markerValue(testCase), choice: choice),
                testCase["warn"] as? Bool,
                "\(testCase)"
            )
        }
    }

    func testEveryPlanShareArgumentCase() throws {
        let deployArguments: [String: Any] = try XCTUnwrap(try PlanSharingTests.contract("app-rules")["deployArguments"] as? [String: Any])
        let section: [String: Any] = try XCTUnwrap(deployArguments["planShareCases"] as? [String: Any])
        let planCases: [[String: Any]] = try XCTUnwrap(section["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(planCases.count, 8)
        for testCase in planCases {
            let choice: PlanSharing.Choice = try XCTUnwrap(PlanSharing.Choice(rawValue: try XCTUnwrap(testCase["choice"] as? String)))
            let arguments: [String] = PlanSharing.arguments(
                courseCode: try XCTUnwrap(testCase["course"] as? String),
                choice: choice,
                includeAnswerKeys: testCase["includeAnswerKeys"] as? Bool ?? false,
                year: testCase["year"] as? Int,
                cloudflareAccountID: testCase["account"] as? String ?? ""
            )
            XCTAssertEqual(arguments, testCase["expect"] as? [String], "\(testCase)")
        }
    }

    func testTheArgumentsNeverCarryAPassword() {
        for choice in PlanSharing.Choice.allCases {
            let arguments: [String] = PlanSharing.arguments(
                courseCode: "SNC2D", choice: choice, includeAnswerKeys: true, year: 2026, cloudflareAccountID: ""
            )
            for argument in arguments {
                XCTAssertFalse(argument.contains(":"), "an argument shaped like username:password")
            }
        }
    }

    // MARK: - Tests: the markers

    /// unitPlanning.share.barCases: the bar never says more than the site
    /// does (review H1), and says when an older copy may still answer (M2).
    func testEveryBarCase() throws {
        for testCase in try PlanSharingTests.cases("barCases") {
            var marker: PlanSharing.Marker?
            if let object = testCase["marker"] as? [String: Any] {
                let data: Data = try JSONSerialization.data(withJSONObject: object)
                marker = PlanSharing.marker(from: data, year: 2026)
            }
            var before: PlanShareBefore?
            if let phase = testCase["before"] as? String {
                before = PlanShareBefore.from(Data("{\"phase\": \"\(phase)\"}".utf8))
                XCTAssertNotNil(before, phase)
            }
            XCTAssertEqual(PlanSharing.barStatus(for: marker, before: before).rawValue, testCase["bar"] as? String, "\(testCase)")
            // A share still to be put back has a row of its own
            // (`PlanShareBar.notPutBackRow`), with no line about older copies.
            let showsOldCopies: Bool = before?.phase != .sending && PlanSharing.showsOldCopies(marker)
            XCTAssertEqual(showsOldCopies, testCase["oldCopiesLine"] as? Bool, "\(testCase)")
        }
    }

    static func marker(_ json: String) throws -> PlanSharing.Marker {
        return try XCTUnwrap(PlanSharing.marker(from: Data(json.utf8), year: 2026))
    }

    /// The marker of a protected share whose older copy still opened.
    static let stillOpenMarker: String = """
        {"address": "https://x.pages.dev/", "state": "sending", "asked": "protected", "protected": false,
         "oldCopies": 1, "newPasswordWaiting": true,
         "stillOpen": ["https://abcd1234.x.pages.dev/"], "notSeenClosed": ["https://abcd1234.x.pages.dev/"]}
        """

    /// #1087, drawing 14: the banner's words and what its Try Again does.
    func testTheBannerWaitsThenSaysWhatIsStillOpen() throws {
        let words: [String: String] = try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
        let shared: PlanSharing.Marker = try PlanSharingTests.marker(
            #"{"address": "https://x.pages.dev/", "state": "shared", "asked": "protected", "protected": true}"#
        )
        XCTAssertNil(PlanSharing.notice(for: shared, isStoppingNow: false, isEarlierYear: false))
        XCTAssertEqual(
            PlanSharing.notice(for: shared, isStoppingNow: true, isEarlierYear: false),
            PlanSharing.Notice(
                title: try XCTUnwrap(words["stoppingTitle"]), lines: [try XCTUnwrap(words["stoppingMessage"])],
                tryAgain: nil, isCaution: false
            )
        )
        let stopping: PlanSharing.Marker = try PlanSharingTests.marker("""
            {"address": "https://x.pages.dev/", "state": "stopping", "asked": "open", "protected": false,
             "stillOpen": ["https://x.pages.dev/"]}
            """)
        for isEarlierYear in [false, true] {
            XCTAssertEqual(
                PlanSharing.notice(for: stopping, isStoppingNow: false, isEarlierYear: isEarlierYear),
                PlanSharing.Notice(
                    title: try XCTUnwrap(words["stopUnconfirmedTitle"]),
                    lines: [
                        try XCTUnwrap(words["stopUnconfirmedMessage"]), try XCTUnwrap(words["stopUnconfirmedAdvice"]),
                    ],
                    tryAgain: .stop, isCaution: true
                )
            )
        }
        XCTAssertEqual(
            PlanSharing.notice(
                for: try PlanSharingTests.marker(PlanSharingTests.stillOpenMarker),
                isStoppingNow: false, isEarlierYear: false
            ),
            PlanSharing.Notice(
                title: try XCTUnwrap(words["stillOpenTitle"]),
                lines: [try XCTUnwrap(words["stillOpenMessage"]), try XCTUnwrap(words["stillOpenAdvice"])],
                tryAgain: .shareAgain, isCaution: true
            )
        )
    }

    /// "But the address still opens" is said only when it was seen open
    /// (review M3 of #1087): offline, and after a Cancel, Plantoir does not know.
    func testAStopThatCouldNotBeCheckedNeverSaysTheAddressOpens() throws {
        let words: [String: String] = try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
        let notChecked: PlanSharing.Marker = try PlanSharingTests.marker(
            #"{"address": "https://x.pages.dev/", "state": "stopping", "asked": "open", "protected": false}"#
        )
        XCTAssertEqual(
            PlanSharing.notice(for: notChecked, isStoppingNow: false, isEarlierYear: false),
            PlanSharing.Notice(
                title: try XCTUnwrap(words["stopUnconfirmedTitle"]),
                lines: [try XCTUnwrap(words["stopNotCheckedMessage"]), try XCTUnwrap(words["stopUnconfirmedAdvice"])],
                tryAgain: .stop, isCaution: true
            )
        )
    }

    /// No banner names a button it does not have (review M4 of #1087).
    func testAnEarlierYearsBannerNamesNoTryAgain() throws {
        let words: [String: String] = try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
        let notice: PlanSharing.Notice = try XCTUnwrap(PlanSharing.notice(
            for: try PlanSharingTests.marker(PlanSharingTests.stillOpenMarker),
            isStoppingNow: false, isEarlierYear: true
        ))
        XCTAssertNil(notice.tryAgain)
        XCTAssertTrue(notice.isCaution)
        XCTAssertEqual(notice.lines.last, try XCTUnwrap(words["stillOpenAdvice"]))
        for line in notice.lines {
            XCTAssertFalse(line.contains(PlanSharingWording.tryAgain), line)
        }
    }

    /// A banner hides neither the older copy's line nor the waiting
    /// password's (review M5 of #1087).
    func testABannerKeepsTheLinesUnderIt() throws {
        let marker: PlanSharing.Marker = try PlanSharingTests.marker(PlanSharingTests.stillOpenMarker)
        XCTAssertEqual(
            PlanSharing.furtherLines(for: marker, isStoppingNow: false), [.newPasswordNotInUse, .oldCopyStillThere]
        )
        XCTAssertEqual(PlanSharing.furtherLines(for: marker, isStoppingNow: true), [])
        let bar: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareBar.swift")
        XCTAssertNotNil(
            bar.range(of: "            plainStatusLines(marker)\n        }\n        ForEach(furtherLines(for: marker)"),
            "the lines are drawn after the banner or the status, whichever is shown"
        )
    }

    /// unitPlanning.share.courseRowMark: the warning beside the course.
    func testEveryCourseRowMarkCase() throws {
        let jsonByBar: [String: String] = [
            "stopping": #"{"address": "https://x.pages.dev/", "state": "stopping", "asked": "open", "stillOpen": ["https://x.pages.dev/"]}"#,
            "stopNotChecked": #"{"address": "https://x.pages.dev/", "state": "stopping", "asked": "open"}"#,
            "stillOpen": PlanSharingTests.stillOpenMarker,
            "protected": #"{"address": "https://x.pages.dev/", "state": "shared", "asked": "protected", "protected": true}"#,
            "unfinished": #"{"address": "https://x.pages.dev/", "state": "sending", "asked": "open"}"#,
            "open": #"{"address": "https://x.pages.dev/", "state": "shared", "asked": "open"}"#,
        ]
        let watcher: PlanShareWatcher = PlanShareWatcher()
        for (number, testCase) in try PlanSharingTests.cases("courseRowMark").enumerated() {
            let folder: URL = scratchFolderURL.appendingPathComponent("case\(number)/SNC2D", isDirectory: true)
            let markers: [String: String] = try XCTUnwrap(testCase["markers"] as? [String: String])
            for (year, bar) in markers {
                let markerURL: URL = PlanSharing.markerURL(courseDirectory: folder, year: try XCTUnwrap(Int(year)))
                try FileManager.default.createDirectory(
                    at: markerURL.deletingLastPathComponent(), withIntermediateDirectories: true
                )
                try XCTUnwrap(jsonByBar[bar]).write(to: markerURL, atomically: true, encoding: .utf8)
            }
            let course: Course = Course(
                code: "SNC2D", directoryURL: folder,
                configuration: CourseConfiguration(values: ["course_code": "SNC2D"], lastSavedData: Data())
            )
            watcher.read(course)
            var expected: String?
            if let year = testCase["year"] as? String {
                expected = PlanSharingWording.courseRowMark.replacingOccurrences(of: "{year}", with: year)
            }
            XCTAssertEqual(watcher.courseRowMark(for: course), expected, "\(testCase)")
        }
    }

    func testTheCourseRowWearsTheSectionRowsWarning() throws {
        let sidebar: String = try AccessibilityNamesTests.source("Views/SidebarView.swift")
        XCTAssertTrue(sidebar.contains("plansStillOpen: PlanShareWatcher.shared.courseRowMark(for: course)"))
        XCTAssertTrue(sidebar.contains("""
                            SectionRowWarningBadge()
                                .help(plansStillOpen)
                                .accessibilityLabel(Text(plansStillOpen))
        """))
    }

    /// unitPlanning.share.stillOpenSheet: the notice's own words, and
    /// nothing for a run that failed some other way.
    func testTheSheetSaysTheNoticeAndNotThatSomethingWentWrong() throws {
        let words: [String: String] = try XCTUnwrap(try PlanSharingTests.share()["words"] as? [String: String])
        let stopping: PlanSharing.Marker = try PlanSharingTests.marker(
            #"{"address": "https://x.pages.dev/", "state": "stopping", "asked": "open", "stillOpen": ["https://x.pages.dev/"]}"#
        )
        let afterAStop: PlanSharing.Notice = try XCTUnwrap(PlanSharing.sheetNotice(for: stopping))
        XCTAssertEqual(afterAStop.title, words["stopUnconfirmedTitle"])
        XCTAssertEqual(afterAStop.lines, [
            try XCTUnwrap(words["stopUnconfirmedMessage"]), try XCTUnwrap(words["keepsChecking"]),
        ])
        XCTAssertEqual(afterAStop.tryAgain, .stop)
        let afterAPassword: PlanSharing.Notice = try XCTUnwrap(
            PlanSharing.sheetNotice(for: try PlanSharingTests.marker(PlanSharingTests.stillOpenMarker))
        )
        XCTAssertEqual(afterAPassword.lines, [
            try XCTUnwrap(words["stillOpenMessage"]), try XCTUnwrap(words["stillOpenAdvice"]),
        ])
        XCTAssertEqual(afterAPassword.tryAgain, .shareAgain)

        XCTAssertTrue(PlanSharing.saysAnAddressMayBeOpen(in: "PLANTOIR_PLAN_STOPPED: SNC2D 2026 https://x.pages.dev/ unconfirmed\n"))
        XCTAssertTrue(PlanSharing.saysAnAddressMayBeOpen(in: "PLANTOIR_PLAN_REFUSED: SNC2D stillOpenWithoutPassword\n"))
        for other in ["PLANTOIR_PLAN_STOPPED: SNC2D 2026 https://x.pages.dev/ failed", "PLANTOIR_PLAN_REFUSED: SNC2D cloudflareSaidNo", "unconfirmed"] {
            XCTAssertFalse(PlanSharing.saysAnAddressMayBeOpen(in: other), other)
        }
    }

    /// The sheet's title and buttons for that ending, and only then.
    func testTheSheetIsNamedForTheRunOnlyWhenAnAddressIsStillOpen() throws {
        let planRunner: PlanShareRunner = PlanShareRunner()
        planRunner.year = 2026
        planRunner.choice = .stop
        XCTAssertEqual(planRunner.sheetTitle, PlanSharingWording.consoleSheetTitle)
        planRunner.runner.planStillOpenNotice = PlanSharing.sheetNotice(
            for: try PlanSharingTests.marker(PlanSharingTests.stillOpenMarker)
        )
        XCTAssertEqual(planRunner.sheetTitle, "Stopping Sharing the 2026-27 Unit Plans")
        planRunner.choice = .shareAgain
        XCTAssertEqual(planRunner.sheetTitle, "Sharing the 2026-27 Unit Plans")
        let sheet: String = try AccessibilityNamesTests.source("Views/Planning/PlanShareConsoleSheet.swift")
        XCTAssertTrue(sheet.contains("planRunner.startAgain(choice)"))
        XCTAssertTrue(sheet.contains(".keyboardShortcut(.cancelAction)"))
    }

    /// Every reason `share_plan.py` can print reaches the trail.
    func testAStillOpenShareIsOnTheTrail() {
        let lines = PlanShareReport.lines(in: "PLANTOIR_PLAN_REFUSED: SNC2D stillOpenWithoutPassword\n")
        XCTAssertEqual(lines.count, 1)
        XCTAssertEqual(lines.first?.event, .unitPlanShareRefused)
    }

    func testTheInterruptionCasesNameOnlyBarsTheBarKnows() throws {
        for testCase in try PlanSharingTests.cases("interruptionCases") {
            let bar: String = try XCTUnwrap(testCase["bar"] as? String)
            XCTAssertNotNil(PlanSharing.BarStatus(rawValue: bar), bar)
        }
    }

    func testTheOldCopySentenceIsTheContractsRefusal() throws {
        let refusals: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["refusals"] as? [String: Any])
        XCTAssertEqual(refusals["oldCopyStillThere"] as? String, PlanSharingWording.oldCopyStillThere)
    }

    func testOnlyAYearsOwnMarkerIsRead() {
        XCTAssertEqual(PlanSharing.year(inMarkerName: "plans-2026.json"), 2026)
        XCTAssertNil(PlanSharing.year(inMarkerName: "plans-2026.previous-2026-11-12_101010.json"))
        XCTAssertNil(PlanSharing.year(inMarkerName: "plans-26.json"))
        XCTAssertNil(PlanSharing.year(inMarkerName: "section1.json"))
    }

    func testEveryYearIsReadNewestFirstAndAHalfWrittenMarkerIsNot() throws {
        let course: URL = scratchFolderURL.appendingPathComponent("SNC2D", isDirectory: true)
        let folder: URL = course.appendingPathComponent(".cloudflare_sites", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let whole: String = """
            {"name": "snc2d-plans-2026-27-x-abcd1234", "subdomain": "snc2d-plans-2026-27-x-abcd1234.pages.dev",
             "address": "https://snc2d-plans-2026-27-x-abcd1234.pages.dev/", "year": 2026, "asked": "protected",
             "protected": true, "failClosed": false, "answerKeys": "in", "answerKeysLeftOut": 0,
             "lastShared": "2026-11-12T20:00:00Z", "units": 3, "oldCopies": 0}
            """
        try whole.write(to: folder.appendingPathComponent("plans-2026.json"), atomically: true, encoding: .utf8)
        try whole.replacingOccurrences(of: "2026-27", with: "2025-26")
            .write(to: folder.appendingPathComponent("plans-2025.json"), atomically: true, encoding: .utf8)
        try #"{"name": "x", "subdomain": "x.pages.dev", "year": 2027}"#
            .write(to: folder.appendingPathComponent("plans-2027.json"), atomically: true, encoding: .utf8)
        let markers: [PlanSharing.Marker] = PlanSharing.markers(courseDirectory: course)
        XCTAssertEqual(markers.count, 2)
        XCTAssertEqual(markers.first?.year, 2026)
        XCTAssertEqual(markers.first?.units, 3)
        XCTAssertEqual(markers.first?.yearLabel, "2026-27")
        let first: PlanSharing.Marker = try XCTUnwrap(markers.first)
        XCTAssertEqual(PlanSharing.floodSentence(for: first), PlanSharingWording.floodOpen)
        var closed: PlanSharing.Marker = first
        closed.failClosed = true
        XCTAssertEqual(PlanSharing.floodSentence(for: closed), PlanSharingWording.floodClosed)
        closed.isProtected = false
        XCTAssertNil(PlanSharing.floodSentence(for: closed))
    }

    func testAReferenceCopyMovesEveryYearsMarkerAside() throws {
        let course: URL = scratchFolderURL.appendingPathComponent("SNC2D", isDirectory: true)
        let folder: URL = course.appendingPathComponent(".cloudflare_sites", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try "{}".write(to: folder.appendingPathComponent("plans-2026.json"), atomically: true, encoding: .utf8)
        try "{}".write(to: folder.appendingPathComponent("plans-2025.json"), atomically: true, encoding: .utf8)
        try "{}".write(to: folder.appendingPathComponent("section1.json"), atomically: true, encoding: .utf8)
        XCTAssertEqual(PlanSharing.releasePlanMarkers(courseDirectory: course), 0)
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: folder.path)
        XCTAssertFalse(names.contains("plans-2026.json"))
        XCTAssertFalse(names.contains("plans-2025.json"))
        XCTAssertTrue(names.contains("section1.json"), "a section's marker is releaseSite's, not this")
        XCTAssertEqual(names.count, 3)
        XCTAssertTrue(PlanSharing.markers(courseDirectory: course).isEmpty)
    }

    // MARK: - Tests: the trail

    func testTheThreeEventsAreTheContracts() throws {
        let trail: [String: Any] = try XCTUnwrap(try PlanSharingTests.contract("shared-rules")["activityTrail"] as? [String: Any])
        let required: [[String: Any]] = try XCTUnwrap(trail["mustRecord"] as? [[String: Any]])
        var names: [String] = []
        for entry in required {
            names.append(entry["event"] as? String ?? "")
        }
        for event in [ActivityTrail.Event.unitPlansShared, .unitPlanShareRefused, .unitPlanSharingStopped, .unitPlanPasswordChanged] {
            XCTAssertTrue(names.contains(event.rawValue), event.rawValue)
        }
    }

    /// Through the real runner, as the share sheet runs it: the lines reach
    /// the trail without the address, and never the console.
    func testARunRecordsEachMarkerWithoutTheAddress() throws {
        let runner: ScriptRunner = ScriptRunner()
        let address: String = "https://snc2d-plans-2026-27-gordon-k3x9qa8m.pages.dev/"
        runner.receiveOutput("PLANTOIR_PLAN_SHARED: SNC2D 2026 \(address) protected:yes failClosed:yes answerKeys:in units:3 oldCopies:0\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_SHARED: AP+CALC 2026 \(address) protected:no failClosed:yes answerKeys:out units:1 oldCopies:1\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_REFUSED: SNC2D checkFound 4\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_STOPPED: SNC2D 2025 \(address) failed\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_STOPPED: SNC2D 2024 \(address) unconfirmed\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_SHARED: MPM2D 2026 \(address) protected:no failClosed:yes answerKeys:out units:2 oldCopies:0 documents:5 heldBack:2\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_PASSWORD_SAVED: SNC2D 2026 waiting\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_PASSWORD_SAVED: MPM2D 2026 notShared\r\n")
        XCTAssertFalse(runner.transcript.displayText.contains("PLANTOIR_PLAN_"))
        let trail: String = trailText()
        XCTAssertFalse(trail.contains("k3x9qa8m"), "the address reached the trail")
        XCTAssertTrue(trail.contains(
            "SNC2D · unit plans for 2026-27 shared to Cloudflare Pages, 3 units, with a password, the plans close if flooded"
        ), trail)
        XCTAssertTrue(trail.contains(
            "AP CALC · unit plans for 2026-27 shared to Cloudflare Pages, 1 unit, open to anyone with the link, "
                + "answer keys left out, an earlier copy could not be removed"
        ), trail)
        XCTAssertTrue(trail.contains("SNC2D · unit plans not shared: 4 thing(s) in them needed fixing first"), trail)
        XCTAssertTrue(trail.contains("SNC2D · stopped sharing the 2025-26 unit plans (failed, so the address still works)"), trail)
        XCTAssertTrue(trail.contains("SNC2D · stopped sharing the 2024-25 unit plans (not confirmed, so the address may still work)"), trail)
        XCTAssertTrue(trail.contains(
            "MPM2D · unit plans for 2026-27 shared to Cloudflare Pages, 2 units, open to anyone with the link, "
                + "answer keys left out, 5 document(s) shared and 2 held back"
        ), trail)
        XCTAssertTrue(trail.contains("SNC2D · new password saved for the 2026-27 unit plans, not in use until they are shared again"), trail)
        XCTAssertTrue(trail.contains("MPM2D · new password saved for the 2026-27 unit plans, nothing shared yet"), trail)
        XCTAssertEqual(runner.planPasswordSaved, "notShared", "the last line the run printed")
    }

    func testALineThatIsNotAMarkersShapeReportsNothing() {
        XCTAssertTrue(PlanShareReport.lines(in: "PLANTOIR_PLAN_SHARED: SNC2D 2026 https://x/ protected:yes\n").isEmpty)
        XCTAssertTrue(PlanShareReport.lines(in: "PLANTOIR_PLAN_REFUSED: /Users/somebody/x checkFound 1\n").isEmpty)
        XCTAssertTrue(PlanShareReport.lines(in: "PLANTOIR_PLAN_REFUSED: SNC2D aKeyNobodyKnows\n").isEmpty)
    }

    func testEveryRefusalKeyTheContractNamesHasAReason() throws {
        let refusals: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["refusals"] as? [String: Any])
        for key in refusals.keys {
            if key == "notToAFolder" || key == "netlifyNever" || key == "oldCopyStillThere" {
                // Said by the launcher before anything runs, or alongside a
                // share that went ahead: no refusal marker carries them.
                continue
            }
            XCTAssertNotNil(PlanShareReport.reasons[key], key)
        }
    }

    // MARK: - Tests: the lists before every share (#709, #833)

    func testTheListsSheetsWordsAndMarkersAreTheContracts() throws {
        let section: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["openShareLists"] as? [String: Any])
        XCTAssertEqual(section["sheetTitle"] as? String, PlanSharingWording.listsSheetTitle)
        XCTAssertEqual(section["byName"] as? String, PlanSharingWording.listsByName)
        XCTAssertEqual(section["shareButton"] as? String, PlanSharingWording.listsShareButton)
        for key in ["question", "questionProtected"] {
            let question: String = try XCTUnwrap(section[key] as? String)
            XCTAssertTrue(PlanShareLists.isTheListsQuestion(
                ScriptRunner.separateDefaultAnswer(from: question.trimmingCharacters(in: .whitespaces)).question
            ), key)
        }
        let markers: [String: Any] = try XCTUnwrap(section["markers"] as? [String: Any])
        XCTAssertEqual(markers["begin"] as? String, PlanShareLists.beginMarker)
        XCTAssertEqual(markers["document"] as? String, PlanShareLists.documentMarker)
        XCTAssertEqual(markers["end"] as? String, PlanShareLists.endMarker)
        XCTAssertNil(markers["shared"], "the #709 lines are not printed since #833")
    }

    /// The tables show what the launcher printed: its marker lines, read
    /// through the real runner, and none of it reaches the console.
    func testTheSheetsRowsAreTheLaunchersMarkerLines() throws {
        let runner: ScriptRunner = ScriptRunner()
        runner.receiveOutput("PLANTOIR_PLAN_LISTS_BEGIN: 2026 protected:no tick:yes ownFiles:14\r\nThese files will be shared with anyone who has the address:\r\n")
        runner.receiveOutput("   • unit/pdfs/Quiz 1, Part A.pdf\r\n")
        runner.receiveOutput(#"PLANTOIR_PLAN_LISTS_DOCUMENT: {"place": "unit/pdfs/Quiz 1, Part A.pdf", "name": "Quiz 1, Part A.pdf", "unit": "unit", "unitOrder": 0, "folder": "pdfs", "kind": "PDF", "answerKey": null, "movable": true, "start": "shared"}"# + "\r\n")
        runner.receiveOutput(#"PLANTOIR_PLAN_LISTS_DOCUMENT: {"place": "unit/Answer Keys/R\u00e9ponses.pdf", "name": "R\u00e9ponses.pdf", "unit": "unit", "unitOrder": 0, "folder": "Answer Keys", "kind": "PDF", "answerKey": "folder", "movable": true, "start": "notShared"}"# + "\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_LISTS_DOCUMENT: not a row\r\n")
        runner.receiveOutput("PLANTOIR_PLAN_LISTS_END:\r\nShare these files with anyone who has the address? [y/N]: ")
        let lists: PlanShareLists = try XCTUnwrap(runner.planShareLists)
        XCTAssertTrue(lists.isComplete)
        XCTAssertEqual(lists.year, 2026)
        XCTAssertFalse(lists.isProtected)
        XCTAssertTrue(lists.answerKeysTicked)
        XCTAssertEqual(lists.ownFiles, 14)
        XCTAssertEqual(lists.documents.count, 2)
        XCTAssertEqual(lists.documents[1].name, "Réponses.pdf")
        XCTAssertEqual(lists.documents[1].answerKey, "folder")
        XCTAssertEqual(lists.documents[1].start, .notShared)
        XCTAssertFalse(runner.transcript.displayText.contains("PLANTOIR_PLAN_LISTS"))
    }

    /// The share's question is answered only in the tables' sheet: the
    /// plain question alert and the credential sheet never take it.
    func testTheListsQuestionCanOnlyBeAnsweredInTheListsSheet() {
        for line in ["Share these files with anyone who has the address? [y/N]:",
                     "Share these files with anyone who has the address and the password? [y/N]:"] {
            let asked = ScriptRunner.separateDefaultAnswer(from: line)
            XCTAssertTrue(PlanShareLists.isTheListsQuestion(asked.question), line)
            XCTAssertNil(CredentialRequest.matching(asked.question))
        }
        let runner: ScriptRunner = ScriptRunner()
        runner.isAwaitingInput = true
        runner.isAskingAboutPlanShareLists = true
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .planShareLists)
        runner.pendingCredentialRequest = CredentialRequest.unitPlanPassword
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .planShareLists)
        runner.isAskingAboutPlanShareLists = false
        runner.pendingCredentialRequest = nil
        XCTAssertEqual(TaskProgressView.questionSurface(for: runner), .plainQuestion)
        XCTAssertFalse(PlanShareLists.isTheListsQuestion("Fix course code to 'ICS3O'?"))
    }

    // MARK: - Tests: the credential requests

    func testTheAppSendsAPlansPasswordExactlyAsTyped() {
        XCTAssertEqual(CredentialRequestSheet.answerToSend("  spaced password  ", for: CredentialRequest.unitPlanPassword),
                       "  spaced password  ")
        XCTAssertEqual(CredentialRequestSheet.answerToSend("  abc  ", for: CredentialRequest.cloudflareToken), "abc")
        XCTAssertEqual(CredentialRequestSheet.answerToSend(" science ", for: CredentialRequest.unitPlanUsername), "science")
    }

    /// #922, drawing 8: a password that cannot be used is said at once, and
    /// Continue waits.
    func testEveryPasswordCheckCase() throws {
        let credential: [String: Any] = try XCTUnwrap(try PlanSharingTests.share()["credential"] as? [String: Any])
        let check: [String: Any] = try XCTUnwrap(credential["passwordCheck"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(check["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15)
        for testCase in cases {
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            XCTAssertEqual(PlanPasswordCheck.problem(in: typed)?.rawValue, testCase["problem"] as? String, "\(testCase)")
            XCTAssertEqual(
                CredentialRequestSheet.canSend(typed, for: CredentialRequest.unitPlanPassword),
                testCase["canContinue"] as? Bool,
                "\(testCase)"
            )
        }
        let words: [String: [String]] = try XCTUnwrap(check["words"] as? [String: [String]])
        XCTAssertEqual(words.count, 3)
        for (name, paragraphs) in words {
            let problem: PlanPasswordCheck.Problem = try XCTUnwrap(PlanPasswordCheck.Problem(rawValue: name), name)
            XCTAssertEqual(PlanPasswordCheck.words(for: problem), paragraphs)
        }
    }

    func testOnlyAPlansPasswordIsCheckedAsItIsTyped() {
        XCTAssertTrue(CredentialRequestSheet.canSend("abc", for: CredentialRequest.cloudflareToken))
        XCTAssertTrue(CredentialRequestSheet.canSend("sci", for: CredentialRequest.unitPlanUsername))
        XCTAssertFalse(CredentialRequestSheet.canSend("  ", for: CredentialRequest.cloudflareToken))
        XCTAssertFalse(CredentialRequestSheet.canSend("abc", for: CredentialRequest.unitPlanPassword))
    }

    func testThePlansQuestionsAreTheirOwnRequests() {
        XCTAssertEqual(CredentialRequest.matching("Choose a username for these unit plans: ")?.name, "unitPlanUsername")
        XCTAssertEqual(CredentialRequest.matching("Choose a password for these unit plans (8 to 64 characters): ")?.name, "unitPlanPassword")
        XCTAssertEqual(CredentialRequest.matching("Please choose a password of 8 to 64 letters, digits, spaces or symbols: ")?.isSecret, true)
        XCTAssertEqual(CredentialRequest.unitPlanUsername.isSecret, false)
        XCTAssertEqual(CredentialRequest.matching("Paste Cloudflare token: ")?.name, "cloudflareToken")
    }

    /// The username request's explanation is written in the contract with
    /// `{machine}` where the computer is named (#863), so Windows shows its
    /// own word; this app fills in "Mac" and shows what it always showed.
    func testTheUsernameExplanationNamesTheMachineByPlaceholder() throws {
        let readout: [String: Any] = try XCTUnwrap(try PlanSharingTests.contract("app-rules")["credentialRequests"] as? [String: Any])
        let requests: [[String: Any]] = try XCTUnwrap(readout["requests"] as? [[String: Any]])
        var written: String?
        for request in requests where request["name"] as? String == "unitPlanUsername" {
            written = request["explanation"] as? String
        }
        let explanation: String = try XCTUnwrap(written, "No unitPlanUsername in credentialRequests")
        XCTAssertTrue(explanation.contains(MachineWord.placeholder), explanation)
        XCTAssertFalse(explanation.contains(MachineWord.onThisPlatform), explanation)
        XCTAssertEqual(MachineWord.filling(explanation), CredentialRequest.unitPlanUsername.explanation)
        XCTAssertNotEqual(explanation, CredentialRequest.unitPlanUsername.explanation, "the app fills the placeholder")
    }
}
