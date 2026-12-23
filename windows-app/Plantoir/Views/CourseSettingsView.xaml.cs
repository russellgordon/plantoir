using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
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
    /// shows it, the teacher's unsaved typing kept, as Revert shows a re-read.
    /// </summary>
    internal void ShowTheUndoResult()
    {
        BuildFormKeepingTheField();
        RefreshDirtyState();
        HeaderName.Text = Config.CourseName;
    }

    public CourseSettingsView(MainWindow window, Course course)
    {
        InitializeComponent();
        _window = window;
        _course = course;
        HeaderCode.Text = course.Code;
        HeaderName.Text = course.Configuration.CourseName;
        ObsidianButton.IsEnabled = FolderActions.ObsidianIsInstalled;
        _autosave = new SettingsAutosave(
            current: () => Config.Values,
            lastReadOrWritten: () => Config.LastReadOrWritten(),
            write: WriteAFinishedChange,
            couldNotBeWritten: SayTheSettingsCouldNotBeSaved,
            anotherAction: () => Path.GetDirectoryName(Path.GetDirectoryName(_course.DirectoryPath)) is { } folder
                ? CourseActivity.UntilNothingElseChangesTheCourse(folder, _course.Code) : null);
        BuildForm();
        RefreshDirtyState();

        // An Account ID changed in Settings can free a held-back Save, or hold
        // one back (#491). Re-read the buttons only: it is not an unsaved edit
        // to this course, so never MarkChanged. Static event, so let go of it
        // when the view leaves the screen.
        // (An Unloaded that finds the view still loaded is WinUI's late one
        // after a re-host — measured in the wizard; see PublishingChoiceView.)
        Loaded += (_, _) => ListenForTheAccount(true);
        // Plantoir leaving the front ends an edit under way (#986).
        Loaded += (_, _) => { _window.Activated -= WindowActivated; _window.Activated += WindowActivated; };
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
            else App.LogDiagnostic("Course Settings: a late Unloaded while still loaded was ignored (still listening for the Account ID)");
        };
    }

    private bool _listeningForTheAccount;

    /// <summary>The Rename folder started from this page's sheet, if any (#899 W8b-20a2): what the page's going away halts.</summary>
    private FolderRenameRun? _renameRun;

    /// <summary>While the Rename folder sheet is up: draws its Cancel as the rename allows (enabled unless its swap has begun).</summary>
    private Action? _showTheSheetsCancel;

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
    /// Lets go of the static notices this view listens to (the Account ID's
    /// and a Rename folder's). Called from Unloaded and from
    /// <c>MainWindow.Closed</c>, which does not rely on WinUI raising Unloaded
    /// when a window closes (#899 W8b-19b review 1, MEDIUM 1). Safe twice: a
    /// second call finds nothing to let go of.
    /// </summary>
    internal void LetGo()
    {
        _window.Activated -= WindowActivated;
        ListenForTheAccount(false);
        StopFollowingTheQuit();
    }

    /// <summary>While the Rename folder sheet is up: its handler for THE flag's notice (#899 W8b-20b2).</summary>
    private Action? _followTheQuit;

    /// <summary>
    /// Lets go of THE flag's notice, from the sheet's closing and from
    /// LetGo, so a window closed with the sheet up does not rely on
    /// ShowAsync returning (20b review 1, LOW 1). Safe twice.
    /// </summary>
    private void StopFollowingTheQuit()
    {
        if (_followTheQuit is null) return;
        QuitGoingAhead.Shared.HasGoneAheadChanged -= _followTheQuit;
        _followTheQuit = null;
    }

    private void ListenForTheAccount(bool listen)
    {
        if (listen == _listeningForTheAccount) return;
        _listeningForTheAccount = listen;
        if (listen) AppSettings.CloudflareAccountIdChanged += OnAccountChangedInSettings;
        else AppSettings.CloudflareAccountIdChanged -= OnAccountChangedInSettings;
        // #899 W8b-19b2: a Rename folder's claim beginning or ending, in any
        // window, disables or frees Save; listened to for the same lifetime.
        if (listen) CourseActivity.FolderRenameChanged += OnFolderRenameChanged;
        else CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;
        // #949 E2b: and an Undo or Redo of this copy moving the course.
        if (listen) CourseActivity.UndoHoldsChanged += OnFolderRenameChanged;
        else CourseActivity.UndoHoldsChanged -= OnFolderRenameChanged;
    }

    private void OnFolderRenameChanged() => DispatcherQueue?.TryEnqueue(() =>
    {
        RefreshDirtyState();
        RefreshUnitWordButton();
        // #899 W8b-20a2: the swap beginning (or the rename ending) greys or
        // frees the sheet's Cancel.
        _showTheSheetsCancel?.Invoke();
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
        _renameUnitWordButton.IsEnabled = waits is null;
        _renameUnitWordWaits.Text = waits ?? "";
        _renameUnitWordWaits.Visibility = waits is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(_renameUnitWordButton, waits);
        AutomationProperties.SetHelpText(_renameUnitWordButton, waits ?? "");
    }

    private void OnAccountChangedInSettings() => DispatcherQueue?.TryEnqueue(RefreshDirtyState);

    private void MarkChanged()
    {
        RefreshDirtyState();
        HeaderName.Text = Config.CourseName;
        foreach (var (section, sample) in _fontSampleHeaders) sample.Text = SampleHeaderText(section);
        // The ONE place a change is noticed (#986): every control ends here,
        // once its whole change is made.
        _autosave.ValuesChanged();
    }

    // ---- Each finished change is written (#986) --------------------------------

    /// <summary>What writes each finished change, for this page's life and until its last write has ended.</summary>
    private readonly SettingsAutosave _autosave;

    /// <summary>One typed setting's field: the setting it is kept in, and how the form reads and sets it.</summary>
    private sealed record TypedField(TextBox Box, string Key, Func<string> Get, Action Take, TypedText Shown);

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
                                  Action? afterwards = null, bool orAfterAPause = false)
    {
        var shown = new TypedText(box.Text);
        // Only what was typed in THIS window: another window may have moved
        // the setting under text nobody typed here.
        bool Take()
        {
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
        FollowTheEdit(box, field, key, get, () => Take(), shown, returnEndsIt: !box.AcceptsReturn);
    }

    /// <summary>The edit in one field, from the keyboard's arrival to its leaving.</summary>
    private void FollowTheEdit(TextBox box, string field, string key, Func<string> get, Action take, TypedText shown, bool returnEndsIt)
    {
        _typedFields[field] = new TypedField(box, key, get, take, shown);
        box.GotFocus += (_, _) => { if (IsTheFieldNow(field, box)) _autosave.EditBegan(field, key); };
        box.LostFocus += (_, _) =>
        {
            // A field the form drew again took over: its edit goes on there.
            if (!IsTheFieldNow(field, box)) return;
            take();
            _autosave.FieldWasLeft(field);
            ShowWhatTheFieldsHold();
        };
        if (!returnEndsIt) return;
        box.KeyDown += (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter) return;
            take();
            _autosave.EditEnded(field);
        };
    }

    private bool IsTheFieldNow(string field, TextBox box) =>
        _typedFields.TryGetValue(field, out TypedField? now) && ReferenceEquals(now.Box, box);

    /// <summary>
    /// The edit under way has ended, its field keeping the keyboard: the
    /// window is closing, Plantoir is quitting, or another app came to the
    /// front. The write goes on after this returns
    /// (<see cref="SettingsAutosave.WhenEveryWriteEnds"/>).
    /// </summary>
    internal void WriteWhatIsBeingTyped()
    {
        TakeWhatTheEditedFieldHolds();
        _autosave.EveryEditEnded();
    }

    private void TheFieldsAreGone()
    {
        TakeWhatTheEditedFieldHolds();
        _autosave.EveryFieldWasLeft();
    }

    private void TakeWhatTheEditedFieldHolds()
    {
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
        if (args.WindowActivationState == WindowActivationState.Deactivated) WriteWhatIsBeingTyped();
    }

    /// <summary>Each typed field without the keyboard shows its setting as it is kept: a course name is cleaned as it is written.</summary>
    private void ShowWhatTheFieldsHold()
    {
        foreach (TypedField field in _typedFields.Values.ToList())
        {
            if (field.Box.FocusState != FocusState.Unfocused || TypedText.IsTheSame(field.Box.Text, field.Get())) continue;
            field.Shown.Put(field.Get());
            field.Box.Text = field.Get();
        }
    }

    /// <summary>Draws the form again and gives the keyboard back to the typed field that had it, its edit going on; one no longer there was left.</summary>
    private void BuildFormKeepingTheField()
    {
        TakeWhatTheEditedFieldHolds();
        string? edited = null;
        int caret = 0;
        foreach (var (name, field) in _typedFields)
        {
            if (field.Box.FocusState == FocusState.Unfocused) continue;
            edited = name;
            caret = field.Box.SelectionStart;
            break;
        }
        BuildForm();
        if (edited is null) return;
        FormScroll.UpdateLayout();
        if (_typedFields.TryGetValue(edited, out TypedField? drawn) && drawn.Box.Focus(FocusState.Programmatic))
            drawn.Box.SelectionStart = Math.Min(caret, drawn.Box.Text.Length);
        else _autosave.FieldWasLeft(edited);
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
            {
                if (!_window.IsClosed) RefreshDirtyState();
                return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);
            }
            Plantoir.ViewModels.WorkspaceViewModel.OtherCopiesReread(_course.ConfigFilePath, Config);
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
            if (_window.IsClosed) return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);

            if (report.KeptFromElsewhere.Count > 0) BuildFormKeepingTheField();
            else ShowWhatTheFieldsHold();
            RefreshDirtyState();
            HeaderName.Text = Config.CourseName;
            foreach (var (folder, _) in report.FoldersMade)
                ShowFolderNotice(SpecialNames.AddCreatesTheFolder.Replace("{name}", folder.Name));
            // Nothing says "Saved": only what there is to do.
            SaveStatus.Text = string.Join(" ", AfterAWrite(report, written, onDisk?.AllDeployDestinations ?? written.AllDeployDestinations));
            SaveStatus.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Done);
        }
        catch (SettingCouldNotFinishException couldNotFinish)
        {
            // The write ends once the question is answered: nothing is
            // written behind it.
            await OfferToPutItBack(couldNotFinish, change);
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.StoppedPartWay);
        }
        catch (Exception another) when (CourseConfiguration.IsRefusedForAnotherChange(another))
        {
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
                "could not save the settings for " + _course.Code + " — " + another.Message);
            if (!_window.IsClosed)
            {
                SaveStatus.Text = CourseConfiguration.SaveFailureLine(another, _course.Code);
                SaveStatus.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            }
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Refused);
        }
        catch (Exception error)
        {
            return new SettingsAutosave.Attempt(SettingsAutosave.Outcome.Failed, error);
        }
    }

    /// <summary>A change could not be written, twice: the trail says so, and the page, if it is still up, shows the one alert.</summary>
    private void SayTheSettingsCouldNotBeSaved(Exception error)
    {
        ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
            "could not save the settings for " + _course.Code + " — tried twice — " + error.Message);
        if (_window.IsClosed || !IsLoaded) return;
        RefreshDirtyState();
        _ = ShowAlertSafelyAsync(new ContentDialog
        {
            Title = CourseSettingsWording.CouldNotBeSavedTitle(ReferenceCourse.ShownCode(_course)),
            Content = CourseSettingsWording.CouldNotBeSavedMessage,
            CloseButtonText = "OK",
        });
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
    /// The sheet: the wizard's own question, the explanation, the "prose is
    /// left alone" line, the plan (pages, sections, links — surveyed once,
    /// OFF the UI thread, when the sheet opens), and a live refusal. Rename
    /// runs the whole rename off the UI thread and the sheet cannot be
    /// dismissed while it runs. The mac's UnitWordRenameSheet.
    /// </summary>
    private async Task OpenRenameUnitWordDialog()
    {
        string oldWord = Config.UnitWord;
        var facts = UnitWordRenamer.Facts(_course);
        string? interruptedTarget = null;
        UnitWordSurvey? survey = null;
        await Task.Run(() =>
        {
            interruptedTarget = UnitWordRenamer.InterruptedRenameTarget(facts);
            survey = UnitWordRenamer.Survey(facts);
        });

        var field = new TextBox { Text = interruptedTarget ?? oldWord, Header = UnitWordRenameWording.FieldLabel };
        AutomationProperties.SetAutomationId(field, "renameUnitWordField");
        var planText = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
        };
        AutomationProperties.SetAutomationId(problem, "renameUnitWordProblem");

        var body = new StackPanel { Spacing = 10 };
        if (interruptedTarget is not null)
            body.Children.Add(new TextBlock { Text = UnitWordRenameWording.InterruptedRename(oldWord, interruptedTarget), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(field);
        body.Children.Add(new TextBlock { Text = UnitWordRenameWording.Explanation, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        body.Children.Add(new TextBlock { Text = UnitWordRenameWording.ProseIsLeftAlone, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        body.Children.Add(planText);
        body.Children.Add(problem);

        var dialog = new ContentDialog
        {
            Title = UnitWordRenameWording.SheetTitle(oldWord),
            Content = body,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "renameUnitWordDialog");

        bool running = false;
        dialog.Closing += (_, args) => { if (running) args.Cancel = true; };

        void Recheck()
        {
            string typed = field.Text.Trim();
            planText.Text = survey is null ? UnitWordRenameWording.LookingOver
                : UnitWordRenameWording.Pages(survey.Pages, survey.Sections, _course.Code, oldWord, typed.Length == 0 ? oldWord : typed)
                  + " " + UnitWordRenameWording.Links(survey.Links);
            string? why = UnitWordRenamer.Problem(oldWord, field.Text, interruptedTarget);
            problem.Text = why ?? "";
            problem.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
            DialogButtons.EnablePrimary(dialog, why is null);
        }
        field.TextChanged += (_, _) => Recheck();
        Recheck();

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            string newWord = field.Text.Trim();
            string workingFolder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(_course.DirectoryPath)!)!;
            string coursesDirectory = System.IO.Path.GetDirectoryName(_course.DirectoryPath)!;
            try
            {
                // A Rename folder of the course first (#899 W8b-19a4b): the
                // sheet stays open with the sentence on its problem line.
                if (CourseActivity.FolderRenameRefusal(workingFolder, _course.Code) is { } renaming)
                {
                    problem.Text = renaming;
                    problem.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
                if (CourseActivity.IsPreviewing(workingFolder, _course.Code) || CourseActivity.IsPublishing(workingFolder, _course.Code))
                {
                    problem.Text = UnitWordRenameWording.ProblemBusy(_course.Code);
                    problem.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
                running = true;
                DialogButtons.EnablePrimary(dialog, false);
                problem.Text = UnitWordRenameWording.LookingOver;
                problem.Visibility = Visibility.Visible;
                var outcome = await Task.Run(() =>
                {
                    // The plan is redone at Rename: the destination check
                    // depends on the word typed and on the disk now.
                    var plan = UnitWordRenamer.Plan(oldWord, newWord, UnitWordRenamer.Facts(_course));
                    return UnitWordRenamer.Rename(plan, _course, coursesDirectory);
                });
                ShowFolderNotice(UnitWordRenameWording.Done(oldWord, newWord, outcome));
                BuildFormKeepingTheField();
            }
            catch (UnitWordRenameProblem failure)
            {
                problem.Text = failure.Message;
                problem.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
            catch (Exception error)
            {
                problem.Text = error.Message;
                problem.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
            finally
            {
                running = false;
                DialogButtons.EnablePrimary(dialog, true);
                deferral.Complete();
            }
        };

        try { await dialog.ShowAsync(); }
        catch (Exception ex) { App.LogDiagnostic($"rename unit word dialog: {ex.Message}"); }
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
        var problem = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
        };
        AutomationProperties.SetAutomationId(problem, "renameProblem");

        var body = new StackPanel { Spacing = 10 };
        if (interruptedTarget is not null)
        {
            body.Children.Add(new TextBlock
            {
                Text = SpecialNames.RenameInterrupted.Replace("{old}", oldName).Replace("{new}", interruptedTarget),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        body.Children.Add(field);
        body.Children.Add(explanation);
        body.Children.Add(problem);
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
        // A rename that stopped part way and could not be finished: its offer, shown once the sheet has closed.
        SettingPutBackOffer? renameOffer = null;

        bool Finishing() => interruptedTarget is not null
            && interruptedTarget.Equals(field.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        // Whether a rename started from this sheet is running (see the press below).
        bool renaming = false;
        // Rename (#899 W8b-20b2, the mac's canStart): enabled only while the
        // name may be used, nothing runs from this sheet, and no quit is going
        // ahead; otherwise in its standard disabled state, visible, with no
        // new sentence.
        void ShowRename() =>
            DialogButtons.EnablePrimary(dialog,
                FolderRenameRun.RenameCanStart(renaming, QuitGoingAhead.Shared)
                && SpecialFolderRenamer.Problem(field.Text, oldName, NamesInScope(scope), Finishing()) is null);
        void Recheck()
        {
            string? why = SpecialFolderRenamer.Problem(field.Text, oldName, NamesInScope(scope), Finishing());
            problem.Text = why ?? "";
            problem.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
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
        _showTheSheetsCancel = ShowCancel;
        _followTheQuit = () => DispatcherQueue?.TryEnqueue(ShowRename);
        QuitGoingAhead.Shared.HasGoneAheadChanged += _followTheQuit;
        try { await dialog.ShowAsync(); }
        catch (Exception ex) { App.LogDiagnostic($"rename dialog: {ex.Message}"); }
        finally { StopFollowingTheQuit(); }
        _showTheSheetsCancel = null;

        if (renameOffer is { } offer)
        {
            SettingPutBackAnswer answer = await SettingPutBackAlert.AskAsync(offer, ShowAlertSafelyAsync);
            string? stillNot = SettingPutBack.AnswerForARename(answer, offer, _course);
            if (answer == SettingPutBackAnswer.PutItBack)
            {
                BuildFormKeepingTheField();
                RefreshDirtyState();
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
    /// <see cref="RebuildProtectedRows"/> after any list edit or tick, and
    /// Revert. The one thing it cannot see is the disk changing underneath —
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

    // ---- Font sample text ------------------------------------------------

    /// <summary>
    /// Each section's font sample shows that section's OWN site title —
    /// computed exactly as the build will compute it, so the name, the grade
    /// switch, and the section-marker switch are all reflected in the
    /// candidate typeface.
    /// </summary>
    private readonly List<(int Section, TextBlock Block)> _fontSampleHeaders = new();

    /// <summary>The Unit word's Rename… and the reason line beneath it while it waits (#899 Win-37, Round 23 number 4); null for a numbered course, whose Rename… never opens.</summary>
    private Button? _renameUnitWordButton;
    private TextBlock? _renameUnitWordWaits;

    private string SampleHeaderText(int section) =>
        CourseConfiguration.ComputedSiteTitle(Config.CourseName, _course.Code, section,
            Config.ShowsGradeInTitle(section), Config.ShowsSectionMarker(section));

    private PublishingChoiceView? _publishingChoice;

    /// <summary>The held-back sentence last shown beside Save, so clearing it never clears a saved confirmation.</summary>
    private string? _heldBackShown;

    /// <summary>Whether this visit's trail already says Save was held back (once per visit, #387).</summary>
    private bool _heldBackRecorded;

    private void RefreshDirtyState()
    {
        // #387 (mac #364 #373; savingSettings.whatEnablesSave): a destination
        // problem holds Save back ONLY when the unsaved edit moves where the
        // course publishes. Before, `dirty && Problem is null` meant a course
        // whose folder is missing on this PC could not save a colour scheme,
        // and nothing near Save said why.
        // #899 W8b-19b2: and not while a Rename folder of the course runs
        // (the mac's maySave), the reason said beside Save.
        // #899 Win-37: and not while the course is renamed or restored, each
        // with its own reason (CourseActivity.LongChangeMenuReason).
        string? held = _window.Workspace.WorkspacePath is { } folder ? CourseActivity.LongChangeMenuReason(folder, _course.Code) : null;
        var state = SettingsSaveState.Decide(Config, _window.Workspace.Settings.CloudflareAccountId ?? "", held is not null, held);
        // #949 E2b (the mac's u7-12b Course.isBeingUndone): and not while an
        // Undo or Redo of this copy moves any part of the course; greyed
        // only, no sentence beside Save.
        bool undoing = _window.Workspace.WorkspacePath is { } undoneIn && CourseActivity.CourseIsBeingUndone(undoneIn, _course.Code);
        // #986: nothing holds a change back any more; Deploying says what is
        // missing beside the control.
        if (state.HeldBack)
            state = state with { SaveEnabled = held is null, Check = null, Reason = null };
        SaveButton.IsEnabled = state.SaveEnabled && !undoing;
        RevertButton.IsEnabled = state.RevertEnabled;

        if (state.Sentence is { } sentence)
        {
            SaveStatus.Text = sentence;
            _heldBackShown = sentence;
            // Never now (above): this line, its event and the contract's
            // whatEnablesSave go with Save itself (986-b), as on the mac.
            if (state.HeldBack && !_heldBackRecorded)
            {
                _heldBackRecorded = true;
                ActivityTrail.Note(ActivityTrail.Event.SettingsSaveHeldBack, "Save held back for " + _course.Code + " (" + state.Check + ")");
            }
        }
        else if (_heldBackShown is not null)
        {
            if (SaveStatus.Text == _heldBackShown) SaveStatus.Text = "";
            _heldBackShown = null;
        }
        SaveStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ---- The menu bar's Save and Revert (#488) ------------------------------

    /// <summary>Save or Revert may have changed whether it can be pressed: the menu bar re-reads them.</summary>
    public event EventHandler? SaveStateChanged;

    /// <summary>Course > Save Course Settings is live exactly when this Save button is (subjectMenus.settingsMaySave).</summary>
    internal bool SaveIsEnabled => SaveButton.IsEnabled;

    /// <summary>Course > Revert Course Settings is live exactly when this Revert button is.</summary>
    internal bool RevertIsEnabled => RevertButton.IsEnabled;

    /// <summary>The menu item (and its Ctrl+S) presses Save itself, on the button's own predicate, asked again now.</summary>
    internal void SaveFromTheMenu()
    {
        if (SaveButton.IsEnabled) Save_Click(SaveButton, new RoutedEventArgs());
    }

    /// <summary>The menu item presses Revert itself, on the button's own predicate, asked again now.</summary>
    internal void RevertFromTheMenu()
    {
        if (RevertButton.IsEnabled) Revert_Click(RevertButton, new RoutedEventArgs());
    }

    // ---- Form ------------------------------------------------------------

    private void BuildForm()
    {
        Form.Children.Clear();
        _renameUnitWordButton = null;
        _renameUnitWordWaits = null;
        _fontSampleHeaders.Clear();   // rebuilt below; Revert re-enters here
        _typedFields.Clear();
        _emojiFields.Clear();

        // Walked once per pass, before anything asks what the Marks list
        // offers or what the pool currently holds.
        _walkedFolders = CourseSettingsProtection.Walk(Config, _course.DirectoryPath);
        _nestedFolderNames = GradedFolderChoices.NamesIn(_walkedFolders);
        _curriculum = CurriculumFolderRule.ForCourse(Config, _course.DirectoryPath);

        // -------- Settings — Overall --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Settings — Overall", null));

        var nameBox = new TextBox { Text = Config.CourseName };
        AutomationProperties.SetAutomationId(nameBox, "courseNameField");
        FollowTypedField(nameBox, "course_name", "course_name", () => Config.CourseName, v => Config.CourseName = v, RebuildGradeWarnings);
        Form.Children.Add(FormBuilders.LabeledRow("Course name", nameBox));

        // The word for a unit, with Rename… beside it (#158). It commits to
        // DISK at once, like a folder rename, so it is a sheet and not a field.
        var unitWord = new TextBlock { Text = Config.UnitWord, VerticalAlignment = VerticalAlignment.Center };
        var renameUnitWord = new Button { Content = UnitWordRenameWording.RenameButton, Margin = new Thickness(12, 0, 0, 0) };
        AutomationProperties.SetAutomationId(renameUnitWord, "renameUnitWordButton");
        renameUnitWord.Click += (_, _) => _ = OpenRenameUnitWordDialog();
        var unitWordRow = new StackPanel { Orientation = Orientation.Horizontal };
        unitWordRow.Children.Add(unitWord);
        unitWordRow.Children.Add(renameUnitWord);
        Form.Children.Add(FormBuilders.LabeledRow(UnitWordRenameWording.FieldLabel, unitWordRow));
        if (Config.Naming.IsNumbered)
        {
            // A club's word was chosen in the wizard with its folder, heading
            // and noun (#274): Rename… is DISABLED, and says why beneath it.
            renameUnitWord.IsEnabled = false;
            Form.Children.Add(FormBuilders.ExampleCaption(UnitWordRenameWording.RowCaptionNumbered(Config.UnitWord)));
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

        // The club's three settings, LOCKED — a label and the value, no
        // control — and only those the course RECORDED (#274, #387; mac #376).
        var clubRows = ClubSettingsRows.Shown(Config);
        if (clubRows.Count > 0)
        {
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

        if (Config.IsClub(CourseNameCatalogs.Shared))
        {
            var shortBox = new TextBox { Text = Config.CustomShortName, MaxLength = 12 };
            FollowTypedField(shortBox, "custom_short_name", "custom_short_name", () => Config.CustomShortName, v => Config.CustomShortName = v);
            Form.Children.Add(FormBuilders.LabeledRow("Short label beside emoji (clubs, ≤ 12 characters)", shortBox));
        }

        var localeBox = new ComboBox { MinWidth = 320 };
        foreach (string code in LocaleCatalog.Codes) localeBox.Items.Add(LocaleCatalog.DisplayName(code));
        int localeIndex = LocaleCatalog.Codes.ToList().IndexOf(Config.Locale);
        localeBox.SelectedIndex = localeIndex >= 0 ? localeIndex : LocaleCatalog.Codes.ToList().IndexOf("en-US");
        localeBox.SelectionChanged += (_, _) =>
        {
            if (localeBox.SelectedIndex >= 0) { Config.Locale = LocaleCatalog.Codes[localeBox.SelectedIndex]; MarkChanged(); }
        };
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
        var notesRow = FormBuilders.LabeledRow("Include explanations on Curriculum Coverage page", notesToggle);
        notesRow.Children.Add(FormBuilders.ExampleCaption(
            "Shows “What counts” and “Reading it honestly” sections on the page"));
        Form.Children.Add(notesRow);

        // -------- Publishing (course-level: every section goes the same way) --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Deploying", null));
        _publishingChoice = new PublishingChoiceView(_window,
            () => Config.DeployTarget, v => Config.DeployTarget = v,
            () => Config.DeployFolderPath, v => Config.DeployFolderPath = v,
            // The account identifies the teacher, not the course: kept in app
            // settings, shown here read-only and changed in File ▸ Settings ▸
            // Deploying (#491) — typed here, it changed every other course too.
            () => _window.Workspace.Settings.CloudflareAccountId,
            () => Config.AdditionalDeployTargets, v => Config.AdditionalDeployTargets = v.ToList());
        _publishingChoice.Changed += MarkChanged;
        // Its fields write their own setting as they are typed in.
        _publishingChoice.FollowTypedFolders((box, key) =>
            FollowTheEdit(box, key, key, () => box.Text, () => { }, new TypedText(box.Text), returnEndsIt: true));
        Form.Children.Add(_publishingChoice.Root);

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
            name => _ = OpenRenameFolderDialog(name, FolderScope.Shared),
            name => ItemProtectionRule.For(name, ItemList.SharedFolders, ProtectionWhenActedOn())));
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
            name => _ = OpenRenameFolderDialog(name, FolderScope.PerSection),
            name => ItemProtectionRule.For(name, ItemList.PerSectionFolders, ProtectionWhenActedOn())));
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
        var howITeachProblem = FormBuilders.WarningCaption("");
        howITeachProblem.Visibility = Visibility.Collapsed;
        howITeachButton.Click += (_, _) =>
        {
            var (outcome, page, problem) = HowITeachSettingsRow.Press(_course.DirectoryPath, _course.Code);
            howITeachProblem.Text = problem ?? "";
            howITeachProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
            howITeachButton.Content = HowITeachSettingsRow.ButtonFor(_course.DirectoryPath);
            // Through the window's route and its closing question (#1003): a
            // course Obsidian has never seen is added only once the teacher
            // agrees to close Obsidian.
            if (page is not null)
                _window.SidebarPane.OpenHowITeachPageInObsidian(_course, page);
        };
        howITeachRow.Children.RemoveAt(1);
        howITeachRow.Children.Add(howITeachButton);
        howITeachRow.Children.Add(FormBuilders.ExampleCaption(HowITeachSettingsRow.Caption));
        howITeachRow.Children.Add(howITeachProblem);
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

        // -------- Sidebar Visibility --------
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption("Sidebar Visibility", null));
        Form.Children.Add(FormBuilders.SidebarVisibilityTable(Config.AllSidebarItems,
            () => Config.HiddenItems, v => Config.HiddenItems = v,
            () => Config.ExpandableItems, v => Config.ExpandableItems = v, MarkChanged));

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

        // -------- Per-section settings --------
        foreach (int section in Config.SectionNumbers)
            BuildSectionBlock(section);
    }

    private readonly System.Collections.Generic.Dictionary<int, TextBlock> _gradeWarningSlots = new();

    private void BuildSectionBlock(int section)
    {
        Form.Children.Add(FormBuilders.SectionHeaderWithCaption($"Section {section} Settings", null));

        Form.Children.Add(FormBuilders.EmojiChoiceField("Header emoji",
            () => Config.Emoji(section), v => Config.SetEmoji(section, v), MarkChanged,
            (box, settle) => _emojiFields.Add((box, settle))));

        var marker = new ToggleSwitch { IsOn = Config.ShowsSectionMarker(section), OnContent = "", OffContent = "" };
        marker.Toggled += (_, _) => { Config.SetShowsSectionMarker(section, marker.IsOn); MarkChanged(); };
        var markerRow = FormBuilders.LabeledRow("Show section marker in the site title", marker);
        markerRow.Children.Add(FormBuilders.ExampleCaption($"e.g. \"S{section}\" appears beside the course code"));
        Form.Children.Add(markerRow);

        var grade = new ToggleSwitch { IsOn = Config.ShowsGradeInTitle(section), OnContent = "", OffContent = "" };
        var gradeRow = FormBuilders.LabeledRow("Show the grade in the site title", grade);
        var warningSlot = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        gradeRow.Children.Add(warningSlot);
        _gradeWarningSlots[section] = warningSlot;
        grade.Toggled += (_, _) =>
        {
            Config.SetShowsGradeInTitle(section, grade.IsOn);
            MarkChanged();
            RebuildGradeWarnings();
        };
        Form.Children.Add(gradeRow);
        RefreshGradeWarning(section);

        // Colour scheme + swatch preview share one visual row.
        var schemes = ColourSchemeCatalog.Load(BundledToolchain.SupportPath("colour_schemes.json"));
        var schemeBox = new ComboBox { MinWidth = 320 };
        string currentScheme = Config.ColourSchemeId(section);
        int selectedIndex = -1;
        var schemeIds = new System.Collections.Generic.List<string>();
        if (currentScheme.Length == 0)
        {
            schemeBox.Items.Add(CourseSettingsWording.ColourSchemeNoneChosen);
            schemeIds.Add("");
            selectedIndex = 0;
        }
        foreach (var scheme in schemes)
        {
            schemeBox.Items.Add(scheme.Name);
            schemeIds.Add(scheme.Id);
            if (scheme.Id == currentScheme) selectedIndex = schemeIds.Count - 1;
        }
        schemeBox.SelectedIndex = Math.Max(selectedIndex, 0);
        var swatchRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        void RenderSwatches()
        {
            string id = schemeIds.ElementAtOrDefault(schemeBox.SelectedIndex) ?? "";
            var scheme = schemes.FirstOrDefault(s => s.Id == id);
            FormBuilders.FillSwatchRow(swatchRow, scheme?.SwatchValues ?? System.Array.Empty<string>());
        }
        RenderSwatches();
        schemeBox.SelectionChanged += (_, _) =>
        {
            string id = schemeIds.ElementAtOrDefault(schemeBox.SelectedIndex) ?? "";
            Config.SetColourSchemeId(section, id);
            MarkChanged();
            RenderSwatches();
        };
        var schemeRow = FormBuilders.LabeledRow("Colour scheme", schemeBox);
        schemeRow.Children.Add(FormBuilders.SampleBox(swatchRow));
        Form.Children.Add(schemeRow);

        BuildFontRows(section);

        // Advanced: the custom domain, collapsed by default. One field per
        // destination that can have a domain (never local_folder — a
        // domain is something a browser visits, and a folder is not).
        // Mirrors the mac's SectionSettingsView (row 307).
        var advanced = new Expander
        {
            Header = "Advanced",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var domainDestinations = Config.AllDeployDestinations.Where(d => d.Type != "local_folder").ToList();
        var domainArea = new StackPanel { Spacing = 8 };
        foreach (var destination in domainDestinations)
        {
            string destinationType = destination.Type;
            string label = domainDestinations.Count > 1
                ? $"{DeployCommand.DestinationDescription(destination)} custom domain"
                : "Custom domain";
            string serviceName = DeployCommand.DestinationDescription(destination);

            var domainBox = new TextBox
            {
                Text = Config.CustomDomain(section, destinationType),
                IsSpellCheckEnabled = false,
            };
            var domainPanel = FormBuilders.LabeledRow(label, domainBox);
            var domainCaption = FormBuilders.ExampleCaption(
                $"e.g. ics3u.yourschool.ca — links to your live site will use this domain instead of the {serviceName} address. Your site must already answer there (set the domain up in {serviceName} first). Leave empty to use the {serviceName} address.");
            var domainWarning = FormBuilders.WarningCaption("That doesn't look like a domain — e.g. ics3u.yourschool.ca");
            domainWarning.Visibility = Visibility.Collapsed;
            domainPanel.Children.Add(domainWarning);
            domainPanel.Children.Add(domainCaption);
            FollowTypedField(domainBox, $"custom_domains-{section}-{destinationType}", "custom_domains",
                () => Config.CustomDomain(section, destinationType), v => Config.SetCustomDomain(section, destinationType, v));
            domainBox.TextChanged += (_, _) =>
            {
                string entry = domainBox.Text.Trim();
                bool odd = entry.Length > 0 && (entry.Contains(' ') || !entry.Contains('.'));
                domainWarning.Visibility = odd ? Visibility.Visible : Visibility.Collapsed;
                domainCaption.Visibility = odd ? Visibility.Collapsed : Visibility.Visible;
            };
            domainArea.Children.Add(domainPanel);
        }
        advanced.Content = domainArea;
        Form.Children.Add(advanced);
    }

    private void BuildFontRows(int section)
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

        var headerSample = new TextBlock { Text = SampleHeaderText(section), FontSize = 19 };
        _fontSampleHeaders.Add((section, headerSample));
        var bodySample = new TextBlock { Text = "Body text on your site will look like this sentence does.", FontSize = 13 };
        var samplePanel = new StackPanel { Spacing = 4 };
        samplePanel.Children.Add(headerSample);
        samplePanel.Children.Add(bodySample);

        void ApplySampleFonts()
        {
            var choice = Config.Font(section);
            headerSample.FontFamily = FormBuilders.BundledFontFamily(choice.Header);
            bodySample.FontFamily = FormBuilders.BundledFontFamily(choice.Body);
        }
        ApplySampleFonts();

        pairingBox.SelectionChanged += (_, _) =>
        {
            if (pairingBox.SelectedIndex >= 0 && pairingBox.SelectedIndex < pairings.Count)
            {
                var pairing = pairings[pairingBox.SelectedIndex];
                var existing = Config.Font(section);
                Config.SetFont(section, new FontChoice(pairing.Header, pairing.Body, existing.Code));
                MarkChanged();
                ApplySampleFonts();
            }
        };
        var pairingRow = FormBuilders.LabeledRow("Header & body fonts", pairingBox);
        pairingRow.Children.Add(FormBuilders.SampleBox(samplePanel));
        Form.Children.Add(pairingRow);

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
        Form.Children.Add(codeRow);
    }

    private void RebuildGradeWarnings()
    {
        foreach (int section in _gradeWarningSlots.Keys) RefreshGradeWarning(section);
    }

    private void RefreshGradeWarning(int section)
    {
        if (!_gradeWarningSlots.TryGetValue(section, out var slot)) return;
        string? warning = CourseConfiguration.GradeInTitleWarning(
            Config.CourseName, _course.Code, Config.ShowsGradeInTitle(section));
        if (warning is not null)
        {
            slot.Text = warning;
            slot.Foreground = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"];
        }
        else
        {
            slot.Text = "e.g. \"Grade 12\" before the course name — applied the next time this section builds";
            slot.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        }
    }

    // ---- Buttons ---------------------------------------------------------

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        // Counts this copy's unsaved exclusion changes and says so on the
        // trail before the file is read back (#348): the click lines stay,
        // and this one says they were taken back.
        // Refused (#874: the file could not be read just now): the edits stay
        // in the form, and the line a Save's failure uses says so and why.
        if (!CourseSettingsExclusions.Revert(Config, _course.Code, _course.ConfigFilePath, out string? notReverted))
        {
            SaveStatus.Text = notReverted ?? "";
            SaveStatus.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
            return;
        }
        BuildForm();
        RefreshDirtyState();
        HeaderName.Text = Config.CourseName;
    }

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
            var sketch = PrintCorners.Sketch(Config, ReferenceCourse.ShownCode(_course));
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
            blanksRow.Children.Add(FormBuilders.LabeledRow(CourseSettingsWording.PrintingBlank(blank), toggle));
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
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            // Never while a Rename folder of the course is under way, in any
            // window (#899 W8b-19a2): refused at the click, said on Save's own
            // line, nothing written and the edits left unsaved.
            if (_window.Workspace.WorkspacePath is { } renamingIn
                && CourseActivity.FolderRenameRefusal(renamingIn, _course.Code) is { } renaming)
            {
                SaveStatus.Text = renaming;
                SaveStatus.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
                return;
            }
            // #949 E2b: Ctrl+S past the greyed Save while an Undo moves the
            // course writes nothing and says nothing; the edits stay unsaved.
            if (_window.Workspace.WorkspacePath is { } undoneIn
                && CourseActivity.CourseIsBeingUndone(undoneIn, _course.Code)) return;
            // Where the course deployed BEFORE this Save, off disk (#347): a
            // scheduled deploy goes where the course deploys when it RUNS, so a
            // Save that moves or breaks one is said now, while somebody is awake.
            // The printing settings are taken from the same read (#496): the
            // trail line compares what the FILE said with what this Save
            // wrote, as the mac does; unreadable compares with the defaults.
            IReadOnlyList<CourseConfiguration.DeployDestination> before;
            SettingsSavedLine.PrintingSnapshot? printingBefore = null;
            try
            {
                var onDisk = CourseConfiguration.Load(_course.ConfigFilePath);
                before = onDisk.AllDeployDestinations;
                printingBefore = SettingsSavedLine.PrintingSnapshot.From(onDisk);
            }
            catch { before = Config.AllDeployDestinations; }

            // A change still being written goes first (#986).
            await _autosave.WhenEverythingIsWritten();
            // ONE step on the list (#899 W8-12): one editJSON per member the
            // Save changes, planned again up to three times when a member of
            // its own changed meanwhile; refused, nothing is written and the
            // edits stay unsaved, said by the failure line below.
            var report = CourseConfiguration.SaveCourseSettings(_course);
            // Every OTHER window's copy of this course with nothing unsaved
            // reads the file again (#272 / mac #265); one with unsaved changes
            // is left alone, and its own Save merges.
            Plantoir.ViewModels.WorkspaceViewModel.OtherCopiesReread(_course.ConfigFilePath, Config);
            BuildForm();
            RefreshDirtyState();
            // The mac's wording, so the two trails read the same. Declared
            // when the trail was built and emitted by nobody until 2026-09-07.
            // Since #272 it also says what it kept or replaced from elsewhere,
            // and since #496 what the Save changed about printing.
            ActivityTrail.Note(ActivityTrail.Event.SettingsSaved,
                SettingsSavedLine.Compose(_course.Code, report, printingBefore,
                    SettingsSavedLine.PrintingSnapshot.From(Config)));

            List<string> afterSave = AfterAWrite(report, Config, before);
            SaveStatus.Text = afterSave.Count == 0 ? "Saved ✓" : "Saved ✓ " + string.Join(" ", afterSave);
            SaveStatus.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
            if (afterSave.Count > 0) return;   // none of these sentences fades; they stay until the next Save
            await Task.Delay(3000);
            SaveStatus.Text = "";
        }
        catch (SettingCouldNotFinishException couldNotFinish)
        {
            await OfferToPutItBack(couldNotFinish);
        }
        catch (Exception error)
        {
            // The exception's message can carry a path under the teacher's
            // home folder; LogRedactor redacts on the way IN
            // (windowsHomeFolder, pinned by problemReportRedaction case 2).
            // Its one known limit is pre-existing and shared with every other
            // line: an account name with a space in it loses only its first
            // word. The teacher's line names no file for a refused step
            // (#899 W8c-1b, the mac's LOW A2); the trail keeps it all.
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
                "could not save the settings for " + _course.Code + " — " + error.Message);
            SaveStatus.Text = CourseConfiguration.SaveFailureLine(error, _course.Code);
            SaveStatus.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        }
    }

    /// <summary>
    /// What a write has to say, in order: a sidebar list replaced from
    /// elsewhere, a deploy or a preview still showing the settings from before
    /// (with Preview Again), and a deploy set for later. Nothing when there is
    /// nothing to do.
    /// </summary>
    private List<string> AfterAWrite(CourseConfiguration.SaveReport report, CourseConfiguration written,
                                     IReadOnlyList<CourseConfiguration.DeployDestination> before)
    {
        IReadOnlyList<string> aboutScheduled = Array.Empty<string>();
        string? workingFolder = Path.GetDirectoryName(Path.GetDirectoryName(_course.DirectoryPath));
        if (workingFolder is not null)
        {
            try
            {
                aboutScheduled = Plantoir.Core.Assist.ScheduledRun.WhatASaveSays(
                    Plantoir.Core.Assist.ScheduledRun.StillToCome(workingFolder, _course.Code),
                    new Course(_course.Code, _course.DirectoryPath, written), before,
                    AppSettings.Load().CloudflareAccountId);
            }
            catch { aboutScheduled = Array.Empty<string>(); }
        }

        // specialNames.settingsSaveReplacedSidebarChange comes FIRST among
        // the after-Save sentences (#272): the last Save wins for the whole
        // list, but said.
        var afterSave = new List<string>();
        if (report.ReplacedChangesFromElsewhere.Contains("hidden")) afterSave.Add(CourseConfiguration.SaveReplacedSidebarChange);
        // A Save never reaches a running preview or publish (#272): say
        // which, and offer Preview Again for a preview. A publish wins
        // over a preview: it is the one that sends the old settings out.
        PreviewAgainButton.Visibility = Visibility.Collapsed;
        if (workingFolder is not null && CourseActivity.IsPublishing(workingFolder, _course.Code))
        {
            afterSave.Add(SavedSettings.SavedWhilePublishing);
        }
        else if (OpenPreviewsOfThisCourse().Count > 0)
        {
            afterSave.Add(SavedSettings.SavedWhilePreviewing);
            PreviewAgainButton.IsEnabled = true;
            PreviewAgainButton.Visibility = Visibility.Visible;
        }
        afterSave.AddRange(aboutScheduled);
        return afterSave;
    }

    /// <summary>
    /// Stopped part way and not finished at once (#899 W8c-1b): the one alert
    /// (its offer line is already on the trail), the edits left unsaved; a
    /// failed Put It Back says Save's line, naming no file.
    /// </summary>
    /// <param name="change">The finished change that stopped (#986): only its settings go back. Null for Save's.</param>
    private async Task OfferToPutItBack(SettingCouldNotFinishException couldNotFinish, SettingsAutosave.Change? change = null)
    {
        SettingPutBackAnswer answer = await AnswerOrTheWindowGone(couldNotFinish.Offer);
        // What was typed as the alert came up is the setting's before the file is read again.
        if (!_window.IsClosed) TakeWhatTheEditedFieldHolds();
        string? stillNot = change is null
            ? SettingPutBack.AnswerForASave(answer, couldNotFinish.Offer, _course)
            : SettingPutBack.AnswerForAChange(answer, couldNotFinish.Offer, _course, change);
        if (_window.IsClosed) return;
        if (answer == SettingPutBackAnswer.PutItBack)
        {
            BuildFormKeepingTheField();
            RefreshDirtyState();
            HeaderName.Text = Config.CourseName;
        }
        if (stillNot is not null)
        {
            SaveStatus.Text = stillNot;
            SaveStatus.Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        }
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

    /// <summary>The Put It Back alert's show (#899 W8c-1b): on this view's root, an exception logged and answered as no answer (Not Now).</summary>
    private async Task<ContentDialogResult?> ShowAlertSafelyAsync(ContentDialog dialog)
    {
        if (_window.IsClosed || XamlRoot is null) return null;
        dialog.XamlRoot = XamlRoot;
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
    /// Preview Again (#272 / mac #265): stop and start every open preview of
    /// this course, in whichever window shows it, so it bakes in what was just
    /// saved. Removes only the preview sentence; a replaced-sidebar sentence
    /// stays. When none is open any more the button stays, disabled, with
    /// settingsPreviewAgainNothingOpen.
    /// </summary>
    private async void PreviewAgain_Click(object sender, RoutedEventArgs e)
    {
        var open = OpenPreviewsOfThisCourse();
        if (open.Count == 0)
        {
            PreviewAgainButton.IsEnabled = false;
            SaveStatus.Text = SaveStatus.Text.Replace(SavedSettings.SavedWhilePreviewing, SavedSettings.PreviewAgainNothingOpen);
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
        SaveStatus.Text = SaveStatus.Text.Replace(" " + SavedSettings.SavedWhilePreviewing, "")
                                         .Replace(SavedSettings.SavedWhilePreviewing, "");
        PreviewAgainButton.Visibility = Visibility.Collapsed;
        ActivityTrail.Note(ActivityTrail.Event.PreviewAgainAfterSettingsSaved,
            "Preview Again pressed in Course Settings for " + _course.Code + ": rebuilt section(s) " +
            string.Join(", ", open.Select(lease => lease.SectionNumber).Distinct().OrderBy(n => n)));
        foreach (var lease in open)
        {
            if (App.WindowFor(lease.FolderPath) is not { } main) continue;
            try
            {
                await main.StopPreviewForAsync(lease.FolderPath, lease.CourseCode, lease.SectionNumber);
                main.ShowPreviewFor(lease.CourseCode, lease.SectionNumber);
            }
            catch (Exception error) { App.LogDiagnostic($"PreviewAgain_Click: {error}"); }
        }
    }

    /// <summary>The one Obsidian route (#488), as every row and menu item takes it.</summary>
    private void Obsidian_Click(object sender, RoutedEventArgs e) =>
        _ = _window.SidebarPane.OpenInObsidian(_course, null);
}
