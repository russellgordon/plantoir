using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// Copy a Page from This Course… (#247, #384; mac <c>CopyPageSheet</c>). Three
/// questions — which page, into which course, which folder — then, when the
/// page links to others, a checklist in the FUTURE tense whose numbers follow
/// the ticks, then the result; a full disk leaves it where Copy was pressed,
/// to be tried again (ruling 222.1). Every rule is <see cref="CoursePageCopy"/>'s and
/// every sentence <see cref="CopyPageWording"/>'s; this file is the drawing.
/// </summary>
/// <remarks>
/// <para><b>One scroll region (#384).</b> On the checklist and on the result,
/// the rows AND every sentence that grows with the page count (skips, links
/// leading nowhere, pictures lines) are in ONE <see cref="ScrollViewer"/> with
/// a <see cref="FrameworkElement.MaxHeight"/>; the heading, "Copies start
/// hidden…", the backup line and the buttons stay outside it. The mac capped
/// only the rows first, and ~70 sentences pushed its buttons off the screen.</para>
///
/// <para><b>The page picker does not open on focus</b> — it suggests only on
/// typing (<see cref="AutoSuggestionBoxTextChangeReason.UserInput"/>): a list
/// that opens the moment the dialog appears covers the questions under it.</para>
///
/// <para><b>The checklist's ROWS do not move</b>: they are the first plan's
/// candidates; ticking re-plans and repaints only the numbers and sentences
/// below them. One backup per dialog, however many times "Copy another" is
/// pressed (<see cref="CoursePageCopy.Session"/>).</para>
///
/// <para>AutomationIds: <c>copyPagePicker</c>, <c>copyPageDestination</c>,
/// <c>copyPageFolder</c>, <c>copyPageAlsoLinked</c>, <c>copyPageScroll</c>,
/// <c>copyPageRow:&lt;name&gt;</c>, <c>copyPagePrimary</c>, <c>copyPageClose</c>.</para>
/// </remarks>
public sealed class CopyAPageDialog
{
    public const string ScrollAutomationId = "copyPageScroll";
    public const string PrimaryAutomationId = "copyPagePrimary";
    public const string CloseAutomationId = "copyPageClose";

    /// <summary>The scroll region's ceiling on the checklist and on the result (the mac's 380 and 320 points).</summary>
    public const double ChecklistMaxHeight = 380, ResultMaxHeight = 320;

    private enum Stage { Ask, Checklist, Result }

    private readonly Course _source;
    private readonly List<Course> _destinations;
    private readonly List<string> _offered;
    private readonly string _workspacePath;
    // The window that shows the dialog: its closing lets go of the rename
    // notice too (a window closed with the dialog up raises no dialog Closed).
    private readonly Window _owner;
    private readonly CoursePageCopy.Session _session;
    private readonly ContentDialog _dialog;
    private Stage _stage = Stage.Ask;

    /// <summary>
    /// Whether the copy is under way. While it is, Cancel is greyed and the
    /// dialog refuses to close, Escape included, so what happened is always
    /// shown and a second copy cannot be started beside it (#1064's review;
    /// the mac's sheet: Cancel disabled, <c>interactiveDismissDisabled</c>).
    /// </summary>
    private bool _copyIsRunning;

#if DEBUG
    /// <summary>
    /// A UI test's (#1064): when set, every copy holds before anything is saved
    /// or written, until this release file exists. Set only by the app's
    /// <c>--copy-a-page-holds-for-tests</c>, in <c>App.xaml.cs</c>'s Debug block.
    /// </summary>
    public static string? CopyHoldsForTestsUntil { get; set; }
#endif

