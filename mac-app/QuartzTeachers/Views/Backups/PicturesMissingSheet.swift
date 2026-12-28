import AppKit
import SwiftUI

/// The dialog after a restore from Backups that could not find some
/// pictures (#785 pm-3), in the shape of the Section menu's plan sheet
/// (`SectionVerbSheet`): Russell's title and message, the kept-files
/// paragraph when the restore also kept files, a read-only table with one
/// row per missing picture, Help and Copy List at the bottom left and OK, the
/// default, at the bottom right. No sentence in it names a picture.
struct PicturesMissingSheet: View {

    // MARK: - Stored properties

    let report: PicturesMissingReport

    /// OK: closes the dialog.
    let close: () -> Void

    /// The most pictures shown before the list scrolls inside itself (#1188).
    /// Fewer than `ListTableMetrics.mostRowsShown`: with twenty the dialog
    /// was 742 points tall, and its buttons off the smallest screen
    /// (`CopyPageChecklist.tallestSheet`, 620). With fourteen it is 598.
    static let mostRowsShown: Int = 14

    /// The same when the kept-files paragraph stands above the list, whose
    /// longest is the height of four rows.
    static let mostRowsShownUnderKeptFiles: Int = 10

    // MARK: - Computed properties

    var body: some View {
        // The plan sheet's frame (`SectionVerbSheet.body`): the content in
        // ONE stack under a flexible frame at the top, the buttons under it.
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 12) {
                Text(report.message)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("picturesMissingMessage")
                if let keptFiles = report.keptFiles {
                    Text(keptFiles)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("picturesMissingKeptFiles")
                }
                picturesTable
            }
            .frame(maxHeight: .infinity, alignment: .top)
            buttons
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(report.title)
        .frame(minWidth: SectionVerbSheet.width, idealWidth: SectionVerbSheet.width, maxWidth: .infinity)
        .background(SheetGrowsToItsMinimum(fitsItsContent: false).accessibilityHidden(true))
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("picturesMissingSheet")
        .presentationSizing(.fitted)
    }

    /// The list's height: every picture up to the most that leaves the
    /// dialog's buttons on the smallest screen, then it scrolls.
    var tableHeight: CGFloat {
        var mostRows: Int = PicturesMissingSheet.mostRowsShown
        if report.keptFiles != nil {
            mostRows = PicturesMissingSheet.mostRowsShownUnderKeptFiles
        }
        return ListTableMetrics.height(forRowCount: min(report.rows.count, mostRows), showsHeader: true)
    }

    /// One column, "Picture": each row a picture's folder inside Media and
    /// its name. No `selection:`: the rows are read, not chosen.
    var picturesTable: some View {
        Table(report.rows) {
            TableColumn(RestoreWholeCourseWording.picturesMissingColumn) { (row: PicturesMissingReport.Row) in
                Text(row.picture)
                    .help(row.picture)
            }
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .flexibleTableHeight(tableHeight)
        .accessibilityLabel(Text(RestoreWholeCourseWording.picturesMissingColumn))
        .accessibilityIdentifier("picturesMissingTable")
    }

    /// Help at the leading edge, then Copy List, before the `Spacer`; OK, the default,
    /// at the trailing edge. Copy List does not close the dialog.
    var buttons: some View {
        HStack {
            DialogHelpButton(.backups)
            Button(RestoreWholeCourseWording.copyListButton) {
                PicturesMissingSheet.copy(report.listToCopy)
            }
            .accessibilityIdentifier("picturesMissingCopyList")
            Spacer()
            Button(AssistWording.menuDoneButton) {
                close()
            }
            .defaultButton(isEnabled: true)
            .accessibilityIdentifier("picturesMissingOK")
        }
    }

    // MARK: - Functions

    /// Puts `text` on the clipboard, as `PlanShareBar` does.
    static func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}
