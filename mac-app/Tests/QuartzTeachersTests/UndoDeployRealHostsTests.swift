import XCTest
@testable import QuartzTeachers

/// #1071, the real test of Undo Deploy (Round 33 number 4): Undo Deploy and
/// Redo Deploy on the two test sites whose names end in -testing, and the
/// undo of a first deploy and Delete Website on a throwaway site this test
/// makes itself, one on each host. It drives the product's own seam
/// (`UndoWebsiteHostOverHTTPS`: the launcher's upload, the live reading, the
/// roll-back, the delete) and `UndoWebsitePlace`'s read and write.
///
/// OPT-IN ONLY: skipped unless PLANTOIR_REAL_HOSTS=1 (from xcodebuild:
/// TEST_RUNNER_PLANTOIR_REAL_HOSTS=1). Never part of the suite or the gate.
/// It publishes to real websites and makes and deletes real sites.
///
/// Every call that publishes, rolls back or deletes goes through
/// `refuseUnlessAllowed`, which accepts only the two -testing sites named
/// below and a site this same run created. No token is ever printed.
final class UndoDeployRealHostsTests: XCTestCase {

    // MARK: - Stored properties

    /// The working folder this run publishes from, named by whoever opts in
    /// (PLANTOIR_REAL_HOSTS_FOLDER), so no account's home is written here.
    static let workingFolder: URL = URL(
        fileURLWithPath: ProcessInfo.processInfo.environment["PLANTOIR_REAL_HOSTS_FOLDER"] ?? "/var/empty/no-real-hosts-folder")

    static let testCourse: String = "PLTUNDO"

    static let throwawayCourse: String = "PLTFIRST"

    /// The Netlify test site ics3u-s1-2026-testing, by its id.
    static let netlifyTestingSite: String = "d7b63307-a730-414a-ac49-f149c4e52cce"

    static let netlifyTestingName: String = "ics3u-s1-2026-testing"

    static let cloudflareTestingProject: String = "ics3u-s1-2026-testing"

    /// Sites this run created, by the id (Netlify) or name (Cloudflare) the
    /// host gave back at creation. Only these may be deleted.
    var madeThisRun: [String] = []

    let host: UndoWebsiteHostOverHTTPS = UndoWebsiteHostOverHTTPS(cloudflareAccountID: "")

    let secrets: UndoWebsiteSecrets = UndoWebsiteSecrets()

    // MARK: - Functions

    override func setUpWithError() throws {
        try XCTSkipUnless(ProcessInfo.processInfo.environment["PLANTOIR_REAL_HOSTS"] == "1",
                          "Real hosts: opt-in only (PLANTOIR_REAL_HOSTS=1).")
        // The container sees only this folder's real builds folder, so the
        // page is made there, as the app makes it (the suite's own builds
        // root is a temporary folder the container cannot see).
        try XCTSkipUnless(ProcessInfo.processInfo.environment["PLANTOIR_REAL_HOSTS_FOLDER"] != nil,
                          "Real hosts: name the working folder (PLANTOIR_REAL_HOSTS_FOLDER).")
        BuildOutputLocation.buildsRootOverride = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/Plantoir/builds", isDirectory: true)
    }

    override func tearDown() {
        BuildOutputLocation.buildsRootOverride = nil
        super.tearDown()
    }

    func say(_ line: String) {
        print("REAL: " + line)
    }

    func refuseUnlessAllowed(_ site: String, deleting: Bool) -> Bool {
        var allowed: Bool = false
        if !deleting && (site == UndoDeployRealHostsTests.netlifyTestingSite || site == UndoDeployRealHostsTests.cloudflareTestingProject) {
            allowed = true
        }
        for made in madeThisRun {
            if made == site {
                allowed = true
            }
        }
        if !allowed {
            XCTFail("REFUSED: \(site) is not on this test's allow list")
        }
        return allowed
    }

    func target(_ course: String, _ destination: String) -> String {
        return "website:" + course + "/section1/" + destination
    }

