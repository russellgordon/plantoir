import Foundation

/// A re-date's plan as rows (#1118), for Re-date Classes… and the last step
/// of Roll Over…; and Make Room for Classes… (#1151).
///
/// Built from the same `SectionReDatePlan` as the card's `describe()` and
/// never parsed back out of its text, as `AssistPlanTable` is. Every page
/// that would move has a row; the card stops at fifteen, the table does not.
nonisolated struct ReDateTable: Sendable, Equatable {

    // MARK: - Types

    /// What the last column says: why the page moves, or for Make Room, what
    /// changes about it besides its date.
    enum LastColumn: Sendable, Equatable {
        case why
        case whatChanges

        // MARK: - Computed properties

        var heading: String {
            switch self {
            case .why:
                return AssistWording.menuWhyColumn
            case .whatChanges:
                return AssistWording.menuPlanChangeColumn
            }
        }
    }

    /// One page that would change.
    struct Row: Identifiable, Sendable, Equatable {

        // MARK: - Stored properties

        /// Where the row comes when the table opens: by new date, and on one
        /// date the class, then the pages of the first day, then what the
        /// class brings.
        let position: Int

        let title: String

        /// Both dates as `CalendarDay.text` writes them, so sorting the text
        /// sorts the dates.
        let dateNow: String
        let newDate: String

        /// The last column's cell. Empty for a class that takes the next class
        /// date, and for a page that Make Room only moves.
        let why: String

        // MARK: - Computed properties

        var id: Int {
            return position
        }
    }

    // MARK: - Stored properties

    /// The sentences above the table. A re-date's last is the count of pages.
    let sentences: [String]

    let rows: [Row]

    /// The sentence under the table, or empty for none.
    let note: String

    var lastColumn: LastColumn = .why
}

extension SectionReDatePlan {

    // MARK: - Functions

    /// The plan as rows, or nil when no page would move.
    func tabulated(noun: ClassNoun) -> ReDateTable? {
        if changesNothing {
            return nil
        }
        var sentences: [String] = sentencesAboutTheDates(noun: noun)
        sentences.append(AssistWording.menuPagesWouldMove(moves.count))
        var rows: [ReDateTable.Row] = []
        for move in movesInTheTablesOrder() {
            rows.append(ReDateTable.Row(
                position: rows.count,
                title: move.title,
                dateNow: move.from?.text ?? AssistWording.menuNoDateNow,
                newDate: move.to.text,
                why: SectionReDatePlan.why(move, noun: noun)
            ))
        }
        return ReDateTable(sentences: sentences, rows: rows, note: SectionReDatePlan.curriculumPagesAreLeftAlone)
    }

    /// By new date; on one date, by kind, and then as the plan has them.
    /// `moves` itself is not reordered: `describe()` reads it.
    private func movesInTheTablesOrder() -> [ReDatedPage] {
        var numbered: [(place: Int, move: ReDatedPage)] = []
        for (place, move) in moves.enumerated() {
            numbered.append((place: place, move: move))
        }
        numbered.sort { first, second in
            if first.move.to != second.move.to {
                return first.move.to < second.move.to
            }
            let firstKind: Int = SectionReDatePlan.placeOnItsDay(first.move.reason)
            let secondKind: Int = SectionReDatePlan.placeOnItsDay(second.move.reason)
            if firstKind != secondKind {
                return firstKind < secondKind
            }
            return first.place < second.place
        }
        var ordered: [ReDatedPage] = []
        for entry in numbered {
            ordered.append(entry.move)
        }
        return ordered
    }

    private static func placeOnItsDay(_ reason: ReDatedPage.Reason) -> Int {
        switch reason {
        case .aClass:
            return 0
        case .yearRound:
            return 1
        case .broughtBy:
            return 2
        }
    }

