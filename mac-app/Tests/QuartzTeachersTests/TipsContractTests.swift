import XCTest
@testable import QuartzTeachers

/// `contracts/shared-rules.json` → `tips` (#851), run rather than retyped:
/// every case through `TipRules` and again through `TipsModel` over a store of
/// the test's own, the first release, what each action changes, the words and
/// the four trail lines. `tips.subjectTips` (#1194) goes through the same, and
/// adds which course gets which tip, and where.
@MainActor
final class TipsContractTests: XCTestCase {

    // MARK: - Stored properties

    /// The suites behind this test's stores, removed when it ends.
    var suiteNames: [String] = []

    /// The Undo list of this test's own: a change of the switch is a step.
    let listFolder: URL = FileManager.default.temporaryDirectory
        .appendingPathComponent("tips-undo-list-\(UUID().uuidString)", isDirectory: true)

    /// The time every case happens at.
    let now: Date = Date(timeIntervalSince1970: 1_800_000_000)

    // MARK: - Functions

    override func setUp() async throws {
        UndoJournalLocation.folderOverride = listFolder
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        try? FileManager.default.removeItem(at: listFolder)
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

    static func subjectBlock() throws -> [String: Any] {
        return try XCTUnwrap(try block()["subjectTips"] as? [String: Any])
    }

    static func subjectList(_ key: String) throws -> [[String: Any]] {
        return try XCTUnwrap(try subjectBlock()[key] as? [[String: Any]], key)
    }

    /// The general cases, which the subject tips leave as they were, and then
    /// the subject tips' own.
    static func everyCase() throws -> [[String: Any]] {
        let general: [[String: Any]] = try list("cases")
        let subject: [[String: Any]] = try subjectList("cases")
        XCTAssertEqual(general.count, 26)
        XCTAssertEqual(subject.count, 19)
        return general + subject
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
        XCTAssertEqual(values.count, 8, "every fact is one the mac knows")
        return TipRules.Facts(
            tipsAreOn: try XCTUnwrap(values["tipsAreOn"] as? Bool),
            heldForThisRun: try XCTUnwrap(values["heldForThisRun"] as? Bool),
            firstRelease: try XCTUnwrap(values["firstRelease"] as? String),
            runningRelease: try XCTUnwrap(values["runningRelease"] as? String),
            hoursSinceLastTip: values["hoursSinceLastTip"] as? Int,
            seen: try XCTUnwrap(values["seen"] as? [String]),
            placesReady: Set(try tips(try XCTUnwrap(values["placesReady"] as? [String]))),
            used: try XCTUnwrap(values["used"] as? [String])
        )
    }

    /// Writes what is kept into a store.
    func write(tipsAreOn: Bool, seen: [String], used: [String], hours: Int?, into defaults: UserDefaults) {
        defaults.set(tipsAreOn, forKey: AppSettings.tipsAreOnKey)
        defaults.set(seen, forKey: TipsModel.seenKey)
        defaults.set(used, forKey: TipsModel.usedKey)
        if let hours {
            defaults.set(now.addingTimeInterval(-3600 * Double(hours)), forKey: TipsModel.lastShownKey)
        }
    }

    /// A model over a store of the test's own, with that store's settings.
    func model(_ suite: String, running: String = "2.0.0", held: Bool = false) -> TipsModel {
        let store: PreferenceStore = .suite(name: suite)
        return TipsModel(
            store: store, settings: AppSettings(store: store, windows: { UndoMenuWindows.none }),
            runningRelease: running, heldForThisRun: held
        )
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
        for testCase in try TipsContractTests.everyCase() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: [PlantoirTip] = try TipsContractTests.tips(try XCTUnwrap(testCase["expect"] as? [String], name))
            let facts: TipRules.Facts = try TipsContractTests.facts(of: testCase)
            XCTAssertLessThanOrEqual(expected.count, 1, "never two (237.1): \(name)")
            XCTAssertEqual(TipRules.tipToShow(facts), expected.first, name)
        }
    }

