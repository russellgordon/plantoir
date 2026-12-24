import Foundation

/// The rows of "Success criteria headings" as Course Settings shows them,
/// which are selected, and those open as a box (#595).
///
/// What is typed goes into the course's settings at each keystroke, already
/// in its place and never blank or repeated, so that whatever ends the edit
/// (Return, leaving the row, the window closing, quitting) writes the list as
/// it should be. `SettingsAutosave` holds the setting back until then.
///
/// A row that repeats another one stays open when it is left, marked, and
/// waits there while other rows are acted on. It is saved as soon as nothing
/// repeats (rulings 188 and 207). Nothing of it is in the settings until then.
/// So several rows may be marked, but only one is being typed in.
///
/// An edit belongs to the settings file it was begun in: for any other
/// course it is not there, so nothing typed can reach that course's list.
@MainActor
@Observable
final class SuccessCriteriaHeadingsList {

    // MARK: - Types

    /// A row that is open: being typed in, or marked.
    struct Edit {

        // MARK: - Stored properties

        /// A new one gives the row a new box, which takes the keyboard.
        var id: UUID

        /// The course whose settings file it was begun in.
        let course: Course

        /// What the row was called, or nil for a new row.
        var original: String?

        /// The teacher's headings before the edit.
        var headingsBefore: [String]

        /// The setting exactly as it was before the edit (nil: absent), given
        /// back when the edit changes nothing.
        var storedBefore: Any?

        /// What is typed so far.
        var text: String

        /// The other row that has this heading, once the row was finished
        /// with it: the row is then marked. Nil while it is not.
        var repeatedHeading: String? = nil

        /// Whether its box takes the keyboard when it appears: a row just
        /// opened, not a marked one drawn again.
        var takesTheKeyboard: Bool = true

        // MARK: - Computed properties

        /// The row's id in the table: a renamed row stays where it was.
        var rowID: String {
            if let original {
                return SuccessCriteriaHeadingsList.rowID(for: original)
            }
            return "new|" + id.uuidString
        }
    }

    // MARK: - Stored properties

    static let key: String = "success_criteria_headings"

    /// The open rows, in the order they were opened.
    private(set) var openRows: [Edit] = []

    /// The open row last typed in or chosen: the one highlighted while
    /// `selected` is empty.
    private var currentID: UUID? = nil

    /// The headings selected.
    private(set) var selected: Set<String> = []

    /// The course on the page and what writes its settings
    /// (`isShown(for:autosave:)`). A row may be finished, and another saved
    /// because of it, after the course was read again.
    @ObservationIgnored private weak var courseOnThePage: Course? = nil
    @ObservationIgnored private weak var autosave: SettingsAutosave? = nil

    /// The headings as this list last left them, until the page has seen
    /// them: they did not come back from outside.
    @ObservationIgnored private var headingsLeftHere: [String]? = nil

    // MARK: - Computed properties

    /// The open row last typed in or chosen.
    var edit: Edit? {
        for row in openRows {
            if row.id == currentID {
                return row
            }
        }
        return nil
    }

    /// The row being typed in: open and not marked. There is one at most.
    var rowBeingTyped: Edit? {
        for row in openRows {
            if row.repeatedHeading == nil {
                return row
            }
        }
        return nil
    }

    // MARK: - Functions

    nonisolated static func rowID(for heading: String) -> String {
        return "heading|" + heading
    }

    /// The course the page shows, and what writes its settings.
    func isShown(for course: Course, autosave: SettingsAutosave?) {
        courseOnThePage = course
        self.autosave = autosave
    }

    /// The open rows that are this course's. The course read again from the
    /// same file is the same course.
    func openRows(in course: Course) -> [Edit] {
        var rows: [Edit] = []
        for row in openRows {
            if row.course.hasTheSameSettingsFile(as: course) {
                rows.append(row)
            }
        }
        return rows
    }

