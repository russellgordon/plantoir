import Foundation

/// What a teacher reads, once, when another program saved a page at the moment
/// Plantoir did (#1068; rulings 223.7, 223.9 and 224.G2): the page's name, and
/// a button that shows it in the Finder. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenAnotherProgramChangedAPage`.
nonisolated struct AnotherProgramChangedAPage: Equatable, Sendable {

    // MARK: - Types

    enum Moment: Equatable, Sendable {

        /// One page alone, published or hidden: it was, and holds what
        /// Plantoir wrote.
        case asItWasPublished
        case asItWasHidden

        /// Put Everything Back or Finish has worked, and the other program's
        /// version was kept.
        case afterAButton
    }

    /// The words, retyped from the contract and pinned key by key
    /// (`AnotherProgramChangedAPageTests`). The rows' words are the front
    /// page's own (`FrontPageWording`).
    enum Wording {

        // MARK: - Stored properties

        static let openItInObsidian: String = "Open it in Obsidian to check it."
        static let showButton: String = "Show in Finder"
        static let okButton: String = "OK"

        // MARK: - Functions

        static func reachedAsPublished(_ page: String) -> String {
            return "Another change reached “\(page)” as it was published."
        }

        static func reachedAsHidden(_ page: String) -> String {
            return "Another change reached “\(page)” as it was hidden."
        }

        static func changedAtTheSameMoment(_ page: String) -> String {
            return "Another program changed “\(page)” at the same moment."
        }
    }

    // MARK: - Stored properties

    let moment: Moment

    /// The page as Obsidian shows it.
    let page: String
    let pageURL: URL

    /// The other program's version, under a name the teacher can see. Empty
    /// when both programs saved the same thing.
    let versionsKept: [URL]

    // MARK: - Computed properties

    var title: String {
        switch moment {
        case .asItWasPublished:
            return Wording.reachedAsPublished(page)
        case .asItWasHidden:
            return Wording.reachedAsHidden(page)
        case .afterAButton:
            return Wording.changedAtTheSameMoment(page)
        }
    }

    /// What the alert says under the title, a paragraph each.
    var paragraphsUnderTheTitle: [String] {
        var paragraphs: [String] = []
        if moment != .afterAButton {
            paragraphs.append(Wording.openItInObsidian)
        }
        for row in rows {
            paragraphs.append("\(row.label): \(row.value)")
        }
        return paragraphs
    }

    /// The same facts for an assistant, which has no alert.
    var asSentences: String {
        var said: String = title
        if moment != .afterAButton {
            said += " " + Wording.openItInObsidian
        }
        for row in rows {
            said += " \(row.label): \(row.value)."
        }
        return said
    }

    /// What Show in Finder selects: the page published or hidden, with the
    /// version kept beside it, or after a button that version alone.
    var filesToShow: [URL] {
        if moment == .afterAButton {
            return versionsKept
        }
        return [pageURL] + versionsKept
    }

    private var rows: [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = []
        if moment != .afterAButton {
            rows.append(FactsQuestionRow(
                label: FrontPageWording.likelyCauseLabel, value: FrontPageWording.likelyCauseValue
            ))
        }
        for version in versionsKept {
            let name: String = version.deletingPathExtension().lastPathComponent
            rows.append(FactsQuestionRow(
                label: FrontPageWording.alsoKeptLabel, value: FrontPageWording.alsoKeptValue(kept: name)
            ))
        }
        return rows
    }

    // MARK: - Initializer

    init(moment: Moment, page: String, pageURL: URL, versionsKept: [URL]) {
        self.moment = moment
        self.page = page
        self.pageURL = pageURL
        self.versionsKept = versionsKept
    }

    /// One page alone, published or hidden while another program saved it.
    init(_ race: UndoRaceOnOnePage, publishes: Bool) {
        self.init(
            moment: publishes ? .asItWasPublished : .asItWasHidden,
            page: race.page, pageURL: race.pageURL, versionsKept: race.versionsKept
        )
    }

    /// Nil unless one version of one page was kept: more than one is ruling
    /// 224.G1's, a table of its own.
    init?(keptAfterAButton kept: [UndoKeptVersion]) {
        var ofPages: [UndoKeptVersion] = []
        for version in kept where version.page != nil {
            ofPages.append(version)
        }
        guard ofPages.count == 1, let only = ofPages.first, let page = only.page else {
            return nil
        }
        self.init(moment: .afterAButton, page: page, pageURL: only.fileURL, versionsKept: [only.kept])
    }
}
