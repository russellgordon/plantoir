import Foundation

/// Sharing a course's unit plans (#709): the rules the Planning tab's share
/// bar follows, with no network and no view.
///
/// The share itself is `deploy.sh <CODE> --plans …`, which runs the shared
/// `scripts/share_plan.py` (contracts/shared-rules.json → unitPlanning.share).
/// Nothing here decides what the Python decides: the bar READS what a share
/// left behind, one marker per school year
/// (`courses/<CODE>/.cloudflare_sites/plans-<year>.json`), and says it.
///
/// Every rule below is a case list in the contract, run by `PlanSharingTests`:
/// `modeCases` (is a share protected), `warningCases` (is the public-address
/// warning shown), and app-rules.json → `deployArguments.planShareCases`
/// (what the launcher is handed).
nonisolated enum PlanSharing {

    // MARK: - Stored properties

    /// The folder beside the course's settings that holds the markers.
    static let markerFolderName: String = ".cloudflare_sites"

    /// The section number a share's work lease is recorded under. A share is
    /// not a section's, and no section is numbered 0, so a section's own
    /// deploy is never refused by it and the course still reads as busy
    /// (Quit asks, Rename and Back Up wait), as review M7 asked.
    static let leaseSection: Int = 0

    /// The marker lines `share_plan.py` prints (unitPlanning.share.markers).
    static let sharedPrefix: String = "PLANTOIR_PLAN_SHARED:"
    static let refusedPrefix: String = "PLANTOIR_PLAN_REFUSED:"
    static let stoppedPrefix: String = "PLANTOIR_PLAN_STOPPED:"
    /// Printed after Change Password saved a new password (#833).
    static let passwordSavedPrefix: String = "PLANTOIR_PLAN_PASSWORD_SAVED:"

    /// What the teacher chose on the share bar.
    enum Choice: String, CaseIterable {
        case shareOpen
        case shareProtected
        case shareAgain
        case removePassword
        case changePassword
        case addPassword
        case stop
    }

    /// What the share bar shows for a school year (unitPlanning.share
    /// .barCases). Never more than the site does (review H1).
    enum BarStatus: String {
        case notShared
        /// The last share did not finish: the plans may be open.
        case unfinished
        /// A stopped share is still to be put back (#992).
        case notPutBack
        /// A Stop Sharing that gave up waiting: an address still opens.
        case stopping
        /// A Stop Sharing that was not confirmed, and no address was seen
        /// open: Plantoir does not know (#1087).
        case stopNotChecked
        /// A minute after Cloudflare took a password, an address the plans
        /// had still opened without it (#1087).
        case stillOpen
        case protected
        case open
    }

    /// A banner on the share bar.
    struct Notice: Equatable {

        // MARK: - Stored properties

        var title: String
        var lines: [String]

        /// What its Try Again does; nil when there is nothing to try, and
        /// then no line names the button.
        var tryAgain: Choice?

        /// Whether it wears the caution's triangle: every banner but the one
        /// that says Plantoir is waiting.
        var isCaution: Bool
    }

    /// A line shown under the status, a banner included.
    enum FurtherLine: Hashable {
        case newPasswordNotInUse
        case oldCopyStillThere
    }

    /// One school year's marker, as `share_plan.py` wrote it.
    struct Marker: Equatable, Identifiable {

        // MARK: - Stored properties

        /// The year the school year began in; a course has one marker a year.
        var year: Int
        var address: String
        /// sending, shared or stopping; empty in a marker written before
        /// the state was kept, which reads as shared.
        var state: String
        /// What the teacher last asked for: "protected" or "open".
        var asked: String
        /// What the share proved. A protected share the address did not
        /// prove is not shown as protected.
        var isProtected: Bool
        var failClosed: Bool
        var answerKeysIncluded: Bool
        var answerKeysLeftOut: Int
        var lastShared: Date?
        var units: Int
        var oldCopies: Int
        /// How many listed documents the last share sent and held back
        /// (#833); 0 in a marker written before.
        var documentsShared: Int = 0
        var documentsHeldBack: Int = 0
        /// A new password was saved and no share has proved it yet
        /// (unitPlanning.share.changePasswordCases).
        var newPasswordWaiting: Bool = false

        /// The addresses that last answered as open when a share or a Stop
        /// Sharing gave up waiting (#1087); empty when none was seen open.
        var stillOpen: [String] = []

        // MARK: - Computed properties

        var id: Int {
            return year
        }

        /// The school year as a teacher writes it: 2026-27.
        var yearLabel: String {
            return PlanSharing.yearLabel(year)
        }

        /// Whether the marker last asked for a password.
        var askedForProtection: Bool {
            return asked == "protected" || isProtected
        }
    }

    // MARK: - Functions

    /// The school year a day belongs to: the year it began, rolling over on
    /// 1 August (unitPlanning.share.schoolYear, `SchoolYear`).
    static func schoolYear(on day: CalendarDay) -> Int {
        return SchoolYear.startingYear(on: day)
    }

    static func yearLabel(_ year: Int) -> String {
        let next: Int = (year + 1) % 100
        let twoDigits: String = next < 10 ? "0\(next)" : "\(next)"
        return "\(year)-\(twoDigits)"
    }

    /// The marker file for one school year.
    static func markerURL(courseDirectory: URL, year: Int) -> URL {
        return courseDirectory
            .appendingPathComponent(markerFolderName, isDirectory: true)
            .appendingPathComponent("plans-\(year).json")
    }

    /// The year in a marker's file name, or nil for any other file: exactly
    /// `plans-<four digits>.json`, so a marker a reference copy moved aside
    /// (`plans-2025.previous-….json`) is not a year still shared.
    static func year(inMarkerName name: String) -> Int? {
        guard name.hasPrefix("plans-"), name.hasSuffix(".json") else {
            return nil
        }
        let middle: String = String(name.dropFirst(6).dropLast(5))
        guard middle.count == 4 else {
            return nil
        }
        for character in middle {
            if !character.isASCII || !character.isNumber {
                return nil
            }
        }
        return Int(middle)
    }

    /// Every school year this course shares, newest first.
    static func markers(courseDirectory: URL) -> [Marker] {
        let folder: URL = courseDirectory.appendingPathComponent(markerFolderName, isDirectory: true)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
            return []
        }
        var found: [Marker] = []
        for name in names {
            guard let year = year(inMarkerName: name) else {
                continue
            }
            guard let data = try? Data(contentsOf: folder.appendingPathComponent(name)) else {
                continue
            }
            if let marker = marker(from: data, year: year) {
                found.append(marker)
            }
        }
        found.sort { (first: Marker, second: Marker) -> Bool in
            return first.year > second.year
        }
        return found
    }

    /// One marker's contents, or nil when it is not a whole one (a share
    /// that stopped half way writes only its name).
    static func marker(from data: Data, year: Int) -> Marker? {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
            return nil
        }
        guard let address = object["address"] as? String, !address.isEmpty else {
            return nil
        }
        var lastShared: Date?
        if let text = object["lastShared"] as? String {
            lastShared = ISO8601DateFormatter().date(from: text)
        }
        return Marker(
            year: year,
            address: address,
            state: object["state"] as? String ?? "",
            asked: object["asked"] as? String ?? ((object["protected"] as? Bool ?? false) ? "protected" : "open"),
            isProtected: object["protected"] as? Bool ?? false,
            failClosed: object["failClosed"] as? Bool ?? false,
            answerKeysIncluded: (object["answerKeys"] as? String) == "in",
            answerKeysLeftOut: object["answerKeysLeftOut"] as? Int ?? 0,
            lastShared: lastShared,
            units: object["units"] as? Int ?? 0,
            oldCopies: object["oldCopies"] as? Int ?? 0,
            documentsShared: object["documentsShared"] as? Int ?? 0,
            documentsHeldBack: object["documentsHeldBack"] as? Int ?? 0,
            newPasswordWaiting: object["newPasswordWaiting"] as? Bool ?? false,
            stillOpen: object["stillOpen"] as? [String] ?? []
        )
    }

    /// unitPlanning.share.barCases: what the bar shows for a school year's
    /// marker, nil when there is none.
    static func barStatus(for marker: Marker?) -> BarStatus {
        guard let marker = marker else {
            return .notShared
        }
        if marker.state == "stopping" {
            return marker.stillOpen.isEmpty ? .stopNotChecked : .stopping
        }
        if marker.askedForProtection && !marker.stillOpen.isEmpty {
            return .stillOpen
        }
        if marker.state == "sending" {
            return .unfinished
        }
        return marker.isProtected ? .protected : .open
    }

    /// The banner a school year's plans show, or nil for none (#1087):
    /// while a Stop Sharing waits for the address to close, and when an
    /// address was not seen to close. An earlier school year is never shared
    /// again, so its banner offers no Try Again that would, and names none.
    static func notice(for marker: Marker, isStoppingNow: Bool, isEarlierYear: Bool) -> Notice? {
        if isStoppingNow {
            return Notice(
                title: PlanSharingWording.stoppingTitle, lines: [PlanSharingWording.stoppingMessage],
                tryAgain: nil, isCaution: false
            )
        }
        switch barStatus(for: marker) {
        case .stopping:
            return Notice(
                title: PlanSharingWording.stopUnconfirmedTitle,
                lines: [PlanSharingWording.stopUnconfirmedMessage, PlanSharingWording.stopUnconfirmedAdvice],
                tryAgain: .stop, isCaution: true
            )
        case .stopNotChecked:
            return Notice(
                title: PlanSharingWording.stopUnconfirmedTitle,
                lines: [PlanSharingWording.stopNotCheckedMessage, PlanSharingWording.stopUnconfirmedAdvice],
                tryAgain: .stop, isCaution: true
            )
        case .stillOpen:
            return Notice(
                title: PlanSharingWording.stillOpenTitle,
                lines: [PlanSharingWording.stillOpenMessage, PlanSharingWording.stillOpenAdvice],
                tryAgain: isEarlierYear ? nil : .shareAgain, isCaution: true
            )
        case .notShared, .unfinished, .notPutBack, .protected, .open:
            // A share still to be put back: `notPutBackNotice`.
            return nil
        }
    }

    /// Whether a notice says the plans may still be open, or still open.
    static func mayStillBeOpen(_ marker: Marker) -> Bool {
        switch barStatus(for: marker) {
        case .stopping, .stopNotChecked, .stillOpen:
            return true
        case .notShared, .unfinished, .notPutBack, .protected, .open:
            return false
        }
    }

    /// unitPlanning.share.courseRowMark: the newest school year with such a
    /// notice, for the warning beside the course, or nil.
    static func newestYearStillOpen(_ markers: [Marker]) -> Int? {
        var newest: Int?
        for marker in markers {
            if mayStillBeOpen(marker) && marker.year > (newest ?? 0) {
                newest = marker.year
            }
        }
        return newest
    }

    /// unitPlanning.share.stillOpenSheet: what the share's sheet says when a
    /// run ends with an address still open, or nil. The notice's own words,
    /// but for the line about Try Again, whose button is right there.
    static func sheetNotice(for marker: Marker) -> Notice? {
        guard mayStillBeOpen(marker),
              var notice = notice(for: marker, isStoppingNow: false, isEarlierYear: false) else {
            return nil
        }
        if notice.tryAgain == .stop {
            notice.lines.removeLast()
            notice.lines.append(PlanSharingWording.keepsChecking)
        }
        return notice
    }

    /// The same, from a school year's marker as it is now; nil without one.
    static func sheetNotice(courseDirectory: URL, year: Int) -> Notice? {
        for marker in markers(courseDirectory: courseDirectory) {
            if marker.year == year {
                return sheetNotice(for: marker)
            }
        }
        return nil
    }

    /// Whether a stretch of output says a run ended with an address open or
    /// not checked: a Stop Sharing not confirmed, or a password an address
    /// opened without.
    static func saysAnAddressMayBeOpen(in text: String) -> Bool {
        for line in SiteHealthFinding.linesOf(text) {
            if let words = PlanShareReport.words(after: stoppedPrefix, in: line), words.count == 4, words[3] == "unconfirmed" {
                return true
            }
            if let words = PlanShareReport.words(after: refusedPrefix, in: line), words.count == 2,
               words[1] == "stillOpenWithoutPassword" {
                return true
            }
        }
        return false
    }

    /// The lines under the status, whether a banner says it or not; none
    /// while a Stop Sharing runs.
    static func furtherLines(for marker: Marker, isStoppingNow: Bool) -> [FurtherLine] {
        if isStoppingNow {
            return []
        }
        var lines: [FurtherLine] = []
        if showsNewPasswordWaiting(marker) {
            lines.append(.newPasswordNotInUse)
        }
        if showsOldCopies(marker) {
            lines.append(.oldCopyStillThere)
        }
        return lines
    }

    /// Whether the bar says an older copy may still answer at its own
    /// address (review M2), until a later share deletes it.
    static func showsOldCopies(_ marker: Marker?) -> Bool {
        guard let marker = marker else {
            return false
        }
        return marker.oldCopies > 0
    }

    /// unitPlanning.share.modeCases: whether a share is protected, from what
    /// the year's marker last asked for (nil when there is none) and the flag.
    static func isProtected(markerAskedForProtection: Bool?, flag: String?) -> Bool {
        if flag == "--protect" {
            return true
        }
        if flag == "--remove-password" {
            return false
        }
        return markerAskedForProtection ?? false
    }

    /// unitPlanning.share.warningCases: whether the public-address warning
    /// comes before this choice. At the first share without a password, and
    /// when a password is removed; never when protected.
    static func warns(markerAskedForProtection: Bool?, choice: Choice) -> Bool {
        switch choice {
        case .removePassword:
            return true
        case .shareOpen:
            return markerAskedForProtection == nil
        default:
            return false
        }
    }

    /// The launcher's arguments for a choice (app-rules.json →
    /// deployArguments.planShareCases). Never a username or a password: the
    /// launcher asks for those in the console, and the Keychain keeps them.
    static func arguments(
        courseCode: String,
        choice: Choice,
        includeAnswerKeys: Bool,
        year: Int?,
        cloudflareAccountID: String
    ) -> [String] {
        var arguments: [String] = [courseCode, "--plans"]
        switch choice {
        case .shareOpen, .shareAgain:
            break
        case .shareProtected, .addPassword:
            arguments.append("--protect")
        case .changePassword:
            // Saved only (#833): the dialog after it offers Share Again.
            arguments.append("--protect")
            arguments.append("--change-password")
            arguments.append("--password-only")
        case .removePassword:
            arguments.append("--remove-password")
        case .stop:
            arguments.append("--stop-sharing")
        }
        if includeAnswerKeys && (choice == .shareOpen || choice == .shareAgain || choice == .removePassword) {
            arguments.append("--include-answer-keys")
        }
        if let year = year {
            arguments.append("--year")
            arguments.append(String(year))
        }
        let identifier: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if !identifier.isEmpty {
            arguments.append("--account")
            arguments.append(identifier)
        }
        return arguments
    }

    /// The sentence under a protected address about a flood of requests, or
    /// nil for an open share (unitPlanning.share.failClosed).
    static func floodSentence(for marker: Marker) -> String? {
        if !marker.isProtected {
            return nil
        }
        if marker.failClosed {
            return PlanSharingWording.floodClosed
        }
        return PlanSharingWording.floodOpen
    }

    /// The public-address warning's rows (unitPlanning.share.warningSheet,
    /// #834's shape): the answer-key row only when a key sits in Shared, so
    /// a row whose fact is missing is absent.
    static func warningRows(shared: Int, heldBack: Int, keysInShared: Int) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = []
        rows.append(FactsQuestionRow(label: PlanSharingWording.crawlerRowLabel, value: PlanSharingWording.crawlerRowValue))
        let documents: String = PlanSharingWording.documentsRowValue
            .replacingOccurrences(of: "{shared}", with: String(shared))
            .replacingOccurrences(of: "{heldBack}", with: String(heldBack))
        rows.append(FactsQuestionRow(label: PlanSharingWording.documentsRowLabel, value: documents))
        if keysInShared > 0 {
            let keys: String = PlanSharingWording.answerKeysRow(count: keysInShared)
            rows.append(FactsQuestionRow(label: PlanSharingWording.answerKeysRowLabel, value: keys))
        }
        rows.append(FactsQuestionRow(label: PlanSharingWording.passwordRowLabel, value: PlanSharingWording.passwordRowValue))
        return rows
    }

    /// The dialog after Change Password (changePasswordCases): the
    /// earlier-years row only while an earlier year is still shared.
    static func newPasswordRows(earlierYearShared: Bool) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = [
            FactsQuestionRow(label: PlanSharingWording.askedForNowLabel, value: PlanSharingWording.askedForNowValue),
            FactsQuestionRow(label: PlanSharingWording.whatChangesItLabel, value: PlanSharingWording.whatChangesItValue),
        ]
        if earlierYearShared {
            rows.append(FactsQuestionRow(label: PlanSharingWording.earlierYearsLabel, value: PlanSharingWording.earlierYearsValue))
        }
        return rows
    }

    /// The public-address warning as #834's question: the title asks, one
    /// sentence, the rows, then Cancel (Escape) and Share Without a Password
    /// (no key); no button is the default (#973).
    static func warningQuestion(shared: Int, heldBack: Int, keysInShared: Int) -> FactsQuestion {
        return FactsQuestion(
            title: PlanSharingWording.crawlerWarningTitle,
            message: PlanSharingWording.crawlerWarningMessage,
            rows: warningRows(shared: shared, heldBack: heldBack, keysInShared: keysInShared),
            action: PlanSharingWording.shareAnyway,
            cancel: "Cancel"
        )
    }

    /// The dialog after Change Password, as #834's question. Its button that
    /// goes ahead, Share Again, is the default (Russell, 2026-11-13), and
    /// Later is Escape.
    static func newPasswordQuestion(earlierYearShared: Bool) -> FactsQuestion {
        return FactsQuestion(
            title: PlanSharingWording.newPasswordSavedTitle,
            message: PlanSharingWording.newPasswordSavedMessage,
            rows: newPasswordRows(earlierYearShared: earlierYearShared),
            action: PlanSharingWording.shareAgain,
            cancel: PlanSharingWording.later
        )
    }

    /// What `PLANTOIR_PLAN_PASSWORD_SAVED:` said in a stretch of output:
    /// "waiting" (the dialog is owed), "notShared", or nil.
    static func passwordSavedOutcome(in text: String) -> String? {
        var outcome: String?
        for line in SiteHealthFinding.linesOf(text) {
            guard let range = line.range(of: passwordSavedPrefix) else {
                continue
            }
            let words: [Substring] = line[range.upperBound...].split(separator: " ", omittingEmptySubsequences: true)
            if words.count == 3 {
                let last: String = String(words[2]).trimmingCharacters(in: .whitespacesAndNewlines)
                if last == "waiting" || last == "notShared" {
                    outcome = last
                }
            }
        }
        return outcome
    }

    /// Whether the bar says the new password is not in use yet: from the
    /// marker, so it survives a relaunch, until a share proves the address.
    static func showsNewPasswordWaiting(_ marker: Marker?) -> Bool {
        guard let marker = marker else {
            return false
        }
        return marker.newPasswordWaiting
    }

    /// The year marker's `documents`, the teacher's remembered choices; empty
    /// for a marker from before #833 or none.
    static func rememberedChoices(markerURL: URL) -> [String: String] {
        guard let data = try? Data(contentsOf: markerURL),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let documents = object["documents"] as? [String: String] else {
            return [:]
        }
        return documents
    }

    /// Writes the teacher's settled places into the year's marker
    /// (unitPlanning.share.rememberedChoices) before the share's question is
    /// answered: `documents` replaced, every other key kept as found, by a
    /// temporary file beside it and a rename. False when it could not be
    /// written, and the share must then not be told yes.
    static func writeChoices(_ choices: [String: String], to markerURL: URL) -> Bool {
        var object: [String: Any] = [:]
        if let data = try? Data(contentsOf: markerURL) {
            guard let found = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else {
                // A marker that is not a JSON object is not overwritten.
                return false
            }
            object = found
        }
        object["documents"] = choices
        return writeMarker(object, to: markerURL)
    }

    /// Writes a whole marker, by a temporary file beside it and a rename.
    static func writeMarker(_ object: [String: Any], to markerURL: URL) -> Bool {
        guard let data = try? JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys]) else {
            return false
        }
        let folder: URL = markerURL.deletingLastPathComponent()
        let temporary: URL = folder.appendingPathComponent("." + markerURL.lastPathComponent + ".app.tmp")
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try data.write(to: temporary)
            try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: temporary.path)
            // rename(2) replaces the marker in one step, as share_plan.py's
            // os.replace does, so a reader never meets half a file.
            if rename(temporary.path, markerURL.path) != 0 {
                try? FileManager.default.removeItem(at: temporary)
                return false
            }
            return true
        } catch {
            try? FileManager.default.removeItem(at: temporary)
            return false
        }
    }

    /// Stop Sharing's question about one school year's plans (#1002, R43-86):
    /// its facts are the contract's `stopSharing.questionRows`. An address
    /// that is not known is no row.
    static func stopQuestion(year: Int, address: String) -> FactsQuestion {
        var rows: [FactsQuestionRow] = []
        if !address.isEmpty {
            rows.append(FactsQuestionRow(label: "Address", value: address))
        }
        rows.append(FactsQuestionRow(label: "Stops working", value: "Usually within a minute"))
        rows.append(FactsQuestionRow(label: "Your plans", value: "Stay on this Mac"))
        return FactsQuestion(
            title: PlanSharingWording.stopTitle.replacingOccurrences(of: "{year}", with: yearLabel(year)),
            message: PlanSharingWording.stopMessage,
            rows: rows,
            action: PlanSharingWording.stopSharing,
            cancel: "Cancel"
        )
    }

    /// The moment as both apps spell it in a kept file's name, as
    /// `DeployCommand` writes a section's (yyyy-MM-dd_HHmmss, local time).
    static func keptStamp(_ moment: Date) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone.current
        formatter.dateFormat = "yyyy-MM-dd_HHmmss"
        return formatter.string(from: moment)
    }

    /// Moves every school year's marker aside when a reference copy of the
    /// course is made (review M6), as `DeployCommand.releaseSite` does for a
    /// section's: renamed, never deleted, so the copy can never reach this
    /// year's plan site and the address is still on disk. The records of a
    /// share still to be put back are the live course's alone, and are removed
    /// (stopPutsBack.beforeFile.inAReferenceCopy, #1181). Returns how many
    /// files could not be moved or removed.
    @discardableResult
    static func releasePlanMarkers(courseDirectory: URL, at moment: Date = Date()) -> Int {
        let folder: URL = courseDirectory.appendingPathComponent(markerFolderName, isDirectory: true)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
            return 0
        }
        var notMoved: Int = 0
        for name in names {
            if PlanShareBefore.isARecordsName(name) {
                do {
                    try FileManager.default.removeItem(at: folder.appendingPathComponent(name))
                } catch {
                    notMoved += 1
                }
                continue
            }
            guard let year = year(inMarkerName: name) else {
                continue
            }
            let kept: URL = folder.appendingPathComponent("plans-\(year).previous-" + keptStamp(moment) + ".json")
            do {
                try FileManager.default.moveItem(at: folder.appendingPathComponent(name), to: kept)
            } catch {
                notMoved += 1
            }
        }
        return notMoved
    }
}

