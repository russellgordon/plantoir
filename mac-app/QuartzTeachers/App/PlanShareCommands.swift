import AppKit
import Observation
import SwiftUI

/// The files step of a share's sheet, while that sheet is the window with the
/// keys: what the Edit menu's Find… and its two moves act on (#992).
///
/// Set by the step itself (`PlanShareFilesStep`) as its window gains and loses
/// the keys, so with two windows sharing at once the menu acts on the one in
/// front.
@MainActor
@Observable
final class PlanShareFilesInFront {

    // MARK: - Stored properties

    static let shared: PlanShareFilesInFront = PlanShareFilesInFront()

    private(set) var tables: PlanShareTablesModel?

    @ObservationIgnored private weak var searchField: NSSearchField?

    // MARK: - Functions

    func comeToTheFront(_ tables: PlanShareTablesModel, searchField: NSSearchField?) {
        self.tables = tables
        self.searchField = searchField
    }

    /// Only the step in front leaves: one that has already lost the keys to
    /// another sheet's files changes nothing.
    func leaveTheFront(_ tables: PlanShareTablesModel) {
        if self.tables === tables {
            self.tables = nil
            searchField = nil
        }
    }

    /// Whether a move would move anything.
    func canMove(to destination: PlanShareTable) -> Bool {
        guard let tables else {
            return false
        }
        return !tables.visibleSelection(in: destination.other).isEmpty
    }

    func move(to destination: PlanShareTable) {
        tables?.moveTheSelection(to: destination)
    }

    /// Find… puts the cursor in the step's search field.
    func find() {
        if let searchField {
            searchField.window?.makeFirstResponder(searchField)
        }
    }
}

/// Edit ▸ Find ▸ Find…, Edit ▸ Move to Shared and Edit ▸ Move to Not Shared,
/// for the files of a share of unit plans (unitPlanning.share.oneSheet.moving;
/// Russell, ruling 154, J1).
///
/// The menu bar,
/// https://developer.apple.com/design/human-interface-guidelines/the-menu-bar:
/// "Putting commands in the menu bar makes them easier for people to find,
/// lets you assign keyboard shortcuts to them". The arrow points the way the
/// file goes. Neither key is in the Keyboards page's list of the system's own.
struct PlanShareCommands: Commands {

    // MARK: - Stored properties

    var files: PlanShareFilesInFront = PlanShareFilesInFront.shared

    // MARK: - Body

    var body: some Commands {
        CommandGroup(after: .textEditing) {
            Divider()
            Menu("Find") {
                PlanShareFindButton(files: files)
            }
            Divider()
            PlanShareMoveButton(files: files, destination: .shared)
            PlanShareMoveButton(files: files, destination: .notShared)
        }
    }
}

/// Edit ▸ Find ▸ Find…. A view of its own, as the Undo items are, so that
/// it is drawn again as the files change.
struct PlanShareFindButton: View {

    // MARK: - Stored properties

    let files: PlanShareFilesInFront

    // MARK: - Body

    var body: some View {
        Button("Find…") {
            files.find()
        }
        .keyboardShortcut("f", modifiers: .command)
        .disabled(files.tables == nil)
    }
}

/// Edit ▸ Move to Shared, or Edit ▸ Move to Not Shared.
struct PlanShareMoveButton: View {

    // MARK: - Stored properties

    let files: PlanShareFilesInFront
    let destination: PlanShareTable

    // MARK: - Body

    var body: some View {
        Button(destination == .shared ? PlanShareTableWording.moveToShared : PlanShareTableWording.moveToNotShared) {
            files.move(to: destination)
        }
        .keyboardShortcut(destination == .shared ? .leftArrow : .rightArrow, modifiers: [.option, .command])
        .disabled(!files.canMove(to: destination))
    }
}