    private readonly AutoSuggestBox _picker = new() { Header = Say("whichPage"), PlaceholderText = Say("pagePickerPrompt") };
    private readonly ComboBox _destination = new() { Header = Say("whichCourse"), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _folder = new() { Header = Say("whichFolder"), HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _alsoLinked = new() { Content = Say("alsoCopyLinkedPages"), IsChecked = true };
    private readonly TextBlock _askNote = new() { TextWrapping = TextWrapping.Wrap };
    private string? _chosenPage;

    private CoursePageCopy.Request? _request;
    private CoursePageCopy.Plan? _firstPlan;
    private CoursePageCopy.Plan? _plan;
    private readonly HashSet<string> _unticked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CheckBox> _rowBoxes = new(StringComparer.Ordinal);
    private StackPanel _sentences = new();
    private StackPanel? _askPanel;

    // What a full disk stopped (ruling 222.1), at the stage where Copy was pressed.
    private readonly CopyPageStoppedPanel _askStopped = new();
    private CopyPageStoppedPanel _checklistStopped = new();
    private ScrollViewer? _checklistScroll;
    private bool _painting;
    private TextBlock _header = new();

    private static string Say(string key, params (string, string)[] fills) => CopyPageWording.Say(key, fills);

    private CopyAPageDialog(Course source, IEnumerable<Course> courses, string workspacePath, Window owner)
    {
        _source = source;
        _owner = owner;
        _workspacePath = workspacePath;
        _destinations = CoursePageCopy.Destinations(source, courses);
        _offered = CoursePageCopy.Offered(source);
        _session = new CoursePageCopy.Session(destination =>
            CourseArchiver.BackUpCourse(destination, Workspace.CoursesDirectory(workspacePath), new BackupOccasion.BeforeAnAction()));
        _dialog = new ContentDialog
        {
            Title = Say("sheetTitle", ("course", ReferenceCourse.NameWithYear(source, DateOnly.FromDateTime(DateTime.Today)))),
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(_dialog, DialogHelpPages.CopyAPage);
        // The template's buttons are named once, but NOT once only: Opened can
        // fire before the template's buttons exist, and a button can be
        // re-realised later, so the ids were lost now and then (runs 17 and 18
        // of bundle 11 found Cancel as "CloseButton"). So: tagged on Opened and
        // on every layout pass while the dialog is up, and each button re-tags
        // itself whenever it is loaded again.
        _dialog.Opened += (_, _) => TagButtons();
        _dialog.LayoutUpdated += TagWhileUntagged;
        _dialog.Closed += (_, _) => _dialog.LayoutUpdated -= TagWhileUntagged;
        // #1067 W2: the first stage follows a Rename folder's claim as it
        // begins and ends, in any window: the event is raised on the thread
        // that changed the claim, so the note is redrawn on the dialog's own.
        // Let go on close (the event is static): the dialog's own, and the
        // window's, which is the one a window closed with the dialog up and
        // the marketing capture's dialog (never closed by itself) reach.
        CourseActivity.FolderRenameChanged += FolderRenameChanged;
        CourseActivity.UndoHoldsChanged += AnotherChangeMoved;   // a whole-course change outside Undo (#1070)
        // #1152: and a deploy, by this app or by another program.
        CourseActivity.PublishChanged += DeployChanged;
        LeaseWatcher.Changed += DeployChanged;
        _dialog.Closed += (_, _) => LetGo();
        _owner.Closed += OwnerClosed;
        _dialog.Closing += (_, args) => { if (_copyIsRunning) args.Cancel = true; };
        _dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;            // the press never closes the dialog, and holds no deferral across the copy (#1064)
            if (_copyIsRunning) return;
            await PrimaryPressed();
        };

        AutomationProperties.SetAutomationId(_picker, "copyPagePicker");
        AutomationProperties.SetAutomationId(_destination, "copyPageDestination");
        AutomationProperties.SetAutomationId(_folder, "copyPageFolder");
        AutomationProperties.SetAutomationId(_alsoLinked, "copyPageAlsoLinked");
        _picker.TextChanged += (box, args) =>
        {
            // Suggest only on typing — never on focus (the list would cover the questions).
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            string typed = box.Text.Trim();
            var matches = _offered.Where(p => typed.Length == 0 || p.Contains(typed, StringComparison.OrdinalIgnoreCase))
                .Select(Shown).ToList();
            box.ItemsSource = matches.Count > 0 ? matches : new List<string> { Say("noPagesMatch") };
            _chosenPage = _offered.FirstOrDefault(p => Shown(p).Equals(box.Text, StringComparison.Ordinal));
            RefreshAsk();
        };
        // Escape is never trapped (#491 item 1): measured, the AutoSuggestBox
        // swallows every Escape, list open or not. While its list is drawn the
        // press closes the list (WinUI's own handling); otherwise the dialog
        // closes, as its Cancel would.
        _picker.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Escape) return;
            if (PickerEscape.For(_picker.IsSuggestionListOpen) != PickerEscape.Result.LetTheDialogHaveIt) return;
            args.Handled = true;
            _dialog.Hide();
        };
        _picker.SuggestionChosen += (_, args) =>
        {
            _chosenPage = _offered.FirstOrDefault(p => Shown(p) == args.SelectedItem as string);
            PreferTheSourceFolder();
            RefreshAsk();
        };
        _destination.ItemsSource = _destinations.Select(c => ReferenceCourse.ShownCode(c)).ToList();
        _destination.SelectionChanged += (_, _) => { FillFolders(); RefreshAsk(); };
        _folder.SelectionChanged += (_, _) => RefreshAsk();
        if (_destinations.Count > 0) _destination.SelectedIndex = 0;
        _askStopped.ReturnPressed += ReturnOnTheStoppedPages;
        ShowAsk();
    }

