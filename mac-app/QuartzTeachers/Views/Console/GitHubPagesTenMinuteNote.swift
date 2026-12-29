import SwiftUI

/// The quiet line under a finished deploy's address (`GitHubPagesTenMinutes`).
/// When the website check's own line is there too, this one sits under it.
struct GitHubPagesTenMinuteNote: View {

    // MARK: - Body

    var body: some View {
        Text(GitHubPagesTenMinutes.line)
            .font(.callout)
            .foregroundStyle(.secondary)
            .accessibilityIdentifier("githubPagesTenMinutesNote")
    }
}
