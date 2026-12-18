import Network
import Synchronization
import XCTest
@testable import QuartzTeachers

/// What a test tells the menu about the network, the tokens in Settings ▸
/// Deploying and the clock, and where each was asked from.
final class FakeDeployFacts: Sendable {

    // MARK: - Stored properties

    /// What the test said and what the menu asked, under one lock: the
    /// menu reads off the main actor while the test changes the facts.
    struct State: Sendable {

        // MARK: - Stored properties

        var connected: Bool? = true

        var tokensGone: Set<String> = []

        /// Fixed, a day after the earlier version was made, so no case runs out.
        var clock: Date = Date(timeIntervalSince1970: 1_796_169_600)

        var askedOnTheMainThread: Bool = false

        var asked: Int = 0
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Computed properties

    /// The facts as the menu reads them.
    var facts: UndoDeployFacts {
        return UndoDeployFacts(
            isConnected: { () -> Bool? in
                return self.read { (facts: State) -> Bool? in
                    return facts.connected
                }
            },
            hasToken: { (destination: String) -> Bool? in
                return self.read { (facts: State) -> Bool? in
                    return !facts.tokensGone.contains(destination)
                }
            },
            now: { () -> Date in
                return self.read { (facts: State) -> Date in
                    return facts.clock
                }
            }
        )
    }

    // MARK: - Functions

    func setConnected(_ value: Bool?) {
        state.withLock { (facts: inout State) -> Void in
            facts.connected = value
        }
    }

    func takeTheToken(of destination: String) {
        state.withLock { (facts: inout State) -> Void in
            facts.tokensGone.insert(destination)
        }
    }

    func setNow(_ date: Date) {
        state.withLock { (facts: inout State) -> Void in
            facts.clock = date
        }
    }

    func anyOnTheMainThread() -> Bool {
        return state.withLock { (facts: inout State) -> Bool in
            return facts.askedOnTheMainThread
        }
    }

    func timesAsked() -> Int {
        return state.withLock { (facts: inout State) -> Int in
            return facts.asked
        }
    }

    private func read<Value: Sendable>(_ reading: (State) -> Value) -> Value {
        let onTheMainThread: Bool = Thread.isMainThread
        return state.withLock { (facts: inout State) -> Value in
            facts.asked += 1
            if onTheMainThread {
                facts.askedOnTheMainThread = true
            }
            return reading(facts)
        }
    }
}

/// #1071 D5: when the step Edit ▸ Undo would take next is a deploy, and
/// Plantoir knows beforehand that one of its web-host legs cannot be put
/// back (no internet; that host's token gone from Settings ▸ Deploying;
/// Netlify's earlier version older than 30 days), the item is greyed with
/// the step's title and carries the matching reason line (Russell's words,
/// Round 9 Q2; Redo's, Round 12 R1); nothing below it can be undone; the
/// facts are read off the main actor at the menu's refresh points, never a
/// host and never a timed wait.
///
/// The deploy is made by the real runner with a stand-in launcher (as
/// UndoDeployWebHostTests does); the facts are `FakeDeployFacts`, the host
/// `FakeWebsiteHost`, never a real one.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry` —
/// process-wide state — around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class UndoDeployGreyedTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var host: FakeWebsiteHost = FakeWebsiteHost()

    var facts: FakeDeployFacts = FakeDeployFacts()

    var said: [String] = []

    /// When Netlify's earlier version was made, as the stand-in says.
    static let beforeCreated: String = "2026-12-01T08:15:00.000Z"

    static let netlifyLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
        + "\"before\":\"5a9e01\",\"beforeCreated\":\"" + beforeCreated + "\",\"after\":\"6751b2\"}"

    static let cloudflareLine: String = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"cloudflare_pages\","
        + "\"project\":\"ics3u-s1\",\"before\":\"cf-old\",\"after\":\"cf-new\"}"

