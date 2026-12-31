import SwiftUI

/// The pages a publish or a hide changed, in the assistant's bubble under the
/// answer that counts them (#1001, ruling 304.11), in the form the menu's plan
/// has: Page and Folder, read and not chosen.
struct AssistChangedPagesTable: View {

    // MARK: - Stored properties

    let rows: [AssistChangedPages.Row]

    /// The answer above it, which is what the table is a list of.
    let answer: String

    // MARK: - Body

    var body: some View {
        Table(rows) {
            TableColumn(AssistWording.menuPlanPageColumn) { (row: AssistChangedPages.Row) in
                Text(row.title)
                    .help(row.title)
            }
            .width(min: 120, ideal: 200)
            TableColumn(AssistWording.menuPlanFolderColumn) { (row: AssistChangedPages.Row) in
                Text(row.folder)
                    .foregroundStyle(.secondary)
                    .help(row.folder)
            }
            .width(min: 90, ideal: 140)
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        // Exactly its rows' height: the conversation scrolls, and gives a
        // table no height of its own to fill.
        .frame(height: ListTableMetrics.height(
            forRowCount: min(rows.count, AssistChangedPages.mostRowsShown), showsHeader: true
        ))
        .accessibilityLabel(Text(answer))
        .accessibilityIdentifier("assistChangedPagesTable")
    }
}
