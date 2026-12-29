import Foundation
import Synchronization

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

    /// The version live now on `site` (a Netlify site id, a Cloudflare Pages
    /// project name, or a GitHub repository, `<owner>/<name>`) at
    /// `destination` (`UndoDeployStep.webHosts`).
    func live(destination: String, site: String) -> UndoWebsiteLive

    /// Makes `version` live on `site` by the host's own roll-back. False
    /// when the host did not answer or turned it down.
    func makeLive(destination: String, site: String, version: String) -> Bool

    /// #669: sends the version kept on this computer to GitHub Pages again,
    /// which keeps no earlier version of its own, by `deploy.sh
    /// --put-back-version`.
    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer

    /// The version live now, read before the list's lock is taken, awaited
    /// without holding a thread (D4a's review, MEDIUM 2 and LOW 1).
    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive

    /// #1071 D4d: uploads the one page `page` holds to `site`, keeping its
    /// address, by `deploy.sh --one-page`, and answers the version it made,
    /// or nil when it could not. Netlify's upload is a draft that
    /// `makeLive` makes live; Cloudflare Pages' is live at once.
    func standIn(destination: String, site: String, page: UndoOnePage) -> String?

    /// #1071 D4e: `standIn`, awaited without holding a thread (D4d's
    /// review, LOW 4): Netlify's draft, uploaded before the list's lock.
    func standInAhead(destination: String, site: String, page: UndoOnePage) async -> String?

    /// #1071 D4e: the version live on `site` when it carries the one page's
    /// message (`UndoOnePage.cloudflareMessage`), or nil. Cloudflare Pages
    /// only: how a recovery knows a one page whose upload no line names.
    func onePageLive(destination: String, site: String) async -> String?

    /// #899 u7-28: deletes `site` from its host, the new website a Roll Over
    /// taken back by Undo was deployed to, when the teacher chose Delete
    /// Website. False when the host did not answer or turned it down.
    func deleteSite(destination: String, site: String) async -> Bool

    /// Why the website was not deleted, for the support log, or nil when it
    /// was (#899 u7-11b-3): the kind of error, never a token or an address.
    func whyTheSiteWasNotDeleted(destination: String, site: String) async -> String?

    /// The same for a GitHub repository (`<owner>/<name>`), deleted only
    /// while it still has the number GitHub gave the one Plantoir made (#669).
    func whyTheRepositoryWasNotDeleted(_ repository: String, number: Int) async -> String?
}

/// #669: one version to send to GitHub Pages again, and what is needed to.
nonisolated struct UndoPutBackRequest: Equatable, Sendable {

    // MARK: - Stored properties

    let workingFolder: URL

    let courseCode: String

    let section: Int

    /// The repository, `<owner>/<name>`.
    let repository: String

    let version: String

    /// The version the website shows now, which this one takes the place of.
    let replacing: String

    /// Where the deploy kept what it replaced.
    let keptIn: URL
}

/// How sending a kept version again ended (`deploy.sh`'s exit status:
/// `shared-rules.json` -> `githubPages.undoDeploy.exitCodes`).
nonisolated enum UndoPutBackAnswer: Equatable, Sendable {
    case putBack
    /// The website shows another version than the one to replace.
    case changedSince
    case notPutBack
}

nonisolated extension UndoWebsiteHost {

    // MARK: - Functions

    func standIn(destination: String, site: String, page: UndoOnePage) -> String? {
        return nil
    }

    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer {
        return .notPutBack
    }

    func whyTheRepositoryWasNotDeleted(_ repository: String, number: Int) async -> String? {
        return "the host did not delete it"
    }

    func liveAhead(destination: String, site: String) async -> UndoWebsiteLive {
        return live(destination: destination, site: site)
    }

    func standInAhead(destination: String, site: String, page: UndoOnePage) async -> String? {
        return standIn(destination: destination, site: site, page: page)
    }

    func onePageLive(destination: String, site: String) async -> String? {
        return nil
    }

    func deleteSite(destination: String, site: String) async -> Bool {
        return false
    }

    /// A host that only answers yes or no: "the host did not delete it".
    func whyTheSiteWasNotDeleted(destination: String, site: String) async -> String? {
        if await deleteSite(destination: destination, site: site) {
            return nil
        }
        return "the host did not delete it"
    }
}

