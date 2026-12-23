import Synchronization
import XCTest
@testable import QuartzTeachers

/// A web host that is never real (#1071 D4d): it says what is live, makes a
/// version live, and takes a one-page upload, writing down the page's files
/// as they were when it was handed over. Netlify's upload is a draft;
/// Cloudflare Pages' is live at once.
nonisolated final class StandInWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    /// What it holds, under one lock (#1094).
    struct State: Sendable {

        // MARK: - Stored properties

        var shows: [String: UndoWebsiteLive] = [:]

        var uploads: [[String: String]] = []

        var calls: [String] = []

        var made: Int = 0

        /// #1071 D4e: Cloudflare's upload goes live but the launcher's answer
        /// is lost (it outlived the run, or its line was not read).
        var answersNothing: Bool = false

        /// #1071 D4e: the versions live that carry the one page's message.
        var marked: Set<String> = []
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    func show(_ destination: String, _ site: String, _ live: UndoWebsiteLive) {
        state.withLock { (guarded: inout State) -> Void in
            guarded.shows[destination + "/" + site] = live
        }
    }

    func shown(_ destination: String, _ site: String) -> UndoWebsiteLive {
        return state.withLock { (guarded: inout State) -> UndoWebsiteLive in
            return guarded.shows[destination + "/" + site] ?? UndoWebsiteLive.nothing
        }
    }

    /// Each upload's files, by name, with their text.
    func everyUpload() -> [[String: String]] {
        return state.withLock { (guarded: inout State) -> [[String: String]] in
            return guarded.uploads
        }
    }

    func loseTheAnswer() {
        state.withLock { (guarded: inout State) -> Void in
            guarded.answersNothing = true
        }
    }

    func mark(_ version: String) {
        state.withLock { (guarded: inout State) -> Void in
            guarded.marked.insert(version)
        }
    }

    func onePageLive(destination: String, site: String) async -> String? {
        return markedVersionLive(destination, site)
    }

    func markedVersionLive(_ destination: String, _ site: String) -> String? {
        return state.withLock { (guarded: inout State) -> String? in
            guard case .version(let id) = guarded.shows[destination + "/" + site] ?? UndoWebsiteLive.nothing, guarded.marked.contains(id) else {
                return nil
            }
            return id
        }
    }

    func everyCall() -> [String] {
        return state.withLock { (guarded: inout State) -> [String] in
            return guarded.calls
        }
    }

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return state.withLock { (guarded: inout State) -> UndoWebsiteLive in
            guarded.calls.append("live \(destination) \(site)")
            return guarded.shows[destination + "/" + site] ?? UndoWebsiteLive.nothing
        }
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return state.withLock { (guarded: inout State) -> Bool in
            guarded.calls.append("makeLive \(destination) \(site) \(version)")
            guarded.shows[destination + "/" + site] = UndoWebsiteLive.version(version)
            return true
        }
    }

    func standIn(destination: String, site: String, page: UndoOnePage) -> String? {
        var files: [String: String] = [:]
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: page.folder.path)) ?? []
        for name in names {
            let data: Data = (try? Data(contentsOf: page.folder.appendingPathComponent(name))) ?? Data()
            files[name] = String(decoding: data, as: UTF8.self)
        }
        return state.withLock { (guarded: inout State) -> String? in
            guarded.made += 1
            let version: String = "one-page-\(guarded.made)"
            guarded.calls.append("standIn \(destination) \(site) \(version)")
            guarded.uploads.append(files)
            if destination != "netlify" {
                guarded.shows[destination + "/" + site] = UndoWebsiteLive.version(version)
                guarded.marked.insert(version)
                if guarded.answersNothing {
                    return nil
                }
            }
            return version
        }
    }
}

