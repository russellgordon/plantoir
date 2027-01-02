using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Catalogs;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The course settings form: every control edits a key of the same
/// course_config.json the toolchain reads, and unknown keys survive the
/// round trip untouched. Each finished change is written at once, as its own
/// Undo step (#986, <see cref="SettingsAutosave"/>).
/// </summary>
public sealed partial class CourseSettingsView : UserControl
{
    private readonly MainWindow _window;
    private readonly Course _course;
    public string CourseCode => _course.Code;
    private CourseConfiguration Config => _course.Configuration;

    /// <summary>The course this page edits.</summary>
    internal Course Course => _course;

    /// <summary>
    /// After an Edit ▸ Undo or Redo, chosen in any window on this folder,
    /// re-based this page's course on its file (#949 E4, Round 26): the form
    /// shows it, what is typed and not written yet kept. The same when another
    /// window wrote a change to the course and this copy read it.
    /// </summary>
    internal void ShowTheSettingsReadAgain()
    {
        _myProgress?.TakeWhatIsTyped();
        _headings.SettingsWereReadAgain();
        BuildFormKeepingTheField();
        ShowTheName();
        Show(_strip.KeepingDeploysTo(SettingsStrip.DestinationsOf(Config.AsLastSaved())));
        _autosave.SettingsWereReadAgain();
        LookAtThePlansAgain();
    }

    /// <summary>
    /// The course was read again whole and this page took the place of <paramref name="earlier"/>:
    /// what its strip says that is still true stays, and so does the section chosen in "Settings for".
    /// </summary>
    internal void TakeOverFrom(CourseSettingsView earlier)
    {
        Show(earlier._strip.KeepingDeploysTo(SettingsStrip.DestinationsOf(Config.AsLastSaved())));
        _showsAdvanced = earlier._showsAdvanced;
        _headings.TakeTheMarkedRowsOf(earlier._headings);
        _myProgress?.Draw();
        if (earlier._chosenSection.Among(Config.SectionNumbers) is { } section) _chosenSection.Choose(section);
        _chosenSection.HasAskedAsMuchAs(earlier._chosenSection);
        if (earlier._chosenSection.Among(earlier._sectionsListed) == _chosenSection.Among(Config.SectionNumbers))
        {
            foreach (var (field, holds) in earlier._domainEntries) _domainEntries[field] = holds;
        }
        ShowTheChosenSection();
        TakeOverThePlanningTab(earlier);
        _window.TheTipsPlaceIsNow(earlier.PlanningTabItem, PlanningTabItem);
        if (earlier._localeBox is { } before && _localeBox is { } now) _window.TheTipsPlaceIsNow(before, now);
    }

    /// <param name="section">The section to open on, when the custom domain banner sent the teacher here (ruling 209.4).</param>
    public CourseSettingsView(MainWindow window, Course course, int? section = null)
    {
        InitializeComponent();
        StatusColour.PutItsMarkBefore(NotWrittenRow, NotWrittenText);
        _window = window;
        _course = course;
        if (section is { } chosen) _chosenSection.Choose(chosen);
        _sectionToBringIntoView = section;
        HeaderCode.Text = course.Code;
        ShowTheName();
        RefreshObsidianButton();
        NameTheTabs();
        _autosave = new SettingsAutosave(
            current: () => Config.Values,
            lastReadOrWritten: () => Config.LastReadOrWritten(),
            write: WriteAFinishedChange,
            couldNotBeWritten: SayTheSettingsCouldNotBeSaved,
            anotherAction: () => Path.GetDirectoryName(Path.GetDirectoryName(_course.DirectoryPath)) is { } folder
                ? CourseActivity.UntilNothingElseChangesTheCourse(folder, _course.Code) : null,
            stillWaits: SayAChangeStillWaits,
            everythingIsWritten: NothingToTryAgain,
            putRight: PutRight);
        _headings = new SuccessCriteriaHeadingsList(() => Config, _autosave);
        _connections = new CurriculumConnectionsChoice(course, _autosave.WhenEverythingIsWritten);
        _connections.Changed += ShowTheConnections;
        PreviewAgainButton.Content = SavedSettings.PreviewButton;
        TryAgainButton.Content = RestoreWholeCourseWording.TryAgainButton;
        BuildForm();

        // Static events, so let go of them when the view leaves the screen.
        // (An Unloaded that finds the view still loaded is WinUI's late one
        // after a re-host — measured in the wizard; see PublishingChoiceView.)
        Loaded += (_, _) => ListenForOtherActions(true);
        Loaded += (_, _) => WriteWhatAnEarlierPageLeft();
        // Plantoir leaving the front ends an edit under way (#986).
        Loaded += (_, _) => { _window.Activated -= WindowActivated; _window.Activated += WindowActivated; };
        Loaded += (_, _) => FollowWhatThePlanningTabNeeds(true);
        Loaded += (_, _) => FollowTheFoldersDrive(true);
        Unloaded += (_, _) =>
        {
            // The page going away (left for a section, the course switched)
            // halts a Rename folder still only planning (#899 W8b-20a2; the
            // mac's pageIsGoingAway): the page owns it, never the sheet's
            // closing alone. One whose swap has begun is left to finish.
            if (!IsLoaded) _renameRun?.HaltIfStillPlanning();
            // What was still being typed is written as the page goes (#986).
            if (!IsLoaded) TheFieldsAreGone();
            if (!IsLoaded) LetGo();
            else App.LogDiagnostic("Course Settings: a late Unloaded while still loaded was ignored (still listening for other actions on the course)");
        };
    }

    /// <summary>Open in Obsidian is greyed without Obsidian, and while the working folder's drive is not connected (#1068, ruling 225.5).</summary>
    private void RefreshObsidianButton() =>
        ObsidianButton.IsEnabled = FolderActions.ObsidianIsInstalled && !TheFolderIsAway;

