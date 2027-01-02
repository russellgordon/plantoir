import Foundation
import WebKit

/// The three scripts of `website-check/`, bundled with the app
/// (`contracts/shared-rules.json` → `websiteCheck.code`).
nonisolated struct WebsiteCheckScripts: Sendable {

    // MARK: - Stored properties

    let judgements: String
    let drawingClock: String
    let videoPlayer: String

    // MARK: - Functions

    /// The bundled scripts, or nil in a copy of the app without them.
    static func bundled(in bundle: Bundle = Bundle.main) -> WebsiteCheckScripts? {
        guard let folder = bundle.resourceURL?.appendingPathComponent("website-check") else {
            return nil
        }
        return read(from: folder)
    }

    static func read(from folder: URL) -> WebsiteCheckScripts? {
        guard let judgements = try? String(contentsOf: folder.appendingPathComponent("judgements.js"), encoding: .utf8),
              let clock = try? String(contentsOf: folder.appendingPathComponent("drawing-clock.js"), encoding: .utf8),
              let player = try? String(contentsOf: folder.appendingPathComponent("video-player.js"), encoding: .utf8) else {
            return nil
        }
        return WebsiteCheckScripts(judgements: judgements, drawingClock: clock, videoPlayer: player)
    }
}

/// Asks a video's host, at its public address, whether the video is there.
nonisolated protocol WebsiteCheckVideoHost: Sendable {

    /// The number the host answered with, or nil for no answer.
    func status(of address: URL) async -> Int?
}

/// The real one: nothing kept, nothing sent but the video's address.
nonisolated struct WebsiteCheckVideoHostOverHTTPS: WebsiteCheckVideoHost {

    // MARK: - Functions

    func status(of address: URL) async -> Int? {
        let configuration: URLSessionConfiguration = URLSessionConfiguration.ephemeral
        configuration.timeoutIntervalForRequest = 20
        let session: URLSession = URLSession(configuration: configuration)
        defer {
            session.finishTasksAndInvalidate()
        }
        guard let (_, response) = try? await session.data(from: address) else {
            return nil
        }
        return (response as? HTTPURLResponse)?.statusCode
    }
}

/// Opens ONE page of the class website out of the teacher's sight and waits
/// for its own answers (#1233).
///
/// **In no window at all.** The web view is never put in a window, so nothing
/// is drawn on the screen, macOS lists no window for it, and VoiceOver has
/// nothing to reach (measured; `websiteCheck.outOfSight`). It is no control,
/// so it is not an invisible one: there is nothing here to press.
///
/// Out of sight WebKit stops a page's drawing clock, so this turns it
/// (`turnTheDrawingClock`). The limit is real: when it passes, whatever has
/// not answered is `unknown`, never broken.
@MainActor
final class WebsiteCheckBrowser: NSObject, WKNavigationDelegate {

    // MARK: - Types

    /// What a video player's own frame says (`video-player.js`).
    nonisolated private struct PlayerFacts: Decodable {

        // MARK: - Stored properties

        let status: String?
        let video: Bool
    }

    /// What is known of one video.
    private struct KnownVideo {

        // MARK: - Stored properties

        var state: String
        /// Whether its host or its player has answered at all.
        var hostAnswered: Bool
        /// What the host's public address answered, or nil for no answer.
        var publicAnswered: Int? = nil

        // MARK: - Computed properties

        /// Vimeo's public address says it does not have it, which settles
        /// nothing: only the player's own word does.
        var isDoubted: Bool {
            return state == "ask" && publicAnswered == 404
        }
    }

    // MARK: - Stored properties

    private let webView: WKWebView
    private let scripts: WebsiteCheckScripts
    private let videoHost: any WebsiteCheckVideoHost
    private let secondsAllowed: Double
    private var clockHand: Task<Void, Never>?

    private var pageStatus: Int = 0
    /// The page itself is in the web view, no longer the empty one before it.
    private var hasArrived: Bool = false
    private var didNotArrive: Bool = false
    private var playerFrames: [String: WKFrameInfo] = [:]
    private var playerStatuses: [String: Int] = [:]
    /// What is known of each video, by its player's address.
    private var videos: [String: KnownVideo] = [:]

