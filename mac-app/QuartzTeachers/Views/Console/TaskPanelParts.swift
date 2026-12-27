import SwiftUI

/// "Why might this take a while?" and its explanation, under a progress bar.
struct WhyTakingLongButton: View {

    // MARK: - Stored properties

    @State var isShowingWhyTakingLong: Bool = false

    // MARK: - Body

    var body: some View {
        Button {
            isShowingWhyTakingLong.toggle()
        } label: {
            Label("Why might this take a while?", systemImage: "questionmark.circle")
                .font(.caption)
                .foregroundStyle(.secondary)
        }
        .buttonStyle(.plain)
        .popover(isPresented: $isShowingWhyTakingLong, arrowEdge: .bottom) {
            WhyTakingLongView()
        }
        .accessibilityIdentifier("whyTakingLongButton")
    }
}

/// The row that shows and hides a task's own output.
struct TaskDetailsButton: View {

    // MARK: - Stored properties

    @Binding var isShowingDetails: Bool

    let title: String

    // MARK: - Body

    var body: some View {
        Button {
            isShowingDetails.toggle()
        } label: {
            HStack(spacing: 4) {
                Image(systemName: isShowingDetails ? "chevron.down" : "chevron.right")
                    .font(.caption)
                Text(title)
                    .font(.callout)
            }
            .foregroundStyle(.secondary)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .padding(.horizontal, 12)
        .padding(.vertical, 6)
        .accessibilityIdentifier("taskDetailsDisclosure")
    }
}

/// "Stop the deploy?" or "Stop this share?", on the Cancel button that opened
/// it (Russell's rulings on #988, 2026-11-19).
///
/// Stop Deploy and Stop Share are plain buttons and the default, so Return
/// stops the task; Alerts: "Always place the default button on the trailing
/// side of a row or at the top of a stack", and the destructive style is for
/// "a destructive action people didn't deliberately choose", which this is
/// not. The other button is Cancel ("Always use 'Cancel' to title a button
/// that cancels the alert's action"), with Escape and Command-Period.
struct StopQuestionAlert: ViewModifier {

    // MARK: - Stored properties

    @Bindable var asking: StopQuestionAsking

    let question: StopQuestion

    /// The model remembers the box, then the task stops.
    let stop: () -> Void

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .alert(question.title, isPresented: $asking.isAsking) {
                Button(question.stopButton) {
                    stop()
                }
                .keyboardShortcut(.defaultAction)
                .accessibilityIdentifier(question.stopButtonIdentifier)
                // Cancel remembers nothing, the box included (ruling 3).
                Button(question.cancelButton, role: .cancel) {
                    asking.chooseCancel()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier(question.cancelButtonIdentifier)
            } message: {
                Text(question.message)
            }
            .alertLook(.stopADeployOrShare)
            // "macOS alerts can add a suppression checkbox" (Alerts). On this
            // button, so it reaches this question and no other: a suppression
            // toggle applies to every dialog presented within the view it is
            // on (#731), and a panel's other questions are presented from the
            // panel as a whole.
            .dialogSuppressionToggle(StopQuestionSettingsWording.dontAskAgain, isSuppressed: $asking.dontAskAgain)
    }
}

extension View {

    /// See `StopQuestionAlert`.
    func stopQuestionAlert(
        _ asking: StopQuestionAsking, question: StopQuestion, stop: @escaping () -> Void
    ) -> some View {
        return modifier(StopQuestionAlert(asking: asking, question: question, stop: stop))
    }
}
