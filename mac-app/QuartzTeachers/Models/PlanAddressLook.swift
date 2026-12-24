import Foundation

/// Looking again at unit plans whose address may still be open (#1087,
/// Russell's ruling 187): what each answer means, when every address counts
/// as closed, and what the year's marker becomes then
/// (contracts/shared-rules.json → unitPlanning.share.lookAgain, whose cases
/// `PlanAddressLookTests` runs). `PlanShareWatcher` decides when.
///
/// A look asks and does nothing else: no upload, no delete, and nothing in
/// the marker but the notice, once every address is seen closed. "Could not
/// check" is never "closed".
nonisolated enum PlanAddressLook {

    // MARK: - Types

    /// What an address answered a visitor with no password.
    struct Answer: Equatable, Sendable {

        // MARK: - Stored properties

        /// Nil when nothing answered.
        var status: Int?

        /// Whether the answer came from the plans' own worker.
        var carriesTheShareHeader: Bool = false

        /// Whether the name does not exist, as opposed to a lookup that failed.
        var nameNotFound: Bool = false

        /// Whether the server itself refused the secure handshake, as it does
        /// for a name it holds no certificate for.
        var handshakeRefused: Bool = false
    }

    /// What an answer says about an address (watchedAddresses).
    enum Meaning: String {
        case open
        case closed
        case unknown
    }

    /// What Cloudflare's own service answers about a project right now.
    enum ProjectAnswer: Sendable {

        /// Its record.
        case there

        /// That there is no such project (a 404).
        case gone

        /// Nothing definite: no answer, no saved token, or another error.
        case unknown
    }

    /// One school year's plans with a notice, read from its marker.
    struct Plans: Equatable, Sendable {

        // MARK: - Stored properties

        var markerURL: URL
        var year: Int

        /// The marker byte for byte, so nothing is written over a newer one.
        var contents: Data

        /// The project's name at Cloudflare.
        var name: String
        var mainAddress: String

        /// The copies' own addresses not yet seen closed.
        var copies: [String]

        /// A Stop Sharing, as opposed to a password.
        var isStopping: Bool

        /// When the project was made, as the Stop Sharing wrote it in the
        /// marker (`createdOn`). Nil when it is not there or cannot be read.
        var projectMade: Date?
    }

    // MARK: - Stored properties

    /// unitPlanning.share.lookAgain.everyMinutes (ruling 197): a genuine interval between
    /// two rounds, not a wait for something to happen.
    static let everyMinutes: Int = 3

    /// lookAgain.turnSeconds.
    static let turnSeconds: Double = 2

    /// watchedAddresses.inARow.
    static let agreeingAnswers: Int = 3

    /// watchedAddresses.mainAddress.watchedAtLeast.
    static let mainWatchedSeconds: Double = 60

    /// watchedAddresses.aNewProject.settledAt: a new project's copies refuse
    /// the secure handshake BEFORE they open, until it is about this old.
    static let newProjectSettledSeconds: Double = 150

    // MARK: - Functions

    /// watchedAddresses.cases. `project` is what Cloudflare's own service
    /// answered in this turn, and `projectHasSettled` whether the project is
    /// known to be old enough. They matter only to a name that does not
    /// exist (`project`) and to a refused handshake (both).
    static func meaning(
        of answer: Answer, isMain: Bool, isStopping: Bool, project: ProjectAnswer, projectHasSettled: Bool
    ) -> Meaning {
        if answer.status == 200 {
            return .open
        }
        if answer.status == 401 {
            return isStopping ? .open : .closed
        }
        if answer.carriesTheShareHeader {
            return isStopping ? .open : .unknown
        }
        if answer.status == 404 {
            // Cloudflare answers so for a copy it has deleted; a main address
            // has not been seen to.
            return isMain ? .unknown : .closed
        }
        if answer.status == 522 || answer.status == 530 {
            return .closed
        }
        if answer.nameNotFound && project != .unknown {
            return .closed
        }
        if answer.handshakeRefused && project == .gone && projectHasSettled && isStopping && !isMain {
            // A deleted project's copies have no certificate any more. A
            // project still there, or too young to have had one, does not
            // say so (aNewProject).
            return .closed
        }
        return .unknown
    }

    /// The moment in a marker's `createdOn`, nil when it cannot be read.
    static func moment(_ text: String?) -> Date? {
        guard let text else {
            return nil
        }
        return try? Date(text, strategy: Date.ISO8601FormatStyle())
    }

    /// Whether a project is known to be old enough for a refused handshake
    /// to mean it is gone. An age that is not known is never old enough.
    static func hasSettled(projectMade: Date?, at now: Date) -> Bool {
        guard let projectMade else {
            return false
        }
        return now.timeIntervalSince(projectMade) >= newProjectSettledSeconds
    }

    /// The plans to look at in one marker: nil when its bar shows no notice,
    /// or when it is not a whole one.
    static func plans(in contents: Data, at markerURL: URL, year: Int) -> Plans? {
        guard let marker = PlanSharing.marker(from: contents, year: year), PlanSharing.mayStillBeOpen(marker) else {
            return nil
        }
        guard let object = try? JSONSerialization.jsonObject(with: contents) as? [String: Any],
              let name = object["name"] as? String, !name.isEmpty else {
            return nil
        }
        var copies: [String] = []
        let listed: [String] = (object["notSeenClosed"] as? [String] ?? []) + marker.stillOpen
        for address in listed {
            if address != marker.address && !copies.contains(address) {
                copies.append(address)
            }
        }
        return Plans(
            markerURL: markerURL, year: year, contents: contents, name: name,
            mainAddress: marker.address, copies: copies, isStopping: marker.state == "stopping",
            projectMade: moment(object["createdOn"] as? String)
        )
    }

    /// Every school year of a course whose plans have a notice.
    static func plans(courseDirectory: URL) -> [Plans] {
        var found: [Plans] = []
        for marker in PlanSharing.markers(courseDirectory: courseDirectory) {
            let markerURL: URL = PlanSharing.markerURL(courseDirectory: courseDirectory, year: marker.year)
            guard let contents = try? Data(contentsOf: markerURL) else {
                continue
            }
            if let plans = plans(in: contents, at: markerURL, year: marker.year) {
                found.append(plans)
            }
        }
        return found
    }

    /// Whether every address is seen closed together: at every turn, three
    /// turns in a row, over the main address's minute. The first answer that
    /// is not closed ends the look, and so does `mayGoOn` (a share of the
    /// course has started) or a cancelled task (the folder has closed).
    static func everyAddressIsClosed(
        _ plans: Plans, asking: any PlanAddressAsking, mayGoOn: @MainActor () -> Bool
    ) async -> Bool {
        let start: Double = asking.seconds()
        var closedTurns: Int = 0
        while true {
            if Task.isCancelled {
                return false
            }
            if await !mayGoOn() {
                return false
            }
            let turnStarted: Double = asking.seconds()
            if await !everyAddressIsClosedNow(plans, asking: asking) {
                return false
            }
            closedTurns += 1
            if closedTurns >= agreeingAnswers && turnStarted - start >= mainWatchedSeconds {
                return true
            }
            await asking.pause(seconds: turnSeconds)
        }
    }

    /// One turn: each address asked once, stopping at the first not closed.
    /// Cloudflare's own service is asked at most once in it, and only when a
    /// name does not exist or a handshake is refused.
    static func everyAddressIsClosedNow(_ plans: Plans, asking: any PlanAddressAsking) async -> Bool {
        var project: ProjectAnswer?
        for address in [plans.mainAddress] + plans.copies {
            let answer: Answer = await asking.visit(address)
            if (answer.nameNotFound || answer.handshakeRefused) && project == nil {
                project = await asking.whatCloudflareSays(aboutProject: plans.name)
            }
            let meaning: Meaning = meaning(
                of: answer, isMain: address == plans.mainAddress,
                isStopping: plans.isStopping, project: project ?? .unknown,
                projectHasSettled: hasSettled(projectMade: plans.projectMade, at: asking.date())
            )
            if meaning != .closed {
                return false
            }
        }
        return true
    }

    /// Takes the notice out of the marker, once every address was seen
    /// closed: a stopped year's marker is removed, as a Stop Sharing that
    /// succeeded removes it. False, with nothing written, when the marker is
    /// no longer the one the look began with.
    static func clearTheNotice(_ plans: Plans) -> Bool {
        guard let now = try? Data(contentsOf: plans.markerURL), now == plans.contents else {
            return false
        }
        if plans.isStopping {
            do {
                try FileManager.default.removeItem(at: plans.markerURL)
                return true
            } catch {
                return false
            }
        }
        guard var object = try? JSONSerialization.jsonObject(with: now) as? [String: Any] else {
            return false
        }
        if object["provedProtected"] as? Bool == true {
            object["state"] = "shared"
            object["protected"] = true
        }
        object["stillOpen"] = nil
        object["notSeenClosed"] = nil
        object["provedProtected"] = nil
        return PlanSharing.writeMarker(object, to: plans.markerURL)
    }

    /// What a cleared notice leaves on the trail, in the words the share and
    /// the Stop Sharing have (lookAgain.trail), or nil.
    static func trailLine(for plans: Plans, courseCode: String) -> (event: ActivityTrail.Event, line: String)? {
        let course: String = courseCode.replacingOccurrences(of: " ", with: "+")
        let year: String = String(plans.year)
        if plans.isStopping {
            guard let line = PlanShareReport.stoppedSentence([course, year, "none", "alreadyGone"]) else {
                return nil
            }
            return (event: .unitPlanSharingStopped, line: line)
        }
        guard let object = try? JSONSerialization.jsonObject(with: plans.contents) as? [String: Any],
              object["provedProtected"] as? Bool == true else {
            return nil
        }
        let failClosed: Bool = object["failClosed"] as? Bool ?? false
        let words: [String] = [
            course, year, "none", "protected:yes",
            "failClosed:" + (failClosed ? "yes" : "no"),
            "answerKeys:" + (object["answerKeys"] as? String ?? "in"),
            "units:" + String(object["units"] as? Int ?? 0),
            "oldCopies:" + String(object["oldCopies"] as? Int ?? 0),
            "documents:" + String(object["documentsShared"] as? Int ?? 0),
            "heldBack:" + String(object["documentsHeldBack"] as? Int ?? 0),
        ]
        guard let line = PlanShareReport.sharedSentence(words) else {
            return nil
        }
        return (event: .unitPlansShared, line: line)
    }
}

