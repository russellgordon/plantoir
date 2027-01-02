import CryptoKit
import Foundation

/// The website check's rules as pure functions (#1233): which pages are
/// opened, what an answer means, and which rows the Problems tab gets.
///
/// All of it is `contracts/shared-rules.json` → `websiteCheck`, whose cases
/// `WebsiteCheckRulesTests` runs here and Windows runs too. What counts as
/// working ON a page is not here: that is the bundled
/// `website-check/judgements.js`, one file for both apps and for the
/// developers' own check.
///
/// The bar is that a healthy page is never called broken. Whatever is not
/// certain is `unknown`, and a page that is only slow is unknown too.
nonisolated enum WebsiteCheckRules {

    // MARK: - Types

    /// `websiteCheck.outcomes`.
    enum Outcome: String, Equatable, Sendable {
        case ok
        case broken
        case unknown
    }

    // MARK: - Stored properties: limits

    static let secondsForAPage: Int = 120
    static let pagesAtOnce: Int = 3
    static let millisecondsBetweenLooks: Int = 100
    static let drawingClockMilliseconds: Int = 16
    static let secondsBeforeAskingForFiles: Int = 5
    static let secondsBetweenAsksForTheNewVersion: Int = 3
    static let secondsGitHubMayShowTheOldVersion: Int = 600
    static let secondsAPageGivesUpAfter: Int = 50
    static let triesBeforeAProblem: Int = 2

    /// `sectionProblems.prompt.maxCharacters`.
    static let promptMaxCharacters: Int = 400

    /// `websiteCheck.pages.holds`.
    static let holds: [String] = [
        "class=\"mermaid", "pl-plot", "pl-geogebra", "pl-phet", "plantoir-quiz", "plantoir-runner", "plantoir-video",
        "pl-model-open", "pl-music-play",
    ]

    /// The destinations that are a website to open.
    static let destinations: [String] = ["netlify", "cloudflare_pages", "github_pages"]

    // MARK: - Functions: when and what

    /// `websiteCheck.when.owed`: a deploy newer than the one last checked.
    /// The names begin with their time, so the later name is the later one.
    static func isOwed(newestDeploy: String?, lastChecked: String?) -> Bool {
        guard let newestDeploy, let lastChecked else {
            return false
        }
        return newestDeploy > lastChecked
    }

    /// Whether a built page holds something that runs, so is opened.
    static func isOpened(html: String) -> Bool {
        var body: Substring = Substring(html)
        if let start = html.range(of: "<body") {
            body = html[start.lowerBound...]
        }
        for sign in holds {
            if body.contains(sign) {
                return true
            }
        }
        return false
    }

    /// `websiteCheck.website`: the address of the website that `destination`
    /// serves, always https and ending in a slash, or nil when there is none
    /// on record.
    static func address(destination: String, ownDomain: String, record: [String: Any]) -> URL? {
        var host: String = tidied(ownDomain)
        if host.isEmpty && destination == "netlify" {
            host = tidied(record["ssl_url"] as? String ?? "")
            if host.isEmpty {
                host = tidied(record["url"] as? String ?? "")
            }
        }
        if host.isEmpty && destination == "cloudflare_pages" {
            host = tidied(record["subdomain"] as? String ?? "")
        }
        if host.isEmpty && destination == "github_pages" {
            // The repository comes after a slash: the website is a folder.
            host = tidied(record["address"] as? String ?? "")
        }
        if host.isEmpty {
            return nil
        }
        return URL(string: "https://" + host + "/")
    }

    /// An address without its scheme and closing slashes.
    private static func tidied(_ address: String) -> String {
        var text: String = address.trimmingCharacters(in: .whitespacesAndNewlines)
        for scheme in ["https://", "http://"] {
            if text.hasPrefix(scheme) {
                text = String(text.dropFirst(scheme.count))
            }
        }
        while text.hasSuffix("/") {
            text = String(text.dropLast())
        }
        return text
    }

    /// The live address of the page whose slug is `slug`: the front page is
    /// the website itself, and a folder's own page is the folder.
    static func pageAddress(slug: String, website: URL) -> URL {
        var place: String = slug
        if place == "index" {
            place = ""
        } else if place.hasSuffix("/index") {
            place = String(place.dropLast("index".count))
        }
        let escaped: String = place.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) ?? place
        return URL(string: website.absoluteString + escaped) ?? website
    }

    // MARK: - Functions: the version just deployed

    /// `websiteCheck.newVersion.asks`: whether each page is compared with the
    /// built one before it is judged. GitHub may show a page's old version for
    /// ten minutes after the new one is up (`servedAt` of the deploy's record),
    /// whatever began the check; a deploy that never saw it up is compared too.
    static func asksForTheNewVersion(why: WebsiteCheckReason, deploy: String, servedAt: String?, now: Date) -> Bool {
        if why == .deploy {
            return true
        }
        if !deploy.hasSuffix("-" + UndoWebsite.recordWord(forDestinationType: "github_pages")) {
            return false
        }
        guard let servedAt, let servedMoment = moment(from: servedAt) else {
            return true
        }
        return now.timeIntervalSince(servedMoment) < Double(secondsGitHubMayShowTheOldVersion)
    }

    /// A moment as `deploy.py` writes it, `yyyyMMddTHHmmssZ`.
    private static func moment(from text: String) -> Date? {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(secondsFromGMT: 0)
        formatter.dateFormat = "yyyyMMdd'T'HHmmss'Z'"
        return formatter.date(from: text)
    }

    /// The folder of its host a website is served from, `/name`, or empty when
    /// it has the whole address.
    static func folder(of website: URL) -> String {
        return website.path == "/" ? "" : website.path
    }

    /// `websiteCheck.newVersion`: whether the page the website serves is the
    /// one that was built, by its article without the links' addresses. What a
    /// deploy to GitHub Pages put in front of a picture's own address, the
    /// website's `folder`, is taken off first.
    static func isTheSameVersion(built: String, served: String, folder: String) -> Bool {
        guard let builtArticle = article(of: built, folder: folder),
              let servedArticle = article(of: served, folder: folder) else {
            return false
        }
        return builtArticle == servedArticle
    }

    private static func article(of html: String, folder: String) -> String? {
        guard let start = html.range(of: "<article"),
              let end = html.range(of: "</article>", options: .backwards),
              start.lowerBound < end.lowerBound else {
            return nil
        }
        let withoutLinks: String = html[start.lowerBound..<end.upperBound].replacingOccurrences(
            of: " href=(\"[^\"]*\"|'[^']*')", with: "", options: .regularExpression
        )
        if folder.isEmpty {
            return withoutLinks
        }
        return withoutLinks.replacingOccurrences(
            of: "(\\s(?:src|poster|data)=[\"']?)" + NSRegularExpression.escapedPattern(for: folder) + "/",
            with: "$1/", options: .regularExpression
        )
    }

    // MARK: - Functions: what an answer means

    /// One item's outcome from the state it ended in on each try.
    static func outcome(ofTries tries: [String]) -> Outcome {
        guard let last = tries.last else {
            return .unknown
        }
        switch last {
        case "ok", "notSaid":
            return .ok
        case "broken":
            return .broken
        default:
            return .unknown
        }
    }

    /// Whether a page is opened a second time: something on it is broken and
    /// it has not had all its tries.
    static func isTriedAgain(_ items: [WebsiteCheckItem], tries: Int) -> Bool {
        if tries >= triesBeforeAProblem {
            return false
        }
        for item in items where item.state == "broken" {
            return true
        }
        return false
    }

    /// What two tries of one page say together: only what is broken on both
    /// stays broken; anything else takes the other try's outcome.
    static func joining(first: [WebsiteCheckItem], second: [WebsiteCheckItem]) -> [WebsiteCheckItem] {
        var joined: [WebsiteCheckItem] = []
        for item in first {
            var state: String = item.state
            if item.state == "broken" {
                state = "wait"
                for later in second where later.identity == item.identity {
                    state = later.state
                }
            }
            joined.append(item.changed(to: state))
        }
        return joined
    }

    // MARK: - Functions: videos

    /// `websiteCheck.videos.byNumber`: what the host's public address says,
    /// or nil when the player has to be asked.
    ///
    /// Vimeo's 404 is not enough: it says that of a working unlisted video too
    /// when it is asked without its private part, and a working video must
    /// never be called missing.
    static func videoOutcome(publicStatus: Int?, host: String) -> Outcome? {
        if publicStatus == 200 {
            return .ok
        }
        if publicStatus == 404 && host == "youtube" {
            return .broken
        }
        return nil
    }

    /// `websiteCheck.videos.player`: the state the player's own words give:
    /// ok, broken, notSaid (it answered, and that settles nothing), or wait
    /// (it has said nothing yet).
    ///
    /// Vimeo's player answers 403 for an unlisted video written with only its
    /// number. A player may refuse for a passing reason too, so that is broken
    /// only when the public address (`publicAnswered`) did not have it either.
    static func videoState(
        host: String, publicAnswered: Int?, playerAnswered: Int, status: String?, hasVideo: Bool
    ) -> String {
        if host == "vimeo" && playerAnswered == 404 {
            return "broken"
        }
        if host == "vimeo" && playerAnswered == 403 && publicAnswered == 404 {
            return "broken"
        }
        guard let status else {
            return "wait"
        }
        if status == "ERROR" {
            return "broken"
        }
        // `video-player.js`: its owner has made it private, so no student sees it.
        if status == "PRIVATE" {
            return "broken"
        }
        if status == "OK" {
            return hasVideo ? "ok" : "wait"
        }
        return "notSaid"
    }

    /// The video's own address, from its player's; nil when the player shows
    /// no single video (a playlist).
    static func videoAddress(player: String, host: String) -> String? {
        guard let address = URLComponents(string: player), let id = address.path.split(separator: "/").last else {
            return nil
        }
        if host == "vimeo" {
            for character in id where !character.isNumber {
                return nil
            }
            // An unlisted video's private part (`videoRules.js`): without it
            // Vimeo is asked about a video it does not show.
            for part in address.queryItems ?? [] where part.name == "h" {
                if let hash = part.value, !hash.isEmpty {
                    return "https://vimeo.com/\(id)/\(hash)"
                }
            }
            return "https://vimeo.com/\(id)"
        }
        if id == "videoseries" {
            return nil
        }
        return "https://www.youtube.com/watch?v=\(id)"
    }

    /// The public address that says whether the video is there.
    static func publicAddress(video: String, host: String) -> URL? {
        var allowed: CharacterSet = CharacterSet.alphanumerics
        allowed.insert(charactersIn: "-._~")
        guard let escaped = video.addingPercentEncoding(withAllowedCharacters: allowed) else {
            return nil
        }
        if host == "vimeo" {
            return URL(string: "https://vimeo.com/api/oembed.json?url=" + escaped)
        }
        return URL(string: "https://www.youtube.com/oembed?format=json&url=" + escaped)
    }

    // MARK: - Functions: the record

    /// `websiteCheck.record.identity`.
    static func identity(kind: String, page: String, item: WebsiteCheckItem) -> String {
        switch item.kind {
        case "sketchLine":
            return "\(kind)|\(page)|\(item.number)|\(item.line ?? 0)"
        case "code":
            return "\(kind)|\(page)|\(item.language ?? "")"
        case "mathematics":
            return "\(kind)|\(page)"
        default:
            return "\(kind)|\(page)|\(item.number)"
        }
    }

    /// The rows of a finished check: every broken item, and the last check's
    /// rows for what could not be judged this time.
    static func rows(
        pages: [WebsiteCheckPageResult], courseShown: String, section: Int, checkedAt: String, before: [[String: Any]]
    ) -> [[String: Any]] {
        var firstSeen: [String: String] = [:]
        for row in before {
            if let id = row["id"] as? String, let seen = row["firstSeen"] as? String {
                firstSeen[id] = seen
            }
        }
        var rows: [[String: Any]] = []
        for page in pages {
            for var row in before where row["page"] as? String == page.place {
                if isStillNotKnown(row: row, on: page) {
                    row["carried"] = true
                    rows.append(row)
                }
            }
            for item in page.items where outcome(ofTries: [item.state]) == .broken {
                guard let words = WebsiteCheckWording.row(
                    for: item, page: page.place, courseShown: courseShown, section: section
                ) else {
                    continue
                }
                let id: String = identity(kind: words.kind, page: page.place, item: item)
                var row: [String: Any] = [
                    "id": id, "kind": words.kind, "page": page.place, "reason": item.reason, "item": words.item,
                    "sentence": words.sentence, "detail": words.detail,
                    "name": words.name, "place": words.place, "whatWentWrong": words.whatWentWrong,
                    "whatToDo": words.whatToDo, "fixable": false,
                    "prompt": promptLine(words.handedOn), "from": "check",
                    "firstSeen": firstSeen[id] ?? checkedAt, "lastSeen": checkedAt, "carried": false,
                ]
                if let likelyCause = words.likelyCause {
                    row["likelyCause"] = likelyCause
                }
                rows.append(row)
            }
        }
        return rows
    }

    /// Whether what `row` tells of could not be judged this time.
    private static func isStillNotKnown(row: [String: Any], on page: WebsiteCheckPageResult) -> Bool {
        if page.items.isEmpty {
            return page.couldNotBeChecked
        }
        let id: String = (row["id"] as? String) ?? ""
        for item in page.items where outcome(ofTries: [item.state]) == .unknown {
            guard let template = WebsiteCheckWording.rows[item.kind] else {
                continue
            }
            if id == identity(kind: template.kind, page: page.place, item: item) {
                return true
            }
            // A sketch that has not opened has not tried its lines.
            if item.kind == "sketch", let line = WebsiteCheckWording.rows["sketchLine"],
               id.hasPrefix("\(line.kind)|\(page.place)|\(item.number)|") {
                return true
            }
        }
        return false
    }

    /// `sectionProblems.prompt`: one bounded line for an outside assistant.
    static func promptLine(_ text: String) -> String {
        let line: String = onOneLine(text)
        if line.count <= promptMaxCharacters {
            return line
        }
        return String(line.prefix(promptMaxCharacters - 1)).trimmingCharacters(in: .whitespaces) + "…"
    }

    /// The same line before it is cut to its length.
    static func onOneLine(_ text: String) -> String {
        let replaced: String = text
            .replacingOccurrences(of: "%", with: " percent sign ")
            .replacingOccurrences(of: "\"", with: "'")
        let words: [Substring] = replaced.split(whereSeparator: { character in
            return character.isWhitespace
        })
        return words.joined(separator: " ")
    }

    /// `websiteCheck.record.joinedWithTheBuild`: the one list the Problems
    /// tab, the sidebar and the band read.
    static func joined(
        build: SectionProblemsRecord?, check: WebsiteCheckRecord?, buildWasAnswered: Bool
    ) -> SectionProblemsRecord? {
        guard let check, !check.rows.isEmpty else {
            return build
        }
        var ids: [String] = []
        for row in check.rows {
            ids.append(row.id)
        }
        let digest: String = sha256(ids.sorted().joined(separator: "\n"))
        return SectionProblemsRecord(
            course: build?.course ?? check.course,
            section: build?.section ?? check.section,
            buildId: build?.buildId ?? "",
            builtAt: build?.builtAt,
            occasion: build?.occasion ?? "deploy",
            rows: (build?.rows ?? []) + check.rows,
            pagesShown: build?.pagesShown ?? [],
            newIDs: buildWasAnswered ? [] : (build?.newIDs ?? []),
            goneIDs: build?.goneIDs ?? [],
            siteSaidComplete: build?.siteSaidComplete ?? false,
            alertKey: (build?.alertKey ?? "") + "+check-" + String(digest.prefix(8))
        )
    }

    /// The build's own key inside a joined one, or nil when it is not joined.
    static func buildKey(ofJoined alertKey: String) -> String? {
        guard let mark = alertKey.range(of: "+check-", options: .backwards), mark.lowerBound > alertKey.startIndex else {
            return nil
        }
        return String(alertKey[alertKey.startIndex..<mark.lowerBound])
    }

    private static func sha256(_ text: String) -> String {
        var hex: String = ""
        for byte in SHA256.hash(data: Data(text.utf8)) {
            hex += String(format: "%02x", byte)
        }
        return hex
    }

    /// The trail's line for a check (`activityTrail` → "website checked").
    static func trailLine(ending: WebsiteCheckEnding, why: WebsiteCheckReason) -> String {
        switch ending {
        case .cancelled:
            return "stopped checking the website \(why.trailWords)"
        case .notReached:
            return "could not reach the website \(why.trailWords)"
        case .finished(let count):
            return "checked the website \(why.trailWords): \(count.checked) pages checked, \(count.notChecked) not, "
                + "\(count.problems) problems (\(SectionProblemsRules.kindsNamed(in: count.problemIDs)))"
        }
    }
}

