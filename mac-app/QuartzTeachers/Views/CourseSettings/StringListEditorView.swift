import SwiftUI

/// A rename the teacher is part way through typing.
struct PendingRename: Identifiable {

    // MARK: - Stored properties

    let item: String

    /// The name a rename from this folder was heading for when it stopped, or
    /// nil when nothing was interrupted. Settled ONCE, when the sheet opens,
    /// because answering it touches the filesystem — asked from inside the
    /// view's body it would be a handful of `stat` calls per keystroke.
    ///
    /// The TARGET rather than a yes/no, so that the clash check can be relaxed
    /// for exactly the rename that was interrupted and for no other: a teacher
    /// who opens this sheet and types a different name gets the ordinary
    /// refusal back.
    let interruptedRenameTarget: String?

    // MARK: - Computed properties

    var id: String { return item }
}

/// What happened to a list, for the sake of what the teacher is told
/// afterwards. Adding a folder now creates it on disk and removing one
/// deliberately does not delete it, and neither is guessable from the button.
enum ListChange {
    case added
    case removed
}

/// What a caller made of an attempted rename.
enum RenameResult {

    /// It worked. The sentence is shown afterwards, and says what moved.
    case renamed(String)

    /// It did not. The sentence is shown inside the sheet, which stays open so
    /// the teacher can type a different name rather than start again.
    case failed(String)

    /// Its step, the settings file alone, stopped part way and could not
    /// be finished at once (#899, the settings sweep's MEDIUM): the sheet
    /// stays open and shows the same alert as the other settings.
    case couldNotFinish(SettingPutBackOffer)
}

/// An explanation of why an item cannot be removed.
struct ActiveExplanation: Identifiable {

    // MARK: - Stored properties

    let item: String
    let reason: String

    // MARK: - Computed properties

    var id: String { return item }
}

/// Edits a list of names (folders or files): a standard macOS table of the
/// entries with + and − at its lower left (issue #266). + opens a small
/// popover to type a new name into; − removes the selected entry, and so do
/// the Delete key and the row's menu — all three through `requestRemoval(of:)`.
/// Nothing is asked. On an entry the course needs, − is greyed, Delete does
/// nothing and the row's menu leaves Remove out (#986, ruling 209.24K,
/// `specialNames.neededItemsAreGreyed`).
///
/// For FILE lists, the ".md" extension is a storage detail the scripts
/// need but teachers should not have to think about: it is hidden in the
/// display and appended automatically when a new name is added.
struct StringListEditorView: View {

    // MARK: - Stored properties

    let title: String

    /// Says which course, screen and list a blocked removal happened in, for
    /// the trail line (#171). REQUIRED, with no default, so a new call site
    /// cannot leave the course out of that line.
    let removalTrail: RemovalTrail

    /// True for Markdown file lists: hide ".md" in the UI, append it in
    /// the stored value.
    var hidesMarkdownExtension: Bool = false

    @Binding var items: [String]

    var onRemove: ((String) -> Void)? = nil
    var onAdd: ((String) -> Void)? = nil
    var protection: ((String) -> ItemProtection)? = nil

    /// The protection asked at the moment a teacher ACTS on a row — nil to
    /// ask `protection` again. The rows are DRAWN from `protection`, which
    /// Course Settings answers from one walk of the course folder per drawing;
    /// a decision is taken afresh, because the marks floor depends on what is
    /// on disk and a folder deleted in Finder since the list was drawn must
    /// count as gone (issue #152, `gradedFolders.floor`).
    var protectionWhenActedOn: ((String) -> ItemProtection)? = nil

    /// Draws the list again, when an act found its row needed though it was
    /// drawn as one that may go.
    var neededSinceDrawn: (() -> Void)? = nil

    /// Why a proposed new name cannot be used, or nil when it can. Pure and
    /// asked on every keystroke, so the Rename button can be disabled with the
    /// reason showing rather than refusing after the fact.
    var renameProblem: ((_ oldName: String, _ newName: String, _ finishing: Bool) -> String?)? = nil

    /// Whether what `renameProblem` says is about the course being busy, and
    /// not about the name typed.
    var courseIsBusy: () -> Bool = { return false }

