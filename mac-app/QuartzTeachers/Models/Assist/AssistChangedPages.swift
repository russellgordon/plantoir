import Foundation

/// The pages an assistant's publish or hide changed, for the table under its
/// answer (#1001, ruling 304.11): every page is named, one in the sentence and
/// more than one in the table. `class-planning.json` →
/// `pagesAnAssistantChanged`.
nonisolated struct AssistChangedPages: Sendable, Equatable {

    // MARK: - Types

    /// One page. Known by its place in the table, never by its name: two
    /// pages in different folders can have one name.
    struct Row: Identifiable, Sendable, Equatable {

        // MARK: - Stored properties

        let position: Int
        let title: String
        let folder: String

        // MARK: - Computed properties

        var id: Int {
            return position
        }
    }

    /// A page as the change found it.
    struct Page: Sendable, Equatable {

        // MARK: - Stored properties

        let title: String
        let folder: String

        /// It changed because a page asked for links to it.
        let becauseLinked: Bool
    }

    // MARK: - Stored properties

    /// The most rows before the table scrolls inside itself: with more, it
    /// would be taller than the conversation in the smallest window.
    static let mostRowsShown: Int = 8

    let rows: [Row]

    // MARK: - Computed properties

    /// The rows to draw: none for one page, which the sentence names.
    var rowsToShow: [Row] {
        return rows.count > 1 ? rows : []
    }

    // MARK: - Initializer

    /// The pages asked for, then the ones links led to; each by name, as the
    /// Finder sorts names, and two of one name by folder.
    init(_ pages: [Page]) {
        let sorted: [Page] = pages.sorted { first, second in
            if first.becauseLinked != second.becauseLinked {
                return second.becauseLinked
            }
            let byName: ComparisonResult = first.title.localizedStandardCompare(second.title)
            if byName != .orderedSame {
                return byName == .orderedAscending
            }
            return first.folder.localizedStandardCompare(second.folder) == .orderedAscending
        }
        var rows: [Row] = []
        for page in sorted {
            rows.append(Row(position: rows.count, title: page.title, folder: page.folder))
        }
        self.rows = rows
    }

    // MARK: - Functions

    /// The answer's sentence: the one page by name, or how many.
    func sentence(publishing: Bool) -> String {
        if rows.count == 1 {
            let title: String = rows[0].title
            return publishing ? AssistWording.publishedThePage(title) : AssistWording.thePageIsNowHidden(title)
        }
        return publishing ? AssistWording.pagesArePublished(rows.count) : AssistWording.pagesAreNowHidden(rows.count)
    }

    /// The answer when a whole unit or a day's class was asked for: the one
    /// page by name, else that request's own sentence (ruling 321.1).
    func sentence(publishing: Bool, whenSeveral sentenceForSeveral: String) -> String {
        return rows.count == 1 ? sentence(publishing: publishing) : sentenceForSeveral
    }

    /// The pages of a plan that were written.
    static func pages(
        of changes: [AssistPublishChange], courseDirectoryURL: URL, courseCode: String
    ) -> [Page] {
        var pages: [Page] = []
        for change in changes {
            pages.append(Page(
                title: change.page.displayTitle,
                folder: StartOfYearPageNaming.folder(
                    of: change.page.fileURL, courseDirectoryURL: courseDirectoryURL, courseCode: courseCode
                ),
                becauseLinked: change.becauseLinked
            ))
        }
        return pages
    }
}