    let netlify: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(type: "netlify", path: "")

    let cloudflare: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(
        type: "cloudflare_pages", path: ""
    )

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    var fragmentFolder: URL {
        return courseURL.appendingPathComponent(".publish_state/section1.published-pages", isDirectory: true)
    }

    /// The day Netlify's earlier version was made.
    var createdDay: Date {
        let reader: ISO8601DateFormatter = ISO8601DateFormatter()
        reader.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return reader.date(from: UndoDeployGreyedTests.beforeCreated) ?? Date()
    }

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-deploy-greyed-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-deploy-greyed-list-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        try stubTheDeployLauncher()
        SectionWindowControllers.shared.forgetAll()
        host = FakeWebsiteHost()
        facts = FakeDeployFacts()
        facts.setNow(createdDay.addingTimeInterval(16 * 86_400))
        said = []
    }

    override func tearDown() async throws {
        XCTAssertFalse(host.anyCallOnTheMainThread(), "a web host is never called on the main thread")
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        UndoJournalLocation.folderOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
    }

    // MARK: - Helpers

    /// A stand-in `deploy.sh`: for its destination writes its fragment and
    /// prints the line `leg-<destination>.line` holds.
    func stubTheDeployLauncher() throws {
        let script: String = """
        #!/bin/bash
        dest=netlify
        while [[ $# -gt 0 ]]; do
          case "$1" in
            --target) dest="$2"; shift ;;
          esac
          shift
        done
        [[ "$dest" == "cloudflare" ]] && dest=cloudflare_pages
        leg="\(root.path)/leg-$dest"
        mkdir -p "\(fragmentFolder.path)"
        echo '{"pages":["index"]}' > "\(fragmentFolder.path)/20261217T010000Z-$dest.json"
        if [[ -f "$leg.line" ]]; then cat "$leg.line"; echo; fi
        exit 0
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        try "#!/bin/bash\nexit 0\n".write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        try UndoDeployGreyedTests.netlifyLine.write(
            to: root.appendingPathComponent("leg-netlify.line"), atomically: true, encoding: .utf8
        )
        try UndoDeployGreyedTests.cloudflareLine.write(
            to: root.appendingPathComponent("leg-cloudflare_pages.line"), atomically: true, encoding: .utf8
        )
    }

    func deploy(to destinations: [CourseConfiguration.DeployDestination]) async throws {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        let course: Course = Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: course,
            sectionNumber: 1,
            destinations: destinations,
            cloudflareAccountID: "acct",
            workingDirectory: root,
            buildReason: nil,
            maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey)
        )
    }

    func journal() throws -> UndoJournal {
        return try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root), "the deploy made a list")
    }

    func head() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).head
    }

    /// The menu's state over this folder's list, with the fake facts.
    func menuState() throws -> UndoMenuState {
        let list: UndoJournal = try journal()
        let workingFolder: URL = root
        return UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder },
            deployFacts: facts.facts
        )
    }

    /// Undo's and Redo's answers after one refresh point.
    func answers() async throws -> UndoMenuAnswers {
        let state: UndoMenuState = try menuState()
        await state.refresh()
        return state.answers
    }

    /// Chooses Edit ▸ Undo (or Redo) through the menu's own model.
    func choose(_ direction: UndoDirection) async throws {
        let state: UndoMenuState = try menuState()
        await state.refresh()
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(
                    direction, in: journal, named: named, resolveRoot: { _ in workingFolder }, places: places
                )
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (sentence: String) in
                self.said.append(sentence)
            },
            sayTitled: { (title: String, message: String) in
                self.said.append(title)
                self.said.append(message)
            },
            showSection: { (_: String, _: Int, _: String?, _: WorkspaceModel?) in }
        )
        await model.choose(direction)
    }

    func words(_ key: String, host: String) -> String {
        return UndoDeployStep.fill(UndoDeployStep.words[key] ?? "", number: 1, host: host)
    }

    /// A step from the contract's `undo.deployStepCases`, by name.
    func contractStep(_ name: String) throws -> UndoStep {
        let cases: [[String: Any]] = try XCTUnwrap(UndoContractReplay.undoBlock()["deployStepCases"] as? [[String: Any]])
        for testCase in cases where (testCase["name"] as? String ?? "").hasPrefix(name) {
            let data: Data = try JSONSerialization.data(withJSONObject: try XCTUnwrap(testCase["step"]))
            return try JSONDecoder().decode(UndoStep.self, from: data)
        }
        throw XCTSkip("no contract step named \(name)")
    }

    // MARK: - Tests

    /// (1) Offline: Undo Deploy is greyed, titled, with line 1.
    func testOfflineGreysUndoDeployWithTheInternetLine() async throws {
        try await deploy(to: [netlify])
        facts.setConnected(false)
        let undo: UndoMenuAnswer = try await answers().undo
        XCTAssertFalse(undo.isEnabled)
        XCTAssertTrue(undo.title.hasPrefix("Undo Deploy"), undo.title)
        XCTAssertEqual(undo.reason, "Connect to the internet to undo this deploy.")
    }

    /// (2) Netlify's token gone: line 2, naming Netlify.
    func testNetlifyTokenGoneNamesNetlify() async throws {
        try await deploy(to: [netlify])
        facts.takeTheToken(of: "netlify")
        let undo: UndoMenuAnswer = try await answers().undo
        XCTAssertFalse(undo.isEnabled)
        XCTAssertEqual(undo.reason, "Add your Netlify token in Settings ▸ Deploying to undo this deploy.")
    }

    /// (3) Cloudflare's token gone: line 2, naming Cloudflare.
    func testCloudflareTokenGoneNamesCloudflare() async throws {
        try await deploy(to: [cloudflare])
        facts.takeTheToken(of: "cloudflare_pages")
        let undo: UndoMenuAnswer = try await answers().undo
        XCTAssertFalse(undo.isEnabled)
        XCTAssertEqual(undo.reason, "Add your Cloudflare token in Settings ▸ Deploying to undo this deploy.")
    }

    /// (4) Netlify's earlier version 31 days old: line 3; 29 days: enabled.
    func testNetlifysThirtyDays() async throws {
        try await deploy(to: [netlify])
        facts.setNow(createdDay.addingTimeInterval(31 * 86_400))
        let old: UndoMenuAnswer = try await answers().undo
        XCTAssertFalse(old.isEnabled)
        XCTAssertEqual(old.reason, words("undoGreyedTooOld", host: "Netlify"))
        facts.setNow(createdDay.addingTimeInterval(29 * 86_400))
        let young: UndoMenuAnswer = try await answers().undo
        XCTAssertTrue(young.isEnabled)
        XCTAssertNil(young.reason)
    }

    /// (5) A folder-only deploy, offline and with no token: never greyed by
    /// these; a two-destination deploy: the first leg with a reason gives
    /// the one line.
    func testAFolderLegNeedsNoneAndTheFirstLegGivesTheLine() throws {
        let folderStep: UndoStep = try contractStep("a folder deploy")
        let offline: UndoDeployFacts = UndoDeployFacts(
            isConnected: { () -> Bool? in false },
            hasToken: { (_: String) -> Bool? in false },
            now: { () -> Date in Date(timeIntervalSince1970: 1_796_169_600) }
        )
        XCTAssertNil(UndoDeployGreying.reason(of: folderStep, direction: .backward, facts: offline))
        let twoStep: UndoStep = try contractStep("two destinations")
        let cloudflareGone: UndoDeployFacts = UndoDeployFacts(
            isConnected: { () -> Bool? in true },
            hasToken: { (destination: String) -> Bool? in destination != "cloudflare_pages" },
            now: { () -> Date in Date(timeIntervalSince1970: 1_765_000_000) }
        )
        XCTAssertEqual(
            UndoDeployGreying.reason(of: twoStep, direction: .backward, facts: cloudflareGone),
            "Add your Cloudflare token in Settings ▸ Deploying to undo this deploy."
        )
        let everyTokenGone: UndoDeployFacts = UndoDeployFacts(
            isConnected: { () -> Bool? in true },
            hasToken: { (_: String) -> Bool? in false },
            now: { () -> Date in Date(timeIntervalSince1970: 1_765_000_000) }
        )
        var firstHost: String = ""
        for op in twoStep.ops {
            if let target = op.target, let destination = UndoDeployStep.destination(ofTarget: target) {
                firstHost = UndoDeployStep.hostName(destination)
                break
            }
        }
        XCTAssertEqual(
            UndoDeployGreying.reason(of: twoStep, direction: .backward, facts: everyTokenGone),
            "Add your \(firstHost) token in Settings ▸ Deploying to undo this deploy.",
            "the first leg in the step's order gives the line"
        )
    }

    /// (6) A greyed deploy: the step below cannot be undone; choosing Undo
    /// moves nothing.
    func testTheStepBelowAGreyedDeployCannotBeReached() async throws {
        try await deploy(to: [cloudflare])
        try await deploy(to: [netlify])
        let top: UndoStepRecord = try XCTUnwrap(try head())
        facts.takeTheToken(of: "netlify")
        let undo: UndoMenuAnswer = try await answers().undo
        XCTAssertFalse(undo.isEnabled)
        try await choose(.backward)
        XCTAssertEqual(try head()?.step.seq, top.step.seq, "the greyed deploy is still the step Undo would take")
        XCTAssertEqual(host.rollBacks(), [], "nothing was rolled back")
        XCTAssertEqual(said, [])
    }

    /// (7) Every other greyed case has no reason line: nothing on the list
    /// (ruling 10), and a step greyed with its title (round 4: held
    /// elsewhere).
    func testOtherGreyedCasesHaveNoLine() async throws {
        let workingFolder: URL = root
        let emptyList: UndoJournal = UndoJournal(folderURL: listFolder.appendingPathComponent("empty", isDirectory: true))
        let state: UndoMenuState = UndoMenuState(
            journal: emptyList,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder },
            deployFacts: facts.facts
        )
        facts.setConnected(false)
        await state.refresh()
        XCTAssertFalse(state.answers.undo.isEnabled)
        XCTAssertNil(state.answers.undo.reason, "ruling 10: plain, and says nothing")
        XCTAssertNil(UndoMenuAnswer.greyedPlain(.backward).reason)
        try await deploy(to: [netlify])
        facts.setConnected(true)
        let held: UndoStepRecord = try XCTUnwrap(try head())
        let titled: UndoMenuJudgedAnswer = UndoMenuJudgedAnswer.titled(
            .backward, of: held.step, isEnabled: false, resolveRoot: { _ in workingFolder }
        )
        XCTAssertNil(titled.reason, "round 4: greyed with the title, and says nothing")
    }

    /// (8) Back online: enabled at the next refresh point.
    func testBackOnlineIsEnabledAtTheNextRefresh() async throws {
        try await deploy(to: [netlify])
        let state: UndoMenuState = try menuState()
        facts.setConnected(false)
        await state.refresh()
        XCTAssertFalse(state.answers.undo.isEnabled)
        facts.setConnected(true)
        await state.refresh()
        XCTAssertTrue(state.answers.undo.isEnabled)
        XCTAssertNil(state.answers.undo.reason)
        XCTAssertTrue(UndoMenuState.refreshPoints.contains(UndoMenuReading.networkChanged),
                      "a change of network is a refresh point")
    }

    /// Not yet known (the system has not answered): offered, never greyed.
    func testNotYetKnownIsOffered() async throws {
        try await deploy(to: [netlify])
        facts.setConnected(nil)
        let undo: UndoMenuAnswer = try await answers().undo
        XCTAssertTrue(undo.isEnabled)
        XCTAssertNil(undo.reason)
    }

    /// (9) Redo greyed by the same facts, with Redo's own ruled line
    /// (Round 12 R1); Redo has no 30-day line.
    func testRedoIsGreyedWithItsOwnLine() async throws {
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", UndoWebsiteLive.version("6751b2"))
        try await choose(.backward)
        XCTAssertEqual(said, [], "the Undo went in")
        facts.setConnected(false)
        let offline: UndoMenuAnswer = try await answers().redo
        XCTAssertFalse(offline.isEnabled)
        XCTAssertTrue(offline.title.hasPrefix("Redo Deploy"), offline.title)
        XCTAssertEqual(offline.reason, "Connect to the internet to redo this deploy.")
        facts.setConnected(true)
        facts.setNow(createdDay.addingTimeInterval(45 * 86_400))
        let old: UndoMenuAnswer = try await answers().redo
        XCTAssertTrue(old.isEnabled, "Redo has no 30-day line")
        XCTAssertNil(old.reason)
    }

    /// (10) The facts are read off the main actor, at the refresh point.
    func testTheFactsAreReadOffTheMainActor() async throws {
        try await deploy(to: [netlify])
        let state: UndoMenuState = try menuState()
        let before: Int = facts.timesAsked()
        _ = state.answers
        XCTAssertEqual(facts.timesAsked(), before, "reading the menu asks nothing")
        await state.refresh()
        XCTAssertGreaterThan(facts.timesAsked(), before)
        XCTAssertFalse(facts.anyOnTheMainThread(), "never on the main thread")
        XCTAssertEqual(host.everyCall(), [], "the menu's judging never reads a host")
    }

    /// The Edit menu's item carries the line, and only while greyed.
    func testTheMenuItemCarriesTheLine() async throws {
        try await deploy(to: [netlify])
        facts.setConnected(false)
        let state: UndoMenuState = try menuState()
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (_: UndoDirection, _: UndoJudgedStep, _: UndoJournal) async -> UndoOutcome in
                return UndoOutcome.nothingToUndo
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (_: String) in },
            sayTitled: { (_: String, _: String) in },
            showSection: { (_: String, _: Int, _: String?, _: WorkspaceModel?) in }
        )
        let item: EditUndoItem = model.item(.backward)
        XCTAssertFalse(item.isEnabled)
        XCTAssertEqual(item.reason, "Connect to the internet to undo this deploy.")
    }

    /// (D5 review, MEDIUM 1) Under the test host the app's own facts never
    /// read this Mac's Keychain, network or clock: each answers "cannot
    /// tell", so a test that passes no facts is never greyed by them.
    func testUnderTheTestHostTheAppsFactsKnowNothing() throws {
        let appsFacts: UndoDeployFacts = UndoDeployFacts.live
        XCTAssertNil(appsFacts.isConnected())
        XCTAssertNil(appsFacts.hasToken("netlify"))
        XCTAssertNil(appsFacts.hasToken("cloudflare_pages"))
        XCTAssertNil(appsFacts.now())
        let twoStep: UndoStep = try contractStep("two destinations")
        XCTAssertNil(UndoDeployGreying.reason(of: twoStep, direction: .backward, facts: appsFacts))
    }

    /// (D5 review, MEDIUM 2) Only "no connection" greys: a path that would
    /// connect on demand (an on-demand VPN) is "cannot tell", never offline.
    func testOnlyNoConnectionReadsAsOffline() {
        XCTAssertEqual(UndoDeployNetwork.connected(from: .satisfied), true)
        XCTAssertEqual(UndoDeployNetwork.connected(from: .unsatisfied), false)
        XCTAssertNil(UndoDeployNetwork.connected(from: .requiresConnection))
    }
}
