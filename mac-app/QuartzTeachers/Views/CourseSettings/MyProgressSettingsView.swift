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

    /// The bordered box is as tall as a row. The space a row keeps above and
    /// below its text is given back, so the box fits and no row moves.
    static let spaceAroundARowsText: CGFloat = 4

    let course: Course

    let list: SuccessCriteriaHeadingsList

    /// The row that has the keyboard, by its edit.
    @FocusState var editWithTheKeyboard: UUID?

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
            get: { return list.selectedRowIDs(for: course) },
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
        }
        .padding(.vertical, 4)
        .onChange(of: editWithTheKeyboard) { (before: UUID?, now: UUID?) in
            if let before, before != now {
                list.endEdit(before)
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
                list.endEdit(edit.id)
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
                    field(for: edit)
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
            // Delete does what − does.
            if isEnabled && edit == nil && list.canRemove(from: course) {
                list.removeSelected(from: course)
            }
        }
        .accessibilityLabel(Text(title))
        .accessibilityIdentifier("table-\(title)")
    }

    func field(for edit: SuccessCriteriaHeadingsList.Edit) -> some View {
        return TextField(
            title,
            text: Binding(
                get: { return list.edit?.text ?? edit.text },
                set: { (text: String) in list.type(text, in: course) }
            )
        )
        .labelsHidden()
        .borderedTextField()
        .padding(.vertical, -SuccessCriteriaHeadingsTable.spaceAroundARowsText)
        .focused($editWithTheKeyboard, equals: edit.id)
        .onSubmit {
            list.endEdit(edit.id)
        }
        .onExitCommand {
            list.cancelEdit(in: course)
        }
        .onAppear {
            editWithTheKeyboard = edit.id
        }
        .id(edit.id)
        .accessibilityLabel(Text(title))
        .accessibilityIdentifier("editing-\(title)")
    }
}