    /// Uploads made-up content through the product's launcher (deploy.sh
    /// --one-page). Netlify's upload is a draft, so it is made live by the
    /// same restore Undo uses. Returns the new version's id.
    func upload(_ marker: String?, course: String, destination: String, site: String) async -> String? {
        guard refuseUnlessAllowed(site, deleting: false) else {
            return nil
        }
        guard let page = UndoOnePage(target: target(course, destination), workingFolder: UndoDeployRealHostsTests.workingFolder),
              page.make() else {
            XCTFail("one page folder not made")
            return nil
        }
        defer {
            UndoOnePage.remove(page.folder)
        }
        if let marker {
            let html: String = "<!DOCTYPE html><html><head><title>Plantoir undo test " + marker
                + "</title></head><body><p>Made-up test content " + marker + "</p></body></html>\n"
            try? Data(html.utf8).write(to: page.folder.appendingPathComponent("index.html"))
            try? Data(html.utf8).write(to: page.folder.appendingPathComponent("404.html"))
            let only: URL = page.folder.appendingPathComponent("only-" + marker.lowercased(), isDirectory: true)
            try? FileManager.default.createDirectory(at: only, withIntermediateDirectories: true)
            try? Data(html.utf8).write(to: only.appendingPathComponent("index.html"))
        }
        let started: Date = Date()
        // The product's own launcher run and reading of its answer
        // (`standIn` is these two, waited on).
        let output: UndoStandInOutput = UndoStandInOutput()
        host.startTheLauncher(destination: destination, page: page, whenDone: { (result: (text: String, status: Int32)?) in
            output.finish(result)
        })
        let result: (text: String, status: Int32)? = output.waitForTheEnd()
        guard let version = host.answer(result, destination: destination, site: site) else {
            say("\(destination) upload \(marker ?? "one page"): the launcher gave no version (status \(result?.status ?? -1))")
            // Only the launcher's refusal lines: never a token or a path's contents.
            for line in (result?.text ?? "").components(separatedBy: "\n") {
                if line.hasPrefix("❌") || line.hasPrefix("PLANTOIR_DEPLOY_REPLACED") || line.hasPrefix(" Details:")
                    || line.contains("ERROR") || line.contains("rror") {
                    say("  launcher: " + withNoSecret(String(line.prefix(400))))
                }
            }
            XCTFail("upload failed")
            return nil
        }
        say("\(destination) upload \(marker ?? "one page"): version \(version) in \(seconds(since: started)) s")
        if destination == "netlify" {
            var made: Bool = host.makeLive(destination: destination, site: site, version: version)
            say("netlify restore of the uploaded draft at once: \(made)")
            let waited: Date = Date()
            while !made && Date().timeIntervalSince(waited) < 120 {
                say("  netlify says: \(netlifyDiagnosis(site: site, deploy: version))")
                // A deliberately paced retry while Netlify takes the draft in.
                try? await Task.sleep(for: .seconds(2))
                made = host.makeLive(destination: destination, site: site, version: version)
            }
            say("netlify restore of the uploaded draft: \(made) after \(seconds(since: waited)) s more")
            if !made {
                return nil
            }
        }
        return version
    }

    /// The deploy's state and the restore's refusal (status, code, message
    /// only), read from Netlify when the product's restore said no.
    func netlifyDiagnosis(site: String, deploy: String) -> String {
        guard let token = secrets.secret(UndoWebsiteHostOverHTTPS.netlifyTokenService) else {
            return "no token"
        }
        var lines: [String] = []
        let calls: [(String, String)] = [("GET", "https://api.netlify.com/api/v1/deploys/" + deploy),
                                         ("POST", "https://api.netlify.com/api/v1/sites/" + site + "/deploys/" + deploy + "/restore")]
        for (method, address) in calls {
            guard let request = host.request(method, address, token: token),
                  let answer = host.send(method == "POST" ? "POST" : "GET", request.url?.absoluteString ?? "", token: token) else {
                lines.append(method + " no answer")
                continue
            }
            let object: [String: Any] = (try? JSONSerialization.jsonObject(with: answer.data) as? [String: Any]) ?? [:]
            var fields: [String] = []
            for key in ["state", "context", "code", "message", "error_message"] {
                if let value = object[key], !(value is NSNull) {
                    fields.append(key + "=" + String(describing: value))
                }
            }
            lines.append(method + " \(answer.status) " + fields.joined(separator: " "))
        }
        return lines.joined(separator: "; ")
    }

