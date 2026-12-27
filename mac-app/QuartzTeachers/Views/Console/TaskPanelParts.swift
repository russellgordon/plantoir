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

/// "Something went wrong", when Plantoir has no better words for how a task
/// ended. In a section's window the red circle stands before it. In a sheet
/// the words stand alone, as an alert says them (ruling 273.1). Alerts,
/// https://developer.apple.com/design/human-interface-guidelines/alerts:
/// "Use a caution symbol sparingly."
struct TaskWentWrongLine: View {

    // MARK: - Stored properties

    let isInASheet: Bool

    // MARK: - Body

    var body: some View {
        if isInASheet {
            Text("Something went wrong")
                .foregroundStyle(StatusColour.blocking.style)
        } else {
            Label("Something went wrong", systemImage: StatusColour.blocking.filledSymbolName)
                .foregroundStyle(StatusColour.blocking.style)
        }
    }
}

/// `contracts/shared-rules.json` → `taskDetails` (Russell's ruling 269.3).
///
/// Buttons, https://developer.apple.com/design/human-interface-guidelines/buttons:
/// "Using title-style capitalization, consider starting the label with a verb
/// to help convey the button's action". Disk Utility says the same two.
enum TaskDetailsWording {

    // MARK: - Stored properties

    static let show: String = "Show Details"
    static let hide: String = "Hide Details"
}

/// The row that shows and hides a task's own output. Its words are its own, so
/// every panel and sheet that has it says the same.
struct TaskDetailsButton: View {

    // MARK: - Stored properties

    @Binding var isShowingDetails: Bool

    // MARK: - Computed properties

    var title: String {
        return isShowingDetails ? TaskDetailsWording.hide : TaskDetailsWording.show
    }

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