/// What each site was read to show before the list's lock was taken, and
/// what a roll-back made live since, by "<destination>/<site>" (D4a's
/// review, MEDIUM 2): the move's plan and swap read it here, so no reading
/// of a host is made while the list is locked.
nonisolated final class UndoWebsiteReadings: Sendable {

    // MARK: - Stored properties

    private let shows: Mutex<[String: UndoWebsiteLive]> = Mutex([:])

    // MARK: - Functions

    func reading(_ destination: String, _ site: String) -> UndoWebsiteLive? {
        return shows.withLock { (shown: inout [String: UndoWebsiteLive]) -> UndoWebsiteLive? in
            return shown[destination + "/" + site]
        }
    }

    func note(_ destination: String, _ site: String, _ live: UndoWebsiteLive?) {
        shows.withLock { (shown: inout [String: UndoWebsiteLive]) -> Void in
            shown[destination + "/" + site] = live
        }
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

    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer {
        let answer: UndoPutBackAnswer = base.putBack(request)
        if answer == .putBack {
            readings.note("github_pages", request.repository, UndoWebsiteLive.version(request.version))
        } else {
            readings.note("github_pages", request.repository, nil)
        }
        return answer
    }

    func standIn(destination: String, site: String, page: UndoOnePage) -> String? {
        let made: String? = base.standIn(destination: destination, site: site, page: page)
        if let made, destination != "netlify" {
            readings.note(destination, site, UndoWebsiteLive.version(made))
        } else if made == nil {
            readings.note(destination, site, nil)
        }
        return made
    }

    func standInAhead(destination: String, site: String, page: UndoOnePage) async -> String? {
        let made: String? = await base.standInAhead(destination: destination, site: site, page: page)
        if let made, destination != "netlify" {
            readings.note(destination, site, UndoWebsiteLive.version(made))
        } else if made == nil {
            readings.note(destination, site, nil)
        }
        return made
    }

    func onePageLive(destination: String, site: String) async -> String? {
        return await base.onePageLive(destination: destination, site: site)
    }
}

/// #1071 D4d: the one page an Undo of a section's first deploy puts in
/// place of the class site (Round 9 Q1, Round 12 R2): every address, and
/// the browser tab, read the one sentence. Made by the app in the working
/// folder's builds folder (the container sees it there), handed to
/// `deploy.sh --one-page`, and removed once uploaded.
nonisolated struct UndoOnePage: Sendable {

    // MARK: - Stored properties

    /// The sentence every address shows, and the tab's title.
    static let sentence: String = "This class website is not available right now."

    /// #1071 D4e: the message the one page carries on Cloudflare Pages, and
    /// on GitHub Pages (#669)
    /// (`deploy.py`'s ONE_PAGE_COMMIT_MESSAGE, letter for letter).
    static let cloudflareMessage: String = "Plantoir one page"

    /// The files the page is: the address asked for, and every other.
    static let fileNames: [String] = ["index.html", "404.html"]

    let workingFolder: URL

    let courseCode: String

    let section: Int

    let folder: URL

    /// Where the class website it takes the place of is kept, for Redo; only
    /// GitHub Pages needs it (#669).
    var keptIn: URL? = nil

    // MARK: - Computed properties

    static var html: String {
        var lines: [String] = []
        lines.append("<!DOCTYPE html>")
        lines.append("<html lang=\"en\">")
        lines.append("<head>")
        lines.append("<meta charset=\"utf-8\">")
        lines.append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
        lines.append("<title>" + sentence + "</title>")
        lines.append("</head>")
        lines.append("<body>")
        lines.append("<p>" + sentence + "</p>")
        lines.append("</body>")
        lines.append("</html>")
        return lines.joined(separator: "\n") + "\n"
    }

    // MARK: - Initializer

    /// For the first deploy `target` (`website:<course>/section<N>/...`)
    /// names, in `workingFolder`'s builds folder; nil when the target
    /// names no course and section.
    init?(target: String, workingFolder: URL) {
        guard let section = UndoDeployStep.sectionNumber(ofTarget: target) else {
            return nil
        }
        let name: String = String(target.dropFirst(UndoDeployStep.family.count + 1))
        let parts: [Substring] = name.split(separator: "/", omittingEmptySubsequences: false)
        guard parts.count == 3, !parts[0].isEmpty else {
            return nil
        }
        self.workingFolder = workingFolder
        self.courseCode = String(parts[0])
        self.section = section
        let builds: URL = BuildOutputLocation.buildsFolder(forWorkingFolder: workingFolder)
        self.folder = builds.appendingPathComponent(".one-page-\(courseCode)-section\(section)-" + UUID().uuidString, isDirectory: true)
    }

    // MARK: - Functions

    /// Writes the page's files; false when they could not be written.
    func make() -> Bool {
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            let bytes: Data = Data(UndoOnePage.html.utf8)
            for fileName in UndoOnePage.fileNames {
                try bytes.write(to: folder.appendingPathComponent(fileName), options: .atomic)
            }
            return true
        } catch {
            UndoOnePage.remove(folder)
            return false
        }
    }

    static func remove(_ folder: URL) {
        try? FileManager.default.removeItem(at: folder)
    }
}

