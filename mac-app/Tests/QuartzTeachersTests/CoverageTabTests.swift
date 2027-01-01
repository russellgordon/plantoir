import XCTest
@testable import QuartzTeachers

/// The Coverage tab on a section's page (#793, 793b): every case in
/// `contracts/shared-rules.json` → `coverageTab.tab` and
/// `coverageTab.mapOfThisBuild`, deserialised and run, never retyped; every
/// sentence pinned by its key; the refresh's state across the events that
/// drive it; and a click through Open in Obsidian's own route with every
/// door to Obsidian faked.
///
/// To see each fail:
/// - `testEveryTabCase`: in `SectionTabs.shown`, append `.coverage` whatever
///   `hasCurriculum` and `recordHasMaps` say;
/// - `testEveryStateCase`: delete the `.pages` branch in
///   `CoverageTabDisplay.display` (the changed-since case fails), or the
///   `refresh == .pending` clause;
/// - `testEveryItemCase`: drop the `recorded == link.buildId` check in
///   `CoverageItem.resolve` (the older-page case opens), or the `..` refusal;
/// - `testEveryNavigationCase`: return `.handToTheApp` without `byALinkClick`;
/// - `testTheWordsAreTheContracts`: change one word in `CoverageTabWording`;
/// - `testAClickOpensThroughTheRouteAndAReferenceCourseAsksFirst`: open the
///   page with `obsidianOpening.openPage` directly instead of the route.
@MainActor
final class CoverageTabTests: XCTestCase {

    // MARK: - Stored properties

    private var rootURL: URL!
    private var previousStore: ProblemReportStore?

    // MARK: - Setting up