/// What a share prints before it asks (unitPlanning.share.openShareLists,
/// since #833 before EVERY share): the plan's documents, each with where it
/// starts, read ONLY from the launcher's marker lines, never from the
/// console's own.
nonisolated struct PlanShareLists: Equatable {

    // MARK: - Stored properties

    static let beginMarker: String = "PLANTOIR_PLAN_LISTS_BEGIN:"
    static let documentMarker: String = "PLANTOIR_PLAN_LISTS_DOCUMENT:"
    static let endMarker: String = "PLANTOIR_PLAN_LISTS_END:"

    /// The questions the lists come before, without their [y/N] (the
    /// console's question reader takes that off): an open share's, and a
    /// protected share's.
    static let question: String = "Share these files with anyone who has the address?"
    static let questionProtected: String = "Share these files with anyone who has the address and the password?"

    /// The school year whose marker holds the teacher's choices.
    var year: Int = 0
    var isProtected: Bool = false
    /// Whether Include Answer Keys was ticked for this share.
    var answerKeysTicked: Bool = false
    /// The plan's own pages, pictures, stylesheets and fonts, which always go.
    var ownFiles: Int = 0
    var documents: [PlanShareDocument] = []
    /// True once the end marker arrived.
    var isComplete: Bool = false

    // MARK: - Functions

    /// Reads marker lines in order into `lists`, starting afresh at a begin
    /// marker. Lines that are not one of the three, and a document line
    /// that is not a whole row, are passed over.
    static func read(_ lines: [String], into lists: inout PlanShareLists?) {
        for line in lines {
            let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if trimmed.hasPrefix(beginMarker) {
                lists = begun(String(trimmed.dropFirst(beginMarker.count)))
            } else if trimmed == endMarker {
                lists?.isComplete = true
            } else if trimmed.hasPrefix(documentMarker + " ") {
                let json: String = String(trimmed.dropFirst(documentMarker.count + 1))
                if let document = PlanShareDocument.from(json: json) {
                    lists?.documents.append(document)
                }
            }
        }
    }

    /// `<year> protected:<yes|no> tick:<yes|no> ownFiles:<n>`.
    static func begun(_ rest: String) -> PlanShareLists {
        var lists: PlanShareLists = PlanShareLists()
        for word in rest.split(separator: " ", omittingEmptySubsequences: true) {
            let parts: [Substring] = word.split(separator: ":", maxSplits: 1)
            if parts.count == 1, let year = Int(parts[0]) {
                lists.year = year
            } else if parts.count == 2 {
                let value: String = String(parts[1])
                switch parts[0] {
                case "protected":
                    lists.isProtected = value == "yes"
                case "tick":
                    lists.answerKeysTicked = value == "yes"
                case "ownFiles":
                    lists.ownFiles = Int(value) ?? 0
                default:
                    break
                }
            }
        }
        return lists
    }

    /// Whether a question the console asks is the share's question, which
    /// is answered only in the two tables' sheet (fix review H1).
    static func isTheListsQuestion(_ question: String) -> Bool {
        let trimmed: String = question.trimmingCharacters(in: .whitespaces)
        return trimmed.hasPrefix(PlanShareLists.question) || trimmed.hasPrefix(PlanShareLists.questionProtected)
    }
}

