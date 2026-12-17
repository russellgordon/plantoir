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

    // MARK: - Initializer

    init(base: UndoExternalPlaces = UndoAppPreferences(), website: UndoWebsiteHost) {
        self.base = base
        self.website = website
    }

    // MARK: - Functions

    func read(_ target: String) -> UndoExternalReading {
        if UndoDeployStep.isWebsiteTarget(target) {
            // A website is read only with the site its op names
            // (`readWebsite`).
            return .cannotTell
        }
        return base.read(target)
    }

    func readWebsite(_ target: String, expecting value: UndoJSON?) -> UndoExternalReading {
        return UndoWebsitePlace.read(target, expecting: value, host: website)
    }

    func write(_ target: String, _ value: UndoJSON?) -> Bool {
        if UndoDeployStep.isWebsiteTarget(target) {
            return UndoWebsitePlace.write(target, value, host: website)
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
/// app asks `/usr/bin/security` for them, as the launcher does). A token is
/// never logged or written anywhere. Calls block the list's thread (never
/// the main actor) until the host answers or the request's own time limit
/// passes.
nonisolated struct UndoWebsiteHostOverHTTPS: UndoWebsiteHost, Sendable {

    // MARK: - Stored properties

    /// The Keychain services `deploy.sh` keeps the tokens under.
    static let netlifyTokenService: String = "containerized-quartz-netlify"

    static let cloudflareTokenService: String = "containerized-quartz-cloudflare"

    static let cloudflareAccountService: String = "containerized-quartz-cloudflare-account"

    /// How long one request may take before the host counts as not
    /// answering (URLRequest's own limit, not a wait for anything else).
    static let requestSeconds: Double = 30

    /// The teacher's Cloudflare Account ID from Settings, read when the
    /// move starts; the Keychain's is used when it is empty.
    let cloudflareAccountID: String

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        guard let token = token(for: destination) else {
            return .notAnswered
        }
        if destination == "netlify" {
            let address: String = "https://api.netlify.com/api/v1/sites/" + escaped(site)
            guard let answer = send("GET", address, token: token) else {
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
            guard let published = object["published_deploy"] as? [String: Any],
                  let id = published["id"] as? String, !id.isEmpty else {
                return .nothing
            }
            return .version(id)
        }
        guard let account = account() else {
            return .notAnswered
        }
        let address: String = "https://api.cloudflare.com/client/v4/accounts/" + escaped(account)
            + "/pages/projects/" + escaped(site)
        guard let answer = send("GET", address, token: token) else {
            return .notAnswered
        }
        if answer.status == 404 {
            return .nothing
        }
        if answer.status < 200 || answer.status > 299 {
            return .notAnswered
        }
        guard let object = try? JSONSerialization.jsonObject(with: answer.data) as? [String: Any],
              let result = object["result"] as? [String: Any] else {
            return .notAnswered
        }
        guard let canonical = result["canonical_deployment"] as? [String: Any],
              let id = canonical["id"] as? String, !id.isEmpty else {
            return .nothing
        }
        return .version(id)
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

    /// One part of an address, escaped.
    func escaped(_ part: String) -> String {
        var allowed: CharacterSet = CharacterSet.urlPathAllowed
        allowed.remove(charactersIn: "/")
        return part.addingPercentEncoding(withAllowedCharacters: allowed) ?? part
    }

    func token(for destination: String) -> String? {
        if destination == "netlify" {
            return UndoWebsiteHostOverHTTPS.keychainSecret(UndoWebsiteHostOverHTTPS.netlifyTokenService)
        }
        return UndoWebsiteHostOverHTTPS.keychainSecret(UndoWebsiteHostOverHTTPS.cloudflareTokenService)
    }

    func account() -> String? {
        let given: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if !given.isEmpty {
            return given
        }
        return UndoWebsiteHostOverHTTPS.keychainSecret(UndoWebsiteHostOverHTTPS.cloudflareAccountService)
    }

    /// The Keychain item's secret, as `deploy.sh` reads it, or nil.
    static func keychainSecret(_ service: String) -> String? {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/security")
        process.arguments = ["find-generic-password", "-s", service, "-a", NSUserName(), "-w"]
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

    /// One request, its status and body, or nil when the host was not
    /// reached.
    func send(_ method: String, _ address: String, token: String) -> (status: Int, data: Data)? {
        guard let url = URL(string: address) else {
            return nil
        }
        var request: URLRequest = URLRequest(url: url)
        request.httpMethod = method
        request.timeoutInterval = UndoWebsiteHostOverHTTPS.requestSeconds
        request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        if method == "POST" {
            request.httpBody = Data("{}".utf8)
        }
        let answer: UndoWebsiteAnswerBox = UndoWebsiteAnswerBox()
        let task: URLSessionDataTask = URLSession.shared.dataTask(with: request) { (data: Data?, response: URLResponse?, _: Error?) in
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

/// #1071 D4a review, MEDIUM 1: an Undo or Redo Deploy cut off by a crash or
/// Force Quit is finished or set back by recovery through the web host.
/// Tests-first stub.
nonisolated enum UndoWebsiteRecovery {

    // MARK: - Functions

    static func useHost(_ makeHost: (@Sendable () -> UndoWebsiteHost)?) {
    }

    @discardableResult
    @concurrent
    static func settle(
        _ journal: UndoJournal,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL?
    ) async -> Int {
        return 0
    }

    static func holdsACutOffWebsiteStep(_ journal: UndoJournal) -> Bool {
        return false
    }
}

nonisolated extension UndoWebsiteHostOverHTTPS {

    // MARK: - Stored properties

    /// Tests-first stub.
    static let session: URLSession = URLSession.shared

    // MARK: - Functions

    func request(_ method: String, _ address: String, token: String) -> URLRequest? {
        return nil
    }
}
