import Foundation
import Observation
import WebKit

/// Whether anything answers at the class website's own address.
nonisolated protocol WebsiteCheckReach: Sendable {

    func answers(at address: URL) async -> Bool
}

/// The real one: any answer at all counts, an error page included.
nonisolated struct WebsiteCheckReachOverHTTPS: WebsiteCheckReach {

    // MARK: - Functions

    func answers(at address: URL) async -> Bool {
        let configuration: URLSessionConfiguration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 30
        let session: URLSession = URLSession(configuration: configuration)
        defer {
            session.finishTasksAndInvalidate()
        }
        return (try? await session.data(from: address)) != nil
    }
}

/// One section's website check as this app runs it (#1233): what it is doing,
/// and how it ended. Held for the life of the app and never replaced, as
/// `SectionDeployRun` is and for its reason: the section's page is rebuilt at
/// every selection, and a check outlives it.
@MainActor
@Observable
final class WebsiteCheckRun {

    // MARK: - Types

    /// How far a check has come.
    enum State: Equatable {
        case idle
        /// Being read and reached: the pages are not counted yet.
        case starting
        case checking(page: Int, count: Int)
        case ended(WebsiteCheckEnding)
    }

    /// What a check needs, read from the course before it begins.
    struct Request: Sendable {

        // MARK: - Stored properties

        let courseFolder: URL
        let courseCode: String
        let courseShown: String
        let sectionNumber: Int
        let website: WebsiteCheckPlan.Website
        let why: WebsiteCheckReason
    }

    /// What a check reaches out with; a test gives its own.
    struct Tools: Sendable {

        // MARK: - Stored properties

        var scripts: WebsiteCheckScripts?
        var videoHost: any WebsiteCheckVideoHost = WebsiteCheckVideoHostOverHTTPS()
        var reach: any WebsiteCheckReach = WebsiteCheckReachOverHTTPS()
        var secondsForAPage: Double = Double(WebsiteCheckRules.secondsForAPage)
        var secondsBeforeAskingForFiles: Double = Double(WebsiteCheckRules.secondsBeforeAskingForFiles)
    }

    // MARK: - Stored properties

    private(set) var state: State = .idle

    /// The website the section was last deployed to, as last looked for;
    /// Check Website is greyed while there is none.
    private(set) var website: WebsiteCheckPlan.Website?

    /// Why the latest check began, which decides where it is drawn.
    private(set) var why: WebsiteCheckReason = .command

    /// The address the latest check opened.
    private(set) var address: URL?

    @ObservationIgnored private var task: Task<Void, Never>?

    /// The number of the latest check, so one that was stopped can never
    /// write over the next.
    @ObservationIgnored private var latest: Int = 0

    // MARK: - Computed properties

    var isRunning: Bool {
        switch state {
        case .starting, .checking:
            return true
        case .idle, .ended:
            return false
        }
    }

    // MARK: - Functions

    func noteTheWebsite(_ found: WebsiteCheckPlan.Website?) {
        if website != found {
            website = found
        }
    }

    /// Begins a check. Does nothing while one is running.
    func start(_ request: Request, tools: Tools, whenEnded: @escaping @MainActor () -> Void) {
        if isRunning {
            return
        }
        latest += 1
        let number: Int = latest
        why = request.why
        address = request.website.address
        state = .starting
        task = Task {
            let ending: WebsiteCheckEnding = await self.run(request, tools: tools, number: number)
            if self.latest != number {
                return
            }
            self.state = .ended(ending)
            self.task = nil
            ActivityTrail.note(
                .websiteChecked, WebsiteCheckRules.trailLine(ending: ending, why: request.why),
                course: request.courseCode, section: request.sectionNumber
            )
            whenEnded()
        }
    }

    /// Cancel: only the check stops, and it says so.
    func cancel() {
        task?.cancel()
    }

    /// A new deploy, or the course going away: the check stops and nothing
    /// of it stays on the screen.
    func stopForADeploy() {
        latest += 1
        task?.cancel()
        task = nil
        state = .idle
    }

    /// The teacher has seen how it ended and has gone on to something else.
    func clearTheEnding() {
        if !isRunning {
            state = .idle
        }
    }

    /// Waits for the check under way, for tests.
    func waitUntilEnded() async {
        await task?.value
    }

    // MARK: - Functions: the check

    private func run(_ request: Request, tools: Tools, number: Int) async -> WebsiteCheckEnding {
        guard let scripts = tools.scripts else {
            return .notReached
        }
        let pages: [WebsiteCheckPlan.Page] = await WebsiteCheckPlan.pages(
            courseFolder: request.courseFolder, sectionNumber: request.sectionNumber, website: request.website
        )
        if Task.isCancelled {
            return .cancelled
        }
        if !pages.isEmpty {
            let isReached: Bool = await tools.reach.answers(at: request.website.address)
            if Task.isCancelled {
                return .cancelled
            }
            if !isReached {
                return .notReached
            }
        }
        let results: [WebsiteCheckPageResult] = await check(pages, scripts: scripts, tools: tools, number: number)
        if Task.isCancelled {
            return .cancelled
        }
        if !results.isEmpty && WebsiteCheckRun.noneWasReached(results) {
            return .notReached
        }
        return finish(results, request: request)
    }

