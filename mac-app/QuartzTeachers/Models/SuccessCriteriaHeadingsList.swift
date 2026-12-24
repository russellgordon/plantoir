import Foundation

/// The rows of "Success criteria headings" as Course Settings shows them,
/// which are selected, and the one being typed in (#595).
///
/// What is typed goes into the course's settings at each keystroke, already
/// in its place and never blank or repeated, so that whatever ends the edit
/// (Return, leaving the row, the window closing, quitting) writes the list as
/// it should be. `SettingsAutosave` holds the setting back until then.
///
/// A row that repeats another one stays open when it is left, marked, until
/// its name is one the list does not have (ruling 188). Nothing of it is in
/// the settings until then.
///
/// An edit belongs to the settings file it was begun in: for any other
/// course it is not there, so nothing typed can reach that course's list.
@MainActor
@Observable
final class SuccessCriteriaHeadingsList {

    // MARK: - Types

    /// A row being typed in.
    struct Edit {

        // MARK: - Stored properties

        let id: UUID

        /// The course whose settings file it was begun in.
        let course: Course

        /// What the row was called, or nil for a new row.
        let original: String?

        /// The teacher's headings before the edit.
        let headingsBefore: [String]

        /// What is typed so far.
        var text: String

        /// The other row that has this heading, once the row was finished
        /// with it: the row is then marked. Nil while it is not.
        var repeatedHeading: String? = nil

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

    /// The row being typed in, if it is one of this course's. The course read
    /// again from the same file is the same course.
    func edit(in course: Course) -> Edit? {
        guard let edit, edit.course.hasTheSameSettingsFile(as: course) else {
            return nil
        }
        return edit
    }

    /// Whether the grey headings show: the teacher has none, and none is
    /// being typed.
    func showsPlaceholders(for course: Course) -> Bool {
        return edit(in: course) == nil && course.configuration.successCriteriaHeadings.isEmpty
    }

