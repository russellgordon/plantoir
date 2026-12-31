using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The section page's bar of tabs and its Coverage tab (#811, the mac's
/// <c>SectionDetailCoverage</c>): <c>shared-rules.json</c> →
/// <c>coverageTab.tab</c>. Which tabs there are and which shows is Core's one
/// answer (<see cref="SectionProblems.TabsShown"/>,
/// <see cref="SectionProblems.TabFor"/>).
/// </summary>
/// <remarks>
/// <b>Only the chosen tab is there for the keyboard</b> (<c>notLayered</c>).
/// What the others hold is collapsed, and WinUI gives a collapsed element
/// neither the keyboard nor a place in the Tab order; Back, Forward and Reload
/// ask <see cref="PreviewTakesCommands"/>, on the page and in the menu bar.
/// </remarks>
public sealed partial class SectionDetailView
{
    /// <summary>The Coverage tab, made the first time it shows and kept for the life of this page.</summary>
    private CoverageTabView? _coverageView;

    /// <summary>
    /// A page of the preview was handed to the web browser: starting the
    /// preview again leaves that tab without its live reload, which the
    /// Coverage tab then says.
    /// </summary>
    private bool _previewIsInTheBrowser;

    /// <summary>This page's own key in <see cref="SectionCoverage"/>: only its own leaving, or its own run's end, settles its press.</summary>
    private readonly Guid _coverageOwner = Guid.NewGuid();

    /// <summary>"The preview did not appear", which came while Coverage showed: raised when the teacher leaves the tab.</summary>
    private string? _heldOnCoverage;

    /// <summary>Why a repair's Preview Again could not start, which came while Coverage showed. It goes with the page.</summary>
    private SiteHealthRepair.Outcome? _repairRefusalHeldOnCoverage;

    /// <summary>The tab on screen.</summary>
    private SectionProblems.Tab ShownTab => SectionProblems.TabFor(_window.Workspace.WorkspacePath, _course.Code, _sectionNumber);

    /// <summary>Whether Back, Forward and Reload may reach the preview: only while Website shows.</summary>
    internal bool PreviewTakesCommands => SectionTabBar.PreviewTakesCommands(ShownTab);

    /// <summary>The bar as the store has it: which tabs, and which is chosen.</summary>
    private void DrawTheTabs()
    {
        IReadOnlyList<SectionProblems.Tab> tabs = SectionProblems.TabsShown(_window.Workspace.WorkspacePath, _course.Code, _sectionNumber);
        SectionTabs.Visibility = tabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CoverageTabItem.Visibility = tabs.Contains(SectionProblems.Tab.Coverage) ? Visibility.Visible : Visibility.Collapsed;
        ProblemsTab.Visibility = tabs.Contains(SectionProblems.Tab.Problems) ? Visibility.Visible : Visibility.Collapsed;
        _settingTheTab = true;
        try { ItemFor(ShownTab).IsSelected = true; }
        finally { _settingTheTab = false; }
        _window.LookAtTheTipsSoon();
    }

    /// <summary>
    /// Where this page's tips point (#851). The button on the toolbar is greyed
    /// when Obsidian is not installed. The deployed folder's tip comes only
    /// while Open in Browser would open that folder, and goes when a preview
    /// starts, which the button then opens instead.
    /// </summary>
    internal IEnumerable<TipPlace> TipPlaces()
    {
        yield return TipPlace.At("seeWhatYourCourseCovers", CoverageTabItem);
        yield return TipPlace.At("printAPageAsAHandout", ObsidianButton);
        var course = SubjectTips.PlaceOf(_course, SubjectTipSelection.Section, FolderActions.ObsidianIsInstalled);
        foreach (TipPlace place in TipPlace.OfTheSubject(course, ObsidianButton)) yield return place;
        yield return TipPlace.At("seeTheWebsiteInYourFolder", BrowserButton,
                                 stands: _previewUrl is null, canBeUsed: _offer?.Decision.Kind == DeployedFolderOffer.Kind.Offered);
    }

