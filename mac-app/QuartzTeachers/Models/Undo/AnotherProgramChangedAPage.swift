import Foundation

/// What a teacher reads, once, when another program saved a page at the moment
/// Plantoir did (#1068; rulings 223.7, 223.9, 224.G1 and 224.G2): the page's
/// name, and a button that shows it in the Finder. Versions of two or more
/// pages are a table. `shared-rules.json` →
/// `undo.savesOfSeveralPages.whenAnotherProgramChangedAPage`.
nonisolated struct AnotherProgramChangedAPage: Equatable, Sendable, Identifiable {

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

        /// `severalVersionsKept`: the sentence, and the table's heading.
        static let keptBesideYours: String = "The pages as the other program saved them are kept beside yours."
        static let alsoKeptColumn: String = "Also kept"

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

        static func severalChanged(_ count: Int) -> String {
            return "Another program changed \(count) pages at the same moment."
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

    /// How many pages they are versions of: one page may have two.
    let pagesChanged: Int

    // MARK: - Computed properties

    /// The files it tells of, which no other telling has.
    var id: [URL] {
        return filesToShow
    }

    /// Versions of two or more pages: a table, not an alert (ruling 224.G1).
    var isSaidInATable: Bool {
        return moment == .afterAButton && pagesChanged > 1
    }

    /// The table's rows: each version by its own name, in the Finder's order.
    var tableRows: [PageListRow] {
        guard isSaidInATable else {
            return []
        }
        var names: [String] = []
        for version in versionsKept {
            names.append(version.deletingPathExtension().lastPathComponent)
        }
        names.sort { (first: String, second: String) -> Bool in
            return first.localizedStandardCompare(second) == .orderedAscending
        }
        var rows: [PageListRow] = []
        for name in names {
            rows.append(PageListRow(position: rows.count, page: name))
        }
        return rows
    }

    var title: String {
        if isSaidInATable {
            return Wording.severalChanged(pagesChanged)
        }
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

    init(moment: Moment, page: String, pageURL: URL, versionsKept: [URL], pagesChanged: Int = 1) {
        self.moment = moment
        self.page = page
        self.pageURL = pageURL
        self.versionsKept = versionsKept
        self.pagesChanged = pagesChanged
    }

    /// One page alone, published or hidden while another program saved it.
    init(_ race: UndoRaceOnOnePage, publishes: Bool) {
        self.init(
            moment: publishes ? .asItWasPublished : .asItWasHidden,
            page: race.page, pageURL: race.pageURL, versionsKept: race.versionsKept
        )
    }

    /// What a button that worked has to tell; nil when no version of a page
    /// was kept.
    init?(keptAfterAButton kept: [UndoKeptVersion]) {
        var ofPages: [UndoKeptVersion] = []
        var versionsKept: [URL] = []
        var pages: Set<String> = []
        for version in kept where version.page != nil {
            ofPages.append(version)
            versionsKept.append(version.kept)
            pages.insert(version.relativePath)
        }
        guard let first = ofPages.first, let page = first.page else {
            return nil
        }
        self.init(
            moment: .afterAButton, page: page, pageURL: first.fileURL,
            versionsKept: versionsKept, pagesChanged: pages.count
        )
    }
}