    /// The open row last typed in or chosen, if it is one of this course's.
    func edit(in course: Course) -> Edit? {
        guard let edit, edit.course.hasTheSameSettingsFile(as: course) else {
            return nil
        }
        return edit
    }

    /// What is typed in an open row, or nil when it is not open any more.
    func text(ofRow id: UUID) -> String? {
        return openRow(id)?.text
    }

    /// The headings the marked rows repeat, each once.
    func repeatedHeadings(for course: Course) -> [String] {
        var repeated: [String] = []
        for row in openRows(in: course) {
            if let heading = row.repeatedHeading, !repeated.contains(heading) {
                repeated.append(heading)
            }
        }
        return repeated
    }

    /// Whether the grey headings show: the teacher has none, and none is
    /// being typed.
    func showsPlaceholders(for course: Course) -> Bool {
        return openRows(in: course).isEmpty && course.configuration.successCriteriaHeadings.isEmpty
    }

    /// The rows, in the order they show. While a row is typed in, the others
    /// stay where they were.
    func rows(for course: Course) -> [ListTableRow] {
        let openRows: [Edit] = self.openRows(in: course)
        var rows: [ListTableRow] = []
        if showsPlaceholders(for: course) {
            for heading in SuccessCriteriaHeadings.inOrder(SuccessCriteriaHeadings.defaults) {
                rows.append(ListTableRow(id: "placeholder|" + heading, name: heading))
            }
            return rows
        }
        var headings: [String] = course.configuration.successCriteriaHeadings
        for row in openRows {
            if row.repeatedHeading == nil {
                headings = row.headingsBefore
            }
        }
        var seen: Set<String> = []
        for heading in SuccessCriteriaHeadings.inOrder(headings) {
            // A file edited by hand may hold one heading twice.
            if seen.insert(heading).inserted {
                rows.append(ListTableRow(id: SuccessCriteriaHeadingsList.rowID(for: heading), name: heading))
            }
        }
        for row in openRows {
            if row.original == nil {
                rows.append(ListTableRow(id: row.rowID, name: row.text))
            }
        }
        return rows
    }

