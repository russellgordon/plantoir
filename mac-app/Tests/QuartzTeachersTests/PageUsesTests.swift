import XCTest
@testable import QuartzTeachers

/// What on a page counts as having used a tip's feature, and which pages
/// count (#1194): `contracts/shared-rules.json` → `tips.subjectTips.usedInPages`,
/// `videoEmbeds`, `modelFences.embeds` and `codeRunnerBlocks`, and
/// `contracts/file-formats.json` → `pagesAsTheyCame` and `pageOptIns`.
@MainActor
final class PageUsesTests: XCTestCase {

    // MARK: - Stored properties

    static let handoutPage: String = "---\nprintable: true\n---\n1. Factor x² + 5x + 6.\n"

    let countingBegan: Date = Date(timeIntervalSince1970: 1_800_000_000)
    let folder: URL = FileManager.default.temporaryDirectory
        .appendingPathComponent("page-uses-\(UUID().uuidString)", isDirectory: true)

    // MARK: - Functions

    override func tearDown() async throws {
        try? FileManager.default.removeItem(at: folder)
    }

    /// A course folder with one page, changed so many minutes after counting
    /// began.
    func course(_ code: String, page: String, minutesAfter: Double = 5) throws -> URL {
        let course: URL = folder.appendingPathComponent(code)
        let concepts: URL = course.appendingPathComponent("Concepts")
        try FileManager.default.createDirectory(at: concepts, withIntermediateDirectories: true)
        let file: URL = concepts.appendingPathComponent("Page.md")
        try Data(page.utf8).write(to: file)
        try FileManager.default.setAttributes(
            [.modificationDate: countingBegan.addingTimeInterval(minutesAfter * 60)], ofItemAtPath: file.path
        )
        return course
    }

    func record(_ page: String, inCourseAt course: URL) throws {
        let place: URL = PagesAsTheyCame.recordURL(inCourseAt: course)
        try FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        let digest: String = try XCTUnwrap(PagesAsTheyCame.digest(of: Data(page.utf8)))
        try XCTUnwrap(PagesAsTheyCame.adding([digest], to: nil)).write(to: place)
    }

    func isUsed(_ tip: PlantoirTip = .printAPageAsAHandout, in courses: [URL]) -> Bool {
        return PageUses.isUsed(PageUses.Reading(tip: tip, courseFolders: courses, countingBegan: countingBegan))
    }

    func block(_ path: [String]) throws -> [String: Any] {
        return try WorkLeaseLivenessTests.sharedRules(path)
    }

    func cases(_ holder: [String: Any], _ key: String = "cases", atLeast least: Int = 1) throws -> [[String: Any]] {
        let listed: [[String: Any]] = try XCTUnwrap(holder[key] as? [[String: Any]], key)
        XCTAssertGreaterThanOrEqual(listed.count, least, key)
        return listed
    }

    func page(of testCase: [String: Any]) throws -> Data {
        return Data(try XCTUnwrap(testCase["page"] as? String).utf8)
    }

    // MARK: - Tests: what a page holds

    func testEveryPageHoldsWhatTheContractSays() throws {
        let rules: [String: Any] = try block(["tips", "subjectTips", "usedInPages"])
        for testCase in try cases(rules, "holdsCases", atLeast: 19) {
            let page: Data = try page(of: testCase)
            var held: Set<String> = []
            for tip in PlantoirTip.allCases {
                if PageUses.holds(tip, page: page) {
                    held.insert(tip.rawValue)
                }
            }
            let expected: [String] = try XCTUnwrap(testCase["expect"] as? [String])
            XCTAssertEqual(held, Set(expected), "\(testCase["name"] ?? "")")
        }
    }

    /// Every tip the contract reads from the pages has a reader, but one that
    /// waits for its feature.
    func testEveryTipReadFromPagesHasAReaderOnceItsFeatureIsThere() throws {
        let holds: [String: Any] = try block(["tips", "subjectTips", "usedInPages", "holds"])
        for tip in PlantoirTip.allCases {
            let isWaiting: Bool = PlantoirTip.waitingForTheirFeature.contains(tip)
            XCTAssertEqual(PageUses.isReadFromPages(tip), holds[tip.rawValue] != nil && !isWaiting, tip.rawValue)
        }
    }

    /// The website's own cases: a video is held where the site makes a player.
    func testAVideoIsHeldWhereTheSiteMakesAPlayer() throws {
        for testCase in try cases(try block(["videoEmbeds"]), atLeast: 100) {
            let expected: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            XCTAssertEqual(
                PageUses.holds(.putAVideoOnAPage, page: try page(of: testCase)), expected["player"] != nil,
                "\(testCase["name"] ?? "")"
            )
        }
        XCTAssertFalse(PageUses.holds(.putAVideoOnAPage, page: Data("Type `![](https://vimeo.com/76979871)`.\n".utf8)))
    }

