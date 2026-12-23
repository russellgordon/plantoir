namespace Plantoir.Core.Models;

/// <summary>
/// The words of the groups a teacher makes on the Reference Courses shelf
/// (#827; <c>shared-rules.json → referenceCourses.groups.wording</c>), by key.
/// <c>ReferenceShelfTests</c> compares every one with the contract.
/// </summary>
public static class ReferenceGroupWording
{
    // ---- Stored properties ---------------------------------------------------------

    public static readonly IReadOnlyDictionary<string, string> Wording = new Dictionary<string, string>
    {
        ["newGroupMenuItem"] = "New Group…",
        ["headingMenuLabel"] = "Reference Courses Actions",
        ["newGroupTitle"] = "New Group",
        ["nameLabel"] = "Name",
        ["createButton"] = "Create",
        ["renameGroupMenuItem"] = "Rename Group…",
        ["renameGroupTitle"] = "Rename Group",
        ["renameButton"] = "Rename",
        ["removeGroupMenuItem"] = "Remove Group",
        ["cancelButton"] = "Cancel",
        ["couldNotRemoveTitle"] = "Could not remove {group}",
        ["moveToGroupMenuItem"] = "Move to Group",
        ["couldNotMoveTitle"] = "Could not move {course}",
        ["groupPickerLabel"] = "Group",
        ["groupPickerDefault"] = "Its school year",
        ["summaryGroupLabel"] = "Group",
        ["nameIsEmpty"] = "Give the group a name.",
        ["nameIsTooLong"] = "A group name can be at most 40 characters.",
        ["nameIsAYear"] = "A school year has a group of its own. Choose a name that is not a school year.",
        ["nameIsTaken"] = "There is already a group called {name}.",
        ["couldNotReadGroups"] =
            "The arrangement of the groups on the reference shelf cannot be read, so nothing was changed. Start the Groups Again, on the Reference Courses heading’s menu, sets them up afresh.",
        ["startAgainMenuItem"] = "Start the Groups Again",
        ["couldNotStartAgainTitle"] = "Could not start the groups again",
        ["arrangedByANewerPlantoir"] =
            "The reference shelf’s groups were last arranged by a newer version of Plantoir, so this one leaves them as they are.",
        ["couldNotSaveGroups"] = "The reference shelf’s groups could not be saved, so nothing was changed.",
    };

    // ---- Computed properties -------------------------------------------------------

    public static string CouldNotReadGroups => Wording["couldNotReadGroups"];
    public static string ArrangedByANewerPlantoir => Wording["arrangedByANewerPlantoir"];
    public static string CouldNotSaveGroups => Wording["couldNotSaveGroups"];

    // ---- Functions -----------------------------------------------------------------

    public static string NameIsTaken(string name) => Wording["nameIsTaken"].Replace("{name}", name);
}
