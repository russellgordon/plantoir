import Accessibility
import Foundation
import Observation

/// Every section's record of its problems that this window has read, and
/// what the teacher has done about them in this app (#717).
///
/// The RECORDS are on disk, written by the shared Python; this store only
/// reads them, at the moments one can have changed: a `PLANTOIR_PROBLEMS:`
/// marker in a run this app watched, the section being opened, the app
/// coming to the front (an MCP server's or a terminal's build), the
/// scheduled-deploy watcher moving, and the window's courses loading. Never
/// from a view's `body`: the sidebar row reads `hasProblems`, which is memory
/// only (plan review, MED 7).
///
/// Keyed by `SectionRuns.key` — the canonical folder, the course code
/// lowercased and the section — so a folder typed two ways is one entry, and
/// there is no second spelling of the key (#706).
///
/// What a teacher has ANSWERED is kept on disk, by working folder, so a
/// relaunch does not bring back a line that was dismissed (plan review, HIGH 2):
/// `ProblemsAcknowledgements`. Ticks are kept for the session only (the
/// director's ruling): a fixed row goes by itself on the next build.
@MainActor
@Observable
final class SectionProblems {

    /// A section's tabs: Website, Coverage (#793) and Problems. One type
    /// for all three, `SectionTab`; this store keeps which one the teacher
    /// chose, and `SectionTabs.showing` says which one shows.
    typealias Tab = SectionTab

    // MARK: - Stored properties

    static let shared: SectionProblems = SectionProblems()

    /// Every record read, by `SectionRuns.key`, without the links on pages
    /// hidden since its build (`sectionProblems.hiddenSince`, #1222): what the
    /// app shows.
    private(set) var records: [String: SectionProblemsRecord] = [:]

    /// The same records with every row the build wrote: what an answer
    /// covers, so a page shown again brings back a row already answered.
    @ObservationIgnored private var recordsAsWritten: [String: SectionProblemsRecord] = [:]

    /// The tab each section shows, while the app is open. Kept here rather
    /// than in the view's state because `.id("code-section")` rebuilds the
    /// view when the selection moves, and Show must survive that.
    private(set) var tabs: [String: Tab] = [:]

    /// Rows the teacher has UNTICKED, by section. An absent row is ticked:
    /// ticked means included (the app's checklist rule).
    private(set) var unticked: [String: Set<String>] = [:]

    /// The new problems nobody has answered, by section: what the band at the
    /// top of the section's page counts (`sectionProblems.band`, #991). Worked
    /// out when a record is read or answered, never while a view is drawn.
    private(set) var unanswered: [String: [String]] = [:]

    /// How many hidden pages the band's other line says are linked to, by
    /// section, absent for no line, as `reloadTheHiddenPages` last read it
    /// (`linksChecklist.offeredWhen`). Kept here and not in the view, which is
    /// rebuilt at every selection: a section opened again starts from the line
    /// it had, so VoiceOver does not hear it again.
    private(set) var hiddenPagesLinked: [String: Int] = [:]

    /// The band's lines VoiceOver has already been told, by section and line.
    @ObservationIgnored private var announced: [String: String] = [:]

    /// Says a sentence to VoiceOver; a test listens instead.
    @ObservationIgnored var announce: @MainActor (String) -> Void = SectionProblems.tellVoiceOver

    /// Moves whenever any run in this app prints a `PLANTOIR_PROBLEMS:`
    /// marker, or the links checklist's, which comes later in the same build;
    /// the sidebar and the open sections read again when it does. And whenever
    /// Plantoir has changed which pages students see (`noteThePagesChanged`).
    private(set) var markersArrived: Int = 0

    /// Where answers are kept; a test points it somewhere of its own.
    @ObservationIgnored var acknowledgementFolder: URL = ProblemsAcknowledgements.folder()

    /// Keys already worked out, so a sidebar row asking does not reach the
    /// disk for the canonical folder on every redraw.
    @ObservationIgnored private var keys: [String: String] = [:]

    // MARK: - Functions

