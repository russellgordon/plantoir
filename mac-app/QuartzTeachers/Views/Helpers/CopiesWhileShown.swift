import AppKit
import SwiftUI

/// Edit ▸ Copy copies `text` while the view this is put behind is shown,
/// whatever in the window has the keyboard, unless that has something of its
/// own to copy (#1235, ruling 306.4).
///
/// `.onCopyCommand` answers only while the keyboard is inside the view, and
/// the Problems tab has a problem chosen from the moment it opens, before
/// anything in it is clicked. Giving the list the keyboard instead would take
/// it from the sidebar. So the answer stands in the window's responder chain
/// just after the window itself: selected text in a box or on the website is
/// asked first and keeps the command.
struct CopiesWhileShown: NSViewRepresentable {

    // MARK: - Stored properties

    /// What is copied, or nil to dim the command.
    let text: String?

    // MARK: - Functions

    func makeNSView(context: Context) -> CopyAnswerPlace {
        let place: CopyAnswerPlace = CopyAnswerPlace()
        place.answer.text = text
        return place
    }

    func updateNSView(_ place: CopyAnswerPlace, context: Context) {
        place.answer.text = text
    }

    static func dismantleNSView(_ place: CopyAnswerPlace, coordinator: ()) {
        place.answer.leave()
    }
}

/// Keeps the answer in the chain of whichever window it is in.
final class CopyAnswerPlace: NSView {

    // MARK: - Stored properties

    let answer: CopyAnswer = CopyAnswer(pasteboard: .general)

    // MARK: - Functions

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        answer.leave()
        if let window {
            answer.join(window)
        }
    }
}

/// What answers Edit ▸ Copy.
final class CopyAnswer: NSResponder, NSMenuItemValidation {

    // MARK: - Stored properties

    var text: String? = nil
    let pasteboard: NSPasteboard
    private weak var window: NSWindow? = nil

    // MARK: - Initializer

    init(pasteboard: NSPasteboard) {
        self.pasteboard = pasteboard
        super.init()
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) {
        fatalError("made in code only")
    }

    // MARK: - Functions

    /// Stands just after `window` in its chain.
    func join(_ window: NSWindow) {
        nextResponder = window.nextResponder
        window.nextResponder = self
        self.window = window
    }

    /// Steps out of the chain, which does not keep what stands in it alive.
    func leave() {
        var before: NSResponder? = window
        while let asked = before {
            if asked.nextResponder === self {
                asked.nextResponder = nextResponder
                break
            }
            before = asked.nextResponder
        }
        nextResponder = nil
        window = nil
    }

    @objc func copy(_ sender: Any?) {
        guard let text else {
            return
        }
        pasteboard.clearContents()
        pasteboard.setString(text, forType: .string)
    }

    /// Dimmed with nothing chosen, and while a sheet is over the window.
    func validateMenuItem(_ menuItem: NSMenuItem) -> Bool {
        return text != nil && window?.attachedSheet == nil
    }
}