    // MARK: - Initializer

    /// `secondsAllowed` is the contract's limit; a test gives a shorter one.
    init(
        store: WKWebsiteDataStore,
        scripts: WebsiteCheckScripts,
        videoHost: any WebsiteCheckVideoHost,
        secondsAllowed: Double = Double(WebsiteCheckRules.secondsForAPage),
        secondsBeforeAskingForFiles: Double = Double(WebsiteCheckRules.secondsBeforeAskingForFiles)
    ) {
        let configuration: WKWebViewConfiguration = WKWebViewConfiguration()
        configuration.websiteDataStore = store
        configuration.mediaTypesRequiringUserActionForPlayback = .all
        configuration.userContentController.addUserScript(WKUserScript(
            source: scripts.drawingClock, injectionTime: .atDocumentStart, forMainFrameOnly: false, in: .page
        ))
        let limits: String = "window.plantoirWebsiteCheck.configure({"
            + "secondsBeforeAskingForFiles: \(secondsBeforeAskingForFiles), "
            + "secondsAPageGivesUpAfter: \(WebsiteCheckRules.secondsAPageGivesUpAfter)})"
        configuration.userContentController.addUserScript(WKUserScript(
            source: scripts.judgements + "\n" + limits, injectionTime: .atDocumentStart, forMainFrameOnly: true, in: .page
        ))
        self.webView = WKWebView(frame: CGRect(x: 0, y: 0, width: 1280, height: 900), configuration: configuration)
        self.scripts = scripts
        self.videoHost = videoHost
        self.secondsAllowed = secondsAllowed
        super.init()
        webView.navigationDelegate = self
    }

    // MARK: - Functions

    /// Opens `page` and answers what it says, at the limit at the latest.
    /// Cancelling the task ends it at once.
    func check(_ page: WebsiteCheckPlan.Page) async -> WebsiteCheckPageResult {
        // No page may make a sound out of the teacher's sight, whatever it
        // takes for a person's press.
        await webView.setAllMediaPlaybackSuspended(true)
        turnTheDrawingClock()
        defer {
            close()
        }
        let clock: ContinuousClock = ContinuousClock()
        let limit: ContinuousClock.Instant = clock.now.advanced(by: .seconds(secondsAllowed))
        var items: [WebsiteCheckItem] = []
        var leftOut: Int = 0
        webView.load(URLRequest(url: page.address))
        while clock.now < limit && !Task.isCancelled {
            if didNotArrive || pageStatus >= 400 {
                break
            }
            if hasArrived, let answer = await ask(), answer.ready {
                leftOut = answer.leftOut
                items = await askingAboutVideos(in: answer.items)
                if !WebsiteCheckBrowser.isStillWaiting(items) {
                    break
                }
            }
            // How often it looks, not a wait for something to settle.
            try? await Task.sleep(for: .milliseconds(WebsiteCheckRules.millisecondsBetweenLooks))
        }
        return WebsiteCheckPageResult(
            place: page.place, wasReached: pageStatus != 0,
            items: WebsiteCheckBrowser.settledAtTheEnd(items, videos: videos), leftOut: leftOut
        )
    }

    static func isStillWaiting(_ items: [WebsiteCheckItem]) -> Bool {
        for item in items where item.state == "wait" || item.state == "ask" {
            return true
        }
        return false
    }

    /// A video whose host answered without settling it: nothing is said.
    private static func settledAtTheEnd(
        _ items: [WebsiteCheckItem], videos: [String: KnownVideo]
    ) -> [WebsiteCheckItem] {
        var settled: [WebsiteCheckItem] = []
        for item in items {
            let known: KnownVideo? = videos[item.address ?? ""]
            let isAnswered: Bool = known?.hostAnswered == true && known?.isDoubted == false
            settled.append(item.state == "ask" && isAnswered ? item.changed(to: "notSaid") : item)
        }
        return settled
    }

    private func close() {
        clockHand?.cancel()
        webView.stopLoading()
        webView.navigationDelegate = nil
        webView.configuration.userContentController.removeAllUserScripts()
    }

