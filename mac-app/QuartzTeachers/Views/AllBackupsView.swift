import SwiftUI

/// Every backup in the working folder at once, and a way to delete several
/// (issue #242).
///
/// **Why it exists.** A teacher's own backups are never pruned — Russell's
/// decision, 2026-09-21: a backup made on purpose before a risky change should
/// not vanish because ten more were made after it — so deleting old ones is
/// made easy, and the teacher decides what goes. #242 first showed what they
/// took as well; no backup shows a size since 785b-7 (Russell, 2026-12-07:
/// "Don't show backup sizes at all").
///
/// A pane of its own rather than multi-selection in the sidebar: turning the
/// sidebar's list into a multiple-selection list would change how every
/// course and section row in the window is selected, to serve one group of
/// it. The table here uses the ordinary macOS idiom — ⌘-click and ⇧-click —
/// and the one Delete button says how many it will delete.
///
/// There is deliberately no "select the assistant's" shortcut. It was
/// proposed, and the plan review reasoned (from the code, not by measuring)
/// that it followed by one Delete would remove the backup an open assistant
/// conversation restores from; the delete itself
/// now refuses that one, and a shortcut that selects it is an invitation.
struct AllBackupsView: View {

    // MARK: - Stored properties

    @Environment(WorkspaceModel.self) var workspace

    /// The rows the teacher has selected, by `BackupItem.id`.
    @State var selectedIdentifiers: Set<BackupItem.ID> = []

    /// How the table is sorted: newest first until a column header is
    /// clicked (#457, the HIG sweep — Russell: yes, sort by column).
    @State var sortOrder: [KeyPathComparator<BackupRow>] = BackupRow.newestFirst

