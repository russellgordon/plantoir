import SwiftUI

/// The band that says a removal turned off a deploy set for later (#1002,
/// Round 42 numbers 3 and 22), in the look of `ScheduledPublishNoticeView`.
///
/// Nothing is read from the environment and Dismiss is handed in, so a test
/// can measure it. No `fixedSize` on the sentence, and the background stops
/// at the band's own edges, both for the reasons that view gives.
struct TurnedOffDeployNoticeView: View {

    // MARK: - Stored properties

    let sentence: String

    /// What Dismiss does.
    let dismiss: () -> Void

    // MARK: - Body

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: "exclamationmark.triangle.fill")
                .foregroundStyle(StatusColour.warning.color)
                .accessibilityHidden(true)
            Text(sentence)
            Spacer(minLength: 8)
            Button(TurnedOffDeployBanner.dismissButton) {
                dismiss()
            }
            .accessibilityIdentifier("dismissTurnedOffDeploy")
        }
        .padding(12)
        .background(StatusColour.warning.color.opacity(0.12), ignoresSafeAreaEdges: [])
        // `.contain` before the identifier (#366, the rule of #353).
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("turnedOffDeployNotice")
    }
}
