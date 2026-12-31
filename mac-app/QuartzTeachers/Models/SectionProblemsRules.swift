import Foundation

/// What a row of a section's Problems record says, whether the section's
/// sidebar row is marked, and when the alert is raised — as pure functions
/// (#717). Each is `contracts/shared-rules.json` → `sectionProblems`
/// (`rowState`, `sectionMarker`, `alert`), whose cases
/// `SectionProblemsTests` runs here and Windows owes.
nonisolated enum SectionProblemsRules {

    /// What a row is showing.
    enum RowState: String, Equatable, Sendable {

        /// Found by this section's last build.
        case current

        /// Shown gone by a later build of ANOTHER section that shares the
        /// page — still this section's problem until its own next build,
        /// because its deployed site still carries the page (ruling 11).
        case fixedInTheSource
    }

    // MARK: - Stored properties

    /// `sectionProblems.rowState.clearsAcrossSections`: the kinds that
    /// depend on the page alone. Retyped and pinned by `SectionProblemsTests`.
    static let clearsAcrossSections: Set<String> = [
        "pageSettingsUnreadable",
        "printPdfNotFound",
        "figuresCouldNotBeDrawn",
        "swiftCouldNotBePrepared",
        "quizzesNotReady",
        "runnableCodeShownAsPlainCode",
        "quizzesReadDifferently",
        "geogebraSketchesNotReady",
        "phetSimulationsNotReady",
        "musicTunesNotRight",
        "modelsNotReady",
        "circuitsNotReady",
    ]

    /// `sectionProblems.rowState.notAboutThePage`: reasons that say something
    /// about the machine, not the page.
    static let notAboutThePage: [String: Set<String>] = [
        "figuresCouldNotBeDrawn": ["tookTooLong", "engineMissing", "graphEngineMissing", "drawingEnded"],
        "swiftCouldNotBePrepared": ["notCompiled", "notDownloaded", "noRoom"],
        "geogebraSketchesNotReady": ["materialCouldNotBeFetched", "engineMissing"],
        "musicTunesNotRight": ["engineMissing", "drawingStopped"],
        "modelsNotReady": ["viewerMissing"],
        "circuitsNotReady": ["engineMissing"],
    ]

    /// The kinds only the site says (`sectionProblems.kinds` → `from: site`).
    static let saidByTheSite: Set<String> = [
        "runnableCodeShownAsPlainCode",
        "quizzesReadDifferently",
    ]

    /// `sectionProblems.hiddenSince.kinds`: the kinds that are no problem on a
    /// page students cannot see. Pinned by `SectionProblemsTests`.
    static let goesWhenItsPageIsHidden: Set<String> = [
        "linksIntoHiddenPages",
    ]

    // MARK: - Functions

    /// `sectionProblems.hiddenSince`: `record` without the links on pages
    /// hidden from the section since the build (#1222). `textOfPage` is asked
    /// for a page by its place in the course folder, once each, and only for
    /// a row that could go; nil is a page that cannot be read, which keeps
    /// its row.
    static func withoutPagesHiddenSince(
        _ record: SectionProblemsRecord, forSection sectionNumber: Int, textOfPage: (String) -> String?
    ) -> SectionProblemsRecord {
        var hiddenByPage: [String: Bool] = [:]
        var listed: [SectionProblemRow] = []
        for row in record.rows {
            if !goesWhenItsPageIsHidden.contains(row.kind) || row.page.isEmpty {
                listed.append(row)
                continue
            }
            if hiddenByPage[row.page] == nil {
                var isHidden: Bool = false
                if let text = textOfPage(row.page) {
                    isHidden = PageVisibilityReader.answer(in: text, forSection: sectionNumber) == .hidden
                }
                hiddenByPage[row.page] = isHidden
            }
            if hiddenByPage[row.page] != true {
                listed.append(row)
            }
        }
        return record.listing(listed)
    }

    /// A row of `record`, given the records of the course's OTHER sections
    /// (`sectionProblems.rowState.rule`).
    static func state(
        of row: SectionProblemRow,
        in record: SectionProblemsRecord,
        others: [SectionProblemsRecord]
    ) -> RowState {
        if !clearsAcrossSections.contains(row.kind) {
            return .current
        }
        if let machineReasons = notAboutThePage[row.kind], machineReasons.contains(row.reason) {
            return .current
        }
        if row.page.isEmpty {
            return .current
        }
        guard let builtHere = record.builtAt else {
            return .current
        }
        // The LATEST other record that shows the page decides, never any
        // clean one (implementation review L1): a section clean at ten
        // proves nothing once another has broken the page again at eleven.
        guard let latest = latestShowing(row.page, among: others) else {
            return .current
        }
        if fixesThePage(latest, of: row, builtAfter: builtHere) {
            return .fixedInTheSource
        }
        return .current
    }

    /// Of `others`, the latest record whose pages include `page`.
    static func latestShowing(_ page: String, among others: [SectionProblemsRecord]) -> SectionProblemsRecord? {
        var latest: SectionProblemsRecord?
        for other in others {
            guard let builtThere = other.builtAt, other.pagesShown.contains(page) else {
                continue
            }
            if let current = latest, let currentTime = current.builtAt, currentTime >= builtThere {
                continue
            }
            latest = other
        }
        return latest
    }

    /// Whether that record shows `row`'s page with no problem of its kind,
    /// and is later than this one.
    static func fixesThePage(
        _ other: SectionProblemsRecord,
        of row: SectionProblemRow,
        builtAfter builtHere: Date
    ) -> Bool {
        guard let builtThere = other.builtAt, builtThere > builtHere else {
            return false
        }
        if !other.pagesShown.contains(row.page) {
            return false
        }
        if saidByTheSite.contains(row.kind) && !other.siteSaidComplete {
            return false
        }
        for otherRow in other.rows {
            if otherRow.kind == row.kind && otherRow.page == row.page {
                return false
            }
        }
        return true
    }

    /// `sectionProblems.sectionMarker`: THIS section's own record has a row,
    /// in either state.
    static func markerShows(_ record: SectionProblemsRecord?) -> Bool {
        guard let record else {
            return false
        }
        return !record.rows.isEmpty
    }

    /// `sectionProblems.band`: the problems nobody has answered, by id, in the
    /// record's order. An answered record has none. Otherwise a row counts
    /// until an answer covered it (`seen`), whichever build found it, and a
    /// row this build found new counts whatever was answered before.
    static func unansweredIDs(_ record: SectionProblemsRecord, answered: Set<String>, seen: Set<String>) -> [String] {
        if answered.contains(record.alertKey) {
            return []
        }
        var found: [String] = []
        for row in record.rows {
            if !seen.contains(row.id) || record.newIDs.contains(row.id) {
                found.append(row.id)
            }
        }
        return found
    }

    /// What an answer covers once `record` has been read: every row of an
    /// answered record; else what was covered before, without the rows that
    /// have gone and the ones this build found new.
    static func seenIDs(afterReading record: SectionProblemsRecord, answered: Set<String>, seen: Set<String>) -> Set<String> {
        let recordIsAnswered: Bool = answered.contains(record.alertKey)
        var kept: Set<String> = []
        for row in record.rows {
            if recordIsAnswered || (seen.contains(row.id) && !record.newIDs.contains(row.id)) {
                kept.insert(row.id)
            }
        }
        return kept
    }

    /// The trail's line for a record whose set changed (`activityTrail.
    /// mustRecord` → "problems changed"): counts and kinds, never a page.
    static func trailLine(for record: SectionProblemsRecord) -> String {
        let occasion: String = record.occasion == "deploy" ? "deploy" : "preview"
        return "the \(occasion) found \(record.newIDs.count) new and \(record.goneIDs.count) fewer problems "
            + "(new: \(kindsNamed(in: record.newIDs)); gone: \(kindsNamed(in: record.goneIDs)))"
    }

    /// The answer's line, beside it.
    static func answerLine(_ answer: String) -> String {
        return "answered the line about new problems: \(answer)"
    }

    /// Each kind among `ids` once, in the order first met; "none" for none.
    static func kindsNamed(in ids: [String]) -> String {
        var kinds: [String] = []
        for id in ids {
            let kind: String = SectionProblemsRecord.kind(ofID: id)
            if !kinds.contains(kind) {
                kinds.append(kind)
            }
        }
        if kinds.isEmpty {
            return "none"
        }
        return kinds.joined(separator: ", ")
    }
}
