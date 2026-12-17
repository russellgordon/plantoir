import Foundation

/// #1071 D4a: what a web host says is live on a section's website now.
nonisolated enum UndoWebsiteLive: Equatable, Sendable {
    /// The id of the version the host serves now.
    case version(String)
    /// The site or project shows nothing, or is not there any more (renamed
    /// or deleted on the host's own page): judged changed since.
    case nothing
    /// The host could not be reached, or would not say (no connection, a
    /// token it refused, a fault of its own).
    case notAnswered
}

/// #1071 D4a: the one seam between Undo and a web host (`undo.deployStep`):
/// the live version read, and an earlier or later version made live by the
/// host's own roll-back (Netlify: restore that deploy; Cloudflare Pages:
/// roll back to that deployment). Nothing is uploaded. Every call is made
/// off the main actor, inside the move of the list that holds the step; a
/// test passes a fake, never a real host.
nonisolated protocol UndoWebsiteHost: Sendable {

    /// The version live now on `site` (a Netlify site id, or a Cloudflare
    /// Pages project name) at `destination` (`netlify`, `cloudflare_pages`).
    func live(destination: String, site: String) -> UndoWebsiteLive

    /// Makes `version` live on `site` by the host's own roll-back. False
    /// when the host did not answer or turned it down.
    func makeLive(destination: String, site: String, version: String) -> Bool

    /// The version live now, read before the list's lock is taken, awaited
    /// without holding a thread (D4a's review, MEDIUM 2 and LOW 1).
    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive
}

nonisolated extension UndoWebsiteHost {

    // MARK: - Functions

    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive {
        return live(destination: destination, site: site)
    }
}

/// What each site was read to show before the list's lock was taken, and
/// what a roll-back made live since, by "<destination>/<site>" (D4a's
/// review, MEDIUM 2): the move's plan and swap read it here, so no reading
/// of a host is made while the list is locked.
nonisolated final class UndoWebsiteReadings: @unchecked Sendable {

    // MARK: - Stored properties

    private let guardLock: NSLock = NSLock()

    private var shows: [String: UndoWebsiteLive] = [:]

    // MARK: - Functions

    func reading(_ destination: String, _ site: String) -> UndoWebsiteLive? {
        guardLock.lock()
        defer {
            guardLock.unlock()
        }
        return shows[destination + "/" + site]
    }

    func note(_ destination: String, _ site: String, _ live: UndoWebsiteLive?) {
        guardLock.lock()
        shows[destination + "/" + site] = live
        guardLock.unlock()
    }
}

/// A host whose readings come from what was read ahead, when there is such
/// a reading; a roll-back goes to the host and its result is noted.
nonisolated struct UndoWebsiteReadAheadHost: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    let base: UndoWebsiteHost

    let readings: UndoWebsiteReadings

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        if let read = readings.reading(destination, site) {
            return read
        }
        // Not read ahead (recovery of a step cut off by a crash): read now.
        return base.live(destination: destination, site: site)
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        let made: Bool = base.makeLive(destination: destination, site: site, version: version)
        if made {
            readings.note(destination, site, UndoWebsiteLive.version(version))
        } else {
            // Whatever it shows now is not known: read it again if asked.
            readings.note(destination, site, nil)
        }
        return made
    }
}