    /// <summary>Return on the table of pages is Copy, the default button, as anywhere else in the dialog.</summary>
    private async void ReturnOnTheStoppedPages()
    {
        if (_dialog.IsPrimaryButtonEnabled && !_copyIsRunning) await PrimaryPressed();
    }

    private void FolderRenameChanged() => _dialog.DispatcherQueue.TryEnqueue(RefreshAsk);

    private void AnotherChangeMoved() => _dialog.DispatcherQueue.TryEnqueue(() =>
    {
        RefreshAsk();
        RefreshChecklistCopy();
    });

    private void DeployChanged() => _dialog.DispatcherQueue.TryEnqueue(RefreshAsk);

    private void OwnerClosed(object sender, WindowEventArgs args) => LetGo();

    /// <summary>Lets go of the rename's and the deploys' notices and of the window's close; safe to call twice.</summary>
    private void LetGo()
    {
        CourseActivity.FolderRenameChanged -= FolderRenameChanged;
        CourseActivity.UndoHoldsChanged -= AnotherChangeMoved;
        CourseActivity.PublishChanged -= DeployChanged;
        LeaseWatcher.Changed -= DeployChanged;
        _owner.Closed -= OwnerClosed;
    }

    /// <summary>A page as the picker lists it: grouped by folder, folder first.</summary>
    private static string Shown(string relative) => relative.Replace("/", " › ")[..^3];

    private Course? Destination => _destination.SelectedIndex >= 0 ? _destinations[_destination.SelectedIndex] : null;

    private void FillFolders()
    {
        _folder.ItemsSource = Destination is { } d ? CoursePageCopy.FoldersOffered(d) : new List<string>();
        PreferTheSourceFolder();
    }

    /// <summary>The folder question starts on the page's own folder when the destination has one of that name.</summary>
    private void PreferTheSourceFolder()
    {
        if (_folder.ItemsSource is not List<string> folders || folders.Count == 0) return;
        string own = _chosenPage?.Split('/')[0] ?? "";
        int at = folders.FindIndex(f => f.Equals(own, StringComparison.OrdinalIgnoreCase));
        _folder.SelectedIndex = at >= 0 ? at : Math.Max(0, _folder.SelectedIndex);
    }

    // ---- Stage 1: the three questions -------------------------------------

