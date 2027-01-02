using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The groups on the Reference Courses shelf as a teacher works with them
/// (#827, the mac's #572 third piece;
/// <c>shared-rules.json → referenceCourses.groups</c>): the heading's menu and
/// its button, a group row's menu, the name dialog, Move to Group and Remove
/// Group. Every change is one Undo step of <see cref="ReferenceShelfStore"/>'s
/// and is announced by its <c>Changed</c>, which draws the shelf again in
/// every window on the folder.
/// </summary>
public sealed partial class SidebarPane
{
    /// <summary>The groups being removed now, in any window of this copy: the folder and the group's id.</summary>
    private static readonly HashSet<string> GroupsBeingRemoved = new(StringComparer.OrdinalIgnoreCase);

    private static string Said(string key) => ReferenceGroupWording.Wording[key];

    /// <summary>The groups as the file has them now; none with no folder open.</summary>
    internal ReferenceShelf.Reading ShelfNow() =>
        Workspace.WorkspacePath is null ? ReferenceShelf.Read(null) : ReferenceShelfStore.Read(Workspace.CoursesDirectory());

    // ---- The heading ---------------------------------------------------------------

    /// <summary>
    /// The heading's menu, from a right-click or its button: New Reference
    /// Course… (#823), New Group…, and, while the groups cannot be changed, why,
    /// with Start the Groups Again when that would help. Filled again each time
    /// it opens.
    /// </summary>
    private MenuFlyout ReferenceShelfMenu()
    {
        var menu = new MenuFlyout();
        void Fill()
        {
            menu.Items.Clear();
            _newReferenceCourseItem = MenuItem(ReferenceCreation.Wording["newReferenceCourseMenuItem"], Glyphs.Add,
                () => _window.WhenTheFolderIsThere(() => _ = OpenNewCourseWizard(forReference: true)));
            _newReferenceCourseItem.IsEnabled = AddCourseButton.IsEnabled;
            menu.Items.Add(_newReferenceCourseItem);
            ReferenceShelf.Reading shelf = ShelfNow();
            var newGroup = MenuItem(Said("newGroupMenuItem"), "", () => _window.WhenTheFolderIsThere(() => _ = AskForAGroupsName(renaming: null, moving: null)));
            newGroup.IsEnabled = shelf.Refusal is null && TheFoldersDriveIsThere;
            menu.Items.Add(newGroup);
            if (!TheFoldersDriveIsThere) return;   // #1068: nothing is known of the groups meanwhile
            if (shelf.Refusal is not { } refusal) return;
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(new MenuFlyoutItem { Text = refusal, IsEnabled = false });
            if (shelf.MayStartAgain) menu.Items.Add(MenuItem(Said("startAgainMenuItem"), "", () => _window.WhenTheFolderIsThere(() => _ = StartTheGroupsAgain())));
        }
        Fill();
        menu.Opening += (_, _) => Fill();
        return menu;
    }

    private MenuFlyoutItem? _newReferenceCourseItem;

