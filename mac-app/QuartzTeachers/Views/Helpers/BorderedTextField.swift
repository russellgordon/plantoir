import AppKit
import SwiftUI

/// The ONE style every editable text field in Plantoir wears: the bordered,
/// rounded field Course name has always had (#374, Russell 2026-09-27:
/// "every text field … should use the clearly differentiated style used for
/// Course name", never the borderless look).
///
/// This is the only place `.roundedBorder` is written, and every field wears
/// it — `TextFieldStyleScanTests` fails on any field that does not, and has
/// no allow-list (#457). (The wizard's fields and the searchable picker drew
/// a 24pt imitation of this bezel until #456; the sidebar's rename card, the
/// assistant's composer and an alert's field were exempt until #457.)
///
/// It is also where Undo and Redo inside a field reach the form (#1131,
/// `HandsOverWhatUndoChanges`).
struct BorderedTextField: ViewModifier {

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .textFieldStyle(.roundedBorder)
            .handsOverWhatUndoChanges()
    }
}

/// Tells the form what Undo or Redo inside a box left there (#1131).
///
/// AppKit changes the box's text for them without the "text changed" notice
/// typing gives, so SwiftUI never took the text, and what the teacher had
/// undone was what got saved. The box's own undo manager says when it has
/// undone or redone something, and the notice is given then.
///
/// A `TextEditor` cannot take the notice at that moment: SwiftUI puts the
/// form's text back in the box before it reads the box, and the Undo is lost.
/// Its binding is given the text instead.
struct HandsOverWhatUndoChanges: ViewModifier {

    // MARK: - Stored properties

    /// What a `TextEditor` edits; nil for a text field.
    let editorText: Binding<String>?

    /// The window this box is in, where the text being edited is found.
    @State private var boxWindow: FinishesTheEditAsItsWindowCloses.FormWindow = .init()

    @FocusState private var hasTheKeyboard: Bool

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .focused($hasTheKeyboard)
            .background(WindowAccessor { (window: NSWindow) in
                boxWindow.window = window
            })
            .onReceive(NotificationCenter.default.publisher(for: .NSUndoManagerDidUndoChange)) { notification in
                handOverTheText(changedBy: notification.object as? UndoManager)
            }
            .onReceive(NotificationCenter.default.publisher(for: .NSUndoManagerDidRedoChange)) { notification in
                handOverTheText(changedBy: notification.object as? UndoManager)
            }
    }

    // MARK: - Functions

    /// Gives the form the box's text, when `undoManager` is the one of the
    /// text being edited in this box.
    private func handOverTheText(changedBy undoManager: UndoManager?) {
        guard hasTheKeyboard, let undoManager else {
            return
        }
        guard let editor = boxWindow.window?.firstResponder as? NSTextView else {
            return
        }
        guard editor.undoManager === undoManager else {
            return
        }
        if let editorText {
            editorText.wrappedValue = editor.string
        } else {
            editor.didChangeText()
        }
    }
}

extension View {

    // MARK: - Functions

    /// The bordered style every editable text field wears (#374).
    func borderedTextField() -> some View {
        return modifier(BorderedTextField())
    }

    /// Undo and Redo inside this box reach the form. Every text field has it
    /// from `borderedTextField()`; a `TextEditor` asks for it itself, with
    /// the text it edits.
    func handsOverWhatUndoChanges(to editorText: Binding<String>? = nil) -> some View {
        return modifier(HandsOverWhatUndoChanges(editorText: editorText))
    }
}
