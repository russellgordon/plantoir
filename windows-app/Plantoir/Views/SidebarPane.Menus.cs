using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Services;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Views;

/// <summary>
/// The sidebar's half of the menu bar's Course and Section menus (#488, the
/// mac's #457): every Course and Section item that acts on a ROW runs here,
/// through the SAME functions the row's context menu calls — never a copy.
/// What is selected is read when the item RUNS, not when the menu was drawn,
/// so an item can never act on a row the teacher has since left.
/// </summary>
public sealed partial class SidebarPane
{
    // ---- Selecting the row a context menu acts on (#488) -------------------

    /// <summary>
    /// A context-menu item's action, run after its row is SELECTED — so what is
    /// selected afterwards is what the item acted on, and the Course and Section
    /// menus name the same thing (mac #457 item 4). Rename too: on Windows it is
    /// a dialog, not a field edited in place, so the mac's reason to leave
    /// Rename unselected (its field lost focus to the selection change) does
    /// not arise here.
    /// </summary>
    /// <summary>
    /// Open in Browser and Stop Showing Deployed Folder on a section row (#889,
    /// the mac's #850), drawn only when they apply, as this menu's rule is:
    /// Open in Browser while the deployed folder can be opened, Stop while it
    /// is shown, read when the menu is drawn, which is when it opens. A group
    /// of their own, after a separator (the mac's D43: they have no icon, and
    /// Open in Obsidian has one). The row is selected first and its window
    /// acts, so the one Open in Browser opens the preview there if one shows.
    /// </summary>
    private void AddDeployedFolderItems(MenuFlyout menu, Course course, int number, SidebarSelection row)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        bool offered = DeployedFolderOpening.Offer(course, number, folder).Decision.Kind == DeployedFolderOffer.Kind.Offered;
        bool shown = DeployedFolderOpening.IsShown(course, number, folder);
        if (!offered && !shown) return;
        menu.Items.Add(new MenuFlyoutSeparator());
        if (offered)
            menu.Items.Add(MenuItem(DeployedFolderWording.MenuItem, "",
                SelectingWithoutAsking(row, () => _window.OpenInBrowserFromARow(course, number))));
        if (shown)
            menu.Items.Add(MenuItem(DeployedFolderWording.StopMenuItem, "",
                SelectingWithoutAsking(row, () => DeployedFolderOpening.Stop(course, number, folder))));
    }

    /// <param name="detail">Tells apart two items made by one line of code for one row.</param>
    private Action Selecting(SidebarSelection selection, Action action, object? detail = null) => () =>
    {
        SelectRow(selection);
        _window.WhenTheFolderIsThere(action, chosen: (selection, detail ?? action.Method));   // #1068, ruling 225.5
    };

    /// <summary>The same for an item that needs no working folder, and for Back Up Now, which says it in its own words.</summary>
    private Action SelectingWithoutAsking(SidebarSelection selection, Action action) => () =>
    {
        SelectRow(selection);
        action();
    };

    /// <summary>Select a row as a click on it would: the window's selection AND the tree's highlight.</summary>
    internal void SelectRow(SidebarSelection selection)
    {
        if (!Equals(Workspace.Selection, selection)) Workspace.Selection = selection;
        if (FindRow(_roots, selection) is { } row && IsInTheTree(selection) && !ReferenceEquals(Tree.SelectedItem, row))
        {
            try { Tree.SelectedItem = row; }
            catch (Exception ex) { App.LogDiagnostic($"SelectRow could not highlight the row: {ex.Message}"); }
        }
    }

    // ---- The highlight and the selection are one row (rulings 1014, 210) -----

    /// <summary>True while the window's selection is being set from the tree's own, which is then right already.</summary>
    private bool _followingTheTree;

    /// <summary>
    /// The highlighted row IS the selected one, for every kind of row, however
    /// the highlight moved: a click, the arrow keys (which never raise
    /// ItemInvoked) or a screen reader. A heading is not a selection, as on the
    /// mac: the open page and its preview stay. The arrow keys must be able to
    /// pass over one, so while it is highlighted the menus' commands wait
    /// (<see cref="AHeadingIsHighlighted"/>): none acts on a row that is not
    /// the highlighted one.
    /// </summary>
    private void Tree_SelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args)
    {
        SidebarRow? highlighted = null;
        foreach (object item in args.AddedItems)
            highlighted = item as SidebarRow ?? (item as TreeViewNode)?.Content as SidebarRow ?? highlighted;
        // A highlight that only went (its row was redrawn, or folded away) chooses nothing.
        if (highlighted is null) return;
        if (highlighted.Selection is null || Equals(Workspace.Selection, highlighted.Selection))
        {
            _window.ApplyMenuEnablement();   // onto a heading, or back from one to the row still selected
            return;
        }
        _followingTheTree = true;
        try { Workspace.Selection = highlighted.Selection; }
        finally { _followingTheTree = false; }
    }

    /// <summary>True while the highlighted row is a heading ("Backups", "Archived"), which no command acts on.</summary>
    internal bool AHeadingIsHighlighted => Tree.SelectedItem is SidebarRow { Selection: null };

    /// <summary>
    /// The row of <paramref name="selection"/>, only while the list has it: not
    /// kept out by the filter, nor under a folded heading (ruling 213.10, #1164).
    /// What − and the Delete key act on. The menus act on the selection itself.
    /// </summary>
    private SidebarRow? RowInTheList(SidebarSelection? selection) => selection is null ? null
        : SidebarTreePath.InTheList(_roots, row => row.Children, row => Equals(row.Selection, selection), row => row.IsExpanded);

    /// <summary>
    /// The other way round: a selection made elsewhere (the last one, restored
    /// at launch; the assistant's; a row made again by a rename) highlights its
    /// row. No other row stays highlighted when it has none on screen. Folds
    /// and scrolls nothing (<see cref="RevealTheSelection"/> does). A heading
    /// the arrow keys are on keeps the highlight, unless the selection itself
    /// changed or the heading was clicked (<paramref name="evenFromAHeading"/>).
    /// </summary>
    private void HighlightTheSelection(bool evenFromAHeading = false)
    {
        if (_followingTheTree) return;
        // A group above it has just folded and its fold is not judged yet: the row is no longer on screen, though the
        // group still says it is open. Highlighted now, it would stay so inside the folded group (#1164). The
        // judgement leaves the group folded, or opens it again, which asks for the highlight again.
        if (Workspace.Selection is { } chosen
            && SidebarTreePath.To(_roots, row => row.Children, row => Equals(row.Selection, chosen)).Any(_fold.IsNotJudgedYet)) return;
        SidebarRow? target = Workspace.Selection is { } selection && IsInTheTree(selection) ? RowInTheList(selection) : null;
        var highlighted = Tree.SelectedItem as SidebarRow;
        if (ReferenceEquals(highlighted, target)) return;
        bool fromAHeading = highlighted is { Selection: null };
        if (fromAHeading && (!evenFromAHeading || Workspace.Selection is null)) return;
        try { Tree.SelectedItem = target; }
        catch (Exception ex) { App.LogDiagnostic($"HighlightTheSelection could not move the highlight: {ex.Message}"); }
        if (fromAHeading) _window.ApplyMenuEnablement();   // the commands act on the selected row again
    }

    /// <summary>
    /// Rows about to leave the list, or to be put elsewhere in it: the highlight
    /// comes off first if it is on one of them, or on a row below one. A tree
    /// that keeps a row highlighted after the row has gone takes the app down
    /// the next time the highlight is moved (access violation inside
    /// <c>TreeView.SelectedItem</c>, #1164: a course's group folded, then a
    /// letter typed in the filter). <see cref="HighlightTheSelection"/> puts it
    /// back if the selected row is still there.
    /// </summary>
    private void TakeTheHighlightOffWhatLeaves(IEnumerable<SidebarRow> leaving)
    {
        if (Tree.SelectedItem is not SidebarRow highlighted) return;
        if (SidebarTreePath.To(leaving, row => row.Children, row => ReferenceEquals(row, highlighted)).Count == 0) return;
        Tree.SelectedItem = null;
    }

    /// <summary>
    /// Whether the selection's row can be highlighted yet. A course just made has
    /// no nodes for its sections until it is drawn: SelectedItem would then keep
    /// the row and never draw it as selected, and every later try would find it
    /// "selected" already (#1165).
    /// </summary>
    private bool IsInTheTree(SidebarSelection selection) =>
        SidebarTreePath.IsInTheTree(SidebarTreePath.To(_roots, row => row.Children, row => Equals(row.Selection, selection)),
                                    Tree.RootNodes, node => node.Content, node => node.Children);

    /// <summary>The way to the row <see cref="RevealTheSelection"/> is bringing on screen, outermost first; null when none is.</summary>
    private IReadOnlyList<SidebarRow>? _toReveal;

    /// <summary>
    /// Unfold every group the selected row sits in, highlight the row and
    /// scroll to it (#1002, Round 42 number 24): a restored section of a folded
    /// course, or a course in a folded group, is selected where nobody can see
    /// it otherwise. A row has no place in the tree until its group is open and
    /// laid out, so each layout pass takes the next step; choosing another row
    /// ends it.
    /// </summary>
    private void RevealTheSelection()
    {
        if (Workspace.Selection is not { } selection) return;
        var path = SidebarTreePath.To(_roots, row => row.Children, row => Equals(row.Selection, selection));
        if (path.Count == 0) return;   // kept out by the filter
        foreach (var group in path)
        {
            if (ReferenceEquals(group, path[^1])) break;
            group.IsExpanded = true;
            RecordExpansion(group, expanded: true);
        }
        if (_toReveal is null) Tree.LayoutUpdated += RevealAfterALayout;
        _toReveal = path;
        RevealWhatIsLaidOut();
    }

    // Queued, never done inside the pass: opening a group there would ask for a layout within a layout.
    private void RevealAfterALayout(object? sender, object e) =>
        DispatcherQueue.TryEnqueue(() => RevealWhatIsLaidOut());

    private void RevealWhatIsLaidOut()
    {
        if (_toReveal is not { } path) return;
        var target = path[^1];
        if (!Equals(Workspace.Selection, target.Selection) || FindRow(_roots, target.Selection!) != target || RevealNext(path))
        {
            _toReveal = null;
            Tree.LayoutUpdated -= RevealAfterALayout;
        }
    }

    /// <summary>Opens the first group on the way still folded, or highlights the row; true once the row is highlighted and on screen.</summary>
    private bool RevealNext(IReadOnlyList<SidebarRow> path)
    {
        if (ListInside(Tree) is not { } list) return false;
        foreach (var row in path)
        {
            object? listed = null;
            foreach (object item in list.Items)
            {
                if (ReferenceEquals(item, row) || (item is TreeViewNode node && ReferenceEquals(node.Content, row))) listed = item;
            }
            if (listed is null) return false;   // its group is not open yet
            if (Tree.ContainerFromItem(row) is not TreeViewItem container)
            {
                list.ScrollIntoView(listed);    // a row far down has no container until it is scrolled to
                return false;
            }
            if (ReferenceEquals(row, path[^1]))
            {
                SelectRow(row.Selection!);
                container.StartBringIntoView();
                return true;
            }
            if (!container.IsExpanded)
            {
                container.IsExpanded = true;
                return false;
            }
        }
        return false;
    }

    /// <summary>The list a TreeView draws its rows in.</summary>
    private static ListViewBase? ListInside(DependencyObject parent)
    {
        for (int index = 0; index < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, index);
            if ((child as ListViewBase ?? ListInside(child)) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// A row menu's removal (#491 item 6): LAST, behind a separator, as on the
    /// mac. Offered by the menu bar's rule for THAT row, read when the menu
    /// opens (never when it was built — row 104's staleness lesson); run after
    /// selecting the row, through the menu bar's own guard, so it asks the
    /// same question as the menu bar, the − button and the Delete key.
    /// </summary>
    private void AddRemoval(MenuFlyout menu, SidebarSelection row, Item item, string text)
    {
        var removal = MenuItem(text, Glyphs.Remove, Selecting(row, () => _window.RunFromTheSidebar(item, row)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(removal);
        ReadsAgainWhileOpen(menu, () =>
        {
            try { removal.IsEnabled = SubjectMenuRules.Enabled(_window.SituationFor(row)).Contains(item); }
            catch (Exception ex) { App.LogDiagnostic($"{text} could not read its rule: {ex.Message}"); }
        });
    }

    /// <summary>One item of a row's menu and the menu bar's item it is.</summary>
    private sealed record RuledItem(Item Item, MenuFlyoutItem Shown);

    /// <summary><paramref name="shown"/>, noted in <paramref name="ruled"/> as the menu bar's <paramref name="item"/>.</summary>
    private static MenuFlyoutItem Ruled(List<RuledItem> ruled, Item item, MenuFlyoutItem shown)
    {
        ruled.Add(new RuledItem(item, shown));
        return shown;
    }

    /// <summary>
    /// The items of a row's menu that are the menu bar's own, read by the menu
    /// bar's rule for THAT row, so the two can never disagree: Rename and Add
    /// Section… wait for any program's deploy (ruling 209.19), the functions
    /// for a folder rename (209.18).
    /// </summary>
    private void ReadsTheRuleWhileOpen(MenuFlyout menu, SidebarSelection row, IReadOnlyList<RuledItem> ruled) =>
        ReadsAgainWhileOpen(menu, () =>
        {
            try
            {
                var live = SubjectMenuRules.Enabled(_window.SituationFor(row));
                foreach (var one in ruled) one.Shown.IsEnabled = live.Contains(one.Item);
            }
            catch (Exception ex) { App.LogDiagnostic($"A row's menu could not read its rule: {ex.Message}"); }
        });

    /// <summary>
    /// A row's menu LEAVES OUT what cannot be used as it opens (#1014, rulings
    /// 209.17 to 209.19; the menu bar dims instead), with the separators that
    /// would stand at an end or side by side. Decided once an opening, from
    /// what the readers set: while the menu is open an item only greys or
    /// comes back, so nothing moves under the pointer. A menu with nothing
    /// left would open as an empty box, so its items stay, greyed.
    /// </summary>
    private static bool LeaveOutWhatCannotBeUsed(IList<MenuFlyoutItemBase> items)
    {
        bool anyShown = false;
        MenuFlyoutSeparator? between = null;
        foreach (var item in items)
        {
            if (item is MenuFlyoutSeparator separator)
            {
                separator.Visibility = Visibility.Collapsed;
                if (anyShown) between = separator;
                continue;
            }
            bool shown = item.IsEnabled && (item is not MenuFlyoutSubItem sub || LeaveOutWhatCannotBeUsed(sub.Items) && HoldsMoreThanSetUp(sub));
            item.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (!shown) continue;
            if (between is not null) between.Visibility = Visibility.Visible;
            between = null;
            anyShown = true;
        }
        if (!anyShown)
            foreach (var item in items) item.Visibility = item is MenuFlyoutSeparator ? Visibility.Collapsed : Visibility.Visible;
        return anyShown;
    }

    /// <summary>Revise With is left out when every assistant here must wait (<see cref="Plantoir.Core.Models.SetUp.AssistantSetUpPane.ReviseWithIsOffered"/>); any other submenu stays.</summary>
    private static bool HoldsMoreThanSetUp(MenuFlyoutSubItem sub)
    {
        var others = sub.Items.OfType<MenuFlyoutItem>().Where(item => AutomationProperties.GetAutomationId(item) != SetUpAnAssistantInARow).ToList();
        return Plantoir.Core.Models.SetUp.AssistantSetUpPane.ReviseWithIsOffered(others.Count, others.Count(item => item.IsEnabled));
    }

    private const string SetUpAnAssistantInARow = "rowReviseWithSetUpAnAssistant";

    /// <summary>
    /// A row menu's state, read when the menu OPENS (row 104's staleness
    /// lesson) and read AGAIN while it is open, the moment a Rename folder's
    /// claim begins, starts its swap or ends, or a deploy from this app begins
    /// or ends (#1067 B, Russell 2026-12-12: "An open menu greys its items the
    /// moment a rename or deploy starts"), a preview of a course in this app
    /// starts or ends, or this app's assistant starts or stops holding a course
    /// (#1076), or another program's lease on a course of this folder can have
    /// come or gone (<see cref="Plantoir.Core.Assist.LeaseWatcher"/>, #1152).
    /// Only the events: no poll, no timer.
    /// Subscribed from Opened until Closed, so a menu built for a row and not
    /// open holds nothing; each event reads through this pane's dispatcher,
    /// and only while the menu is still open. The decisions are the same
    /// functions <paramref name="readState"/> already calls. What cannot be
    /// used as the menu opens is left out of it (<see cref="LeaveOutWhatCannotBeUsed"/>).
    /// </summary>
    private void ReadsAgainWhileOpen(MenuFlyout menu, Action readState)
    {
        bool listening = false;
        void Changed() => DispatcherQueue.TryEnqueue(() => { if (listening) readState(); });
        void StopListening()
        {
            listening = false;
            CourseActivity.FolderRenameChanged -= Changed;
            CourseActivity.PublishChanged -= Changed;
            CourseActivity.PreviewChanged -= Changed;
            CourseActivity.AssistChanged -= Changed;
            Plantoir.Core.Assist.LeaseWatcher.Changed -= Changed;
            WorkingFolderDrive.Looks.Changed -= Changed;
            MaterialsHolds.Looks.Changed -= Changed;
            CourseActivity.UndoHoldsChanged -= Changed;
            CopyMarkChanged -= Changed;
            _openMenusStopListening.Remove(menu);
        }
        // Listening from the moment the state is read, not from Opened (n9cw review LOW 1): a change raised between
        // Opening and Opened was missed until the menu was opened again. Subscribed once per opening, before the read.
        menu.Opening += (_, _) =>
        {
            if (!listening)
            {
                CourseActivity.FolderRenameChanged += Changed;
                CourseActivity.PublishChanged += Changed;
                CourseActivity.PreviewChanged += Changed;
                CourseActivity.AssistChanged += Changed;
                Plantoir.Core.Assist.LeaseWatcher.Changed += Changed;
                WorkingFolderDrive.Looks.Changed += Changed;   // #1068: the folder's drive gone or back
                MaterialsHolds.Looks.Changed += Changed;   // #1257: a materials folder's
                // #949 E3: an Undo of this copy beginning or ending (E2b's leftover).
                CourseActivity.UndoHoldsChanged += Changed;
                CopyMarkChanged += Changed;   // a copy of a course beginning or ending: Back Up Now waits for it
                // Added to what is there: a menu has a reader for its items and one for its removal.
                _openMenusStopListening[menu] = _openMenusStopListening.GetValueOrDefault(menu) + StopListening;
                listening = true;
            }
            readState();
            LeaveOutWhatCannotBeUsed(menu.Items);
        };
        menu.Closed += (_, _) => StopListening();
    }

    /// <summary>Whether the working folder's drive is connected, as last found (#1068, ruling 225.5).</summary>
    private bool TheFoldersDriveIsThere => !WorkingFolderDrive.IsAway(Workspace.WorkspacePath);

    /// <summary>
    /// The items of a row's menu that wait for nothing but the working folder
    /// itself: greyed, and so left out as the menu opens, while its drive is
    /// not connected (<c>whileTheFolderIsAway.rowMenus</c>). Obsidian's waits
    /// for Obsidian too.
    /// </summary>
    private void NeedOnlyTheFolder(MenuFlyout menu, params MenuFlyoutItem[] items) =>
        ReadsAgainWhileOpen(menu, () =>
        {
            foreach (var item in items) item.IsEnabled = TheFoldersDriveIsThere;
        });

    private void ObsidianNeedsTheFolder(MenuFlyout menu, MenuFlyoutItem obsidian) =>
        ReadsAgainWhileOpen(menu, () => obsidian.IsEnabled = FolderActions.ObsidianIsInstalled && TheFoldersDriveIsThere);

    /// <summary>What each menu open now must do to stop listening (<see cref="ReadsAgainWhileOpen"/>).</summary>
    private readonly Dictionary<MenuFlyout, Action> _openMenusStopListening = new();

    /// <summary>
    /// The window's Closed lets go of any menu still open, so the static
    /// notices never root a closed window (19b review 1, MEDIUM 1): nothing
    /// measured that a flyout raises Closed when its window closes.
    /// </summary>
    internal void LetGoOfOpenMenusAsTheWindowCloses()
    {
        foreach (Action stopListening in _openMenusStopListening.Values.ToList()) stopListening();
    }

    private static SidebarRow? FindRow(IEnumerable<SidebarRow> rows, SidebarSelection selection)
    {
        foreach (var row in rows)
        {
            if (Equals(row.Selection, selection)) return row;
            if (FindRow(row.Children, selection) is { } found) return found;
        }
        return null;
    }

    // ---- One Obsidian route (#488) -----------------------------------------

    /// <summary>
    /// Open in Obsidian, from EVERY route — the section window's toolbar,
    /// Course Settings' toolbar, both rows' menus and the menu bar's two items
    /// (mac #457: <c>WorkspaceModel.openInObsidian(course:sectionNumber:)</c>).
    /// A section reveals the SECTION's folder; the vault is always the course.
    /// A course kept for reference goes through its calm note first, the one
    /// the toolbar used to skip (the plan's finding 0.9). Every other course
    /// goes through <see cref="ObsidianOpenRoute"/> (#581): sequence steps 2–8
    /// of <c>obsidianAddOnsForFigures</c>.
    ///
    /// <para>A SECTION press (every caller that names a section: the section
    /// window's toolbar, Section &gt; Open in Obsidian, a section row's menu, and
    /// the assistant through <c>MainWindow.PressOpenInObsidianFor</c>) opens the
    /// file behind the page that section's preview shows (#681): the address is
    /// read ONCE, here, and resolved against the build's list; every fallback
    /// opens what the press opened before. A course press (section null) opens
    /// exactly what it opened before and writes no trail line.</para>
    ///
    /// <para>Returns what the press came to as soon as it is known - the
    /// assistant's reply is made from it (#690); every other caller drops it.</para>
    /// </summary>
    public Task<OpenInObsidianPress> OpenInObsidian(Course course, int? section, PreviewedPageSource.Page? chosen = null)
    {
        string reveal = section is int number ? course.SectionDirectory(number) : course.DirectoryPath;
        PreviewedPageSource.Answer? answer = chosen;   // #811: a code clicked on the Coverage tab names its page
        if (chosen is null && section is int pressed)
        {
            string? address = _window.PreviewedAddressFor(course.Code, pressed);
            var list = address is null || Workspace.WorkspacePath is not { } folder
                ? null
                : PreviewedPageSource.ReadList(PreviewedPageSource.ListPathFor(folder, course.Code, pressed));
            answer = PreviewedPageSource.Resolve(address, list, course.DirectoryPath);
        }
        if (ReferenceCourse.IsKeptForReference(course))
        {
            var reported = new TaskCompletionSource<OpenInObsidianPress>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = Finishing(OpenReferenceInObsidian(course, reveal, answer, section, reported), reported, answer);
            return reported.Task;
        }
        // Obsidian's add-ons for diagrams and graphs (#581): scanned, offered,
        // added or asked to reopen BEFORE Obsidian opens - all decided in
        // Plantoir.Core's route; this window only shows its two questions.
        var (report, finished) = ObsidianRoute().Press(course, reveal, answer, section);
        _ = Finishing(finished, null, answer);
        return report;
    }

    /// <summary>
    /// The route every open in this window takes, its questions shown over
    /// this window (#581; since #1003 also the closing question and its
    /// alert, so no door here closes Obsidian unasked).
    /// </summary>
    /// <remarks>One for the window, since it holds the window's one wait for Obsidian to close (#1008).</remarks>
    private ObsidianOpenRoute ObsidianRoute() =>
        _obsidianRoute ??= new ObsidianOpenRoute(new ObsidianWorld(ShowDialogSafelyAsync, ShowWhenTheSlotIsFree, TheSlotIsFree));

    private ObsidianOpenRoute? _obsidianRoute;

    /// <summary>The window's wait for Obsidian to close ends as Cancel does (#1008).</summary>
    internal void CancelTheObsidianWaitAsTheWindowCloses() => _obsidianRoute?.CancelTheWaitAsTheWindowCloses();

    /// <summary>
    /// Course Settings' How I Teach row (#360): the PAGE, through the closing
    /// question like every other open (#1003, the mac's
    /// <c>openHowITeachPageInObsidian</c>), without the add-ons scan or a
    /// reference course's note, which that row never had.
    /// </summary>
    public void OpenHowITeachPageInObsidian(Course course, string page) =>
        _ = Finishing(ObsidianRoute().OpenWithoutTheScanAsync(course, course.DirectoryPath, page), null, null);

    /// <summary>
    /// Waits for a press's route so a fault is logged rather than lost, and
    /// makes sure its report completes - with what is TRUE: a route that threw
    /// before reporting (before Obsidian was handed anything, since the open
    /// reports Opened the moment it returns) did not open it, so it is
    /// <c>DidNotOpen</c>, never Opened.
    /// </summary>
    private static async Task Finishing(Task route, TaskCompletionSource<OpenInObsidianPress>? reported, PreviewedPageSource.Answer? answer)
    {
        try
        {
            await route;
            reported?.TrySetResult(new OpenInObsidianPress.Opened(answer));
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Open in Obsidian failed: {ex}");
            reported?.TrySetResult(new OpenInObsidianPress.DidNotOpen());
        }
    }

    // ---- What the menu bar reads -------------------------------------------

    /// <summary>
    /// The scheduled deploy the sidebar is showing for a section (its clock
    /// badge), or null. A section with NO row (the filter hid it, or the tree
    /// has not caught up) is looked up in the list Windows gave last: "no row"
    /// is not "no schedule". Windows itself is never asked here: the menus are
    /// ruled on the window's thread, at every letter in the Filter box and
    /// often besides, and its answer takes seconds (#1164). A click on Schedule
    /// Deploy, Change or Remove asks it afresh.
    /// </summary>
    internal DateTime? ScheduledDeployShownFor(string courseCode, int section)
    {
        var row = FindRow(_roots, new SidebarSelection.SectionItem(courseCode, section));
        if (row is not null) return row.ScheduledDeploy;
        string? folder = Workspace.WorkspacePath;
        return folder is null ? null : Plantoir.Core.Assist.TaskScheduling.NextRunAsLastRead(folder, courseCode, section);
    }

    /// <summary>Courses this app is zipping right now (Back Up Now, Remove Course, the one-section restore, the whole-course restore's archive), by folder and code (#351's "copying").</summary>
    private static readonly HashSet<string> _zipping = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Raised whenever a course is marked or unmarked in <c>_zipping</c> (873-9d1): every open window of this
    /// process greys or ungreys what reads the mark and sets its rows' "Saving a copy" spinners, as a Rename
    /// folder's <c>CourseActivity.FolderRenameChanged</c> does. Raised on the thread that changed the mark.
    /// </summary>
    internal static event Action? CopyMarkChanged;

    /// <summary>A quit has gone ahead, or was taken back: every window greys or ungreys its Restores, which wait for it as for a copy (<see cref="RestoreWaits"/>, #1257).</summary>
    internal static void TheQuitChanged() => CopyMarkChanged?.Invoke();

    private static string ZipKey(string folder, string code) => WorkingFolder.Resolved(folder) + "|" + code;

    /// <summary>Whether this app is zipping a copy of the course — another program's copy is the work lease's to say.</summary>
    internal static bool IsZipping(string folder, string code)
    {
        lock (_zipping) return _zipping.Contains(ZipKey(folder, code));
    }

    /// <summary>
    /// The courses this app is saving a copy of right now (Back Up Now, the one-section restore, the whole-course
    /// restore's archive), each by the code a teacher reads, for the quit question: the mac's
    /// <c>CourseActivity.copiesAQuitAsksAbout</c> (873-9d1f; by name since #992, ruling 207). The code comes from
    /// <paramref name="shown"/>, the asking window's courses, never from the disk a restore is writing.
    /// </summary>
    internal static IReadOnlyList<string> CopiesBeingSaved(IEnumerable<Course> shown)
    {
        List<string> marks;
        lock (_zipping) marks = _zipping.ToList();
        var codes = new List<string>();
        foreach (string mark in marks)
        {
            // ZipKey: the folder, a bar (which no path may hold), the course's folder name.
            string code = mark[(mark.LastIndexOf('|') + 1)..];
            // Its copy is made, or none was needed: the quit waits for the rest of the restore and asks nothing (#1257).
            if (CourseActivity.ARestoreHoldsAQuit(mark[..mark.LastIndexOf('|')], code)) continue;
            Course? course = shown.FirstOrDefault(one => one.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            codes.Add(course is null ? code : ReferenceCourse.ShownCode(course));
        }
        return codes;
    }

    // ---- Running a Course or Section item ----------------------------------

    /// <summary>
    /// Run a menu-bar item on the row it was chosen for, never on the one
    /// selected by now (#770). The caller has asked the window for a dialog and
    /// the rule for the item on that row. Returns false for an item this pane does not own.
    /// </summary>
    internal bool Perform(Item item, SidebarSelection? row)
    {
        var course = Workspace.CourseOf(row);
        int? section = (row as SidebarSelection.SectionItem)?.Number;
        string? folder = Workspace.WorkspacePath;
        switch (item)
        {
            case Item.NewCourse: _ = OpenNewCourseWizard(); return true;
            case Item.ImportCoursesForReference: _ = OpenImportForReference(); return true;
            case Item.RestoreFromArchive:
                if (Workspace.ArchivedItemOf(row) is { } archived) RestoreArchived(archived);
                else if (ArchivedGroupNamed(row) is { } archivedGroup) RestoreArchivedGroup(archivedGroup);
                return true;
            case Item.RestoreFromBackup:
                if (Workspace.BackupItemOf(row) is { } backup) ConfirmRestoreBackup(backup);
                return true;
            case Item.DeleteBackup:
                if (Workspace.BackupItemOf(row) is { } toDelete) DeleteBackup(toDelete);
                return true;
            case Item.DeleteArchive:
                if (Workspace.ArchivedItemOf(row) is { } archiveToDelete) DeleteArchive(archiveToDelete);
                else if (ArchivedGroupNamed(row) is { } groupToDelete) DeleteArchivedGroup(groupToDelete);
                return true;
            case Item.CourseShowInFinder:
                if (Workspace.BackupItemOf(row) is { } shownBackup) FolderActions.ShowInFileExplorer(shownBackup.FilePath);
                else if (Workspace.ArchivedItemOf(row) is { } shownArchive) FolderActions.ShowInFileExplorer(shownArchive.FilePath);
                else if (course is not null) FolderActions.ShowInFileExplorer(course.DirectoryPath);
                return true;
            // A group of the shelf: the one selected, never a selected course's (ruling 210).
            case Item.RenameGroup:
                if (ReferenceGroupOnScreen(row) is { } renamed) _ = AskForAGroupsName(renamed, moving: null);
                return true;
            case Item.RemoveGroup:
                if (ReferenceGroupOnScreen(row) is { Place: ReferenceShelf.Place.Made made } removed)
                    _ = RemoveReferenceGroup(made.Id, removed.Title);
                return true;
        }

        // Nothing selected that the item could act on: a stale click, and nothing to do.
        if (course is null) return true;
        switch (item)
        {
            case Item.AddSection: _ = OpenAddSectionDialog(course); return true;
            case Item.CopyAPage: _ = OpenCopyAPage(course); return true;
            case Item.Rename: _ = OpenRenameCourseDialog(course); return true;
            case Item.SetSchoolYear: _ = SetSchoolYear(course); return true;
            case Item.KeepACopyForReference: _ = KeepACopy(course); return true;
            case Item.BackUpNow: _ = BackUpCourse(course); return true;
            case Item.CourseReviseWithClaude:
            case Item.SectionReviseWithClaude: ReviseWithClaude(course); return true;
            case Item.CourseReviseWithCodex:
            case Item.SectionReviseWithCodex: ReviseWithCodex(course); return true;
            case Item.CourseReviseWithLocalAssistant:
                // Never enabled on a course row (it works per section); kept so
                // a stale enablement can never reach a dead end.
                ReviseWithAi(course, course.SectionNumbers.First());
                return true;
            case Item.SectionReviseWithLocalAssistant:
                if (section is int localIn) ReviseWithAi(course, localIn);
                return true;
            case Item.CourseOpenInObsidian: _ = OpenInObsidian(course, null); return true;
            case Item.SectionOpenInObsidian:
                if (section is int obsidianIn) _ = OpenInObsidian(course, obsidianIn);
                return true;
            case Item.CourseNewTerminalAtFolder: FolderActions.OpenTerminal(course.DirectoryPath); return true;
            case Item.SectionShowInFinder:
                if (section is int shownIn) FolderActions.ShowInFileExplorer(course.SectionDirectory(shownIn));
                return true;
            case Item.SectionNewTerminalAtFolder:
                if (section is int terminalIn) FolderActions.OpenTerminal(course.SectionDirectory(terminalIn));
                return true;
            case Item.RemoveCourse: _ = RemoveCourse(course); return true;
            case Item.RemoveSection:
                if (section is int removing) _ = RemoveSection(course, removing);
                return true;
            case Item.ScheduleDeploy:
                if (section is int scheduling) AskWhenToDeploy(course, scheduling, existing: SetForNow(course, scheduling));
                return true;
            case Item.ChangeDeployTime:
                if (section is int changing && folder is not null
                    && Plantoir.Core.Assist.TaskScheduling.NextRun(folder, course.Code, changing) is { } setFor)
                    AskWhenToDeploy(course, changing, existing: setFor);
                else Refresh();   // gone already: the clock goes, and the menu with it
                return true;
            case Item.CancelScheduledDeploy:
                if (section is int cancelling && folder is not null
                    && Plantoir.Core.Assist.TaskScheduling.NextRun(folder, course.Code, cancelling) is not null)
                    RemoveScheduledDeploy(course, cancelling);
                else Refresh();   // gone already: the clock goes, and the menu with it
                return true;
            case Item.GetReadyForTheStartOfTheYear:
                if (section is int readyIn) _ = OpenStartOfYear(course, readyIn);
                return true;
            case Item.PublishPagesLinksLeadTo:
                if (section is int linksIn) _ = OpenLinksChecklist(course, linksIn);
                return true;
        }
        return false;
    }
}