    /// Asked once when the rename sheet opens, not on every keystroke: it
    /// touches the filesystem.
    var interruptedRenameTarget: ((_ oldName: String) -> String?)? = nil

    /// Performs the rename. Supplying this is what puts the rename control on
    /// the rows — file lists and the New Course Wizard leave it nil, the
    /// wizard because its course does not exist on disk yet.
    /// Performs the rename. `async`, and that is not decoration: it moves
    /// folders and then reads every Markdown page in the course. On a local
    /// disk that is milliseconds, but Obsidian vaults commonly live in iCloud
    /// Drive, where reading a page that has been evicted downloads it first —
    /// so on the main thread this would freeze the whole app for as long as
    /// the network takes, once per page.
    var onRename: ((_ oldName: String, _ newName: String) async -> RenameResult)? = nil

    /// The working folder's drive is not connected (#1068, ruling 225.5): a
    /// rename moves a folder on it, so every way to Rename… waits for it.
    var folderIsAway: Bool = false

    /// Begins a Rename… only when the working folder is there (#1068, ruling
    /// 225.5). Given with `onRename`.
    var whenTheFolderIsThere: (_ command: @escaping @MainActor () -> Void) -> Void = { command in
        command()
    }

    /// The answer to the alert a rename that could not finish shows (#899):
    /// the sentence the sheet shows when Put It Back fails too, nil
    /// otherwise.
    var onRenamePutBackAnswer: ((_ answer: SettingPutBackAnswer, _ offer: SettingPutBackOffer) -> String?)? = nil

    /// Whether the rename under way has begun its check and swap, after
    /// which halting it would leave it part way (#899 U4b). Until then it is
    /// only planning, which writes nothing, so Cancel halts it (the HIG's
    /// progress indicators: let people halt processing when it is feasible).
    /// Nil: Cancel is disabled for the whole rename.
    var renameCanNoLongerBeHalted: (() -> Bool)? = nil

    /// Something to tell the teacher after the list changed. Returning nil
    /// says nothing.
    var noticeAfterChange: ((_ name: String, _ change: ListChange) -> String?)? = nil

    /// What adding a name makes on disk, awaited while the add popover stays
    /// open, its Add greyed with a spinner (#899 u7-11b-3, Round 19 number
    /// 2): Course Settings' Add Folder, whose folders are a step that waits
    /// for the Undo list. Answers the notice, as `noticeAfterChange` does.
    /// Nil: adding is told by `noticeAfterChange` at once.
    var noticeAfterAdding: ((_ name: String) async -> String?)? = nil

    /// Add while what it makes waits for the Undo list.
    @State var addWait: ButtonWaitsForTheList = ButtonWaitsForTheList()

    @State var newItemName: String = ""
    @State var activeExplanation: ActiveExplanation? = nil
    @State var pendingRename: PendingRename? = nil
    @State var proposedName: String = ""
    @State var renameFailure: String? = nil
    @State var renamePutBackOffer: SettingPutBackOffer? = nil
    /// The rename under way and the one rule for halting it (#899
    /// U4b2-7): Cancel, the sheet going away and a quit all halt it there.
    /// Course Settings hands in the run its page owns
    /// (`CourseSettingsRenames`, U4b2-8), so that the page going away halts
    /// it: this list's own appearance never does, since a lazily drawn row
    /// leaving the visible area is not the rename being left.
    @State var renameRun: FolderRenameRun = FolderRenameRun()
    @State var notice: String? = nil
    @State var selectedRowID: String? = nil
    @State var isAddingItem: Bool = false

    @FocusState var addFieldIsFocused: Bool

    /// Read so the keyboard obeys a disabled section — see
    /// `MembershipToggleListView.isEnabled`.
    @Environment(\.isEnabled) var isEnabled: Bool

    // MARK: - Computed properties

    /// The light grey prompt inside the empty Add field.
    var promptText: String {
        if hidesMarkdownExtension {
            return "Type new file name here"
        }
        return "Type new folder name here"
    }

    /// The label for the add control, keyed to the list's kind.
    /// The add field's name for VoiceOver (#1012): the words of its prompt
    /// ("Type new folder name here").
    var addFieldName: String {
        if hidesMarkdownExtension {
            return "New file name"
        }
        return "New folder name"
    }