    func testAModelIsHeldWhereTheSiteShowsOne() throws {
        let embeds: [String: Any] = try block(["modelFences", "embeds"])
        XCTAssertEqual(embeds["named"] as? [String], ModelEmbeds.kinds)
        for testCase in try cases(embeds, atLeast: 12) {
            let isShown: Bool = testCase["becomes"] is String
            XCTAssertEqual(PageUses.holds(.showA3DModel, page: try page(of: testCase)), isShown, "\(testCase["name"] ?? "")")
        }
        for testCase in try cases(try block(["modelFences", "fences"]), atLeast: 6) {
            let found: [Any] = try XCTUnwrap(testCase["found"] as? [Any])
            XCTAssertEqual(PageUses.holds(.showA3DModel, page: try page(of: testCase)), !found.isEmpty, "\(testCase["name"] ?? "")")
        }
        for page in ["<!-- ![[phone-stand.stl]] -->\n", "---\ncover: \"![[phone-stand.stl]]\"\n---\nText.\n"] {
            XCTAssertFalse(PageUses.holds(.showA3DModel, page: Data(page.utf8)), page)
        }
    }

    /// A music course's tip comes at last (#679's page of Help is there), and
    /// stays away once a page has a tune, under either name the site draws.
    func testAMusicCourseGetsItsTipAndATuneOnAPageIsItsUse() throws {
        let window: SubjectTips.Window = try TipsContractTests.window(["course_code": "AMU1O"])
        XCTAssertEqual(SubjectTips.tipWithItsPlaceReady(in: window), .writeMusicStudentsCanHear)
        XCTAssertTrue(PageUses.isReadFromPages(.writeMusicStudentsCanHear))

        let fences: [String: Any] = try block(["musicFences", "fences"])
        let languages: [String] = try XCTUnwrap(fences["languages"] as? [String])
        XCTAssertEqual(languages, ["abc", "music-abc"])
        for language in languages {
            let page: String = "```" + language + "\nX:1\nK:G\nG A B c|]\n```\n"
            let withATune: URL = try course("AMU1O", page: page)
            XCTAssertTrue(isUsed(.writeMusicStudentsCanHear, in: [withATune]), language)
        }
        let withoutATune: URL = try course("AMU1O", page: "Bring your flute.\n")
        XCTAssertFalse(isUsed(.writeMusicStudentsCanHear, in: [withoutATune]))
    }

    func testAProgramIsHeldWhereTheSiteRunsOne() throws {
        let rules: [String: Any] = try block(["codeRunnerBlocks"])
        var languages: [String] = []
        for row in try cases(rules, "languages") {
            languages.append(try XCTUnwrap(row["fence"] as? String))
        }
        XCTAssertEqual(languages, CodeRunnerBlocks.languages)
        let fences: [String: Any] = try XCTUnwrap(rules["fences"] as? [String: Any])
        for testCase in try cases(fences) {
            let info: String = "\(testCase["lang"] as? String ?? "") \(testCase["meta"] as? String ?? "")"
            let optedIn: Bool = try XCTUnwrap(testCase["optedIn"] as? Bool)
            XCTAssertEqual(CodeRunnerBlocks.runs(info: info) && optedIn, testCase["runner"] as? Bool, "\(testCase["name"] ?? "")")
        }
        for testCase in try cases(try XCTUnwrap(fences["pageShapes"] as? [String: Any])) {
            let runners: Int = try XCTUnwrap(testCase["runners"] as? Int)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            XCTAssertEqual(CodeRunnerBlocks.areOn(page), runners > 0, "\(testCase["name"] ?? "")")
        }
    }

    func testASettingIsReadAsTheBuildReadsIt() throws {
        let formats: [String: Any] = try UndoContractReplay.contract("file-formats.json")
        let optIns: [String: Any] = try XCTUnwrap(formats["pageOptIns"] as? [String: Any])
        for (name, list) in [("printable", "readingCases"), ("codeRunner", "codeRunnerReadingCases")] {
            for testCase in try cases(try XCTUnwrap(optIns[list] as? [String: Any])) {
                let lines: String = try XCTUnwrap(testCase["lines"] as? [String]).joined(separator: "\n")
                let isOn: Bool = PagesAsTheyCame.isOn(name, in: "---\n" + lines + "\n---\nText.\n")
                XCTAssertEqual(isOn, testCase["optsIn"] as? Bool, lines)
            }
        }
    }

    func testATimelineIsKnownByItsFirstLine() {
        let diagrams: [(diagram: String, isOne: Bool)] = [
            ("---\ntitle: Atoms\n---\ntimeline\n    1803 : Dalton", true),
            ("%%{init: {'theme': 'base'}}%%\ntimeline\n    1803 : Dalton", true),
            ("%% Models of the atom\n\n  timeline\n    1803 : Dalton", true),
            ("graph LR\n    timeline --> B", false),
            ("---\ntitle: A timeline\n---\npie", false),
        ]
        for (diagram, isOne) in diagrams {
            let page: Data = Data(("```mermaid\n" + diagram + "\n```\n").utf8)
            XCTAssertEqual(PageUses.holds(.drawATimeline, page: page), isOne, diagram)
        }
    }

