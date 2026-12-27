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
/// sheet was made from, takes the teacher's own backup, and changes nothing
/// if it cannot, saying so in the sheet with Try Again. Nothing reaches students until a deploy.
/// </summary>
public static class StartOfYearDialog
{
    /// <param name="tryTheFrontPageAgain">Changes the front page alone (#1175): what is still so, null once it is right.</param>
    /// <param name="rememberTheFrontPage">Tells the window's own commands how the front page followed Go: left behind, or null once it is right.</param>
    /// <param name="theFrontPageWasLeft">Tells the window's own commands that Done left it refused, and the course remembers it.</param>
    /// <param name="askForTheFolder">The window's door (#1068, ruling 225.5). Null: the folder is taken to be there.</param>
    /// <param name="showInTurn">Shows the list again after Try Again found the section changed: it waits its turn, so it is never lost to another dialog. Null: <paramref name="show"/>.</param>
    public static async Task<string?> OfferAsync(string folder, Course course, int section,
                                                 Func<ContentDialog, Task<ContentDialogResult?>> show,
                                                 Func<bool> folderMovedMeanwhile,
                                                 Func<FrontPageStillShows, Task<FrontPageStillShows?>> tryTheFrontPageAgain,
                                                 Func<FrontPageStillShows?, Task> rememberTheFrontPage,
                                                 string? notice = null,
                                                 Func<ContentDialog, Task<ContentDialogResult?>>? showInTurn = null,
                                                 Func<Task<WhereTheFolderIs>>? askForTheFolder = null,
                                                 string? copyToReplace = null,
                                                 Action<FrontPageStillShows>? theFrontPageWasLeft = null)
    {
        askForTheFolder ??= () => Task.FromResult(WhereTheFolderIs.Here);
        // Before the workspace is made: it refuses a folder that is gone in words of another case (#1068, ruling 225.5).
        if (await askForTheFolder() == WhereTheFolderIs.Away) return null;
        var workspace = new AssistWorkspace(folder, new NoLauncher(), undo: new UndoHistory())
        {
            Surface = AssistSurface.LocalWindow,   // in-process: Plantoir's own, never an outside assistant (fix round ruling 7)
            AnswersASheet = true,   // a refused front page is remembered at Done, below (#1175)
#if DEBUG
            StopsPartWayForUiTests = StopsPartWayForUiTests,
#endif
        };
        var proposal = workspace.PlanStartOfYear(course.Code, section);
        if (proposal.Plan.First is null || proposal.Plan.NothingToDo)
        {
            // No class found, in a folder that has just gone, is not a section with none.
            switch (await askForTheFolder())
            {
                case WhereTheFolderIs.Away: return null;
                case WhereTheFolderIs.BackAgain:
                    return await OfferAsync(folder, course, section, show, folderMovedMeanwhile, tryTheFrontPageAgain, rememberTheFrontPage, notice,
                                            showInTurn, askForTheFolder, copyToReplace: copyToReplace, theFrontPageWasLeft: theFrontPageWasLeft);
            }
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
        DialogHelp.Give(dialog, DialogHelpPages.StartOfYear);
        StartOfYearSheetView.Build(dialog, sheet);
        // Go runs in its own press, with the sheet still up (#899 W8c-2b): a
        // part-way stop keeps this dialog open and says it there (#1068), so
        // no second dialog ever stands over it (Apple's HIG, Sheets: "If
        // something people do within a sheet results in another sheet
        // appearing, close the first sheet before displaying the new one";
        // WinUI allows one ContentDialog per window). Every other outcome
        // closes it and is said as before.
        string? said = null;
        // Some of the pages hidden, and what the three buttons are about (#1068, drawing 26b).
        ChangeLeftPartWay? left = null;
        IDisposable? leftIsFollowed = null;
        // Either has worked, and another program's version of a page was kept: said once (ruling 223.9).
        AnotherProgramChangedAPage? told = null;
        // While Go runs, the sheet stays up with its Cancel greyed (#912 W14,
        // the mac's .working stage: Cancel .disabled(true)), so Go's result,
        // or its part-way stop, is always shown. Escape asks to close too, so
        // it is held here while Go runs, as a greyed Cancel is on the mac.
        bool goIsRunning = false;
        object ownTitle = dialog.Title;
        // Try Again after a page could not be saved (#1068): the copy the
        // stopped Go saved, and whether the section has changed since the list
        // was read, when the list as it stands now is shown in place of this one.
        string? copyForTryAgain = null;
        bool changedSinceShown = false;
        // The copy itself could not be saved (ruling 222.2): Try Again has none to use, so Go saves it afresh.
        BackupStopped? backupStopped = null;
        // A page that could not be saved, held like the backup's: still said when Try Again cannot read the course.
        SaveThatStopped? notSaved = null;
        // The pages are hidden, and the front page could not follow (#1175, ruling 223.4).
        // Done closes, and what Get Ready did is said as ever.
        FrontPageStillShows? behind = null;
        bool isMade = false;   // Go hid the pages
        // The working folder went while the sheet was up (#1068, ruling 225.5): said in it, and Try Again is Go again.
        FolderThatIsAway? away = null;
        dialog.Closing += (_, args) => { if (goIsRunning) args.Cancel = true; };
        // Done, Escape, or the window went, with the front page still refused:
        // the section's next preview or deploy tries it again (ruling 227.5).
        void LeaveTheFrontPage()
        {
            if (behind is not { } stillRefused) return;
            behind = null;
            if (FrontPageLeftBehind.Remember(course.DirectoryPath, section, stillRefused.StillShows)) theFrontPageWasLeft?.Invoke(stillRefused);
        }
        // Nothing promises that the sheet ends with its window. While Go or Try Again works, what it ends with decides.
        MainWindow? window = null;
        bool windowHasGone = false;
        void TheWindowWent(object sender, WindowEventArgs args)
        {
            windowHasGone = true;
            if (!goIsRunning) LeaveTheFrontPage();
        }
        dialog.Opened += (_, _) =>
        {
            window = App.OpenWindows.FirstOrDefault(open => ReferenceEquals(open.Content?.XamlRoot, dialog.XamlRoot));
            if (window is not null) window.Closed += TheWindowWent;
        };
        void SayWhatIsLeft(ChangeLeftPartWay change)
        {
            left = change;
            leftIsFollowed?.Dispose();
            ShowThatItIsLeftPartWay(dialog, change);
            leftIsFollowed = ChangeLeftPartWayDialog.Follow(dialog, change);
        }
        // Finish or Put Everything Back: the wheel while it works, then the
        // dialog closes, or says what is still so.
        async Task SettleWhatIsLeft(ChangeLeftPartWay change, bool finishing)
        {
            if (goIsRunning || !ChangesLeftPartWay.Current.CanBeSettledNow(change)) return;
            leftIsFollowed?.Dispose();
            goIsRunning = true;
            ChangeLeftPartWayDialog.CanBeSettled(dialog, false);
            CancelIsEnabled(dialog, false);
            ShowThatGoIsWorking(dialog);
            IDisposable goingMark = StartOfYearGoing.Begin();
            ChangeLeftPartWay? now = change;
            try
            {
                now = finishing ? await ChangesLeftPartWay.Current.Finish(change) : await ChangesLeftPartWay.Current.PutEverythingBack(change);
            }
            finally
            {
                goingMark.Dispose();
                goIsRunning = false;
                CancelIsEnabled(dialog, true);
                if (now is { WasPutBackElsewhere: false, AnotherProgramsVersion: null }) SayWhatIsLeft(now);
            }
            // First: it worked, and this is what is said of it.
            if (now is { AnotherProgramsVersion: { } kept })
            {
                left = null;
                told = kept;
                ShowWhatAnotherProgramChanged(dialog, kept);
            }
            else if (now is { WasPutBackElsewhere: true })
            {
                left = null;
                notSaved = now.NotMade;
                ShowThatTheSaveStopped(dialog, now.NotMade);
            }
            else if (now is null)
            {
                left = null;
                dialog.Hide();
            }
        }
        // Try Again on the front page alone: the wheel, then the dialog closes, or says the same again.
        async Task TryAgainOnTheFrontPage(FrontPageStillShows asked)
        {
            if (goIsRunning) return;
            goIsRunning = true;
            DialogButtons.EnablePrimary(dialog, false);
            CancelIsEnabled(dialog, false);
            dialog.Title = ownTitle;
            ShowThatGoIsWorking(dialog);
            IDisposable goingMark = StartOfYearGoing.Begin();
            FrontPageStillShows? stillBehind = asked;
            try
            {
                stillBehind = await tryTheFrontPageAgain(asked);
            }
            finally
            {
                goingMark.Dispose();
                goIsRunning = false;
                CancelIsEnabled(dialog, true);
                behind = stillBehind;
                if (stillBehind is null) dialog.Hide();
                else if (windowHasGone) LeaveTheFrontPage();
                else ShowThatTheFrontPageIsBehind(dialog, stillBehind);
            }
        }
        dialog.SecondaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;   // the press never closes the dialog, and holds no deferral across the work (#1064)
            if (left is { } change) await SettleWhatIsLeft(change, finishing: false);
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (told is not null)
            {
                args.Cancel = true;
                if (await AnotherProgramChangedAPageDialog.ShowTheFiles(dialog, told, ToldIdentifier, words => dialog.Content = words)) dialog.Hide();
                return;
            }
            if (left is { } change)
            {
                args.Cancel = true;
                await SettleWhatIsLeft(change, finishing: true);
                return;
            }
            if (behind is { } leftBehind)
            {
                args.Cancel = true;
                await TryAgainOnTheFrontPage(leftBehind);
                return;
            }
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
            // The last window's close waits for this mark to end (#912 C),
            // as it waits for a Rename folder's swap: it covers exactly
            // the time goIsRunning is true.
            IDisposable goingMark = StartOfYearGoing.Begin();
            try
            {
                // Before the copy, which can only say that it could not be saved. The
                // disk may take a while to answer, so the wheel is already up.
                away = await FolderThatIsAway.LookAsync(folder);
                bool? changed = false;
                if (away is not null) changed = null;
                else if (copyForTryAgain is not null || notSaved is not null || backupStopped is not null)
                    changed = await Task.Run(() => workspace.StartOfYearHasChangedSince(proposal));
                changedSinceShown = changed == true;
                if (changedSinceShown) return;   // closed in the finally, and shown again below
                // Null: the working folder is away, or the course could not be read, and what stopped it before is said again.
                if (changed is not null)
                {
                    (string? Said, ChangeLeftPartWay? Left, SaveThatStopped? NotSaved, BackupStopped? NotBackedUp, FrontPageStillShows? Behind, bool IsMade, string? Copy, string? ToReplace) gone =
                        await Task.Run(() => GoAndSayWhereItStopped(folder, course, section, workspace, proposal, copyForTryAgain, copyToReplace));
                    copyForTryAgain = gone.Copy;
                    copyToReplace = gone.ToReplace;
                    said = gone.Said;
                    notSaved = gone.NotSaved;
                    backupStopped = gone.NotBackedUp;
                    left = gone.Left;
                    behind = gone.Behind;
                    isMade = gone.IsMade;
                }
            }
            finally
            {
                goingMark.Dispose();
                goIsRunning = false;
                CancelIsEnabled(dialog, true);
                if (left is null) DialogButtons.EnablePrimary(dialog, true);
                else SayWhatIsLeft(left);
                if (changedSinceShown) dialog.Hide();
            }
            if (away is not null) ShowThatTheFolderIsAway(dialog, away);
            else if (notSaved is not null) ShowThatTheSaveStopped(dialog, notSaved);
            else if (backupStopped is not null) ShowThatTheBackupStopped(dialog, backupStopped);
            else if (behind is not null && windowHasGone) LeaveTheFrontPage();
            else if (behind is not null)
            {
                ShowThatTheFrontPageIsBehind(dialog, behind);
                await rememberTheFrontPage(behind);
            }
            else if (left is null)
            {
                dialog.Hide();
                if (isMade) await rememberTheFrontPage(null);
            }
        };

        await show(dialog);
        leftIsFollowed?.Dispose();
        if (window is not null) window.Closed -= TheWindowWent;
        // The sheet cannot close itself while Go works, so then its window has gone.
        if (goIsRunning) windowHasGone = true;
        else LeaveTheFrontPage();
        if (changedSinceShown)
            return await OfferAsync(folder, course, section, showInTurn ?? show, folderMovedMeanwhile, tryTheFrontPageAgain, rememberTheFrontPage, StartOfYearWording.ChangedSinceShown,
                                    showInTurn, askForTheFolder, copyToReplace: copyToReplace, theFrontPageWasLeft: theFrontPageWasLeft);
        if (left is not null)
        {
            // Not Now, Escape, or the window went: the section's banner says it.
            ChangesLeftPartWay.Current.NotNow(left);
            return null;
        }
        return said;
    }

