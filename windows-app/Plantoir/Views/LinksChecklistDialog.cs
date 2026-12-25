using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// The links checklist (#392, #399, #405; mac <c>LinksChecklistSheet</c>):
/// pages students can reach a link to but cannot open, offered as a list the
/// teacher ticks. Every rule it shows is <see cref="LinksChecklistSheet"/>'s,
/// so the contract runner and these checkboxes cannot disagree; this file is
/// only the drawing.
/// </summary>
/// <remarks>
/// <para><b>Worked out once per change of the ticks, never per row per
/// redraw</b> (#405's measurement: 11.8 s for one redraw of a 461-row sheet
/// on the mac when it did). <see cref="Refresh"/> reads going, coming-with,
/// locked and shown-ticked once and paints every row from those four sets.</para>
///
/// <para>AutomationIds: <c>linksChecklistRow:&lt;place&gt;</c> on each row's
/// checkbox, <c>linksChecklistPublish</c> and <c>linksChecklistNotNow</c> on
/// the buttons (the primary and close buttons of the dialog).</para>
/// </remarks>
public sealed class LinksChecklistDialog
{
    private readonly LinksChecklistSheet _sheet;
    private readonly ContentDialog _dialog;

    /// <summary>The checklist's own title and content while the sheet says a page, or the backup, could not be saved, or that the working folder is away (#1068); null otherwise.</summary>
    private (object Title, object Content)? _beforeItStopped;
    private readonly Dictionary<string, (CheckBox Box, TextBlock Second)> _rows = new(StringComparer.Ordinal);
    private bool _painting;

    /// <summary>The small wheel beside Publish while the safety copy is saved (#1079, the mac's #912 pm-8).</summary>
    private readonly ProgressRing _wheel;

    /// <summary>Whether Publish was pressed and its answer has not come yet: the copy is being saved.</summary>
    private bool _saving;

#if DEBUG
    /// <summary>
    /// A UI test's (#1079): when set, every Publish holds before anything is saved or
    /// changed, until this release file exists. Set only by the app's
    /// <c>--links-checklist-copy-holds-for-tests</c>, in <c>App.xaml.cs</c>'s Debug block.
    /// </summary>
    public static string? CopyHoldsForTestsUntil { get; set; }
#endif

    public const string PublishAutomationId = "linksChecklistPublish";
    public const string NotNowAutomationId = "linksChecklistNotNow";
    public const string SavingACopyAutomationId = "linksChecklistSavingACopy";
    public static string RowAutomationId(string place) => "linksChecklistRow:" + LinksChecklist.Key(place);

