using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Services;
using Plantoir.ViewModels;
using Plantoir.Views;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir;

/// <summary>
/// The assistant's functions from the Section menu (#489, the mac's #457
/// batch B): Publish Pages…, Hide Pages…, Publish Class for a Date…, Rebuild
/// Preview · Add Class…, Re-date Classes…, Make Room for
/// Classes…, Class Dates…. Each runs the TOOL's own code through
/// <see cref="AssistToolRunner"/> on the Menu surface, with a call built in
/// code — never through a model, so a teacher who declined the assistant's
/// download has every one of them.
/// </summary>
/// <remarks>
/// <para><b>One runner per window</b> (<see cref="SectionVerbs"/>), made the
/// first time an item is used, with its own <c>plantoir-mcp</c> behind it
/// (<see cref="McpClient.StartForTheMenu"/>); Edit ▸ Undo takes a change back
/// (#949 E10: the Section menu has no Undo of its own). Opening another folder in
/// the window, or closing it, stops that server and its undo list goes with
/// it — the mac's ruling (Russell's decision 4).</para>
///
/// <para><b>Class dates first.</b> Add Class…, Re-date Classes… and Make
/// Room for Classes… need them; with none on file this window shows its own
/// class dates dialog with the reason, and the item runs once they are
/// written — never the assistant's offer, which only the assistant's window
/// shows (the mac's plan review, blocker 1).</para>
/// </remarks>
public sealed partial class MainWindow
{
    private SectionVerbs? _verbs;
    private string? _verbsFolder;

    /// <summary>This window's runner for the folder it shows, made on first use.</summary>
    private SectionVerbs? Verbs()
    {
        string? folder = Workspace.WorkspacePath;
        if (folder is null) return null;
        if (_verbs is not null && WorkingFolder.IsTheSame(_verbsFolder, folder)) return _verbs;
        DropVerbs();
        _verbsFolder = folder;
        _verbs = new SectionVerbs(folder,
            async cancellation => ClaudeCodeLauncher.FindServer() is { } server
                ? await McpClient.StartForTheMenu(server, folder, cancellation)
                : null,
            (code, section, tools) => MenuRunner(folder, code, section, tools));
        _verbs.Changed += VerbsChanged;
        return _verbs;
    }

    /// <summary>The window's runner: its server stops, and its undo list goes with it.</summary>
    private void DropVerbs()
    {
        if (_verbs is not { } old) return;
        old.Changed -= VerbsChanged;
        _verbs = null;
        _verbsFolder = null;
        // Once any change running now has finished, and off this thread: the
        // server's stop waits up to three seconds for it to exit (L4).
        _ = Task.Run(old.DisposeWhenIdleAsync);
    }