/// What is wrong with a unit plan's password as it is typed (#922,
/// unitPlanning.share.credential.passwordCheck). A password still too short is
/// not wrong yet: Continue waits, and nothing is marked.
nonisolated enum PlanPasswordCheck {

    /// What makes a password one that cannot be used, named as the contract
    /// names it.
    enum Problem: String {
        case lineBreak
        case otherCharacter
        case tooLong
    }

    // MARK: - Stored properties

    static let shortest: Int = 8
    static let longest: Int = 64

    /// Said under the box, a paragraph each.
    static let lineBreakWords: [String] = [
        "This password has a line break in it, probably picked up when it was copied.",
        "Type the password instead.",
    ]
    static let otherCharacterWords: [String] = ["Type a password of 8 to 64 letters, digits, spaces or symbols."]
    static let tooLongWords: [String] = ["This password is too long. Use 8 to 64 characters."]

    // MARK: - Functions

    static func problem(in typed: String) -> Problem? {
        var holdsAnotherCharacter: Bool = false
        for scalar in typed.unicodeScalars {
            if CharacterSet.newlines.contains(scalar) {
                return .lineBreak
            }
            if scalar.value < 0x20 || scalar.value > 0x7E {
                holdsAnotherCharacter = true
            }
        }
        if holdsAnotherCharacter {
            return .otherCharacter
        }
        if typed.unicodeScalars.count > longest {
            return .tooLong
        }
        return nil
    }

    static func canBeUsed(_ typed: String) -> Bool {
        return problem(in: typed) == nil && typed.unicodeScalars.count >= shortest
    }

    static func words(for problem: Problem) -> [String] {
        switch problem {
        case .lineBreak:
            return lineBreakWords
        case .otherCharacter:
            return otherCharacterWords
        case .tooLong:
            return tooLongWords
        }
    }
}

