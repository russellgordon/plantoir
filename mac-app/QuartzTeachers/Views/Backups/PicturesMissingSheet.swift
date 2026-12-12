import SwiftUI

/// The dialog after a restore that could not find some pictures (#785 pm-3).
struct PicturesMissingSheet: View {

    // MARK: - Stored properties

    let report: PicturesMissingReport

    /// OK: closes the dialog.
    let close: () -> Void

    // MARK: - Computed properties

    var body: some View {
        EmptyView()
    }
}