    // #949 E1c: a step the menu's server made (plantoir-mcp, another process)
    // gives back no lock in this one, so Edit ▸ Undo is judged again when the
    // call ends (seen in the look: greyed after Hide Pages…).
    private void VerbsChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        if (IsClosed) return;
        ApplyMenuEnablement();
        if (_verbs is { IsRunning: false }) JudgeTheEditMenuAgain();
    });

    /// <summary>
    /// The seams a menu call meets, wired to THIS window: a page edit stops a
    /// showing preview and starts it again (the runner's rule for every
    /// client); Rebuild Preview really rebuilds; a copy being saved refuses it.
    /// </summary>
    private AssistToolRunner MenuRunner(string folder, string code, int section, IToolServer tools) =>
        new(tools, code, section, AssistSurface.Menu)
        {
            CourseNoun = Workspace.ClassNounOf(code),
            WorkingFolder = folder,
            ShowPreviewInApp = () => ShowPreviewFor(code, section),
            RebuildPreviewInApp = () => RebuildPreviewFor(code, section),
            RebuildPreviewAnsweredInApp = () => RebuildPreviewAnsweredFor(code, section, isAskedFor: true),
            PreviewIsShowing = () => PreviewLeases.Active.Any(lease =>
                WorkingFolder.IsTheSame(lease.FolderPath, folder)
                && string.Equals(lease.CourseCode, code, StringComparison.OrdinalIgnoreCase)
                && lease.SectionNumber == section),
            StopPreviewInAppAsync = () => StopPreviewForAsync(folder, code, section),
            SectionIsBeingDeployed = () => CourseActivity.IsPublishingSection(folder, code, section),
            CourseIsKeptForReference = () => Plantoir.Core.Models.Workspace.CourseIsKeptForReference(folder, code),
            CourseIsBeingCopied = () => WorkLease.IsHeld(folder, code, WorkLease.Copying) || SidebarPane.IsZipping(folder, code),
        };

    /// <summary>
    /// The hide the question about classes dated after the next class makes at
    /// Deploy (#475) of the classes the teacher UNTICKED (#726): Hide Pages…'s
    /// OWN call, through this window's runner —
    /// a copy of the course first, Edit ▸ Undo takes it back,
    /// and pages only those classes link to are hidden with them — with no
    /// preview stopped or started either side, since the deploy builds the
    /// site straight after. Null when the window has no folder.
    /// </summary>
    /// <param name="tryingAgain">Try Again, as <see cref="ClassesDatedLater.HideUntilAnswered"/> says it: with the copy the stopped attempt saved, or a new one in its place (#1068).</param>
    internal async Task<AssistToolAnswer?> HideClassesForTheDeploy(string code, int section, IReadOnlyList<string> places, string? tryingAgain)
    {
        if (Verbs() is not { } verbs) return null;
        // Its "ran from a menu" line names Hide Pages…, whose call it is, and
        // says where it came from, as the mac's does.
        // A club's line says Meetings ▸ and counts meetings (#990, #1027).
        var noun = Workspace.Courses.FirstOrDefault(c => c.Code == code)?.Configuration.ClassNoun ?? ClassNoun.Class;
        var answer = await verbs.Perform(SectionVerbs.HidePages(code, section, places, plan: false),
                                         SectionVerbDialog.MenuPath(Item.HidePages, noun), code, section,
                                         SubjectMenuLayout.MenuContaining(Item.HidePages),
                                         ClassesDatedLater.UntickedAtDeployCounts(places.Count, noun),
                                         previewFollows: false, tryingAgain: tryingAgain, untickedAtDeploy: true);
        ApplyMenuEnablement();
        return answer;
    }

    /// <summary>That hide left part way: the table and its three buttons (ruling 224.1). Returns once it is answered, with what the deploy waiting for it does (ruling 228.2).</summary>
    internal async Task<TheRestAtDeploy> ShowTheHideLeftPartWay(Course course, int section, string title, IReadOnlyList<string> places, ChangeLeftPartWay left)
    {
        if (!IsClosed && Verbs() is { } verbs) return await SectionVerbDialog.ShowTheHideLeftPartWay(this, verbs, course, section, title, places, left);
        ChangesLeftPartWay.Current.NotNow(left);
        return default;
    }

    /// <summary>
    /// Try Again on the front page that could not follow the classes unticked
    /// at Deploy, while the deploy waits (ruling 227.2): the front page alone
    /// is changed. What is still so, null once it is right.
    /// </summary>
    internal Task<FrontPageStillShows?> TryTheFrontPageAgainAtDeploy(string folder, FrontPageStillShows behind) =>
        TryTheFrontPageAgain(folder, behind, Item.HidePages, previewFollows: false);

    /// <summary>
    /// Cancel over that front page: the classes hidden for the deploy are
    /// published again and the step is off the Undo list (ruling 227.2).
    /// Callable on any thread, and on the window's own as it closes. False when
    /// they could not be.
    /// </summary>
    internal static bool TakeBackTheHide(string folder, string code, int section, long step)
    {
        if (UndoTakenBack.TakeBackTheHide(folder, code, section, step) is not { } why) return true;
        App.LogDiagnostic($"the hide at Deploy could not be taken back: {why}");
        return false;
    }

    /// <summary>The hide was taken back: the front page is right as it is, so this window's commands forget that it was refused, and Edit ▸ Undo is judged again.</summary>
    internal async Task TheHideWasTakenBack(string code, int section)
    {
        if (IsClosed) return;
        if (Verbs() is { } verbs) await verbs.TheFrontPageWasPutRight(code, section);
        ApplyMenuEnablement();
        JudgeTheEditMenuAgain();
    }

    // ---- A deploy that waits for an answer in this window (#1068, rulings 227.2 and 228.2) ----

    /// <summary>
    /// Each is cancelled as this window closes: on the window's own thread,
    /// before Plantoir can quit with its last window, so a hide to be taken
    /// back is taken back first.
    /// </summary>
    internal DeploysThatWait DeploysThatWait { get; } = new();

    private readonly TaskCompletionSource _hasClosed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends when this window has closed.</summary>
    internal Task UntilItCloses => _hasClosed.Task;

    private void AnswerTheDeployThatWaitsAsTheWindowCloses()
    {
        DeploysThatWait.CancelAll(problem => App.LogDiagnostic($"MainWindow.Closed: a deploy waiting could not be cancelled: {problem.Message}"));
        _hasClosed.TrySetResult();
    }

    /// <summary>
    /// The answer of a dialog, or <paramref name="otherwise"/> once the window
    /// has closed under it: nothing in WinUI promises that a ContentDialog ends
    /// with its window, and the deploy, the in-app assistant's among them,
    /// waits on this answer in every window that shows the section. An answer
    /// that comes as the window closes is the closing's: nothing is deployed.
    /// </summary>
    internal async Task<T> UnlessItCloses<T>(Task<T> answer, T otherwise)
    {
        await Task.WhenAny(answer, UntilItCloses);
        return IsClosed ? otherwise : await answer;
    }

    /// <summary>A message with Try Again and Cancel over a deploy that waits, at its turn. True for Try Again, once the message has left the window; Cancel, Escape and a window that has gone are all Cancel.</summary>
    /// <param name="showsTheSection">Called at its turn: the message is about the section it says "index" of (<see cref="ShowTheSection"/>).</param>
    internal async Task<bool> AsksToTryAgain(Action showsTheSection, Func<ContentDialog> make)
    {
        XamlRoot? Root() => IsClosed ? null : Content?.XamlRoot;
        ContentDialogResult? pressed = await UnlessItCloses(DialogGate.ShowInTurnAsync(() =>
        {
            showsTheSection();
            return make();
        }, Root, () => !IsClosed), null);
        if (pressed != ContentDialogResult.Primary) return false;
        await Task.WhenAny(DialogGate.WhenFreeAsync(Root), UntilItCloses);
        return !IsClosed;
    }

    /// <summary>The same for Get Ready's sheet, which says it itself (ruling 223.4).</summary>
    internal Task<FrontPageStillShows?> TryTheFrontPageAgainAfterGetReady(string folder, FrontPageStillShows behind) =>
        TryTheFrontPageAgain(folder, behind, Item.GetReadyForTheStartOfTheYear);

    /// <summary>How the front page followed Get Ready: this window's commands remember one left behind, and forget it once it is right (null).</summary>
    internal async Task RememberTheFrontPageAfterGetReady(string folder, string courseCode, int section, FrontPageStillShows? behind)
    {
        if (IsClosed || !WorkingFolder.IsTheSame(Workspace.WorkspacePath, folder) || Verbs() is not { } verbs) return;
        if (behind is null) await verbs.TheFrontPageWasPutRight(courseCode, section);
        else await verbs.TheFrontPageWasRefused(behind);
    }

    /// <summary>Get Ready was left with the front page refused, and the course remembers it (<see cref="SectionVerbs.TheFrontPageWasLeftAtDone"/>).</summary>
    internal void TheFrontPageWasLeftAfterGetReady(string folder, FrontPageStillShows behind)
    {
        if (IsClosed || !WorkingFolder.IsTheSame(Workspace.WorkspacePath, folder)) return;
        Verbs()?.TheFrontPageWasLeftAtDone(behind);
    }

    private async Task<FrontPageStillShows?> TryTheFrontPageAgain(string folder, FrontPageStillShows behind, Item item, bool previewFollows = true)
    {
        // Another working folder may have a course of the same code.
        if (IsClosed || !WorkingFolder.IsTheSame(Workspace.WorkspacePath, folder) || Verbs() is not { } verbs) return behind;
        return (await verbs.TryTheFrontPageAgain(behind, SectionVerbDialog.MenuPath(item, Workspace.ClassNounOf(behind.CourseCode)), previewFollows)).StillBehind;
    }

    /// <summary>
    /// Whether one of the functions, or the assistant's window, is changing
    /// this section right now (<c>verbIsRunning</c>): this window's runner, a
    /// change from ANY window's menu (the in-process claim), or the assistant
    /// working on it — so two undo lists never interleave on one section.
    /// </summary>
    private bool AVerbIsRunningOn(string folder, string code, int section) =>
        _verbs?.IsRunning == true
        || SectionMenuActivity.IsChanging(folder, code, section)
        || AssistActivity.IsWorking(folder, code, section);

    /// <summary>
    /// The section row's context menu asked for a function (its row is
    /// selected already): the menu bar's rule asked again at the click. The menu
    /// drew its items by that rule for the row (#1152); this asks for the
    /// same row as it is now, whatever is selected (#770).
    /// </summary>
    internal void RunSectionVerbFromARow(Item item, SidebarSelection row)
    {
        if (IsClosed || DialogGate.IsOpen(Content?.XamlRoot)) return;
        if (!SubjectMenuRules.Enabled(SituationFor(row)).Contains(item))
        {
            ApplyMenuEnablement();
            return;
        }
        _ = RunSectionVerb(item, row);
    }

    /// <summary>One of the nine, for the section it was chosen for. The rule has been asked already.</summary>
    private async Task RunSectionVerb(Item item, SidebarSelection? row)
    {
        if (row is not SidebarSelection.SectionItem(_, var number)
            || Workspace.CourseOf(row) is not { } course
            || Workspace.WorkspacePath is not { } folder
            || Content?.XamlRoot is not { } root
            || Verbs() is not { } verbs) return;
        string code = course.Code;
        try
        {
            switch (item)
            {
                case Item.PublishPages:
                    await SectionVerbDialog.ChoosePages(root, verbs, course, number, publishing: true, AskForTheFolderAsync);
                    break;
                case Item.HidePages:
                    await SectionVerbDialog.ChoosePages(root, verbs, course, number, publishing: false, AskForTheFolderAsync);
                    break;
                case Item.PublishClassForADate:
                    await SectionVerbDialog.ChooseADay(root, verbs, course, number);
                    break;
                case Item.RebuildPreview:
                    var rebuilt = await verbs.Perform(SectionVerbs.RebuildPreview(code, number),
                                                      SectionVerbDialog.MenuPath(item, course.Configuration.ClassNoun), code, number,
                                                      SubjectMenuLayout.MenuContaining(item));
                    if (rebuilt.FolderAway is not null)
                    {
                        if (await TheFolderIsThereAsync()) await RunSectionVerb(item, row);
                        break;
                    }
                    // Rebuilding is watched happening; only a refusal is said,
                    // and one the window has already shown is not said twice (M3).
                    if (rebuilt.Summary != AssistWording.PreviewIsRebuilding(code, number.ToString()) && !rebuilt.ShownInTheWindow)
                        await SectionVerbDialog.ShowAnswer(root, verbs, course, number, item,
                                                           AssistWording.MenuRebuildPreviewTitle, rebuilt.Summary);
                    break;
                case Item.AddClass:
                    // #927: how the class is added, then (for a copy) which
                    // class and the plan. Class dates first, as Add Next Class.
                    if (!await ClassDatesFirst(folder, course, number, item, root)) return;
                    await SectionVerbDialog.ChooseHowToAddAClass(root, verbs, course, number);
                    break;
                case Item.ReDateClasses:
                    if (!await ClassDatesFirst(folder, course, number, item, root)) return;
                    await SectionVerbDialog.PlanReDate(root, verbs, course, number);
                    break;
                case Item.RollOverToANewYear:
                    // #954 (the mac's #897 piece B): the dates, the website
                    // question where there is a website (nothing chosen),
                    // then the plan. Class dates first, as Re-date Classes….
                    if (!await ClassDatesFirst(folder, course, number, item, root)) return;
                    await SectionVerbDialog.ChooseHowToRollOver(root, verbs, course, number,
                        () => UndoResultShown.ShowTheResult(folder, null, null, null, WorkspaceViewModel.WindowModels));
                    break;
                case Item.MakeRoomForClasses:
                    if (!await ClassDatesFirst(folder, course, number, item, root)) return;
                    await SectionVerbDialog.ChooseWhereToMakeRoom(root, verbs, course, number, AskForTheFolderAsync);
                    break;
                case Item.ClassDates:
                    SectionVerbs.NoteOpened(SectionVerbDialog.MenuPath(item, course.Configuration.ClassNoun), code, number);
                    await ShowClassDates(folder, course, number, root, reason: "");
                    break;
            }
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Section menu {item} failed: {ex}");
        }
        finally
        {
            ApplyMenuEnablement();
            // ShowAsync completes as the dialog BEGINS to close, while it is
            // still a popup, so the line above reads the menus greyed; once
            // more on the dispatcher, after the close, puts them right without
            // waiting for a pointer or the menu bar's focus (#634's review).
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { if (!IsClosed) ApplyMenuEnablement(); });
        }
    }

    /// <summary>
    /// True when the section has class dates on file, or the teacher has just
    /// written them in this window's own dialog, which says why it is asking.
    /// </summary>
    private async Task<bool> ClassDatesFirst(string folder, Course course, int section, Item item, XamlRoot root)
    {
        if (TimetableMemory.Read(folder, course.Code, section, recording: false) is not null) return true;
        // No dates on file, in a folder that has just gone, is not a section with none (#1068, ruling 225.5).
        switch (await AskForTheFolderAsync())
        {
            case WhereTheFolderIs.Away: return false;
            case WhereTheFolderIs.BackAgain: return await ClassDatesFirst(folder, course, section, item, root);
        }
        bool meeting = course.Configuration.ClassNoun == ClassNoun.Meeting;
        string reason = item switch
        {
            Item.AddClass => meeting ? AssistWording.DatesForTheNextPageForAMeeting : AssistWording.DatesForTheNextPage,
            Item.ReDateClasses or Item.RollOverToANewYear => meeting ? AssistWording.DatesToReDateForAMeeting : AssistWording.DatesToReDate,
            _ => meeting ? AssistWording.DatesToMakeRoomForAMeeting : AssistWording.DatesToMakeRoom,
        };
        return await ShowClassDates(folder, course, section, root, reason);
    }

    /// <summary>
    /// The section's class dates dialog, in this window. True when dates were
    /// written and the sheet closed on Save; a Cancel stops the action that
    /// asked, though dates the sheet already said are remembered stay so
    /// (#899 W7b1 review 2, LOW 1: nothing here says otherwise).
    /// </summary>
    private async Task<bool> ShowClassDates(string folder, Course course, int section, XamlRoot root, string reason)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var dialog = new SectionScheduleDialog(folder, course, section, hwnd, reason) { XamlRoot = root };
        try
        {
            var result = await dialog.ShowWithTheFirstFocusInTheBoxAsync();
            return result == ContentDialogResult.Primary && dialog.SavedDates is { Count: > 0 };
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"Class dates could not be shown: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Really rebuild a section's preview (#489, Q1): stop the serving one and
    /// start it again, or start one. <see cref="ShowPreviewFor"/> does nothing
    /// while a preview serves, which is what the assistant's "rebuilding" used
    /// to promise and not do. Used by Rebuild Preview and by the in-app
    /// assistant's rebuild_preview alike.
    /// </summary>
    /// <param name="isAskedFor">Somebody asked for it: a front page left refused is changed first (#1175). False for one Plantoir makes by itself after a change.</param>
    /// <returns>
    /// The start's answer, once it is decided (#928 review 2, M3): null when it
    /// went ahead, otherwise why not, or that nothing was built (#1125), which
    /// the assistant then says instead of "rebuilding".
    /// </returns>
    public async Task<string?> RebuildPreviewFor(string courseCode, int section, bool isAskedFor = false)
    {
        PreviewAnswer answer = await RebuildPreviewAnsweredFor(courseCode, section, isAskedFor);
        return answer.Sentence;
    }

    /// <summary><see cref="RebuildPreviewFor"/>, with whether this window has shown the sentence: the Section menu says it only when it has not (#1022).</summary>
    private Task<PreviewAnswer> RebuildPreviewAnsweredFor(string courseCode, int section, bool isAskedFor)
    {
        var decided = new TaskCompletionSource<PreviewAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nothingStarted = new PreviewAnswer(AssistWording.PreviewDidNotBuild(courseCode, section.ToString()));
        bool queued = DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                if (ToolchainReadiness.Refusal(Workspace.WorkspacePath) is { } notReady)   // #473
                {
                    // Answered once it is up: the assistant never waits on the OK (#1125).
                    await RefusedWhileTheFolderIsGettingReady(Workspace.WorkspacePath, "Cannot Preview Yet",
                        isUp: () => decided.TrySetResult(new PreviewAnswer(notReady, IsShownInTheWindow: true)));
                    decided.TrySetResult(new PreviewAnswer(notReady));   // when it could not be shown
                    return;
                }
                if (DetailHost.Content is not SectionDetailView existing ||
                    !string.Equals(existing.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase) ||
                    existing.SectionNumber != section)
                {
                    Workspace.Selection = new SidebarSelection.SectionItem(courseCode, section);
                }
                PreviewAnswer answer = nothingStarted;
                if (DetailHost.Content is SectionDetailView detail) answer = await detail.RebuildPreviewAsync(isAskedFor);
                ComeForwardIfHidden();
                decided.TrySetResult(answer);
            }
            catch (Exception ex)
            {
                App.LogDiagnostic($"RebuildPreviewFor exception: {ex}");
            }
            finally
            {
                decided.TrySetResult(nothingStarted);
            }
        });
        if (!queued) decided.TrySetResult(nothingStarted);
        return decided.Task;
    }
}