    /// A line with any of this Mac's deploy secrets taken out.
    func withNoSecret(_ line: String) -> String {
        var cleaned: String = line
        let services: [String] = [UndoWebsiteHostOverHTTPS.netlifyTokenService, UndoWebsiteHostOverHTTPS.cloudflareTokenService]
        for service in services {
            if let secret = secrets.secret(service), !secret.isEmpty {
                cleaned = cleaned.replacingOccurrences(of: secret, with: "<secret>")
            }
        }
        return cleaned
    }

    func seconds(since start: Date) -> Int {
        return Int(Date().timeIntervalSince(start).rounded())
    }

    /// A wait's seconds as said, or "never".
    func secondsOrNever(_ seconds: Int?) -> String {
        if let seconds {
            return String(seconds)
        }
        return "never"
    }

    /// Reads the live address until it holds `text`; the seconds it took.
    func waitUntil(_ address: String, shows text: String, limit: Double = 180) async -> Int? {
        let started: Date = Date()
        let configuration: URLSessionConfiguration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.requestCachePolicy = .reloadIgnoringLocalAndRemoteCacheData
        let session: URLSession = URLSession(configuration: configuration)
        var lastStatus: Int = 0
        while Date().timeIntervalSince(started) < limit {
            if let url = URL(string: address + "?plantoir-test=" + UUID().uuidString) {
                if let (data, response) = try? await session.data(from: url) {
                    lastStatus = (response as? HTTPURLResponse)?.statusCode ?? 0
                    let body: String = String(decoding: data, as: UTF8.self)
                    if body.contains(text) {
                        return seconds(since: started)
                    }
                }
            }
            try? await Task.sleep(for: .seconds(2))
        }
        say("\(address) never showed \"\(text)\" in \(Int(limit)) s (last status \(lastStatus))")
        return nil
    }

    func status(of address: String) async -> (Int, String) {
        let session: URLSession = URLSession(configuration: URLSessionConfiguration.ephemeral)
        guard let url = URL(string: address), let (data, response) = try? await session.data(from: url) else {
            return (0, "")
        }
        return ((response as? HTTPURLResponse)?.statusCode ?? 0, String(decoding: data, as: UTF8.self))
    }

    func liveVersion(_ destination: String, _ site: String) -> String {
        switch host.live(destination: destination, site: site) {
        case .version(let id):
            return id
        case .nothing:
            return "nothing"
        case .notAnswered:
            return "not answered"
        }
    }

    /// One Undo or Redo as the step does it: read first, refuse when the
    /// website is not what the step left, then make the other version live.
    func undoOrRedo(_ name: String, target: String, site: String, destination: String,
                    expectLive: String, makeLive: String) -> Bool {
        let expected: UndoJSON = UndoWebsitePlace.version(expectLive, site: site, destination: destination)
        let reading: UndoExternalReading = UndoWebsitePlace.read(target, expecting: expected, host: host)
        guard case .value(let found) = reading, found == expected else {
            say("\(name): refused, the live reading was \(reading), not \(expectLive)")
            return false
        }
        guard refuseUnlessAllowed(site, deleting: false) else {
            return false
        }
        let wrote: Bool = UndoWebsitePlace.write(target, UndoWebsitePlace.version(makeLive, site: site, destination: destination), host: host)
        say("\(name): roll-back call answered \(wrote); live now \(liveVersion(destination, site))")
        return wrote
    }

    func deployAddress(_ destination: String, version: String, name: String) -> String {
        if destination == "netlify" {
            return "https://" + version + "--" + name + ".netlify.app/"
        }
        return "https://" + String(version.prefix(8)) + "." + name + ".pages.dev/"
    }

    func liveAddress(_ destination: String, name: String) -> String {
        if destination == "netlify" {
            return "https://" + name + ".netlify.app/"
        }
        return "https://" + name + ".pages.dev/"
    }

    // MARK: - The test sites: Undo, Redo, changed since (steps 1 and 2)

