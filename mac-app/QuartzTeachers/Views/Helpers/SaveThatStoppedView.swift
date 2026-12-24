import SwiftUI

/// What a sheet says when its change could not be saved and every page was
/// put back (#1068; page four, drawings 25 and 26). One view for the Section
/// menu's sheets, the links checklist and Get Ready, so all of them say it
/// the same way.
struct SaveThatStoppedFacts: View {

    // MARK: - Stored properties

    let stopped: SaveThatStopped

    /// Prefixes the accessibility identifiers.
    let identifier: String

    // MARK: - Body

    var body: some View {
        let symbol: Text = Text(Image(systemName: StatusColour.blocking.symbolName))
            .foregroundStyle(StatusColour.blocking.style)
        VStack(alignment: .leading, spacing: 12) {
            Text("\(symbol) \(stopped.title)")
                .bold()
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityLabel(Text(stopped.title))
                .accessibilityIdentifier(identifier + "StoppedTitle")
            Text(SaveThatStopped.Wording.nothingChanged)
                .fixedSize(horizontal: false, vertical: true)
                .accessibilityIdentifier(identifier + "StoppedNothingChanged")
            if let howToPutItRight = stopped.howToPutItRight {
                Text(howToPutItRight)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier(identifier + "StoppedHowToPutItRight")
            } else if let row = stopped.row {
                FactsQuestionFacts(rows: [row], identifier: identifier + "Stopped")
            }
        }
    }
}

/// Cancel, and Try Again as the default.
struct SaveThatStoppedButtons: View {

    // MARK: - Stored properties

    let identifier: String
    let cancel: () -> Void
    let tryAgain: () -> Void

    // MARK: - Body

    var body: some View {
        Button(SaveThatStopped.Wording.cancelButton, role: .cancel) {
            cancel()
        }
        .keyboardShortcut(.cancelAction)
        .accessibilityIdentifier(identifier + "StoppedCancel")
        Button(SaveThatStopped.Wording.tryAgainButton) {
            tryAgain()
        }
        .keyboardShortcut(.defaultAction)
        .accessibilityIdentifier(identifier + "StoppedTryAgain")
    }
}
