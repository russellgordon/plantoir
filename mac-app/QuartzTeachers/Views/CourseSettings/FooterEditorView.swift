import AppKit
import SwiftUI

/// The footer HTML editor, with a prompt explaining what belongs here and
/// a placeholder inside the box making it obvious that it accepts typing.
struct FooterEditorView: View {

    // MARK: - Stored properties

    @Binding var footerHTML: String

    /// The box itself, to tell its own typing from a footer set by code.
    @State var box: FooterBox = FooterBox()

    // MARK: - Computed properties

    /// The footer as the box is given it, noting what the box gives back.
    private var typedFooter: Binding<String> {
        return Binding(
            get: {
                return footerHTML
            },
            set: { (typed: String) in
                box.lastTyped = typed
                footerHTML = typed
            }
        )
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("Optional: type or paste HTML below to appear at the bottom of every page on your site — many teachers use a Creative Commons licence notice. Leave the box empty for no footer.")
                .font(.callout)
                .foregroundStyle(.secondary)

            ZStack(alignment: .topLeading) {
                TextEditor(text: typedFooter)
                    .font(.body.monospaced())
                    .frame(minHeight: 60)
                    .overlay(
                        RoundedRectangle(cornerRadius: 6)
                            .strokeBorder(.tertiary)
                    )
                    // Named by its section's heading (#1012); the example
                    // drawn over the empty box is not a name.
                    .accessibilityLabel(Text("Footer"))
                    .accessibilityIdentifier("footerEditor")
                    .handsOverWhatUndoChanges(isATextEditor: true)
                    .background(WindowAccessor { (window: NSWindow) in
                        box.window = window
                    })
                    .onChange(of: footerHTML) { (_: String, footerNow: String) in
                        if footerNow != box.lastTyped {
                            box.wasSetByCode()
                        }
                    }
                    .writtenWhenTheEditEnds("footer_html", orAfterAPauseIn: footerHTML)

                if footerHTML.isEmpty {
                    Text("For example: This site is licensed under <a href=\"…\">CC BY 4.0</a>.")
                        .font(.body.monospaced())
                        .foregroundStyle(.tertiary)
                        .padding(.top, 1)
                        .padding(.leading, 5)
                        .allowsHitTesting(false)
                }
            }
        }
    }
}

/// The footer's text box, as `FooterEditorView` needs to know it (#1155).
@MainActor
final class FooterBox {

    // MARK: - Stored properties

    /// The window the box is in. Held weakly, so the box keeps no window.
    weak var window: NSWindow?

    /// The text the box last gave the form.
    var lastTyped: String?

    // MARK: - Functions

    /// The footer was changed by something other than this box, such as an
    /// Undo or the course's file read again: what was being typed in the box
    /// is not in it any more, and cannot be undone.
    func wasSetByCode() {
        guard let textView = window?.firstResponder as? NSTextView, !textView.isFieldEditor else {
            return
        }
        UndoListener.forgetTheTyping(in: textView)
    }
}