    /// The same cases through the model: what is kept in a store, read back.
    func testEveryCaseIsShownByTheModel() throws {
        for testCase in try TipsContractTests.everyCase() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let expected: [PlantoirTip] = try TipsContractTests.tips(try XCTUnwrap(testCase["expect"] as? [String], name))
            let facts: TipRules.Facts = try TipsContractTests.facts(of: testCase)
            let suite: String = freshSuite()
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: suite))
            write(tipsAreOn: facts.tipsAreOn, seen: facts.seen, used: facts.used, hours: facts.hoursSinceLastTip, into: defaults)
            defaults.set(facts.firstRelease, forKey: TipsModel.firstReleaseKey)
            let model: TipsModel = model(suite, running: facts.runningRelease, held: facts.heldForThisRun)
            XCTAssertEqual(model.facts(placesReady: facts.placesReady, now: now), facts, name)
            let lines: [String] = trailLines {
                model.showWhatIsDue(placesReady: facts.placesReady, now: now)
            }
            XCTAssertEqual(model.showing, expected.first, name)
            XCTAssertEqual(lines.count, expected.isEmpty ? 0 : 1, name)
        }
    }

    /// The contract's order, audiences, words, buttons and what each opens.
    func testTheTipsAreTheContracts() throws {
        let subjectTips: [[String: Any]] = try TipsContractTests.subjectList("tips")
        XCTAssertEqual(subjectTips.count, 11)
        let contractTips: [[String: Any]] = try TipsContractTests.list("tips") + subjectTips
        XCTAssertEqual(contractTips.count, PlantoirTip.allCases.count)
        for (index, tip) in PlantoirTip.allCases.enumerated() {
            let words: [String: Any] = contractTips[index]
            XCTAssertEqual(tip.rawValue, words["id"] as? String)
            XCTAssertEqual(tip.audience.rawValue, words["audience"] as? String, tip.rawValue)
            XCTAssertEqual(tip.title, words["title"] as? String, tip.rawValue)
            XCTAssertEqual(tip.text, words["text"] as? String, tip.rawValue)
            XCTAssertEqual(tip.button?.title, words["button"] as? String, tip.rawValue)
            XCTAssertEqual(tip.waitsFor, words["waitsFor"] as? String, tip.rawValue)
            let opens: [String: Any]? = words["buttonOpens"] as? [String: Any]
            switch tip.button?.opens {
            case .helpPage(let anchor):
                XCTAssertEqual(anchor, opens?["helpPage"] as? String, tip.rawValue)
            case .settings(let pane):
                XCTAssertEqual(pane.rawValue, opens?["settings"] as? String, tip.rawValue)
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
        let asInThisSuite: TipsModel = TipsModel(store: .suite(name: freshSuite()), settings: AppSettings(store: .suite(name: freshSuite())))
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
        let model: TipsModel = model(suite, running: "2.0.0 (4000)")
        XCTAssertEqual(model.facts(placesReady: [], now: now).firstRelease, "1.9.3 (3120)")
    }

    // MARK: - Tests: what each action changes

    /// An action case's `before` or `after`, laid over `actionStateDefaults`.
    static func state(_ which: String, of testCase: [String: Any]) throws -> [String: Any] {
        var values: [String: Any] = try XCTUnwrap(try block()["actionStateDefaults"] as? [String: Any])
        for (key, value) in try XCTUnwrap(testCase[which] as? [String: Any]) {
            values[key] = value
        }
        XCTAssertEqual(Set(values.keys), ["tipsAreOn", "seen", "hoursSinceLastTip", "used"], "a state the mac does not keep")
        return values
    }

    func testEachActionChangesWhatTheContractSays() throws {
        let cases: [[String: Any]] = try TipsContractTests.list("actionCases")
        XCTAssertEqual(cases.count, 14)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let before: [String: Any] = try TipsContractTests.state("before", of: testCase)
            let action: [String: Any] = try XCTUnwrap(testCase["action"] as? [String: Any])
            let after: [String: Any] = try TipsContractTests.state("after", of: testCase)
            let suite: String = freshSuite()
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: suite))
            defaults.set("1.9.3", forKey: TipsModel.firstReleaseKey)
            let tipsAreOnBefore: Bool = try XCTUnwrap(before["tipsAreOn"] as? Bool)
            let seenBefore: [String] = try XCTUnwrap(before["seen"] as? [String])
            let usedBefore: [String] = try XCTUnwrap(before["used"] as? [String])
            let hoursBefore: Int? = before["hoursSinceLastTip"] as? Int
            // Only a tip that is showing can be closed, and only one that went
            // is followed, so such a case reaches its `before` by a tip shown
            // at that time, not by writing it in the store.
            let tipsActedOn: [PlantoirTip] = try TipsContractTests.tips(
                (action["shown"] as? [String]) ?? (action["closed"] as? [String]) ?? []
            )
            XCTAssertLessThanOrEqual(tipsActedOn.count, 1, "never two (237.1): \(name)")
            var tipShownBefore: PlantoirTip?
            if action["closed"] != nil {
                tipShownBefore = tipsActedOn.first
            } else if tipsActedOn.first == .tipsCanBeTurnedOff {
                tipShownBefore = PlantoirTip(rawValue: try XCTUnwrap(seenBefore.last, name))
            }
            if let tipShownBefore {
                var seenBeforeThat: [String] = []
                for id in seenBefore {
                    if id != tipShownBefore.rawValue {
                        seenBeforeThat.append(id)
                    }
                }
                write(tipsAreOn: tipsAreOnBefore, seen: seenBeforeThat, used: usedBefore, hours: nil, into: defaults)
            } else {
                write(tipsAreOn: tipsAreOnBefore, seen: seenBefore, used: usedBefore, hours: hoursBefore, into: defaults)
            }
            let model: TipsModel = model(suite)
            var runningAfterwards: String = "2.0.0"
            XCTAssertEqual(action.count, 1, name)
            _ = try trailLines {
                if let tipShownBefore {
                    let shownAt: Date = now.addingTimeInterval(-3600 * Double(try XCTUnwrap(hoursBefore, name)))
                    model.showWhatIsDue(placesReady: [tipShownBefore], now: shownAt)
                    XCTAssertEqual(model.showing, tipShownBefore, name)
                    let factsBefore: TipRules.Facts = model.facts(placesReady: [], now: now)
                    XCTAssertEqual(factsBefore.tipsAreOn, tipsAreOnBefore, name)
                    XCTAssertEqual(Set(factsBefore.seen), Set(seenBefore), name)
                    XCTAssertEqual(factsBefore.hoursSinceLastTip, hoursBefore, name)
                    model.close(tipShownBefore, .closed, now: now)
                }
                if action["shown"] != nil {
                    if tipShownBefore == nil {
                        model.showWhatIsDue(placesReady: Set(tipsActedOn), now: now)
                    }
                    XCTAssertEqual(model.showing, tipsActedOn.first, name)
                } else if action["closed"] != nil {
                    XCTAssertNil(model.showing, name)
                } else if action["turnedOff"] as? Bool == true {
                    model.changeTheSwitch(to: false)
                } else if action["turnedOn"] as? Bool == true {
                    model.changeTheSwitch(to: true)
                } else if let used = action["used"] as? [String] {
                    for tip in try TipsContractTests.tips(used) {
                        model.noteUse(ofTheFeatureOf: tip)
                    }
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
            let nextLaunch: TipsModel = self.model(suite, running: runningAfterwards)
            for (reader, whose) in [(model, "this launch"), (nextLaunch, "the next launch")] {
                let facts: TipRules.Facts = reader.facts(placesReady: [], now: now)
                XCTAssertEqual(facts.tipsAreOn, after["tipsAreOn"] as? Bool, "\(name), \(whose)")
                XCTAssertEqual(facts.seen.sorted(), (after["seen"] as? [String])?.sorted(), "\(name), \(whose)")
                XCTAssertEqual(facts.hoursSinceLastTip, after["hoursSinceLastTip"] as? Int, "\(name), \(whose)")
                XCTAssertEqual(facts.used, after["used"] as? [String], "\(name), \(whose)")
            }
        }
    }

    // MARK: - Tests: which course, and where

    /// `whichCourse`: both tables, held as they are in the contract.
    func testTheTablesOfCoursesAreTheContracts() throws {
        let whichCourse: [String: Any] = try XCTUnwrap(try TipsContractTests.subjectBlock()["whichCourse"] as? [String: Any])
        for (key, table) in [("ontario", SubjectTips.ontarioBeginnings), ("britishColumbia", SubjectTips.britishColumbiaCourses)] {
            var held: [String: [String]] = [:]
            for (tip, codes) in table {
                held[tip.rawValue] = codes
            }
            XCTAssertEqual(held, whichCourse[key] as? [String: [String]], key)
        }
    }

    func testEveryCourseCodeGetsTheContractsTip() throws {
        let whichCourse: [String: Any] = try XCTUnwrap(try TipsContractTests.subjectBlock()["whichCourse"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(whichCourse["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 51)
        for testCase in cases {
            let code: String = try XCTUnwrap(testCase["code"] as? String)
            XCTAssertEqual(SubjectTips.tip(forCourseCode: code)?.rawValue, testCase["expect"] as? String, "“\(code)”")
        }
    }

    /// `place.defaults` with the case's `given` laid over it.
    static func window(_ given: [String: Any]) throws -> SubjectTips.Window {
        let place: [String: Any] = try XCTUnwrap(try subjectBlock()["place"] as? [String: Any])
        var values: [String: Any] = try XCTUnwrap(place["defaults"] as? [String: Any])
        for (key, value) in given {
            values[key] = value
        }
        XCTAssertEqual(
            Set(values.keys),
            ["course_code", "class_page_scheme", "kept_for_reference", "locale", "selected", "obsidianIsInstalled"],
            "something the mac does not ask"
        )
        let selections: [String: SubjectTips.Selection] = [
            "section": .section, "courseSettings": .courseSettings, "coursePlanning": .coursePlanning,
        ]
        return SubjectTips.Window(
            courseCode: try XCTUnwrap(values["course_code"] as? String),
            classPageScheme: try XCTUnwrap(ClassPageScheme(rawValue: try XCTUnwrap(values["class_page_scheme"] as? String))),
            isKeptForReference: try XCTUnwrap(values["kept_for_reference"] as? Bool),
            locale: try XCTUnwrap(values["locale"] as? String),
            selected: try XCTUnwrap(selections[try XCTUnwrap(values["selected"] as? String)]),
            obsidianIsInstalled: try XCTUnwrap(values["obsidianIsInstalled"] as? Bool)
        )
    }

    func testEveryPlaceIsReadyAsTheContractSays() throws {
        let place: [String: Any] = try XCTUnwrap(try TipsContractTests.subjectBlock()["place"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(place["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 13)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let window: SubjectTips.Window = try TipsContractTests.window(try XCTUnwrap(testCase["given"] as? [String: Any]))
            XCTAssertEqual(SubjectTips.tipWithItsPlaceReady(in: window)?.rawValue, testCase["expect"] as? String, name)
        }
    }

    /// `place.rule`: no place while `waitsFor` is there, the tip's own once it
    /// is taken out. A loop over the tips, so the piece that finishes a
    /// feature and takes the field out changes nothing here.
    func testATipThatWaitsForItsFeatureHasNoPlace() throws {
        let whichCourse: [String: Any] = try XCTUnwrap(try TipsContractTests.subjectBlock()["whichCourse"] as? [String: Any])
        let beginnings: [String: [String]] = try XCTUnwrap(whichCourse["ontario"] as? [String: [String]])
        let contractTips: [[String: Any]] = try TipsContractTests.subjectList("tips")
        XCTAssertEqual(contractTips.count, 11)
        for contractTip in contractTips {
            let id: String = try XCTUnwrap(contractTip["id"] as? String)
            let tip: PlantoirTip = try XCTUnwrap(PlantoirTip(rawValue: id), id)
            let beginning: String = try XCTUnwrap(beginnings[id]?.first, id)
            var codes: [String] = []
            for entry in CourseCatalog.ontarioEntries {
                if entry.code.hasPrefix(beginning) {
                    codes.append(entry.code)
                }
            }
            let code: String = try XCTUnwrap(codes.min(), id)
            let window: SubjectTips.Window = try TipsContractTests.window([
                "course_code": code, "selected": tip == .showDatesInFrench ? "courseSettings" : "section",
            ])
            let isWaiting: Bool = contractTip["waitsFor"] != nil
            XCTAssertEqual(SubjectTips.tipWithItsPlaceReady(in: window), isWaiting ? nil : tip, "\(id), \(code)")
            XCTAssertNil(SubjectTips.tipWithItsPlaceReady(in: window, waiting: [tip]), "\(id), \(code), while it waits")
            XCTAssertEqual(SubjectTips.tipWithItsPlaceReady(in: window, waiting: []), tip, "\(id), \(code), once it does not")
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
        let firstShown: String = shown.replacingOccurrences(of: "{title}", with: first.title)
        let secondShown: String = shown.replacingOccurrences(of: "{title}", with: second.title)
        let closed: String = try XCTUnwrap(templates[ActivityTrail.Event.tipClosed.rawValue])
        let closedWithItsButton: String = closed
            .replacingOccurrences(of: "[, with {button}]", with: ", with Show How in Help")
            .replacingOccurrences(of: "{title}", with: first.title)
        let closedPlainly: String = closed
            .replacingOccurrences(of: "[, with {button}]", with: "")
            .replacingOccurrences(of: "{title}", with: second.title)
        let turnedOff: String = try XCTUnwrap(templates[ActivityTrail.Event.tipsTurnedOffOrOn.rawValue])
            .replacingOccurrences(of: "{off | on}", with: "off")
        let turnedOn: String = turnedOff.replacingOccurrences(of: "turned off", with: "turned on")
        let shownAgain: String = try XCTUnwrap(templates[ActivityTrail.Event.tipsShownAgain.rawValue])

        let suite: String = freshSuite()
        PlantoirDefaults.defaults(for: .suite(name: suite)).set("1.9.3", forKey: TipsModel.firstReleaseKey)
        let model: TipsModel = model(suite)
        let lines: [String] = trailLines {
            model.showWhatIsDue(placesReady: [first], now: now)
            model.close(first, .itsButton, now: now)
            model.close(first, .itsButton, now: now)
            model.close(second, .closed, now: now)
            model.changeTheSwitch(to: false)
            model.changeTheSwitch(to: false)
            model.changeTheSwitch(to: true)
            model.showTipsAgain()
        }
        XCTAssertEqual(lines, [firstShown, closedWithItsButton, secondShown, closedPlainly, turnedOff, turnedOn, shownAgain])
    }

    /// `actionRule`: turning tips off takes away the tip that is showing.
    func testTurningTipsOffTakesAwayTheTipThatIsShowing() {
        let model: TipsModel = model(freshSuite())
        _ = trailLines {
            model.showWhatIsDue(placesReady: [.newToPlantoir], now: now)
            XCTAssertEqual(model.showing, .newToPlantoir)
            model.changeTheSwitch(to: false)
        }
        XCTAssertNil(model.showing)
    }

    /// A tip left open for days stays: the next one waits for it to go.
    func testNothingReplacesTheTipThatIsShowing() {
        let suite: String = freshSuite()
        UserDefaults(suiteName: suite)?.set("1.9.0", forKey: TipsModel.firstReleaseKey)
        let model: TipsModel = model(suite)
        _ = trailLines {
            model.showWhatIsDue(placesReady: [.planYourUnits], now: now)
            model.showWhatIsDue(placesReady: [.findAnswersInHelp], now: now.addingTimeInterval(60 * 60 * 48))
            XCTAssertEqual(model.showing, .planYourUnits)
            model.close(.planYourUnits, .placeGone, now: now)
            model.showWhatIsDue(placesReady: [.findAnswersInHelp], now: now.addingTimeInterval(60 * 60 * 48))
            XCTAssertEqual(model.showing, .findAnswersInHelp)
        }
    }

    // MARK: - Tests: while a tip is showing

    /// `whenATipIsShowing`: what takes a tip away, and what follows it, each
    /// case through the model with the tip on screen. A click elsewhere and a
    /// greyed control call nothing here: `TipPlacesTests` has them in a window.
    func testWhatTakesATipAwayAndWhatFollowsIt() throws {
        let block: [String: Any] = try XCTUnwrap(try TipsContractTests.block()["whenATipIsShowing"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertEqual(cases.count, 17)
        let kindsMet: Set<String> = try goThroughShowingCases(cases)
        XCTAssertTrue(kindsMet.contains("shownAgain"), "Show Tips Again with a tip open")
        XCTAssertEqual(kindsMet.count, 9, "every kind the contract names: \(kindsMet.sorted())")
    }

    /// `subjectTips.showingCases`: a subject tip goes, and is followed, as any
    /// other.
    func testWhatTakesASubjectTipAwayAndWhatFollowsIt() throws {
        let cases: [[String: Any]] = try TipsContractTests.subjectList("showingCases")
        XCTAssertEqual(cases.count, 7)
        _ = try goThroughShowingCases(cases)
    }

    /// Runs each case, and answers the kinds of thing that happened in them.
    func goThroughShowingCases(_ cases: [[String: Any]]) throws -> Set<String> {
        var kindsMet: Set<String> = []
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let tip: PlantoirTip = try XCTUnwrap(PlantoirTip(rawValue: try XCTUnwrap(testCase["showing"] as? String)), name)
            let happens: String = try XCTUnwrap(testCase["happens"] as? String, name)
            var expected: PlantoirTip?
            if let id = testCase["expect"] as? String {
                expected = try XCTUnwrap(PlantoirTip(rawValue: id), name)
            }
            var given: [String: Any] = (testCase["given"] as? [String: Any]) ?? [:]
            let seen: [String] = (given["seen"] as? [String]) ?? [tip.rawValue]
            given["seen"] = seen
            let facts: TipRules.Facts = try TipsContractTests.facts(of: ["given": given])

            // The tip is brought on screen as a teacher meets it: due, or
            // following one that was closed.
            let suite: String = freshSuite()
            let defaults: UserDefaults = PlantoirDefaults.defaults(for: .suite(name: suite))
            var seenBefore: [String] = []
            for id in seen {
                if id != tip.rawValue {
                    seenBefore.append(id)
                }
            }
            var firstToShow: PlantoirTip = tip
            if tip == .tipsCanBeTurnedOff {
                firstToShow = try XCTUnwrap(PlantoirTip(rawValue: try XCTUnwrap(seenBefore.popLast(), name)))
            }
            write(tipsAreOn: facts.tipsAreOn, seen: seenBefore, used: facts.used, hours: nil, into: defaults)
            defaults.set(facts.firstRelease, forKey: TipsModel.firstReleaseKey)
            let model: TipsModel = model(suite, running: facts.runningRelease)
            let place: UUID = UUID()
            var idBefore: UUID = model.showingID
            let lines: [String] = trailLines {
                model.placeIsHere(place, for: firstToShow, in: nil, isReady: true)
                model.showWhatIsDue(placesReady: [firstToShow], now: now)
                if firstToShow != tip {
                    model.close(firstToShow, .closed, now: now)
                }
                XCTAssertEqual(model.showing, tip, name)
                XCTAssertEqual(Set(model.seen), Set(seen), name)
                idBefore = model.showingID
                switch happens {
                case "closed":
                    model.close(tip, .closed, now: now)
                case "itsButton":
                    model.close(tip, .itsButton, now: now)
                case "used":
                    model.noteUse(ofTheFeatureOf: tip)
                    XCTAssertTrue(model.used.contains(tip.rawValue), "\(name): kept too")
                case "anotherFeatureUsed":
                    model.noteUse(ofTheFeatureOf: tip == .planYourUnits ? .findAnswersInHelp : .planYourUnits)
                case "placeGone":
                    model.close(tip, .placeGone, now: now)
                case "greyed":
                    model.placeIsHere(place, for: firstToShow, in: nil, isReady: false)
                case "turnedOff":
                    model.changeTheSwitch(to: false)
                case "shownAgain":
                    model.showTipsAgain()
                    XCTAssertEqual(model.seen, [], name)
                case "clickElsewhere":
                    break
                default:
                    XCTFail("\(name): something the mac does not know: \(happens)")
                }
            }
            kindsMet.insert(happens)
            XCTAssertEqual(model.showing, expected, name)
            if let expected, expected != tip {
                XCTAssertNotEqual(model.showingID, idBefore, "\(name): a showing of its own")
                XCTAssertTrue(model.seen.contains(expected.rawValue), name)
                XCTAssertNotNil(model.lastShown, name)
                XCTAssertEqual(lines.last, TipsTrail.shownLine(expected), "\(name): a line of its own")
            }
        }
        return kindsMet
    }

    /// At 2.1 nothing follows: how to turn tips off retired with the seven.
    /// No contract case runs at 2.1, so it is asked of the rule itself.
    func testNothingFollowsAtALaterRelease() throws {
        let facts: TipRules.Facts = try TipsContractTests.facts(
            of: ["given": ["runningRelease": "2.1.0", "seen": ["planYourUnits"], "hoursSinceLastTip": 0]]
        )
        XCTAssertNil(TipRules.tipToFollow(tipThatWent: .planYourUnits, .closed, facts))
    }

    /// Show Tips Again takes the tip away, and it is due again at once.
    func testShowTipsAgainTakesAwayTheTipAndNothingFollows() {
        let suite: String = freshSuite()
        UserDefaults(suiteName: suite)?.set("1.9.0", forKey: TipsModel.firstReleaseKey)
        let model: TipsModel = model(suite)
        let lines: [String] = trailLines {
            model.showWhatIsDue(placesReady: [.seeWhatYourCourseCovers], now: now)
            model.showTipsAgain()
            XCTAssertNil(model.showing)
            model.showWhatIsDue(placesReady: [.seeWhatYourCourseCovers], now: now)
        }
        XCTAssertEqual(model.showing, .seeWhatYourCourseCovers)
        XCTAssertEqual(lines, [
            TipsTrail.shownLine(.seeWhatYourCourseCovers), TipsTrail.shownAgainLine,
            TipsTrail.shownLine(.seeWhatYourCourseCovers),
        ])
    }

    /// VoiceOver's words, a full stop between the two parts.
    func testWhatVoiceOverSays() {
        XCTAssertEqual(PlantoirTip.tipsCanBeTurnedOff.spoken, "Tips can be turned off. Use the switch in Settings.")
        XCTAssertTrue(PlantoirTip.newToPlantoir.spoken.hasPrefix("New to Plantoir? "))
    }

    // MARK: - Tests: the switch as a step

    /// `settingsSwitch.undo`: one step a change, made by Settings or by Show
    /// Tips Again when tips were off. Undo of it changes the switch and
    /// nothing else, and takes away a tip that is showing.
    func testAChangeOfTheSwitchIsOneStepAndUndoChangesNothingElse() throws {
        let suite: String = freshSuite()
        let model: TipsModel = model(suite)
        let journal: UndoJournal = UndoJournal(folderURL: listFolder)
        let places: UndoAppPreferences = UndoAppPreferences(store: .suite(name: suite))
        _ = try trailLines {
            model.noteUse(ofTheFeatureOf: .planYourUnits)
            model.showTipsAgain()
            XCTAssertEqual(try journal.read().records.count, 0, "tips were on already, so nothing to undo")
            model.changeTheSwitch(to: false)
            model.noteUse(ofTheFeatureOf: .planYourUnits)
            XCTAssertEqual(try journal.read().records.count, 1)
            model.showTipsAgain()
            XCTAssertEqual(try journal.read().records.count, 2, "Show Tips Again turned them on: the switch's step")
            model.showWhatIsDue(placesReady: [.newToPlantoir], now: now)
            XCTAssertEqual(model.showing, .newToPlantoir)
            XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in nil }, places: places), .undone(seq: 2))
        }
        XCTAssertFalse(model.tipsAreOn)
        XCTAssertNil(model.showing, "the Undo took the tip away")
        XCTAssertEqual(model.used, [], "what Show Tips Again forgot stays forgotten")
        XCTAssertEqual(model.seen, ["newToPlantoir"])
        XCTAssertEqual(try journal.read().records.count, 2, "showing the Undo made no step")
        XCTAssertEqual(journal.undoNewest(resolveRoot: { _ in nil }, places: places), .undone(seq: 1))
        XCTAssertTrue(model.tipsAreOn)
    }

    /// The switch's words and pane, and the menu item, are the contract's.
    func testTheSwitchAndTheMenuItemAreTheContracts() throws {
        let block: [String: Any] = try TipsContractTests.block()
        let settingsSwitch: [String: Any] = try XCTUnwrap(block["settingsSwitch"] as? [String: Any])
        XCTAssertEqual(TipsWording.settingLabel, settingsSwitch["label"] as? String)
        XCTAssertEqual(TipsWording.paneTitle, settingsSwitch["pane"] as? String)
        XCTAssertEqual(TipsWording.menuItem, (block["helpMenu"] as? [String: Any])?["item"] as? String)
    }
}