/// What a look asks, so the tests can answer in the web's place.
nonisolated protocol PlanAddressAsking: Sendable {

    /// What a visitor with no password meets at an address.
    func visit(_ address: String) async -> PlanAddressLook.Answer

    /// What Cloudflare's own service answers about a project right now.
    /// Unknown with no saved token.
    func whatCloudflareSays(aboutProject name: String) async -> PlanAddressLook.ProjectAnswer

    /// The date and time now.
    func date() -> Date

    /// Seconds on a clock that only goes forward.
    func seconds() -> Double

    /// The time between two turns of one look.
    func pause(seconds: Double) async
}

/// A look over the web. Every request is a GET with no body.
nonisolated struct PlanAddressAskingOverHTTPS: PlanAddressAsking {

    // MARK: - Stored properties

    /// The Account ID typed in Settings, empty for none.
    let cloudflareAccountID: String

    private let session: URLSession

    // MARK: - Initializer

    init(cloudflareAccountID: String) {
        self.cloudflareAccountID = cloudflareAccountID
        let configuration: URLSessionConfiguration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.httpCookieStorage = nil
        // A visitor with no password: nothing saved may answer a 401.
        configuration.urlCredentialStorage = nil
        configuration.waitsForConnectivity = false
        session = URLSession(configuration: configuration, delegate: PlanAddressNoRedirects(), delegateQueue: nil)
    }

    // MARK: - Functions

    static func request(for address: String, token: String?) -> URLRequest? {
        guard let url = URL(string: address), url.scheme == "https" else {
            return nil
        }
        var request: URLRequest = URLRequest(url: url)
        request.httpMethod = "GET"
        request.timeoutInterval = 15
        request.cachePolicy = URLRequest.CachePolicy.reloadIgnoringLocalAndRemoteCacheData
        request.setValue("Plantoir", forHTTPHeaderField: "User-Agent")
        request.setValue("no-cache", forHTTPHeaderField: "Cache-Control")
        if let token {
            request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
        }
        return request
    }

    /// Whether an error says the name does not exist (the resolver's
    /// EAI_NONAME), not that it could not be looked up.
    static func saysNoSuchName(_ error: any Error) -> Bool {
        let failure: NSError = error as NSError
        guard failure.domain == NSURLErrorDomain, failure.code == NSURLErrorCannotFindHost else {
            return false
        }
        let domain: Int? = failure.userInfo["_kCFStreamErrorDomainKey"] as? Int
        let code: Int? = failure.userInfo["_kCFStreamErrorCodeKey"] as? Int
        return domain == PlanAddressAskingOverHTTPS.nameLookupDomain && code == Int(EAI_NONAME)
    }

    /// Whether a failure is the server's own refusal of the handshake
    /// (errSSLPeerHandshakeFail). A certificate that is not accepted and a
    /// connection cut off have other codes.
    static func saysHandshakeRefused(_ error: any Error) -> Bool {
        let failure: NSError = error as NSError
        guard failure.domain == NSURLErrorDomain, failure.code == NSURLErrorSecureConnectionFailed else {
            return false
        }
        return failure.userInfo["_kCFStreamErrorCodeKey"] as? Int == Int(errSSLPeerHandshakeFail)
    }

    /// kCFStreamErrorDomainNetDB: the code beside it is getaddrinfo's own.
    static let nameLookupDomain: Int = 12

    func visit(_ address: String) async -> PlanAddressLook.Answer {
        guard let request = PlanAddressAskingOverHTTPS.request(for: address, token: nil) else {
            return PlanAddressLook.Answer(status: nil)
        }
        do {
            // The answer's first lines are all a look needs, so a page cut
            // off part way is still an address that answered.
            let (bytes, response): (URLSession.AsyncBytes, URLResponse) = try await session.bytes(for: request)
            bytes.task.cancel()
            guard let answer = response as? HTTPURLResponse else {
                return PlanAddressLook.Answer(status: nil)
            }
            return PlanAddressLook.Answer(
                status: answer.statusCode,
                carriesTheShareHeader: answer.value(forHTTPHeaderField: "X-Plantoir-Share") != nil
            )
        } catch {
            return PlanAddressLook.Answer(
                status: nil,
                nameNotFound: PlanAddressAskingOverHTTPS.saysNoSuchName(error),
                handshakeRefused: PlanAddressAskingOverHTTPS.saysHandshakeRefused(error)
            )
        }
    }

    func whatCloudflareSays(aboutProject name: String) async -> PlanAddressLook.ProjectAnswer {
        guard let token = UndoWebsiteHostOverHTTPS.keychainSecret(UndoWebsiteHostOverHTTPS.cloudflareTokenService),
              let account = await account(token: token),
              let escapedAccount = account.addingPercentEncoding(withAllowedCharacters: .alphanumerics),
              let escapedName = name.addingPercentEncoding(withAllowedCharacters: .urlPathAllowed) else {
            return .unknown
        }
        let address: String = PlanAddressAskingOverHTTPS.service + escapedAccount + "/pages/projects/" + escapedName
        guard let status = await ask(address, token: token)?.status else {
            return .unknown
        }
        return PlanAddressAskingOverHTTPS.projectAnswer(status: status)
    }

    /// What the service's answer about one project says.
    static func projectAnswer(status: Int) -> PlanAddressLook.ProjectAnswer {
        if status >= 200 && status <= 299 {
            return .there
        }
        if status == 404 {
            return .gone
        }
        return .unknown
    }

    /// Where Cloudflare's service lists the accounts a token reaches.
    static let service: String = "https://api.cloudflare.com/client/v4/accounts/"

    /// The account the plans were shared to: the one in Settings, the one
    /// `deploy.sh` remembered, or the first the token reaches, in the order
    /// a share uses (`deploy.py`, `discover_cloudflare_account`).
    private func account(token: String) async -> String? {
        let typed: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if !typed.isEmpty {
            return typed
        }
        let list: String = String(PlanAddressAskingOverHTTPS.service.dropLast())
        if let answer = await ask(list, token: token), answer.status == 200,
           let object = try? JSONSerialization.jsonObject(with: answer.data) as? [String: Any],
           let accounts = object["result"] as? [[String: Any]],
           let first = accounts.first?["id"] as? String, !first.isEmpty {
            return first
        }
        return UndoWebsiteHostOverHTTPS.keychainSecret(UndoWebsiteHostOverHTTPS.cloudflareAccountService)
    }

    private func ask(_ address: String, token: String) async -> (status: Int, data: Data)? {
        guard let request = PlanAddressAskingOverHTTPS.request(for: address, token: token) else {
            return nil
        }
        do {
            let (data, response): (Data, URLResponse) = try await session.data(for: request)
            guard let answer = response as? HTTPURLResponse else {
                return nil
            }
            return (status: answer.statusCode, data: data)
        } catch {
            return nil
        }
    }

    func date() -> Date {
        return Date()
    }

    func seconds() -> Double {
        return ProcessInfo.processInfo.systemUptime
    }

    func pause(seconds: Double) async {
        try? await Task.sleep(for: .seconds(seconds))
    }
}

/// An address that sends a visitor elsewhere has not answered for itself.
/// The form with a completion handler: Swift 6.4.2 crashes compiling the
/// `async` one.
nonisolated final class PlanAddressNoRedirects: NSObject, URLSessionTaskDelegate {

    // MARK: - Functions

    func urlSession(
        _ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
        newRequest request: URLRequest, completionHandler: @escaping @Sendable (URLRequest?) -> Void
    ) {
        completionHandler(nil)
    }
}