    func runTestingSite(destination: String, site: String, name: String) async {
        let course: String = UndoDeployRealHostsTests.testCourse
        let place: String = target(course, destination)
        let address: String = liveAddress(destination, name: name)
        let before: String = liveVersion(destination, site)
        say("\(destination) live before the test: \(before)")
        let run: String = String(UUID().uuidString.prefix(6))
        let markerA: String = "A" + run
        let markerB: String = "B" + run
        let markerC: String = "C" + run
        defer {
            if before != "nothing" && before != "not answered" && refuseUnlessAllowed(site, deleting: false) {
                let back: Bool = host.makeLive(destination: destination, site: site, version: before)
                say("\(destination) put back to the version live before the test: \(back); live now \(liveVersion(destination, site))")
            }
        }
        guard let versionA = await upload(markerA, course: course, destination: destination, site: site) else { return }
        say("A shows after \(secondsOrNever(await waitUntil(address, shows: markerA))) s")
        guard let versionB = await upload(markerB, course: course, destination: destination, site: site) else { return }
        say("B shows after \(secondsOrNever(await waitUntil(address, shows: markerB))) s")
        say("live reads B's version: \(liveVersion(destination, site) == versionB)")

        XCTAssertTrue(undoOrRedo("Undo", target: place, site: site, destination: destination, expectLive: versionB, makeLive: versionA))
        say("Undo: A shows after \(secondsOrNever(await waitUntil(address, shows: markerA))) s")
        let onlyB: (Int, String) = await status(of: address + "only-" + markerB.lowercased() + "/")
        say("Undo: B's own page now answers \(onlyB.0), showing B: \(onlyB.1.contains(markerB))")

        XCTAssertTrue(undoOrRedo("Redo", target: place, site: site, destination: destination, expectLive: versionA, makeLive: versionB))
        say("Redo: B shows after \(secondsOrNever(await waitUntil(address, shows: markerB))) s")

        // Step 2: Undo again, then the website changed by a deploy outside the step.
        XCTAssertTrue(undoOrRedo("Undo again", target: place, site: site, destination: destination, expectLive: versionB, makeLive: versionA))
        guard await upload(markerC, course: course, destination: destination, site: site) != nil else { return }
        let refused: Bool = !undoOrRedo("Redo after an outside deploy", target: place, site: site, destination: destination,
                                        expectLive: versionA, makeLive: versionB)
        say("Redo after an outside deploy was refused: \(refused)")
        XCTAssertTrue(refused)
    }

    // MARK: - A throwaway site: first deploy, its Undo and Redo, Delete Website (steps 3 and 4)