    private LinksChecklistDialog(LinksChecklistSheet sheet)
    {
        _sheet = sheet;
        var fill = new Dictionary<string, string> { ["course"] = sheet.CourseCode, ["section"] = sheet.Section.ToString() };

        var list = new StackPanel { Spacing = 6 };
        list.Children.Add(new TextBlock { Text = LinksChecklistWording.Intro, TextWrapping = TextWrapping.Wrap });

        var shown = LinksChecklist.ShownOrder(sheet.Rows);
        var byKey = sheet.Rows.ToDictionary(r => LinksChecklist.Key(r.Place), StringComparer.Ordinal);
        foreach (string group in LinksChecklist.GroupOrder)
        {
            var inGroup = shown.Where(x => byKey.TryGetValue(LinksChecklist.Key(x.Place), out var row) && row.Group == group).ToList();
            if (inGroup.Count == 0) continue;
            list.Children.Add(new TextBlock
            {
                Text = group switch
                {
                    LinksChecklist.FromAClassGroup => ClassPageSchemes.Say(sheet.Noun, LinksChecklistWording.FromAClassHeading, LinksChecklistWording.FromAClassHeadingForAMeeting),
                    LinksChecklist.NotReachedGroup => LinksChecklistWording.NotReachedHeading,
                    _ => ClassPageSchemes.Say(sheet.Noun, LinksChecklistWording.ClassesHeading, LinksChecklistWording.ClassesHeadingForAMeeting),
                },
                Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                Margin = new Thickness(0, 10, 0, 0),
            });
            foreach (var (place, depth) in inGroup)
            {
                var row = byKey[LinksChecklist.Key(place)];
                var box = new CheckBox { Content = sheet.NameOf(row.Place), Margin = new Thickness(depth * 24, 0, 0, 0) };
                AutomationProperties.SetAutomationId(box, RowAutomationId(row.Place));
                var second = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.7,
                    Margin = new Thickness(depth * 24 + 28, -6, 0, 0),
                };
                string captured = row.Place;
                box.Checked += (_, _) => Toggled(captured, true);
                box.Unchecked += (_, _) => Toggled(captured, false);
                list.Children.Add(box);
                list.Children.Add(second);
                _rows[LinksChecklist.Key(row.Place)] = (box, second);
            }
        }
        if (sheet.Rows.Any(r => r.IsClass))
            list.Children.Add(new TextBlock { Text = ClassPageSchemes.Say(sheet.Noun, LinksChecklistWording.FrontPageStaysPut, LinksChecklistWording.FrontPageStaysPutForAMeeting), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        list.Children.Add(new TextBlock { Text = LinksChecklistWording.NothingChangesUntilYouDeploy, TextWrapping = TextWrapping.Wrap });

        // While Publish saves the safety copy (#1079, the mac's #912 pm-8; Russell's
        // round 1: spoken "Saving a copy"): a real indeterminate ProgressRing, shown only
        // then. Apple's HIG, Progress indicators: a spinner "next to a specific control,
        // such as a button"; "Avoid labeling a spinning progress indicator", so its name
        // is spoken only. A ContentDialog's button row takes no other control, so it sits
        // at the foot of the content, on the right, just above Publish: the nearest place
        // the dialog allows, as the Rename folder sheet's wheel does.
        _wheel = new ProgressRing
        {
            IsActive = false,
            Visibility = Visibility.Collapsed,
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0),
        };
        AutomationProperties.SetAutomationId(_wheel, SavingACopyAutomationId);
        AutomationProperties.SetName(_wheel, LinksChecklistWording.Wheel);
        var content = new StackPanel();
        content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 520 });
        content.Children.Add(_wheel);

        _dialog = new ContentDialog
        {
            Title = LinksChecklistWording.Fill(LinksChecklistWording.SheetTitle, fill),
            Content = content,
            CloseButtonText = LinksChecklistWording.NotNow,
            DefaultButton = ContentDialogButton.Primary,
        };
        // Named when the dialog opens, and again once its template has been
        // laid out: a dialog opened beside other layout work was seen with its
        // buttons not yet in the tree at Opened (#734 third review).
        _dialog.Opened += (_, _) => TagButtons(attempt: 1);
        // Not Now and Escape close with no result: refused while the copy is saved, as
        // the mac greys Not Now then; the press hides the sheet once it has answered.
        _dialog.Closing += (_, args) =>
        {
            if (_saving) args.Cancel = true;
        };
        Refresh();
    }

    /// <summary>
    /// The wheel turns, Publish and Not Now are in their standard disabled state and the
    /// ticks are held while the copy is saved (the mac's <c>isSavingACopy</c>); afterwards
    /// each comes back as it was. Nothing new is said.
    /// </summary>
    private void ShowSavingACopy(bool saving)
    {
        _saving = saving;
        _wheel.IsActive = saving;
        _wheel.Visibility = saving ? Visibility.Visible : Visibility.Collapsed;
        DialogButtons.EnablePrimary(_dialog, !saving && LinksChecklist.ShownTicked(_sheet.Going, _sheet.ComingWith).Count > 0);
        if (DialogButtons.TemplatePart(_dialog, "CloseButton") is Control notNow) notNow.IsEnabled = !saving;
        // The ticks were taken when Publish was pressed (the mac's list is disabled meanwhile);
        // afterwards Refresh gives each row back the state its rules give it.
        if (saving)
        {
            foreach (var row in _rows.Values)
            {
                row.Box.IsEnabled = false;
            }
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>
    /// A page could not be saved and every page was put back (#1068; page
    /// four, drawing 25), said in the sheet itself: Try Again is the default
    /// button, and Cancel closes with the ticks answered by nothing.
    /// </summary>
    private void ShowThatTheSaveStopped(SaveThatStopped stopped)
    {
        _beforeItStopped ??= (_dialog.Title, _dialog.Content);
        var body = FactsQuestionDialog.Body(stopped.AsQuestion, "linksChecklistSaveStopped", reportsAProblem: true);
        body.MinWidth = 420;
        _dialog.Title = stopped.Title;
        _dialog.Content = body;
        _dialog.PrimaryButtonText = SaveThatStopped.TryAgainButton;
        _dialog.CloseButtonText = SaveThatStopped.CancelButton;
        DialogButtons.EnablePrimary(_dialog, true);
        // Enter goes to the focused button before the default, and the focus was in the list.
        if (DialogButtons.TemplatePart(_dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The course could not be backed up first, so nothing was changed (ruling
    /// 222.2), said in the sheet itself, the ticks kept behind it: Try Again is
    /// the default button, and Cancel closes with the ticks answered by nothing.
    /// </summary>
    private void ShowThatTheBackupStopped(BackupStopped stopped)
    {
        _beforeItStopped ??= (_dialog.Title, _dialog.Content);
        var body = FactsQuestionDialog.Body(stopped.AsQuestion, "linksChecklistBackupStopped", reportsAProblem: true);
        body.MinWidth = 420;
        _dialog.Title = stopped.Title;
        _dialog.Content = body;
        _dialog.PrimaryButtonText = BackupStopped.TryAgainButton;
        _dialog.CloseButtonText = BackupStopped.CancelButton;
        DialogButtons.EnablePrimary(_dialog, true);
        // Enter goes to the focused button before the default, and the focus was in the list.
        if (DialogButtons.TemplatePart(_dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The working folder went while the checklist was up (#1068, ruling 225.5),
    /// said in the sheet itself, the ticks kept behind it: Try Again publishes
    /// them; Cancel, or OK for a folder that was moved, closes.
    /// </summary>
    private void ShowThatTheFolderIsAway(FolderThatIsAway away)
    {
        away.NoteThatItWasSaid();
        _beforeItStopped ??= (_dialog.Title, _dialog.Content);
        _dialog.Content = FolderAwayDialog.Body(away);
        FolderAwayDialog.SetTheButtons(_dialog, away);
        // Enter goes to the focused button before the default, and the focus was in the list.
        if (DialogButtons.TemplatePart(_dialog, away.OffersTryAgain ? "PrimaryButton" : "CloseButton") is Control first) first.Focus(FocusState.Programmatic);
    }

    /// <summary>Try Again: the checklist is back, its ticks as they were, while the pages are published.</summary>
    private void ShowTheChecklistAgain()
    {
        if (_beforeItStopped is not { } before) return;
        _beforeItStopped = null;
        _dialog.Title = before.Title;
        _dialog.Content = before.Content;
        _dialog.CloseButtonText = LinksChecklistWording.NotNow;
        Refresh();
    }

    /// <summary>The ContentDialog's own buttons are template parts; tag them once it is up.</summary>
    private void TagButtons(int attempt)
    {
        if (_dialog.Content is not FrameworkElement) return;
        var publish = FindByName(_dialog, "PrimaryButton") as Button;
        var notNow = FindByName(_dialog, "CloseButton") as Button;
        if (publish is not null) AutomationProperties.SetAutomationId(publish, PublishAutomationId);
        if (notNow is not null) AutomationProperties.SetAutomationId(notNow, NotNowAutomationId);
        if (publish is not null && notNow is not null) return;
        if (attempt >= 10)
        {
            App.LogDiagnostic($"Links checklist: its buttons were not found to name after {attempt} tries.");
            return;
        }
        if (attempt == 1) App.LogDiagnostic("Links checklist: its buttons were not in the tree when it opened; naming them again after layout.");
        _dialog.DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TagButtons(attempt + 1));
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

    /// <summary>The one toggle the harness calls too; a tick on a row coming with a class is ignored there.</summary>
    private void Toggled(string place, bool on)
    {
        if (_painting) return;
        _sheet.Toggle(place, on);
        Refresh();
    }

    /// <summary>Paint every row from the four sets, worked out once.</summary>
    private void Refresh()
    {
        var going = _sheet.Going;
        var comingWith = _sheet.ComingWith;
        var locked = LinksChecklist.Locked(_sheet.Rows, going, comingWith);
        var shownTicked = LinksChecklist.ShownTicked(going, comingWith);
        _painting = true;
        try
        {
            foreach (var row in _sheet.Rows)
            {
                string key = LinksChecklist.Key(row.Place);
                if (!_rows.TryGetValue(key, out var ui)) continue;
                // Coming with a ticked class: shown ticked and disabled until
                // the class is unticked (#405). Locked: shown unticked and
                // disabled, its own tick kept but not shown (#399).
                ui.Box.IsChecked = shownTicked.Contains(key);
                ui.Box.IsEnabled = !comingWith.ContainsKey(key) && !locked.Contains(key);
                ui.Second.Text = _sheet.SecondLine(row);
                ui.Second.Visibility = ui.Second.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }
        finally { _painting = false; }

        // The button counts rows SHOWN ticked (going ∪ coming with).
        _dialog.PrimaryButtonText = _sheet.PublishButton();
        DialogButtons.EnablePrimary(_dialog, shownTicked.Count > 0);
    }

    /// <summary>
    /// Show the checklist for one section and act on the answer. Returns the
    /// sentence to tell the teacher afterwards, or null when nothing needs
    /// saying (Not Now, or the dialog never got on screen).
    /// </summary>
    /// <param name="show">The caller's way of putting a dialog up (one slot, retries).</param>
    public static async Task<string?> OfferAsync(string workspacePath, Course course, int section, LinksChecklistOffer offer,
                                                 string occasion, Func<ContentDialog, Task<ContentDialogResult?>> show,
                                                 Func<bool>? folderMovedMeanwhile = null)
    {
        // never: while a Rename folder holds the course, in any window (#899
        // W8b-19a4c), asked first: nothing is offered or noted.
        if (CourseActivity.FolderRenameRefusal(workspacePath, course.Code) is { } renaming)
            return renaming;
        // never: while the course is being deployed.
        if (CourseActivity.IsBeingDeployed(workspacePath, course.Code))
            return LinksChecklistWording.Fill(LinksChecklistWording.DeployUnderWay,
                new Dictionary<string, string> { ["course"] = course.Code });

        var workspace = new AssistWorkspace(workspacePath, new NoLauncher(), undo: new UndoHistory())
            { Surface = AssistSurface.LocalWindow };   // in-process: Plantoir's own, never an outside assistant (fix round ruling 7)
        var sheet = workspace.OpenLinksChecklist(offer);
        if (sheet.Rows.Count == 0) return LinksChecklistWording.NothingLeftToPublish;

        var ui = new LinksChecklistDialog(sheet);
        AssistWorkspace.NoteOffered(sheet, occasion);
        // Publish runs in its own press with the sheet still up (#1079, the mac's #912
        // pm-8), so the wheel turns beside it while the copy is saved; the sheet is hidden
        // once the press has answered, and what it says is told after. No button-click
        // deferral is held across the press (the Rename folder sheet's reason, #899
        // W8b-19a4a: another window's dialog answered meanwhile completes it).
        bool pressed = false;
        string? said = null;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failed = null;
        ui._dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            if (ui._saving || pressed) return;
            pressed = true;
            SaveThatStopped? stopped = null;
            BackupStopped? notBackedUp = null;
            FolderThatIsAway? away = null;
            // Try Again uses the safety copy the stopped press saved; when that copy is what failed, it is saved afresh.
            workspace.IsTryingAgain = ui._beforeItStopped is not null;
            ui.ShowTheChecklistAgain();
            // Answered after the window moved to another folder: act on nothing.
            if (folderMovedMeanwhile?.Invoke() != true)
            {
                ui.ShowSavingACopy(true);
                // Anything but a refusal reaches the caller as it did before the press kept the
                // sheet up: thrown once the sheet has closed, never inside the click.
                try
                {
                    // Before the copy, which can only say that it could not be saved (#1068, ruling 225.5).
                    away = await FolderThatIsAway.LookAsync(workspacePath);
                    if (away is null) (said, stopped, notBackedUp) = await PressPublish(workspacePath, course, workspace, sheet);
                }
                catch (Exception error) { failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error); }
                finally { ui.ShowSavingACopy(false); }
            }
            if (away is not null)
            {
                pressed = false;
                ui.ShowThatTheFolderIsAway(away);
                return;
            }
            if (stopped is not null)
            {
                pressed = false;
                ui.ShowThatTheSaveStopped(stopped);
                return;
            }
            if (notBackedUp is not null)
            {
                pressed = false;
                ui.ShowThatTheBackupStopped(notBackedUp);
                return;
            }
            ui._dialog.Hide();
        };
        var choice = await show(ui._dialog);
        failed?.Throw();
        if (pressed) return said;
        // Cancel after a page, or the backup, could not be saved, or the folder was away: nothing was changed, and Not Now was not pressed.
        if (ui._beforeItStopped is not null) return null;
        if (choice is null) return null;
        // Answered after the window moved to another folder: act on nothing.
        if (folderMovedMeanwhile?.Invoke() == true) return null;
        AssistWorkspace.NotNow(sheet);
        return null;
    }

    /// <summary>
    /// Publish, pressed: asked again at the press (a rename may have begun in another
    /// window, or a deploy, while the checklist was up; nothing is published), then the
    /// safety copy and ONE step, off the UI thread.
    /// </summary>
    /// <returns>What is said once the sheet has closed; or what the sheet says when a page, or the backup, could not be saved (#1068).</returns>
    private static async Task<(string? Said, SaveThatStopped? Stopped, BackupStopped? NotBackedUp)> PressPublish(string workspacePath, Course course, AssistWorkspace workspace, LinksChecklistSheet sheet)
    {
        if (CourseActivity.FolderRenameRefusal(workspacePath, course.Code) is { } renamingNow)
            return (renamingNow, null, null);
        if (CourseActivity.IsBeingDeployed(workspacePath, course.Code))
            return (LinksChecklistWording.Fill(LinksChecklistWording.DeployUnderWay,
                new Dictionary<string, string> { ["course"] = course.Code }), null, null);
#if DEBUG
        await Task.Run(() => HoldForTestsUntil(CopyHoldsForTestsUntil));
#endif
        // ONE step (#899 W7b2-8): a press that is refused changed nothing and
        // says so, with Try Again; one left part way says the
        // checklist's part-way sentence. Either is told, never dropped.
        // Off the UI thread (#912 W13b): the press saves the Section menu's copy
        // of the course first (#1079's rider), which can take a while.
        try { return (await Task.Run(() => workspace.PublishAndRemember(sheet).Reply(sheet)), null, null); }
        catch (AssistRefusal refusal) { return (refusal.SaveStopped is null && refusal.BackupStopped is null ? refusal.ForTheTeacher : null, refusal.SaveStopped, refusal.BackupStopped); }
    }

#if DEBUG
    /// <summary>
    /// The UI test's hold: waits on the release file's creation, never a sleep
    /// or a poll. Copy a Page and Class Dates hold with it too (#1064).
    /// </summary>
    internal static void HoldForTestsUntil(string? release)
    {
        if (release is null) return;
        using var released = new ManualResetEventSlim(false);
        using var watcher = new System.IO.FileSystemWatcher(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(release))!,
                                                            System.IO.Path.GetFileName(release));
        watcher.Created += (_, _) => released.Set();
        watcher.Renamed += (_, _) => released.Set();
        // Watching first, then looking once: a file made in between is seen by one or the other.
        watcher.EnableRaisingEvents = true;
        if (!System.IO.File.Exists(release)) released.Wait();
    }
#endif

    /// <summary>Publishing pages launches nothing; anything that tries is refused.</summary>
    private sealed class NoLauncher : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation) =>
            Task.FromResult(new LaunchOutcome(false, "Not from the links checklist."));
    }
}
