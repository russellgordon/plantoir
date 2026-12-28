import SwiftUI

/// The one mark a text box wears when what was typed in it is refused
/// (#1154, rulings 206 and 207): a red outline, a red exclamation mark at the
/// box's trailing end, and under the box the sentence that says why, in red
/// with no sign of its own (`contracts/shared-rules.json` →
/// `savingSettings.refusedEntry`).
///
/// This is the only place it is drawn. A box asks for it with
/// `.refusedEntry(sentence)`, and its sentence is `RefusedEntry.sentence`.
/// A line that says something failed marks no box: it wears the same mark
/// before its words, in a sheet still being filled in (ruling 282.2), beside a
/// row of a list and on a status line (`StatusColour.blocking.sentence`).
struct RefusedEntry: ViewModifier {

    // MARK: - Stored properties

    nonisolated static let symbolName: String = "exclamationmark.circle.fill"

    /// Why what is typed is refused, or nil when it is not.
    let problem: String?

    /// Room for a control that is already at the box's trailing end.
    let trailingSpace: CGFloat

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            // A form sets what is typed against the trailing end, under the
            // mark. Always, not only while marked, or the words would jump.
            .multilineTextAlignment(.leading)
            .overlay {
                if problem != nil {
                    // `color`, not `style`: the box stays white in a
                    // selected row.
                    RoundedRectangle(cornerRadius: 6)
                        .strokeBorder(StatusColour.blocking.color, lineWidth: 1.5)
                        .allowsHitTesting(false)
                        .accessibilityHidden(true)
                }
            }
            .overlay(alignment: .trailing) {
                if problem != nil {
                    Image(systemName: RefusedEntry.symbolName)
                        .foregroundStyle(StatusColour.blocking.color)
                        .padding(.trailing, 6 + trailingSpace)
                        .allowsHitTesting(false)
                        .accessibilityHidden(true)
                }
            }
            .accessibilityHint(Text(problem ?? ""))
            .onChange(of: problem) { (_: String?, problemNow: String?) in
                // The sentence appears away from where VoiceOver is.
                if let problemNow {
                    PlanShareAnnouncer.say(problemNow)
                }
            }
    }

    // MARK: - Functions

    /// The sentence under a marked box: red, with no sign, because the box
    /// wears it. What failed is `StatusColour.blocking.sentence`.
    static func sentence(_ words: String) -> Text {
        return Text(words)
            .foregroundStyle(StatusColour.blocking.style)
    }
}

extension View {

    // MARK: - Functions

    /// Marks this box while `problem` says why what is in it is refused.
    func refusedEntry(_ problem: String?, trailingSpace: CGFloat = 0) -> some View {
        return modifier(RefusedEntry(problem: problem, trailingSpace: trailingSpace))
    }
}
