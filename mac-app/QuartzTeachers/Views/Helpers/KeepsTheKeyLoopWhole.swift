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
/// next press of Tab. That mends the way forward only: the row's first view
/// still pointed back at its last, so Shift+Tab stayed in the row
/// (`testShiftTabLeavesTheChosenRow`), and the row is linked to its table too.
/// HIG, Focus and selection: "Ensure that focus moves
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
                self?.linkTheRowBackToItsTable()
            }
        }
    }

    /// While something in a table's row has the keyboard: the table comes
    /// before the row's first view, so Shift+Tab goes from the row to the table.
    private func linkTheRowBackToItsTable() {
        guard let focused = window?.firstResponder as? NSView else {
            return
        }
        // Asking for a next view makes the window work its loop out now, so
        // that doing it later does not undo the link made here.
        _ = focused.nextValidKeyView
        var place: NSView? = focused
        while let view = place, !(view is NSTableRowView) {
            place = view.superview
        }
        guard let rowView = place, let table = rowView.superview as? NSTableView else {
            return
        }
        if rowView.previousKeyView !== table {
            table.nextKeyView = rowView
        }
    }
}