/// #1071 D4a: a `website:` target read and set through an `UndoWebsiteHost`,
/// as `UndoExternalPlaces` reads and sets every other `external` target.
nonisolated enum UndoWebsitePlace {

    // MARK: - Functions

    /// The member a version names its site by: `site` for Netlify,
    /// `project` for Cloudflare Pages.
    static func siteKey(_ destination: String) -> String {
        if destination == "netlify" {
            return "site"
        }
        return "project"
    }

    /// A version's `site` (or `project`) and `version`, or nil when the
    /// value is not a version (null for a first deploy, "unknown").
    static func parts(of value: UndoJSON?, destination: String) -> (site: String, version: String)? {
        guard let value, UndoDeployStep.isAVersion(value, siteKey: siteKey(destination)) else {
            return nil
        }
        guard case .object(let members) = value,
              case .string(let site)? = members[siteKey(destination)],
              case .string(let version)? = members["version"] else {
            return nil
        }
        return (site, version)
    }

    /// The version live now, shaped as the op's values are, on the site the
    /// op's own `value` names (its version after, or before). `.notSet` when
    /// the site shows nothing or is gone, `.cannotTell` when the host did
    /// not answer or the value names no site.
    static func read(_ target: String, expecting value: UndoJSON?, host: UndoWebsiteHost) -> UndoExternalReading {
        guard let destination = UndoDeployStep.destination(ofTarget: target),
              UndoDeployStep.webHosts.contains(destination),
              let named = parts(of: value, destination: destination) else {
            return .cannotTell
        }
        switch host.live(destination: destination, site: named.site) {
        case .version(let version):
            return .value(.object([siteKey(destination): .string(named.site), "version": .string(version)]))
        case .nothing:
            return .notSet
        case .notAnswered:
            return .cannotTell
        }
    }

    /// Makes the version `value` names live, by the host's roll-back. False
    /// for anything that is not a version (a first deploy's null is D4b's).
    static func write(_ target: String, _ value: UndoJSON?, host: UndoWebsiteHost) -> Bool {
        guard let destination = UndoDeployStep.destination(ofTarget: target),
              UndoDeployStep.webHosts.contains(destination),
              let named = parts(of: value, destination: destination) else {
            return false
        }
        return host.makeLive(destination: destination, site: named.site, version: named.version)
    }
}

/// #1071 D4a: the places an Undo or Redo of the menu reads and sets: every
/// `external` family as `base` holds it, and `website:` targets through the
/// web host.
nonisolated struct UndoMovePlaces: UndoExternalPlaces, Sendable {

    // MARK: - Stored properties

    let base: UndoExternalPlaces

    let website: UndoWebsiteHost

    /// What `readAhead` read, before the list's lock was taken.
    let readings: UndoWebsiteReadings = UndoWebsiteReadings()

    // MARK: - Computed properties

    /// The host as the plan and the swap read it: what was read ahead,
    /// the host itself for anything else.
    var hostInsideTheLock: UndoWebsiteHost {
        return UndoWebsiteReadAheadHost(base: website, readings: readings)
    }

    // MARK: - Initializer

    init(base: UndoExternalPlaces = UndoAppPreferences(), website: UndoWebsiteHost) {
        self.base = base
        self.website = website
    }

    // MARK: - Functions

    /// Reads, before the list's lock is taken (under the step's lease), the
    /// version live on each website `step` names (D4a's review, MEDIUM 2).
    /// Inside the lock only the roll-back itself is sent to the host. Off
    /// the main actor, whoever awaits it.
    @concurrent
    func readAhead(_ step: UndoStep) async {
        for op in step.ops {
            guard op.knownKind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target),
                  let destination = UndoDeployStep.destination(ofTarget: target),
                  UndoDeployStep.webHosts.contains(destination) else {
                continue
            }
            var named: (site: String, version: String)? = UndoWebsitePlace.parts(of: op.valueAfter, destination: destination)
            if named == nil {
                named = UndoWebsitePlace.parts(of: op.valueBefore, destination: destination)
            }
            guard let named else {
                continue
            }
            if readings.reading(destination, named.site) != nil {
                continue
            }
            let live: UndoWebsiteLive = await website.liveAhead(destination: destination, site: named.site)
            readings.note(destination, named.site, live)
        }
    }

    func read(_ target: String) -> UndoExternalReading {
        if UndoDeployStep.isWebsiteTarget(target) {
            // A website is read only with the site its op names
            // (`readWebsite`).
            return .cannotTell
        }
        return base.read(target)
    }

    func readWebsite(_ target: String, expecting value: UndoJSON?) -> UndoExternalReading {
        return UndoWebsitePlace.read(target, expecting: value, host: hostInsideTheLock)
    }

    func write(_ target: String, _ value: UndoJSON?) -> Bool {
        if UndoDeployStep.isWebsiteTarget(target) {
            return UndoWebsitePlace.write(target, value, host: hostInsideTheLock)
        }
        return base.write(target, value)
    }

    func writeSaying(_ target: String, _ value: UndoJSON?) -> UndoExternalWrite {
        if UndoDeployStep.isWebsiteTarget(target) {
            return write(target, value) ? .written : .notWritten
        }
        return base.writeSaying(target, value)
    }

    func canSet(_ target: String, _ value: UndoJSON?) -> Bool {
        if UndoDeployStep.isWebsiteTarget(target) {
            return true
        }
        return base.canSet(target, value)
    }

    func noteItStartsAtTheNextLogin(_ target: String) {
        base.noteItStartsAtTheNextLogin(target)
    }
}

