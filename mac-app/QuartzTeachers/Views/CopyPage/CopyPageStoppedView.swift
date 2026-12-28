import SwiftUI

/// What Copy a Page says when a full disk stopped the copy (ruling 222.1,
/// `copyingAPageBetweenCourses.whenTheDiskIsFull`): the lines of the pages it
/// did not copy, and the sentence that says the disk is full and what to do.
struct CopyStoppedByAFullDisk: Equatable {

    // MARK: - Types

    /// One line, about one page. The place is the identity: two pages of
    /// different folders may share a name.
    struct Row: Identifiable, Equatable {
        let id: Int
        let line: String
    }

    // MARK: - Stored properties

    /// Every line but the last, one page to a row. Empty when one page was
    /// being copied.
    let rows: [Row]

    /// The last line, which alone says that the disk is full.
    let sentence: String

    // MARK: - Initializer

    /// Nil when there is no line at all.
    init?(lines: [String]) {
        guard let last: String = lines.last else {
            return nil
        }
        var earlier: [Row] = []
        for line in lines.dropLast() {
            earlier.append(Row(id: earlier.count, line: line))
        }
        rows = earlier
        sentence = last
    }
}

/// Those lines, above Cancel and Copy: a macOS table with one row per page, as
/// `PicturesMissingSheet` lists pictures, and under it the sentence, in red
/// after the red mark (ruling 282.2).
///
/// The table shows at most `mostRowsShown` rows and scrolls inside itself, so
/// the sentence and the buttons are in sight however many pages there are
/// (#365: the sheet is at most `CopyPageChecklist.tallestSheet`).
struct CopyPageStoppedView: View {

    // MARK: - Stored properties

    let stopped: CopyStoppedByAFullDisk

    /// The rows shown before the table scrolls (`rowsBeforeItScrolls`).
    static let mostRowsShown: Int = 4

    // MARK: - Computed properties

    var tableHeight: CGFloat {
        let shownRows: Int = min(stopped.rows.count, CopyPageStoppedView.mostRowsShown)
        return ListTableMetrics.height(forRowCount: shownRows, showsHeader: true)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if !stopped.rows.isEmpty {
                pagesTable
            }
            StatusColour.blocking.sentence(stopped.sentence)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier("copyPageProblem")
        }
    }

    /// One column, "Page", as the plan sheets' tables have it. No
    /// `selection:`: the rows are read, not chosen.
    var pagesTable: some View {
        Table(stopped.rows) {
            TableColumn(AssistWording.menuPlanPageColumn) { (row: CopyStoppedByAFullDisk.Row) in
                Text(row.line)
                    .truncationMode(.middle)
                    .help(row.line)
            }
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .frame(height: tableHeight)
        .accessibilityLabel(Text(AssistWording.menuPlanPageColumn))
        .accessibilityIdentifier("copyPageStoppedTable")
    }
}
