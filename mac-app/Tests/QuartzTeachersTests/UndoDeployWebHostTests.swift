import Synchronization
import XCTest
@testable import QuartzTeachers

/// A web host that is never real (#1071 D4a): it says what is live on each
/// site and makes a version live when asked, and writes down every call and
/// whether any was made on the main thread.
nonisolated final class FakeWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    /// What it holds, under one lock (#1094).
    struct State: Sendable {

        // MARK: - Stored properties

        /// What each site shows, by "<destination>/<site>".
        var shows: [String: UndoWebsiteLive] = [:]

        var calls: [String] = []

        var calledOnTheMainThread: Bool = false

        /// The destinations whose roll-backs are turned down (an HTTP 4xx).
        var refusesRollBacksOn: Set<String> = []

        /// Every kept version sent to GitHub Pages again (#669).
        var putBacks: [UndoPutBackRequest] = []

        /// What each of those is answered with; nil when it is sent.
        var putBackAnswer: UndoPutBackAnswer? = nil
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    func show(_ destination: String, _ site: String, _ live: UndoWebsiteLive) {
        state.withLock { (guarded: inout State) -> Void in
            guarded.shows[destination + "/" + site] = live
        }
    }

    func refuseRollBacks(on destination: String) {
        state.withLock { (guarded: inout State) -> Void in
            guarded.refusesRollBacksOn.insert(destination)
        }
    }

    /// What a site shows, read by the test itself (never counted as a call).
    func shown(_ destination: String, _ site: String) -> UndoWebsiteLive {
        return state.withLock { (guarded: inout State) -> UndoWebsiteLive in
            return guarded.shows[destination + "/" + site] ?? UndoWebsiteLive.nothing
        }
    }

    func everyCall() -> [String] {
        return state.withLock { (guarded: inout State) -> [String] in
            return guarded.calls
        }
    }

    func rollBacks() -> [String] {
        var result: [String] = []
        for call in everyCall() where call.hasPrefix("makeLive") {
            result.append(call)
        }
        return result
    }

    func anyCallOnTheMainThread() -> Bool {
        return state.withLock { (guarded: inout State) -> Bool in
            return guarded.calledOnTheMainThread
        }
    }

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return state.withLock { (guarded: inout State) -> UndoWebsiteLive in
            if Thread.isMainThread {
                guarded.calledOnTheMainThread = true
            }
            guarded.calls.append("live \(destination) \(site)")
            return guarded.shows[destination + "/" + site] ?? UndoWebsiteLive.nothing
        }
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return state.withLock { (guarded: inout State) -> Bool in
            if Thread.isMainThread {
                guarded.calledOnTheMainThread = true
            }
            guarded.calls.append("makeLive \(destination) \(site) \(version)")
            if guarded.refusesRollBacksOn.contains(destination) {
                return false
            }
            if guarded.shows[destination + "/" + site] == UndoWebsiteLive.notAnswered {
                return false
            }
            guarded.shows[destination + "/" + site] = UndoWebsiteLive.version(version)
            return true
        }
    }

    /// GitHub Pages (#669): the kept version sent again, as `deploy.sh` would.
    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer {
        return state.withLock { (guarded: inout State) -> UndoPutBackAnswer in
            if Thread.isMainThread {
                guarded.calledOnTheMainThread = true
            }
            guarded.putBacks.append(request)
            if let answer = guarded.putBackAnswer {
                return answer
            }
            guarded.shows["github_pages/" + request.repository] = UndoWebsiteLive.version(request.version)
            return .putBack
        }
    }

    func answerPutBacks(with answer: UndoPutBackAnswer) {
        state.withLock { (guarded: inout State) -> Void in
            guarded.putBackAnswer = answer
        }
    }

    func everyPutBack() -> [UndoPutBackRequest] {
        return state.withLock { (guarded: inout State) -> [UndoPutBackRequest] in
            return guarded.putBacks
        }
    }
}

