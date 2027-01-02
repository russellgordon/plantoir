using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// A group in Archived, as the sidebar shows it, brings it back and deletes
/// it (#1002, rulings 23, 79 and 269.2; <c>shared-rules.json → referenceCourses.groups.archived</c>,
/// the mac's <c>ArchivedGroupActions</c>).
/// </summary>
public sealed partial class SidebarPane
{
    // ---- What is drawn -------------------------------------------------------------

    /// <summary>What Archived shows now, by the shelf's file as it is.</summary>
    private List<ArchivedShelf.Row> ArchivedRowsNow() => ArchivedShelf.Rows(Workspace.ArchivedItems, ShelfNow().Arrangement.ArchivedGroups);

    /// <summary>The group in Archived <paramref name="selection"/> names; null when it names none.</summary>
    internal ArchivedShelf.Group? ArchivedGroupNamed(SidebarSelection? selection) =>
        selection is SidebarSelection.ArchivedGroup ? ArchivedShelf.Named(selection, ArchivedRowsNow()) : null;

    /// <summary>The group's row with its courses inside it, folded until the teacher opens it.</summary>
    private SidebarRow ArchivedGroupRow(ArchivedShelf.Group group, IEnumerable<SidebarRow> before)
    {
        string key = ArchivedShelf.FoldKey(group.Id);
        SidebarRow row = before.FirstOrDefault(one => one.FoldKey == key && one.Title == group.Title && one.Tooltip == group.Subtitle)
            ?? new SidebarRow
            {
                Title = group.Title,
                Glyph = Glyphs.Folder,   // the shelf's own
                Tooltip = group.Subtitle,
                IsExpanded = Workspace.IsCourseExpanded(key),
                FoldKey = key,
                Selection = new SidebarSelection.ArchivedGroup(group.Id),
                AutomationId = "archivedGroup-" + group.Id,
            };
        row.Menu = ArchivedGroupMenu(group);
        var courses = new List<SidebarRow>();
        foreach (ArchivedItem item in group.Items) courses.Add(ArchivedItemRow(item, row.Children));
        ApplyDesiredOrder(row.Children, courses);
        return row;
    }

