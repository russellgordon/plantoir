import WebKit
import XCTest
@testable import QuartzTeachers

/// The website check on real pages, out of sight (#1233): the bundled
/// judgements on small saved pages, healthy and broken, and a whole check from
/// its first page to the Problems tab's record. Every page is served from this
/// Mac by the app's own folder server; YouTube and Vimeo are a stand-in, so
/// nothing here goes to the internet.
@MainActor
final class WebsiteCheckPageTests: XCTestCase {

    // MARK: - Types

    /// Answers for YouTube and Vimeo: each number in turn, the last for ever.
    actor VideoHostStandIn: WebsiteCheckVideoHost {

        // MARK: - Stored properties

        private var answers: [Int?]

        // MARK: - Initializer

        init(_ answers: [Int?]) {
            self.answers = answers
        }

        // MARK: - Functions

        func status(of address: URL) async -> Int? {
            if answers.count > 1 {
                return answers.removeFirst()
            }
            return answers.first ?? nil
        }
    }

    /// A connection that is there, or is not.
    struct ReachStandIn: WebsiteCheckReach {

        // MARK: - Stored properties

        let isConnected: Bool

        // MARK: - Functions

        func answers(at address: URL) async -> Bool {
            return isConnected
        }
    }

    /// What the website serves for a page: each in turn, the last for ever.
    actor ServedPageStandIn: WebsiteCheckServedPage {

        // MARK: - Stored properties

        private var pages: [String]

        // MARK: - Initializer

        init(_ pages: [String]) {
            self.pages = pages
        }

        // MARK: - Functions

        func html(at address: URL) async -> String? {
            if pages.count > 1 {
                return pages.removeFirst()
            }
            return pages.first
        }
    }

    // MARK: - Stored properties

    static let diagram: String =
        "<code class=\"mermaid\"><svg aria-roledescription=\"pie\"><g><text>Rocks</text></g></svg></code>"
    static let pictureGone: String = diagram + "<img src=\"./gone.png\">"
    static let neverReady: String = "<div class=\"pl-figure pl-plot\"></div>"

    // MARK: - Functions

    static func cases() throws -> [[String: Any]] {
        let url: URL = FixWithAssistantTests.repositoryRoot()
            .appendingPathComponent("browser-checks/fixtures/website-check-pages.json")
        let file: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(file["cases"] as? [[String: Any]])
    }

    static func page(_ body: String) -> String {
        return "<!doctype html><html><head><meta charset=\"utf-8\"><script src=\"./postscript.js\"></script></head>"
            + "<body><article>\(body)</article></body></html>"
    }

    func makeFolder() throws -> URL {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("WebsiteCheckPageTests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        addTeardownBlock {
            try? FileManager.default.removeItem(at: folder)
        }
        return folder
    }

    func write(_ data: Data, to path: String, in folder: URL) throws {
        let url: URL = folder.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try data.write(to: url)
    }

    func serve(_ folder: URL) async throws -> URL {
        var candidates: [Int] = []
        for _ in 1...10 {
            candidates.append(Int.random(in: 49_500...64_000))
        }
        let started = try await DeployedFolderServer.start(root: folder, candidates: candidates, onFolderGone: { _ in })
        addTeardownBlock {
            await started.server.stop()
        }
        return try XCTUnwrap(URL(string: "http://127.0.0.1:\(started.server.port)/"))
    }

    /// The three scripts, from the app itself: a copy without them could check
    /// nothing, and would say to look at the internet connection.
    func scripts() throws -> WebsiteCheckScripts {
        return try XCTUnwrap(WebsiteCheckScripts.bundled(), "website-check/ is not in the app")
    }

    /// A course whose last deploy showed `pages`, by place and body, with its
    /// built site served from this Mac.
    func makeRequest(
        pages: [String: String], files: [String: Data] = [:], why: WebsiteCheckReason = .command,
        deploy: String = "20261228T140000Z-netlify"
    ) async throws -> WebsiteCheckRun.Request {
        let course: URL = try makeFolder()
        let site: String = ".merged_output/section1/public/"
        var sources: [String: Any] = [:]
        for (place, body) in pages {
            let slug: String = place.replacingOccurrences(of: " ", with: "-")
            sources[slug] = ["source": place + ".md", "hidden": false]
            try write(Data(WebsiteCheckPageTests.page(body).utf8), to: site + slug + ".html", in: course)
        }
        for (path, data) in files {
            try write(data, to: site + path, in: course)
        }
        try write(Data(), to: site + "postscript.js", in: course)
        try write(
            try JSONSerialization.data(withJSONObject: ["pages": sources]),
            to: ".merged_output/section1/" + PreviewedPageSource.listFileName, in: course
        )
        try write(
            try JSONSerialization.data(withJSONObject: ["places": pages.keys.sorted()]),
            to: ".publish_state/section1.published-pages/\(deploy).json", in: course
        )
        return WebsiteCheckRun.Request(
            courseFolder: course, courseCode: "MPM2D", courseShown: "MPM2D", sectionNumber: 1,
            website: WebsiteCheckPlan.Website(
                deploy: deploy, address: try await serve(course.appendingPathComponent(site))
            ),
            why: why
        )
    }

