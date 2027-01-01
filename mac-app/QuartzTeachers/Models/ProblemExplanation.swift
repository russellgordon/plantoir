import Foundation

/// The explanation of one problem under the list on a section's Problems tab
/// (#1235, rulings 306 and 313.4): what went wrong, where it is, a paragraph
/// each for the likely cause and what to do, and when it was last found.
///
/// The words are the row's own parts (`contracts/shared-rules.json` →
/// `sectionProblems.problemParts`), filled by whoever wrote the row. Nothing
/// is filled here.
nonisolated struct ProblemExplanation: Equatable, Sendable {

    // MARK: - Stored properties

    /// The sentence in bold.
    let whatWentWrong: String

    /// The grey line under it: the page, and where on it.
    let place: String

    /// The likely cause, when there is one, then what to do.
    let paragraphs: [String]

    /// The last line, or nil when the record has no time for it.
    let lastFound: String?

    // MARK: - Computed properties

    /// What Edit ▸ Copy copies (`problemParts.copied`).
    var copied: String {
        var pieces: [String] = [place, whatWentWrong]
        pieces.append(contentsOf: paragraphs)
        return pieces.joined(separator: "\n\n")
    }

    // MARK: - Initializer

    /// `page` is what the Page column says of the row, and `lastSeen` the
    /// time it was last found, as the First found column writes times.
    init(of row: SectionProblemRow, page: String, lastSeen: String) {
        lastFound = lastSeen.isEmpty ? nil : SectionProblemsWording.lastFound(when: lastSeen)
        if !row.hasParts {
            // Written by an earlier Plantoir, until the next preview or deploy.
            whatWentWrong = row.sentence
            place = page
            paragraphs = row.detail.isEmpty ? [] : [row.detail]
            return
        }
        whatWentWrong = row.whatWentWrong
        place = row.place
        var explained: [String] = []
        if let likelyCause = row.likelyCause {
            explained.append(likelyCause)
        }
        explained.append(row.whatToDo)
        paragraphs = explained
    }
}
