import SwiftUI

/// One row of a `PageListTable`. Known by its place in the list, never by
/// its name: two pages in different folders can have one name.
nonisolated struct PageListRow: Identifiable, Equatable, Sendable {

    // MARK: - Stored properties

    let position: Int
    let page: String

    /// What the second column says of the page; empty when there is none.
    var says: String = ""

    // MARK: - Computed properties

    var id: Int {
        return position
    }
}

/// Pages, one to a row, in the form a restore's missing pictures have
/// (`PicturesMissingSheet`, rulings 190 and 224.1): a bordered table under
/// its headings, up to sixteen rows, then it scrolls inside itself. The rows
/// are read, not chosen, so there is no selection.
struct PageListTable: View {

    // MARK: - Stored properties

    let rows: [PageListRow]
    let pageHeading: String

    /// The second column's heading, or nil for a table of names alone.
    var saysHeading: String?

    /// The widest the second column grows. A size or a state is short; a
    /// page's place in the course is not.
    var widestSays: CGFloat = 140

    let identifier: String

    /// Fewer than `ListTableMetrics.mostRowsShown`: with twenty the sheet was
    /// 697 points tall, and its buttons off the smallest screen
    /// (`CopyPageChecklist.tallestSheet`, 620). With sixteen it is 601.
    static let mostRowsShown: Int = 16

    // MARK: - Body

    var body: some View {
        Table(rows) {
            TableColumn(pageHeading) { (row: PageListRow) in
                Text(row.page)
                    .help(row.page)
            }
            if let saysHeading {
                TableColumn(saysHeading) { (row: PageListRow) in
                    Text(row.says)
                        .help(row.says)
                }
                .width(min: 80, ideal: 100, max: widestSays)
            }
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .flexibleTableHeight(ListTableMetrics.height(forRowCount: min(rows.count, PageListTable.mostRowsShown), showsHeader: true))
        .accessibilityLabel(Text(pageHeading))
        .accessibilityIdentifier(identifier)
    }
}
