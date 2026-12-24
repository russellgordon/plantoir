import Foundation

/// How many files and folders kept by Undo a build left off the website, a
/// folder as one (#1068, rulings 211.11 and 218.1: a page or folder whose name
/// ends in "(kept by Undo)" is never put on one).
///
/// The build prints one `PLANTOIR_KEPT_BY_UNDO: {json}` line
/// (`contracts/shared-rules.json` → `keptByUndoOffTheWebsite.marker`), which
/// carries a count and never a name. This reads it from the two places
/// `HowITeachKeptOffReport` reads its own: the console of a run the app
/// started, and a scheduled deploy's own log. The line is machinery, so the
/// console a teacher reads leaves it out; the build prints a plain sentence
/// beside it.
struct KeptByUndoLeftOffReport: Equatable {

    // MARK: - Stored properties

    let course: String
    let section: Int
    let count: Int

    /// `keptByUndoOffTheWebsite.marker.prefix`.
    nonisolated static let markerPrefix: String = "PLANTOIR_KEPT_BY_UNDO:"

    // MARK: - Computed properties

    /// `keptByUndoOffTheWebsite.trailLine`.
    nonisolated var trailSentence: String {
        let noun: String = count == 1 ? "page or folder" : "pages or folders"
        return "the build left \(count) \(noun) kept by Undo off the website"
    }

    // MARK: - Initializer

    nonisolated init(course: String, section: Int, count: Int) {
        self.course = course
        self.section = section
        self.count = count
    }

    // MARK: - Functions

    /// Every report in a stretch of output, read from the prefix onward. A
    /// line cut short, or one that counts nothing, reports nothing.
    nonisolated static func reports(in text: String) -> [KeptByUndoLeftOffReport] {
        var found: [KeptByUndoLeftOffReport] = []
        for line in SiteHealthFinding.linesOf(text) {
            guard let prefixRange = line.range(of: markerPrefix) else {
                continue
            }
            let payload: String = String(line[prefixRange.upperBound...])
                .trimmingCharacters(in: .whitespacesAndNewlines)
            guard let data = payload.data(using: .utf8),
                  let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let course = object["course"] as? String,
                  let section = object["section"] as? Int,
                  let count = object["count"] as? Int,
                  count > 0 else {
                continue
            }
            found.append(KeptByUndoLeftOffReport(course: course, section: section, count: count))
        }
        return found
    }

    /// Writes each report in the text on the trail.
    nonisolated static func noteOnTheTrail(from text: String) {
        for report in reports(in: text) {
            ActivityTrail.note(
                .pagesKeptByUndoLeftOff, report.trailSentence,
                course: report.course, section: report.section
            )
        }
    }
}
