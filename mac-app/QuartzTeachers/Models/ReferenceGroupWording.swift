import Foundation

/// What a teacher reads about the groups on the Reference Courses shelf
/// (#572, third piece). Every sentence is `contracts/shared-rules.json` →
/// `referenceCourses.groups.wording`, and `ReferenceShelfTests` holds each
/// one to it.
///
/// `{group}` is a group's name as the shelf shows it, `{course}` the code a
/// teacher reads, `{name}` a group name already on the shelf, and
/// `{courses}` "1 course" or "3 courses".
nonisolated enum ReferenceGroupWording {

    // MARK: - Stored properties

    /// On the "Reference Courses" heading's menu, and inside Move to Group.
    static let newGroupMenuItem: String = "New Group…"

    /// The heading's menu button, as VoiceOver and its help name it (#834).
    static let headingMenuLabel: String = "Reference Courses Actions"

    /// The New Group sheet's title.
    static let newGroupTitle: String = "New Group"

    /// The sheets' one field.
    static let nameLabel: String = "Name"

    /// The New Group sheet's button.
    static let createButton: String = "Create"

    /// On a made group's row, and on the no-year group's.
    static let renameGroupMenuItem: String = "Rename Group…"

    /// The Rename Group sheet's title.
    static let renameGroupTitle: String = "Rename Group"

    /// The Rename Group sheet's button.
    static let renameButton: String = "Rename"

    /// On a made group's row: the group and its courses go to Archived at
    /// once, and Edit ▸ Undo brings them back (#1002).
    static let removeGroupMenuItem: String = "Remove Group"

    /// The name sheets' Cancel.
    static let cancelButton: String = "Cancel"

    /// The submenu on a reference course's row and in the Course menu.
    static let moveToGroupMenuItem: String = "Move to Group"

    /// The wizard's picker, shown only when the teacher has made a group.
    static let groupPickerLabel: String = "Group"

    /// The picker's first choice: wherever the school year puts it.
    static let groupPickerDefault: String = "Its school year"

    /// The read-only summary's label for the group a course was put in.
    static let summaryGroupLabel: String = "Group"

    /// Every change refused because the arrangement is there and cannot be
    /// read. Waiting does not help (a hand-edited or foreign-written copy
    /// stays unreadable), so it names the way out instead.
    static let couldNotReadGroups: String =
        "The arrangement of the groups on the reference shelf cannot be read, so nothing was changed. "
        + "Start the Groups Again, on the Reference Courses heading’s menu, sets them up afresh."

    /// On the Reference Courses heading's menu, only while the arrangement
    /// cannot be read.
    static let startAgainMenuItem: String = "Start the Groups Again"

    /// The alert title when it could not be done.
    static let couldNotStartAgainTitle: String = "Could not start the groups again"

    /// Every change refused because a newer Plantoir arranged the shelf.
    static let arrangedByANewerPlantoir: String =
        "The reference shelf’s groups were last arranged by a newer version of Plantoir, "
        + "so this one leaves them as they are."

    /// A change that could not be saved.
    static let couldNotSaveGroups: String =
        "The reference shelf’s groups could not be saved, so nothing was changed."

    /// The name rule's three sentences.
    static let nameIsEmpty: String = "Give the group a name."
    static let nameIsTooLong: String = "A group name can be at most 40 characters."
    static let nameIsAYear: String = "A school year has a group of its own. Choose a name that is not a school year."

    // MARK: - Functions

    static func nameIsTaken(name: String) -> String {
        return "There is already a group called \(name)."
    }

    /// The alert titles for a move and a removal that did not happen.
    static func couldNotMoveTitle(course: String) -> String {
        return "Could not move \(course)"
    }

    static func couldNotRemoveTitle(group: String) -> String {
        return "Could not remove \(group)"
    }

    /// "1 course" or "3 courses".
    static func courses(_ count: Int) -> String {
        return count == 1 ? "1 course" : "\(count) courses"
    }
}
