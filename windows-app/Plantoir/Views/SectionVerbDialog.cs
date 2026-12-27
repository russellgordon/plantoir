using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Views;

/// <summary>
/// The Section menu's ONE dialog (#489, the mac's <c>SectionVerbSheet</c>):
/// a single <see cref="ContentDialog"/> that moves through its stages —
/// Choose (the pages, the day, the class and how many) → Plan (the plan
/// twin's own card, with the verb's button; for the three page items a TABLE
/// since #548, and for Re-date and Roll Over since #957) → Working → Result,
/// or Stopped for a rollover that changed nothing — rather than
/// a dialog per stage, because WinUI shows one ContentDialog at a time and a
/// second asked for while the first is closing is refused.
/// </summary>
/// <remarks>
/// <para>A stage changes by cancelling the button's own close
/// (<c>args.Cancel</c>) and doing the work while it stays up, so the dialog
/// stays up throughout. While a call runs, no button can be pressed and the
/// dialog cannot be closed: a change half-seen is worse than a wait.</para>
///
/// <para>A plan twin that REFUSES ends the dialog with its sentence and OK
/// alone — a refusal is an answer, never a proposal to approve. Cancel at the
/// plan writes "cancelled at the plan" on the trail; nothing ran.</para>
/// </remarks>
internal sealed class SectionVerbDialog
{
    private enum Stage { Choose, Plan, Working, Stopped, LeftPartWay, Told, Result }

    private readonly ContentDialog _dialog;
    private readonly SectionVerbs _verbs;
    private readonly Course _course;
    private readonly int _section;
    private readonly Item _item;
    private readonly string _title;
    private Stage _stage = Stage.Choose;
    /// <summary>A change only some of which was made, while the dialog says so (#1068).</summary>
    private ChangeLeftPartWay? _left;
    private IDisposable? _leftIsFollowed;
    /// <summary>Another program's change of the same page, while the dialog says so (#1068, rulings 223.7 and 223.9).</summary>
    private AnotherProgramChangedAPage? _told;
    /// <summary>What the act answered, still to be shown once that is read; null when the dialog closes with it.</summary>
    private string? _answerOwed;
    /// <summary>The window this dialog is in, while it is up, and whether it has closed under it.</summary>
    private MainWindow? _window;
    private bool _windowHasGone;

#if DEBUG
    /// <summary>
    /// A UI test's (#886): when set, every plan and change holds, its wheel turning, until
    /// this release file exists. Set only by the app's
    /// <c>--section-command-holds-for-tests</c>, in <c>App.xaml.cs</c>'s Debug block.
    /// </summary>
    public static string? HoldsForTestsUntil { get; set; }
#endif
    private Func<JsonObject>? _planCall;
    private JsonObject? _pendingCall;
    /// <summary>The plan showing, or last shown: what Try Again compares with.</summary>
    private AssistToolAnswer? _planRead;
    /// <summary>The plan twin's last call, which Try Again makes again after a copy that could not be saved (#1043).</summary>
    private JsonObject? _planAsked;
    /// <summary>The change a copy that could not be saved stopped (#1043); null at every other stage.</summary>
    private JsonObject? _changeThatStopped;
    /// <summary>The front page that could not follow a change that was made, and that change's own answer (#1175); null at every other stage.</summary>
    private (FrontPageStillShows Behind, string Answer)? _frontPage;
    /// <summary>The page another program saved in that same change, said once the front page's message is over (#1175); null when there is none.</summary>
    private AnotherProgramChangedAPage? _toldNext;

    /// <summary>The call the folder was away for, made again by Try Again (#1068, ruling 225.5); null at every other stage.</summary>
    private Func<Task>? _waitsForTheFolder;

    /// <summary>Set by Try Again until its change runs: that change uses the copy of the course the stopped one saved (#1068).</summary>
    private bool _isTryingAgain;

    /// <summary>Another change was still being made: a copy saved before it finished does not hold it, so the next attempt saves a new one in its place (ruling 223.10).</summary>
    private bool _stoppedForAnotherChange;

    /// <summary>Whether an attempt of this dialog's change saved a copy: without one, an earlier change's would be used, or deleted.</summary>
    private bool _hasSavedACopy;

    /// <summary>The table is over a deploy that waits for it (ruling 228.2): what is left of the hide is decided here, and the deploy goes on or not once the dialog has gone.</summary>
    private bool _isAtDeploy;

    /// <summary>How the dialog was left, for that deploy.</summary>
    private TheRestAtDeploy _restAtDeploy;
    private string _verbButton = AssistWording.MenuContinueButton;
    private TextBlock? _workingWords;

    // Choose: Publish Pages… / Hide Pages…
    private PageTickChoice? _pages;
    // Publish Pages…: the question about classes dated after the next class (#475)

    // Choose: Publish Class for a Date…
    private CalendarDatePicker? _day;
    // Choose: Make Room for Classes…
    private ComboBox? _classes;
    private NumberBox? _howMany;
    private IReadOnlyList<AssistWorkspace.MenuClass> _classRows = Array.Empty<AssistWorkspace.MenuClass>();

    private SectionVerbDialog(XamlRoot root, SectionVerbs verbs, Course course, int section, Item item, string title)
    {
        _verbs = verbs;
        _course = course;
        _section = section;
        _item = item;
        _title = title;
        _dialog = new ContentDialog
        {
            Title = title,
            XamlRoot = root,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(_dialog, "sectionVerbDialog");
        DialogHelp.Give(_dialog, DialogHelpPages.ForCommand(item));
        // The dialog's box at every stage, for #655's measurements: the box is
        // not in the UI Automation tree (its element is the whole overlay), so
        // the size it was laid out at is written to the diagnostic log —
        // when the box OR the content changes size, since a hold that keeps
        // the content's height while the buttons' row collapses changes only
        // the box. In a --state-dir run only (the UI tests'): a teacher
        // dragging the window would otherwise write a line per frame.
        if (LogsTheBox)
        {
            _host.SizeChanged += (_, _) => LogTheBox();
            _dialog.Opened += (_, _) =>
            {
                if (Named(_dialog, "BackgroundElement") is FrameworkElement background)
                    background.SizeChanged += (_, _) => LogTheBox();
            };
        }
        _dialog.Content = _host;
        if (IsWide(item))
        {
            // Wide enough for a plan table's columns (four in Re-date's), and the SAME
            // width at every stage: a dialog that widened at the plan would
            // jump (the mac rejected widening mid-flow for that, #524). Since
            // #634 (the mac's #621, the sheets resize) the width follows the
            // WINDOW — 680 at its 900-epx minimum, growing with it up to 300
            // more (PageTableLayout.DialogWidth), never wider than the window
            // less a margin — and a resized window resizes the dialog. The
            // template reads ContentDialogMin/MaxWidth once, so they are set
            // wide open here and the HOST carries the width, at every stage.
            _dialog.Resources["ContentDialogMaxWidth"] = 100000.0;
            // Every fit is #548's up to 756 epx; a taller window gives the
            // table its rows (PlanTableLayout.ExtraRows), so the dialog may be
            // taller than ContentDialog's own 756.
            _dialog.Resources["ContentDialogMaxHeight"] = 100000.0;
            SizeTheHost(root);
        }
        _dialog.PrimaryButtonClick += PrimaryPressed;
        _dialog.SecondaryButtonClick += BackPressed;
        // The resize handler is on the WINDOW's XamlRoot, which outlives this
        // dialog: attached while the dialog is up, and taken off when it closes
        // — at any stage, Cancel and Escape included.
        _dialog.Opened += (_, _) =>
        {
            StartFollowingTheWindow();
            _window = App.OpenWindows.FirstOrDefault(window => ReferenceEquals(window.Content?.XamlRoot, _dialog.XamlRoot));
            if (_window is not null) _window.Closed += TheWindowWent;
        };
        _dialog.Closed += (_, _) =>
        {
            StopRefitting();
            if (_window is not null) _window.Closed -= TheWindowWent;
            LeaveItForNow();
            _cloudflare = null;   // an answer still to come is dropped
        };
        _dialog.Closing += (_, args) =>
        {
            // While a call runs, nothing closes it — Escape included.
            if (_stage == Stage.Working)
            {
                args.Cancel = true;
                return;
            }
            // Done, or Escape, on a front page left behind: the change was
            // made, and its own answer is there to be read (#1175).
            if (args.Result != ContentDialogResult.Primary && _stage == Stage.Stopped && _frontPage is { } left)
            {
                args.Cancel = true;
                LeaveTheFrontPage();
                OnceItStaysOpen(() => ShowWhatFollowsTheFrontPage(left.Answer));
                return;
            }
            // The act went well and has its own answer still to show, by OK, Escape or Show in File Explorer.
            if (_stage == Stage.Told && _answerOwed is { } answer)
            {
                args.Cancel = true;
                _answerOwed = null;
                OnceItStaysOpen(() => ShowResult(answer));
                return;
            }
            // Closed at the plan, by Cancel or by Escape: nothing ran, and
            // the trail says so.
            if (_stage is Stage.Plan)
                SectionVerbs.NoteCancelled(MenuPath(_item, _course.Configuration.ClassNoun), _course.Code, _section, Counts());
        };
    }

    /// <summary>
    /// The next message in this same dialog, once a close it cancelled is
    /// over. A title set while <c>Closing</c> is still raised is drawn, but
    /// the dialog keeps its old name for Narrator (seen in a VM, 2026-12-26).
    /// Working until then, so nothing closes it in between.
    /// </summary>
    private void OnceItStaysOpen(Action showNext)
    {
        _stage = Stage.Working;
        _dialog.DispatcherQueue.TryEnqueue(() =>
        {
            _dialog.Title = _title;
            showNext();
        });
    }

    /// <summary>
    /// Where an item is in the menus, the way the trail says it: the menu that
    /// holds it, from <see cref="SubjectMenuLayout"/> (#990: Section or
    /// Classes), under the title the course's menu bar gives it (Meetings ▸
    /// in a club), and the words it is drawn with there.
    /// </summary>
    internal static string MenuPath(Item item, ClassNoun noun) =>
        SubjectMenuLayout.MenuContaining(item) is not null && SubjectMenuLayout.TitleHere(item, noun) is { } title
            ? SubjectMenuLayout.Path(item, title, noun)
            : item.ToString();

    // ---- Opening it, per item ---------------------------------------------------

    /// <summary>Publish Pages… or Hide Pages…: a searchable tree of boxes, by unit and then by folder (#900).</summary>
    /// <param name="askForTheFolder">The window's door, asked before a list with nothing in it is believed (#1068, ruling 225.5).</param>
    public static async Task ChoosePages(XamlRoot root, SectionVerbs verbs, Course course, int section, bool publishing,
                                         Func<Task<WhereTheFolderIs>> askForTheFolder)
    {
        string sectionText = section.ToString();
        var item = publishing ? Item.PublishPages : Item.HidePages;
        var view = new SectionVerbDialog(root, verbs, course, section, item, publishing
            ? AssistWording.MenuPublishPagesTitle(course.Code, sectionText)
            : AssistWording.MenuHidePagesTitle(course.Code, sectionText));
        AssistWorkspace.MenuPages pages;
        try { pages = Reader(verbs.Folder).PagesToTick(course.Code, section, publishing); }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Section menu could not list the pages: {ex.Message}");
            pages = new(Array.Empty<AssistWorkspace.MenuPage>(), Array.Empty<AssistWorkspace.MenuPage>());
        }
        if (pages.Offered.Count == 0)
        {
            switch (await askForTheFolder())
            {
                case WhereTheFolderIs.Away: return;
                case WhereTheFolderIs.BackAgain:
                    await ChoosePages(root, verbs, course, section, publishing, askForTheFolder);
                    return;
            }
            view.ShowResult(publishing ? AssistWording.MenuNoHiddenPages(course.Code, sectionText)
                                       : AssistWording.MenuNoVisiblePages(course.Code, sectionText));
            await view.Show();
            return;
        }
        view._verbButton = publishing ? AssistWording.MenuPublishButton : AssistWording.MenuHideButton;
        view._planCall = () =>
        {
            var names = view.Ticked();
            view._pendingCall = publishing
                ? SectionVerbs.PublishPages(course.Code, section, names, plan: false)
                : SectionVerbs.HidePages(course.Code, section, names, plan: false);
            return publishing
                ? SectionVerbs.PublishPages(course.Code, section, names, plan: true)
                : SectionVerbs.HidePages(course.Code, section, names, plan: true);
        };
        view.BuildChecklist(pages, publishing);
        await view.Show();
    }

