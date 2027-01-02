import AppKit

/// Edit ▸ Copy while the Problems tab shows: it copies the chosen problem
/// (#1235, ruling 306.4), unless a text box or the website has the keyboard.
/// Those take the command themselves, and dim it with nothing selected.
///
/// The command is the system's own visible Edit ▸ Copy. macOS asks what has
/// the keyboard first, then the window, and the app's delegate last, so
/// a box or the website keeps the command, and nothing is
/// put in the window to answer it (ruling 385). HIG, The menu bar: "If a menu
/// bar item isn’t actionable, disable the action instead of hiding it from
/// the menu."
///
/// Rejected: `.onCopyCommand`, which answers only while the keyboard is inside
/// the tab; and a Copy item of Plantoir's own in place of the system's, which
/// could not know that text has been selected until the menu is drawn again,
/// so ⌘C in a box would be refused.
enum CopyTheChosenProblem {

    // MARK: - Stored properties

    /// The window in front; a test names its own.
    static var windowInFront: @MainActor () -> NSWindow? = theKeyWindow

    /// Where the problem is copied to; a test names its own.
    static var pasteboard: NSPasteboard = .general

    // MARK: - Functions

    static func theKeyWindow() -> NSWindow? {
        return NSApp.keyWindow
    }

    /// What Edit ▸ Copy copies in `keyWindow`, or nil to dim it: nothing
    /// chosen, another tab showing, or a sheet over the window.
    static func text(in keyWindow: NSWindow?, among models: [WorkspaceModel] = WorkspaceModel.windowModels) -> String? {
        guard let keyWindow, keyWindow.attachedSheet == nil else {
            return nil
        }
        for model in models where model.window === keyWindow {
            return model.chosenProblem?.text
        }
        return nil
    }

    /// Puts `text` on `pasteboard` in place of what it held.
    static func put(_ text: String, on pasteboard: NSPasteboard) {
        pasteboard.clearContents()
        pasteboard.setString(text, forType: .string)
    }
}

/// The problem chosen on a window's Problems tab, while that tab shows.
struct ChosenProblem: Equatable {

    // MARK: - Stored properties

    /// Which Problems tab said so: one that goes away after another has come
    /// must not take the other's answer with it.
    let tab: UUID

    let text: String
}

extension AppDelegate: NSMenuItemValidation {

    // MARK: - Functions

    @objc func copy(_ sender: Any?) {
        guard let text = CopyTheChosenProblem.text(in: CopyTheChosenProblem.windowInFront()) else {
            return
        }
        CopyTheChosenProblem.put(text, on: CopyTheChosenProblem.pasteboard)
    }

    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        if menuItem.action == #selector(AppDelegate.copy(_:)) {
            return CopyTheChosenProblem.text(in: CopyTheChosenProblem.windowInFront()) != nil
        }
        return true
    }
}