/// #1071 D4a: the real web hosts, over HTTPS, with the tokens Settings ▸
/// Deploying keeps (the Keychain items `deploy.sh` reads and writes: the
/// app asks `/usr/bin/security` for them, as the launcher does, once per
/// move). A token is never logged or written anywhere. A reading made ahead
/// is awaited; a roll-back, made inside the list's lock, blocks the list's
/// thread (never the main actor) under a short cap on its whole time.
nonisolated struct UndoWebsiteHostOverHTTPS: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    /// The Keychain services `deploy.sh` keeps the tokens under.
    static let netlifyTokenService: String = "containerized-quartz-netlify"

    static let cloudflareTokenService: String = "containerized-quartz-cloudflare"

    static let cloudflareAccountService: String = "containerized-quartz-cloudflare-account"

    /// The cap on one request's whole time, after which the host counts as
    /// not answering (D4a's review, MEDIUM 2: the "did not answer" alert
    /// stays near the click, and the list is held no longer than this for a
    /// roll-back).
    static let requestSeconds: Double = 10

    /// A session of its own: nothing cached (LOW 2), the cap on the whole
    /// request as well as on each wait.
    static let session: URLSession = {
        let configuration: URLSessionConfiguration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.requestCachePolicy = URLRequest.CachePolicy.reloadIgnoringLocalAndRemoteCacheData
        configuration.timeoutIntervalForRequest = requestSeconds
        configuration.timeoutIntervalForResource = requestSeconds
        return URLSession(configuration: configuration)
    }()

    /// The teacher's Cloudflare Account ID from Settings, read when the
    /// move starts; the Keychain's is used when it is empty.
    let cloudflareAccountID: String

    /// The Keychain's answers, asked once per host (one host per move).
    let secrets: UndoWebsiteSecrets = UndoWebsiteSecrets()

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        guard let token = token(for: destination), let address = liveAddress(destination: destination, site: site) else {
            return .notAnswered
        }
        return reading(send("GET", address, token: token), destination: destination)
    }

    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive {
        guard let token = token(for: destination), let address = liveAddress(destination: destination, site: site),
              let request = request("GET", address, token: token) else {
            return .notAnswered
        }
        var answer: (status: Int, data: Data)? = nil
        do {
            let (data, response): (Data, URLResponse) = try await UndoWebsiteHostOverHTTPS.session.data(for: request)
            if let http = response as? HTTPURLResponse {
                answer = (http.statusCode, data)
            }
        } catch {
            answer = nil
        }
        return reading(answer, destination: destination)
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        guard let token = token(for: destination) else {
            return false
        }
        var address: String = ""
        if destination == "netlify" {
            address = "https://api.netlify.com/api/v1/sites/" + escaped(site) + "/deploys/" + escaped(version) + "/restore"
        } else {
            guard let account = account() else {
                return false
            }
            address = "https://api.cloudflare.com/client/v4/accounts/" + escaped(account) + "/pages/projects/"
                + escaped(site) + "/deployments/" + escaped(version) + "/rollback"
        }
        guard let answer = send("POST", address, token: token) else {
            return false
        }
        return answer.status >= 200 && answer.status <= 299
    }

    /// Where the live version of `site` is read, or nil with no account.
    func liveAddress(destination: String, site: String) -> String? {
        if destination == "netlify" {
            return "https://api.netlify.com/api/v1/sites/" + escaped(site)
        }
        guard let account = account() else {
            return nil
        }
        return "https://api.cloudflare.com/client/v4/accounts/" + escaped(account) + "/pages/projects/" + escaped(site)
    }

    /// The live version an answer to `liveAddress` names.
    func reading(_ answer: (status: Int, data: Data)?, destination: String) -> UndoWebsiteLive {
        guard let answer else {
            return .notAnswered
        }
        if answer.status == 404 {
            return .nothing
        }
        if answer.status < 200 || answer.status > 299 {
            return .notAnswered
        }
        guard let object = try? JSONSerialization.jsonObject(with: answer.data) as? [String: Any] else {
            return .notAnswered
        }
        if destination == "netlify" {
            guard let published = object["published_deploy"] as? [String: Any],
                  let id = published["id"] as? String, !id.isEmpty else {
                return .nothing
            }
            return .version(id)
        }
        guard let result = object["result"] as? [String: Any] else {
            return .notAnswered
        }
        guard let canonical = result["canonical_deployment"] as? [String: Any],
              let id = canonical["id"] as? String, !id.isEmpty else {
            return .nothing
        }
        return .version(id)
    }

    /// One part of an address, escaped.
    func escaped(_ part: String) -> String {
        var allowed: CharacterSet = CharacterSet.urlPathAllowed
        allowed.remove(charactersIn: "/")
        return part.addingPercentEncoding(withAllowedCharacters: allowed) ?? part
    }

    func token(for destination: String) -> String? {
        if destination == "netlify" {
            return secrets.secret(UndoWebsiteHostOverHTTPS.netlifyTokenService)
        }
        return secrets.secret(UndoWebsiteHostOverHTTPS.cloudflareTokenService)
    }

    func account() -> String? {
        let given: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if !given.isEmpty {
            return given
        }
        return secrets.secret(UndoWebsiteHostOverHTTPS.cloudflareAccountService)
    }

    /// The Keychain item's secret, as `deploy.sh` reads it (`-a "$USER"`),
    /// or nil. The account is named by `RealHome.accountName`, the product's
    /// one place that asks for it.
    static func keychainSecret(_ service: String) -> String? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/security")
        process.arguments = ["find-generic-password", "-s", service, "-a", RealHome.accountName, "-w"]
        let output: Pipe = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return nil
        }
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        if process.terminationStatus != 0 {
            return nil
        }
        let secret: String = (String(data: data, encoding: .utf8) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        return secret.isEmpty ? nil : secret
    }

    /// One request as it is sent: never answered from a cache, capped.
    func request(_ method: String, _ address: String, token: String) -> URLRequest? {
        guard let url = URL(string: address) else {
            return nil
        }
        var request: URLRequest = URLRequest(url: url)
        request.httpMethod = method
        request.timeoutInterval = UndoWebsiteHostOverHTTPS.requestSeconds
        request.cachePolicy = URLRequest.CachePolicy.reloadIgnoringLocalAndRemoteCacheData
        request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        if method == "POST" {
            request.httpBody = Data("{}".utf8)
        }
        return request
    }

    /// One request made inside the list's lock (a roll-back), its status
    /// and body, or nil when the host was not reached within the cap.
    func send(_ method: String, _ address: String, token: String) -> (status: Int, data: Data)? {
        guard let request = request(method, address, token: token) else {
            return nil
        }
        let answer: UndoWebsiteAnswerBox = UndoWebsiteAnswerBox()
        let task: URLSessionDataTask = UndoWebsiteHostOverHTTPS.session.dataTask(with: request) { (data: Data?, response: URLResponse?, _: Error?) in
            var status: Int? = nil
            if let http = response as? HTTPURLResponse {
                status = http.statusCode
            }
            answer.finish(status: status, data: data ?? Data())
        }
        task.resume()
        return answer.waitForTheAnswer()
    }
}

