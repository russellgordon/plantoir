using System;
using System.Collections.Generic;
using System.IO;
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
/// "Get Ready for the Start of the Year…" and its undo, from a section's menu
/// (GitHub issue #355, the mac's #96). The sheet lists every page going into
/// draft with its reason, what stays, the links that will lead to hidden pages
/// and the warnings — all of it <see cref="StartOfYearWording.Describe"/>, the
/// same words an outside assistant is shown. Go re-plans with the code the
/// sheet was made from, takes the teacher's own backup, and refuses if it
/// cannot. Nothing reaches students until a deploy.
/// </summary>
public static class StartOfYearDialog
{
    public static async Task<string?> OfferAsync(string folder, Course course, int section,
                                                 Func<ContentDialog, Task<ContentDialogResult?>> show,
                                                 Func<bool> folderMovedMeanwhile,
                                                 StartOfYearRestoreAnswers restoreAnswers, string? notice = null)
    {
        var workspace = new AssistWorkspace(folder, new NoLauncher(), undo: new UndoHistory())
        {
            Surface = AssistSurface.LocalWindow,   // in-process: Plantoir's own, never an outside assistant (fix round ruling 7)
#if DEBUG
            StopsPartWayForUiTests = StopsPartWayForUiTests,
#endif
        };
        var proposal = workspace.PlanStartOfYear(course.Code, section);
        if (proposal.Plan.First is null || proposal.Plan.NothingToDo)
        {
            ActivityTrail.Note(ActivityTrail.Event.StartOfYearNotDone,
                $"did not get ready for the start of the year from the app — nothing was changed ({(proposal.Plan.First is null ? "noFirstClass" : "nothingToDo")})",
                course.Code, section);
            return proposal.TeacherText;
        }

        // The sheet in its pieces (#619): the same sentences the plan's text
        // carries, with the two lists of lines as one table. The code line is
        // for an outside assistant and means nothing here.
        DateTime? scheduledFor = null;
        try { scheduledFor = TaskScheduling.NextRun(folder, course.Code, section); } catch { }
        var sheet = StartOfYearSheet.Make(proposal.Plan, DateOnly.FromDateTime(DateTime.Now), scheduledFor,
            workspace.StartOfYearPagesWithNoRoom(course.Code, section, proposal.Plan), course.Configuration.ClassNoun);
        if (notice is not null) sheet = sheet with { Warnings = [notice, .. sheet.Warnings] };
        var dialog = new ContentDialog
        {
            Title = StartOfYearWording.Fill(StartOfYearWording.SheetTitle, ("course", course.Code), ("section", section.ToString())),
            PrimaryButtonText = StartOfYearWording.GoButton,
            CloseButtonText = "Cancel",
        };
        // Russell's ruling Q-B on #975 (the mac's D39): getting ready can lose
        // work, so no button is the default; the focus starts on Cancel (#979).
        DialogButtons.AskWithNoDefault(dialog);
        AutomationProperties.SetAutomationId(dialog, "startOfYearDialog");
        StartOfYearSheetView.Build(dialog, sheet);
        // Go runs in its own press, with the sheet still up (#899 W8c-2b):
        // a part-way stop keeps this dialog open and turns it into the offer,
        // so no second dialog ever stands over it (Apple's HIG, Sheets: "If
        // something people do within a sheet results in another sheet
        // appearing, close the first sheet before displaying the new one";
        // WinUI allows one ContentDialog per window). Every other outcome
        // closes it and is said as before.
        string? said = null;
        StartOfYearRestoreOffer? offer = null;
        bool restoreCourse = false;
        // While Go runs, the sheet stays up with its Cancel greyed (#912 W14,
        // the mac's .working stage: Cancel .disabled(true)), so Go's result,
        // or its part-way offer, is always shown. Escape asks to close too, so
        // it is held here while Go runs, as a greyed Cancel is on the mac.
        bool goIsRunning = false;
        object ownTitle = dialog.Title;
        // Try Again after a page could not be saved (#1068): the copy the
        // stopped Go saved, and whether the section has changed since the list
        // was read, when the list as it stands now is shown in place of this one.
        string? copyForTryAgain = null;
        bool changedSinceShown = false;
        dialog.Closing += (_, args) => { if (goIsRunning) args.Cancel = true; };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (offer is null)
            {
                if (folderMovedMeanwhile()) return;
                // Go runs off the UI thread with the sheet still up (#912
                // W13b, the mac's copy off the main actor), closed by Hide when
                // Go ends whole: no deferral is held across it (#1064, as the
                // Rename folder sheet). Its copy can take a while, and the sheet
                // stays as it is meanwhile, Go greyed
                // so a second press cannot start a second Go. Safe, because
                // 2a turns every IO or permission error of Go into an outcome
                // (AssistWorkspace.PrepareForStartOfYear), so nothing escapes
                // the handler (2b's review, LOW 3).
                args.Cancel = true;
                if (goIsRunning) return;
                DialogButtons.EnablePrimary(dialog, false);
                goIsRunning = true;
                CancelIsEnabled(dialog, false);
                dialog.Title = ownTitle;   // Try Again after a page could not be saved (#1068)
                ShowThatGoIsWorking(dialog);
                SaveThatStopped? notSaved = null;
                // The last window's close waits for this mark to end (#912 C),
                // as it waits for a Rename folder's swap: it covers exactly
                // the time goIsRunning is true.
                IDisposable goingMark = StartOfYearGoing.Begin();
                try
                {
                    if (copyForTryAgain is not null)
                        changedSinceShown = await Task.Run(() => workspace.PlanStartOfYear(course.Code, section).Code) != proposal.Code;
                    if (changedSinceShown) return;   // closed in the finally, and shown again below
                    (string? Said, StartOfYearStoppedPartWay? Stop, SaveThatStopped? NotSaved, string? Copy) gone =
                        await Task.Run(() => GoAndSayWhereItStopped(folder, course, section, workspace, proposal, copyForTryAgain));
                    copyForTryAgain = gone.Copy;
                    said = gone.Said;
                    notSaved = gone.NotSaved;
                    if (gone.Stop is not null)
                    {
                        offer = new StartOfYearRestoreOffer(gone.Stop, () => CourseActivity.IsBeingDeployed(folder, course.Code), folder);
                        ShowTheOffer(dialog, offer);
                    }
                }
                finally
                {
                    goingMark.Dispose();
                    goIsRunning = false;
                    CancelIsEnabled(dialog, true);
                    if (offer is null) DialogButtons.EnablePrimary(dialog, true);
                    if (changedSinceShown) dialog.Hide();
                }
                if (notSaved is not null) ShowThatTheSaveStopped(dialog, notSaved);
                else if (offer is null) dialog.Hide();
                return;
            }
            // Answered in the press's own turn (the mac's restoreCourseIsPressed).
            switch (offer.RestoreCourseIsPressed())
            {
                case RestoreCoursePress.HeldBackByARename:
                case RestoreCoursePress.HeldBackByADeploy:
                    args.Cancel = true;
                    ShowTheOffer(dialog, offer, offer.HeldBackSentence);
                    break;
                case RestoreCoursePress.Closes:
                    restoreCourse = true;
                    break;
                case RestoreCoursePress.AlreadyAnswered:
                    break;
            }
        };
        // Leave As It Is: Escape, or the button itself. Changes nothing; the backup stays in Backups.
        dialog.CloseButtonClick += (_, _) => offer?.LeaveAsItIs();