/// #1071 D4d: the one-page versions of a move: what stood in for each
/// first deploy before (from the step's lines), Netlify's drafts uploaded
/// before the list's lock was taken, and what this move made live.
nonisolated final class UndoStandIns: Sendable {

    // MARK: - Stored properties

    /// Everything the move keeps, under one lock: the move's own thread and
    /// a live upload's both write here.
    struct State: Sendable {

        // MARK: - Stored properties

        var known: [String: UndoJSON] = [:]

        var drafts: [String: UndoJSON] = [:]

        var made: [String: UndoJSON] = [:]

        var firstDeploys: [String: (folder: URL, site: String, version: String)] = [:]

        /// Writes the line at a live upload (Cloudflare Pages), set by the
        /// move before its swap.
        var atTheUpload: (@Sendable ([String: UndoJSON]) -> Void)? = nil
    }

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    func know(_ stoodIn: [String: UndoJSON]) {
        state.withLock { (standIns: inout State) -> Void in
            for (target, version) in stoodIn {
                standIns.known[target] = version
            }
        }
    }

    /// The version that stood in for `target`'s first deploy: made by this
    /// move, or known from the step's lines.
    func stoodIn(_ target: String) -> UndoJSON? {
        return state.withLock { (standIns: inout State) -> UndoJSON? in
            return standIns.made[target] ?? standIns.known[target]
        }
    }

    func noteDraft(_ target: String, _ version: UndoJSON) {
        state.withLock { (standIns: inout State) -> Void in
            standIns.drafts[target] = version
        }
    }

    func draft(_ target: String) -> UndoJSON? {
        return state.withLock { (standIns: inout State) -> UndoJSON? in
            return standIns.drafts[target]
        }
    }

    /// Every draft, for the `undoing` line (nil: none).
    func everyDraft() -> [String: UndoJSON]? {
        return state.withLock { (standIns: inout State) -> [String: UndoJSON]? in
            return standIns.drafts.isEmpty ? nil : standIns.drafts
        }
    }

    func noteMade(_ target: String, _ version: UndoJSON) {
        state.withLock { (standIns: inout State) -> Void in
            standIns.made[target] = version
        }
    }

    /// What this move made live, for the `undone` line (nil: none).
    func everyMade() -> [String: UndoJSON]? {
        return state.withLock { (standIns: inout State) -> [String: UndoJSON]? in
            return standIns.made.isEmpty ? nil : standIns.made
        }
    }

    /// A first deploy's working folder, and the site its op names.
    func noteFirstDeploy(_ target: String, folder: URL, site: String, version: String) {
        state.withLock { (standIns: inout State) -> Void in
            standIns.firstDeploys[target] = (folder, site, version)
        }
    }

    func firstDeploy(_ target: String) -> (folder: URL, site: String, version: String)? {
        return state.withLock { (standIns: inout State) -> (folder: URL, site: String, version: String)? in
            return standIns.firstDeploys[target]
        }
    }

    func writeAtTheUpload(_ write: (@Sendable ([String: UndoJSON]) -> Void)?) {
        state.withLock { (standIns: inout State) -> Void in
            standIns.atTheUpload = write
        }
    }

    func uploaded(_ target: String, _ version: UndoJSON) {
        noteMade(target, version)
        let write: (@Sendable ([String: UndoJSON]) -> Void)? = state.withLock { (standIns: inout State) -> (@Sendable ([String: UndoJSON]) -> Void)? in
            return standIns.atTheUpload
        }
        write?([target: version])
    }
}

/// #669: where each GitHub Pages leg of a move keeps what it replaces, by its
/// target.
nonisolated final class UndoKeptWebsites: Sendable {

    // MARK: - Stored properties

    private let places: Mutex<[String: (workingFolder: URL, keptIn: URL)]> = Mutex([:])

    // MARK: - Functions

    func note(_ target: String, workingFolder: URL, keptIn: URL) {
        places.withLock { (noted: inout [String: (workingFolder: URL, keptIn: URL)]) -> Void in
            noted[target] = (workingFolder, keptIn)
        }
    }

    func place(of target: String) -> (workingFolder: URL, keptIn: URL)? {
        return places.withLock { (noted: inout [String: (workingFolder: URL, keptIn: URL)]) -> (workingFolder: URL, keptIn: URL)? in
            return noted[target]
        }
    }
}

