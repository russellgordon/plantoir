import SwiftUI

/// The band that says a removal turned off a deploy set for later (#1002,
/// Round 42 numbers 3 and 22): an information circle on the plain band, a
/// notice, not a warning, since the teacher chose the removal herself.
///
/// Nothing is read from the environment and Dismiss is handed in, so a test
/// can measure it. No `fixedSize` on the sentence, for the reason
/// `CloudSyncNoticeView` gives.
struct TurnedOffDeployNoticeView: View {

    // MARK: - Stored properties

    let sentence: String

    /// What Dismiss does.
    let dismiss: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            HStack(alignment: .firstTextBaseline) {
                Image(systemName: "info.circle")
                    .foregroundStyle(.secondary)
                    .accessibilityHidden(true)
                Text(sentence)
                    .font(.callout)
                Spacer()
                Button(TurnedOffDeployBanner.dismissButton) {
                    dismiss()
                }
                .accessibilityIdentifier("dismissTurnedOffDeploy")
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            Divider()
        }
        // `.contain` before the identifier (#366, the rule of #353).
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("turnedOffDeployNotice")
    }
}
