using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Models.SetUp;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Plantoir.Views;
using Windows.System;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;

namespace Plantoir;

/// <summary>
/// The menu bar (#488, the mac's #457): File, Course, Section, Classes (#990),
/// View and Help,
/// every action a teacher can take on a course or a section, each calling the
/// SAME code as its context-menu and toolbar routes.
/// </summary>
/// <remarks>
/// <para><b>Greyed, never hidden.</b> Which items can be used is
/// <see cref="SubjectMenuRules.Enabled"/> — the contract's rule
/// (<c>shared-rules.json</c> → <c>subjectMenus</c>), fed by
/// <see cref="CurrentSituation"/>. Since #990 that includes presence: the
/// Revise With items for Claude and Codex are drawn on every PC and DIMMED
/// when not installed (<c>outsideAgents.hiddenWhenNotInstalled</c> false),
/// where until then they were left out. No grey line of explanation sits in
/// the Course or Section menu since #990 either (the mac's ruling Q14): a
/// menu holds commands.</para>
///
/// <para><b>WinUI's MenuBarItem has no Opening event</b>, so enablement is
/// applied ahead of time (<see cref="ApplyMenuEnablement"/>) on every change the
/// window can hear — the selection, the folder's state, the section window's
/// chrome, the tools getting ready, activation,
/// a backup zipping — AND when the pointer enters or presses a menu title,
/// which was measured to fire before the flyout draws (PointerEntered about
/// 500 ms before the press; the items' Loaded 3 ms after Tapped). Whatever the
/// menu showed, <see cref="Invoke"/> asks for a dialog and the rule again at
/// the click, which is the guard that counts.</para>
///
/// <para><b>Keys live on the items, and one key means one thing.</b> Measured
/// on this PC (Intel i5-8365U, Windows 11 Pro 26200): an item's key fires with
/// its menu closed and focus in a text box; a key on a DISABLED item does not
/// fire and does not swallow the key (an enabled item later in the bar with
/// the same key fires instead — the opposite of the mac, where the disabled
/// item ate it); with two enabled items the FIRST wins. With focus in the
/// preview's page no XAML key fires at all, and with a ContentDialog up none
/// did either. Ctrl+Shift+O still moves between Course's and Section's Open in
/// Obsidian rather than sitting on both, so the key is drawn once.</para>
///
/// <para><b>Every title and item has an access key (#1088)</b>, the letter
/// shown when Alt is pressed, from <see cref="MenuAccessKeys"/>: given where
/// the item is made (<see cref="GiveItsLetter"/>), and never changed with the
/// item's words. A press goes through the item's own Click, so through
/// <see cref="Invoke"/>, and WinUI presses no greyed or hidden item.</para>
/// </remarks>
public sealed partial class MainWindow
{
    /// <summary>Every item the contract rules, by its contract item.</summary>
    private readonly Dictionary<Item, MenuFlyoutItemBase> _ruled = new();

    private MenuFlyoutSubItem _openRecentMenu = null!;
    private MenuFlyoutSubItem _moveToGroupMenu = null!;
    private Course? _moveToGroupCourse;
    private List<ReferenceGroupActions.MoveTarget> _moveToGroupTargets = [];
    private MenuFlyoutItem _checkForUpdatesItem = null!;
    private KeyboardAccelerator _courseRenameKey = null!;
    private KeyboardAccelerator _groupRenameKey = null!;
    private KeyboardAccelerator _courseObsidianKey = null!;
    private KeyboardAccelerator _sectionObsidianKey = null!;

    // ---- Building -----------------------------------------------------------

