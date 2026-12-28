import SwiftUI

/// What a sheet says when Put Everything Back or Finish has worked and
/// another program's versions of two or more pages were kept (#1068, ruling
/// 224.G1): the sentence, and a row for each version. The sheet's title is
/// `kept.title`. `shared-rules.json` → `undo.savesOfSeveralPages`
/// `.whenAnotherProgramChangedAPage.severalVersionsKept`.
struct VersionsKeptStep: View {

    // MARK: - Stored properties

    let kept: AnotherProgramChangedAPage

    // MARK: - Body

    var body: some View {
        Text(AnotherProgramChangedAPage.Wording.keptBesideYours)
            .fixedSize(horizontal: false, vertical: true)
            .accessibilityIdentifier("versionsKeptText")
        PageListTable(
            rows: kept.tableRows,
            pageHeading: AnotherProgramChangedAPage.Wording.alsoKeptColumn,
            identifier: "versionsKeptTable"
        )
    }
}

/// Its two buttons: Return is OK. Either closes the sheet.
struct VersionsKeptButtons: View {

    // MARK: - Stored properties

    let kept: AnotherProgramChangedAPage
    let close: () -> Void

    // MARK: - Body

    var body: some View {
        HStack {
            Spacer()
            Button(AnotherProgramChangedAPage.Wording.showButton) {
                pressShowInFinder()
            }
            .accessibilityIdentifier("versionsKeptShowInFinder")
            Button(AnotherProgramChangedAPage.Wording.okButton) {
                close()
            }
            .defaultButton(isEnabled: true)
            .accessibilityIdentifier("versionsKeptOK")
        }
    }

    // MARK: - Functions

    /// Selects every version still there. One that has gone is left out: the
    /// words for that are one page's alone.
    func pressShowInFinder() {
        FolderActions.showInFinder(files: FolderActions.whatIsStillThere(kept.filesToShow).there)
        close()
    }
}

/// The same as a sheet of its own, over the section's window: after a button
/// of the banner, when no sheet is open.
struct VersionsKeptSheet: View {

    // MARK: - Stored properties

    let kept: AnotherProgramChangedAPage
    let close: () -> Void

    // MARK: - Body

    var body: some View {
        // The missing pictures' frame (`PicturesMissingSheet`).
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 12) {
                VersionsKeptStep(kept: kept)
            }
            .frame(maxHeight: .infinity, alignment: .top)
            // Help is this sheet's: in a command's sheet the same two
            // buttons are beside that sheet's own.
            HStack {
                DialogHelpButton(.undo)
                VersionsKeptButtons(kept: kept, close: close)
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(kept.title)
        .frame(minWidth: SectionVerbSheet.width, idealWidth: SectionVerbSheet.width, maxWidth: .infinity)
        .background(SheetGrowsToItsMinimum(fitsItsContent: false).accessibilityHidden(true))
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("versionsKeptSheet")
        .presentationSizing(.fitted)
    }
}

extension View {

    // MARK: - Functions

    /// Shows `kept`, when there is one, as a sheet over this window; either
    /// button lets go of it, and `whenGone` runs once the sheet has gone.
    func versionsKeptSheet(_ kept: Binding<AnotherProgramChangedAPage?>, whenGone: @escaping () -> Void) -> some View {
        return self.sheet(item: kept, onDismiss: whenGone) { (shown: AnotherProgramChangedAPage) in
            VersionsKeptSheet(kept: shown, close: {
                kept.wrappedValue = nil
            })
        }
    }
}
