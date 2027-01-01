using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// A whole check from its first page to its record (#1233), with a website and
/// a browser that the test answers for. The mac's twins are in
/// <c>WebsiteCheckPageTests</c>, with real pages; here those are
/// <see cref="WebsiteCheckPageTests"/>'.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class WebsiteCheckRunTests
{
    private static readonly WebsiteCheckItem PictureGone = new("picture", 1, "broken");

    /// <summary>Begins the check on a thread of its own, as the app does on the window's, and waits for its end.</summary>
    private static async Task<WebsiteCheckEnding?> Ending(WebsiteCheckRun run, WebsiteCheckRun.Request request, WebsiteCheckRun.Tools tools,
                                                          Action<WebsiteCheckRun>? whileItRuns = null)
    {
        using var window = new OneThreadContext();
        return await window.Start(async () =>
        {
            bool hasEnded = false;
            if (whileItRuns is not null)
                run.Changed += () => { if (run.Now is WebsiteCheckRun.State.Checking) whileItRuns(run); };
            run.Start(request, tools, () => hasEnded = true);
            Assert.True(run.IsRunning);
            await run.Work;
            var ending = (run.Now as WebsiteCheckRun.State.Ended)?.Ending;
            Assert.Equal(ending is not null, hasEnded);
            return ending;
        }).WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static WebsiteCheckCourse ACourse(params (string Place, string Body)[] pages)
    {
        var course = new WebsiteCheckCourse(pages);
        course.Deployed(WebsiteCheckCourse.Deploy, 1, pages.Select(page => page.Place).ToArray());
        return course;
    }

    [Fact]
    public async Task ACheckWritesItsRowsAndCountsItsPages()
    {
        using var course = ACourse(("Unit 1/Rocks", WebsiteCheckCourse.Diagram), ("Unit 1/Minerals", WebsiteCheckCourse.Diagram), ("Unit 1/Words", "<p>Nothing that runs</p>"));
        course.Build(1, ("Unit 1/Rocks", WebsiteCheckCourse.Diagram), ("Unit 1/Minerals", WebsiteCheckCourse.Diagram),
                     ("Unit 1/Words", "<p>Nothing that runs</p>"), ("Hidden", WebsiteCheckCourse.Diagram));   // built, and not deployed
        var website = new WebsiteCheckStandIn();
        website.Says = (place, _) => place == "Unit 1/Minerals" ? WebsiteCheckContractTests.Page(place, PictureGone)
            : WebsiteCheckContractTests.Page(place, new WebsiteCheckItem("diagram", 1, "ok"));
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(await Ending(new WebsiteCheckRun(), course.Request(), website.Tools()));
        Assert.Equal((2, 0), (ended.Checked, ended.NotChecked));
        Assert.Equal(new[] { "pictureMissingOnTheWebsite|Unit 1/Minerals|1" }, ended.ProblemIds);
        // Each page once, and the one with something broken a second time.
        Assert.Equal(new[] { "Unit 1/Minerals", "Unit 1/Minerals", "Unit 1/Rocks" }, website.Opened.Order(StringComparer.Ordinal));

        var record = WebsiteCheckRecord.Read(course.RecordPath())!;
        Assert.Equal(WebsiteCheckCourse.Deploy, record.Deploy);
        var row = Assert.Single(record.Rows);
        Assert.Equal(("check", "“Unit 1/Minerals”, picture 1: it is missing from the website."), (row.From, row.Item));
        // The fields the contract names, and no more.
        var written = JsonNode.Parse(File.ReadAllText(course.RecordPath()))!.AsObject();
        Assert.Equal(new[] { "checkedAt", "course", "deploy", "pagesChecked", "pagesNotChecked", "rows", "section", "version" }, written.Select(pair => pair.Key).Order());
        string fields = WebsiteCheckContractTests.Section["record"]!["fields"]!.ToString();
        foreach (var (key, _) in written) Assert.Contains(key, fields);
    }

    [Fact]
    public async Task WhatIsBrokenOnceAndWorksTheNextTimeIsNoProblem()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var website = new WebsiteCheckStandIn { Says = (place, tries) => WebsiteCheckContractTests.Page(place, PictureGone with { State = tries == 0 ? "broken" : "ok" }) };
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(await Ending(new WebsiteCheckRun(), course.Request(), website.Tools()));
        Assert.Equal((1, 0, 0), (ended.Checked, ended.NotChecked, ended.Problems));
        Assert.Empty(WebsiteCheckRecord.Read(course.RecordPath())!.Rows);
    }

    [Fact]
    public async Task APageThatRunsOutOfTimeIsNoProblem()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var website = new WebsiteCheckStandIn { Says = (place, _) => WebsiteCheckContractTests.Page(place, PictureGone with { State = "wait" }) };
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(await Ending(new WebsiteCheckRun(), course.Request(), website.Tools()));
        Assert.Equal((0, 1, 0), (ended.Checked, ended.NotChecked, ended.Problems));
    }

    /// <summary>A computer where no hidden page opens says so, and calls nothing broken.</summary>
    [Fact]
    public async Task WithNoBrowserEveryPageCouldNotBeChecked()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(
            await Ending(new WebsiteCheckRun(), course.Request(), new WebsiteCheckStandIn { HasABrowser = false }.Tools()));
        Assert.Equal((0, 1, 0), (ended.Checked, ended.NotChecked, ended.Problems));
    }

    /// <summary>The page before this deploy, whose picture is missing, is never judged: at the limit the page could not be checked.</summary>
    [Fact]
    public async Task TheVersionBeforeTheDeployIsNeverJudged()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var website = new WebsiteCheckStandIn { Says = (place, _) => WebsiteCheckContractTests.Page(place, PictureGone) };
        website.Serves.Enqueue(WebsiteCheckCourse.Html("<p>The version before</p>"));
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(
            await Ending(new WebsiteCheckRun(), course.Request(WebsiteCheckReason.Deploy), website.Tools(seconds: 0.1)));
        Assert.Equal((0, 1, 0), (ended.Checked, ended.NotChecked, ended.Problems));
        Assert.Empty(website.Opened);
        Assert.True(website.Asked > 1, "it was asked for once and not again");
    }

    /// <summary>Nor when the teacher asks for the check, in the ten minutes after a deploy to GitHub Pages (ruling 318.5): the page could not be checked.</summary>
    [Fact]
    public async Task TheOldVersionGitHubShowsIsNeverJudged()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        string deploy = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture) + "-" + Plantoir.Core.Undo.UndoWebsite.GitHub;
        course.Deployed(deploy, 1, "Rocks");
        var website = new WebsiteCheckStandIn { Says = (place, _) => WebsiteCheckContractTests.Page(place, PictureGone) };
        website.Serves.Enqueue(WebsiteCheckCourse.Html("<p>The version before</p>"));
        var request = course.Request(WebsiteCheckReason.Command) with { Website = new WebsiteCheckPlan.Website(deploy, course.Website.Address) };
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(await Ending(new WebsiteCheckRun(), request, website.Tools(seconds: 0.1)));
        Assert.Equal((0, 1, 0), (ended.Checked, ended.NotChecked, ended.Problems));
        Assert.Empty(website.Opened);
    }

    [Fact]
    public async Task APageIsJudgedOnceItsNewVersionIsServed()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var website = new WebsiteCheckStandIn();
        website.Serves.Enqueue(WebsiteCheckCourse.Html("<p>The version before</p>"));
        website.Serves.Enqueue(null);
        website.Serves.Enqueue(WebsiteCheckCourse.Html(WebsiteCheckCourse.Diagram));
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(await Ending(new WebsiteCheckRun(), course.Request(WebsiteCheckReason.Deploy), website.Tools()));
        Assert.Equal((1, 0, 3), (ended.Checked, ended.NotChecked, website.Asked));
    }

    [Fact]
    public async Task WithNoConnectionTheWebsiteCouldNotBeReachedAndNothingIsWritten()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var website = new WebsiteCheckStandIn { IsConnected = false };
        Assert.IsType<WebsiteCheckEnding.NotReached>(await Ending(new WebsiteCheckRun(), course.Request(), website.Tools()));
        Assert.Empty(website.Opened);
        Assert.False(File.Exists(course.RecordPath()));
    }

    /// <summary>Cancel stops the check at once, and the Problems tab keeps what it had.</summary>
    [Fact]
    public async Task CancelWritesNothing()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        const string kept = """{"version": 1, "deploy": "before", "rows": []}""";
        File.WriteAllText(course.RecordPath(), kept);
        var website = new WebsiteCheckStandIn { NeverAnswers = true };
        Assert.IsType<WebsiteCheckEnding.Cancelled>(await Ending(new WebsiteCheckRun(), course.Request(), website.Tools(), run => run.Cancel()));
        Assert.Equal(kept, File.ReadAllText(course.RecordPath()));
    }

    /// <summary>A new deploy takes the check away with nothing said and nothing written.</summary>
    [Fact]
    public async Task ADeployTakesTheCheckAway()
    {
        using var course = ACourse(("Rocks", WebsiteCheckCourse.Diagram));
        var run = new WebsiteCheckRun();
        Assert.Null(await Ending(run, course.Request(), new WebsiteCheckStandIn { NeverAnswers = true }.Tools(), one => one.StopForADeploy()));
        Assert.IsType<WebsiteCheckRun.State.Idle>(run.Now);
        Assert.False(File.Exists(course.RecordPath()));
    }

    [Fact]
    public async Task ItSaysWhichPageItIsOnAndDoneClearsTheEnding()
    {
        using var course = ACourse(("A", WebsiteCheckCourse.Diagram), ("B", WebsiteCheckCourse.Diagram), ("C", WebsiteCheckCourse.Diagram), ("D", WebsiteCheckCourse.Diagram));
        var said = new List<string>();
        var run = new WebsiteCheckRun();
        await Ending(run, course.Request(), new WebsiteCheckStandIn().Tools(),
                     one => { if (one.Now is WebsiteCheckRun.State.Checking now) said.Add($"{now.Page} of {now.Count}"); });
        Assert.Equal(new[] { "1 of 4", "2 of 4", "3 of 4", "4 of 4" }, said);
        run.ClearTheEnding();
        Assert.IsType<WebsiteCheckRun.State.Idle>(run.Now);
    }

    /// <summary>A website with nothing that runs is checked without a connection, and says so.</summary>
    [Fact]
    public async Task AWebsiteWithNothingThatRunsHasNothingToCheck()
    {
        using var course = ACourse(("Words", "<p>Area</p>"));
        var ended = Assert.IsType<WebsiteCheckEnding.Finished>(
            await Ending(new WebsiteCheckRun(), course.Request(), new WebsiteCheckStandIn { IsConnected = false }.Tools()));
        Assert.Equal(new[] { WebsiteCheckWording.NothingToCheck }, WebsiteCheckWording.Summary(ended.Checked, ended.Problems, ended.NotChecked));
    }

    /// <summary>
    /// No two tries ever have one browser profile between them: each clears its
    /// own as it begins and deletes it as it ends, and a deleted one's name is
    /// refused for as long as the browser runs.
    /// </summary>
    [Fact]
    public void EachCheckHasAProfileToItself()
    {
        var names = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 200, _ => names.Add(WebsiteCheckProfiles.Take()));
        Assert.Equal(200, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // WebView2's own rule for a profile's name.
        Assert.All(names, name => Assert.Matches("^website-check-[0-9]{1,10}$", name));
    }

    /// <summary>Only WebView2's own "it is still being deleted" (ERROR_DELETE_PENDING, 303) passes a name over; any other failure ends the try.</summary>
    [Fact]
    public void ANameStillBeingDeletedIsToldFromEveryOtherFailure()
    {
        static Exception Refusal(int hresult) => new System.Runtime.InteropServices.COMException("refused", hresult);
        Assert.True(WebsiteCheckProfiles.IsStillBeingDeleted(Refusal(unchecked((int)(0x80070000u | 303u)))));
        Assert.False(WebsiteCheckProfiles.IsStillBeingDeleted(Refusal(unchecked((int)0x80004005u))));
        Assert.False(WebsiteCheckProfiles.IsStillBeingDeleted(new OperationCanceledException()));
    }
}