    private static func why(_ move: ReDatedPage, noun: ClassNoun) -> String {
        switch move.reason {
        case .aClass:
            if move.unpublishes {
                return AssistWording.menuWhyItBecomesADraft(noun: noun)
            }
            return ""
        case .yearRound:
            let isKeyLinks: Bool = AssistSectionGraph.normalized(move.title)
                == AssistSectionGraph.normalized(AssistPublishPlanner.keyLinksTitle)
            if isKeyLinks {
                return AssistWording.menuWhyTheFirstDay(noun: noun)
            }
            return AssistWording.menuWhyKeyLinksPointsAtIt
        case .broughtBy(let classTitle):
            return AssistWording.menuWhyWithItsClass(classTitle)
        }
    }
}

extension ClassInsertionPlan {

    // MARK: - Types

    /// A page of the plan, before it has its place in the table.
    private struct ChangedPage {

        // MARK: - Stored properties

        let title: String
        let dateNow: String
        let newDate: CalendarDay?
        let whatChanges: String
    }

    // MARK: - Functions

    /// The plan as the menu's table (`class-planning.json` →
    /// `insertion.table`), or nil when nothing would change: one row for each
    /// page that would be added, renamed or given another day, under the name
    /// it has now.
    func tabulated(noun: ClassNoun) -> ReDateTable? {
        if changesNothing {
            return nil
        }
        var sentences: [String] = [AssistWording.wouldMakeRoom(
            count: added.count, at: positionTitle, course: courseCode, section: "\(sectionNumber)", noun: noun
        )]
        sentences.append(contentsOf: PlanProblem.sentences(plannedProblems, noun: noun))

        var rows: [ReDateTable.Row] = []
        for page in changedPagesInTheTablesOrder() {
            rows.append(ReDateTable.Row(
                position: rows.count,
                title: page.title,
                dateNow: page.dateNow,
                newDate: page.newDate?.text ?? AssistWording.menuNoDateNow,
                why: page.whatChanges
            ))
        }

        var links: String = ""
        if !renames.isEmpty && linksToRewrite > 0 {
            links = AssistWording.menuMakeRoomLinks(linksToRewrite)
        }
        return ReDateTable(sentences: sentences, rows: rows, note: links, lastColumn: .whatChanges)
    }

    /// By new date, a page with none last; on one date, the new pages, then
    /// the renamed ones, then those that only move.
    private func changedPagesInTheTablesOrder() -> [ChangedPage] {
        var numbered: [(place: Int, page: ChangedPage)] = []
        for (place, page) in changedPages().enumerated() {
            numbered.append((place: place, page: page))
        }
        numbered.sort { first, second in
            if first.page.newDate == second.page.newDate {
                return first.place < second.place
            }
            guard let firstDate = first.page.newDate else {
                return false
            }
            guard let secondDate = second.page.newDate else {
                return true
            }
            return firstDate < secondDate
        }
        var ordered: [ChangedPage] = []
        for entry in numbered {
            ordered.append(entry.page)
        }
        return ordered
    }

    /// Each page once. A move carries the name the page will HAVE, which is
    /// how a renamed page's two changes become its one row.
    private func changedPages() -> [ChangedPage] {
        var pages: [ChangedPage] = []
        for new in added {
            pages.append(ChangedPage(
                title: new.title, dateNow: "", newDate: new.date, whatChanges: AssistWording.menuMakeRoomNewPage
            ))
        }

        var newDates: [String: CalendarDay] = [:]
        for move in moves {
            newDates[move.title.lowercased()] = move.to
        }
        var renamedTo: Set<String> = []
        for rename in renames.reversed() {
            let newName: String = rename.to.lowercased()
            renamedTo.insert(newName)
            pages.append(ChangedPage(
                title: rename.from,
                dateNow: rename.date?.text ?? AssistWording.menuNoDateNow,
                newDate: newDates[newName] ?? rename.date,
                whatChanges: AssistWording.menuMakeRoomBecomes(rename.to)
            ))
        }
        for move in moves {
            if renamedTo.contains(move.title.lowercased()) {
                continue
            }
            pages.append(ChangedPage(
                title: move.title,
                dateNow: move.from?.text ?? AssistWording.menuNoDateNow,
                newDate: move.to,
                whatChanges: ""
            ))
        }
        return pages
    }
}
