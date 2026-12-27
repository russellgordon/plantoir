using Item = Plantoir.Core.Models.SubjectMenuRules.Item;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;

namespace Plantoir.Core.Models;

/// <summary>
/// Delete on a selected sidebar row, and the sidebar's − button (#491 items 5
/// and 6; <c>contracts/shared-rules.json</c> → <c>sidebarDeleteKey</c>, run by
/// <c>SidebarDeleteKeyContractTests</c>; the mac's <c>SubjectMenuRules.deleteKeyItem</c>
/// / <c>minusButtonItem</c>). Each RUNS a menu item, so its enablement is the
/// menu's (<see cref="SubjectMenuRules.Enabled"/>) and what it does is
/// the menu's; where the item is greyed, nothing happens. Both belong to the
/// list, so they act only on a row that is in it (ruling 213.10, #1164;
/// <see cref="SidebarTreePath.InTheList"/>), where the menus act on the
/// selection whether its row is there or not.
/// </summary>
public static class SidebarDeleteKey
{
    /// <summary>The item the Delete key runs on a row of this kind, or null (All Backups, a course's section in Archived, nothing selected).</summary>
    public static Item? ItemFor(Row row) => row switch
    {
        Row.Course => Item.RemoveCourse,
        Row.Section => Item.RemoveSection,
        Row.Backup => Item.DeleteBackup,
        Row.Archived or Row.ArchivedGroup => Item.DeleteArchive,
        Row.ReferenceGroup => Item.RemoveGroup,
        _ => null,
    };

    /// <summary>
    /// The item the − button runs: removal only. A backup or an archive is
    /// DELETED for good, which the − button never offers (the mac greys it
    /// there); only the Delete key and the row's own menu reach those. A group
    /// of the shelf is removed as the menu removes it (ruling 213.9).
    /// </summary>
    public static Item? MinusButtonItem(Row row) => row switch
    {
        Row.Course => Item.RemoveCourse,
        Row.Section => Item.RemoveSection,
        Row.ReferenceGroup => Item.RemoveGroup,
        _ => null,
    };

    /// <summary>Whether the − button can be pressed: the row is in the list, its item exists for the row and the menu would allow it.</summary>
    public static bool MinusButtonIsEnabled(SubjectMenuRules.Situation situation, bool rowIsInTheList) =>
        rowIsInTheList && MinusButtonItem(situation.Row) is { } item && SubjectMenuRules.Enabled(situation).Contains(item);

    /// <summary>
    /// The item F2 is drawn beside, and runs, with a row of this kind selected
    /// (ruling 213.8; <c>renameKey</c>): Rename Group… on a group, Rename on
    /// everything else, where it is greyed unless a course can be renamed.
    /// </summary>
    public static Item RenameKeyItem(Row row) => row == Row.ReferenceGroup ? Item.RenameGroup : Item.Rename;

    /// <summary>The kind of row a sidebar selection is; the Backups group's own row is All Backups.</summary>
    public static Row RowOf(SidebarSelection? selection, bool isTheBackupsGroup) =>
        isTheBackupsGroup ? Row.AllBackups : selection switch
        {
            SidebarSelection.CourseItem => Row.Course,
            SidebarSelection.SectionItem => Row.Section,
            SidebarSelection.BackupEntry => Row.Backup,
            SidebarSelection.ArchivedEntry => Row.Archived,
            SidebarSelection.ReferenceGroup => Row.ReferenceGroup,
            SidebarSelection.ArchivedGroup => Row.ArchivedGroup,
            SidebarSelection.ArchivedSection => Row.ArchivedSection,
            _ => Row.None,
        };
}