    var addLabel: String {
        if hidesMarkdownExtension {
            return "Add new file…"
        }
        return "Add new folder…"
    }

    /// The label for the − control, keyed to the list's kind.
    var removeLabel: String {
        if hidesMarkdownExtension {
            return "Remove Selected File"
        }
        return "Remove Selected Folder"
    }

    /// One row per entry, in the order stored.
    var rows: [ListTableRow] {
        return ListTableMetrics.positionedRows(from: items)
    }

    /// The stored name of the selected row, or nil when none is selected.
    var selectedItem: String? {
        return ListTableMetrics.name(ofRowWithID: selectedRowID, in: rows)
    }

    /// Whether a row's Rename… can be used: offered in this list, and the
    /// folder it moves is on a drive that is there.
    var canBeginRename: Bool {
        return onRename != nil && !folderIsAway
    }

    /// True when what is typed in the add popover would be added: not
    /// empty, not the reserved name, not already in the list.
    var canAdd: Bool {
        return StringListEditorView.addableName(
            newItemName, to: items, appendingMarkdownExtension: hidesMarkdownExtension
        ) != nil
    }

    // MARK: - Body

    var body: some View {
        // Asked once per drawing, for the rows, − and the Delete key alike.
        let protections: [String: ItemProtection] = protectionsAsDrawn()

        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.headline)

            // The table and its +/− footer are one bordered unit, the way a
            // macOS list with add and remove buttons is drawn everywhere
            // else on the system.
            VStack(alignment: .leading, spacing: 0) {
                nameTable(protections: protections)
                ListAddRemoveFooter(
                    addLabel: addLabel,
                    removeLabel: removeLabel,
                    title: title,
                    canRemove: canRemove(selectedItem, protections: protections),
                    onAdd: {
                        newItemName = ""
                        isAddingItem = true
                    },
                    onRemove: {
                        if let selectedItem {
                            requestRemoval(of: selectedItem)
                        }
                    },
                    isAdding: $isAddingItem
                ) {
                    addPopover
                }
            }

