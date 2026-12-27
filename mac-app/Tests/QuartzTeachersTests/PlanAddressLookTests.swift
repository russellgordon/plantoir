import Synchronization
import XCTest
@testable import QuartzTeachers

/// Looking again at unit plans whose address may still be open (#1087,
/// ruling 187): contracts/shared-rules.json → unitPlanning.share.lookAgain
/// and watchedAddresses, every answer a stand-in's and the clock the test's
/// own. Nothing here asks a website, waits, or reads a token.
@MainActor
final class PlanAddressLookTests: XCTestCase {

    // MARK: - Types

    /// Answers in the web's place, and writes down everything it was asked.
    nonisolated final class StandIn: PlanAddressAsking {

        // MARK: - Stored properties

        struct State {
            var answers: [String: [String]] = [:]
            var visits: [String] = []
            var turnsStarted: Int = 0
            var clock: Double = 0
        }

        let state: Mutex<State>
        let mainAddress: String

        /// The date as the look begins; the clock above moves it on.
        let beganAt: Date

        /// Run on the main actor as each turn ends, with how many have ended.
        /// The look goes no further until it returns.
        let afterTurn: @MainActor @Sendable (Int) async -> Void

        // MARK: - Initializer

        init(
            mainAddress: String, answers: [String: [String]], beganAt: Date = Date(),
            afterTurn: @escaping @MainActor @Sendable (Int) async -> Void = { (_: Int) in }
        ) {
            self.mainAddress = mainAddress
            self.beganAt = beganAt
            self.afterTurn = afterTurn
            var start: State = State()
            start.answers = answers
            state = Mutex(start)
        }

        // MARK: - Functions

        /// One of the contract's words, as an answer.
        static func answer(_ word: String) -> PlanAddressLook.Answer {
            if let status = Int(word) {
                return PlanAddressLook.Answer(status: status)
            }
            return PlanAddressLook.Answer(
                status: nil,
                nameNotFound: word.hasPrefix("nameNotFound"),
                handshakeRefused: word.hasPrefix("handshakeRefused")
            )
        }

        func visit(_ address: String) async -> PlanAddressLook.Answer {
            return state.withLock { (state: inout State) -> PlanAddressLook.Answer in
                if address == mainAddress {
                    state.turnsStarted += 1
                }
                state.visits.append(address)
                let words: [String] = state.answers[address] ?? ["noAnswer"]
                let place: Int = min(max(state.turnsStarted, 1), words.count) - 1
                return StandIn.answer(words[place])
            }
        }

        /// What Cloudflare's service answers beside one of the contract's words.
        static func project(beside word: String) -> PlanAddressLook.ProjectAnswer {
            if word.hasSuffix("Offline") {
                return .unknown
            }
            if word.hasSuffix("StillListed") {
                return .there
            }
            return .gone
        }

        func whatCloudflareSays(aboutProject name: String) async -> PlanAddressLook.ProjectAnswer {
            return state.withLock { (state: inout State) -> PlanAddressLook.ProjectAnswer in
                for words in state.answers.values {
                    for word in words {
                        let answer: PlanAddressLook.ProjectAnswer = StandIn.project(beside: word)
                        if answer != .gone {
                            return answer
                        }
                    }
                }
                return name == "x" ? .gone : .unknown
            }
        }

        func date() -> Date {
            return beganAt.addingTimeInterval(seconds())
        }

        func seconds() -> Double {
            return state.withLock { (state: inout State) -> Double in
                return state.clock
            }
        }

        func pause(seconds: Double) async {
            let turns: Int = state.withLock { (state: inout State) -> Int in
                state.clock += seconds
                return state.turnsStarted
            }
            await afterTurn(turns)
        }

        var visits: [String] {
            return state.withLock { (state: inout State) -> [String] in
                return state.visits
            }
        }
    }

    // MARK: - Stored properties

    private var previousStore: ProblemReportStore = ActivityTrail.store
    private var folderURL: URL = FileManager.default.temporaryDirectory

    static let mainAddress: String = "https://x.pages.dev/"
    static let copyAddress: String = "https://abcd1234.x.pages.dev/"

    // MARK: - Set up and tear down

    override func setUp() async throws {
        folderURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("plan-look-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
        previousStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: folderURL.appendingPathComponent("trail"))
        CourseActivity.reset()
    }

    override func tearDown() async throws {
        CourseActivity.reset()
        ActivityTrail.store = previousStore
        try? FileManager.default.removeItem(at: folderURL)
    }

    // MARK: - Functions

