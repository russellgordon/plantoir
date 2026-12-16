import AppKit
import Observation
import SwiftUI

/// Edit ▸ Undo (⌘Z) and Edit ▸ Redo (⇧⌘Z) for the one list (#899 u7-14,
/// U7g, #989). Apple's "Undo and redo": "Place undo and redo commands in the
/// Edit menu and support the standard keyboard shortcuts. Mac users expect to
/// find undo and redo at the top of the Edit menu; they also expect to use
/// Command–Z and Shift–Command–Z to perform undo and redo, respectively."
///
/// The items exist only in live mode (`EditUndoMode`): with the switch off
/// the Edit menu is the system's own, exactly as before. In live mode they
/// replace the system's group, so the case the system used to cover is built
/// back here: while a text field has focus they undo and redo typing in
/// that field (Russell, #989: "Typing in a text field keeps its own undo."),
/// and while a sheet or an alert is open the list's items are greyed
/// (2026-11-19 ruling 1). The keys belong to these visible items; nothing
/// else catches them.
struct EditUndoCommands: Commands {

    // MARK: - Stored properties

    var model: EditUndoCommandsModel?

    // MARK: - Body

    var body: some Commands {
        if let model {
            CommandGroup(replacing: .undoRedo) {
                EditUndoButton(model: model, direction: .backward)
                EditUndoButton(model: model, direction: .forward)
            }
        }
    }
}

/// One of the two items, titled and greyed as the model says.
struct EditUndoButton: View {

    // MARK: - Stored properties

    var model: EditUndoCommandsModel

    let direction: UndoDirection

    // MARK: - Body

    var body: some View {
        let item: EditUndoItem = model.item(direction)
        Button(item.title) {
            Task { @MainActor in
                await model.choose(direction)
            }
        }
        .keyboardShortcut(EditUndoCommandsModel.shortcut(direction))
        .disabled(!item.isEnabled)
    }
}

/// The one seam for whether the items exist: live mode only. The switch
/// itself goes in u7-21; this stays as the mode.
@MainActor
enum EditUndoMode {

    // MARK: - Stored properties

    /// Set by a test; nil reads the switch.
    static var isLiveForATest: Bool?

    // MARK: - Computed properties

    static var isLive: Bool {
        if let isLiveForATest {
            return isLiveForATest
        }
        return UndoSwitch.undoJournalIsLive
    }
}

/// Where a chosen item goes.
nonisolated enum EditUndoRoute: Equatable, Sendable {
    /// The focused text field's own undo or redo of typing.
    case typing
    /// The one list's newest step.
    case theList
    /// Nothing: the item is greyed.
    case greyed
}

/// One item as the menu shows it.
nonisolated struct EditUndoItem: Equatable, Sendable {

    // MARK: - Stored properties

    let title: String

    let isEnabled: Bool

    let route: EditUndoRoute
}

/// What the key window holds, read on the main actor when the items are
/// drawn and when one is chosen.
nonisolated struct EditUndoFocus: Equatable, Sendable {

    // MARK: - Stored properties

    /// A sheet or an alert is open (2026-11-19 ruling 1).
    let sheetOrAlertIsOpen: Bool

    /// A text field has focus.
    let textFieldHasFocus: Bool

    /// The field's own titles ("Undo Typing"), nil when it has nothing to
    /// undo or redo.
    let typingUndoTitle: String?

    let typingRedoTitle: String?

    // MARK: - Computed properties

    static var nothing: EditUndoFocus {
        return EditUndoFocus(sheetOrAlertIsOpen: false, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
    }

    // MARK: - Functions

    /// The key window as it is now.
    @MainActor
    static func now() -> EditUndoFocus {
        let keyWindow: NSWindow? = NSApp.keyWindow
        var sheetOpen: Bool = NSApp.modalWindow != nil
        if let keyWindow {
            if keyWindow.isSheet || keyWindow.attachedSheet != nil {
                sheetOpen = true
            }
        }
        guard let textView = keyWindow?.firstResponder as? NSTextView, textView.isEditable else {
            return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: false, typingUndoTitle: nil, typingRedoTitle: nil)
        }
        var undoTitle: String? = nil
        var redoTitle: String? = nil
        if let manager = textView.undoManager {
            if manager.canUndo {
                undoTitle = manager.undoMenuItemTitle
            }
            if manager.canRedo {
                redoTitle = manager.redoMenuItemTitle
            }
        }
        return EditUndoFocus(sheetOrAlertIsOpen: sheetOpen, textFieldHasFocus: true, typingUndoTitle: undoTitle, typingRedoTitle: redoTitle)
    }
}

/// The items' titles, whether each can be chosen, and what choosing one
/// does.
@MainActor
@Observable
final class EditUndoCommandsModel {

    // MARK: - Stored properties

    let menuState: UndoMenuState

    /// Bumped at each moment the key window's focus may have changed, so
    /// the items are drawn again (focus itself is not observed).
    private(set) var focusChanges: Int = 0

    @ObservationIgnored let focus: @MainActor () -> EditUndoFocus

    /// The list's move, run off the main actor.
    @ObservationIgnored let move: @Sendable (UndoDirection) async -> UndoOutcome

    /// The focused text field's own undo or redo.
    @ObservationIgnored let typing: @MainActor (UndoDirection) -> Void

    /// Shows the step's course: its code and its working folder's path.
    @ObservationIgnored let showCourse: @MainActor (_ course: String, _ folderPath: String?) -> Void

    /// Says one of the contract's sentences once.
    @ObservationIgnored let say: @MainActor (String) -> Void

    @ObservationIgnored private var listening: Task<Void, Never>?

    // MARK: - Initializer

    init(
        menuState: UndoMenuState,
        focus: @escaping @MainActor () -> EditUndoFocus,
        move: @escaping @Sendable (UndoDirection) async -> UndoOutcome,
        typing: @escaping @MainActor (UndoDirection) -> Void,
        showCourse: @escaping @MainActor (_ course: String, _ folderPath: String?) -> Void,
        say: @escaping @MainActor (String) -> Void
    ) {
        self.menuState = menuState
        self.focus = focus
        self.move = move
        self.typing = typing
        self.showCourse = showCourse
        self.say = say
    }

    // MARK: - Functions

    /// The app's model, live mode only: nil with the switch off, so the
    /// Edit menu is the system's own, exactly as before.
    static func forTheApp() -> EditUndoCommandsModel? {
        return nil
    }

    /// ⌘Z for Undo, ⇧⌘Z for Redo.
    nonisolated static func shortcut(_ direction: UndoDirection) -> KeyboardShortcut {
        if direction == .backward {
            return KeyboardShortcut("z", modifiers: [.command])
        }
        return KeyboardShortcut("z", modifiers: [.command, .shift])
    }

    /// The item as the menu shows it now.
    func item(_ direction: UndoDirection) -> EditUndoItem {
        return EditUndoItem(title: UndoMenuTitles.word(direction), isEnabled: false, route: .greyed)
    }

    /// Runs the item chosen.
    func choose(_ direction: UndoDirection) async {
    }
}
