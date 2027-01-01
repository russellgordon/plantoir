import AppKit
import SwiftUI

/// Put behind a `Table` with a control in its rows: the Tab key goes into the
/// chosen row and on, and Shift+Tab goes back, as anywhere else (#1235, #1260).
///
/// When the chosen row changes, AppKit links that row's views in a ring of
/// their own, so the Tab key went round inside the row for ever, one way or
/// both (walked in `KeyboardLeavesTheRowTests`). Each time something else gets
/// the keyboard, or the rows change, the window works its key loop out again
/// and the row is put in its place: after its table, before what follows it.
/// The first alone leaves the ring closed in one direction (measured,
/// 2027-01-01).
/// HIG, Focus and selection: "Ensure that focus moves
/// through your custom views in ways that make sense."
struct KeepsTheKeyLoopWhole<Rows: Equatable>: NSViewRepresentable {

    // MARK: - Stored properties

    /// What the list's rows are. When it changes, AppKit may have linked the
    /// chosen row's views in a ring again while the keyboard stood in it.
    let rows: Rows

    /// Told which window the list is in, for a list that asks.
    var keyboard: ListKeyboard? = nil

    // MARK: - Functions

    func makeNSView(context: Context) -> KeyLoopPlace {
        let place: KeyLoopPlace = KeyLoopPlace()
        place.keyboard = keyboard
        return place
    }

    func updateNSView(_ place: KeyLoopPlace, context: Context) {
        place.rowsChanged()
    }
}

/// What has the keyboard in a list's window, for the list's own Space key: a
/// box or a button in a row takes Space itself, and the list leaves it to it.
@MainActor
final class ListKeyboard {

    // MARK: - Stored properties

    weak var window: NSWindow? = nil

    // MARK: - Computed properties

    /// The list itself, and not a control in one of its rows.
    var isOnTheList: Bool {
        return window?.firstResponder is NSTableView
    }
}

extension View {

    /// Space on a list ticks its chosen row, once for each press. `tick` says
    /// whether there was a row to tick.
    func spaceTicksTheChosenRow(_ keyboard: ListKeyboard, tick: @escaping () -> Bool) -> some View {
        return onKeyPress(.space, phases: [.down, .repeat]) { (press: KeyPress) in
            if !keyboard.isOnTheList {
                return .ignored
            }
            // Held down: the row was ticked by the press.
            if press.phase == .repeat {
                return .handled
            }
            return tick() ? .handled : .ignored
        }
    }
}

/// Watches what has the keyboard in whichever window it is in.
final class KeyLoopPlace: NSView {

    // MARK: - Stored properties

    private var watch: NSKeyValueObservation? = nil

    var keyboard: ListKeyboard? = nil

    // MARK: - Functions

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        keyboard?.window = window
        watch = window?.observe(\.firstResponder) { [weak self] (_: NSWindow, _: NSKeyValueObservedChange<NSResponder?>) in
            // AppKit changes the first responder on the main thread only.
            MainActor.assumeIsolated {
                self?.makeTheLoopWhole()
            }
        }
    }

    /// Once the table has drawn its new rows. SwiftUI gives no word of that;
    /// by the next turn of the run loop it had (measured on macOS 26, in
    /// `testTheRowsChangeWhileTheBoxHasTheKeyboard`).
    func rowsChanged() {
        RunLoop.main.perform(inModes: [.default]) { [weak self] in
            MainActor.assumeIsolated {
                self?.makeTheLoopWhole()
            }
        }
    }

    private func makeTheLoopWhole() {
        window?.recalculateKeyViewLoop()
        putTheRowInItsPlace()
    }

    /// The row with the keyboard comes after its table and before what follows
    /// it, both ways.
    private func putTheRowInItsPlace() {
        guard let focused = window?.firstResponder as? NSView else {
            return
        }
        // Asking for a next view makes the window work its loop out now, so
        // that doing it later does not undo the links made here.
        _ = focused.nextValidKeyView
        guard let row = KeyLoopPlace.row(holding: focused), let table = row.superview as? NSTableView,
              let lastInRow = row.previousKeyView, lastInRow !== table else {
            return
        }
        var following: NSView? = lastInRow.nextKeyView
        if following == nil || following === row {
            following = table.nextKeyView
        }
        table.nextKeyView = row
        if let following, !following.isDescendant(of: table) {
            lastInRow.nextKeyView = following
        }
    }

    /// The table row `view` is in.
    private static func row(holding view: NSView) -> NSTableRowView? {
        var place: NSView? = view
        while let here = place {
            if let row = here as? NSTableRowView {
                return row
            }
            place = here.superview
        }
        return nil
    }
}
