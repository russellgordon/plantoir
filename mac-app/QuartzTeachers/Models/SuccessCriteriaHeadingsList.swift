import Foundation

/// The rows of "Success criteria headings" as Course Settings shows them,
/// which are selected, and the one being typed in (#595).
///
/// What is typed goes into the course's settings at each keystroke, already
/// in its place and never blank or repeated, so that whatever ends the edit
/// (Return, leaving the row, the window closing, quitting) writes the list as
/// it should be. `SettingsAutosave` holds the setting back until then.
@MainActor
@Observable
final class SuccessCriteriaHeadingsList {

    // MARK: - Types

    /// A row being typed in.
    struct Edit: Equatable {

        // MARK: - Stored properties

        let id: UUID

        /// What the row was called, or nil for a new row.
        let original: String?

        /// The teacher's headings before the edit.
        let headingsBefore: [String]

        /// What is typed so far.
        var text: String

        // MARK: - Computed properties

        /// The row's id in the table: a renamed row stays where it was.
        var rowID: String {
            if let original {
                return SuccessCriteriaHeadingsList.rowID(for: original)
            }
            return "new"
        }
    }

    // MARK: - Stored properties

    static let key: String = "success_criteria_headings"

    private(set) var edit: Edit? = nil

    /// The headings selected.
    private(set) var selected: Set<String> = []

    /// The setting exactly as it was before the edit (nil: absent), given
    /// back when the edit changes nothing.
    @ObservationIgnored private var storedBeforeTheEdit: Any? = nil

    // MARK: - Functions

    nonisolated static func rowID(for heading: String) -> String {
        return "heading|" + heading
    }

    /// Whether the grey headings show: the teacher has none, and none is
    /// being typed.
    func showsPlaceholders(for configuration: CourseConfiguration) -> Bool {
        return edit == nil && configuration.successCriteriaHeadings.isEmpty
    }

    /// The rows, in the order they show. While a row is typed in, the others
    /// stay where they were.
    func rows(for configuration: CourseConfiguration) -> [ListTableRow] {
        var rows: [ListTableRow] = []
        if showsPlaceholders(for: configuration) {
            for heading in SuccessCriteriaHeadings.inOrder(SuccessCriteriaHeadings.defaults) {
                rows.append(ListTableRow(id: "placeholder|" + heading, name: heading))
            }
            return rows
        }
        let headings: [String] = edit?.headingsBefore ?? configuration.successCriteriaHeadings
        var seen: Set<String> = []
        for heading in SuccessCriteriaHeadings.inOrder(headings) {
            // A file edited by hand may hold one heading twice.
            if seen.insert(heading).inserted {
                rows.append(ListTableRow(id: SuccessCriteriaHeadingsList.rowID(for: heading), name: heading))
            }
        }
        if let edit, edit.original == nil {
            rows.append(ListTableRow(id: edit.rowID, name: edit.text))
        }
        return rows
    }

    /// The ids of the selected rows, for the table.
    func selectedRowIDs() -> Set<String> {
        if let edit {
            return [edit.rowID]
        }
        var ids: Set<String> = []
        for heading in selected {
            ids.insert(SuccessCriteriaHeadingsList.rowID(for: heading))
        }
        return ids
    }

    /// The headings of these rows: none for a placeholder.
    func headings(ofRowsWithIDs ids: Set<String>, for configuration: CourseConfiguration) -> Set<String> {
        var headings: Set<String> = []
        for heading in configuration.successCriteriaHeadings {
            if ids.contains(SuccessCriteriaHeadingsList.rowID(for: heading)) {
                headings.insert(heading)
            }
        }
        return headings
    }

    func select(rowsWithIDs ids: Set<String>, for configuration: CourseConfiguration) {
        // The row being typed in stays selected until its edit ends.
        if edit == nil {
            selected = headings(ofRowsWithIDs: ids, for: configuration)
        }
    }

