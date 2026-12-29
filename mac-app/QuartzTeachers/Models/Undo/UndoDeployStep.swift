import Foundation

/// #1071 D2: how a deploy is a step, as the list reads it
/// (`shared-rules.json` → `undo.deployStep`; `file-formats.json` →
/// `undoJournal.opKinds.external`, family `website`, and
/// `undoJournal.opKinds.folderDeploy`). Reading and judging only: nothing
/// here reads a host, rolls a website back or copies a file (D4a, D4b), and
/// nothing here is shown yet (D5 greys the menu, D4a says the alerts).
nonisolated enum UndoDeployStep {

    // MARK: - Stored properties

    /// The `external` family of a web host's leg: `website:<course>/section<N>/<destination>`.
    static let family: String = "website"

    /// The destinations a `website` op names: the web hosts. A folder leg
    /// is a `folderDeploy` op, never a `website` one.
    static let webHosts: [String] = ["netlify", "cloudflare_pages", "github_pages"]

    /// How long Netlify keeps an earlier version on the free plan, in days
    /// (the design's premise check: "By default, Netlify will delete
    /// deploys after 30 days").
    static let netlifyKeepsDays: Double = 30

    /// What a first deploy's before holds when the deploy could not read
    /// the version live before it (D1's `"before":"unknown"`).
    static let unknownBefore: String = "unknown"

    /// Russell's words, letter for letter (Round 9 Q2 and Q3; Round 12 R1),
    /// as `undo.deployStep.words` holds them. `{number}` is the section's
    /// number, `{host}` Netlify, Cloudflare or GitHub. UndoWebsiteOpFormatTests
    /// checks each against the contract.
    static let words: [String: String] = [
        "undoGreyedNoInternet": "Connect to the internet to undo this deploy.",
        "undoGreyedNoToken": "Add your {host} token in Settings ▸ Deploying to undo this deploy.",
        "undoGreyedTooOld": "Netlify no longer keeps the website as it was before this deploy, so it cannot be put back.",
        "redoGreyedNoInternet": "Connect to the internet to redo this deploy.",
        "redoGreyedNoToken": "Add your {host} token in Settings ▸ Deploying to redo this deploy.",
        "redoGreyedChangedSince": "Section {number}\u{2019}s website was changed after you undid this deploy.",
        "undoChangedSinceTitle": "Section {number}\u{2019}s website was changed after this deploy.",
        "undoChangedSinceMessage": "It now shows a later deploy, so Plantoir did not put it back. Nothing was changed.",
        "undoChangedSinceNext": "To change the website, deploy section {number} again.",
        "undoNotAnsweredTitle": "Section {number}\u{2019}s website could not be put back.",
        "undoNotAnsweredMessage": "{host} did not answer, so the website still shows this deploy. Nothing in your course was changed.",
        "undoNotAnsweredNext": "Check that you are connected to the internet, then choose Edit ▸ Undo Deploy again.",
        "undoBeforeUnknownMessage": "Plantoir could not tell what the website showed before this deploy, so it changed nothing.",
        "redoNotAnsweredTitle": "Section {number}\u{2019}s website could not be brought back to this deploy.",
        "redoNotAnsweredMessage": "{host} did not answer, so the website still shows what it showed before. Nothing in your course was changed.",
        "redoNotAnsweredNext": "Check that you are connected to the internet, then choose Edit ▸ Redo Deploy again."
    ]

    // MARK: - Verdicts

    /// What a check of a `website` op says (`undo.websiteCheckCases`).
    enum Verdict: String, Equatable, Sendable {
        case canUndo
        case alreadyBack
        case canRedo
        case alreadyRedone
        /// The deploy could not read the version live before it, and the
        /// website still shows this deploy: nothing to put back (Round 34
        /// number 3).
        case beforeUnknown
        case changedSince
    }

    /// The two alerts of an Undo that could not finish (Round 9 Q3).
    enum Alert: Equatable, Sendable {
        /// The website shows something other than this deploy: a refusal.
        case changedSince
        /// The host did not answer or turned the roll-back down: not a
        /// refusal, so the step stays at the head.
        case hostDidNotAnswer
        /// The version live before the deploy could not be read when it
        /// was made (Round 34 number 3): a refusal.
        case beforeUnknown
    }

    /// What is known when the Edit menu's state is worked out
    /// (`undo.websiteReachCases`).
    struct Situation: Equatable, Sendable {

        // MARK: - Stored properties

        let connected: Bool

        /// The host's deploy token is in Settings ▸ Deploying.
        let tokenInSettings: Bool

        /// When the version live before the deploy was made (Netlify).
        let beforeCreated: Date?

        /// Redo: the live version is neither this deploy's nor the one an
        /// Undo made live (Round 12 R1).
        let changedAfterTheUndo: Bool

        let now: Date
    }

    // MARK: - Functions

    /// Whether a target is a `website:` one.
    static func isWebsiteTarget(_ target: String) -> Bool {
        return target.hasPrefix(family + ":")
    }

    /// The destination a `website:` target names (its last part), or nil.
    static func destination(ofTarget target: String) -> String? {
        if !isWebsiteTarget(target) {
            return nil
        }
        let name: String = String(target.dropFirst(family.count + 1))
        let parts: [Substring] = name.split(separator: "/", omittingEmptySubsequences: false)
        guard let last = parts.last else {
            return nil
        }
        return String(last)
    }

    /// A `website` op as `undoJournal.opKinds.external` defines it: the
    /// target `<course>/section<N>/<web host>`; `after` the version the
    /// deploy made live, `{site, version}` for Netlify,
    /// `{project, version}` for Cloudflare Pages and `{repository, version}`
    /// for GitHub Pages; `before` the same shape, null for a first deploy, or
    /// "unknown"; `beforeCreated` on Netlify alone, and `keptIn` on GitHub
    /// Pages, always and alone (#669).
    static func shapeIsKnown(_ op: UndoOp) -> Bool {
        guard op.path == nil, let target = op.target, isWebsiteTarget(target) else {
            return false
        }
        let name: String = String(target.dropFirst(family.count + 1))
        let parts: [Substring] = name.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count != 3 || parts[0].isEmpty {
            return false
        }
        let sectionPart: String = String(parts[1])
        let sectionPrefix: String = "section"
        if !sectionPart.hasPrefix(sectionPrefix) {
            return false
        }
        let number: String = String(sectionPart.dropFirst(sectionPrefix.count))
        if number.isEmpty || Int(number) == nil {
            return false
        }
        for character in number where !character.isASCII || !character.isNumber {
            return false
        }
        let host: String = String(parts[2])
        if !webHosts.contains(host) {
            return false
        }
        let siteKey: String = siteKey(host)
        guard let after = op.valueAfter, isAVersion(after, siteKey: siteKey) else {
            return false
        }
        guard let before = op.valueBefore else {
            return false
        }
        if before != .null && before != .string(unknownBefore) && !isAVersion(before, siteKey: siteKey) {
            return false
        }
        if op.beforeCreated != nil && host != "netlify" {
            return false
        }
        if host == "github_pages" {
            guard let keptIn = op.keptIn, UndoOp.isAPlainRelativePath(keptIn), UndoHeldByZip.isInTheHeldPlace(keptIn) else {
                return false
            }
        } else if op.keptIn != nil {
            return false
        }
        return true
    }

    /// The member a version names its site by, for each web host.
    static func siteKey(_ destination: String) -> String {
        switch destination {
        case "netlify":
            return "site"
        case "github_pages":
            return "repository"
        default:
            return "project"
        }
    }

    /// `{site, version}` (or the host's own member): exactly those two
    /// members, each a non-empty string.
    static func isAVersion(_ value: UndoJSON, siteKey: String) -> Bool {
        guard case .object(let members) = value, members.count == 2 else {
            return false
        }
        guard case .string(let site)? = members[siteKey], !site.isEmpty else {
            return false
        }
        guard case .string(let version)? = members["version"], !version.isEmpty else {
            return false
        }
        return true
    }

    /// A `folderDeploy` op as `undoJournal.opKinds.folderDeploy` defines it.
    static func folderShapeIsKnown(_ op: UndoOp) -> Bool {
        if op.path != nil || op.target != nil || op.from != nil || op.to != nil || op.blobs != nil {
            return false
        }
        guard let destination = op.destination, destination.hasPrefix("/"), destination.count > 1,
              !destination.contains("\u{0}") else {
            return false
        }
        guard let keptIn = op.keptIn, UndoOp.isAPlainRelativePath(keptIn), UndoHeldByZip.isInTheHeldPlace(keptIn) else {
            return false
        }
        guard let keptFiles = op.keptFiles, let written = op.written, let added = op.added else {
            return false
        }
        for (path, sha) in keptFiles {
            if !UndoOp.isSafeRelativePath(path) || !UndoOp.isBlobName(sha) {
                return false
            }
        }
        for (path, sha) in written {
            if !UndoOp.isSafeRelativePath(path) || !UndoOp.isBlobName(sha) {
                return false
            }
        }
        for path in added where !UndoOp.isSafeRelativePath(path) {
            return false
        }
        return true
    }

    /// Undo's check of a `website` op against the version live now (nil:
    /// none). `stoodIn` is the one-page version an Undo of a first deploy
    /// made live, from that Undo's `undone` line.
    static func undoVerdict(_ op: UndoOp, live: UndoJSON?, stoodIn: UndoJSON?) -> Verdict {
        guard let live else {
            return .changedSince
        }
        let before: UndoJSON? = op.valueBefore
        if live == op.valueAfter {
            if before == .string(unknownBefore) {
                return .beforeUnknown
            }
            return .canUndo
        }
        if let before, before != .null, before != .string(unknownBefore), live == before {
            return .alreadyBack
        }
        if before == .null, let stoodIn, live == stoodIn {
            return .alreadyBack
        }
        return .changedSince
    }

    /// Redo's check of a `website` op against the version live now.
    static func redoVerdict(_ op: UndoOp, live: UndoJSON?, stoodIn: UndoJSON?) -> Verdict {
        guard let live else {
            return .changedSince
        }
        let before: UndoJSON? = op.valueBefore
        if live == op.valueAfter {
            return .alreadyRedone
        }
        if let before, before != .null, before != .string(unknownBefore), live == before {
            return .canRedo
        }
        if before == .null, let stoodIn, live == stoodIn {
            return .canRedo
        }
        return .changedSince
    }

    /// The reason line under a greyed Undo Deploy or Redo Deploy, or nil
    /// when nothing known beforehand stops it. A folder leg is greyed by
    /// none of these.
    static func greyedReason(destination: String, redo: Bool, section: Int, situation: Situation) -> String? {
        if !webHosts.contains(destination) {
            return nil
        }
        let host: String = hostName(destination)
        let way: String = redo ? "redo" : "undo"
        if !situation.connected {
            return fill(words[way + "GreyedNoInternet"] ?? "", number: section, host: host)
        }
        if !situation.tokenInSettings {
            return fill(words[way + "GreyedNoToken"] ?? "", number: section, host: host)
        }
        if redo {
            if situation.changedAfterTheUndo {
                return fill(words["redoGreyedChangedSince"] ?? "", number: section, host: host)
            }
            return nil
        }
        if destination == "netlify", let created = situation.beforeCreated {
            let age: Double = situation.now.timeIntervalSince(created)
            if age > netlifyKeepsDays * 86_400 {
                return fill(words["undoGreyedTooOld"] ?? "", number: section, host: host)
            }
        }
        return nil
    }

    /// The course code a `website:` target names, or nil.
    static func courseCode(ofTarget target: String) -> String? {
        if !isWebsiteTarget(target) {
            return nil
        }
        let name: String = String(target.dropFirst(family.count + 1))
        let parts: [Substring] = name.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count != 3 || parts[0].isEmpty {
            return nil
        }
        return String(parts[0])
    }

    /// The section number a `website:` target names (`section<N>`), or nil.
    static func sectionNumber(ofTarget target: String) -> Int? {
        if !isWebsiteTarget(target) {
            return nil
        }
        let name: String = String(target.dropFirst(family.count + 1))
        let parts: [Substring] = name.split(separator: "/", omittingEmptySubsequences: false)
        if parts.count != 3 {
            return nil
        }
        let sectionPart: String = String(parts[1])
        let sectionPrefix: String = "section"
        if !sectionPart.hasPrefix(sectionPrefix) {
            return nil
        }
        return Int(String(sectionPart.dropFirst(sectionPrefix.count)))
    }

    /// An alert's title, and its message with the Next line as a separate
    /// paragraph (Round 9 Q3; Round 12 R1), for the leg `target` names; nil
    /// for a target that is not a website's. Redo has no changed-since
    /// alert (it is greyed beforehand, Round 12 R1).
    static func alertWords(_ alert: Alert, redo: Bool, target: String) -> (title: String, message: String)? {
        guard let section = sectionNumber(ofTarget: target), let destination = destination(ofTarget: target),
              webHosts.contains(destination) else {
            return nil
        }
        var prefix: String = ""
        switch alert {
        case .changedSince:
            if redo {
                return nil
            }
            prefix = "undoChangedSince"
        case .hostDidNotAnswer:
            prefix = redo ? "redoNotAnswered" : "undoNotAnswered"
        case .beforeUnknown:
            // Round 34 number 3's message, with no Next line, under the
            // host alert's title (Round 37 number 15;
            // `undo.deployStep.alerts.beforeUnknown`). Redo never reaches
            // it: an Undo of such a step never moves it.
            if redo {
                return nil
            }
            let host: String = hostName(destination)
            let title: String = fill(words["undoNotAnsweredTitle"] ?? "", number: section, host: host)
            let message: String = fill(words["undoBeforeUnknownMessage"] ?? "", number: section, host: host)
            return (title, message)
        }
        let host: String = hostName(destination)
        let title: String = fill(words[prefix + "Title"] ?? "", number: section, host: host)
        let message: String = fill(words[prefix + "Message"] ?? "", number: section, host: host)
        let next: String = fill(words[prefix + "Next"] ?? "", number: section, host: host)
        return (title, message + "\n\n" + next)
    }

    /// The host's name as the words say it.
    static func hostName(_ destination: String) -> String {
        if destination == "netlify" {
            return "Netlify"
        }
        if destination == "github_pages" {
            return "GitHub"
        }
        return "Cloudflare"
    }

    /// A sentence with its section number and host filled in.
    static func fill(_ text: String, number: Int, host: String) -> String {
        var result: String = text.replacingOccurrences(of: "{number}", with: String(number))
        result = result.replacingOccurrences(of: "{host}", with: host)
        return result
    }

    /// Whether an alert's Undo clears the list (ruling 13): the changed
    /// since alert is a refusal; the host's is not, and its words promise
    /// the same Undo can be chosen again.
    static func alertClearsTheList(_ alert: Alert) -> Bool {
        switch alert {
        case .changedSince, .beforeUnknown:
            return true
        case .hostDidNotAnswer:
            return false
        }
    }
}

nonisolated extension UndoStep {

    // MARK: - Functions

    /// Whether this step set the deploy for later named `job` (an
    /// `external` op on `scheduledDeploy:<job>` with a value after it), so a
    /// `scheduleRan` line for that job takes it off the list (#1071 D2).
    func setsTheScheduledDeploy(_ job: String) -> Bool {
        let target: String = UndoOp.scheduledDeployFamily + ":" + job
        for op in ops {
            if op.knownKind != .external || op.target != target {
                continue
            }
            if let after = op.valueAfter, after != .null {
                return true
            }
        }
        return false
    }
}