    private void BuildMenuBar()
    {
        // ---- File
        var file = FileMenu.Items;
        Add(file, "Open Working Folder…", "fileOpenWorkingFolder", Item.OpenWorkingFolder, Key(VirtualKey.O, VirtualKeyModifiers.Control, "Ctrl+O"));
        _openRecentMenu = new MenuFlyoutSubItem { Text = "Open Recent" };
        AutomationProperties.SetAutomationId(_openRecentMenu, "fileOpenRecent");
        GiveItsLetter(_openRecentMenu, "fileOpenRecent");
        file.Add(_openRecentMenu);
        _ruled[Item.OpenRecent] = _openRecentMenu;
        Add(file, "New Window", "fileNewWindow", null, Key(VirtualKey.N, VirtualKeyModifiers.Control, "Ctrl+N"), () => App.OpenNewWindow());
        Add(file, "New Course…", "fileNewCourse", Item.NewCourse, Key(VirtualKey.N, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+N"));
        file.Add(new MenuFlyoutSeparator());
        // #244: beside Open Working Folder's neighbours, as on the mac, because it begins by choosing a folder.
        Add(file, "Import Courses for Reference…", "fileImportForReference", Item.ImportCoursesForReference);
        Add(file, "Restore from Archive", "fileRestoreFromArchive", Item.RestoreFromArchive);
        Add(file, "Reload Courses", "fileReloadCourses", Item.ReloadCourses, Key(VirtualKey.R, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+R"));
        file.Add(new MenuFlyoutSeparator());
        // No Ctrl+, : it was LABELLED here with no key behind it, and measured,
        // a KeyboardAccelerator on the comma key (VK 188) does not fire at all.
        Add(file, "Settings…", "fileSettings", null, null, () => Settings_Click(this, new RoutedEventArgs()));
        _checkForUpdatesItem = Add(file, UpdateWording.MenuItem, "fileCheckForUpdates", null, null,
            () => { if (App.Updater is { } updater) _ = updater.CheckAsync(teacherAsked: true); });
        _checkForUpdatesItem.Visibility = App.Updater?.IsActive == true ? Visibility.Visible : Visibility.Collapsed;

        // ---- Edit (#949 E1b): Undo and Redo, in MainWindow.EditMenu.cs
        BuildEditMenu();

        // ---- Course: with a section selected these act on its course.
        var course = CourseMenu.Items;
        Add(course, "Add Section…", "courseAddSection", Item.AddSection);
        // Ctrl+Shift+K (#990, Russell 2026-11-20): the mac's Shift-Command-K.
        // Taken by nothing else in this app (#990's key census,
        // documentation/12 → "Menus").
        Add(course, CopyPageWording.Templates["menuItem"], "courseCopyAPage", Item.CopyAPage,
            Key(VirtualKey.K, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+K"));
        course.Add(new MenuFlyoutSeparator());
        // "Rename": no "Course", no ellipsis (mac #491 item 8). It opens a
        // dialog here, but the name is the command's, and a second word for it
        // would be a second command to learn.
        // Dimmed alone since #990 (the mac's ruling Q14: no grey text rows in
        // the menus). Until then a dimmed line under it said what held a
        // rename back (#458/#468); the row's context menu leaves it out (#1014).
        // F2 is on this item, or on Rename Group… while a group is selected
        // (ruling 213.8): ApplyMenuEnablement moves it, as it does Ctrl+Shift+O.
        var rename = Add(course, "Rename", "courseRename", Item.Rename);
        _courseRenameKey = Key(VirtualKey.F2, VirtualKeyModifiers.None, "F2")!.Value.Make(this, Item.Rename);
        rename.KeyboardAccelerators.Add(_courseRenameKey);
        _groupRenameKey = Key(VirtualKey.F2, VirtualKeyModifiers.None, "F2")!.Value.Make(this, Item.RenameGroup);
        Add(course, ReferenceCourse.SetSchoolYearMenuItem, "courseSetSchoolYear", Item.SetSchoolYear);
        // Its items are the selected course's, filled as the menus are ruled (RefreshMoveToGroup).
        _moveToGroupMenu = new MenuFlyoutSubItem { Text = ReferenceGroupWording.Wording["moveToGroupMenuItem"] };
        AutomationProperties.SetAutomationId(_moveToGroupMenu, "courseMoveToGroup");
        GiveItsLetter(_moveToGroupMenu, "courseMoveToGroup");
        course.Add(_moveToGroupMenu);
        _ruled[Item.MoveToGroup] = _moveToGroupMenu;
        Add(course, ReferenceCourse.KeepACopyMenuItem, "courseKeepACopy", Item.KeepACopyForReference);
        course.Add(new MenuFlyoutSeparator());
        // The shelf's groups (#1014, ruling 210): each acts on the group whose own row is selected.
        Add(course, ReferenceGroupWording.Wording["renameGroupMenuItem"], "courseRenameGroup", Item.RenameGroup);
        Add(course, ReferenceGroupWording.Wording["removeGroupMenuItem"], "courseRemoveGroup", Item.RemoveGroup);
        course.Add(new MenuFlyoutSeparator());
        Add(course, "Back Up Now", "courseBackUpNow", Item.BackUpNow);
        Add(course, "Restore from Backup…", "courseRestoreFromBackup", Item.RestoreFromBackup);
        course.Add(new MenuFlyoutSeparator());
        AddReviseWith(course, "course", "Revise With", Item.CourseReviseWithClaude, Item.CourseReviseWithCodex, Item.CourseReviseWithCopilot, Item.CourseReviseWithLocalAssistant);
        var courseObsidian = Add(course, "Open in Obsidian", "courseOpenInObsidian", Item.CourseOpenInObsidian);
        _courseObsidianKey = Key(VirtualKey.O, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+O")!.Value.Make(this, Item.CourseOpenInObsidian);
        courseObsidian.KeyboardAccelerators.Add(_courseObsidianKey);
        Add(course, "Show in File Explorer", "courseShowInFileExplorer", Item.CourseShowInFinder);
        Add(course, "Open in Terminal", "courseOpenInTerminal", Item.CourseNewTerminalAtFolder);
        course.Add(new MenuFlyoutSeparator());
        Add(course, "Delete Backup", "courseDeleteBackup", Item.DeleteBackup);
        Add(course, "Delete Archive", "courseDeleteArchive", Item.DeleteArchive);
        Add(course, "Remove Course", "courseRemoveCourse", Item.RemoveCourse);

        // ---- Section and Classes (#990, Russell's ruling of 2026-11-20:
        // grouping A): both drawn from SubjectMenuLayout, the contract's
        // subjectMenus.layout, a separator between groups and nowhere else.
        // Every item is drawn and dimmed when it cannot be used, never hidden.
        BuildLayoutMenu(SectionMenu, SubjectMenuLayout.Menu.Section);
        BuildLayoutMenu(ClassesMenu, SubjectMenuLayout.Menu.Classes);

        // ---- View: the preview's own navigation.
        var view = ViewMenu.Items;
        Add(view, "Back", "viewBack", Item.Back, Key(VirtualKey.Left, VirtualKeyModifiers.Menu, "Alt+Left"));
        Add(view, "Forward", "viewForward", Item.Forward, Key(VirtualKey.Right, VirtualKeyModifiers.Menu, "Alt+Right"));
        view.Add(new MenuFlyoutSeparator());
        Add(view, "Reload Page", "viewReloadPage", Item.ReloadPage, Key(VirtualKey.R, VirtualKeyModifiers.Control, "Ctrl+R"));

        // ---- Help
        var help = HelpMenu.Items;
        // F1 is Windows' Help key, so it is Plantoir Help's (#491). It goes
        // through Invoke like every other key, so it does nothing under a dialog.
        Add(help, "Plantoir Help", "helpPlantoirHelp", null, Key(VirtualKey.F1, VirtualKeyModifiers.None, "F1"), OpenPlantoirHelp);
        Add(help, AssistWording.PublishingAndDeployingTitle, "helpPublishingAndDeploying", null, null,
            OpenPublishingAndDeploying);
        help.Add(new MenuFlyoutSeparator());
        Add(help, "Report a Problem…", "helpReportAProblem", null, null, () => ReportProblem_Click(this, new RoutedEventArgs()));
        help.Add(new MenuFlyoutSeparator());
        Add(help, "Show Tips Again", "helpShowTipsAgain", null, null, ShowTipsAgain);
        help.Add(new MenuFlyoutSeparator());
        Add(help, "About Plantoir", "helpAbout", null, null, () => About_Click(this, new RoutedEventArgs()));

        // Alt and a title's letter pressed TOGETHER open the menu with no letters
        // showing, and the next letter does nothing, unless the title owns the
        // letters inside it (read in WinUI's source: ScopeTree.h, ProcessNormalKey).
        foreach (var title in AppMenuBar.Items) title.IsAccessKeyScope = true;
        LetterTheBar(ClassNoun.Class);

        // Enablement ahead of the flyout: measured to fire before it draws.
        foreach (var title in new[] { FileMenu, EditMenu, CourseMenu, SectionMenu, ClassesMenu, ViewMenu, HelpMenu })
        {
            title.PointerEntered += (_, _) => MenuIsOpening();
            title.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => MenuIsOpening()), true);
        }
        AppMenuBar.GotFocus += (_, _) => MenuIsOpening();   // opened from the keyboard
        // And when a flyout DRAWS, whatever opened it (the keyboard, UI
        // Automation): its items are Loaded as it opens — measured 3 ms after
        // Tapped — which is still before anything in it can be pressed. The
        // first item of each menu stands for all of them, so a menu opening
        // re-reads the situation once, not once per item.
        foreach (var title in new[] { FileMenu, EditMenu, CourseMenu, SectionMenu, ClassesMenu, ViewMenu, HelpMenu })
            if (title.Items.FirstOrDefault() is FrameworkElement first)
            {
                first.Loaded += (_, _) => MenuIsOpening();
                // #514: a menu closing, however (Escape, a click outside, an
                // item chosen) — measured, the first item's Unloaded fires on
                // every close: Alt released inside it was never seen, so the
                // button's title reads the keyboard again.
                first.Unloaded += (_, _) => ReadTheModifierAgain();
            }

        RebuildOpenRecent();
        OpenRecentList.Changed += OpenRecentChanged;
        // #990: a missing assistant's Revise items are dimmed, so an answer
        // that arrives after the window is built greys or ungreys them.
        OutsideAssistantPresence.Changed += AssistantPresenceChanged;
    }

    /// <summary>A key for an item: its key, modifiers and the name the #191 record writes.</summary>
    private readonly record struct MenuKey(VirtualKey Key, VirtualKeyModifiers Modifiers, string Name)
    {
        public KeyboardAccelerator Make(MainWindow window, Item? item, Action? run = null)
        {
            var accelerator = new KeyboardAccelerator { Key = Key, Modifiers = Modifiers };
            string name = Name;
            accelerator.Invoked += (_, args) =>
            {
                // Handled, always: an accelerator left unhandled goes on to
                // raise the item's Click (measured), which would run it twice.
                args.Handled = true;
                window.Invoke(item, run, name);
            };
            return accelerator;
        }
    }

    private static MenuKey? Key(VirtualKey key, VirtualKeyModifiers modifiers, string name) => new MenuKey(key, modifiers, name);

    /// <summary>
    /// Section ▸ or Classes ▸, from <see cref="SubjectMenuLayout"/>: its title,
    /// then each group of entries with a separator before every group but the
    /// first. An item's words, key and AutomationId are this app's own
    /// (<see cref="SubjectMenuLayout.TitleHere"/>, <see cref="SubjectMenuLayout.AutomationIdHere"/>).
    /// </summary>
    private void BuildLayoutMenu(MenuBarItem menu, SubjectMenuLayout.Menu layout)
    {
        // The title follows the selected course (ApplyMenuEnablement): an
        // ordinary course's until the first refresh.
        menu.Title = SubjectMenuLayout.Title(layout, ClassNoun.Class);
        var into = menu.Items;
        bool first = true;
        foreach (var group in SubjectMenuLayout.Groups(layout))
        {
            if (!first) into.Add(new MenuFlyoutSeparator());
            first = false;
            foreach (var entry in group)
            {
                switch (entry)
                {
                    case SubjectMenuLayout.Entry.OfSubmenu(var submenu):
                        // Its items in the layout's order: Claude, Codex, GitHub Copilot, the local assistant.
                        var doors = SubjectMenuLayout.ItemsOf(submenu);
                        AddReviseWith(into, "section", SubjectMenuLayout.Title(submenu), doors[0], doors[1], doors[2], doors[3]);
                        break;
                    case SubjectMenuLayout.Entry.OfItem(var item):
                        AddLayoutItem(into, layout, item);
                        break;
                }
            }
        }
    }

    /// <summary>An item's words in Section ▸ or Classes ▸; a layout item with none draws its name, and the contract test fails on it.</summary>
    private static string LayoutTitle(Item item, ClassNoun noun) => SubjectMenuLayout.TitleHere(item, noun) ?? item.ToString();

    /// <summary>One item of Section ▸ or Classes ▸, with its key where it has one.</summary>
    private void AddLayoutItem(IList<MenuFlyoutItemBase> into, SubjectMenuLayout.Menu layout, Item item)
    {
        string id = SubjectMenuLayout.AutomationIdHere(layout, item);
        switch (item)
        {
            case Item.Preview:
                Add(into, "Preview", id, Item.Preview, Key(VirtualKey.P, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+P"));
                // #514: the mac's Option alternate, as a second visible item (a WinUI
                // menu has no modifier alternates): always titled the opposite of the
                // first, absent while a preview runs, and the SAME item for the rule
                // (Item.Preview, re-checked by Invoke) without taking the first's
                // place in _ruled. No key: Ctrl+Alt+Shift+P is AltGr+Shift+P on many
                // keyboards, a character a teacher may be typing.
                _previewAlternate = Add(into, "Preview at Last Viewed", "sectionPreviewAlternate", Item.Preview,
                                        run: PressThePreviewAlternate, rules: false);
                return;
            case Item.RebuildPreview:
                // Ctrl+Shift+B, the mac's Shift+Cmd+B until #990: kept free for it by #488's key census.
                Add(into, LayoutTitle(item, ClassNoun.Class), id, item, Key(VirtualKey.B, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+B"));
                return;
            case Item.Deploy:
                Add(into, LayoutTitle(item, ClassNoun.Class), id, item, Key(VirtualKey.D, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+D"));
                return;
            case Item.SectionOpenInObsidian:
                Add(into, LayoutTitle(item, ClassNoun.Class), id, item);
                // Its key is moved onto it by ApplyMenuEnablement while a section is selected.
                _sectionObsidianKey = Key(VirtualKey.O, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, "Ctrl+Shift+O")!.Value.Make(this, Item.SectionOpenInObsidian);
                return;
            default:
                // No key on the rest. Ctrl+Z
                // belongs to Edit ▸ Undo (#949 E1b), which leaves a focused
                // text box its own undo.
                Add(into, LayoutTitle(item, ClassNoun.Class), id, item);
                return;
        }
    }

    /// <param name="rules">False for a second item on an item already ruled
    /// (Section's Preview alternate, #514): it is asked of the rule when it
    /// runs, but greyed by hand, so the first keeps its place in <c>_ruled</c>.</param>
    private MenuFlyoutItem Add(IList<MenuFlyoutItemBase> into, string text, string automationId, Item? item,
                               MenuKey? key = null, Action? run = null, bool rules = true)
    {
        var view = new MenuFlyoutItem { Text = text };
        AutomationProperties.SetAutomationId(view, automationId);
        GiveItsLetter(view, automationId);
        view.Click += (_, _) => Invoke(item, run, null);
        if (key is { } k) view.KeyboardAccelerators.Add(k.Make(this, item, run));
        into.Add(view);
        if (rules && item is { } ruled) _ruled[ruled] = view;
        return view;
    }

    /// <summary>
    /// An item's access key (#1088), by its AutomationId. A submenu owns the
    /// letters of its own items; otherwise WinUI counts them among those of
    /// the menu it is in, where they may be another item's.
    /// </summary>
    private static void GiveItsLetter(MenuFlyoutItemBase item, string automationId)
    {
        item.AccessKey = MenuAccessKeys.For(automationId);
        if (item is MenuFlyoutSubItem) item.IsAccessKeyScope = true;
        DrawTheLetterBesideTheRow(item);
    }

    /// <summary>
    /// An item's letter is drawn at the right-hand end of its own row. Left to
    /// choose, WinUI puts it wherever it covers nothing that can be used: not
    /// on a field or a sidebar row behind the menu, but on the greyed row above
    /// or below, where it reads as that row's letter (#1088: K, on Move to
    /// Group). Read in WinUI's source, KeytipAutomaticPlacementAlgorithm.cpp.
    /// </summary>
    private static void DrawTheLetterBesideTheRow(MenuFlyoutItemBase item) =>
        item.KeyTipPlacementMode = KeyTipPlacementMode.Right;

    /// <summary>
    /// The seven titles' access keys: Classes is L, and Meetings, in a club, is
    /// M. None while a dialog is open: this runs whenever the menus are ruled,
    /// and must not give back what the dialog took.
    /// </summary>
    private void LetterTheBar(ClassNoun noun)
    {
        if (DialogGate.IsOpen(Content?.XamlRoot))
        {
            TheLettersGiveWayToTheDialog();
            return;
        }
        var letters = MenuAccessKeys.ForTheBar(noun);
        FileMenu.AccessKey = letters["File"];
        EditMenu.AccessKey = letters["Edit"];
        CourseMenu.AccessKey = letters["Course"];
        SectionMenu.AccessKey = letters["Section"];
        ClassesMenu.AccessKey = letters["Classes"];
        ViewMenu.AccessKey = letters["View"];
        HelpMenu.AccessKey = letters["Help"];
    }

    /// <summary>Whether the closing of a dialog is being listened for, to give the titles their letters again.</summary>
    private bool _theLettersWaitForADialog;

    /// <summary>
    /// While a dialog is open the menus have no letters (#1088), so Alt and a
    /// letter do nothing, as the accelerators do. WinUI looks for letters in
    /// the page behind a dialog too, and a title with one opens its menu
    /// whatever a handler says, so the letters themselves have to go. Told by
    /// the keyboard's move into the dialog (<see cref="KeyboardMoving"/>) or by
    /// the menus being ruled; they are back when its popup closes, or the last
    /// one's when another follows it. No timed wait.
    /// </summary>
    private async void TheLettersGiveWayToTheDialog()
    {
        foreach (var title in AppMenuBar.Items) title.AccessKey = string.Empty;
        // Alt pressed just before the dialog came: the letters showing go too.
        if (AccessKeyManager.IsDisplayModeEnabled) AccessKeyManager.ExitDisplayMode();
        if (_theLettersWaitForADialog) return;
        _theLettersWaitForADialog = true;
        try
        {
            // Asked again in the same step that ends the wait: a dialog that
            // opened as the last one closed is waited for as well.
            while (!IsClosed && DialogGate.IsOpen(Content?.XamlRoot))
                await DialogGate.WhenFreeAsync(() => IsClosed ? null : Content?.XamlRoot);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"the menus' letters could not wait for a dialog: {ex.Message}");
            return;   // the next ruling of the menus asks again
        }
        finally
        {
            _theLettersWaitForADialog = false;
        }
        if (!IsClosed) LetterTheBar(SelectedCourseNoun());
    }

    /// <summary>Section ▸'s second Preview item (#514).</summary>
    private MenuFlyoutItem? _previewAlternate;

    /// <summary>
    /// The alternate, pressed: the other start page — and never a stop. A
    /// menu drawn before a preview started elsewhere still shows it; the
    /// press is refused and the menu redrawn (the plan review's M2).
    /// </summary>
    private void PressThePreviewAlternate()
    {
        if (SelectedSectionDetail() is { } detail && !detail.PressPreview(opposite: true)) ApplyMenuEnablement();
    }

    /// <summary>The local assistant's title inside Revise With ▸ — the menu bar's and every row's.</summary>
    internal const string LocalAssistantMenuItemTitle = "Local AI Assistant…";

    /// <summary>
    /// Revise With ▸ Claude… / Codex… / GitHub Copilot… / Local AI Assistant… (mac #491 item 8's
    /// titles). Since #990 (the mac's D11, Russell's ruling Q9) every item is
    /// DRAWN on every PC, and one whose assistant this PC does not have is
    /// DIMMED, not left out: HIG, The menu bar, "Always show the same set of
    /// menu items… If a menu bar item isn't actionable, disable the action
    /// instead of hiding it from the menu." Enabled means installed
    /// (<see cref="IsInstalledHere"/>) AND allowed by the rule, applied in
    /// <see cref="ApplyMenuEnablement"/>. A row's context menu still HIDES a
    /// missing assistant (HIG, Context menus: "Hide unavailable menu items,
    /// don't dim them"; <c>outsideAgents.hiddenInContextMenusWhenNotInstalled</c>).
    /// Until #990 Claude and Codex were left out of this menu when not installed.
    /// Set Up an Assistant… ends it, after a divider, whatever this PC has (#903;
    /// <c>outsideAgents.setUp.whereItIsOffered</c>): it opens Settings ▸ Other
    /// Assistants and sets up nothing itself.
    /// </summary>
    private void AddReviseWith(IList<MenuFlyoutItemBase> into, string prefix, string title, Item claude, Item codex, Item copilot, Item local)
    {
        var sub = new MenuFlyoutSubItem { Text = title };
        AutomationProperties.SetAutomationId(sub, prefix + "ReviseWith");
        GiveItsLetter(sub, prefix + "ReviseWith");
        Add(sub.Items, ClaudeCodeLauncher.MenuItemTitle, prefix + "ReviseWithClaude", claude);
        Add(sub.Items, CodexLauncher.MenuItemTitle, prefix + "ReviseWithCodex", codex);
        Add(sub.Items, CopilotLauncher.MenuItemTitle, prefix + "ReviseWithCopilot", copilot);
        Add(sub.Items, LocalAssistantMenuItemTitle, prefix + "ReviseWithLocalAssistant", local);
        sub.Items.Add(new MenuFlyoutSeparator());
        Add(sub.Items, AssistantSetUpWording.MenuItem, prefix + "ReviseWithSetUpAnAssistant", null, run: SetUpAnAssistant);
        into.Add(sub);
    }

    /// <summary>Revise With ▸ Set Up an Assistant…, from the menu bar and from a row.</summary>
    internal static void SetUpAnAssistant() => Views.SettingsWindow.Show(Views.SettingsSection.OtherAssistants, fromReviseWith: true);

    /// <summary>
    /// Whether the outside door a Revise With item opens is on this PC, read
    /// from <see cref="OutsideAssistantPresence"/> (asked at launch and when a
    /// window comes to the front, never while a menu draws). True for every
    /// other item. The local assistant is Plantoir's own and runs on every PC
    /// this app runs on, so it is never dimmed for presence.
    /// </summary>
    internal static bool IsInstalledHere(SubjectMenuRules.ReviseTarget door) => door switch
    {
        SubjectMenuRules.ReviseTarget.Claude => OutsideAssistantPresence.ClaudeIsInstalled,
        SubjectMenuRules.ReviseTarget.Codex => OutsideAssistantPresence.CodexIsInstalled,
        SubjectMenuRules.ReviseTarget.Copilot => OutsideAssistantPresence.CopilotIsInstalled,
        _ => true,
    };

    /// <summary>What a presence refresh found differs: grey or ungrey the Revise items (raised off the interface thread).</summary>
    private void AssistantPresenceChanged() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (IsClosed) return;
            ApplyMenuEnablement();
            // A row's own menu is built with the row (#884).
            if (Workspace.State == WorkspaceState.Ready) Sidebar.Refresh();
        });

    // ---- Running ------------------------------------------------------------

    /// <summary>
    /// Every item's click and key come here. A dialog up stops everything (the
    /// #191 record notes a key that arrived under one), and a ruled item is
    /// asked of the rule AGAIN — the menu may have been drawn before a preview
    /// started in another window, and what it showed is not what it may do.
    /// </summary>
    private void Invoke(Item? item, Action? run, string? keyName) =>
        Invoke(item, run, keyName, RowToActOn);

    /// <summary>
    /// The same for the row <paramref name="row"/>, taken as the command is chosen: the disk is asked
    /// before it runs, and it acts on that row whatever is selected by then (#770).
    /// <paramref name="detail"/> tells apart two that share the item and the row.
    /// </summary>
    private void Invoke(Item? item, Action? run, string? keyName, SidebarSelection? row, object? detail = null)
    {
        if (IsClosed) return;
        var root = Content?.XamlRoot;
        bool held = keyName is not null ? DialogGate.Holds(root, keyName) : DialogGate.IsOpen(root);
        if (held) return;
        // F2 renames — unless the teacher is typing, when it does NOTHING. The
        // key is spent either way (MenuKey.Make marks it handled before it gets
        // here, so an unhandled key cannot go on to raise the item's Click and
        // rename anyway); a WinUI text field gives F2 no meaning of its own, so
        // nothing is taken from the teacher (2A's implementation review, L4).
        // A Rename held back by the rule's re-check below is silent too, as the
        // mac's key on a disabled item is — see 12-windows-app.md (L5).
        if (keyName == "F2" && root is not null &&
            FocusManager.GetFocusedElement(root) is TextBox or RichEditBox or PasswordBox or AutoSuggestBox or NumberBox) return;
        // #990: an outside door this PC does not have is dimmed in the menu
        // bar, and asked again here like the rule.
        if (item is { } ruled && (!SubjectMenuRules.Enabled(SituationFor(row)).Contains(ruled)
                                  || SubjectMenuRules.OutsideDoorOf(ruled) is { } door && !IsInstalledHere(door)))
        {
            ApplyMenuEnablement();
            return;
        }
        if (item is Item.Deploy)
        {
            // The section's own Deploy button asks, for the section on screen now.
            RunNow(item, row, run, keyName);
            return;
        }
        if (item is { } needs && SubjectMenuRules.AsksForTheFolder(needs))
        {
            // Asked of the disk, off this thread (#1068, ruling 225.5): what may be done is asked again after it.
            WhenTheFolderIsThere(ChosenCommand.Of(needs, row, detail), chosen =>
            {
                if (SubjectMenuRules.Enabled(SituationFor(chosen.Row)).Contains(chosen.Item)) RunNow(chosen.Item, chosen.Row, run, keyName);
                else ApplyMenuEnablement();
            });
            return;
        }
        RunNow(item, row, run, keyName);
    }

    private void RunNow(Item? item, SidebarSelection? row, Action? run, string? keyName)
    {
        try
        {
            if (run is not null) run();
            else if (item is { } toRun) Run(toRun, row);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"menu item {item?.ToString() ?? keyName ?? "?"} failed: {ex}");
        }
    }

    /// <summary>
    /// A ruled item run from the sidebar — the − button, the Delete key, a
    /// row menu's Remove… (#491 items 5–6) — through the menu bar's own guard:
    /// a dialog up stops it (and, with <paramref name="keyName"/>, the #191
    /// record notes the key's arrival), and an item the rule greys does
    /// NOTHING, silently, as a greyed menu item's key does on the mac.
    /// </summary>
    internal void RunFromTheSidebar(Item item, SidebarSelection? row, string? keyName = null) => Invoke(item, null, keyName, row);

    /// <summary>File → Reload Courses' act, one method for the menu item and the unfinished-restore alert's Check Again (#873 R10w).</summary>
    internal void ReloadCoursesFromTheMenu()
    {
        Workspace.ReloadTryingAgain();
        ApplyState();
    }

    /// <summary>The window's own items here; every one that acts on a row goes to the sidebar, which calls the context menus' own code.</summary>
    private void Run(Item item, SidebarSelection? row)
    {
        var detail = SelectedSectionDetail();
        switch (item)
        {
            case Item.OpenWorkingFolder: OpenWorkingFolder_Click(this, new RoutedEventArgs()); return;
            case Item.ReloadCourses: ReloadCoursesFromTheMenu(); return;
            case Item.Preview: detail?.PressPreview(opposite: false); return;
            case Item.Deploy: detail?.PressDeploy(); return;
            case Item.OpenInBrowser: detail?.PressOpenInBrowser(); return;
            case Item.StopShowingDeployedFolder:
                // #889: every show of the selected section, and a start still under way.
                if (Workspace.Selection is SidebarSelection.SectionItem(var stopCode, var stopNumber)
                    && Workspace.WorkspacePath is { } stopFolder
                    && Workspace.Courses.FirstOrDefault(c => c.Code == stopCode) is { } stopCourse)
                    DeployedFolderOpening.Stop(stopCourse, stopNumber, stopFolder);
                ApplyMenuEnablement();
                return;
            case Item.CheckWebsite: detail?.CheckTheWebsite(); return;
            case Item.DrawACircuit: detail?.PressDrawACircuit(); return;
            case Item.Back: detail?.PreviewGoBack(); return;
            case Item.Forward: detail?.PreviewGoForward(); return;
            case Item.ReloadPage: detail?.PreviewReload(); return;
            case Item.PublishPages or Item.HidePages or Item.PublishClassForADate or Item.RebuildPreview
                or Item.AddClass or Item.ReDateClasses or Item.MakeRoomForClasses
                or Item.ClassDates or Item.RollOverToANewYear:
                _ = RunSectionVerb(item, row);
                return;
            case Item.CourseReviseWithCopilot or Item.SectionReviseWithCopilot:
                if (Workspace.CourseOf(row) is { } revised) _ = Sidebar.ReviseWithCopilot(revised);
                return;
        }
        if (!Sidebar.Perform(item, row)) App.LogDiagnostic($"menu item {item} has no route yet");
    }

    /// <summary>
    /// The section row's Open in Browser (#889), its row already selected: the
    /// one Open in Browser, so the preview while one shows there, the deployed
    /// folder otherwise, said on the trail as from the sidebar.
    /// </summary>
    internal void OpenInBrowserFromARow(Course course, int section)
    {
        if (SelectedSectionDetail() is { HasPreview: true } detail)
        {
            detail.PressOpenInBrowser();
            return;
        }
        if (Workspace.WorkspacePath is { } folder)
            _ = DeployedFolderOpening.OpenAsync(course, section, folder, DeployedFolderFrom.Sidebar, Content?.XamlRoot);
    }

    /// <summary>The section window on screen, only when it is the selected section's.</summary>
    private SectionDetailView? SelectedSectionDetail() =>
        Workspace.Selection is SidebarSelection.SectionItem(var code, var number)
        && DetailHost.Content is SectionDetailView detail
        && string.Equals(detail.CourseCode, code, StringComparison.OrdinalIgnoreCase) && detail.SectionNumber == number
            ? detail : null;

    // ---- What the rule is told ------------------------------------------------

    /// <summary>
    /// The situation as this window sees it NOW: every fact read from the
    /// owner that already decides it — the selection, the folder's readiness,
    /// the course's activity, the section window's own buttons and Course
    /// Settings' own Save — so the menu and the button cannot disagree.
    /// </summary>
    internal SubjectMenuRules.Situation CurrentSituation() => SituationFor(RowToActOn);

    /// <summary>The row a command chosen now acts on. A heading is no row to act on; the open page stays.</summary>
    internal SidebarSelection? RowToActOn => ChosenCommand.RowToActOn(Workspace.Selection, Sidebar.AHeadingIsHighlighted);

    /// <summary>
    /// The situation for <paramref name="selection"/> — the selected row, or a
    /// row whose context menu is opening (#491: its Remove… item is greyed by
    /// the same rule). The section window's and Course Settings' own buttons
    /// are read only for the row they belong to, the selected one; for any
    /// other row they read as not offered, which no removal depends on.
    /// </summary>
    internal SubjectMenuRules.Situation SituationFor(SidebarSelection? selection)
    {
        string? folder = Workspace.WorkspacePath;
        bool hasFolder = folder is not null && Workspace.State == WorkspaceState.Ready && Workspace.WorkspaceProblem is null;
        var row = !hasFolder ? Row.None : SidebarDeleteKey.RowOf(selection, isTheBackupsGroup: false);
        string? selectedCode = selection switch
        {
            SidebarSelection.CourseItem(var c) => c,
            SidebarSelection.SectionItem(var c, _) => c,
            _ => null,
        };
        var course = hasFolder && selectedCode is not null ? Workspace.Courses.FirstOrDefault(c => c.Code == selectedCode) : null;
        if (row is Row.Course or Row.Section && course is null) row = Row.None;   // a selection that names nothing here
        // A group of the shelf (ruling 210), only while its row can be seen.
        var group = row == Row.ReferenceGroup ? Sidebar.ReferenceGroupOnScreen(selection) : null;
        if (row == Row.ReferenceGroup && group is null) row = Row.None;
        var backup = row == Row.Backup && selection is SidebarSelection.BackupEntry(var backupId)
            ? Workspace.BackupItems.FirstOrDefault(b => b.Id == backupId) : null;
        var archived = row == Row.Archived && selection is SidebarSelection.ArchivedEntry(var archivedId)
            ? Workspace.ArchivedItems.FirstOrDefault(a => a.Id == archivedId) : null;
        // A group in Archived (#1002): its Restore waits as its own menu's and its page's does.
        var archivedGroup = row == Row.ArchivedGroup ? Sidebar.ArchivedGroupNamed(selection) : null;
        if (row == Row.ArchivedGroup && archivedGroup is null) row = Row.None;
        string? code = course?.Code ?? backup?.CourseCode;
        int? sectionNumber = (selection as SidebarSelection.SectionItem)?.Number;
        bool isTheSelection = Equals(selection, Workspace.Selection);

        bool copying = folder is not null && code is not null &&
                       (WorkLease.IsHeld(folder, code, WorkLease.Copying) || SidebarPane.IsZipping(folder, code));
        var detail = row == Row.Section && isTheSelection ? SelectedSectionDetail() : null;
        bool assisting = folder is not null && course is not null && CourseActivity.IsAssisting(folder, course.Code);
        // #949 E2b (the mac's u7-12b): an Undo or Redo of this copy moving
        // the course, or this section of it, greys what would start there,
        // with no sentence; UndoHoldsChanged redraws when it begins and ends.
        string? undoneCode = code ?? archived?.CourseCode;
        bool aPartOfTheCourseIsUndone = folder is not null && undoneCode is not null
                                        && CourseActivity.CourseIsBeingUndone(folder, undoneCode);
        bool theSectionIsUndone = folder is not null && course is not null && sectionNumber is int undoneIn
                                  && CourseActivity.SectionIsBeingUndone(folder, course.Code, undoneIn);

        var websiteCheck = folder is not null && course is not null && sectionNumber is int checkedIn
            ? WebsiteChecks.Shared.RunOf(folder, course.Code, checkedIn) : null;

        var situation = new SubjectMenuRules.Situation
        {
            HasFolder = hasFolder,
            // Ruling 225.5: greyed while the folder's drive is not connected.
            FolderIsAway = hasFolder && WorkingFolderDrive.IsAway(folder),
            FolderGettingReady = hasFolder && ToolchainReadiness.Refusal(folder) is not null,
            // Restore…'s question counts from the press, its zip's reading
            // before it opens included (#911): the slot is already taken.
            SheetIsUp = DialogGate.IsOpen(Content?.XamlRoot) || Sidebar.IsAskingWhichRestore,
            Row = row,
            KeptForReference = course is not null && ReferenceCourse.IsKeptForReference(course),
            // A course or section row's hold, or a backup or archived row's
            // course under a Rename folder (#899 W8b-19b1): one function.
            StructuralHold = (archivedGroup is not null && Sidebar.RestoreOfAnArchivedGroupWaits(archivedGroup))
                             || folder is not null && (code ?? archived?.CourseCode) is { } heldCode
                             && (CourseActivity.StructuralHoldOn(row, folder, heldCode)
                                 // #1162: a copy of the archived row's course being made in this app.
                                 || (row == Row.Archived && SidebarPane.IsZipping(folder, heldCode))
                                 // Ruling 213 number 1: an archived section with no course in the sidebar to go into.
                                 || (archived is not null && CourseActivity.ASectionWithoutItsCourse(archived, Workspace.Courses))
                                 // #1257: the course that is there is archived first, and its materials cannot be copied.
                                 || (backup is not null && Sidebar.MaterialsHoldOf(backup.CourseCode) != MaterialsHold.None)
                                 || (archived is not null && MaterialsHolds.OnRestoring(archived, Workspace.Courses) != MaterialsHold.None)),
            Busy = folder is not null && course is not null && CourseActivity.IsPreviewingOrPublishing(folder, course.Code),
            Copying = copying,
            MaterialsHeld = course is not null && MaterialsHolds.Of(course.DirectoryPath) != MaterialsHold.None,
            Restoring = (archived is not null && Sidebar.DeleteArchiveWaits(archived))
                        || (archivedGroup is not null && Sidebar.DeleteArchivedGroupWaits(archivedGroup)),
            IsTheOnlySection = course is not null && sectionNumber is not null && course.SectionNumbers.Count <= 1,
            Deploying = folder is not null && course is not null && CourseActivity.IsBeingDeployed(folder, course.Code),
            // Rebuild Preview waits for what its own section's Preview waits for (ruling 209.19).
            SectionDeploying = folder is not null && course is not null && sectionNumber is int deployedIn
                               && CourseActivity.SectionIsBeingDeployed(folder, course.Code, deployedIn),
            // #1067: a Rename folder of the course or section row's course
            // greys Get Ready, the links checklist, Copy a Page and the eight functions (209.18);
            // FolderRenameChanged re-applies the menus when it begins or ends.
            FolderRenameUnderWay = folder is not null && course is not null
                                   && CourseActivity.FolderRenameUnderWayOn(row, folder, course.Code),
            HasSchedule = course is not null && sectionNumber is int scheduled && Sidebar.ScheduledDeployShownFor(course.Code, scheduled) is not null,
            HasLinksOffer = course is not null && sectionNumber is int linksIn && LinksChecklistShowing.Offer(course, linksIn) is not null,
            // Windows' hold (#468): ANY assistant on the course greys
            // every item — the context menus' rule, kept so the two cannot disagree.
            ReviseBlocked = assisting
                ? new HashSet<SubjectMenuRules.ReviseTarget> { SubjectMenuRules.ReviseTarget.Claude, SubjectMenuRules.ReviseTarget.Codex, SubjectMenuRules.ReviseTarget.Copilot, SubjectMenuRules.ReviseTarget.LocalAssistant }
                : new HashSet<SubjectMenuRules.ReviseTarget>(),
            ObsidianInstalled = FolderActions.ObsidianIsInstalled,
            PreviewButtonEnabled = detail?.PreviewButtonIsEnabled == true,
            DeployButtonEnabled = detail?.DeployButtonIsEnabled == true,
            PreviewIsShowing = detail?.HasPreview == true,
            PreviewIsRunning = detail?.PreviewIsRunning == true,
            // #489: whether the menu (any window's) or the assistant is
            // changing the section.
            VerbIsRunning = folder is not null && course is not null && sectionNumber is int runningIn
                            && AVerbIsRunningOn(folder, course.Code, runningIn),
            // #889: read now, from the saved settings and the disk (offeredWhen:
            // a menu opening is one of its events), and this app's shows.
            // The selected section's view holds the offer as last read off the
            // window's thread (lane B review, low 3); a menu's opening asks it
            // to read again. No view, no offer: dimmed.
            DeployedFolderReady = detail?.DeployedFolderReadyAsLastRead == true,
            DeployedFolderShown = folder is not null && course is not null && sectionNumber is int shownIn
                                  && DeployedFolderOpening.IsShown(course, shownIn, folder),
            // #1233: the website as last looked for (WebsiteChecks), never read while a menu is drawn.
            HasWebsiteToCheck = websiteCheck?.Website is not null,
            WebsiteCheckIsRunning = websiteCheck?.IsRunning == true,
            CanGoBack = detail?.CanGoBack == true,
            CanGoForward = detail?.CanGoForward == true,
            // Asked only with a group selected: GroupHeld reads Obsidian's own list from the disk.
            GroupKind = ReferenceGroupActions.KindOf(group?.Place),
            GroupsCannotChange = group is not null && Sidebar.ShelfNow().Refusal is not null,
            GroupHeld = group?.Place is ReferenceShelf.Place.Made made && !Sidebar.MayRemoveGroup(made.Id),
        };
        return SubjectMenuRules.WhileUndoing(situation, aPartOfTheCourseIsUndone, theSectionIsUndone);
    }

    /// <summary>
    /// #889 <c>offeredWhen</c>, "when a menu opens", by every route a menu
    /// opens: the pointer reaching or pressing a title, the keyboard (the bar
    /// takes the focus), and a flyout drawing however it was opened (UI
    /// Automation, the keyboard). The selected section's view reads the offer
    /// off this thread and redraws the menus when it has it (lane B review,
    /// low 3; #1027's review, low 2: the keyboard route drew the cached
    /// answer). A read under way coalesces the calls into one more.
    /// </summary>
    private void MenuIsOpening()
    {
        SelectedSectionDetail()?.ReadTheOfferAgain();
        // #828: and what other programs hold, off this thread; the menus are drawn again when it is read.
        Plantoir.Core.Assist.LeaseWatcher.LookAgain();
        ApplyMenuEnablement();
        EditMenuIsOpening();
    }

    /// <summary>Grey or ungrey every ruled item, and move the keys and titles that follow the selection.</summary>
    internal void ApplyMenuEnablement()
    {
        if (IsClosed || _openRecentMenu is null) return;
        SubjectMenuRules.Situation situation;
        try { situation = CurrentSituation(); }
        catch (Exception ex)
        {
            App.LogDiagnostic($"ApplyMenuEnablement could not read the situation: {ex.Message}");
            return;
        }
        var enabled = SubjectMenuRules.Enabled(situation, previewTakesCommands: SelectedSectionDetail()?.PreviewTakesCommands != false);
        foreach (var (item, view) in _ruled) view.IsEnabled = SubjectMenuRules.EnabledInTheMenuBar(item, enabled, IsInstalledHere);
        RefreshMoveToGroup(enabled.Contains(Item.MoveToGroup));
        // The sidebar's − follows the same rule (#491 item 5).
        Sidebar.RefreshMinusButton(situation);

        // Section ▸ Preview says what the button says with no key held, and
        // its second item the other start page (#514, the contract's titles
        // function): the setting decides both even with no section selected,
        // when both are greyed. The second is absent while Stop Preview shows.
        var opensAt = PreviewStartPage.Read(App.Settings.PreviewOpensAt);
        bool stops = SelectedSectionDetail()?.PreviewButtonStops == true;
        if (_ruled.TryGetValue(Item.Preview, out var preview) && preview is MenuFlyoutItem previewItem)
            previewItem.Text = PreviewStartPage.Words(PreviewStartPage.TitleFor(opensAt, modifierHeld: false, stops));
        if (_previewAlternate is { } alternate)
        {
            alternate.Text = PreviewStartPage.Words(PreviewStartPage.TitleFor(opensAt, modifierHeld: true, previewIsRunning: false));
            alternate.IsEnabled = enabled.Contains(Item.Preview);
            alternate.Visibility = stops ? Visibility.Collapsed : Visibility.Visible;
        }

        // Classes ▸ is titled Meetings while a club is selected (#990,
        // Russell, 2026-11-20 evening: "in a club the menu itself is titled
        // Meetings, on both platforms"), Classes otherwise; it greys nothing.
        var noun = SelectedCourseNoun();
        SectionMenu.Title = SubjectMenuLayout.Title(SubjectMenuLayout.Menu.Section, noun);
        ClassesMenu.Title = SubjectMenuLayout.Title(SubjectMenuLayout.Menu.Classes, noun);
        LetterTheBar(noun);
        // And its items say meeting in a club (#1027): only the words change.
        foreach (var item in Enum.GetValues<Item>())
            if (SubjectMenuLayout.TitleSayingTheNoun(item, noun) is { } words
                && _ruled.TryGetValue(item, out var drawn) && drawn is MenuFlyoutItem titled)
                titled.Text = words;

        // Delete Archive names the number while a group in Archived is selected (#1002, ruling 269.2).
        ((MenuFlyoutItem)_ruled[Item.DeleteArchive]).Text = Sidebar.DeleteArchiveTitleFor(RowToActOn);

        // F2 sits on the one item that renames the selected row.
        bool renamesAGroup = SidebarDeleteKey.RenameKeyItem(situation.Row) == Item.RenameGroup;
        MoveKey(_courseRenameKey, (MenuFlyoutItem)_ruled[Item.Rename], !renamesAGroup);
        MoveKey(_groupRenameKey, (MenuFlyoutItem)_ruled[Item.RenameGroup], renamesAGroup);

        // Ctrl+Shift+O sits on the ONE Open in Obsidian item that can be live.
        bool onSection = situation.Row == Row.Section;
        MoveKey(_courseObsidianKey, (MenuFlyoutItem)_ruled[Item.CourseOpenInObsidian], !onSection);
        MoveKey(_sectionObsidianKey, (MenuFlyoutItem)_ruled[Item.SectionOpenInObsidian], onSection);

        _openRecentMenu.IsEnabled = enabled.Contains(Item.OpenRecent);
        LookAtTheTipsSoon();
    }

    /// <summary>What the selected course (or the selected section's course) calls its class pages; Class with nothing selected.</summary>
    private ClassNoun SelectedCourseNoun()
    {
        string? code = Workspace.Selection switch
        {
            SidebarSelection.CourseItem(var c) => c,
            SidebarSelection.SectionItem(var c, _) => c,
            _ => null,
        };
        var course = code is null ? null : Workspace.Courses.FirstOrDefault(c => c.Code == code);
        return course?.Configuration.ClassNoun ?? ClassNoun.Class;
    }

    private static void MoveKey(KeyboardAccelerator key, MenuFlyoutItem item, bool belongsHere)
    {
        bool isHere = item.KeyboardAccelerators.Contains(key);
        if (belongsHere && !isHere) item.KeyboardAccelerators.Add(key);
        else if (!belongsHere && isHere) item.KeyboardAccelerators.Remove(key);
    }

    // ---- File ▸ Open Recent ---------------------------------------------------

    private void OpenRecentChanged()
    {
        if (IsClosed) return;
        DispatcherQueue.TryEnqueue(() => { if (!IsClosed) RebuildOpenRecent(); });
    }

    /// <summary>
    /// Course ▸ Move to Group (#827): the row's own items for the selected
    /// reference course, greyed too while the groups cannot be changed. Filled
    /// again only when what it says would differ, so an open submenu stands.
    /// </summary>
    private void RefreshMoveToGroup(bool applies)
    {
        Course? course = applies ? Workspace.SelectedCourse : null;
        ReferenceShelf.Reading shelf = course is null ? ReferenceShelf.Read(null) : Sidebar.ShelfNow();
        _moveToGroupMenu.IsEnabled = course is not null && shelf.Refusal is null;
        var targets = course is null ? [] : ReferenceGroupActions.MoveTargets(course, shelf.Arrangement, DateOnly.FromDateTime(DateTime.Now));
        if (ReferenceEquals(course, _moveToGroupCourse) && targets.SequenceEqual(_moveToGroupTargets)) return;
        _moveToGroupCourse = course;
        _moveToGroupTargets = targets;
        if (course is null) _moveToGroupMenu.Items.Clear();
        else
        {
            Sidebar.FillMoveToGroup(_moveToGroupMenu.Items, course, (act, group) => Invoke(Item.MoveToGroup, act, null, RowToActOn, (course.Code, group)));
            LetterTheGroups();
        }
    }

    /// <summary>The menu bar's copy of Move to Group: a number for each group, then New Group…'s letter. A row's own menu has none.</summary>
    private void LetterTheGroups()
    {
        int groups = 0;
        foreach (var item in _moveToGroupMenu.Items)
        {
            if (item is ToggleMenuFlyoutItem) NumberTheName(item, groups++);
            else if (item is MenuFlyoutItem) GiveItsLetter(item, "moveToGroupNewGroup");
        }
    }

    /// <summary>A name of the teacher's own: 1 to 9 by its place, and none after that.</summary>
    private static void NumberTheName(MenuFlyoutItemBase item, int index)
    {
        if (MenuAccessKeys.ForAName(index) is { } number) item.AccessKey = number;
        DrawTheLetterBesideTheRow(item);
    }

    /// <summary>The submenu from the one list: the folders, newest first, then Clear Menu.</summary>
    private void RebuildOpenRecent()
    {
        _openRecentMenu.Items.Clear();
        var folders = OpenRecentList.Entries(App.Settings).ToList();
        var titles = RecentWorkingFolders.Titles(folders);
        for (int index = 0; index < folders.Count; index++)
        {
            string path = folders[index];
            var entry = new MenuFlyoutItem { Text = titles[index] };
            ToolTipService.SetToolTip(entry, path);
            AutomationProperties.SetAutomationId(entry, $"openRecentFolder{index}");
            NumberTheName(entry, index);
            entry.Click += (_, _) => _ = OpenRecentChosen(path);
            _openRecentMenu.Items.Add(entry);
        }
        if (folders.Count > 0) _openRecentMenu.Items.Add(new MenuFlyoutSeparator());
        var clear = new MenuFlyoutItem { Text = "Clear Menu", IsEnabled = folders.Count > 0 };
        AutomationProperties.SetAutomationId(clear, "openRecentClearMenu");
        GiveItsLetter(clear, "openRecentClearMenu");
        clear.Click += (_, _) =>
        {
            if (DialogGate.IsOpen(Content?.XamlRoot)) return;
            OpenRecentList.Clear(App.Settings);
        };
        _openRecentMenu.Items.Add(clear);
    }

    /// <summary>
    /// A folder chosen from Open Recent switches THIS window, as Open Working
    /// Folder… does. One that cannot be opened says why in a dialog over a
    /// window that keeps its folder, and the trail says so with the occasion.
    /// </summary>
    private async Task OpenRecentChosen(string path)
    {
        if (IsClosed || DialogGate.IsOpen(Content?.XamlRoot)) return;
        if (!SubjectMenuRules.Enabled(CurrentSituation()).Contains(Item.OpenRecent)) return;
        if (LastWorkingFolder.WhyItCannotBeReopened(path) is { } reason)
        {
            ActivityTrail.Note(ActivityTrail.Event.WorkingFolderNotReopened,
                $"working folder not reopened ({reason}) — a folder chosen from Open Recent, {path}");
            var dialog = new ContentDialog
            {
                Title = OpenRecentWording.Title(path),
                Content = new TextBlock { Text = OpenRecentWording.Sentence(reason), TextWrapping = TextWrapping.Wrap },
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = Content!.XamlRoot,
            };
            AutomationProperties.SetAutomationId(dialog, "openRecentCannotOpen");
            try { await dialog.ShowAsync(); }
            catch (Exception ex) { App.LogDiagnostic($"Open Recent's dialog could not be shown: {ex.Message}"); }
            return;
        }
        if (IsTheOpenFolder(path))
        {
            // A restore, not a change: nothing about the folder on screen moves.
            Workspace.ChooseWorkspace(path, fromOpenRecent: true);
            return;
        }
        switch (await SyncedFolderChoiceAsync(path))
        {
            case SyncedFolderChoice.GoAhead:
                Workspace.ChooseWorkspace(path, fromOpenRecent: true);
                ShowSyncNoticeIfNeeded();
                return;
            case SyncedFolderChoice.ChooseAnother:
                OpenWorkingFolder_Click(this, new RoutedEventArgs());
                return;
        }
    }

    // ---- Help ▸ Plantoir Help -------------------------------------------------

    /// <summary>Help's contents page, in Plantoir's own Help window (#886).</summary>
    private static void OpenPlantoirHelp()
    {
        HelpWindow.ShowContents();
        App.Tips.Used("findAnswersInHelp");
    }

    // ---- Help ▸ Publishing and Deploying ----------------------------------

    /// <summary>Help's page about the two words, in the same window (#991, HIG D14).</summary>
    private static void OpenPublishingAndDeploying() => HelpWindow.ShowPage(PlantoirHelp.PublishingAndDeployingPageId);
}
