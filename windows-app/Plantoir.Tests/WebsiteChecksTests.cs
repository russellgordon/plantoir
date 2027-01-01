using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The three ways a website check begins (#1233), and what the Problems tab
/// reads afterwards (the mac's <c>WebsiteChecksTests</c>). No page is opened:
/// the website is never reached.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class WebsiteChecksTests : IDisposable
{
    private const string First = "20261228T140000Z-netlify", Next = "20261229T113000Z-netlify";

    private readonly WebsiteCheckCourse _made = new(("Rocks", WebsiteCheckCourse.Diagram));
    private readonly WebsiteChecks _checks = new();
    private readonly Func<string, string> _previousRoot = SectionProblems.BuildsRootFor;
    private readonly OneThreadContext _window = new();

    public WebsiteChecksTests()
    {
        SectionProblems.BuildsRootFor = _ => _made.Builds;
        SectionProblems.Reset();
        _checks.Tools = new WebsiteCheckStandIn { IsConnected = false }.Tools();
    }

    public void Dispose()
    {
        _window.Dispose();
        SectionProblems.BuildsRootFor = _previousRoot;
        SectionProblems.Reset();
        try { File.Delete(ProblemsAcknowledgements.PathFor(_made.Folder)); } catch { }
        _made.Dispose();
    }

    private WebsiteCheckRun Run(int section = 1) => _checks.RunOf(_made.Folder, "MPM2D", section);

    /// <summary>On the window's thread, where every check is begun.</summary>
    private Task OnTheWindowsThread(Func<Task> work) =>
        _window.Start(async () => { await work(); return true; }).WaitAsync(TimeSpan.FromSeconds(60));

    [Fact]
    public Task CheckWebsiteWaitsForAWebsite() => OnTheWindowsThread(async () =>
    {
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.Null(Run().Website);
        _made.Deployed("20261228T150000Z-folder", 1, "Rocks");
        Assert.False(_checks.Start(_made.Folder, _made.Course, 1, WebsiteCheckReason.Command));
        _made.Deployed(First, 1, "Rocks");
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.Equal(new WebsiteCheckPlan.Website(First, new Uri("https://website.invalid/")), Run().Website);
        Assert.Null(Run(2).Website);
    });

    /// <summary>
    /// A section deployed to one service only has a website to check, whichever
    /// it is (ruling 318.5), so Check Website is not greyed for it. Each record
    /// has the name a deploy writes (<c>publishedPagesRecord.recordNames</c>,
    /// which <c>scripts/test_published_page_names.py</c> holds to the writer itself).
    /// </summary>
    [Theory]
    [InlineData("netlify", """{"ssl_url": "https://mpm2d-s1.website.invalid"}""", "https://mpm2d-s1.website.invalid/")]
    [InlineData("cloudflare_pages", """{"name": "mpm2d-s1", "subdomain": "mpm2d-s1.website.invalid"}""", "https://mpm2d-s1.website.invalid/")]
    [InlineData("github_pages", """{"name": "mpm2d-s1", "owner": "quill", "id": 1, "address": "website.invalid/mpm2d-s1"}""", "https://website.invalid/mpm2d-s1/")]
    public Task ASectionOnOneServiceHasAWebsiteToCheck(string destination, string record, string address) => OnTheWindowsThread(async () =>
    {
        Directory.Delete(Path.Combine(_made.CourseFolder, ".netlify_sites"), true);
        WebsiteCheckCourse.Write(Path.Combine(_made.CourseFolder, DeployCommand.MarkerFolderName(destination), "section1.json"), record);
        string name = "20261228T140000Z-" + RecordNames[destination];
        _made.Deployed(name, 1, "Rocks");
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.Equal(new WebsiteCheckPlan.Website(name, new Uri(address)), Run().Website);
    });

    /// <summary>The word each destination has in a record's name, one for both apps and <c>deploy.py</c>.</summary>
    [Fact]
    public void TheRecordsNamesAreTheContracts()
    {
        Assert.Equal(4, RecordNames.Count);
        foreach (var (destination, name) in RecordNames) Assert.Equal(name, Plantoir.Core.Undo.UndoWebsite.DestinationFor(destination));
    }

    private static Dictionary<string, string> RecordNames =>
        ContractLoader.LoadJson("file-formats.json")["publishedPagesRecord"]!["recordNames"]!.AsObject()
            .Where(pair => pair.Key != "note").ToDictionary(pair => pair.Key, pair => pair.Value!.ToString());

    [Fact]
    public Task ADeployThatReachedAWebsiteIsCheckedOnce() => OnTheWindowsThread(async () =>
    {
        _checks.ADeployBegins(_made.Folder, _made.Course, 1);
        _made.Deployed(First, 1, "Rocks");
        _checks.ADeployEnded(_made.Folder, _made.Course, 1);
        Assert.True(Run().IsRunning);
        Assert.Equal(WebsiteCheckReason.Deploy, Run().Why);
        await Run().Work;
        Assert.Equal(new WebsiteCheckRun.State.Ended(new WebsiteCheckEnding.NotReached()), Run().Now);
        _checks.ADeployEnded(_made.Folder, _made.Course, 1);
        Assert.False(Run().IsRunning, "a second word that the deploy has ended begins nothing");
    });

    [Fact]
    public Task ADeployThatFailedIsNotChecked() => OnTheWindowsThread(() =>
    {
        _made.Deployed(First, 1, "Rocks");
        _checks.ADeployBegins(_made.Folder, _made.Course, 1);
        _checks.ADeployEnded(_made.Folder, _made.Course, 1);
        Assert.IsType<WebsiteCheckRun.State.Idle>(Run().Now);
        return Task.CompletedTask;
    });

    /// <summary>The section has to have been given back: a check beside a deploy would open pages about to be replaced.</summary>
    [Fact]
    public Task NoCheckBeginsWhileTheSectionIsDeployed() => OnTheWindowsThread(() =>
    {
        _made.Deployed(First, 1, "Rocks");
        using (CourseActivity.BeginPublish(_made.Folder, "MPM2D", 1))
            Assert.False(_checks.Start(_made.Folder, _made.Course, 1, WebsiteCheckReason.Command));
        Assert.True(_checks.Start(_made.Folder, _made.Course, 1, WebsiteCheckReason.Command));
        Assert.False(_checks.Start(_made.Folder, _made.Course, 1, WebsiteCheckReason.Command), "one check of a section at a time");
        return Run().Work;
    });

    /// <summary>The first look notes the last deploy and checks nothing; the next scheduled one is checked, and once.</summary>
    [Fact]
    public Task AScheduledDeployIsCheckedTheNextTimePlantoirLooks() => OnTheWindowsThread(async () =>
    {
        _made.Deployed(First, 1, "Rocks");
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.IsType<WebsiteCheckRun.State.Idle>(Run().Now);
        Assert.Equal(First, WebsiteCheckRecord.Read(_made.RecordPath())!.Deploy);

        _made.Deployed(Next, 1, "Rocks");
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.Equal(WebsiteCheckReason.Owed, Run().Why);
        Assert.True(Run().IsRunning);
        Run().Cancel();
        await Run().Work;
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.False(Run().IsRunning, "one that was cancelled does not begin again by itself");
    });

    /// <summary>Two sections deployed overnight: the second is checked when the first has ended.</summary>
    [Fact]
    public Task TheOwedAreCheckedOneAtATime() => OnTheWindowsThread(async () =>
    {
        foreach (int section in new[] { 1, 2 }) _made.Deployed(First, section, "Rocks");
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        foreach (int section in new[] { 1, 2 }) _made.Deployed(Next, section, "Rocks");

        var secondHasEnded = new TaskCompletionSource();
        _checks.Changed += _ =>
        {
            Assert.False(Run().IsRunning && Run(2).IsRunning);
            if (Run(2).Now is WebsiteCheckRun.State.Ended) secondHasEnded.TrySetResult();
        };
        await _checks.StartTheOwedAsync(_made.Folder, new[] { _made.Course });
        Assert.True(Run().IsRunning);
        Assert.False(Run(2).IsRunning);
        await secondHasEnded.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.IsType<WebsiteCheckRun.State.Ended>(Run().Now);
    });

    // ---- The Problems tab ---------------------------------------------------------------

    private void WriteACheck(params string[] pages) => WebsiteCheckRecord.Write(
        _made.RecordPath(), "MPM2D", 1, First, "2026-12-28T14:05:00Z", Array.Empty<WebsiteCheckPageResult>(),
        WebsiteCheckRules.Rows(pages.Select(page => WebsiteCheckContractTests.Page(page, new WebsiteCheckItem("picture", 1, "broken"))).ToList(),
                               "MPM2D", 1, "2026-12-28T14:05:00Z", Array.Empty<System.Text.Json.Nodes.JsonObject>()));

    /// <summary>With no build's record at all, the check's rows are the tab's, and mark the section.</summary>
    [Fact]
    public void TheChecksRowsReachTheProblemsTab()
    {
        WebsiteCheckCourse.Write(Path.Combine(_made.CourseFolder, "Rocks.md"), "Rocks");
        WriteACheck("Rocks");
        Assert.True(SectionProblems.Reload(_made.Folder, _made.Course));
        Assert.Equal("pictureMissingOnTheWebsite|Rocks|1", Assert.Single(SectionProblems.Record(_made.Folder, "MPM2D", 1)!.Rows).Id);
        Assert.True(SectionProblems.HasMarker(_made.Folder, "MPM2D", 1));
        Assert.False(SectionProblems.Reload(_made.Folder, _made.Course), "nothing moved on disk, so nothing is raised");
        WriteACheck();
        SectionProblems.Reload(_made.Folder, _made.Course);
        Assert.False(SectionProblems.HasMarker(_made.Folder, "MPM2D", 1), "what works now has no row");
    }

    /// <summary>The build's rows first, then the check's; and the build's, once answered, are not new again when the check's have gone.</summary>
    [Fact]
    public void TheBuildsAnswerHoldsWhenTheChecksRowsHaveGone()
    {
        WebsiteCheckCourse.Write(Path.Combine(_made.CourseFolder, "Rocks.md"), "Rocks");
        WebsiteCheckCourse.Write(SectionProblemsRecord.PathFor(_made.Builds, "MPM2D", 1), SectionProblemsContractTests.RecordJson);
        WriteACheck("Rocks");
        SectionProblems.Reload(_made.Folder, _made.Course);
        var rows = SectionProblems.Record(_made.Folder, "MPM2D", 1)!.Rows;
        Assert.Equal("check", rows[^1].From);
        Assert.True(rows.Count > 1 && rows[0].From != "check");
        Assert.True(SectionProblems.UnansweredCount(_made.Folder, "MPM2D", 1) > 0);

        SectionProblems.Answer(SectionProblemsRules.AnsweredDismiss, _made.Folder, "MPM2D", 1);
        Assert.Equal(0, SectionProblems.UnansweredCount(_made.Folder, "MPM2D", 1));
        WriteACheck();
        SectionProblems.Reload(_made.Folder, _made.Course);
        Assert.Equal(0, SectionProblems.UnansweredCount(_made.Folder, "MPM2D", 1));
    }
}
