using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Plantoir.ViewModels;
using RemoveCourseObsidianQuestion = Plantoir.Core.Undo.RemoveCourseObsidianQuestion;
using RenameCourseObsidianQuestion = Plantoir.Core.Undo.RenameCourseObsidianQuestion;

namespace Plantoir.Views;

/// <summary>
/// One row of the sidebar tree: a course, a section, the Archived group, or
/// an archive.
///
/// Rows are RECONCILED, not recreated — <see cref="SidebarPane.Refresh"/>
/// reuses the same row object across passes so WinUI's `TreeView` never
/// tears down and rebuilds a container, which is what silently collapsed
/// "Courses & Clubs" after the create-course dialog closed (row 172's own
/// comment). That means a value changed on an EXISTING row's object after
/// its container was already created and bound — <see cref="ScheduledDeploy"/>
/// and <see cref="Menu"/>, both of which change without the row itself being
/// re-created — must raise <see cref="INotifyPropertyChanged"/>, and the XAML
/// binding it, `Mode=OneWay`. `x:Bind` defaults to `OneTime`: without both of
/// these, scheduling a deploy on an already-open window would still be true
/// in this object the instant it happened, and invisible in the window until
/// the app restarted and rebuilt the row fresh — found 2026-08-23, reported
/// directly ("There is no clock next to the section name once a deploy is
/// scheduled... There is no way to modify or cancel").
/// </summary>
public sealed class SidebarRow : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));

    public required string Title { get; init; }

    private readonly string? _spokenName;
    /// <summary>
    /// The row's automation Name: <see cref="Title"/>, unless a fuller one was
    /// given — a reference course's row says which year it is kept for (#426).
    /// </summary>
    public string SpokenName { get => _spokenName ?? Title; init => _spokenName = value; }
    public required string Glyph { get; init; }
    /// <summary>The row's tooltip, set when the row is made (no backup shows a size, 785b-7, so nothing sets it later).</summary>
    public string? Tooltip { get; init; }
    /// <summary>
    /// A course's row (#1024, the mac's #997 D44): when its code is cut short,
    /// the code's own text carries the whole code as a tooltip, the HIG's
    /// expansion tooltip ("Consider using an expansion tooltip to show the
    /// full version of clipped or truncated text"). A code that fits has none.
    /// </summary>
    public bool ShowsWholeTitleWhenCutShort { get; init; }

    private bool _titleIsCutShort;
    /// <summary>Whether the row's text is drawn cut short, as its TextBlock last reported it.</summary>
    public bool TitleIsCutShort
    {
        get => _titleIsCutShort;
        set
        {
            if (_titleIsCutShort == value) return;
            _titleIsCutShort = value;
            Raise(nameof(TitleTooltip));
            Raise(nameof(TitleHelpText));
        }
    }

    /// <summary>The title's own tooltip: the whole code, only on a course's row and only while it is cut short.</summary>
    public string? TitleTooltip => ShowsWholeTitleWhenCutShort && _titleIsCutShort ? Title : null;

    /// <summary>
    /// The same words as UI Automation help text, as the mac's help tag is read
    /// off its tree (the house pattern: SectionProblemsView sets both); empty
    /// when there is no tooltip.
    /// </summary>
    public string TitleHelpText => TitleTooltip ?? "";

    private string? _workUnderWay;
    /// <summary>
    /// What is under way on a course's row (#899 W8b-19b3, the mac's
    /// <c>SidebarView.workUnderWay</c>): the spinner after the code shows
    /// while it is set, and it is the spinner's accessible name and tooltip.
    /// Null when nothing is under way. Set from <c>CourseActivity.WorkUnderWay</c>.
    /// </summary>
    public string? WorkUnderWay
    {
        get => _workUnderWay;
        set
        {
            if (_workUnderWay == value) return;
            _workUnderWay = value;
            Raise(nameof(WorkUnderWay));
            Raise(nameof(WorkUnderWayName));
            Raise(nameof(WorkUnderWayIsShown));
            Raise(nameof(WorkUnderWayVisibility));
            Raise(nameof(RingTurns));
            Raise(nameof(RowHelpText));
        }
    }
    public string WorkUnderWayName => _workUnderWay ?? "";
    public bool WorkUnderWayIsShown => _workUnderWay is not null;
    public Visibility WorkUnderWayVisibility => _workUnderWay is null ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>The spinner's own id, so a test can find it and read its name.</summary>
    public string WorkUnderWayId => AutomationId.Length > 0 ? AutomationId + "-work" : "";

    public bool IsExpanded { get; set; }   // mutable: user toggles are recorded (row 99)
    public string AutomationId { get; init; } = "";
    /// <summary>The row's text's own id, so a test can read the text and its tooltip (#1024).</summary>
    public string TitleId => AutomationId.Length > 0 ? AutomationId + "-title" : "";
    public ObservableCollection<SidebarRow> Children { get; init; } = new();
    public SidebarSelection? Selection { get; init; }
    public ArchivedItem? Archived { get; init; }

    /// <summary>A heading whose menu has a button of its own beside its title (#827): the button's name and id; null for every other row.</summary>
    public string? ActionsName { get; init; }
    public string ActionsId { get; init; } = "";
    public Visibility ActionsVisibility => ActionsName is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The key a group row's fold is remembered under, for rows that are not a course (#241's reference groups).</summary>
    public string? FoldKey { get; init; }

    /// <summary>
    /// An archived course opens even before anything is under it: its sections
    /// are read when it is opened (#1002 d). Bound to the row's
    /// <c>HasUnrealizedChildren</c>, which draws the chevron.
    /// </summary>
    public bool OpensOnRowsReadThen => Archived is { IsCourse: true };

    private MenuFlyout? _menu;
    /// <summary>
    /// Rebuilt every `Refresh()` pass (its closures must always hold the
    /// freshly loaded course/section, never a stale one) — so this has to be
    /// a real property that raises change notification, not `init`-only,
    /// or `ContextFlyout`'s `Mode=OneWay` binding has nothing to react to.
    /// </summary>
    public MenuFlyout? Menu
    {
        get => _menu;
        set { if (!ReferenceEquals(_menu, value)) { _menu = value; Raise(nameof(Menu)); } }
    }

    private DateTime? _scheduledDeploy;
    /// <summary>
    /// When a deploy is waiting to fire for this section, null otherwise.
    ///
    /// A scheduled deploy is the one thing Plantoir does while nobody is
    /// looking, and until now nothing said so — a teacher who set one on
    /// Friday had no way to be reminded on Monday except by remembering. The
    /// row it belongs to is the row that says it. Raises change notification
    /// for the DERIVED properties the mark actually binds to, not just
    /// this one, since `x:Bind` subscribes to the property path it names.
    /// </summary>
    public DateTime? ScheduledDeploy
    {
        get => _scheduledDeploy;
        set
        {
            if (_scheduledDeploy == value) return;
            _scheduledDeploy = value;
            Raise(nameof(ScheduledDeploy));
            RaiseTheMark();
        }
    }

    private string SetForLaterWords => ScheduledDeploy is { } when
        ? $"Deploying automatically at {when:h:mm tt} on {when:dddd d MMMM}. " +
          "Right-click to cancel. " + Plantoir.Core.Assist.ScheduledDeploy.WhatTheClockSaysItNeeds
        : "";

    private SectionRowFacts _happening = SectionRowFacts.Nothing;
    /// <summary>
    /// What is happening to this section now (#1089), read by
    /// <see cref="SectionRowFactsReader"/>: its work, its open preview and its
    /// last deploy. The other facts are this row's own
    /// (<see cref="ScheduledDeploy"/>, <see cref="PublishStopped"/>,
    /// <see cref="HasProblems"/>).
    /// </summary>
    public SectionRowFacts Happening
    {
        get => _happening;
        set
        {
            // Told again even when nothing changed: the checkmark's words name
            // the day only once the day is over.
            bool same = _happening == value;
            _happening = value;
            if (!same || Mark == SectionRowMark.Deployed) RaiseTheMark();
        }
    }

    /// <summary>The ONE mark this section's row shows: <see cref="SectionRowMarks.For"/> says which, from every fact.</summary>
    public SectionRowMark Mark => SectionRowMarks.For(Happening with
    {
        DeployStoppedAt = PublishStopped?.ToUniversalTime(),
        Problems = HasProblems,
        SetForLater = ScheduledDeploy,
    });

    /// <summary>The mark's place, on every section's row whether a mark shows or not, so nothing moves as marks come and go.</summary>
    public Visibility MarkPlaceVisibility => SectionNumber > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A section's row fills its width, so its mark is at the trailing edge.</summary>
    public HorizontalAlignment ContentAlignment => SectionNumber > 0 ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;

    public bool MarkIsARing => SectionRowMarks.IsWork(Mark);
    public Visibility MarkRingVisibility => MarkIsARing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MarkGlassesVisibility => Mark == SectionRowMark.PreviewOpen ? Visibility.Visible : Visibility.Collapsed;
    public bool MarkIsAWarning => MarkGlyph == Glyphs.Warning;
    public Visibility MarkGlyphVisibility => MarkGlyph.Length > 0 && !MarkIsAWarning ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MarkWarningVisibility => MarkIsAWarning ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>A deploy set for later that failed: the red circle, drawn beside the glyphs, and no triangle (ruling 278.2).</summary>
    public bool MarkIsAFailure => Mark == SectionRowMark.DeployStopped && StoppedDeployFailed;
    public Visibility MarkFailureVisibility => MarkIsAFailure ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The marks that are glyphs of the icon font; the ring, the glasses and the red circle are drawn beside it.</summary>
    public string MarkGlyph => MarkIsAFailure ? "" : Mark switch
    {
        SectionRowMark.Deployed => Glyphs.CheckMark,
        SectionRowMark.DeployStopped or SectionRowMark.Problems => Glyphs.Warning,
        SectionRowMark.SetForLater => Glyphs.Clock,
        _ => "",
    };

    /// <summary>What the mark means: its tooltip, its Name and the ROW's help text, so the pointer and Narrator say one phrase.</summary>
    public string MarkWords => Mark switch
    {
        SectionRowMark.Deploying or SectionRowMark.BuildingThePreview => SectionRowMarkWording.Work(Mark),
        SectionRowMark.Deployed when Happening.UnseenDeployAt is { } deployed =>
            SectionRowMarkWording.Deployed(deployed.ToLocalTime(), DateTime.Now),
        SectionRowMark.DeployStopped or SectionRowMark.Problems => WarningWords,
        SectionRowMark.PreviewOpen => SectionRowMarkWording.PreviewOpen,
        SectionRowMark.SetForLater => SetForLaterWords,
        _ => "",
    };

    /// <summary>Null for no mark, or an empty tip would open.</summary>
    public string? MarkTooltip => MarkWords.Length > 0 ? MarkWords : null;

    /// <summary>The mark's automation id, unique across the window: the course is in it as well as the section, and which mark it is.</summary>
    public string MarkId => Mark switch
    {
        SectionRowMark.DeployStopped => $"stoppedPublishBadge-{CourseCode}-section{SectionNumber}",
        SectionRowMark.Problems => $"problemsBadge-{CourseCode}-section{SectionNumber}",
        _ => $"{System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(Mark.ToString())}Mark-{CourseCode}-section{SectionNumber}",
    };

    /// <summary>Whether a ring turns: not while Windows' own Animation effects are off, when it stands still.</summary>
    public bool RingTurns => WindowsSettings.AnimationsEnabled;

    /// <summary>Kept for as long as the app runs: its notices stop when it is collected.</summary>
    internal static readonly Windows.UI.ViewManagement.UISettings WindowsSettings = new();

    internal void RaiseTheRing() => Raise(nameof(RingTurns));

    private void RaiseTheMark()
    {
        Raise(nameof(Mark));
        Raise(nameof(MarkGlyph));
        Raise(nameof(MarkIsARing));
        Raise(nameof(MarkRingVisibility));
        Raise(nameof(MarkGlyphVisibility));
        Raise(nameof(MarkWarningVisibility));
        Raise(nameof(MarkFailureVisibility));
        Raise(nameof(MarkGlassesVisibility));
        Raise(nameof(MarkWords));
        Raise(nameof(MarkTooltip));
        Raise(nameof(MarkId));
        Raise(nameof(RingTurns));
        Raise(nameof(RowHelpText));
    }

    private DateTime? _publishStopped;
    /// <summary>
    /// When this section's scheduled publish did not get through, null
    /// otherwise.
    /// </summary>
    /// <remarks>
    /// <para>A teacher who does not know WHICH section failed cannot open the
    /// right one, and not knowing is the whole problem — the run happened at
    /// half six with the app closed. The sentence itself lives inside the
    /// section; this is only what points at it.</para>
    ///
    /// <para><b>Only one that failed or was not started.</b> A scheduled publish that WORKED also leaves
    /// a record and a notice inside the section, and deliberately no badge
    /// here: one beside every section that published fine overnight is a badge
    /// nobody reads by Wednesday
    /// (contracts/shared-rules.json, scheduledPublishStopped.attention).</para>
    ///
    /// <para>Raises change notification for the two DERIVED properties the
    /// badge binds to as well as this one, since <c>x:Bind</c> subscribes to
    /// the property path it names.</para>
    /// </remarks>
    public DateTime? PublishStopped
    {
        get => _publishStopped;
        set
        {
            if (_publishStopped == value) return;
            _publishStopped = value;
            Raise(nameof(PublishStopped));
            RaiseTheMark();
        }
    }

    private bool _stoppedDeployFailed;
    /// <summary>
    /// Whether the deploy <see cref="PublishStopped"/> tells of failed, as
    /// against one Plantoir did not start
    /// (<see cref="ScheduledPublishOutcome.IsAFailure"/>): it chooses the
    /// mark's shape and its words.
    /// </summary>
    public bool StoppedDeployFailed
    {
        get => _stoppedDeployFailed;
        set
        {
            if (_stoppedDeployFailed == value) return;
            _stoppedDeployFailed = value;
            Raise(nameof(StoppedDeployFailed));
            RaiseTheMark();
        }
    }

    private bool _hasProblems;
    /// <summary>
    /// Whether this section's OWN Problems record has a row (#734,
    /// <c>sectionProblems.sectionMarker</c>): read from memory
    /// (<see cref="Plantoir.Core.Models.SectionProblems.HasMarker"/>) on every
    /// reconcile and whenever the store says a record changed — never from
    /// disk while the tree draws.
    /// </summary>
    public bool HasProblems
    {
        get => _hasProblems;
        set
        {
            if (_hasProblems == value) return;
            _hasProblems = value;
            Raise(nameof(HasProblems));
            RaiseTheMark();
        }
    }

    /// <summary>
    /// On a course's row, the words of its warning that a school year's unit
    /// plans may still be open (#1087, <c>courseRowMark</c>); null for none.
    /// Set from <c>PlanShareWatcher.CourseRowMark</c>.
    /// </summary>
    public string? PlansStillOpen
    {
        get => _plansStillOpen;
        set
        {
            if (_plansStillOpen == value) return;
            _plansStillOpen = value;
            Raise(nameof(PlansStillOpen));
            RaiseTheWarning();
        }
    }

    private string? _plansStillOpen;

    /// <summary>The course a section row belongs to, for its mark's id; empty on any other row.</summary>
    public string CourseCode { get; init; } = "";

    /// <summary>The section a section row is; 0 on any other row.</summary>
    public int SectionNumber { get; init; }

    private void RaiseTheWarning()
    {
        Raise(nameof(WarningVisibility));
        Raise(nameof(WarningTooltip));
        Raise(nameof(RowHelpText));
        Raise(nameof(WarningId));
    }

    public string WarningGlyph => Glyphs.Warning;

    /// <summary>A course's row only: its unit plans may still be open (#1087).</summary>
    public Visibility WarningVisibility => PlansStillOpen is not null ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// ONE mark for both reasons (#734, <c>sectionMarker.rule</c>; #717 plan
    /// review, MED 7): a stopped scheduled deploy, which says whether it failed
    /// or was not started (ruling 279), and problems the section's last build
    /// found. It says each sentence that applies, in that order.
    /// </summary>
    private string WarningWords => string.Join(" ", new[]
    {
        PublishStopped is not null ? SectionRowMarkWording.Stopped(StoppedDeployFailed) : "",
        HasProblems ? Plantoir.Core.Models.SectionProblemsWording.MarkerHelp : "",
    }.Where(sentence => sentence.Length > 0));

    public string WarningTooltip => PlansStillOpen ?? "";

    /// <summary>
    /// The ROW's help text, what Narrator says on the row (a tooltip or name
    /// on a child is not read): a section's mark (#1089), and on a course its
    /// warning and the work under way, its spinner's words (#899 W8b-19b
    /// review 1, LOW 5). Empty when there is none.
    /// </summary>
    public string RowHelpText => string.Join(" ", new[] { MarkWords, WarningTooltip, WorkUnderWayName }.Where(words => words.Length > 0));

    /// <summary>The course row's warning's own id (the mac's <c>plansStillOpenBadge-</c>).</summary>
    public string WarningId => $"plansStillOpenBadge-{Title}";
}

public sealed partial class SidebarPane : UserControl
{
    // Segoe Fluent glyphs, mirroring the mac symbol choices.
    private const string LibraryGlyph = Glyphs.Library;
    private const string DocumentGlyph = Glyphs.Document;
    private const string ArchiveGlyph = Glyphs.Archive;
    private const string AddSectionGlyph = Glyphs.Add;
    private const string ObsidianGlyph = Glyphs.Edit;
    private const string ExplorerGlyph = Glyphs.Explorer;
    private const string TerminalGlyph = Glyphs.Terminal;
    private const string RestoreGlyph = Glyphs.Restore;

    private MainWindow _window = null!;

    /// <summary>
    /// True while a Delete Backup or Delete Archive of this window waits off
    /// the window's thread for the list and the shell (Win-10 review LOW 2):
    /// a second click meanwhile does nothing.
    /// </summary>
    private bool _aDeleteIsUnderWay;
    private WorkspaceViewModel Workspace => _window.Workspace;
    private readonly SidebarFold _fold = new();

    /// <summary>The menus and − ruled again after a fold: one ruling for the many rows a cleared filter opens (#1164).</summary>
    private readonly RedrawOnce _foldRuling;

    public SidebarPane()
    {
        InitializeComponent();
        _foldRuling = new RedrawOnce(work => DispatcherQueue.TryEnqueue(() => work()),
                                     () => { if (!_window.IsClosed) _window.ApplyMenuEnablement(); });
        // Which row each press and key was on, to tell a teacher's fold from
        // WinUI's own (chevron presses arrive with the event already handled,
        // so listen to handled events too).
        Tree.AddHandler(PointerPressedEvent,
            new Microsoft.UI.Xaml.Input.PointerEventHandler((_, args) => _fold.Pressed(RowHolding(args.OriginalSource))), true);
        Tree.AddHandler(KeyDownEvent,
            new Microsoft.UI.Xaml.Input.KeyEventHandler((_, args) => _fold.KeyPressed(RowHolding(args.OriginalSource),
                isAKeyThatFolds: args.Key is Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Subtract)), true);
        Tree.Collapsed += Tree_Collapsed;
        Tree.Expanding += Tree_Expanding;
        // Loaded alone is not enough: in a window that opens on the folder picker
        // the sidebar is collapsed, and has no list yet. It gets one when it is
        // first laid out, which SizeChanged says.
        Tree.Loaded += (_, _) => ListenForRowsBeingDrawn();
        Tree.SizeChanged += (_, _) => ListenForRowsBeingDrawn();
        Tree.Unloaded += (_, _) => { if (!Tree.IsLoaded) StopListeningForRows(); };
        Tree.KeyDown += Tree_KeyDown;
        Tree.SelectionChanged += Tree_SelectionChanged;
    }

