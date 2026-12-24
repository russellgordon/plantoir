import SwiftUI

/// Course Settings' "My progress" group (#595): whether the page is
/// included, and which headings count.
/// `contracts/shared-rules.json` → `myProgress.settings`.
struct MyProgressSettingsView: View {

    // MARK: - Stored properties

    let course: Course

    @State var list: SuccessCriteriaHeadingsList = SuccessCriteriaHeadingsList()

    // MARK: - Body

    var body: some View {
        @Bindable var configuration: CourseConfiguration = course.configuration
        Section {
            Toggle(CourseSettingsWording.myProgressInclude, isOn: $configuration.includesMyProgress)
                .accessibilityLabel(Text(CourseSettingsWording.myProgressInclude))
                .accessibilityIdentifier("myProgressToggle")
            SuccessCriteriaHeadingsTable(course: course, list: list)
                .disabled(!configuration.includesMyProgress)
        } header: {
            FormSectionHeader(CourseSettingsWording.myProgressHeader)
        }
    }
}

/// The list of headings: a standard table with + and −, whose rows are typed
/// in where they are.
struct SuccessCriteriaHeadingsTable: View {

    // MARK: - Types

    /// The headings on screen and the course they are from: a change of one
    /// means nothing without the other.
    struct Shown: Equatable {

        // MARK: - Stored properties

        let course: Course

        let headings: [String]

        // MARK: - Functions

        static func == (first: Shown, second: Shown) -> Bool {
            return first.course === second.course && first.headings == second.headings
        }
    }

    // MARK: - Stored properties

    let course: Course

    let list: SuccessCriteriaHeadingsList

    /// Read so the keyboard obeys a disabled list: a disabled SwiftUI
    /// `Table` still takes keys.
    @Environment(\.isEnabled) var isEnabled: Bool

    /// Holds the headings back while a row is typed in. Told here, by the
    /// row's edit beginning and ending, and not from the box in the cell
    /// (`writtenWhenTheEditEnds`): from there a keystroke was written.
    @Environment(\.settingsAutosave) var autosave: SettingsAutosave?

    // MARK: - Computed properties

    var title: String {
        return CourseSettingsWording.myProgressHeadingsLabel
    }

    var selection: Binding<Set<String>> {
        return Binding(
            get: {
                // A greyed list highlights nothing; the choice is back with
                // the switch.
                return isEnabled ? list.selectedRowIDs(for: course) : []
            },
            set: { (ids: Set<String>) in
                if isEnabled {
                    list.select(rowsWithIDs: ids, for: course)
                }
            }
        )
    }

    // MARK: - Body

    var body: some View {
        // Worked out here and handed to the cells as values, never asked
        // from inside a cell (`StringListEditorView.nameTable`).
        let rows: [ListTableRow] = list.rows(for: course)
        let showsPlaceholders: Bool = list.showsPlaceholders(for: course)
        let edit: SuccessCriteriaHeadingsList.Edit? = list.edit(in: course)
        // A disabled `Table` does not dim its text by itself.
        var textColour: Color = .primary
        if !isEnabled {
            textColour = Color(nsColor: .disabledControlTextColor)
        } else if showsPlaceholders {
            textColour = .secondary
        }
        return VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.headline)
            VStack(alignment: .leading, spacing: 0) {
                table(rows: rows, textColour: textColour, showsPlaceholders: showsPlaceholders, edit: edit)
                ListAddRemoveFooter(
                    addLabel: "Add",
                    removeLabel: "Remove",
                    title: title,
                    canRemove: list.canRemove(from: course),
                    onAdd: {
                        list.add(to: course)
                    },
                    onRemove: {
                        list.removeSelected(from: course)
                    },
                    isAdding: .constant(false)
                ) {
                    EmptyView()
                }
            }
            if let repeated = edit?.repeatedHeading {
                StatusColour.blocking.sentence(CourseSettingsWording.myProgressHeadingRepeated(repeated))
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("problem-\(title)")
            }
        }
        .padding(.vertical, 4)
        .onChange(of: edit?.repeatedHeading) { (_: String?, repeated: String?) in
            // The sentence appears away from where VoiceOver is.
            if let repeated {
                PlanShareAnnouncer.say(CourseSettingsWording.myProgressHeadingRepeated(repeated))
            }
        }
        .onChange(of: isEnabled) { (_: Bool, isEnabledNow: Bool) in
            // Nothing in a greyed list is typed in.
            if !isEnabledNow {
                list.closeTheEdit()
            }
        }
        .onChange(of: list.edit?.id) { (before: UUID?, now: UUID?) in
            // The new row first, so that one is always held while typed in.
            if let now {
                autosave?.editBegan(field: now, key: SuccessCriteriaHeadingsList.key)
            }
            if let before {
                autosave?.fieldWasLeft(field: before)
            }
        }
        .onDisappear {
            if let edit = list.edit {
                list.closeTheEdit()
                autosave?.fieldWasLeft(field: edit.id)
            }
        }
        .onChange(of: Shown(course: course, headings: course.configuration.successCriteriaHeadings)) {
            (before: Shown, after: Shown) in
            if before.course.hasTheSameSettingsFile(as: after.course) {
                list.headingsChanged(from: before.headings, to: after.headings)
            } else {
                list.pageShowsAnotherCourse()
            }
        }
    }

    // MARK: - Functions

    func table(
        rows: [ListTableRow], textColour: Color, showsPlaceholders: Bool, edit: SuccessCriteriaHeadingsList.Edit?
    ) -> some View {
        return Table(rows, selection: selection) {
            TableColumn(title) { (row: ListTableRow) in
                if let edit, edit.rowID == row.id {
                    SuccessCriteriaHeadingBox(title: title, course: course, list: list, edit: edit)
                        .id(edit.id)
                } else {
                    Text(row.name)
                        .foregroundStyle(textColour)
                        // VoiceOver says a placeholder is dimmed.
                        .disabled(showsPlaceholders)
                }
            }
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .tableColumnHeaders(.hidden)
        .frame(height: ListTableMetrics.height(forRowCount: rows.count, showsHeader: false))
        // The grey headings are not rows to select.
        .allowsHitTesting(!showsPlaceholders)
        .contextMenu(forSelectionType: String.self) { (ids: Set<String>) in
            let headings: Set<String> = list.headings(ofRowsWithIDs: ids, for: course)
            if isEnabled && !headings.isEmpty {
                if let heading = headings.first, headings.count == 1 {
                    Button("Rename") {
                        list.rename(heading, in: course)
                    }
                    Divider()
                }
                Button("Remove", role: .destructive) {
                    list.removeFromTheRowMenu(headings, from: course, autosave: autosave)
                }
            }
        } primaryAction: { (ids: Set<String>) in
            // A double-click renames the row.
            let headings: Set<String> = list.headings(ofRowsWithIDs: ids, for: course)
            if let heading = headings.first, headings.count == 1, isEnabled {
                list.rename(heading, in: course)
            }
        }
        .onDeleteCommand {
            // Delete does what − does. While a row is typed in it is the
            // text's, unless another row was chosen beside a marked one.
            if isEnabled && (edit == nil || !list.selected.isEmpty) && list.canRemove(from: course) {
                list.removeSelected(from: course)
            }
        }
        .accessibilityLabel(Text(title))
        .accessibilityIdentifier("table-\(title)")
    }
}