        await show(dialog);
        if (changedSinceShown)
            return await OfferAsync(folder, course, section, show, folderMovedMeanwhile, restoreAnswers, StartOfYearWording.ChangedSinceShown);
        if (offer is not null)
        {
            // Closed some other way (the window went): as Leave As It Is.
            offer.LeaveAsItIs();
            if (restoreCourse) await offer.RestoreCourseAsync(restoreAnswers);
            return null;
        }
        return said;
    }

    /// <summary>
    /// The offer, in the Go dialog itself: <c>stoppedPartWay</c>, then
    /// <c>restoreOffer</c>, then the restore's busy sentence while a deploy
    /// holds it back. Restore Course is the primary button and the default
    /// (Enter), Leave As It Is the close button (Escape): Microsoft's Dialog
    /// controls, "The 'do it' action button(s) should appear as the leftmost
    /// buttons. The safe, nondestructive action should appear as the rightmost
    /// button." Restore Course is not destructive (Archived keeps the course
    /// as it is now), so it may be the default (Apple's HIG, Buttons ▸ Role).
    /// </summary>
    private static void ShowTheOffer(ContentDialog dialog, StartOfYearRestoreOffer offer, string? heldBack = null)
    {
        var lines = new StackPanel { Spacing = 12 };
        foreach (string sentence in offer.Sentences)
            lines.Children.Add(new TextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap });
        if (heldBack is not null)
        {
            var busy = new TextBlock { Text = heldBack, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(busy, "startOfYearRestoreHeldBack");
            AutomationProperties.SetLiveSetting(busy, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
            // A live region is announced only when it says it changed
            // (Microsoft Learn, AutomationProperties.LiveSetting: "the
            // 'politeness' level that a client should use to notify the user
            // of changes to the live region"): raised from its peer once it is
            // in the visual tree, after the content is set (2b's review, LOW 4).
            busy.Loaded += (_, _) =>
                Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(busy)?
                    .RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.LiveRegionChanged);
            lines.Children.Add(busy);
        }
        dialog.Content = new ScrollViewer { Content = lines, MaxHeight = 480 };
        dialog.PrimaryButtonText = StartOfYearWording.RestoreCourseButton;
        dialog.CloseButtonText = StartOfYearWording.LeaveAsItIsButton;
        // The Go page had no default (Q-B on #975); the offer's is Restore Course.
        dialog.PrimaryButtonStyle = null;
        DialogButtons.EnablePrimary(dialog, true);
        // Enter goes to the focused button before the default, so the focus
        // is put on the default itself (it may have been on Cancel).
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control restore) restore.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// A page could not be saved and every page was put back (#1068; page
    /// four, drawing 26), said in the Go dialog itself: Try Again is the
    /// primary button and the default, and does Go again; Cancel closes.
    /// </summary>
    private static void ShowThatTheSaveStopped(ContentDialog dialog, SaveThatStopped stopped)
    {
        dialog.Title = stopped.Title;
        dialog.Content = FactsQuestionDialog.Body(stopped.AsQuestion, "startOfYearSaveStopped", reportsAProblem: true);
        dialog.PrimaryButtonText = SaveThatStopped.TryAgainButton;
        dialog.CloseButtonText = SaveThatStopped.CancelButton;
        // The Go page had no default (Q-B on #975); Try Again is one, as the offer's Restore Course is.
        dialog.PrimaryButtonStyle = null;
        DialogButtons.EnablePrimary(dialog, true);
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The sheet's Cancel (WinUI's Close button, which becomes Leave As It Is
    /// on the offer) in its standard enabled or disabled state: the mac greys
    /// Cancel while Go runs (<c>StartOfYearSheet.swift</c>, <c>.working</c>).
    /// </summary>
    private static void CancelIsEnabled(ContentDialog dialog, bool enabled)
    {
        if (DialogButtons.TemplatePart(dialog, "CloseButton") is Control close) close.IsEnabled = enabled;
    }

    /// <summary>
    /// While Go runs, a spinning wheel in place of the sheet's content (#912 W14's review,
    /// MEDIUM): the mac's <c>.working</c> stage shows a <c>ProgressView()</c> there
    /// (<c>StartOfYearSheet.swift</c> 503 to 505). The real indeterminate ProgressRing the
    /// Rename folder sheet shows, centred in the space the content had, so the sheet keeps its
    /// size. Its spoken name is the contract's startOfYear.wording.wheel (#912 D, the mac's
    /// pm-2, Russell's round 9, read through StartOfYearWording.Wheel); WinUI's own peer
    /// says "Busy" before it, as for the Rename wheel (19b3). Nothing draws the words. Go then
    /// closes the sheet, or <see cref="ShowTheOffer"/> replaces the wheel.
    /// </summary>
    private static void ShowThatGoIsWorking(ContentDialog dialog)
    {
        var wheel = new ProgressRing
        {
            IsActive = true,
            Width = 32,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(wheel, "startOfYearWorking");
        AutomationProperties.SetName(wheel, StartOfYearWording.Wheel);
        var space = new Grid();
        if (dialog.Content is FrameworkElement shown && shown.ActualWidth > 0 && shown.ActualHeight > 0)
        {
            space.Width = shown.ActualWidth;
            space.Height = shown.ActualHeight;
        }
        space.Children.Add(wheel);
        dialog.Content = space;
    }

    /// <summary><see cref="Go"/>, with its part-way stop returned beside what to say, so it can run inside <c>Task.Run</c>.</summary>
    private static (string? Said, StartOfYearStoppedPartWay? Stop, SaveThatStopped? NotSaved, string? Copy) GoAndSayWhereItStopped(string folder, Course course, int section,
                                                                                         AssistWorkspace workspace, StartOfYearProposal proposal, string? copyAlreadySaved)
    {
#if DEBUG
        // A UI test's (#912 C): Go holds here, its mark begun, before it changes anything.
        StartOfYearGoing.HoldForTests();
#endif
        string? said = Go(folder, course, section, workspace, proposal, ref copyAlreadySaved, out StartOfYearStoppedPartWay? stop,
                          out SaveThatStopped? notSaved);
        return (said, stop, notSaved, copyAlreadySaved);
    }

    /// <summary>Go itself, with the deploy check: what to say once the sheet has closed, or the part-way stop the sheet offers the restore for.</summary>
    private static string? Go(string folder, Course course, int section, AssistWorkspace workspace, StartOfYearProposal proposal,
                              ref string? copyForTryAgain, out StartOfYearStoppedPartWay? stop, out SaveThatStopped? notSaved)
    {
        stop = null;
        notSaved = null;
        // Never while a Rename folder holds the course, in any window (#899
        // W8b-19a4c), asked before the deploy: nothing written, no backup.
        if (CourseActivity.FolderRenameRefusal(folder, course.Code) is { } renaming)
        {
            ActivityTrail.Note(ActivityTrail.Event.StartOfYearNotDone,
                "did not get ready for the start of the year from the app — nothing was changed (folderRenameUnderWay)", course.Code, section);
            return renaming;
        }
        // By this app or by another program (#1152).
        if (CourseActivity.IsBeingDeployed(folder, course.Code))
        {
            ActivityTrail.Note(ActivityTrail.Event.StartOfYearNotDone,
                "did not get ready for the start of the year from the app — nothing was changed (deployUnderWay)", course.Code, section);
            return StartOfYearWording.Fill(StartOfYearWording.DeployUnderWay, ("course", course.Code));
        }

        var outcome = workspace.PrepareForStartOfYear(course.Code, section, proposal.Code, StartOfYearAskedFrom.TheApp,
            new BackupOccasion.BeforeAnAction(), copyForTryAgain);
        copyForTryAgain = outcome.CopyForTryAgain;
        // Part way: the sheet's offer, never the assistants' sentence (no per-file kept sentence, the ruling).
        if (outcome.StoppedPartWay is { } partWay)
        {
            stop = partWay;
            return null;
        }
        // Every page put back: the sheet says so, with Try Again (#1068).
        if (outcome.SaveStopped is { } save)
        {
            notSaved = save;
            return null;
        }
        if (!outcome.Changed)
        {
            // Over MCP these are the assistant's sentences; from the app the sheet's own.
            if (outcome.Message == AssistWording.StartOfYearPlanHasChanged(course.Code, section.ToString()))
                return StartOfYearWording.ChangedSinceShown + "\n\n" + workspace.PlanStartOfYear(course.Code, section).TeacherText;
            if (outcome.Message == AssistWording.StartOfYearNeedsABackup(course.Code))
                return StartOfYearWording.Fill(StartOfYearWording.BackupFailed, ("course", course.Code));
            return outcome.Message;
        }

        string backupName = Path.GetFileName(outcome.BackupPath ?? "");
        return StartOfYearWording.FinishedText(outcome.Message, backupName);
    }

#if DEBUG
    /// <summary>A UI test's: Go stops part way (<see cref="AssistWorkspace.StopsPartWayForUiTests"/>). Set only by the Debug build's <c>--start-of-year-stops-part-way-for-tests</c>.</summary>
    public static bool StopsPartWayForUiTests { get; set; }
#endif

    /// <summary>Getting ready launches nothing; anything that tries is refused.</summary>
    private sealed class NoLauncher : ILauncherRunner
    {
        public Task<LaunchOutcome> Run(string launcher, IReadOnlyList<string> arguments, string workingFolder,
                                       IProgress<string>? progress, CancellationToken cancellation) =>
            Task.FromResult(new LaunchOutcome(false, "Not from getting ready for the start of the year."));
    }
}
