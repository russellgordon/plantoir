import AppKit
import SwiftUI

/// The box for a club's short label, in Course Settings and in the New Course
/// window. It takes no 13th character (`ClubShortLabel`).
struct ClubShortLabelField: View {

    // MARK: - Types

    /// Every text the box has held since it took the keyboard.
    @MainActor
    final class HeldTexts {

        // MARK: - Stored properties

        var texts: Set<String> = []
    }

    // MARK: - Stored properties

    let title: String

    @Binding var label: String

    /// The window this box is in, so the text being typed is found in this
    /// window and no other.
    @State private var boxWindow: FinishesTheEditAsItsWindowCloses.FormWindow = .init()

    /// Undo and Redo bring back only what the box has held, and that is taken
    /// whole: an older label may be longer than the limit (#1131).
    @State private var held: HeldTexts = HeldTexts()

    @FocusState private var hasTheKeyboard: Bool

    // MARK: - Computed properties

    private var limitedLabel: Binding<String> {
        return Binding(
            get: {
                return label
            },
            set: { (typed: String) in
                take(typed)
            }
        )
    }

    // MARK: - Body

    var body: some View {
        TextField(title, text: limitedLabel)
            .borderedTextField()
            .focused($hasTheKeyboard)
            .onChange(of: hasTheKeyboard) { (_: Bool, hasItNow: Bool) in
                if hasItNow {
                    held.texts = [label]
                    refuseWhatDoesNotFit()
                }
            }
            .background(WindowAccessor { (window: NSWindow) in
                boxWindow.window = window
            })
    }

    // MARK: - Functions

    /// The box being typed into asks `ClubShortLabelFormatter` about each edit
    /// before it is made, so what is refused is never in the box's Undo.
    private func refuseWhatDoesNotFit() {
        let editor: NSTextView? = boxWindow.window?.firstResponder as? NSTextView
        if let field = editor?.delegate as? NSTextField, !(field.formatter is ClubShortLabelFormatter) {
            field.formatter = ClubShortLabelFormatter()
        }
    }

    /// What the box now holds, for an edit no formatter was asked about.
    private func take(_ typed: String) {
        held.texts.insert(label)
        if held.texts.contains(typed) {
            label = typed
            return
        }
        let editor: NSTextView? = editorHolding(typed)
        var afterTheCaret: String? = nil
        if let editor {
            afterTheCaret = (typed as NSString).substring(from: NSMaxRange(editor.selectedRange()))
        }
        let kept: String = ClubShortLabel.held(typed: typed, insteadOf: label, afterTheCaret: afterTheCaret)
        label = kept
        held.texts.insert(kept)
        if let editor, kept != typed {
            // The value may be what it was, and then the box is not drawn
            // again: what was not taken is taken out of it here.
            editor.insertText(kept, replacementRange: NSRange(location: 0, length: (typed as NSString).length))
            editor.setSelectedRange(ClubShortLabel.caret(in: kept, before: afterTheCaret ?? ""))
        }
    }

    /// The text being edited in this box's window, when it is `typed`.
    private func editorHolding(_ typed: String) -> NSTextView? {
        guard let editor = boxWindow.window?.firstResponder as? NSTextView else {
            return nil
        }
        if editor.isFieldEditor && editor.string == typed {
            return editor
        }
        return nil
    }
}

/// Refuses, as it is typed or pasted, what a club's short label has no room
/// for. AppKit asks before the box's text changes.
nonisolated final class ClubShortLabelFormatter: Formatter {

    // MARK: - Functions

    override func string(for obj: Any?) -> String? {
        return obj as? String
    }

    override func getObjectValue(
        _ obj: AutoreleasingUnsafeMutablePointer<AnyObject?>?, for string: String,
        errorDescription error: AutoreleasingUnsafeMutablePointer<NSString?>?
    ) -> Bool {
        obj?.pointee = string as NSString
        return true
    }

    override func isPartialStringValid(
        _ partialStringPtr: AutoreleasingUnsafeMutablePointer<NSString>,
        proposedSelectedRange proposedSelRangePtr: NSRangePointer?,
        originalString origString: String,
        originalSelectedRange origSelRange: NSRange,
        errorDescription error: AutoreleasingUnsafeMutablePointer<NSString?>?
    ) -> Bool {
        let typed: NSString = partialStringPtr.pointee
        guard let proposedSelRangePtr else {
            return true
        }
        let afterTheCaret: String = typed.substring(from: NSMaxRange(proposedSelRangePtr.pointee))
        let kept: String = ClubShortLabel.held(
            typed: typed as String, insteadOf: origString, afterTheCaret: afterTheCaret
        )
        if kept == typed as String {
            return true
        }
        if kept != origString {
            partialStringPtr.pointee = kept as NSString
            proposedSelRangePtr.pointee = ClubShortLabel.caret(in: kept, before: afterTheCaret)
        }
        return false
    }
}