    /// Whether − and Delete have something to remove.
    func canRemove(from configuration: CourseConfiguration) -> Bool {
        return edit != nil || !selected.intersection(configuration.successCriteriaHeadings).isEmpty
    }

    /// +: a new row, already being typed in.
    func add(to configuration: CourseConfiguration) {
        begin(original: nil, text: "", in: configuration)
    }

    func rename(_ heading: String, in configuration: CourseConfiguration) {
        begin(original: heading, text: heading, in: configuration)
    }

    /// The row's text as it stands after a keystroke.
    func type(_ text: String, in configuration: CourseConfiguration) {
        guard var edit else {
            return
        }
        edit.text = text
        self.edit = edit
        let headings: [String] = headingsWithWhatIsTyped(edit)
        if headings == edit.headingsBefore {
            configuration.values[SuccessCriteriaHeadingsList.key] = storedBeforeTheEdit
        } else {
            configuration.successCriteriaHeadings = headings
        }
    }

    /// Return was pressed in the row, or it was left. An edit that has
    /// already ended is not ended again.
    func endEdit(_ id: UUID) {
        guard let edit, edit.id == id else {
            return
        }
        let headings: [String] = headingsWithWhatIsTyped(edit)
        let typed: String = edit.text.trimmingCharacters(in: .whitespacesAndNewlines)
        selected = []
        if headings.contains(typed) {
            selected = [typed]
        } else if let original = edit.original {
            selected = [original]
        } else if let repeated = SuccessCriteriaHeadings.headingThatRepeats(typed, in: headings) {
            selected = [repeated]
        }
        if let original = edit.original, headings == edit.headingsBefore {
            selected = [original]
        }
        self.edit = nil
    }

    /// Escape: the row goes back to what it was, and a new one goes away.
    func cancelEdit(in configuration: CourseConfiguration) {
        guard let edit else {
            return
        }
        configuration.values[SuccessCriteriaHeadingsList.key] = storedBeforeTheEdit
        selected = []
        if let original = edit.original {
            selected = [original]
        }
        self.edit = nil
    }

    /// −, Delete and the row menu's Remove. Nothing is asked: Edit > Undo
    /// brings the rows back.
    func remove(_ headings: Set<String>, from configuration: CourseConfiguration) {
        let kept: [String] = SuccessCriteriaHeadings.removing(headings, from: configuration.successCriteriaHeadings)
        if kept != configuration.successCriteriaHeadings {
            configuration.successCriteriaHeadings = SuccessCriteriaHeadings.inOrder(kept)
        }
        selected.subtract(headings)
    }

    /// − and Delete: the selected rows, or the one being typed in.
    func removeSelected(from configuration: CourseConfiguration) {
        if edit != nil {
            // A new row only goes away; a renamed one is removed as it was.
            cancelEdit(in: configuration)
        }
        remove(selected, from: configuration)
    }

    /// The settings changed from outside the list (Edit > Undo or Redo): the
    /// rows that came back are selected (Round 43 ruling 71).
    func headingsChanged(from before: [String], to after: [String]) {
        guard edit == nil else {
            return
        }
        let cameBack: Set<String> = Set(after).subtracting(before)
        if !cameBack.isEmpty {
            selected = cameBack
        }
    }

    private func begin(original: String?, text: String, in configuration: CourseConfiguration) {
        if let edit {
            endEdit(edit.id)
        }
        storedBeforeTheEdit = configuration.values[SuccessCriteriaHeadingsList.key]
        selected = []
        edit = Edit(id: UUID(), original: original, headingsBefore: configuration.successCriteriaHeadings, text: text)
    }

    private func headingsWithWhatIsTyped(_ edit: Edit) -> [String] {
        if let original = edit.original {
            return SuccessCriteriaHeadings.renaming(original, to: edit.text, in: edit.headingsBefore)
        }
        return SuccessCriteriaHeadings.adding(edit.text, to: edit.headingsBefore)
    }
}
