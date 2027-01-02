using System.Globalization;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #921 and #924 (the mac's #696): the words about the teacher's deploy
/// tokens, which of them an answer shows, the reading of an end date and the
/// date the app keeps, walked off <c>contracts/shared-rules.json</c> →
/// <c>deployTokens</c>. The mac's <c>DeployTokenTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public class DeployTokenWordingContractTests : IDisposable
{
    private readonly string _trailPath = Path.Combine(Path.GetTempPath(), $"plantoir-trail-tokens-{Guid.NewGuid():N}.txt");
    private readonly string _settingsPath = Path.Combine(Path.GetTempPath(), $"plantoir-settings-tokens-{Guid.NewGuid():N}.json");
    private readonly string? _overrideBefore = AppSettings.PathOverride;

    public DeployTokenWordingContractTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(_trailPath);
        AppSettings.PathOverride = _settingsPath;
    }

    public void Dispose()
    {
        AppSettings.PathOverride = _overrideBefore;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { File.Delete(_trailPath); } catch { }
        try { File.Delete(_settingsPath); } catch { }
    }

    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-CA");
    private static JsonNode Tokens => ContractLoader.LoadJson("shared-rules.json")["deployTokens"]!;
    private static string ContractWord(string key) => (string)Tokens["words"]![key]!;
    private static DeployTokenDestination Destination(JsonNode row) =>
        (string)row["destination"]! switch
        {
            "cloudflare" => DeployTokenDestination.Cloudflare,
            "github" => DeployTokenDestination.GitHub,
            "netlify" => DeployTokenDestination.Netlify,
            var other => throw new InvalidOperationException($"the contract names no such destination: {other}"),
        };
    private static DateTimeOffset Moment(JsonNode row) => DateTimeOffset.Parse((string)row["now"]!, CultureInfo.InvariantCulture);
    private static TimeZoneInfo Zone(JsonNode row) => TimeZoneInfo.FindSystemTimeZoneById((string)row["timeZone"]!);
    private static DeployTokenAnswer Save(string answer, string? problem) => new(false, answer, null, problem, Array.Empty<string>(), Array.Empty<string>());
    private string[] TrailLines() => File.Exists(_trailPath) ? File.ReadAllLines(_trailPath).Where(line => line.Length > 0).ToArray() : Array.Empty<string>();

    [Fact]
    public void EveryWordAndTrailLineIsTheContracts()
    {
        foreach (var (contract, ours) in new[]
        {
            (Tokens["words"]!.AsObject(), DeployTokenWording.EveryKey),
            (Tokens["trail"]!["lines"]!.AsObject(), DeployTokenWording.TrailLines),
        })
        {
            Assert.Equal(contract.Select(pair => pair.Key).OrderBy(k => k, StringComparer.Ordinal), ours.Keys.OrderBy(k => k, StringComparer.Ordinal));
            foreach (var (key, sentence) in contract)
            {
                Assert.True((string)sentence! == ours[key], $"{key}: the contract says \"{sentence}\", the app \"{ours[key]}\"");
            }
        }
        Assert.Equal((string)Tokens["placeholders"]!["passwordStore"]!["windows"]!, DeployTokenWording.PasswordStoreOnWindows);
        Assert.Equal((string)Tokens["placeholders"]!["deployingSettings"]!["windows"]!, DeployingSettings.Place);
        Assert.Equal((int)Tokens["endDate"]!["warningDays"]!, DeployTokenEndDate.WarningDays);
    }

    /// <summary>shownFor: exactly one of the token's line, the sentence under the box, and the question.</summary>
    [Fact]
    public void EveryAnswerShowsTheContractsWords()
    {
        int seen = 0;
        foreach (JsonNode? row in Tokens["shownFor"]!["cases"]!.AsArray())
        {
            seen++;
            string name = (string)row!["name"]!;
            var destination = Destination(row);
            bool isStatus = (string)row["action"]! == "status";
            string[] places = Enumerable.Range(1, (int?)row["places"] ?? 1).Select(number => $"ICS3U/{number}").ToArray();
            var answer = new DeployTokenAnswer(isStatus, (string)row["answer"]!, (string?)row["endsOn"], (string?)row["problem"],
                                               places, places);
            JsonNode expect = row["expect"]!;
            string date = DeployTokenEndDate.Reading(answer.EndsOn, Moment(row), Zone(row)).LocalDate is { } day ? DeployTokenWording.ShownDate(day, English) : "";
            string Wanted(string key) => DeployTokenWording.Filled(ContractWord(key), ("service", DeployTokenAnswer.ServiceName(destination)), ("date", date), ("count", places.Length.ToString()));
            if (isStatus)
            {
                string said = DeployTokenWording.StatusLine(answer, destination, Moment(row), Zone(row), English);
                Assert.True(said == Wanted((string)expect["status"]!), $"{name}: said \"{said}\"");
                Assert.DoesNotContain("{", said);
                continue;
            }
            string? sheet = DeployTokenWording.SheetProblem(answer, destination);
            string? question = DeployTokenWording.QuestionFor(answer, destination)?.Title;
            Assert.True(sheet == (expect["sheet"] is { } key ? Wanted((string)key!) : null), $"{name}: under the box, \"{sheet}\"");
            Assert.True(question == (expect["question"] is { } title ? Wanted((string)title!) : null), $"{name}: the question is \"{question}\"");
            Assert.DoesNotContain("{", (sheet ?? "") + question);
        }
        Assert.True(seen >= 40, $"only {seen} cases");
        Assert.Null(DeployTokenWording.SheetProblem(DeployTokenAnswer.NotAnswered with { Saved = true, Answer = "accepted" }, DeployTokenDestination.Netlify));
    }

    [Fact]
    public void OnlyAnAnswerAboutTheTokenMarksTheBox()
    {
        foreach (string problem in new[] { "tokenEmpty", "tokenHasSpaces", "tokenNotPlainText", "tokenRefused", "tokenExpired", "tokenDisabled", "tokenCannotUseAccount", "tokenCannotDoThis" })
            Assert.True(DeployTokenWording.RefusesTheToken(Save("refused", problem)), problem);
        foreach (string? problem in new[] { "tokenCannotReachSites", "sitesNotChecked", "couldNotSave", "accountNotValid", null })
            Assert.False(DeployTokenWording.RefusesTheToken(Save("unheard", problem)), problem);
        Assert.False(DeployTokenWording.RefusesTheToken(Save("refused", "tokenRefused") with { Saved = true }));
    }

    [Fact]
    public void TheQuestionsNameTheWebsitesAndTheirButtons()
    {
        var two = DeployTokenWording.UnreachableQuestion(new[] { "ICS3U/2", "MPM2D/plans-2026" }, DeployTokenDestination.Netlify);
        Assert.Equal(ContractWord("unreachableTitle").Replace("{count}", "2"), two.Title);
        Assert.Equal(new FactsQuestionRow(ContractWord("websitesLabel"), "ICS3U section 2\nMPM2D unit plans for 2026"), two.Rows[0]);
        Assert.Equal((ContractWord("useNewToken"), ContractWord("cancelButton"), (string?)null), (two.Action, two.Cancel, two.OtherAction));

        var notChecked = DeployTokenWording.SitesNotCheckedQuestion(new[] { "ICS3U/2" }, DeployTokenDestination.Cloudflare);
        Assert.Equal(new FactsQuestionRow(ContractWord("websiteLabel"), "ICS3U section 2"), notChecked.Rows[0]);
        Assert.Equal((ContractWord("tryAgainButton"), ContractWord("cancelButton"), ContractWord("useNewToken")), (notChecked.Action, notChecked.Cancel, notChecked.OtherAction));

        var remove = DeployTokenWording.RemoveQuestion(DeployTokenDestination.Cloudflare);
        Assert.Equal(ContractWord("removeTitle").Replace("{service}", "Cloudflare"), remove.Title);
        Assert.Equal(new FactsQuestionRow(ContractWord("removeScheduledLabel"), ContractWord("removeScheduledValue")), Assert.Single(remove.Rows));
        Assert.Equal("a/b/c", DeployTokenWording.Place("a/b/c"));
    }

    /// <summary>Ruling 321.2: every row of the two questions about the class websites, for each service (<c>questionRows</c>).</summary>
    [Fact]
    public void TheQuestionsSayTheContractsWordsForEachService()
    {
        int seen = 0;
        foreach (JsonNode? row in Tokens["questionRows"]!["cases"]!.AsArray())
        {
            seen++;
            string name = (string)row!["name"]!;
            DeployTokenDestination destination = (string)row["destination"]! switch
            {
                "github" => DeployTokenDestination.GitHub,
                "cloudflare" => DeployTokenDestination.Cloudflare,
                _ => DeployTokenDestination.Netlify,
            };
            string[] places = row["places"]!.AsArray().Select(place => (string)place!).ToArray();
            string? account = (string?)row["recordedAccount"];
            var answer = new DeployTokenAnswer(false, "accepted", null, (string)row["problem"]!, places, places);
            FactsQuestion? question = DeployTokenWording.QuestionFor(answer, destination, account);
            Assert.NotNull(question);
            string Wanted(string key) => DeployTokenWording.Filled(ContractWord(key), ("service", DeployTokenAnswer.ServiceName(destination)),
                ("count", places.Length.ToString(CultureInfo.InvariantCulture)), ("account", account ?? ""));
            JsonNode expect = row["expect"]!;
            string namedPlaces = string.Join("\n", places.Select(DeployTokenWording.Place));
            FactsQuestionRow[] rows = expect["rows"]!.AsArray().Select(wanted => new FactsQuestionRow(
                ContractWord((string)wanted![0]!), (string)wanted[1]! == "{places}" ? namedPlaces : Wanted((string)wanted[1]!))).ToArray();
            Assert.True(question.Title == Wanted((string)expect["title"]!), $"{name}: the title is \"{question.Title}\"");
            Assert.True(question.Message == Wanted((string)expect["message"]!), $"{name}: the message is \"{question.Message}\"");
            Assert.Equal(rows, question.Rows);
        }
        Assert.True(seen > 0, "no cases");
    }

    [Fact]
    public void AnEndDateIsReadAsTheContractSays()
    {
        foreach (JsonNode? row in Tokens["endDate"]!["cases"]!.AsArray())
        {
            string name = (string)row!["name"]!;
            var read = DeployTokenEndDate.Reading((string?)row["endsOn"], Moment(row), Zone(row));
            JsonNode expect = row["expect"]!;
            Assert.True(string.Equals((string)expect["state"]!, read.State.ToString(), StringComparison.OrdinalIgnoreCase), $"{name}: {read.State}");
            Assert.True((string?)expect["localDate"] == read.LocalDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), $"{name}: {read.LocalDate}");
            Assert.True((int?)expect["daysLeft"] == read.DaysLeft, $"{name}: {read.DaysLeft} days left");
        }
        foreach (JsonNode? row in Tokens["endDate"]!["reading"]!["cases"]!.AsArray())
        {
            // What the launcher reads, the app can read back.
            if ((string?)row!["expect"]!["endsOn"] is { } endsOn) Assert.NotNull(DeployTokenEndDate.InstantFrom(endsOn));
        }
    }

    [Fact]
    public void TheDeployScreenWarnsOnlyForADateThatIsNearOrPast()
    {
        var toronto = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
        string? Warning(string kept, string now) => DeployTokenWording.DeployScreenWarning(DeployTokenDestination.Cloudflare, kept, DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), toronto, English);
        const string ends = "2027-07-01T00:00:00Z";
        Assert.Null(Warning(ends, "2027-05-31T16:00:00Z"));
        Assert.Equal("The Cloudflare token ends on 30 June 2027. Make a new one and change it in File ▸ Settings ▸ Deploying before then.", Warning(ends, "2027-06-01T16:00:00Z"));
        Assert.Equal("The Cloudflare token ended on 30 June 2027, so deploys to Cloudflare will stop. Change it in File ▸ Settings ▸ Deploying.", Warning(ends, "2027-07-01T00:00:00Z"));
        Assert.Null(Warning("", "2027-07-01T00:00:00Z"));
    }

    /// <summary>#1275: each service's own date, only for a course that deploys there, and not beside that service's own banner.</summary>
    [Fact]
    public void TheDeployScreenWarnsAboutEachServiceTheCourseUses()
    {
        var settings = new AppSettings { CloudflareTokenEndsOn = "2027-07-01T00:00:00Z", GitHubTokenEndsOn = "2027-06-20T12:00:00Z" };
        var now = DateTimeOffset.Parse("2027-06-10T16:00:00Z", CultureInfo.InvariantCulture);
        string? Warnings(DeployTokenDestination? asked, params string[] types) =>
            DeployTokenWording.DeployScreenWarnings(types, asked, settings, now, TimeZoneInfo.Utc, English);
        const string gitHubs = "The GitHub token ends on 20 June 2027. Make a new one and change it in File ▸ Settings ▸ Deploying before then.";
        Assert.Equal(gitHubs, Warnings(null, "github_pages"));
        Assert.Null(Warnings(null, "netlify", "local_folder"));
        Assert.Null(Warnings(DeployTokenDestination.GitHub, "github_pages"));
        Assert.Equal(gitHubs, Warnings(DeployTokenDestination.Cloudflare, "cloudflare_pages", "github_pages"));
        Assert.EndsWith("\n\n" + gitHubs, Warnings(null, "github_pages", "cloudflare_pages"));
    }

    /// <summary>#1275: GitHub's date is kept beside Cloudflare's, never over it.</summary>
    [Fact]
    public void GitHubsDateIsKeptOnItsOwn()
    {
        var settings = new AppSettings { CloudflareTokenEndsOn = "2027-07-01T00:00:00Z" };
        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.GitHub, "2027-07-31T04:00:00Z", false), DeployTokenEndSource.Settings, settings);
        Assert.Equal("2027-07-31T04:00:00Z", AppSettings.Load(_settingsPath).GitHubTokenEndsOn);
        Assert.Equal("2027-07-01T00:00:00Z", AppSettings.Load(_settingsPath).CloudflareTokenEndsOn);
        Assert.EndsWith("The GitHub token's end date is now 2027-07-31T04:00:00Z, as Settings ▸ Deploying read it", Assert.Single(TrailLines()));
        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.GitHub, null, true), DeployTokenEndSource.Deploy, settings);
        Assert.Equal("", AppSettings.Load(_settingsPath).GitHubTokenEndsOn);
        Assert.Equal("2027-07-01T00:00:00Z", AppSettings.Load(_settingsPath).CloudflareTokenEndsOn);
    }

    [Fact]
    public void TheMarkerIsReadInItsExactShape()
    {
        Assert.Equal((string)Tokens["endDate"]!["marker"]!["prefix"]!, DeployTokenEndReport.MarkerPrefix);
        foreach (JsonNode? row in Tokens["endDate"]!["marker"]!["cases"]!.AsArray())
        {
            string line = (string)row!["line"]!;
            var said = DeployTokenEndReport.SaidIn(line);
            if (row["expect"] is not { } expect) { Assert.True(said is null, line); continue; }
            var named = (string?)expect["service"] == "github" ? DeployTokenDestination.GitHub : DeployTokenDestination.Cloudflare;
            Assert.Equal(new DeployTokenEndReport(named, (string?)expect["endsOn"], (bool?)expect["cleared"] ?? false), said);
            Assert.True(TranscriptBuilder.IsMachineLine(line), line);
        }
        Assert.Null(DeployTokenEndReport.SaidIn("Deploying to Cloudflare"));
    }

    /// <summary>One trail line when the kept date changes, none when it does not, and none for a token that was cleared.</summary>
    [Fact]
    public void TheKeptDateIsStoredAndIsOnTheTrailOnlyWhenItChanges()
    {
        var settings = new AppSettings();
        var date = new DeployTokenEndReport(DeployTokenDestination.Cloudflare, "2027-07-01T00:00:00Z", false);
        DeployTokenEndReport.Keep(date, DeployTokenEndSource.Deploy, settings);
        DeployTokenEndReport.Keep(date, DeployTokenEndSource.Settings, settings);
        Assert.Equal("2027-07-01T00:00:00Z", AppSettings.Load(_settingsPath).CloudflareTokenEndsOn);
        Assert.EndsWith("The Cloudflare token's end date is now 2027-07-01T00:00:00Z, as a deploy read it", Assert.Single(TrailLines()));

        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.Cloudflare, null, true), DeployTokenEndSource.Deploy, settings);
        Assert.Equal("", AppSettings.Load(_settingsPath).CloudflareTokenEndsOn);
        Assert.Single(TrailLines());

        settings.CloudflareTokenEndReadAt = null;   // nothing newer is known
        DeployTokenEndReport.Keep(date, DeployTokenEndSource.ScheduledDeploy, settings, new DateTime(2026, 3, 4, 5, 6, 7));
        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.Cloudflare, null, false), DeployTokenEndSource.Settings, settings);
        Assert.Equal(3, TrailLines().Length);
        Assert.StartsWith("2026-03-04 05:06:07", TrailLines()[1]);
        Assert.EndsWith("The Cloudflare token has no end date, as Settings ▸ Deploying read it", TrailLines()[2]);
    }

    /// <summary>
    /// A deploy in the night cleared a refused token; the teacher added a new
    /// one in Settings, and only then opened the section that reads the record.
    /// </summary>
    [Theory]
    [InlineData(-60, "2027-07-01T00:00:00Z")]
    [InlineData(60, "")]
    public void ANightsRecordNeverTakesAwayANewerTokensDate(int minutes, string kept)
    {
        var settings = new AppSettings();
        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.Cloudflare, "2027-07-01T00:00:00Z", false), DeployTokenEndSource.Settings, settings);
        DeployTokenEndReport.Keep(new DeployTokenEndReport(DeployTokenDestination.Cloudflare, null, true), DeployTokenEndSource.ScheduledDeploy, AppSettings.Load(_settingsPath), DateTime.Now.AddMinutes(minutes));
        Assert.Equal(kept, AppSettings.Load(_settingsPath).CloudflareTokenEndsOn);
    }

    /// <summary>Both of the app's readers keep it: the console of a deploy it runs, and the record of one that ran by itself.</summary>
    [Fact]
    public async Task ADeployAndAScheduledDeployBothTeachTheAppTheDate()
    {
        AppSettings before = AppSettings.Current;
        string records = Path.Combine(Path.GetTempPath(), "plantoir-token-records-" + Guid.NewGuid().ToString("N"));
        try
        {
            AppSettings.Current = new AppSettings();
            // The runner posts to its window's thread, so what was posted is
            // waited for: the test's own thread is not that one.
            using var window = new OneThreadContext();
            var runner = new ScriptRunner(window);
            runner.ReceiveOutput("Deploying.\nPLANTOIR_TOKEN_ENDS: cloudflare 2027-");
            runner.ReceiveOutput("07-01T00:00:00Z\nDone.\n");
            await window.Start(() => Task.FromResult(true));
            Assert.Equal("2027-07-01T00:00:00Z", AppSettings.Current.CloudflareTokenEndsOn);

            Directory.CreateDirectory(records);
            File.WriteAllText(ScheduledPublishOutcome.RecordPath(records, "ICS3U", 1, null), "PLANTOIR_TOKEN_ENDS: cloudflare 2028-01-31T00:00:00Z\n");
            Assert.Empty(ScheduledHealthFindings.TakeFrom(records, "ICS3U", 1));
            Assert.Equal("2028-01-31T00:00:00Z", AppSettings.Current.CloudflareTokenEndsOn);
            Assert.EndsWith("as a scheduled deploy read it", TrailLines()[^1]);
        }
        finally
        {
            AppSettings.Current = before;
            try { Directory.Delete(records, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TheLaunchersLineIsFoundAmongWhatElseItPrinted()
    {
        var read = DeployTokenAnswer.Parse("{\"note\":1}\r\nsomething\r\n{\"saved\":false,\"answer\":\"accepted\",\"endsOn\":null,\"problem\":\"tokenCannotReachSites\",\"unreachable\":[\"\\u00c9TS/1\"],\"unchecked\":[]}\r\n");
        Assert.NotNull(read);
        Assert.Equal((false, "accepted", (string?)null, "tokenCannotReachSites"), (read!.Saved, read.Answer, read.EndsOn, read.Problem));
        Assert.Equal("ÉTS/1", Assert.Single(read.Unreachable));
        Assert.Empty(read.Unchecked);
        Assert.Null(DeployTokenAnswer.Parse("Missing value for --target\n"));
        Assert.Null(DeployTokenAnswer.Parse("{\"saved\":\"yes\",\"answer\":\"accepted\"}"));
    }
}
