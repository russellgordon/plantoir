import Foundation

/// Why a build could not set up a site's diagrams (#566, ruling 232.1).
///
/// The build tells the teacher in its own output what students will see, and
/// prints the computer's reason on one hidden `PLANTOIR_DIAGRAMS: {json}` line
/// (`contracts/shared-rules.json` → `mermaidDiagrams.marker`). This reads that
/// line from the two places `KeptByUndoLeftOffReport` reads its own, the
/// console of a run the app started and a scheduled deploy's own log, and
/// writes it on the activity trail, so that a problem report has the reason.
struct DiagramsNotSetUpReport: Equatable {

    // MARK: - Stored properties

    let course: String
    let section: Int
    let what: What
    let reason: String

    /// `mermaidDiagrams.marker.prefix`.
    nonisolated static let markerPrefix: String = "PLANTOIR_DIAGRAMS:"

    // MARK: - Computed properties

    /// `mermaidDiagrams.marker.trail.line`, after the course and section,
    /// which `ActivityTrail` puts in front.
    nonisolated var trailSentence: String {
        return "\(what.words): \(reason)"
    }

    // MARK: - Initializer

    nonisolated init(course: String, section: Int, what: What, reason: String) {
        self.course = course
        self.section = section
        self.what = what
        self.reason = reason
    }

    // MARK: - Functions

    /// Every report in a stretch of output, read from the prefix onward. A
    /// line cut short, or one that names nothing this app knows, reports
    /// nothing.
    nonisolated static func reports(in text: String) -> [DiagramsNotSetUpReport] {
        var found: [DiagramsNotSetUpReport] = []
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
                  let whatName = object["what"] as? String,
                  let what = What(rawValue: whatName),
                  let reason = object["reason"] as? String else {
                continue
            }
            found.append(DiagramsNotSetUpReport(course: course, section: section, what: what, reason: reason))
        }
        return found
    }

    /// Writes each report in the text on the trail.
    nonisolated static func noteOnTheTrail(from text: String) {
        for report in reports(in: text) {
            ActivityTrail.note(
                .diagramsCouldNotBeSetUp, report.trailSentence,
                course: report.course, section: report.section
            )
        }
    }
}

extension DiagramsNotSetUpReport {

    /// What the build could not do: the keys of `mermaidDiagrams.marker.what`.
    nonisolated enum What: String, CaseIterable {
        case notChecked
        case notCopied
        case notServed

        // MARK: - Computed properties

        /// `mermaidDiagrams.marker.trail.whatWords`.
        nonisolated var words: String {
            switch self {
            case .notChecked:
                return "the build could not look through the pages for diagrams"
            case .notCopied:
                return "the build could not put what draws diagrams on the website"
            case .notServed:
                return "the build left the diagrams coming from another website"
            }
        }
    }
}