    /// The store's key for a section.
    func key(folder: URL, courseCode: String, sectionNumber: Int) -> String {
        let asked: String = "\(folder.path)\n\(courseCode)\n\(sectionNumber)"
        if let known = keys[asked] {
            return known
        }
        let made: String = SectionRuns.key(folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber)
        keys[asked] = made
        return made
    }

    /// A run printed a marker: something reading the records should read them.
    func noteAMarkerArrived() {
        markersArrived += 1
    }

    /// Plantoir published or hid pages, or took that back: a link on a page
    /// now hidden is no longer a problem, without a build (#1222).
    func noteThePagesChanged() {
        markersArrived += 1
    }

    /// Reads every section of `course` again: one section's record decides
    /// another's rows (`rowState`), so a course is read whole.
    func reload(folder: URL, course: Course) {
        if !courseFolderCanBeSeen(course) {
            return
        }
        for sectionNumber in course.sectionNumbers {
            let url: URL = SectionProblemsRecord.url(courseFolder: course.directoryURL, sectionNumber: sectionNumber)
            let read: SectionProblemsRecord? = SectionProblemsRecord.read(url)
            let sectionKey: String = key(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
            // The website check's rows join the build's (#1233).
            let written: SectionProblemsRecord? = joinedWithTheCheck(
                read, folder: folder, course: course, sectionNumber: sectionNumber
            )
            var shown: SectionProblemsRecord?
            if let written {
                shown = SectionProblemsRules.withoutPagesHiddenSince(written, forSection: sectionNumber) { (page: String) in
                    return SectionProblems.textOfPage(page, in: course)
                }
            }
            recordsAsWritten[sectionKey] = written
            if records[sectionKey] != shown {
                records[sectionKey] = shown
            }
            if let read {
                noteOnTheTrailOnce(read, folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
            }
            workOutWhatIsUnanswered(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        }
    }

    /// The build's record with what the last website check found
    /// (`websiteCheck.record.joinedWithTheBuild`).
    private func joinedWithTheCheck(
        _ build: SectionProblemsRecord?, folder: URL, course: Course, sectionNumber: Int
    ) -> SectionProblemsRecord? {
        let check: WebsiteCheckRecord? = WebsiteCheckRecord.read(
            WebsiteCheckRecord.url(courseFolder: course.directoryURL, sectionNumber: sectionNumber)
        )
        guard let check, !check.rows.isEmpty else {
            return build
        }
        let kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: acknowledgementFolder, forWorkingFolder: folder)
        let answered: Set<String> = kept.answered(courseCode: course.code, sectionNumber: sectionNumber)
        return WebsiteCheckRules.joined(
            build: build, check: check, buildWasAnswered: answered.contains(build?.alertKey ?? "")
        )
    }

    /// The text of the page at `place` in the course folder, as a row names it.
    private static func textOfPage(_ place: String, in course: Course) -> String? {
        return try? String(contentsOf: course.directoryURL.appendingPathComponent(place + ".md"), encoding: .utf8)
    }

    /// Whether the course's folder is there to be read. A folder that is not
    /// says nothing about its sections, so the band keeps the lines it shows
    /// (#1068, ruling 225.5) rather than losing them to a drive that has gone.
    private func courseFolderCanBeSeen(_ course: Course) -> Bool {
        return FileManager.default.fileExists(atPath: course.directoryURL.path)
    }

    /// Reads every course's records.
    func reloadAll(folder: URL, courses: [Course]) {
        for course in courses {
            reload(folder: folder, course: course)
        }
    }

    /// A section's record, when it has one.
    func record(folder: URL, courseCode: String, sectionNumber: Int) -> SectionProblemsRecord? {
        return records[key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)]
    }

    /// The records of the course's OTHER sections.
    func otherRecords(folder: URL, course: Course, sectionNumber: Int) -> [SectionProblemsRecord] {
        var others: [SectionProblemsRecord] = []
        for other in course.sectionNumbers where other != sectionNumber {
            if let found = record(folder: folder, courseCode: course.code, sectionNumber: other) {
                others.append(found)
            }
        }
        return others
    }

    /// Whether the section's sidebar row wears the warning.
    func hasProblems(folder: URL, courseCode: String, sectionNumber: Int) -> Bool {
        return SectionProblemsRules.markerShows(record(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber))
    }

    /// How many new problems nobody has answered. Memory only.
    func unansweredCount(folder: URL, courseCode: String, sectionNumber: Int) -> Int {
        return unanswered[key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)]?.count ?? 0
    }