    private SelectorBarItem ItemFor(SectionProblems.Tab tab) => tab switch
    {
        SectionProblems.Tab.Coverage => CoverageTabItem,
        SectionProblems.Tab.Problems => ProblemsTab,
        _ => WebsiteTab,
    };

    private SectionProblems.Tab TabOf(SelectorBarItem? item) =>
        ReferenceEquals(item, CoverageTabItem) ? SectionProblems.Tab.Coverage
        : ReferenceEquals(item, ProblemsTab) ? SectionProblems.Tab.Problems
        : SectionProblems.Tab.Website;

    // ---- Reading the map's record (readingTheRecord) ------------------------------

    private void FollowTheCoverage(bool follow)
    {
        SectionCoverage.Shared.Changed -= OnCoverageChanged;
        SectionProblems.MarkerArrived -= OnAnyRunsMarker;
        SectionKey key = SectionKey.For(_folderThisSectionRegisteredIn, _course.Code, _sectionNumber);
        if (!follow)
        {
            // A press still waiting for the old preview starts nothing from a page that has gone.
            if (_folderThisSectionRegisteredIn is { } leaving)
                SectionCoverage.Shared.AbandonRefresh(leaving, _course.Code, _sectionNumber, _coverageOwner);
            if (_heldOnCoverage is { } unsaid) SectionCoverage.Shared.HoldALateAlert(unsaid, key);
            _heldOnCoverage = null;
            _repairRefusalHeldOnCoverage = null;
            _coverageView?.LetGo();
            return;
        }
        SectionCoverage.Shared.Changed += OnCoverageChanged;
        SectionProblems.MarkerArrived += OnAnyRunsMarker;
        if (SectionCoverage.Shared.TakeTheHeldLateAlert(key) is { } held)
        {
            // What the section's last page was holding for the teacher.
            _heldOnCoverage = held;
            DispatcherQueue?.TryEnqueue(RaiseWhatWaitedForCoverage);
        }
        ReadTheCoverage();
    }

    /// <summary>
    /// Reads the section's map record again. Drawn when the store says
    /// something moved (<see cref="OnCoverageChanged"/>).
    /// </summary>
    /// <param name="afterThisRunsMarker">This page's own preview has just printed its problems line: its map step has run.</param>
    private async void ReadTheCoverage(bool afterThisRunsMarker = false)
    {
        // A folder that is not there says nothing about its map: the tab stays as it was (#1068).
        if (_isTornDown || TheFolderIsAway || _window.Workspace.WorkspacePath is not { } folder) return;
        try
        {
            _coverageView?.LookForObsidian();
            await SectionCoverage.Shared.ReloadAsync(folder, _course, _sectionNumber, afterThisRunsMarker);
            // What the store does not hold can have moved too: Obsidian, another window's preview, another program's lease.
            if (!_isTornDown && _coverageView is { Visibility: Visibility.Visible } showing) showing.Draw();
        }
        catch (Exception error) { App.LogDiagnostic($"Reading the coverage map of {_course.Code} Section {_sectionNumber}: {error.Message}"); }
    }

    /// <summary>Told on this page's own thread (<see cref="ListenersOnTheirThreads{THandler}"/>).</summary>
    private void OnCoverageChanged(SectionKey key)
    {
        if (_isTornDown || key != SectionKey.For(_window.Workspace.WorkspacePath, _course.Code, _sectionNumber)) return;
        DrawTheTabs();
        RefreshChrome();
    }

    /// <summary>Any run in this app printed its problems line (a deploy, the assistant's build): the map is written before it.</summary>
    private void OnAnyRunsMarker(SectionProblemsMarker marker)
    {
        if (marker.Section != _sectionNumber || !marker.Course.Equals(_course.Code, StringComparison.OrdinalIgnoreCase)) return;
        DispatcherQueue?.TryEnqueue(() => ReadTheCoverage());
    }

    /// <summary>The course's settings were saved while this page is up: one the map is made from may have changed (ruling 269.6).</summary>
    internal void TheCoursesSettingsWereSaved() => ReadTheCoverage();