/// #1071 D4d: Undo of a section's first deploy keeps the address and puts
/// the one page in place of the class site (Round 12 R2): Netlify's page is
/// uploaded as a draft before the list's lock and made live inside it,
/// named on the `undoing` line; Cloudflare Pages' is uploaded in the swap,
/// live at once, and named on a line at the upload. The `undone` line and
/// the list keep `stoodIn`, and Redo rolls forward to the class site when
/// the website still shows the one page. The host is never a real one.
@MainActor
final class UndoFirstDeployStandInTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    var buildsRoot: URL = URL(fileURLWithPath: "/")

    var host: StandInWebsiteHost = StandInWebsiteHost()

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-first-deploy-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-first-deploy-list-\(unique)", isDirectory: true)
        buildsRoot = temporary.appendingPathComponent("undo-first-deploy-builds \(unique)", isDirectory: true)
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        BuildOutputLocation.buildsRootOverride = buildsRoot
        host = StandInWebsiteHost()
    }

    override func tearDown() async throws {
        BuildOutputLocation.buildsRootOverride = nil
        CourseActivity.reset()
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: buildsRoot)
    }

    // MARK: - Functions

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func target(_ destination: String) -> String {
        return "website:ICS3U/section1/" + destination
    }

    func version(_ destination: String, _ id: String) -> UndoJSON {
        let key: String = destination == "netlify" ? "site" : "project"
        return .object([key: .string("s-1"), "version": .string(id)])
    }

    /// A done deploy step: the section's first deploy to `destination`.
    func makeAFirstDeploy(to destination: String) throws {
        let id: String = try FolderIdentityFile.identifier(forWorkingFolder: root)
        let folder: UndoWorkingFolder = UndoWorkingFolder(id: id, pathAtTheTime: root.path)
        let op: UndoOp = UndoOp.external(target: target(destination), before: .null, after: version(destination, "d-new"))
        let list: UndoJournal = journal()
        try list.withLock { (writer: UndoJournalWriter) in
            let step: UndoStep = UndoStep(
                seq: 1, madeAt: "2026-12-17T01:00:00Z", action: UndoAction(key: "deploySection", arguments: ["section": "1"]),
                madeBy: "menu", workingFolder: folder, course: "ICS3U", section: 1, actionClass: nil, holds: "section", ops: [op]
            )
            try writer.append(UndoEventLine(seq: 1, event: .begin, step: step, process: list.process))
            try writer.append(UndoEventLine(seq: 1, event: .applied))
            try writer.sync()
        }
        host.show(destination == "netlify" ? "netlify" : "cloudflare_pages", "s-1", .version("d-new"))
    }

    func move(_ direction: UndoDirection) async -> UndoOutcome {
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        return await UndoLeaseTaking.move(direction, in: journal(), resolveRoot: { _ in workingFolder }, places: places)
    }

    /// Every line of the list, as written.
    func lines() throws -> [UndoEventLine] {
        var result: [UndoEventLine] = []
        let names: [String] = try FileManager.default.contentsOfDirectory(atPath: listFolder.path).sorted()
        for name in names where name.hasSuffix(".jsonl") {
            let text: String = try String(contentsOf: listFolder.appendingPathComponent(name), encoding: .utf8)
            for line in text.components(separatedBy: "\n") where !line.isEmpty {
                if let event = UndoEventLine.decoded(from: Data(line.utf8)) {
                    result.append(event)
                }
            }
        }
        return result
    }

    func linesOf(_ kind: UndoEventKind) throws -> [UndoEventLine] {
        var result: [UndoEventLine] = []
        for line in try lines() where line.event == kind.rawValue {
            result.append(line)
        }
        return result
    }

    func buildsFolderHoldsNoPage() -> Bool {
        let builds: URL = BuildOutputLocation.buildsFolder(forWorkingFolder: root)
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: builds.path)) ?? []
        for name in names where name.hasPrefix(".one-page-") {
            return false
        }
        return true
    }

    // MARK: - Tests

    /// The one page: index.html and 404.html, each with the ruled sentence
    /// as its title and its text (Round 12 R2).
    func testTheOnePageHoldsTheRuledSentenceAtEveryAddress() throws {
        try makeAFirstDeploy(to: "netlify")
        let page: UndoOnePage = try XCTUnwrap(UndoOnePage(target: target("netlify"), workingFolder: root))
        XCTAssertTrue(page.make())
        defer {
            UndoOnePage.remove(page.folder)
        }
        XCTAssertEqual(page.courseCode, "ICS3U")
        XCTAssertEqual(page.section, 1)
        XCTAssertTrue(page.folder.path.hasPrefix(BuildOutputLocation.buildsFolder(forWorkingFolder: root).path), "in the builds folder, which the container sees")
        for name in UndoOnePage.fileNames {
            let text: String = try String(contentsOf: page.folder.appendingPathComponent(name), encoding: .utf8)
            XCTAssertTrue(text.contains("<title>This class website is not available right now.</title>"), name)
            XCTAssertTrue(text.contains("<p>This class website is not available right now.</p>"), name)
        }
    }

    /// Netlify: the draft uploaded before the lock and named on the
    /// `undoing` line, made live by the restore, named on `undone`; the page
    /// folder gone; Redo rolls forward to the class site.
    func testNetlifyFirstDeployUndoStandsTheOnePageInAndRedoBringsTheSiteBack() async throws {
        try makeAFirstDeploy(to: "netlify")
        let undone: UndoOutcome = await move(.backward)
        guard case .undone = undone else {
            XCTFail("the first deploy is undone: \(undone)")
            return
        }
        let stood: UndoJSON = version("netlify", "one-page-1")
        XCTAssertEqual(host.shown("netlify", "s-1"), .version("one-page-1"), "the one page is live at the same address")
        XCTAssertEqual(host.everyUpload().count, 1)
        XCTAssertEqual(Set(host.everyUpload().first?.keys.sorted() ?? []), Set(UndoOnePage.fileNames))
        XCTAssertEqual(host.everyUpload().first?["404.html"], UndoOnePage.html)
        XCTAssertTrue(buildsFolderHoldsNoPage(), "the one-page folder is removed")
        XCTAssertEqual(try linesOf(.undoing).first?.stoodIn, [target("netlify"): stood], "named before it goes live")
        XCTAssertEqual(try linesOf(.undone).first?.stoodIn, [target("netlify"): stood])
        XCTAssertEqual(try journal().read().records[1]?.stoodIn, [target("netlify"): stood], "the list keeps it")

        let redone: UndoOutcome = await move(.forward)
        guard case .redone = redone else {
            XCTFail("Redo brings the class site back: \(redone)")
            return
        }
        XCTAssertEqual(host.shown("netlify", "s-1"), .version("d-new"))
        XCTAssertEqual(host.everyUpload().count, 1, "Redo uploads nothing")
    }

    /// Cloudflare Pages: uploaded in the swap, live at once, named on a
    /// line at the upload (a second `undoing`, which moves nothing) and on
    /// `undone`; Redo rolls back to the class site's deployment.
    func testCloudflareFirstDeployUndoUploadsInTheSwapAndNamesItAtTheUpload() async throws {
        try makeAFirstDeploy(to: "cloudflare_pages")
        let undone: UndoOutcome = await move(.backward)
        guard case .undone = undone else {
            XCTFail("the first deploy is undone: \(undone)")
            return
        }
        let stood: UndoJSON = version("cloudflare_pages", "one-page-1")
        XCTAssertEqual(host.shown("cloudflare_pages", "s-1"), .version("one-page-1"))
        let undoing: [UndoEventLine] = try linesOf(.undoing)
        XCTAssertEqual(undoing.count, 2, "the line at the upload")
        XCTAssertNil(undoing.first?.stoodIn, "nothing is known before the upload")
        XCTAssertEqual(undoing.last?.stoodIn, [target("cloudflare_pages"): stood])
        XCTAssertEqual(try linesOf(.undone).first?.stoodIn, [target("cloudflare_pages"): stood])
        XCTAssertTrue(buildsFolderHoldsNoPage())
        XCTAssertNotNil(try journal().read().offer(now: Date()).redoCandidate, "the step is undone, Redo offered")

        let redone: UndoOutcome = await move(.forward)
        guard case .redone = redone else {
            XCTFail("Redo brings the class site back: \(redone)")
            return
        }
        XCTAssertEqual(host.shown("cloudflare_pages", "s-1"), .version("d-new"))
    }

    /// A website changed since the first deploy: refused, nothing uploaded.
    func testAFirstDeployChangedSinceUploadsNothing() async throws {
        try makeAFirstDeploy(to: "netlify")
        host.show("netlify", "s-1", .version("d-other"))
        let outcome: UndoOutcome = await move(.backward)
        guard case .refused(let refusal, _) = outcome, case .changedSince = refusal else {
            XCTFail("refused as changed since: \(outcome)")
            return
        }
        XCTAssertEqual(host.everyUpload().count, 0)
        XCTAssertTrue(buildsFolderHoldsNoPage())
    }

    /// A cut-off Undo whose one page went live: recovery reads `stoodIn`
    /// from the step's lines, so the website op is judged as put back.
    func testACutOffUndoIsJudgedByTheStoodInItsLinesName() throws {
        try makeAFirstDeploy(to: "netlify")
        let stood: UndoJSON = version("netlify", "one-page-9")
        let list: UndoJournal = journal()
        let gone: UndoProcess = UndoProcess(host: "elsewhere", pid: 999_999, name: "Plantoir", started: "never")
        try list.withLock { (writer: UndoJournalWriter) in
            try writer.append(UndoEventLine(seq: 1, event: .undoing, process: gone, stoodIn: [target("netlify"): stood]))
            try writer.sync()
        }
        host.show("netlify", "s-1", .version("one-page-9"))
        XCTAssertEqual(UndoWebsiteRecovery.standInsOfCutOffSteps(list), [target("netlify"): stood])
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        places.standIns.know(UndoWebsiteRecovery.standInsOfCutOffSteps(list))
        let op: UndoOp = UndoOp.external(target: target("netlify"), before: .null, after: version("netlify", "d-new"))
        XCTAssertEqual(UndoCheck.websiteState(of: op, target: target("netlify"), places: places), .before)
    }

    /// `undo.stoodInCases`: the lines of a first deploy's Undo, folded.
    func testTheStoodInCasesFoldAsTheContractSays() throws {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/shared-rules.json")
        let object: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any])
        let undo: [String: Any] = try XCTUnwrap(object["undo"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(undo["stoodInCases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let name: String = testCase["name"] as? String ?? "?"
            let folder: URL = listFolder.appendingPathComponent(UUID().uuidString, isDirectory: true)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            var text: String = ""
            for line in testCase["lines"] as? [Any] ?? [] {
                let data: Data = try JSONSerialization.data(withJSONObject: line, options: [.sortedKeys])
                text += String(decoding: data, as: UTF8.self) + "\n"
            }
            let list: UndoJournal = UndoJournal(folderURL: folder)
            try list.withLock { (writer: UndoJournalWriter) in
                for line in text.components(separatedBy: "\n") where !line.isEmpty {
                    let event: UndoEventLine = try XCTUnwrap(UndoEventLine.decoded(from: Data(line.utf8)), name)
                    try writer.append(event)
                }
                try writer.sync()
            }
            let record: UndoStepRecord = try XCTUnwrap(try list.read().records[1], name)
            XCTAssertEqual(record.phase.rawValue, testCase["phase"] as? String, "\(name): phase")
            var wanted: [String: UndoJSON] = [:]
            for (target, value) in testCase["stoodIn"] as? [String: Any] ?? [:] {
                let data: Data = try JSONSerialization.data(withJSONObject: value)
                wanted[target] = try JSONDecoder().decode(UndoJSON.self, from: data)
            }
            XCTAssertEqual(record.stoodIn, wanted, "\(name): stoodIn")
            // The one page stands in on a website the step deployed to: a
            // row whose op names another host is a wrong row.
            var deployedTargets: Set<String> = []
            for op in record.step.ops {
                if let deployedTarget = op.target {
                    deployedTargets.insert(deployedTarget)
                }
            }
            for standInTarget in wanted.keys {
                XCTAssertTrue(deployedTargets.contains(standInTarget), "\(name): \(standInTarget) is no op's target")
            }
        }
    }

    // MARK: - #1071 D4e: the one page is recorded

    /// A Cloudflare upload whose answer is lost still went live: the
    /// website is read again under the lease, and what it shows is named
    /// as the one page on the line at the upload and on `undone`.
    func testACloudflareUploadWhoseAnswerIsLostIsReadBackAndRecorded() async throws {
        try makeAFirstDeploy(to: "cloudflare_pages")
        host.loseTheAnswer()
        let undone: UndoOutcome = await move(.backward)
        guard case .undone = undone else {
            XCTFail("the page went live, so the first deploy is undone: \(undone)")
            return
        }
        let stood: UndoJSON = version("cloudflare_pages", "one-page-1")
        XCTAssertEqual(try linesOf(.undoing).last?.stoodIn, [target("cloudflare_pages"): stood])
        XCTAssertEqual(try linesOf(.undone).first?.stoodIn, [target("cloudflare_pages"): stood])
        XCTAssertTrue(buildsFolderHoldsNoPage())
    }

    /// A cut-off Cloudflare Undo with no line naming its page (Plantoir was
    /// stopped mid-upload): recovery knows the page by its message.
    func testACutOffCloudflareUndoIsKnownByTheOnePagesMessage() async throws {
        try makeAFirstDeploy(to: "cloudflare_pages")
        let list: UndoJournal = journal()
        let gone: UndoProcess = UndoProcess(host: "elsewhere", pid: 999_999, name: "Plantoir", started: "never")
        try list.withLock { (writer: UndoJournalWriter) in
            try writer.append(UndoEventLine(seq: 1, event: .undoing, process: gone))
            try writer.sync()
        }
        host.show("cloudflare_pages", "s-1", .version("one-page-7"))
        let unmarked: [String: UndoJSON] = await UndoWebsiteRecovery.onePagesLiveByTheirMessage(list, host: host)
        XCTAssertEqual(unmarked, [:], "a version without the message is not the one page")
        host.mark("one-page-7")
        let known: [String: UndoJSON] = await UndoWebsiteRecovery.onePagesLiveByTheirMessage(list, host: host)
        XCTAssertEqual(known, [target("cloudflare_pages"): version("cloudflare_pages", "one-page-7")])
    }

    /// Cloudflare's answer names the live deployment's message; only the
    /// one page's is taken.
    func testTheOnePagesMessageIsReadFromCloudflaresAnswer() throws {
        XCTAssertEqual(UndoOnePage.cloudflareMessage, "Plantoir one page")
        func answer(_ message: String) -> Data {
            let text: String = "{\"result\":{\"canonical_deployment\":{\"id\":\"dep-1\",\"deployment_trigger\":"
                + "{\"metadata\":{\"commit_message\":\"" + message + "\"}}}}}"
            return Data(text.utf8)
        }
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.onePageVersion(in: answer("Plantoir one page")), "dep-1")
        XCTAssertNil(UndoWebsiteHostOverHTTPS.onePageVersion(in: answer("Week 3 notes")))
    }

    /// The launcher's own refusal is taken for the support log, without a
    /// path.
    func testTheLaunchersRefusalIsTakenWithoutAPath() {
        let output: String = "Starting...\n❌ Cloudflare token missing. Nothing was uploaded.\n Details: x\n"
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.refusal(inOutput: output), "Cloudflare token missing. Nothing was uploaded.")
        XCTAssertEqual(UndoWebsiteHostOverHTTPS.refusal(inOutput: "❌ No page to upload at /Users/x/page. Nothing was uploaded.\n"),
                       "No page to upload.")
        XCTAssertNil(UndoWebsiteHostOverHTTPS.refusal(inOutput: "all fine\n"))
    }

    /// The real host waits for every holder of the launcher's output, so a
    /// part that outlives the launcher still reads the page, and its line
    /// is read whole. The launcher is a stand-in script; no host is reached.
    func testTheRealHostWaitsForTheWholeUploadBeforeThePageGoes() async throws {
        let launcher: String = """
        #!/bin/bash
        page="${@: -1}"
        ( cat "$page/index.html" > "$PWD/seen.html"
          echo 'PLANTOIR_DEPLOY_REPLACED: {"destination":"cloudflare_pages","project":"s-1","before":"d-new","after":"one-page-r"}' ) &
        exit 0
        """
        try launcher.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        let page: UndoOnePage = try XCTUnwrap(UndoOnePage(target: target("cloudflare_pages"), workingFolder: root))
        XCTAssertTrue(page.make())
        defer {
            UndoOnePage.remove(page.folder)
        }
        let real: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: "")
        let made: String? = await real.standInAhead(destination: "cloudflare_pages", site: "s-1", page: page)
        XCTAssertEqual(made, "one-page-r")
        let seen: String = try String(contentsOf: root.appendingPathComponent("seen.html"), encoding: .utf8)
        XCTAssertTrue(seen.contains(UndoOnePage.sentence))
    }
}