    /// <summary>The heading's button: the menu a right-click on the heading opens.</summary>
    private void RowActions_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SidebarRow { Menu: { } menu } } button)
            menu.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
    }

    private async Task StartTheGroupsAgain()
    {
        if (Workspace.WorkspacePath is null) return;
        // Nothing is asked: Edit ▸ Undo puts the old arrangement back.
        ReferenceShelfStore.StartedAgain started = ReferenceShelfStore.StartAgain(Workspace.CoursesDirectory());
        Refresh();
        if (started.Refusal is { } refusal) await ShowError(Said("couldNotStartAgainTitle"), refusal);
    }

    // ---- A group's row -------------------------------------------------------------

    /// <summary>
    /// Rename Group… on a made group and the no-year group; Remove Group on a
    /// made one. No menu where neither can be used: a year group, and every
    /// group while the groups cannot be changed. Each selects its row, then
    /// runs the Course menu's own item on it (ruling 210).
    /// </summary>
    private MenuFlyout? ReferenceGroupMenu(ReferenceShelf.Group group, ReferenceShelf.Reading shelf)
    {
        if (!ReferenceGroupActions.MayBeRenamed(group.Place) || shelf.Refusal is not null) return null;
        var row = new SidebarSelection.ReferenceGroup(ReferenceGroupActions.SelectionId(group.Place));
        var menu = new MenuFlyout();
        var ruled = new List<RuledItem>();
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.RenameGroup,
            MenuItem(Said("renameGroupMenuItem"), Glyphs.Edit, Selecting(row, () => _window.RunFromTheSidebar(SubjectMenuRules.Item.RenameGroup, row)))));
        ReadsTheRuleWhileOpen(menu, row, ruled);
        if (group.Place is ReferenceShelf.Place.Made)
            AddRemoval(menu, row, SubjectMenuRules.Item.RemoveGroup, Said("removeGroupMenuItem"));
        return menu;
    }

    /// <summary>The group <paramref name="selection"/> names, as the shelf has it now, narrowed by the filter; null when it names none.</summary>
    internal ReferenceShelf.Group? ReferenceGroupNamed(SidebarSelection? selection) =>
        selection is SidebarSelection.ReferenceGroup ? ReferenceGroupActions.Named(selection, GroupsDrawnNow()) : null;

    /// <summary>The group a command would act on for <paramref name="selection"/>: null too while the shelf's heading is folded over it.</summary>
    internal ReferenceShelf.Group? ReferenceGroupOnScreen(SidebarSelection? selection) =>
        selection is SidebarSelection.ReferenceGroup
            ? ReferenceGroupActions.OnScreen(selection, GroupsDrawnNow(), headingIsOpen: _referenceGroup is { IsExpanded: true })
            : null;

    private List<ReferenceShelf.Group> GroupsDrawnNow() =>
        ReferenceGroupActions.GroupsToDraw(Workspace.FilteredCourses.Where(ReferenceCourse.IsKeptForReference), ShelfNow().Arrangement, Workspace.FilterText, Today);

    /// <summary>
    /// New Group… (<paramref name="renaming"/> null) or Rename Group…: one
    /// field, its problem said under it as the teacher types, the button greyed
    /// until the name can be used. <paramref name="moving"/> is the course the
    /// new group takes with it, in the same step.
    /// </summary>
    private async Task AskForAGroupsName(ReferenceShelf.Group? renaming, Course? moving)
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        string coursesDirectory = Workspace.CoursesDirectory();
        var name = new TextBox { Header = Said("nameLabel"), Text = renaming?.Title ?? "", MinWidth = 280 };
        AutomationProperties.SetAutomationId(name, "referenceGroupName");
        name.SelectAll();
        var nameEntry = new RefusedEntry(name, "referenceGroupNameProblem");
        // Why the press could not be done, which no other name would put right: it marks no box.
        var problem = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);
        AutomationProperties.SetAutomationId(problem, "referenceGroupProblem");
        AutomationProperties.SetLiveSetting(problem, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var dialog = new ContentDialog
        {
            Title = Said(renaming is null ? "newGroupTitle" : "renameGroupTitle"),
            Content = new StackPanel { Spacing = 8, Children = { nameEntry, StatusColour.WithItsMark(problem) } },
            PrimaryButtonText = Said(renaming is null ? "createButton" : "renameButton"),
            CloseButtonText = Said("cancelButton"),
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(dialog, DialogHelpPages.ReferenceGroups);
        void Say(string? sentence)
        {
            problem.Text = sentence ?? "";
            problem.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
        }
        void Validate()
        {
            ReferenceShelf.NameProblem? found = ReferenceShelf.NameProblemFor(name.Text, renaming?.Place, ShelfNow().Arrangement);
            // An empty field only greys the button; nothing is wrong yet.
            nameEntry.Show(found is null || found.Kind == ReferenceShelf.NameProblemKind.Empty ? null : found.Sentence);
            Say(null);
            DialogButtons.EnablePrimary(dialog, found is null);
        }
        name.TextChanged += (_, _) => Validate();
        Validate();

        ReferenceShelfStore.MadeOutcome? made = null;
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            string? refusal;
            if (renaming is not null)
            {
                refusal = ReferenceShelfStore.RenameGroup(renaming.Place, name.Text, coursesDirectory);
            }
            else
            {
                made = ReferenceShelfStore.MakeGroup(name.Text, coursesDirectory, moving is null ? null
                    : new ReferenceShelfStore.Moving(ReferenceGroupActions.EntryOf(moving, Today), ReferenceGroupActions.EntriesOf(Workspace.Courses, Today)));
                refusal = made.Refusal;
            }
            if (refusal is null) return;
            // Refused at the press: the dialog stays up with the reason.
            args.Cancel = true;
            Say(refusal);
        };
        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (made?.GroupId is { } id) Unfold(new ReferenceShelf.Place.Made(id));
        Refresh();
        if (made?.MoveRefusal is { } notMoved && moving is not null)
            await ShowError(Said("couldNotMoveTitle").Replace("{course}", ReferenceCourse.ShownCode(moving)), notMoved);
    }

    /// <summary>The shelf and one of its groups opened, for a course or group just put there.</summary>
    private void Unfold(ReferenceShelf.Place place)
    {
        foreach (string key in new[] { ReferenceGroupFoldKey, ReferenceGroupActions.FoldKey(place) }) Workspace.SetCourseExpanded(key, true);
        if (_referenceGroup is not null)
        {
            _referenceGroup.IsExpanded = true;
            foreach (SidebarRow row in _referenceGroup.Children)
                if (row.FoldKey == ReferenceGroupActions.FoldKey(place)) row.IsExpanded = true;
        }
        App.RememberOpenWindows();
    }

    // ---- Move to Group -------------------------------------------------------------

    /// <summary>
    /// The items of Move to Group, for a course's row and the Course menu
    /// alike: where its school year puts it, the groups the teacher made, then
    /// New Group…. The one it is in is marked and does nothing.
    /// </summary>
    /// <param name="run">Given the act and the group it moves to; no group for New Group….</param>
    internal void FillMoveToGroup(IList<MenuFlyoutItemBase> items, Course course, Action<Action, ReferenceShelf.Place?> run)
    {
        items.Clear();
        foreach (ReferenceGroupActions.MoveTarget target in ReferenceGroupActions.MoveTargets(course, ShelfNow().Arrangement, Today))
        {
            var item = new ToggleMenuFlyoutItem { Text = target.Title, IsChecked = target.IsCurrent };
            item.Click += (_, _) =>
            {
                item.IsChecked = target.IsCurrent;   // the mark says where the course is, not what was pressed
                run(() => { if (!target.IsCurrent) _ = MoveToGroup(course, target.Place); }, target.Place);
            };
            items.Add(item);
        }
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuItem(Said("newGroupMenuItem"), "", () => run(() => _ = AskForAGroupsName(renaming: null, moving: course), null)));
    }

    private MenuFlyoutSubItem MoveToGroupItem(Course course, SidebarSelection row)
    {
        var item = new MenuFlyoutSubItem { Text = Said("moveToGroupMenuItem"), IsEnabled = ShelfNow().Refusal is null };
        FillMoveToGroup(item.Items, course, (act, group) => Selecting(row, act, (course.Code, group))());
        return item;
    }

    private async Task MoveToGroup(Course course, ReferenceShelf.Place place)
    {
        if (Workspace.WorkspacePath is null) return;
        string? refusal = ReferenceShelfStore.Move(ReferenceGroupActions.EntryOf(course, Today), place,
            ReferenceGroupActions.EntriesOf(Workspace.Courses, Today), Workspace.CoursesDirectory());
        if (refusal is null) Unfold(place);
        Refresh();
        if (refusal is not null)
            await ShowError(Said("couldNotMoveTitle").Replace("{course}", ReferenceCourse.ShownCode(course)), refusal);
    }

    // ---- Remove Group --------------------------------------------------------------

    /// <summary>Each course must be one Remove Course could take now; and none may be open in Obsidian (greyed, never asked).</summary>
    /// <param name="askingTheMaterials">False for Try Again under the alert that said a course's materials could not be copied (#1257): the copy asks the disk itself, and says so again when nothing has changed.</param>
    internal bool MayRemoveGroup(string groupId, bool askingTheMaterials = true)
    {
        if (Workspace.WorkspacePath is not { } folder) return false;
        ReferenceShelf.Reading shelf = ShelfNow();
        return ReferenceGroupActions.MayRemove(shelf, GroupsBeingRemoved.Contains(folder + "|" + groupId),
            ReferenceGroupActions.CoursesIn(groupId, Workspace.Courses, shelf.Arrangement, Today),
            course => RestoreWaits(course.Code) || ReferenceGroupActions.IsBusy(folder, course.Code)
                      || (askingTheMaterials && MaterialsHoldOf(course.Code) != MaterialsHold.None),
            ObsidianFigureAddOnsOffer.VaultsOpen(FolderActions.ObsidianIsRunning, FolderActions.ReadObsidianRegistry()));
    }

    /// <summary>The group and every course in it go to Archived at once, as one step; Edit ▸ Undo brings them back, so nothing is asked.</summary>
    private async Task RemoveReferenceGroup(string groupId, string title, bool isTryAgain = false)
    {
        // Something may have changed since the menu was drawn.
        if (Workspace.WorkspacePath is not { } askedIn || !MayRemoveGroup(groupId, askingTheMaterials: !isTryAgain)) return;
        string coursesDirectory = Workspace.CoursesDirectory();
        List<Course> leaving = ReferenceGroupActions.CoursesIn(groupId, Workspace.Courses, ShelfNow().Arrangement, Today);
        string key = askedIn + "|" + groupId;
        GroupsBeingRemoved.Add(key);
        CourseArchiver.GroupRemoval? removal = null;
        string? refusal = null;
        MaterialsNotCopiedException? stopped = null;
        try
        {
            removal = await Task.Run(() => CourseArchiver.RemoveReferenceGroup(groupId, leaving, coursesDirectory));
            refusal = removal.Refusal;
        }
        catch (MaterialsNotCopiedException notCopied) { stopped = notCopied; }
        catch (Exception error) { refusal = error.Message; }
        finally { GroupsBeingRemoved.Remove(key); }
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (stopped is not null)
        {
            Refresh();
            if (await AskToTryAgainAfterTheMaterials(stopped, MaterialsNotCopiedException.GroupNotRemovedTitle(title), askedIn))
                await RemoveReferenceGroup(groupId, title, isTryAgain: true);
            return;
        }
        if (refusal is not null)
        {
            Refresh();
            await ShowError(Said("couldNotRemoveTitle").Replace("{group}", title), refusal);
            return;
        }
        // The group is gone: nothing is selected, unless another row was chosen meanwhile.
        var gone = new SidebarSelection.ReferenceGroup(ReferenceGroupActions.SelectionId(new ReferenceShelf.Place.Made(groupId)));
        if (Equals(Workspace.Selection, gone)) Workspace.Selection = null;
        foreach (Course course in leaving)
        {
            // One band for each course that had a deploy set for later.
            bool hadADeploy = removal!.CoursesWithDeploysTurnedOff.Contains(course);
            Workspace.NoteRemoved(new CourseRemoval(course.Code, null), ReferenceCourse.ShownCode(course), hadADeploy ? course.SectionNumbers : []);
        }
        Workspace.ReloadKeepingUnsavedEdits(Workspace.Courses);
        _window.ApplyState();
    }
}
