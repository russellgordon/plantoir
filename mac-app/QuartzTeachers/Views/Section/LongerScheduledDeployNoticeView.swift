import SwiftUI

/// The line above a section's website about a scheduled deploy that will take
/// longer because Plantoir was updated (#836): beforehand with Get Ready Now,
/// while Plantoir gets ready, when it could not, and while the run itself
/// gets ready. Nothing here is an alert: "Avoid using an alert merely to
/// provide information" (HIG, Alerts).
///
/// Its own view with nothing read from the environment, and no `fixedSize`
/// on the sentences, for the reason `DeployedFolderNoticeView` gives.
struct LongerScheduledDeployNoticeView: View {

    // MARK: - Stored properties

    /// Which line; never `.nothing`.
    let line: LongerScheduledDeploy.Line

    /// Get Ready Now, or Try Again.
    let getReady: () -> Void

    // MARK: - Computed properties

    /// The line's sentence.
    var sentence: String {
        switch line {
        case .nothing:
            return ""
        case .before:
            return LongerScheduledDeploy.before
        case .gettingReady:
            return LongerScheduledDeploy.gettingReady
        case .couldNotFinish:
            return LongerScheduledDeploy.couldNotFinish
        case .whileItRuns:
            return LongerScheduledDeploy.whileItRuns
        }
    }

    /// The button's title, or nil when there is nothing to press.
    var buttonTitle: String? {
        switch line {
        case .before:
            return LongerScheduledDeploy.getReadyNowButton
        case .couldNotFinish:
            return LongerScheduledDeploy.tryAgainButton
        case .nothing, .gettingReady, .whileItRuns:
            return nil
        }
    }

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            HStack(alignment: .firstTextBaseline) {
                symbol
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(sentence)
                        .font(.callout)
                    if line == .couldNotFinish {
                        Text(LongerScheduledDeploy.couldNotFinishWhatToDo)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                    }
                }
                Spacer()
                if let buttonTitle {
                    Button(buttonTitle) {
                        getReady()
                    }
                    .accessibilityIdentifier("longerScheduledDeployButton")
                }
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier("longerScheduledDeployNotice")
            Divider()
        }
    }

    /// A clock beforehand, a spinner while something is under way, the
    /// warning when it could not finish.
    @ViewBuilder
    var symbol: some View {
        switch line {
        case .nothing, .before:
            Image(systemName: "clock")
                .foregroundStyle(.secondary)
        case .gettingReady, .whileItRuns:
            ProgressView()
                .controlSize(.small)
        case .couldNotFinish:
            Image(systemName: "exclamationmark.triangle")
                .foregroundStyle(StatusColour.warning.style)
        }
    }
}