    /// <summary>
    /// Restore, and Delete with the number of archives: each on the group's
    /// page and in the menu bar too. Restore is left out while it must wait
    /// (<see cref="LeaveOutWhatCannotBeUsed"/>), and so is Delete
    /// (<see cref="DeleteArchivedGroupWaits"/>).
    /// </summary>
    private MenuFlyout ArchivedGroupMenu(ArchivedShelf.Group group)
    {
        var row = new SidebarSelection.ArchivedGroup(group.Id);
        var menu = new MenuFlyout();
        var restore = MenuItem("Restore", RestoreGlyph, Selecting(row, () => RestoreArchivedGroup(group)));
        menu.Items.Add(restore);
        ReadsAgainWhileOpen(menu, () => restore.IsEnabled = !RestoreOfAnArchivedGroupWaits(group));
        var delete = MenuItem(BackupDeleteWording.DeleteArchivesCommand(group.Items.Count), Glyphs.Remove, Selecting(row, () => DeleteArchivedGroup(group)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(delete);
        ReadsAgainWhileOpen(menu, () => delete.IsEnabled = !DeleteArchivedGroupWaits(group));
        return menu;
    }

    // ---- Restore ---------------------------------------------------------------------

    /// <summary>Whether Restore on the group is grey, at every door (<see cref="ArchivedShelf.RestoreWaits"/>).</summary>
    internal bool RestoreOfAnArchivedGroupWaits(ArchivedShelf.Group group) =>
        ArchivedShelf.RestoreWaits(group, ShelfNow(),
            item => RestoreWaits(item.CourseCode) || RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode));

    /// <summary>
    /// Restore on a group in Archived, at once: the group and every course
    /// still in it come back in one step. Edit ▸ Undo puts all of it back in
    /// Archived, so nothing is asked.
    /// </summary>
    public async void RestoreArchivedGroup(ArchivedShelf.Group group) => await RestoreTheArchivedGroup(group);

    private async Task RestoreTheArchivedGroup(ArchivedShelf.Group group)
    {
        // Something may have changed since the menu or the page was drawn.
        if (Workspace.WorkspacePath is not { } askedIn || RestoreOfAnArchivedGroupWaits(group)) return;
        string coursesDirectory = Workspace.CoursesDirectory();
        var marks = new List<string>();
        IReadOnlyList<MaterialsNews> told;
        foreach (ArchivedItem item in group.Items) marks.Add(ZipKey(askedIn, item.CourseCode));
        try
        {
            // Marked meanwhile as one course's restore marks it, so a second press, and its courses' own Restore, wait.
            try
            {
                lock (_zipping) _zipping.UnionWith(marks);
                SayTheMarksChanged();
                told = await Task.Run(() => CourseRestorer.RestoreGroup(group, coursesDirectory));
            }
            finally
            {
                lock (_zipping) _zipping.ExceptWith(marks);
                SayTheMarksChanged();
            }
        }
        catch (Exception error)
        {
            string name = error is CourseRestorer.GroupNotRestoredException notRestored ? notRestored.Name : group.Title;
            if (!TheFolderMovedUnderThisConfirmation(askedIn)) Refresh();
            await ShowError(BackupProblemTitle.Restoring(name), error.Message, waitForTheSlot: true);
            return;
        }
        // A window that shows another folder by now keeps its own list and selection.
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        // Folded again if an Undo puts it back in Archived.
        string foldKey = ArchivedShelf.FoldKey(group.Id);
        if (Workspace.IsCourseExpanded(foldKey)) Workspace.SetCourseExpanded(foldKey, false);
        var place = new ReferenceShelf.Place.Made(group.Id);
        Unfold(place);
        Workspace.Selection = null;
        Workspace.ReloadKeepingUnsavedEdits(Workspace.Courses);
        Workspace.Selection = new SidebarSelection.ReferenceGroup(ReferenceGroupActions.SelectionId(place));
        _window.ApplyState();
        RevealTheSelection();
        await SayOfTheMaterials(told, group.Title);
    }

    // ---- Delete ----------------------------------------------------------------------

    /// <summary>Whether Delete on a group in Archived is grey, at every door: it is for any one of its archives (the mac's <c>deleteArchivedGroupWaits</c>).</summary>
    internal bool DeleteArchivedGroupWaits(ArchivedShelf.Group group)
    {
        foreach (ArchivedItem item in group.Items)
            if (DeleteArchiveWaits(item)) return true;
        return !TheFoldersDriveIsThere;
    }

    /// <summary>What Course ▸ Delete Archive says with <paramref name="selection"/> to act on: the number while it is a group in Archived.</summary>
    internal string DeleteArchiveTitleFor(SidebarSelection? selection) =>
        BackupDeleteWording.DeleteArchivesCommand(ArchivedGroupNamed(selection)?.Items.Count ?? 1);

    /// <summary>
    /// Delete on a group in Archived (ruling 269.2, the mac's
    /// <c>deleteArchivedGroup</c>): every archive in it goes to the Recycle Bin
    /// as ONE Undo step, with nothing asked but the questions already approved,
    /// once for the group and before anything goes. Cancel leaves every one. A
    /// group of one is the delete of that archive.
    /// </summary>
    public async void DeleteArchivedGroup(ArchivedShelf.Group group)
    {
        if (group.Items.Count == 1)
        {
            DeleteArchive(group.Items[0]);
            return;
        }
        // Which folder this delete belongs to, taken before anything is asked.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null || DeleteArchivedGroupWaits(group)) return;
        if (_aDeleteIsUnderWay) return;
        _aDeleteIsUnderWay = true;
        try
        {
            var outcome = await Task.Run(() => ArchiveDeleter.DeleteGroup(group, askedIn, answered: null));
            if (outcome.Question is { } question)
            {
                if (!await TheTeacherChoseDeleteForGood(askedIn, question.OnlineOnlyMessage, question.Words)) return;
                outcome = await Task.Run(() => ArchiveDeleter.DeleteGroup(group, askedIn, answered: question));
            }
            foreach (string line in ArchiveDeleter.TrailLines(outcome)) ActivityTrail.Note(ActivityTrail.Event.ArchiveDeleted, line);
            // The delete ran off this thread: a window that shows another folder by now keeps its own selection and
            // list. Read again whatever went, so the row of an archive already gone from disk goes too.
            if (!TheFolderMovedUnderThisConfirmation(askedIn))
            {
                if (outcome.Moved.Concat(outcome.DeletedForGood).Any(item => ArchivedShelf.IsAtOrUnder(item, Workspace.Selection))) Workspace.Selection = null;
                Workspace.Reload();
                LetGoOfAnArchivedGroupThatIsGone();
                _window.ApplyState();
            }
            RefreshTheOtherWindowsOn(askedIn);
            if (outcome.Problem is { } problem)
                await ShowError(BackupProblemTitle.DeletingArchives, problem);
        }
        catch (Exception error)
        {
            // Anything that escapes the door is this alert, never a closed app: this is an async void.
            await ShowError(BackupProblemTitle.DeletingArchives, error.Message);
        }
        finally { _aDeleteIsUnderWay = false; }
    }

    /// <summary>Lets the selection go when it is a group in Archived with no archive left, so the window never says a course was not found.</summary>
    private void LetGoOfAnArchivedGroupThatIsGone()
    {
        if (Workspace.Selection is SidebarSelection.ArchivedGroup && ArchivedGroupNamed(Workspace.Selection) is null) Workspace.Selection = null;
    }

    private void SayTheMarksChanged()
    {
        CopyMarkChanged?.Invoke();
        _window.ApplyMenuEnablement();
        RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }
}