/// #1071 D4a: Edit ▸ Undo Deploy makes, for each web host the deploy
/// reached, the version live before it live again by the host's own
/// roll-back, after reading the live version first; Redo Deploy makes the
/// deploy's version live again the same way; the step's course files go
/// back as any step's do. A website changed since is refused with the first
/// alert and the list cleared; a host that does not answer or turns the
/// roll-back down gives the second alert, the course and the list exactly
/// as they were. Success shows no alert and shows the section.
///
/// The deploy is made by the real runner with a stand-in launcher (as
/// UndoDeployStepTests does), and Undo is chosen through the menu's own
/// model; the host is `FakeWebsiteHost`, never a real one.
///
/// Resets `CourseActivity`, `PreviewLeases` and `WorkLeaseRegistry` —
/// process-wide state — around every test; safe only because the scheme runs
/// test classes one at a time (`parallelizable = "NO"`).
@MainActor
final class UndoDeployWebHostTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var host: FakeWebsiteHost = FakeWebsiteHost()

    /// Every alert said: title, then message.
    var said: [String] = []

    /// Every section shown after a move: "<course> <section>".
    var sectionsShown: [String] = []

    static func netlifyLine(before: String) -> String {
        return "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"3f1c\","
            + "\"before\":" + before + ",\"beforeCreated\":\"2026-12-01T08:15:00.000Z\",\"after\":\"6751b2\"}"
    }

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

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-deploy-web-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-deploy-web-list-\(unique)", isDirectory: true)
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
        said = []
        sectionsShown = []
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
        [[ "$dest" == "github" ]] && dest=github_pages
        leg="\(root.path)/leg-$dest"
        case "$dest" in
          cloudflare_pages) word="\(UndoWebsite.recordWord(forDestinationType: "cloudflare_pages"))" ;;
          github_pages) word="\(UndoWebsite.recordWord(forDestinationType: "github_pages"))" ;;
          *) word="$dest" ;;
        esac
        mkdir -p "\(fragmentFolder.path)"
        echo '{"pages":["index"]}' > "\(fragmentFolder.path)/20261217T010000Z-$word.json"
        if [[ -f "$leg.line" ]]; then cat "$leg.line"; echo; fi
        exit 0
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        try "#!/bin/bash\nexit 0\n".write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
    }

    func tell(_ destination: String, line: String) throws {
        try line.write(to: root.appendingPathComponent("leg-\(destination).line"), atomically: true, encoding: .utf8)
    }

    func course() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    func deploy(to destinations: [CourseConfiguration.DeployDestination]) async throws {
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: try course(),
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

    /// The step Undo would take now, or nil when the list offers none.
    func head() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).head
    }

    func redoCandidate() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).redoCandidate
    }

    /// Every file of the course, by path, with its bytes.
    func courseFiles() -> [String: Data] {
        var result: [String: Data] = [:]
        guard let walker = FileManager.default.enumerator(at: courseURL, includingPropertiesForKeys: nil) else {
            return result
        }
        for case let url as URL in walker {
            if let data = try? Data(contentsOf: url) {
                result[url.path] = data
            }
        }
        return result
    }

    var netlifyFragment: URL {
        return fragmentFolder.appendingPathComponent("20261217T010000Z-netlify.json")
    }

    /// Chooses Edit ▸ Undo (or Redo) through the menu's own model, the
    /// move on the list with the fake host.
    func choose(_ direction: UndoDirection) async throws {
        let list: UndoJournal = try journal()
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        let state: UndoMenuState = UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder }
        )
        await state.refresh()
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
            showSection: { (course: String, section: Int, _: String?, _: WorkspaceModel?) in
                self.sectionsShown.append("\(course) \(section)")
            }
        )
        await model.choose(direction)
    }

    func netlifyVersion(_ version: String) -> UndoWebsiteLive {
        return UndoWebsiteLive.version(version)
    }

    func words(_ key: String, host: String) -> String {
        return UndoDeployStep.fill(UndoDeployStep.words[key] ?? "", number: 1, host: host)
    }

    // MARK: - GitHub Pages (#669)

    static let gitHubBefore: String = String(repeating: "a", count: 40)

    static let gitHubAfter: String = String(repeating: "b", count: 40)

    static func gitHubLine(before: String) -> String {
        return "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"github_pages\",\"repository\":\"Quill/ics3u-s1\","
            + "\"before\":" + before + ",\"after\":\"" + gitHubAfter + "\"}"
    }

    let gitHub: CourseConfiguration.DeployDestination = CourseConfiguration.DeployDestination(type: "github_pages", path: "")

    /// The folder the deploy's step says it kept the earlier website in.
    func keptFolder() throws -> URL {
        let record: UndoStepRecord = try XCTUnwrap(try head())
        var place: String?
        for op in record.step.ops where op.keptIn != nil {
            place = op.keptIn
        }
        let keptIn: String = try XCTUnwrap(place, "the deploy's step does not say where the earlier website is kept")
        return root.appendingPathComponent(keptIn, isDirectory: true)
    }

    /// What `deploy.py` keeps: a version's list, and the files the other
    /// version does not have.
    func keep(_ version: String, files: [String: String], holding held: [String], in folder: URL) throws {
        let filesFolder: URL = folder.appendingPathComponent("files", isDirectory: true)
        try FileManager.default.createDirectory(at: filesFolder, withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: ["version": version, "files": files])
            .write(to: folder.appendingPathComponent(version + ".json"))
        for fileID in held {
            try Data("x".utf8).write(to: filesFolder.appendingPathComponent(fileID))
        }
    }

    /// The Edit menu's answer for the step, judged as the menu judges it.
    func judged(_ direction: UndoDirection) async throws -> UndoMenuReading.Judged {
        let record: UndoStepRecord = try XCTUnwrap(direction == .backward ? try head() : try redoCandidate())
        let folder: URL = root
        let step: UndoStep = record.step
        let list: UndoJournal = try journal()
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        // Off the main thread, as the menu does: it asks the web host.
        return await Task.detached {
            return UndoMenuReading.judge(
                step, direction: direction, journal: list, resolveRoot: { _ in folder }, places: places
            )
        }.value
    }

    /// Undo sends the kept version again, in place of the one shown, and Redo
    /// the deploy's; the launcher was told where to keep what it replaced.
    func testUndoAndRedoOfADeployToGitHubPagesSendTheKeptVersions() async throws {
        try tell("github_pages", line: UndoDeployWebHostTests.gitHubLine(before: "\"" + UndoDeployWebHostTests.gitHubBefore + "\""))
        try await deploy(to: [gitHub])
        let folder: URL = try keptFolder()
        try keep(UndoDeployWebHostTests.gitHubBefore, files: ["index.html": "one"], holding: ["one"], in: folder)
        host.show("github_pages", "Quill/ics3u-s1", .version(UndoDeployWebHostTests.gitHubAfter))
        try await choose(.backward)
        try keep(UndoDeployWebHostTests.gitHubAfter, files: ["index.html": "two"], holding: ["two"], in: folder)
        try await choose(.forward)
        let sent: [UndoPutBackRequest] = host.everyPutBack()
        XCTAssertEqual(sent.count, 2)
        XCTAssertEqual(sent.first?.version, UndoDeployWebHostTests.gitHubBefore)
        XCTAssertEqual(sent.first?.replacing, UndoDeployWebHostTests.gitHubAfter)
        XCTAssertEqual(sent.first?.repository, "Quill/ics3u-s1")
        XCTAssertEqual(sent.first?.courseCode, "ICS3U")
        XCTAssertEqual(sent.first?.section, 1)
        XCTAssertEqual(sent.first?.keptIn.lastPathComponent, folder.lastPathComponent)
        XCTAssertEqual(sent.last?.version, UndoDeployWebHostTests.gitHubAfter)
        XCTAssertEqual(sent.last?.replacing, UndoDeployWebHostTests.gitHubBefore)
        XCTAssertEqual(host.rollBacks(), [], "GitHub has no roll-back")
        XCTAssertEqual(said, [])
    }

    /// `deploy.sh` finds another version there: the first alert.
    func testAGitHubWebsiteChangedAsItIsPutBackIsSaidChanged() async throws {
        try tell("github_pages", line: UndoDeployWebHostTests.gitHubLine(before: "\"" + UndoDeployWebHostTests.gitHubBefore + "\""))
        try await deploy(to: [gitHub])
        try keep(UndoDeployWebHostTests.gitHubBefore, files: ["index.html": "one"], holding: ["one"], in: try keptFolder())
        host.show("github_pages", "Quill/ics3u-s1", .version(UndoDeployWebHostTests.gitHubAfter))
        host.answerPutBacks(with: .changedSince)
        try await choose(.backward)
        XCTAssertEqual(said.first, words("undoChangedSinceTitle", host: "GitHub"))
    }

    /// It could not be put back: the second alert, naming GitHub.
    func testAGitHubWebsiteThatCouldNotBePutBackNamesGitHub() async throws {
        try tell("github_pages", line: UndoDeployWebHostTests.gitHubLine(before: "\"" + UndoDeployWebHostTests.gitHubBefore + "\""))
        try await deploy(to: [gitHub])
        try keep(UndoDeployWebHostTests.gitHubBefore, files: ["index.html": "one"], holding: ["one"], in: try keptFolder())
        host.show("github_pages", "Quill/ics3u-s1", .version(UndoDeployWebHostTests.gitHubAfter))
        host.answerPutBacks(with: .notPutBack)
        try await choose(.backward)
        XCTAssertEqual(said, [
            words("undoNotAnsweredTitle", host: "GitHub"),
            words("undoNotAnsweredMessage", host: "GitHub") + "\n\n" + words("undoNotAnsweredNext", host: "GitHub")
        ])
        XCTAssertNotNil(try head(), "the list is kept")
    }

    /// The kept website gone, or one of its files: Undo is greyed.
    func testUndoIsGreyWhenTheKeptGitHubWebsiteIsGone() async throws {
        try tell("github_pages", line: UndoDeployWebHostTests.gitHubLine(before: "\"" + UndoDeployWebHostTests.gitHubBefore + "\""))
        try await deploy(to: [gitHub])
        let folder: URL = try keptFolder()
        host.show("github_pages", "Quill/ics3u-s1", .version(UndoDeployWebHostTests.gitHubAfter))
        var judgement: UndoMenuReading.Judged = try await judged(.backward)
        XCTAssertEqual(judgement, .changedSince, "nothing was kept")
        try keep(UndoDeployWebHostTests.gitHubBefore, files: ["index.html": "one", "a": "both"], holding: ["one"], in: folder)
        judgement = try await judged(.backward)
        XCTAssertEqual(judgement, .goesAhead)
        try keep(UndoDeployWebHostTests.gitHubAfter, files: ["index.html": "two", "a": "both"], holding: [], in: folder)
        judgement = try await judged(.backward)
        XCTAssertEqual(judgement, .goesAhead, "a file both versions have is on GitHub")
        try FileManager.default.removeItem(at: folder.appendingPathComponent("files/one"))
        judgement = try await judged(.backward)
        XCTAssertEqual(judgement, .changedSince, "a kept file is gone")
    }

    // MARK: - Tests

    /// (1) Netlify, live = after: the live version is read first, the
    /// earlier one restored once, the fragment set aside, the stamp back,
    /// the step moved to the redo side.
    func testUndoDeployRestoresTheEarlierNetlifyDeploy() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        let calls: [String] = host.everyCall()
        XCTAssertEqual(calls.first, "live netlify 3f1c", "the live version is read first")
        XCTAssertEqual(host.rollBacks(), ["makeLive netlify 3f1c 6750a1"])
        XCTAssertFalse(FileManager.default.fileExists(atPath: netlifyFragment.path), "the fragment is set aside")
        XCTAssertNil(SectionPublishState.stamp(courseDirectory: courseURL, sectionNumber: 1), "the stamp is back")
        XCTAssertEqual(try redoCandidate()?.step.seq, deployed.step.seq, "the step moved to the redo side")
        XCTAssertEqual(said, [], "success shows no alert")
    }

    /// (2) Cloudflare Pages: the same with its roll-back.
    func testUndoDeployRollsCloudflareBack() async throws {
        try tell("cloudflare_pages", line: UndoDeployWebHostTests.cloudflareLine)
        try await deploy(to: [cloudflare])
        host.show("cloudflare_pages", "ics3u-s1", UndoWebsiteLive.version("cf-new"))
        try await choose(.backward)
        XCTAssertEqual(host.everyCall().first, "live cloudflare_pages ics3u-s1")
        XCTAssertEqual(host.rollBacks(), ["makeLive cloudflare_pages ics3u-s1 cf-old"])
        // The record's name is the one a deploy writes (`publishedPagesRecord.recordNames`).
        let word: String = UndoWebsite.recordWord(forDestinationType: "cloudflare_pages")
        XCTAssertFalse(FileManager.default.fileExists(
            atPath: fragmentFolder.appendingPathComponent("20261217T010000Z-\(word).json").path
        ))
        XCTAssertEqual(said, [])
    }

    /// (3) Redo, live = before: the deploy's version made live again, the
    /// fragment written again.
    func testRedoDeployMakesTheDeploysVersionLiveAgain() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        // #1099: the deploy's step holds its website op before the Undo.
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        var websiteTargets: [String] = []
        for op in deployed.step.ops where op.knownKind == .external {
            websiteTargets.append(op.target ?? "")
        }
        XCTAssertEqual(websiteTargets.count, 1, "the step holds the website op")
        let fragmentBytes: Data = try Data(contentsOf: netlifyFragment)
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        try await choose(.forward)
        XCTAssertEqual(host.rollBacks(), ["makeLive netlify 3f1c 6750a1", "makeLive netlify 3f1c 6751b2"])
        XCTAssertEqual(try Data(contentsOf: netlifyFragment), fragmentBytes, "the fragment is back")
        XCTAssertNotNil(try head(), "the deploy is the head again")
        XCTAssertEqual(said, [])
    }

    /// (4) Live = a third version: the first alert's words exactly, no
    /// roll-back, the list cleared (ruling 13).
    func testAWebsiteChangedSinceIsRefusedWithTheFirstAlertAndClearsTheList() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("67later"))
        let filesBefore: [String: Data] = courseFiles()
        try await choose(.backward)
        XCTAssertEqual(host.rollBacks(), [], "nothing is rolled back")
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website was changed after this deploy.",
            "It now shows a later deploy, so Plantoir did not put it back. Nothing was changed."
                + "\n\n" + "To change the website, deploy section 1 again."
        ])
        XCTAssertEqual(said, [
            words("undoChangedSinceTitle", host: "Netlify"),
            words("undoChangedSinceMessage", host: "Netlify") + "\n\n" + words("undoChangedSinceNext", host: "Netlify")
        ])
        XCTAssertNil(try head(), "the list is cleared")
        XCTAssertEqual(courseFiles(), filesBefore, "nothing in the course changed")
    }

    /// (5) The host does not answer: the second alert's words exactly, for
    /// Netlify, the course byte for byte as before, the step still the
    /// head, the list kept.
    func testNetlifyNotAnsweringGivesTheSecondAlertAndChangesNothing() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", UndoWebsiteLive.notAnswered)
        let filesBefore: [String: Data] = courseFiles()
        try await choose(.backward)
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website could not be put back.",
            "Netlify did not answer, so the website still shows this deploy. Nothing in your course was changed."
                + "\n\n" + "Check that you are connected to the internet, then choose Edit \u{25B8} Undo Deploy again."
        ])
        XCTAssertEqual(courseFiles(), filesBefore, "the course is byte for byte as before")
        XCTAssertEqual(try head()?.step.seq, deployed.step.seq, "the step is still the head; the list is kept")
        XCTAssertEqual(host.rollBacks(), [])
    }

    /// (5) The same for Cloudflare: its name in the words.
    func testCloudflareNotAnsweringGivesTheSecondAlertWithItsName() async throws {
        try tell("cloudflare_pages", line: UndoDeployWebHostTests.cloudflareLine)
        try await deploy(to: [cloudflare])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("cloudflare_pages", "ics3u-s1", UndoWebsiteLive.notAnswered)
        let filesBefore: [String: Data] = courseFiles()
        try await choose(.backward)
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website could not be put back.",
            "Cloudflare did not answer, so the website still shows this deploy. Nothing in your course was changed."
                + "\n\n" + "Check that you are connected to the internet, then choose Edit \u{25B8} Undo Deploy again."
        ])
        XCTAssertEqual(courseFiles(), filesBefore)
        XCTAssertEqual(try head()?.step.seq, deployed.step.seq)
    }

    /// (6) The host turns the roll-back down (HTTP 4xx): the second alert,
    /// the course and the list as before.
    func testARollBackTurnedDownGivesTheSecondAlert() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        host.refuseRollBacks(on: "netlify")
        let filesBefore: [String: Data] = courseFiles()
        try await choose(.backward)
        XCTAssertEqual(said.first, "Section 1\u{2019}s website could not be put back.")
        XCTAssertEqual(courseFiles(), filesBefore)
        XCTAssertEqual(try head()?.step.seq, deployed.step.seq)
    }

    /// (7) The version before the deploy was not known, the website still
    /// showing this deploy: Round 34 number 3's message, under the host
    /// alert's title (Round 37 number 15), no Next line, no roll-back, the
    /// list cleared. MUST FAIL with the unknown before judged changedSince.
    func testAnUnknownBeforeSaysItCouldNotTellWhatTheWebsiteShowed() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"unknown\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        let filesBefore: [String: Data] = courseFiles()
        try await choose(.backward)
        XCTAssertEqual(host.rollBacks(), [])
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website could not be put back.",
            "Plantoir could not tell what the website showed before this deploy, so it changed nothing."
        ])
        XCTAssertEqual(said, [
            words("undoNotAnsweredTitle", host: "Netlify"),
            words("undoBeforeUnknownMessage", host: "Netlify")
        ])
        XCTAssertEqual(courseFiles(), filesBefore, "nothing in the course changed")
        XCTAssertNil(try head(), "a refusal clears the list")
    }

    /// (7b) The version before unknown and a later deploy live: the first
    /// alert, as any change since.
    func testAnUnknownBeforeWithALaterDeployLiveIsChangedSince() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"unknown\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("67later"))
        try await choose(.backward)
        XCTAssertEqual(host.rollBacks(), [])
        XCTAssertEqual(said.first, "Section 1\u{2019}s website was changed after this deploy.")
        XCTAssertNil(try head(), "a refusal clears the list")
    }

    /// (8) Two destinations: both put back, in the step's op order; and the
    /// second turning it down sets the first back, with the alert naming
    /// the second.
    func testTwoDestinationsAreBothPutBack() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try tell("cloudflare_pages", line: UndoDeployWebHostTests.cloudflareLine)
        try await deploy(to: [netlify, cloudflare])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        host.show("cloudflare_pages", "ics3u-s1", UndoWebsiteLive.version("cf-new"))
        try await choose(.backward)
        XCTAssertEqual(host.rollBacks(), ["makeLive netlify 3f1c 6750a1", "makeLive cloudflare_pages ics3u-s1 cf-old"])
        XCTAssertEqual(said, [])
    }

    func testTheSecondDestinationFailingSetsTheFirstBack() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try tell("cloudflare_pages", line: UndoDeployWebHostTests.cloudflareLine)
        try await deploy(to: [netlify, cloudflare])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        host.show("cloudflare_pages", "ics3u-s1", UndoWebsiteLive.version("cf-new"))
        let filesBefore: [String: Data] = courseFiles()
        // Cloudflare answers the reading, then turns its roll-back down.
        host.refuseRollBacks(on: "cloudflare_pages")
        try await choose(.backward)
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website could not be put back.",
            "Cloudflare did not answer, so the website still shows this deploy. Nothing in your course was changed."
                + "\n\n" + "Check that you are connected to the internet, then choose Edit \u{25B8} Undo Deploy again."
        ], "the alert names the leg not put back")
        XCTAssertEqual(courseFiles(), filesBefore)
        XCTAssertEqual(try head()?.step.seq, deployed.step.seq)
        XCTAssertEqual(host.rollBacks(), [
            "makeLive netlify 3f1c 6750a1", "makeLive cloudflare_pages ics3u-s1 cf-old", "makeLive netlify 3f1c 6751b2"
        ], "Netlify is set back to the deploy")
        XCTAssertEqual(host.shown("netlify", "3f1c"), netlifyVersion("6751b2"), "Netlify still shows the deploy")
    }

    /// (9) Success shows no alert and shows the step's section.
    func testSuccessShowsNoAlertAndShowsTheSection() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        XCTAssertEqual(said, [])
        XCTAssertEqual(sectionsShown, ["ICS3U 1"])
    }

    /// (10) After Undo Deploy, the fragment is set aside, so the website
    /// record no longer holds the deploy, and an Undo of a change the deploy
    /// carried offers no deploy (U6a reads "not on the website").
    func testAfterUndoDeployTheRecordOffersNoDeploy() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        let record: [UndoWebsite.Fragment] = UndoWebsite.readRecord(courseFolder: courseURL, section: 1) ?? []
        let move: UndoWebsite.PageMove = UndoWebsite.PageMove(
            place: "index", visibleBeforeTheMove: true, visibleAfterTheMove: false
        )
        let answer: UndoWebsite.Answer = UndoWebsite.answer(
            moves: [move], changesMoreThanVisibility: false, record: record,
            destinations: ["netlify"], siteMarkers: []
        )
        XCTAssertEqual(record.count, 0, "the deploy's fragment is set aside")
        XCTAssertEqual(answer, UndoWebsite.Answer.noOffer)
    }

    /// (11) Redo: the host not answering gives Redo's own ruled words
    /// (Round 12 R1), the list kept; a website changed after the Undo shows
    /// no alert (it is greyed beforehand, D5), only the trail line.
    func testRedoNotAnsweredGivesRedosWords() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        host.show("netlify", "3f1c", UndoWebsiteLive.notAnswered)
        try await choose(.forward)
        XCTAssertEqual(said, [
            "Section 1\u{2019}s website could not be brought back to this deploy.",
            "Netlify did not answer, so the website still shows what it showed before. Nothing in your course was changed."
                + "\n\n" + "Check that you are connected to the internet, then choose Edit \u{25B8} Redo Deploy again."
        ])
        XCTAssertNotNil(try redoCandidate(), "the Redo is still offered")
    }

    func testRedoChangedSinceShowsNoAlert() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        host.show("netlify", "3f1c", netlifyVersion("67later"))
        try await choose(.forward)
        XCTAssertEqual(said, [], "no Redo alert for a website changed after the Undo")
        XCTAssertEqual(host.rollBacks(), ["makeLive netlify 3f1c 6750a1"])
    }

    /// (12) Every call to the host is made off the main thread (also
    /// checked after every test, in tearDown).
    func testNoHostCallIsOnTheMainThread() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        try await choose(.backward)
        XCTAssertFalse(host.everyCall().isEmpty)
        XCTAssertFalse(host.anyCallOnTheMainThread())
    }

    // MARK: - The fixes of D4a's review

    /// MEDIUM 1: an Undo Deploy cut off after the website was rolled back
    /// (a crash or Force Quit) is settled by the recovery that runs at the
    /// next launch, through the web host, off the main thread, by the rule
    /// of any step cut off before its swap ended: set back whole, the step
    /// on the Undo side again and the website on the deploy's version, so
    /// the course, the list and the website agree and Undo is offered.
    func testAnUndoCutOffAfterTheWebsiteIsSettledByTheNextLaunch() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == UndoKillPoint.beforeSwap(1)
        }
        try await choose(.backward)
        UndoKillPoints.hook = nil
        XCTAssertEqual(host.shown("netlify", "3f1c"), netlifyVersion("6750a1"), "the website leg was set first")
        let fakeHost: FakeWebsiteHost = host
        UndoWebsiteRecovery.useHost { () -> UndoWebsiteHost in
            return fakeHost
        }
        defer {
            UndoWebsiteRecovery.useHost(nil)
        }
        let list: UndoJournal = try journal()
        let afterTheCrash: UndoJournal = UndoJournal(folderURL: list.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in
            return false
        })
        let workingFolder: URL = root
        await UndoWebsiteRecovery.settle(afterTheCrash, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
        let fold: UndoFold = try list.read()
        XCTAssertEqual(fold.records[deployed.step.seq]?.phase.isInFlight, false, "the step is settled")
        XCTAssertEqual(try head()?.step.seq, deployed.step.seq, "set back whole: Undo Deploy is offered again")
        XCTAssertEqual(host.shown("netlify", "3f1c"), netlifyVersion("6751b2"), "the website set back with the course")
    }

    /// MEDIUM 1: with no host to read (none set, as in a test or before the
    /// app sets it), the step is left in flight for the next launch or
    /// change, never settled wrongly.
    func testNoHostLeavesTheCutOffUndoForTheNextTry() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == UndoKillPoint.beforeSwap(1)
        }
        try await choose(.backward)
        UndoKillPoints.hook = nil
        let notAnswering: FakeWebsiteHost = FakeWebsiteHost()
        notAnswering.show("netlify", "3f1c", UndoWebsiteLive.notAnswered)
        UndoWebsiteRecovery.useHost { () -> UndoWebsiteHost in
            return notAnswering
        }
        defer {
            UndoWebsiteRecovery.useHost(nil)
        }
        let list: UndoJournal = try journal()
        let afterTheCrash: UndoJournal = UndoJournal(folderURL: list.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in
            return false
        })
        let workingFolder: URL = root
        await UndoWebsiteRecovery.settle(afterTheCrash, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
        XCTAssertEqual(try list.read().records[deployed.step.seq]?.phase.isInFlight, true, "kept for the next try")
        XCTAssertTrue(UndoWebsiteRecovery.holdsACutOffWebsiteStep(afterTheCrash), "tried again later")
    }

    /// D4a fix's review, MEDIUM A: the background settling reads the host
    /// before the list's lock is taken (under the step's lease), as the
    /// menu's move does, so a change or Undo made in that folder while the
    /// host is slow waits for nothing (Round 27 number 8). Inside the lock
    /// only the roll-back is sent.
    func testTheBackgroundSettlingReadsTheHostWithTheListFree() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == UndoKillPoint.beforeSwap(1)
        }
        try await choose(.backward)
        UndoKillPoints.hook = nil
        let list: UndoJournal = try journal()
        let watching: LockWatchingWebsiteHost = LockWatchingWebsiteHost(base: host, list: list)
        UndoWebsiteRecovery.useHost { () -> UndoWebsiteHost in
            return watching
        }
        defer {
            UndoWebsiteRecovery.useHost(nil)
        }
        let afterTheCrash: UndoJournal = UndoJournal(folderURL: list.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in
            return false
        })
        UndoWebsiteRecovery.forgetTheSchedule(of: afterTheCrash)
        let workingFolder: URL = root
        await UndoWebsiteRecovery.settle(afterTheCrash, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
        XCTAssertEqual(try list.read().records[deployed.step.seq]?.phase.isInFlight, false, "the step is settled")
        XCTAssertFalse(watching.readings().isEmpty, "the host was read")
        XCTAssertFalse(watching.readings().contains(true), "no reading was made while the list was locked")
    }

    /// D4a fix's review, MEDIUM A: a host that did not answer is not asked
    /// again at every change: the background tries are spaced out on the
    /// refused-swap schedule, and the step stays in flight meanwhile.
    func testAHostThatDidNotAnswerIsAskedAgainOnlyOnTheSchedule() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        let deployed: UndoStepRecord = try XCTUnwrap(try head())
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        UndoKillPoints.hook = { (reached: UndoKillPoint) -> Bool in
            return reached == UndoKillPoint.beforeSwap(1)
        }
        try await choose(.backward)
        UndoKillPoints.hook = nil
        let notAnswering: FakeWebsiteHost = FakeWebsiteHost()
        notAnswering.show("netlify", "3f1c", UndoWebsiteLive.notAnswered)
        UndoWebsiteRecovery.useHost { () -> UndoWebsiteHost in
            return notAnswering
        }
        let list: UndoJournal = try journal()
        let afterTheCrash: UndoJournal = UndoJournal(folderURL: list.folderURL, processIsAlive: { (_: UndoProcess) -> Bool in
            return false
        })
        defer {
            UndoWebsiteRecovery.useHost(nil)
            UndoWebsiteRecovery.forgetTheSchedule(of: afterTheCrash)
        }
        UndoWebsiteRecovery.forgetTheSchedule(of: afterTheCrash)
        let workingFolder: URL = root
        await UndoWebsiteRecovery.settle(afterTheCrash, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
        let callsAfterTheFirstTry: Int = notAnswering.everyCall().count
        XCTAssertGreaterThan(callsAfterTheFirstTry, 0, "the host was asked once")
        await UndoWebsiteRecovery.settle(afterTheCrash, resolveRoot: { (_: UndoWorkingFolder) -> URL? in
            return workingFolder
        })
        XCTAssertEqual(notAnswering.everyCall().count, callsAfterTheFirstTry, "not asked again before its time")
        XCTAssertEqual(try list.read().records[deployed.step.seq]?.phase.isInFlight, true, "kept for a later try")
    }

    /// MEDIUM 2: every reading of the host is made with the list's lock
    /// free, so another change to the folder made while the host is slow is
    /// not held up by it (Round 27 number 8); only the roll-back itself is
    /// made inside, under a short cap.
    func testTheListIsNotLockedWhileTheHostIsRead() async throws {
        try tell("netlify", line: UndoDeployWebHostTests.netlifyLine(before: "\"6750a1\""))
        try await deploy(to: [netlify])
        host.show("netlify", "3f1c", netlifyVersion("6751b2"))
        let list: UndoJournal = try journal()
        let watching: LockWatchingWebsiteHost = LockWatchingWebsiteHost(base: host, list: list)
        let workingFolder: URL = root
        let outcome: UndoOutcome = await UndoLeaseTaking.move(
            UndoDirection.backward, in: list, resolveRoot: { (_: UndoWorkingFolder) -> URL? in workingFolder },
            places: UndoMovePlaces(website: watching)
        )
        XCTAssertEqual(host.shown("netlify", "3f1c"), netlifyVersion("6750a1"), "the Undo went ahead: \(outcome)")
        XCTAssertFalse(watching.readings().isEmpty, "the host was read")
        XCTAssertFalse(watching.readings().contains(true), "no reading was made while the list was locked")
    }

    /// MEDIUM 2 and LOW 2: every request has a short cap on its whole time,
    /// and nothing is answered from a cache.
    func testARequestIsCappedAndNeverCached() throws {
        let host: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: "acct")
        let request: URLRequest = try XCTUnwrap(host.request("GET", "https://example.invalid/sites/3f1c", token: "t"))
        XCTAssertEqual(request.cachePolicy, URLRequest.CachePolicy.reloadIgnoringLocalAndRemoteCacheData)
        XCTAssertLessThanOrEqual(request.timeoutInterval, 10)
        let configuration: URLSessionConfiguration = UndoWebsiteHostOverHTTPS.session.configuration
        XCTAssertLessThanOrEqual(configuration.timeoutIntervalForResource, 10)
        XCTAssertNil(configuration.urlCache)
    }
}

/// A host that, at each reading, tries the list's lock from its own
/// thread and notes whether it was held (MEDIUM 2).
nonisolated final class LockWatchingWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    let base: FakeWebsiteHost

    let list: UndoJournal

    /// What it holds, under one lock (#1094).
    struct State: Sendable {

        // MARK: - Stored properties

        /// One entry per reading: true when the list's lock was held then.
        var lockedAtEachReading: [Bool] = []
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Initializer

    init(base: FakeWebsiteHost, list: UndoJournal) {
        self.base = base
        self.list = list
    }

    // MARK: - Functions

    func readings() -> [Bool] {
        return state.withLock { (guarded: inout State) -> [Bool] in
            return guarded.lockedAtEachReading
        }
    }

    func live(destination: String, site: String) -> UndoWebsiteLive {
        var held: Bool = true
        do {
            try list.withLock(waitingAtMost: 0.2) { (_: UndoJournalWriter) in
                held = false
            }
        } catch {
            held = true
        }
        state.withLock { (guarded: inout State) -> Void in
            guarded.lockedAtEachReading.append(held)
        }
        return base.live(destination: destination, site: site)
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return base.makeLive(destination: destination, site: site, version: version)
    }
}