    /// <summary>Publish Class for a Date…: a day, the section's next class day from its dates (tomorrow with none).</summary>
    public static Task ChooseADay(XamlRoot root, SectionVerbs verbs, Course course, int section)
    {
        string sectionText = section.ToString();
        bool meeting = course.Configuration.ClassNoun == ClassNoun.Meeting;
        var view = new SectionVerbDialog(root, verbs, course, section, Item.PublishClassForADate, meeting
            ? AssistWording.MenuPublishClassTitleForAMeeting(course.Code, sectionText)
            : AssistWording.MenuPublishClassTitle(course.Code, sectionText));
        view._verbButton = AssistWording.MenuPublishButton;
        var today = DateOnly.FromDateTime(DateTime.Now);
        var first = FirstDayOffered(verbs.Folder, course.Code, section, today);
        view._day = new CalendarDatePicker
        {
            Date = new DateTimeOffset(first.ToDateTime(new TimeOnly(12, 0))),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(view._day, "sectionVerbDay");
        view._planCall = () =>
        {
            var chosen = DateOnly.FromDateTime((view._day.Date ?? DateTimeOffset.Now).Date);
            view._pendingCall = SectionVerbs.PublishClassOn(course.Code, section, chosen, plan: false);
            return SectionVerbs.PublishClassOn(course.Code, section, chosen, plan: true);
        };
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        panel.Children.Add(Words(meeting ? AssistWording.MenuPickClassDayForAMeeting : AssistWording.MenuPickClassDay));
        panel.Children.Add(view._day);
        view.ShowChoosing(panel);
        return view.Show();
    }

    /// <summary>The day Publish Class for a Date… offers first: the next class day after today, or tomorrow.</summary>
    internal static DateOnly FirstDayOffered(string folder, string courseCode, int section, DateOnly today)
    {
        var remembered = TimetableMemory.Read(folder, courseCode, section, today, recording: false);
        if (remembered?.Dates.Where(day => day > today).OrderBy(day => day).FirstOrDefault() is { } next && next != default)
            return next;
        return today.AddDays(1);
    }

    /// <summary>Make Room for Classes…: the class a new one goes in front of, and how many (1–10).</summary>
    /// <param name="askForTheFolder">The window's door, as <see cref="ChoosePages"/>'.</param>
    public static async Task ChooseWhereToMakeRoom(XamlRoot root, SectionVerbs verbs, Course course, int section,
                                                   Func<Task<WhereTheFolderIs>> askForTheFolder)
    {
        string sectionText = section.ToString();
        bool meeting = course.Configuration.ClassNoun == ClassNoun.Meeting;
        var view = new SectionVerbDialog(root, verbs, course, section, Item.MakeRoomForClasses, meeting
            ? AssistWording.MenuMakeRoomTitleForAMeeting(course.Code, sectionText)
            : AssistWording.MenuMakeRoomTitle(course.Code, sectionText));
        view._verbButton = AssistWording.MenuMakeRoomButton;
        try { view._classRows = Reader(verbs.Folder).ClassesToMakeRoomBefore(course.Code, section); }
        catch (Exception ex) { App.LogDiagnostic($"Section menu could not list the classes: {ex.Message}"); }
        if (view._classRows.Count == 0)
        {
            switch (await askForTheFolder())
            {
                case WhereTheFolderIs.Away: return;
                case WhereTheFolderIs.BackAgain:
                    await ChooseWhereToMakeRoom(root, verbs, course, section, askForTheFolder);
                    return;
            }
        }
        view._classes = new ComboBox { MinWidth = 260 };
        foreach (var row in view._classRows) view._classes.Items.Add(row.Title);
        if (view._classRows.Count > 0) view._classes.SelectedIndex = 0;
        AutomationProperties.SetAutomationId(view._classes, "sectionVerbClass");
        view._howMany = new NumberBox
        {
            Value = 1, Minimum = 1, Maximum = 10, SmallChange = 1,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(view._howMany, "sectionVerbHowMany");
        view._planCall = () =>
        {
            var chosen = view._classRows[Math.Max(0, view._classes.SelectedIndex)];
            int howMany = (int)Math.Clamp(double.IsNaN(view._howMany.Value) ? 1 : view._howMany.Value, 1, 10);
            view._pendingCall = SectionVerbs.MakeRoomForClasses(course.Code, section, chosen.Unit, chosen.Day, howMany, plan: false);
            return SectionVerbs.MakeRoomForClasses(course.Code, section, chosen.Unit, chosen.Day, howMany, plan: true);
        };
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        panel.Children.Add(Words(meeting ? AssistWording.MenuMakeRoomAtForAMeeting : AssistWording.MenuMakeRoomAt));
        panel.Children.Add(view._classes);
        panel.Children.Add(view._howMany);
        view.ShowChoosing(panel);
        DialogButtons.EnablePrimary(view._dialog, view._classRows.Count > 0);
        await view.Show();
    }

    // ---- Classes ▸ Add Class… (#927, the mac's #897 piece A) ---------------------

    /// <summary>Add Class…'s way, chosen in the dialog; null for every other item.</summary>
    private SubjectMenuRules.AddClassWay? _way;
    private SubjectMenuRules.AddClassFacts _addClassFacts = new();
    private readonly List<(string Path, string Title, ListViewItem Row)> _sourceRows = new();
    private ListView? _sources;
    private StackPanel? _copyPart;

    /// <summary>How many classes the copy list shows before it scrolls: the mac's sheet shows 7.</summary>
    internal const int SourceRowsShown = 7;

    /// <summary>
    /// Add Class…: how the class is added, one radio line per way in the
    /// contract's order, a way this section cannot use drawn greyed (never
    /// left out) with the reason lines under the ways
    /// (<c>subjectMenus.addClassSheet</c>), the first usable way chosen. The
    /// next class and a new unit add at once (Add); a copy is picked from a
    /// searchable list of this section's class pages, then its plan, then
    /// Duplicate. The facts are read now, when it opens, never when the menu
    /// is drawn. No confirmation beyond this: each way can be undone.
    /// </summary>
    public static Task ChooseHowToAddAClass(XamlRoot root, SectionVerbs verbs, Course course, int section)
    {
        var noun = course.Configuration.ClassNoun;
        string sectionText = section.ToString();
        var view = new SectionVerbDialog(root, verbs, course, section, Item.AddClass,
                                         AddClassWords.Title(course.Code, sectionText, noun));
        view._addClassFacts = SectionVerbs.AddClassFacts(course, section);
        var ways = SubjectMenuRules.AddClassWays(view._addClassFacts);
        view._way = ways.Count > 0 ? ways[0] : null;
        string unit = SectionVerbs.UnitWordInASentence(course.Configuration.Naming);

        var panel = new StackPanel { Spacing = 12, MinWidth = 460 };
        panel.Children.Add(Words(AddClassWords.HowToAdd(noun)));
        var choices = new RadioButtons { MaxColumns = 1 };
        AutomationProperties.SetName(choices, AddClassWords.HowToAdd(noun));
        AutomationProperties.SetAutomationId(choices, "sectionVerbAddClassWay");
        foreach (var way in Enum.GetValues<SubjectMenuRules.AddClassWay>())
        {
            string label = AddClassWords.Label(SubjectMenuRules.Label(way, view._addClassFacts), noun, unit);
            var radio = new RadioButton
            {
                Content = label,
                Tag = way,
                IsEnabled = ways.Contains(way),
                IsChecked = view._way == way,
            };
            AutomationProperties.SetAutomationId(radio, "sectionVerbAddClassWay-" + Camel(way.ToString()));
            radio.Checked += (_, _) =>
            {
                view._way = way;
                view.UpdateAddClassButton();
            };
            choices.Items.Add(radio);
        }
        panel.Children.Add(choices);
        foreach (var line in SubjectMenuRules.ReasonLines(view._addClassFacts))
        {
            var reason = Words(AddClassWords.Reason(line, noun, unit));
            if (Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var grey) && grey is Brush secondary)
                reason.Foreground = secondary;
            AutomationProperties.SetAutomationId(reason, "sectionVerbAddClassGreyed-" + Camel(line.ToString()));
            panel.Children.Add(reason);
        }

        // The copy's list: this section's class pages, Page and Date, one chosen.
        var reader = Reader(verbs.Folder);
        List<string> pages;
        try { pages = reader.ClassPages(course, section); }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Add Class… could not list the classes: {ex.Message}");
            pages = new List<string>();
        }
        if (pages.Count > 0)
        {
            view._copyPart = new StackPanel { Spacing = 8 };
            view._copyPart.Children.Add(Words(AddClassWords.PickClassToDuplicate(noun)));
            var find = new TextBox { PlaceholderText = AssistWording.MenuFindAPage };
            AutomationProperties.SetName(find, AssistWording.MenuFindAPage);
            AutomationProperties.SetAutomationId(find, "sectionVerbFind");
            view._copyPart.Children.Add(find);
            var list = new ListView
            {
                SelectionMode = ListViewSelectionMode.Single,
                BorderThickness = new Thickness(PageTableLayout.TableBorder),
                CornerRadius = new CornerRadius(4),
                Height = Math.Min(pages.Count, SourceRowsShown) * PlanTableLayout.RowPitch + 2 * PageTableLayout.TableBorder,
            };
            if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
                list.BorderBrush = brush;
            AutomationProperties.SetName(list, AddClassWords.PickClassToDuplicate(noun));
            AutomationProperties.SetAutomationId(list, "sectionVerbSourceTable");
            for (int index = 0; index < pages.Count; index++)
            {
                string page = pages[index];
                string title = System.IO.Path.GetFileNameWithoutExtension(page);
                string day = AssistWorkspace.DateOf(course, section, page) is { } date ? AssistWording.LaterClassesDay(date) : "";
                var grid = new Grid { ColumnSpacing = PageTableLayout.ColumnSpacing };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PageTableLayout.PickDate) });
                var name = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                ToolTipService.SetToolTip(name, title);
                var when = new TextBlock { Text = day, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(when, 1);
                grid.Children.Add(name);
                grid.Children.Add(when);
                var row = new ListViewItem
                {
                    Content = grid,
                    MinHeight = PlanTableLayout.RowPitch,
                    Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
                };
                AutomationProperties.SetAutomationId(row, $"sectionVerbSource{index}");
                AutomationProperties.SetName(row, day.Length > 0 ? $"{title}, {day}" : title);
                view._sourceRows.Add((SectionVerbs.CoursePath(course.DirectoryPath, page), title, row));
                list.Items.Add(row);
            }
            list.SelectionChanged += (_, _) => view.UpdateAddClassButton();
            find.TextChanged += (_, _) =>
            {
                // A chosen class the search hides is let go, so Continue never
                // copies a row the teacher cannot see.
                string wanted = find.Text.Trim();
                var chosen = list.SelectedItem;
                list.Items.Clear();
                foreach (var (_, title, row) in view._sourceRows)
                    if (wanted.Length == 0 || title.Contains(wanted, StringComparison.CurrentCultureIgnoreCase))
                        list.Items.Add(row);
                if (chosen is not null && list.Items.Contains(chosen)) list.SelectedItem = chosen;
                view.UpdateAddClassButton();
            };
            view._sources = list;
            view._copyPart.Children.Add(list);
            panel.Children.Add(view._copyPart);
        }
        view.ShowChoosing(panel);
        view.UpdateAddClassButton();
        return view.Show();
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>The source the copy list has chosen, by its place in the course; null for none.</summary>
    private string? ChosenSource()
    {
        if (_sources?.SelectedItem is not ListViewItem chosen) return null;
        foreach (var (path, _, row) in _sourceRows)
            if (ReferenceEquals(row, chosen)) return path;
        return null;
    }

    /// <summary>
    /// The button and the copy list follow the way: Add for a way that adds at
    /// once, Continue for a copy (a plan follows), live only when the way can
    /// be used and, for a copy, a class is chosen. The list shows for a copy only.
    /// </summary>
    private void UpdateAddClassButton()
    {
        if (_item != Item.AddClass || _stage != Stage.Choose) return;
        bool copy = _way == SubjectMenuRules.AddClassWay.AsACopyOfAClass;
        if (_copyPart is not null) _copyPart.Visibility = copy ? Visibility.Visible : Visibility.Collapsed;
        _dialog.PrimaryButtonText = copy ? AssistWording.MenuContinueButton : AssistWording.MenuAddButton;
        bool usable = _way is { } way && SubjectMenuRules.AddClassWays(_addClassFacts).Contains(way);
        DialogButtons.EnablePrimary(_dialog, usable && (!copy || ChosenSource() is not null));
    }

    /// <summary>Add Class…'s button at Choose: the change at once, or the copy's plan.</summary>
    private async Task AdvanceAddClass()
    {
        string code = _course.Code;
        switch (_way)
        {
            case SubjectMenuRules.AddClassWay.NextInThisUnit:
                await RunChange(SectionVerbs.AddNextClass(code, _section));
                break;
            case SubjectMenuRules.AddClassWay.InANewUnit:
                await RunChange(SectionVerbs.AddNextClassInANewUnit(code, _section));
                break;
            case SubjectMenuRules.AddClassWay.AsACopyOfAClass when ChosenSource() is { } source:
                _verbButton = AssistWording.MenuDuplicateButton;
                _pendingCall = SectionVerbs.DuplicateAsNextClass(code, _section, source, plan: false);
                await RunPlan(SectionVerbs.DuplicateAsNextClass(code, _section, source, plan: true));
                break;
        }
    }

    /// <summary>Re-date Classes…: straight to the plan.</summary>
    public static Task PlanReDate(XamlRoot root, SectionVerbs verbs, Course course, int section)
    {
        string sectionText = section.ToString();
        bool meeting = course.Configuration.ClassNoun == ClassNoun.Meeting;
        var view = new SectionVerbDialog(root, verbs, course, section, Item.ReDateClasses, meeting
            ? AssistWording.MenuReDateTitleForAMeeting(course.Code, sectionText)
            : AssistWording.MenuReDateTitle(course.Code, sectionText));
        view._verbButton = AssistWording.MenuReDateButton;
        view._pendingCall = SectionVerbs.ReDateClasses(course.Code, section, plan: false);
        var planning = view.Show();
        _ = view.RunPlan(SectionVerbs.ReDateClasses(course.Code, section, plan: true));
        return planning;
    }

    // ---- Classes ▸ Roll Over… (#954, the mac's #897 piece B) -------

    /// <summary>
    /// The website rule's answer for this section, the teacher's answer (none
    /// to begin with: the question guesses neither), and one step for each
    /// custom domain (#957); null for every other item.
    /// </summary>
    private RollOverSteps? _rollOver;

    /// <summary>Cloudflare's row of the last step (#723), asked for as the dialog opened; null for every other item, and once the dialog has closed.</summary>
    private RollOverCloudflareRow? _cloudflare;

    /// <summary>The first step as it was drawn, shown again after Back with every choice kept.</summary>
    private Func<UIElement>? _rollOverFirstStep;

    /// <summary>Every window's copy of the course read again, once a rollover may have changed its custom domain.</summary>
    private Action? _afterACustomDomainChanged;

    /// <summary>
    /// Narrator's name for the two answers' group: the mac's
    /// <c>AccessibilityNames.rollOverWebsite</c> (#993's D18), which no
    /// contract carries.
    /// </summary>
    private const string RollOverWebsiteGroupName = "Website";

    /// <summary>What a rollover's call carries, or null while the question is unanswered.</summary>
    private string? RollOverSent() => _rollOver?.WebsiteSent;

    /// <summary>
    /// The section's custom domains as the file holds them now (another window
    /// may have saved it), else as this window last read them.
    /// </summary>
    private static List<RollOverCustomDomain.Question> DomainsNow(Course course, int section)
    {
        try { return RollOverCustomDomain.Questions(section, CourseConfiguration.Load(course.ConfigFilePath)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or Newtonsoft.Json.JsonException)
        {
            // The rollover itself reads the file again, and stops when it cannot.
            return RollOverCustomDomain.Questions(section, course.Configuration);
        }
    }

    /// <summary>
    /// Roll Over…: the class dates on file (and a line when
    /// they have all passed), then the website: the window's own question over
    /// two choices with NOTHING chosen where the section has a website, or one
    /// line saying why there is no question (<c>subjectMenus.rollOverSheet</c>).
    /// Continue stays dimmed until there is an answer to send; then a step for
    /// each custom domain when a new address was chosen (#957), the plan, then
    /// Roll Over. The mac's <c>rollOverChoosing</c>.
    /// </summary>
    public static Task ChooseHowToRollOver(XamlRoot root, SectionVerbs verbs, Course course, int section, Action afterACustomDomainChanged)
    {
        var noun = course.Configuration.ClassNoun;
        var view = new SectionVerbDialog(root, verbs, course, section, Item.RollOverToANewYear,
                                         AssistWording.MenuRollOverTitle(course.Code, section.ToString()));
        view._verbButton = AssistWording.MenuRollOverButton;
        var today = DateOnly.FromDateTime(DateTime.Now);
        view._rollOver = new RollOverSteps(RollOverFromTheMenu.WebsiteFor(verbs.Folder, course, section, today.Year),
                                           DomainsNow(course, section), RollOverFromTheMenu.WordQuestion(course, section, today.Year));
        view._afterACustomDomainChanged = afterACustomDomainChanged;
        view._cloudflare = RollOverCloudflareRow.AskedFor(course);
        var remembered = TimetableMemory.Read(verbs.Folder, course.Code, section, today, recording: false);
        var dates = remembered?.Dates.OrderBy(day => day).ToList() ?? new List<DateOnly>();

        view._planCall = () =>
        {
            string sent = view.RollOverSent()!;
            view._pendingCall = SectionVerbs.RollOver(course.Code, section, sent, plan: false, view._rollOver.DomainsSent(), view._rollOver.WordSent);
            return SectionVerbs.RollOver(course.Code, section, sent, plan: true, view._rollOver.DomainsSent(), view._rollOver.WordSent);
        };
        view._rollOverFirstStep = () => view.RollOverFirstStep(noun, dates, today);
        view.ShowTheRollOverStep();
        return view.Show();
    }

    /// <summary>
    /// The first step: the class dates on file, then the website, with what was
    /// chosen and typed so far. Drawn afresh each time it is shown, since a
    /// deploy meanwhile can change what is asked (#915).
    /// </summary>
    private StackPanel RollOverFirstStep(ClassNoun noun, IReadOnlyList<DateOnly> dates, DateOnly today)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 420, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        if (dates.Count > 0)
        {
            string value = AssistWording.MenuClassDatesValue(RollOverFromTheMenu.DayAsWritten(dates[0]),
                                                             RollOverFromTheMenu.DayAsWritten(dates[^1]));
            panel.Children.Add(LabelledRows([new(RollOverWords.ClassDatesLabel(noun), value)], _ => "sectionVerbRollOverDates"));
            if (RollOverFromTheMenu.DatesAreOld(dates[^1], today))
            {
                var old = Secondary(Words(RollOverWords.DatesAreOld(noun)));
                AutomationProperties.SetAutomationId(old, "sectionVerbRollOverDatesAreOld");
                panel.Children.Add(old);
            }
        }

        var rollOver = _rollOver!;
        var website = rollOver.Website;
        if (website != RollOverFromTheMenu.Website.Asked)
        {
            var line = Secondary(Words(website == RollOverFromTheMenu.Website.NotDeployedYet
                ? AssistWording.MenuRollOverNotDeployedYet : AssistWording.MenuRollOverDeploysToAFolder));
            AutomationProperties.SetAutomationId(line, "sectionVerbRollOverNoQuestion");
            panel.Children.Add(line);
            return panel;
        }

        panel.Children.Add(Words(RollOverWords.WebsiteQuestion(noun)));
        // In the question's own order: a new website, or the same one, the
        // word's box under the choice it belongs to (#915). Two RadioButtons of
        // one group, neither checked to begin with: a RadioButtons control
        // would be the same, and these give each answer its own id.
        var choices = new StackPanel { Spacing = 4 };
        AutomationProperties.SetName(choices, RollOverWebsiteGroupName);
        AutomationProperties.SetAutomationId(choices, "sectionVerbRollOverWebsite");
        var (wordPanel, wordBox) = AddressWordEntry();
        foreach (var (answer, label, under) in new[]
                 {
                     (RollOverFromTheMenu.StartANewWebsite, AssistWording.MenuRollOverNewWebsite, AssistWording.MenuRollOverNewWebsiteLine),
                     (RollOverFromTheMenu.KeepTheSameWebsite, AssistWording.MenuRollOverKeepWebsite, RollOverWords.KeepWebsiteLine(noun)),
                 })
        {
            RadioButton radio = ChoiceWithALine(label, under, "rollOverWebsite");
            AutomationProperties.SetAutomationId(radio, "sectionVerbRollOverWebsite-" + answer);
            radio.IsChecked = rollOver.Answer == answer;
            radio.Checked += (_, _) =>
            {
                rollOver.Answer = answer;
                wordPanel.Visibility = rollOver.AsksForAWord ? Visibility.Visible : Visibility.Collapsed;
                UpdateRollOverButton();
                // Laid out first: a box still collapsed cannot take the cursor.
                if (!rollOver.AsksForAWord) return;
                wordBox.UpdateLayout();
                wordBox.Focus(FocusState.Programmatic);
            };
            choices.Children.Add(radio);
            if (answer == RollOverFromTheMenu.StartANewWebsite) choices.Children.Add(wordPanel);
        }
        panel.Children.Add(choices);
        return panel;
    }

    /// <summary>
    /// Under A new address, when that address would be used twice (#915, the
    /// mac's <c>RollOverAddressWordField</c>): the short word's label, its box,
    /// and the address it makes, or for a word that is used the one mark
    /// (<see cref="RefusedEntry"/>) in the address's place, at once.
    /// </summary>
    private (StackPanel Panel, TextBox Box) AddressWordEntry()
    {
        var rollOver = _rollOver!;
        // As far in as the words of the choice above it.
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(28, 0, 0, 8) };
        panel.Visibility = rollOver.AsksForAWord ? Visibility.Visible : Visibility.Collapsed;
        // A label of its own: a TextBox's header is no wider than its box.
        var label = Words(AssistWording.MenuRollOverWordLabel);
        AutomationProperties.SetAccessibilityView(label, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        panel.Children.Add(label);

        TextBox box = FormBuilders.AddressWordBox(rollOver.Word?.Word ?? "");
        box.Width = 200;
        box.HorizontalAlignment = HorizontalAlignment.Left;
        box.PlaceholderText = AssistWording.MenuRollOverWordExample;
        AutomationProperties.SetName(box, AssistWording.MenuRollOverWordLabel);
        AutomationProperties.SetAutomationId(box, "rollOverAddressWord");
        var wordEntry = new RefusedEntry(box, "rollOverAddressWordUsed");
        panel.Children.Add(wordEntry);

        var address = Secondary(Words(""));
        address.FontSize = 12;
        AutomationProperties.SetAutomationId(address, "rollOverAddress");
        panel.Children.Add(address);

        void ShowWhatItMakes()
        {
            if (rollOver.Word is not { } question) return;
            wordEntry.Show(question.IsUsed ? AssistWording.MenuRollOverWordUsed : null);
            address.Visibility = question.IsUsed ? Visibility.Collapsed : Visibility.Visible;
            if (!question.IsUsed) address.Text = AssistWording.MenuRollOverStudentsWillOpen(question.Address);
        }
        ShowWhatItMakes();
        box.Loaded += (_, _) => { if (rollOver.AsksForAWord) box.Focus(FocusState.Programmatic); };
        box.TextChanged += (_, _) =>
        {
            rollOver.TakeTheWord(box.Text);
            ShowWhatItMakes();
            UpdateRollOverButton();
        };
        return (panel, box);
    }

    /// <summary>
    /// Whether the section was deployed, or its website records changed, under
    /// the dialog, so that its first step must be looked at again (#915).
    /// </summary>
    private bool TheAddressChanged(RollOverSteps rollOver)
    {
        int year = DateTime.Now.Year;
        return rollOver.TheAddressChanged(RollOverFromTheMenu.WebsiteFor(_verbs.Folder, _course, _section, year),
                                          RollOverFromTheMenu.WordQuestion(_course, _section, year));
    }

    /// <summary>
    /// A label beside each value, the labels as wide as the longest: the
    /// first step's dates and the last step's other changes (#957). Narrator
    /// reads a label with its value, once, from the value.
    /// </summary>
    private static Grid LabelledRows(IReadOnlyList<RollOverLastStep.Row> rows, Func<int, string> idOf)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int index = 0; index < rows.Count; index++) AddALabelledRow(grid, rows[index], idOf(index));
        return grid;
    }

    /// <summary>One more row under those <paramref name="grid"/> has; its value, which Narrator reads with the label.</summary>
    private static TextBlock AddALabelledRow(Grid grid, RollOverLastStep.Row row, string id)
    {
        int index = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new TextBlock
        {
            Text = row.Label + ":",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextAlignment = TextAlignment.Right,
        };
        AutomationProperties.SetAccessibilityView(label, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Grid.SetRow(label, index);
        grid.Children.Add(label);
        var value = new TextBlock { Text = row.Value, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(value, $"{row.Label}: {row.Value}");
        AutomationProperties.SetAutomationId(value, id);
        Grid.SetRow(value, index);
        Grid.SetColumn(value, 1);
        grid.Children.Add(value);
        return value;
    }

    /// <summary>A radio button with a grey line under its words; Narrator reads the line after them.</summary>
    private static RadioButton ChoiceWithALine(string label, string under, string group)
    {
        var words = new StackPanel { Spacing = 2 };
        words.Children.Add(Words(label));
        var line = Secondary(Words(under));
        line.FontSize = 12;
        words.Children.Add(line);
        var radio = new RadioButton { Content = words, GroupName = group, IsChecked = false };
        AutomationProperties.SetName(radio, label);
        AutomationProperties.SetHelpText(radio, under);
        return radio;
    }

    /// <summary>The step showing: the dates and the website, or one custom domain, with Back between Continue and Cancel.</summary>
    private void ShowTheRollOverStep()
    {
        if (_rollOver?.QuestionShowing is { } question)
        {
            _dialog.Title = AssistWording.RollOverDomainTitle(question.Domain);
            ShowChoosing(DomainStep(question));
            _dialog.SecondaryButtonText = AssistWording.RollOverDomainBack;
        }
        else
        {
            _dialog.Title = _title;
            ShowChoosing(_rollOverFirstStep!());
        }
        UpdateRollOverButton();
    }

    /// <summary>
    /// What happens to one custom domain (#957, the mac's
    /// <c>RollOverDomainStep</c>): what the domain does, naming only the
    /// service that holds it, then three choices, Remove it chosen. Change it
    /// opens a box with the cursor in it; one that cannot be a domain stays in
    /// it, in the one mark (<see cref="RefusedEntry"/>, #1154), a space at once
    /// and anything else when the box is left. The mark stays until it can be
    /// one, and so long is Continue dimmed.
    /// </summary>
    private StackPanel DomainStep(RollOverCustomDomain.Question asked)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 420, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
        var explanation = Words(AssistWording.RollOverDomainExplanation(asked.Service));
        AutomationProperties.SetAutomationId(explanation, "rollOverDomainExplanation");
        panel.Children.Add(explanation);

        var box = new TextBox { Header = AssistWording.RollOverDomainLabel, Text = asked.Typed, IsSpellCheckEnabled = false };
        AutomationProperties.SetAutomationId(box, "rollOverDomainField");
        var domainEntry = new RefusedEntry(box, "rollOverDomainNotPossible") { Margin = new Thickness(28, 0, 0, 0) };

        var showing = asked;
        void ShowTheBox(bool boxWasLeft)
        {
            bool isChange = showing.Choice == RollOverCustomDomain.Choice.Change;
            domainEntry.Visibility = isChange ? Visibility.Visible : Visibility.Collapsed;
            // Once marked, until it can be a domain.
            bool isMarked = isChange && showing.IsMarked(boxWasLeft || domainEntry.Problem is not null);
            domainEntry.Show(isMarked ? AssistWording.RollOverDomainNotPossible : null);
        }
        void Take(RollOverCustomDomain.Question changed, bool boxWasLeft)
        {
            showing = changed;
            _rollOver!.Take(changed);
            ShowTheBox(boxWasLeft);
            UpdateRollOverButton();
        }

        var choices = new StackPanel { Spacing = 4 };
        AutomationProperties.SetName(choices, AssistWording.RollOverDomainTitle(asked.Domain));
        AutomationProperties.SetAutomationId(choices, "rollOverDomainChoice");
        foreach (var choice in Enum.GetValues<RollOverCustomDomain.Choice>())
        {
            RadioButton radio = ChoiceWithALine(RollOverCustomDomain.TitleOf(choice), asked.LineUnder(choice), "rollOverDomain");
            AutomationProperties.SetAutomationId(radio, "rollOverDomainChoice-" + RollOverCustomDomain.Spelled(choice));
            radio.IsChecked = choice == asked.Choice;
            radio.Checked += (_, _) =>
            {
                // What was typed before is still in the box, and was left.
                Take(showing with { Choice = choice }, boxWasLeft: true);
                // Laid out first: a box still collapsed cannot take the cursor.
                if (choice != RollOverCustomDomain.Choice.Change) return;
                box.UpdateLayout();
                box.Focus(FocusState.Programmatic);
            };
            choices.Children.Add(radio);
        }
        panel.Children.Add(choices);
        panel.Children.Add(domainEntry);

        ShowTheBox(boxWasLeft: true);
        box.Loaded += (_, _) => { if (showing.Choice == RollOverCustomDomain.Choice.Change) box.Focus(FocusState.Programmatic); };
        box.TextChanged += (_, _) => { if (box.Text != showing.Typed) Take(showing with { Typed = box.Text }, boxWasLeft: false); };
        box.LostFocus += (_, _) => Take(showing, boxWasLeft: true);
        return panel;
    }

    /// <summary>
    /// Continue on a rollover's step: the next domain's step while there is
    /// one, else the plan. A domain changed in Course Settings meanwhile shows
    /// its step again, and a deploy that changed what the word is judged
    /// against the first step, with nothing said.
    /// </summary>
    private async Task AdvanceRollOver(RollOverSteps rollOver)
    {
        if (!TheAddressChanged(rollOver) && !rollOver.MustLookAgain(atThePlan: false, DomainsNow(_course, _section)))
        {
            if (rollOver.WebsiteSent is null) return;
            if (!rollOver.AnotherDomainFollows)
            {
                await RunPlan(_planCall!());
                return;
            }
            rollOver.ShowTheNextDomain();
        }
        ShowTheRollOverStep();
    }

    /// <summary>
    /// Back: the step before, every choice kept. From the last step that is
    /// the step last shown, and the plan is let go (#957).
    /// </summary>
    private void BackPressed(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        // Put Everything Back, in the second button's place (#1068).
        if (_stage == Stage.LeftPartWay && _left is { } left) _ = SettleWhatIsLeft(left, finishing: false);
        if (_rollOver is not { } rollOver) return;
        if (_stage == Stage.Plan)
        {
            _pendingCall = null;
            _planRead = null;
        }
        else if (_stage == Stage.Choose) rollOver.GoBack();
        else return;
        ShowTheRollOverStep();
    }

    /// <summary>Continue is live only once the step showing can go on.</summary>
    private void UpdateRollOverButton()
    {
        if (_item != Item.RollOverToANewYear || _stage != Stage.Choose) return;
        DialogButtons.EnablePrimary(_dialog, _rollOver?.GoesOn == true);
    }

    /// <summary>A line in the secondary text colour, as the mac's <c>.foregroundStyle(.secondary)</c>.</summary>
    private static TextBlock Secondary(TextBlock words)
    {
        if (Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var grey) && grey is Brush secondary)
            words.Foreground = secondary;
        return words;
    }

    /// <summary>A sentence and OK, under the item's title — Rebuild Preview's refusal.</summary>
    public static Task ShowAnswer(XamlRoot root, SectionVerbs verbs, Course course, int section, Item item,
                                  string title, string sentence)
    {
        var view = new SectionVerbDialog(root, verbs, course, section, item, title);
        view.ShowResult(sentence);
        return view.Show();
    }

    /// <summary>The section's pages, read in-process; nothing here launches or writes.</summary>
    private static AssistWorkspace Reader(string folder) =>
        new(folder, new ReadsOnly()) { Surface = AssistSurface.Menu };

    private sealed class ReadsOnly : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, System.Threading.CancellationToken cancellation) =>
            Task.FromResult(new LaunchOutcome(false, "Not from the Section menu's list."));
    }

    // ---- The stages ---------------------------------------------------------------

    /// <summary>
    /// Shown, waiting for a dialog that is still closing — the class dates
    /// dialog just before it, say: WinUI's ShowAsync completes as a dialog
    /// BEGINS to close, and a second asked for then is refused. Dropping the
    /// answer to a change the teacher just asked for is the one thing this
    /// must not do (the mac's implementation review, note 4).
    /// </summary>
    private async Task Show()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                await _dialog.ShowAsync();
                return;
            }
            catch (Exception ex)
            {
                if (attempt == 0) App.LogDiagnostic($"The Section menu's dialog waited for another to close: {ex.Message}");
                await Task.Delay(150);
            }
        }
    }

    // Left-aligned: a TextBlock narrower than its panel is otherwise centred,
    // and since #634 the panel is as wide as the window makes the dialog.
    private static TextBlock Words(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };

    private void ShowChoosing(UIElement content)
    {
        _stage = Stage.Choose;
        SetContent(content);
        _dialog.PrimaryButtonText = AssistWording.MenuContinueButton;
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = AssistWording.MenuCancelButton;
        // Live until a caller says otherwise (a pick with nothing ticked greys it).
        DialogButtons.EnablePrimary(_dialog, true);
    }

    /// <summary>The step just shown has the focus on its own button (<see cref="DialogButtons.FocusTheAnswer(ContentDialog)"/>).</summary>
    private void FocusTheAnswer()
    {
        if (!_windowHasGone) DialogButtons.FocusTheAnswer(_dialog);
    }

    private void ShowWorking(string said)
    {
        // Measured BEFORE the buttons go: their row collapses with them.
        double held = HeightToHoldWhileWorking();
        double box = Named(_dialog, "BackgroundElement") is FrameworkElement b ? b.ActualHeight : 0;
        _stage = Stage.Working;
        // At the top of a held host (#655's implementation review): stretched,
        // the ring would centre in the held height while the words sat on top.
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, MinWidth = 420, VerticalAlignment = VerticalAlignment.Top };
        panel.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20 });
        var words = Words(said);
        _workingWords = words;
        AutomationProperties.SetAutomationId(words, "sectionVerbWorking");
        panel.Children.Add(words);
        SetContent(panel);
        _held = held;
        _heldChrome = held > 0 && box > held ? box - held : 0;
        ApplyTheHold();
        _dialog.Title = _title;
        _dialog.PrimaryButtonText = "";
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = "";
        if (LogsTheBox)
        {
            // Laid out now, so Working's box is logged even when the call
            // answers before the next layout pass.
            if (held > 0) App.LogDiagnostic($"Section menu working: held at {_host.MinHeight:0} epx of {held:0} (the stage before, its buttons' row included)");
            _dialog.UpdateLayout();
            LogTheBox();
        }
    }

    /// <summary>
    /// Working keeps the height of the stage before it (#655, the mac's #654):
    /// the dialog changes size ONCE, to the answer, rather than shrinking to a
    /// spinner and growing again. Holding the host's own height is not enough:
    /// Working clears both buttons, ContentDialog's "NoneVisible" state
    /// collapses the button row (<c>CommandSpace</c>), and the dialog would
    /// still shrink by that row — so the row's height is added to the host's,
    /// less what the Help button keeps of it by staying (#886).
    /// The items with a table only, as <see cref="SizeTheHost"/>, Make Room
    /// among them (#1151). 0 is no hold.
    /// </summary>
    private double HeightToHoldWhileWorking()
    {
        if (!IsWide(_item) || _host.ActualHeight <= 0) return 0;
        double commands = 0;
        if (Named(_dialog, "CommandSpace") is FrameworkElement row && row.Visibility == Visibility.Visible)
            commands = Math.Max(0, row.ActualHeight + row.Margin.Top + row.Margin.Bottom - DialogHelp.HeightKept(_dialog));
        return _host.ActualHeight + commands;
    }

    /// <summary>Whether the dialog's box is logged (#655): a --state-dir run, the UI tests', and the items with a table.</summary>
    private bool LogsTheBox => AppDataRoot.IsRedirected && IsWide(_item);

    private void LogTheBox()
    {
        if (!LogsTheBox) return;
        string box = Named(_dialog, "BackgroundElement") is FrameworkElement b ? $"{b.ActualWidth:0}x{b.ActualHeight:0}" : "?";
        App.LogDiagnostic($"Section menu dialog at {_stage}: box {box}, content {_host.ActualWidth:0}x{_host.ActualHeight:0} (held at least {_host.MinHeight:0})");
    }

    /// <summary>Working's hold: the stage before's height (0 for none), and what the box carries outside it.</summary>
    private double _held;
    private double _heldChrome;

    /// <summary>
    /// The hold, never taller than the window leaves room for: the box is the
    /// host plus <see cref="_heldChrome"/>, and ContentDialogMaxHeight is wide
    /// open here, so a hold past the window would clip the box. Clamped, not
    /// dropped, when the window changes size mid-call (the implementation
    /// review): restoring or growing the window gives the height back.
    /// </summary>
    private void ApplyTheHold()
    {
        if (_held <= 0) { _host.MinHeight = 0; return; }
        double room = WindowHeight - _heldChrome;
        _host.MinHeight = Math.Max(0, Math.Min(_held, room));
    }

    private static DependencyObject? Named(DependencyObject root, string name)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var found } && found == name) return child;
            if (Named(child, name) is { } deeper) return deeper;
        }
        return null;
    }

    private void ShowPlan(string card)
    {
        _stage = Stage.Plan;
        var words = Words(card);
        words.IsTextSelectionEnabled = true;
        AutomationProperties.SetAutomationId(words, "sectionVerbPlan");
        SetContent(new ScrollViewer { Content = words, MaxHeight = 420, MinWidth = 420 });
        ShowThePlansButtons();
        FocusTheAnswer();
    }

    /// <summary>The verb's button and Cancel, with Back between them on the last step of Roll Over (#957).</summary>
    private void ShowThePlansButtons()
    {
        _dialog.PrimaryButtonText = _verbButton;
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.SecondaryButtonText = _rollOver is null ? "" : AssistWording.RollOverDomainBack;
        _dialog.CloseButtonText = AssistWording.MenuCancelButton;
    }

    // ---- The re-date table, and the last step of Roll Over (#957, #1118) ----------------

    /// <summary>
    /// Every change, before any is made (the mac's <c>ReDatePlanView</c>): the
    /// sentences about the dates, a row for each page that would move, the
    /// grey sentence about curriculum pages, then for Roll Over a row for each
    /// other change. With no page to move there is no table: the sentence
    /// saying so, then the rows. The table is the page plan's: read only, each
    /// header sorts, Return is the verb's button. Make Room for Classes… is
    /// shown here too (#1151): its table, and under it the line about links.
    /// </summary>
    private void ShowEveryChange(AssistToolAnswer plan)
    {
        _stage = Stage.Plan;
        var panel = new StackPanel { Spacing = 8 };
        var around = new List<FrameworkElement>();   // everything but the table, measured to share the height
        void Add(FrameworkElement part) { panel.Children.Add(part); around.Add(part); }

        IReadOnlyList<string> sentences = plan.ReDateTable?.Sentences ?? [plan.Summary];
        for (int index = 0; index < sentences.Count; index++)
        {
            var sentence = Words(sentences[index]);
            sentence.MaxWidth = double.PositiveInfinity;
            sentence.IsTextSelectionEnabled = true;
            AutomationProperties.SetAutomationId(sentence, index == 0 ? "sectionVerbPlan" : $"sectionVerbPlanSentence{index}");
            Add(sentence);
        }

        ListView? list = null;
        Action sizeTheColumns = () => { };
        if (plan.ReDateTable is { } table)
        {
            (list, var header, sizeTheColumns) = ReDateTableView(table);
            panel.Children.Add(header);
            panel.Children.Add(list);
            if (table.Note.Length > 0)
            {
                var note = Secondary(Words(table.Note));
                note.MaxWidth = double.PositiveInfinity;
                note.IsTextSelectionEnabled = true;
                AutomationProperties.SetAutomationId(note, "sectionVerbPlanNote0");
                Add(note);
            }
        }
        Grid? others = null;
        if (plan.OtherChanges.Count > 0)
        {
            others = LabelledRows(plan.OtherChanges, index => $"sectionVerbPlanChange{index}");
            others.Margin = new Thickness(0, 8, 0, 0);
            Add(others);
        }

        // A window too short for all of it scrolls the step whole: a row out
        // of reach would be a change the teacher never saw.
        var scroller = new ScrollViewer { Content = panel };
        void Fit()
        {
            sizeTheColumns();
            scroller.MaxHeight = PlanTableLayout.MostTall(WindowHeight);
            if (list is null || plan.ReDateTable is not { } shown) return;
            double taken = 0;
            foreach (var part in around)
            {
                part.Measure(new Windows.Foundation.Size(_planWidth - 2 * DialogPadding, double.PositiveInfinity));
                taken += part.DesiredSize.Height + panel.Spacing;
            }
            // Chrome counts one sentence and its spacing already.
            double oneLine = around[0].DesiredSize.Height + panel.Spacing;
            int rows = PlanTableLayout.RowsAmong(WindowHeight, taken - Math.Min(oneLine, 28), shown.Rows.Count);
            list.Height = rows * PlanTableLayout.RowPitch + 2 * PageTableLayout.TableBorder;
        }
        Fit();
        SetContent(scroller, Fit);
        ShowThePlansButtons();
        if (list is null) FocusTheAnswer();   // a table takes the focus itself
        // Under this step's rows at once when the answer is in, else when it comes.
        if (others is not null && _cloudflare is { } cloudflare) _ = ShowCloudflaresRow(cloudflare, others, list, scroller, Fit);
    }

    /// <summary>Cloudflare's row (#723), last of all, if there is one and the step it was asked for still shows.</summary>
    /// <remarks>A row that comes late takes its height from the table, so that the buttons stay under the teacher's pointer.</remarks>
    private async Task ShowCloudflaresRow(RollOverCloudflareRow cloudflare, Grid others, ListView? table, ScrollViewer step, Action fit)
    {
        bool isLate = !cloudflare.HasItsAnswer;
        if (await cloudflare.RowFor(RollOverSent()) is not { } row) return;
        if (_cloudflare is null || _windowHasGone || !_host.Children.Contains(step)) return;
        double before = others.DesiredSize.Height;
        TextBlock value = AddALabelledRow(others, row, "sectionVerbPlanCloudflare");
        if (isLate && table is not null)
        {
            others.Measure(new Windows.Foundation.Size(_planWidth - 2 * DialogPadding, double.PositiveInfinity));
            table.Height = PlanTableLayout.HeightOverALateRow(table.Height, others.DesiredSize.Height - before);
        }
        else fit();
        // Not there when the step was read out: Narrator is told, in the row's own words.
        if (isLate)
            FrameworkElementAutomationPeer.CreatePeerForElement(value)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.All, AutomationProperties.GetName(value), "sectionVerbPlanCloudflare");
    }

    /// <summary>The re-date table's list, its header and what sizes its columns to the dialog.</summary>
    private (ListView List, Grid Header, Action SizeTheColumns) ReDateTableView(ReDateTable table)
    {
        var grids = new List<Grid>();
        Grid Columns()
        {
            var grid = new Grid { ColumnSpacing = PageTableLayout.ColumnSpacing };
            for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            grids.Add(grid);
            return grid;
        }
        void SizeTheColumns()
        {
            var (page, date, why) = PageTableLayout.ReDateColumns(_planWidth, table.SaysWhatChanges);
            foreach (var grid in grids)
            {
                grid.ColumnDefinitions[0].Width = new GridLength(page);
                grid.ColumnDefinitions[1].Width = new GridLength(date);
                grid.ColumnDefinitions[2].Width = new GridLength(date);
                grid.ColumnDefinitions[3].Width = new GridLength(why);
            }
        }

        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
            TabIndex = 1,
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            list.BorderBrush = brush;
        AutomationProperties.SetAutomationId(list, "sectionVerbReDateTable");
        AutomationProperties.SetName(list, table.SaysWhatChanges ? table.Sentences[0] : table.Sentences[^1]);

        var rowItems = new Dictionary<int, ListViewItem>();
        foreach (var row in table.Rows)
        {
            var grid = Columns();
            string[] cells = { row.Title, row.DateNow, row.NewDate, row.Why };
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock
                {
                    Text = cells[i],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                if (cells[i].Length > 0) ToolTipService.SetToolTip(cell, cells[i]);
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            var item = new ListViewItem
            {
                Content = grid,
                MinHeight = PlanTableLayout.RowPitch,
                Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
            };
            AutomationProperties.SetAutomationId(item, $"sectionVerbReDateRow{row.Position}");
            AutomationProperties.SetName(item, string.Join(", ", cells.Where(cell => cell.Length > 0)));
            rowItems[row.Position] = item;
        }

        var order = ReDateTableOrder.Opening;
        var sortButtons = new List<(Button Button, string Title, ReDateTableOrder.Column Column)>();
        void Fill()
        {
            list.Items.Clear();
            foreach (var row in ReDateTableOrder.Sorted(table.Rows, order.Column, order.Ascending)) list.Items.Add(rowItems[row.Position]);
            TickTable.Band(list);
            foreach (var (button, title, column) in sortButtons)
            {
                button.Content = ReDateTableOrder.Header(title, column, order);
                // The arrow is drawn, so Narrator is TOLD it too.
                AutomationProperties.SetName(button, column != order.Column ? $"Sort by {title}"
                    : $"Sort by {title}, sorted {(order.Ascending ? "ascending" : "descending")}");
            }
        }
        var header = Columns();
        header.Margin = new Thickness(PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0,
                                      PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0);
        foreach (var (title, column) in new[]
                 {
                     (AssistWording.MenuPlanPageColumn, ReDateTableOrder.Column.Page),
                     (AssistWording.MenuDateNowColumn, ReDateTableOrder.Column.DateNow),
                     (AssistWording.MenuNewDateColumn, ReDateTableOrder.Column.NewDate),
                     (table.LastHeading, ReDateTableOrder.Column.Why),
                 })
        {
            var button = new Button
            {
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left,
                TabIndex = 2,
            };
            AutomationProperties.SetAutomationId(button, "sectionVerbReDateSort" + column);
            button.Click += (_, _) =>
            {
                order = ReDateTableOrder.AfterPressing(column, order);
                Fill();
            };
            Grid.SetColumn(button, (int)column);
            header.Children.Add(button);
            sortButtons.Add((button, title, column));
        }
        Fill();

        // Return is the verb's button, and the focus is the table's, as in ShowPlanTable.
        list.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter || _stage != Stage.Plan) return;
            args.Handled = true;
            _ = Advance();
        };
        list.Loaded += (_, _) => DialogButtons.FocusTheTable(_dialog, list);
        return (list, header, SizeTheColumns);
    }

    // ---- The plan as a table (#548, the mac's #524) -----------------------------------

    /// <summary>The three items whose plan is a page plan, shown as a table.</summary>
    private static bool ShowsAPlanTable(Item item) =>
        item is Item.PublishPages or Item.HidePages or Item.PublishClassForADate;

    /// <summary>The items with a table at the plan, the re-dating's two (#957) and Make Room (#1151) included: one width at every stage.</summary>
    private static bool IsWide(Item item) =>
        ShowsAPlanTable(item) || item is Item.ReDateClasses or Item.RollOverToANewYear or Item.MakeRoomForClasses;

    /// <summary>The ContentDialog's own padding at each side of its content.</summary>
    private const double DialogPadding = PageTableLayout.DialogPadding;

    /// <summary>
    /// What every stage is drawn in (#634): for the items with a table it
    /// carries the dialog's width, so the dialog is one width at every stage
    /// and follows the window.
    /// </summary>
    private readonly Grid _host = new();

    /// <summary>The dialog's width (the items with a table): <see cref="PageTableLayout.DialogWidth"/> at the window's width.</summary>
    private double _planWidth = PageTableLayout.PageSheetWidth;

    /// <summary>What the stage showing does when the window changes size: the table's rows, the plan's notes and columns.</summary>
    private Action? _relayout;

    /// <summary>The handler on the window's <c>XamlRoot.Changed</c>, while the dialog is up.</summary>
    private Windows.Foundation.TypedEventHandler<XamlRoot, XamlRootChangedEventArgs>? _refit;
    private XamlRoot? _refitRoot;

    private void SizeTheHost(XamlRoot? root)
    {
        if (!IsWide(_item)) return;
        if (root is { Size.Width: > 0 })
            _planWidth = PageTableLayout.DialogWidth(PageTableLayout.PageSheetWidth, root.Size.Width);
        _host.Width = _planWidth - 2 * DialogPadding;
    }

    private void StartFollowingTheWindow()
    {
        StopRefitting();
        if (_dialog.XamlRoot is not { } root) return;
        _refit = (_, _) =>
        {
            // A window changed size mid-call re-clamps Working's hold (#655).
            if (_stage == Stage.Working) ApplyTheHold();
            SizeTheHost(root);
            _relayout?.Invoke();
        };
        _refitRoot = root;
        root.Changed += _refit;
        // The size the window had when the dialog opened.
        SizeTheHost(root);
        _relayout?.Invoke();
    }

    private void StopRefitting()
    {
        if (_refit is not null && _refitRoot is not null) _refitRoot.Changed -= _refit;
        _refit = null;
        _refitRoot = null;
    }

    /// <summary>
    /// A stage's content, in the host; the last stage's relayout is dropped
    /// with it, and so is Working's hold — the answer is fitted to its
    /// sentence (#655), keeping the width.
    /// </summary>
    private void SetContent(UIElement content, Action? relayout = null)
    {
        _held = 0;
        _host.MinHeight = 0;
        _host.Children.Clear();
        _host.Children.Add(content);
        _relayout = relayout;
    }

    /// <summary>The window's height, or ContentDialog's old maximum before it is known.</summary>
    private double WindowHeight => _dialog.XamlRoot is { Size.Height: > 0 } root ? root.Size.Height : PlanTableLayout.DialogMaxHeight;

    /// <summary>
    /// The plan stage of the three page items: the summary, a read-only table
    /// of the pages a teacher reads before Go (sortable by its headers), the
    /// pages already right left out of it until the checkbox under it is ticked
    /// (#634, the mac's #622; a checkbox since #655), and the
    /// card's other sentences under that. Built from the rows the menu's
    /// server sent, never by parsing the card. Return still presses the verb's
    /// button and Escape Cancel while the table has focus (measured, doc 12).
    /// </summary>
    private void ShowPlanTable(PlanTable table)
    {
        _stage = Stage.Plan;
        var panel = new StackPanel { Spacing = 8 };

        var summary = Words(table.Summary);
        summary.MaxWidth = double.PositiveInfinity;
        summary.IsTextSelectionEnabled = true;
        AutomationProperties.SetAutomationId(summary, "sectionVerbPlan");
        panel.Children.Add(summary);

        // The columns' widths follow the dialog's (#634): at 680 exactly #548's
        // 170 / 150 / the rest; wider, Page takes what What changes (capped at
        // 320, the mac's) does not.
        var grids = new List<Grid>();
        Grid Columns()
        {
            var grid = new Grid { ColumnSpacing = PageTableLayout.ColumnSpacing };
            for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            grids.Add(grid);
            return grid;
        }
        void SizeTheColumns()
        {
            var (page, folder, change) = PageTableLayout.PlanColumns(_planWidth);
            foreach (var grid in grids)
            {
                grid.ColumnDefinitions[0].Width = new GridLength(page);
                grid.ColumnDefinitions[1].Width = new GridLength(folder);
                grid.ColumnDefinitions[2].Width = new GridLength(change);
            }
        }

        StackPanel? notes = null;
        if (table.Notes.Count > 0)
        {
            notes = new StackPanel { Spacing = 6 };
            for (int i = 0; i < table.Notes.Count; i++)
            {
                var note = Words(table.Notes[i]);
                note.MaxWidth = double.PositiveInfinity;
                note.IsTextSelectionEnabled = true;
                AutomationProperties.SetAutomationId(note, $"sectionVerbPlanNote{i}");
                notes.Children.Add(note);
            }
        }

        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
            TabIndex = 1,
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            list.BorderBrush = brush;
        AutomationProperties.SetAutomationId(list, "sectionVerbPlanTable");
        AutomationProperties.SetName(list, table.Summary);

        var rowItems = new Dictionary<int, ListViewItem>();
        foreach (var row in table.Rows)
        {
            var grid = Columns();
            string[] cells = { row.Title, row.Folder, row.WhatChanges };
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock
                {
                    Text = cells[i],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                // A cell's tooltip carries its whole text, as on the mac.
                ToolTipService.SetToolTip(cell, cells[i]);
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            var item = new ListViewItem
            {
                Content = grid,
                MinHeight = PlanTableLayout.RowPitch,
                Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
            };
            AutomationProperties.SetAutomationId(item, $"sectionVerbPlanRow{row.Position}");
            AutomationProperties.SetName(item, $"{row.Title}, {row.Folder}, {row.WhatChanges}");
            rowItems[row.Position] = item;
        }

        // The pages already right are left out, unticked for every new plan
        // (#622, a checkbox since #655); ticking adds them to the SAME table,
        // through the one sort, and a second click takes them out.
        bool open = false;
        var order = PlanTableOrder.Opening;
        void Fill()
        {
            list.Items.Clear();
            foreach (var row in PlanTableOrder.Sorted(table.DrawnRows(open), order.Column, order.Ascending))
                list.Items.Add(rowItems[row.Position]);
            TickTable.Band(list);
        }

        // The headers sort. They stay in the Tab order, AFTER the table
        // (TabIndex 2), so Tab reaches the table first; Return on a focused
        // header sorts, as a button does (doc 12).
        var header = Columns();
        header.Margin = new Thickness(PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0,
                                      PageTableLayout.TableBorder + PageTableLayout.RowPadding, 0);
        var sortButtons = new List<(Button Button, string Title, PlanTableOrder.Column Column)>();
        void TitleTheHeaders()
        {
            foreach (var (button, title, column) in sortButtons)
            {
                button.Content = PlanTableOrder.Header(title, column, order);
                // The arrow is drawn, so Narrator is TOLD it too.
                AutomationProperties.SetName(button, column != order.Column ? $"Sort by {title}"
                    : $"Sort by {title}, sorted {(order.Ascending ? "ascending" : "descending")}");
            }
        }
        foreach (var (title, column, slot, id) in new[]
                 {
                     (AssistWording.MenuPlanPageColumn, PlanTableOrder.Column.Page, 0, "sectionVerbPlanSortPage"),
                     (AssistWording.MenuPlanFolderColumn, PlanTableOrder.Column.Folder, 1, "sectionVerbPlanSortFolder"),
                     (AssistWording.MenuPlanChangeColumn, PlanTableOrder.Column.Change, 2, "sectionVerbPlanSortChange"),
                 })
        {
            var button = new Button
            {
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left,
                TabIndex = 2,
            };
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) =>
            {
                order = PlanTableOrder.AfterPressing(column, order);
                TitleTheHeaders();
                Fill();
            };
            Grid.SetColumn(button, slot);
            header.Children.Add(button);
            sortButtons.Add((button, title, column));
        }
        TitleTheHeaders();
        Fill();
        SizeTheColumns();
        panel.Children.Add(header);

        // The table and its checkbox as one part, 4 epx apart: the checkbox
        // reads as the table's (the mac's 6-pt reason).
        var tablePart = new StackPanel { Spacing = 4 };
        tablePart.Children.Add(list);
        if (table.FoldLabel is { } label)
            tablePart.Children.Add(AlreadyRightBox(label, isOpen =>
            {
                open = isOpen;
                Fill();
            }));
        panel.Children.Add(tablePart);

        ScrollViewer? scroller = null;
        if (notes is not null)
        {
            scroller = new ScrollViewer { Content = notes };
            AutomationProperties.SetAutomationId(scroller, "sectionVerbPlanNotes");
            panel.Children.Add(scroller);
        }

        // Rows and the notes' cap from the window's height (PlanTableLayout),
        // and again whenever the window changes size while the plan shows —
        // counted once, a window made shorter would clip what was counted. The
        // notes are measured at the dialog's LIVE width, which follows the window.
        // The table's height is FIXED — counted with the checkbox unticked —
        // so ticking it never grows the dialog (Russell's ruling on the mac):
        // a MaxHeight would let a short table shrink to its rows and grow when
        // the folded rows arrive, the mac's measured 316 → 484.
        PlanTableLayout.Fit? fitted = null;
        double fittedWidth = 0;
        void Fit()
        {
            SizeTheColumns();
            double notesNatural = 0;
            if (notes is not null)
            {
                notes.Measure(new Windows.Foundation.Size(_planWidth - 2 * DialogPadding, double.PositiveInfinity));
                notesNatural = notes.DesiredSize.Height;
            }
            double windowHeight = WindowHeight;
            var fit = PlanTableLayout.For(windowHeight, notesNatural, table.FoldsAlreadyRight);
            if (fit == fitted && fittedWidth == _planWidth) return;
            fitted = fit;
            fittedWidth = _planWidth;
            int rows = Math.Min(table.RowsWhenClosed, fit.Rows);
            list.Height = rows * PlanTableLayout.RowPitch + 2 * PageTableLayout.TableBorder;
            if (scroller is not null) scroller.MaxHeight = fit.NotesCap;
            App.LogDiagnostic($"Plan table: window {windowHeight:0} epx tall, dialog {_planWidth:0} wide, notes {notesNatural:0} epx " +
                              $"(shown at most {fit.NotesCap:0}), {rows} rows tall of {table.Rows.Count} " +
                              $"({table.RowsToRead.Count} to read{(table.FoldsAlreadyRight ? $", {table.RowsAlreadyRight.Count} folded" : "")})");
        }
        Fit();

        // Return is the verb's button while the table has focus, as it is
        // everywhere else in the dialog. MEASURED (doc 12): with the focus on
        // a row, the ListView took Return for itself and nothing happened, so
        // Return is caught on its way down, before the list sees it — as
        // CopyAPageDialog does for the AutoSuggestBox and Escape. Escape needed
        // nothing: it reached the dialog and cancelled. Handled here, the key
        // never reaches the dialog too, so the change cannot run twice.
        list.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter || _stage != Stage.Plan) return;
            args.Handled = true;
            _ = Advance();
        };

        // The table takes the focus when it appears. Measured (doc 12): the
        // focus was on the stage just replaced, and with it gone Tab went to
        // the main window BEHIND the dialog, not into the table. Programmatic,
        // not Keyboard: Keyboard drew the focus ring on the first row however
        // Continue was pressed (measured, a picture each way); Programmatic
        // follows the last input, so a mouse user is not shown a ring.
        list.Loaded += (_, _) => DialogButtons.FocusTheTable(_dialog, list);

        SetContent(panel, Fit);
        ShowThePlansButtons();
    }

    /// <summary>
    /// The checkbox under the plan's table (#655, the mac's #654): ticked, the
    /// pages already right are rows of the table ABOVE it. Unticked for every
    /// new plan. It was a chevron <c>ToggleButton</c> (#634) — a disclosure
    /// promises a fold BELOW it, and none ever appeared there (Russell, from
    /// the mac's ICS3U sheet). REJECTED before that: <c>Expander</c>, whose
    /// header is 48 epx on a card background with an animation. The platform's
    /// 32-epx height is kept (the hit target); <see cref="PlanTableLayout.FoldHeight"/>
    /// reserves it.
    /// </summary>
    private static CheckBox AlreadyRightBox(string label, Action<bool> toggled)
    {
        var box = new CheckBox { Content = label, IsChecked = false, TabIndex = 3 };
        AutomationProperties.SetAutomationId(box, "sectionVerbPlanAlreadyRight");
        AutomationProperties.SetName(box, label);
        box.Checked += (_, _) => toggled(true);
        box.Unchecked += (_, _) => toggled(false);
        return box;
    }

    /// <summary>
    /// A rollover that could not finish, with nothing changed (#958, the
    /// mac's <c>rollOverStopped</c>): that as the dialog's own title, with no
    /// icon (ruling 219.4); what could not be updated and the likely cause;
    /// what to do. A read-only page says how to put it right instead (ruling 216).
    /// Try Again is the default button, and Done closes.
    /// </summary>
    private void ShowThatItStopped(RollOverLastStep.Stop stop)
    {
        _stage = Stage.Stopped;
        _changeThatStopped = null;
        var panel = new StackPanel { Spacing = 12, MinWidth = 420 };
        IReadOnlyList<string> paragraphs = RollOverLastStep.Paragraphs(stop, _course.Configuration.ClassNoun);
        for (int index = 0; index < paragraphs.Count; index++)
        {
            var paragraph = Words(paragraphs[index]);
            AutomationProperties.SetAutomationId(paragraph, index == 0 ? "sectionVerbStoppedWhy" : "sectionVerbStoppedNext");
            panel.Children.Add(paragraph);
        }
        SetContent(panel);
        _dialog.Title = AssistWording.RollOverStoppedTitle(_course.Code, _section.ToString());   // Working puts the item's own back
        _dialog.PrimaryButtonText = AssistWording.RollOverTryAgainButton;
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = AssistWording.RollOverDoneButton;
        _dialog.DefaultButton = ContentDialogButton.Primary;
        FocusTheAnswer();
    }

    /// <summary>
    /// The course could not be backed up first, so nothing was changed (#1043,
    /// ruling 154): the standard sheet, with the file and the program holding
    /// it as its row. Try Again is the default button, and Cancel closes.
    /// </summary>
    private void ShowThatTheBackupStopped(BackupStopped stopped, JsonObject change)
    {
        _stage = Stage.Stopped;
        _changeThatStopped = change;
        var body = FactsQuestionDialog.Body(stopped.AsQuestion, "sectionVerbBackupStopped", reportsAProblem: true);
        body.MinWidth = 420;
        SetContent(body);
        _dialog.Title = stopped.Title;   // Working puts the item's own back
        _dialog.PrimaryButtonText = BackupStopped.TryAgainButton;
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = BackupStopped.CancelButton;
        _dialog.DefaultButton = ContentDialogButton.Primary;
        FocusTheAnswer();
    }

    /// <summary>
    /// The working folder went while this dialog was open (#1068, ruling
    /// 225.5), so nothing the call found is said of the course. Try Again goes
    /// on with what was chosen here; Cancel, or OK for a folder that was moved,
    /// closes, because the File menu cannot be used under a dialog.
    /// </summary>
    private void ShowThatTheFolderIsAway(FolderThatIsAway away, Func<Task> again)
    {
        away.NoteThatItWasSaid();
        _stage = Stage.Stopped;
        _waitsForTheFolder = again;
        SetContent(FolderAwayDialog.Body(away));
        FolderAwayDialog.SetTheButtons(_dialog, away);   // Working puts the item's own title back
        FocusTheAnswer();
    }

    /// <summary>Try Again: the folder asked for again, then the same call, or the message by what is true now.</summary>
    private async Task TryTheFolderAgain(Func<Task> again)
    {
        _waitsForTheFolder = null;
        ShowWorking(AssistWording.MenuWorking);
        if (await FolderThatIsAway.LookAsync(_verbs.Folder) is { } away) ShowThatTheFolderIsAway(away, again);
        else await again();
    }

    /// <summary>
    /// A change of several pages could not be saved and every page was put
    /// back (#1068; page four, drawing 25): what was not done, that nothing
    /// was changed, and the page in the way; or that another change is still
    /// being made (rulings 220.2 and 223.10). Try Again is the default button,
    /// and Cancel closes.
    /// </summary>
    /// <param name="change">The change that stopped; null when it was its plan, which Try Again then makes again.</param>
    private void ShowThatTheSaveStopped(SaveThatStopped stopped, JsonObject? change)
    {
        _stage = Stage.Stopped;
        _changeThatStopped = change;
        _stoppedForAnotherChange = stopped.IsForAnotherChange;
        var body = FactsQuestionDialog.Body(stopped.AsQuestion, "sectionVerbSaveStopped", reportsAProblem: true);
        body.MinWidth = 420;
        SetContent(body);
        _dialog.Title = stopped.Title;   // Working puts the item's own back
        _dialog.PrimaryButtonText = SaveThatStopped.TryAgainButton;
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = SaveThatStopped.CancelButton;
        _dialog.DefaultButton = ContentDialogButton.Primary;
        FocusTheAnswer();
    }

    /// <summary>
    /// The change was made, and the front page could not follow
    /// (#1175, rulings 222.3 and 223.4): which class it still shows, why, and how to put
    /// it right. Try Again is the default button and changes the front page
    /// alone; Done goes on to the change's own answer.
    /// </summary>
    private void ShowThatTheFrontPageIsBehind(FrontPageStillShows behind, string answer)
    {
        _stage = Stage.Stopped;
        _changeThatStopped = null;
        _frontPage = (behind, answer);
        // The window closed while the change, or Try Again, was at work: nobody is here to press Done.
        if (_windowHasGone)
        {
            LeaveTheFrontPage();
            return;
        }
        behind.NoteThatItIsSaid();
        var body = FactsQuestionDialog.Body(behind.AsQuestion, "sectionVerbFrontPage", reportsAProblem: true);
        body.MinWidth = 420;
        SetContent(body);
        _dialog.Title = behind.Title;   // Working puts the item's own back
        _dialog.PrimaryButtonText = FrontPageStillShows.TryAgainButton;
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.SecondaryButtonText = "";
        _dialog.CloseButtonText = FrontPageStillShows.DoneButton;
        _dialog.DefaultButton = ContentDialogButton.Primary;
        FocusTheAnswer();
    }

    /// <summary>
    /// Done, Escape, or the window went, with the front page still refused:
    /// remembered in the course, so the section's next preview or deploy
    /// changes it (ruling 227.5). Nothing when no such message is up.
    /// </summary>
    private void LeaveTheFrontPage()
    {
        if (_frontPage is not { } left) return;
        _frontPage = null;
        if (FrontPageLeftBehind.Remember(_course.DirectoryPath, _section, left.Behind.StillShows))
            _verbs.TheFrontPageWasLeftAtDone(left.Behind);
    }

    /// <summary>Try Again on the front page alone (#1175): the change's own answer once it is right, or the class shown now where the front page was all there was to change (ruling 227.3), else the same message again.</summary>
    private async Task TryTheFrontPageAgain(FrontPageStillShows behind, string answer)
    {
        _frontPage = null;
        ShowWorking(AssistWording.MenuWorking);
        var tried = new FrontPageTry(behind, null, Written: false);
        try { tried = await _verbs.TryTheFrontPageAgain(behind, MenuPath(_item, _course.Configuration.ClassNoun)); }
        finally
        {
            if (tried.StillBehind is { } stillBehind) ShowThatTheFrontPageIsBehind(stillBehind, answer);
            else ShowWhatFollowsTheFrontPage(behind.AnswerAfter(tried, answer));
        }
    }

    /// <summary>
    /// The front page's message is over, by Done or because Try Again worked:
    /// what another program did to the page in the same change, when it did,
    /// and its OK then shows the change's own answer; otherwise that answer.
    /// </summary>
    private void ShowWhatFollowsTheFrontPage(string answer)
    {
        if (_toldNext is { } raced)
        {
            _toldNext = null;
            ShowWhatAnotherProgramChanged(raced, answer);
        }
        else ShowResult(answer);
    }

    /// <summary>
    /// Only some of the change was made, and Plantoir could not put it back
    /// (#1068; page four, drawing 25b): Finish, Put Everything Back, Not Now.
    /// The pages of a publish or a hide are a table, a row for each (ruling 224.1).
    /// </summary>
    private void ShowThatItIsLeftPartWay(ChangeLeftPartWay left, JsonObject change)
    {
        // The window closed while the change, or a button, was at work: nobody is here to answer.
        if (_windowHasGone)
        {
            _left = null;
            ChangesLeftPartWay.Current.NotNow(left);
            return;
        }
        _stage = Stage.LeftPartWay;
        _left = left;
        _changeThatStopped = change;
        var body = ChangeLeftPartWayDialog.Body(left, "sectionVerbLeftPartWay");
        body.MinWidth = 420;
        if (ChangeLeftPartWayDialog.PutTheTableIn(body, left, "sectionVerbLeftPartWay") is { } table) KeepTheButtonsInView(body, table);
        SetContent(body);
        ChangeLeftPartWayDialog.SetTheButtons(_dialog, left);
        if (!left.IsSaidInATable) FocusTheAnswer();   // a table takes the focus itself
        _leftIsFollowed?.Dispose();
        _leftIsFollowed = ChangeLeftPartWayDialog.Follow(_dialog, left);
    }

    /// <summary>The table's keys and its height (<see cref="ChangeLeftPartWayDialog.KeepTheButtonsInView"/>).</summary>
    private void KeepTheButtonsInView(StackPanel body, PageListTable table) =>
        ChangeLeftPartWayDialog.KeepTheButtonsInView(_dialog, body, table, () => WindowHeight, () =>
        {
            if (_stage == Stage.LeftPartWay) _ = Advance();
            // Its default is OK, which closes.
            else if (_stage == Stage.Told) _dialog.Hide();
            else return false;
            return true;
        });

    /// <summary>
    /// The classes unticked at Deploy, whose hide was left part way (ruling
    /// 224.1): the same table and buttons. The question's own dialog has
    /// closed, so this one takes its turn for the window's place. Not shown at
    /// all is Not Now. The deploy waits for it (ruling 228.2).
    /// </summary>
    /// <param name="title">The question's, while a button is at work.</param>
    /// <returns>Whether Finish worked, or found every page put back by another window; as it is by default, nothing is deployed.</returns>
    internal static async Task<TheRestAtDeploy> ShowTheHideLeftPartWay(MainWindow window, SectionVerbs verbs, Course course, int section,
                                                      string title, IReadOnlyList<string> places, ChangeLeftPartWay left)
    {
        if (window.IsClosed || window.Content?.XamlRoot is not { } root)
        {
            ChangesLeftPartWay.Current.NotNow(left);
            return default;
        }
        var view = new SectionVerbDialog(root, verbs, course, section, Item.HidePages, title) { _isAtDeploy = true };
        view.ShowThatItIsLeftPartWay(left, SectionVerbs.HidePages(course.Code, section, places, plan: false));
        ContentDialog AtItsTurn()
        {
            window.ShowTheSection(left.Folder, left.CourseCode, left.Section);
            return view._dialog;
        }
        await window.UnlessItCloses(
            Plantoir.Services.DialogGate.ShowInTurnAsync(AtItsTurn, () => window.IsClosed ? null : window.Content?.XamlRoot, () => !window.IsClosed), null);
        // A button still at work as the window closed decides itself, in SettleWhatIsLeft.
        if (view._stage != Stage.Working) view.LeaveItForNow();
        return window.IsClosed ? default : view._restAtDeploy;
    }

    /// <summary>
    /// The window closed with the dialog up: Not Now (<c>buttons.notNow</c>).
    /// While a change or a button is at work, what it ends with decides.
    /// </summary>
    private void TheWindowWent(object sender, WindowEventArgs args)
    {
        _windowHasGone = true;
        if (_stage != Stage.Working) LeaveItForNow();
    }

    /// <summary>
    /// Finish or Put Everything Back: "Working…" while it works, then the
    /// dialog closes, or says what is still so. Finish on a change another
    /// window put back meanwhile is the ordinary stop, with its Try Again.
    /// </summary>
    private async Task SettleWhatIsLeft(ChangeLeftPartWay left, bool finishing)
    {
        if (!ChangesLeftPartWay.Current.CanBeSettledNow(left)) return;
        JsonObject? change = _changeThatStopped;
        _leftIsFollowed?.Dispose();
        ShowWorking(AssistWording.MenuWorking);
        ChangeLeftPartWay? now = left;
        try
        {
            now = finishing ? await ChangesLeftPartWay.Current.Finish(left, previewFollows: !_isAtDeploy) : await ChangesLeftPartWay.Current.PutEverythingBack(left);
        }
        finally
        {
            // Null and a version kept both say that it worked: never the table again.
            if (now is { WasPutBackElsewhere: false, AnotherProgramsVersion: null }) ShowThatItIsLeftPartWay(now, change!);
        }
        if (_windowHasGone)
        {
            _left = null;   // nothing more to say it in; what is still left was handed to the banner above
            return;
        }
        // Null and a version kept both say that it worked, and at Deploy a Finish that worked goes on.
        if (_isAtDeploy && finishing && now is null or { AnotherProgramsVersion: not null }) _restAtDeploy = new(IsFinished: true);
        // First: it worked, and this is what is said of it (ruling 223.9).
        if (now is { AnotherProgramsVersion: { } kept })
        {
            _left = null;
            ShowWhatAnotherProgramChanged(kept, answer: null);
        }
        else if (now is { WasPutBackElsewhere: true })
        {
            _left = null;
            if (!_isAtDeploy)
            {
                ShowThatTheSaveStopped(now.NotMade, change!);
                return;
            }
            // The deploy says it, and its Try Again hides the same classes again and goes on.
            _restAtDeploy = new(IsFinished: false, PutBackElsewhere: now.NotMade);
            _stage = Stage.Result;   // Working holds the dialog open
            _dialog.Hide();
        }
        else if (now is null)
        {
            _left = null;
            _stage = Stage.Result;   // Working holds the dialog open
            _dialog.Hide();
        }
    }

    /// <summary>
    /// Another program saved a page at the moment Plantoir did (#1068): a step
    /// of this same dialog, with Show in File Explorer and OK.
    /// </summary>
    /// <param name="answer">The act's own answer, shown next (ruling 223.7); null when the dialog closes with this (223.9).</param>
    private void ShowWhatAnotherProgramChanged(AnotherProgramChangedAPage told, string? answer)
    {
        _stage = Stage.Told;
        _told = told;
        _answerOwed = answer;
        StackPanel body = AnotherProgramChangedAPageDialog.Body(told, "sectionVerbAnotherProgram", out PageListTable? table);
        if (table is not null) KeepTheButtonsInView(body, table);
        SetContent(body);
        AnotherProgramChangedAPageDialog.SetTheButtons(_dialog, told);
        // Return is OK, as in Get Ready's dialog; a table has the focus itself.
        if (table is null) FocusTheAnswer();
    }

    /// <summary>Not Now, Escape, or the window went: the section's banner says it, and Plantoir keeps trying (drawing 25c).</summary>
    private void LeaveItForNow()
    {
        LeaveTheFrontPage();
        _leftIsFollowed?.Dispose();
        if (_left is not { } left) return;
        _left = null;
        ChangesLeftPartWay.Current.NotNow(left);
    }

    private void ShowResult(string said)
    {
        _stage = Stage.Result;
        var words = Words(said);
        words.IsTextSelectionEnabled = true;
        AutomationProperties.SetAutomationId(words, "sectionVerbResult");
        SetContent(new ScrollViewer { Content = words, MaxHeight = 420, MinWidth = 420 });
        _dialog.PrimaryButtonText = "";
        _dialog.CloseButtonText = AssistWording.MenuDoneButton;
        _dialog.DefaultButton = ContentDialogButton.Close;
        FocusTheAnswer();
    }

    private async void PrimaryPressed(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;   // the press never closes the dialog, and holds no deferral across the work (#1064)
        await Advance();
    }

    /// <summary>
    /// What the verb's button does at the stage showing: the plan after the
    /// choice, the change after the plan. Also reached by Return on the plan
    /// table, which keeps that key for itself (<see cref="ShowPlanTable"/>).
    /// </summary>
    private async Task Advance()
    {
        // Publish Pages… asks nothing about classes dated after the next class
        // (#726, the mac's #694; classesDatedLater.neverAskedFrom): publishing
        // changes only the preview, and the question is put at Deploy.
        if (_stage == Stage.Choose && _item == Item.AddClass) await AdvanceAddClass();
        else if (_stage == Stage.Choose && _rollOver is { } choosing) await AdvanceRollOver(choosing);
        // An answer is about one domain, or one address, and there is another now.
        else if (_stage == Stage.Plan && _rollOver is { } planned
                 && (TheAddressChanged(planned) || planned.MustLookAgain(atThePlan: true, DomainsNow(_course, _section)))) ShowTheRollOverStep();
        else if (_stage == Stage.Choose && _planCall is not null) await RunPlan(_planCall());
        else if (_stage == Stage.Plan && _pendingCall is not null) await RunChange(_pendingCall);
        else if (_stage == Stage.LeftPartWay && _left is { } left) await SettleWhatIsLeft(left, finishing: true);
        else if (_stage == Stage.Stopped && _frontPage is { } frontPage) await TryTheFrontPageAgain(frontPage.Behind, frontPage.Answer);
        else if (_stage == Stage.Told && _told is { } told)
        {
            if (await AnotherProgramChangedAPageDialog.ShowTheFiles(_dialog, told, "sectionVerbAnotherProgram", words => SetContent(words)) && _stage == Stage.Told) _dialog.Hide();
        }
        else if (_stage == Stage.Stopped && _waitsForTheFolder is { } again) await TryTheFolderAgain(again);
        else if (_stage == Stage.Stopped && _changeThatStopped is { } change) await TryTheChangeAgain(change);
        else if (_stage == Stage.Stopped && _planCall is not null) await TryAgain(_planCall);
        // A copy of a class refused at its plan: the plan is made again, and shown unless it was read.
        else if (_stage == Stage.Stopped && _planAsked is { } asked) await RunPlan(asked, alreadyRead: _planRead);
    }

    /// <summary>
    /// Try Again after a copy that could not be saved (#1043), as #958's:
    /// planned again, and the plan the teacher read is carried out; another is
    /// shown first. A new class has no plan, so the change itself is made again.
    /// </summary>
    /// <remarks>The copy of the course the stopped change saved is used again (#1068), unless another plan is shown first; when another change stopped it, a new one takes its place either way.</remarks>
    private async Task TryTheChangeAgain(JsonObject change)
    {
        _changeThatStopped = null;
        _isTryingAgain = true;
        // Roll Over's answers may be about a website or a domain changed meanwhile: its own Try Again asks (#958).
        if (_rollOver is not null && _planCall is not null) await TryAgain(_planCall);
        else if (_planAsked is { } asked && _planRead is { } read) await RunPlan(asked, alreadyRead: read);
        else await RunChange(change);
    }

    /// <summary>
    /// Try Again (#958): planned again with the same answers. The plan the
    /// teacher read is carried out; another is shown first, and a custom
    /// domain changed in Course Settings meanwhile shows its step.
    /// </summary>
    private async Task TryAgain(Func<JsonObject> planCall)
    {
        if (_rollOver is { } answers
            && (TheAddressChanged(answers) || answers.MustLookAgain(atThePlan: true, DomainsNow(_course, _section)))) ShowTheRollOverStep();
        else await RunPlan(planCall(), alreadyRead: _planRead);
    }

    /// <param name="planCall">The plan twin's call.</param>
    /// <param name="alreadyRead">Try Again's: the plan that is carried out at once when it is made again.</param>
    private async Task RunPlan(JsonObject planCall, AssistToolAnswer? alreadyRead = null)
    {
        _planAsked = planCall;
        ShowWorking(AssistWording.MenuWorking);
#if DEBUG
        await Task.Run(() => LinksChecklistDialog.HoldForTestsUntil(HoldsForTestsUntil));
#endif
        var answer = await _verbs.Perform(planCall, MenuPath(_item, _course.Configuration.ClassNoun), _course.Code, _section,
                                          SubjectMenuLayout.MenuContaining(_item), Counts());
        if (answer.FolderAway is { } away)
        {
            ShowThatTheFolderIsAway(away, () => RunPlan(planCall, alreadyRead));
            return;
        }
        if (answer.IsPlan)
        {
            if (alreadyRead is not null && _pendingCall is { } pending && RollOverLastStep.IsThePlanThatWasRead(alreadyRead, answer))
            {
                await RunChange(pending);
                return;
            }
            _isTryingAgain = false;   // another plan: its change saves its own copy
            _planRead = answer;
            // The table when the menu's server sent one (#548, #957, #1151);
            // the text card for any plan without, such as Add Class's copy.
            if (answer.PlanTable is { } table && ShowsAPlanTable(_item)) ShowPlanTable(table);
            else if (answer.ReDateTable is not null || answer.OtherChanges.Count > 0) ShowEveryChange(answer);
            else ShowPlan(answer.Summary);
            return;
        }
        // A plan twin that refused: its sentence and Done, nothing to approve;
        // with another change still being made, Try Again as well (ruling 223.10).
        SectionVerbs.NoteRan(MenuPath(_item, _course.Configuration.ClassNoun), "changed nothing", _course.Code, _section, Counts());
        if (answer.SaveStopped is { } save)
        {
            _isTryingAgain = false;
            ShowThatTheSaveStopped(save, change: null);
        }
        else ShowResult(answer.Summary);
    }

    /// <summary>
    /// A change: "Working…", and "Saving a copy of ICS3U first…" only while the
    /// server SAYS it is saving one (2B's implementation review, M2). It used
    /// to say so for every change from the first moment — Undo, which never
    /// saves a copy, and a change refused before its copy, included.
    /// </summary>
    private async Task RunChange(JsonObject call)
    {
        string? tryingAgain = !_hasSavedACopy ? null
            : _stoppedForAnotherChange ? AssistWorkspace.TryingAgainWithANewCopy
            : _isTryingAgain ? AssistWorkspace.TryingAgainWithItsCopy : null;
        _isTryingAgain = false;
        ShowWorking(AssistWording.MenuWorking);
#if DEBUG
        await Task.Run(() => LinksChecklistDialog.HoldForTestsUntil(HoldsForTestsUntil));
#endif
        string savingACopy = AssistWording.MenuSavingACopy(_course.Code);
        var answer = await _verbs.Perform(call, MenuPath(_item, _course.Configuration.ClassNoun), _course.Code, _section,
            SubjectMenuLayout.MenuContaining(_item), Counts(),
            progress: note => _dialog.DispatcherQueue?.TryEnqueue(() =>
            {
                if (_stage == Stage.Working && _workingWords is not null)
                    _workingWords.Text = note == savingACopy ? savingACopy : AssistWording.MenuWorking;
            }), tryingAgain: tryingAgain);
        // The server names the copy it saved; a change refused before it reached the server names none.
        if (answer.ConversationBackupPath is not null && answer.BackupStopped is null) _hasSavedACopy = true;
        if (_rollOver?.DomainsSent() is not null) _afterACustomDomainChanged?.Invoke();
        if (answer.FolderAway is { } away)
        {
            ShowThatTheFolderIsAway(away, () =>
            {
                _isTryingAgain = tryingAgain == AssistWorkspace.TryingAgainWithItsCopy;   // a new copy is told by what stopped it before
                return RunChange(call);
            });
        }
        else if (_rollOver is not null && answer.RollOverStoppedAt is { } stop) ShowThatItStopped(stop);
        else if (answer.BackupStopped is { } stopped) ShowThatTheBackupStopped(stopped, call);
        else if (answer.SaveStopped is { } save) ShowThatTheSaveStopped(save, call);
        else if (answer.LeftPartWay is { } partWay) ShowThatItIsLeftPartWay(partWay, call);
        else if (answer.FrontPageStillShows is { } behind)
        {
            _toldNext = answer.AnotherProgramChangedAPage;   // both are read, this one second
            ShowThatTheFrontPageIsBehind(behind, answer.Summary);
        }
        else if (answer.AnotherProgramChangedAPage is { } raced) ShowWhatAnotherProgramChanged(raced, answer.Summary);
        else ShowResult(answer.Summary);
    }

    // ---- Publish Pages… / Hide Pages…: the checklist ----------------------------------

    /// <summary>
    /// The pages to tick (#634, the mac's #608), as a tree since #900: each unit,
    /// the classes outside any unit, and each folder is a row with a box that
    /// ticks or clears the pages under it. What is ticked, open and shown is
    /// <see cref="PageTickChoice"/>'s; the table only draws it.
    /// </summary>
    private void BuildChecklist(AssistWorkspace.MenuPages found, bool publishing)
    {
        var pages = found.Offered;
        var choice = new PageTickChoice(pages, found.Classes, _course.Configuration.Naming, _course.Configuration.ClassNoun,
                                        _course.Code, DateOnly.FromDateTime(DateTime.Now));
        _pages = choice;
        var titleCounts = pages.GroupBy(page => page.Title, StringComparer.OrdinalIgnoreCase)
                               .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        // A page's number is its place among the pages OFFERED, not its row.
        var placeOf = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int index = 0; index < pages.Count; index++) placeOf[pages[index].Name] = index;

        var ids = new List<PageTickTree.RowId>();
        var offers = new List<TickTable.Offer>();
        foreach (var (row, depth) in PageTickTree.InOrder(choice.EveryRow))
        {
            ids.Add(row.Id);
            if (row.Page is not { } page)
            {
                string key = row.Id.Key;
                offers.Add(new TickTable.Offer(row.Title, row.Title, $"sectionVerbGroup-{key}", $"sectionVerbGroupRow-{key}",
                                               new[] { "", "" }, Ticked: false)
                {
                    Depth = depth,
                    ChevronId = $"sectionVerbGroupChevron-{key}",
                });
                continue;
            }
            // Two pages of one title — every shipped course's _DUPLICATE ME
            // templates — are told apart by their folder, in the Folder
            // column and in the box's name for Narrator.
            string name = titleCounts[page.Title] > 1 ? $"{page.Title} — {page.Folder}" : page.Title;
            string day = page.IsClass && page.Date is { } date ? AssistWording.LaterClassesDay(date) : "";
            int place = placeOf[page.Name];
            offers.Add(new TickTable.Offer(page.Title, name, $"sectionVerbPage{place}", $"sectionVerbPageRow{place}",
                                           new[] { page.Folder, day }, Ticked: false) { Depth = depth });
        }
        var table = new TickTable("sectionVerbPickerTable",
                                  publishing ? PickPagesToPublish(_course) : AssistWording.MenuPickPagesToHide,
                                  new[] { AssistWording.MenuPlanFolderColumn, AssistWording.MenuPickDateColumn },
                                  new[] { PageTableLayout.PickFolder, PageTableLayout.PickDate }, offers);

        // A ticked page the search hides is still in the plan: said, so a plan
        // longer than the ticks in view is no surprise.
        var notShown = Words("");
        notShown.Visibility = Visibility.Collapsed;
        if (Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var secondary) && secondary is Brush quiet)
            notShown.Foreground = quiet;
        AutomationProperties.SetAutomationId(notShown, "sectionVerbTickedButNotShown");

        // The table's height is counted from EVERY row, never the open ones or
        // the search's leftovers, so the dialog stays still while the teacher
        // types (the mac's #608); the window decides how many of them. The line
        // under the table takes one row's room, for the same reason.
        void Rows()
        {
            int rows = PageTableLayout.PickerRows(WindowHeight, offers.Count);
            if (notShown.Visibility == Visibility.Visible) rows = Math.Max(1, rows - 1);
            if (!table.SetRows(rows)) return;   // unchanged: a window move, say
            App.LogDiagnostic($"Pages to tick: window {WindowHeight:0} epx tall, dialog {_planWidth:0} wide, {rows} rows tall of {offers.Count}");
        }

        void Draw()
        {
            foreach (var row in table.Rows)
            {
                var id = ids[row.Index];
                if (!id.IsGroup)
                {
                    row.Box.IsChecked = choice.Ticked.Contains(id.Key);
                    continue;
                }
                bool? ticked = choice.StateOf(id) switch
                {
                    PageTickTree.BoxState.On => true,
                    PageTickTree.BoxState.Off => false,
                    _ => null,
                };
                TickTable.ShowGroup(row, ticked, choice.CountLine(id), choice.Open.Contains(id));
            }
            int hidden = choice.TickedButNotShown;
            notShown.Text = hidden > 0 ? AssistWording.MenuTickedButNotShown(hidden) : "";
            notShown.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
            Rows();
            UpdateContinue();
        }

        void ShowTheRows()
        {
            var drawn = choice.Drawn.ToHashSet();
            table.ShowOnly(row => drawn.Contains(ids[row.Index]));
        }

        // Drawing sets each box to what the choice already says, which changes
        // nothing there and so draws nothing again.
        table.Changed += row => { if (choice.TickPage(ids[row.Index].Key, row.Box.IsChecked == true)) Draw(); };
        table.GroupPressed += row => { choice.PressGroup(ids[row.Index]); Draw(); };
        table.GroupOpened += (row, open) => { choice.SetOpen(ids[row.Index], open); ShowTheRows(); Draw(); };
        // Return reaches Continue with a row selected — when Continue is live.
        table.Enter = () => { if (_stage == Stage.Choose && Ticked().Count > 0) _ = Advance(); };

        var find = new TextBox { PlaceholderText = AssistWording.MenuFindAPage };
        AutomationProperties.SetName(find, AssistWording.MenuFindAPage);
        AutomationProperties.SetAutomationId(find, "sectionVerbFind");
        find.TextChanged += (_, _) => { choice.SearchFor(find.Text); ShowTheRows(); Draw(); };
        var panel = new StackPanel { Spacing = 12, MinWidth = 460 };
        panel.Children.Add(Words(publishing ? PickPagesToPublish(_course) : AssistWording.MenuPickPagesToHide));
        panel.Children.Add(find);
        panel.Children.Add(table.Panel);
        panel.Children.Add(notShown);
        ShowChoosing(panel);
        _relayout = Rows;
        ShowTheRows();
        Draw();
    }

    private void UpdateContinue()
    {
        if (_stage == Stage.Choose && _pages is { } pages) DialogButtons.EnablePrimary(_dialog, pages.Ticked.Count > 0);
    }

    private List<string> Ticked() => _pages?.NamesToSend ?? new List<string>();

    /// <summary>Publish Pages…' sentence above the ticks, in the course's noun (#1027).</summary>
    internal static string PickPagesToPublish(Course course) =>
        course.Configuration.ClassNoun == ClassNoun.Meeting
            ? AssistWording.MenuPickPagesToPublishForAMeeting
            : AssistWording.MenuPickPagesToPublish;

    /// <summary>The trail line's counts — never a title.</summary>
    private string? Counts() => _item switch
    {
        Item.PublishPages or Item.HidePages => _pages?.Counts,
        Item.MakeRoomForClasses when _howMany is not null => (int)_howMany.Value == 1 ? "room for 1" : $"room for {(int)_howMany.Value}",
        Item.AddClass when _way is { } way => SectionVerbs.AddClassCounts(way, _course.Configuration.ClassNoun),
        Item.RollOverToANewYear when _rollOver is { } rollOver && RollOverSent() is { } sent
            => RollOverFromTheMenu.Counts(rollOver.Website, sent),
        _ => null,
    };
}
