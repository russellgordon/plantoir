import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `tips` (#851), run rather than retyped:
/// every case through `TipRules` and again through `TipsModel` over a store of
/// the test's own, the first release, what each action changes, the words and
/// the four trail lines.
@MainActor
final class TipsContractTests: XCTestCase {

    // MARK: - Stored properties

    /// The suites behind this test's stores, removed when it ends.
    var suiteNames: [String] = []

    /// The time every case happens at.
    let now: Date = Date(timeIntervalSince1970: 1_800_000_000)

    // MARK: - Functions

    override func tearDown() async throws {
        for suiteName in suiteNames {
            UserDefaults.standard.removePersistentDomain(forName: suiteName)
        }
        suiteNames = []
    }

    static func block() throws -> [String: Any] {
        return try WorkLeaseLivenessTests.sharedRules(["tips"])
    }

    static func list(_ key: String) throws -> [[String: Any]] {
        return try XCTUnwrap(try block()[key] as? [[String: Any]], key)
    }

    /// A store of this test's own, never the teacher's.
    func freshSuite() -> String {
        let suiteName: String = "TipsContractTests-" + UUID().uuidString
        suiteNames.append(suiteName)
        return suiteName
    }

    static func tips(_ ids: [String]) throws -> [PlantoirTip] {
        var found: [PlantoirTip] = []
        for id in ids {
            found.append(try XCTUnwrap(PlantoirTip(rawValue: id), "the mac has no tip \(id)"))
        }
        return found
    }

    /// `factDefaults` with the case's `given` laid over it.
    static func facts(of testCase: [String: Any]) throws -> TipRules.Facts {
        var values: [String: Any] = try XCTUnwrap(try block()["factDefaults"] as? [String: Any])
        let given: [String: Any] = try XCTUnwrap(testCase["given"] as? [String: Any])
        for (fact, value) in given {
            XCTAssertNotNil(values[fact], "a fact the contract does not have: \(fact)")
            values[fact] = value
        }
        XCTAssertEqual(values.count, 7, "every fact is one the mac knows")
        return TipRules.Facts(
            tipsAreOn: try XCTUnwrap(values["tipsAreOn"] as? Bool),
            heldForThisRun: try XCTUnwrap(values["heldForThisRun"] as? Bool),
            firstRelease: try XCTUnwrap(values["firstRelease"] as? String),
            runningRelease: try XCTUnwrap(values["runningRelease"] as? String),
            hoursSinceLastTip: values["hoursSinceLastTip"] as? Int,
            seen: try XCTUnwrap(values["seen"] as? [String]),
            placesReady: Set(try tips(try XCTUnwrap(values["placesReady"] as? [String])))
        )
    }

    /// Writes what is kept into a store.
    func write(tipsAreOn: Bool, seen: [String], hours: Int?, into defaults: UserDefaults) {
        defaults.set(tipsAreOn, forKey: TipsModel.tipsAreOnKey)
        defaults.set(seen, forKey: TipsModel.seenKey)
        if let hours {
            defaults.set(now.addingTimeInterval(-3600 * Double(hours)), forKey: TipsModel.lastShownKey)
        }
    }

    /// Sends the trail to a folder of this test's own while `work` runs, and
    /// answers the lines written, without their times.
    func trailLines(whileDoing work: () throws -> Void) rethrows -> [String] {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("tips-trail-\(UUID().uuidString)", isDirectory: true)
        let previousStore: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folder)
        defer {
            ActivityTrail.store = previousStore
            try? FileManager.default.removeItem(at: folder)
        }
        try work()
        var written: [String] = []
        for line in ActivityTrail.store.activityText(includingPrompts: true).components(separatedBy: "\n") {
            if let separator = line.range(of: " · ") {
                written.append(String(line[separator.upperBound...]))
            }
        }
        return written
    }

    // MARK: - Tests: which tip

    func testEveryCaseIsAnsweredAsTheContractSays() throws {
        let cases: [[String: Any]] = try TipsContractTests.list("cases")
        XCTAssertEqual(cases.count, 21)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: [PlantoirTip] = try TipsContractTests.tips(try XCTUnwrap(testCase["expect"] as? [String], name))
            let facts: TipRules.Facts = try TipsContractTests.facts(of: testCase)
            XCTAssertEqual(TipRules.tipsToShow(facts), expected, name)
        }
    }

    /// The same cases through the model: what is kept in a store, read back.
    func testEveryCaseIsShownByTheModel() throws {
        for testCase in try TipsContractTests.list("cases") {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: [PlantoirTip] = try TipsContractTests.tips(try XCTUnwrap(testCase["expect"] as? [String], name))
            let facts: TipRules.Facts = try TipsContractTests.facts(of: testCase)
            let suite: String = freshSuite()
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: suite))
            write(tipsAreOn: facts.tipsAreOn, seen: facts.seen, hours: facts.hoursSinceLastTip, into: defaults)
            defaults.set(facts.firstRelease, forKey: TipsModel.firstReleaseKey)
            let model: TipsModel = TipsModel(
                store: .suite(name: suite), runningRelease: facts.runningRelease, heldForThisRun: facts.heldForThisRun
            )
            XCTAssertEqual(model.facts(placesReady: facts.placesReady, now: now), facts, name)
            let lines: [String] = trailLines {
                model.showWhatIsDue(placesReady: facts.placesReady, now: now)
            }
            XCTAssertEqual(model.showing, expected, name)
            XCTAssertEqual(lines.count, expected.isEmpty ? 0 : 1, name)
        }
    }

    /// The contract's order, audiences, words, buttons and what each opens.
    func testTheTipsAreTheContracts() throws {
        let contractTips: [[String: Any]] = try TipsContractTests.list("tips")
        XCTAssertEqual(contractTips.count, PlantoirTip.allCases.count)
        for (index, tip) in PlantoirTip.allCases.enumerated() {
            let words: [String: Any] = contractTips[index]
            XCTAssertEqual(tip.rawValue, words["id"] as? String)
            XCTAssertEqual(tip.audience.rawValue, words["audience"] as? String, tip.rawValue)
            XCTAssertEqual(tip.title, words["title"] as? String, tip.rawValue)
            XCTAssertEqual(tip.text, words["text"] as? String, tip.rawValue)
            XCTAssertEqual(tip.button?.title, words["button"] as? String, tip.rawValue)
            let opens: [String: Any]? = words["buttonOpens"] as? [String: Any]
            switch tip.button?.opens {
            case .helpPage(let anchor):
                XCTAssertEqual(anchor, opens?["helpPage"] as? String, tip.rawValue)
            case .settings:
                XCTAssertNotNil(opens?["settings"], tip.rawValue)
            case nil:
                XCTAssertNil(opens, tip.rawValue)
            }
        }
        let release: String = try XCTUnwrap(try TipsContractTests.block()["release"] as? String)
        XCTAssertEqual(TipRules.release, TipRules.FeatureRelease(version: release))
    }

    /// `facts.heldForThisRun`: each kind of run made by a test or for pictures
    /// is held, a teacher's is not, and the test argument asks for tips.
    func testOnlyARunMadeByATestOrForPicturesIsHeld() {
        XCTAssertFalse(TipRules.isHeld(isInsideTestBundle: false, isUnderUITest: false, hasStateDirectory: false, arguments: []))
        XCTAssertTrue(TipRules.isHeld(isInsideTestBundle: true, isUnderUITest: false, hasStateDirectory: false, arguments: []))
        XCTAssertTrue(TipRules.isHeld(isInsideTestBundle: false, isUnderUITest: true, hasStateDirectory: false, arguments: []))
        XCTAssertTrue(TipRules.isHeld(isInsideTestBundle: false, isUnderUITest: false, hasStateDirectory: true, arguments: []))
        XCTAssertFalse(TipRules.isHeld(
            isInsideTestBundle: false, isUnderUITest: true, hasStateDirectory: true, arguments: [TipRules.showTipsFlag]
        ))
        let asInThisSuite: TipsModel = TipsModel(store: .suite(name: freshSuite()))
        XCTAssertTrue(asInThisSuite.facts(placesReady: [], now: now).heldForThisRun, "this suite's own host is held")
    }

    // MARK: - Tests: the first release

    /// Every case through the launch itself, which then writes the version it
    /// runs as: recorded too late, an earlier teacher would be taken for new.
    func testTheFirstReleaseIsRecordedOnceBeforeTheLaunchWritesItsVersion() throws {
        let cases: [[String: Any]] = try TipsContractTests.list("firstReleaseCases")
        XCTAssertEqual(cases.count, 5)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            let running: String = try XCTUnwrap(testCase["running"] as? String)
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: freshSuite()))
            if let recorded = testCase["recorded"] as? String {
                defaults.set(recorded, forKey: TipsModel.firstReleaseKey)
            }
            if let lastLaunched = testCase["lastLaunched"] as? String {
                defaults.set(lastLaunched, forKey: UpdateTrail.lastLaunchedVersionKey)
            }
            _ = trailLines {
                AppUpdates.noteIfThisIsANewVersion(running: running, defaults: defaults)
                AppUpdates.noteIfThisIsANewVersion(running: running, defaults: defaults)
            }
            XCTAssertEqual(defaults.string(forKey: TipsModel.firstReleaseKey), expected, name)
            XCTAssertEqual(defaults.string(forKey: UpdateTrail.lastLaunchedVersionKey), running, name)
        }
    }

    /// A window drawn before the launch has recorded it reads the same answer.
    func testTheFirstReleaseIsRightBeforeItIsRecorded() {
        let suite: String = freshSuite()
        PlantoirDefaults.defaults(for: .suite(name: suite)).set("1.9.3 (3120)", forKey: UpdateTrail.lastLaunchedVersionKey)
        let model: TipsModel = TipsModel(store: .suite(name: suite), runningRelease: "2.0.0 (4000)", heldForThisRun: false)
        XCTAssertEqual(model.facts(placesReady: [], now: now).firstRelease, "1.9.3 (3120)")
    }

    // MARK: - Tests: what each action changes

    func testEachActionChangesWhatTheContractSays() throws {
        let cases: [[String: Any]] = try TipsContractTests.list("actionCases")
        XCTAssertEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let before: [String: Any] = try XCTUnwrap(testCase["before"] as? [String: Any])
            let action: [String: Any] = try XCTUnwrap(testCase["action"] as? [String: Any])
            let after: [String: Any] = try XCTUnwrap(testCase["after"] as? [String: Any])
            let suite: String = freshSuite()
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: suite))
            defaults.set("1.9.3", forKey: TipsModel.firstReleaseKey)
            let tipsAreOnBefore: Bool = try XCTUnwrap(before["tipsAreOn"] as? Bool)
            let seenBefore: [String] = try XCTUnwrap(before["seen"] as? [String])
            let hoursBefore: Int? = before["hoursSinceLastTip"] as? Int
            // Only a tip that is showing can be closed, so that case reaches
            // its `before` by showing the tip, not by writing it in the store.
            if action["closed"] == nil {
                write(tipsAreOn: tipsAreOnBefore, seen: seenBefore, hours: hoursBefore, into: defaults)
            }
            let model: TipsModel = TipsModel(store: .suite(name: suite), runningRelease: "2.0.0", heldForThisRun: false)
            var runningAfterwards: String = "2.0.0"
            XCTAssertEqual(action.count, 1, name)
            _ = try trailLines {
                if let shown = action["shown"] as? [String] {
                    let tips: [PlantoirTip] = try TipsContractTests.tips(shown)
                    model.showWhatIsDue(placesReady: [tips[0]], now: now)
                    XCTAssertEqual(model.showing, tips, name)
                } else if let closed = action["closed"] as? [String] {
                    let tips: [PlantoirTip] = try TipsContractTests.tips(closed)
                    let shownAt: Date = now.addingTimeInterval(-3600 * Double(try XCTUnwrap(hoursBefore, name)))
                    model.showWhatIsDue(placesReady: [tips[0]], now: shownAt)
                    let factsBefore: TipRules.Facts = model.facts(placesReady: [], now: now)
                    XCTAssertEqual(factsBefore.tipsAreOn, tipsAreOnBefore, name)
                    XCTAssertEqual(factsBefore.seen, seenBefore, name)
                    XCTAssertEqual(factsBefore.hoursSinceLastTip, hoursBefore, name)
                    for tip in tips {
                        XCTAssertTrue(model.showing.contains(tip), "\(name): \(tip) is showing")
                        model.close(tip, withItsButton: false)
                        XCTAssertFalse(model.showing.contains(tip), "\(name): \(tip) has gone")
                    }
                } else if action["turnedOff"] as? Bool == true {
                    model.turnOff()
                } else if action["showTipsAgain"] as? Bool == true {
                    model.showTipsAgain()
                } else if let version = action["updatedTo"] as? String {
                    runningAfterwards = version
                    AppUpdates.noteIfThisIsANewVersion(running: version, defaults: defaults)
                } else {
                    XCTFail("\(name): an action the mac does not have: \(action)")
                }
            }
            // Read by a new launch, so what was kept is what is checked.
            let nextLaunch: TipsModel = TipsModel(
                store: .suite(name: suite), runningRelease: runningAfterwards, heldForThisRun: false
            )
            for (reader, whose) in [(model, "this launch"), (nextLaunch, "the next launch")] {
                let facts: TipRules.Facts = reader.facts(placesReady: [], now: now)
                XCTAssertEqual(facts.tipsAreOn, after["tipsAreOn"] as? Bool, "\(name), \(whose)")
                XCTAssertEqual(facts.seen, after["seen"] as? [String], "\(name), \(whose)")
                XCTAssertEqual(facts.hoursSinceLastTip, after["hoursSinceLastTip"] as? Int, "\(name), \(whose)")
            }
        }
    }

    // MARK: - Tests: the trail

    /// The four lines as `mustRecord` gives them, written once each by the
    /// model as a teacher goes through a tip, the switch and the Help menu.
    func testTheTrailLinesAreTheContracts() throws {
        let trail: [String: Any] = try WorkLeaseLivenessTests.sharedRules(["activityTrail"])
        var templates: [String: String] = [:]
        for row in try XCTUnwrap(trail["mustRecord"] as? [[String: Any]]) {
            if let event = row["event"] as? String, let line = row["line"] as? String {
                templates[event] = line
            }
        }
        let first: PlantoirTip = .printAPageAsAHandout
        let second: PlantoirTip = .tipsCanBeTurnedOff
        let shown: String = try XCTUnwrap(templates[ActivityTrail.Event.tipShown.rawValue])
            .replacingOccurrences(of: "[ and “{title}”]", with: " and “\(second.title)”")
            .replacingOccurrences(of: "{title}", with: first.title)
        let closed: String = try XCTUnwrap(templates[ActivityTrail.Event.tipClosed.rawValue])
        let closedWithItsButton: String = closed
            .replacingOccurrences(of: "[, with {button}]", with: ", with Show How in Help")
            .replacingOccurrences(of: "{title}", with: first.title)
        let closedPlainly: String = closed
            .replacingOccurrences(of: "[, with {button}]", with: "")
            .replacingOccurrences(of: "{title}", with: second.title)
        let turnedOff: String = try XCTUnwrap(templates[ActivityTrail.Event.tipsTurnedOffOrOn.rawValue])
            .replacingOccurrences(of: "{off | on}", with: "off")
        let shownAgain: String = try XCTUnwrap(templates[ActivityTrail.Event.tipsShownAgain.rawValue])

        let suite: String = freshSuite()
        PlantoirDefaults.defaults(for: .suite(name: suite)).set("1.9.3", forKey: TipsModel.firstReleaseKey)
        let model: TipsModel = TipsModel(store: .suite(name: suite), runningRelease: "2.0.0", heldForThisRun: false)
        let lines: [String] = trailLines {
            model.showWhatIsDue(placesReady: [first], now: now)
            model.close(first, withItsButton: true)
            model.close(first, withItsButton: true)
            model.close(second, withItsButton: false)
            model.turnOff()
            model.turnOff()
            model.showTipsAgain()
        }
        XCTAssertEqual(lines, [shown, closedWithItsButton, closedPlainly, turnedOff, shownAgain])
    }

    /// `actionRule`: turning tips off takes away the tip that is showing.
    func testTurningTipsOffTakesAwayTheTipThatIsShowing() {
        let model: TipsModel = TipsModel(store: .suite(name: freshSuite()), runningRelease: "2.0.0", heldForThisRun: false)
        _ = trailLines {
            model.showWhatIsDue(placesReady: [.newToPlantoir], now: now)
            XCTAssertEqual(model.showing, [.newToPlantoir])
            model.turnOff()
        }
        XCTAssertEqual(model.showing, [])
    }

    // MARK: - Tests: what is not ruled

    /// The answers the contract still owes. Red when one is ruled: build that
    /// answer then, and take its line out of here.
    func testWhatIsNotRuledIsStillOwed() throws {
        let block: [String: Any] = try TipsContractTests.block()
        XCTAssertNotNil(block["owed"], "whether a feature already used still gets its tip: TipRules has no fact for it")
        let settingsSwitch: [String: Any] = try XCTUnwrap(block["settingsSwitch"] as? [String: Any])
        XCTAssertNotNil(settingsSwitch["owed"], "the switch's words and pane, and turning it on: TipsModel has only turnOff()")
        // `owed` holds three questions, so a part answered shows as a new key.
        XCTAssertEqual(Set(settingsSwitch.keys), ["rule", "owed"], "part of the switch's question has been answered")
        var tipsWithNoPlace: [String] = []
        for tip in try TipsContractTests.list("tips") {
            if tip["placeOwed"] != nil {
                tipsWithNoPlace.append(try XCTUnwrap(tip["id"] as? String))
            }
        }
        XCTAssertEqual(tipsWithNoPlace, ["findAnswersInHelp", "revisePagesWithAnAssistant", "printAPageAsAHandout"])
    }
}