/// #1071 D4a: a `website:` target read and set through an `UndoWebsiteHost`,
/// as `UndoExternalPlaces` reads and sets every other `external` target.
nonisolated enum UndoWebsitePlace {

    // MARK: - Functions

    /// The member a version names its site by.
    static func siteKey(_ destination: String) -> String {
        return UndoDeployStep.siteKey(destination)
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

    /// A version as the op's values are shaped (#1071 D4d).
    static func version(_ version: String, site: String, destination: String) -> UndoJSON {
        return .object([siteKey(destination): .string(site), "version": .string(version)])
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

    /// The one-page versions of this move (#1071 D4d).
    let standIns: UndoStandIns = UndoStandIns()

    /// Where this move's GitHub Pages legs keep what they replace (#669).
    let keptWebsites: UndoKeptWebsites = UndoKeptWebsites()

    // MARK: - Computed properties

    /// The host as the plan and the swap read it: what was read ahead,
    /// the host itself for anything else.
    var hostInsideTheLock: UndoWebsiteHost {
        return UndoWebsiteReadAheadHost(base: website, readings: readings)
    }

    // MARK: - Initializer

    init(base: UndoExternalPlaces = UndoAppPlaces(), website: UndoWebsiteHost) {
        self.base = base
        self.website = website
    }

    // MARK: - Functions

    /// Reads, before the list's lock is taken (under the step's lease), the
    /// version live on each website `step` names (D4a's review, MEDIUM 2).
    /// Inside the lock only the roll-back itself is sent to the host. Off
    /// the main actor, whoever awaits it.
    ///
    /// Undoing (`standingIn`), a first deploy whose website still shows it
    /// has its one page uploaded to Netlify now as a draft (#1071 D4d), so
    /// inside the lock it is only made live.
    @concurrent
    func readAhead(_ step: UndoStep, standingIn: Bool = false) async {
        for op in step.ops {
            guard op.knownKind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target),
                  let destination = UndoDeployStep.destination(ofTarget: target),
                  UndoDeployStep.webHosts.contains(destination) else {
                continue
            }
            if let keptIn = op.keptIn, let stepFolder = step.workingFolder, let root = UndoReach.root(for: stepFolder) {
                keptWebsites.note(target, workingFolder: root, keptIn: root.appendingPathComponent(keptIn, isDirectory: true))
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
        for op in step.ops where op.knownKind == .external && op.valueBefore == .null {
            guard let target = op.target, UndoDeployStep.isWebsiteTarget(target),
                  let destination = UndoDeployStep.destination(ofTarget: target),
                  let named = UndoWebsitePlace.parts(of: op.valueAfter, destination: destination),
                  let stepFolder = step.workingFolder, let workingFolder = UndoReach.root(for: stepFolder) else {
                continue
            }
            standIns.noteFirstDeploy(target, folder: workingFolder, site: named.site, version: named.version)
            let showsThisDeploy: Bool = readings.reading(destination, named.site) == UndoWebsiteLive.version(named.version)
            if !standingIn || destination != "netlify" || !showsThisDeploy || standIns.draft(target) != nil {
                continue
            }
            guard let version = await uploadTheOnePageAhead(target, destination: destination, site: named.site) else {
                continue
            }
            standIns.noteDraft(target, UndoWebsitePlace.version(version, site: named.site, destination: destination))
        }
    }

    /// Makes the one page, uploads it through the host, removes it.
    func uploadTheOnePage(_ target: String, destination: String, site: String) -> String? {
        guard let firstDeploy = standIns.firstDeploy(target),
              var page = UndoOnePage(target: target, workingFolder: firstDeploy.folder) else {
            return nil
        }
        page.keptIn = keptWebsites.place(of: target)?.keptIn
        defer {
            UndoOnePage.remove(page.folder)
        }
        if !page.make() {
            return nil
        }
        return hostInsideTheLock.standIn(destination: destination, site: site, page: page)
    }

    /// `uploadTheOnePage`, awaited without holding a thread (Netlify's
    /// draft, before the list's lock).
    func uploadTheOnePageAhead(_ target: String, destination: String, site: String) async -> String? {
        guard let firstDeploy = standIns.firstDeploy(target),
              let page = UndoOnePage(target: target, workingFolder: firstDeploy.folder) else {
            return nil
        }
        defer {
            UndoOnePage.remove(page.folder)
        }
        if !page.make() {
            return nil
        }
        return await hostInsideTheLock.standInAhead(destination: destination, site: site, page: page)
    }

    /// #1071 D4e: Cloudflare Pages' upload is the swap, so when the
    /// launcher's run gave no version the website is read again, still
    /// under the section's lease: if it no longer shows the deploy, nothing
    /// but the one page can have replaced it (D4d's review, MEDIUM 1 (b)).
    func theOnePageLiveAfterAnUnansweredUpload(_ target: String, destination: String) -> String? {
        guard let firstDeploy = standIns.firstDeploy(target) else {
            return nil
        }
        let live: UndoWebsiteLive = website.live(destination: destination, site: firstDeploy.site)
        guard case .version(let id) = live, id != firstDeploy.version else {
            return nil
        }
        readings.note(destination, firstDeploy.site, live)
        return id
    }

    /// A first deploy's website set to its one page (#1071 D4d): Netlify's
    /// draft made live; Cloudflare Pages' uploaded now, live at once, and
    /// its line written at the upload.
    func standIn(_ target: String) -> Bool {
        guard let destination = UndoDeployStep.destination(ofTarget: target) else {
            return false
        }
        if destination == "netlify" {
            guard let draft = standIns.draft(target), UndoWebsitePlace.write(target, draft, host: hostInsideTheLock) else {
                return false
            }
            standIns.noteMade(target, draft)
            return true
        }
        guard let site = standIns.firstDeploy(target)?.site else {
            return false
        }
        var made: String? = uploadTheOnePage(target, destination: destination, site: site)
        if made == nil {
            made = theOnePageLiveAfterAnUnansweredUpload(target, destination: destination)
        }
        guard let version = made else {
            return false
        }
        standIns.uploaded(target, UndoWebsitePlace.version(version, site: site, destination: destination))
        return true
    }

    /// #669: a GitHub Pages website set to a version kept on this computer,
    /// in place of the one it shows now.
    func sendTheKeptVersion(_ target: String, _ value: UndoJSON?) -> UndoExternalWrite {
        guard let named = UndoWebsitePlace.parts(of: value, destination: "github_pages"),
              let place = keptWebsites.place(of: target),
              let section = UndoDeployStep.sectionNumber(ofTarget: target),
              let courseCode = UndoDeployStep.courseCode(ofTarget: target),
              case .version(let shown) = hostInsideTheLock.live(destination: "github_pages", site: named.site) else {
            return .notWritten
        }
        let answer: UndoPutBackAnswer = hostInsideTheLock.putBack(UndoPutBackRequest(
            workingFolder: place.workingFolder, courseCode: courseCode, section: section,
            repository: named.site, version: named.version, replacing: shown, keptIn: place.keptIn
        ))
        switch answer {
        case .putBack:
            return .written
        case .changedSince:
            return .changedSince
        case .notPutBack:
            return .notWritten
        }
    }

    /// Any `website:` target set, saying how it went.
    func writeTheWebsite(_ target: String, _ value: UndoJSON?) -> UndoExternalWrite {
        if value == .null {
            return standIn(target) ? .written : .notWritten
        }
        if UndoDeployStep.destination(ofTarget: target) == "github_pages" {
            return sendTheKeptVersion(target, value)
        }
        return UndoWebsitePlace.write(target, value, host: hostInsideTheLock) ? .written : .notWritten
    }

    func stoodIn(_ target: String) -> UndoJSON? {
        return standIns.stoodIn(target)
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
            return writeTheWebsite(target, value) == .written
        }
        return base.write(target, value)
    }

    func writeSaying(_ target: String, _ value: UndoJSON?) -> UndoExternalWrite {
        if UndoDeployStep.isWebsiteTarget(target) {
            return writeTheWebsite(target, value)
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

    static let githubTokenService: String = "containerized-quartz-github"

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
        // GitHub Pages has no roll-back: `putBack` sends the kept version.
        if destination == "github_pages" {
            return false
        }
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

    /// #669: the kept version sent again by the working folder's own
    /// launcher, waited for to its end, as the one page's upload is.
    func putBack(_ request: UndoPutBackRequest) -> UndoPutBackAnswer {
        let finish: UndoStandInOutput = UndoStandInOutput()
        startTheLauncher(
            in: request.workingFolder, arguments: UndoWebsiteHostOverHTTPS.arguments(toPutBack: request),
            whenDone: { (result: (text: String, status: Int32)?) in
                finish.finish(result)
            }
        )
        let result: (text: String, status: Int32)? = finish.waitForTheEnd()
        noteARefusal(in: result?.text ?? "", destination: "github_pages", step: "putting the kept website back")
        return UndoWebsiteHostOverHTTPS.putBackAnswer(status: result?.status)
    }

    /// `deploy.sh`'s arguments for a kept version (`githubPages.undoDeploy.undo`).
    static func arguments(toPutBack request: UndoPutBackRequest) -> [String] {
        return [
            request.courseCode, String(request.section), "--non-interactive", "--target", "github",
            "--put-back-version", request.version, "--replacing", request.replacing,
            "--keep-replaced-in", request.keptIn.path
        ]
    }

    /// What the launcher's exit status says; nil when it could not be run.
    static func putBackAnswer(status: Int32?) -> UndoPutBackAnswer {
        switch status {
        case 0:
            return .putBack
        case 4:
            return .changedSince
        default:
            return .notPutBack
        }
    }

    /// #1071 D4d: the one page uploaded by the working folder's own
    /// launcher, `deploy.sh <course> <section> --non-interactive --target
    /// <host> --one-page <folder>`, which reads the token from the Keychain
    /// itself; the version read from its `PLANTOIR_DEPLOY_REPLACED:` line.
    /// #1071 D4e: never abandoned (D4d's review, MEDIUM 1): the run is
    /// waited for until every part of it that holds its output has ended,
    /// so the page's folder is never removed while the upload may read it.
    /// Blocks the caller's thread (the swap's, never the main actor's).
    func standIn(destination: String, site: String, page: UndoOnePage) -> String? {
        let finish: UndoStandInOutput = UndoStandInOutput()
        startTheLauncher(destination: destination, page: page, whenDone: { (result: (text: String, status: Int32)?) in
            finish.finish(result)
        })
        return answer(finish.waitForTheEnd(), destination: destination, site: site)
    }

    /// `standIn`, awaited without holding a thread (D4d's review, LOW 4).
    func standInAhead(destination: String, site: String, page: UndoOnePage) async -> String? {
        let result: (text: String, status: Int32)? = await withCheckedContinuation {
            (continuation: CheckedContinuation<(text: String, status: Int32)?, Never>) in
            startTheLauncher(destination: destination, page: page, whenDone: { (result: (text: String, status: Int32)?) in
                continuation.resume(returning: result)
            })
        }
        return answer(result, destination: destination, site: site)
    }

    /// Starts the launcher; `whenDone` is called once, with its whole
    /// output and exit status, when its output has ended and it has exited
    /// (nil: it could not be started). Its output is read on one path only
    /// (D4d's review, LOW 3).
    func startTheLauncher(
        destination: String, page: UndoOnePage,
        whenDone: @escaping @Sendable ((text: String, status: Int32)?) -> Void
    ) {
        startTheLauncher(
            in: page.workingFolder, arguments: arguments(toUpload: page, destination: destination), whenDone: whenDone
        )
    }

    /// `deploy.sh`'s arguments for the one page.
    func arguments(toUpload page: UndoOnePage, destination: String) -> [String] {
        var arguments: [String] = [page.courseCode, String(page.section), "--non-interactive", "--target"]
        if destination == "netlify" {
            arguments.append("netlify")
        } else if destination == "github_pages" {
            arguments.append("github")
            if let keptIn = page.keptIn {
                arguments.append("--keep-replaced-in")
                arguments.append(keptIn.path)
            }
        } else {
            arguments.append("cloudflare")
            let accountID: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
            if !accountID.isEmpty {
                arguments.append("--account")
                arguments.append(accountID)
            }
        }
        arguments.append("--one-page")
        arguments.append(page.folder.path)
        return arguments
    }

    /// Runs `deploy.sh` in `workingFolder`; `whenDone` as above.
    func startTheLauncher(
        in workingFolder: URL, arguments: [String],
        whenDone: @escaping @Sendable ((text: String, status: Int32)?) -> Void
    ) {
        let launcher: URL = workingFolder.appendingPathComponent("deploy.sh")
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/bash")
        process.arguments = [launcher.path] + arguments
        process.currentDirectoryURL = workingFolder
        process.environment = HelperPrograms.environment()
        let output: Pipe = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        process.standardInput = FileHandle.nullDevice
        let collected: UndoStandInRun = UndoStandInRun(whenDone: whenDone)
        process.terminationHandler = { (ended: Process) in
            collected.exited(ended.terminationStatus)
        }
        do {
            try process.run()
        } catch {
            collected.couldNotStart()
            return
        }
        // Only the launcher and what it starts hold the output's writing
        // end, so its end is reached when the last of them lets go.
        try? output.fileHandleForWriting.close()
        let reading: FileHandle = output.fileHandleForReading
        // One reader, on a thread of its own (no pool thread is held).
        Thread.detachNewThread {
            let data: Data = reading.readDataToEndOfFile()
            collected.append(data)
            collected.append(Data())
        }
    }

    /// The version the launcher's run made, from its line; its refusal,
    /// if it gave one, written to the support log (D4d's review, LOW 1).
    func answer(_ result: (text: String, status: Int32)?, destination: String, site: String) -> String? {
        guard let result else {
            return nil
        }
        noteARefusal(in: result.text, destination: destination, step: "uploading the one page")
        if result.status != 0 {
            return nil
        }
        for line in result.text.components(separatedBy: "\n") {
            guard let replaced = UndoDeployRecord.replaced(inLine: line), replaced.destination == destination,
                  replaced.site == site, let after = replaced.after, !after.isEmpty else {
                continue
            }
            return after
        }
        return nil
    }

    /// The launcher's refusal, if it gave one, written to the support log.
    func noteARefusal(in output: String, destination: String, step: String) {
        guard let refusal = UndoWebsiteHostOverHTTPS.refusal(inOutput: output) else {
            return
        }
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: "Undo", step: step, about: destination, errorKind: nil, next: refusal
        )
        ActivityTrail.note(.actionMetAnError, line)
    }

    /// #1071 D4e: the live version, when it is the one page (by its message).
    func onePageLive(destination: String, site: String) async -> String? {
        var address: String? = liveAddress(destination: destination, site: site)
        if destination == "github_pages", let repository = repositoryAddress(site) {
            address = repository + "/commits/site"
        }
        guard destination != "netlify", let token = token(for: destination),
              let address,
              let request = request("GET", address, token: token) else {
            return nil
        }
        guard let (data, response) = try? await UndoWebsiteHostOverHTTPS.session.data(for: request),
              let http = response as? HTTPURLResponse, http.statusCode >= 200, http.statusCode <= 299 else {
            return nil
        }
        if destination == "github_pages" {
            return UndoWebsiteHostOverHTTPS.onePageVersionOnGitHub(in: data)
        }
        return UndoWebsiteHostOverHTTPS.onePageVersion(in: data)
    }

    /// #669: the repository a new website is in, deleted on GitHub, only
    /// after the two checks a deploy makes
    /// (`githubPages.undoDeploy.removingTheWebsite`): the token's account is
    /// the repository's owner, and the repository still has the number in the
    /// section's record.
    func whyTheRepositoryWasNotDeleted(_ repository: String, number: Int) async -> String? {
        let token: String? = token(for: "github_pages")
        let address: String? = repositoryAddress(repository)
        guard let token, let address, let deleting = request("DELETE", address, token: token) else {
            return UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: token != nil, hasAddress: address != nil, status: nil)
        }
        let account: (status: Int, data: Data)? = await answer(from: "https://api.github.com/user", token: token)
        guard let account, account.status == 200 else {
            return UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: account?.status)
                ?? "the host did not say whose token it is"
        }
        let owner: String = String(repository.split(separator: "/").first ?? "")
        let found: (status: Int, data: Data)? = await answer(from: address, token: token)
        let deletion: RepositoryDeletion = UndoWebsiteHostOverHTTPS.repositoryDeletion(
            owner: owner, tokenIsFor: UndoWebsiteHostOverHTTPS.accountName(in: account.data),
            number: number, status: found?.status,
            foundNumber: UndoWebsiteHostOverHTTPS.repositoryNumber(in: found?.data ?? Data())
        )
        switch deletion {
        case .countsAsDeleted:
            return nil
        case .notDeleted(let why):
            return why
        case .delete:
            let deleted: (Data, URLResponse)? = try? await UndoWebsiteHostOverHTTPS.session.data(for: deleting)
            let response: HTTPURLResponse? = deleted?.1 as? HTTPURLResponse
            return UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: response?.statusCode)
        }
    }

    /// What GitHub's two answers leave to do about a repository.
    enum RepositoryDeletion: Equatable {
        case delete
        /// It is gone from the account it was made in.
        case countsAsDeleted
        case notDeleted(why: String)
    }

    /// The account first, then the repository's number: either one wrong
    /// deletes nothing. `status` is GitHub's answer about the repository.
    static func repositoryDeletion(
        owner: String, tokenIsFor account: String?, number: Int, status: Int?, foundNumber: Int?
    ) -> RepositoryDeletion {
        guard let account, account.lowercased() == owner.lowercased() else {
            return .notDeleted(why: "the token is for another account")
        }
        guard let status else {
            return .notDeleted(why: "did not answer")
        }
        if status == 404 {
            return .countsAsDeleted
        }
        if status != 200 {
            return .notDeleted(why: "the host answered \(status)")
        }
        if foundNumber != number {
            return .notDeleted(why: "it is not the repository Plantoir made")
        }
        return .delete
    }

    /// One GET, awaited without holding a thread, or nil with no answer.
    func answer(from address: String, token: String) async -> (status: Int, data: Data)? {
        guard let request = request("GET", address, token: token),
              let (data, response) = try? await UndoWebsiteHostOverHTTPS.session.data(for: request),
              let http = response as? HTTPURLResponse else {
            return nil
        }
        return (http.statusCode, data)
    }

    /// The account a token signs in as, in GitHub's answer about it.
    static func accountName(in data: Data) -> String? {
        let object: [String: Any]? = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
        return object?["login"] as? String
    }

    /// The number GitHub gives a repository, in its answer about one.
    static func repositoryNumber(in data: Data) -> Int? {
        let object: [String: Any]? = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any]
        return object?["id"] as? Int
    }

    /// #899 u7-28: the website deleted on its host (Netlify: `DELETE
    /// /sites/{id}`; Cloudflare Pages: `DELETE …/pages/projects/{name}`),
    /// awaited without holding a thread. A site already gone counts as
    /// deleted.
    func deleteSite(destination: String, site: String) async -> Bool {
        return await whyTheSiteWasNotDeleted(destination: destination, site: site) == nil
    }

    /// `deleteSite`, saying why not (#899 u7-11b-3, the sweep of tree 35,
    /// LOW 3): nil when deleted (a site already gone counts as deleted),
    /// else the kind of error for the support log (`whyNotDeleted`).
    func whyTheSiteWasNotDeleted(destination: String, site: String) async -> String? {
        return await askForTheDeletion(destination: destination, site: site).whyNot
    }

    /// The one DELETE of a whole website: why it was not deleted, or nil
    /// (`whyNotDeleted`), and the host's answer when there was one (#723:
    /// the list of old websites reads its body).
    func askForTheDeletion(
        destination: String, site: String
    ) async -> (whyNot: String?, answer: (status: Int, data: Data)?) {
        let token: String? = token(for: destination)
        let address: String? = liveAddress(destination: destination, site: site)
        guard let token, let address, let request = request("DELETE", address, token: token) else {
            return (UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: token != nil, hasAddress: address != nil, status: nil), nil)
        }
        guard let (data, response) = try? await UndoWebsiteHostOverHTTPS.session.data(for: request),
              let http = response as? HTTPURLResponse else {
            return (UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: nil), nil)
        }
        let whyNot: String? = UndoWebsiteHostOverHTTPS.whyNotDeleted(hasToken: true, hasAddress: true, status: http.statusCode)
        return (whyNot: whyNot, answer: (status: http.statusCode, data: data))
    }

    /// Why a website was not deleted, in the support log's words: "no
    /// token", "no account" (no Cloudflare account ID), "did not answer",
    /// or "the host answered {status}"; nil when the answer means deleted
    /// (2xx, or 404: already gone). Never a token, a site id or an address.
    static func whyNotDeleted(hasToken: Bool, hasAddress: Bool, status: Int?) -> String? {
        if !hasToken {
            return "no token"
        }
        if !hasAddress {
            return "no account"
        }
        guard let status else {
            return "did not answer"
        }
        if status == 404 || (status >= 200 && status <= 299) {
            return nil
        }
        return "the host answered \(status)"
    }

    /// Where the live version of `site` is read, or nil with no account.
    /// #1071 D4e: the live deployment's id in Cloudflare's answer about a
    /// project, when it carries the one page's message.
    static func onePageVersion(in data: Data) -> String? {
        guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let result = object["result"] as? [String: Any],
              let canonical = result["canonical_deployment"] as? [String: Any],
              let id = canonical["id"] as? String, !id.isEmpty,
              let trigger = canonical["deployment_trigger"] as? [String: Any],
              let metadata = trigger["metadata"] as? [String: Any],
              let message = metadata["commit_message"] as? String else {
            return nil
        }
        if message.trimmingCharacters(in: .whitespacesAndNewlines) != UndoOnePage.cloudflareMessage {
            return nil
        }
        return id
    }

    /// The live version's id in GitHub's answer about the website's last
    /// commit, when it carries the one page's message (#669).
    static func onePageVersionOnGitHub(in data: Data) -> String? {
        guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let id = object["sha"] as? String, !id.isEmpty,
              let commit = object["commit"] as? [String: Any],
              let message = commit["message"] as? String else {
            return nil
        }
        if message.trimmingCharacters(in: .whitespacesAndNewlines) != UndoOnePage.cloudflareMessage {
            return nil
        }
        return id
    }

    /// #1071 D4e: the launcher's own refusal (its "❌" line), for the
    /// support log, with any path left out.
    static func refusal(inOutput output: String) -> String? {
        for line in output.components(separatedBy: "\n") {
            guard line.hasPrefix("❌") else {
                continue
            }
            let words: String = line.dropFirst().trimmingCharacters(in: .whitespaces)
            // A path is never written to the log: the sentence ends before it.
            if let pathStarts = words.range(of: " at /") {
                return String(words[words.startIndex..<pathStarts.lowerBound]) + "."
            }
            return words
        }
        return nil
    }

    func liveAddress(destination: String, site: String) -> String? {
        if destination == "netlify" {
            return "https://api.netlify.com/api/v1/sites/" + escaped(site)
        }
        if destination == "github_pages" {
            guard let repository = repositoryAddress(site) else {
                return nil
            }
            return repository + "/git/ref/heads/site"
        }
        guard let account = account() else {
            return nil
        }
        return "https://api.cloudflare.com/client/v4/accounts/" + escaped(account) + "/pages/projects/" + escaped(site)
    }

    /// GitHub's address for a repository (`<owner>/<name>`), or nil when the
    /// text names none.
    func repositoryAddress(_ repository: String) -> String? {
        let parts: [Substring] = repository.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count != 2 || parts[0].isEmpty || parts[1].isEmpty {
            return nil
        }
        return "https://api.github.com/repos/" + escaped(String(parts[0])) + "/" + escaped(String(parts[1]))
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
        if destination == "github_pages" {
            guard let shown = object["object"] as? [String: Any],
                  let id = shown["sha"] as? String, !id.isEmpty else {
                return .notAnswered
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
        if destination == "github_pages" {
            return secrets.secret(UndoWebsiteHostOverHTTPS.githubTokenService)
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
nonisolated final class UndoWebsiteSecrets: Sendable {

    // MARK: - Stored properties

    /// Each service asked, and its secret (nil: none).
    private let answers: Mutex<[String: String?]> = Mutex([:])

    // MARK: - Functions

    func secret(_ service: String) -> String? {
        let known: String?? = answers.withLock { (asked: inout [String: String?]) -> String?? in
            return asked[service]
        }
        if let known {
            return known
        }
        let found: String? = UndoWebsiteHostOverHTTPS.keychainSecret(service)
        answers.withLock { (asked: inout [String: String?]) -> Void in
            asked[service] = .some(found)
        }
        return found
    }
}
/// One request's answer, handed from URLSession's own thread to the list's
/// thread, which waits on it (never the main actor).
///
/// Checked `Sendable` (#1094): the waiting thread must block, so
/// `condition` does the waiting and signalling, and the answer sits in
/// `state`, a `Mutex` taken only while `condition` is locked and never held
/// across a wait.
nonisolated final class UndoWebsiteAnswerBox: Sendable {

    // MARK: - Stored properties

    /// The answer as URLSession's thread leaves it.
    struct State: Sendable {
        var finished: Bool = false
        var status: Int? = nil
        var data: Data = Data()
    }

    private let condition: NSCondition = NSCondition()

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    func finish(status: Int?, data: Data) {
        condition.lock()
        state.withLock { (answer: inout State) -> Void in
            answer.status = status
            answer.data = data
            answer.finished = true
        }
        condition.signal()
        condition.unlock()
    }

    func waitForTheAnswer() -> (status: Int, data: Data)? {
        condition.lock()
        while !hasFinished() {
            condition.wait()
        }
        let answer: State = state.withLock { (answer: inout State) -> State in
            return answer
        }
        condition.unlock()
        guard let status = answer.status else {
            return nil
        }
        return (status, answer.data)
    }

    /// Whether the answer has come. Called only while `condition` is locked.
    private func hasFinished() -> Bool {
        return state.withLock { (answer: inout State) -> Bool in
            return answer.finished
        }
    }
}

/// #1071 D4e: one launcher run's output and exit status, handed on once,
/// when both its output has ended and it has exited.
nonisolated final class UndoStandInRun: Sendable {

    // MARK: - Stored properties

    /// The run as it stands, under one lock: the output arrives on one
    /// thread and the exit on another.
    struct State: Sendable {

        // MARK: - Stored properties

        var bytes: Data = Data()

        var outputEnded: Bool = false

        var status: Int32? = nil

        var handedOn: Bool = false
    }

    private let state: Mutex<State> = Mutex(State())

    private let whenDone: @Sendable ((text: String, status: Int32)?) -> Void

    // MARK: - Initializer

    init(whenDone: @escaping @Sendable ((text: String, status: Int32)?) -> Void) {
        self.whenDone = whenDone
    }

    // MARK: - Functions

    /// The output; an empty chunk is its end.
    func append(_ data: Data) {
        state.withLock { (run: inout State) -> Void in
            if data.isEmpty {
                run.outputEnded = true
            } else {
                run.bytes.append(data)
            }
        }
        handOnIfDone()
    }

    func exited(_ exitStatus: Int32) {
        state.withLock { (run: inout State) -> Void in
            run.status = exitStatus
        }
        handOnIfDone()
    }

    func couldNotStart() {
        let first: Bool = state.withLock { (run: inout State) -> Bool in
            let first: Bool = !run.handedOn
            run.handedOn = true
            return first
        }
        if first {
            whenDone(nil)
        }
    }

    private func handOnIfDone() {
        let result: (text: String, status: Int32)? = state.withLock { (run: inout State) -> (text: String, status: Int32)? in
            if !run.handedOn, run.outputEnded, let status = run.status {
                run.handedOn = true
                return (String(decoding: run.bytes, as: UTF8.self), status)
            }
            return nil
        }
        if let result {
            whenDone(result)
        }
    }
}

/// #1071 D4d: a launcher run's result, waited for by a thread that may
/// block (the swap's). No cap (#1071 D4e): the run is never abandoned.
///
/// Checked `Sendable` (#1094): the waiting thread must block, so
/// `condition` does the waiting and signalling, and the result sits in
/// `state`, a `Mutex` taken only while `condition` is locked and never held
/// across a wait.
nonisolated final class UndoStandInOutput: Sendable {

    // MARK: - Stored properties

    /// The run's result as the launcher's run leaves it.
    struct State: Sendable {
        var result: (text: String, status: Int32)? = nil
        var ended: Bool = false
    }

    private let condition: NSCondition = NSCondition()

    private let state: Mutex<State> = Mutex(State())

    // MARK: - Functions

    func finish(_ finished: (text: String, status: Int32)?) {
        condition.lock()
        state.withLock { (run: inout State) -> Void in
            run.result = finished
            run.ended = true
        }
        condition.signal()
        condition.unlock()
    }

    func waitForTheEnd() -> (text: String, status: Int32)? {
        condition.lock()
        defer {
            condition.unlock()
        }
        while !hasEnded() {
            condition.wait()
        }
        return state.withLock { (run: inout State) -> (text: String, status: Int32)? in
            return run.result
        }
    }

    /// Whether the run has ended. Called only while `condition` is locked.
    private func hasEnded() -> Bool {
        return state.withLock { (run: inout State) -> Bool in
            return run.ended
        }
    }
}