    // MARK: - Tests: which pages count

    /// Each case as a real page of a real course. A course kept for reference
    /// is left out where the reading is made (`TipsModel`), so its row is
    /// `TipPlacesTests.testACourseKeptForReferenceIsNotRead`'s.
    func testEveryPageCountsAsTheContractSays() throws {
        let rules: [String: Any] = try block(["tips", "subjectTips", "usedInPages"])
        let defaults: [String: Any] = try XCTUnwrap(rules["countsDefaults"] as? [String: Any])
        for testCase in try cases(rules, "countsCases", atLeast: 6) {
            let name: String = "\(testCase["name"] ?? "")"
            var facts: [String: Any] = defaults
            for (key, value) in try XCTUnwrap(testCase["given"] as? [String: Any]) {
                XCTAssertNotNil(defaults[key], key)
                facts[key] = value
            }
            if facts["courseIsKeptForReference"] as? Bool == true {
                continue
            }
            let isChanged: Bool = try XCTUnwrap(facts["changedSinceCountingBegan"] as? Bool)
            let made: URL = try course("SCH3U", page: PageUsesTests.handoutPage, minutesAfter: isChanged ? 5 : -5)
            if facts["putThereByPlantoir"] as? Bool == true {
                let isAsItCame: Bool = try XCTUnwrap(facts["isAsItCame"] as? Bool)
                try record(isAsItCame ? PageUsesTests.handoutPage : "---\ntitle: Water\n---\nWater.\n", inCourseAt: made)
            }
            XCTAssertEqual(isUsed(in: [made]), testCase["expect"] as? Bool, name)
            try FileManager.default.removeItem(at: made)
        }
    }

    /// A page that does not count is passed over for one that does.
    func testThePagesOfEveryCourseAreRead() throws {
        let first: URL = try course("ICS3U", page: PageUsesTests.handoutPage)
        try record(PageUsesTests.handoutPage, inCourseAt: first)
        XCTAssertFalse(isUsed(in: [first]))
        let second: URL = try course("SCH3U", page: PageUsesTests.handoutPage)
        XCTAssertTrue(isUsed(in: [first, second]))
        XCTAssertFalse(isUsed(.addAGeoGebraSketch, in: [first, second]))
    }

    // MARK: - Tests: the record

    /// `pagesAsTheyCame`, its four lists.
    func testTheRecordIsTheContracts() throws {
        let formats: [String: Any] = try UndoContractReplay.contract("file-formats.json")
        let rules: [String: Any] = try XCTUnwrap(formats["pagesAsTheyCame"] as? [String: Any])
        XCTAssertEqual(rules["settingsThatCount"] as? [String], PagesAsTheyCame.settingsThatCount)
        for testCase in try cases(rules, "digestCases", atLeast: 35) {
            var page: Data = Data((testCase["page"] as? String ?? "").utf8)
            if let written = testCase["pageBytes"] as? String {
                page = try bytes(inHexadecimal: written)
            }
            XCTAssertEqual(PagesAsTheyCame.digest(of: page), testCase["digest"] as? String, "\(testCase["name"] ?? "")")
        }
        for testCase in try cases(rules, "readingCases", atLeast: 9) {
            let read: Set<String> = PagesAsTheyCame.digests(in: file(of: testCase))
            XCTAssertEqual(read.sorted(), testCase["expect"] as? [String], "\(testCase["name"] ?? "")")
        }
        for testCase in try cases(rules, "addingCases", atLeast: 6) {
            let added: Set<String> = try digests(of: testCase["pages"])
            let expected: Data? = (testCase["expectFile"] as? String)?.data(using: .utf8)
            XCTAssertEqual(PagesAsTheyCame.adding(added, to: file(of: testCase)), expected, "\(testCase["name"] ?? "")")
        }
        for testCase in try cases(rules, "asItCameCases", atLeast: 9) {
            let written: Set<String> = try digests(of: testCase["written"])
            let isAsItCame: Bool = PagesAsTheyCame.isAsItCame(try page(of: testCase), digests: written)
            XCTAssertEqual(isAsItCame, testCase["expect"] as? Bool, "\(testCase["name"] ?? "")")
        }
    }

    func file(of testCase: [String: Any]) -> Data? {
        return (testCase["file"] as? String)?.data(using: .utf8)
    }

    func digests(of pages: Any?) throws -> Set<String> {
        var found: Set<String> = []
        for page in try XCTUnwrap(pages as? [String]) {
            if let digest = PagesAsTheyCame.digest(of: Data(page.utf8)) {
                found.insert(digest)
            }
        }
        return found
    }

    func bytes(inHexadecimal written: String) throws -> Data {
        var bytes: Data = Data()
        var rest: Substring = written.replacingOccurrences(of: " ", with: "")[...]
        while !rest.isEmpty {
            bytes.append(try XCTUnwrap(UInt8(rest.prefix(2), radix: 16)))
            rest = rest.dropFirst(2)
        }
        return bytes
    }
}