            // **Said in place, deliberately NOT in an alert.** This used to be
            // a second `.alert` on this same view, and it crashed the app: a
            // SwiftUI view presents one thing at a time, and `reportRename`
            // dismissed the rename SHEET and raised the alert in the same
            // breath — `AppKitDialogBridge.updateExistingAlert` reconciling an
            // alert while `NSSheetMoveHelper closeSheet` was still animating,
            // EXC_BAD_ACCESS. Found by driving the real app on 2026-09-04;
            // every unit test passed. The project already had the rule written
            // down (`shared-rules.json` → `siteHealth.repair.oneAlertAtATime`)
            // and this broke it. Inline is also simply better here: what these
            // sentences say — that a folder was created, that a removed folder
            // is still on disk — is a note about the list the teacher is
            // looking at, not news that deserves to interrupt them.
            if let notice {
                Text(notice)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .padding(.top, 2)
                    .accessibilityIdentifier("listNotice-\(title)")
            }
        }
        .padding(.vertical, 4)
        .sheet(item: $pendingRename) { rename in
            renameSheet(for: rename.item, interruptedTarget: rename.interruptedRenameTarget)
                // However the sheet goes, a rename still only planning goes
                // with it (U4b part seven's review, M1); one whose swap has
                // begun is never halted.
                .onDisappear {
                    haltARenameStillPlanning()
                }
        }
    }

    // MARK: - The table

    /// The names, one row each, in the order they are stored.
    ///
    /// Each row's protection is asked for in the BODY and handed to its cell
    /// as a value — never asked from inside the cell. See
    /// `MembershipToggleListView.protectionsAsDrawn()` for the crash that
    /// rule prevents (issue #266); this table survived it only because of
    /// which question it happened to be given.
    func nameTable(protections: [String: ItemProtection]) -> some View {
        return Table(rows, selection: $selectedRowID) {
            TableColumn(title) { (row: ListTableRow) in
                nameCell(for: row.name, protection: protections[row.name] ?? .ordinary)
            }
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .tableColumnHeaders(.hidden)
        .frame(height: ListTableMetrics.height(forRowCount: rows.count, showsHeader: false))
        .overlay(alignment: .leading) {
            if items.isEmpty {
                Text("None")
                    .foregroundStyle(.secondary)
                    .padding(.leading, 8)
                    .allowsHitTesting(false)
            }
        }
        .contextMenu(forSelectionType: String.self) { rowIDs in
            if let item = ListTableMetrics.contextMenuTarget(forRowIDs: rowIDs, in: rows, isEnabled: isEnabled) {
                if canBeginRename {
                    Button("Rename…") {
                        whenTheFolderIsThere {
                            beginRename(of: item)
                        }
                    }
                }
                // Left out with its divider for what the course needs, while
                // − under the list is greyed (ruling 209.24K).
                if canRemove(item, protections: protections) {
                    // Remove is last, behind a divider, destructive — every
                    // context menu's removal is drawn the same way (#457, the
                    // HIG sweep) — but alone, it has nothing to be set apart
                    // from.
                    if canBeginRename {
                        Divider()
                    }
                    Button("Remove", role: .destructive) {
                        requestRemoval(of: item)
                    }
                }
            }
        } primaryAction: { rowIDs in
            // A double-click renames, where renaming is offered.
            guard isEnabled, canBeginRename else {
                return
            }
            if let item = ListTableMetrics.name(ofRowWithID: rowIDs.first, in: rows) {
                whenTheFolderIsThere {
                    beginRename(of: item)
                }
            }
        }
        .onDeleteCommand {
            // See `isEnabled`: a disabled table still takes keys.
            guard isEnabled else {
                return
            }
            // Delete does what − does: nothing, while − is greyed.
            if let selectedItem, canRemove(selectedItem, protections: protections) {
                requestRemoval(of: selectedItem)
            }
        }
        .background(KeepsTheKeyLoopWhole(rows: rows))
        .accessibilityLabel(Text(title))
        .accessibilityIdentifier("table-\(title)")
    }

    /// One row: the name, then — as before the table — the rename pencil
    /// and, for a name that cannot be removed, the button that says why.
    @ViewBuilder
    func nameCell(for item: String, protection itemProtection: ItemProtection) -> some View {
        let displayName: String = StringListEditorView.displayName(for: item, hidingMarkdownExtension: hidesMarkdownExtension)
        HStack {
            Text(displayName)
            Spacer()
            // Offered even on a row whose REMOVAL is blocked: "All
            // Classes" can never be removed and can perfectly well be
            // called something else, and conflating the two would make
            // the one folder every course has the only one a teacher
            // cannot rename.
            if onRename != nil {
                Button("Rename \(item)", systemImage: "pencil") {
                    whenTheFolderIsThere {
                        beginRename(of: item)
                    }
                }
                .labelStyle(.iconOnly)
                .buttonStyle(.borderless)
                .disabled(folderIsAway)
                .accessibilityIdentifier("rename-\(item)")
            }
            if case .blocked(let reason) = itemProtection {
                Button("Why \(displayName) can’t be removed", systemImage: "info.circle") {
                    explainWhyBlocked(item, reason: reason)
                }
                .labelStyle(.iconOnly)
                .foregroundStyle(.secondary)
                .buttonStyle(.borderless)
                .accessibilityIdentifier("whyBlocked-\(item)")
                .help(reason)
                .popover(item: rowExplanationBinding(for: item), arrowEdge: .trailing) { explanation in
                    ExplanationPopoverText(reason: explanation.reason)
                }
            }
        }
    }

    // MARK: - The add popover

    /// What + opens: a field, Cancel and Add. A popover rather than an
    /// editable new row, because a popover is its own window and its field
    /// takes the keyboard at once, and a half-typed name never becomes a row
    /// that Space, Delete or a selection could act on.
    var addPopover: some View {
        VStack(alignment: .leading, spacing: 10) {
            TextField(addLabel, text: $newItemName, prompt: Text(promptText))
                .borderedTextField()
                .focused($addFieldIsFocused)
                .onSubmit {
                    if canAdd && !addWait.isWaiting {
                        addNewItemAndClose()
                    }
                }
                .disabled(addWait.isWaiting)
                // The popover shows only the prompt, so the field is named
                // by its words (#1012).
                .accessibilityLabel(Text(addFieldName))
                .accessibilityIdentifier("addField-\(title)")
            HStack {
                Spacer()
                // While what Add makes waits for the Undo list, Cancel does
                // nothing: the change is handed over (as in Add Section).
                Button("Cancel", role: .cancel) {
                    isAddingItem = false
                }
                .keyboardShortcut(.cancelAction)
                .disabled(addWait.isWaiting)
                // Disabled rather than closing on a name that would not be
                // added: a popover that closed on "media" would read as if
                // the folder had been added.
                Button("Add") {
                    addNewItemAndClose()
                }
                // Off the accent while it waits (#364).
                .defaultButton(isEnabled: canAdd && !addWait.isWaiting)
                .accessibilityIdentifier("addConfirm-\(title)")
                .greyedWithASpinner(whileWaiting: addWait.isWaiting)
            }
        }
        .padding(14)
        .frame(width: 280)
        .onAppear {
            addFieldIsFocused = true
        }
    }

    // MARK: - The rename sheet

    @ViewBuilder
    func renameSheet(for item: String, interruptedTarget: String?) -> some View {
        // Only the rename that was actually interrupted may skip the clash
        // check — a pure string comparison here, with the filesystem question
        // already answered when the sheet opened.
        let finishing: Bool = interruptedTarget?.caseInsensitiveCompare(
            proposedName.trimmingCharacters(in: .whitespaces)
        ) == .orderedSame
        // Not asked while this sheet's own rename runs: that rename is the
        // one a problem would otherwise name as under way.
        let isRenaming: Bool = renameRun.isRenaming
        let problem: String? = isRenaming ? nil : renameProblem?(item, proposedName, finishing)
        // The mark is for the name typed. A rename that failed, or cannot
        // begin while the course is busy, is not the box's to correct.
        let nameProblem: String? = renameFailure == nil && !courseIsBusy() ? problem : nil
        // Why Rename only has to wait: nothing is wrong, so it is said in the
        // quiet grey (ruling 282.1, `savingSettings.refusedEntry.waitingLine`).
        let whyItWaits: String? = renameFailure == nil && courseIsBusy() ? problem : nil
        let cancelIsDisabled: Bool = !renameRun.canBeHalted
        VStack(alignment: .leading, spacing: 12) {
            // Why the box is already filled in (#1204): the rename that
            // stopped is finished by pressing Rename.
            if let interruptedTarget {
                StatusColour.warning.sentence(SpecialNames.renameFolderInterrupted(from: item, to: interruptedTarget))
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("renameInterrupted")
            }
            TextField("New name", text: $proposedName)
                .borderedTextField()
                .refusedEntry(nameProblem)
                // Its placeholder's words (#1012): the sheet prints no
                // label of its own.
                .accessibilityLabel(Text("New name"))
                .accessibilityIdentifier("renameField")
                .disabled(isRenaming)
                .onSubmit {
                    startRename(of: item, finishing: finishing)
                }
            Text(SpecialNames.renameFolderExplanation)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            if let whyItWaits {
                Text(whyItWaits)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("renameProblem")
            } else if let sentence = renameFailure ?? problem {
                (nameProblem == nil ? StatusColour.blocking.sentence(sentence) : RefusedEntry.sentence(sentence))
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("renameProblem")
            }
            HStack {
                DialogHelpButton(.courseFolders)
                Spacer()
                // Halts a rename that is only planning (it writes nothing);
                // disabled, visibly, once its check and swap begin (#899
                // U4b): its folders, pages and settings go in all or none,
                // and halting it part way is the one thing it must never do
                // (the HIG's progress indicators: let people halt processing
                // when it is feasible, without negative side effects).
                Button("Cancel", role: .cancel) {
                    cancelRename()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(cancelIsDisabled)
                if isRenaming {
                    // A spinner, in the one place the sheet's work is shown:
                    // the rename's length cannot be measured ahead.
                    ProgressView()
                        .controlSize(.small)
                        .padding(.trailing, 4)
                        .accessibilityLabel(Text(CourseActivity.renamingSpinnerLabel))
                }
                Button("Rename") {
                    startRename(of: item, finishing: finishing)
                }
                // Disabled too once a quit is going ahead (review 1, L1):
                // a rename the quit halted cannot be pressed again.
                .defaultButton(isEnabled: problem == nil && renameRun.canStart)
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(SpecialNames.renameFolderTitle(for: item))
        .frame(width: 420)
        .interactiveDismissDisabled(isRenaming)
        .settingPutBackAlert(offer: $renamePutBackOffer) { answer, shown in
            if let refused = onRenamePutBackAnswer?(answer, shown) {
                renameFailure = refused
            }
        }
    }

    // MARK: - Functions

    /// The protection of every row, worked out once per drawing of the table
    /// and handed to the cells — the rule `nameTable` explains.
    func protectionsAsDrawn() -> [String: ItemProtection] {
        var protections: [String: ItemProtection] = [:]
        for row in rows {
            if protections[row.name] == nil {
                protections[row.name] = protection?(row.name) ?? .ordinary
            }
        }
        return protections
    }

    /// Whether −, Delete and the row's Remove can be pressed for `item`: an
    /// entry is chosen, and the course can do without it, as the list was
    /// drawn.
    func canRemove(_ item: String?, protections: [String: ItemProtection]) -> Bool {
        guard let item else {
            return false
        }
        if case .blocked = protections[item] {
            return false
        }
        return true
    }

    /// How one stored item appears in the list.
    static func displayName(for item: String, hidingMarkdownExtension: Bool) -> String {
        if hidingMarkdownExtension && item.hasSuffix(".md") {
            return String(item.dropLast(3))
        }
        return item
    }

    /// Turns what the teacher typed into the stored form: trimmed, with
    /// ".md" appended for file lists when it was not typed. Returns nil
    /// for names that must not be added.
    static func normalizedItemName(_ rawName: String, appendingMarkdownExtension: Bool) -> String? {
        var trimmed: String = rawName.trimmingCharacters(in: .whitespaces)
        if trimmed.isEmpty {
            return nil
        }
        if trimmed.lowercased() == "media" {
            // Plantoir manages the Media folder itself; the wizard refuses this
            // name too.
            //
            // Case-INSENSITIVELY, because the filesystem is: "media" typed here
            // was accepted, then collided with the folder Plantoir links in,
            // and the two were the same directory on disk with different names
            // in the config.
            return nil
        }
        if appendingMarkdownExtension && !trimmed.hasSuffix(".md") {
            trimmed = trimmed + ".md"
        }
        return trimmed
    }

    /// The stored form of a typed name when it would be ADDED to `items`,
    /// or nil when it would not: empty, the reserved name, or already there.
    /// What keeps the add popover's Add button disabled.
    static func addableName(_ rawName: String, to items: [String], appendingMarkdownExtension: Bool) -> String? {
        guard let normalized = StringListEditorView.normalizedItemName(rawName, appendingMarkdownExtension: appendingMarkdownExtension) else {
            return nil
        }
        if items.contains(normalized) {
            return nil
        }
        return normalized
    }

    /// Add's press: with `noticeAfterAdding`, the name is added and the
    /// popover stays open, Add greyed with a spinner, until what it makes
    /// is made; then it closes and the notice shows. Otherwise as before.
    func addNewItemAndClose() {
        guard let noticeAfterAdding else {
            addNewItem()
            isAddingItem = false
            return
        }
        guard let normalized = StringListEditorView.normalizedItemName(newItemName, appendingMarkdownExtension: hidesMarkdownExtension),
              !items.contains(normalized) else {
            return
        }
        items.append(normalized)
        onAdd?(normalized)
        addWait.start {
            notice = await noticeAfterAdding(normalized)
            newItemName = ""
            isAddingItem = false
        }
    }

    /// Adds what is typed in the add popover, then clears the field.
    func addNewItem() {
        add(typedName: newItemName)
        newItemName = ""
    }

    /// Adds one typed name — the whole of what adding does, apart from the
    /// field it was typed into, so a test can run it with a name of its own.
    func add(typedName: String) {
        guard let normalized = StringListEditorView.normalizedItemName(typedName, appendingMarkdownExtension: hidesMarkdownExtension) else {
            return
        }
        if !items.contains(normalized) {
            items.append(normalized)
            onAdd?(normalized)
            notice = noticeAfterChange?(normalized, .added)
        }
    }

    /// What a blocked row's info button does: shows the reason, and leaves
    /// the trail line that says the teacher was told (#171).
    func explainWhyBlocked(_ item: String, reason: String) {
        activeExplanation = ActiveExplanation(item: item, reason: reason)
        ActivityTrail.note(.removalBlocked, removalTrail.line(item: item, reason: reason))
    }

    /// Removes one entry at once, and asks nothing: Edit > Undo takes it back
    /// (#986). What −, the Delete key and the row's Remove all do, and the
    /// ONLY way any of them removes anything, so no path can skip the list's
    /// protection.
    ///
    /// A row the course needs is greyed, so this meets one only when it has
    /// become needed since the list was drawn. Then nothing happens, and the
    /// list is drawn again, now greyed.
    func requestRemoval(of item: String) {
        var ask: ((String) -> ItemProtection)? = protection
        if let protectionWhenActedOn {
            ask = protectionWhenActedOn
        }
        let state: ItemProtection = ask?(item) ?? .ordinary
        switch state {
        case .blocked:
            neededSinceDrawn?()
        case .ordinary:
            takeOutOfTheList(named: item)
        }
    }

    /// Opens the rename sheet for one entry.
    func beginRename(of item: String) {
        renameFailure = nil
        let interrupted: String? = interruptedRenameTarget?(item)
        // Filled in with the rename that was interrupted, so finishing it is
        // one keypress rather than a remembered name.
        proposedName = interrupted ?? item
        pendingRename = PendingRename(item: item, interruptedRenameTarget: interrupted)
    }

    /// Presents one row's explanation, and only that row's.
    func rowExplanationBinding(for item: String) -> Binding<ActiveExplanation?> {
        return Binding(
            get: {
                if activeExplanation?.item == item {
                    return activeExplanation
                }
                return nil
            },
            set: { newValue in
                if newValue == nil && activeExplanation?.item == item {
                    activeExplanation = nil
                }
            }
        )
    }

    /// Takes the name out of the list in memory; Course Settings then writes
    /// it, with what `onRemove` changes, as one step (#986). (Named so after
    /// #899 U4a, when the writer scan counted its old name,
    /// `removeItem(named:)`, as a file removal.)
    func takeOutOfTheList(named name: String) {
        var result: [String] = []
        for item in items {
            if item != name {
                result.append(item)
            }
        }
        items = result
        selectedRowID = nil
        onRemove?(name)
        notice = noticeAfterChange?(name, .removed)
    }

    /// Starts the rename in its run, so Cancel can halt it while it plans.
    ///
    /// The list itself is NOT edited here. The caller renames the folder on
    /// disk and rewrites the configuration in one step, and this view's
    /// `items` binding reads that configuration — so editing the array here
    /// too would put the rename in twice, and would put it in even when the
    /// filesystem refused.
    func startRename(of item: String, finishing: Bool) {
        guard let onRename, renameRun.canStart else {
            return
        }
        if renameProblem?(item, proposedName, finishing) != nil {
            return
        }
        let newName: String = proposedName.trimmingCharacters(in: .whitespaces)
        renameRun.start(
            renaming: item, to: newName, using: onRename,
            canNoLongerBeHalted: renameCanNoLongerBeHalted
        ) { result in
            reportRename(result)
        }
    }

    /// Closes the sheet; a rename still planning is halted with it, and one
    /// whose swap has begun is never halted (the button is disabled then;
    /// this is the same rule for a press that lands as it greys).
    func cancelRename() {
        if renameRun.haltIfStillPlanning() {
            pendingRename = nil
        }
    }

    /// Cancels the rename if it is still only planning: its plan stops, and
    /// the course is given back at once (U4b part seven's review, M1). Never
    /// once its check and swap have begun.
    func haltARenameStillPlanning() {
        renameRun.haltIfStillPlanning()
    }

    /// Says what a rename that was not halted came back with.
    func reportRename(_ result: RenameResult) {
        switch result {
        case .renamed(let sentence):
            pendingRename = nil
            renameFailure = nil
            notice = sentence
        case .failed(let sentence):
            renameFailure = sentence
        case .couldNotFinish(let offer):
            renameFailure = nil
            renamePutBackOffer = offer
        }
    }
}
