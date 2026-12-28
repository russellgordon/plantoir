using System.Xml.Linq;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The section page's Website | Coverage | Problems bar and its Coverage tab
/// (#811), read from the source: no unit test can mount the page. The rules are
/// <see cref="CoverageTabTests"/> and <see cref="SectionCoverageTests"/>; what
/// the window does is <c>CoverageTabUiTests</c>.
/// </summary>
public class SectionPageTabsTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    private static string Page => Source("SectionDetailView.xaml.cs");

    private static string Tabs => Source("SectionDetailView.Coverage.cs");

    private static string View => Source("CoverageTabView.cs");

    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, $"no end to {signature}");
        return source[start..end];
    }

    [Fact]
    public void TheBarHoldsTheContractsTabsInOrder()
    {
        var bar = XDocument.Parse(Source("SectionDetailView.xaml")).Descendants().Single(e => (string?)e.Attribute(X + "Name") == "SectionTabs");
        Assert.Equal(new[] { "WebsiteTab", "CoverageTabItem", "ProblemsTab" }, bar.Elements().Select(e => (string?)e.Attribute(X + "Name")));
        Assert.Contains("SectionProblems.TabsShown(", Body(Tabs, "    private void DrawTheTabs("));
        Assert.Contains("CoverageTabItem.Text = CoverageTabWording.Sentence(\"tabCoverage\");", Page);
    }

    /// <summary><c>notLayered</c>: the website's layers are collapsed under either other tab, and no browser command reaches the preview.</summary>
    [Fact]
    public void NoBrowserCommandReachesThePreviewUnderAnotherTab()
    {
        string chrome = Body(Page, "    private void RefreshChrome(");
        Assert.Contains("BackButton.IsEnabled = CanGoBack;", chrome);
        Assert.Contains("ForwardButton.IsEnabled = CanGoForward;", chrome);
        Assert.Contains("ReloadButton.IsEnabled = previewShown && PreviewTakesCommands;", chrome);
        Assert.Contains("DrawTheCoverageTab(tab == SectionProblems.Tab.Coverage);", chrome);
        Assert.Contains("public bool CanGoBack => HasPreview && PreviewTakesCommands &&", Page);
        Assert.Contains("public bool CanGoForward => HasPreview && PreviewTakesCommands &&", Page);
        Assert.Contains("if (HasPreview && PreviewTakesCommands) _ = ReloadAsAppAsync();", Page);
        string menus = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.Menus.cs"));
        Assert.Contains("SubjectMenuRules.Enabled(situation, previewTakesCommands: SelectedSectionDetail()?.PreviewTakesCommands != false);", menus);
    }

    /// <summary><c>readingTheRecord</c>: every moment the record is read at, and no timer and no folder watch.</summary>
    [Fact]
    public void TheRecordIsReadAtTheContractsMoments()
    {
        Assert.Contains("ReadTheCoverage(afterThisRunsMarker: true);", Page);
        Assert.Contains("if (args.PropertyName == nameof(_previewRunner.IsRunning)) ReadTheCoverage();", Page);
        Assert.Contains("ReadTheCoverage();", Body(Page, "    private void OnDeployRunnerChanged("));
        Assert.Contains("ReadTheCoverage();", Body(Page, "    private void OnWindowActivated("));
        Assert.Contains("ReadTheCoverage", Body(Tabs, "    private void OnAnyRunsMarker("));
        Assert.Contains("ReadTheCoverage();", Body(Tabs, "    private void DrawTheCoverageTab("));
        foreach (string source in new[] { Tabs, View })
            foreach (string forbidden in new[] { "DispatcherTimer", "FileSystemWatcher", "Task.Delay" })
                Assert.DoesNotContain(forbidden, source);
    }

    /// <summary>
    /// <c>readingTheRecord</c>'s last moment (ruling 269.6): the course's
    /// settings saved while the page is up. Every window is told, the one whose
    /// Course Settings wrote them too: its last change can be written after the
    /// teacher has gone on to the section. An Undo tells the page itself.
    /// </summary>
    [Fact]
    public void TheRecordIsReadAgainWhenTheCoursesSettingsAreSaved()
    {
        string App(string file) =>
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", file)).Replace("\r\n", "\n");
        string told = Body(App("ViewModels/WorkspaceViewModel.cs"), "    public static async Task OtherCopiesReread(");
        Assert.DoesNotContain("written)) continue;", told);
        Assert.Contains("model.SettingsSaved?.Invoke(course);", told);
        string window = App("MainWindow.EditMenu.cs");
        Assert.Contains("Workspace.SettingsSaved += ShowTheSavedSettingsHere;", window);
        Assert.Contains("Workspace.SettingsSaved -= ShowTheSavedSettingsHere;", window);
        Assert.Contains("section.TheCoursesSettingsWereSaved();", Body(window, "    private void ShowTheSavedSettingsHere("));
        Assert.Contains("    internal void TheCoursesSettingsWereSaved() => ReadTheCoverage();", Tabs);
        Assert.Contains("ReadTheCoverage();", Body(Page, "    internal void ShowTheUndoResult("));
    }

    /// <summary><c>whatAPageMayRead</c>: the shared guarded view, the map's own profile and policy, and no door to the outside.</summary>
    [Fact]
    public void TheMapIsShownByTheGuardedView()
    {
        string making = Body(View, "    private async Task MakeTheViewAsync(");
        Assert.Contains("CoverageNavigation.GuardFor(coverageFolder)", making);
        Assert.Contains("LocalPagesEnvironment.CoverageProfile", making);
        Assert.Contains("OpenOutside: null", making);
        Assert.Contains("CoverageNavigation.ContentSecurityPolicy", making);
        Assert.Contains("AllowPrint: false", making);
        Assert.DoesNotContain("File.", View);
    }

    /// <summary>The press is abandoned before the page's preview is stopped, or the stop would settle it as a build that ended.</summary>
    [Fact]
    public void ThePageLetsGoOfTheTabAsItLeaves()
    {
        string leaving = Body(Page, "    private void OnUnloaded(");
        int tab = leaving.IndexOf("FollowTheCoverage(false);", StringComparison.Ordinal);
        Assert.True(tab >= 0 && tab < leaving.IndexOf("StopPreview();", StringComparison.Ordinal));
        string follow = Body(Tabs, "    private void FollowTheCoverage(");
        Assert.Contains("SectionCoverage.Shared.AbandonRefresh(leaving, _course.Code, _sectionNumber, _coverageOwner);", follow);
        Assert.Contains("SectionCoverage.Shared.HoldALateAlert(unsaid, key)", follow);
        Assert.Contains("SectionCoverage.Shared.TakeTheHeldLateAlert(key)", follow);
    }

    // ---- Make the Map (Again) ---------------------------------------------------------

    /// <summary>The button reaches the store's one press, which starts the ordinary preview and never the Preview button's own way.</summary>
    [Fact]
    public void TheButtonMakesTheMapAgain()
    {
        Assert.Contains("_makeAgainButton.Click += (_, _) => _makeAgain();", View);
        Assert.Contains("_makeButton.Click += (_, _) => _makeAgain();", View);
        Assert.Contains("OpenTheCode, MakeTheMapAgain,", Body(Tabs, "    private void DrawTheCoverageTab("));
        string press = Body(Tabs, "    private async void MakeTheMapAgain(");
        Assert.Contains("await SectionCoverage.Shared.MakeAgainAsync(", press);
        Assert.Contains("stop: StopPreviewAsync,", press);
        Assert.Contains("StartThePreviewForTheMapAsync(mayLaunch, atLastViewed: restarts)", press);
        Assert.Contains("catch (Exception error)", press);
        Assert.Contains("RunTheAutomatedStart(decided, start);", Body(Tabs, "    private async Task<CoverageStart> StartThePreviewForTheMapAsync("));
        // The teacher stays on the tab, and is asked nothing about today's class.
        foreach (string forbidden in new[] { "PressPreviewAsync(", "OfferTodaysClassAsync(", "ShowTab(", "SectionProblems.Show(" })
            Assert.DoesNotContain(forbidden, Tabs);
    }

    /// <summary><c>sequenceRule</c>: whether the press still holds is asked straight before the launch, with nothing awaited between.</summary>
    [Fact]
    public void ThePressIsAskedStraightBeforeTheLaunch()
    {
        string start = Body(Page, "    private async void RunTheAutomatedStart(");
        int asked = start.IndexOf("if (forTheMap is not null && !forTheMap.MayLaunch())", StringComparison.Ordinal);
        int launched = start.IndexOf("_previewRunner.Run(", StringComparison.Ordinal);
        Assert.True(asked > start.IndexOf("TheParkedStartStillBelongs(", StringComparison.Ordinal) && launched > asked);
        Assert.DoesNotContain("await ", start[asked..launched]);
    }

    /// <summary><c>alertsWait</c>: every refusal of the tab's own start is kept for the tab before its dialog could be shown.</summary>
    [Fact]
    public void TheTabSaysItsOwnStartsRefusal()
    {
        string start = Body(Page, "    private async void RunTheAutomatedStart(");
        foreach (string dialog in new[] { "await ShowPreviewRefusal(renaming, decided);", "await _window.RefusedWhileTheFolderIsGettingReady(",
                                          "await ShowPreviewRefusal(refusal, decided);", "await ShowPreviewRefusal(declined, decided);" })
        {
            int shown = start.IndexOf(dialog, StringComparison.Ordinal);
            Assert.True(shown > 0, "no " + dialog);
            string before = start[..shown].TrimEnd();
            string line = before[(before.LastIndexOf('\n') + 1)..].Trim();
            Assert.StartsWith("if (SaidInTheTab(forTheMap, ", line);
            Assert.EndsWith(")) return;", line);
        }
        Assert.Contains("RefusedWhileThisSectionDeploys(workspacePath, forTheMap, decided)", start);
        string deploying = Body(Page, "    private async Task<bool> RefusedWhileThisSectionDeploys(");
        int said = deploying.IndexOf("if (SaidInTheTab(forTheMap, sentence, decided)) return true;", StringComparison.Ordinal);
        Assert.True(said >= 0 && said < deploying.IndexOf("new ContentDialog", StringComparison.Ordinal));
        // A run that could not start is known at once, and never reaches the wait, which has a dialog.
        int problem = start.IndexOf("SaidInTheTab(forTheMap, problem, decided);", StringComparison.Ordinal);
        Assert.True(problem > 0 && problem < start.IndexOf("await WaitForPreviewServer(", StringComparison.Ordinal));
    }

    /// <summary>However this page's build ends, a press waiting for it is settled, after the wait and the lease have gone.</summary>
    [Fact]
    public void EveryEndOfTheBuildSettlesThePress()
    {
        foreach (string method in new[] { "    private void AbandonWait(", "    private void CancelPreview(", "    private void StopPreview(",
                                          "    private async Task StopPreviewAndWaitAsync(", "    private async Task OpenTheSiteAsync(" })
        {
            string body = Body(Page, method);
            int over = body.LastIndexOf("_isWaitingForServer = false;", StringComparison.Ordinal);
            int settled = body.LastIndexOf("NoteTheMapsBuildEnded();", StringComparison.Ordinal);
            Assert.True(over >= 0 && settled > over, method);
        }
        string settles = Body(Tabs, "    private void NoteTheMapsBuildEnded(");
        Assert.Contains("NoteOwnRunEnded(folder, _course.Code, _sectionNumber, _coverageOwner)", settles);
        Assert.DoesNotContain("_window", settles);
    }

    /// <summary><c>alertsWait</c>: neither late alert comes up over the tab, and both do as the teacher leaves it.</summary>
    [Fact]
    public void WhatABuildRaisesWaitsWhileCoverageShows()
    {
        string gaveUp = Body(Page, "    private async Task GiveUpOnThePreview(");
        int waits = gaveUp.IndexOf("if (WaitsForCoverage(sentence)) return;", StringComparison.Ordinal);
        Assert.True(waits >= 0 && waits < gaveUp.IndexOf("await ShowThePreviewDidNotAppearAsync(sentence);", StringComparison.Ordinal));
        Assert.Contains("SectionTabBar.AlertsWait(ShownTab)", Body(Tabs, "    private bool WaitsForCoverage("));
        string folder = Body(Page, "    private async Task SayAFolderThatCouldNotBeOpenedAsync(");
        Assert.Equal(3, folder.Split("SectionTabBar.AlertsWait(ShownTab)").Length);   // before the wait for the slot, and after it
        string draws = Body(Tabs, "    private void DrawTheCoverageTab(");
        Assert.True(draws.IndexOf("leaving.Visibility = Visibility.Collapsed;", StringComparison.Ordinal)
                    < draws.IndexOf("TryEnqueue(RaiseWhatWaitedForCoverage)", StringComparison.Ordinal));
        string raises = Body(Tabs, "    private async void RaiseWhatWaitedForCoverage(");
        Assert.Contains("await ShowThePreviewDidNotAppearAsync(sentence)", raises);
        Assert.Contains("await SayAFolderThatCouldNotBeOpenedAsync();", raises);
    }

    /// <summary><c>alertsWait</c>: why a repair's Preview Again could not start waits too, at the press and after the stop, and goes with the page.</summary>
    [Fact]
    public void ARepairsRefusalWaitsWhileCoverageShows()
    {
        string refusal = Body(Page, "    private async Task PresentTheRepairsRefusalAsync(");
        int asks = refusal.IndexOf("if (SectionTabBar.AlertsWait(ShownTab))", StringComparison.Ordinal);
        int keeps = refusal.IndexOf("_repairRefusalHeldOnCoverage = outcome;", StringComparison.Ordinal);
        int shows = refusal.IndexOf("await PresentRepairOutcomeAsync(outcome, TheRepairsRefusalAsItStandsNow);", StringComparison.Ordinal);
        Assert.True(asks >= 0 && keeps > asks && shows > keeps);
        Assert.Contains("await PresentTheRepairsRefusalAsync(instead);", Body(Page, "    private async Task PreviewAgainAfterRepairAsync("));
        Assert.Contains("_ = PresentTheRepairsRefusalAsync(nowInstead);", Body(Page, "    private void StartPreviewAgainAfterTheStop("));

        string raises = Body(Tabs, "    private async void RaiseWhatWaitedForCoverage(");
        int taken = raises.IndexOf("_repairRefusalHeldOnCoverage = null;", StringComparison.Ordinal);
        Assert.True(taken >= 0 && taken < raises.IndexOf("await PresentTheRepairsRefusalAsync(refusal);", StringComparison.Ordinal));
        Assert.Contains("_repairRefusalHeldOnCoverage = null;", Body(Tabs, "    private void FollowTheCoverage("));
    }

    /// <summary>Greyed by whatever would refuse the build, another program's preview and copy included; and by this page's start before its launcher runs.</summary>
    [Fact]
    public void TheButtonIsGreyedByWhatWouldRefuseIt()
    {
        string waits = Body(Tabs, "    private (bool Waits, string? Why) WhetherTheFolderWaits(");
        foreach (string asked in new[] { "ToolchainReadiness.Refusal(folder)", "CourseActivity.LongChangeMenuReason(", "WorkLease.InTheWay(WorkLease.Asker.ABuild,",
                                         "CourseIsBeingCopied", "ThisSectionIsBeingUndone" })
            Assert.Contains(asked, waits);
        // Another section's build or deploy is not in this one's way (#868).
        Assert.Contains("claim: null, section: _sectionNumber)", waits);
        Assert.Contains("CourseActivity.IsBeingDeployedElsewhere(folder, _course.Code, _sectionNumber)", waits);
        Assert.Contains("bool ownBuild = _previewBuildRecord is not null ||", Body(Tabs, "    private CoverageTabDisplay.Facts WhatIsUnderWay("));
        Assert.Contains("DrawTheCoverageTab(ShownTab == SectionProblems.Tab.Coverage);", Body(Page, "    private bool TookTheStart("));
        Assert.Contains("ReadTheCoverage();", Body(Page, "    private void DrawWhatTheLeasesHold("));
    }
}