/// One thing on a page, as `judgements.js` answers for it.
nonisolated struct WebsiteCheckItem: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    let kind: String
    let number: Int
    /// ok, broken, wait, ask (a video: its host is asked) or notSaid (the
    /// host's answer does not settle it, or this Mac cannot draw a 3D model).
    var state: String
    var reason: String = ""
    var language: String? = nil
    var line: Int? = nil
    var text: String? = nil
    var host: String? = nil
    var address: String? = nil

    // MARK: - Computed properties

    /// The same thing on another try of the page.
    var identity: String {
        return "\(kind)|\(number)|\(line ?? 0)|\(language ?? "")"
    }

    // MARK: - Functions

    func changed(to state: String) -> WebsiteCheckItem {
        var copy: WebsiteCheckItem = self
        copy.state = state
        return copy
    }
}

/// `window.plantoirWebsiteCheck.judge()`'s answer.
nonisolated struct WebsiteCheckAnswer: Codable, Equatable, Sendable {

    // MARK: - Stored properties

    let ready: Bool
    /// What the build could not make ready and has listed itself.
    let leftOut: Int
    let items: [WebsiteCheckItem]
}

/// What was learned of one page.
nonisolated struct WebsiteCheckPageResult: Equatable, Sendable {

    // MARK: - Stored properties

    let place: String
    /// Whether anything answered at all: false is no connection.
    var wasReached: Bool
    /// Empty when the page did not arrive, or was not the page it should be,
    /// or when all it holds was left out.
    var items: [WebsiteCheckItem]
    /// What is on the page and is the build's to tell, not the website's.
    var leftOut: Int = 0

    // MARK: - Computed properties

    /// No row is broken, and something is not known (`websiteCheck.outcomes`).
    var couldNotBeChecked: Bool {
        if items.isEmpty {
            return leftOut == 0
        }
        var hasAnUnknown: Bool = false
        for item in items {
            switch WebsiteCheckRules.outcome(ofTries: [item.state]) {
            case .broken:
                return false
            case .unknown:
                hasAnUnknown = true
            case .ok:
                break
            }
        }
        return hasAnUnknown
    }
}

/// Why a check began.
nonisolated enum WebsiteCheckReason: Equatable, Sendable {
    case deploy
    case owed
    case command

    // MARK: - Computed properties

    var trailWords: String {
        switch self {
        case .deploy:
            return "after a deploy"
        case .owed:
            return "for a deploy not checked yet"
        case .command:
            return "from the menu"
        }
    }
}

/// How a check ended.
nonisolated enum WebsiteCheckEnding: Equatable, Sendable {

    /// What a finished check counts.
    struct Count: Equatable, Sendable {

        // MARK: - Stored properties

        var checked: Int = 0
        var notChecked: Int = 0
        var problemIDs: [String] = []

        // MARK: - Computed properties

        var problems: Int {
            return problemIDs.count
        }
    }

    case finished(Count)
    case cancelled
    case notReached
}