    private bool TheFolderIsAway => WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);

    private Button? _howITeachButton;

    /// <summary>Greys or brings back Rename… in the two lists of folders, as last drawn.</summary>
    private Action? _lookSharedFolders, _lookPerSectionFolders;

    /// <summary>The page's commands: greyed while the drive is not connected. Its fields, switches and lists are not commands; Rename… on a folder in a list is.</summary>
    private void ShowWhetherTheFolderIsThere()
    {
        RefreshObsidianButton();
        RefreshUnitWordButton();
        if (_howITeachButton is not null) _howITeachButton.IsEnabled = !TheFolderIsAway;
        PreviewAgainButton.IsEnabled = !TheFolderIsAway;
        _lookSharedFolders?.Invoke();
        _lookPerSectionFolders?.Invoke();
        _planning?.ShowWhetherTheFolderIsThere();
        ShowTheChangeLeftPartWay();
    }

    private void OnTheFoldersDriveLookedAt() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_window.IsClosed) return;
        ShowWhetherTheFolderIsThere();
        if (!TheFolderIsAway) LookAtThePlansAgain();
    });

    private void FollowTheFoldersDrive(bool follow)
    {
        WorkingFolderDrive.Looks.Changed -= OnTheFoldersDriveLookedAt;
        if (!follow) return;
        WorkingFolderDrive.Looks.Changed += OnTheFoldersDriveLookedAt;
        ShowWhetherTheFolderIsThere();
    }

    private bool _listeningForOtherActions;
    private bool _hasBeenShown;

    /// <summary>The page's one look as it appears (<see cref="SettingsAutosave.WriteWhatAnEarlierPageLeft"/>).</summary>
    private void WriteWhatAnEarlierPageLeft()
    {
        if (_hasBeenShown) return;
        _hasBeenShown = true;
        _ = _autosave.WriteWhatAnEarlierPageLeft(isStillShown: () => ReferenceEquals(PageOnScreen, this));
    }

    /// <summary>The Rename folder started from this page's sheet, if any (#899 W8b-20a2): what the page's going away halts.</summary>
    private FolderRenameRun? _renameRun;

    /// <summary>
    /// While the Rename folder sheet is up: draws its Cancel as the rename
    /// allows (enabled unless its swap has begun), and its Rename and the line
    /// that says why Rename waits.
    /// </summary>
    private Action? _showTheSheetsButtons;

    /// <summary>
    /// The window this page is in is closing (#899 W8b-20b1): the Rename
    /// sheet is modal over its window, so closing the window is how a teacher
    /// leaves a rename that is only planning. It is halted through the one
    /// halt; one whose swap has begun is left to finish (the last window's
    /// close waits for it). Called from <c>MainWindow.Closed</c>.
    /// </summary>
    internal void HaltTheRenameStillPlanningAsTheWindowCloses()
    {
        _renameRun?.HaltIfStillPlanning();
    }

    /// <summary>
    /// Lets go of the static notices this view listens to (a Rename folder's
    /// and the quit's). Called from Unloaded and from
    /// <c>MainWindow.Closed</c>, which does not rely on WinUI raising Unloaded
    /// when a window closes (#899 W8b-19b review 1, MEDIUM 1). Safe twice: a
    /// second call finds nothing to let go of.
    /// </summary>
    internal void LetGo()
    {
        _window.Activated -= WindowActivated;
        FollowWhatThePlanningTabNeeds(false);
        FollowTheFoldersDrive(false);
        ListenForOtherActions(false);
        StopFollowingTheQuit();
    }

    /// <summary>
    /// While the Rename folder sheet is up: its handler for THE flag's notice
    /// (#899 W8b-20b2), and for a copy of the course beginning or ending, here
    /// or in another program (ruling 282.1).
    /// </summary>
    private Action? _followTheQuit;

    /// <summary>
    /// Lets go of THE flag's notice and the copies', from the sheet's closing and from
    /// LetGo, so a window closed with the sheet up does not rely on
    /// ShowAsync returning (20b review 1, LOW 1). Safe twice.
    /// </summary>
    private void StopFollowingTheQuit()
    {
        if (_followTheQuit is null) return;
        QuitGoingAhead.Shared.HasGoneAheadChanged -= _followTheQuit;
        CourseActivity.UndoHoldsChanged -= _followTheQuit;
        Plantoir.Core.Assist.LeaseWatcher.Changed -= _followTheQuit;
        _followTheQuit = null;
    }

    private void ListenForOtherActions(bool listen)
    {
        if (listen == _listeningForOtherActions) return;
        _listeningForOtherActions = listen;
        // #899 W8b-19b2: a Rename folder's claim beginning or ending, in any
        // window, greys or frees the Unit word's Rename….
        // #986: a preview stopping, in any window, takes the strip's
        // sentence about it, and its Preview button, away.
        if (listen)
        {
            CourseActivity.FolderRenameChanged += OnFolderRenameChanged;
            CourseActivity.PreviewChanged += OnPreviewChanged;
            SayNothingOfAPreviewThatHasGone();
        }
        else
        {
            CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;
            CourseActivity.PreviewChanged -= OnPreviewChanged;
        }
        FollowWhatTheConnectionsWaitFor(listen);
    }

    private void OnPreviewChanged() => DispatcherQueue?.TryEnqueue(SayNothingOfAPreviewThatHasGone);

    /// <summary>Once every preview made with the earlier settings has stopped or been built again, the strip says nothing of one (Round 43 ruling 72).</summary>
    private void SayNothingOfAPreviewThatHasGone() => Show(_strip.WhileOlderPreviewsAreUp(OpenPreviewsOfThisCourse()));

    private void OnFolderRenameChanged() => DispatcherQueue?.TryEnqueue(() =>
    {
        RefreshUnitWordButton();
        // #899 W8b-20a2: the swap beginning (or the rename ending) greys or
        // frees the sheet's Cancel; a long change beginning or ending, its
        // Rename (ruling 282.1).
        _showTheSheetsButtons?.Invoke();
    });


    /// <summary>
    /// Greys the Unit word's Rename… while the course is being renamed or
    /// restored, its reason shown on the line beneath it, as its tooltip and
    /// as its help text (#899 Win-37, Round 23 number 4); gives it back after.
    /// </summary>
    private void RefreshUnitWordButton()
    {
        if (_renameUnitWordButton is null || _renameUnitWordWaits is null) return;
        string? waits = _window.Workspace.WorkspacePath is { } folder ? CourseActivity.UnitWordRenameWaits(folder, _course.Code) : null;
        // The name's box is the nearest control on which a second Enter or an arrow key changes nothing.
        if ((waits is not null || _renamingUnitWord || TheFolderIsAway) && _typedFields.TryGetValue("course_name", out TypedField? name))
            _renameKeyboard.MoveOff(_renameUnitWordButton, name.Box, comesBack: _renamingUnitWord);
        _renameUnitWordButton.IsEnabled = waits is null && !_renamingUnitWord && !TheFolderIsAway;
        _renameKeyboard.GiveBackTo(_renameUnitWordButton);
        _renameUnitWordWaits.Text = waits ?? "";
        _renameUnitWordWaits.Visibility = waits is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(_renameUnitWordButton, waits);
        AutomationProperties.SetHelpText(_renameUnitWordButton, waits ?? "");
    }

    /// <summary>What the name box holds: a stored name of only spaces is none, so the box is empty and its placeholder shows.</summary>
    private string NameInItsBox() => string.IsNullOrWhiteSpace(Config.CourseName) ? "" : Config.CourseName;

    /// <summary>The empty name box's placeholder: the title looked up for the course's code, else the code (Round 43 ruling 52).</summary>
    private string NameWhileThereIsNone() =>
        CourseConfiguration.NameShown("", Config.CourseCode, CourseNameCatalogs.Shared.DefaultName);

    /// <summary>The name shown at the top of the page, and the box's placeholder, which follows the course's code.</summary>
    private void ShowTheName()
    {
        HeaderName.Text = Config.ShownCourseName;
        if (_typedFields.TryGetValue("course_name", out TypedField? field)) field.Box.PlaceholderText = NameWhileThereIsNone();
    }

    private void MarkChanged()
    {
        ShowTheName();
        ShowThePreviews();
        // The ONE place a change is noticed (#986): every control ends here,
        // once its whole change is made.
        _autosave.ValuesChanged();
    }

    // ---- Each finished change is written (#986) --------------------------------

    /// <summary>What writes each finished change, for this page's life and until its last write has ended.</summary>
    private readonly SettingsAutosave _autosave;

    /// <summary>One typed setting's field: the setting it is kept in, and how the form reads and sets it.</summary>
    private sealed record TypedField(TextBox Box, string Key, Func<string> Get, Action Take, TypedText Shown, DomainBox? Domain = null);

    /// <summary>A custom domain's box: what it holds while that is refused, and what it is drawn in (#1154).</summary>
    private sealed record DomainBox(CustomDomainEntry Holds, RefusedEntry Drawn, Func<string> Setting)
    {
        internal void Show() => Drawn.Show(Holds.Problem(Setting()));
    }

    /// <summary>
    /// What each custom domain box of the chosen section holds, by field: kept
    /// while the form is drawn again, dropped with the section or the page.
    /// </summary>
    private readonly Dictionary<string, CustomDomainEntry> _domainEntries = new(StringComparer.Ordinal);

    /// <summary>The emoji fields now on the form, each with what settles it on the emoji typed.</summary>
    private readonly List<(TextBox Box, Action Settle)> _emojiFields = new();

    /// <summary>The typed settings' fields now on the form, by name.</summary>
    private readonly Dictionary<string, TypedField> _typedFields = new(StringComparer.Ordinal);

    /// <summary>
    /// Follows one typed setting (<c>whenAChangeIsWritten</c>): what is typed
    /// waits until Enter or until the field is left; the footer box, where
    /// Enter is a new line, is also written after a pause. WinUI raises
    /// TextChanged later, and for text set in code too, so text that is
    /// already the setting's changes nothing.
    /// </summary>
    private void FollowTypedField(TextBox box, string field, string key, Func<string> get, Action<string> set,
                                  Action? afterwards = null, bool orAfterAPause = false, DomainBox? domain = null)
    {
        var shown = new TypedText(box.Text);
        // Only what was typed in THIS window: another window may have moved
        // the setting under text nobody typed here.
        bool Take()
        {
            if (domain is not null && !shown.IsAsItWasPut(box.Text))
            {
                domain.Holds.Take(box.Text, get());
                domain.Show();
            }
            if (!shown.IsNewlyTyped(box.Text, get())) return false;
            set(box.Text);
            afterwards?.Invoke();
            MarkChanged();
            return true;
        }
        box.TextChanged += (_, _) =>
        {
            if (!IsTheFieldNow(field, box)) return;
            if (Take() && orAfterAPause) _autosave.TypedInto(field);
        };
        FollowTheEdit(box, field, key, get, () => Take(), shown, returnEndsIt: !box.AcceptsReturn, domain);
    }

    /// <summary>The edit in one field, from the keyboard's arrival to its leaving.</summary>
    private void FollowTheEdit(TextBox box, string field, string key, Func<string> get, Action take, TypedText shown, bool returnEndsIt, DomainBox? domain = null)
    {
        _typedFields[field] = new TypedField(box, key, () => domain?.Holds.Shown(get()) ?? get(), take, shown, domain);
        box.GotFocus += (_, _) => { if (IsTheFieldNow(field, box)) _autosave.EditBegan(field, key); };
        box.LostFocus += (_, _) =>
        {
            // A field the form drew again took over: its edit goes on there.
            if (!IsTheFieldNow(field, box)) return;
            take();
            // Another app in front takes the keyboard too, and gives it back:
            // the address may be half typed, so nothing is marked (#1154).
            if (!GoesOnBeingTypedIn(box)) EndTheDomainsEdit(domain);
            _autosave.FieldWasLeft(field);
            ShowWhatTheFieldsHold();
        };
        ForgetTheTypingOnceLeft(box);
        if (!returnEndsIt) return;
        box.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter) return;
            take();
            EndTheDomainsEdit(domain);
            _autosave.EditEnded(field);
            // A pasted https:// address is kept without it, and the box says so at once.
            if (_typedFields.TryGetValue(field, out TypedField? now)) ShowWhatIsKept(now);
        };
    }

    /// <summary>Enter, or the box left: what cannot be an address stays in it, marked; the setting goes back (<see cref="PutRight"/>).</summary>
    private static void EndTheDomainsEdit(DomainBox? domain)
    {
        domain?.Holds.EditEnded();
        domain?.Show();
    }

    /// <summary>
    /// A box that was left has no typing of its own to take back. Called after
    /// the box's own LostFocus is followed, so that its text is taken first.
    /// </summary>
    private static void ForgetTheTypingOnceLeft(TextBox box)
    {
        box.LostFocus += (_, _) =>
        {
            if (box.XamlRoot is { } root && IsElsewhere(FocusManager.GetFocusedElement(root) as DependencyObject, box)) box.ClearUndoRedoHistory();
        };
        // Left by way of a menu, or given text by Plantoir while it was not the
        // one being typed in: seen as the keyboard comes back.
        box.GettingFocus += (_, args) => { if (IsElsewhere(args.OldFocusedElement, box)) box.ClearUndoRedoHistory(); };
    }

    /// <summary>
    /// Whether the keyboard in <paramref name="element"/> means the box was left:
    /// its typing is then a step of the working folder's Undo, and the box's own
    /// Undo has none of it (#1131, as on the mac). Not so for a menu or anything
    /// else drawn over the page, which gives the keyboard back, nor for nowhere,
    /// which is another app in front.
    /// </summary>
    private static bool IsElsewhere(DependencyObject? element, TextBox box)
    {
        if (element is null || box.XamlRoot?.Content is not { } page || MainWindow.IsInTheMenus(element)) return false;
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, box)) return false;
            if (ReferenceEquals(at, page)) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a box that lost the keyboard has it again once Plantoir is back
    /// in front: this window's keyboard is still the box's, or nowhere. A box
    /// no longer on the page was left.
    /// </summary>
    private static bool GoesOnBeingTypedIn(TextBox box) =>
        box.XamlRoot is { } root && (FocusManager.GetFocusedElement(root) is not { } now || ReferenceEquals(now, box));

    private bool IsTheFieldNow(string field, TextBox box) =>
        _typedFields.TryGetValue(field, out TypedField? now) && ReferenceEquals(now.Box, box);

    /// <summary>
    /// The edit under way has ended, its field keeping the keyboard: the
    /// window is closing, Plantoir is quitting, or another app came to the
    /// front. The write goes on after this returns
    /// (<see cref="SettingsAutosave.WhenEveryWriteEnds"/>).
    /// </summary>
    /// <param name="afterTheWait">The close comes back after waiting for the writes: see <see cref="SettingsAutosave.EveryEditEnded"/>.</param>
    internal void WriteWhatIsBeingTyped(bool afterTheWait = false)
    {
        TakeWhatTheEditedFieldHolds();
        _autosave.EveryEditEnded(afterTheWait);
    }

    private void TheFieldsAreGone()
    {
        TakeWhatTheEditedFieldHolds();
        _headings.CloseEveryRow();
        _autosave.EveryFieldWasLeft();
    }

    private void TakeWhatTheEditedFieldHolds()
    {
        _myProgress?.TakeWhatIsTyped();
        foreach (var (box, settle) in _emojiFields.ToList())
        {
            if (box.FocusState != FocusState.Unfocused) settle();
        }
        foreach (TypedField field in _typedFields.Values.ToList())
        {
            if (field.Box.FocusState != FocusState.Unfocused) field.Take();
        }
    }

    private void WindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            // An expectation's page may have been written in Obsidian meanwhile.
            _ = ReadTheConnectionsExample();
            return;
        }
        WriteWhatIsBeingTyped();
    }

    /// <summary>
    /// An edit has ended: a course name of only spaces becomes no name, and a
    /// custom domain that cannot be an address goes back (#986, Round 42
    /// items 29, 38 and 42). The name's field shows it even with the keyboard
    /// still in it; a domain's box keeps what was typed (#1154,
    /// <see cref="CustomDomainEntry"/>), unmarked while Plantoir only left the front.
    /// </summary>
    private void PutRight(string key, JObject lastGood)
    {
        bool changed = Config.PutRightAtTheEndOfAnEdit(key, lastGood);
        foreach (TypedField field in _typedFields.Values.ToList())
        {
            if (field.Key == key && field.Domain is { } domain) domain.Holds.SettingIsNow(domain.Setting());
        }
        if (!changed) return;
        foreach (TypedField field in _typedFields.Values.ToList())
        {
            if (field.Key == key) ShowWhatIsKept(field);
        }
        ShowTheName();
        ShowThePreviews();
        RefreshGradeWarning();
    }

    /// <summary>Each typed field without the keyboard shows its setting as it is kept: a course name is cleaned as it is written.</summary>
    private void ShowWhatTheFieldsHold()
    {
        foreach (TypedField field in _typedFields.Values.ToList())
        {
            if (field.Box.FocusState == FocusState.Unfocused) ShowWhatIsKept(field);
        }
    }

    private static void ShowWhatIsKept(TypedField field)
    {
        field.Domain?.Show();
        string kept = field.Get();
        if (TypedText.IsTheSame(field.Box.Text, kept)) return;
        field.Shown.Put(kept);
        field.Box.Text = kept;
        field.Box.SelectionStart = kept.Length;
    }

    /// <summary>
    /// Draws the form again and gives the keyboard back to the typed field that
    /// had it, its edit going on; one no longer there was left. A folder or
    /// file list that had it has it again: a removal draws the whole form.
    /// </summary>
    private void BuildFormKeepingTheField()
    {
        TakeWhatTheEditedFieldHolds();
        string? edited = null;
        int caret = 0;
        var heading = _myProgress?.RowWithTheKeyboard();
        foreach (var (name, field) in _typedFields)
        {
            if (field.Box.FocusState == FocusState.Unfocused) continue;
            edited = name;
            caret = field.Box.SelectionStart;
            break;
        }
        string? list = FormBuilders.ListWithTheKeyboard(Form);
        BuildForm();
        if (edited is null && heading is null && list is null) return;
        FormScroll.UpdateLayout();
        if (list is not null) FormBuilders.GiveTheKeyboardToTheList(Form, list);
        if (heading is { } row) _myProgress?.GiveTheKeyboardBack(row);
        if (edited is null) return;
        if (_typedFields.TryGetValue(edited, out TypedField? drawn) && drawn.Box.Focus(FocusState.Programmatic))
        {
            drawn.Box.SelectionStart = Math.Min(caret, drawn.Box.Text.Length);
            return;
        }
        EndTheDomainsEdit(drawn?.Domain);
        _autosave.FieldWasLeft(edited);
    }

    /// <summary>
    /// Writes one finished change as one step, for the autosave, which decides
    /// when, tries a failure again and says so if it must. The file is read
    /// and written off the window's thread. The page may be gone, and its
    /// window closed, by the time its last edit is written.
    /// </summary>
    private async Task<SettingsAutosave.Attempt> WriteAFinishedChange(SettingsAutosave.Change change)
    {
        try
        {
            // The file as it was, for what the write is said to have changed (#347, #496).
            CourseConfiguration? onDisk = await Task.Run(() =>
            {
                try { return CourseConfiguration.Load(_course.ConfigFilePath); }
                catch { return null; }
            });
            var report = await CourseConfiguration.WriteOneChangeAsync(_course, change);
            if (report.SettingsWritten.Count == 0 && report.FoldersMade.Count == 0)
                return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);
            // What was written, never what is being typed meanwhile.
            CourseConfiguration written = Config.AsLastSaved();
            foreach (var (folder, made) in report.FoldersMade)
            {
                ActivityTrail.Note(ActivityTrail.Event.FolderCreated,
                    FolderScaffold.FolderCreatedTrailLine(folder.Name, _course.Code, folder.Scope, made));
            }
            ActivityTrail.Note(ActivityTrail.Event.SettingsSaved,
                SettingsSavedLine.Compose(_course.Code, report,
                    onDisk is null ? null : SettingsSavedLine.PrintingSnapshot.From(onDisk), SettingsSavedLine.PrintingSnapshot.From(written)));
            await Plantoir.ViewModels.WorkspaceViewModel.OtherCopiesReread(_course.ConfigFilePath, Config);
            if (_window.IsClosed) return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);

            if (report.KeptFromElsewhere.Count > 0) BuildFormKeepingTheField();
            else ShowWhatTheFieldsHold();
            ShowTheName();
            foreach (var (folder, _) in report.FoldersMade)
                ShowFolderNotice(SpecialNames.AddCreatesTheFolder.Replace("{name}", folder.Name));
            if (report.SettingsWritten.Count > 0) PageOnScreen?.ThePutBackThatFailedIsPast();
            // Nothing says "Saved": only what there is to do.
            await SayWhatThereIsToDo(report, written, onDisk?.AllDeployDestinations ?? written.AllDeployDestinations);
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);
        }
        catch (SettingCouldNotFinishException couldNotFinish)
        {
            // The write ends once the question is answered: nothing is
            // written behind it.
            return new SettingsAutosave.Attempt(await OfferToPutItBack(couldNotFinish, change));
        }
        catch (Exception another) when (CourseConfiguration.IsRefusedForAnotherChange(another))
        {
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
                "could not save the settings for " + _course.Code + " — " + another.Message);
            OfferTryAgain(CourseConfiguration.SaveFailureLine(another, _course.Code));
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Refused);
        }
        catch (Exception error)
        {
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Failed, error);
        }
    }

    /// <summary>
    /// A change could not be written, twice: the trail says so, and the
    /// course's page shows the one alert, then the row with Try Again. The
    /// page, not this form: the field may have been left by going elsewhere.
    /// </summary>
    private void SayTheSettingsCouldNotBeSaved(Exception error)
    {
        ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
            "could not save the settings for " + _course.Code + " — tried twice — " + error.Message);
        string title = CourseSettingsWording.CouldNotBeSavedTitle(ReferenceCourse.ShownCode(_course));
        OfferTryAgain(title);
        _ = ShowAlertSafelyAsync(new ContentDialog
        {
            Title = title,
            Content = CourseSettingsWording.CouldNotBeSavedMessage,
            CloseButtonText = "OK",
        });
    }

    // ---- What the bottom of the page says (#986) ---------------------------------

    /// <summary>What there is to do (<c>savingSettings.theStrip</c>).</summary>
    private SettingsStrip _strip = SettingsStrip.Nothing;

    /// <summary>Whether the bottom row is about a change still waiting to be written, so Try Again is beside it.</summary>
    private bool _canTryAgain;

    /// <summary>
    /// This course's page now in the window, or null: this one, or the one
    /// that took its place while its last edit was being written.
    /// </summary>
    private CourseSettingsView? PageOnScreen => _window.CourseSettingsOnScreen(_course);

    private void Show(SettingsStrip strip)
    {
        _strip = strip;
        StripText.Text = string.Join(" ", strip.Sentences);
        Strip.Visibility = strip.Sentences.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviewAgainButton.Visibility = strip.OffersPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewAgainButton.IsEnabled = !TheFolderIsAway;
    }

    /// <summary>The bottom row, with Try Again beside it: <paramref name="sentence"/> until the change it is about is written.</summary>
    private void OfferTryAgain(string sentence)
    {
        if (PageOnScreen is not { } page) return;
        page.ShowNotWritten(sentence, canTryAgain: true);
        if (!ReferenceEquals(page, this)) page._autosave.AnEarlierPageCouldNotWrite();
    }

    private void ShowNotWritten(string? sentence, bool canTryAgain)
    {
        _canTryAgain = canTryAgain;
        NotWrittenText.Text = sentence ?? "";
        NotWritten.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
        TryAgainButton.Visibility = canTryAgain ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The folder for materials was not taken, or null once one was (#1257).
    /// With Try Again on screen the row is about a setting that waits; a
    /// folder does not wait, it is chosen again.
    /// </summary>
    private void SayOfTheMaterialsFolder(string? sentence)
    {
        if (PageOnScreen is { _canTryAgain: false } page) page.ShowNotWritten(sentence, canTryAgain: false);
    }

    /// <summary>The question about a change that stopped was answered, either way, and another change still waits.</summary>
    private void SayAChangeStillWaits() =>
        OfferTryAgain(PageOnScreen is { } page && page.NotWrittenText.Text.Length > 0 ? page.NotWrittenText.Text
            : CourseSettingsWording.CouldNotBeSavedTitle(ReferenceCourse.ShownCode(_course)));

    /// <summary>Every change is written: the row goes, unless it says why a Put It Back failed.</summary>
    private void NothingToTryAgain()
    {
        if (_canTryAgain) ShowNotWritten(null, canTryAgain: false);
    }

    /// <summary>The next change written takes away what a Put It Back that failed said.</summary>
    private void ThePutBackThatFailedIsPast()
    {
        if (!_canTryAgain) ShowNotWritten(null, canTryAgain: false);
    }

    /// <summary>Try Again: the field that has the keyboard is taken as Return takes it.</summary>
    private void TryAgain_Click(object sender, RoutedEventArgs e)
    {
        TakeWhatTheEditedFieldHolds();
        _autosave.WriteWhatWasNotWritten();
    }

    // ---- Excluding and re-including ---------------------------------------

    /// <summary>
    /// A teacher took a folder or file out of a list. Record the exclusion so
    /// the next build does not simply rediscover it.
    ///
    /// <para>BOTH halves are needed and the editor has already done one of
    /// them: the name's ABSENCE from the copy list is the actual mechanism,
    /// and <c>excluded_items</c> is what stops preflight putting it back. The
    /// build does reconcile the two, but only at the next build — a teacher
    /// reading this list before then would see a folder they had just
    /// removed.</para>
    ///
    /// <para>A FOLDER's removal is the whole gesture and lives in
    /// <see cref="FolderRemoval.RemoveFolderFromCourse"/>, because the marks
    /// decision depends on the ORDER the three writes happen in and an order
    /// that lives in a view can be pinned by no test. A FILE has no marks pool
    /// to consider, so it needs only the exclusion.</para>
    /// </summary>
    private void RecordExclusion(string scope, string kind, string name) =>
        CourseSettingsExclusions.RecordExclusion(Config, _course.Code, _course.DirectoryPath, scope, kind, name);

    /// <summary>
    /// A teacher added a name back. The trail line goes on ONLY when the name
    /// really was excluded — an ordinary new folder is not a re-inclusion, and
    /// a line saying it was would be believed.
    /// </summary>
    private void RecordReInclusion(string scope, string kind, string name) =>
        CourseSettingsExclusions.RecordReInclusion(Config, _course.Code, scope, kind, name);

    /// <summary>
    /// Redraw the controls whose rows carry a protection state, because that
    /// state is computed at draw time and something has just changed the
    /// answer.
    ///
    /// <para>Deferred to the next layout pass: the callers are inside a
    /// control's own event handler, and replacing that control's parent
    /// mid-event is how a click ends up delivered to a button that no longer
    /// exists.</para>
    /// </summary>
    private void RebuildProtectedRows() =>
        DispatcherQueue.TryEnqueue(() =>
        {
            double offset = FormScroll.VerticalOffset;
            BuildFormKeepingTheField();
            // Rebuilding scrolls back to the top otherwise, and a teacher who
            // ticked a box near the bottom of a long form should not be sent
            // back to the course name.
            FormScroll.UpdateLayout();
            FormScroll.ChangeView(null, offset, null, disableAnimation: true);
        });

    /// <summary>
    /// A teacher pressed the info button on a row that cannot go. Record which
    /// rule refused, and the sentence they were shown.
    ///
    /// <para>"I could not remove the folder" is a report support WILL receive,
    /// and without this the trail shows nothing at all - the teacher clicked a
    /// button and no state changed. The sentence is a specialNames one, so it
    /// is product wording rather than anything written on a page.</para>
    /// </summary>
    private void RecordRemovalBlocked(string list, string name, string reason)
    {
        ActivityTrail.Note(ActivityTrail.Event.RemovalBlocked,
            $"{_course.Code}: could not remove \u201C{name}\u201D from {list} - {reason}");
    }

    /// <summary>
    /// "What else does Plantoir use my folders for?" — opens the sheet that
    /// names this course's own special folders.
    ///
    /// <para><b>Nothing is written to the trail when this opens, and that
    /// matches the mac deliberately.</b> The trail exists so a problem
    /// reported next week can be looked into; a read-only sheet changes no
    /// state and leaves nothing to diagnose. Recording it would also mean a
    /// new event in <c>activityTrail.mustRecord</c>, which is pinned across
    /// both platforms — so a help sheet would turn the mac suite red. If it
    /// ever earns a line, it earns one on both sides at once.</para>
    ///
    /// <para>The configuration is read at CLICK time, not captured when the
    /// button is built: a teacher who ticks a graded folder and then opens
    /// this must be shown what they just chose, not what the form was showing
    /// when it was drawn.</para>
    /// </summary>
    private Button FoldersHelpButton()
    {
        var button = new Button
        {
            Content = SpecialFoldersHelp.OpenedBy,
            Margin = new Thickness(0, 4, 0, 0),
        };
        AutomationProperties.SetAutomationId(button, "openFoldersHelpButton");
        button.Click += async (_, _) =>
        {
            if (XamlRoot is null) return;
            var dialog = SpecialFoldersHelpDialog.For(Config, CurriculumFolderRule.ForCourse(Config, _course.DirectoryPath));
            dialog.XamlRoot = XamlRoot;
            await dialog.ShowAsync();
        };
        return button;
    }

    /// <summary>
    /// Everything the protection rules need, read fresh at the moment a row is
    /// drawn or a box is ticked.
    ///
    /// <para>Never cached: ticking a SECOND graded folder is exactly what
    /// unblocks the first, and turning the coverage map off unblocks the
    /// curriculum folder. A captured answer would go on refusing.</para>
    /// </summary>
    /// <summary>
    /// What a list editor does after a change: the ordinary dirty-tracking,
    /// AND a redraw of every control whose rows carry a protection state.
    ///
    /// <para>Removing a folder from ONE list can change whether a row in
    /// ANOTHER may go — the marks floor counts across both folder lists — and
    /// only the touched editor rebuilds itself. It also changes which folders
    /// the Marks checklist should be offering at all.</para>
    /// </summary>
    private void ChangedAndRedraw()
    {
        MarkChanged();
        RebuildProtectedRows();
    }

    // ---- The two foot-guns behind the folder lists ----------------------------

    private void ShowFolderNotice(string message)
    {
        FolderNotice.Message = message;
        FolderNotice.IsOpen = true;
    }

    /// <summary>
    /// Adding a name CREATES the folder — in every section for a per-section
    /// one — and says so. It used to write a configuration entry pointing at
    /// nothing, and the folder had to be made in Obsidian afterwards.
    /// </summary>
    private void CreateFolderForNewEntry(string name, FolderScope scope)
    {
        // #986: made by the write of the list's own change, in ONE step, so
        // one Undo takes both back; the notice is said once it is made.
        // #580: the folder arrives with its index page and a page to duplicate.
        // The curriculum folder is the PRIMARY one the course resolves to
        // (#345's rule, the mac's #128), read from the disk before the step
        // that makes the folders, in the mac's order (U4a).
        _autosave.AlsoMakes(new SettingsAutosave.FolderToMake(name, scope,
            FolderScaffold.ReadTemplate(BundledToolchain.SupportPath(Path.Combine(FolderScaffold.TemplatePathInSupport))),
            CurriculumPageNamesNow()));
    }

    /// <summary>The primary curriculum folder's page names, asked off the window's thread from the settings as they are now.</summary>
    private Func<IReadOnlyList<string>?> CurriculumPageNamesNow()
    {
        CourseConfiguration asTheyAreNow = Config.ACopy();
        string directory = _course.DirectoryPath;
        return () => FolderScaffold.CurriculumPageNames(asTheyAreNow, directory);
    }

    /// <summary>Removal excludes; it has never deleted anything, and teachers could not tell.</summary>
    private void NoticeAfterRemoval(string name) =>
        ShowFolderNotice(SpecialNames.RemoveLeavesTheFolderOnDisk.Replace("{name}", name));

    // ---- Renaming the word for a unit (#158) -----------------------------------

    /// <summary>
    /// Rename…, greyed until its dialogs are done: a second press while the
    /// pages are still being read would wait its turn and open the dialog
    /// again, about the word as it was (#1182).
    /// </summary>
    private async Task RenameTheUnitWord()
    {
        if (_renamingUnitWord) return;
        _renamingUnitWord = true;
        RefreshUnitWordButton();
        try { await OpenRenameUnitWordDialog(); }
        finally
        {
            _renamingUnitWord = false;
            RefreshUnitWordButton();
        }
    }

    /// <summary>
    /// The sheet: the wizard's own question with a live refusal, and the plan
    /// as rows that follow the word typed, in no paragraph (ruling 225.1; the
    /// pages and links are counted once, OFF the UI thread, first). Rename
    /// runs the whole rename off the UI thread and the sheet cannot be
    /// dismissed while it runs. The mac's UnitWordRenameSheet.
    /// </summary>
    private async Task OpenRenameUnitWordDialog()
    {
        string oldWord = Config.UnitWord;
        var facts = UnitWordRenamer.Facts(_course);
        (string? interruptedTarget, UnitWordSurvey survey) = await Task.Run(() =>
            (UnitWordRenamer.InterruptedRenameTarget(facts), UnitWordRenamer.Survey(facts)));

        var field = new TextBox { Text = interruptedTarget ?? oldWord, Header = UnitWordRenameWording.FieldLabel };
        AutomationProperties.SetAutomationId(field, "renameUnitWordField");
        Border planRows = FactsQuestionDialog.TheFacts(UnitWordRenameWording.Rows(survey, oldWord, field.Text), "renameUnitWord");
        var entry = new RefusedEntry(field, "renameUnitWordProblem");
        // Room for the sentence under the box, its margin and its line, whether
        // or not it is said: the rows under it stay where they are. The one said
        // while a stopped rename waits to be finished is always two lines.
        entry.RowDefinitions[2].MinHeight = interruptedTarget is null ? 20 : 36;
        // What no other word would put right marks no box (#1154).
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        StatusColour.Wear(problem, StatusKind.Blocking);
        AutomationProperties.SetAutomationId(problem, "renameUnitWordFailure");

        var body = new StackPanel { Spacing = 10 };
        if (interruptedTarget is not null)
        {
            var interrupted = new TextBlock { TextWrapping = TextWrapping.Wrap };
            StatusColour.Say(interrupted, UnitWordRenameWording.InterruptedRename(oldWord, interruptedTarget), StatusKind.Warning);
            body.Children.Add(interrupted);
        }
        body.Children.Add(entry);
        body.Children.Add(planRows);
        body.Children.Add(StatusColour.WithItsMark(problem));   // what failed (ruling 282.2)
        // What a rename is doing, which is no failure: the quiet grey with no sign, as on the mac.
        var whatItIsDoing = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        StatusColour.SayWhyItWaits(whatItIsDoing, UnitWordRenameWording.LookingOver);
        AutomationProperties.SetAutomationId(whatItIsDoing, "renameUnitWordLookingOver");
        body.Children.Add(whatItIsDoing);

        var dialog = new ContentDialog
        {
            Title = UnitWordRenameWording.SheetTitle(oldWord),
            Content = body,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        // One width, whatever is typed: the dialog is centred, so a wider row would move everything in it.
        dialog.Resources["ContentDialogMinWidth"] = FactsQuestionDialog.Width;
        dialog.Resources["ContentDialogMaxWidth"] = FactsQuestionDialog.Width;
        AutomationProperties.SetAutomationId(dialog, "renameUnitWordDialog");
        DialogHelp.Give(dialog, DialogHelpPages.UnitWord);

        bool running = false;
        dialog.Closing += (_, args) => { if (running) args.Cancel = true; };

        void Recheck()
        {
            FactsQuestionDialog.SayAgain(planRows, UnitWordRenameWording.Rows(survey, oldWord, field.Text));
            string? why = UnitWordRenamer.Problem(oldWord, field.Text, interruptedTarget);
            entry.Show(why);
            problem.Visibility = Visibility.Collapsed;
            DialogButtons.EnablePrimary(dialog, why is null);
        }
        field.TextChanged += (_, _) => Recheck();
        Recheck();

        // The rename, off the UI thread, and what came of it: whether it was
        // made, else the line the sheet says, or the message of its own a full
        // disk, a page in use and a backup that could not be made have
        // (rulings 224.3, 224.G5 and 225.2).
        async Task<(bool Renamed, string? Line, FactsQuestion? Stopped)> RenameNow()
        {
            string newWord = field.Text.Trim();
            string workingFolder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(_course.DirectoryPath)!)!;
            string coursesDirectory = System.IO.Path.GetDirectoryName(_course.DirectoryPath)!;
            try
            {
                // A Rename folder of the course first (#899 W8b-19a4b): the
                // sheet stays open with the sentence on its problem line.
                if (CourseActivity.FolderRenameRefusal(workingFolder, _course.Code) is { } renaming) return (false, renaming, null);
                if (CourseActivity.IsPreviewing(workingFolder, _course.Code) || CourseActivity.IsPublishing(workingFolder, _course.Code))
                    return (false, UnitWordRenameWording.ProblemBusy(_course.Code), null);
                var outcome = await Task.Run(() =>
                {
                    // The plan is redone at Rename: the destination check
                    // depends on the word typed and on the disk now.
                    var plan = UnitWordRenamer.Plan(oldWord, newWord, UnitWordRenamer.Facts(_course));
                    return UnitWordRenamer.Rename(plan, _course, coursesDirectory);
                });
                ShowFolderNotice(UnitWordRenameWording.Done(oldWord, newWord, outcome));
                BuildFormKeepingTheField();
                return (true, null, null);
            }
            catch (UnitWordRenameProblem failure) when (failure.OwnMessage is not null) { return (false, null, failure.OwnMessage); }
            catch (Exception error) { return (false, error.Message, null); }
        }

        void Say(string line)
        {
            problem.Text = line;
            problem.Visibility = Visibility.Visible;
        }

        // Why the press now ending did not rename, when that has a message of
        // its own: there is one dialog at a time, so the sheet closes for it.
        FactsQuestion? stopped = null;
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            // The press never closes the sheet itself, and holds no deferral
            // across the rename (#1064, as the Rename folder sheet below):
            // Hide closes it once the rename has ended whole.
            args.Cancel = true;
            if (running) return;
            running = true;
            field.IsEnabled = false;
            DialogButtons.EnablePrimary(dialog, false);
            DialogButtons.EnableClose(dialog, false);   // as on the mac; Closing above holds it against Escape
            problem.Visibility = Visibility.Collapsed;
            whatItIsDoing.Visibility = Visibility.Visible;
            var ended = await RenameNow();
            whatItIsDoing.Visibility = Visibility.Collapsed;
            running = false;
            field.IsEnabled = true;
            DialogButtons.EnablePrimary(dialog, true);
            DialogButtons.EnableClose(dialog, true);
            stopped = ended.Stopped;
            if (ended.Renamed || stopped is not null)
            {
                dialog.Hide();
                return;
            }
            if (ended.Line is { } line) Say(line);
            // The sheet stays open: the field, greyed while it had the keyboard, takes it back.
            field.Focus(FocusState.Programmatic);
        };

        // The message of its own: Try Again renames with the word typed, the
        // message still up; true when the sheet is to be there again, after
        // Cancel or for a line of its own.
        async Task<bool> TheSheetComesBackAfter(FactsQuestion why)
        {
            bool comesBack = true;
            var message = new ContentDialog
            {
                PrimaryButtonText = why.Action,
                CloseButtonText = why.Cancel,
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = XamlRoot,
            };
            AutomationProperties.SetAutomationId(message, "renameUnitWordStopped");
            TextBlock lookingOver = ShowThatNothingWasRenamed(message, why);
            message.Closing += (_, args) => { if (running) args.Cancel = true; };
            message.PrimaryButtonClick += async (_, args) =>
            {
                args.Cancel = true;   // as the sheet's own press
                if (running) return;
                running = true;
                DialogButtons.EnablePrimary(message, false);
                DialogButtons.EnableClose(message, false);
                lookingOver.Visibility = Visibility.Visible;
                var ended = await RenameNow();
                running = false;
                DialogButtons.EnablePrimary(message, true);
                DialogButtons.EnableClose(message, true);
                if (ended.Stopped is { } again)
                {
                    lookingOver = ShowThatNothingWasRenamed(message, again);
                    // Greyed while it had the keyboard, it takes it back.
                    if (DialogButtons.TemplatePart(message, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
                    return;
                }
                if (ended.Line is { } line) Say(line);
                comesBack = !ended.Renamed;
                message.Hide();
            };
            await ShowInTurn(message);
            return comesBack;
        }

        // Each waits until the one before has given up the window's one place,
        // so neither the message nor the word typed is lost.
        Task<ContentDialogResult?> ShowInTurn(ContentDialog next) =>
            DialogGate.ShowInTurnAsync(() => next, () => _window.IsClosed ? null : _window.Content?.XamlRoot, () => !_window.IsClosed);

        while (true)
        {
            stopped = null;
            await ShowInTurn(dialog);
            // The same sheet again, so the word typed is still in it.
            if (stopped is null || !await TheSheetComesBackAfter(stopped) || _window.IsClosed) return;
        }
    }

    /// <summary>
    /// A rename of the unit word that a full disk or a page in use stopped
    /// (rulings 224.3 and 224.G5), in the message's own words.
    /// </summary>
    /// <returns>The line the message shows while Try Again renames, the Rename dialog's own; not shown yet.</returns>
    private static TextBlock ShowThatNothingWasRenamed(ContentDialog dialog, FactsQuestion stopped)
    {
        var lookingOver = new TextBlock { Text = UnitWordRenameWording.LookingOver, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        AutomationProperties.SetAutomationId(lookingOver, "renameUnitWordStoppedLookingOver");
        StackPanel body = FactsQuestionDialog.Body(stopped, "renameUnitWordStopped", reportsAProblem: true);
        body.MinWidth = 420;   // as the others that offer Try Again
        body.Children.Add(lookingOver);
        dialog.Title = stopped.Title;
        dialog.Content = body;
        return lookingOver;
    }

    // ---- Renaming a folder ---------------------------------------------------

    private IReadOnlyList<string> NamesInScope(FolderScope scope) =>
        scope == FolderScope.Shared ? Config.SharedFolders : Config.PerSectionFolders;

    /// <summary>
    /// The sheet: the name, the explanation, a live refusal as the teacher
    /// types, and — when a rename of this folder stopped after the folders
    /// moved — the field filled in with the name it was heading for and one
    /// line saying why. Rename commits to DISK at once, not at Save: the
    /// folder has really moved, and a Cancel that appeared to undo it would
    /// be a lie. Only the keys a rename carries across are written, so the
    /// teacher's other unsaved edits stay unsaved.
    /// </summary>
    private async Task OpenRenameFolderDialog(string oldName, FolderScope scope)
    {
        // Settled ONCE, when the sheet opens: it reads a record and asks the
        // disk, which is not something to do per keystroke.
        string? interruptedTarget = SpecialFolderRenamer.InterruptedRenameTarget(
            oldName, scope, _course.DirectoryPath, Config.SectionNumbers);

        var field = new TextBox { Text = interruptedTarget ?? oldName };
        AutomationProperties.SetAutomationId(field, "renameField");
        // The mac's name for the list editor's rename field (#1012, #1020).
        AutomationProperties.SetName(field, "New name");
        var explanation = new TextBlock { Text = SpecialNames.RenameExplanation, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
        var entry = new RefusedEntry(field, "renameProblem");
        // What no other name would put right marks no box (#1154).
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        StatusColour.Wear(problem, StatusKind.Blocking);
        AutomationProperties.SetAutomationId(problem, "renameFailure");
        // Why Rename only has to wait, in the same place, in the quiet grey (ruling 282.1).
        var waiting = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        AutomationProperties.SetAutomationId(waiting, "renameWaits");

        var body = new StackPanel { Spacing = 10 };
        if (interruptedTarget is not null)
        {
            var interrupted = new TextBlock { TextWrapping = TextWrapping.Wrap };
            StatusColour.Say(interrupted, SpecialNames.RenameInterrupted.Replace("{old}", oldName).Replace("{new}", interruptedTarget), StatusKind.Warning);
            body.Children.Add(interrupted);
        }
        body.Children.Add(entry);
        body.Children.Add(explanation);
        body.Children.Add(StatusColour.WithItsMark(problem));   // what failed (ruling 282.2)
        body.Children.Add(waiting);
        // While the rename runs (#899 W8b-19b3, the mac's ring between Cancel
        // and Rename, named renamingSpinnerLabel): a real indeterminate
        // ProgressRing, shown only then. A ContentDialog's button row takes no
        // other control, so it sits at the foot of the sheet's content, on
        // the right, just above Rename: the nearest place the sheet allows.
        var spinner = new ProgressRing
        {
            IsActive = false,
            Visibility = Visibility.Collapsed,
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        AutomationProperties.SetAutomationId(spinner, "renameSpinner");
        AutomationProperties.SetName(spinner, CourseActivity.RenamingSpinnerLabel);
        body.Children.Add(spinner);

        var dialog = new ContentDialog
        {
            Title = SpecialNames.RenameSheetTitle.Replace("{name}", oldName),
            Content = body,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "renameFolderDialog");
        DialogHelp.Give(dialog, DialogHelpPages.CourseFolders);
        // A rename that stopped part way and could not be finished: its offer, shown once the sheet has closed.
        SettingPutBackOffer? renameOffer = null;

        bool Finishing() => interruptedTarget is not null
            && interruptedTarget.Equals(field.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        // Whether a rename started from this sheet is running (see the press below).
        bool renaming = false;
        // Why Rename waits (ruling 282.1). Not asked while this sheet's own
        // rename runs: that rename is the one it would otherwise name.
        string? WhyItWaits() => !renaming && _window.Workspace.WorkspacePath is { } folder
            ? CourseActivity.FolderRenameWaits(folder, _course.Code)
            : null;
        // Rename (#899 W8b-20b2, the mac's canStart): enabled only while the
        // name may be used, nothing runs from this sheet, no quit is going
        // ahead and nothing else holds the course; otherwise in its standard
        // disabled state, visible. Only what holds the course is said, in the
        // place of a rename that failed and never beside one.
        void ShowRename()
        {
            string? waits = WhyItWaits();
            StatusColour.SayWhyItWaits(waiting, waits ?? "");
            waiting.Visibility = waits is null || problem.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            bool canBePressed = waits is null
                && FolderRenameRun.RenameCanStart(renaming, QuitGoingAhead.Shared)
                && SpecialFolderRenamer.Problem(field.Text, oldName, NamesInScope(scope), Finishing()) is null;
            if (waits is not null) DialogButtons.MoveTheKeyboardOffPrimary(dialog, field);
            DialogButtons.EnablePrimary(dialog, canBePressed);
        }
        // The mark is for the name typed, and no other name would help while Rename waits.
        void ShowWhatIsWrongWithTheName() =>
            entry.Show(WhyItWaits() is null ? SpecialFolderRenamer.Problem(field.Text, oldName, NamesInScope(scope), Finishing()) : null);
        void Recheck()
        {
            ShowWhatIsWrongWithTheName();
            problem.Visibility = Visibility.Collapsed;
            ShowRename();
        }
        field.TextChanged += (_, _) => Recheck();
        Recheck();

        // The sheet stays open on a failure, so the teacher can type a
        // different name rather than start again.
        //
        // The press never closes the sheet itself (Cancel, at once): the
        // sheet stays up while the rename runs and is closed by Hide once the
        // rename has ended whole. No button-click deferral is held across the
        // rename (#899 W8b-19a4a): WinUI marks a pending one completed when
        // ANOTHER ContentDialog on the UI thread is shown and answered in the
        // meantime (a second window's alert, every window sharing the one
        // thread), so the deferral's own Complete then threw "Deferral already
        // completed." and the app crashed. Measured in VM A: with window 2's
        // Restore from Backup… alert answered during a held rename, the crash
        // every run; without that alert, none. A second press while the
        // rename runs starts nothing, and so does a press once the close has
        // gone ahead (#899 W8b-20b2).
        // Whether the sheet is still up once the rename answers: a refusal
        // leaves it open, and the field, disabled while it held the keyboard
        // focus, takes the focus back (#899 W8b-19b review 1, LOW 4).
        bool sheetStaysUp = true;
        // The spinner turns and the name field and Rename are disabled from
        // the press until the rename answers, however it answers; where the
        // sheet stays open, the field and Rename come back, Rename as the
        // name's check decides (not Recheck, which would clear a failure
        // the sheet has just shown on its problem line).
        // Cancel (#899 W8b-20a2): enabled while the rename only plans, and
        // in its standard disabled state from the moment its swap begins
        // until it ends, so a rename that has begun to write is never left
        // running behind a closed sheet: its failure or its Put It Back offer
        // is seen, as on the mac.
        FolderRenameRun? run = null;
        void ShowCancel()
        {
            if (DialogButtons.TemplatePart(dialog, "CloseButton") is Control close)
                close.IsEnabled = run?.CancelIsEnabled ?? true;
        }
        // The sheet's Cancel, Escape, and Hide all close with no result: a
        // rename still planning is halted through the one halt; once its swap
        // has begun the halt is refused and the sheet stays up (a press that
        // lands as Cancel greys, or Escape).
        dialog.Closing += (_, args) =>
        {
            if (args.Result == ContentDialogResult.None && !(run?.HaltIfStillPlanning() ?? true))
                args.Cancel = true;
        };
        void ShowRenaming(bool running)
        {
            ShowCancel();
            spinner.IsActive = running;
            spinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            field.IsEnabled = !running;
            ShowRename();
        }
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            if (!FolderRenameRun.RenameCanStart(renaming, QuitGoingAhead.Shared)) return;
            // A press that lands as Rename greys starts nothing: the line says why.
            if (WhyItWaits() is not null)
            {
                ShowWhatIsWrongWithTheName();
                ShowRename();
                return;
            }
            renaming = true;
            var thisRun = new FolderRenameRun();
            run = thisRun;
            _renameRun = thisRun;
            ShowRenaming(true);
            try
            {
                string newName = field.Text.Trim();
                try
                {
                    string? failure = await RenameFolderAsync(thisRun, oldName, newName, scope, Finishing());
                    // Halted while it planned: the sheet has gone and nothing
                    // was changed; it is said to no one (the mac's renameFolder).
                    if (thisRun.WasHalted)
                    {
                        sheetStaysUp = false;
                        return;
                    }
                    if (failure is not null)
                    {
                        problem.Text = failure;
                        problem.Visibility = Visibility.Visible;
                        return;
                    }
                }
                catch (SettingCouldNotFinishException couldNotFinish)
                {
                    // A ContentDialog cannot stand over this sheet (one open
                    // per window), so the sheet closes and the alert follows
                    // it, in place of the sheet's problem line (#899 W8c-1b).
                    renameOffer = couldNotFinish.Offer;
                }
                sheetStaysUp = false;
                dialog.Hide();
            }
            finally
            {
                renaming = false;
                ShowRenaming(false);
                if (sheetStaysUp) field.Focus(FocusState.Programmatic);
            }
        };

        // THE flag's notice (#899 W8b-20b2): the close going ahead, or taken
        // back, redraws Rename; never a poll.
        // So does something else beginning or ending on the course (ruling
        // 282.1): a rename or a restore comes through OnFolderRenameChanged, a
        // copy through its own two notices.
        void ShowTheButtons()
        {
            ShowCancel();
            // Not once the rename is whole: its new name is then one the course has.
            if (!renaming && sheetStaysUp) ShowWhatIsWrongWithTheName();
            ShowRename();
        }
        _showTheSheetsButtons = ShowTheButtons;
        _followTheQuit = () => DispatcherQueue?.TryEnqueue(ShowTheButtons);
        QuitGoingAhead.Shared.HasGoneAheadChanged += _followTheQuit;
        CourseActivity.UndoHoldsChanged += _followTheQuit;
        Plantoir.Core.Assist.LeaseWatcher.Changed += _followTheQuit;
        try { await dialog.ShowAsync(); }
        catch (Exception ex) { App.LogDiagnostic($"rename dialog: {ex.Message}"); }
        finally { StopFollowingTheQuit(); }
        _showTheSheetsButtons = null;

        if (renameOffer is { } offer)
        {
            SettingPutBackAnswer answer = await SettingPutBackAlert.AskAsync(offer, ShowAlertSafelyAsync);
            string? stillNot = SettingPutBack.AnswerForARename(answer, offer, _course);
            if (answer == SettingPutBackAnswer.PutItBack)
            {
                BuildFormKeepingTheField();
            }
            if (stillNot is not null) ShowFolderNotice(stillNot);
        }
    }

    /// <summary>
    /// The folders' moves, the relinked pages and the settings' change, as
    /// ONE step through the door (#899 W8b-15b): all of them or none, so a
    /// rename refused leaves the course exactly as it was, and no second
    /// settings write follows it. Returns the sentence to show inside the
    /// sheet on failure, or null when the rename is whole.
    /// </summary>
    private async Task<string?> RenameFolderAsync(FolderRenameRun run, string oldName, string newName, FolderScope scope, bool finishing)
    {
        string courseDirectory = _course.DirectoryPath;
        var sections = Config.SectionNumbers.ToList();
        CourseConfiguration configuration = Config;
        string configPath = _course.ConfigFilePath;
        RenameOutcome? outcome;
        try
        {
            // Off the UI thread: reading every page in the course to rewrite
            // links is not quick on a synced vault, and neither is the door's
            // check of every file in a moved folder. On a thread of its own,
            // never the shared pool (#899 W8b-20a1): a read stuck in the
            // system holds that thread and nothing else. A rename found
            // interrupted (finishing) moves nothing: its folders already moved.
            //
            // The course's ONE claim is taken here, at the click, and given
            // back however the rename ends (#899 W8b-19a1): a second rename of
            // it, from any window, is refused with renameFolderUnderWay, and
            // its swap is refused while a whole-course restore holds it.
            string workingFolder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(courseDirectory)!)!;
            // Halted while it plans (#899 W8b-20a2): the run returns null at
            // once, the walk's token cancelled and its late answer dropped.
            outcome = await run.Start(workingFolder, _course.Code, (claim, halting) => SpecialFolderRenamer.OnItsOwnThread(() =>
            {
                // The curriculum folders are decided from their pages, so they
                // are read BEFORE the move (#345).
                var settings = SpecialFolderRenamer.RenamingTheSettings(configuration, configPath, oldName, newName, scope, courseDirectory);
                return SpecialFolderRenamer.Rename(oldName, newName, scope, courseDirectory, sections, settings, finishing,
                                                   () => CourseActivity.RenameSwapBegins(claim), halting);
            }));
        }
        catch (SpecialFolderRenamer.RenameException error)
        {
            return error.Message;
        }
        // Halted: nothing was changed, no trail line (the mac writes none).
        if (outcome is null) return null;

        // The interrupted-rename record is the rename's own to leave
        // (RenameRecordClaim, #899 W8b-17): it is cleared, put back or kept
        // inside SpecialFolderRenamer.Rename, never here.
        ActivityTrail.Note(ActivityTrail.Event.FolderRenamed,
            $"renamed the folder {oldName} to {newName} in {_course.Code} ({SpecialFolderRenamer.ConfigurationKey(scope)}, {outcome.FoldersMoved} moved, {outcome.PagesRelinked} pages relinked)");

        ShowFolderNotice(outcome.Message);
        ChangedAndRedraw();
        return null;
    }

    // ---- The marks pool ---------------------------------------------------

    /// <summary>
    /// The folder names found inside the course folder, as of the last time
    /// the form was drawn.
    ///
    /// <para>Cached for one <see cref="BuildForm"/> pass rather than walked on
    /// demand, because the protection rules are asked afresh for every row of
    /// every list — a disk walk per row, on the UI thread, for an answer that
    /// cannot change between two rows of the same pass. Everything that DOES
    /// change it goes through <see cref="BuildForm"/> anyway: the constructor,
    /// and <see cref="RebuildProtectedRows"/> after any list edit or
    /// tick. The one thing it cannot see is the disk changing underneath —
    /// a folder made in Obsidian while this page is open — which the next tick
    /// picks up.</para>
    /// </summary>
    private IReadOnlyList<string> _nestedFolderNames = Array.Empty<string>();

    /// <summary>
    /// Every folder the Marks checklist may offer, read from the config LIVE
    /// so a folder added or removed in the lists above is reflected at once,
    /// over the walked names cached for this pass.
    /// </summary>
    private List<string> GradedFolderChoicesNow() =>
        GradedFolderChoices.For(Config, _nestedFolderNames);

    /// <summary>
    /// The pool as it stands, materialised from the SAME choices the checklist
    /// displays. Feeding the two from one place is the point: a pool
    /// materialised from a narrower list than the one on screen is how a
    /// teacher's first tick drops a folder the build was counting.
    /// </summary>
    private List<string> MarksPool() =>
        Config.MaterializedGradedFolders(GradedFolderChoicesNow());

    /// <summary>
    /// The context a row is DRAWN with: the walk taken once for this pass,
    /// shared by the checklist and all three lists (#348 — a walk per row was
    /// measured on the mac at 53 ms each on a 400-folder course).
    /// </summary>
    private ProtectionContext Protection() => CourseSettingsProtection.For(Config, _walkedFolders, _curriculum);

    /// <summary>
    /// This pass's curriculum folders, decided from the disk (#345): read once
    /// per drawing like the walk, and afresh at the click.
    /// </summary>
    private CurriculumFolderRule.Resolution _curriculum =
        new(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

    /// <summary>
    /// The context a row is ACTED ON with: the disk walked afresh, because the
    /// marks floor depends on it, and a folder deleted in Explorer while this
    /// page is open — #80's own scenario — must count as gone.
    /// </summary>
    private ProtectionContext ProtectionWhenActedOn()
    {
        _walkedFolders = CourseSettingsProtection.Walk(Config, _course.DirectoryPath);
        _nestedFolderNames = GradedFolderChoices.NamesIn(_walkedFolders);
        _curriculum = CurriculumFolderRule.ForCourse(Config, _course.DirectoryPath);
        return CourseSettingsProtection.For(Config, _walkedFolders, _curriculum);
    }

    /// <summary>This pass's walk, every occurrence kept (see <see cref="Protection"/>).</summary>
    private IReadOnlyList<WalkedFolder> _walkedFolders = Array.Empty<WalkedFolder>();

    /// <summary>The Unit word's Rename… and the reason line beneath it while it waits (#899 Win-37, Round 23 number 4); null for a numbered course, whose Rename… never opens.</summary>
    private Button? _renameUnitWordButton;
    /// <summary>From the press of Rename… until its dialogs are done; the interface thread's own.</summary>
    private bool _renamingUnitWord;
    private TextBlock? _renameUnitWordWaits;
    /// <summary>The keyboard, while the Unit word's Rename… is greyed.</summary>
    private readonly KeyboardWhileGreyed _renameKeyboard = new();

    private PublishingChoiceView? _publishingChoice;

    // ---- Form ------------------------------------------------------------

    /// <summary>Clearing a club's short label does not take its box away while this page is open.</summary>
    private bool _showsTheShortLabel;

    /// <summary>Language and region, as the form was last drawn: a tip points at it (#1194).</summary>
    private ComboBox? _localeBox;

    private void BuildForm()
    {
        Form.Children.Clear();
        _renameUnitWordButton = null;
        _renameUnitWordWaits = null;
        _typedFields.Clear();
        _emojiFields.Clear();

        // Walked once per pass, before anything asks what the Marks list
        // offers or what the pool currently holds.
        _walkedFolders = CourseSettingsProtection.Walk(Config, _course.DirectoryPath);
        _nestedFolderNames = GradedFolderChoices.NamesIn(_walkedFolders);
        _curriculum = CurriculumFolderRule.ForCourse(Config, _course.DirectoryPath);

        // -------- Settings — Overall --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Settings — Overall", null));

        var nameBox = new TextBox { Text = NameInItsBox(), PlaceholderText = NameWhileThereIsNone() };
        AutomationProperties.SetAutomationId(nameBox, "courseNameField");
        FollowTypedField(nameBox, "course_name", "course_name", NameInItsBox, v => Config.CourseName = v, RefreshGradeWarning);
        Form.Children.Add(FormBuilders.LabeledRow("Course name", nameBox));

        // The word for a unit, with Rename… beside it (#158). It commits to
        // DISK at once, like a folder rename, so it is a sheet and not a field.
        var unitWord = new TextBlock { Text = Config.UnitWord, VerticalAlignment = VerticalAlignment.Center };
        var renameUnitWord = new Button { Content = UnitWordRenameWording.RenameButton, Margin = new Thickness(12, 0, 0, 0) };
        AutomationProperties.SetAutomationId(renameUnitWord, "renameUnitWordButton");
        renameUnitWord.Click += (_, _) => _window.WhenTheFolderIsThere(() => _ = RenameTheUnitWord());
        var unitWordRow = new StackPanel { Orientation = Orientation.Horizontal };
        unitWordRow.Children.Add(unitWord);
        unitWordRow.Children.Add(renameUnitWord);
        Form.Children.Add(FormBuilders.LabeledRow(UnitWordRenameWording.FieldLabel, unitWordRow));
        if (Config.Naming.IsNumbered)
        {
            // A club's word was chosen in the wizard with its folder, heading
            // and noun (#274): Rename… is DISABLED, and says why beneath it.
            renameUnitWord.IsEnabled = false;
            Form.Children.Add(FormBuilders.ExampleCaption(UnitWordRenameWording.RowCaptionNumbered(Config.UnitWord, Config.ClassNoun)));
            var locked = FormBuilders.ExampleCaption(UnitWordRenameWording.RenameLockedNumbered);
            AutomationProperties.SetAutomationId(locked, "renameLockedNumbered");
            Form.Children.Add(locked);
        }
        else
        {
            Form.Children.Add(FormBuilders.ExampleCaption(UnitWordRenameWording.RowCaption(Config.UnitWord)));
            // #899 Win-37 (Round 23 number 4): greyed while the course is
            // renamed or restored, with that change's reason line beneath it.
            _renameUnitWordButton = renameUnitWord;
            _renameUnitWordWaits = FormBuilders.ExampleCaption("");
            AutomationProperties.SetAutomationId(_renameUnitWordWaits, "renameUnitWordWaits");
            Form.Children.Add(_renameUnitWordWaits);
            RefreshUnitWordButton();
        }

        _showsTheShortLabel = _showsTheShortLabel || Config.HasAShortLabelBox(CourseNameCatalogs.Shared);
        if (_showsTheShortLabel)
        {
            TextBox shortBox = FormBuilders.ClubShortLabelBox(Config.CustomShortName, setting: () => Config.CustomShortName);
            AutomationProperties.SetAutomationId(shortBox, "clubShortLabelField");
            FollowTypedField(shortBox, "custom_short_name", "custom_short_name", () => Config.CustomShortName, v => Config.CustomShortName = v);
            Form.Children.Add(FormBuilders.LabeledRow(ClubShortLabel.BoxName(Config.IsAClub(CourseNameCatalogs.Shared)), shortBox));
        }

        var localeBox = new ComboBox { MinWidth = 320 };
        AutomationProperties.SetAutomationId(localeBox, "localePicker");
        foreach (string code in LocaleCatalog.Codes) localeBox.Items.Add(LocaleCatalog.DisplayName(code));
        int localeIndex = LocaleCatalog.Codes.ToList().IndexOf(Config.Locale);
        localeBox.SelectedIndex = localeIndex >= 0 ? localeIndex : LocaleCatalog.Codes.ToList().IndexOf("en-US");
        localeBox.SelectionChanged += (_, _) =>
        {
            if (localeBox.SelectedIndex < 0) return;
            Config.Locale = LocaleCatalog.Codes[localeBox.SelectedIndex];
            MarkChanged();
            // The teacher's choice: what an Undo brings back is set before this is listened to.
            if (SubjectTips.IsFrench(Config.Locale)) App.Tips.Used("showDatesInFrench");
        };
        // The form drawn again has another box: a tip at the one before stays.
        if (_localeBox is { } before) _window.TheTipsPlaceIsNow(before, localeBox);
        _localeBox = localeBox;
        var localeRow = FormBuilders.LabeledRow(CourseSettingsWording.LocaleLabel, localeBox);
        localeRow.Children.Add(FormBuilders.ExampleCaption(CourseSettingsWording.LocaleCaption));
        Form.Children.Add(localeRow);

        var readTime = new ToggleSwitch { IsOn = Config.ShowReadingTime, OnContent = "", OffContent = "" };
        readTime.Toggled += (_, _) => { Config.ShowReadingTime = readTime.IsOn; MarkChanged(); };
        Form.Children.Add(FormBuilders.LabeledRow("Show page read-time estimates to students", readTime));

        var expandBox = new ComboBox { MinWidth = 320 };
        expandBox.Items.Add("Chevron or folder name");
        expandBox.Items.Add("Chevron only (name opens the folder)");
        expandBox.SelectedIndex = Config.ExpandOnFolderClick ? 0 : 1;
        expandBox.SelectionChanged += (_, _) => { Config.ExpandOnFolderClick = expandBox.SelectedIndex == 0; MarkChanged(); };
        Form.Children.Add(FormBuilders.LabeledRow("Sidebar folders expand when clicking", expandBox));

        var coverageToggle = new ToggleSwitch { IsOn = Config.OverallIncludesCurriculumCoverage, OnContent = "", OffContent = "" };
        var notesToggle = new ToggleSwitch
        {
            IsOn = Config.OverallIncludesCoverageNotes,
            IsEnabled = Config.OverallIncludesCurriculumCoverage,
            OnContent = "",
            OffContent = "",
        };

        coverageToggle.Toggled += (_, _) =>
        {
            foreach (int section in Config.SectionNumbers)
                Config.SetIncludesCurriculumCoverage(section, coverageToggle.IsOn);
            notesToggle.IsEnabled = coverageToggle.IsOn;
            // This switch is what half the blocked sentences tell a teacher to
            // turn off, so the rows have to be rebuilt against the new answer.
            // Protection is computed when a row is DRAWN; without this the info
            // button says "turn off Include the curriculum coverage map", the
            // teacher does, and the row goes on refusing.
            RebuildProtectedRows();
            if (!coverageToggle.IsOn)
            {
                notesToggle.IsOn = false;
                foreach (int section in Config.SectionNumbers)
                    Config.SetIncludesCoverageNotes(section, false);
            }
            MarkChanged();
        };
        // The label is SpecialNames.CoverageSwitchLabelInSettings, and that is
        // load-bearing: the blocked-removal sentences tell a teacher to turn
        // off this switch BY NAME, so a paraphrase here sends them looking for
        // a control that does not exist. It read "Include Curriculum Coverage
        // map" until this piece; the contract's wording won, because the
        // contract is generated from the macOS app and a Windows-only
        // paraphrase is drift rather than a decision. Since v1.4.4 (#443
        // decision 2, #441 here) it reads "Include the curriculum coverage
        // map", the same words as the wizard's switch.
        var coverageRow = FormBuilders.LabeledRow(SpecialNames.CoverageSwitchLabelInSettings, coverageToggle);
        coverageRow.Children.Add(FormBuilders.ExampleCaption(
            "Generates a page showing which specific and overall expectations are addressed"));
        Form.Children.Add(coverageRow);

        notesToggle.Toggled += (_, _) =>
        {
            foreach (int section in Config.SectionNumbers)
                Config.SetIncludesCoverageNotes(section, notesToggle.IsOn);
            MarkChanged();
        };
        var notesRow = FormBuilders.LabeledRow("Explain the map on the page", notesToggle);
        notesRow.Children.Add(FormBuilders.ExampleCaption(
            "Shows “What counts” and “Reading it honestly” sections on the page"));
        Form.Children.Add(notesRow);

        // -------- Class Pages --------
        // A part of its own between Overall and Deploying, the mac's; Meeting
        // Pages in a club (#1031).
        // The club's three settings, LOCKED — a label and the value, no
        // control — and only those the course RECORDED (#274, #387; mac #376).
        var clubRows = ClubSettingsRows.Shown(Config);
        if (clubRows.Count > 0)
        {
            Form.Children.Add(FormBuilders.SectionHeaderWithCaption(ClassPageSchemes.Say(Config.ClassNoun, "Class Pages", "Meeting Pages"), null));
            var group = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
            AutomationProperties.SetAutomationId(group, "clubLockedRows");
            foreach (var row in clubRows)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                line.Children.Add(new TextBlock { Text = row.Label, FontSize = 13 });
                var value = new TextBlock { Text = row.Value, FontSize = 13, Opacity = 0.8 };
                AutomationProperties.SetAutomationId(value, "clubLockedRow_" + row.Key);
                line.Children.Add(value);
                group.Children.Add(line);
            }
            group.Children.Add(FormBuilders.ExampleCaption(ClubSettingsRows.LockedCaption));
            Form.Children.Add(group);
        }

        // -------- Publishing (course-level: every section goes the same way) --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Deploying", null));
        _publishingChoice = new PublishingChoiceView(_window,
            () => Config.DeployTarget, v => Config.DeployTarget = v,
            () => Config.DeployFolderPath, v => Config.DeployFolderPath = v,
            () => Config.AdditionalDeployTargets, v => Config.AdditionalDeployTargets = v.ToList(),
            onScreen: () => _window.CourseSettingsOnScreen(_course)?._publishingChoice,
            accountId: () => _window.Workspace.Settings.CloudflareAccountId);
        _publishingChoice.Changed += MarkChanged;
        Form.Children.Add(_publishingChoice.Root);

        // Here and not in the New Course window: a course never deployed
        // cannot have a deploy scheduled (#1172; theSetting.where).
        var lateBox = new ComboBox { MinWidth = 320 };
        AutomationProperties.SetAutomationId(lateBox, "scheduledDeployLatenessPicker");
        foreach (int days in CourseConfiguration.OfferedMayRunLateDays)
        {
            lateBox.Items.Add(CourseSettingsWording.MayRunLateChoice(days));
            if (days == Config.ScheduledDeployMayRunLateDays) lateBox.SelectedIndex = lateBox.Items.Count - 1;
        }
        lateBox.SelectionChanged += (_, _) =>
        {
            if (lateBox.SelectedIndex < 0) return;
            Config.ScheduledDeployMayRunLateDays = CourseConfiguration.OfferedMayRunLateDays[lateBox.SelectedIndex];
            MarkChanged();
        };
        var lateRow = FormBuilders.LabeledRow(CourseSettingsWording.MayRunLateTitle, lateBox);
        lateRow.Children.Add(FormBuilders.ExampleCaption(CourseSettingsWording.MayRunLateCaption));
        Form.Children.Add(lateRow);

        // -------- Footer --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Footer", null));
        Form.Children.Add(FormBuilders.ExampleCaption(
            "Optional: type or paste HTML below to appear at the bottom of every page on your site — many teachers use a Creative Commons licence notice. Leave the box empty for no footer."));
        var footerBox = new TextBox
        {
            Text = Config.FooterHtml,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 72,
            FontFamily = new FontFamily("Consolas"),
            PlaceholderText = "For example: This site is licensed under <a href=\"…\">CC BY 4.0</a>.",
        };
        // Named by its section's heading, as the mac's footer box is (#1012, #1020).
        AutomationProperties.SetName(footerBox, "Footer");
        AutomationProperties.SetAutomationId(footerBox, "footerEditor");
        FollowTypedField(footerBox, "footer_html", "footer_html", () => Config.FooterHtml, v => Config.FooterHtml = v, orAfterAPause: true);
        Form.Children.Add(footerBox);

        BuildPrintingSection();

        // -------- Content Structure --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Content Structure", null));
        Form.Children.Add(FormBuilders.StringListEditor("Shared folders (all sections)", false,
            () => Config.SharedFolders, v => Config.SharedFolders = v, ChangedAndRedraw,
            name => { RecordExclusion(CourseConfiguration.SharedScope, "folder", name); NoticeAfterRemoval(name); },
            name => { RecordReInclusion(CourseConfiguration.SharedScope, "folder", name); CreateFolderForNewEntry(name, FolderScope.Shared); },
            name => ItemProtectionRule.For(name, ItemList.SharedFolders, Protection()),
            (name, reason) => RecordRemovalBlocked("the shared folders", name, reason),
            name => _window.WhenTheFolderIsThere(() => _ = OpenRenameFolderDialog(name, FolderScope.Shared), chosen: (this, name, FolderScope.Shared)),
            name => ItemProtectionRule.For(name, ItemList.SharedFolders, ProtectionWhenActedOn()),
            renameCanBeUsed: () => !TheFolderIsAway,
            givesRenameLook: look => _lookSharedFolders = look));
        Form.Children.Add(FormBuilders.StringListEditor("Shared files (all sections)", true,
            () => Config.SharedFiles, v => Config.SharedFiles = v, ChangedAndRedraw,
            name => RecordExclusion(CourseConfiguration.SharedScope, "file", name),
            name => RecordReInclusion(CourseConfiguration.SharedScope, "file", name),
            name => ItemProtectionRule.For(name, ItemList.SharedFiles, Protection()),
            (name, reason) => RecordRemovalBlocked("the shared files", name, reason)));
        Form.Children.Add(FormBuilders.StringListEditor("Per-section folders", false,
            () => Config.PerSectionFolders, v => Config.PerSectionFolders = v, ChangedAndRedraw,
            name => { RecordExclusion(CourseConfiguration.PerSectionScope, "folder", name); NoticeAfterRemoval(name); },
            name => { RecordReInclusion(CourseConfiguration.PerSectionScope, "folder", name); CreateFolderForNewEntry(name, FolderScope.PerSection); },
            name => ItemProtectionRule.For(name, ItemList.PerSectionFolders, Protection()),
            (name, reason) => RecordRemovalBlocked("the per-section folders", name, reason),
            name => _window.WhenTheFolderIsThere(() => _ = OpenRenameFolderDialog(name, FolderScope.PerSection), chosen: (this, name, FolderScope.PerSection)),
            name => ItemProtectionRule.For(name, ItemList.PerSectionFolders, ProtectionWhenActedOn()),
            renameCanBeUsed: () => !TheFolderIsAway,
            givesRenameLook: look => _lookPerSectionFolders = look));
        Form.Children.Add(FormBuilders.StringListEditor("Per-section files", true,
            () => Config.PerSectionFiles, v => Config.PerSectionFiles = v, ChangedAndRedraw,
            name => RecordExclusion(CourseConfiguration.PerSectionScope, "file", name),
            name => RecordReInclusion(CourseConfiguration.PerSectionScope, "file", name),
            name => ItemProtectionRule.For(name, ItemList.PerSectionFiles, Protection()),
            (name, reason) => RecordRemovalBlocked("the per-section files", name, reason)));
        Form.Children.Add(FormBuilders.ExampleCaption(SpecialNames.ContentStructureTip));

        // -------- How I Teach (#360, howITeachPage.settingsButton) --------
        // Beside the curriculum folders: Open when the course has a page,
        // Create and Open when it has none (exactly createdBytes, CreateNew,
        // never over a page made a moment earlier), then the PAGE in Obsidian.
        var howITeachRow = FormBuilders.LabeledRow(HowITeachSettingsRow.RowLabel, new StackPanel());
        var howITeachButton = new Button { Content = HowITeachSettingsRow.ButtonFor(_course.DirectoryPath) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(howITeachButton, "howITeachButton");
        var howITeachProblem = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        howITeachButton.Click += (_, _) => _window.WhenTheFolderIsThere(() =>
        {
            var (outcome, page, problem) = HowITeachSettingsRow.Press(_course.DirectoryPath, _course.Code);
            StatusColour.SayOrHide(howITeachProblem, problem, StatusKind.Blocking);
            howITeachButton.Content = HowITeachSettingsRow.ButtonFor(_course.DirectoryPath);
            // Through the window's route and its closing question (#1003): a
            // course Obsidian has never seen is added only once the teacher
            // agrees to close Obsidian.
            if (page is not null)
                _window.SidebarPane.OpenHowITeachPageInObsidian(_course, page);
        });
        _howITeachButton = howITeachButton;
        howITeachButton.IsEnabled = !TheFolderIsAway;   // #1068, ruling 225.5
        howITeachRow.Children.RemoveAt(1);
        howITeachRow.Children.Add(howITeachButton);
        howITeachRow.Children.Add(FormBuilders.ExampleCaption(HowITeachSettingsRow.Caption));
        howITeachRow.Children.Add(StatusColour.WithItsMark(howITeachProblem));
        Form.Children.Add(howITeachRow);

        // -------- Curriculum folders (#345, specialNames.curriculumFoldersOffer) --------
        // Only with two or more candidates; ticked are the folders with a map,
        // then every declared folder; a tick writes the ticked ones FIRST so the
        // primary map keeps its name; the last ticked folder stays ticked.
        var offered = CurriculumFoldersOffer.Offered(Config.SharedFolders, Config.CurriculumFolders);
        if (offered.Count > 0)
        {
            List<string> Ticked() => CurriculumFoldersOffer.Ticked(Config.SharedFolders, Config.CurriculumFolders, _curriculum.Mapped);
            var curriculumList = FormBuilders.MembershipToggleList(CurriculumFoldersOffer.Label, offered,
                Ticked,
                v => Config.CurriculumFolders = v,
                () => { MarkChanged(); RebuildProtectedRows(); },
                name =>
                {
                    var ticked = Ticked();
                    return ticked.Count == 1 && ticked.Contains(name, StringComparer.OrdinalIgnoreCase)
                        ? ItemProtection.Blocked(CurriculumFoldersOffer.LastStaysTicked)
                        : ItemProtection.Ordinary;
                },
                (name, reason) => RecordRemovalBlocked("the curriculum folders", name, reason));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(curriculumList, "curriculumFoldersList");
            Form.Children.Add(curriculumList);
            Form.Children.Add(FormBuilders.ExampleCaption(CurriculumFoldersOffer.Caption));
        }

        // -------- Curriculum connections (#1070, connectionForms.courseSettings) --------
        // Last in Content Structure, as on the Mac.
        _connectionsRow = NewConnectionsRow();
        Form.Children.Add(_connectionsRow.Root);

        // -------- Marks --------
        // Which folders hold work that counts for marks. Before this key
        // existed the rule was hardcoded to any folder whose name CONTAINED
        // "task", so a teacher who called theirs "Tests", or renamed "Tasks",
        // silently lost every assessed mark on the coverage map.
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Marks", null));
        Form.Children.Add(FormBuilders.MembershipToggleList(GradedFolderRule.ListTitle,
            // Not just the two top-level lists. The build counts a folder at
            // ANY depth, so a course with `Portfolios/Tasks` has assessed work
            // those lists never mention - and the first tick FREEZES the pool,
            // so a name this list failed to offer stops counting from that
            // moment, silently and for good.
            GradedFolderChoicesNow(),
            // Materialised on the way IN from that SAME pool, so a course that
            // has never been asked starts from what it was already counting
            // rather than from empty - a first tick must not take the marks off
            // every other folder whose name mentioned tasks. Offering a folder
            // this list did not also materialise would lose it just as quietly.
            MarksPool,
            v => Config.GradedFolders = v,
            // Ticking a SECOND folder is exactly what unblocks the first, and
            // it unblocks that folder's row in the lists above too.
            () => { MarkChanged(); RebuildProtectedRows(); },
            name => ItemProtectionRule.For(name, ItemList.GradedFolders, Protection()),
            (name, reason) => RecordRemovalBlocked("the marks list", name, reason),
            name => ItemProtectionRule.For(name, ItemList.GradedFolders, ProtectionWhenActedOn())));
        // BELOW the list, not above it: the caption says "a page in one of
        // these", and above the list "these" followed the section header
        // "Marks" and referred to nothing. The mac has always drawn it here.
        Form.Children.Add(FormBuilders.ExampleCaption(GradedFolderRule.Caption));

        // The marks list is where a teacher is first told that a folder's NAME
        // decides what the site does with it, so it is where they are most
        // likely to wonder what else is being read that way. Same placement as
        // the mac's, directly under this section's caption.
        Form.Children.Add(FoldersHelpButton());

        // -------- My progress (#595) --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption(CourseSettingsWording.MyProgressHeader, null));
        _myProgress?.LetGo();
        _myProgress = new MyProgressSettingsView(() => Config, _headings, MarkChanged);
        Form.Children.Add(_myProgress.Root);

        // -------- Sidebar Visibility --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Sidebar Visibility", null));
        Form.Children.Add(FormBuilders.SidebarVisibilityTable(Config.AllSidebarItems,
            () => Config.HiddenItems, v => Config.HiddenItems = v,
            () => Config.ExpandableItems, v => Config.ExpandableItems = v, MarkChanged));

        // -------- Per-section settings --------
        BuildSectionSettings();
    }

    /// <summary>The success criteria headings, their rows open and selected, for this page's life (#595).</summary>
    private readonly SuccessCriteriaHeadingsList _headings;

    /// <summary>The group as the form last drew it.</summary>
    private MyProgressSettingsView? _myProgress;

    // ---- Section Settings (#986; courseSettingsWording, sectionPreviewLook) ----

    /// <summary>The section "Settings for" names, kept while the form is drawn again.</summary>
    private readonly ChosenSection _chosenSection = new();

    /// <summary>Advanced stays as the teacher left it when another section is chosen, but opens by itself for a custom domain that cannot be an address (<see cref="ChosenSection.OpensAdvanced"/>).</summary>
    private bool _showsAdvanced;

    /// <summary>The section whose marked custom domain the banner sent the teacher to, until its box has been brought into view, once (ruling 209.4).</summary>
    private int? _sectionToBringIntoView;

    /// <summary>The sections "Settings for" lists, in its order.</summary>
    private IReadOnlyList<int> _sectionsListed = Array.Empty<int>();

    /// <summary>All null for a course with no sections, which has no group.</summary>
    private ComboBox? _settingsFor;
    private SectionPreviewRow? _previews;
    private StackPanel? _sectionArea;

    /// <summary>The typed fields of the section shown, by their names in <see cref="_typedFields"/>.</summary>
    private readonly List<string> _sectionFields = new();

    private TextBlock? _gradeWarningSlot;

    /// <summary>The app's own list, read once: it never changes while Plantoir runs.</summary>
    private static readonly Lazy<IReadOnlyList<ColourScheme>> Schemes =
        new(() => ColourSchemeCatalog.Load(BundledToolchain.Root));

    /// <summary>
    /// One group for every section: the combo box that chooses one, a preview
    /// of each section's website, and the chosen section's settings.
    /// </summary>
    private void BuildSectionSettings()
    {
        _settingsFor = null;
        _previews = null;
        _sectionArea = null;
        _sectionFields.Clear();
        _gradeWarningSlot = null;
        _sectionsListed = Config.SectionNumbers;
        if (_sectionsListed.Count == 0) return;

        Form.Children.Add(FormBuilders.SectionHeaderWithCaption(CourseSettingsWording.SectionSettingsHeader, null));

        var settingsFor = new ComboBox { MinWidth = 160 };
        foreach (int section in _sectionsListed) settingsFor.Items.Add(CourseSettingsWording.SectionName(section));
        AutomationProperties.SetAutomationId(settingsFor, "settingsForSection");
        AutomationProperties.SetName(settingsFor, CourseSettingsWording.SettingsForLabel);
        settingsFor.SelectionChanged += (_, _) =>
        {
            if (settingsFor.SelectedIndex >= 0) ChooseSection(_sectionsListed[settingsFor.SelectedIndex]);
        };
        var label = new TextBlock
        {
            Text = CourseSettingsWording.SettingsForLabel,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The combo box beside it has these words as its own name.
        AutomationProperties.SetAccessibilityView(label, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var chooser = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        chooser.Children.Add(label);
        chooser.Children.Add(settingsFor);
        Form.Children.Add(chooser);
        _settingsFor = settingsFor;

        _previews = new SectionPreviewRow(_sectionsListed, ChooseSection, FormScroll);
        Form.Children.Add(_previews.Root);
        ShowThePreviews();

        _sectionArea = new StackPanel { Spacing = 8 };
        Form.Children.Add(_sectionArea);
        ShowTheChosenSection();
    }

    /// <summary>
    /// The combo box or a preview chose a section. What is being typed ends
    /// for the section it was typed in, and only then do the controls change.
    /// Nothing is written for the choice itself.
    /// </summary>
    private void ChooseSection(int section)
    {
        if (_chosenSection.Among(_sectionsListed) == section) return;
        EndTheSectionsEdits();
        _domainEntries.Clear();   // a refused address goes with its box
        _sectionToBringIntoView = null;   // the teacher is at work: the page is not scrolled for them
        _chosenSection.Choose(section);
        ShowTheChosenSection();
    }

    /// <summary>
    /// The section's fields are about to go. Each is taken whether or not it
    /// still has the keyboard: a click moves the keyboard before it chooses,
    /// and WinUI tells the field so later.
    /// </summary>
    private void EndTheSectionsEdits()
    {
        foreach (var (_, settle) in _emojiFields.ToList()) settle();
        foreach (string name in _sectionFields.ToList())
        {
            if (_typedFields.TryGetValue(name, out TypedField? field)) field.Take();
            _autosave.FieldWasLeft(name);
        }
    }

    /// <summary>
    /// Advanced was closed: each domain's edit ends as if its box were left, so
    /// a good one is kept, and what cannot be an address is dropped with
    /// nothing said (ruling 209.24D). Taken here whether or not the box still
    /// has the keyboard, since WinUI says it was left later.
    /// </summary>
    private void DropWhatIsHalfTypedInTheDomains()
    {
        foreach (string name in _sectionFields.ToList())
        {
            if (!_typedFields.TryGetValue(name, out TypedField? field) || field.Domain is not { } domain) continue;
            field.Take();
            _autosave.FieldWasLeft(name);
            domain.Holds.Drop();
            ShowWhatIsKept(field);
        }
    }

    /// <summary>Names the chosen section, marks its preview and makes its controls, new ones, so that no field carries one section's text to another.</summary>
    private void ShowTheChosenSection()
    {
        if (_sectionArea is null || _chosenSection.Among(_sectionsListed) is not { } section) return;
        foreach (string name in _sectionFields) _typedFields.Remove(name);
        _sectionFields.Clear();
        _emojiFields.Clear();
        if (_settingsFor is not null) _settingsFor.SelectedIndex = _sectionsListed.ToList().IndexOf(section);
        _previews?.MarkChosen(section);
        _sectionArea.Children.Clear();
        if (_chosenSection.OpensAdvanced(section, Config)) _showsAdvanced = true;
        BuildSectionBlock(_sectionArea, section);
    }

    private void ShowThePreviews() =>
        _previews?.Show(section => SectionPreviewLook.For(Config, section, Schemes.Value));

    private void BuildSectionBlock(StackPanel area, int section)
    {
        area.Children.Add(FormBuilders.EmojiChoiceField("Header emoji",
            () => Config.Emoji(section), v => Config.SetEmoji(section, v), MarkChanged,
            (box, settle) =>
            {
                AutomationProperties.SetAutomationId(box, $"emojiField-section{section}");
                _emojiFields.Add((box, settle));
                ForgetTheTypingOnceLeft(box);
            }));

        var marker = new ToggleSwitch { IsOn = Config.ShowsSectionMarker(section), OnContent = "", OffContent = "" };
        marker.Toggled += (_, _) => { Config.SetShowsSectionMarker(section, marker.IsOn); MarkChanged(); };
        var markerRow = FormBuilders.LabeledRow("Show section marker in the site title", marker);
        markerRow.Children.Add(FormBuilders.ExampleCaption($"e.g. \"S{section}\" appears beside the course code"));
        area.Children.Add(markerRow);

        var grade = new ToggleSwitch { IsOn = Config.ShowsGradeInTitle(section), OnContent = "", OffContent = "" };
        AutomationProperties.SetAutomationId(grade, $"gradeInTitleToggle-section{section}");
        var gradeRow = FormBuilders.LabeledRow("Show the grade in the site title", grade);
        var warningSlot = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        gradeRow.Children.Add(warningSlot);
        _gradeWarningSlot = warningSlot;
        grade.Toggled += (_, _) =>
        {
            Config.SetShowsGradeInTitle(section, grade.IsOn);
            MarkChanged();
            RefreshGradeWarning();
        };
        area.Children.Add(gradeRow);
        RefreshGradeWarning();

        var schemeBox = new ComboBox { MinWidth = 320 };
        string currentScheme = Config.ColourSchemeId(section);
        var schemeRows = ColourSchemeCatalog.RowsFor(currentScheme, Schemes.Value);
        foreach (string schemeName in schemeRows.Names) schemeBox.Items.Add(schemeName);
        schemeBox.SelectedIndex = schemeRows.SelectedIndex;
        AutomationProperties.SetAutomationId(schemeBox, $"colourSchemePicker-section{section}");
        schemeBox.SelectionChanged += (_, _) =>
        {
            if (schemeBox.SelectedIndex < 0) return;
            Config.SetColourSchemeId(section, schemeRows.Ids[schemeBox.SelectedIndex]);
            MarkChanged();
        };
        area.Children.Add(FormBuilders.LabeledRow("Colour scheme", schemeBox));

        BuildFontRows(area, section);

        // Advanced: the custom domain, closed at first unless one is wrong. One field per
        // destination that can have a domain (never local_folder — a
        // domain is something a browser visits, and a folder is not).
        // Mirrors the mac's SectionSettingsView (row 307).
        var advanced = new Expander
        {
            Header = "Advanced",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 8, 0, 0),
            IsExpanded = _showsAdvanced,
        };
        AutomationProperties.SetAutomationId(advanced, "sectionAdvanced");
        advanced.Expanding += (_, _) => _showsAdvanced = true;
        advanced.Collapsed += (_, _) =>
        {
            _showsAdvanced = false;
            DropWhatIsHalfTypedInTheDomains();
        };
        var domainDestinations = Config.AllDeployDestinations.Where(d => d.Type != "local_folder").ToList();
        var domainArea = new StackPanel { Spacing = 8 };
        bool bringsTheMarkIntoView = _sectionToBringIntoView == section;
        foreach (var destination in domainDestinations)
        {
            string destinationType = destination.Type;
            string label = domainDestinations.Count > 1
                ? $"{DeployCommand.DestinationDescription(destination)} custom domain"
                : "Custom domain";
            string serviceName = DeployCommand.DestinationDescription(destination);

            string field = $"custom_domains-{section}-{destinationType}";
            if (!_domainEntries.TryGetValue(field, out CustomDomainEntry? holds)) _domainEntries[field] = holds = new CustomDomainEntry();
            var domainBox = new TextBox
            {
                Text = holds.Shown(Config.CustomDomain(section, destinationType)),
                IsSpellCheckEnabled = false,
            };
            string fieldId = $"customDomainField-section{section}-{destinationType}";
            var domain = new DomainBox(holds, new RefusedEntry(domainBox, fieldId + "-problem"), () => Config.CustomDomain(section, destinationType));
            domain.Show();
            var domainPanel = FormBuilders.LabeledRow(label, domain.Drawn);
            var domainCaption = FormBuilders.ExampleCaption(
                $"e.g. ics3u.yourschool.ca — links to your live site will use this domain instead of the {serviceName} address. Your site must already answer there (set the domain up in {serviceName} first). Leave empty to use the {serviceName} address.");
            domainPanel.Children.Add(domainCaption);
            AutomationProperties.SetAutomationId(domainBox, fieldId);
            _sectionFields.Add(field);
            FollowTypedField(domainBox, field, "custom_domains",
                () => Config.CustomDomain(section, destinationType), v => Config.SetCustomDomain(section, destinationType, v), domain: domain);
            domainArea.Children.Add(domainPanel);
            if (bringsTheMarkIntoView && holds.IsMarked(Config.CustomDomain(section, destinationType)))
            {
                bringsTheMarkIntoView = false;   // the first marked one
                BringIntoViewOnceLoaded(domainPanel, section);
            }
        }
        advanced.Content = domainArea;
        area.Children.Add(advanced);
    }

    /// <summary>
    /// The banner opened this page: the marked box, with its sentence, comes
    /// into view as it is loaded, once (ruling 209.4). A form drawn again before
    /// that asks again; after it, never.
    /// </summary>
    private void BringIntoViewOnceLoaded(FrameworkElement marked, int section)
    {
        marked.Loaded += (_, _) =>
        {
            if (_sectionToBringIntoView != section) return;
            _sectionToBringIntoView = null;
            marked.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = false });
        };
    }

    private void BuildFontRows(StackPanel area, int section)
    {
        var current = Config.Font(section);

        var pairingBox = new ComboBox { MinWidth = 320 };
        var pairings = FontCatalog.Pairings.ToList();
        int selected = pairings.FindIndex(p => p.Header == current.Header && p.Body == current.Body);
        foreach (var pairing in pairings)
            pairingBox.Items.Add(FontCatalog.PairingLabel(pairing.Header, pairing.Body));
        if (selected < 0)
        {
            pairingBox.Items.Add($"Custom: {current.Header} — {current.Body}");
            selected = pairings.Count;
        }
        pairingBox.SelectedIndex = selected;

        pairingBox.SelectionChanged += (_, _) =>
        {
            if (pairingBox.SelectedIndex >= 0 && pairingBox.SelectedIndex < pairings.Count)
            {
                var pairing = pairings[pairingBox.SelectedIndex];
                var existing = Config.Font(section);
                Config.SetFont(section, new FontChoice(pairing.Header, pairing.Body, existing.Code));
                MarkChanged();
            }
        };
        area.Children.Add(FormBuilders.LabeledRow("Header & body fonts", pairingBox));

        var codeBox = new ComboBox { MinWidth = 320 };
        var codeFonts = FontCatalog.CodeFonts.ToList();
        int codeSelected = codeFonts.IndexOf(current.Code);
        foreach (string font in codeFonts) codeBox.Items.Add(font);
        if (codeSelected < 0) { codeBox.Items.Add(current.Code); codeSelected = codeFonts.Count; }
        codeBox.SelectedIndex = codeSelected;
        var codeSample = new TextBlock
        {
            Text = "for number in range(10):  # code samples use this font",
            FontSize = 12,
            FontFamily = FormBuilders.BundledFontFamily(current.Code),
        };
        codeBox.SelectionChanged += (_, _) =>
        {
            if (codeBox.SelectedIndex >= 0 && codeBox.SelectedIndex < codeFonts.Count)
            {
                var existing = Config.Font(section);
                Config.SetFont(section, existing with { Code = codeFonts[codeBox.SelectedIndex] });
                MarkChanged();
                codeSample.FontFamily = FormBuilders.BundledFontFamily(codeFonts[codeBox.SelectedIndex]);
            }
        };
        var codeRow = FormBuilders.LabeledRow("Code font", codeBox);
        codeRow.Children.Add(FormBuilders.SampleBox(codeSample));
        area.Children.Add(codeRow);
    }

    private void RefreshGradeWarning()
    {
        if (_gradeWarningSlot is not { } slot || _chosenSection.Among(_sectionsListed) is not { } section) return;
        string? warning = CourseConfiguration.GradeInTitleWarning(
            NameInItsBox(), _course.Code, Config.ShowsGradeInTitle(section));
        if (warning is not null)
        {
            StatusColour.Say(slot, warning, StatusKind.Warning);
        }
        else
        {
            StatusColour.Say(slot, "e.g. \"Grade 12\" before the course name — applied the next time this section builds", null);
            slot.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        }
    }

    // ---- Buttons ---------------------------------------------------------

    /// <summary>
    /// Course Settings → Printing (#496; mac #454, <c>PrintSettingsView</c>):
    /// what a printed handout carries in its corners. Course-wide, because a
    /// handout is the same paper for every section; the build composes the
    /// corners from these four keys on every build, and the sketch follows
    /// the same rule (<see cref="PrintCorners"/>).
    /// </summary>
    /// <remarks>
    /// Every control's value is set BEFORE its handler is attached, and the
    /// setters are no-ops for the value they would read back: WinUI raises
    /// TextChanged for text set in code, later, so a stored "   " school name
    /// would otherwise be tidied away the moment the form opened, and the
    /// course would open with Save lit (plan review L9).
    /// </remarks>
    private void BuildPrintingSection()
    {
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption(CourseSettingsWording.PrintingHeader, null));

        var sketchTopLeft = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
        var sketchTopRight = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Right };
        var sketchBottomLeft = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
        var sketchBottomRight = new TextBlock { FontSize = 12, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Right };
        void RefreshSketch()
        {
            var sketch = PrintCorners.Sketch(Config, ReferenceCourse.RealCode(_course));
            sketchTopLeft.Text = sketch.TopLeft;
            sketchTopRight.Text = sketch.TopRight;
            sketchBottomLeft.Text = sketch.BottomLeft;
            sketchBottomRight.Text = sketch.BottomRight;
        }
        // The ids go on the four TextBlocks, not on the box: a Border (and a
        // Grid) has no automation peer in WinUI, so an id on the box is never
        // offered to UI Automation (measured 2026-10-15, the first unlocked
        // run of CourseSettingsPrintingUiTests: "Never found the corner sketch").
        AutomationProperties.SetAutomationId(sketchTopLeft, "printCornersSketch_topLeft");
        AutomationProperties.SetAutomationId(sketchTopRight, "printCornersSketch_topRight");
        AutomationProperties.SetAutomationId(sketchBottomLeft, "printCornersSketch_bottomLeft");
        AutomationProperties.SetAutomationId(sketchBottomRight, "printCornersSketch_bottomRight");

        var schoolNameField = new TextBox { Text = Config.PrintSchoolName, MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(schoolNameField, "printSchoolNameField");
        FollowTypedField(schoolNameField, "print_school_name", "print_school_name",
            () => Config.PrintSchoolName, v => Config.PrintSchoolName = v, RefreshSketch);
        Form.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.PrintingSchoolName, schoolNameField));

        var blanksRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
        foreach (string blank in CourseConfiguration.PrintBlankOrder)
        {
            var toggle = new ToggleSwitch { IsOn = Config.PrintBlanks.Contains(blank), OnContent = "", OffContent = "" };
            AutomationProperties.SetAutomationId(toggle, "printBlank_" + blank);
            toggle.Toggled += (_, _) =>
            {
                var chosen = Config.PrintBlanks.Where(existing => existing != blank).ToList();
                if (toggle.IsOn) chosen.Add(blank);
                Config.PrintBlanks = chosen;
                RefreshSketch();
                MarkChanged();
            };
            blanksRow.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.PrintingBlank(blank, Config.ClassNoun), toggle));
        }
        var blanksPanel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        blanksPanel.Children.Add(new TextBlock { Text = CourseSettingsWording.PrintingBlanks, FontSize = 13 });
        blanksPanel.Children.Add(blanksRow);
        Form.Children.Add(blanksPanel);

        ComboBox PlacePicker(string automationId, Func<string> get, Action<string> set)
        {
            var picker = new ComboBox { MinWidth = 200 };
            foreach (string place in CourseConfiguration.PrintPlaces) picker.Items.Add(CourseSettingsWording.PrintingPlace(place));
            picker.SelectedIndex = CourseConfiguration.PrintPlaces.ToList().IndexOf(get());
            AutomationProperties.SetAutomationId(picker, automationId);
            picker.SelectionChanged += (_, _) =>
            {
                if (picker.SelectedIndex < 0) return;
                string chosen = CourseConfiguration.PrintPlaces[picker.SelectedIndex];
                if (chosen == get()) return;
                set(chosen);
                RefreshSketch();
                MarkChanged();
            };
            return picker;
        }
        Form.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.PrintingSchoolNameGoes,
            PlacePicker("printSchoolNameAtPicker", () => Config.PrintSchoolNameAt, v => Config.PrintSchoolNameAt = v)));
        Form.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.PrintingCourseCodeGoes,
            PlacePicker("printCourseCodeAtPicker", () => Config.PrintCourseCodeAt, v => Config.PrintCourseCodeAt = v)));

        var sketchGrid = new Grid { RowSpacing = 28, ColumnSpacing = 16 };
        sketchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sketchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sketchGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sketchGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(sketchTopRight, 1);
        Grid.SetRow(sketchBottomLeft, 1);
        Grid.SetRow(sketchBottomRight, 1);
        Grid.SetColumn(sketchBottomRight, 1);
        sketchGrid.Children.Add(sketchTopLeft);
        sketchGrid.Children.Add(sketchTopRight);
        sketchGrid.Children.Add(sketchBottomLeft);
        sketchGrid.Children.Add(sketchBottomRight);
        var sketchBox = FormBuilders.SampleBox(sketchGrid);
        sketchBox.Margin = new Thickness(0, 10, 0, 0);
        RefreshSketch();
        Form.Children.Add(sketchBox);
        Form.Children.Add(FormBuilders.ExampleCaption(CourseSettingsWording.PrintingCaption));
        Form.Children.Add(new MaterialsFolderView(_window, _course, SayOfTheMaterialsFolder).Root);
    }

    /// <summary>
    /// What a write has to say, added to what the strip says that is still
    /// true (<c>savingSettings.theStrip</c>). The deploys set for later are
    /// read off the window's thread.
    /// </summary>
    private async Task SayWhatThereIsToDo(CourseConfiguration.SaveReport report, CourseConfiguration written,
                                          IReadOnlyList<CourseConfiguration.DeployDestination> before)
    {
        if (Path.GetDirectoryName(Path.GetDirectoryName(_course.DirectoryPath)) is not { } workingFolder) return;
        var course = new Course(_course.Code, _course.DirectoryPath, written);
        // Before the wait below: a preview started during it has the new settings.
        ImmutableList<Guid> olderPreviews = OpenPreviewsOfThisCourse().Select(lease => lease.Start).ToImmutableList();
        var (stillToCome, aboutScheduled) = await Task.Run<(IReadOnlyList<(int Section, DateTime Moment)>, IReadOnlyList<SettingsStrip.ScheduledDeploy>)>(() =>
        {
            try
            {
                var toCome = Plantoir.Core.Assist.ScheduledRun.StillToCome(workingFolder, course.Code);
                return (toCome, Plantoir.Core.Assist.ScheduledRun.AfterAWrite(toCome, course, before, AppSettings.Load().CloudflareAccountId));
            }
            catch (Exception error)
            {
                App.LogDiagnostic($"Course Settings: the deploys set for later could not be read: {error.Message}");
                return (Array.Empty<(int, DateTime)>(), Array.Empty<SettingsStrip.ScheduledDeploy>());
            }
        });
        if (PageOnScreen is not { } page) return;
        // A running deploy comes before a preview: it is the one that sends
        // the earlier settings out, and no preview starts beside it.
        var running = CourseActivity.IsPublishing(workingFolder, _course.Code) ? SettingsStrip.WhatIsRunning.ADeploy
            : olderPreviews.Count > 0 ? SettingsStrip.WhatIsRunning.APreview : SettingsStrip.WhatIsRunning.Nothing;
        // The sidebar list (#272): the last write wins for the whole of it, but said.
        var latest = new SettingsStrip(report.ReplacedChangesFromElsewhere.Contains("hidden"), aboutScheduled.ToImmutableList(), running) { OlderPreviews = olderPreviews };
        // The settings may have been read again since the write, by an Undo.
        IReadOnlyList<string> goesTo = SettingsStrip.DestinationsOf(page.Config.AsLastSaved());
        page.Show(page._strip.Then(latest, stillToCome, goesTo).KeepingDeploysTo(goesTo)
                             .WhileOlderPreviewsAreUp(OpenPreviewsOfThisCourse()));
    }

    /// <summary>
    /// Stopped part way and not finished at once (#899 W8c-1b): the one alert
    /// (its offer line is already on the trail). Not Now leaves the change on
    /// screen, and what waits behind it to Try Again; a Put It Back that
    /// failed says so, naming no file.
    /// </summary>
    /// <param name="change">The finished change that stopped (#986): only its settings go back.</param>
    private async Task<SettingsAutosave.Outcome> OfferToPutItBack(SettingCouldNotFinishException couldNotFinish, SettingsAutosave.Change change)
    {
        SettingPutBackAnswer answer = await AnswerOrTheWindowGone(couldNotFinish.Offer);
        // What was typed as the alert came up is the setting's before the file is read again.
        if (!_window.IsClosed) TakeWhatTheEditedFieldHolds();
        string? stillNot = SettingPutBack.AnswerForAChange(answer, couldNotFinish.Offer, _course, change);
        // With the window gone nobody can press Try Again: what waits is written now.
        if (_window.IsClosed) return SettingsAutosave.Outcome.StoppedPartWay;
        PageOnScreen?.ShowNotWritten(stillNot, canTryAgain: false);
        if (answer != SettingPutBackAnswer.PutItBack) return SettingsAutosave.Outcome.LeftAsItStopped;
        PageOnScreen?.BuildFormKeepingTheField();
        if (PageOnScreen is { } page) page.ShowTheName();
        return stillNot is null ? SettingsAutosave.Outcome.StoppedPartWay : SettingsAutosave.Outcome.LeftAsItStopped;
    }

    /// <summary>
    /// The alert's answer, or Not Now as soon as its window has closed: WinUI
    /// need not end a dialog whose window went, and a quit waits for the
    /// write that asked.
    /// </summary>
    private async Task<SettingPutBackAnswer> AnswerOrTheWindowGone(SettingPutBackOffer offer)
    {
        if (_window.IsClosed) return SettingPutBackAnswer.NotNow;
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void WindowGone(object sender, WindowEventArgs args) => gone.TrySetResult();
        _window.Closed += WindowGone;
        try
        {
            Task<SettingPutBackAnswer> asked = SettingPutBackAlert.AskAsync(offer, ShowAlertSafelyAsync);
            return await Task.WhenAny(asked, gone.Task) == asked ? await asked : SettingPutBackAnswer.NotNow;
        }
        finally { _window.Closed -= WindowGone; }
    }

    /// <summary>An alert's show (#899 W8c-1b), on the course's page, whichever of its forms asked (#986): an exception logged and answered as no answer (Not Now).</summary>
    private async Task<ContentDialogResult?> ShowAlertSafelyAsync(ContentDialog dialog)
    {
        if ((PageOnScreen ?? this).XamlRoot is not { } root || _window.IsClosed) return null;
        dialog.XamlRoot = root;
        try { return await dialog.ShowAsync(); }
        catch (Exception ex)
        {
            App.LogDiagnostic($"setting put-back alert: {ex.Message}");
            return null;
        }
    }

    /// <summary>This course's previews open anywhere in this app, for this working folder.</summary>
    private List<PreviewLeases.Lease> OpenPreviewsOfThisCourse()
    {
        string? workingFolder = Path.GetDirectoryName(Path.GetDirectoryName(_course.DirectoryPath));
        return PreviewLeases.Active
            .Where(lease => workingFolder is not null && WorkingFolder.IsTheSame(lease.FolderPath, workingFolder) &&
                            string.Equals(lease.CourseCode, _course.Code, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Preview, in the strip (#272 / mac #265): stop and start every preview
    /// of this course made with the earlier settings, in whichever window
    /// shows it, so it bakes in what was just written. Removes only the
    /// preview sentence.
    /// </summary>
    private async void PreviewAgain_Click(object sender, RoutedEventArgs e)
    {
        // Asked again before anything is stopped (#1068): a preview that is up
        // could not be started again from a folder that is not there.
        if (TheFolderIsAway) return;
        if (!await _window.TheFolderIsThereAsync()) return;
        var open = _strip.OlderAmong(OpenPreviewsOfThisCourse());
        if (open.Count == 0)
        {
            // The press came before the page heard that the last one had gone.
            Show(_strip.WithoutPreview());
            ActivityTrail.Note(ActivityTrail.Event.PreviewAgainAfterSettingsSaved,
                "Preview Again pressed in Course Settings for " + _course.Code + ": no preview was still open");
            return;
        }
        // Never while a Rename folder of the course is under way, in any
        // window (#899 W8b-19a2): refused at the press, before anything is
        // said or stopped, under "Cannot Preview Yet" as #473's refusal is.
        foreach (var lease in open)
        {
            if (CourseActivity.FolderRenameRefusal(lease.FolderPath, _course.Code) is { } renaming)
            {
                await ShowAlertSafelyAsync(new ContentDialog
                {
                    Title = "Cannot Preview Yet",
                    Content = renaming,
                    CloseButtonText = "OK",
                });
                return;
            }
        }
        // #473: never stop a preview that could not be started again — asked
        // before anything is said or stopped, so the button and the trail
        // line below stay true.
        if (open.Select(lease => lease.FolderPath).FirstOrDefault(folder => ToolchainReadiness.Refusal(folder) is not null)
                is { } notReadyFolder && App.WindowFor(notReadyFolder) is { } notReadyWindow)
        {
            await notReadyWindow.RefusedWhileTheFolderIsGettingReady(notReadyFolder, "Cannot Preview Yet");
            return;
        }
        Show(_strip.WithoutPreview());
        ActivityTrail.Note(ActivityTrail.Event.PreviewAgainAfterSettingsSaved,
            "Preview Again pressed in Course Settings for " + _course.Code + ": rebuilt section(s) " +
            string.Join(", ", open.Select(lease => lease.SectionNumber).Distinct().OrderBy(n => n)));
        foreach (var lease in open)
        {
            if (App.WindowFor(lease.FolderPath) is not { } main) continue;
            try
            {
                await main.StopPreviewForAsync(lease.FolderPath, lease.CourseCode, lease.SectionNumber);
                main.ShowPreviewFor(lease.CourseCode, lease.SectionNumber, isAskedFor: true);   // Preview Again, pressed (#1175)
            }
            catch (Exception error) { App.LogDiagnostic($"PreviewAgain_Click: {error}"); }
        }
    }

    /// <summary>The one Obsidian route (#488), as every row and menu item takes it.</summary>
    private void Obsidian_Click(object sender, RoutedEventArgs e) =>
        _window.WhenTheFolderIsThere(() => _ = _window.SidebarPane.OpenInObsidian(_course, null));
}