    // ---- The tab ----------------------------------------------------------------------

    /// <summary>
    /// Shows, draws again or hides the Coverage tab. Only on a page that is in
    /// the window: a page being made or taken away shows nothing, so it is no
    /// appearance.
    /// </summary>
    private void DrawTheCoverageTab(bool shown)
    {
        if (_isTornDown || !IsLoaded) return;
        if (!shown)
        {
            if (_coverageView is not { Visibility: Visibility.Visible } leaving) return;
            // The tab can go by itself, when its course no longer has a curriculum.
            bool hadTheKeyboard = leaving.ContainsFocus();
            leaving.Visibility = Visibility.Collapsed;
            if (hadTheKeyboard) PreviewButton.Focus(FocusState.Programmatic);
            DispatcherQueue?.TryEnqueue(RaiseWhatWaitedForCoverage);
            return;
        }
        if (_coverageView is { Visibility: Visibility.Visible } showing)
        {
            showing.Draw();
            return;
        }
        if (_window.Workspace.WorkspacePath is not { } folder) return;
        if (_coverageView is not { } tab)
        {
            tab = new CoverageTabView(folder, _course.Code, _sectionNumber, WhatIsUnderWay, WhetherTheFolderWaits, OpenTheCode, MakeTheMapAgain,
                                      keyboardToTheTab: held => CoverageTabItem.Focus(held));
            AutomationProperties.SetAutomationId(tab, "coverageTab");
            ContentArea.Children.Add(tab);
            _coverageView = tab;
        }
        tab.Visibility = Visibility.Visible;
        ReadTheCoverage();
        // The reading can have taken the tab away again: then it did not appear.
        if (tab.Visibility == Visibility.Visible) tab.Appear();
    }

    /// <summary>What only this page knows of the facts the tab is drawn from.</summary>
    private CoverageTabDisplay.Facts WhatIsUnderWay()
    {
        // From the start's own record, so a start still waiting for an old stop counts.
        bool running = _previewRunner.IsRunning;
        bool ownBuild = _previewBuildRecord is not null || (running && _isWaitingForServer);
        return new CoverageTabDisplay.Facts
        {
            OwnBuildRunning = ownBuild,
            OwnBuildBeforeItsMap = ownBuild && (!running || _previewRunner.ProblemsMarker is null),
            Deploying = DeployIsUnderWay,
            OtherWindow = _lease is null && PreviewLeases.Active.Any(
                lease => WorkingFolder.IsTheSame(lease.FolderPath, _window.Workspace.WorkspacePath)
                         && lease.CourseCode == _course.Code && lease.SectionNumber == _sectionNumber),
            PreviewIsShowing = _previewRunner.IsRunning && _previewUrl is not null,
            BrowserHasThePreview = _previewIsInTheBrowser,
        };
    }