    func makeThrowaway(destination: String) async -> (site: String, name: String)? {
        let name: String = "plantoir-undo-real-test-throwaway-" + String(UUID().uuidString.prefix(6)).lowercased()
        var address: String = "https://api.netlify.com/api/v1/sites"
        var body: [String: Any] = ["name": name]
        var tokenService: String = UndoWebsiteHostOverHTTPS.netlifyTokenService
        var account: String = ""
        if destination != "netlify" {
            guard let found = secrets.secret(UndoWebsiteHostOverHTTPS.cloudflareAccountService) else { return nil }
            account = found
            address = "https://api.cloudflare.com/client/v4/accounts/" + account + "/pages/projects"
            body = ["name": name, "production_branch": "main"]
            tokenService = UndoWebsiteHostOverHTTPS.cloudflareTokenService
        }
        guard let token = secrets.secret(tokenService), let url = URL(string: address) else {
            say("\(destination): no token, host stopped")
            return nil
        }
        var request: URLRequest = URLRequest(url: url)
        request.httpMethod = "POST"
        request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try? JSONSerialization.data(withJSONObject: body)
        guard let (data, response) = try? await URLSession(configuration: .ephemeral).data(for: request) else { return nil }
        let code: Int = (response as? HTTPURLResponse)?.statusCode ?? 0
        let object: [String: Any] = (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        var site: String = ""
        if destination == "netlify" {
            site = object["id"] as? String ?? ""
        } else if let result = object["result"] as? [String: Any], result["name"] as? String == name {
            site = name
        }
        say("\(destination) throwaway \(name) created: HTTP \(code)")
        if site.isEmpty {
            return nil
        }
        madeThisRun.append(site)
        let records: URL = UndoDeployRealHostsTests.workingFolder.appendingPathComponent("courses/" + UndoDeployRealHostsTests.throwawayCourse)
        try? FileManager.default.createDirectory(at: records.appendingPathComponent("section1"), withIntermediateDirectories: true)
        let config: [String: Any] = ["course_code": UndoDeployRealHostsTests.throwawayCourse, "course_name": "Plantoir Undo Test",
                                     "num_sections": 1, "section_numbers": [1]]
        try? JSONSerialization.data(withJSONObject: config).write(to: records.appendingPathComponent("course_config.json"))
        if destination == "netlify" {
            let folder: URL = records.appendingPathComponent(".netlify_sites")
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let record: [String: Any] = ["id": site, "site_id": site, "name": name]
            try? JSONSerialization.data(withJSONObject: record).write(to: folder.appendingPathComponent("section1.json"))
        } else {
            let folder: URL = records.appendingPathComponent(".cloudflare_sites")
            try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let record: [String: Any] = ["name": name, "subdomain": name + ".pages.dev", "account_id": account]
            try? JSONSerialization.data(withJSONObject: record).write(to: folder.appendingPathComponent("section1.json"))
        }
        return (site, name)
    }

    func runThrowaway(destination: String) async {
        guard let made = await makeThrowaway(destination: destination) else {
            XCTFail("\(destination): throwaway site not made")
            return
        }
        await firstDeployUndoRedo(destination: destination, site: made.site, name: made.name)
        let started: Date = Date()
        let why: String? = await host.whyTheSiteWasNotDeleted(destination: destination, site: refuseUnlessAllowed(made.site, deleting: true) ? made.site : "")
        say("Delete Website \(made.name): \(why ?? "deleted") in \(seconds(since: started)) s; live reads \(liveVersion(destination, made.site))")
        XCTAssertNil(why, "NOT DELETED: \(made.name)")
        try? await Task.sleep(for: .seconds(20))
        let gone: (Int, String) = await status(of: liveAddress(destination, name: made.name))
        say("\(made.name)'s address 20 s after the delete answers \(gone.0)")
    }

    func firstDeployUndoRedo(destination: String, site: String, name: String) async {
        let course: String = UndoDeployRealHostsTests.throwawayCourse
        let place: String = target(course, destination)
        let address: String = liveAddress(destination, name: name)
        say("\(destination) throwaway live before its first deploy: \(liveVersion(destination, site))")
        let markerF: String = "F" + String(UUID().uuidString.prefix(6))
        guard let versionF = await upload(markerF, course: course, destination: destination, site: site) else { return }
        say("first deploy shows after \(secondsOrNever(await waitUntil(address, shows: markerF))) s")

        // Undo of a first deploy: the one page stands in (D4c, Round 12 R2).
        guard let onePage = await upload(nil, course: course, destination: destination, site: site) else { return }
        say("Undo first deploy: one page \(onePage); live \(liveVersion(destination, site) == onePage ? "is" : "is NOT") the one page")
        say("Undo: the sentence shows after \(secondsOrNever(await waitUntil(address, shows: UndoOnePage.sentence))) s")
        let missing: (Int, String) = await status(of: address + "no-such-page/")
        say("Undo: a missing page answers \(missing.0), with the sentence: \(missing.1.contains(UndoOnePage.sentence))")
        let onlyF: (Int, String) = await status(of: address + "only-" + markerF.lowercased() + "/")
        say("Undo: the first deploy's own page answers \(onlyF.0), with the sentence: \(onlyF.1.contains(UndoOnePage.sentence)), still showing F: \(onlyF.1.contains(markerF))")
        let deployOwn: (Int, String) = await status(of: deployAddress(destination, version: versionF, name: name))
        say("Undo: the first deploy's own address answers \(deployOwn.0), still showing F: \(deployOwn.1.contains(markerF))")
        if destination == "cloudflare_pages" {
            say("Cloudflare onePageLive reads the one page: \(await host.onePageLive(destination: destination, site: site) == onePage)")
        }

        XCTAssertTrue(undoOrRedo("Redo first deploy", target: place, site: site, destination: destination, expectLive: onePage, makeLive: versionF))
        say("Redo: F shows after \(secondsOrNever(await waitUntil(address, shows: markerF))) s")
    }

    // MARK: - The tests, one per host

    func testNetlifyRealHost() async {
        await runTestingSite(destination: "netlify", site: UndoDeployRealHostsTests.netlifyTestingSite,
                             name: UndoDeployRealHostsTests.netlifyTestingName)
        await runThrowaway(destination: "netlify")
    }

    func testCloudflareRealHost() async {
        await runTestingSite(destination: "cloudflare_pages", site: UndoDeployRealHostsTests.cloudflareTestingProject,
                             name: UndoDeployRealHostsTests.cloudflareTestingProject)
        await runThrowaway(destination: "cloudflare_pages")
    }
}
