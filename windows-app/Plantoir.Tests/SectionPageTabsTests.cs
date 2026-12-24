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
        Assert.Contains("PreviewTakesCommands = detail?.PreviewTakesCommands != false,", menus);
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

    [Fact]
    public void ThePageLetsGoOfTheTabAsItLeaves() =>
        Assert.Contains("FollowTheCoverage(false);", Body(Page, "    private void OnUnloaded("));
}
