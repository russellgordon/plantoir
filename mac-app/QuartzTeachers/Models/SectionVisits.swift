import Foundation
import Observation

/// Which deploy of each section a teacher has already seen (#1089), so the
/// checkmark on its row stays until they go there, or leave when they were
/// already there: `sidebarRowMarks.seen`.
///
/// What is kept is the deploy's OWN time, never the time of the visit: a
/// stamp written by a computer whose clock is ahead is still seen once
/// looked at. Kept in the preferences, for each folder, course and section.
@MainActor
@Observable
final class SectionVisits {

    // MARK: - Stored properties

    /// The app's own. Under the unit tests it keeps nothing, so a test that
    /// selects a section never writes the teacher's preferences.
    static let shared: SectionVisits = SectionVisits(
        defaults: RealHome.isInsideTestBundle ? nil : PlantoirDefaults.shared
    )

    static let seenDeploysKey: String = "sidebarSeenDeploys"
    static let keptSinceKey: String = "sidebarSeenDeploysKeptSince"

    /// The latest deploy seen, by `SectionRuns.key`.
    private(set) var seenDeploys: [String: Date] = [:]

    /// When these times were first kept on this computer: a deploy before
    /// then is not news.
    let keptSince: Date

    @ObservationIgnored private let defaults: UserDefaults?

    // MARK: - Initializer

    init(defaults: UserDefaults?, now: Date = Date()) {
        self.defaults = defaults
        if let since = defaults?.object(forKey: SectionVisits.keptSinceKey) as? Date {
            keptSince = since
        } else {
            keptSince = now
            defaults?.set(now, forKey: SectionVisits.keptSinceKey)
        }
        if let saved = defaults?.dictionary(forKey: SectionVisits.seenDeploysKey) as? [String: Date] {
            seenDeploys = saved
        }
    }

    // MARK: - Functions

    /// The latest deploy of the section that is not news.
    func seenDeploy(folder: URL, courseCode: String, sectionNumber: Int) -> Date {
        let key: String = SectionRuns.key(
            folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber
        )
        guard let seen = seenDeploys[key], seen > keptSince else {
            return keptSince
        }
        return seen
    }

    /// A teacher has gone to the section, or left it: its last deploy is
    /// seen.
    func noteSeen(folder: URL, course: Course, sectionNumber: Int) {
        guard let stamp = SectionPublishState.stamp(
            courseDirectory: course.directoryURL, sectionNumber: sectionNumber
        ) else {
            return
        }
        let seenAlready: Date = seenDeploy(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        if stamp.publishedAt <= seenAlready {
            return
        }
        let key: String = SectionRuns.key(
            folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
        )
        seenDeploys[key] = stamp.publishedAt
        save()
    }

    /// A renamed course keeps what was seen of its sections. The old code's
    /// times stay too, for an Undo of the rename.
    func followRename(folder: URL, from oldCode: String, to newCode: String, sectionNumbers: [Int]) {
        for sectionNumber in sectionNumbers {
            let oldKey: String = SectionRuns.key(
                folderPath: folder.path, courseCode: oldCode, sectionNumber: sectionNumber
            )
            let newKey: String = SectionRuns.key(
                folderPath: folder.path, courseCode: newCode, sectionNumber: sectionNumber
            )
            seenDeploys[newKey] = seenDeploys[oldKey]
        }
        save()
    }

    private func save() {
        defaults?.set(seenDeploys, forKey: SectionVisits.seenDeploysKey)
    }
}