    /// How many hidden pages the band says are linked to. Memory only.
    func hiddenPagesCount(folder: URL, courseCode: String, sectionNumber: Int) -> Int {
        return hiddenPagesLinked[key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)] ?? 0
    }

    /// Reads what the band says about links to hidden pages: two small files,
    /// read when one can have changed and never while a view is drawn
    /// (`linksChecklist.offeredWhen.whenItIsRead`).
    func reloadTheHiddenPages(folder: URL, course: Course, sectionNumber: Int) {
        if !courseFolderCanBeSeen(course) {
            return
        }
        let offer: LinksChecklistOffer? = LinksChecklistOffer.read(
            courseDirectory: course.directoryURL, section: sectionNumber
        )?.offer
        let answered: LinksChecklistAnswered? = LinksChecklistAnswered.read(
            courseDirectory: course.directoryURL, section: sectionNumber
        )
        let count: Int = LinksChecklistGate.bandCount(
            offer: offer, answered: answered, isKeptForReference: course.isKeptForReference
        )
        let sectionKey: String = key(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        let counted: Int? = count == 0 ? nil : count
        if hiddenPagesLinked[sectionKey] != counted {
            hiddenPagesLinked[sectionKey] = counted
        }
    }

    /// Works out what the band counts for a record just read, and keeps what
    /// the answers cover in step with it: the count is of the rows shown, and
    /// an answer covers every row the build wrote.
    private func workOutWhatIsUnanswered(folder: URL, courseCode: String, sectionNumber: Int) {
        let sectionKey: String = key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
        guard let record = records[sectionKey], let asWritten = recordsAsWritten[sectionKey] else {
            if unanswered[sectionKey] != nil {
                unanswered[sectionKey] = nil
            }
            return
        }
        var kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: acknowledgementFolder, forWorkingFolder: folder)
        let answered: Set<String> = kept.answered(courseCode: courseCode, sectionNumber: sectionNumber)
        let seen: Set<String> = kept.seen(courseCode: courseCode, sectionNumber: sectionNumber)
        let waiting: [String] = SectionProblemsRules.unansweredIDs(record, answered: answered, seen: seen)
        let seenNow: Set<String> = SectionProblemsRules.seenIDs(afterReading: asWritten, answered: answered, seen: seen)
        if seenNow != seen {
            kept.remember(seen: seenNow, courseCode: courseCode, sectionNumber: sectionNumber)
            kept.write(in: acknowledgementFolder, forWorkingFolder: folder)
        }
        if unanswered[sectionKey] != waiting {
            unanswered[sectionKey] = waiting
        }
    }

    /// The teacher answered the band's line, with Show or Dismiss: remembered,
    /// so these problems are not new again, and written on the trail.
    func answer(with answer: String, folder: URL, courseCode: String, sectionNumber: Int) {
        guard let record = record(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber) else {
            return
        }
        var kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: acknowledgementFolder, forWorkingFolder: folder)
        kept.remember(answered: record.alertKey, courseCode: courseCode, sectionNumber: sectionNumber)
        // The build's own key too, so its problems are not new again when the
        // website check's have gone (`websiteCheck.record`).
        if let buildKey = WebsiteCheckRules.buildKey(ofJoined: record.alertKey) {
            kept.remember(answered: buildKey, courseCode: courseCode, sectionNumber: sectionNumber)
        }
        kept.write(in: acknowledgementFolder, forWorkingFolder: folder)
        workOutWhatIsUnanswered(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
        ActivityTrail.note(.problemsChanged, SectionProblemsRules.answerLine(answer), course: courseCode, section: sectionNumber)
    }

    /// Whether VoiceOver should be told `sentence`: once for a line, until it
    /// goes or its words change. Nil says the line is not showing.
    func isNewToVoiceOver(_ sentence: String?, line: String, folder: URL, courseCode: String, sectionNumber: Int) -> Bool {
        let lineKey: String = key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber) + "\n" + line
        if announced[lineKey] == sentence {
            return false
        }
        announced[lineKey] = sentence
        return sentence != nil
    }

    /// Says `sentence` to VoiceOver when it is new to it.
    func announceOnce(_ sentence: String?, line: String, folder: URL, courseCode: String, sectionNumber: Int) {
        let isNew: Bool = isNewToVoiceOver(
            sentence, line: line, folder: folder, courseCode: courseCode, sectionNumber: sectionNumber
        )
        if isNew, let sentence {
            announce(sentence)
        }
    }

    static func tellVoiceOver(_ sentence: String) {
        AccessibilityNotification.Announcement(sentence).post()
    }

    /// The tab a section shows, as far as this store can say: Problems only
    /// while it has rows. The section's page asks `SectionTabs.showing` with
    /// every tab its bar holds, Coverage included (#793).
    func tab(folder: URL, courseCode: String, sectionNumber: Int) -> Tab {
        let chosen: Tab = chosenTab(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
        if chosen == .problems && !hasProblems(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber) {
            return .website
        }
        return chosen
    }

    /// The tab the teacher last chose for a section, Website until then.
    func chosenTab(folder: URL, courseCode: String, sectionNumber: Int) -> Tab {
        return tabs[key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)] ?? .website
    }

    func show(_ tab: Tab, folder: URL, courseCode: String, sectionNumber: Int) {
        tabs[key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)] = tab
    }

    /// Whether a row is ticked. Ticked means included.
    func isTicked(_ rowID: String, folder: URL, courseCode: String, sectionNumber: Int) -> Bool {
        let sectionKey: String = key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
        return !(unticked[sectionKey]?.contains(rowID) ?? false)
    }

    func setTicked(_ ticked: Bool, rowID: String, folder: URL, courseCode: String, sectionNumber: Int) {
        let sectionKey: String = key(folder: folder, courseCode: courseCode, sectionNumber: sectionNumber)
        var set: Set<String> = unticked[sectionKey] ?? []
        if ticked {
            set.remove(rowID)
        } else {
            set.insert(rowID)
        }
        unticked[sectionKey] = set
    }

    /// One "problems changed" line per alertKey whose set changed, the first
    /// time this app reads it — from a run it watched or later — and never
    /// again after a relaunch (the key is remembered beside the answers).
    func noteOnTheTrailOnce(_ record: SectionProblemsRecord, folder: URL, courseCode: String, sectionNumber: Int) {
        if !record.setChanged {
            return
        }
        var kept: ProblemsAcknowledgements = ProblemsAcknowledgements.read(in: acknowledgementFolder, forWorkingFolder: folder)
        if kept.noted(courseCode: courseCode, sectionNumber: sectionNumber).contains(record.alertKey) {
            return
        }
        kept.remember(noted: record.alertKey, courseCode: courseCode, sectionNumber: sectionNumber)
        kept.write(in: acknowledgementFolder, forWorkingFolder: folder)
        ActivityTrail.note(.problemsChanged, SectionProblemsRules.trailLine(for: record), course: courseCode, section: sectionNumber)
    }

    /// Starts from nothing — for tests.
    func reset() {
        records = [:]
        recordsAsWritten = [:]
        unanswered = [:]
        hiddenPagesLinked = [:]
        announced = [:]
        announce = SectionProblems.tellVoiceOver
        tabs = [:]
        unticked = [:]
        keys = [:]
    }
}