    /// <summary>
    /// Delete on the selected row removes (or deletes) it, by running the
    /// menu item <c>sidebarDeleteKey</c> names under that item's OWN enablement
    /// (#491 item 5): what the menu bar, the row's menu and the − button do
    /// (#1002: Edit ▸ Undo takes it back), and nothing at all where the item is greyed — a reference
    /// section, a course being copied — silently, as a greyed menu item's key
    /// is on the mac (Windows has no beep for it, and a dialog explaining why
    /// would be a door the menu says is shut). The row is <c>Tree.SelectedItem</c>,
    /// which arrow keys move WITHOUT raising ItemInvoked (measured, batch 3's
    /// spike); <see cref="Tree_SelectionChanged"/> has selected it for the
    /// window, and it is made sure of here. Not a key on the menu
    /// item: the filter box is outside the tree, and a field must keep Delete.
    /// </summary>
    private void Tree_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Delete) return;
        e.Handled = true;
        if (DialogGate.Holds(XamlRoot, "Delete")) return;
        var row = Tree.SelectedItem as SidebarRow;
        var kind = SidebarDeleteKey.RowOf(row?.Selection, isTheBackupsGroup: row is not null && ReferenceEquals(row, _backupsGroup));
        if (SidebarDeleteKey.ItemFor(kind) is not { } item) return;
        // Never a row the filter or a folded heading keeps out of the list (ruling 213.10).
        if (RowInTheList(row?.Selection) is null) return;
        if (row?.Selection is { } selection && !Equals(Workspace.Selection, selection)) SelectRow(selection);
        _window.RunFromTheSidebar(item, row?.Selection);
    }

    /// <summary>
    /// The − button greys when its menu item would (#491 item 5;
    /// <c>SidebarDeleteKey.MinusButtonIsEnabled</c>), and while the selected
    /// row is not in the list (ruling 213.10). Asked again after each letter in
    /// the filter box (<see cref="Refresh"/>) and each fold.
    /// </summary>
    internal void RefreshMinusButton(SubjectMenuRules.Situation situation)
    {
        // Not greyed for a dialog: the dialog's own overlay already covers it,
        // and a − left grey after the dialog closed would wait for the next
        // refresh. The click asks the rule again, dialog included.
        bool isEnabled = SidebarDeleteKey.MinusButtonIsEnabled(situation with { SheetIsUp = false }, rowIsInTheList: RowInTheList(Workspace.Selection) is not null);
        // A press of − greys it: what it removed was the selected row. Greyed with the
        // keyboard still in it, WinUI hands the keyboard to the next control, the Filter
        // box, and Edit ▸ Undo is then that box's own, greyed, and no longer brings
        // back what was removed (#827). The list keeps the keyboard, as in File Explorer.
        if (!isEnabled && RemoveButton.FocusState != FocusState.Unfocused) GiveTheListTheKeyboard();
        RemoveButton.IsEnabled = isEnabled;
        string? reason = WhyTheMaterialsKeepTheSelection();
        ToolTipService.SetToolTip(RemoveFrame, reason ?? "Remove the selected course, section, or group");
        AutomationProperties.SetHelpText(RemoveButton, reason ?? "");   // read aloud, unlike a tooltip
    }

    /// <summary>The keyboard to the list itself, which gives it to the row that last had it.</summary>
    private void GiveTheListTheKeyboard()
    {
        if (ListInside(Tree) is { } list) list.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// An expand is always worth recording — a deliberate one changes the
    /// per-window memory (row 99), and a programmatic re-assert writes back
    /// the value the model already holds.
    /// </summary>
    private void Tree_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Item is not SidebarRow row) return;
        row.IsExpanded = true;
        RecordExpansion(row, expanded: true);
        RefreshSectionsWork(row);
        if (row.Archived is { IsCourse: true } archivedCourse) _ = ReadTheSectionsOf(archivedCourse);
        _foldRuling.Ask();   // the selected row may be in the list again
        // The selected row may be one just uncovered; it has a place once this expanding is done.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => HighlightTheSelection());
    }

    /// <summary>Write a group/course toggle into the window's memory.</summary>
    private void RecordExpansion(SidebarRow row, bool expanded)
    {
        if (row.FoldKey is { } key)
        {
            if (Workspace.IsCourseExpanded(key) == expanded) return;
            Workspace.SetCourseExpanded(key, expanded);
            App.RememberOpenWindows();
        }
        else if (row.Selection is SidebarSelection.CourseItem(var code))
        {
            if (Workspace.IsCourseExpanded(code) == expanded) return;
            Workspace.SetCourseExpanded(code, expanded);
            App.RememberOpenWindows();
        }
        else if (ReferenceEquals(row, _archivedGroup))
        {
            if (Workspace.IsShowingArchived == expanded) return;
            Workspace.IsShowingArchived = expanded;
            App.RememberOpenWindows();
        }
        else if (ReferenceEquals(row, _backupsGroup))
        {
            if (Workspace.IsShowingBackups == expanded) return;
            Workspace.IsShowingBackups = expanded;
            App.RememberOpenWindows();
        }
    }

    /// <summary>
    /// Undo a collapse the teacher didn't ask for. WinUI's TreeView spuriously
    /// folds rows when the tree is rebuilt around a closing dialog — creating a
    /// course folded "Courses & Clubs" the moment the wizard closed, and the
    /// collapse can land many frames after the rebuild, so no fixed-length
    /// re-assert after Refresh is reliable. Catching the collapse itself is:
    /// if a row that asks to be open folds and no press or folding key on that
    /// row did it (<see cref="SidebarFold"/>), it was the glitch — reopen it.
    /// </summary>
    private void Tree_Collapsed(TreeView sender, TreeViewCollapsedEventArgs args)
    {
        if (args.Item is not SidebarRow row) return;
        // The chevron and the Left arrow raise Collapsed from inside their own
        // event, BEFORE it bubbles up to the tree — so deciding user-vs-glitch
        // NOW would call every real fold a glitch and reopen it. The fold is
        // told here, the input that made it marks it as it reaches the tree,
        // and it is judged in the dispatcher's next pass, after that event.
        _fold.Folded(row);
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_fold.WasTheTeachers(row))
            {
                // The teacher folded this on purpose: remember it (row 99).
                row.IsExpanded = false;
                RecordExpansion(row, expanded: false);
                RefreshSectionsWork(row);
                // A row folded away is no longer what − acts on, nor a group what the menus act on.
                _foldRuling.Ask();
                return;
            }
            if (!row.IsExpanded) return;
            if (Tree.ContainerFromItem(row) is TreeViewItem container && !container.IsExpanded)
                container.IsExpanded = true;
        });
    }

    /// <summary>The row an input in the tree was on, its arrow included; null when it was on none.</summary>
    private SidebarRow? RowHolding(object source)
    {
        for (var at = source as DependencyObject; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is TreeViewItem container) return Tree.ItemFromContainer(container) as SidebarRow;
        return null;
    }

    public void Attach(MainWindow window)
    {
        _window = window;
        window.Workspace.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not nameof(WorkspaceViewModel.Selection)) return;
            HighlightTheSelection(evenFromAHeading: true);
            RefreshMinusButton(_window.CurrentSituation());
        };
        // A reading whose settles said something (873-9c): the alert, on this window's own thread.
        window.Workspace.UnfinishedRestores.SomethingToSay += (sender, args) =>
            DispatcherQueue.TryEnqueue(() => _ = TellUnfinishedRestores());
        // A reading before the window listened: what it kept is said now.
        if (window.Workspace.UnfinishedRestores.Text.Length > 0)
            DispatcherQueue.TryEnqueue(() => _ = TellUnfinishedRestores());
    }

    /// <summary>
    /// The store read a record again (#734): every section row's warning is
    /// set from memory, without rebuilding the tree or reading anything.
    /// </summary>
    public void RefreshProblemMarkers()
    {
        string? folder = Workspace.WorkspacePath;
        void Walk(IEnumerable<SidebarRow> rows)
        {
            foreach (var row in rows)
            {
                if (row.SectionNumber > 0 && row.CourseCode.Length > 0)
                    row.HasProblems = SectionProblems.HasMarker(folder, row.CourseCode, row.SectionNumber);
                Walk(row.Children);
            }
        }
        Walk(_roots);
    }

    /// <summary>
    /// A Rename folder's claim began or ended (#899 W8b-19b3), or a copy of a
    /// course began or ended (<see cref="CopyMarkChanged"/>, 873-9d1): every
    /// course row's spinner is set from <c>CourseActivity.WorkUnderWay</c>,
    /// without rebuilding the tree. Called on the window's own thread.
    /// </summary>
    public void RefreshWorkUnderWay()
    {
        if (_coursesGroup is null) return;
        string folder = Workspace.WorkspacePath ?? "";
        foreach (var row in _coursesGroup.Children)
        {
            row.WorkUnderWay = CourseActivity.WorkUnderWay(folder, row.Title, IsZipping(folder, row.Title)) ?? SectionsWork(row);
            row.PlansStillOpen = Workspace.Courses.FirstOrDefault(one => one.Code == row.Title) is { } course
                ? PlanShareWatcher.Shared.CourseRowMark(course.DirectoryPath) : null;
        }
    }

    // ---- Building the tree ----------------------------------------------

    // The tree is UPDATED IN PLACE, never rebuilt. Replacing ItemsSource
    // wholesale forces the TreeView to destroy and recreate every container,
    // and WinUI drops expansion state somewhere in that churn — "Courses &
    // Clubs" kept folding up after the create-course dialog closed, on no
    // schedule any timed re-assert could reliably beat. With persistent row
    // objects reconciled against the workspace, the group containers are
    // never re-created, so there is no state to lose.
    private readonly ObservableCollection<SidebarRow> _roots = new();
    private SidebarRow? _coursesGroup;
    private SidebarRow? _backupsGroup;
    private SidebarRow? _archivedGroup;

    public void Refresh()
    {
        if (_coursesGroup is null)
        {
            _coursesGroup = new SidebarRow { Title = "Courses & Clubs", Glyph = "", IsExpanded = true };
            _roots.Add(_coursesGroup);
            Tree.ItemsSource = _roots;
        }
        ReconcileCourses();
        ReconcileReference();
        ReconcileBackups();
        ReconcileArchived();

        // Root order: courses, then Reference Courses (#241), then Backups,
        // then Archived (row 106).
        var desiredRoots = new List<SidebarRow> { _coursesGroup };
        if (_referenceGroup is not null) desiredRoots.Add(_referenceGroup);
        if (_backupsGroup is not null) desiredRoots.Add(_backupsGroup);
        if (_archivedGroup is not null) desiredRoots.Add(_archivedGroup);
        ApplyDesiredOrder(_roots, desiredRoots);

        RefreshNoMatches();
        // A row made again or moved lost its highlight; tried again once the rows are laid out.
        HighlightTheSelection();
        ReassertExpansion();
        // A schedule set or cancelled, a backup added: the menu bar follows the tree (#488).
        _window.ApplyMenuEnablement();
    }

    /// <summary>
    /// The Backups group sits above Archived, hidden while there are no
    /// backups; rows are reused by zip path so their containers survive.
    /// </summary>
    private void ReconcileBackups()
    {
        if (Workspace.BackupItems.Count == 0)
        {
            if (_backupsGroup is not null) { TakeTheHighlightOffWhatLeaves([_backupsGroup]); _roots.Remove(_backupsGroup); _backupsGroup = null; }
            return;
        }
        _backupsGroup ??= new SidebarRow
        {
            Title = "Backups",
            Glyph = RestoreGlyph,
            IsExpanded = Workspace.IsShowingBackups,
            AutomationId = "backupsGroup",
        };
        if (!_roots.Contains(_backupsGroup)) _roots.Add(_backupsGroup);
        _backupsGroup.Menu = BackupsGroupMenu();

        var byId = new Dictionary<string, SidebarRow>();
        foreach (var row in _backupsGroup.Children)
            if (row.Selection is SidebarSelection.BackupEntry(var id)) byId[id] = row;

        var desired = new List<SidebarRow>();
        foreach (var item in Workspace.BackupItems)
        {
            // A row is made again when its tooltip changes, as the Archived rows
            // are: the class noun it names follows the course (Classes or Meetings).
            string subtitle = item.SubtitleFor(Workspace.ClassNounOf(item.CourseCode));
            if (!byId.TryGetValue(item.Id, out var row) || row.Tooltip != subtitle)
                row = new SidebarRow
                {
                    Title = item.Title,
                    Glyph = RestoreGlyph,
                    Tooltip = subtitle,
                    Selection = new SidebarSelection.BackupEntry(item.Id),
                    AutomationId = $"backup-{Path.GetFileName(item.FilePath)}",
                };
            row.Menu = BackupMenu(item);
            desired.Add(row);
        }
        ApplyDesiredOrder(_backupsGroup.Children, desired);
    }

    // ---- Backups: All Backups (#283) ---------------------------------------
    // No backup shows a size anywhere (785b-7; Russell, 2026-12-07: "Don't
    // show backup sizes at all."), so nothing measures a backup's zip.

    private MenuFlyout BackupsGroupMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem("All Backups…", RestoreGlyph, () => _ = ShowAllBackups()));
        return menu;
    }

    /// <summary>
    /// All Backups: one line per backup — course, when, who made it — with
    /// Extended selection, and ONE button whose label carries the count. A
    /// WinUI ListView rather than the mac's Table; the confirmation names a
    /// backup an open assistant conversation can restore from as KEPT. No
    /// size anywhere (785b-7): no summary, no course lines, no Size column.
    /// </summary>
    /// <remarks>
    /// #491 item 7 (the mac's #457): sorted by Course or Made from the
    /// header (<see cref="AllBackupsOrder"/>; newest first until a header is
    /// pressed), a context menu — Restore… for one, Show in File Explorer,
    /// Delete Backup (or Delete 3 Backups) last — and the Delete key, which is
    /// the same command. Restore… and Delete close this dialog FIRST and act
    /// once it has gone: WinUI shows
    /// one ContentDialog per window, and their questions are dialogs too.
    /// </remarks>
    public async Task ShowAllBackups()
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        var items = Workspace.BackupItems.ToList();

        // Four columns (80 + 200 + 150 + 180 and three 12-point gaps, with the
        // rows' padding) need 680, more than a dialog's own widest.
        var panel = new StackPanel { Spacing = 8, MinWidth = 680 };

        int[] widths = { 80, 200, 150, 180 };
        Grid Columns()
        {
            var grid = new Grid { ColumnSpacing = 12 };
            foreach (var width in widths)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            return grid;
        }

        var list = new ListView { SelectionMode = ListViewSelectionMode.Extended, MaxHeight = 360 };
        AutomationProperties.SetAutomationId(list, "allBackupsList");
        var menu = new MenuFlyout();

        ListViewItem RowFor(BackupItem item)
        {
            var grid = Columns();
            string who = item.Maker switch
            {
                BackupMaker.Assistant a => $"Assistant, Section {a.SectionNumber}",
                BackupMaker.Menu m => $"{SubjectMenuLayout.Title(m.InMenu, Workspace.ClassNounOf(item.CourseCode))} menu, Section {m.SectionNumber}",
                _ => "You",
            };
            string[] cells = { item.CourseCode, item.WhenDescription, who, item.KeptInAllBackups };
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = new TextBlock { Text = cells[i], TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }
            var row = new ListViewItem { Content = grid, Tag = item, ContextFlyout = menu };
            AutomationProperties.SetAutomationId(row, $"allBackups-{Path.GetFileName(item.FilePath)}");
            AutomationProperties.SetName(row, $"{item.CourseCode} {item.WhenDescription}");
            return row;
        }

        // The rows in the order chosen, keeping what was selected (by file).
        var order = AllBackupsOrder.Opening;
        void Fill()
        {
            var keep = list.SelectedItems.OfType<ListViewItem>().Select(r => ((BackupItem)r.Tag).FilePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            list.Items.Clear();
            foreach (var item in AllBackupsOrder.Sorted(items, order.Column, order.Ascending))
            {
                var row = RowFor(item);
                list.Items.Add(row);
                if (keep.Contains(item.FilePath)) row.IsSelected = true;
            }
        }

        // The header: Course and Made sort; Made By and Kept are labels. The
        // ids are allBackupsSort…, never allBackups-…, which names a row.
        var header = Columns();
        header.Margin = new Thickness(16, 0, 12, 0);   // over the rows' own padding
        var sortButtons = new List<(Button Button, string Title, AllBackupsOrder.Column Column)>();
        void TitleTheHeaders()
        {
            foreach (var (button, title, column) in sortButtons)
                button.Content = AllBackupsOrder.Header(title, column, order);
        }
        foreach (var (title, column, slot, id) in new[]
                 {
                     ("Course", AllBackupsOrder.Column.Course, 0, "allBackupsSortCourse"),
                     ("Made", AllBackupsOrder.Column.Made, 1, "allBackupsSortMade"),
                 })
        {
            var button = new Button
            {
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, $"Sort by {title}");
            button.Click += (_, _) =>
            {
                order = AllBackupsOrder.AfterPressing(column, order);
                TitleTheHeaders();
                Fill();
            };
            Grid.SetColumn(button, slot);
            header.Children.Add(button);
            sortButtons.Add((button, title, column));
        }
        var madeBy = new TextBlock { Text = "Made By", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(madeBy, 2);
        header.Children.Add(madeBy);
        var kept = new TextBlock { Text = BackupItem.KeptLabel, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(kept, "allBackupsKeptHeader");
        Grid.SetColumn(kept, 3);
        header.Children.Add(kept);
        TitleTheHeaders();
        Fill();
        panel.Children.Add(header);
        panel.Children.Add(list);

        var dialog = new ContentDialog
        {
            Title = "All Backups",
            Content = panel,
            PrimaryButtonText = DeleteBackupsLabel(0),
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.Close,
        };
        DialogHelp.Give(dialog, DialogHelpPages.Backups);
        dialog.Resources["ContentDialogMaxWidth"] = 780.0;
        // Delete is never the default: Done keeps Enter.
        DialogButtons.EnablePrimary(dialog, false, PrimaryKind.NotTheDefault);
        void ShowWhetherTheChosenCanGo() =>
            DialogButtons.EnablePrimary(dialog, list.SelectedItems.Count > 0 && TheFoldersDriveIsThere, PrimaryKind.NotTheDefault);
        list.SelectionChanged += (_, _) =>
        {
            dialog.PrimaryButtonText = DeleteBackupsLabel(list.SelectedItems.Count);
            ShowWhetherTheChosenCanGo();
        };
        void TheDriveWasLookedAt() => DispatcherQueue.TryEnqueue(ShowWhetherTheChosenCanGo);   // #1068

        List<BackupItem> Chosen() => list.SelectedItems.OfType<ListViewItem>().Select(r => (BackupItem)r.Tag).ToList();

        // What to do once this dialog has gone: Restore… or Delete Backup from the
        // menu or the Delete key, or the Delete button itself.
        Func<Task>? pending = null;
        void AskAfterClosing(Func<Task> ask)
        {
            pending = ask;
            dialog.Hide();
        }
        void DeleteChosen()
        {
            var chosen = Chosen();
            if (chosen.Count > 0 && TheFoldersDriveIsThere) AskAfterClosing(() => DeleteBackups(chosen, askedIn));
        }

        var restoreItem = new MenuFlyoutItem { Text = "Restore…", Icon = new FontIcon { Glyph = RestoreGlyph } };
        restoreItem.Click += (_, _) =>
        {
            if (Chosen() is [var only]) AskAfterClosing(() => { ConfirmRestoreBackup(only); return Task.CompletedTask; });
        };
        var showItem = new MenuFlyoutItem { Text = "Show in File Explorer", Icon = new FontIcon { Glyph = ExplorerGlyph } };
        // The dialog stays: nothing is asked. One Explorer window per folder.
        void ShowThem()
        {
            foreach (var inFolder in Chosen().GroupBy(b => Path.GetDirectoryName(b.FilePath), StringComparer.OrdinalIgnoreCase))
                FolderActions.ShowInFileExplorer(inFolder.First().FilePath);
        }
        showItem.Click += async (_, _) =>
        {
            // The folder has gone: this dialog closes first, as for Restore…, and the window says so (#1068, ruling 225.5).
            if (askedIn is null || await FolderThatIsAway.LookAsync(askedIn) is null) ShowThem();
            else AskAfterClosing(() => { ShowThem(); return Task.CompletedTask; });
        };
        // Its words are set as the menu opens, for what it will delete (deleteBackup.titles).
        var deleteItem = new MenuFlyoutItem { Text = BackupDeleteWording.DeleteBackupsCommand(1), Icon = new FontIcon { Glyph = Glyphs.Remove } };
        deleteItem.Click += (_, _) => DeleteChosen();
        menu.Items.Add(restoreItem);
        menu.Items.Add(showItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(deleteItem);
        menu.Opening += (_, _) =>
        {
            // A right-click on a row that is not selected selects only it, as
            // in File Explorer; on a selected row it acts on the selection.
            if (menu.Target is ListViewItem target && !target.IsSelected)
            {
                list.SelectedItems.Clear();
                target.IsSelected = true;
            }
            deleteItem.Text = BackupDeleteWording.DeleteBackupsCommand(Math.Max(1, Chosen().Count));
        };
        // One backup, not while a question is asked or a copy of its course
        // is made (RestoreWaits, 873-9b), and not while a Rename folder of
        // its course runs (#899 W8b-19b2b, the mac's AllBackupsView 229).
        // Read as the menu opens, after the re-selection above, and again
        // while it is open (#1067 B); the re-selection stays on Opening alone.
        ReadsAgainWhileOpen(menu, () =>
        {
            int count = list.SelectedItems.Count;
            restoreItem.IsEnabled = Chosen() is [var one] && !RestoreWaits(one.CourseCode) && !RenameHolds(SubjectMenuRules.Row.Backup, one.CourseCode) && MaterialsHoldOf(one.CourseCode) == MaterialsHold.None;
            showItem.IsEnabled = count > 0 && TheFoldersDriveIsThere;
            deleteItem.IsEnabled = count > 0 && TheFoldersDriveIsThere;
        });
        list.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Delete) return;
            args.Handled = true;
            DeleteChosen();
        };

        ContentDialogResult? result;   // null: the dialog could not be shown, so nothing was pressed
        WorkingFolderDrive.Looks.Changed += TheDriveWasLookedAt;
        try { result = await ShowDialogSafelyAsync(dialog); }
        finally { WorkingFolderDrive.Looks.Changed -= TheDriveWasLookedAt; }
        if (pending is null && result == ContentDialogResult.Primary && Chosen() is { Count: > 0 } pressed)
            pending = () => DeleteBackups(pressed, askedIn);
        if (pending is not { } ask) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (!await _window.TheFolderIsThereAsync()) return;
        await ask();
    }

    /// <summary>"Delete 2 Backups" — the one button, carrying the count. With
    /// nothing selected it is greyed and says "Delete Backups", never "Delete 0
    /// Backups", which offers to delete nothing — the mac's own wording
    /// (<c>AllBackupsView.deleteButtonTitle</c>); bundle 11, rulings U9 and V4.
    /// No ellipsis: the command asks nothing (#899 W9d, <c>deleteBackup.titles</c>).</summary>
    internal static string DeleteBackupsLabel(int count) => BackupDeleteWording.AllBackupsButton(count);

    /// <summary>
    /// Delete Backup for several, from All Backups (#899 W9d, the mac's
    /// <c>deleteBackups</c>): asks nothing; every backup that may go is sent to
    /// the Recycle Bin as ONE Undo step. What was kept, and what could not go,
    /// is told after.
    /// </summary>
    private async Task DeleteBackups(IReadOnlyList<BackupItem> chosen, string askedIn)
    {
        if (chosen.Count == 0) return;
        if (_aDeleteIsUnderWay) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        _aDeleteIsUnderWay = true;
        try
        {
            // The hold is read at the moment of deleting: a conversation that made
            // its backup a moment ago must not lose it.
            var held = HeldBackups.For(askedIn, Workspace.BackupItems);
            string courses = Plantoir.Core.Models.Workspace.CoursesDirectory(askedIn);
            var outcome = await Task.Run(() => BackupDeleter.Delete(chosen, held, courses, askedIn));
            // Some of several kept online only by OneDrive: asked once, before
            // anything is deleted (Round 28 numbers 2 and 2b); Delete removes
            // every one chosen, Cancel none.
            if (outcome.AsksBeforeDeletingSeveral)
            {
                if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage)) return;
                held = HeldBackups.For(askedIn, Workspace.BackupItems);
                outcome = await Task.Run(() => BackupDeleter.Delete(chosen, held, courses, askedIn, onlineOnlyAnswered: true));
            }
            // One backup chosen on a drive with no Recycle Bin: the same
            // question the row's Delete Backup asks (Win-10 review MEDIUM 1).
            if (outcome.AskAboutDeletingForGood is { } noRecycleBin)
            {
                if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage, outcome.Words)) return;   // All Backups, one chosen
                outcome = await Task.Run(() => BackupDeleter.DeleteForGood(noRecycleBin, courses));
            }
            await FinishBackupDeletion(outcome, askedIn, chosen.Count);
        }
        finally { _aDeleteIsUnderWay = false; }
    }

    /// <summary>
    /// What every delete of backups does after the files went (the mac's
    /// <c>finishBackupDeletion</c>): the trail line, the selection let go, one
    /// reload, every other window on this folder brought up to date, then
    /// what could not be deleted and what was kept, in their own words.
    /// </summary>
    private async Task FinishBackupDeletion(BackupDeleter.Outcome outcome, string askedIn, int askedFor)
    {
        var madeBySessions = HeldBackups.ByOtherSessions(askedIn);
        if (BackupDeleter.WritesATrailLine(outcome))
            ActivityTrail.Note(ActivityTrail.Event.BackupsDeleted, BackupDeleter.TrailLine(outcome, madeBySessions));
        // A backup already gone from disk failed rather than went: the list is
        // re-read then too, so its row goes (sweep int-29 MEDIUM).
        if (BackupDeleter.ReloadsTheWindow(outcome))
        {
            // The delete ran off this thread: a window that shows another
            // folder by now keeps its own selection and list.
            if (!TheFolderMovedUnderThisConfirmation(askedIn))
            {
                if (Workspace.Selection is SidebarSelection.BackupEntry(var id) && outcome.Deleted.Any(b => b.Id == id))
                    Workspace.Selection = null;
                Workspace.Reload();
                _window.ApplyState();
            }
            RefreshTheOtherWindowsOn(askedIn);
        }
        if (outcome.Failed.Count > 0)
            await ShowError(BackupProblemTitle.DeletingBackups(outcome.Failed.Count),
                askedFor == 1
                    ? outcome.Failed[0].Problem
                    : string.Join("\n", outcome.Failed.Select(f => $"{f.Item.CourseCode}, {f.Item.WhenDescription}: {f.Problem}")));
        // After the delete, what was kept, and how to let it go: a Claude or
        // Codex session's apart from this app's window's (#468, mac #458).
        var keptBySession = outcome.Kept.Where(k => madeBySessions.Contains(Path.GetFullPath(k.FilePath))).ToList();
        var keptByWindow = outcome.Kept.Except(keptBySession).ToList();
        if (askedFor == 1 && outcome.Kept.Count == 1 && KeptSentence(outcome.Kept[0], askedIn) is { } keptNow)
        {
            await ShowError(AlertTitles.BackupKept, keptNow);
            return;
        }
        var keptLines = keptByWindow.Select(k =>
                $"The backup of {k.CourseCode} made {k.WhenDescription} is kept: an open assistant conversation can still " +
                $"restore from it. {KeptBackupAdvice(k)}")
            .Concat(SessionKeptLines(keptBySession, madeBySessions))
            .ToList();
        if (keptLines.Count > 0)
            await ShowError(AlertTitles.BackupsKept, string.Join("\n", keptLines));
    }

    /// <summary>
    /// Every OTHER window on this working folder re-reads its Backups list
    /// only, after a delete of a backup or an archive; matched as the same
    /// working folder (<see cref="WorkingFolder.IsTheSame"/>), not by path text.
    /// </summary>
    private void RefreshTheOtherWindowsOn(string folder)
    {
        foreach (var other in App.OpenWindows.Where(w => !ReferenceEquals(w, _window)
                     && WorkingFolder.IsTheSame(folder, w.Workspace.WorkspacePath)))
        {
            other.Workspace.ReloadBackupsOnly();
            other.SidebarPane.Refresh();
        }
    }

    /// <summary>
    /// The one alert about the space backups use (#1063, <c>spaceLimit.alert</c>),
    /// over this window, once no other dialog is up in it: most backups are
    /// saved while one is. Answers whether the teacher answered it: one already
    /// answered elsewhere, or whose folder this window no longer shows once its
    /// turn comes, is not shown.
    /// </summary>
    /// <param name="newest">The figures it says, read when it is shown.</param>
    internal async Task<bool> ShowTheBackupSpaceAlert(Func<BackupSpaceKeeper.News> newest)
    {
        // What follows the dialog that closed, a result or a second question,
        // goes first: shown while this alert was up, it would be dropped.
        do
        {
            await TheSlotIsFree();
            await WhatIsQueuedHasRun();
        }
        while (EffectiveXamlRoot is { } root && PopupHoldingADialog(root) is not null);

        BackupSpaceKeeper.News news = newest();
        if (App.Settings.BackupSpaceLimitTold || _window.IsClosed || Workspace.WorkspacePath is not { } folder
            || !WorkingFolder.IsTheSame(Plantoir.Core.Models.Workspace.CoursesDirectory(folder), news.CoursesDirectory)) return false;
        var dialog = new ContentDialog
        {
            Title = BackupSpaceWording.AlertTitle,
            Content = new TextBlock { Text = BackupSpaceWording.AlertMessage(news.InUse, news.Limit), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = BackupSpaceWording.OpenSettingsButton,
            CloseButtonText = BackupSpaceWording.NotNowButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "backupSpaceAlert");
        DialogButtons.EnablePrimary(dialog, true);
        // folder-check: not needed — the answer opens Settings, and acts on no folder read before the dialog.
        ContentDialogResult? answer = await ShowWhenTheSlotIsFree(dialog);
        if (answer == ContentDialogResult.Primary) SettingsWindow.Show(SettingsSection.Backups);
        // A window closed under it is no answer.
        return answer is not null && !_window.IsClosed;
    }

    /// <summary>
    /// What an outside session kept, one line per course (#468), once
    /// nothing more will go: <c>finishTheClaudeSessionToDeleteItsBackup(s)</c>.
    /// </summary>
    private static IEnumerable<string> SessionKeptLines(IReadOnlyList<BackupItem> kept, BackupsOfSessions sessions) =>
        kept.GroupBy(k => k.CourseCode, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (Course: group.First().CourseCode, Count: group.Count(), Assistant: sessions.AssistantNamed(group)))
            .Select(entry => entry.Count == 1
                ? AssistWording.FinishTheClaudeSessionToDeleteItsBackup(entry.Course, entry.Assistant)
                : AssistWording.FinishTheClaudeSessionToDeleteItsBackups(entry.Course, entry.Assistant));

    /// <summary>The words a second assistant window is refused with, turned to this case.</summary>
    private static string KeptBackupAdvice(BackupItem item) =>
        item.Maker is BackupMaker.Assistant a
            ? $"Close the assistant for {item.CourseCode} Section {a.SectionNumber} first if you want to delete it."
            : $"Close the assistant for {item.CourseCode} first if you want to delete it.";

    private void ReconcileCourses()
    {
        ReadWhatOthersHold();
        var byCode = new Dictionary<string, SidebarRow>();
        foreach (var row in _coursesGroup!.Children) byCode[row.Title] = row;

        var desired = new List<SidebarRow>();
        // A course kept for reference lives in its own group (#241).
        foreach (var course in Workspace.FilteredCourses.Where(c => !ReferenceCourse.IsKeptForReference(c)))
        {
            if (!byCode.TryGetValue(course.Code, out var row))
                row = new SidebarRow
                {
                    Title = course.Code,
                    ShowsWholeTitleWhenCutShort = true,
                    Glyph = LibraryGlyph,
                    // The window's own memory decides (row 99); a window
                    // without stored state opens everything.
                    IsExpanded = Workspace.IsCourseExpanded(course.Code),
                    Selection = new SidebarSelection.CourseItem(course.Code),
                    AutomationId = $"sidebar-{course.Code}",
                };
            // Menus are remade every pass so their closures always hold the
            // freshly loaded Course, never a stale pre-reload instance.
            row.Menu = CourseMenu(course);
            string folderHere = Workspace.WorkspacePath ?? "";
            row.PlansStillOpen = PlanShareWatcher.Shared.CourseRowMark(course.DirectoryPath);
            ReconcileSections(row, course);
            // After its sections, whose work it shows while they are folded away.
            row.WorkUnderWay = CourseActivity.WorkUnderWay(folderHere, course.Code, IsZipping(folderHere, course.Code)) ?? SectionsWork(row);
            desired.Add(row);
        }
        ApplyDesiredOrder(_coursesGroup.Children, desired);
    }

    private void ReconcileSections(SidebarRow courseRow, Course course)
    {
        var byTitle = new Dictionary<string, SidebarRow>();
        foreach (var row in courseRow.Children) byTitle[row.Title] = row;

        var desired = new List<SidebarRow>();
        foreach (int number in course.SectionNumbers)
        {
            if (!byTitle.TryGetValue($"Section {number}", out var row))
                row = new SidebarRow
                {
                    Title = $"Section {number}",
                    Glyph = DocumentGlyph,
                    Selection = new SidebarSelection.SectionItem(course.Code, number),
                    AutomationId = $"sidebar-{course.Code}-section{number}",
                    CourseCode = course.Code,
                    SectionNumber = number,
                };
            row.Menu = ReferenceCourse.IsKeptForReference(course) ? ReferenceSectionMenu(course, number) : SectionMenu(course, number);
            // Re-read on EVERY pass, not only when the row is first created —
            // rows are reconciled, not recreated, so an existing row's clock
            // badge would otherwise stay stuck at whatever was true the
            // moment this section was first shown, forever. From the list
            // Windows gave last, never by asking here: that held the window for
            // seconds (#1164). The list is read again off this thread at its
            // own events (TaskScheduling.ReadInTheBackground), and the rows
            // are drawn again when it comes back different.
            row.ScheduledDeploy = Workspace.WorkspacePath is { } scheduledIn
                ? TaskScheduling.NextRunAsLastRead(scheduledIn, course.Code, number)
                : null;
            // Re-read on every pass for the same reason as the clock above, and
            // read rather than remembered: the record is on disk, an overnight
            // run writes it with nothing of ours alive, and the teacher can
            // clear it from inside the section — so anything cached here would
            // be wrong within a click. FAILURES only; a run that worked leaves a
            // notice inside the section and no badge.
            var outcome = Workspace.WorkspacePath is { } recordedIn
                ? ScheduledPublishOutcome.Read(course.Code, number, recordedIn)
                : null;
            row.PublishStopped =
                outcome is { } result && ScheduledPublishOutcome.NeedsAttention(result.Outcome)
                    ? result.When
                    : null;
            row.StoppedDeployFailed = outcome is { } ended && ScheduledPublishOutcome.IsAFailure(ended.Outcome);
            // #734: the section's OWN Problems record has a row — from the
            // store's memory, never the disk; the store reads the files at the
            // moments one can have changed and says so (OnProblemsChanged).
            row.HasProblems = SectionProblems.HasMarker(Workspace.WorkspacePath, course.Code, number);
            row.Happening = WhatIsHappeningTo(course, number);
            desired.Add(row);
        }
        ApplyDesiredOrder(courseRow.Children, desired);
    }

    private void ReconcileArchived()
    {
        if (Workspace.ArchivedItems.Count == 0)
        {
            if (_archivedGroup is not null) { TakeTheHighlightOffWhatLeaves([_archivedGroup]); _roots.Remove(_archivedGroup); _archivedGroup = null; }
            return;
        }
        if (_archivedGroup is null)
        {
            // A place to go looking, not something to step over — closed by
            // default, but a window that had it open gets it back (row 99).
            _archivedGroup = new SidebarRow
            {
                Title = "Archived",
                Glyph = ArchiveGlyph,
                IsExpanded = Workspace.IsShowingArchived,
                AutomationId = "archivedGroup",
            };
            _roots.Add(_archivedGroup);
        }

        var desired = new List<SidebarRow>();
        foreach (ArchivedShelf.Row row in ArchivedRowsNow())
            desired.Add(row is ArchivedShelf.Group group ? ArchivedGroupRow(group, _archivedGroup.Children)
                : ArchivedItemRow(((ArchivedShelf.Single)row).Item, _archivedGroup.Children));
        ApplyDesiredOrder(_archivedGroup.Children, desired);
    }

    /// <summary>One archived course or section, on its own or inside its group; the row in <paramref name="before"/> used again when it still says the same.</summary>
    private SidebarRow ArchivedItemRow(ArchivedItem item, IEnumerable<SidebarRow> before)
    {
        string? foldKey = item.IsCourse ? ArchivedShelf.FoldKey(item) : null;
        SidebarRow row = before.FirstOrDefault(one => one.Archived?.Id == item.Id && one.Title == item.Title && one.Tooltip == item.Subtitle)
            ?? new SidebarRow
            {
                Title = item.Title,
                Glyph = item.IsCourse ? LibraryGlyph : DocumentGlyph,   // same faces as live rows
                Tooltip = item.Subtitle,
                Selection = new SidebarSelection.ArchivedEntry(item.Id),
                Archived = item,
                IsExpanded = foldKey is not null && Workspace.IsCourseExpanded(foldKey),
                FoldKey = foldKey,
                AutomationId = $"archived-{item.Title}",
            };
        row.Menu = ArchivedMenu(item);
        if (item.IsCourse) ReconcileArchivedSections(row, item);
        return row;
    }

    /// <summary>
    /// Morph <paramref name="current"/> into <paramref name="desired"/> with
    /// the smallest moves — surviving rows are never removed and re-added, so
    /// their containers (and expansion state) ride through untouched.
    /// </summary>
    private void ApplyDesiredOrder(ObservableCollection<SidebarRow> current, List<SidebarRow> desired)
    {
        TakeTheHighlightOffWhatLeaves(current.Where(row => !desired.Contains(row)));
        for (int i = current.Count - 1; i >= 0; i--)
            if (!desired.Contains(current[i])) current.RemoveAt(i);
        for (int i = 0; i < desired.Count; i++)
        {
            int at = current.IndexOf(desired[i]);
            if (at == i) continue;
            // Remove+insert, not Move: the TreeView ignores Move on its root
            // collection (seen live: Backups stayed below Archived). The
            // re-created container reads its expansion from the row, which
            // the window's memory keeps truthful, so nothing is lost.
            if (at >= 0)
            {
                TakeTheHighlightOffWhatLeaves([current[at]]);
                current.RemoveAt(at);
            }
            current.Insert(Math.Min(i, current.Count), desired[i]);
        }
    }

    /// <summary>
    /// Open any container that was REALIZED already folded — a brand-new row's
    /// container can surface collapsed without ever raising Collapsed, so the
    /// glitch guard above cannot see it. Here, the rows already drawn, once the
    /// tree has laid out what <see cref="Refresh"/> changed; a row drawn later
    /// is opened as it is drawn (<see cref="Rows_ContainerContentChanging"/>).
    /// Section leaves and what is folded in Archived ask to stay closed and are never
    /// touched.
    /// </summary>
    private void ReassertExpansion() =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_window is null || _window.IsClosed) return;   // loaded before it has its window
            void OpenThoseThatWantToBe(IEnumerable<SidebarRow> rows)
            {
                foreach (var row in rows)
                {
                    OpenIfItWantsToBe(row);
                    OpenThoseThatWantToBe(row.Children);
                }
            }
            OpenThoseThatWantToBe(_roots);
            HighlightTheSelection();
        });

    private void OpenIfItWantsToBe(SidebarRow row)
    {
        // A row that has just folded is opened again, or not, by the judgement in Tree_Collapsed.
        if (_fold.IsNotJudgedYet(row)) return;
        if (row.IsExpanded && Tree.ContainerFromItem(row) is TreeViewItem { IsExpanded: false } container) container.IsExpanded = true;
    }

    /// <summary>The list the tree draws its rows in, once it has one: what announces each row drawn. The TreeView does not.</summary>
    private ListViewBase? _rowsList;

    /// <summary>Subscribes to the tree's list once, however often it is asked.</summary>
    private void ListenForRowsBeingDrawn()
    {
        if (ListInside(Tree) is not { } list || ReferenceEquals(list, _rowsList)) return;
        StopListeningForRows();
        _rowsList = list;
        list.ContainerContentChanging += Rows_ContainerContentChanging;
        ReassertExpansion();   // the rows drawn before anything listened
    }

    private void StopListeningForRows()
    {
        if (_rowsList is not null) _rowsList.ContainerContentChanging -= Rows_ContainerContentChanging;
        _rowsList = null;
    }

    /// <summary>A row has been drawn: opened if it wants to be, and highlighted if it is the selected one. Queued, never done inside the layout.</summary>
    private void Rows_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue) return;
        if ((args.Item as SidebarRow ?? (args.Item as TreeViewNode)?.Content as SidebarRow) is not { } row) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_window.IsClosed) return;
            OpenIfItWantsToBe(row);
            HighlightTheSelection();
            ShowTheChevronOf(row);
        });
    }

    /// <summary>
    /// WinUI gives a row's control to another row as the list scrolls and
    /// folds, and works the chevron out while the control may still hold the
    /// last row's <c>HasUnrealizedChildren</c>: a backup would keep an
    /// archived course's chevron (#1002 d). Said again from the row itself.
    /// </summary>
    private void ShowTheChevronOf(SidebarRow row)
    {
        if (Tree.ContainerFromItem(row) is TreeViewItem container)
            container.GlyphOpacity = row.OpensOnRowsReadThen || row.Children.Count > 0 ? 1 : 0;
    }

    private void RefreshNoMatches()
    {
        bool show = Workspace.ShowsNoFilterMatches;
        NoMatches.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Tree.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        if (show) NoMatchesDetail.Text = $"No course or club matches “{Workspace.FilterText.Trim()}”.";
    }

    private void Tree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not SidebarRow row) return;
        if (row.Selection is { } selection)
        {
            Workspace.Selection = selection;
            return;
        }
        // A heading CLICKED cannot be selected, as on the mac: the highlight
        // goes back to the row that is, once the click is done with. Not from
        // the keyboard, which would then never get past a heading.
        if (Tree.ContainerFromItem(row) is TreeViewItem { FocusState: FocusState.Pointer })
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => HighlightTheSelection(evenFromAHeading: true));
    }

    // ---- Context menus ---------------------------------------------------

    private MenuFlyout CourseMenu(Course course)
    {
        // The mac's order: Obsidian, Add Section, Back Up Now, folder items.
        // Every item selects its row first (#488, mac #457 item 4).
        var row = new SidebarSelection.CourseItem(course.Code);
        var menu = new MenuFlyout();
        var ruled = new List<RuledItem>();
        var obsidian = ObsidianItem(course, null, row);
        menu.Items.Add(obsidian);
        ObsidianNeedsTheFolder(menu, obsidian);
        menu.Items.Add(new MenuFlyoutSeparator());
        // "Rename", no "Course" and no ellipsis: the menu bar's own word (#488, mac #491 item 8).
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.Rename,
            MenuItem("Rename", Glyphs.Edit, Selecting(row, () => _ = OpenRenameCourseDialog(course)))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.AddSection,
            MenuItem("Add Section…", AddSectionGlyph, Selecting(row, () => _ = OpenAddSectionDialog(course)))));
        menu.Items.Add(new MenuFlyoutSeparator());
        // Backing up stays available mid-preview — it only reads (row 106).
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.BackUpNow,
            MenuItem("Back Up Now", RestoreGlyph, SelectingWithoutAsking(row, () => _ = BackUpCourse(course)))));
        // #241: a frozen copy, kept beside the live course. Offered on a live
        // course only; a copy of a frozen copy has no purpose.
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.KeepACopyForReference,
            MenuItem(ReferenceCourse.KeepACopyMenuItem, Glyphs.Star, Selecting(row, () => _ = KeepACopy(course)))));
        // On EVERY course row, a reference course's included: it only reads (#247).
        // It waits for a Rename folder (#1067 W4); the dialog's refusal at the
        // press stays as the backstop.
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.CopyAPage,
            MenuItem(CopyPageWording.Templates["menuItem"], Glyphs.Copy, Selecting(row, () => _ = OpenCopyAPage(course)))));

        var reviseItems = ReviseItems(course, section: null, row, ruled);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(ReviseWith(reviseItems));
        // The staleness lesson from the mac (row 104): menu content is built
        // when the ROW renders, not when the teacher opens it — so what can be
        // used is read the moment the menu opens, never captured earlier, and
        // again while it is open when a rename or a deploy begins or ends
        // (#1067 B). No grey line says why (#1014): a menu holds commands.
        ReadsTheRuleWhileOpen(menu, row, ruled);
        menu.Items.Add(new MenuFlyoutSeparator());
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(course.DirectoryPath)));
        var terminal = MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(course.DirectoryPath)));
        menu.Items.Add(show);
        menu.Items.Add(terminal);
        NeedOnlyTheFolder(menu, show, terminal);
        AddRemoval(menu, row, SubjectMenuRules.Item.RemoveCourse, "Remove Course");
        return menu;
    }

    /// <summary>
    /// Open a Claude Code session already connected to this course's Plantoir
    /// tools. The teacher never sees a command line — everything the
    /// connection needs is written for them and thrown away with the session.
    /// </summary>
    private void ReviseWithClaude(Course course)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        if (RefusedWhileRevised(folder, course)) return;
        if (ClaudeCodeLauncher.Open(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course)))
        {
            NoteAnAssistantWasOpened();
            return;
        }

        _ = ShowError(OutsideDoorWording.ClaudeDidNotOpenTitle, OutsideDoorWording.ClaudeCouldNotStart(course.Code));
    }

    /// <summary>Revise With ▸ Codex…: the second outside door (#210, mac #205).</summary>
    private void ReviseWithCodex(Course course)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        if (RefusedWhileRevised(folder, course)) return;
        if (CodexLauncher.Open(folder, course.Code, course.Configuration.ShownCourseName, unitPlans: UnitPlansToMention(course)))
        {
            NoteAnAssistantWasOpened();
            return;
        }

        _ = ShowError(OutsideDoorWording.CodexDidNotOpenTitle, OutsideDoorWording.CodexCouldNotStart(course.Code));
    }

    /// <summary>
    /// What a Revise door's greeting says about unit planning (#790,
    /// <c>outsideAgents.greetingUnitPlans</c>): the course's plans read at the
    /// click, in the greeting's order for today; nothing for a course kept for
    /// reference.
    /// </summary>
    private static Plantoir.Core.Models.UnitPlans.Reading? UnitPlansToMention(Course course) =>
        Plantoir.Core.Models.UnitPlans.ToMention(course.DirectoryPath, ReferenceCourse.IsKeptForReference(course),
                                                 DateOnly.FromDateTime(DateTime.Now));

    private MenuFlyout BackupMenu(BackupItem item)
    {
        var row = new SidebarSelection.BackupEntry(item.Id);
        var menu = new MenuFlyout();
        var restoreItem = MenuItem("Restore…", RestoreGlyph, Selecting(row, () => ConfirmRestoreBackup(item)));
        menu.Items.Add(restoreItem);
        // Read as the menu opens (row 104's lesson): greyed while a Restore… question is being asked or the course is being zipped.
        // And while a Rename folder of the course is under way (#899 W8b-19b1, the mac's restoreOfABackupWaits).
        ReadsAgainWhileOpen(menu, () => restoreItem.IsEnabled = !RestoreWaits(item.CourseCode) && !RenameHolds(SubjectMenuRules.Row.Backup, item.CourseCode)
            && MaterialsHoldOf(item.CourseCode) == MaterialsHold.None);
        var import = MenuItem(ReferenceImport.ImportForReferenceMenuItem, Glyphs.Library, Selecting(row, () => _ = ImportFromAZip(item.FilePath)));
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(item.FilePath)));
        var delete = MenuItem(BackupDeleteWording.DeleteBackupsCommand(1), Glyphs.Remove, Selecting(row, () => DeleteBackup(item)));
        menu.Items.Add(import);
        menu.Items.Add(show);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(delete);
        NeedOnlyTheFolder(menu, import, show, delete);
        return menu;
    }

    private MenuFlyout SectionMenu(Course course, int number)
    {
        string sectionDir = course.SectionDirectory(number);
        var row = new SidebarSelection.SectionItem(course.Code, number);
        var menu = new MenuFlyout();

        // Revising from the SECTION is the common case: a class is published
        // for one section at a time, and "publish tomorrow's class" is always
        // a question about one. The window opens separately so the section's
        // preview can stay on screen beside the conversation changing it.
        var ruled = new List<RuledItem>();
        var reviseItems = ReviseItems(course, number, row, ruled);
        menu.Items.Add(ReviseWith(reviseItems));
        // The revise group is its own idea; a divider keeps "talk to an
        // assistant" from reading as one list with the actions below it.
        menu.Items.Add(new MenuFlyoutSeparator());

        // Only shown when there is one to cancel. A permanently greyed-out
        // "Remove Scheduled Deploy" on every section would teach teachers to
        // ignore the line, which is the opposite of what it is for.
        // Scheduling without going through the assistant: the same act, and
        // most teachers setting a 6:30 deploy know exactly what they want and
        // should not have to describe it in a sentence first.
        var scheduled = Workspace.WorkspacePath is { } scheduledIn
            ? TaskScheduling.NextRunAsLastRead(scheduledIn, course.Code, number)
            : null;
        if (scheduled is { } when)
        {
            // #525: the same dialog, already holding the time that was set,
            // and the menu bar's own words.
            var change = MenuItem(SubjectMenuLayout.TitleHere(SubjectMenuRules.Item.ChangeDeployTime, course.Configuration.ClassNoun)!, Glyphs.Clock,
                                  Selecting(row, () => AskWhenToDeploy(course, number, existing: when)));
            var remove = MenuItem(ScheduledDeployRemovalWording.MenuItem, Glyphs.Remove,
                                  Selecting(row, () => RemoveScheduledDeploy(course, number)));
            menu.Items.Add(change);
            menu.Items.Add(remove);
            NeedOnlyTheFolder(menu, change, remove);
        }
        else
        {
            var schedule = MenuItem("Schedule Deploy…", Glyphs.Clock,
                                    Selecting(row, () => AskWhenToDeploy(course, number, existing: SetForNow(course, number))));
            menu.Items.Add(schedule);
            NeedOnlyTheFolder(menu, schedule);
        }

        // #1067 W3: the two below wait together, while a Rename folder of the
        // course runs or the course deploys. #1067 A: in the Mac's order
        // (Russell, 2026-12-12): Get Ready, then the links checklist.

        // Get Ready for the Start of the Year (#355, mac #96); Edit ▸ Undo
        // takes it back (#949 E10).
        var getReadyItem = MenuItem(Plantoir.Core.Assist.StartOfYearWording.MenuItem, "\uE787",
                                    Selecting(row, () => _ = OpenStartOfYear(course, number)));
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.GetReadyForTheStartOfTheYear, getReadyItem));
        // The links checklist on demand (#392, linksChecklist.offeredWhen.onDemand):
        // whenever an offer exists, so Not Now is not a one-way door.
        if (Plantoir.Core.Assist.LinksChecklistShowing.Offer(course, number) is not null)
        {
            var linksItem = MenuItem(Plantoir.Core.Assist.LinksChecklistWording.MenuItem, Glyphs.Star,
                                     Selecting(row, () => _ = OpenLinksChecklist(course, number)));
            menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.PublishPagesLinksLeadTo, linksItem));
        }

        menu.Items.Add(new MenuFlyoutSeparator());

        // Four of the assistant's functions (#489, the mac's #457 batch B),
        // selecting the row first and then meeting the menu bar's own check at
        // the click (MainWindow.RunSectionVerbFromARow). Offered by that same
        // rule for THIS row, read as the menu opens (#1152): not while the
        // course is being deployed, by any program, nor during a folder rename
        // (ruling 209.18), among its other reasons.
        void AddFunction(SubjectMenuRules.Item item, string title, string glyph) =>
            menu.Items.Add(Ruled(ruled, item, MenuItem(title, glyph, Selecting(row, () => _window.RunSectionVerbFromARow(item, row), item))));
        AddFunction(SubjectMenuRules.Item.PublishPages, "Publish Pages…", "\uE8A7");
        AddFunction(SubjectMenuRules.Item.HidePages, "Hide Pages…", "\uED1A");
        // Titled as the menu bar titles them: Publish Meeting for a Date… and
        // Add Meeting… in a club (#1027).
        var noun = course.Configuration.ClassNoun;
        AddFunction(SubjectMenuRules.Item.PublishClassForADate, SubjectMenuLayout.TitleHere(SubjectMenuRules.Item.PublishClassForADate, noun)!, "\uE787");
        // #927: Add Class… in the place Add Next Class had (ruled 2026-11-13
        // on #897), opening the menu bar's dialog; its ways are not items here.
        AddFunction(SubjectMenuRules.Item.AddClass, SubjectMenuLayout.TitleHere(SubjectMenuRules.Item.AddClass, noun)!, "");
        menu.Items.Add(new MenuFlyoutSeparator());

        // The vault is the COURSE folder even for a section — the section is
        // a subfolder within it, and Obsidian reveals the SECTION's folder.
        var obsidian = ObsidianItem(course, number, row);
        menu.Items.Add(obsidian);
        ObsidianNeedsTheFolder(menu, obsidian);
        AddDeployedFolderItems(menu, course, number, row);
        menu.Items.Add(new MenuFlyoutSeparator());
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(sectionDir)));
        var terminal = MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(sectionDir)));
        menu.Items.Add(show);
        menu.Items.Add(terminal);
        NeedOnlyTheFolder(menu, show, terminal);
        AddRemoval(menu, row, SubjectMenuRules.Item.RemoveSection, "Remove Section");

        // Read when the menu OPENS, never captured at render — the staleness
        // lesson from row 104, which cost a live debugging session; and again
        // while it is open when a rename or a deploy begins or ends (#1067 B).
        ReadsTheRuleWhileOpen(menu, row, ruled);
        return menu;
    }

    /// <summary>
    /// For the marketing pictures only (<c>--stage-scene schedule-sheet</c>):
    /// the Schedule a Deploy sheet for a section, exactly as the menu opens it.
    /// The scene never presses Schedule, so nothing is scheduled.
    /// </summary>
    public void OpenScheduleSheetForCapture(Course course, int section) => AskWhenToDeploy(course, section, null);

    /// <summary>A warning's triangle is drawn on a row: the one orange (<see cref="StatusColour.WearOnARow"/>).</summary>
    private void WarningTriangle_Loaded(object sender, RoutedEventArgs e) => StatusColour.WearOnARow((FontIcon)sender, StatusKind.Warning);

    /// <summary>A failed deploy's circle is drawn on a row: the one red, by the same rule.</summary>
    private void FailureCircle_Loaded(object sender, RoutedEventArgs e) => StatusColour.WearOnARow((PathIcon)sender, StatusKind.Blocking);

    /// <summary>
    /// Ask when to deploy, and set it — both for a brand-new schedule and
    /// for changing an existing one, since <see cref="TaskScheduling.Schedule"/>
    /// already replaces by name (there is at most one per section by
    /// construction, see <see cref="TaskScheduling.NameFor"/>), so "modify"
    /// needs no backend of its own: it is this same dialog, pre-filled with
    /// the time already set, calling the same Schedule.
    ///
    /// Defaults to half past six tomorrow morning for a brand-new schedule
    /// (<paramref name="existing"/> is null) — the site live before the
    /// students are, without the teacher being at their desk. When
    /// <paramref name="existing"/> is given, the pickers open on that time
    /// instead, so changing a 6:30 deploy to 7:00 does not mean re-entering
    /// tomorrow's date from scratch. Everything the computer must be doing
    /// at that moment is stated in the dialog rather than discovered at
    /// 6:31, either way.
    /// </summary>
    private async void AskWhenToDeploy(Course windowCourse, int number, DateTime? existing)
    {
        // Which folder this confirmation belongs to, taken BEFORE it goes up.
        string? askedIn = Workspace.WorkspacePath;
        // Never while a Rename folder of the course is under way (#899 W8b-19a2).
        if (askedIn is not null && CourseActivity.FolderRenameRefusal(askedIn, windowCourse.Code) is { } renaming)
        {
            await ShowError(AlertTitles.NotScheduled, renaming);
            return;
        }
        // The sheet works from the SAVED settings (#357 / mac #335): what it
        // shows, what it refuses and what it sets. Unreadable: refuse.
        if (SavedSettings.Read(windowCourse) is not { } course)
        {
            await ShowError(AlertTitles.NotScheduled, SavedSettings.CouldNotBeReadToDeploy(windowCourse.Code));
            return;
        }
        var initial = existing ?? DateTime.Today.AddDays(1).AddHours(6).AddMinutes(30);

        var day = new CalendarDatePicker
        {
            Date = initial,
            MinDate = DateTimeOffset.Now.Date,
            PlaceholderText = "Pick a day",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var time = new TimePicker
        {
            Time = initial.TimeOfDay,
            ClockIdentifier = "12HourClock",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        // WinUI's template stops the box inside a TimePicker (FlyoutButton) at
        // 456 wide, short of the day above it; the two line up (ruling 257.2).
        // Apple's HIG, Layout: "People assume that aligned items are related to
        // each other". Set on the box itself: the template reads its 456 as a
        // StaticResource, which a resource set on this picker does not change.
        time.Loaded += (_, _) =>
        {
            time.ApplyTemplate();
            if (RefusedEntry.Part<Button>(time, "FlyoutButton") is { } box) box.MaxWidth = double.PositiveInfinity;
        };
        var warning = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        // The mac's order: the day and the time first, then why it cannot be
        // scheduled, then what it costs, then the facts, which scroll. A
        // ContentDialog cuts off what does not fit, so only the facts may give way.
        Border facts = FactsQuestionDialog.TheFacts(ScheduledDeploy.DialogRows(course.Configuration), "scheduleDeploy");
        facts.Margin = new Thickness(0, 0, 12, 0);   // clear of the scroll bar
        // Tab reaches the facts, so the arrow keys can scroll them.
        var factsScroller = new ScrollViewer { Content = facts, IsTabStop = true };
        AutomationProperties.SetAutomationId(factsScroller, "scheduleDeployFacts");

        AutomationProperties.SetAutomationId(day, "scheduleDeployDay");
        AutomationProperties.SetAutomationId(time, "scheduleDeployTime");
        AutomationProperties.SetAutomationId(warning, "scheduleDeployWarning");
        var body = new StackPanel { Spacing = 12 };
        // One label over the day and the time, as the mac's picker has; the
        // time says it too, since the label stands over the day.
        body.Children.Add(FormBuilders.LabeledRow(ScheduledDeploy.DeployAtLabel, day));
        AutomationProperties.SetName(time, ScheduledDeploy.DeployAtLabel);
        body.Children.Add(time);
        // The circle is there only while the line says the time has passed.
        body.Children.Add(StatusColour.WithItsMarkWhenItFailed(warning));
        // #739 (the mac's #668): a deploy that happens on its own is the
        // easiest one to forget the cost of, so the SAVED settings' Netlify
        // destination says so here.
        if (PublishingDestinations.ScheduleNote(course.Configuration) is { } netlifyNote)
        {
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = netlifyNote, Opacity = 0.8 };
            AutomationProperties.SetAutomationId(note, "netlifyScheduleNote");
            body.Children.Add(note);
        }
        body.Children.Add(factsScroller);

        var dialog = new ContentDialog
        {
            Title = ScheduledDeploy.DialogTitle(course.Code, number),
            // Scrolls whole only when the facts have given all they can, as with
            // Windows' largest text in the smallest window: nothing is out of reach.
            Content = new ScrollViewer { Content = body },
            PrimaryButtonText = "Schedule",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        // Named as the dialog is: each row is read out itself, label and value.
        AutomationProperties.SetName(factsScroller, (string)dialog.Title);
        DialogHelp.Give(dialog, DialogHelpPages.ScheduleDeploy);
        DialogScroller.KeepTheRestOnScreen(dialog, body, factsScroller);

        // Checked as they choose, not after they commit — and the SAME check
        // the assistant makes, so neither door is the lenient one.
        void Recheck()
        {
            var chosen = Chosen();
            DateTime now = DateTime.Now;
            string? problem = chosen is null
                ? "Pick a day."
                : ScheduledDeploy.Problem(course, number, chosen.Value, now, Workspace.Settings.CloudflareAccountId,
                                          DeployTokenStates.Shared.Tokens);
            // #261: what this replaces, said before anything is written — read
            // by task name across the computer, never through a folder filter.
            string? replaces = problem is null && chosen is { } at && Workspace.WorkspacePath is { } here &&
                               TaskScheduling.MomentItWouldReplace(here, course.Code, number, at, DateTime.Now) is { } was
                ? AssistWording.ScheduleReplaces(was.ToString("dddd d MMMM, h:mm tt"))
                : null;
            // Why it cannot be scheduled YET is a waiting line, grey with no mark;
            // a time that has passed is red after the circle (rulings 286.2 and
            // 287.2). What it replaces is a caution.
            if (problem is null) StatusColour.SayOrHide(warning, replaces, StatusKind.Warning);
            else
            {
                if (chosen is { } picked && ScheduledDeploy.TimeHasPassed(course, picked, now)) StatusColour.SayItFailed(warning, problem);
                else StatusColour.SayWhyItWaits(warning, problem);
                warning.Visibility = Visibility.Visible;
            }
            // A token's answer can grey Schedule while it has the keyboard; Enter does nothing on the facts.
            if (problem is not null) DialogButtons.MoveTheKeyboardOffPrimary(dialog, factsScroller);
            DialogButtons.EnablePrimary(dialog, problem is null);
        }

        DateTime? Chosen() => day.Date is { } picked
            ? picked.Date.Add(time.Time)
            : null;

        day.DateChanged += (_, _) => Recheck();
        time.TimeChanged += (_, _) => Recheck();
        Recheck();
        // The token store, asked as the sheet opens and not waited for (#1129):
        // Schedule greys when it answers that a token is missing.
        void RecheckWhenATokenChanges() => DispatcherQueue.TryEnqueue(Recheck);
        DeployTokenStates.Shared.Changed += RecheckWhenATokenChanges;
        if (askedIn is not null && DeployTokenStates.ServicesOf(course.Configuration.AllDeployDestinations) is { Count: > 0 } services)
            _ = Task.Run(() => DeployTokenStates.Shared.ReadAsync(askedIn, services));

        ContentDialogResult? answer;
        try { answer = await ShowDialogSafelyAsync(dialog); }
        finally { DeployTokenStates.Shared.Changed -= RecheckWhenATokenChanges; }
        if (answer != ContentDialogResult.Primary) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (Chosen() is not { } when) return;

        if (Workspace.WorkspacePath is not { } folder) return;
        if (SavedSettings.Read(windowCourse) is { } savedAtThePress) course = savedAtThePress;   // again at the press
        // Where it goes and the Account ID are read when it RUNS (#347); the
        // destinations handed over here are only what the teacher was told.
        // One step through the door (#949 S6, ruling 23), made by the sheet.
        string? failure;
        try
        {
            failure = TaskScheduling.ScheduleDeployAsAStep(folder, course.Code, number, when,
                                                           course.Configuration.AllDeployDestinations, madeBy: "sheet",
                                                           actionKey: existing is null ? TaskScheduling.SetActionKey : TaskScheduling.ChangeActionKey);
        }
        catch (DeployLaterRefusedForAnotherChangeException another) { failure = another.Message; }
        if (failure is not null)
        {
            await ShowError(AlertTitles.NotScheduled, failure);
            return;
        }
        Refresh();   // the clock appears
    }

    /// <summary>
    /// When the section's deploy is set for, asked of Windows at a click on
    /// Schedule Deploy: the menu was drawn from the list Windows gave last, and
    /// a deploy set since must be shown, not silently replaced. Never asked
    /// while rows or menus are drawn.
    /// </summary>
    private DateTime? SetForNow(Course course, int number) =>
        Workspace.WorkspacePath is { } folder ? TaskScheduling.NextRun(folder, course.Code, number) : null;

    /// <summary>
    /// Take away a section's scheduled deploy, with no question first
    /// (Round 37 number 9, Russell 2026-12-17): it is one step on the Undo
    /// list, so Edit > Undo sets it again. Apple's HIG, Alerts: "Avoid
    /// displaying alerts for common, undoable actions, even when they're
    /// destructive."
    /// </summary>
    private async void RemoveScheduledDeploy(Course course, int number)
    {
        if (Workspace.WorkspacePath is not { } cancelIn
            || TaskScheduling.For(cancelIn, course.Code, number) is null)
        {
            Refresh();   // gone already — the clock goes with it
            return;
        }
        // One step through the door (#949 S6, ruling 23), made by the menu.
        string? problem;
        try
        {
            // Round 38 number 5: Task Scheduler's refusal or the Undo list's, each in its own words.
            problem = TaskScheduling.CancelScheduledDeployAsAStep(cancelIn, course.Code, number, madeBy: "menu", out bool byTaskScheduler);
            if (problem is not null) problem = TaskScheduling.RemovalRefusedSentence(problem, byTaskScheduler);
        }
        catch (DeployLaterRefusedForAnotherChangeException another) { problem = another.Message; }
        if (problem is not null)
        {
            await ShowError(AlertTitles.NotCancelled, problem);
            return;
        }
        // Redraw so the clock goes with it.
        Refresh();
    }

    /// <summary>
    /// Open the built-in assistant on one section, in its own window.
    ///
    /// Separate from <see cref="ReviseWithClaude"/>, which hands the same
    /// tools to Claude Code in a terminal. Both drive <c>plantoir-mcp</c>, so
    /// they behave alike; this one asks nothing of the teacher beyond
    /// Plantoir itself, and runs on their own computer.
    /// </summary>
    private void ReviseWithAi(Course course, int number)
    {
        if (Workspace.WorkspacePath is not { } folder) return;

        // A second session on the same course would have both of them writing
        // into one output folder. The menu says so too; this is the guarantee,
        // since a session can start between the menu opening and the click.
        // Deliberately NOT a check for previews or deploys — those can happily
        // run alongside a conversation, and only a build is exclusive.
        if (RefusedWhileRevised(folder, course)) return;

        new AssistWindow(folder, course, number, _window).Activate();
        NoteAnAssistantWasOpened();
    }

    /// <summary>An assistant was opened from Revise With, whichever it is and wherever the menu: its tip's feature was used (#851).</summary>
    private static void NoteAnAssistantWasOpened() => App.Tips.Used("revisePagesWithAnAssistant");

    /// <summary>Where the sidebar's tip points (#851): the button that adds a course, at its foot.</summary>
    internal IEnumerable<TipPlace> TipPlaces()
    {
        yield return TipPlace.At("newToPlantoir", AddCourseButton, placement: TeachingTipPlacementMode.Top);
    }

    /// <summary>
    /// The click-time half of the hold (#468): a door, or the local window,
    /// refused while any assistant holds the course — since a session can
    /// start between the menu opening and the click. The words are
    /// <see cref="OutsideDoorWording.RefusedWhileRevised"/>'s, which the
    /// Problems tab's Fix with… buttons make too (#736).
    /// </summary>
    private bool RefusedWhileRevised(string folder, Course course)
    {
        if (OutsideDoorWording.RefusedWhileRevised(folder, course.Code) is not { } refusal) return false;
        _ = ShowError(refusal.Title, refusal.Message);
        return true;
    }

    private MenuFlyout ArchivedMenu(ArchivedItem item)
    {
        var row = new SidebarSelection.ArchivedEntry(item.Id);
        var menu = new MenuFlyout();
        var restoreItem = MenuItem("Restore", RestoreGlyph, Selecting(row, () => RestoreArchived(item)));
        menu.Items.Add(restoreItem);
        // Read as the menu opens: greyed while a Rename folder of the course
        // is under way (#899 W8b-19b1, the mac's restoreFromArchivedWaits), and
        // for a section whose course is not in the sidebar (#1162).
        ReadsAgainWhileOpen(menu, () => restoreItem.IsEnabled = !RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode)
            && !RestoreWaits(item.CourseCode)
            && MaterialsHolds.OnRestoring(item, Workspace.Courses) == MaterialsHold.None
            && !CourseActivity.ASectionWithoutItsCourse(item, Workspace.Courses));
        // A section's archive holds no course.
        if (item.SectionNumber is null)
        {
            var import = MenuItem(ReferenceImport.ImportForReferenceMenuItem, Glyphs.Library, Selecting(row, () => _ = ImportFromAZip(item.FilePath)));
            menu.Items.Add(import);
            NeedOnlyTheFolder(menu, import);
        }
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(item.FilePath)));
        var delete = MenuItem(BackupDeleteWording.DeleteArchiveTitle, Glyphs.Remove, Selecting(row, () => DeleteArchive(item)));
        menu.Items.Add(show);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(delete);
        NeedOnlyTheFolder(menu, show);
        ReadsAgainWhileOpen(menu, () => delete.IsEnabled = !DeleteArchiveWaits(item));
        return menu;
    }

    /// <summary>
    /// Whether Delete Archive is grey, at every door: the working folder's
    /// drive is not connected, or the archive's course is being restored, in
    /// any window, which reads the archive (#1257; <c>subjectMenus</c>,
    /// <c>restoring</c>; the mac's <c>deleteArchiveWaits</c>).
    /// </summary>
    internal bool DeleteArchiveWaits(ArchivedItem item) =>
        !TheFoldersDriveIsThere
        || (Workspace.WorkspacePath is { } folder && CourseActivity.CourseIsBeingRestored(folder, item.CourseCode));

    /// <summary>Open in Obsidian on a row: the one route (<see cref="OpenInObsidian"/>), after selecting the row.</summary>
    private MenuFlyoutItem ObsidianItem(Course course, int? section, SidebarSelection row)
    {
        var item = MenuItem("Open in Obsidian", ObsidianGlyph, Selecting(row, () => _ = OpenInObsidian(course, section)));
        item.IsEnabled = FolderActions.ObsidianIsInstalled;
        return item;
    }

    private static MenuFlyoutItem MenuItem(string text, string glyph, Action action, string? fontFamily = null)
    {
        var item = new MenuFlyoutItem { Text = text };
        if (glyph.Length > 0)
        {
            var icon = new FontIcon { Glyph = glyph };
            // Only the sparkle needs this; everything else inherits the icon font.
            if (fontFamily is not null) icon.FontFamily = new FontFamily(fontFamily);
            item.Icon = icon;
        }
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>
    /// The row's Revise items under one Revise With ▸, titled as the menu
    /// bar's (Claude…, Codex…, Local AI Assistant…) — one name per command
    /// (#491 item 8; the mac at the cost of one level, Russell: yes).
    /// </summary>
    private static MenuFlyoutSubItem ReviseWith(List<MenuFlyoutItem> items)
    {
        var sub = new MenuFlyoutSubItem { Text = "Revise With", Icon = new FontIcon { Glyph = Glyphs.Star } };
        foreach (var item in items) sub.Items.Add(item);
        // Last on every live course's rows, after a divider, whatever this PC has (#903).
        if (items.Count > 0) sub.Items.Add(new MenuFlyoutSeparator());
        var setUp = MenuItem(Plantoir.Core.Models.SetUp.AssistantSetUpWording.MenuItem, "", MainWindow.SetUpAnAssistant);
        AutomationProperties.SetAutomationId(setUp, SetUpAnAssistantInARow);
        sub.Items.Add(setUp);
        return sub;
    }

    /// <summary>
    /// The two ways to revise, built once for both the course menu and every
    /// section menu.
    ///
    /// Built in one place because they were drifting apart the moment there
    /// were two of them: the course offered Claude and the section offered the
    /// built-in assistant, so which help a teacher could reach depended on
    /// which row they happened to right-click. Both belong in both.
    ///
    /// <paramref name="section"/> is null on a course menu. Claude Code is
    /// locked to the COURSE either way — its session covers every section —
    /// so the section only changes which one the built-in assistant opens on.
    /// Only another assistant on the course stands in their way (the rule's
    /// <c>reviseBlocked</c>): a preview running is what the teacher is reading
    /// while they decide what to ask for.
    /// </summary>
    private List<MenuFlyoutItem> ReviseItems(Course course, int? section, SidebarSelection row, List<RuledItem> ruled)
    {
        var items = new List<MenuFlyoutItem>();

        // Offered only when Claude Code and the tools it drives are both
        // present. A teacher who has neither should not be shown a door that
        // opens onto an error about something they have never heard of.
        if (ClaudeCodeLauncher.IsAvailable)
            items.Add(Ruled(ruled, section is null ? SubjectMenuRules.Item.CourseReviseWithClaude : SubjectMenuRules.Item.SectionReviseWithClaude,
                MenuItem(ClaudeCodeLauncher.MenuItemTitle, Glyphs.Star, Selecting(row, () => ReviseWithClaude(course)))));

        // Hidden independently when Codex is not installed (#210). A row's
        // context menu still HIDES a missing assistant after #990, where the
        // menu bar dims it: outsideAgents.hiddenInContextMenusWhenNotInstalled
        // (HIG, Context menus: "Hide unavailable menu items, don't dim them").
        if (CodexLauncher.IsAvailable)
            items.Add(Ruled(ruled, section is null ? SubjectMenuRules.Item.CourseReviseWithCodex : SubjectMenuRules.Item.SectionReviseWithCodex,
                MenuItem(CodexLauncher.MenuItemTitle, Glyphs.Star, Selecting(row, () => ReviseWithCodex(course)))));

        // Whether it is installed, as last looked at off this thread:
        // CopilotLauncher.IsAvailable reads a signature, which a menu being
        // built must not wait for (#884).
        if (OutsideAssistantPresence.CopilotIsInstalled)
            items.Add(Ruled(ruled, section is null ? SubjectMenuRules.Item.CourseReviseWithCopilot : SubjectMenuRules.Item.SectionReviseWithCopilot,
                MenuItem(CopilotLauncher.MenuItemTitle, Glyphs.Star, Selecting(row, () => _ = ReviseWithCopilot(course)))));

        // "Local" is the word doing the work: it is what separates this from
        // the Claude item above, and it is the privacy promise in one word.
        // SECTION rows only since #488: the local assistant works per section,
        // and subjectMenus greys courseReviseWithLocalAssistant on a course
        // row; a context menu HIDES what does not apply. The course row's old
        // item opened section 1 without saying so. Not a teacher's only route:
        // every section row still offers it, and so does Section > Revise With
        // > Local AI Assistant… in the menu bar.
        if (section is int number)
            items.Add(Ruled(ruled, SubjectMenuRules.Item.SectionReviseWithLocalAssistant,
                MenuItem(MainWindow.LocalAssistantMenuItemTitle, Glyphs.Star, Selecting(row, () => ReviseWithAi(course, number)))));

        return items;
    }

    // ---- Footer actions --------------------------------------------------

    private void Add_Click(object sender, RoutedEventArgs e) => _window.WhenTheFolderIsThere(() => _ = OpenNewCourseWizard());

    /// <summary>
    /// The − button runs Remove Course, Remove Section or Remove Group through the menu
    /// bar's guard (#491 item 5): greyed where the item is, so on a section of
    /// a course kept for reference it does nothing — it used to remove the
    /// whole course there. A backup or an archive is never −'s to delete.
    /// </summary>
    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (RowInTheList(Workspace.Selection) is null) return;
        var kind = SidebarDeleteKey.RowOf(Workspace.Selection, isTheBackupsGroup: false);
        if (SidebarDeleteKey.MinusButtonItem(kind) is { } item) _window.RunFromTheSidebar(item, _window.RowToActOn);
    }

    /// <summary>Remove Course — from the menu bar, the row's menu, the − button and the Delete key alike.</summary>
    internal Task RemoveCourse(Course course) => Remove(course, null);

    /// <summary>Remove Section — from the menu bar, the row's menu, the − button and the Delete key alike.</summary>
    internal Task RemoveSection(Course course, int section) => Remove(course, section);

    /// <summary>
    /// Remove a course, or one of its sections, at once (#1002, Round 42
    /// number 3): it goes to Archived and Edit ▸ Undo takes it back. The
    /// footer's minus button, the Delete key, the rows' menus and the menu bar
    /// (#488, #491) all come here. A whole course open in Obsidian is still
    /// asked about first (#1092).
    /// </summary>
    private async Task Remove(Course course, int? sectionNumber)
    {
        // Which folder this removal belongs to, taken BEFORE any question.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        // Being copied or removed already: its commands are greyed, and this stands for a press that came first.
        if (IsZipping(askedIn, course.Code)) return;

        // A reference course's section is never removed on its own
        // (interface.whatIsWithheld: "Remove Section N (removing the whole
        // course stays)"). Every route greys Remove Section there; this guards
        // a caller that skipped the rule. Until #491 the − button turned a
        // section's removal into the WHOLE course's here, silently.
        if (sectionNumber is not null && ReferenceCourse.IsKeptForReference(course)) return;

        // Never while a Rename folder of the course is under way, in any
        // window: refused at the click (#899 W8b-19a2).
        if (CourseActivity.FolderRenameRefusal(askedIn, course.Code) is { } renaming)
        {
            await ShowError(BackupProblemTitle.Removing(course.Code), renaming);
            return;
        }
        // Nor beside a whole-course change outside Undo (#1070).
        if (CourseArchiver.RemovalWaits(askedIn, course.Code, sectionNumber) is { } changing)
        {
            await ShowError(BackupProblemTitle.Removing(course.Code), changing);
            return;
        }

        var removal = CourseRemoval.Of(course, sectionNumber);
        string coursesDirectory = Plantoir.Core.Models.Workspace.CoursesDirectory(askedIn);

        // #949 E3f, #1092 (Round 37 number 10): a whole course open in
        // Obsidian (the only section's removal included) is asked about; on
        // yes Obsidian is quit and nothing is written, the archive included,
        // until it has gone. Its question names the deploys set for later
        // (Round 38 number 2), asked of the scheduler, so a section removed
        // earlier that left one behind is named too.
        IReadOnlyList<string> openVaults = ObsidianFigureAddOnsOffer.VaultsOpen(FolderActions.ObsidianIsRunning, FolderActions.ReadObsidianRegistry());
        if (removal.SectionNumber is null && RemoveCourseObsidianQuestion.Asks(course.DirectoryPath, openVaults))
        {
            var scheduled = ScheduledDeployRemoval.ScheduledSections(askedIn, course.Code);
            string? scheduledSentence = scheduled.Count > 0 ? ScheduledDeployRemoval.ConfirmationCourseRemoved(course.Code, scheduled) : null;
            var obsidianDialog = new ContentDialog
            {
                Title = RemoveCourseObsidianQuestion.TitleText(course.Code),
                Content = FormBuilders.DialogExplanation(RemoveCourseObsidianQuestion.QuestionText(scheduledSentence)),
                PrimaryButtonText = RemoveCourseObsidianQuestion.ButtonText,
                CloseButtonText = "Cancel",
            };
            // The mac keeps its role .destructive: no default, the focus on Cancel, Escape is Cancel (#979).
            DialogButtons.AskWithNoDefault(obsidianDialog);
            IReadOnlyList<int> stoppedWithIt = [];
            try
            {
                RemoveCourseObsidianQuestion.Ended ended = await RemoveCourseObsidianQuestion.AskThenRemoveAsync(
                    course.DirectoryPath, openVaults, course.Code,
                    ask: async () => await ShowDialogSafelyAsync(obsidianDialog) == ContentDialogResult.Primary,
                    quit: () => FolderActions.QuitObsidianAndWait(),
                    stillRunning: () => FolderActions.ObsidianIsRunning,
                    reopen: FolderActions.ReopenVaults,
                    stillHere: () => !TheFolderMovedUnderThisConfirmation(askedIn),
                    remove: async () => stoppedWithIt = await RunTheRemoval(removal, course, coursesDirectory, askedIn),
                    trail: line => ActivityTrail.Note(ActivityTrail.Event.RemovalBlocked, line));
                if (ended == RemoveCourseObsidianQuestion.Ended.ObsidianDidNotClose)
                {
                    await ShowError(RemoveCourseObsidianQuestion.DidNotCloseTitle, RemoveCourseObsidianQuestion.DidNotCloseText);
                    return;
                }
                if (ended != RemoveCourseObsidianQuestion.Ended.Removed || TheFolderMovedUnderThisConfirmation(askedIn)) return;
                ShowRemoved(removal, course, stoppedWithIt);
            }
            catch (MaterialsNotCopiedException stopped) { await SayTheRemovalStopped(stopped); }
            catch (Exception error)
            {
                await ShowError(BackupProblemTitle.Removing(course.Code), error.Message);
            }
            return;
        }

        try
        {
            IReadOnlyList<int> deploysTurnedOff = await RunTheRemoval(removal, course, coursesDirectory, askedIn);
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            ShowRemoved(removal, course, deploysTurnedOff);
        }
        catch (MaterialsNotCopiedException stopped) { await SayTheRemovalStopped(stopped); }
        catch (Exception error)
        {
            await ShowError(BackupProblemTitle.Removing(course.Code), error.Message);
        }

        async Task SayTheRemovalStopped(MaterialsNotCopiedException stopped)
        {
            if (await AskToTryAgainAfterTheMaterials(stopped, MaterialsNotCopiedException.NotRemovedTitle(ReferenceCourse.ShownCode(course)), askedIn!))
                await Remove(course, sectionNumber);
        }
    }

    /// <summary>
    /// Archives and takes out what the teacher asked to remove. A whole course
    /// goes off the window's thread, since its zip holds its materials too
    /// (#1257), and is marked meanwhile as Back Up Now marks it
    /// (<see cref="BackUpCourse"/>). A section carries none and is quick, and
    /// its removal changes the settings of the course on show, so it stays here.
    /// </summary>
    private async Task<IReadOnlyList<int>> RunTheRemoval(CourseRemoval removal, Course course, string coursesDirectory, string askedIn)
    {
        if (removal.SectionNumber is not null) return removal.Run(course, coursesDirectory);
        string zipKey = ZipKey(askedIn, course.Code);
        try
        {
            lock (_zipping) _zipping.Add(zipKey);
            CopyMarkChanged?.Invoke();
            _window.ApplyMenuEnablement();
            return await Task.Run(() => removal.Run(course, coursesDirectory));
        }
        finally
        {
            lock (_zipping) _zipping.Remove(zipKey);
            CopyMarkChanged?.Invoke();
            _window.ApplyMenuEnablement();
        }
    }

    /// <summary>
    /// Says that a change stopped with nothing changed, because the course's
    /// materials could not be copied (#1257; <c>backups.materials.wording.notCopied</c>),
    /// with Cancel and Try Again. True when the caller is to do the same again.
    /// A folder found only now to hold the courses says nothing: the look
    /// greys the command, and the reason shows in place.
    /// </summary>
    private async Task<bool> AskToTryAgainAfterTheMaterials(MaterialsNotCopiedException stopped, string title, string askedIn)
    {
        MaterialsHolds.LookAtAll(Workspace.Courses, Workspace.ArchivedItems);
        if (stopped.Why == MaterialsNotCopiedException.Cause.HoldsTheCourses) return false;
        return await AskToTryAgain(title, string.Join("\n\n", stopped.Paragraphs), "Cancel") && !TheFolderMovedUnderThisConfirmation(askedIn);
    }

    /// <summary>What the window shows once a removal has gone in: the row gone, and a band when it turned off a deploy set for later.</summary>
    private void ShowRemoved(CourseRemoval removal, Course course, IReadOnlyList<int> deploysTurnedOff)
    {
        Workspace.NoteRemoved(removal, ReferenceCourse.ShownCode(course), deploysTurnedOff);
        Workspace.Reload();
        _window.ApplyState();
    }

    /// <summary>Copy a Page from This Course… (#247): the dialog does the rest.</summary>
    private async Task OpenCopyAPage(Course course)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        await CopyAPageDialog.ShowAsync(course, Workspace.Courses, folder, _window, ShowDialogSafelyAsync);
        // The dialog acted on the folder it was handed; only redraw this one if it still shows it.
        if (TheFolderMovedUnderThisConfirmation(folder)) return;
        Workspace.Reload();
        _window.ApplyState();
    }

    // ---- Backups (row 106) -------------------------------------------------

    /// <summary>Zip the whole course, leave it untouched, show it in Backups.</summary>
    private async Task BackUpCourse(Course course)
    {
        // Which folder this backup belongs to: File > Open Recent stays live while it zips.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        string when;
        try
        {
            // Off the UI thread (ruling 10): zipping takes seconds, and a backup
            // landing in the same second waits up to a second for the next (#187).
            string courses = Plantoir.Core.Models.Workspace.CoursesDirectory(askedIn);
            // Marked while it zips, so Back Up Now and Remove Course grey in
            // the menu bar meanwhile (subjectMenus.situationKeys.copying, #488).
            string zipKey = ZipKey(askedIn, course.Code);
            string zipPath;
            try
            {
                lock (_zipping) _zipping.Add(zipKey);
                CopyMarkChanged?.Invoke();
                _window.ApplyMenuEnablement();
                zipPath = await Task.Run(() => CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
            }
            finally
            {
                lock (_zipping) _zipping.Remove(zipKey);
                CopyMarkChanged?.Invoke();
                _window.ApplyMenuEnablement();
            }
            when = BackupItem.From(zipPath, course.Code)?.WhenDescription ?? "just now";
        }
        catch (MaterialsNotCopiedException stopped)
        {
            CourseArchiver.NoteAFailedBackUpNow(course.Code, stopped);
            if (await AskToTryAgainAfterTheMaterials(stopped, MaterialsNotCopiedException.NotBackedUpTitle(ReferenceCourse.ShownCode(course)), askedIn))
                await BackUpCourse(course);
            return;
        }
        catch (Exception error)
        {
            // A plain failure says Russell's approved pair, any other its own sentence under "Could not back up
            // {CODE}"; the system's words go to the trail only (#912 W9, the mac's alertForAFailedBackUpNow).
            // A file held open by another program is named, with Try Again, as Restore does (#912 F): Try Again
            // backs up again at once, with no question. The copy mark was cleared by the finally above, so Back
            // Up Now is not greyed while the alert is up.
            BackUpNowAlert alert = CourseArchiver.AlertForAFailedBackUpNow(course.Code, error);
            if (alert.OffersTryAgain)
            {
                // The window may show another folder by now, whose backups are not this course's.
                if (await AskToTryAgainAfterAHeldFile(alert.Title, alert.Message)
                    && !TheFolderMovedUnderThisConfirmation(askedIn))
                    await BackUpCourse(course);
                return;
            }
            await ShowError(alert.Title, alert.Message, waitForTheSlot: true);
            return;
        }
        // The zip ran off this thread: a window that shows another folder by
        // now keeps its own list, and is not told of a backup it does not show.
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        Workspace.IsShowingBackups = true;   // the new backup should be visible
        Workspace.Reload();
        _window.ApplyState();
        App.RememberOpenWindows();

        var dialog = new ContentDialog
        {
            Title = AlertTitles.BackedUp(course.Code),
            Content = "The copy was saved to the Backups group at the bottom of the sidebar.\n\n" +
                      "Restoring it later brings the whole course back to exactly this moment. " +
                      "Anything you add from now on won't be in this backup.",
            CloseButtonText = "OK",
        };
        // Never dropped because another is up, the alert about backup space included (#1063).
        await TheSlotIsFree();
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        // folder-check: not needed — nothing follows this dialog but a discard.
        await ShowWhenTheSlotIsFree(dialog);
        _ = when;
    }

    /// <summary>
    /// True from Restore…'s press until the teacher answers its question,
    /// the zip's reading before the question opens included (#911, review 2's
    /// MEDIUM). While it is true every Restore… is greyed: the menu bar's
    /// (the window reads it as a dialog being up), the backup row's context
    /// menu item and the backup pane's button, so a second press cannot
    /// reach a question that has no slot to open in.
    /// </summary>
    internal bool IsAskingWhichRestore { get; private set; }

    /// <summary>
    /// Raised when <see cref="RestoreWaits"/> may have changed: a question
    /// asked or answered, or a restore's zip started or finished, so the
    /// window greys or ungreys what reads it.
    /// </summary>
    internal event EventHandler? RestoreAvailabilityChanged;

    private void SetAskingWhichRestore(bool asking)
    {
        IsAskingWhichRestore = asking;
        RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Whether Restore… waits for this course: a Restore… question is being
    /// asked, or a copy of the course is being zipped (a Back Up Now or a
    /// one-section restore's archive here, or another program's copy), the
    /// rule the menu bar's Restore from Backup follows
    /// (<c>subjectMenus.situationKeys.copying</c>). Every Restore… a teacher
    /// can press reads this.
    /// </summary>
    internal bool RestoreWaits(string courseCode)
    {
        if (IsAskingWhichRestore) return true;
        // No restore begins once a quit has gone ahead: the quit waits for those begun before it (#1257).
        if (QuitGoingAhead.Shared.HasGoneAhead) return true;
        if (Workspace.WorkspacePath is not { } folder) return false;
        // Nor from a drive that is not connected (#1068, ruling 225.5).
        if (!TheFoldersDriveIsThere) return true;
        return WorkLease.IsHeld(folder, courseCode, WorkLease.Copying) || IsZipping(folder, courseCode);
    }

    /// <summary>Why the course cannot be copied now, as the last look found it (#1257); none for one that is not in the sidebar.</summary>
    internal MaterialsHold MaterialsHoldOf(string courseCode)
    {
        foreach (Course course in Workspace.Courses)
            if (string.Equals(course.Code, courseCode, StringComparison.OrdinalIgnoreCase)) return MaterialsHolds.Of(course.DirectoryPath);
        return MaterialsHold.None;
    }

    /// <summary>
    /// Why − is greyed when a course's materials are the reason (the mac's
    /// <c>removeButtonHelp</c>): the selected course, a course whose only
    /// section is selected, or the first such course of a group. Null otherwise.
    /// </summary>
    private string? WhyTheMaterialsKeepTheSelection()
    {
        if (ReferenceGroupOnScreen(Workspace.Selection)?.Place is ReferenceShelf.Place.Made made)
        {
            foreach (Course held in ReferenceGroupActions.CoursesIn(made.Id, Workspace.Courses, ShelfNow().Arrangement, Today))
                if (MaterialsHolds.RemoveButtonHelp(MaterialsHoldOf(held.Code), ReferenceCourse.ShownCode(held)) is { } reason) return reason;
            return null;
        }
        (string? code, int? section) = Workspace.Selection switch
        {
            SidebarSelection.CourseItem(var c) => (c, (int?)null),
            SidebarSelection.SectionItem(var c, var number) => (c, number),
            _ => ((string?)null, (int?)null),
        };
        if (code is null || Workspace.Courses.FirstOrDefault(c => c.Code == code) is not { } course) return null;
        // One of several sections is archived alone, without the materials.
        if (CourseRemoval.Of(course, section).SectionNumber is not null) return null;
        return MaterialsHolds.RemoveButtonHelp(MaterialsHolds.Of(course.DirectoryPath), ReferenceCourse.ShownCode(course));
    }

    /// <summary>
    /// A backup or archived row's hold for its course: the menu bar's own fact
    /// (<see cref="CourseActivity.StructuralHoldOn"/>, a Rename folder of the
    /// course under way). Every Restore… of a backup or archive reads it: the
    /// sidebar's rows, the backup and archived panes, and All Backups' (#899
    /// W8b-19b1, W8b-19b2b; the mac's <c>restoreOfABackupWaits</c> and
    /// <c>restoreFromArchivedWaits</c>).
    /// </summary>
    internal bool RenameHolds(SubjectMenuRules.Row row, string courseCode) =>
        Workspace.WorkspacePath is { } folder && CourseActivity.StructuralHoldOn(row, folder, courseCode);

    /// <summary>What the teacher chose in Restore…'s question. Only an explicit button chooses; anything else is <see cref="Nothing"/>.</summary>
    private enum RestoreChoice { Nothing, OneSection, WholeCourse }

    public async void ConfirmRestoreBackup(BackupItem item)
    {
        // Greyed while a question is being asked or the course is zipped
        // (above); this only backs that up, as the mac's isBeingCopied does.
        if (RestoreWaits(item.CourseCode)) return;
        // The backup the question is about, and then the one being put back:
        // held from here until the restore has ended on every way out, so
        // nothing Plantoir removes by itself takes it (#1063, #1145).
        using IDisposable inUse = BackupHolds.Hold(item.FilePath);
        SetAskingWhichRestore(true);
        RestoreChoice choice;
        int section = 0;
        OneSectionRestore.BackupFacts? facts = null;
        try
        {
            (choice, section, facts) = await AskWhichRestore(item);
        }
        finally
        {
            SetAskingWhichRestore(false);
        }
        // Decided by the explicit answer only: a question that could not be
        // shown (null), Cancel, Escape or a closed dialog restores nothing,
        // and says nothing, as a cancelled question says nothing.
        switch (choice)
        {
            case RestoreChoice.OneSection:
                await RestoreOneSection(section, item, facts!);
                break;
            case RestoreChoice.WholeCourse:
                await RestoreWholeCourse(item);
                break;
            case RestoreChoice.Nothing:
                break;
        }
    }

    private async Task<(RestoreChoice Choice, int Section, OneSectionRestore.BackupFacts? Facts)> AskWhichRestore(BackupItem item)
    {
        var nothing = (RestoreChoice.Nothing, 0, (OneSectionRestore.BackupFacts?)null);
        // Which folder this confirmation belongs to, taken BEFORE it goes up.
        string? askedIn = Workspace.WorkspacePath;
        // Refused at the click, in refusalWhy's order (#899 W8b-19a2): a
        // Rename folder of the course first; then a preview or deploy, since
        // restoring rewrites the course's folders (row 104's rule); then an
        // assistant's hold, in its own words (#468).
        if (Workspace.WorkspacePath is { } folder)
        {
            var refusalAtTheClick = CourseRestorer.FirstWholeCourseRefusal(CourseRestorer.WholeCourseRefusalFactsNow(folder, item.CourseCode));
            (string Title, string Message)? saidAtTheClick = refusalAtTheClick switch
            {
                CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay
                    when CourseActivity.FolderRenameRefusal(folder, item.CourseCode) is { } renaming =>
                    (CourseRestorer.BusyTitle(item.CourseCode), renaming),
                CourseRestorer.WholeCourseRefusal.Busy =>
                    (CourseRestorer.BusyTitle(item.CourseCode), CourseRestorer.BusyMessage),
                CourseRestorer.WholeCourseRefusal.ClaudeIsRevisingTheCourseRestore
                    when CourseActivity.AssistHoldRefusal(folder, item.CourseCode, CourseActivity.StructuralWork.Restore) is { } held =>
                    (AssistWording.CourseIsAlreadyBeingRevised(item.CourseCode), held),
                // An unsettled or left-over restore, or another program's build (873-6a): in the alert a restore's
                // failure is said in, by its own sentence, before anything is asked.
                CourseRestorer.WholeCourseRefusal.AnotherRestoreUnderWay
                    or CourseRestorer.WholeCourseRefusal.UnitWordRenameUnderWay
                    or CourseRestorer.WholeCourseRefusal.AnotherChangeUnderWay
                    or CourseRestorer.WholeCourseRefusal.AnEarlierRestoreDidNotFinish
                    or CourseRestorer.WholeCourseRefusal.CourseIsBeingBuiltElsewhere =>
                    (BackupProblemTitle.Restoring(item.CourseCode),
                        CourseRestorer.RefusalSentence(refusalAtTheClick!.Value, folder, item.CourseCode)),
                _ => null,
            };
            if (saidAtTheClick is { } said)
            {
                // The trail's line for a refusal the teacher is shown at the click, asked before the archive (873-7b).
                WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.Refused(refusalAtTheClick!.Value), item.CourseCode,
                    Path.GetFileName(item.FilePath), asked: WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive);
                await ShowError(said.Title, said.Message);
                return nothing;
            }
        }

        // A backup made for ONE section offers that section first (#911, the
        // mac's #897 C), the whole course beside it, and none of the three
        // buttons the default (R43-83). The zip is read once per backup, now,
        // as the dialog is about to open, never while it draws.
        Course? course = Workspace.Courses.FirstOrDefault(c => c.Code == item.CourseCode);
        OneSectionRestore.BackupFacts? facts = null;
        int? offered = null;
        if (OneSectionRestore.MadeFor(item.Maker) is not null && course is not null)
        {
            facts = await FactsOfBackup(item);
            offered = OneSectionRestore.OfferFor(item, course, facts);
        }
        if (offered is int section)
        {
            var question = FactsQuestionDialog.Make(
                OneSectionRestoreWording.Question(item.CourseCode, section,
                    item.Maker.DescriptionFor(Workspace.ClassNounOf(item.CourseCode)), item.WhenDescription,
                    Workspace.ClassNounOf(item.CourseCode)),
                RestoreQuestionIdentifier);
            DialogHelp.Give(question, DialogHelpPages.Backups);
            var answer = await ShowDialogSafelyAsync(question);
            RestoreChoice chosen = RestoreChoice.Nothing;
            if (answer == ContentDialogResult.Primary) chosen = RestoreChoice.OneSection;
            if (answer == ContentDialogResult.Secondary) chosen = RestoreChoice.WholeCourse;
            if (chosen == RestoreChoice.Nothing) return nothing;
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return nothing;
            return (chosen, section, facts);
        }

        // The whole-course question; what it says of the course as it is now is decided by the restore's own test.
        var whatHappens = CourseRestorer.WhatHappensToTheCourseNow(course, Workspace.CoursesDirectory(), item.CourseCode);
        var dialog = FactsQuestionDialog.Make(
            RestoreWholeCourseWording.Question(item.CourseCode, item.Maker, Workspace.ClassNounOf(item.CourseCode),
                item.WhenDescription, whatHappens),
            RestoreQuestionIdentifier);
        DialogHelp.Give(dialog, DialogHelpPages.Backups);
        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return nothing;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return nothing;
        return (RestoreChoice.WholeCourse, 0, null);
    }

    /// <summary>Both forms of the restore question are found by it, as on the mac.</summary>
    private const string RestoreQuestionIdentifier = "restoreBackup";

    /// <summary>What each backup zip holds that the one-section offer needs, read once per backup (a zip does not change; an unreadable one holds nothing).</summary>
    private readonly Dictionary<string, OneSectionRestore.BackupFacts> _backupFacts = new(StringComparer.OrdinalIgnoreCase);

    private async Task<OneSectionRestore.BackupFacts> FactsOfBackup(BackupItem item)
    {
        if (_backupFacts.TryGetValue(item.FilePath, out var kept)) return kept;
        string path = item.FilePath;
        var facts = await Task.Run(() => OneSectionRestore.ReadFacts(path));
        _backupFacts[path] = facts;
        return facts;
    }

    /// <summary>
    /// Restore from Backup…'s "Restore Section N" (#911 step 4): the click's
    /// order is <see cref="MenuSectionRestore.Run"/>'s; the finished or
    /// refused sentence is shown in the one result dialog, the backup
    /// dialog's slot, as the mac shows it in the backup alert's.
    /// </summary>
    private async Task RestoreOneSection(int section, BackupItem item, OneSectionRestore.BackupFacts facts)
    {
        string coursesDirectory = Workspace.CoursesDirectory();
        string? askedIn = Workspace.WorkspacePath;
        string? BusyRefusal()
        {
            if (askedIn is null) return null;
            if (CourseActivity.FolderRenameRefusal(askedIn, item.CourseCode) is { } renaming) return renaming;
            if (CourseActivity.IsPreviewingOrPublishing(askedIn, item.CourseCode))
                return $"{item.CourseCode} is previewing or deploying right now. Stop that first, then restore.";
            if (CourseActivity.AssistHoldRefusal(askedIn, item.CourseCode, CourseActivity.StructuralWork.Restore) is { } held) return held;
            if (SectionMenuActivity.IsChanging(askedIn, item.CourseCode, section) || AssistActivity.IsWorking(askedIn, item.CourseCode, section))
                return OneSectionRestoreWording.Busy(section, item.CourseCode);
            return null;
        }
        // The course as loaded; RefusalAtTheClick asks the folder and the saved settings themselves.
        Course? course = Workspace.Courses.FirstOrDefault(c => c.Code == item.CourseCode);
        // The whole course is zipped first (the archive), so the course is
        // marked from here to the end of the swap exactly as Back Up Now
        // marks it: Back Up Now, Remove Course and every Restore… grey, and
        // the assistant is refused (CourseIsBeingCopied). The mac refuses at
        // the top of restoreOneSection on isBeingCopied for the same reason.
        if (askedIn is null || RestoreWaits(item.CourseCode)) return;
        string zipKey = ZipKey(askedIn, item.CourseCode);
        MenuSectionRestore.Result result;
        // The mark is taken inside the try, so the finally takes it away whatever the redraw does (873-9b).
        try
        {
            lock (_zipping) _zipping.Add(zipKey);
            CopyMarkChanged?.Invoke();
            _window.ApplyMenuEnablement();
            RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
            result = await Task.Run(() => MenuSectionRestore.Run(section, item, course, facts, coursesDirectory, BusyRefusal));
        }
        finally
        {
            lock (_zipping) _zipping.Remove(zipKey);
            CopyMarkChanged?.Invoke();
            _window.ApplyMenuEnablement();
            RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
        }
        // The restore ran off this thread: a window that shows another folder
        // by now keeps its own list and selection; the sentence below still
        // says what happened to the course it was asked for.
        if ((result.ArchivePath is not null || result.Finished) && !TheFolderMovedUnderThisConfirmation(askedIn))
        {
            ReadAgainAfterARestoreOf(item.CourseCode);
            if (result.Finished) Workspace.Selection = new SidebarSelection.SectionItem(item.CourseCode, section);
            _window.ApplyState();
        }
        if (result.MaterialsNotCopied is { } stopped)
        {
            if (await AskToTryAgainAfterTheMaterials(stopped, result.Title, askedIn))
                await RestoreOneSection(section, item, facts);
            return;
        }
        // A file of the course held open by another program refused the safety copy (#873 R5w, ruling 9): the
        // whole course's alert; Try Again runs Restore Section N again with the same backup, with no question.
        if (result.HeldFile is not null)
        {
            if (await AskToTryAgainAfterAHeldFile(result.Title, result.Message)
                && !TheFolderMovedUnderThisConfirmation(askedIn))
                await RestoreOneSection(section, item, facts);
            return;
        }
        // The finished, refused or stopped-part-way sentence: the last is the
        // only place the teacher is told where the set-aside files are, so it
        // waits for a dialog opened meanwhile rather than being dropped.
        await ShowError(result.Title, result.Message, waitForTheSlot: true);
    }

    /// <summary>
    /// The list read again once a restore of the course in
    /// <paramref name="folder"/> has ended. It ran off this thread, so what is
    /// being typed in ANOTHER course's Course Settings stays as it was typed
    /// (#1257, the mac's <c>reloadAfterARestore</c>); the course restored is
    /// shown as it is on the disk now.
    /// </summary>
    private void ReadAgainAfterARestoreOf(string folder) =>
        Workspace.ReloadKeepingUnsavedEdits(CourseRereading.AllBut(folder, Workspace.Courses));

    private async Task RestoreWholeCourse(BackupItem item)
    {
        // A press that got through while a copy of the course is being made returns, saying nothing (873-9d1, the
        // mac's restoreBackup 2859: if isBeingCopied(item.courseCode) { return }); every Restore… is greyed then.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null || RestoreWaits(item.CourseCode)) return;
        string zipKey = ZipKey(askedIn, item.CourseCode);
        RestoreSwap.Restored restored;
        try
        {
            // Even a restore has an undo: the current version is archived
            // (and stays in place) before the backup's contents move in; the
            // trail line once it has happened, never for a refused one (step
            // 0 of v2.0.0). The one restore Get Ready's Restore Course runs too.
            // All of it runs off this thread, since its materials are counted, unpacked and compared too (#1257),
            // and what it needs of this window is read first. The course is marked as
            // being copied meanwhile by the one mark Back Up Now and the one-section restore set: its Restore…,
            // Back Up Now and Remove grey, its row says "Saving a copy", in every window; taken inside the try, so
            // the finally takes it away however the restore ends.
            Course? current = Workspace.Courses.FirstOrDefault(c => c.Code == item.CourseCode);
            string coursesDirectory = Workspace.CoursesDirectory();
            // Held from the press until it ends, so that a quit waits for it, and Delete Archive is grey (#1257). Let go
            // before the list is read again.
            using (CourseActivity.BeginRestore(askedIn, item.CourseCode))
            {
                try
                {
                    lock (_zipping) _zipping.Add(zipKey);
                    CopyMarkChanged?.Invoke();
                    _window.ApplyMenuEnablement();
                    RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
                    restored = await Task.Run(() => CourseRestorer.RestoreWholeCourse(item, current, coursesDirectory));
                }
                finally
                {
                    lock (_zipping) _zipping.Remove(zipKey);
                    CopyMarkChanged?.Invoke();
                    _window.ApplyMenuEnablement();
                    RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            // The restore ran off this thread: a window that shows another
            // folder by now keeps its own list and selection.
            if (!TheFolderMovedUnderThisConfirmation(askedIn))
            {
                ReadAgainAfterARestoreOf(item.CourseCode);
                Workspace.Selection = new SidebarSelection.CourseItem(item.CourseCode);
                _window.ApplyState();
            }
        }
        catch (MaterialsNotCopiedException stopped)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (await AskToTryAgainAfterTheMaterials(stopped, RestoreWholeCourseWording.NotRestoredTitle(item.CourseCode), askedIn))
                await RestoreWholeCourse(item);
            return;
        }
        catch (SafetyCopyBlockedException blocked)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            // A file of the course held open by another program refused the safety copy (#873 R5w, Russell's ruling
            // 5): nothing moved; Try Again runs this same restore from the same backup at once, with no question.
            if (await AskToTryAgainAfterAHeldFile(RestoreWholeCourseWording.NotRestoredTitle(item.CourseCode), blocked.Message)
                && !TheFolderMovedUnderThisConfirmation(askedIn))
                await RestoreWholeCourse(item);
            return;
        }
        catch (CourseRestorer.EarlierRestoreNotTidiedException)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            // What an earlier restore left could not be tidied up at the press (#1163): this same restore again.
            if (await AskToTryAgainAfterAnEarlierRestore(item.CourseCode)
                && !TheFolderMovedUnderThisConfirmation(askedIn))
                await RestoreWholeCourse(item);
            return;
        }
        catch (Exception error)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            // A failure, or a refusal at any of the three asks (before the archive, after it, just before the swap):
            // the window is free while the archive is made, so a dialog the teacher opened meanwhile may hold the
            // slot; the sentence waits for it and is shown once, never dropped (873-9d1f, as the one-section restore's).
            // A backup that will not unpack says Russell's own title and message (#912 W9), told apart by its type.
            (string title, string message) = RestoreWholeCourseWording.AlertForARefusedRestore(item.CourseCode, error);
            await ShowError(title, message, waitForTheSlot: true);
            return;
        }
        // What it kept is said once, where it is (873-9a, the mac's restoreBackup 2967 to 2973: the backup alert
        // titled restoredTitle). It names a folder Plantoir never deletes, so it waits for a dialog still
        // holding the slot (Get Ready's offer) rather than being dropped. A restore that kept nothing says nothing.
        // A restore that could not find some pictures shows ONE dialog instead, its rows the pictures and its
        // kept-files paragraph the same words (#912 night 3w, the mac's #785 pm-3): never a sentence naming one.
        // Nothing is said in a window that shows another folder by now (#1257, as the mac's three doors).
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        await SayWhatARestoreKept(restored, item.CourseCode, askedIn);
    }

    /// <summary>
    /// Delete Backup for one backup, from the sidebar, the Course menu or the
    /// pane (#899 W9d, the mac's <c>deleteBackup</c>): the one-item case of
    /// <see cref="DeleteBackups"/>, asking nothing. Only when the backup's
    /// drive keeps no Recycle Bin (off, or the backup over its limit) is the
    /// teacher asked, once, with why Undo cannot bring it back (<c>deletingForGood</c>);
    /// Delete then removes it for good with no Undo step, Cancel leaves it.
    /// </summary>
    public async void DeleteBackup(BackupItem item)
    {
        // Which folder this delete belongs to, taken before anything is asked.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        if (_aDeleteIsUnderWay) return;
        _aDeleteIsUnderWay = true;
        try
        {
            var held = HeldBackups.For(askedIn, Workspace.BackupItems);
            string courses = Plantoir.Core.Models.Workspace.CoursesDirectory(askedIn);
            var outcome = await Task.Run(() => BackupDeleter.Delete(new[] { item }, held, courses, askedIn));
            if (outcome.AskAboutDeletingForGood is { } noRecycleBin)
            {
                if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage, outcome.Words)) return;
                outcome = await Task.Run(() => BackupDeleter.DeleteForGood(noRecycleBin, courses));
            }
            await FinishBackupDeletion(outcome, askedIn, 1);
        }
        finally { _aDeleteIsUnderWay = false; }
    }

    /// <summary>
    /// The one question a delete asks, only when the Recycle Bin does not take
    /// the file (off, or over its limit): <paramref name="words"/>, which name
    /// one file, or several archives of a group, and say why Undo cannot bring
    /// it back (<c>deletingForGood</c>, rulings 277 and 281.4). True when
    /// the teacher chose Delete and the folder is still the one asked in.
    /// Every such caller asks through here, as the mac's model asks from
    /// every caller (Win-10 review MEDIUM 1): the row's Delete Backup, All
    /// Backups with one chosen or several, and Delete Archive. A file kept
    /// online only is asked about in the sentence the deleter carries instead
    /// (<paramref name="onlineOnlyMessage"/>), with no title (Round 22 number 4,
    /// Round 28): Undo could not bring it back.
    /// </summary>
    private async Task<bool> TheTeacherChoseDeleteForGood(string askedIn, string? onlineOnlyMessage, BackupDeleteWording.QuestionWords? words = null)
    {
        var dialog = words is null
            ? new ContentDialog
            {
                Content = new TextBlock { Text = onlineOnlyMessage ?? "", TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = BackupDeleteWording.OneDriveDelete,
                CloseButtonText = BackupDeleteWording.OneDriveCancel,
            }
            : new ContentDialog
            {
                Title = words.Title,
                Content = new TextBlock { Text = words.Message, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = BackupDeleteWording.NoRecycleBinDelete,
                CloseButtonText = BackupDeleteWording.NoRecycleBinCancel,
            };
        // Delete is plain, never the accent (deleteIsDestructive false: the
        // teacher chose the delete); no default, the focus on Cancel, which
        // Esc presses (#979).
        DialogButtons.AskWithNoDefault(dialog);
        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return false;
        return !TheFolderMovedUnderThisConfirmation(askedIn);
    }

    /// <summary>
    /// Why this one backup is kept, or null when it may go: an outside
    /// session's (<c>finishTheClaudeSessionToDeleteItsBackup</c>) or this app's
    /// window's (the advice the delete-several gives), told apart (#468).
    /// </summary>
    private static string? KeptSentence(BackupItem item, string folder)
    {
        string full = Path.GetFullPath(item.FilePath);
        if (!HeldBackups.For(folder, Array.Empty<BackupItem>()).Contains(full)) return null;
        var sessions = HeldBackups.ByOtherSessions(folder);
        return sessions.Contains(full)
            ? AssistWording.FinishTheClaudeSessionToDeleteItsBackup(item.CourseCode, sessions.AssistantNamed(new[] { item }))
            : $"An open assistant conversation can still restore from the backup of {item.CourseCode} made " +
              $"{item.WhenDescription}. {KeptBackupAdvice(item)}";
    }

    /// <summary>
    /// Delete Archive (#899 W9e, the mac's <c>deleteArchive</c>): asks nothing
    /// and sends the archive to the Recycle Bin as ONE Undo step. Only when
    /// its drive keeps no Recycle Bin (off, or the archive over its limit) is
    /// the teacher asked, once, by the archive's file name and with why Undo
    /// cannot bring it back; Delete then removes it for good with no step, Cancel leaves
    /// it. Any other failure is "Could not delete the archive" with its reason.
    /// </summary>
    public async void DeleteArchive(ArchivedItem item)
    {
        // Which folder this delete belongs to, taken before anything is asked.
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null || DeleteArchiveWaits(item)) return;
        if (_aDeleteIsUnderWay) return;
        _aDeleteIsUnderWay = true;
        try
        {
            var outcome = await Task.Run(() => ArchiveDeleter.Delete(item, askedIn));
            if (outcome.AskAboutDeletingForGood)
            {
                if (!await TheTeacherChoseDeleteForGood(askedIn, outcome.OnlineOnlyMessage, outcome.Words)) return;
                outcome = await Task.Run(() => ArchiveDeleter.DeleteForGood(item));
            }
            if (ArchiveDeleter.WritesATrailLine(outcome))
                ActivityTrail.Note(ActivityTrail.Event.ArchiveDeleted, ArchiveDeleter.TrailLine(item, outcome));
            // An archive already gone from disk could not go: the list is
            // re-read then too, so its row goes (sweep int-29 MEDIUM).
            if (ArchiveDeleter.ReloadsTheWindow(outcome))
            {
                // The delete ran off this thread: a window that shows another
                // folder by now keeps its own selection and list.
                if (!TheFolderMovedUnderThisConfirmation(askedIn))
                {
                    if (ArchivedShelf.IsAtOrUnder(item, Workspace.Selection)) Workspace.Selection = null;
                    Workspace.Reload();
                    LetGoOfAnArchivedGroupThatIsGone();   // a group of one, deleted from its own row (#1002)
                    _window.ApplyState();
                }
                RefreshTheOtherWindowsOn(askedIn);
            }
            if (outcome.Problem is { } problem)
                await ShowError(BackupProblemTitle.DeletingArchive, problem);
        }
        catch (Exception error)
        {
            // Anything that escapes the door is this alert, never a closed
            // app: this is an async void (sweep int-29 LOW 2).
            await ShowError(BackupProblemTitle.DeletingArchive, error.Message);
        }
        finally { _aDeleteIsUnderWay = false; }
    }

    /// <summary>
    /// Restore from Archive, at once (#1002, Round 42 number 4): one Undo
    /// step, and what came back is selected where it can be seen (number 24).
    /// A course or a section that is there moves to Archived first (#1162).
    /// </summary>
    public async void RestoreArchived(ArchivedItem item) => await RestoreFromTheArchive(item);

    private async Task RestoreFromTheArchive(ArchivedItem item)
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        // Never while a Rename folder of the course is under way, in any
        // window: refused at the click (#899 W8b-19a2).
        if (CourseActivity.FolderRenameRefusal(askedIn, item.CourseCode) is { } renaming)
        {
            await ShowError(BackupProblemTitle.Restoring(item.CourseCode), renaming);
            return;
        }
        // A press that got through while a copy of the course is being made does nothing, as RestoreWholeCourse's.
        if (RestoreWaits(item.CourseCode)) return;
        string zipKey = ZipKey(askedIn, item.CourseCode);
        CourseRestorer.FromArchived back;
        try
        {
            // All of a whole course's runs off this thread, as RestoreWholeCourse's does, so what it needs of this window
            // is read first, and the course is marked as being copied meanwhile. Taken inside the try, so it always goes away.
            IReadOnlyList<Course> courses = [.. Workspace.Courses];
            string coursesDirectory = Workspace.CoursesDirectory();
            // Held from the press until it ends, so that a quit waits for it, and Delete Archive is grey (#1257). Let go
            // before the list is read again. A section's holds its course itself, where it replaces one.
            using (item.SectionNumber is null ? CourseActivity.BeginRestore(askedIn, item.CourseCode) : null)
            {
                try
                {
                    lock (_zipping) _zipping.Add(zipKey);
                    CopyMarkChanged?.Invoke();
                    _window.ApplyMenuEnablement();
                    RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
                    // Writes a whole course's trail line itself, naming the copy made first.
                    Task<CourseRestorer.FromArchived> BringItBack() => CourseRestorer.RestoreFromArchived(item, coursesDirectory, courses);
                    // A section's has no materials, and changes the settings of the course on show, so it stays here, as
                    // its removal does (#1257).
                    back = item.SectionNumber is null ? await Task.Run(() => BringItBack()) : await BringItBack();
                }
                finally
                {
                    lock (_zipping) _zipping.Remove(zipKey);
                    CopyMarkChanged?.Invoke();
                    _window.ApplyMenuEnablement();
                    RestoreAvailabilityChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            // A window that shows another folder by now keeps its own list and selection.
            if (!TheFolderMovedUnderThisConfirmation(askedIn))
            {
                Workspace.Selection = null;
                ReadAgainAfterARestoreOf(back.CourseCode);
                Workspace.Selection = item.SectionNumber is int number
                    ? new SidebarSelection.SectionItem(back.CourseCode, number)
                    : new SidebarSelection.CourseItem(back.CourseCode);
                _window.ApplyState();
                RevealTheSelection();
            }
        }
        catch (MaterialsNotCopiedException stopped)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (await AskToTryAgainAfterTheMaterials(stopped, RestoreWholeCourseWording.NotRestoredTitle(item.CourseCode), askedIn))
                await RestoreFromTheArchive(item);
            return;
        }
        catch (SafetyCopyBlockedException blocked)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (await AskToTryAgainAfterAHeldFile(RestoreWholeCourseWording.NotRestoredTitle(item.CourseCode), blocked.Message)
                && !TheFolderMovedUnderThisConfirmation(askedIn))
                await RestoreFromTheArchive(item);
            return;
        }
        catch (CourseRestorer.EarlierRestoreNotTidiedException)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (await AskToTryAgainAfterAnEarlierRestore(item.CourseCode)
                && !TheFolderMovedUnderThisConfirmation(askedIn))
                await RestoreFromTheArchive(item);
            return;
        }
        catch (CourseRestorer.FolderInTheWayException inTheWay)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            await ShowError(RestoreWholeCourseWording.FolderInTheWayTitle(item.CourseCode), inTheWay.Message, waitForTheSlot: true, setAsideFolders: new List<string> { inTheWay.Folder });
            return;
        }
        catch (Exception error)
        {
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            await ShowError(BackupProblemTitle.Restoring(item.CourseCode), error.Message, waitForTheSlot: true);
            return;
        }
        // Nothing is said in a window that shows another folder by now (#1257, as the mac's three doors).
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (back.Restored is { } restored) await SayWhatARestoreKept(restored, item.CourseCode, askedIn);
        if (back.Materials is { } materials) await SayOfTheMaterials([materials], item.CourseCode);
        if (item.SectionNumber is int section && back.LeftOutOfTheSection is { } leftOut)
            await SayWhatArchivedLeftOut(leftOut, section, back.CourseCode, askedIn);
    }

    /// <summary>
    /// Says what became of the materials of a course, or of a group's courses,
    /// that came back (#1257; <c>backups.materials.wording</c>, <c>putInstead</c>
    /// and <c>archiveKept</c>), a paragraph each, with Show in File Explorer
    /// beside OK. Nothing when there is nothing to say.
    /// </summary>
    private Task SayOfTheMaterials(IReadOnlyList<MaterialsNews> told, string name) => SayOfTheMaterials(told, [name]);

    private async Task SayOfTheMaterials(IReadOnlyList<MaterialsNews> told, IReadOnlyList<string> names)
    {
        if (told.Count == 0) return;
        var sentences = new List<string>();
        var folders = new List<string>();
        foreach (MaterialsNews news in told)
        {
            sentences.Add(news.Sentence);
            folders.Add(news.Folder);
        }
        await ShowError(RestoreWholeCourseWording.RestoredTitle(names), string.Join("\n\n", sentences), waitForTheSlot: true, setAsideFolders: folders);
    }

    /// <summary>
    /// The same after an Undo or a Redo that brought courses back, and then
    /// the courses whose materials could not be put back, once for them all,
    /// with Not Now and Try Again (<c>backups.materials.afterUndo</c> and
    /// <c>wording.notPutBack</c>). Try Again puts those back and nothing else.
    /// </summary>
    internal async Task SayOfTheMaterialsAfterAnUndo(MaterialsAfterUndo after, string askedIn)
    {
        MaterialsAfterUndo? now = after;
        while (now is not null && !TheFolderMovedUnderThisConfirmation(askedIn))
        {
            var news = new List<MaterialsNews>();
            var names = new List<string>();
            foreach (MaterialsTold one in now.Told)
            {
                news.Add(one.News);
                names.Add(one.Course);
            }
            await SayOfTheMaterials(news, names);
            if (now.NotPutBack.Count == 0) return;
            string title = MaterialsAfterUndo.NotPutBackTitle(now.NotPutBack);
            string message = string.Join("\n\n", MaterialsAfterUndo.NotPutBackParagraphs(now.NotPutBack));
            if (!await AskToTryAgain(title, message, ChangeLeftPartWay.NotNowButton)) return;
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            now = await now.TryAgain();
            // Every window on the folder reads what is there now.
            Plantoir.Core.Undo.UndoResultShown.ShowTheResult(askedIn, null, null, null, WorkspaceViewModel.WindowModels);
        }
    }

    /// <summary>
    /// Says where the folders Archived leaves out went, when the section that
    /// was replaced held one, with Show in File Explorer beside OK (#1162,
    /// ruling 217 number 2). Nothing when there was none.
    /// </summary>
    private async Task SayWhatArchivedLeftOut(CourseRestorer.LeftOutFoldersKept leftOut, int section, string courseCode, string workingFolder)
    {
        if (leftOut.KeptAt is not { } keptAt) return;
        if (OneSectionRestoreWording.FromArchivedLeftOutKept(section, leftOut.InsideTheSection, keptAt) is not { } kept) return;
        await ShowError(OneSectionRestoreWording.FromArchivedTitle(section, courseCode), kept, waitForTheSlot: true,
            setAsideFolders: new List<string> { Path.Combine(workingFolder, keptAt) });
    }

    /// <summary>
    /// Says once what a restore that worked kept, with Show in File Explorer
    /// beside OK (#1163, ruling 211 number 21), or shows the pictures it could
    /// not find, whose dialog says the same words. Nothing when it kept nothing.
    /// </summary>
    private async Task SayWhatARestoreKept(RestoreSwap.Restored restored, string courseCode, string workingFolder)
    {
        if (PicturesMissingReport.After(restored, courseCode) is { } picturesMissing)
        {
            await ShowWhenTheSlotIsFree(PicturesMissingDialog.Make(picturesMissing));
            return;
        }
        if (RestoreWholeCourseWording.WhatWasKept(restored, courseCode) is not { } kept) return;
        // Paths inside the working folder, as the sentence names them.
        var folders = new List<string>();
        foreach (string? keptAt in new[] { restored.KeptWhatWasReplacedAt, restored.KeptWhatTheArchiveMayNotHoldAt })
            if (keptAt is not null) folders.Add(Path.Combine(workingFolder, keptAt));
        if (restored.Materials is { } materials) folders.Add(materials.Folder);
        await ShowError(RestoreWholeCourseWording.RestoredTitle(courseCode), kept, waitForTheSlot: true, setAsideFolders: folders);
    }

    // ---- A confirmation belongs to the folder it was asked in -------------

    /// <summary>
    /// True when the window has been pointed at a DIFFERENT working folder
    /// since this confirmation went up — in which case the answer is void and
    /// the caller must do nothing at all.
    ///
    /// <para>This is the Windows shape of the contract's
    /// <c>workingFolderSelection.alsoCleared</c>
    /// (<c>contracts/shared-rules.json</c>): the mac holds its pending
    /// confirmations as FIELDS and drops them when the folder changes, while
    /// here each one is a continuation on an <c>await</c>, so there is nothing
    /// to drop and the check has to happen where the continuation resumes.
    /// Silently void, exactly like the mac's cleared confirmation — no
    /// sentence, because a teacher who has just moved to another folder is
    /// not waiting to be told about the one they left.</para>
    ///
    /// <para>What it prevents is not theoretical. Every one of these
    /// confirmations names a course, an archive or a backup by a path taken
    /// BEFORE the dialog, and finishes by asking the window where it is NOW.
    /// Answer a backup restore after the folder has moved and
    /// <c>Workspace.CoursesDirectory()</c> is the new folder's while
    /// <c>item.FilePath</c> is still the old folder's zip: the new folder's
    /// course of that code is archived and overwritten with a backup from a
    /// folder nobody is looking at, and it reports success. A delete removes
    /// the old folder's file while the window shows the new one.</para>
    ///
    /// <para>Ctrl+O is what makes it reachable — a window-wide accelerator
    /// with no <c>ScopeOwner</c>, so it is not obviously shut while a modal
    /// dialog is up (issue #191). The guard is here rather than on the
    /// accelerator because it is true whatever opens the picker.</para>
    /// </summary>
    private bool TheFolderMovedUnderThisConfirmation(string? askedIn) =>
        !WorkingFolder.IsTheSame(askedIn, Workspace.WorkspacePath);

    private XamlRoot? EffectiveXamlRoot => XamlRoot ?? _window.Content?.XamlRoot;

    /// <summary>"Publish Pages That Links Lead To…": a stale offer asks for a preview first.</summary>
    private async Task OpenLinksChecklist(Course course, int section)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        if (Plantoir.Core.Assist.LinksChecklistShowing.Offer(course, section) is null
            || !Plantoir.Core.Assist.LinksChecklistShowing.IsFresh(course, section))
        {
            // Nothing found, in a folder that has just gone, says nothing of the section (#1068, ruling 225.5).
            switch (await _window.AskForTheFolderAsync())
            {
                case WhereTheFolderIs.Away: return;
                case WhereTheFolderIs.BackAgain:
                    await OpenLinksChecklist(course, section);
                    return;
            }
        }
        if (Plantoir.Core.Assist.LinksChecklistShowing.Offer(course, section) is not { } offer) return;
        Plantoir.Core.Assist.LinksChecklistSaid? said;
        if (!Plantoir.Core.Assist.LinksChecklistShowing.IsFresh(course, section))
            said = new Plantoir.Core.Assist.LinksChecklistSaid(Plantoir.Core.Assist.LinksChecklistWording.Fill(Plantoir.Core.Assist.LinksChecklistWording.NeedsAPreviewFirst,
                new Dictionary<string, string> { ["course"] = course.Code, ["section"] = section.ToString() }));
        else
            said = await LinksChecklistDialog.OfferAsync(folder, course, section, offer, Plantoir.Core.Assist.LinksChecklistShowing.FromTheMenu, ShowDialogSafelyAsync,
                                                         () => TheFolderMovedUnderThisConfirmation(folder));
        SectionProblems.ReloadTheHiddenPages(folder, course, section);   // #991: the list closed; Publish answered the band's line
        if (said is null) return;
        // folder-check: not needed — an OK that tells what already happened, and acts on nothing.
        await ShowDialogSafelyAsync(new ContentDialog
        {
            Title = Plantoir.Core.Assist.LinksChecklistWording.MenuItem.TrimEnd('\u2026'),
            Content = LinksChecklistDialog.WhatWasSaid(said),
            CloseButtonText = "OK",
        });
    }

    /// <summary>"Get Ready for the Start of the Year…": the sheet, Go, and what happened.</summary>
    private async Task OpenStartOfYear(Course course, int section)
    {
        if (Workspace.WorkspacePath is not { } folder) return;
        string? said = await StartOfYearDialog.OfferAsync(folder, course, section, ShowDialogSafelyAsync,
                                                          () => TheFolderMovedUnderThisConfirmation(folder),
                                                          behind => _window.TryTheFrontPageAgainAfterGetReady(folder, behind),
                                                          behind => _window.RememberTheFrontPageAfterGetReady(folder, course.Code, section, behind),
                                                          StartOfYearListShown.FromTheMenu,
                                                          askForTheFolder: _window.AskForTheFolderAsync, showInTurn: ShowWhenTheSlotIsFree,
                                                          theFrontPageWasLeft: behind => _window.TheFrontPageWasLeftAfterGetReady(folder, behind));
        await SayAfterStartOfYear(said);
    }

    private async Task SayAfterStartOfYear(string? said)
    {
        if (said is null) return;
        // folder-check: not needed — an OK that tells what already happened, and acts on nothing.
        await ShowDialogSafelyAsync(new ContentDialog
        {
            Title = Plantoir.Core.Assist.StartOfYearWording.MenuItem.TrimEnd('\u2026'),
            Content = new ScrollViewer { Content = new TextBlock { Text = said, TextWrapping = TextWrapping.Wrap }, MaxHeight = 480 },
            CloseButtonText = "OK",
        });
    }

    private async Task<ContentDialogResult?> ShowDialogSafelyAsync(ContentDialog dialog)
    {
        if (EffectiveXamlRoot is { } root)
        {
            dialog.XamlRoot = root;
            try
            {
                return await DialogButtons.ShowAsync(dialog);   // folder-check: not needed — this IS the helper every confirmation is shown through; its callers hold the check.
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"SidebarPane ShowDialogSafelyAsync for '{dialog.Title}' exception: {ex.Message}");
                return null;
            }
        }
        else
        {
            App.LogDiagnostic($"SidebarPane cannot show dialog '{dialog.Title}': No XamlRoot available.");
            return null;
        }
    }

    /// <summary>
    /// Shows <paramref name="dialog"/> at its turn in the window's one line of
    /// dialogs (<see cref="DialogGate.ShowInTurnAsync"/>), let in by the closing
    /// of the dialog before it, never by a clock. For a sentence that must reach the teacher, where
    /// <see cref="ShowDialogSafelyAsync"/> would return null and drop it.
    /// </summary>
    private async Task<ContentDialogResult?> ShowWhenTheSlotIsFree(ContentDialog dialog)
    {
        // folder-check: not needed — a result sentence acts on nothing.
        return await DialogGate.ShowInTurnAsync(() => dialog, () => _window.IsClosed ? null : EffectiveXamlRoot, () => !_window.IsClosed);
    }

    /// <summary>Returns once no dialog holds the window's one slot, waited out on the holder's own <c>Closed</c> event, never on a clock.</summary>
    private async Task TheSlotIsFree()
    {
        while (EffectiveXamlRoot is { } root && PopupHoldingADialog(root) is { } holder)
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Closed(object? sender, object args) => closed.TrySetResult();
            holder.Closed += Closed;
            // Closed between the read and the subscription: nothing to wait for.
            if (holder.IsOpen) await closed.Task;
            holder.Closed -= Closed;
        }
    }

    /// <summary>Returns once everything already queued on the window's thread has run: its turn comes after theirs, never on a clock.</summary>
    private Task WhatIsQueuedHasRun()
    {
        var hasRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => hasRun.TrySetResult())) hasRun.TrySetResult();
        return hasRun.Task;
    }

    private static Microsoft.UI.Xaml.Controls.Primitives.Popup? PopupHoldingADialog(XamlRoot root)
    {
        try
        {
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
                if (popup.Child is ContentDialog) return popup;
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>The one-OK message (<see cref="ShowError"/>) on screen now, if any: the mac's backup alert showing.</summary>
    private ContentDialog? _messageOnScreen;

    /// <summary>True while the alert of unfinished restores waits for the slot; it takes everything kept when its turn comes.</summary>
    private bool _unfinishedRestoresWaiting;

    /// <summary>True while the pane waits for its Loaded event to say what a reading kept.</summary>
    private bool _unfinishedRestoresWaitForLoaded;

    private void SayUnfinishedRestoresOnceLoaded(object sender, RoutedEventArgs args)
    {
        Loaded -= SayUnfinishedRestoresOnceLoaded;
        _unfinishedRestoresWaitForLoaded = false;
        _ = TellUnfinishedRestores();
    }

    /// <summary>
    /// The alert at a reading whose settles said something (#873-9c, the mac's
    /// <c>WorkspaceModel.reloadCourses</c> and <c>SidebarView</c>'s backup
    /// alert): titled <c>didNotFinishTitle</c>, the kept text as its message,
    /// OK; shown through the slot and never dropped. A one-OK message already
    /// on screen gets the text at its end, under its own title, as the mac
    /// adds it to the backup alert showing (Russell's answer, 2026-12-07).
    /// What is kept is taken, so cleared, only as it goes on screen.
    /// </summary>
    private async Task TellUnfinishedRestores()
    {
        if (_unfinishedRestoresWaiting) return;
        // A reading made as the window opens, before it can show anything:
        // said once the pane is loaded, on its own Loaded event.
        if (EffectiveXamlRoot is null)
        {
            if (!_unfinishedRestoresWaitForLoaded)
            {
                _unfinishedRestoresWaitForLoaded = true;
                Loaded += SayUnfinishedRestoresOnceLoaded;
            }
            return;
        }
        if (_messageOnScreen is { Content: string showing } message)
        {
            var (added, addedFolders, addedCheckAgain) = Workspace.UnfinishedRestores.TakeForTheAlert();
            if (added.Length > 0) message.Content = showing + "\n\n" + added;
            // Folders the alert on screen already offers stay with it; these join them (the mac's R3m).
            if (addedFolders.Count > 0) OfferSetAsideFolders(message, addedFolders);
            // Another computer's sentence added: Check Again joins the alert on screen (#873 R10w, the mac's offersCheckAgain).
            if (addedCheckAgain) OfferCheckAgain(message);
            return;
        }
        _unfinishedRestoresWaiting = true;
        await TheSlotIsFree();
        _unfinishedRestoresWaiting = false;
        var (text, setAsideFolders, offersCheckAgain) = Workspace.UnfinishedRestores.TakeForTheAlert();
        if (text.Length == 0) return;
        await ShowError(UnfinishedRestoreAlert.Title, text, waitForTheSlot: true, setAsideFolders: setAsideFolders, offersCheckAgain: offersCheckAgain);
    }

    /// <summary>The set-aside folders each alert on screen offers to show, until it closes (#873 R3w).</summary>
    private readonly Dictionary<ContentDialog, List<string>> _setAsideFoldersOffered = new();

    /// <summary>
    /// #873 R3w (the mac's R3m, rulings 3 and 8 and Russell's answers of the
    /// night of 2026-12-07): an alert that says files were set aside has Show
    /// in File Explorer beside OK. OK stays the close button, so it is the
    /// default and what Escape presses (as the All Backups dialog keeps Done
    /// the default beside a second button); Show in File Explorer closes the
    /// alert and reveals every folder named, never opens one.
    /// </summary>
    private void OfferSetAsideFolders(ContentDialog dialog, List<string> folders)
    {
        if (_setAsideFoldersOffered.TryGetValue(dialog, out var offered)) { offered.AddRange(folders); return; }
        var shown = new List<string>(folders);
        _setAsideFoldersOffered[dialog] = shown;
        dialog.PrimaryButtonText = RestoreWholeCourseWording.ShowSetAsideFolderButtonOnWindows;
        dialog.DefaultButton = ContentDialogButton.Close;
        dialog.PrimaryButtonClick += (sender, args) => RevealSetAsideFolders(shown);
        dialog.Closed += (sender, args) => _setAsideFoldersOffered.Remove(dialog);
    }

    /// <summary>The alerts on screen that offer Check Again, until each closes (#873 R10w).</summary>
    private readonly HashSet<ContentDialog> _checkAgainOffered = new();

    /// <summary>
    /// #873 R10w (the mac's R10m, ruling 10 and Russell's answers of the night
    /// of 2026-12-07): an alert that says another computer's restore has not
    /// finished has Check Again beside OK. OK stays the close button, so it is
    /// the default and what Enter and Escape press (R3w's pattern); Check Again
    /// is the secondary button, so it sits beside Show in File Explorer when
    /// both are offered. Its act runs on the alert's Closed event, once the
    /// alert has gone: File → Reload Courses' act after the window forgets, for
    /// that one look, which other computers' restores it told.
    /// </summary>
    private void OfferCheckAgain(ContentDialog dialog)
    {
        if (!_checkAgainOffered.Add(dialog)) return;
        dialog.SecondaryButtonText = RestoreWholeCourseWording.CheckAgainButton;
        dialog.DefaultButton = ContentDialogButton.Close;
        dialog.Closed += (sender, args) =>
        {
            _checkAgainOffered.Remove(dialog);
            if (args.Result == ContentDialogResult.Secondary) _window.CheckAgain();
        };
    }

    /// <summary>
    /// Reveals the set-aside folders selected in their parent, never opens one
    /// (ruling 8): folders that share a parent together in one File Explorer
    /// window, all selected (Russell's ruling, #873 review R-b); otherwise each
    /// alone through the one reveal helper.
    /// </summary>
    private static void RevealSetAsideFolders(List<string> folders)
    {
        foreach (List<string> group in UnfinishedRestoreAlert.RevealGroups(folders))
        {
            if (group.Count > 1) { FolderActions.ShowTogetherInFileExplorer(group); continue; }
            string folder = group[0];
            FolderActions.ShowInFileExplorer(folder);
        }
    }

    /// <summary>
    /// The alert of a restore whose safety copy a file open in another program
    /// refused (#873 R5w, Russell's rulings 5 and 9), one for the whole course
    /// and Restore Section N: <c>notRestoredTitle</c>, the sentence naming the
    /// file, Try Again (the default, Enter) and Cancel (Escape). Waits for the
    /// window's one slot rather than being dropped. True when Try Again was chosen.
    /// </summary>
    private Task<bool> AskToTryAgainAfterAHeldFile(string title, string message) => AskToTryAgain(title, message, "Cancel");

    /// <summary>
    /// The sheet for what an earlier restore left that could not be tidied up
    /// at the press (#1163, ruling 211 number 22): Try Again (the default,
    /// Enter) and Done (Escape). True when Try Again was chosen.
    /// </summary>
    private Task<bool> AskToTryAgainAfterAnEarlierRestore(string courseCode) => AskToTryAgain(
        RestoreWholeCourseWording.EarlierRestoreNotTidiedTitle(courseCode),
        RestoreWholeCourseWording.EarlierRestoreNotTidied(courseCode),
        RestoreWholeCourseWording.DoneButton);

    private async Task<bool> AskToTryAgain(string title, string message, string closeButton)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            PrimaryButtonText = RestoreWholeCourseWording.TryAgainButton,
            CloseButtonText = closeButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        // folder-check: not needed — the restore Try Again runs asks its own questions of the folder.
        return await ShowWhenTheSlotIsFree(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>A sentence with OK. <paramref name="waitForTheSlot"/>: shown once no other dialog holds the slot (<see cref="ShowWhenTheSlotIsFree"/>), never dropped.</summary>
    private async Task ShowError(string title, string message, bool waitForTheSlot = false, List<string>? setAsideFolders = null, bool offersCheckAgain = false)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            CloseButtonText = "OK",
        };
        // The message on screen, which a reading's unfinished restores are added to (873-9c).
        dialog.Opened += (sender, args) => _messageOnScreen = dialog;
        dialog.Closed += (sender, args) => { if (_messageOnScreen == dialog) _messageOnScreen = null; };
        // The set-aside alert's Show in File Explorer (#873 R3w); every other message has OK alone.
        if (setAsideFolders is { Count: > 0 }) OfferSetAsideFolders(dialog, setAsideFolders);
        // Another computer's unfinished restore: Check Again beside OK (#873 R10w).
        if (offersCheckAgain) OfferCheckAgain(dialog);
        // folder-check: not needed — an error report acts on nothing.
        if (waitForTheSlot) await ShowWhenTheSlotIsFree(dialog);
        else await ShowDialogSafelyAsync(dialog);
    }

    /// <summary>
    /// A row's text reports whether it is drawn cut short (#1024): WinUI
    /// raises this at layout time and again on every change, so nothing waits
    /// or measures. A recycled container takes its new row's state at once,
    /// and the event follows if the new text trims differently.
    /// </summary>
    private void RowTitle_IsTextTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs args)
    {
        if (sender.DataContext is SidebarRow row) row.TitleIsCutShort = sender.IsTextTrimmed;
    }

    private void RowTitle_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (args.NewValue is SidebarRow row && sender is TextBlock title) row.TitleIsCutShort = title.IsTextTrimmed;
    }

    private void Filter_TextChanged(object sender, TextChangedEventArgs e)
    {
        Workspace.FilterText = FilterBox.Text;
        Refresh();
    }

    // ---- Dialog launchers ------------------------------------------------

    /// <summary>
    /// #473: the + button is disabled, with the reason as its tooltip, while
    /// the app is copying what it needs into the folder (or could not finish)
    /// — a new course runs setup.ps1, which builds from those files. Null
    /// puts it back. Called by the window whenever readiness changes.
    /// </summary>
    public void ShowWhetherCoursesCanBeAdded(string? refusal)
    {
        // Nor while the folder's drive is not connected (#1068), with its ordinary help.
        AddCourseButton.IsEnabled = refusal is null && TheFoldersDriveIsThere;
        if (_newReferenceCourseItem is not null) _newReferenceCourseItem.IsEnabled = AddCourseButton.IsEnabled;
        ToolTipService.SetToolTip(AddCourseButton, refusal ?? "Add a course or club");
        AutomationProperties.SetHelpText(AddCourseButton, refusal ?? "");   // read aloud, unlike a tooltip
        _window.LookAtTheTipsSoon();
    }

    public async Task OpenNewCourseWizard(string? autoCreateCode = null, string? autoSections = null, bool forReference = false)
    {
        // #473: every way in (the + button, the empty pane's "New Course…",
        // the automation hooks) — the button is greyed, this is what the
        // others meet. Before the wizard opens, so nothing is typed in vain.
        if (ToolchainReadiness.Refusal(Workspace.WorkspacePath) is { } notReady)
        {
            await ShowError("Cannot Add a Course Yet", notReady);
            return;
        }
        // Which folder this confirmation belongs to, taken BEFORE it goes up.
        string? askedIn = Workspace.WorkspacePath;
        if (EffectiveXamlRoot is null) return;
        var wizard = new NewCourseDialog(_window, forReference) { XamlRoot = EffectiveXamlRoot };
        if (autoCreateCode is not null) wizard.AutoCreate(autoCreateCode, autoSections);
        while (true)
        {
            try
            {
                await wizard.ShowAsync();
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"OpenNewCourseWizard exception: {ex.Message}");
                return;
            }
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            // The wizard steps aside for Keep Both, Stop or Replace (#1002),
            // since one dialog shows at a time, and comes back with every
            // choice kept: to go on with the answer, or after Stop as it was.
            if (wizard.TakeTheQuestion() is not { } taken) break;
            wizard.GoOnWith(await AskAboutTheTakenName(taken));
            await TheSlotIsFree();
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        }
        Workspace.Reload();
        _window.ApplyState();
        // The new course is opened and its Section 1 selected (#1165, ruling
        // 211.13); a course kept for reference is selected itself.
        if (wizard.CreatedCourseCode is { } code && AfterCreateCourse.Selects(code, Workspace.Courses) is { } made)
        {
            Workspace.Selection = made;
            RevealTheSelection();
        }
    }

    public async Task OpenAddSectionDialog(Course course)
    {
        // Belt to the menu's braces: adding a section re-runs the course
        // setup, which rewrites folders a live preview or publish may be
        // mid-copy of. Decline while the course is busy anywhere.
        // A Rename Unit Word of the course first, at the click (#949 E7
        // review, MEDIUM 2; the mac's whenTheUnitWordIsRenamed): Round 23
        // number 2's sentence, for the number the dialog would offer.
        if (Workspace.WorkspacePath is { } unitWordIn
            && SectionAdder.WaitsForTheUnitWord(unitWordIn, course) is { } unitWord)
        {
            await ShowError(AlertTitles.CourseBusyNow(course.Code), unitWord);
            return;
        }
        // A Rename folder of the course first, at the click (#899 W8b-19a2).
        if (Workspace.WorkspacePath is { } renamingIn
            && CourseActivity.FolderRenameRefusal(renamingIn, course.Code) is { } renaming)
        {
            await ShowError(AlertTitles.CourseBusyNow(course.Code), renaming);
            return;
        }
        if (Workspace.WorkspacePath is { } folder
            && (CourseActivity.IsPreviewingOrPublishing(folder, course.Code)
                || CourseActivity.IsBeingDeployedElsewhere(folder, course.Code)))   // another program's deploy too (ruling 209.19)
        {
            await ShowError(AlertTitles.CourseBusyNow(course.Code),
                "Adding a section rewrites the course's folders and files, and a " +
                "preview or deploy of this course is still using them. Try again when it finishes.");
            return;
        }
        if (Workspace.WorkspacePath is { } heldIn
            && CourseActivity.AssistHoldRefusal(heldIn, course.Code, CourseActivity.StructuralWork.AddSection) is { } held)
        {
            await ShowError(AssistWording.CourseIsAlreadyBeingRevised(course.Code), held);
            return;
        }
        // Which folder this confirmation belongs to, taken BEFORE it goes up.
        string? askedIn = Workspace.WorkspacePath;
        if (EffectiveXamlRoot is null) return;
        var dialog = new AddSectionDialog(course) { XamlRoot = EffectiveXamlRoot };
        void OwnerClosed(object sender, WindowEventArgs args) => dialog.LetGo();
        _window.Closed += OwnerClosed;
        try
        {
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"OpenAddSectionDialog exception: {ex.Message}");
            return;
        }
        finally
        {
            dialog.LetGo();
            _window.Closed -= OwnerClosed;
        }
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (dialog.AddedNumber is { } number)
        {
            Workspace.Reload();
            _window.ApplyState();
            Workspace.Selection = new SidebarSelection.SectionItem(course.Code, number);
        }
    }

    /// <summary>
    /// Rename Course. One that is stopped by another change, or at the folder
    /// itself, says why with Try Again (rulings 227.6 and 227.7): from the
    /// start, so whatever can stand in its way is looked at again, with the
    /// code already typed. Stopped before there was one, it asks for it.
    /// </summary>
    public async Task OpenRenameCourseDialog(Course course)
    {
        string? typed = null;
        while (true)
        {
            if (Workspace.WorkspacePath is not { } folder) return;
            // Never a course kept for reference, from ANY route (#241): its folder
            // and its code are allowed to disagree only there.
            if (ReferenceCourse.IsKeptForReference(course)) return;
            // Which folder this confirmation belongs to, taken BEFORE it goes up.
            string? askedIn = folder;
            // A Rename Unit Word of the course first, at the click (#949 E7
            // review, MEDIUM 2; the mac's rename).
            CourseRenameStopped? stopped = CourseRenamer.UnitWordRenameRefusal(folder, course.Code);
            if (stopped is null)
            {
                if (await SaidWhyItCannotBeRenamedNow(course, folder)) return;
                typed ??= await AskForTheNewCode(course, folder);
                if (typed is null) return;
                stopped = await RenameTheCourse(course, typed, folder);
            }
            if (stopped is null) return;
            if (!await AskToTryAgain(stopped.Title, stopped.Message, CourseRenameStopped.CancelButton)) return;
            await TheSlotIsFree();
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            // The course as the list has it now, which may have been read
            // again while the message was up.
            foreach (Course listed in Workspace.Courses)
            {
                if (listed.Code != course.Code || ReferenceCourse.IsKeptForReference(listed)) continue;
                course = listed;
                break;
            }
        }
    }

    /// <summary>The refusals that trying again would not help, each in its own words with OK; true when one was said.</summary>
    private async Task<bool> SaidWhyItCannotBeRenamedNow(Course course, string folder)
    {
        // A Rename folder of the course first, at the click (#899 W8b-19a2).
        if (CourseActivity.FolderRenameRefusal(folder, course.Code) is { } renaming)
        {
            await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), renaming);
            return true;
        }
        if (CourseActivity.IsPreviewingOrPublishing(folder, course.Code)
            || CourseActivity.IsBeingDeployedElsewhere(folder, course.Code))   // another program's deploy too (ruling 209.19)
        {
            await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), $"{course.Code} is previewing or deploying right now. Stop that first, then rename.");
            return true;
        }
        // Until #468 an assistant's hold was told "is previewing or deploying"
        // here too — the wrong cause. Each now in its own words.
        if (CourseActivity.AssistHoldRefusal(folder, course.Code, CourseActivity.StructuralWork.Rename) is { } held)
        {
            await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), held);
            return true;
        }
        return false;
    }

    /// <summary>The Rename dialog: the code as it was typed, or null when there is nothing to rename to.</summary>
    /// <param name="askedIn">The working folder the rename was asked for in.</param>
    private async Task<string?> AskForTheNewCode(Course course, string askedIn)
    {
        // A course the Filter box hides comes back into the list, as on the mac,
        // whose rename field is in the course's row (ruling 213.10, #1164).
        if (!Workspace.FilteredCourses.Any(shown => shown.Code == course.Code)) FilterBox.Text = "";

        var codeBox = new TextBox
        {
            Text = course.Code,
            PlaceholderText = "e.g. ICS3U",
            MaxWidth = 300,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        // A name of its own, the mac's (#1012, #1020): the placeholder is an
        // example, not what the box is.
        AutomationProperties.SetName(codeBox, "Course code");
        AutomationProperties.SetAutomationId(codeBox, "renameField");
        codeBox.SelectAll();

        var entry = new RefusedEntry(codeBox, "renameCourseProblem");

        var content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock
                {
                    Text = $"Choose a new course code for {course.Code}. Letters, numbers, spaces and dashes up to 12 characters are allowed.",
                    TextWrapping = TextWrapping.Wrap,
                },
                entry,
            },
        };

        var dialog = new ContentDialog
        {
            Title = $"Rename {course.Code}",
            Content = content,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(dialog, DialogHelpPages.RenameCourse);

        void Validate()
        {
            string typed = codeBox.Text;
            var (problem, _) = CourseCodeValidator.Validate(typed, Workspace.Courses.Select(c => c.Code), course.Code);
            entry.Show(problem);
            DialogButtons.EnablePrimary(dialog, problem is null && CourseCodeValidator.Normalize(typed).Length > 0);
        }

        codeBox.TextChanged += (_, _) => Validate();
        Validate();

        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return null;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return null;

        string requestedCode = codeBox.Text.Trim();
        string newNormalized = CourseCodeValidator.Normalize(requestedCode);
        if (string.IsNullOrEmpty(newNormalized) || newNormalized == course.Code) return null;
        return requestedCode;
    }

    /// <summary>
    /// Asks about Obsidian when the course is open there, then renames. The
    /// answer is what stopped it, for the caller to say with Try Again once
    /// Obsidian's vaults are open again; null when it was renamed, or ended
    /// some other way, already said.
    /// </summary>
    private async Task<CourseRenameStopped?> RenameTheCourse(Course course, string requestedCode, string folder)
    {
        // Which folder this confirmation belongs to, taken BEFORE it goes up.
        string? askedIn = folder;
        string newNormalized = CourseCodeValidator.Normalize(requestedCode);
        string coursesDir = Path.Combine(folder, "courses");
        string renamedFolder = Path.Combine(coursesDir, newNormalized);

        // Off the UI thread (#899 Win-27, the mac's pm-5): the step is planned
        // and made on a worker while the course is claimed under its old code
        // and its new one, so the course's row shows its ring with the
        // course's words (FolderRenameChanged refreshes it), everything that
        // would reach the course is greyed or refused, a quit waits, and the
        // rest of the window keeps working. This pane touches the model only
        // before the wait and after it (the worker sets only the course's
        // settings record, FinishRecord, while the claim greys those
        // settings; the reload follows); the claim goes back once the course
        // shows under its new code, or as a failure leaves here.
        async Task<bool> RenameNow()
        {
            using CourseRenamer.UnderWay run = await CourseRenamer.RenameUnderWayAsync(course, requestedCode, coursesDir, Workspace.Courses.Select(c => c.Code).ToList());
            var outcome = run.Outcome;

            // Asked again after the step (#899 Win-27 review, MEDIUM 1): the
            // step can take seconds with no dialog up, and File > Open Working
            // Folder and Ctrl+O stay live, so the window may now show another
            // folder. That folder is never reloaded, selected in or refreshed
            // by this rename (a course code it does not have is #162's "Course
            // Not Found"). The claim goes back either way, and what happened is
            // still told, as Get Ready and the links checklist tell what their
            // press did after the folder moved: the notice and any failure name
            // the course, so they stay true.
            if (askedIn is not null)
                SectionVisits.Shared.FollowRename(askedIn, course.Code, outcome.NewCode, course.SectionNumbers);
            bool folderMoved = TheFolderMovedUnderThisConfirmation(askedIn);
            if (!folderMoved)
            {
                Workspace.Reload();
                _window.ApplyState();
                Workspace.Selection = new SidebarSelection.CourseItem(outcome.NewCode);
                Refresh();
            }
            // The course shows under its new code (or its folder is no longer
            // shown): the claim goes back. Leaving here again is harmless.
            run.Dispose();

            if (CourseRenamer.NoticeAfterRenaming(outcome) is { } notice)
            {
                var noticeDialog = new ContentDialog
                {
                    Title = notice.Title,
                    Content = notice.Message,
                    CloseButtonText = "OK",
                };
                _ = ShowDialogSafelyAsync(noticeDialog);
            }
            return true;
        }

        try
        {
            // Asked only when this course is open there (#1166, ruling 211.16).
            IReadOnlyList<string> openVaults = ObsidianFigureAddOnsOffer.VaultsOpen(FolderActions.ObsidianIsRunning, FolderActions.ReadObsidianRegistry());
            if (!RenameCourseObsidianQuestion.Asks(course.DirectoryPath, openVaults))
            {
                // A running Obsidian writes its own list back when it quits, so
                // its list is left alone then (#581 review). Not added, then or
                // because the list could not be read whole: the course's next
                // Open in Obsidian adds it, or says why it cannot (#1008).
                if (await RenameNow() && FolderActions.ObsidianIsInstalled && !FolderActions.ObsidianIsRunning)
                    _ = FolderActions.RegisterVault(renamedFolder);
                return null;
            }

            var obsidianDialog = new ContentDialog
            {
                Title = RenameCourseObsidianQuestion.TitleText(course.Code),
                Content = FormBuilders.DialogExplanation(RenameCourseObsidianQuestion.QuestionText(openVaults.Count)),
                PrimaryButtonText = RenameCourseObsidianQuestion.ButtonText,
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
            };
            AutomationProperties.SetAutomationId(obsidianDialog, "renameCourseObsidianQuestion");
            // The folder is asked about after the yes, and again once Obsidian
            // has closed: that wait is up to about eight seconds (#581) with no
            // dialog on screen, so Ctrl+O is live. Another folder chosen by
            // then: nothing is renamed, and Obsidian's vaults open again where
            // they were, as the question said they would.
            RenameCourseObsidianQuestion.Ended ended = await RenameCourseObsidianQuestion.AskThenRenameAsync(
                course.DirectoryPath, renamedFolder, openVaults,
                ask: async () => await ShowDialogSafelyAsync(obsidianDialog) == ContentDialogResult.Primary,
                quit: () => FolderActions.QuitObsidianAndWait(),
                stillRunning: () => FolderActions.ObsidianIsRunning,
                register: renamedTo => { if (FolderActions.ObsidianIsInstalled) _ = FolderActions.RegisterVault(renamedTo); },
                reopen: FolderActions.ReopenVaults,
                stillHere: () => !TheFolderMovedUnderThisConfirmation(askedIn),
                rename: async () => !TheFolderMovedUnderThisConfirmation(askedIn) && await RenameNow());
            if (ended == RenameCourseObsidianQuestion.Ended.ObsidianDidNotClose)
                await ShowError(RenameCourseObsidianQuestion.DidNotCloseTitle, RenameCourseObsidianQuestion.DidNotCloseText(course.Code));
            return null;
        }
        catch (CourseRenameStopped stopped)
        {
            // Obsidian's vaults are open again by now, where they were.
            return stopped;
        }
        catch (Exception ex)
        {
            // For the course asked about, not the row selected by now; in its
            // turn, since the window stays live while the course renames.
            await ShowError(CourseRenamer.CouldNotRenameTitle(course.Code), ex.Message, waitForTheSlot: true);
            return null;
        }
    }
}