    /// Calls the page's drawing clock about 60 times a second
    /// (`drawing-clock.js`), which WebKit does not do for a view in no window.
    private func turnTheDrawingClock() {
        clockHand = Task { [weak self] in
            while !Task.isCancelled {
                guard let webView = self?.webView else {
                    return
                }
                _ = try? await webView.evaluateJavaScript("window.plantoirFrame?.(); 0")
                try? await Task.sleep(for: .milliseconds(WebsiteCheckRules.drawingClockMilliseconds))
            }
        }
    }

    private func ask() async -> WebsiteCheckAnswer? {
        let script: String = "window.plantoirWebsiteCheck ? window.plantoirWebsiteCheck.judge() : null"
        guard let text = try? await webView.evaluateJavaScript(script) as? String else {
            return nil
        }
        return try? JSONDecoder().decode(WebsiteCheckAnswer.self, from: Data(text.utf8))
    }

    // MARK: - Functions: videos

    private func askingAboutVideos(in items: [WebsiteCheckItem]) async -> [WebsiteCheckItem] {
        var answered: [WebsiteCheckItem] = []
        for item in items {
            guard item.state == "ask", let player = item.address, let host = item.host else {
                answered.append(item)
                continue
            }
            if videos[player] == nil {
                videos[player] = await askTheHost(player: player, host: host)
            }
            if videos[player]?.state == "ask" {
                await askThePlayer(player: player, host: host)
            }
            answered.append(item.changed(to: videos[player]?.state ?? "ask"))
        }
        return answered
    }

    /// The host's public address first (`websiteCheck.videos`).
    private func askTheHost(player: String, host: String) async -> KnownVideo {
        guard let video = WebsiteCheckRules.videoAddress(player: player, host: host),
              let address = WebsiteCheckRules.publicAddress(video: video, host: host) else {
            return KnownVideo(state: "notSaid", hostAnswered: true)
        }
        let status: Int? = await videoHost.status(of: address)
        switch WebsiteCheckRules.videoOutcome(publicStatus: status, host: host) {
        case .ok:
            return KnownVideo(state: "ok", hostAnswered: true)
        case .broken:
            return KnownVideo(state: "broken", hostAnswered: true)
        default:
            return KnownVideo(state: "ask", hostAnswered: status != nil, publicAnswered: status)
        }
    }

    /// The second opinion: the player on the page, looked into by the app.
    private func askThePlayer(player: String, host: String) async {
        let status: Int = playerStatuses[player] ?? 0
        if status != 0 {
            videos[player]?.hostAnswered = true
        }
        var facts: PlayerFacts = PlayerFacts(status: nil, video: false)
        if status < 400, let frame = playerFrames[player],
           let text = try? await webView.evaluateJavaScript(scripts.videoPlayer, in: frame, contentWorld: .page) as? String,
           let said = try? JSONDecoder().decode(PlayerFacts.self, from: Data(text.utf8)) {
            facts = said
        }
        let state: String = WebsiteCheckRules.videoState(
            host: host, publicAnswered: videos[player]?.publicAnswered, playerAnswered: status,
            status: facts.status, hasVideo: facts.video
        )
        if state != "wait" {
            videos[player]?.state = state
        }
    }

    // MARK: - WKNavigationDelegate

    func webView(_ webView: WKWebView, decidePolicyFor navigationResponse: WKNavigationResponse) async -> WKNavigationResponsePolicy {
        let status: Int = (navigationResponse.response as? HTTPURLResponse)?.statusCode ?? 0
        if navigationResponse.isForMainFrame {
            pageStatus = status
        } else if let address = navigationResponse.response.url?.absoluteString {
            playerStatuses[address] = status
        }
        return .allow
    }

    func webView(_ webView: WKWebView, decidePolicyFor navigationAction: WKNavigationAction) async -> WKNavigationActionPolicy {
        if let frame = navigationAction.targetFrame, !frame.isMainFrame, let address = navigationAction.request.url?.absoluteString {
            playerFrames[address] = frame
        }
        return .allow
    }

    func webView(_ webView: WKWebView, didCommit navigation: WKNavigation!) {
        hasArrived = true
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: any Error) {
        didNotArrive = true
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        didNotArrive = true
    }
}
