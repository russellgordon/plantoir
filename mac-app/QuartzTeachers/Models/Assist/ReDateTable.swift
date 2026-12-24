import Foundation

/// A re-date's plan as rows (#1118), for Re-date Classes… and the last step
/// of Roll Over….
///
/// Built from the same `SectionReDatePlan` as the card's `describe()` and
/// never parsed back out of its text, as `AssistPlanTable` is. Every page
/// that would move has a row; the card stops at fifteen, the table does not.
nonisolated struct ReDateTable: Sendable, Equatable {

    // MARK: - Types

    /// One page that would move.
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

        /// Empty for a class that takes the next class date.
        let why: String

        // MARK: - Computed properties

        var id: Int {
            return position
        }
    }

    // MARK: - Stored properties

    /// The sentences above the table, the count of pages last.
    let sentences: [String]

    let rows: [Row]

    /// The sentence under the table, about curriculum pages.
    let note: String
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
