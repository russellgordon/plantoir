import Foundation

/// Why a build stopped for a file its pages use, in the parts the window
/// shows (`shared-rules.json` → `keptDownloads.stop`, #674 and #679, ruling
/// 325): short paragraphs, then a table of what is missing and the page that
/// uses it. The words are the build's own, for a sound and for a science
/// simulation alike.
nonisolated struct KeptDownloadsStop: Equatable, Sendable {

    // MARK: - Stored properties

    /// What went wrong, the likely cause when there is one, and what to do.
    var paragraphs: [String]

    /// The table's two headings, "Sound" and "Page"; empty when the build
    /// could not say what is missing, and there is no table.
    var itemHeading: String = ""
    var pageHeading: String = ""

    /// What is missing, each with a page that uses it.
    var rows: [PageListRow] = []

    /// The line under a table cut short: "and 3 more".
    var rowsNotListed: String = ""

    /// How the build separates a row's two cells (`keptDownloads.stop.row`).
    static let cellMark: String = " | "

    // MARK: - Computed properties

    /// Everything, for a place that shows only text.
    var text: String {
        var blocks: [String] = paragraphs
        if !rows.isEmpty {
            var lines: [String] = [itemHeading + KeptDownloadsStop.cellMark + pageHeading]
            for row in rows {
                lines.append(row.page + KeptDownloadsStop.cellMark + row.says)
            }
            if !rowsNotListed.isEmpty {
                lines.append(rowsNotListed)
            }
            blocks.append(lines.joined(separator: "\n"))
        }
        return blocks.joined(separator: "\n\n")
    }

    // MARK: - Functions

    /// One line of the table: its headings, which come first, then a row, or
    /// how many rows are left out.
    mutating func addTableLine(_ line: String) {
        guard let mark = line.range(of: KeptDownloadsStop.cellMark) else {
            rowsNotListed = line
            return
        }
        let item: String = String(line[..<mark.lowerBound])
        let page: String = String(line[mark.upperBound...])
        if itemHeading.isEmpty {
            itemHeading = item
            pageHeading = page
            return
        }
        rows.append(PageListRow(position: rows.count, page: item, says: page))
    }
}