    /// <summary>
    /// What greys Make the Map (Again) as it greys Preview, with the reason
    /// where there is one (another program's build says what Preview's own help says for it); and
    /// another program's preview of the section or copy of the course,
    /// which would refuse the build, with the refusal's own sentence.
    /// </summary>
    private (bool Waits, string? Why) WhetherTheFolderWaits()
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return (true, null);
        string? why = ToolchainReadiness.Refusal(folder) ?? CourseActivity.LongChangeMenuReason(folder, _course.Code);
        if (why is null && WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, _course.Code, claim: null, section: _sectionNumber) is { } other)
            why = CourseActivity.IsBeingDeployedElsewhere(folder, _course.Code, _sectionNumber) ? CourseActivity.AvailableOnceDeployCompleted
                : other.Kind == WorkLease.Building ? SectionButtons.BuildingElsewhere(_course.Code)
                : WhyAPreviewIsDeclined(folder, other);
        return (why is not null || CourseIsBeingCopied || ThisSectionIsBeingUndone || TheFolderIsAway, why);
    }

    // ---- Make the Map (Again) (refresh, sequenceRule) ----------------------------------

    /// <summary>
    /// The section's ordinary preview, started for the Coverage tab. Its
    /// refusals are kept for the tab to say, and it launches only while the
    /// press still holds.
    /// </summary>
    private sealed class StartForTheMap
    {
        /// <summary>Asked once, just before the launch: false when the page left or the app is quitting.</summary>
        public required Func<bool> MayLaunch { get; init; }

        /// <summary>The page last viewed, when a preview was up; null is the front page.</summary>
        public StartPageRequest? OpensAt { get; init; }

        /// <summary>Why the start was refused, in the sentence its dialog would have shown.</summary>
        public string? Refusal { get; set; }
    }

    /// <summary>
    /// The button: one background build of the section, through the start every
    /// caller but the Preview button uses, so the question about today's class
    /// is never asked. A preview that is up is stopped and waited for first,
    /// and starts again at the page last viewed. The teacher stays on this tab.
    /// </summary>
    private async void MakeTheMapAgain()
    {
        if (_isTornDown || !IsLoaded || _window.Workspace.WorkspacePath is not { } folder) return;
        // Before the preview is stopped, which could not be started again (#1068, ruling 225.5).
        if (!await _window.TheFolderIsThereAsync() || _isTornDown || !IsLoaded) return;
        bool APreviewIsUp() => _lease is not null || _previewRunner.IsRunning;
        bool restarts = APreviewIsUp();
        try
        {
            await SectionCoverage.Shared.MakeAgainAsync(
                folder, _course, _sectionNumber, _coverageOwner, previewIsRunning: restarts,
                aBuildIsRunning: APreviewIsUp,
                stop: StopPreviewAsync,
                // Not when a new start holds the lease: that one is a build.
                waitForTheOldRun: () => _lease is null ? _previewRunner.WaitUntilFinished() : Task.CompletedTask,
                start: mayLaunch => StartThePreviewForTheMapAsync(mayLaunch, atLastViewed: restarts));
        }
        catch (Exception error)
        {
            // The store has settled the press: the tab says the map could not be made.
            App.LogDiagnostic($"Making the coverage map of {_course.Code} Section {_sectionNumber} again: {error}");
        }
    }

    private async Task<CoverageStart> StartThePreviewForTheMapAsync(Func<bool> mayLaunch, bool atLastViewed)
    {
        var start = new StartForTheMap
        {
            MayLaunch = mayLaunch,
            OpensAt = atLastViewed ? new StartPageRequest(AtLastViewed: true, FrontPageWasJustChanged: false) : null,
        };
        var decided = new TaskCompletionSource<PreviewAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        RunTheAutomatedStart(decided, start);
        bool began = (await decided.Task).Sentence is null;
        return new CoverageStart(began, start.Refusal);
    }

    /// <summary>Whether a start's refusal is the tab's to say (<c>refusedReason</c>), so no dialog shows it; the tab is the window's showing of it.</summary>
    private static bool SaidInTheTab(StartForTheMap? forTheMap, string sentence, TaskCompletionSource<PreviewAnswer>? decided)
    {
        if (forTheMap is null) return false;
        forTheMap.Refusal = sentence;
        decided?.TrySetResult(new PreviewAnswer(sentence, IsShownInTheWindow: true));
        return true;
    }

    /// <summary>
    /// This page's preview has stopped waiting for its site: it is served, or
    /// the run ended, was stopped or was cancelled. A press its build was for
    /// is settled from what is on the disk now. Names the folder this page was
    /// built in, as every teardown does.
    /// </summary>
    private void NoteTheMapsBuildEnded()
    {
        if (_folderThisSectionRegisteredIn is { } folder)
            SectionCoverage.Shared.NoteOwnRunEnded(folder, _course.Code, _sectionNumber, _coverageOwner);
    }

    // ---- What waits while Coverage shows (alertsWait) -----------------------------------

    /// <summary>Whether "the preview did not appear" waits, because it came over the Coverage tab.</summary>
    private bool WaitsForCoverage(string sentence)
    {
        if (!SectionTabBar.AlertsWait(ShownTab)) return false;
        KeepForTheTeacher(sentence);
        return true;
    }

    /// <summary>Kept here, or, when this page has gone, for the section's next one.</summary>
    private void KeepForTheTeacher(string sentence)
    {
        if (_isTornDown)
            SectionCoverage.Shared.HoldALateAlert(sentence, SectionKey.For(_folderThisSectionRegisteredIn, _course.Code, _sectionNumber));
        else _heldOnCoverage = sentence;
    }

    /// <summary>The teacher left the Coverage tab: what waited is shown now, one at a time, each when the window's one dialog slot is free.</summary>
    private async void RaiseWhatWaitedForCoverage()
    {
        try
        {
            while (_heldOnCoverage is not null)
            {
                await DialogGate.WhenFreeAsync(() => EffectiveXamlRoot);
                if (_isTornDown || !IsLoaded || SectionTabBar.AlertsWait(ShownTab) || _heldOnCoverage is not { } sentence) return;
                _heldOnCoverage = null;
                if (await ShowThePreviewDidNotAppearAsync(sentence)) continue;
                KeepForTheTeacher(sentence);   // another dialog took the slot first
                if (!DialogGate.IsOpen(EffectiveXamlRoot)) break;
            }
            if (!_isTornDown) await SayAFolderThatCouldNotBeOpenedAsync();
            if (_isTornDown || !IsLoaded || SectionTabBar.AlertsWait(ShownTab) || _repairRefusalHeldOnCoverage is not { } refusal) return;
            _repairRefusalHeldOnCoverage = null;
            await PresentTheRepairsRefusalAsync(refusal);   // waits its turn, and is read again then
        }
        catch (Exception error) { App.LogDiagnostic($"Showing what waited for the Coverage tab: {error.Message}"); }
    }

    // ---- A click on a code (itemCases) ----------------------------------------------

    /// <summary>
    /// Opens the expectation's page through the window's one Obsidian route, or
    /// says above the map why not. The record is read again first, so a map on
    /// screen that is older than its record is replaced, and nothing opens.
    /// While the folder's drive is not connected (#1068) it does nothing, as the
    /// greyed Open in Obsidian does: the page is not gone from the course.
    /// </summary>
    private void OpenTheCode(CoverageLink link)
    {
        if (!_isTornDown && !TheFolderIsAway) _window.WhenTheFolderIsThere(() => OpenTheCodeNow(link), chosen: (this, link));
    }

    private void OpenTheCodeNow(CoverageLink link)
    {
        if (_isTornDown || TheFolderIsAway || _window.Workspace.WorkspacePath is not { } folder) return;
        if (!FolderActions.ObsidianIsInstalled)
        {
            NoteTheClick(CoverageTabTrail.DidNotOpenText(link.Code, "whyNoObsidian"));
            return;
        }
        ReadTheCoverage();
        SectionKey key = SectionKey.For(folder, _course.Code, _sectionNumber);
        CoverageItem.Outcome outcome = CoverageItem.Resolve(link, SectionCoverage.Shared.EntryOf(key).Reading?.Record, _course.DirectoryPath);
        string words = CoverageTabTrail.ClickText(outcome, link.Code);
        if (outcome is { Result: CoverageItem.Result.Open, File: { } file, Place: { } place })
        {
            // The route writes the line, once the press goes ahead.
            _ = _window.SidebarPane.OpenInObsidian(_course, _sectionNumber,
                    new PreviewedPageSource.Page(file, place, Hidden: false) { ChosenTrailWords = words });
            return;
        }
        NoteTheClick(words);
        string? line = outcome.Result switch
        {
            CoverageItem.Result.Gone => "pageGone",
            CoverageItem.Result.Outside => "pageOutside",
            _ => null,
        };
        if (line is not null) SectionCoverage.Shared.NoteClickLine(CoverageTabWording.Sentence(line, code: link.Code), key);
    }

    private void NoteTheClick(string words) =>
        ActivityTrail.Note(ActivityTrail.Event.PageOpenedInObsidian, words, _course.Code, _sectionNumber);
}
