import SwiftUI

/// A sheet's button while the Undo list is busy (#899 u7-11b-2, Round 19
/// number 2, Russell's words): "the sheet stays open, its Save (or Rename,
/// Add, Remove) greyed with a small spinner beside it, until the change is
/// made; then it closes as today."
///
/// One per sheet (or form). The button's action is handed to `start`,
/// which runs it on the main actor while the button is greyed; the action
/// awaits a step made off the main actor (`makeOffTheMainActor()`), so the
/// window keeps answering while another change holds the list. A second
/// press while it waits does nothing. Nothing here waits for a time: the
/// button comes back when the action has ended.
@MainActor
@Observable
final class ButtonWaitsForTheList {

    // MARK: - Stored properties

    /// True from the press until the action has ended, success or not.
    private(set) var isWaiting: Bool = false

    // MARK: - Functions

    /// Runs `action` unless a press is already waiting, and answers the task
    /// that runs it; nil, doing nothing, while one waits (a second press).
    @discardableResult
    func start(_ action: @escaping @MainActor () async -> Void) -> Task<Void, Never>? {
        if isWaiting {
            return nil
        }
        isWaiting = true
        return Task { @MainActor in
            await action()
            self.isWaiting = false
        }
    }
}

/// The greyed button and the small spinner beside it, the one look every
/// sheet's waiting button wears (#899 u7-11b-2). HIG, Progress indicators:
/// "Spinners are also good for communicating progress within a small area,
/// such as within a text field or next to a specific control, such as a
/// button." and "Avoid labeling a spinning progress indicator." So the
/// spinner is small, unlabelled, and left of the button so the button does
/// not move. VoiceOver reads the button as it is, its name and "dimmed";
/// the spinner adds no words.
struct GreyedWithASpinnerWhileWaiting: ViewModifier {

    // MARK: - Stored properties

    let isWaiting: Bool

    // MARK: - Functions

    func body(content: Content) -> some View {
        HStack(spacing: 6) {
            if isWaiting {
                ProgressView()
                    .controlSize(.small)
                    .accessibilityHidden(true)
                    .accessibilityIdentifier("waitingForTheListSpinner")
            }
            content
                .disabled(isWaiting)
        }
    }
}

extension View {

    // MARK: - Functions

    /// See `GreyedWithASpinnerWhileWaiting`.
    func greyedWithASpinner(whileWaiting isWaiting: Bool) -> some View {
        return modifier(GreyedWithASpinnerWhileWaiting(isWaiting: isWaiting))
    }
}