    func tools(
        videoAnswers: [Int?] = [nil], isConnected: Bool = true, seconds: Double = 20
    ) throws -> WebsiteCheckRun.Tools {
        return WebsiteCheckRun.Tools(
            scripts: try scripts(), videoHost: VideoHostStandIn(videoAnswers),
            reach: ReachStandIn(isConnected: isConnected), secondsForAPage: seconds, secondsBeforeAskingForFiles: 0.2
        )
    }

    func recordURL(_ request: WebsiteCheckRun.Request) -> URL {
        return WebsiteCheckRecord.url(courseFolder: request.courseFolder, sectionNumber: 1)
    }

    // MARK: - Tests: one page

    /// Every saved page, each in a web view in no window, says what the
    /// fixture says of it: every kind healthy and broken, and the ones that
    /// run out of time unknown.
    func testEverySavedPageIsJudgedAsItIs() async throws {
        let scripts: WebsiteCheckScripts = try scripts()
        for testCase in try WebsiteCheckPageTests.cases() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let folder: URL = try makeFolder()
            try write(
                Data(WebsiteCheckPageTests.page(try XCTUnwrap(testCase["body"] as? String)).utf8), to: "index.html", in: folder
            )
            try write(Data(), to: "postscript.js", in: folder)
            for (path, text) in try XCTUnwrap(testCase["files"] as? [String: String]) {
                try write(Data(text.utf8), to: path, in: folder)
            }
            for (path, text) in try XCTUnwrap(testCase["filesBase64"] as? [String: String]) {
                try write(try XCTUnwrap(Data(base64Encoded: text)), to: path, in: folder)
            }
            let runsOutOfTime: Bool = (testCase["runsOutOfTime"] as? Bool) ?? false
            let browser: WebsiteCheckBrowser = WebsiteCheckBrowser(
                store: WKWebsiteDataStore.nonPersistent(), scripts: scripts,
                videoHost: VideoHostStandIn([testCase["videoHostAnswers"] as? Int]),
                secondsAllowed: runsOutOfTime ? 3 : 20, secondsBeforeAskingForFiles: 0.2
            )
            let result: WebsiteCheckPageResult = await browser.check(
                WebsiteCheckPlan.Page(place: "index", address: try await serve(folder))
            )
            XCTAssertTrue(result.wasReached, name)
            var found: [String] = []
            for item in result.items {
                let outcome: String = WebsiteCheckRules.outcome(ofTries: [item.state]).rawValue
                found.append(
                    "\(item.kind) \(item.number) \(outcome) \(item.language ?? "") \(item.line ?? 0) \(item.text ?? "") \(item.host ?? "")"
                )
            }
            var expected: [String] = []
            for item in try XCTUnwrap(testCase["expect"] as? [[String: Any]]) {
                expected.append(
                    "\(item["kind"] ?? "") \(item["number"] ?? 0) \(item["outcome"] ?? "") \(item["language"] ?? "")"
                        + " \(item["line"] ?? 0) \(item["text"] ?? "") \(item["host"] ?? "")"
                )
            }
            XCTAssertEqual(found.sorted(), expected.sorted(), name)
            if let couldNotBeChecked = testCase["couldNotBeChecked"] as? Bool {
                XCTAssertEqual(result.couldNotBeChecked, couldNotBeChecked, name)
            }
        }
    }

    /// A page the website answers with an error is unknown, never broken.
    func testAPageThatIsNotThereCouldNotBeChecked() async throws {
        let address: URL = try await serve(try makeFolder())
        let browser: WebsiteCheckBrowser = WebsiteCheckBrowser(
            store: WKWebsiteDataStore.nonPersistent(), scripts: try scripts(), videoHost: VideoHostStandIn([nil])
        )
        let result: WebsiteCheckPageResult = await browser.check(WebsiteCheckPlan.Page(place: "a", address: address))
        XCTAssertTrue(result.wasReached)
        XCTAssertTrue(result.couldNotBeChecked)
    }

    // MARK: - Tests: a whole check

    func testACheckWritesItsRowsAndCountsItsPages() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(pages: [
            "Unit 1/Rocks": WebsiteCheckPageTests.diagram,
            "Unit 1/Minerals": WebsiteCheckPageTests.pictureGone,
            "Unit 1/Words": "<p>Nothing that runs</p>",
        ])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        var hasEnded: Bool = false
        run.start(request, tools: try tools()) {
            hasEnded = true
        }
        XCTAssertTrue(run.isRunning)
        await run.waitUntilEnded()
        XCTAssertTrue(hasEnded)
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.checked = 2
        count.problemIDs = ["pictureMissingOnTheWebsite|Unit 1/Minerals|1"]
        XCTAssertEqual(run.state, .ended(.finished(count)))
        let record: WebsiteCheckRecord = try XCTUnwrap(WebsiteCheckRecord.read(recordURL(request)))
        XCTAssertEqual(record.deploy, request.website.deploy)
        XCTAssertEqual(record.rows.count, 1)
        XCTAssertEqual(record.rows[0].source, "check")
        XCTAssertEqual(record.rows[0].item, "“Unit 1/Minerals”, picture 1: it is missing from the website.")
    }

    /// Plantoir tries a page again before it says anything (page thirty-eight).
    func testWhatIsBrokenOnceAndWorksTheNextTimeIsNoProblem() async throws {
        let video: String = "<iframe class=\"plantoir-video youtube\" src=\"./player/WUvTyaaNkzM\"></iframe>"
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Welcome": video], files: ["player/WUvTyaaNkzM.html": Data("<!doctype html>".utf8)]
        )
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: try tools(videoAnswers: [404, 200])) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.checked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
    }

    func testAPageThatRunsOutOfTimeIsNoProblem() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Graphs": WebsiteCheckPageTests.neverReady],
            files: ["static/function-plot/function-plot.js": Data()]
        )
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: try tools(seconds: 2)) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.notChecked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
        XCTAssertEqual(WebsiteCheckRecord.read(recordURL(request))?.rows, [])
    }

    /// The page before this deploy, whose picture is missing, is never judged:
    /// at the limit the page could not be checked.
    func testTheVersionBeforeTheDeployIsNeverJudged() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Rocks": WebsiteCheckPageTests.pictureGone], why: .deploy
        )
        var tools: WebsiteCheckRun.Tools = try tools(seconds: 1)
        tools.servedPage = ServedPageStandIn([WebsiteCheckPageTests.page("<p>The version before</p>")])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: tools) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.notChecked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
        XCTAssertEqual(WebsiteCheckRecord.read(recordURL(request))?.rows, [])
    }

    /// Nor when the teacher asks for the check, in the ten minutes after a
    /// deploy to GitHub Pages (ruling 318.5): the page could not be checked.
    func testTheOldVersionGitHubShowsIsNeverJudged() async throws {
        let formatter: ISO8601DateFormatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withYear, .withMonth, .withDay, .withTime, .withTimeZone]
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Rocks": WebsiteCheckPageTests.pictureGone], why: .command,
            deploy: formatter.string(from: Date()) + "-"
                + UndoWebsite.recordWord(forDestinationType: "github_pages")
        )
        var tools: WebsiteCheckRun.Tools = try tools(seconds: 1)
        tools.servedPage = ServedPageStandIn([WebsiteCheckPageTests.page("<p>The version before</p>")])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: tools) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.notChecked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
        XCTAssertEqual(WebsiteCheckRecord.read(recordURL(request))?.rows, [])
    }

    func testAPageIsJudgedOnceItsNewVersionIsServed() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Rocks": WebsiteCheckPageTests.diagram], why: .deploy
        )
        var tools: WebsiteCheckRun.Tools = try tools()
        tools.servedPage = ServedPageStandIn([
            WebsiteCheckPageTests.page("<p>The version before</p>"), WebsiteCheckPageTests.page(WebsiteCheckPageTests.diagram),
        ])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: tools) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.checked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
    }

    /// The same with the page asked for as the app asks for it.
    func testADeployedPageIsAskedForAndFoundToBeTheNewOne() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Unit 1/Rocks": WebsiteCheckPageTests.diagram], why: .deploy
        )
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: try tools(seconds: 5)) {}
        await run.waitUntilEnded()
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        count.checked = 1
        XCTAssertEqual(run.state, .ended(.finished(count)))
    }

    func testCancelStopsTheCheckAndWritesNothing() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(
            pages: ["Graphs": WebsiteCheckPageTests.neverReady],
            files: ["static/function-plot/function-plot.js": Data()]
        )
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: try tools(seconds: 10)) {}
        run.cancel()
        await run.waitUntilEnded()
        XCTAssertEqual(run.state, .ended(.cancelled))
        XCTAssertNil(WebsiteCheckRecord.read(recordURL(request)))
    }

    func testADeployStopsTheCheckAndLeavesNothingOfIt() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(pages: ["Rocks": WebsiteCheckPageTests.pictureGone])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        var hasEnded: Bool = false
        run.start(request, tools: try tools()) {
            hasEnded = true
        }
        run.stopForADeploy()
        XCTAssertEqual(run.state, .idle)
        // The next check runs to its end, and the one that was stopped never
        // speaks over it.
        run.start(request, tools: try tools()) {}
        await run.waitUntilEnded()
        XCTAssertFalse(hasEnded)
        XCTAssertFalse(run.isRunning)
    }

    func testNoConnectionSaysSoAndWritesNothing() async throws {
        let request: WebsiteCheckRun.Request = try await makeRequest(pages: ["Rocks": WebsiteCheckPageTests.pictureGone])
        let run: WebsiteCheckRun = WebsiteCheckRun()
        run.start(request, tools: try tools(isConnected: false)) {}
        await run.waitUntilEnded()
        XCTAssertEqual(run.state, .ended(.notReached))
        XCTAssertNil(WebsiteCheckRecord.read(recordURL(request)))
    }
}