    private void ShowAsk()
    {
        _stage = Stage.Ask;
        _dialog.PrimaryButtonText = "Copy";
        _dialog.CloseButtonText = _session.BackupName is null ? "Cancel" : "Done";
        // Built once and shown again on "Copy another": a control can have only one parent.
        if (_askPanel is null)
        {
            var questions = new StackPanel { Spacing = 10 };
            questions.Children.Add(_picker);
            questions.Children.Add(_destination);
            questions.Children.Add(_folder);
            questions.Children.Add(_alsoLinked);
            questions.Children.Add(_askNote);
            foreach (string key in new[] { "copiesStartHidden", "datesAreKept", "nothingIsWrittenOver" })
                questions.Children.Add(new TextBlock { Text = Say(key), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
            // In a window too short for all of it, the questions scroll and
            // what a full disk stopped stays above the buttons.
            ScrollViewer scroll = Scroll(questions, double.PositiveInfinity, "copyPageQuestionsScroll");
            _askPanel = new StackPanel { Spacing = 10, MinWidth = 440 };
            _askPanel.Children.Add(scroll);
            _askPanel.Children.Add(_askStopped);
            DialogScroller.KeepTheRestOnScreen(_dialog, _askPanel, scroll);
        }
        _dialog.Content = _askPanel;
        RefreshAsk();
    }

    private void RefreshAsk()
    {
        // Nor while a copy from this stage runs: a notice must not make Copy live again beside it.
        if (_stage != Stage.Ask || _copyIsRunning) return;
        // A Rename folder of the source (first) or of the destination (last)
        // greys Copy with its sentence (#1067 W2, the mac's CopyPageSheet.refusal),
        // as a deploy of the destination does (#1152).
        string? waits = CoursePageCopy.WhyCopyWaits(_workspacePath, _source, _offered.Count, _destinations.Count, Destination);
        StatusColour.SayWhyItWaits(_askNote, waits ?? "");
        _askNote.Visibility = waits is null ? Visibility.Collapsed : Visibility.Visible;
        DialogButtons.EnablePrimary(_dialog, waits is null && _chosenPage is not null && _folder.SelectedItem is string
            && !CoursePageCopy.AnotherChangeGreysCopy(_workspacePath, _source, Destination));
    }

    // ---- Stage 2: the checklist, in the future tense ------------------------

    private void ShowChecklist()
    {
        _stage = Stage.Checklist;
        _dialog.PrimaryButtonText = "Copy";
        _dialog.CloseButtonText = "Cancel";
        _rowBoxes.Clear();
        var outer = new StackPanel { Spacing = 10, MinWidth = 440 };
        _header = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] };
        outer.Children.Add(_header);

        var inside = new StackPanel { Spacing = 6 };
        var chosen = _firstPlan!.Pages.FirstOrDefault(p => p.IsChosen);
        if (chosen is not null) inside.Children.Add(Row(chosen.Name + " — " + Say("thePageYouChose"), chosen.Name, enabled: false));
        foreach (string name in _firstPlan.LinkedPageRows) inside.Children.Add(Row(name, name, enabled: true));
        _sentences = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        inside.Children.Add(_sentences);
        ScrollViewer scroll = Scroll(inside, ChecklistMaxHeight, ScrollAutomationId);
        _checklistScroll = scroll;
        outer.Children.Add(scroll);

        outer.Children.Add(new TextBlock { Text = Say("copiesStartHidden"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        var stopped = new CopyPageStoppedPanel();
        stopped.ReturnPressed += ReturnOnTheStoppedPages;
        _checklistStopped = stopped;
        outer.Children.Add(stopped);
        // The checklist gives up height for what a full disk stopped, so that the sentence and the buttons stay in sight.
        DialogScroller.KeepTheRestOnScreen(_dialog, outer, scroll,
            () => stopped.IsShown ? CopyStoppedByAFullDisk.ChecklistMostTall : ChecklistMaxHeight);
        _dialog.Content = outer;
        RepaintChecklist();
    }

    private CheckBox Row(string text, string name, bool enabled)
    {
        var box = new CheckBox { Content = text, IsChecked = true, IsEnabled = enabled };
        AutomationProperties.SetAutomationId(box, "copyPageRow:" + name);
        box.Checked += (_, _) => { if (_painting) return; _unticked.Remove(name); Replan(); };
        box.Unchecked += (_, _) => { if (_painting) return; _unticked.Add(name); Replan(); };
        _rowBoxes[name] = box;
        return box;
    }

    private static ScrollViewer Scroll(UIElement content, double maxHeight, string automationId)
    {
        var scroll = new ScrollViewer
        {
            Content = content,
            MaxHeight = maxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        AutomationProperties.SetAutomationId(scroll, automationId);
        return scroll;
    }

    private void Replan()
    {
        _plan = CoursePageCopy.MakePlan(_request! with { Unticked = _unticked.ToHashSet() });
        RepaintChecklist();
    }

    /// <summary>Only the numbers and sentences move; the rows stay where the first plan put them.</summary>
    private void RepaintChecklist()
    {
        var plan = _plan!;
        var destination = _request!.Destination;
        string course = ReferenceCourse.ShownCode(destination);
        _header.Text = Say("willCopy", ("pages", plan.Pages.Count.ToString()), ("course", course), ("folder", _request.IntoFolder));
        var required = plan.Pages.Where(p => p.Required && !p.IsChosen).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        string? chosen = plan.Pages.FirstOrDefault(p => p.IsChosen)?.Name;
        _painting = true;
        try
        {
            foreach (var (name, box) in _rowBoxes)
            {
                // Shown inside a page that comes: ticked and fixed while it does.
                if (required.Contains(name)) { box.IsChecked = true; box.IsEnabled = false; }
                else box.IsEnabled = name != chosen;
            }
        }
        finally { _painting = false; }
        _sentences.Children.Clear();
        if (required.Count > 0) Add(_sentences, Say("embeddedPagesAlwaysComeAlong"));
        int brought = plan.Brought.Count();
        if (brought > 0)
            Add(_sentences, Say("willBringPicturesAndFilesInAll", ("count", brought.ToString()), ("size", CoursePageCopy.SizeText(plan.BytesBrought))));
        int renamed = plan.Media.Count(m => m.Kind == CoursePageCopy.MediaKind.Renamed);
        if (renamed > 0) Add(_sentences, Say("picturesWillComeInUnderANewName", ("count", renamed.ToString())));
        foreach (var skip in plan.Skipped)
            Add(_sentences, Say(CopyPageWording.KeyFor(CoursePageCopy.FutureOf(skip.Reason), _request?.Source.Configuration.ClassNoun ?? ClassNoun.Class), ("page", skip.Name)));
        if (plan.LinksLeadingNowhere.Count > 0) Add(_sentences, CopyPageWording.Names(plan.LinksLeadingNowhere));
        RefreshChecklistCopy();
    }

    /// <summary>The checklist's Copy: live with a page to copy, greyed while either course is changed whole outside Undo (#1070).</summary>
    private void RefreshChecklistCopy()
    {
        if (_stage != Stage.Checklist || _copyIsRunning) return;
        DialogButtons.EnablePrimary(_dialog, _plan!.Pages.Count > 0
            && !CoursePageCopy.AnotherChangeGreysCopy(_workspacePath, _source, _request!.Destination));
    }

    private static void Add(Panel panel, string text) =>
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

    // ---- Pressing Copy -------------------------------------------------------

    private async Task PrimaryPressed()
    {
        _askStopped.Show(null);
        _checklistStopped.Show(null);
        switch (_stage)
        {
            case Stage.Ask:
                if (Destination is not { } destination || _chosenPage is null || _folder.SelectedItem is not string folder) return;
                // A Rename folder of the source (#1067 W2) or of the
                // destination (#899 W8b-19a4b) refuses the copy at the press,
                // before anything is planned; the source is asked first.
                if (CourseActivity.FolderRenameRefusal(_workspacePath, _source.Code) is { } sourceRenaming) { ShowRefusal(sourceRenaming); return; }
                if (CourseActivity.FolderRenameRefusal(_workspacePath, destination.Code) is { } renaming) { ShowRefusal(renaming); return; }
                if (CoursePageCopy.WhyAnotherChangeWaits(_workspacePath, _source, destination, _chosenPage) is { } changing) { ShowRefusal(changing); return; }
                _unticked.Clear();
                _request = new CoursePageCopy.Request(_source, destination, _chosenPage, folder, _alsoLinked.IsChecked == true);
                _firstPlan = _plan = CoursePageCopy.MakePlan(_request);
                if (_request.AlsoCopiesLinkedPages && _firstPlan.LinkedPageRows.Count > 0) { ShowChecklist(); return; }
                await CopyNow();
                return;
            case Stage.Checklist:
                await CopyNow();
                return;
            case Stage.Result:
                _chosenPage = null;
                _picker.Text = "";
                ShowAsk();
                return;
        }
    }

    private async Task CopyNow()
    {
        var request = _request! with { Unticked = _unticked.ToHashSet() };
        var plan = _plan!;
        var destination = request.Destination;
        // Asked again immediately before the write, and before the deploy: a
        // Rename folder may have begun in another window while the checklist
        // was up. Refused, nothing is written and no backup is taken. The
        // source first (#1067 W2), then the destination.
        if (CourseActivity.FolderRenameRefusal(_workspacePath, _source.Code) is { } sourceRenaming) { ShowRefusal(sourceRenaming); return; }
        if (CourseActivity.FolderRenameRefusal(_workspacePath, destination.Code) is { } renaming) { ShowRefusal(renaming); return; }
        // A whole-course change outside Undo of either (#1070), here, at the press before the checklist, and in Copy after the backup.
        if (CoursePageCopy.WhyAnotherChangeWaits(_workspacePath, _source, destination, request.Page) is { } changing) { ShowRefusal(changing); return; }
        string course = ReferenceCourse.ShownCode(destination);
        // Read now: "Saving a copy…" takes the checklist off the dialog.
        object pressedAt = _dialog.Content;
        IReadOnlyList<CoursePageCopy.Skip> leftOutOnTheChecklist = _stage == Stage.Checklist ? plan.Skipped : [];
        _copyIsRunning = true;
        // The checklist may stay up while it copies: no tick changes under a copy.
        if (_checklistScroll is not null) _checklistScroll.IsEnabled = false;
        DialogButtons.EnablePrimary(_dialog, false);
        DialogButtons.EnableClose(_dialog, false);
        if (_session.BackupName is null)
            _dialog.Content = new TextBlock { Text = Say("savingACopyFirst", ("course", course)), TextWrapping = TextWrapping.Wrap };

        // Asked immediately before the first write, and only the narrow
        // "is a deploy running" question: a preview only reads.
        bool IsDeploying() =>
            CourseActivity.IsPublishing(_workspacePath, destination.Code)
            || WorkLease.HeldBy(_workspacePath, destination.Code).Contains(WorkLease.Publishing);
        bool deploying = IsDeploying();
        try
        {
#if DEBUG
            await Task.Run(() => LinksChecklistDialog.HoldForTestsUntil(CopyHoldsForTestsUntil));
#endif
            var outcome = await Task.Run(() => CoursePageCopy.Copy(plan, request, _session, () => deploying));
            if (CopyStoppedByAFullDisk.Of(outcome, leftOutOnTheChecklist, request.Source.Configuration.ClassNoun, destination.Code) is { } stopped)
                ShowThatTheDiskIsFull(stopped, pressedAt);
            else ShowResult(outcome, request);
        }
        finally
        {
            _copyIsRunning = false;
            DialogButtons.EnableClose(_dialog, true);
            if (_checklistScroll is not null) _checklistScroll.IsEnabled = true;
            // Back at the questions, Copy is as they say now: a deploy may have begun meanwhile.
            RefreshAsk();
            DialogButtons.FocusTheAnswer(_dialog);   // last: both buttons were grey while it copied
        }
    }

    /// <summary>
    /// A full disk stopped the copy and nothing was created (ruling 222.1):
    /// back where Copy was pressed, the answers and the ticks as they were,
    /// with what was not copied above the buttons. Copy tries again, with no
    /// second backup (<see cref="CoursePageCopy.Session"/>).
    /// </summary>
    private void ShowThatTheDiskIsFull(CopyStoppedByAFullDisk stopped, object pressedAt)
    {
        _dialog.Content = pressedAt;
        (_stage == Stage.Checklist ? _checklistStopped : _askStopped).Show(stopped);
        DialogButtons.EnablePrimary(_dialog, true);
    }

    // ---- Stage 3: the result, in the past tense -----------------------------

    private void ShowResult(CoursePageCopy.Outcome outcome, CoursePageCopy.Request request)
    {
        _stage = Stage.Result;
        string course = ReferenceCourse.ShownCode(request.Destination);
        if (outcome.RefusedForAChange is { } changing)
        {
            ShowRefusal(changing);
            return;
        }
        if (outcome.Refusal is { } refusal)
        {
            ShowRefusal(Say(refusal, ("course", course)));
            return;
        }
        var outer = new StackPanel { Spacing = 10, MinWidth = 440 };
        outer.Children.Add(new TextBlock
        {
            Text = outcome.PagesCreated.Count > 0
                ? Say("copiedInto", ("pages", outcome.PagesCreated.Count.ToString()), ("course", course), ("folder", request.IntoFolder))
                : Say("nothingWasCopied"),
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
        });

        var inside = new StackPanel { Spacing = 6 };
        int brought = outcome.MediaCreated.Count;
        if (brought > 0)
            Add(inside, Say("willBringPicturesAndFiles", ("count", brought.ToString()), ("size", CoursePageCopy.SizeText(_plan!.BytesBrought))));
        if (outcome.MediaReused.Count > 0) Add(inside, Say("picturesAlreadyThere", ("count", outcome.MediaReused.Count.ToString())));
        if (outcome.MediaRenamed.Count > 0) Add(inside, Say("picturesBroughtInUnderANewName", ("count", outcome.MediaRenamed.Count.ToString())));
        // Round 23 number 1, in the mac's order (#949 E7): the pages refused for
        // another change as a list, the wait once straight after them, then the other skips.
        foreach (string line in CopyPageWording.SkipLines(outcome.Skipped, outcome, request.Source.Configuration.ClassNoun, request.Destination.Code))
            Add(inside, line);
        if (outcome.LinksLeadingNowhere.Count > 0) Add(inside, CopyPageWording.Names(outcome.LinksLeadingNowhere));
        if (inside.Children.Count > 0) outer.Children.Add(Scroll(inside, ResultMaxHeight, ScrollAutomationId));

        if (outcome.BackupName is { } named)
            outer.Children.Add(new TextBlock { Text = Say("theBackupTaken", ("course", course), ("when", named)), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        _dialog.Content = outer;
        _dialog.PrimaryButtonText = Say("copyAnother");
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.CloseButtonText = "Done";
    }

    /// <summary>
    /// A refused copy, in the result stage's place: the sentence, then
    /// Copy Another and Done. Nothing was planned or written.
    /// </summary>
    private void ShowRefusal(string sentence)
    {
        _stage = Stage.Result;
        var outer = new StackPanel { Spacing = 10, MinWidth = 440 };
        Add(outer, sentence);
        _dialog.Content = outer;
        _dialog.PrimaryButtonText = Say("copyAnother");
        DialogButtons.EnablePrimary(_dialog, true);
        _dialog.CloseButtonText = "Done";
        DialogButtons.FocusTheAnswer(_dialog);
    }

    // ---- Plumbing --------------------------------------------------------------

    /// <summary>
    /// Every layout pass while the dialog is up: cheap enough (two walks of a
    /// dialog's tree that stop at the first match, and nothing is set when the
    /// id is already there), and
    /// it catches a button the template made anew, which a Loaded hook on the
    /// old one would not.
    /// </summary>
    private void TagWhileUntagged(object? sender, object e) => TagButtons();

    private void TagButtons()
    {
        Tag("PrimaryButton", PrimaryAutomationId);
        Tag("CloseButton", CloseAutomationId);
    }

    /// <summary>Set the id on the named template button, and again whenever it is loaded anew.</summary>
    private bool Tag(string templateName, string automationId)
    {
        if (FindByName(_dialog, templateName) is not Button button) return false;
        if (AutomationProperties.GetAutomationId(button) != automationId)
        {
            AutomationProperties.SetAutomationId(button, automationId);
            button.Loaded += (_, _) => AutomationProperties.SetAutomationId(button, automationId);
        }
        return true;
    }

    private static DependencyObject? FindByName(DependencyObject root, string name)
    {
        int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var n } && n == name) return child;
            if (FindByName(child, name) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// Shows the dialog for one source course. Its refusals answer before
    /// anything is touched and record nothing; a copy writes one trail line.
    /// </summary>
    public static async Task ShowAsync(Course source, IEnumerable<Course> courses, string workspacePath, Window owner,
                                       Func<ContentDialog, Task<ContentDialogResult?>> show)
    {
        var ui = new CopyAPageDialog(source, courses, workspacePath, owner);
        // Let go of the rename notice however the show ends, even if the
        // dialog never opened (Closed is then never raised).
        try { await show(ui._dialog); }
        finally { ui.LetGo(); }
    }

    /// <summary>
    /// For the marketing pictures only (<c>--stage-scene reference</c>): the
    /// sheet with its three questions answered the way a teacher answers them
    /// — the page whose title is <paramref name="pageTitle"/> chosen, the
    /// destination <paramref name="destinationCode"/> picked, "Also copy the
    /// pages this page links to" left ticked — and Copy NOT pressed. Returns
    /// null when the sheet cannot be put in that state (no such page, no such
    /// destination), so the scene refuses rather than photographing the wrong
    /// sheet. The dialog is shown by the caller and never closes itself.
    /// </summary>
    public static ContentDialog? StagedForCapture(Course source, IEnumerable<Course> courses, string workspacePath, Window owner,
                                                  string pageTitle, string destinationCode)
    {
        var ui = new CopyAPageDialog(source, courses, workspacePath, owner);
        string? page = ui._offered.FirstOrDefault(p =>
            Path.GetFileNameWithoutExtension(p).Equals(pageTitle, StringComparison.OrdinalIgnoreCase));
        int destination = ui._destinations.FindIndex(c =>
            ReferenceCourse.ShownCode(c).Equals(destinationCode, StringComparison.OrdinalIgnoreCase));
        if (page is null || destination < 0) { ui.LetGo(); return null; }
        ui._destination.SelectedIndex = destination;
        ui._chosenPage = page;
        ui._picker.Text = Shown(page);
        ui.PreferTheSourceFolder();
        ui._alsoLinked.IsChecked = true;
        ui.RefreshAsk();
        return ui._dialog;
    }
}