    /// The ids of the selected rows, for the table.
    func selectedRowIDs(for course: Course) -> Set<String> {
        if selected.isEmpty, let edit = self.edit(in: course) {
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
        if let typed = rowBeingTyped, typed.course.hasTheSameSettingsFile(as: course) {
            let typedRowStaysSelected: Bool = clicked.remove(typed.rowID) != nil
            if clicked.isEmpty {
                // The table following the row being typed in.
                return
            }
            endEdit(typed.id)
            if typedRowStaysSelected && openRow(typed.id) == nil {
                headingJustTyped = selected
            }
        }
        for row in openRows(in: course) {
            if clicked.remove(row.rowID) != nil && clicked.isEmpty {
                currentID = row.id
            }
        }
        selected = headings(ofRowsWithIDs: clicked, for: course).union(headingJustTyped)
    }

    /// The keyboard went into a marked row's box: that row is the one
    /// highlighted.
    func boxTookTheKeyboard(_ id: UUID) {
        guard openRow(id) != nil, rowBeingTyped == nil else {
            return
        }
        currentID = id
        if !selected.isEmpty {
            selected = []
        }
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

    /// The row's text as it stands after a keystroke. `id` is the open row,
    /// the current one when nil.
    func type(_ text: String, inRow id: UUID? = nil, in course: Course) {
        // A box says its text again as it takes and loses the keyboard. That
        // changes nothing, and must not draw the table while it follows a
        // click (`SuccessCriteriaHeadingBox`).
        guard let wanted = id ?? currentID, let asItWas = openRow(wanted),
              asItWas.course.hasTheSameSettingsFile(as: course), asItWas.text != text else {
            return
        }
        if let typed = rowBeingTyped, typed.id != wanted {
            endEdit(typed.id)
        }
        guard var row = openRow(wanted) else {
            return
        }
        currentID = wanted
        row.text = text
        if row.repeatedHeading != nil {
            // The mark goes as soon as the name is one the list has not got.
            row = askedAgain(row, in: course)
            row.storedBefore = course.configuration.values[SuccessCriteriaHeadingsList.key]
            selected = []
            if row.repeatedHeading == nil {
                // Before the settings change, or the keystroke is written.
                autosave?.editBegan(field: row.id, key: SuccessCriteriaHeadingsList.key)
            }
        }
        replace(row)
        if row.repeatedHeading != nil {
            return
        }
        let headings: [String] = headingsWithWhatIsTyped(row)
        if headings == row.headingsBefore {
            course.configuration.values[SuccessCriteriaHeadingsList.key] = row.storedBefore
        } else {
            course.configuration.successCriteriaHeadings = headings
        }
    }

    /// Return was pressed in the row, or it was left. A heading another row
    /// has stays where it is, marked. An edit that has already ended is not
    /// ended again.
    func endEdit(_ id: UUID) {
        guard var row = openRow(id), row.repeatedHeading == nil else {
            return
        }
        if let repeated = otherRow(repeatedBy: row) {
            row.repeatedHeading = repeated
            row.takesTheKeyboard = false
            replace(row)
            autosave?.fieldWasLeft(field: id)
            return
        }
        let headings: [String] = headingsWithWhatIsTyped(row)
        let typed: String = row.text.trimmingCharacters(in: .whitespacesAndNewlines)
        selected = []
        if headings.contains(typed) {
            selected = [typed]
        } else if let original = row.original {
            selected = [original]
        }
        if let original = row.original, headings == row.headingsBefore {
            selected = [original]
        }
        close(id)
        // A step of its own, before a marked row is saved as another.
        autosave?.fieldWasLeft(field: id)
        saveWhatNoLongerRepeats()
    }

    /// Escape: the row goes back to what it was, and a new one goes away.
    /// `id` is the open row, the current one when nil.
    func cancelEdit(_ id: UUID? = nil, in course: Course) {
        guard let wanted = id ?? currentID, let row = openRow(wanted),
              row.course.hasTheSameSettingsFile(as: course) else {
            return
        }
        if row.repeatedHeading == nil {
            course.configuration.values[SuccessCriteriaHeadingsList.key] = row.storedBefore
        }
        selected = []
        if let original = row.original {
            selected = [original]
        }
        close(wanted)
        autosave?.fieldWasLeft(field: wanted)
    }

    /// The row being typed in is finished as Return finishes it; a marked
    /// one stays as it is.
    func finishTheRowBeingTyped() {
        if let typed = rowBeingTyped {
            endEdit(typed.id)
        }
    }

    /// The page is going away: what is only marked is dropped, as Escape
    /// drops it.
    func closeEveryRow() {
        finishTheRowBeingTyped()
        for row in openRows {
            cancelEdit(row.id, in: row.course)
        }
    }

    /// The row menu's Remove. A row being typed in is finished first, so its
    /// new name and the removal are a step each.
    func removeFromTheRowMenu(_ headings: Set<String>, from course: Course) {
        finishTheRowBeingTyped()
        remove(headings, from: course)
    }

    /// − and Delete: the selected rows, or the open one that is highlighted.
    func removeSelected(from course: Course) {
        if selected.isEmpty {
            // A new row only goes away; a renamed one is removed as it was.
            cancelEdit(in: course)
        }
        remove(selected, from: course)
    }

    /// The page shows another working folder's course: what was typed is
    /// written to its own course by `SettingsAutosave`, and none of it, nor
    /// what was selected, is kept here.
    func pageShowsAnotherCourse() {
        openRows = []
        currentID = nil
        selected = []
    }

    /// The headings on the page changed. When that was from outside the list
    /// (Edit > Undo or Redo), the rows that came back are selected (Round 43
    /// ruling 71), and a marked row that no longer repeats one is saved.
    func headingsChanged(from before: [String], to after: [String]) {
        let isAsLeftHere: Bool = after == headingsLeftHere
        headingsLeftHere = nil
        guard rowBeingTyped == nil, !isAsLeftHere else {
            return
        }
        let cameBack: Set<String> = Set(after).subtracting(before)
        if !cameBack.isEmpty {
            selected = cameBack
        }
        saveWhatNoLongerRepeats()
    }

    /// Nothing is asked: Edit > Undo brings the rows back.
    private func remove(_ headings: Set<String>, from course: Course) {
        for row in openRows(in: course) {
            if let original = row.original, headings.contains(original) {
                close(row.id)
            }
        }
        let before: [String] = course.configuration.successCriteriaHeadings
        let kept: [String] = SuccessCriteriaHeadings.removing(headings, from: before)
        if kept != before {
            change(course, to: SuccessCriteriaHeadings.inOrder(kept))
        }
        selected.subtract(headings)
        saveWhatNoLongerRepeats()
    }

    private func begin(original: String?, text: String, in course: Course) {
        finishTheRowBeingTyped()
        selected = []
        for row in openRows(in: course) {
            if let original, row.original == original {
                // Marked already: its box takes the keyboard again, with
                // what was typed in it.
                var again: Edit = row
                close(row.id)
                again.id = UUID()
                again.takesTheKeyboard = true
                openRows.append(again)
                currentID = again.id
                return
            }
        }
        let row: Edit = Edit(
            id: UUID(), course: course, original: original,
            headingsBefore: course.configuration.successCriteriaHeadings,
            storedBefore: course.configuration.values[SuccessCriteriaHeadingsList.key], text: text
        )
        openRows.append(row)
        currentID = row.id
    }

    /// Saves each marked row whose heading no other row has now, as Return
    /// would, a step each. Called once something else has changed the list.
    private func saveWhatNoLongerRepeats() {
        for row in openRows {
            guard row.repeatedHeading != nil else {
                continue
            }
            var course: Course = row.course
            if let shown = courseOnThePage {
                guard shown.hasTheSameSettingsFile(as: course) else {
                    continue
                }
                course = shown
            }
            let now: Edit = askedAgain(row, in: course)
            if now.repeatedHeading != nil {
                if now.repeatedHeading != row.repeatedHeading || now.original != row.original {
                    replace(now)
                }
                continue
            }
            close(now.id)
            change(course, to: headingsWithWhatIsTyped(now))
            if selected.isEmpty {
                selected = [now.text.trimmingCharacters(in: .whitespacesAndNewlines)]
            }
            // The list is another now, for the other marked rows too.
            saveWhatNoLongerRepeats()
            return
        }
    }

    /// Changes the headings as one step.
    private func change(_ course: Course, to headings: [String]) {
        course.configuration.successCriteriaHeadings = headings
        headingsLeftHere = headings
        autosave?.valuesChanged()
    }

    /// A marked row, asked whether it repeats one against the list as it is
    /// now. One whose own row has gone since is a new row.
    private func askedAgain(_ row: Edit, in course: Course) -> Edit {
        var now: Edit = row
        now.headingsBefore = course.configuration.successCriteriaHeadings
        if let original = now.original, !now.headingsBefore.contains(original) {
            now.original = nil
        }
        now.repeatedHeading = otherRow(repeatedBy: now)
        return now
    }

    private func openRow(_ id: UUID) -> Edit? {
        for row in openRows {
            if row.id == id {
                return row
            }
        }
        return nil
    }

    private func replace(_ row: Edit) {
        for index in openRows.indices {
            if openRows[index].id == row.id {
                openRows[index] = row
            }
        }
    }

    private func close(_ id: UUID) {
        openRows.removeAll(where: { (row: Edit) in
            return row.id == id
        })
        if currentID == id {
            currentID = nil
        }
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