    // MARK: - Computed properties

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if workspace.backupItems.isEmpty {
                ContentUnavailableView(
                    "No Backups",
                    systemImage: "clock.arrow.circlepath",
                    description: Text("Back Up Now, in a course’s menu, saves a copy of the whole course here.")
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                Table(sortedRows, selection: $selectedIdentifiers, sortOrder: $sortOrder) {
                    TableColumn("Course", value: \.courseCode) { row in
                        Text(row.item.courseCode)
                    }
                    TableColumn("Made", value: \.backedUpAt) { row in
                        Text(row.item.whenDescription)
                    }
                    TableColumn("Made By") { row in
                        Text(madeBy(row.item, noun: workspace.classNoun(ofCourse: row.item.courseCode)))
                    }
                    TableColumn(BackupItem.keptLabel) { row in
                        Text(row.item.keptInBrief)
                    }
                }
                // Right-click acts on the rows under the pointer and selects
                // them first, as the sidebar's rows do (#457, the HIG sweep).
                .contextMenu(forSelectionType: String.self) { identifiers in
                    backupsMenu(for: identifiers)
                }
                // Delete does what the button does: to the Trash, nothing asked.
                .onDeleteCommand(perform: requestDeletingTheSelection)
                .accessibilityIdentifier("allBackupsTable")
            }
            // No row of dismissal buttons here, so Help is at the lower left,
            // level with Delete and opposite to it (HIG, Buttons ▸ Help
            // buttons: "Dialog without dismissal buttons: Lower-left or
            // lower-right corner"), with backups in the list or none (#886).
            HStack {
                DialogHelpButton(.backups)
                Spacer()
                if !workspace.backupItems.isEmpty {
                    Button(deleteButtonTitle, role: .destructive) {
                        deleteChosen(selectedItems)
                    }
                    // Greyed when nothing selected can go — including a
                    // selection of held backups only: nothing to delete,
                    // nothing to press. Held includes a Claude, Codex or
                    // GitHub Copilot session's backup elsewhere (#458), read
                    // when the pane draws: one listing of the activity
                    // folder, and the delete reads it again.
                    .disabled(!canDelete(selectedItems))
                    .accessibilityIdentifier("deleteSelectedBackupsButton")
                }
            }
        }
        .padding()
        .onChange(of: workspace.backupItems) {
            keepOnlyListedSelections()
        }
    }

    /// The table's rows, in the order the teacher sorted them.
    var sortedRows: [BackupRow] {
        return BackupRow.rows(of: workspace.backupItems, sortedBy: sortOrder)
    }

    /// The backups selected, in the list's own order.
    var selectedItems: [BackupItem] {
        var items: [BackupItem] = []
        for item in workspace.backupItems {
            if selectedIdentifiers.contains(item.id) {
                items.append(item)
            }
        }
        return items
    }

    /// "Delete 3 Backups" — the count in the label, so what one press will
    /// do is on the button itself. No ellipsis: it asks for nothing more
    /// (HIG, Menus; #899 U5b).
    var deleteButtonTitle: String {
        let count: Int = selectedItems.count
        if count == 0 {
            return "Delete Backups"
        }
        if count == 1 {
            return "Delete 1 Backup"
        }
        return "Delete \(count) Backups"
    }

    // MARK: - Functions

    /// Whether anything in `items` can be deleted: not a backup an open
    /// assistant conversation or a Claude, Codex or GitHub Copilot session holds,
    /// and none while the folder's drive is not connected (#1068).
    func canDelete(_ items: [BackupItem]) -> Bool {
        if workspace.folderIsAway {
            return false
        }
        return WorkspaceModel.deletableCount(
            of: items,
            heldPaths: WorkspaceModel.everyHeldBackupPath(inWorkingFolder: workspace.workspaceURL)
        ) > 0
    }

    /// The backups with these identifiers, in the list's own order.
    func items(withIdentifiers identifiers: Set<BackupItem.ID>) -> [BackupItem] {
        var items: [BackupItem] = []
        for item in workspace.backupItems {
            if identifiers.contains(item.id) {
                items.append(item)
            }
        }
        return items
    }

    /// The table's context menu: Restore… (one backup), Show in Finder, then
    /// Delete… last, behind a divider — the sidebar's backup row's menu, for
    /// one row or several.
    @ViewBuilder
    func backupsMenu(for identifiers: Set<BackupItem.ID>) -> some View {
        let chosen: [BackupItem] = items(withIdentifiers: identifiers)
        if !chosen.isEmpty {
            // What cannot be used now is left out, never dimmed (#1014).
            if chosen.count == 1 && !workspace.restoreOfABackupWaits(chosen[0].courseCode) {
                Button("Restore…", systemImage: "arrow.uturn.backward") {
                    selectedIdentifiers = identifiers
                    workspace.whenTheFolderIsThere {
                        workspace.backupRestoreRequest = chosen[0]
                    }
                }
            }
            if !workspace.folderIsAway {
                Button("Show in Finder", systemImage: "finder") {
                    selectedIdentifiers = identifiers
                    var urls: [URL] = []
                    for item in chosen {
                        urls.append(item.fileURL)
                    }
                    workspace.whenTheFolderIsThere {
                        NSWorkspace.shared.activateFileViewerSelecting(urls)
                    }
                }
            }
            if canDelete(chosen) {
                Divider()
                Button(chosen.count == 1 ? "Delete Backup" : "Delete \(chosen.count) Backups", systemImage: "trash", role: .destructive) {
                    selectedIdentifiers = identifiers
                    deleteChosen(chosen)
                }
            }
        }
    }

    /// Delete, pressed in the table: what the Delete button does, for what
    /// is selected — nothing when nothing selected can go.
    func requestDeletingTheSelection() {
        let chosen: [BackupItem] = selectedItems
        if canDelete(chosen) {
            deleteChosen(chosen)
        } else {
            NSSound.beep()
        }
    }

    /// Moves `chosen` to the Trash as one Undo step, nothing asked (#899
    /// U5b, round 6 Q2), and lets the selection go.
    func deleteChosen(_ chosen: [BackupItem]) {
        workspace.whenTheFolderIsThere {
            workspace.deleteBackups(chosen)
            selectedIdentifiers = []
        }
    }

    /// Who made a backup, short enough for a column. `noun` is what the
    /// backup's course calls its class pages: a club's menu copy says "The
    /// Meetings menu" (#990).
    func madeBy(_ item: BackupItem, noun: ClassNoun) -> String {
        switch item.maker {
        case .teacher:
            return "You"
        case .assistant(let sectionNumber):
            return "The assistant, Section \(sectionNumber)"
        case .menu(let sectionNumber, let inMenu):
            return "The \(SubjectMenuLayout.title(of: inMenu, noun: noun)) menu, Section \(sectionNumber)"
        }
    }

    /// Drops a selection whose backup is no longer listed — deleted here, or
    /// in another window on the same folder.
    func keepOnlyListedSelections() {
        var listed: Set<BackupItem.ID> = []
        for item in workspace.backupItems {
            listed.insert(item.id)
        }
        var stillListed: Set<BackupItem.ID> = []
        for identifier in selectedIdentifiers where listed.contains(identifier) {
            stillListed.insert(identifier)
        }
        selectedIdentifiers = stillListed
    }
}
