import SwiftUI

extension EnvironmentValues {

    // MARK: - Stored properties

    /// What writes Course Settings' changes; nil outside Course Settings
    /// (the new-course wizard shares some of the same fields).
    @Entry var settingsAutosave: SettingsAutosave? = nil
}

/// The one thing every typed setting in Course Settings carries (#986): it
/// tells the autosave when the field has the keyboard, and when the edit
/// ends (Return, leaving the field, or the field leaving the window), so a
/// half-typed value is never written.
struct WrittenWhenTheEditEnds: ViewModifier {

    // MARK: - Stored properties

    /// The top-level setting the field types into.
    let key: String

    /// What is typed, for a box that is also written after a pause in
    /// typing; nil for a field that is not.
    let textThatMayPause: String?

    @Environment(\.settingsAutosave) var autosave: SettingsAutosave?

    @FocusState var hasTheKeyboard: Bool

    @State var field: UUID = UUID()

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .focused($hasTheKeyboard)
            .onSubmit {
                autosave?.editEnded(field: field)
            }
            .onChange(of: hasTheKeyboard, initial: true) { (_: Bool, hasItNow: Bool) in
                if hasItNow {
                    autosave?.editBegan(field: field, key: key)
                } else {
                    autosave?.fieldWasLeft(field: field)
                }
            }
            .task(id: textThatMayPause) {
                // Typing again cancels this and starts another.
                if textThatMayPause != nil && hasTheKeyboard {
                    await autosave?.editMayPause(field: field)
                }
            }
            .onDisappear {
                autosave?.fieldWasLeft(field: field)
            }
    }
}

/// Closing the window the form is in finishes what is being typed in it
/// (#986): the window's own close is the event, since a closed window's
/// fields may keep the keyboard and never disappear.
struct FinishesTheEditAsItsWindowCloses: ViewModifier {

    // MARK: - Types

    /// The form's window, held weakly: the window holds the form, so a form
    /// that held its window would keep both after the window closed.
    @MainActor
    final class FormWindow {

        // MARK: - Stored properties

        weak var window: NSWindow? = nil
    }

    // MARK: - Stored properties

    let autosave: SettingsAutosave

    @State var formWindow: FormWindow = FormWindow()

    // MARK: - Body

    func body(content: Content) -> some View {
        content
            .background(WindowAccessor { window in
                formWindow.window = window
            })
            .onReceive(NotificationCenter.default.publisher(for: NSWindow.willCloseNotification)) { notification in
                let closingWindow: NSWindow? = notification.object as? NSWindow
                if let closingWindow, closingWindow === formWindow.window {
                    autosave.finishWhatIsBeingTyped()
                }
            }
    }
}

extension View {

    // MARK: - Functions

    /// What is typed in this form is finished as its window closes.
    func finishesTheEditAsItsWindowCloses(_ autosave: SettingsAutosave) -> some View {
        return modifier(FinishesTheEditAsItsWindowCloses(autosave: autosave))
    }

    /// Course Settings writes this field's setting when the edit ends.
    func writtenWhenTheEditEnds(_ key: String, orAfterAPauseIn text: String? = nil) -> some View {
        return modifier(WrittenWhenTheEditEnds(key: key, textThatMayPause: text))
    }
}