    static func noneWasReached(_ results: [WebsiteCheckPageResult]) -> Bool {
        for result in results where result.wasReached {
            return false
        }
        return true
    }

    /// Every page once, a few at a time, then the ones with something broken
    /// a second time, with nothing kept from the first.
    private func check(
        _ pages: [WebsiteCheckPlan.Page], scripts: WebsiteCheckScripts, tools: Tools, number: Int
    ) async -> [WebsiteCheckPageResult] {
        let first: Queue = Queue(pages: pages)
        await open(first, count: pages.count, scripts: scripts, tools: tools, number: number)
        var again: [WebsiteCheckPlan.Page] = []
        for page in pages {
            if let result = first.results[page.place], WebsiteCheckRules.isTriedAgain(result.items, tries: 1) {
                again.append(page)
            }
        }
        let second: Queue = Queue(pages: again)
        await open(second, count: nil, scripts: scripts, tools: tools, number: number)
        var results: [WebsiteCheckPageResult] = []
        for page in pages {
            guard var result = first.results[page.place] else {
                continue
            }
            if let later = second.results[page.place] {
                result.items = WebsiteCheckRules.joining(first: result.items, second: later.items)
            }
            results.append(result)
        }
        return results
    }

    /// Pages waiting to be opened, and what was learned of the others.
    private final class Queue {

        // MARK: - Stored properties

        var waiting: [WebsiteCheckPlan.Page]
        var results: [String: WebsiteCheckPageResult] = [:]
        var begun: Int = 0
        /// One store for the queue, so its pages share what they fetch; it
        /// keeps nothing on disk.
        let store: WKWebsiteDataStore = WKWebsiteDataStore.nonPersistent()

        // MARK: - Initializer

        init(pages: [WebsiteCheckPlan.Page]) {
            waiting = pages
        }
    }

    /// `count` is nil on the second try, which moves no number the teacher
    /// has already seen.
    private func open(
        _ queue: Queue, count: Int?, scripts: WebsiteCheckScripts, tools: Tools, number: Int
    ) async {
        await withTaskGroup(of: Void.self) { group in
            for _ in 1...WebsiteCheckRules.pagesAtOnce {
                group.addTask {
                    await self.openTheNextPages(of: queue, count: count, scripts: scripts, tools: tools, number: number)
                }
            }
        }
    }

    private func openTheNextPages(
        of queue: Queue, count: Int?, scripts: WebsiteCheckScripts, tools: Tools, number: Int
    ) async {
        while !queue.waiting.isEmpty && !Task.isCancelled {
            let page: WebsiteCheckPlan.Page = queue.waiting.removeFirst()
            queue.begun += 1
            if let count, latest == number {
                state = .checking(page: queue.begun, count: count)
            }
            let browser: WebsiteCheckBrowser = WebsiteCheckBrowser(
                store: queue.store, scripts: scripts, videoHost: tools.videoHost,
                secondsAllowed: tools.secondsForAPage,
                secondsBeforeAskingForFiles: tools.secondsBeforeAskingForFiles
            )
            queue.results[page.place] = await browser.check(page)
        }
    }

    /// Writes what was found beside the section's build, and counts it.
    private func finish(_ results: [WebsiteCheckPageResult], request: Request) -> WebsiteCheckEnding {
        let url: URL = WebsiteCheckRecord.url(courseFolder: request.courseFolder, sectionNumber: request.sectionNumber)
        let checkedAt: String = WebsiteCheckRecord.now()
        let rows: [[String: Any]] = WebsiteCheckRules.rows(
            pages: results, courseShown: request.courseShown, section: request.sectionNumber,
            checkedAt: checkedAt, before: WebsiteCheckRecord.rowObjects(at: url)
        )
        WebsiteCheckRecord.write(
            to: url, course: request.courseCode, section: request.sectionNumber, deploy: request.website.deploy,
            checkedAt: checkedAt, pages: results, rows: rows
        )
        var count: WebsiteCheckEnding.Count = WebsiteCheckEnding.Count()
        for result in results {
            if result.couldNotBeChecked {
                count.notChecked += 1
            } else {
                count.checked += 1
            }
        }
        // Only what THIS check found: a row kept for a page that could not
        // be checked is not counted.
        for row in rows where row["carried"] as? Bool == false {
            count.problemIDs.append((row["id"] as? String) ?? "")
        }
        return .finished(count)
    }
}