/// The share bar's words (contracts/shared-rules.json → unitPlanning.share
/// .words). Named by key in every test; `PlanSharingTests` compares each with
/// the contract, so a sentence is changed in both places or the suite fails.
nonisolated enum PlanSharingWording {

    // MARK: - Stored properties

    static let sharedThroughCloudflare: String = "Unit plans are shared as a small website of their own on Cloudflare Pages, one for each school year."
    static let netlifyTeacher: String = "Your class websites go to Netlify, but unit plans are shared through Cloudflare Pages, because Netlify's free plan cannot ask for a password. The first time, you will be asked for a Cloudflare token."
    static let protect: String = "Protect with a Username and Password"
    static let includeAnswerKeys: String = "Include Answer Keys"
    static let share: String = "Share Unit Plans"
    static let shareAgain: String = "Share Again"
    static let changePassword: String = "Change Password…"
    static let addPassword: String = "Add a Password…"
    static let removePassword: String = "Remove Password…"
    static let stopSharing: String = "Stop Sharing"
    static let copyLink: String = "Copy Link"
    static let withPassword: String = "Shared with a username and password."
    static let openToAnyone: String = "Open to anyone with the address."
    static let lastShared: String = "Last shared {when}."
    static let answerKeysLeftOut: String = "{n} answer keys left out. Protect the plans with a password, or tick Include Answer Keys, to share them."
    static let answerKeysLeftOutOne: String = "1 answer key left out. Protect the plans with a password, or tick Include Answer Keys, to share it."
    static let crawlerWarningTitle: String = "Share without a password?"
    static let crawlerWarningMessage: String = "Anyone with the address can open these plans."
    static let crawlerRowLabel: String = "Search engines and AI crawlers"
    static let crawlerRowValue: String = "Asked not to read or keep them, but they can ignore that"
    static let documentsRowLabel: String = "Documents"
    static let documentsRowValue: String = "{shared} shared, {heldBack} held back"
    static let answerKeysRowLabel: String = "Answer keys"
    static let answerKeysRowValue: String = "Includes {n} answer keys"
    static let answerKeysRowValueOne: String = "Includes 1 answer key"
    static let passwordRowLabel: String = "To require a password"
    static let passwordRowValue: String = "Choose Protect with a Username and Password"
    static let shareAnyway: String = "Share Without a Password"
    static let floodClosed: String = "If someone floods this address with requests, Cloudflare closes the plans until midnight UTC rather than opening them."
    static let floodOpen: String = "Cloudflare did not accept the setting that keeps the plans closed if this address is flooded with requests. If that happened, anyone with the address could open the plans until midnight UTC. The address ends in random letters, so it is hard to guess."
    static let stopTitle: String = "Stop sharing the {year} unit plans?"
    static let stopMessage: String = "Anyone you gave the address to can no longer open the plans."
    static let stopFailed: String = "Plantoir could not stop sharing these plans, so the address still works. Try Stop Sharing again in a few minutes."
    static let notSharedHere: String = "This page is not shared at this address."
    static let earlierYear: String = "{year}: {address}"
    static let lastShareUnfinished: String = "The last share of these plans did not finish, so they may be open to anyone with the address. Share Again to finish it, or Stop Sharing."
    // A share stopped part way (#992, ruling 191).
    static let sendingThePlans: String = "Sending the unit plans…"
    static let puttingBack: String = "Putting the unit plans back as they were…"
    static let puttingBackMinute: String = "Someone may still see the new version for up to a minute."
    static let closingOlderCopy: String = "Closing the older copy…"
    static let stopShareMessage: String = "The unit plans stay as they were before this share began."
    static let quitDuringShareMessage: String = "If you quit now, the unit plans stay as they were before this share began."
    static let notPutBackTitle: String = "Plantoir could not put the unit plans back as they were."
    static let notPutBackOpen: String = "The new version may be open to anyone with the address."
    static let notPutBackPassword: String = "Anyone who has the password may see the new version."
    static let notPutBackAdvice: String = "Plantoir could not reach Cloudflare. Check that this computer is online, then choose Try Again."
    static let notPutBackKeepsTrying: String = "Plantoir also tries again every few minutes while it is open."
    /// A Mac's own (stopPutsBack.macWording.stillInUse, ruling 217.9), so not
    /// in `byKey`, which is the words both platforms say.
    static let notPutBackStillInUse: String = "Something on this Mac is still using them. Restart the Mac, then open Plantoir. It tries again by itself."
    static let notPutBackKeepsTryingInTheTab: String = "Plantoir tries again every few minutes while it is open. To try now, choose Try Again."
    static let putBackAfterStopping: String = "The last share did not finish, so the unit plans are as they were before it."
    /// A share put back because its address could not be checked (ruling
    /// 274.4). The run prints the paragraphs a line each, so this one, the
    /// first, is what it is known by.
    static let addressNotCheckedReason: String =
        "Plantoir could not check that the address works, so it put the unit plans back as they were."
    /// The whole of it: why, then what to do. Writing,
    /// https://developer.apple.com/design/human-interface-guidelines/writing:
    /// "be clear about what someone can do to fix it."
    static let addressNotChecked: String = addressNotCheckedReason + "\n\n"
        + "Cloudflare may be slow right now. Try again.\n\n"
        + "If it happens again, choose Report a Problem… from the Help menu."
    static let stoppingTitle: String = "Stopping sharing…"
    static let stoppingMessage: String = "Waiting for the address to close."
    static let stopUnconfirmedTitle: String = "These plans may still be open."
    static let stopUnconfirmedMessage: String = "Plantoir asked Cloudflare to stop sharing them, but the address still opens. Cloudflare may be slow right now."
    /// Ruling 156: said when no address was seen open, so Plantoir does not know.
    static let stopNotCheckedMessage: String = "Plantoir asked Cloudflare to stop sharing them, but could not check that the address has closed."
    static let stopUnconfirmedAdvice: String = "Plantoir checks again every few minutes while it is open. To check now, choose Try Again."
    static let stillOpenTitle: String = "These plans still open without the password."
    static let stillOpenMessage: String = "Cloudflare has the new password but may be slow to use it."
    /// Rulings 169 and 187: the same for an earlier school year, which has no
    /// Try Again to name.
    static let stillOpenAdvice: String = "Plantoir checks again every few minutes while it is open. To close them now, choose Stop Sharing."
    static let keepsChecking: String = "Plantoir checks again every few minutes while it is open."
    static let courseRowMark: String = "The {year} unit plans may still be open. See the Planning tab."
    static let stoppingSheetTitle: String = "Stopping Sharing the {year} Unit Plans"
    static let sharingSheetTitle: String = "Sharing the {year} Unit Plans"
    static let changingPasswordSheetTitle: String = "Changing the Password for the {year} Unit Plans"
    static let checkingThePlans: String = "Checking the plans…"
    static let back: String = "Back"
    static let notShared: String = "The unit plans were not shared."
    static let notSharedAgain: String = "The unit plans were not shared again. What you shared before is still there."
    static let passwordNotChanged: String = "The password was not changed."
    static let stillShared: String = "The unit plans are still shared."
    static let couldNotReachCloudflare: String = "Plantoir could not reach Cloudflare. Check that this computer is online, then try again."

    /// unitPlanning.share.refusals.notProtectedYet, as `share_plan.py` says it.
    static let notProtectedYet: String = "These plans were sent, but Plantoir could not confirm that the address asks for the password, so they are not shown as protected and may be open to anyone with the address. Share Again in a minute."
    /// unitPlanning.share.refusals, as the launcher and `share_plan.py` say
    /// them: why these plans were not shared.
    static let tooLarge: String = "These plans were not shared, because a file in them is larger than the 25 MB Cloudflare Pages takes."
    static let noPassword: String = "These plans were not shared, because no username and password were given for them."
    static let listNotShareable: String = "These plans were not shared, because the list of files to share named a file Plantoir cannot share."
    static let stillSharing: String = "These unit plans are already being shared, so they cannot be shared again until that has finished."
    static let checkFound: String = "These plans were not shared, because {n} things in them need fixing first."
    /// unitPlanning.share.refusalsOfOne.checkFound.
    static let checkFoundOne: String = "These plans were not shared, because 1 thing in them needs fixing first."
    static let tryAgain: String = "Try Again"
    /// Ruling 269.5: what to do when Plantoir does not know why a run failed.
    static let tryAgainAdvice: String = "Try again."
    /// The website builder's trouble ends with it too (`BuilderTrouble`).
    static let reportIfItHappensAgain: String = "If it happens again, choose Report a Problem… from the Help menu."
    /// unitPlanning.share.refusals.oldCopyStillThere, shown on the bar while
    /// the marker's oldCopies is above 0 (review M2).
    static let oldCopyStillThere: String = "These plans are shared as you asked, but an earlier copy could not be removed and may still open at its own address. Share Again to try once more."
    static let listsSheetTitle: String = "Share these files?"
    static let listsByName: String = "Both lists are by file name only. Plantoir has not read the files, so an answer written inside a page or a PDF is shared with it."
    static let listsShareButton: String = "Share"
    static let listsContinueButton: String = "Continue"
    static let courseBusy: String = "Another program is working on this course right now, so the plans were not shared. Share them again once it has finished."
    static let changePasswordNote: String = "A new password applies to this school year's plans once they are shared again; an earlier year keeps the password it was shared with."
    static let newPasswordSavedTitle: String = "Share the plans again with the new password?"
    static let newPasswordSavedMessage: String = "The new password is not in use yet."
    static let askedForNowLabel: String = "Asked for now"
    static let askedForNowValue: String = "The old password"
    static let whatChangesItLabel: String = "What changes it"
    static let whatChangesItValue: String = "Sharing these plans again"
    static let earlierYearsLabel: String = "Earlier years"
    static let earlierYearsValue: String = "Keep the password they were shared with"
    /// "Not Now" on an offer Plantoir raised by itself (#987, Russell's
    /// ruling Q2 on #975): Plantoir asks this after Change Password. It was
    /// "Later".
    static let later: String = "Not Now"
    static let newPasswordNotInUse: String = "The new password is not in use yet: people who open the address are still asked for the old one until these plans are shared again."

    // MARK: - Computed properties

    /// Every word, by its contract key, for the test that compares them.
    static var byKey: [String: String] {
        return [
            "sharedThroughCloudflare": sharedThroughCloudflare,
            "netlifyTeacher": netlifyTeacher,
            "protect": protect,
            "includeAnswerKeys": includeAnswerKeys,
            "share": share,
            "shareAgain": shareAgain,
            "changePassword": changePassword,
            "addPassword": addPassword,
            "removePassword": removePassword,
            "stopSharing": stopSharing,
            "copyLink": copyLink,
            "withPassword": withPassword,
            "openToAnyone": openToAnyone,
            "lastShared": lastShared,
            "answerKeysLeftOut": answerKeysLeftOut,
            "answerKeysLeftOutOne": answerKeysLeftOutOne,
            "crawlerWarningTitle": crawlerWarningTitle,
            "crawlerWarningMessage": crawlerWarningMessage,
            "crawlerRowLabel": crawlerRowLabel,
            "crawlerRowValue": crawlerRowValue,
            "documentsRowLabel": documentsRowLabel,
            "documentsRowValue": documentsRowValue,
            "answerKeysRowLabel": answerKeysRowLabel,
            "answerKeysRowValue": answerKeysRowValue,
            "answerKeysRowValueOne": answerKeysRowValueOne,
            "passwordRowLabel": passwordRowLabel,
            "passwordRowValue": passwordRowValue,
            "shareAnyway": shareAnyway,
            "floodClosed": floodClosed,
            "floodOpen": floodOpen,
            "stopTitle": stopTitle,
            "stopMessage": stopMessage,
            "stopFailed": stopFailed,
            "notSharedHere": notSharedHere,
            "earlierYear": earlierYear,
            "changePasswordNote": changePasswordNote,
            "courseBusy": courseBusy,
            "lastShareUnfinished": lastShareUnfinished,
            "sendingThePlans": sendingThePlans,
            "puttingBack": puttingBack,
            "puttingBackMinute": puttingBackMinute,
            "closingOlderCopy": closingOlderCopy,
            "stopShareMessage": stopShareMessage,
            "quitDuringShareMessage": quitDuringShareMessage,
            "notPutBackTitle": notPutBackTitle,
            "notPutBackOpen": notPutBackOpen,
            "notPutBackPassword": notPutBackPassword,
            "notPutBackAdvice": notPutBackAdvice,
            "notPutBackKeepsTrying": notPutBackKeepsTrying,
            "notPutBackKeepsTryingInTheTab": notPutBackKeepsTryingInTheTab,
            "putBackAfterStopping": putBackAfterStopping,
            "addressNotChecked": addressNotChecked,
            "stoppingTitle": stoppingTitle,
            "stoppingMessage": stoppingMessage,
            "stopUnconfirmedTitle": stopUnconfirmedTitle,
            "stopUnconfirmedMessage": stopUnconfirmedMessage,
            "stopNotCheckedMessage": stopNotCheckedMessage,
            "stopUnconfirmedAdvice": stopUnconfirmedAdvice,
            "stillOpenTitle": stillOpenTitle,
            "stillOpenMessage": stillOpenMessage,
            "stillOpenAdvice": stillOpenAdvice,
            "keepsChecking": keepsChecking,
            "courseRowMark": courseRowMark,
            "stoppingSheetTitle": stoppingSheetTitle,
            "sharingSheetTitle": sharingSheetTitle,
            "changingPasswordSheetTitle": changingPasswordSheetTitle,
            "checkingThePlans": checkingThePlans,
            "back": back,
            "notShared": notShared,
            "notSharedAgain": notSharedAgain,
            "passwordNotChanged": passwordNotChanged,
            "stillShared": stillShared,
            "couldNotReachCloudflare": couldNotReachCloudflare,
            "tryAgain": tryAgain,
            "tryAgainAdvice": tryAgainAdvice,
            "reportIfItHappensAgain": reportIfItHappensAgain,
            "newPasswordSavedTitle": newPasswordSavedTitle,
            "newPasswordSavedMessage": newPasswordSavedMessage,
            "askedForNowLabel": askedForNowLabel,
            "askedForNowValue": askedForNowValue,
            "whatChangesItLabel": whatChangesItLabel,
            "whatChangesItValue": whatChangesItValue,
            "earlierYearsLabel": earlierYearsLabel,
            "earlierYearsValue": earlierYearsValue,
            "later": later,
            "newPasswordNotInUse": newPasswordNotInUse,
        ]
    }

    // MARK: - Functions

    /// The line under the plans while a share with no password keeps answer
    /// keys back, for one key and for several (ruling 211.F6).
    static func answerKeysLeftOutLine(count: Int) -> String {
        if count == 1 {
            return answerKeysLeftOutOne
        }
        return answerKeysLeftOut.replacingOccurrences(of: "{n}", with: String(count))
    }

    /// The question's row, for one answer key and for several.
    static func answerKeysRow(count: Int) -> String {
        if count == 1 {
            return answerKeysRowValueOne
        }
        return answerKeysRowValue.replacingOccurrences(of: "{n}", with: String(count))
    }
}
