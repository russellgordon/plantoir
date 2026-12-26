using System.Net;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Roll Over's Cloudflare row (#723, ruling 244.2): there only when Cloudflare
/// has answered with enough websites and the rollover makes a new one there,
/// and never waited for. The cases are <c>shared-rules.json</c> →
/// <c>fullCloudflareAccount.rollOverRow</c>. No test here asks Cloudflare.
/// </summary>
public sealed class RollOverCloudflareRowTests
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Token = "tok-CLOUDFLARE-2b8e41";

    private readonly StandInHttpHost _http = new();
    private readonly Dictionary<string, string> _credentials = new(StringComparer.Ordinal)
    {
        [UndoWebsiteSecrets.CloudflareTokenTarget] = Token,
        [UndoWebsiteSecrets.CloudflareAccountTarget] = "acct-1",
    };

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["fullCloudflareAccount"]!["rollOverRow"]!;

    // ---- Functions -------------------------------------------------------------------

    private UndoWebsiteHostOverHttps Host(TimeSpan? limit = null) =>
        new(() => "", new UndoWebsiteSecrets(target => _credentials.TryGetValue(target, out string? secret) ? secret : null),
            new HttpClient(_http) { Timeout = Timeout.InfiniteTimeSpan }, limit);

    private static Course ACourse(string primary, params string[] additional)
    {
        var targets = new JsonArray();
        foreach (string type in additional) targets.Add(new JsonObject { ["type"] = type });
        var settings = new JsonObject { ["course_code"] = "ICS3U", ["deploy_target"] = primary, ["additional_deploy_targets"] = targets };
        return new Course("ICS3U", "unused", CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(settings.ToJsonString())));
    }

    /// <summary>A count the test gives when it likes, and how often it was asked for.</summary>
    private sealed class ACount : ICloudflareWebsiteCount
    {
        internal TaskCompletionSource<int?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Asked;

        public Task<int?> HowManyAsync()
        {
            Interlocked.Increment(ref Asked);
            return Answer.Task;
        }
    }

    // ---- The row ---------------------------------------------------------------------

    /// <summary>Every case of <c>rollOverRow.cases</c>, through the asking as the dialog does it. MUST FAIL with 89 shown, or 90 not.</summary>
    [Fact]
    public async Task TheRowIsTheContracts()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"only {cases.Count} cases read");
        foreach (JsonNode? one in cases)
        {
            int? websites = one!["websites"] is { } number ? (int)number : null;
            bool isNew = (bool)one["startsANewWebsite"]!, toCloudflare = (bool)one["deploysToCloudflare"]!;
            var count = new ACount();
            count.Answer.SetResult(websites);
            var asking = new RollOverCloudflareRow(ACourse(toCloudflare ? "cloudflare_pages" : "netlify"), count);
            RollOverLastStep.Row? row = await asking.RowFor(isNew ? "new" : "same");

            RollOverLastStep.Row? expected = !(bool)one["shown"]! ? null
                : new(Rule["label"]!.ToString(), Rule["value"]!.ToString().Replace("{websites}", websites!.Value.ToString()));
            Assert.True(expected == row, $"{one["why"]} {row}");
        }
        Assert.Equal((int)Rule["leastWebsites"]!, RollOverLastStep.LeastWebsites);
    }

    /// <summary>MUST FAIL with only the course's first destination looked at.</summary>
    [Fact]
    public async Task ACourseThatAlsoDeploysToCloudflareHasTheRow()
    {
        var count = new ACount();
        count.Answer.SetResult(96);
        Assert.NotNull(await new RollOverCloudflareRow(ACourse("netlify", "cloudflare_pages"), count).RowFor("new"));
    }

    /// <summary>
    /// A late row takes its height from the table, so the buttons stay where
    /// they are; the table keeps its fewest rows, and one shorter than that
    /// keeps its height. MUST FAIL with the table left as tall as it was.
    /// </summary>
    [Fact]
    public void ALateRowTakesItsHeightFromTheTable()
    {
        double fewest = PlanTableLayout.FewestRows * PlanTableLayout.RowPitch + 2 * PageTableLayout.TableBorder;
        Assert.Equal(300 - 46, PlanTableLayout.HeightOverALateRow(300, 46));
        Assert.Equal(fewest, PlanTableLayout.HeightOverALateRow(fewest + 10, 46));
        Assert.Equal(34, PlanTableLayout.HeightOverALateRow(34, 46));
        Assert.Equal(300, PlanTableLayout.HeightOverALateRow(300, 0));
    }

    /// <summary>Narrator is told of a late row, in the row's own words, and of no other. MUST FAIL with nothing raised.</summary>
    [Fact]
    public void NarratorIsToldOfALateRow()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SectionVerbDialog.cs"));
        int start = source.IndexOf("private async Task ShowCloudflaresRow(", StringComparison.Ordinal);
        Assert.True(start >= 0, "the dialog's method was not found");
        string method = source[start..source.IndexOf("/// <summary>", start, StringComparison.Ordinal)];
        int ifLate = method.LastIndexOf("if (isLate)", StringComparison.Ordinal);
        Assert.True(ifLate >= 0, "a late row is not told apart");
        Assert.Contains("RaiseNotificationEvent(", method[ifLate..]);
        Assert.Contains("AutomationProperties.GetName(value)", method[ifLate..]);
        Assert.DoesNotContain("RaiseNotificationEvent(", method[..ifLate]);
    }

    // ---- The asking --------------------------------------------------------------------

    /// <summary>
    /// Nothing waits for the count, it is asked for once however often the
    /// last step is shown, and the row comes with the answer. MUST FAIL with
    /// the count asked for at each showing.
    /// </summary>
    [Fact]
    public async Task TheRowComesWhenTheAnswerDoes()
    {
        var count = new ACount();
        var asking = new RollOverCloudflareRow(ACourse("cloudflare_pages"), count);
        Task<RollOverLastStep.Row?> first = asking.RowFor("new");
        Task<RollOverLastStep.Row?> again = asking.RowFor("new");
        Assert.False(first.IsCompleted);
        Assert.False(asking.HasItsAnswer);
        count.Answer.SetResult(96);
        Assert.NotNull(await first);
        Assert.Equal(await first, await again);
        Assert.Equal(1, count.Asked);
        // Known already: the step shows with it, not a moment later.
        Assert.True(asking.HasItsAnswer);
        Assert.True(asking.RowFor("new").IsCompleted);
    }

    /// <summary>MUST FAIL with Cloudflare asked for a course that does not deploy there.</summary>
    [Fact]
    public async Task ACourseThatDoesNotDeployToCloudflareAsksNothing()
    {
        var count = new ACount();
        count.Answer.SetResult(96);   // an asking that should not be is counted, not waited for
        Assert.Null(await new RollOverCloudflareRow(ACourse("netlify"), count).RowFor("new"));
        Assert.Equal(0, count.Asked);
    }

    // ---- The count ---------------------------------------------------------------------

    /// <summary>One GET of the account's list, with the deploy's own token. MUST FAIL with the listed websites counted, a page of them at most.</summary>
    [Fact]
    public async Task TheCountIsTheTotalInCloudflaresAnswer()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK,
            """{"success":true,"result":[{"name":"a"},{"name":"b"}],"result_info":{"page":1,"per_page":10,"count":2,"total_count":96}}""");
        Assert.Equal(96, await Host().HowManyAsync());
        var seen = Assert.Single(_http.Seen());
        Assert.Equal(("GET", "https://api.cloudflare.com/client/v4/accounts/acct-1/pages/projects", "Bearer " + Token, (string?)null), seen);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"success":true,"result":[{"name":"a"}]}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"result_info":{"count":10}}""")]
    [InlineData(HttpStatusCode.OK, """{"success":true,"result_info":{"total_count":"96"}}""")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.Forbidden, """{"success":false,"result_info":{"total_count":96}}""")]
    public async Task AnAnswerWithoutTheNumberIsNoCount(HttpStatusCode status, string body)
    {
        _http.Answer = StandInHttpHost.Gives(status, body);
        Assert.Null(await Host().HowManyAsync());
    }

    /// <summary>MUST FAIL with a failure thrown at Roll Over.</summary>
    [Fact]
    public async Task NoAnswerIsNoCount()
    {
        _http.Answer = (request, cancel) => throw new HttpRequestException("no route");
        Assert.Null(await Host().HowManyAsync());
        // A host that never answers is given up at the limit, not waited for.
        _http.Answer = async (request, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        Assert.Null(await Host(limit: TimeSpan.FromMilliseconds(50)).HowManyAsync());
    }

    [Theory]
    [InlineData(UndoWebsiteSecrets.CloudflareTokenTarget)]
    [InlineData(UndoWebsiteSecrets.CloudflareAccountTarget)]
    public async Task NoTokenOrNoAccountAsksNothing(string missing)
    {
        _credentials.Remove(missing);
        Assert.Null(await Host().HowManyAsync());
        Assert.Empty(_http.Seen());
    }
}
