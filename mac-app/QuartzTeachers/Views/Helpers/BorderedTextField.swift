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
            .handsOverWhatUndoChanges(isATextEditor: false)
    }
}

/// Tells the form what Undo or Redo inside a box left there (#1131).
///
/// AppKit changes the box's text for them without the "text changed" notice
/// typing gives, so SwiftUI never took the text, and what the teacher had
/// undone was what got saved. The window's `UndoListener` gives that notice.
///
/// It listens from the moment the box is in its window, not from when the
/// box has the keyboard: SwiftUI hears of that a moment after AppKit has
/// moved it, and an Undo in between was lost (#1137).
struct HandsOverWhatUndoChanges: ViewModifier {

    // MARK: - Stored properties

    /// Whether the box is a text view of its own (a `TextEditor`), not a
    /// field, which borrows the window's field editor.
    let isATextEditor: Bool

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .background(WindowAccessor { (window: NSWindow) in
                let listener: UndoListener = UndoListener.listening(in: window)
                if isATextEditor {
                    listener.hearsTextEditors = true
                }
            })
    }
}

/// Hears the undo manager of the text being edited say that it has undone or
/// redone something, and gives the notice typing gives.
///
/// A window has one, however many boxes are in it, so an Undo gives the box
/// one notice. It lasts as long as the window does.
///
/// It listens to the notification itself, not through SwiftUI's `onReceive`:
/// that runs inside a SwiftUI update, where a `TextEditor` gets the form's
/// old text back before the form has taken the new, and the Undo is lost.
@MainActor
final class UndoListener: NSObject {

    // MARK: - Stored properties

    /// Each window's listener. The windows are held weakly, and a window's
    /// listener goes with it.
    private static let listeners: NSMapTable<NSWindow, UndoListener> = NSMapTable.weakToStrongObjects()

    /// The window whose boxes this hears, where the text being edited is
    /// found. Held weakly, so listening keeps no window.
    private weak var window: NSWindow?

    /// Whether a `TextEditor` in the window asked to be heard. Another kind
    /// of text view (`ClassDatesTextBox`) looks after its own Undo, and no
    /// window holds both.
    var hearsTextEditors: Bool = false

    /// Watches which control has the keyboard (`aBoxIsEntered`).
    private var watchOnTheKeyboard: NSKeyValueObservation?

    // MARK: - Initializer

    private init(window: NSWindow) {
        self.window = window
        super.init()
        NotificationCenter.default.addObserver(
            self, selector: #selector(somethingWasUndoneOrRedone), name: .NSUndoManagerDidUndoChange, object: nil
        )
        NotificationCenter.default.addObserver(
            self, selector: #selector(somethingWasUndoneOrRedone), name: .NSUndoManagerDidRedoChange, object: nil
        )
        NotificationCenter.default.addObserver(
            self, selector: #selector(anEditHasEnded), name: NSText.didEndEditingNotification, object: nil
        )
        watchOnTheKeyboard = window.observe(\.firstResponder) { [weak self] (_: NSWindow, _: NSKeyValueObservedChange<NSResponder?>) in
            MainActor.assumeIsolated {
                self?.aBoxIsEntered()
            }
        }
    }

    // MARK: - Functions

    /// The window's listener, made for the first box in it.
    static func listening(in window: NSWindow) -> UndoListener {
        if let already = listeners.object(forKey: window) {
            return already
        }
        let listener: UndoListener = UndoListener(window: window)
        listeners.setObject(listener, forKey: window)
        return listener
    }

    @objc private func somethingWasUndoneOrRedone(_ notification: Notification) {
        guard let undoManager = notification.object as? UndoManager else {
            return
        }
        guard let editor = window?.firstResponder as? NSTextView else {
            return
        }
        guard editor.isFieldEditor || hearsTextEditors else {
            return
        }
        if editor.undoManager === undoManager {
            editor.didChangeText()
        }
    }

    /// A field that is entered starts with nothing to undo (#1155).
    ///
    /// SwiftUI has ONE field editor for every field in every window, and
    /// AppKit gives it a new undo manager for a field only if the edit before
    /// was ended. A window that goes while a box in it is being typed in never
    /// ends that edit, so the next field entered, in any window, was handed
    /// the typing of the box that is gone. Undoing it asked for characters
    /// that are not there, which raises, and quits Plantoir.
    private func aBoxIsEntered() {
        guard let window, let editor = window.firstResponder as? NSTextView, editor.isFieldEditor else {
            return
        }
        // The window's own holds other work, such as the footer's typing.
        if let undoManager = editor.undoManager, undoManager !== window.undoManager {
            editor.breakUndoCoalescing()
            undoManager.removeAllActions()
        }
    }

    /// Takes the typing in `box`, a text view of its own, out of the undo
    /// manager it is in, and nothing else. Needed whenever its text is set by
    /// code: AppKit does not forget the typing itself, and undoing it would
    /// ask for characters that are not there, which raises (#1155).
    static func forgetTheTyping(in box: NSTextView) {
        guard let storage = box.textStorage else {
            return
        }
        box.breakUndoCoalescing()
        box.undoManager?.removeAllActions(withTarget: storage)
    }

    /// A box of its own (the footer's `TextEditor`) is left: what was typed
    /// in it can no longer be undone letter by letter, as AppKit has it for
    /// a field. From here on it is one step on the working folder's list.
    ///
    /// AppKit says this as the box gives up the keyboard, before another box
    /// has it. The typing is in the window's undo manager, by the box's text
    /// storage; only that is taken out, never another's actions.
    @objc private func anEditHasEnded(_ notification: Notification) {
        guard hearsTextEditors, let window else {
            return
        }
        guard let box = notification.object as? NSTextView, !box.isFieldEditor, box.window === window else {
            return
        }
        UndoListener.forgetTheTyping(in: box)
    }
}

extension View {

    // MARK: - Functions

    /// The bordered style every editable text field wears (#374).
    func borderedTextField() -> some View {
        return modifier(BorderedTextField())
    }

    /// Undo and Redo inside this box reach the form. Every text field has it
    /// from `borderedTextField()`; a `TextEditor` asks for it itself.
    func handsOverWhatUndoChanges(isATextEditor: Bool) -> some View {
        return modifier(HandsOverWhatUndoChanges(isATextEditor: isATextEditor))
    }
}
