import AppKit
import SwiftUI

/// Put behind a `Table` that always has a row chosen: the Tab key goes into
/// the chosen row and out again (#1235).
///
/// When the chosen row changes, AppKit links that row's views in a ring of
/// their own, and nothing links them to the rest of the window again, so the
/// Tab key went from the row's box back to the row's box for ever (measured
/// in `ProblemExplanationPaneTests`). The window works its key loop out again
/// each time something else gets the keyboard, so the loop is whole by the
/// next press of Tab. HIG, Focus and selection: "Ensure that focus moves
/// through your custom views in ways that make sense."
struct KeepsTheKeyLoopWhole: NSViewRepresentable {

    // MARK: - Functions

    func makeNSView(context: Context) -> KeyLoopPlace {
        return KeyLoopPlace()
    }

    func updateNSView(_ place: KeyLoopPlace, context: Context) {
    }
}

/// Watches what has the keyboard in whichever window it is in.
final class KeyLoopPlace: NSView {

    // MARK: - Stored properties

    private var watch: NSKeyValueObservation? = nil

    // MARK: - Functions

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        watch = window?.observe(\.firstResponder) { [weak self] (_: NSWindow, _: NSKeyValueObservedChange<NSResponder?>) in
            // AppKit changes the first responder on the main thread only.
            MainActor.assumeIsolated {
                self?.window?.recalculateKeyViewLoop()
            }
        }
    }
}