    /// <summary>
    /// Some of the pages were hidden and Plantoir could not put them back
    /// (#1068, drawing 26b), said in the Go dialog itself.
    /// </summary>
    private static void ShowThatItIsLeftPartWay(ContentDialog dialog, ChangeLeftPartWay left)
    {
        dialog.Content = ChangeLeftPartWayDialog.Body(left, "startOfYearLeftPartWay");
        ChangeLeftPartWayDialog.SetTheButtons(dialog, left);
        // Enter goes to the focused button before the default, so the focus
        // is put on the default itself (it may have been on Cancel).
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control finish) finish.Focus(FocusState.Programmatic);
    }

    private const string ToldIdentifier = "startOfYearAnotherProgram";

    /// <summary>Another program's version of a page was kept, said in the Go dialog itself: Show in File Explorer, and OK, the default, which closes (ruling 223.9).</summary>
    private static void ShowWhatAnotherProgramChanged(ContentDialog dialog, AnotherProgramChangedAPage kept)
    {
        dialog.Content = AnotherProgramChangedAPageDialog.Body(kept, ToldIdentifier, out PageListTable? table);
        AnotherProgramChangedAPageDialog.SetTheButtons(dialog, kept);
        if (table is not null) AnotherProgramChangedAPageDialog.ReturnIsOk(table, dialog.Hide);
        else if (DialogButtons.TemplatePart(dialog, "CloseButton") is Control ok) ok.Focus(FocusState.Programmatic);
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
        dialog.SecondaryButtonText = "";
        dialog.CloseButtonText = SaveThatStopped.CancelButton;
        // The Go page had no default (Q-B on #975); Try Again is one.
        dialog.PrimaryButtonStyle = null;
        DialogButtons.EnablePrimary(dialog, true);
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The course could not be backed up first, so nothing was changed (ruling
    /// 222.2), said in the Go dialog itself: Try Again is the primary button and
    /// the default, and does Go again with a copy made afresh; Cancel closes.
    /// </summary>
    private static void ShowThatTheBackupStopped(ContentDialog dialog, BackupStopped stopped)
    {
        dialog.Title = stopped.Title;
        dialog.Content = FactsQuestionDialog.Body(stopped.AsQuestion, "startOfYearBackupStopped", reportsAProblem: true);
        dialog.PrimaryButtonText = BackupStopped.TryAgainButton;
        dialog.SecondaryButtonText = "";
        dialog.CloseButtonText = BackupStopped.CancelButton;
        // The Go page had no default (Q-B on #975); Try Again is one.
        dialog.PrimaryButtonStyle = null;
        DialogButtons.EnablePrimary(dialog, true);
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The section is ready, and the front page could not follow (#1175,
    /// ruling 223.4), said in the Go dialog itself: Try Again is the primary
    /// button and the default, and changes the front page alone; Done closes,
    /// and what Get Ready did is then said.
    /// </summary>
    private static void ShowThatTheFrontPageIsBehind(ContentDialog dialog, FrontPageStillShows behind)
    {
        behind.NoteThatItIsSaid();
        dialog.Title = behind.Title;
        dialog.Content = FactsQuestionDialog.Body(behind.AsQuestion, "startOfYearFrontPage", reportsAProblem: true);
        dialog.PrimaryButtonText = FrontPageStillShows.TryAgainButton;
        dialog.SecondaryButtonText = "";
        dialog.CloseButtonText = FrontPageStillShows.DoneButton;
        // The Go page had no default (Q-B on #975); Try Again is one.
        dialog.PrimaryButtonStyle = null;
        DialogButtons.EnablePrimary(dialog, true);
        dialog.DefaultButton = ContentDialogButton.Primary;
        if (DialogButtons.TemplatePart(dialog, "PrimaryButton") is Control tryAgain) tryAgain.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The working folder is away (#1068, ruling 225.5), said in the Go dialog
    /// itself: Try Again is the default and does Go again; Cancel, or OK for a
    /// folder that was moved, closes.
    /// </summary>
    private static void ShowThatTheFolderIsAway(ContentDialog dialog, FolderThatIsAway away)
    {
        away.NoteThatItWasSaid();
        dialog.Content = FolderAwayDialog.Body(away);
        // The Go page had no default (Q-B on #975); this message has one.
        dialog.PrimaryButtonStyle = null;
        dialog.DefaultButton = ContentDialogButton.Primary;
        FolderAwayDialog.SetTheButtons(dialog, away);
        if (DialogButtons.TemplatePart(dialog, away.OffersTryAgain ? "PrimaryButton" : "CloseButton") is Control first) first.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// The sheet's Cancel (WinUI's Close button, which becomes Not Now
    /// once some of the pages are hidden) in its standard enabled or disabled state: the mac greys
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
    /// closes the sheet, or what stopped it replaces the wheel.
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
    private static (string? Said, ChangeLeftPartWay? Left, SaveThatStopped? NotSaved, BackupStopped? NotBackedUp, FrontPageStillShows? Behind, bool IsMade, string? Copy, string? ToReplace) GoAndSayWhereItStopped(string folder, Course course, int section,
                                                                                         AssistWorkspace workspace, StartOfYearProposal proposal, string? copyAlreadySaved, string? copyToReplace)
    {
#if DEBUG
        // A UI test's (#912 C): Go holds here, its mark begun, before it changes anything.
        StartOfYearGoing.HoldForTests();
#endif
        string? said = Go(folder, course, section, workspace, proposal, ref copyAlreadySaved, ref copyToReplace, out ChangeLeftPartWay? left,
                          out SaveThatStopped? notSaved, out BackupStopped? notBackedUp, out FrontPageStillShows? behind, out bool isMade);
        return (said, left, notSaved, notBackedUp, behind, isMade, copyAlreadySaved, copyToReplace);
    }

    /// <summary>Go itself, with the deploy check: what to say once the sheet has closed, or the part-way stop the sheet says.</summary>
    private static string? Go(string folder, Course course, int section, AssistWorkspace workspace, StartOfYearProposal proposal,
                              ref string? copyForTryAgain, ref string? copyToReplace, out ChangeLeftPartWay? left, out SaveThatStopped? notSaved,
                              out BackupStopped? notBackedUp, out FrontPageStillShows? behind, out bool isMade)
    {
        left = null;
        notSaved = null;
        notBackedUp = null;
        behind = null;
        isMade = false;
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

        StartOfYearOutcome outcome;
        try
        {
            outcome = workspace.PrepareForStartOfYear(course.Code, section, proposal.Code, StartOfYearAskedFrom.TheApp,
                new BackupOccasion.BeforeAnAction(), copyForTryAgain, copyToReplace);
        }
        catch (AssistRefusal refusal) { outcome = workspace.StartOfYearWithoutItsCourse(course, section, refusal, copyForTryAgain, copyToReplace); }
        copyForTryAgain = outcome.CopyForTryAgain;
        copyToReplace = outcome.CopyToReplace;
        // Part way: rows and buttons, never the assistants' sentences.
        if (outcome.LeftPartWay is { } partWay)
        {
            left = partWay;
            return null;
        }
        // Every page put back: the sheet says so, with Try Again (#1068).
        if (outcome.SaveStopped is { } save)
        {
            notSaved = save;
            return null;
        }
        // No copy of the course, so nothing was changed: the sheet says so, with Try Again (ruling 222.2).
        if (outcome.BackupStopped is { } backup)
        {
            notBackedUp = backup;
            return null;
        }
        if (!outcome.Changed)
        {
            // Over MCP these are the assistant's sentences; from the app the sheet's own.
            if (outcome.Message == AssistWording.StartOfYearPlanHasChanged(course.Code, section.ToString()))
                return StartOfYearWording.ChangedSinceShown + "\n\n" + workspace.PlanStartOfYear(course.Code, section).TeacherText;
            return outcome.Message;
        }

        isMade = true;
        behind = outcome.FrontPageStillShows;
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