/// The Keychain's answers for one host, each asked of `/usr/bin/security`
/// at most once (D4a's review, MEDIUM 2: not once per call).
nonisolated final class UndoWebsiteSecrets: @unchecked Sendable {

    // MARK: - Stored properties

    private let guardLock: NSLock = NSLock()

    /// Each service asked, and its secret (nil: none).
    private var answers: [String: String?] = [:]

    // MARK: - Functions

    func secret(_ service: String) -> String? {
        guardLock.lock()
        if let known = answers[service] {
            guardLock.unlock()
            return known
        }
        guardLock.unlock()
        let found: String? = UndoWebsiteHostOverHTTPS.keychainSecret(service)
        guardLock.lock()
        answers[service] = .some(found)
        guardLock.unlock()
        return found
    }
}
/// One request's answer, handed from URLSession's own thread to the list's
/// thread, which waits on it (never the main actor).
nonisolated final class UndoWebsiteAnswerBox: @unchecked Sendable {

    // MARK: - Stored properties

    private let condition: NSCondition = NSCondition()

    private var finished: Bool = false

    private var status: Int? = nil

    private var data: Data = Data()

    // MARK: - Functions

    func finish(status: Int?, data: Data) {
        condition.lock()
        self.status = status
        self.data = data
        finished = true
        condition.signal()
        condition.unlock()
    }

    func waitForTheAnswer() -> (status: Int, data: Data)? {
        condition.lock()
        while !finished {
            condition.wait()
        }
        let status: Int? = self.status
        let data: Data = self.data
        condition.unlock()
        guard let status else {
            return nil
        }
        return (status, data)
    }
}