    override func setUp() async throws {
        rootURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("coverage-tab-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: rootURL, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail", isDirectory: true))
        SectionCoverage.shared.reset()
        ObsidianFigureAddOnsThisRun.forget()
    }

    override func tearDown() async throws {
        if let previousStore {
            ActivityTrail.store = previousStore
        }
        SectionCoverage.shared.reset()
        ObsidianFigureAddOnsThisRun.forget()
        try? FileManager.default.removeItem(at: rootURL)
    }

    private static func coverageTab() throws -> [String: Any] {
        return try SharedRulesContractTests.section("coverageTab")
    }

    private static func tab() throws -> [String: Any] {
        return try XCTUnwrap(try coverageTab()["tab"] as? [String: Any])
    }

    private func trail() -> String {
        return ActivityTrail.store.activityText(includingPrompts: false)
    }

    // MARK: - The tabs

    func testEveryTabCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["tabCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let shown: [SectionTab] = SectionTabs.shown(
                hasCurriculum: try XCTUnwrap(testCase["hasCurriculum"] as? Bool),
                recordHasMaps: try XCTUnwrap(testCase["recordHasMaps"] as? Bool),
                hasProblems: try XCTUnwrap(testCase["hasProblems"] as? Bool)
            )
            var shownNames: [String] = []
            for tab in shown {
                shownNames.append(tab.rawValue)
            }
            XCTAssertEqual(shownNames, try XCTUnwrap(testCase["expectShown"] as? [String]), name)
            let chosen: SectionTab = try XCTUnwrap(SectionTab(rawValue: try XCTUnwrap(testCase["chosen"] as? String)))
            XCTAssertEqual(SectionTabs.showing(chosen: chosen, shown: shown).rawValue, testCase["expectShowing"] as? String, name)
        }
    }

    /// `tabCases` again, from the disk through the store: "a curriculum folder
    /// holding an expectation page" is laid out as one, and a course without
    /// is given an EMPTY Curriculum folder, which must not bring the tab. Each
    /// case has a course of its own, because the pages found in a course are
    /// remembered for a moment. To see it fail: ask `resolvedFolders` instead
    /// of `mappedFolders` in `SectionCoverage.reload`.
    func testAnEmptyCurriculumFolderDoesNotBringTheTab() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["tabCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        let store: SectionCoverage = SectionCoverage.shared
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let hasCurriculum: Bool = try XCTUnwrap(testCase["hasCurriculum"] as? Bool)
            let recordHasMaps: Bool = try XCTUnwrap(testCase["recordHasMaps"] as? Bool)
            let expectShown: [String] = try XCTUnwrap(testCase["expectShown"] as? [String])
            let made: (folder: URL, course: Course) = try fixtureCourse()
            let curriculum: URL = made.course.directoryURL.appendingPathComponent("Curriculum", isDirectory: true)
            try? FileManager.default.removeItem(at: curriculum)
            try FileManager.default.createDirectory(at: curriculum, withIntermediateDirectories: true)
            made.course.configuration.sharedFolders = ["Concepts", "Curriculum"]
            made.course.configuration.curriculumFolders = ["Curriculum"]
            if hasCurriculum {
                try Data("An expectation.".utf8).write(to: curriculum.appendingPathComponent("A1.1.md"))
            }
            if recordHasMaps {
                try build("b1", course: made.course, withMap: true)
            }
            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
            let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
            XCTAssertEqual(store.entry(key).hasCurriculum, hasCurriculum, name)
            XCTAssertEqual(store.showsTheTab(key), expectShown.contains(SectionTab.coverage.rawValue), name)
        }
    }

    /// The preview takes the browser commands only on Website, and what a
    /// build raises waits only on Coverage.
    func testOnlyWebsiteReachesThePreviewAndOnlyCoverageHoldsTheAlerts() {
        XCTAssertTrue(SectionTabs.previewTakesCommands(showing: .website))
        XCTAssertFalse(SectionTabs.previewTakesCommands(showing: .coverage))
        XCTAssertFalse(SectionTabs.previewTakesCommands(showing: .problems))
        XCTAssertTrue(SectionTabs.alertsWait(showing: .coverage))
        XCTAssertFalse(SectionTabs.alertsWait(showing: .website))
        XCTAssertFalse(SectionTabs.alertsWait(showing: .problems))
    }

    // MARK: - The record

    /// `mapOfThisBuild`, the cases the Python's `coverage_tab_map_state` runs.
    func testEveryMapOfThisBuildCase() throws {
        let block: [String: Any] = try XCTUnwrap(try CoverageTabTests.coverageTab()["mapOfThisBuild"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 9)
        for (index, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let folder: URL = rootURL.appendingPathComponent("map-\(index)", isDirectory: true)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let recordURL: URL = folder.appendingPathComponent(CoverageTab.recordName)
            if let text = testCase["recordText"] as? String {
                try Data(text.utf8).write(to: recordURL)
            } else if let record = testCase["record"] as? [String: Any] {
                try JSONSerialization.data(withJSONObject: record).write(to: recordURL)
            }
            for page in (testCase["pagesOnDisk"] as? [String]) ?? [] {
                try Data("<p>map</p>".utf8).write(to: folder.appendingPathComponent(page))
            }
            let state: CoverageTab.MapState = CoverageTab.mapState(folder: folder, buildId: testCase["buildId"] as? String)
            XCTAssertEqual(state.rawValue, testCase["expect"] as? String, name)
        }
    }

    /// The tab's own reading: another version and no curriculum are told
    /// apart from no record, and the counts come through.
    func testTheReadingTellsTheEmptyKindsApart() throws {
        let folder: URL = rootURL.appendingPathComponent("kinds", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let recordURL: URL = folder.appendingPathComponent(CoverageTab.recordName)
        XCTAssertEqual(CoverageTab.read(folder: folder, buildId: "b").kind, .noRecord)
        try JSONSerialization.data(withJSONObject: ["version": 2, "buildId": "b", "page": "m.html"]).write(to: recordURL)
        XCTAssertEqual(CoverageTab.read(folder: folder, buildId: "b").kind, .otherVersion)
        try JSONSerialization.data(withJSONObject: ["version": 1, "buildId": "b", "page": NSNull(), "maps": []]).write(to: recordURL)
        XCTAssertEqual(CoverageTab.read(folder: folder, buildId: "b").kind, .noMaps)
        try Data("<p>map</p>".utf8).write(to: folder.appendingPathComponent("m.html"))
        try JSONSerialization.data(withJSONObject: [
            "version": 1, "buildId": "b", "page": "m.html", "startedNs": 1_763_000_000_000_000_000,
            "maps": [["title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 57,
                      "notYetAddressed": 12, "pages": ["A1.1": "Curriculum/A1.1.md"]]],
        ]).write(to: recordURL)
        let reading: CoverageTab.Reading = CoverageTab.read(folder: folder, buildId: "b")
        XCTAssertEqual(reading.kind, .thisBuild)
        XCTAssertTrue(reading.hasMaps)
        let record: CoverageTabRecord = try XCTUnwrap(reading.record)
        XCTAssertEqual(record.startedNs, 1_763_000_000_000_000_000)
        XCTAssertEqual(record.startedAt?.timeIntervalSince1970 ?? 0, 1_763_000_000, accuracy: 0.001)
        XCTAssertEqual(record.maps.first?.pages["A1.1"], "Curriculum/A1.1.md")
        XCTAssertEqual(CoverageTab.read(folder: folder, buildId: nil).kind, .anotherBuild, "no .build-id: never this build's")
    }

    // MARK: - What the tab shows

    func testEveryStateCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["stateCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 20)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["facts"] as? [String: Any])
            var facts: CoverageTabDisplay.Facts = CoverageTabDisplay.Facts()
            facts.record = try XCTUnwrap(CoverageTab.RecordKind(rawValue: try XCTUnwrap(given["record"] as? String)), name)
            switch try XCTUnwrap(given["refresh"] as? String) {
            case "starting":
                facts.refresh = .starting
            case "pending":
                facts.refresh = .pending
            case "didNotFinish":
                facts.refresh = .didNotFinish
            case "refused":
                facts.refresh = .refused("a reason")
            default:
                facts.refresh = .none
            }
            facts.ownBuildBeforeItsMap = try XCTUnwrap(given["ownBuildBeforeItsMap"] as? Bool)
            facts.ownBuildRunning = try XCTUnwrap(given["ownBuildRunning"] as? Bool)
            facts.deploying = try XCTUnwrap(given["deploying"] as? Bool)
            facts.elsewhere = try XCTUnwrap(given["elsewhere"] as? Bool)
            facts.otherWindow = try XCTUnwrap(given["otherWindow"] as? Bool)
            facts.changed = try XCTUnwrap(CoverageChange(rawValue: try XCTUnwrap(given["changed"] as? String)), name)
            facts.startKnown = try XCTUnwrap(given["startKnown"] as? Bool, name)
            facts.previewIsShowing = try XCTUnwrap(given["previewIsShowing"] as? Bool, name)
            facts.restartingThePreview = try XCTUnwrap(given["restartingThePreview"] as? Bool, name)
            facts.browserHasThePreview = try XCTUnwrap(given["browserHasThePreview"] as? Bool, name)
            facts.rulesCompiled = try XCTUnwrap(given["rulesCompiled"] as? Bool)
            facts.obsidianInstalled = try XCTUnwrap(given["obsidianInstalled"] as? Bool)

            let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            let shown: CoverageTabDisplay.Display = CoverageTabDisplay.display(facts)
            XCTAssertEqual(shown.kind.rawValue, expected["kind"] as? String, name)
            XCTAssertEqual(shown.lines, try XCTUnwrap(expected["lines"] as? [String]), name)
            XCTAssertEqual(shown.button, expected["button"] as? String, name)
            XCTAssertEqual(shown.buttonEnabled, expected["buttonEnabled"] as? Bool, name)
            XCTAssertEqual(shown.description, expected["description"] as? String, name)
        }
    }

    /// #831: a map that may be out of date is drawn as a caution, and the
    /// lines that are cautions are the contract's. The state Russell read
    /// ("the latest build ran its map step and made no map") carries one,
    /// and names the button the tab offers there; the ordinary state
    /// (`asOf`) carries none; and the older map's sentence is not followed
    /// by a second line saying the same.
    func testAMapThatMayBeOutOfDateIsACaution() throws {
        let tab: [String: Any] = try CoverageTabTests.tab()
        let listed: [String] = try XCTUnwrap(tab["cautionLines"] as? [String])
        XCTAssertEqual(Set(listed), CoverageTabWording.cautionLines)
        XCTAssertNotNil(tab["cautionRule"] as? String)

        var older: CoverageTabDisplay.Facts = CoverageTabDisplay.Facts()
        older.record = .anotherBuild
        older.startKnown = true
        older.changed = .none
        older.obsidianInstalled = true
        older.rulesCompiled = true
        let olderShown: CoverageTabDisplay.Display = CoverageTabDisplay.display(older)
        XCTAssertEqual(olderShown.lines.first, "olderMap")
        XCTAssertTrue(CoverageTabWording.cautionLines.contains("olderMap"), "the older map is a caution")
        XCTAssertFalse(olderShown.lines.contains("couldNotMakeAgain"), "said twice: \(olderShown.lines)")
        XCTAssertEqual(olderShown.button, "makeTheMapAgain")
        XCTAssertTrue(olderShown.buttonEnabled)
        XCTAssertTrue(CoverageTabWording.olderMap.contains(CoverageTabWording.makeTheMapAgain), "the sentence names the button by its label")
        XCTAssertTrue(CoverageTabWording.olderMapNoTime.contains(CoverageTabWording.makeTheMapAgain))

        var latest: CoverageTabDisplay.Facts = older
        latest.record = .thisBuild
        let latestShown: CoverageTabDisplay.Display = CoverageTabDisplay.display(latest)
        XCTAssertEqual(latestShown.lines.first, "asOf")
        for line in latestShown.lines {
            XCTAssertFalse(CoverageTabWording.cautionLines.contains(line), "\(line) is drawn as a caution in the ordinary state")
        }

        // The view draws the symbol, with its label, for exactly those lines.
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Section/CoverageTabView.swift")
        let view: String = try String(contentsOf: url, encoding: .utf8)
        XCTAssertNotNil(view.range(of: "if CoverageTabWording.cautionLines.contains(line) {"))
        XCTAssertNotNil(view.range(of: ".accessibilityLabel(CoverageTabWording.cautionLabel)"))
    }

    /// Every key a state can show is a sentence in `words`.
    func testEveryLineAStateShowsIsAWord() throws {
        let words: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["words"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["stateCases"] as? [[String: Any]])
        for testCase in cases {
            let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            var keys: [String] = try XCTUnwrap(expected["lines"] as? [String])
            if let button = expected["button"] as? String {
                keys.append(button)
            }
            if let description = expected["description"] as? String {
                keys.append(description)
            }
            for key in keys where key != "refusedReason" {
                XCTAssertNotNil(words[key], "\(key) is not in coverageTab.tab.words")
            }
        }
    }

    // MARK: - Where a click may go

    func testEveryNavigationCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["navigationCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 15)
        let folder: URL = rootURL.appendingPathComponent("section1/.coverage-tab", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let text: String = try XCTUnwrap(testCase["url"] as? String).replacingOccurrences(of: "{folder}", with: folder.path)
            let url: URL = try XCTUnwrap(URL(string: text), name)
            let decision: PlanNavigation.Decision = CoverageNavigation.decide(
                url: url,
                isNewWindow: try XCTUnwrap(testCase["isNewWindow"] as? Bool),
                byALinkClick: try XCTUnwrap(testCase["byALinkClick"] as? Bool),
                coverageFolder: folder
            )
            XCTAssertEqual(decision.rawValue, testCase["expect"] as? String, name)
        }
    }

    func testEveryLinkCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["linkCases"] as? [[String: Any]])
        for testCase in cases {
            let text: String = try XCTUnwrap(testCase["text"] as? String)
            var parsed: CoverageLink? = nil
            if let url = URL(string: text) {
                parsed = CoverageLink.parse(url)
            }
            if let expected = testCase["expect"] as? [String: Any] {
                let link: CoverageLink = try XCTUnwrap(parsed, text)
                XCTAssertEqual(link.buildId, expected["buildId"] as? String, text)
                XCTAssertEqual(link.map, expected["map"] as? Int, text)
                XCTAssertEqual(link.code, expected["code"] as? String, text)
            } else {
                XCTAssertNil(parsed, text)
            }
        }
    }

    /// The link the build writes (`coverageTab.link.cases`) is a link here.
    func testEveryLinkTheBuildWritesIsRead() throws {
        let block: [String: Any] = try XCTUnwrap(try CoverageTabTests.coverageTab()["link"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(block["cases"] as? [[String: Any]])
        for testCase in cases {
            let text: String = try XCTUnwrap(testCase["expect"] as? String)
            let url: URL = try XCTUnwrap(URL(string: text), text)
            let link: CoverageLink = try XCTUnwrap(CoverageLink.parse(url), text)
            XCTAssertEqual(link.buildId, testCase["buildId"] as? String)
            XCTAssertEqual(link.map, testCase["map"] as? Int)
            XCTAssertEqual(link.code, testCase["code"] as? String)
        }
    }

    // MARK: - What a click opens

    /// `itemLayout` under a temporary root, and the course folder in it.
    private func layOutTheItems() throws -> URL {
        let layout: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["itemLayout"] as? [String: Any])
        let root: URL = rootURL.appendingPathComponent("items", isDirectory: true)
        for file in try XCTUnwrap(layout["files"] as? [String]) {
            let url: URL = root.appendingPathComponent(file)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("A page.\n".utf8).write(to: url)
        }
        for folder in try XCTUnwrap(layout["folders"] as? [String]) {
            try FileManager.default.createDirectory(at: root.appendingPathComponent(folder), withIntermediateDirectories: true)
        }
        let links: [String: Any] = try XCTUnwrap(layout["links"] as? [String: Any])
        for (place, target) in links {
            let url: URL = root.appendingPathComponent(place)
            try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try FileManager.default.createSymbolicLink(atPath: url.path, withDestinationPath: try XCTUnwrap(target as? String))
        }
        return root.appendingPathComponent("course", isDirectory: true)
    }

    private func itemRecord() throws -> CoverageTabRecord {
        let given: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["itemRecord"] as? [String: Any])
        var object: [String: Any] = given
        object["version"] = 1
        object["page"] = "map.html"
        let data: Data = try JSONSerialization.data(withJSONObject: object)
        return try XCTUnwrap(CoverageTabRecord.parse(data))
    }

    func testEveryItemCase() throws {
        let course: URL = try layOutTheItems()
        let record: CoverageTabRecord = try itemRecord()
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["itemCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 12)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let click: [String: Any] = try XCTUnwrap(testCase["click"] as? [String: Any])
            let link: CoverageLink = CoverageLink(
                buildId: try XCTUnwrap(click["buildId"] as? String),
                map: try XCTUnwrap(click["map"] as? Int),
                code: try XCTUnwrap(click["code"] as? String)
            )
            let outcome: CoverageItem.Outcome = CoverageItem.resolve(link, record: record, courseFolder: course)
            let expected: String = try XCTUnwrap(testCase["expect"] as? String)
            switch outcome {
            case .open(let file, let place):
                XCTAssertEqual("open", expected, name)
                XCTAssertEqual(place, testCase["place"] as? String, name)
                XCTAssertTrue(file.path.hasPrefix(course.path + "/"), "\(name): \(file.path)")
            case .reload:
                XCTAssertEqual("reload", expected, name)
            case .notListed:
                XCTAssertEqual("notListed", expected, name)
            case .gone:
                XCTAssertEqual("gone", expected, name)
            case .outside:
                XCTAssertEqual("outside", expected, name)
            }
        }
        let noRecord: CoverageItem.Outcome = CoverageItem.resolve(
            CoverageLink(buildId: "x", map: 0, code: "A1.1"), record: nil, courseFolder: course
        )
        XCTAssertEqual(noRecord, .reload, "no record: nothing opens")
    }

    // MARK: - The words

    func testTheWordsAreTheContracts() throws {
        let words: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["words"] as? [String: Any])
        let mine: [String: String] = [
            "tabCoverage": CoverageTabWording.tabCoverage,
            "asOf": CoverageTabWording.asOf,
            "asOfNoTime": CoverageTabWording.asOfNoTime,
            "olderMap": CoverageTabWording.olderMap,
            "olderMapNoTime": CoverageTabWording.olderMapNoTime,
            "olderMapWhileBuilding": CoverageTabWording.olderMapWhileBuilding,
            "olderMapWhileBuildingNoTime": CoverageTabWording.olderMapWhileBuildingNoTime,
            "making": CoverageTabWording.making,
            "makingWithThePreview": CoverageTabWording.makingWithThePreview,
            "previewRestarts": CoverageTabWording.previewRestarts,
            "browserReload": CoverageTabWording.browserReload,
            "couldNotMakeAgain": CoverageTabWording.couldNotMakeAgain,
            "couldNotMake": CoverageTabWording.couldNotMake,
            "changedSince": CoverageTabWording.changedSince,
            "settingsChangedSince": CoverageTabWording.settingsChangedSince,
            "mayBeOutOfDate": CoverageTabWording.mayBeOutOfDate,
            "deploying": CoverageTabWording.deploying,
            "elsewhere": CoverageTabWording.elsewhere,
            "otherWindow": CoverageTabWording.otherWindow,
            "clickHint": CoverageTabWording.clickHint,
            "noObsidian": CoverageTabWording.noObsidian,
            "pageGone": CoverageTabWording.pageGone,
            "pageOutside": CoverageTabWording.pageOutside,
            "makeTheMap": CoverageTabWording.makeTheMap,
            "makeTheMapAgain": CoverageTabWording.makeTheMapAgain,
            "makeHelp": CoverageTabWording.makeHelp,
            "emptyTitle": CoverageTabWording.emptyTitle,
            "emptyDescription": CoverageTabWording.emptyDescription,
            "emptyOtherVersion": CoverageTabWording.emptyOtherVersion,
            "emptyNoCurriculum": CoverageTabWording.emptyNoCurriculum,
            "cannotShowTitle": CoverageTabWording.cannotShowTitle,
            "cannotShowDescription": CoverageTabWording.cannotShowDescription,
            "cautionLabel": CoverageTabWording.cautionLabel,
        ]
        XCTAssertEqual(Set(words.keys), Set(mine.keys), "every word in the contract is one the tab has, and no more")
        for (key, sentence) in mine {
            XCTAssertEqual(words[key] as? String, sentence, key)
            // Rule 1: plain words only.
            for machinery in ["toolchain", "script", "Docker", "container", "Quartz", "HTML", "JSON"] {
                XCTAssertFalse(sentence.contains(machinery), "\(key) mentions \(machinery)")
            }
            // Every key the view asks for is one `sentence` knows.
            XCTAssertFalse(CoverageTabWording.sentence(key).isEmpty, key)
        }
        XCTAssertEqual(
            CoverageTabWording.sentence("noObsidian"),
            CoverageTabWording.noObsidian.replacingOccurrences(of: "{machine}", with: "Mac"),
            "the machine's word is filled in"
        )
        XCTAssertEqual(SectionProblemsWording.tabWebsite, "Website")
    }

    func testTheTrailWordsAreTheContracts() throws {
        let words: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["trailWords"] as? [String: Any])
        let mine: [String: String] = [
            "looked": CoverageTabTrail.looked,
            "oneMap": CoverageTabTrail.oneMap,
            "maps": CoverageTabTrail.maps,
            "counts": CoverageTabTrail.counts,
            "changedSince": CoverageTabTrail.changedSince,
            "notThisBuild": CoverageTabTrail.notThisBuild,
            "noMapYet": CoverageTabTrail.noMapYet,
            "otherVersion": CoverageTabTrail.otherVersion,
            "noCurriculum": CoverageTabTrail.noCurriculum,
            "couldNotShow": CoverageTabTrail.couldNotShow,
            "asked": CoverageTabTrail.asked,
            "madeAgain": CoverageTabTrail.madeAgain,
            "didNotFinish": CoverageTabTrail.didNotFinish,
            "refused": CoverageTabTrail.refused,
            "leftBeforeItsBuild": CoverageTabTrail.leftBeforeItsBuild,
            "opened": CoverageTabTrail.opened,
            "didNotOpen": CoverageTabTrail.didNotOpen,
            "whyGone": CoverageTabTrail.whyGone,
            "whyOutside": CoverageTabTrail.whyOutside,
            "whyOlder": CoverageTabTrail.whyOlder,
            "whyNotListed": CoverageTabTrail.whyNotListed,
            "whyNoObsidian": CoverageTabTrail.whyNoObsidian,
        ]
        XCTAssertEqual(Set(words.keys), Set(mine.keys))
        for (key, sentence) in mine {
            XCTAssertEqual(words[key] as? String, sentence, key)
        }
    }

    /// The looked-at line carries counts and states, never an
    /// expectation's words or a path.
    func testTheLookedAtLineCarriesCountsOnly() throws {
        let record: CoverageTabRecord = try XCTUnwrap(CoverageTabRecord.parse(try JSONSerialization.data(withJSONObject: [
            "version": 1, "buildId": "b", "page": "m.html", "startedNs": NSNull(),
            "maps": [
                ["title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 57, "notYetAddressed": 12,
                 "pages": ["A1.1": "Curriculum/A1.1 Secret Words.md"]],
                ["title": "College Board Coverage", "folder": "College Board", "expectations": 10, "notYetAddressed": 1,
                 "pages": [:]],
            ],
        ])))
        let reading: CoverageTab.Reading = CoverageTab.Reading(
            kind: .anotherBuild, record: record, page: nil, folder: rootURL
        )
        let line: String = CoverageTabTrail.lookedText(reading: reading, changed: .pages, rulesCompiled: true)
        XCTAssertEqual(
            line,
            "looked at the Coverage tab: 2 maps, 67 expectations, 13 not yet addressed if every page were published; "
                + "made at an unknown time; pages have changed since; the latest build did not make it again"
        )
        XCTAssertFalse(line.contains("Secret"), "never a page's name or words")
        XCTAssertEqual(
            CoverageTabTrail.lookedText(reading: reading, changed: .none, rulesCompiled: false),
            CoverageTabTrail.filled(CoverageTabTrail.couldNotShow)
        )
        let none: CoverageTab.Reading = CoverageTab.Reading(kind: .noRecord, record: nil, page: nil, folder: rootURL)
        XCTAssertEqual(CoverageTabTrail.lookedText(reading: none, changed: .none, rulesCompiled: true),
                       "looked at the Coverage tab: no map made yet")
    }

    /// `changedSince`'s answer in the tab's words: #768's reasons, no other.
    func testTheChangeIsBuildFreshnesssOwnRule() throws {
        XCTAssertEqual(SectionCoverage.change(for: nil), .none)
        XCTAssertEqual(SectionCoverage.change(for: .pages), .pages)
        XCTAssertEqual(SectionCoverage.change(for: .clock), .clock)
        let course: URL = rootURL.appendingPathComponent("fresh", isDirectory: true)
        try FileManager.default.createDirectory(at: course, withIntermediateDirectories: true)
        try Data("page".utf8).write(to: course.appendingPathComponent("Lesson.md"))
        let now: Date = Date()
        XCTAssertEqual(BuildFreshness.changedSince(reference: now.addingTimeInterval(3600), courseFolder: course, now: now), .clock)
        XCTAssertEqual(BuildFreshness.changedSince(reference: now.addingTimeInterval(-3600), courseFolder: course, now: now), .pages)
        XCTAssertNil(BuildFreshness.changedSince(reference: now.addingTimeInterval(60), courseFolder: course, now: now.addingTimeInterval(120)))
    }

    // MARK: - What counts as a change since the map (#811)

    /// A course with one page at its top, and one waiting outside the course.
    private func courseWithAPageAtItsTop() throws -> (folder: URL, course: Course) {
        let made: (folder: URL, course: Course) = try fixtureCourse()
        try Data("Hello.".utf8).write(to: made.course.directoryURL.appendingPathComponent("Welcome.md"))
        try Data("Hello again.".utf8).write(to: made.folder.appendingPathComponent("Another page.md"))
        return made
    }

    /// The names at the top of the course that the build writes down.
    private func namesAtTheTop(of course: Course) throws -> [String] {
        var names: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: course.directoryURL.path) {
            if !name.hasPrefix(".") {
                names.append(name)
            }
        }
        return names
    }

    /// The moment a build starts, as the build takes it: the modification
    /// time of a file made now, so the filesystem's own clock is asked.
    private func buildStartsNow(course: Course) throws -> Int64 {
        let marker: URL = CoverageTab.sectionOutput(courseFolder: course.directoryURL, sectionNumber: 1)
            .appendingPathComponent(".build-started.pending")
        try? FileManager.default.removeItem(at: marker)
        try Data().write(to: marker)
        return Int64(try modificationDate(of: marker).timeIntervalSince1970 * 1_000_000_000)
    }

    private func modificationDate(of url: URL) throws -> Date {
        let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: url.path)
        return try XCTUnwrap(attributes[.modificationDate] as? Date)
    }

    /// What the tab says has changed, once the walk for a new map is back.
    private func changeSaid(
        ofMap id: String, startedNs: Int64, topNames: [String]?, madeWith: [String: Any]? = nil,
        writtenByTheBuild: Any? = nil, folder: URL, course: Course
    ) async throws -> CoverageChange {
        try build(
            id, course: course, withMap: true, startedNs: startedNs, topNames: topNames, madeWith: madeWith,
            writtenByTheBuild: writtenByTheBuild
        )
        let store: SectionCoverage = SectionCoverage.shared
        store.reload(folder: folder, course: course, sectionNumber: 1)
        let key: String = store.key(folder: folder, course: course, sectionNumber: 1)
        let giveUpAt: Date = Date().addingTimeInterval(20)
        while store.entry(key).changed == .notKnownYet && Date() < giveUpAt {
            try await Task.sleep(for: .milliseconds(10))
        }
        return store.entry(key).changed
    }

    /// #811: the build that made the map also made the course's first
    /// `.publish_state`, after its start, which moves the course folder's own
    /// time. No page changed, and the tab says nothing of the kind.
    func testWhatPlantoirMakesBesideThePagesIsNoChange() async throws {
        let made: (folder: URL, course: Course) = try courseWithAPageAtItsTop()
        let names: [String] = try namesAtTheTop(of: made.course)
        let startedNs: Int64 = try buildStartsNow(course: made.course)
        let state: URL = made.course.directoryURL.appendingPathComponent(".publish_state", isDirectory: true)
        XCTAssertFalse(FileManager.default.fileExists(atPath: state.path), "the fixture has the folder already, so this proves nothing")
        try FileManager.default.createDirectory(at: state, withIntermediateDirectories: false)
        try Data("{}".utf8).write(to: state.appendingPathComponent("section1.links-checklist.json"))
        let started: Date = Date(timeIntervalSince1970: Double(startedNs) / 1_000_000_000)
        XCTAssertGreaterThan(try modificationDate(of: made.course.directoryURL), started, "the folder's time did not move, so this proves nothing")

        let said: CoverageChange = try await changeSaid(
            ofMap: "b1", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
        )
        XCTAssertEqual(said, CoverageChange.none, "a map just made, and no page changed")
    }

    /// #811, the review's M1: a build that finds a new folder adds it to the
    /// course's settings after its map has started, and leaves a copy of the
    /// settings beside them. Neither is a page.
    func testTheCoursesSettingsWrittenAfterTheMapAreNoChange() async throws {
        let made: (folder: URL, course: Course) = try courseWithAPageAtItsTop()
        let settings: URL = made.course.directoryURL.appendingPathComponent("course_config.json")
        let copy: URL = made.course.directoryURL.appendingPathComponent("course_config.backup.json")
        try? FileManager.default.removeItem(at: copy)
        let deeper: URL = made.course.directoryURL.appendingPathComponent("A unit", isDirectory: true)
        try FileManager.default.createDirectory(at: deeper, withIntermediateDirectories: true)
        let sameNameDeeper: URL = deeper.appendingPathComponent("course_config.json")
        try Data("{}".utf8).write(to: sameNameDeeper)
        let names: [String] = try namesAtTheTop(of: made.course)
        XCTAssertTrue(names.contains("course_config.json"), "the build lists the settings")
        let startedNs: Int64 = try buildStartsNow(course: made.course)
        try Data(contentsOf: settings).write(to: settings, options: .atomic)
        let whenSaved: CoverageChange = try await changeSaid(
            ofMap: "b1", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenSaved, CoverageChange.none, "the settings were written again")

        try Data(contentsOf: settings).write(to: copy)
        let whenCopied: CoverageChange = try await changeSaid(
            ofMap: "b2", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenCopied, CoverageChange.none, "the build's copy of the settings is new")

        // Written in place, so its folder's time does not move.
        try Data("{ }".utf8).write(to: sameNameDeeper)
        let whenDeeper: CoverageChange = try await changeSaid(
            ofMap: "b3", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenDeeper, .pages, "only the settings at the top are passed over")
    }

    /// The names are read as written; anything but a list of text is a
    /// record without them.
    func testTheNamesAtTheTopAreReadAsWritten() throws {
        let cases: [(written: String, names: [String]?)] = [
            (written: "[\"Welcome.md\", \"Caf\\u00e9\"]", names: ["Welcome.md", "Caf\u{e9}"]),
            (written: "[]", names: []),
            (written: "null", names: nil),
            (written: "[\"Welcome.md\", 3]", names: nil),
            (written: "\"Welcome.md\"", names: nil),
        ]
        for one in cases {
            let text: String = "{\"version\": 1, \"buildId\": \"b\", \"page\": \"m.html\", \"topNames\": \(one.written)}"
            let record: CoverageTabRecord = try XCTUnwrap(CoverageTabRecord.parse(Data(text.utf8)), one.written)
            XCTAssertEqual(record.topNames, one.names, one.written)
        }
    }

    /// A record made before the names were kept is judged as it was.
    func testAMapWithoutTheNamesAsksTheFoldersOwnTime() async throws {
        let made: (folder: URL, course: Course) = try courseWithAPageAtItsTop()
        let startedNs: Int64 = try buildStartsNow(course: made.course)
        try FileManager.default.removeItem(at: made.course.directoryURL.appendingPathComponent("Welcome.md"))
        let said: CoverageChange = try await changeSaid(
            ofMap: "b1", startedNs: startedNs, topNames: nil, folder: made.folder, course: made.course
        )
        XCTAssertEqual(said, .pages)
    }

    /// What the course folder's own time was asked for is still told: a page
    /// deleted, renamed, moved in or edited at the top of the course.
    func testAPageChangedAtTheTopOfTheCourseIsAChange() async throws {
        for how in ["deleted", "renamed", "moved in", "edited"] {
            SectionCoverage.shared.reset()
            let made: (folder: URL, course: Course) = try courseWithAPageAtItsTop()
            let courseFolder: URL = made.course.directoryURL
            let page: URL = courseFolder.appendingPathComponent("Welcome.md")
            let names: [String] = try namesAtTheTop(of: made.course)
            let startedNs: Int64 = try buildStartsNow(course: made.course)
            let before: CoverageChange = try await changeSaid(
                ofMap: "b1", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
            )
            XCTAssertEqual(before, CoverageChange.none, how)

            switch how {
            case "deleted":
                try FileManager.default.removeItem(at: page)
            case "renamed":
                try FileManager.default.moveItem(at: page, to: courseFolder.appendingPathComponent("Start here.md"))
            case "moved in":
                try FileManager.default.moveItem(
                    at: made.folder.appendingPathComponent("Another page.md"),
                    to: courseFolder.appendingPathComponent("Another page.md")
                )
            default:
                try Data("Hello, everyone.".utf8).write(to: page)
            }
            // The same start under a new id, so the walk is waited for.
            let after: CoverageChange = try await changeSaid(
                ofMap: "b2", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
            )
            XCTAssertEqual(after, .pages, how)
        }
    }

    // MARK: - The settings the map is made from (#811, ruling 269.6)

    private static func settingsRule() throws -> [String: Any] {
        return try XCTUnwrap(try tab()["settingsTheMapIsMadeFrom"] as? [String: Any])
    }

    /// A case's settings, laid over the ones every case shares.
    private static func settings(_ own: Any?, over common: [String: Any]) throws -> [String: Any] {
        var laid: [String: Any] = common
        for (key, value) in try XCTUnwrap(own as? [String: Any]) {
            laid[key] = value
        }
        return laid
    }

    /// Every case, with the settings read from the file on disk and what the
    /// map was made with read as the record holds it.
    func testEverySettingsCase() throws {
        let rule: [String: Any] = try CoverageTabTests.settingsRule()
        let common: [String: Any] = try XCTUnwrap(rule["commonSettings"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 33)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let recordObject: [String: Any] = [
                "version": 1, "buildId": "b", "page": "m.html", "madeWith": try XCTUnwrap(testCase["madeWith"], name),
            ]
            let recordData: Data = try JSONSerialization.data(withJSONObject: recordObject)
            let madeWith: CoverageMapMadeWith = try XCTUnwrap(CoverageTabRecord.parse(recordData)?.madeWith, name)
            let now: [String: Any] = try CoverageTabTests.settings(testCase["settingsNow"], over: common)
            try JSONSerialization.data(withJSONObject: now)
                .write(to: rootURL.appendingPathComponent("course_config.json"))
            XCTAssertEqual(
                madeWith.hasChanged(inCourseFolder: rootURL), try XCTUnwrap(testCase["changed"] as? Bool, name), name
            )
        }
    }

    /// A setting the contract says the map is not made from is never a
    /// change, whatever it becomes.
    func testNoOtherSettingIsAChange() throws {
        let rule: [String: Any] = try CoverageTabTests.settingsRule()
        let common: [String: Any] = try XCTUnwrap(rule["commonSettings"] as? [String: Any])
        let first: [String: Any] = try XCTUnwrap((rule["cases"] as? [[String: Any]])?.first)
        let madeWith: CoverageMapMadeWith = try XCTUnwrap(CoverageMapMadeWith.parse(first["madeWith"]))
        let others: [String: Any] = try XCTUnwrap(rule["readButNotCompared"] as? [String: Any])
        XCTAssertGreaterThanOrEqual(others.count, 20)
        for key in others.keys {
            var now: [String: Any] = common
            now[key] = ["Something else"]
            try JSONSerialization.data(withJSONObject: now)
                .write(to: rootURL.appendingPathComponent("course_config.json"))
            XCTAssertFalse(madeWith.hasChanged(inCourseFolder: rootURL), key)
        }
        try Data("not settings".utf8).write(to: rootURL.appendingPathComponent("course_config.json"))
        XCTAssertFalse(madeWith.hasChanged(inCourseFolder: rootURL), "settings that cannot be read say nothing")
    }

    /// The tab, from the file on disk: a colour brings no line, a folder
    /// ticked under Marks does, and a page changed too is the one line said.
    func testASettingTheMapIsMadeFromIsSaidAndAPageComesFirst() async throws {
        let made: (folder: URL, course: Course) = try courseWithAPageAtItsTop()
        let settings: URL = made.course.directoryURL.appendingPathComponent("course_config.json")
        let madeWith: [String: Any] = [
            "marks": ["chosen": ["Tasks"], "used": ["Tasks"]],
            "curriculum": ["chosen": NSNull(), "used": ["Curriculum"]],
            "classPages": ["chosen": NSNull(), "used": ["All Classes"]],
            "takenOut": ["shared": [String](), "perSection": [String]()],
        ]
        try Data("{\"graded_folders\": [\"Tasks\"]}".utf8).write(to: settings)
        let names: [String] = try namesAtTheTop(of: made.course)
        let startedNs: Int64 = try buildStartsNow(course: made.course)

        try Data("{\"graded_folders\": [\"Tasks\"], \"color_schemes\": {\"section1\": \"another\"}}".utf8).write(to: settings)
        let whenRecoloured: CoverageChange = try await changeSaid(
            ofMap: "b1", startedNs: startedNs, topNames: names, madeWith: madeWith, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenRecoloured, CoverageChange.none, "a colour is not what the map is made from")

        try Data("{\"graded_folders\": [\"Tasks\", \"Tests\"]}".utf8).write(to: settings)
        let whenTicked: CoverageChange = try await changeSaid(
            ofMap: "b2", startedNs: startedNs, topNames: names, madeWith: madeWith, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenTicked, .settings)

        let withoutMadeWith: CoverageChange = try await changeSaid(
            ofMap: "b3", startedNs: startedNs, topNames: names, folder: made.folder, course: made.course
        )
        XCTAssertEqual(withoutMadeWith, CoverageChange.none, "a record that does not say what it was made with")

        try Data("Hello, everyone.".utf8).write(to: made.course.directoryURL.appendingPathComponent("Welcome.md"))
        let whenAPageToo: CoverageChange = try await changeSaid(
            ofMap: "b4", startedNs: startedNs, topNames: names, madeWith: madeWith, folder: made.folder, course: made.course
        )
        XCTAssertEqual(whenAPageToo, .pages, "only the line about pages is said")
    }

    // MARK: - The pages the build itself wrote (#811)

    /// Every case of `coverageTab.tab.whatTheBuildWrote`, as the tab meets
    /// it: everything on the disk is newer than the map, and only what the
    /// record says the build left is no change.
    func testEveryCaseOfWhatTheBuildWrote() async throws {
        let rule: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["whatTheBuildWrote"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 12)
        for (number, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let made: (folder: URL, course: Course) = try fixtureCourse()
            let courseFolder: URL = made.course.directoryURL
            // Only the case's pages: the fixture's own go.
            for entryName in try namesAtTheTop(of: made.course) {
                if !BuildFreshness.settingsFileNames.contains(entryName) {
                    try FileManager.default.removeItem(at: courseFolder.appendingPathComponent(entryName))
                }
            }
            for (place, text) in try XCTUnwrap(testCase["onDisk"] as? [String: String], name) {
                let page: URL = courseFolder.appendingPathComponent(place)
                try FileManager.default.createDirectory(
                    at: page.deletingLastPathComponent(), withIntermediateDirectories: true
                )
                try Data(text.utf8).write(to: page)
            }
            let anHourAgo: Int64 = Int64(Date().addingTimeInterval(-3600).timeIntervalSince1970 * 1_000_000_000)
            let changed: CoverageChange = try await changeSaid(
                ofMap: "case\(number)", startedNs: anHourAgo, topNames: try namesAtTheTop(of: made.course),
                writtenByTheBuild: testCase["writtenByTheBuild"], folder: made.folder, course: made.course
            )
            let isAChange: Bool = try XCTUnwrap(testCase["changed"] as? Bool, name)
            XCTAssertEqual(changed, isAChange ? CoverageChange.pages : CoverageChange.none, name)
        }
    }

    /// A deploy goes on asking every page's time: it is given no record.
    func testADeployStillAsksAPageTheBuildWrote() throws {
        let course: URL = rootURL.appendingPathComponent("deploy", isDirectory: true)
        let concepts: URL = course.appendingPathComponent("Concepts", isDirectory: true)
        try FileManager.default.createDirectory(at: concepts, withIntermediateDirectories: true)
        try Data().write(to: concepts.appendingPathComponent("index.md"))
        let written: PagesTheBuildWrote = PagesTheBuildWrote(
            // The SHA-256 of nothing.
            pages: ["Concepts/index.md": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"],
            folders: ["Concepts": ["index.md"]]
        )
        let now: Date = Date()
        let before: Date = now.addingTimeInterval(-3600)
        XCTAssertNil(BuildFreshness.changedSince(
            reference: before, courseFolder: course, now: now, topNames: ["Concepts"], writtenByTheBuild: written
        ))
        XCTAssertEqual(BuildFreshness.changedSince(reference: before, courseFolder: course, now: now), .pages)
    }

    // MARK: - The refresh, across the events that drive it

    /// A course in the fixture workspace, with its section 1's built output
    /// reachable through `.merged_output`.
    private func fixtureCourse() throws -> (folder: URL, course: Course) {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        addTeardownBlock {
            try? FileManager.default.removeItem(at: fixtureURL)
        }
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: fixtureURL.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        let output: URL = CoverageTab.sectionOutput(courseFolder: course.directoryURL, sectionNumber: 1)
        try? FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(BuildOutputLocation.linkName))
        try FileManager.default.createDirectory(at: output.appendingPathComponent(CoverageTab.folderName), withIntermediateDirectories: true)
        return (folder: fixtureURL, course: course)
    }

    /// A build of section 1 starting (`.build-id`) and, when `withMap`,
    /// writing its map and record. The build started at `startedNs`, now when
    /// it is not given; without `topNames` the record is one from before the
    /// names at the top of the course were kept.
    private func build(
        _ id: String, course: Course, withMap: Bool, startedNs: Int64? = nil, topNames: [String]? = nil,
        madeWith: [String: Any]? = nil, writtenByTheBuild: Any? = nil
    ) throws {
        let output: URL = CoverageTab.sectionOutput(courseFolder: course.directoryURL, sectionNumber: 1)
        try Data((id + "\n").utf8).write(to: output.appendingPathComponent(CoverageTab.buildIdName))
        if !withMap {
            return
        }
        let folder: URL = output.appendingPathComponent(CoverageTab.folderName)
        try Data("<p>map</p>".utf8).write(to: folder.appendingPathComponent("map-\(id).html"))
        let started: Int64 = startedNs ?? Int64(Date().timeIntervalSince1970 * 1_000_000_000)
        var record: [String: Any] = [
            "version": 1, "buildId": id, "page": "map-\(id).html", "startedNs": NSNumber(value: started),
            "maps": [["title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 3, "notYetAddressed": 1, "pages": [:]]],
        ]
        if let topNames {
            record["topNames"] = topNames
        }
        if let madeWith {
            record["madeWith"] = madeWith
        }
        if let writtenByTheBuild {
            record["writtenByTheBuild"] = writtenByTheBuild
        }
        try JSONSerialization.data(withJSONObject: record).write(to: folder.appendingPathComponent(CoverageTab.recordName))
    }

    func testARefreshIsMadeAgainWhenItsBuildWritesItsMap() throws {
        let made: (folder: URL, course: Course) = try fixtureCourse()
        let store: SectionCoverage = SectionCoverage.shared
        try build("b1", course: made.course, withMap: true)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).reading?.kind, .thisBuild)
        XCTAssertTrue(store.showsTheTab(key), "a record naming a map shows the tab")

        store.noteRefreshAsked(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).refresh, .pending)
        // The build starts: the old map is now another build's, and still making.
        try build("b2", course: made.course, withMap: false)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).reading?.kind, .anotherBuild)
        XCTAssertEqual(store.entry(key).refresh, .pending, "a reading mid-build settles nothing")
        // The map is written, then the problems line.
        try build("b2", course: made.course, withMap: true)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1, afterAMarker: true)
        XCTAssertEqual(store.entry(key).reading?.kind, .thisBuild)
        XCTAssertEqual(store.entry(key).refresh, CoverageRefresh.none, "made again, in place")
        XCTAssertTrue(trail().contains(CoverageTabTrail.asked), trail())
        XCTAssertTrue(trail().contains(CoverageTabTrail.madeAgain), trail())
    }

    func testARefreshWhoseBuildMakesNoMapDidNotFinish() throws {
        let made: (folder: URL, course: Course) = try fixtureCourse()
        let store: SectionCoverage = SectionCoverage.shared
        try build("b1", course: made.course, withMap: true)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
        store.noteRefreshAsked(folder: made.folder, course: made.course, sectionNumber: 1)
        try build("b2", course: made.course, withMap: false)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1, afterAMarker: true)
        XCTAssertEqual(store.entry(key).refresh, .didNotFinish, "its map step ran and made no map")
        XCTAssertTrue(trail().contains(CoverageTabTrail.didNotFinish), trail())
        // A later build's own map clears it.
        try build("b3", course: made.course, withMap: true)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).refresh, CoverageRefresh.none)
    }

    /// A switch of section (or Stop) ends the run before the map: settled
    /// from what is on disk, never left waiting.
    func testARunThatEndsBeforeTheMapIsSettledAndOneThatEndsAfterIsNot() throws {
        let made: (folder: URL, course: Course) = try fixtureCourse()
        let store: SectionCoverage = SectionCoverage.shared
        try build("b1", course: made.course, withMap: true)
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)

        store.noteRefreshAsked(folder: made.folder, course: made.course, sectionNumber: 1)
        store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).refresh, .didNotFinish, "stopped before .build-id moved")

        store.noteRefreshAsked(folder: made.folder, course: made.course, sectionNumber: 1)
        try build("b2", course: made.course, withMap: true)
        store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1)
        XCTAssertEqual(store.entry(key).refresh, CoverageRefresh.none, "the map was written before the run ended")

        store.noteRefreshAsked(folder: made.folder, course: made.course, sectionNumber: 1)
        store.noteRefreshRefused(folder: made.folder, course: made.course, sectionNumber: 1, reason: "A reason.")
        XCTAssertEqual(store.entry(key).refresh, .refused("A reason."))
        XCTAssertTrue(trail().contains(CoverageTabTrail.refused), trail())
    }

    /// `sequenceInterleavings`: every combination of one event at each
    /// point between the press and the build's end, generated from the
    /// contract's lists, with the outcome its rule states. To see it fail:
    /// delete the `starting` guard at the top of `SectionCoverage.settle`
    /// (the code the fix review found), and every combination with a reading
    /// during the stop starts nothing.
    func testEveryInterleaving() async throws {
        let block: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["sequenceInterleavings"] as? [String: Any])
        let first: [String] = try XCTUnwrap(block["duringTheStop"] as? [String])
        let second: [String] = try XCTUnwrap(block["afterTheStart"] as? [String])
        let third: [String] = try XCTUnwrap(block["afterTheMap"] as? [String])
        let made: (folder: URL, course: Course) = try fixtureCourse()
        let store: SectionCoverage = SectionCoverage.shared
        var ran: Int = 0
        for during in first {
            for afterStart in second {
                for afterMap in third {
                    let name: String = "\(during) / \(afterStart) / \(afterMap)"
                    store.reset()
                    ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail-\(UUID().uuidString)", isDirectory: true))
                    try build("b1", course: made.course, withMap: true)
                    store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
                    let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
                    let owner: UUID = UUID()
                    var teacherPreview: Bool = false
                    var starts: Int = 0
                    var stateAfterTheStopsEvent: CoverageRefresh = .none
                    func happen(_ event: String) {
                        switch event {
                        case "reload":
                            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
                        case "reloadAfterAMarker":
                            store.reload(folder: made.folder, course: made.course, sectionNumber: 1, afterAMarker: true)
                        case "reloadThenOwnRunEnded":
                            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
                            store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1, owner: owner)
                        case "anotherWindowLeaves":
                            store.abandonRefresh(folder: made.folder, course: made.course, sectionNumber: 1, owner: UUID())
                        case "teacherStartsAPreview":
                            teacherPreview = true
                        default:
                            break
                        }
                    }
                    await SectionCoverage.makeAgain(
                        store: store, folder: made.folder, course: made.course, sectionNumber: 1,
                        owner: owner, previewIsRunning: true,
                        aBuildIsRunning: {
                            return teacherPreview
                        },
                        stop: {
                            happen(during)
                            stateAfterTheStopsEvent = store.entry(key).refresh
                        },
                        start: {
                            starts += 1
                            return true
                        }
                    )
                    XCTAssertEqual(stateAfterTheStopsEvent, .starting, "\(name): the press survives the stop's event")
                    // The build (the refresh's, or the teacher's) begins.
                    try build("b2", course: made.course, withMap: false)
                    happen(afterStart)
                    let endedWithoutAMap: Bool = afterStart == "reloadThenOwnRunEnded" || afterStart == "reloadAfterAMarker"
                    if !endedWithoutAMap {
                        try build("b2", course: made.course, withMap: true)
                    }
                    happen(afterMap)
                    happen("reloadThenOwnRunEnded")
                    XCTAssertEqual(starts, during == "teacherStartsAPreview" ? 0 : 1, name)
                    XCTAssertEqual(store.entry(key).refresh.name, endedWithoutAMap ? "didNotFinish" : "none", name)
                    var asked: Int = 0
                    for line in ActivityTrail.store.activityText(includingPrompts: false).components(separatedBy: "\n")
                        where line.contains(CoverageTabTrail.asked) {
                        asked += 1
                    }
                    XCTAssertEqual(asked, 1, name)
                    ran += 1
                }
            }
        }
        XCTAssertEqual(ran, first.count * second.count * third.count)
        XCTAssertGreaterThanOrEqual(ran, 80)
    }

    // MARK: - A click, through Open in Obsidian's own route

    @MainActor
    final class OpenLog {
        var openedPages: [String] = []
        var openedFolders: [String] = []
    }

    private func workspace(log: OpenLog) -> WorkspaceModel {
        let settings: AppSettings = AppSettings(store: TestDefaults.makeStore())
        settings.obsidianFigureAddOns = .no
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        var opening: ObsidianOpening = ObsidianOpening()
        opening.settings = settings
        opening.isInstalled = { return true }
        opening.isRunning = { return false }
        opening.registryData = { return nil }
        opening.open = { folder, _ in
            log.openedFolders.append(folder.path)
            return .handedOver
        }
        opening.openPage = { page, _ in
            log.openedPages.append(page.path)
            return .handedOver
        }
        opening.quitAndWait = {}
        opening.reopen = { _ in }
        opening.previewedAddress = { _, _, _ in
            return nil
        }
        workspace.obsidianOpening = opening
        return workspace
    }

    func testAClickOpensThroughTheRouteAndAReferenceCourseAsksFirst() throws {
        let made: (folder: URL, course: Course) = try fixtureCourse()
        let page: URL = made.course.directoryURL.appendingPathComponent("Curriculum/A1.1.md")
        try FileManager.default.createDirectory(at: page.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data("A1.1\n".utf8).write(to: page)
        let words: String = CoverageTabTrail.clickText(.open(file: page, place: "Curriculum/A1.1"), code: "A1.1")

        let log: OpenLog = OpenLog()
        let workspace: WorkspaceModel = workspace(log: log)
        let pressed: OpenInObsidianPressed = workspace.openExpectationInObsidian(
            course: made.course, sectionNumber: 1, page: page, trailWords: words
        ) { _ in }
        XCTAssertTrue(pressed.opened)
        XCTAssertEqual(log.openedPages, [page.path], "the record's file, through the route's one door")
        XCTAssertEqual(log.openedFolders, [])
        XCTAssertTrue(trail().contains("\(made.course.code)/1 · " + words), trail())
        XCTAssertFalse(trail().contains("not a page of the preview"), "the click's own line, not the preview's")

        // A reference course asks for its note first, carrying the page.
        let notesBefore: UserDefaults = LockedPagesNote.defaults
        LockedPagesNote.defaults = TestDefaults.make()
        defer { LockedPagesNote.defaults = notesBefore }
        let referenceLog: OpenLog = OpenLog()
        let reference: WorkspaceModel = self.workspace(log: referenceLog)
        made.course.configuration.keptForReference = true
        let asked: OpenInObsidianPressed = reference.openExpectationInObsidian(
            course: made.course, sectionNumber: 1, page: page, trailWords: words
        ) { _ in }
        XCTAssertFalse(asked.opened)
        let request: LockedPagesNoteRequest = try XCTUnwrap(reference.lockedPagesNoteRequest)
        XCTAssertEqual(request.page?.path, page.path)
        reference.openInObsidianAfterTheNote(request)
        XCTAssertEqual(referenceLog.openedPages, [page.path])
    }

    /// The trail line for each click that opens nothing names the code and
    /// why, never the path, built from the contract's keys; and the line
    /// for a click that goes ahead says what was ASKED of Obsidian, not that
    /// it opened, which nothing here can confirm (#721).
    func testAClickThatOpensNothingSaysWhy() throws {
        let words: [String: Any] = try XCTUnwrap(try CoverageTabTests.tab()["trailWords"] as? [String: Any])
        func line(_ code: String, _ whyKey: String) throws -> String {
            let template: String = try XCTUnwrap(words["didNotOpen"] as? String)
            let why: String = try XCTUnwrap(words[whyKey] as? String)
            return template.replacingOccurrences(of: "{code}", with: code).replacingOccurrences(of: "{why}", with: why)
        }
        XCTAssertEqual(CoverageTabTrail.clickText(.gone, code: "A1.2"), try line("A1.2", "whyGone"))
        XCTAssertEqual(CoverageTabTrail.clickText(.outside, code: "A1.3"), try line("A1.3", "whyOutside"))
        XCTAssertEqual(CoverageTabTrail.clickText(.reload, code: "A1.1"), try line("A1.1", "whyOlder"))
        XCTAssertEqual(CoverageTabTrail.clickText(.notListed, code: "C9.9"), try line("C9.9", "whyNotListed"))
        let opened: String = CoverageTabTrail.clickText(.open(file: rootURL, place: "Curriculum/A1.1"), code: "A1.1")
        XCTAssertFalse(opened.hasPrefix("opened"), "a click cannot confirm Obsidian opened: \(opened)")
        let noObsidian: String = CoverageTabTrail.didNotOpenText(code: "A1.1", why: CoverageTabTrail.whyNoObsidian)
        XCTAssertFalse(noObsidian.contains("{machine}"), noObsidian)
        XCTAssertTrue(noObsidian.hasSuffix(CoverageTabTrail.whyNoObsidian), noObsidian)
        XCTAssertFalse(CoverageTabTrail.lookedText(
            reading: CoverageTab.Reading(kind: .noRecord, record: nil, page: nil, folder: rootURL),
            changed: .none, rulesCompiled: false
        ).contains("{machine}"))
    }

    /// `"version": true` is not version 1: JSON's true bridges to a number
    /// that reads as 1 (the 793b review's LOW 6).
    func testATrueVersionIsNotVersionOne() throws {
        let data: Data = try JSONSerialization.data(withJSONObject: ["version": true, "buildId": "b", "page": NSNull(), "maps": []])
        XCTAssertNil(CoverageTabRecord.parse(data))
        XCTAssertFalse(CoverageTabRecord.isAnotherVersion(data))
        let one: Data = try JSONSerialization.data(withJSONObject: ["version": 1, "buildId": "b", "page": NSNull(), "maps": []])
        XCTAssertNotNil(CoverageTabRecord.parse(one))
    }

    /// Only the tab's own START has its refusal said in the tab; anybody
    /// else's press, while the press is starting or its build runs, is
    /// answered as ever (the 793b review's M2, the fix review's M1 and M2).
    func testOnlyTheTabsOwnStartHasItsRefusalSaidInTheTab() async throws {
        XCTAssertTrue(SectionTabs.refusalIsTheTabs(refresh: .pending, ownStartRunning: true))
        XCTAssertFalse(SectionTabs.refusalIsTheTabs(refresh: .starting, ownStartRunning: false), "a press during the stop is somebody else's")
        XCTAssertFalse(SectionTabs.refusalIsTheTabs(refresh: .pending, ownStartRunning: false), "another press while the build runs")
        XCTAssertFalse(SectionTabs.refusalIsTheTabs(refresh: .none, ownStartRunning: false))
        XCTAssertFalse(SectionTabs.refusalIsTheTabs(refresh: .didNotFinish, ownStartRunning: false))
        // The flag is up only for the start's own call.
        let made: (folder: URL, course: Course) = try fixtureCourse()
        try build("b1", course: made.course, withMap: true)
        let store: SectionCoverage = SectionCoverage.shared
        store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
        let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
        var upDuringTheStart: Bool = false
        var upDuringTheStop: Bool = true
        await SectionCoverage.makeAgain(
            store: store, folder: made.folder, course: made.course, sectionNumber: 1, previewIsRunning: true,
            stop: {
                upDuringTheStop = store.isRunningTheTabsOwnStart(key)
            },
            start: {
                upDuringTheStart = store.isRunningTheTabsOwnStart(key)
                return true
            }
        )
        XCTAssertFalse(upDuringTheStop)
        XCTAssertTrue(upDuringTheStart)
        XCTAssertFalse(store.isRunningTheTabsOwnStart(key), "and down again after")
    }

    /// A map's web view is kept while its section is shown and released when
    /// no window shows it (the 793b review's LOW 2).
    func testAMapsWebViewGoesWithItsSection() {
        let store: SectionCoverage = SectionCoverage.shared
        store.noteShown("one")
        store.noteShown("one")
        _ = store.controller("one", open: { (_: URL) in }, cannotShow: {})
        store.noteShown("two")
        _ = store.controller("two", open: { (_: URL) in }, cannotShow: {})
        XCTAssertEqual(store.keptWebViews, ["one", "two"])
        store.noteGone("one")
        XCTAssertEqual(store.keptWebViews, ["one", "two"], "a second window still shows section one")
        store.noteGone("one")
        store.noteGone("two")
        XCTAssertEqual(store.keptWebViews, [])
    }

    // MARK: - The press, its stop and its start (the 793b review's H1)

    /// What the steps did: how often they stopped and started.
    @MainActor
    final class Counted {

        // MARK: - Stored properties

        var stops: Int = 0
        var starts: Int = 0
        var stateDuringTheStop: CoverageRefresh?
    }

    /// `sequenceCases`, through the real steps. The stop the test hands in
    /// does the case's "during the stop" steps itself, which is exactly the
    /// moment between the press and the start, with no window, no run loop
    /// and no delay. To see it fail: in `SectionCoverage.makeAgain`, call
    /// `noteRefreshAsked` after the stop instead of `beginRefresh` before
    /// it (the code the review found), and the second-press, leave and quit
    /// cases start a build.
    func testEverySequenceCase() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["sequenceCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8)
        let made: (folder: URL, course: Course) = try fixtureCourse()
        try build("b1", course: made.course, withMap: true)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let store: SectionCoverage = SectionCoverage.shared
            store.reset()
            ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail-\(UUID().uuidString)", isDirectory: true))
            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
            let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
            let counted: Counted = Counted()
            let owner: UUID = UUID()
            let otherWindow: UUID = UUID()
            var teacherPreview: Bool = false
            var oldRunRunning: Bool = false
            let refused: Bool = (testCase["startRefused"] as? Bool) ?? false
            let previewRunning: Bool = try XCTUnwrap(testCase["previewRunning"] as? Bool)
            let duringTheStop: [String] = try XCTUnwrap(testCase["duringTheStop"] as? [String])
            func press(stopSteps: [String]) async {
                await SectionCoverage.makeAgain(
                    store: store, folder: made.folder, course: made.course, sectionNumber: 1,
                    owner: owner,
                    previewIsRunning: previewRunning,
                    aBuildIsRunning: {
                        // As the page asks it: a lease taken (the teacher's
                        // press), or the runner still running.
                        return teacherPreview || oldRunRunning
                    },
                    stop: {
                        counted.stops += 1
                        for step in stopSteps {
                            switch step {
                            case "press":
                                await press(stopSteps: [])
                            case "ownRunEnded":
                                store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1, owner: owner)
                            case "reload":
                                store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
                            case "reloadThenOwnRunEnded":
                                store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
                                store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1, owner: owner)
                            case "teacherStartsAPreview":
                                teacherPreview = true
                            case "oldRunEndsLate":
                                // The old run is still running when the stop's
                                // own wait returns.
                                oldRunRunning = true
                            case "anotherWindowLeaves":
                                store.abandonRefresh(folder: made.folder, course: made.course, sectionNumber: 1, owner: otherWindow)
                            case "leave":
                                store.abandonRefresh(folder: made.folder, course: made.course, sectionNumber: 1, owner: owner)
                            case "quit":
                                store.abandonEveryRefresh()
                            default:
                                XCTFail("\(name): no step \(step)")
                            }
                        }
                        // Read AFTER the steps: none but leaving or
                        // quitting may move the press out of starting.
                        counted.stateDuringTheStop = store.entry(key).refresh
                    },
                    waitForTheOldRun: {
                        // Its end, as the runner's own event delivers it.
                        oldRunRunning = false
                    },
                    start: {
                        counted.starts += 1
                        return !refused
                    }
                )
            }
            await press(stopSteps: duringTheStop)
            let leftOrQuit: Bool = duringTheStop.contains("leave") || duringTheStop.contains("quit")
            if previewRunning && !leftOrQuit {
                XCTAssertEqual(counted.stateDuringTheStop, .starting, "\(name): still starting after every step of the stop")
            }
            for step in try XCTUnwrap(testCase["afterTheStart"] as? [String]) {
                if step == "press" {
                    await press(stopSteps: [])
                } else if step == "anotherWindowsRunEnded" {
                    store.noteOwnRunEnded(folder: made.folder, course: made.course, sectionNumber: 1, owner: otherWindow)
                }
            }
            let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            XCTAssertEqual(counted.stops, expected["stops"] as? Int, name)
            XCTAssertEqual(counted.starts, expected["starts"] as? Int, name)
            XCTAssertEqual(store.entry(key).refresh.name, expected["refresh"] as? String, name)
            let lines: [String] = ActivityTrail.store.activityText(includingPrompts: false).components(separatedBy: "\n")
            var asked: Int = 0
            for line in lines where line.contains(CoverageTabTrail.asked) {
                asked += 1
            }
            XCTAssertEqual(asked, expected["askedLines"] as? Int, name)
        }
    }

    /// The `sequenceCases` whose press is abandoned while the old preview
    /// stops, followed by what the page does when the teacher comes back: it
    /// reads the same map again, which must leave "could not be made again"
    /// standing; only a LATER build's own map clears it (`refresh`). To see it
    /// fail: delete the `refreshFrom` line in `SectionCoverage.beginRefresh`.
    func testAnAbandonedPressIsSaidUntilALaterBuildsMap() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try CoverageTabTests.tab()["sequenceCases"] as? [[String: Any]])
        let store: SectionCoverage = SectionCoverage.shared
        var abandonedCases: Int = 0
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let duringTheStop: [String] = try XCTUnwrap(testCase["duringTheStop"] as? [String])
            let leaves: Bool = duringTheStop == ["leave"]
            let quits: Bool = duringTheStop == ["quit"]
            if !leaves && !quits {
                continue
            }
            abandonedCases += 1
            let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            let expectedRefresh: String = try XCTUnwrap(expected["refresh"] as? String)
            let made: (folder: URL, course: Course) = try fixtureCourse()
            try build("b1", course: made.course, withMap: true)
            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
            let key: String = store.key(folder: made.folder, course: made.course, sectionNumber: 1)
            let owner: UUID = UUID()
            await SectionCoverage.makeAgain(
                store: store, folder: made.folder, course: made.course, sectionNumber: 1,
                owner: owner, previewIsRunning: true,
                stop: {
                    if leaves {
                        store.abandonRefresh(folder: made.folder, course: made.course, sectionNumber: 1, owner: owner)
                    } else {
                        store.abandonEveryRefresh()
                    }
                },
                start: {
                    XCTFail("\(name): nothing starts")
                    return false
                }
            )
            XCTAssertEqual(store.entry(key).refresh.name, expectedRefresh, name)

            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
            XCTAssertEqual(store.entry(key).refresh.name, expectedRefresh, "\(name): the same map read again")

            try build("b2", course: made.course, withMap: true)
            store.reload(folder: made.folder, course: made.course, sectionNumber: 1)
            XCTAssertEqual(store.entry(key).refresh, CoverageRefresh.none, "\(name): a later build's map")
        }
        XCTAssertEqual(abandonedCases, 2, "the leave and quit cases are in the contract")
    }
}
