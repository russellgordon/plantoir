import SwiftUI

/// A build stopped for a sound or a science simulation that could not be
/// downloaded: the paragraphs, then what is missing in a table (#679, #674,
/// ruling 325).
struct KeptDownloadsStopView: View {

    // MARK: - Stored properties

    let stop: KeptDownloadsStop

    // MARK: - Body

    var body: some View {
        // No `fixedSize` on these texts: a split-view column measures this
        // panel (see `TaskProgressView`).
        VStack(alignment: .leading, spacing: 10) {
            Text(stop.paragraphs.joined(separator: "\n\n"))
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("failureExplanation")
            if !stop.rows.isEmpty {
                PageListTable(
                    rows: stop.rows, pageHeading: stop.itemHeading, saysHeading: stop.pageHeading,
                    widestSays: .infinity, identifier: "notDownloaded"
                )
            }
            if !stop.rowsNotListed.isEmpty {
                Text(stop.rowsNotListed)
                    .foregroundStyle(.secondary)
            }
        }
    }
}