/// #1071 D4a's review, MEDIUM 1: an Undo or Redo Deploy cut off by a crash
/// or Force Quit after a website was set is finished or set back by the same
/// recovery as any step, through the web host. It runs in the background
/// after the launch's (or a folder opening's, or an action's) own recovery,
/// so nothing waits for a host: not the launch, not the first window, not a
/// reading. When the host cannot be reached, the step is left in flight and
/// tried again at the next launch, opening or change.
nonisolated enum UndoWebsiteRecovery {

    // MARK: - Stored properties

    /// Makes the host recovery reads: set by the app at launch, never under
    /// the test host (no test reaches a real host); a test sets a fake.
    nonisolated(unsafe) private static var makeHost: (@Sendable () -> UndoWebsiteHost)?

    /// The lists a background settling is running on, by folder path.
    nonisolated(unsafe) private static var settling: Set<String> = []

    private static let guardLock: NSLock = NSLock()

    // MARK: - Functions

    static func useHost(_ make: (@Sendable () -> UndoWebsiteHost)?) {
        guardLock.lock()
        makeHost = make
        guardLock.unlock()
    }

    static func host() -> UndoWebsiteHost? {
        guardLock.lock()
        let make: (@Sendable () -> UndoWebsiteHost)? = makeHost
        guardLock.unlock()
        guard let make else {
            return nil
        }
        return make()
    }

    /// Whether `journal` holds a step in flight, whose process is gone,
    /// that sets a website.
    static func holdsACutOffWebsiteStep(_ journal: UndoJournal) -> Bool {
        guard let fold = try? journal.read() else {
            return false
        }
        for record in fold.stepsOnTheList where record.isReadable && record.phase.isInFlight {
            guard let process = record.process, !journal.processIsAlive(process) else {
                continue
            }
            for op in record.step.ops {
                if op.knownKind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target) {
                    return true
                }
            }
        }
        return false
    }

    /// Settles each such step through the host, holding its lease as any
    /// recovery does. Returns how many steps it settled.
    @discardableResult
    @concurrent
    static func settle(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> Int {
        guard let host = host(), holdsACutOffWebsiteStep(journal) else {
            return 0
        }
        return await UndoRecoveryLeases.recoverHolding(
            journal, resolveRoot: resolveRoot, places: UndoMovePlaces(website: host)
        )
    }

    /// `settle` in the background, awaited by nothing; one at a time per
    /// list.
    static func startSettling(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) {
        let key: String = journal.folderURL.path
        guardLock.lock()
        let hasAHost: Bool = makeHost != nil
        let alreadyRunning: Bool = settling.contains(key)
        if hasAHost && !alreadyRunning {
            settling.insert(key)
        }
        guardLock.unlock()
        if !hasAHost || alreadyRunning {
            return
        }
        Task.detached {
            await UndoWebsiteRecovery.settle(journal, resolveRoot: resolveRoot)
            UndoWebsiteRecovery.finishedSettling(key)
        }
    }

    static func finishedSettling(_ key: String) {
        guardLock.lock()
        settling.remove(key)
        guardLock.unlock()
    }
}