/// What a teacher has answered about each section's problems, and which
/// changes are already on the trail — one small file per working folder,
/// under the app's own Application Support beside `toolchain-index`
/// (`sectionProblems.band`; plan review, HIGH 2). Never in the record,
/// which the build rewrites, and never in the teacher's folder.
nonisolated struct ProblemsAcknowledgements: Equatable, Sendable {

    // MARK: - Stored properties

    /// How many keys of each list are kept per section.
    static let kept: Int = 20

    /// `"<course lowercased>/<section>"` → the alert keys answered.
    var answeredKeys: [String: [String]] = [:]

    /// The same → the alert keys already on the trail.
    var notedKeys: [String: [String]] = [:]

    /// The same → the ids of the problems an answer has covered, among those
    /// the section still has.
    var seenIDs: [String: [String]] = [:]

    // MARK: - Functions

    static func folder(inHomeFolder homeFolder: URL = RealHome.forFiles) -> URL {
        return homeFolder
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("problems-acknowledged", isDirectory: true)
    }

    /// One working folder's file, named by the eight characters its builds
    /// folder and its index are (`BuildOutputLocation.folderIdentifier`).
    static func url(in folder: URL, forWorkingFolder workingFolderURL: URL) -> URL {
        let identifier: String = BuildOutputLocation.folderIdentifier(forWorkingFolder: workingFolderURL.path)
        return folder.appendingPathComponent(identifier + ".json")
    }

    static func sectionKey(courseCode: String, sectionNumber: Int) -> String {
        return "\(courseCode.lowercased())/\(sectionNumber)"
    }

    static func read(in folder: URL, forWorkingFolder workingFolderURL: URL) -> ProblemsAcknowledgements {
        var read: ProblemsAcknowledgements = ProblemsAcknowledgements()
        guard let data = try? Data(contentsOf: url(in: folder, forWorkingFolder: workingFolderURL)),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let sections = object["sections"] as? [String: Any] else {
            return read
        }
        for (name, value) in sections {
            guard let entry = value as? [String: Any] else {
                continue
            }
            read.answeredKeys[name] = (entry["answered"] as? [String]) ?? []
            read.notedKeys[name] = (entry["noted"] as? [String]) ?? []
            read.seenIDs[name] = (entry["seen"] as? [String]) ?? []
        }
        return read
    }

    func answered(courseCode: String, sectionNumber: Int) -> Set<String> {
        return Set(answeredKeys[ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)] ?? [])
    }

    func noted(courseCode: String, sectionNumber: Int) -> Set<String> {
        return Set(notedKeys[ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)] ?? [])
    }

    func seen(courseCode: String, sectionNumber: Int) -> Set<String> {
        return Set(seenIDs[ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)] ?? [])
    }

    mutating func remember(seen ids: Set<String>, courseCode: String, sectionNumber: Int) {
        let name: String = ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)
        seenIDs[name] = ids.sorted()
    }

    mutating func remember(answered alertKey: String, courseCode: String, sectionNumber: Int) {
        let name: String = ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)
        answeredKeys[name] = ProblemsAcknowledgements.adding(alertKey, to: answeredKeys[name] ?? [])
    }

    mutating func remember(noted alertKey: String, courseCode: String, sectionNumber: Int) {
        let name: String = ProblemsAcknowledgements.sectionKey(courseCode: courseCode, sectionNumber: sectionNumber)
        notedKeys[name] = ProblemsAcknowledgements.adding(alertKey, to: notedKeys[name] ?? [])
    }

    /// `list` with `key` last, at most `kept` long, oldest dropped.
    static func adding(_ key: String, to list: [String]) -> [String] {
        var kept: [String] = []
        for existing in list where existing != key {
            kept.append(existing)
        }
        kept.append(key)
        while kept.count > ProblemsAcknowledgements.kept {
            kept.removeFirst()
        }
        return kept
    }

    /// Written whole and atomically; a file that cannot be written costs at
    /// most one line shown again.
    func write(in folder: URL, forWorkingFolder workingFolderURL: URL) {
        var sections: [String: Any] = [:]
        var names: Set<String> = Set(answeredKeys.keys)
        for name in notedKeys.keys {
            names.insert(name)
        }
        for name in seenIDs.keys {
            names.insert(name)
        }
        for name in names {
            sections[name] = [
                "answered": answeredKeys[name] ?? [],
                "noted": notedKeys[name] ?? [],
                "seen": seenIDs[name] ?? []
            ]
        }
        let object: [String: Any] = ["version": 1, "sections": sections]
        guard let data = try? JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys]) else {
            return
        }
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        try? data.write(to: ProblemsAcknowledgements.url(in: folder, forWorkingFolder: workingFolderURL), options: .atomic)
    }
}