    /// The rows, in the order they show. While a row is typed in, the others
    /// stay where they were.
    func rows(for course: Course) -> [ListTableRow] {
        let edit: Edit? = self.edit(in: course)
        var rows: [ListTableRow] = []
        if showsPlaceholders(for: course) {
            for heading in SuccessCriteriaHeadings.inOrder(SuccessCriteriaHeadings.defaults) {
                rows.append(ListTableRow(id: "placeholder|" + heading, name: heading))
            }
            return rows
        }
        let headings: [String] = edit?.headingsBefore ?? course.configuration.successCriteriaHeadings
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
    func selectedRowIDs(for course: Course) -> Set<String> {
        if let edit = self.edit(in: course), edit.repeatedHeading == nil || selected.isEmpty {
            return [edit.rowID]
        }
        var ids: Set<String> = []
        for heading in selected {
            ids.insert(SuccessCriteriaHeadingsList.rowID(for: heading))
        }
        return ids
    }

    /// The headings of these rows: none for a placeholder.
    func headings(ofRowsWithIDs ids: Set<String>, for course: Course) -> Set<String> {
        var headings: Set<String> = []
        for heading in course.configuration.successCriteriaHeadings {
            if ids.contains(SuccessCriteriaHeadingsList.rowID(for: heading)) {
                headings.insert(heading)
            }
        }
        return headings
    }

    /// The rows clicked. Another row than the one being typed in ends the
    /// edit, as Return does, and is then what is selected, as in the Finder.
    /// A row that is marked stays open meanwhile.
    func select(rowsWithIDs ids: Set<String>, for course: Course) {
        var clicked: Set<String> = ids
        var headingJustTyped: Set<String> = []
        if let edit = self.edit(in: course) {
            let typedRowStaysSelected: Bool = clicked.remove(edit.rowID) != nil
            if clicked.isEmpty {
                // The table following the row being typed in, or a marked
                // row chosen again.
                if edit.repeatedHeading != nil {
                    selected = []
                }
                return
            }
            endEdit(edit.id)
            if typedRowStaysSelected && self.edit == nil {
                headingJustTyped = selected
            }
        }
        selected = headings(ofRowsWithIDs: clicked, for: course).union(headingJustTyped)
    }

    /// Whether − and Delete have something to remove.
    func canRemove(from course: Course) -> Bool {
        return edit(in: course) != nil || !selected.intersection(course.configuration.successCriteriaHeadings).isEmpty
    }

    /// +: a new row, already being typed in.
    func add(to course: Course) {
        begin(original: nil, text: "", in: course)
    }

    func rename(_ heading: String, in course: Course) {
        begin(original: heading, text: heading, in: course)
    }

    /// The row's text as it stands after a keystroke.
    func type(_ text: String, in course: Course) {
        // A box says its text again as it takes and loses the keyboard. That
        // changes nothing, and must not draw the table while it follows a
        // click (`SuccessCriteriaHeadingBox`).
        guard var edit = self.edit(in: course), edit.text != text else {
            return
        }
        edit.text = text
        if edit.repeatedHeading != nil {
            // The mark goes as soon as the name is one the list has not got.
            edit.repeatedHeading = otherRow(repeatedBy: edit)
            selected = []
        }
        self.edit = edit
        let headings: [String] = headingsWithWhatIsTyped(edit)
        if headings == edit.headingsBefore {
            course.configuration.values[SuccessCriteriaHeadingsList.key] = storedBeforeTheEdit
        } else {
            course.configuration.successCriteriaHeadings = headings
        }
    }

    /// Return was pressed in the row, or it was left. A heading another row
    /// has stays where it is, marked. An edit that has already ended is not
    /// ended again.
    func endEdit(_ id: UUID) {
        guard let edit, edit.id == id else {
            return
        }
        if let repeated = otherRow(repeatedBy: edit) {
            if edit.repeatedHeading != repeated {
                self.edit?.repeatedHeading = repeated
            }
            return
        }
        let headings: [String] = headingsWithWhatIsTyped(edit)
        let typed: String = edit.text.trimmingCharacters(in: .whitespacesAndNewlines)
        selected = []
        if headings.contains(typed) {
            selected = [typed]
        } else if let original = edit.original {
            selected = [original]
        }
        if let original = edit.original, headings == edit.headingsBefore {
            selected = [original]
        }
        self.edit = nil
    }

    /// Escape: the row goes back to what it was, and a new one goes away.
    func cancelEdit(in course: Course) {
        guard let edit = self.edit(in: course) else {
            return
        }
        course.configuration.values[SuccessCriteriaHeadingsList.key] = storedBeforeTheEdit
        selected = []
        if let original = edit.original {
            selected = [original]
        }
        self.edit = nil
    }

    /// The row cannot stay open: the page or the list is going away, or
    /// something is done to another row. It is ended as Return ends it, and
    /// what would only be marked is dropped, as Escape drops it.
    func closeTheEdit() {
        guard let edit else {
            return
        }
        endEdit(edit.id)
        cancelEdit(in: edit.course)
    }

    /// The row menu's Remove. A row being typed in is finished first, as
    /// Return finishes it, and `autosave` is told, so that its new name and
    /// the removal are a step each.
    func removeFromTheRowMenu(_ headings: Set<String>, from course: Course, autosave: SettingsAutosave?) {
        if let edit = self.edit(in: course) {
            closeTheEdit()
            autosave?.fieldWasLeft(field: edit.id)
        }
        remove(headings, from: course)
    }

    /// − and Delete: the selected rows, or the one being typed in.
    func removeSelected(from course: Course) {
        // Another row, chosen while a marked one stays open.
        let chosen: Set<String> = selected
        // A new row only goes away; a renamed one is removed as it was.
        cancelEdit(in: course)
        if !chosen.isEmpty {
            selected = chosen
        }
        remove(selected, from: course)
    }

    /// The page shows another working folder's course: what was typed is
    /// written to its own course by `SettingsAutosave`, and none of it, nor
    /// what was selected, is kept here.
    func pageShowsAnotherCourse() {
        edit = nil
        storedBeforeTheEdit = nil
        selected = []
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

    /// Nothing is asked: Edit > Undo brings the rows back.
    private func remove(_ headings: Set<String>, from course: Course) {
        let before: [String] = course.configuration.successCriteriaHeadings
        let kept: [String] = SuccessCriteriaHeadings.removing(headings, from: before)
        if kept != before {
            course.configuration.successCriteriaHeadings = SuccessCriteriaHeadings.inOrder(kept)
        }
        selected.subtract(headings)
    }

    private func begin(original: String?, text: String, in course: Course) {
        closeTheEdit()
        storedBeforeTheEdit = course.configuration.values[SuccessCriteriaHeadingsList.key]
        selected = []
        edit = Edit(
            id: UUID(), course: course, original: original,
            headingsBefore: course.configuration.successCriteriaHeadings, text: text
        )
    }

    private func otherRow(repeatedBy edit: Edit) -> String? {
        return SuccessCriteriaHeadings.otherRow(
            repeatedBy: edit.text, renaming: edit.original, in: edit.headingsBefore
        )
    }

    private func headingsWithWhatIsTyped(_ edit: Edit) -> [String] {
        if let original = edit.original {
            return SuccessCriteriaHeadings.renaming(original, to: edit.text, in: edit.headingsBefore)
        }
        return SuccessCriteriaHeadings.adding(edit.text, to: edit.headingsBefore)
    }
}
