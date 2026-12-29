import SwiftUI

/// A deploy to GitHub Pages stopped by files that are too large: the
/// paragraphs, with the files in a table between them (#669, ruling 190).
struct GitHubPagesFailureView: View {

    // MARK: - Stored properties

    let failure: GitHubPagesFailure

    // MARK: - Body

    var body: some View {
        // No `fixedSize` on these texts: a split-view column measures this
        // panel (see `TaskProgressView`).
        VStack(alignment: .leading, spacing: 10) {
            Text(failure.paragraphs.joined(separator: "\n\n"))
                .foregroundStyle(.secondary)
                .accessibilityIdentifier("failureExplanation")
            PageListTable(
                rows: failure.files, pageHeading: "File", saysHeading: "Size", identifier: "filesTooLargeForGitHub"
            )
            if !failure.filesNotListed.isEmpty {
                Text(failure.filesNotListed)
                    .foregroundStyle(.secondary)
            }
            Text(failure.paragraphsAfterTheFiles.joined(separator: "\n\n"))
                .foregroundStyle(.secondary)
        }
    }
}