    private static func share() throws -> [String: Any] {
        let contracts: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: contracts)) as? [String: Any]
        )
        let planning: [String: Any] = try XCTUnwrap(rules["unitPlanning"] as? [String: Any])
        return try XCTUnwrap(planning["share"] as? [String: Any])
    }

    private static func section(_ key: String) throws -> [String: Any] {
        return try XCTUnwrap(try share()[key] as? [String: Any])
    }

    private func course(_ code: String) -> Course {
        return Course(
            code: code, directoryURL: folderURL.appendingPathComponent("courses/\(code)", isDirectory: true),
            configuration: CourseConfiguration(values: ["course_code": code], lastSavedData: Data())
        )
    }

    /// Writes the 2026 marker of a course and gives back its place.
    private func write(_ marker: [String: Any], for course: Course) throws -> URL {
        let markerURL: URL = PlanSharing.markerURL(courseDirectory: course.directoryURL, year: 2026)
        try FileManager.default.createDirectory(at: markerURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: marker, options: [.sortedKeys]).write(to: markerURL)
        return markerURL
    }

    private static func stoppedMarker() -> [String: Any] {
        return ["name": "x", "address": mainAddress, "state": "stopping", "asked": "open", "protected": false, "oldCopies": 0]
    }

    // MARK: - Tests: the contract's cases

    func testTheNumbersAreTheContracts() throws {
        let lookAgain: [String: Any] = try PlanAddressLookTests.section("lookAgain")
        XCTAssertEqual(lookAgain["everyMinutes"] as? Int, PlanAddressLook.everyMinutes)
        XCTAssertEqual(lookAgain["turnSeconds"] as? Double, PlanAddressLook.turnSeconds)
        let watched: [String: Any] = try PlanAddressLookTests.section("watchedAddresses")
        XCTAssertEqual(watched["inARow"] as? Int, PlanAddressLook.agreeingAnswers)
        let mainAddress: [String: Any] = try XCTUnwrap(watched["mainAddress"] as? [String: Any])
        XCTAssertEqual(mainAddress["watchedAtLeast"] as? Double, PlanAddressLook.mainWatchedSeconds)
        let aNewProject: [String: Any] = try XCTUnwrap(watched["aNewProject"] as? [String: Any])
        XCTAssertEqual(aNewProject["settledAt"] as? Double, PlanAddressLook.newProjectSettledSeconds)
    }

    func testOnlyA404SaysTheProjectIsGone() {
        XCTAssertEqual(PlanAddressAskingOverHTTPS.projectAnswer(status: 404), .gone)
        XCTAssertEqual(PlanAddressAskingOverHTTPS.projectAnswer(status: 200), .there)
        for status in [301, 400, 401, 403, 429, 500, 502] {
            XCTAssertEqual(PlanAddressAskingOverHTTPS.projectAnswer(status: status), .unknown, "\(status)")
        }
    }

    func testAnAgeThatIsNotKnownIsNeverOldEnough() throws {
        let made: Date = try XCTUnwrap(PlanAddressLook.moment("2026-12-01T12:00:00Z"))
        XCTAssertNil(PlanAddressLook.moment(nil))
        XCTAssertNil(PlanAddressLook.moment(""))
        XCTAssertNil(PlanAddressLook.moment("last week"))
        XCTAssertFalse(PlanAddressLook.hasSettled(projectMade: nil, at: made))
        XCTAssertFalse(PlanAddressLook.hasSettled(projectMade: made, at: made.addingTimeInterval(149)))
        XCTAssertTrue(PlanAddressLook.hasSettled(projectMade: made, at: made.addingTimeInterval(150)))
        XCTAssertFalse(PlanAddressLook.hasSettled(projectMade: made, at: made.addingTimeInterval(-3600)))
    }

    func testOnlyTheServersOwnRefusalIsARefusedHandshake() {
        // -9824 is what a server's handshake_failure alert gives (measured
        // against a local server, 2026-12-24); -9807 is a certificate chain.
        func failure(_ code: Int, _ streamCode: Int) -> NSError {
            return NSError(domain: NSURLErrorDomain, code: code, userInfo: ["_kCFStreamErrorCodeKey": streamCode])
        }
        XCTAssertTrue(PlanAddressAskingOverHTTPS.saysHandshakeRefused(failure(NSURLErrorSecureConnectionFailed, -9824)))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysHandshakeRefused(failure(NSURLErrorSecureConnectionFailed, -9816)))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysHandshakeRefused(failure(NSURLErrorServerCertificateUntrusted, -9807)))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysHandshakeRefused(failure(NSURLErrorTimedOut, -9824)))
    }

    func testEveryAnswerMeansWhatTheContractSays() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try PlanAddressLookTests.section("watchedAddresses")["cases"] as? [[String: Any]])
        let columns: [(key: String, isMain: Bool, isStopping: Bool)] = [
            ("mainWithAPassword", true, false), ("copyWithAPassword", false, false),
            ("mainWhenStopping", true, true), ("copyWhenStopping", false, true),
        ]
        for testCase in cases {
            let word: String = try XCTUnwrap(testCase["answer"] as? String)
            for column in columns {
                let meaning: PlanAddressLook.Meaning = PlanAddressLook.meaning(
                    of: StandIn.answer(word), isMain: column.isMain, isStopping: column.isStopping,
                    project: StandIn.project(beside: word), projectHasSettled: !word.hasSuffix("TooYoung")
                )
                XCTAssertEqual(meaning.rawValue, testCase[column.key] as? String, "\(word), \(column.key)")
            }
        }
    }

    /// The invariant: a look changes nothing but the notice, and that only
    /// once every address is seen closed.
    func testEveryLookAgainCase() async throws {
        let lookAgain: [String: Any] = try PlanAddressLookTests.section("lookAgain")
        let cases: [[String: Any]] = try XCTUnwrap(lookAgain["cases"] as? [[String: Any]])
        let looksAt: Date = try XCTUnwrap(PlanAddressLook.moment(lookAgain["looksAt"] as? String))
        XCTAssertGreaterThanOrEqual(cases.count, 26)
        for (number, testCase) in cases.enumerated() {
            CourseActivity.reset()
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let marker: [String: Any] = try XCTUnwrap(testCase["marker"] as? [String: Any])
            let course: Course = course("SNC\(number)D")
            let markerURL: URL = try write(marker, for: course)
            var expectedContents: Data = try Data(contentsOf: markerURL)
            let held: String? = testCase["held"] as? String
            let recordChanges: Bool = testCase["recordChanges"] as? Bool ?? false
            var rewritten: [String: Any] = marker
            rewritten["units"] = 9
            let rewrittenContents: Data = try JSONSerialization.data(withJSONObject: rewritten, options: [.sortedKeys])
            if recordChanges {
                expectedContents = rewrittenContents
            }
            let folder: URL = folderURL
            if held == "before" {
                CourseActivity.beginPublish(folderPath: folder.path, courseCode: course.code, sectionNumber: PlanSharing.leaseSection)
            }
            var answers: [String: [String]] = [PlanAddressLookTests.mainAddress: try XCTUnwrap(testCase["main"] as? [String])]
            if let copy = testCase["copy"] as? [String] {
                answers[PlanAddressLookTests.copyAddress] = copy
            }
            let code: String = course.code
            let standIn: StandIn = StandIn(
                mainAddress: PlanAddressLookTests.mainAddress, answers: answers, beganAt: looksAt
            ) { (turns: Int) in
                if turns == 1 && held == "during" {
                    CourseActivity.beginPublish(folderPath: folder.path, courseCode: code, sectionNumber: PlanSharing.leaseSection)
                }
                if turns == 1 && recordChanges {
                    try? rewrittenContents.write(to: markerURL)
                }
            }
            let watcher: PlanShareWatcher = PlanShareWatcher()
            await watcher.round(folder: folder, courses: [course], asking: standIn)

            let after: String = try XCTUnwrap(testCase["after"] as? String)
            let isCleared: Bool = after != "unchanged"
            XCTAssertEqual(watcher.noticesCleared, isCleared ? 1 : 0, name)
            if let looks = testCase["looks"] as? Int {
                XCTAssertEqual(standIn.visits.count, looks, name)
            }
            if held == "before" {
                XCTAssertEqual(standIn.visits, [], name)
            }
            switch after {
            case "unchanged":
                XCTAssertEqual(try? Data(contentsOf: markerURL), expectedContents, name)
            case "removed":
                XCTAssertFalse(FileManager.default.fileExists(atPath: markerURL.path), name)
                XCTAssertNil(watcher.courseRowMark(for: course), name)
            default:
                var expected: [String: Any] = marker
                for key in ["stillOpen", "notSeenClosed", "provedProtected"] {
                    expected[key] = nil
                }
                if after == "protected" {
                    expected["state"] = "shared"
                    expected["protected"] = true
                }
                let contents: Data = try Data(contentsOf: markerURL)
                let written: NSDictionary = try XCTUnwrap(try JSONSerialization.jsonObject(with: contents) as? NSDictionary)
                XCTAssertEqual(written, expected as NSDictionary, name)
                let bar: PlanSharing.BarStatus = PlanSharing.barStatus(for: PlanSharing.marker(from: contents, year: 2026))
                XCTAssertEqual(bar, after == "protected" ? .protected : .unfinished, name)
            }
            if isCleared {
                XCTAssertGreaterThanOrEqual(standIn.seconds(), PlanAddressLook.mainWatchedSeconds, name)
            }
        }
    }

    // MARK: - Tests: only a look

    /// Every request is a GET with no body, to a secure address, and only
    /// one to Cloudflare's own service carries the token.
    func testARequestOnlyAsks() throws {
        let visit: URLRequest = try XCTUnwrap(PlanAddressAskingOverHTTPS.request(for: PlanAddressLookTests.mainAddress, token: nil))
        XCTAssertEqual(visit.httpMethod, "GET")
        XCTAssertNil(visit.httpBody)
        XCTAssertNil(visit.value(forHTTPHeaderField: "Authorization"))
        let service: URLRequest = try XCTUnwrap(
            PlanAddressAskingOverHTTPS.request(for: PlanAddressAskingOverHTTPS.service, token: "made-up")
        )
        XCTAssertEqual(service.httpMethod, "GET")
        XCTAssertNil(service.httpBody)
        XCTAssertNil(PlanAddressAskingOverHTTPS.request(for: "http://x.pages.dev/", token: nil))
        for file in ["Models/PlanAddressLook.swift", "Models/PlanShareWatcher.swift"] {
            let source: String = try AccessibilityNamesTests.source(file)
            for word in ["\"POST\"", "\"DELETE\"", "\"PUT\"", "\"PATCH\"", "uploadTask", "deploy.sh\"", ".run("] {
                XCTAssertFalse(source.contains(word), "\(file) has \(word)")
            }
        }
    }

    func testOnlyTheResolversOwnNoSuchNameCounts() {
        func failure(_ code: Int, _ domain: Int, _ detail: Int) -> NSError {
            return NSError(domain: NSURLErrorDomain, code: code, userInfo: [
                "_kCFStreamErrorDomainKey": domain, "_kCFStreamErrorCodeKey": detail,
            ])
        }
        XCTAssertTrue(PlanAddressAskingOverHTTPS.saysNoSuchName(failure(NSURLErrorCannotFindHost, 12, Int(EAI_NONAME))))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysNoSuchName(failure(NSURLErrorCannotFindHost, 12, Int(EAI_AGAIN))))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysNoSuchName(failure(NSURLErrorTimedOut, 12, Int(EAI_NONAME))))
        XCTAssertFalse(PlanAddressAskingOverHTTPS.saysNoSuchName(NSError(domain: NSURLErrorDomain, code: NSURLErrorCannotFindHost)))
    }

    // MARK: - Tests: when

    func testAClosedAddressIsOnTheTrailInTheWordsTheStopHas() async throws {
        let course: Course = course("SNC2D")
        _ = try write(PlanAddressLookTests.stoppedMarker(), for: course)
        let standIn: StandIn = StandIn(mainAddress: PlanAddressLookTests.mainAddress, answers: [PlanAddressLookTests.mainAddress: ["530"]])
        await PlanShareWatcher().round(folder: folderURL, courses: [course], asking: standIn)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: true)
        XCTAssertTrue(trail.contains("SNC2D · stopped sharing the 2026-27 unit plans (already gone)"), trail)
        XCTAssertFalse(trail.contains("pages.dev"), "never the address")
    }

    /// The warning beside every course is there before any address is asked.
    func testTheRowsAreMarkedBeforeTheFirstLook() async throws {
        let first: Course = course("SNC1D")
        let second: Course = course("SNC2D")
        _ = try write(PlanAddressLookTests.stoppedMarker(), for: first)
        _ = try write(PlanAddressLookTests.stoppedMarker(), for: second)
        let watcher: PlanShareWatcher = PlanShareWatcher()
        var markAtTheFirstTurn: String?
        let standIn: StandIn = StandIn(
            mainAddress: PlanAddressLookTests.mainAddress, answers: [PlanAddressLookTests.mainAddress: ["530"]]
        ) { (turns: Int) in
            if turns == 1 {
                markAtTheFirstTurn = watcher.courseRowMark(for: second)
            }
        }
        await watcher.round(folder: folderURL, courses: [first, second], asking: standIn)
        XCTAssertEqual(markAtTheFirstTurn, "The 2026-27 unit plans may still be open. See the Planning tab.")
        XCTAssertNil(watcher.courseRowMark(for: second), "both have closed since")
    }

    /// The folder closes part way: the look ends with nothing written, and
    /// no round follows.
    func testAClosedFolderEndsTheWatch() async throws {
        let course: Course = course("SNC2D")
        let markerURL: URL = try write(PlanAddressLookTests.stoppedMarker(), for: course)
        var watching: Task<Void, Never>?
        let standIn: StandIn = StandIn(
            mainAddress: PlanAddressLookTests.mainAddress, answers: [PlanAddressLookTests.mainAddress: ["530"]]
        ) { (turns: Int) in
            if turns == 3 {
                watching?.cancel()
            }
        }
        let folder: URL = folderURL
        var rests: Int = 0
        watching = Task { @MainActor in
            await PlanShareWatcher().watch(folder: folder, courses: { return [course] }, asking: { return standIn }, rest: {
                rests += 1
                try Task.checkCancellation()
            })
        }
        await watching?.value
        XCTAssertTrue(FileManager.default.fileExists(atPath: markerURL.path))
        XCTAssertEqual(standIn.visits.count, 3)
        XCTAssertLessThanOrEqual(rests, 1)
    }

    /// It looks as the folder opens, and again after each rest.
    func testItLooksAtOnceAndAfterEachRest() async throws {
        let course: Course = course("SNC2D")
        _ = try write(PlanAddressLookTests.stoppedMarker(), for: course)
        let standIn: StandIn = StandIn(mainAddress: PlanAddressLookTests.mainAddress, answers: [PlanAddressLookTests.mainAddress: ["200"]])
        var looksAtEachRest: [Int] = []
        await PlanShareWatcher().watch(folder: folderURL, courses: { return [course] }, asking: { return standIn }, rest: {
            looksAtEachRest.append(standIn.visits.count)
            if looksAtEachRest.count == 3 {
                throw CancellationError()
            }
        })
        XCTAssertEqual(looksAtEachRest, [1, 2, 3])
    }

    /// Two windows' rounds follow one another. The first is held part way
    /// while the second is begun. A third, of another watcher, begins after
    /// the second and waits for nobody: once it has run to its end, the
    /// second would have looked too, were it not waiting for the first.
    func testTwoRoundsNeverRunAtOnce() async throws {
        let first: Course = course("SNC1D")
        let second: Course = course("SNC2D")
        let third: Course = course("SNC3U")
        for one in [first, second, third] {
            _ = try write(PlanAddressLookTests.stoppedMarker(), for: one)
        }
        let watcher: PlanShareWatcher = PlanShareWatcher()
        let otherWatcher: PlanShareWatcher = PlanShareWatcher()
        let answers: [String: [String]] = [PlanAddressLookTests.mainAddress: ["530"]]
        let (firstIsHeld, sayFirstIsHeld) = AsyncStream<Void>.makeStream()
        let (firstMayGoOn, letFirstGoOn) = AsyncStream<Void>.makeStream()
        let askedByFirst: StandIn = StandIn(mainAddress: PlanAddressLookTests.mainAddress, answers: answers) { (_: Int) in
            sayFirstIsHeld.finish()
            for await _ in firstMayGoOn {}
        }
        let askedBySecond: StandIn = StandIn(mainAddress: PlanAddressLookTests.mainAddress, answers: answers)
        let askedByThird: StandIn = StandIn(mainAddress: PlanAddressLookTests.mainAddress, answers: answers)
        let folder: URL = folderURL

        let firstRound: Task<Void, Never> = Task { @MainActor in
            await watcher.round(folder: folder, courses: [first], asking: askedByFirst)
        }
        for await _ in firstIsHeld {}
        let secondRound: Task<Void, Never> = Task { @MainActor in
            await watcher.round(folder: folder, courses: [second], asking: askedBySecond)
        }
        // A round marks its rows as it is begun.
        while watcher.courseRowMark(for: second) == nil {
            await Task.yield()
        }
        await otherWatcher.round(folder: folder, courses: [third], asking: askedByThird)
        XCTAssertEqual(otherWatcher.noticesCleared, 1, "the round that waits for nobody ran to its end")
        XCTAssertEqual(askedByFirst.visits.count, 1, "the first round is still part way")
        XCTAssertEqual(askedBySecond.visits, [], "the second round looked while the first was under way")

        letFirstGoOn.finish()
        await firstRound.value
        await secondRound.value
        XCTAssertFalse(askedBySecond.visits.isEmpty)
        XCTAssertEqual(watcher.noticesCleared, 2)
    }

    /// The suite asks no website anything: the window's watch stays out of it.
    func testTheWindowsWatchStaysOutOfTheSuite() throws {
        let window: String = try AccessibilityNamesTests.source("Views/MainWindowView.swift")
        XCTAssertTrue(window.contains("guard let folder = workspace.workspaceURL, !WorkspaceModel.isRunningTests else {"))
    }
}