/// The box a heading is typed in, inside its row.
///
/// Whether it has the keyboard is its own business, never the table's: a
/// table drawn again while it follows a click puts its highlight back where
/// it was, and the row clicked is not selected (measured).
struct SuccessCriteriaHeadingBox: View {

    // MARK: - Stored properties

    /// The bordered box is as tall as a row. The space a row keeps above and
    /// below its text is given back, so the box fits and no row moves.
    static let spaceAroundARowsText: CGFloat = 4

    let title: String

    let course: Course

    let list: SuccessCriteriaHeadingsList

    let edit: SuccessCriteriaHeadingsList.Edit

    @FocusState var hasTheKeyboard: Bool

    // MARK: - Computed properties

    /// The sentence under the list, for VoiceOver on the box; empty when the
    /// row is not marked.
    var whatIsWrong: String {
        guard let repeated = edit.repeatedHeading else {
            return ""
        }
        return CourseSettingsWording.myProgressHeadingRepeated(repeated)
    }

    // MARK: - Body

    var body: some View {
        TextField(
            title,
            text: Binding(
                get: { return list.edit?.text ?? edit.text },
                set: { (text: String) in list.type(text, in: course) }
            )
        )
        .labelsHidden()
        .borderedTextField()
        .overlay(alignment: .trailing) {
            if edit.repeatedHeading != nil {
                // `color`, not `style`: the box stays white in a selected row.
                Image(systemName: StatusColour.blocking.filledSymbolName)
                    .foregroundStyle(StatusColour.blocking.color)
                    .padding(.trailing, 6)
                    .allowsHitTesting(false)
                    // The box says the sentence.
                    .accessibilityHidden(true)
            }
        }
        .padding(.vertical, -SuccessCriteriaHeadingBox.spaceAroundARowsText)
        .focused($hasTheKeyboard)
        .onSubmit {
            list.endEdit(edit.id)
        }
        .onExitCommand {
            list.cancelEdit(in: course)
        }
        .background(WindowAccessor { (_: NSWindow) in
            takeTheKeyboard()
        })
        .onChange(of: hasTheKeyboard) { (hadIt: Bool, hasItNow: Bool) in
            if hadIt && !hasItNow {
                endTheEditOnceTheClickIsOver()
            }
        }
        .accessibilityLabel(Text(title))
        .accessibilityHint(Text(whatIsWrong))
        .accessibilityIdentifier("editing-\(title)")
    }

    // MARK: - Functions

    /// A box asked to take the keyboard as it appears is not in its window
    /// yet, and does not (measured in the app: a new row was left without
    /// it). So it is asked once it is there, when the table has finished
    /// putting the row in.
    func takeTheKeyboard() {
        RunLoop.main.perform(inModes: [.default]) {
            MainActor.assumeIsolated {
                hasTheKeyboard = true
            }
        }
    }

    /// If a click on another row took the keyboard, the table is still
    /// following it, by the place that was pressed: the rows may not change
    /// places until it has said which row that was (`list.select`, which ends
    /// the edit itself). The table follows a click in a run loop mode of its
    /// own, so this waits for the ordinary one; with no click that is at once.
    func endTheEditOnceTheClickIsOver() {
        let list: SuccessCriteriaHeadingsList = list
        let endedEdit: UUID = edit.id
        RunLoop.main.perform(inModes: [.default]) {
            MainActor.assumeIsolated {
                list.endEdit(endedEdit)
            }
        }
    }
}
