using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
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
        if (!follow)
        {
            _coverageView?.LetGo();
            return;
        }
        SectionCoverage.Shared.Changed += OnCoverageChanged;
        SectionProblems.MarkerArrived += OnAnyRunsMarker;
        ReadTheCoverage();
    }

    /// <summary>
    /// Reads the section's map record again. Drawn when the store says
    /// something moved (<see cref="OnCoverageChanged"/>).
    /// </summary>
    /// <param name="afterThisRunsMarker">This page's own preview has just printed its problems line: its map step has run.</param>
    private async void ReadTheCoverage(bool afterThisRunsMarker = false)
    {
        if (_isTornDown || _window.Workspace.WorkspacePath is not { } folder) return;
        try
        {
            _coverageView?.LookForObsidian();
            await SectionCoverage.Shared.ReloadAsync(folder, _course, _sectionNumber, afterThisRunsMarker);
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
            // Make the Map (Again) arrives with #811's last piece.
            tab = new CoverageTabView(folder, _course.Code, _sectionNumber, WhatIsUnderWay, WhetherTheFolderWaits, OpenTheCode, makeAgain: null);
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
        bool ownBuild = _previewRunner.IsRunning && _isWaitingForServer;
        return new CoverageTabDisplay.Facts
        {
            OwnBuildRunning = ownBuild,
            OwnBuildBeforeItsMap = ownBuild && _previewRunner.ProblemsMarker is null,
            Deploying = DeployIsUnderWay,
            OtherWindow = _lease is null && PreviewLeases.Active.Any(
                lease => WorkingFolder.IsTheSame(lease.FolderPath, _window.Workspace.WorkspacePath)
                         && lease.CourseCode == _course.Code && lease.SectionNumber == _sectionNumber),
            PreviewIsShowing = _previewRunner.IsRunning && _previewUrl is not null,
            BrowserHasThePreview = _previewIsInTheBrowser,
        };
    }

    /// <summary>What greys Make the Map (Again) as it greys Preview, with the reason where there is one.</summary>
    private (bool Waits, string? Why) WhetherTheFolderWaits()
    {
        if (_window.Workspace.WorkspacePath is not { } folder) return (true, null);
        string? why = ToolchainReadiness.Refusal(folder) ?? CourseActivity.LongChangeMenuReason(folder, _course.Code);
        return (why is not null || CourseIsBeingCopied || ThisSectionIsBeingUndone, why);
    }

    // ---- A click on a code (itemCases) ----------------------------------------------

    /// <summary>
    /// Opens the expectation's page through the window's one Obsidian route, or
    /// says above the map why not. The record is read again first, so a map on
    /// screen that is older than its record is replaced, and nothing opens.
    /// </summary>
    private void OpenTheCode(CoverageLink link)
    {
        if (_isTornDown || _window.Workspace.WorkspacePath is not { } folder) return;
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
