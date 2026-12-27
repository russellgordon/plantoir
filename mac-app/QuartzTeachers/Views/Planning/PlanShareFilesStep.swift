import AppKit
import SwiftUI

/// The look before EVERY share of unit plans (#709, reshaped by #833), a step
/// of the share's one sheet (#992): the plan's documents in two standard
/// tables, Shared and Not shared, with drag and drop between them, a move
/// button each way, a context menu on a row, one search field, a Unit popup
/// and Answer Keys Only. The ONLY place the share's question is answered in
/// the app (fix review H1).
///
/// The rows are what the launcher printed as its marker lines
/// (`PlanShareLists`), never re-read from disk, so the teacher answers about
/// exactly what the share holds. The tables are the share's own
/// (`ScriptRunner.planShareTables`), so a trip to the next step and Back
/// loses nothing.
///
/// The button that goes on is Continue, and the default, when "Share without a
/// password?" comes next: it shares nothing. It is Share only when pressing it
/// starts the share, and then no button is the default (#987, D4): a share
/// that goes out by a stray Return cannot be taken back. Alerts: "If you want
/// to encourage people to read an alert and not just automatically press
/// Return to dismiss it, avoid making any button the default button."
struct PlanShareFilesStep: View {

    // MARK: - Stored properties

    @Bindable var model: PlanShareTablesModel

    /// Whether "Share without a password?" follows (warningCases).
    let asksAboutThePasswordNext: Bool

    let goOn: () -> Void
    let cancel: () -> Void

    /// What Edit ▸ Find ▸ Find… and Edit's two moves act on.
    var filesInFront: PlanShareFilesInFront = PlanShareFilesInFront.shared

    @State var searchField: SearchFieldMade = SearchFieldMade()

    @Environment(\.controlActiveState) var controlActiveState

    // MARK: - Types

    /// The search field once it is made, held where making it draws nothing
    /// again.
    final class SearchFieldMade {

        // MARK: - Stored properties

        weak var field: NSSearchField?
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            // The by-name sentence, read before either table.
            PlanShareStepHeading(
                question: PlanSharingWording.listsSheetTitle, explanation: PlanSharingWording.listsByName,
                identifier: "planShareLists"
            )
            filters
            HStack(alignment: .top, spacing: 8) {
                tableColumn(.shared)
                moveButtons
                tableColumn(.notShared)
            }
            Text(PlanShareTableWording.ownFilesLine.replacingOccurrences(of: "{n}", with: String(model.lists.ownFiles)))
                .font(.callout)
                .foregroundStyle(.secondary)
            HStack {
                DialogHelpButton(.sharePlan)
                Button("Cancel", role: .cancel) {
                    cancel()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("planShareListsCancel")
                Spacer()
                Text(model.shareCountsSentence)
                    .font(.callout)
                    .accessibilityIdentifier("planShareCounts")
                Button(asksAboutThePasswordNext ? PlanSharingWording.listsContinueButton : PlanSharingWording.listsShareButton) {
                    goOn()
                }
                .defaultButton(isEnabled: true, isTheDefault: asksAboutThePasswordNext)
                .accessibilityIdentifier("planShareListsShare")
            }
        }
        .onChange(of: controlActiveState, initial: true) {
            if controlActiveState == .key {
                filesInFront.comeToTheFront(model, searchField: searchField.field)
            } else {
                filesInFront.leaveTheFront(model)
            }
        }
        .onDisappear {
            filesInFront.leaveTheFront(model)
        }
    }

    /// The search field, the Unit popup and Answer Keys Only: they change what
    /// both tables SHOW, never what is shared.
    var filters: some View {
        HStack(spacing: 12) {
            PlanShareSearchField(text: $model.query, made: { (field: NSSearchField) in
                searchField.field = field
            })
            .frame(minWidth: 220, maxWidth: 320)
            Picker(PlanShareTableWording.unitPopup, selection: $model.unit) {
                Text(PlanShareTableWording.allUnits).tag(String?.none)
                ForEach(model.units, id: \.self) { (unit: String) in
                    Text(unit.isEmpty ? PlanShareTableWording.noUnit : unit).tag(String?.some(unit))
                }
            }
            .pickerStyle(.menu)
            .fixedSize()
            .accessibilityIdentifier("planShareUnitPopup")
            Toggle(PlanShareTableWording.keysOnly, isOn: $model.keysOnly)
                .accessibilityIdentifier("planShareKeysOnly")
            Spacer()
        }
    }

    func tableColumn(_ table: PlanShareTable) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(model.header(for: table))
                .font(.headline)
                .accessibilityAddTraits(.isHeader)
                .accessibilityIdentifier(table == .shared ? "planShareSharedHeader" : "planShareNotSharedHeader")
            PlanShareDocumentTable(
                model: model,
                table: table,
                rows: model.documents(in: table),
                selected: model.selection[table] ?? [],
                header: model.header(for: table)
            )
            .frame(minWidth: 380, minHeight: 260)
        }
    }

    /// A move each way, acting only on the selected rows that are showing.
    /// The Edit menu has the same two, with the keys in these tips.
    var moveButtons: some View {
        VStack(spacing: 8) {
            Spacer()
            Button {
                model.moveTheSelection(to: .notShared)
            } label: {
                Image(systemName: "chevron.right")
            }
            .help(PlanShareTableWording.moveToNotSharedHelp + " (⌥⌘→)")
            .accessibilityLabel(PlanShareTableWording.moveToNotShared)
            .accessibilityHint(PlanShareTableWording.moveToNotSharedHelp)
            .disabled(model.visibleSelection(in: .shared).isEmpty)
            .accessibilityIdentifier("planShareMoveToNotShared")
            Button {
                model.moveTheSelection(to: .shared)
            } label: {
                Image(systemName: "chevron.left")
            }
            .help(PlanShareTableWording.moveToSharedHelp + " (⌥⌘←)")
            .accessibilityLabel(PlanShareTableWording.moveToShared)
            .accessibilityHint(PlanShareTableWording.moveToSharedHelp)
            .disabled(model.visibleSelection(in: .notShared).isEmpty)
            .accessibilityIdentifier("planShareMoveToShared")
            Spacer()
        }
        .frame(width: 36)
    }
}
