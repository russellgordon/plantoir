using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #723, ruling 244.1: the websites the classes left behind at Roll Over, and
/// deleting one (<c>shared-rules.json</c> → <c>fullCloudflareAccount</c>).
/// Offered only when a class left it behind and no class deploys to it now;
/// its records removed only after Cloudflare says it is gone. No request
/// leaves a test: the real host runs over <see cref="StandInHttpHost"/>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class OldWebsitesTests : IDisposable
{
    // MARK: - Stored properties

    private const string Token = "tok-CLOUDFLARE-723";
    private const string Account = "acct-723";
    private const string OldName = "ics3u-s1-2024-quillfeather";
    private const string OtherName = "ics3u-s1-2025-quillfeather";
    private const string OldRecord = "section1.previous-2025-08-27_091000.json";
    private const string OldRecordAgain = "section1.previous-2024-08-27_091000.2.json";
    private const string OtherRecord = "section1.previous-2026-08-25_101500.json";
    private const string OwnRecord = "section1.json";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-old-websites-");
    private readonly StandInHttpHost _http = new();

    // MARK: - Computed properties

    private string TrailFile => Path.Combine(_root, "activity.txt");
    private string WorkingFolder => Path.Combine(_root, "working");
    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");
    private static JsonNode Full => Rules["fullCloudflareAccount"]!;

    // MARK: - Initializer

    public OldWebsitesTests() => ActivityTrail.SetCustomLogPathForTesting(TrailFile);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // MARK: - Helpers

    private static string Said(JsonNode node, string key) => node[key]!.GetValue<string>();

    private static string RecordPath(string workingFolder, string course, string record) =>
        Path.Combine(workingFolder, "courses", course, ".cloudflare_sites", record);

    private static void LayRecord(string workingFolder, string course, string record, string name, string? subdomain, bool reference = false)
    {
        string path = RecordPath(workingFolder, course, record);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string settings = Path.Combine(workingFolder, "courses", course, "course_config.json");
        if (!File.Exists(settings))
        {
            var config = new JsonObject { ["course_code"] = course };
            if (reference) config["kept_for_reference"] = true;
            File.WriteAllText(settings, config.ToJsonString());
        }
        var written = new JsonObject { ["name"] = name, ["id"] = "id-of-" + name, ["account_id"] = Account };
        if (subdomain is not null) written["subdomain"] = subdomain;
        File.WriteAllText(path, written.ToJsonString());
    }

    /// <summary>Two records of the website that is deleted, one of another old one, and the class's own.</summary>
    private OldWebsite LayAClassWithTwoOldWebsites()
    {
        LayRecord(WorkingFolder, "ICS3U", OwnRecord, "ics3u-s1-2026-quillfeather", null);
        LayRecord(WorkingFolder, "ICS3U", OldRecord, OldName, null);
        LayRecord(WorkingFolder, "ICS3U", OldRecordAgain, OldName, null);
        LayRecord(WorkingFolder, "ICS3U", OtherRecord, OtherName, null);
        return OldWebsites.In(WorkingFolder)[0];
    }

    private bool IsThere(string record) => File.Exists(RecordPath(WorkingFolder, "ICS3U", record));

    private void AssertEveryRecordIsThere()
    {
        foreach (string record in new[] { OwnRecord, OldRecord, OldRecordAgain, OtherRecord }) Assert.True(IsThere(record), record);
    }

    private UndoWebsiteHostOverHttps Host(string? token = Token, string? account = Account) =>
        new(() => account ?? "",
            new UndoWebsiteSecrets(target => target == UndoWebsiteSecrets.CloudflareTokenTarget ? token : null),
            new HttpClient(_http) { Timeout = Timeout.InfiniteTimeSpan });

    private string TrailLine() => Assert.Single(File.ReadAllLines(TrailFile));

    /// <summary>The contract's trail line, filled in.</summary>
    private static string ContractsLine(OldWebsite website, string ending)
    {
        JsonNode entry = Rules["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(one => one!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.OldWebsiteDeleted))!;
        string line = Said(entry, "line");
        const string choice = "{deleted | not deleted ({why})}";
        Assert.Contains(choice, line);
        return line.Replace(choice, ending).Replace("{course}", website.Course)
                   .Replace("{section}", website.Section.ToString()).Replace("{address}", website.Address);
    }

    // MARK: - The list

    [Fact]
    public void EveryCaseOfTheListIsAsTheContractSays()
    {
        JsonArray cases = Full["list"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        int number = 0;
        foreach (JsonNode? theCase in cases)
        {
            string folder = Path.Combine(_root, "case" + ++number);
            foreach (JsonNode? record in theCase!["records"]!.AsArray())
            {
                string course = Said(record!, "course");
                LayRecord(folder, course, Said(record!, "record"), Said(record!, "name"), record!["subdomain"]?.GetValue<string>(),
                          record["reference"]?.GetValue<bool>() == true);
            }
            var expected = new List<string>();
            foreach (JsonNode? row in theCase["rows"]!.AsArray()) expected.Add(string.Join(" | ", row!.AsArray().Select(cell => cell!.ToString())));
            var shown = new List<string>();
            foreach (OldWebsite website in OldWebsites.In(folder)) shown.Add($"{website.Class} | {website.Address} | {website.RolledOverDay}");
            Assert.True(expected.SequenceEqual(shown), $"{Said(theCase, "why")}\nexpected: {string.Join("; ", expected)}\nshown: {string.Join("; ", shown)}");
        }
    }

    /// <summary>
    /// A class of ANOTHER course deploys to the website: it is never offered,
    /// though that course has no settings to be read by.
    /// </summary>
    [Fact]
    public void AWebsiteAnotherCourseDeploysToIsNotOffered()
    {
        LayRecord(WorkingFolder, "AAA1O", OldRecord, OldName, null);
        Assert.Equal(OldName, Assert.Single(OldWebsites.In(WorkingFolder)).Name);

        string own = RecordPath(WorkingFolder, "ZZZ1O", OwnRecord);
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);
        File.WriteAllText(own, new JsonObject { ["name"] = OldName }.ToJsonString());
        Assert.Empty(OldWebsites.In(WorkingFolder));
    }

    [Fact]
    public void AWorkingFolderWithNoRecordsHasNoOldWebsites() =>
        Assert.Empty(OldWebsites.In(Path.Combine(_root, "nothing here")));

    /// <summary>The names Roll Over gives, first and taken, are the names the list reads.</summary>
    [Fact]
    public void TheNamesRollOverGivesAreRead()
    {
        LayRecord(WorkingFolder, "ICS3U", AssistWorkspace.ReleasedMarkerName(1, "2025-08-27_091000"), OldName, null);
        string taken = new AssistWorkspace.KeptNames().Choose(RecordPath(WorkingFolder, "ICS3U", OwnRecord), "2025-08-27_091000");
        LayRecord(WorkingFolder, "ICS3U", Path.GetFileName(taken), OtherName, null);
        Assert.Equal(new[] { OldName, OtherName }, OldWebsites.In(WorkingFolder).Select(website => website.Name).Order(StringComparer.Ordinal).ToArray());
    }

    // MARK: - The words

    [Fact]
    public void EveryWordIsTheContracts()
    {
        JsonNode message = Full["message"]!, list = Full["list"]!, columns = Full["list"]!["columns"]!, question = Full["confirmation"]!;
        Assert.Equal(Said(message, "title"), FullCloudflareAccountWording.MessageTitle);
        Assert.Equal(Said(message, "openCloudflareButton"), FullCloudflareAccountWording.OpenCloudflareButton);
        Assert.Equal(Said(message, "openCloudflareAddress"), FullCloudflareAccountWording.OpenCloudflareAddress);
        Assert.Equal(Said(message, "deleteAnOldWebsiteButton"), FullCloudflareAccountWording.DeleteAnOldWebsiteButton);
        Assert.Equal(Said(message, "doneButton"), FullCloudflareAccountWording.DoneButton);

        Assert.Equal(Said(list, "title"), FullCloudflareAccountWording.ListTitle);
        Assert.Equal(Said(list, "question"), FullCloudflareAccountWording.ListQuestion);
        Assert.Equal(Said(columns, "class"), FullCloudflareAccountWording.ClassColumn);
        Assert.Equal(Said(columns, "address"), FullCloudflareAccountWording.AddressColumn);
        Assert.Equal(Said(columns, "rolledOver"), FullCloudflareAccountWording.RolledOverColumn);
        Assert.Equal(Said(list, "classValue"), FullCloudflareAccountWording.ClassValue);
        Assert.Equal(Said(list, "cancelButton"), FullCloudflareAccountWording.CancelButton);
        Assert.Equal(Said(list, "deleteButton"), FullCloudflareAccountWording.DeleteButton);
        Assert.Equal(Said(list, "dateShown"), FullCloudflareAccountWording.DateShown);

        Assert.Equal(Said(question, "title"), FullCloudflareAccountWording.QuestionTitle);
        Assert.Equal(Said(question, "addressLabel"), FullCloudflareAccountWording.QuestionAddressLabel);
        Assert.Equal(Said(question, "message"), FullCloudflareAccountWording.QuestionMessage);
        Assert.Equal(Said(question, "cancelButton"), FullCloudflareAccountWording.CancelButton);
        Assert.Equal(Said(question, "deleteButton"), FullCloudflareAccountWording.DeleteButton);
        Assert.Null(question["defaultButton"]);
    }

    [Fact]
    public void TheQuestionNamesTheClassAndTheAddress()
    {
        FactsQuestion asked = OldWebsites.Question(new OldWebsite("ICS4U", 2, "n", "n.pages.dev", new DateTime(2025, 8, 28)));
        JsonNode question = Full["confirmation"]!;
        Assert.Equal(Said(question, "title").Replace("{course}", "ICS4U").Replace("{section}", "2"), asked.Title);
        Assert.Equal(Said(question, "message"), asked.Message);
        Assert.Equal(new[] { new FactsQuestionRow(Said(question, "addressLabel"), "n.pages.dev") }, asked.Rows.ToArray());
        Assert.Equal((Said(question, "deleteButton"), Said(question, "cancelButton")), (asked.Action, asked.Cancel));
        Assert.Null(asked.OtherAction);
    }

    // MARK: - Deleting

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"success\":true,\"errors\":[],\"result\":null}")]
    [InlineData(HttpStatusCode.NoContent, "")]
    [InlineData(HttpStatusCode.NotFound, "{\"success\":false,\"errors\":[{\"code\":8000007,\"message\":\"Project not found.\"}]}")]
    public async Task ADeletedWebsiteTakesItsRecordsWithItAndNoOther(HttpStatusCode answered, string body)
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        Assert.Equal(OldName, website.Name);
        bool wereThereWhenAsked = false;
        _http.Answer = (request, cancel) =>
        {
            wereThereWhenAsked = IsThere(OldRecord) && IsThere(OldRecordAgain);
            return StandInHttpHost.Gives(answered, body)(request, cancel);
        };

        Assert.Null(await OldWebsites.DeleteAsync(website, WorkingFolder, Host()));

        var asked = Assert.Single(_http.Seen());
        Assert.Equal(("DELETE", $"https://api.cloudflare.com/client/v4/accounts/{Account}/pages/projects/{OldName}"), (asked.Method, asked.Address));
        Assert.True(wereThereWhenAsked, "the records were removed before Cloudflare answered");
        Assert.False(IsThere(OldRecord));
        Assert.False(IsThere(OldRecordAgain));
        Assert.True(IsThere(OtherRecord));
        Assert.True(IsThere(OwnRecord));
        Assert.Equal(OtherName, Assert.Single(OldWebsites.In(WorkingFolder)).Name);
        Assert.EndsWith(" · " + ContractsLine(website, "deleted"), TrailLine());
    }

    [Theory]
    [InlineData(null, Account, "no token")]
    [InlineData(Token, null, "no account")]
    public async Task WithNoTokenOrNoAccountNothingIsAskedOrRemoved(string? token, string? account, string why)
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        OldWebsiteNotDeleted? notDeleted = await OldWebsites.DeleteAsync(website, WorkingFolder, Host(token, account));
        Assert.Equal(why, notDeleted!.Why);
        Assert.Empty(_http.Seen());
        AssertEveryRecordIsThere();
        Assert.Empty(notDeleted.CloudflareSaid);
        Assert.EndsWith(" · " + ContractsLine(website, $"not deleted ({why})"), TrailLine());
    }

    [Fact]
    public async Task WithNoAnswerNothingIsRemoved()
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        _http.Answer = (request, cancel) => throw new HttpRequestException("no route for " + Token);
        OldWebsiteNotDeleted? notDeleted = await OldWebsites.DeleteAsync(website, WorkingFolder, Host());
        AssertEveryRecordIsThere();
        Assert.Empty(notDeleted!.CloudflareSaid);
        Assert.EndsWith(" · " + ContractsLine(website, "not deleted (did not answer)"), TrailLine());
    }

    /// <summary>Cloudflare can report a failure inside a 200: not a delete.</summary>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, 400)]
    [InlineData(HttpStatusCode.OK, 200)]
    public async Task ARefusalCarriesCloudflaresOwnWordsAndRemovesNothing(HttpStatusCode answered, int status)
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        _http.Answer = StandInHttpHost.Gives(answered,
            "{\"success\":false,\"errors\":[{\"code\":1,\"message\":\"First reason.\"},{\"code\":2},{\"code\":3,\"message\":\"Second reason.\"}],\"result\":null}");
        OldWebsiteNotDeleted? notDeleted = await OldWebsites.DeleteAsync(website, WorkingFolder, Host());
        AssertEveryRecordIsThere();
        Assert.Equal(new[] { "First reason.", "Second reason." }, notDeleted!.CloudflareSaid.ToArray());
        Assert.Contains(website, OldWebsites.In(WorkingFolder));
        string line = TrailLine();
        Assert.EndsWith(" · " + ContractsLine(website, $"not deleted (the host answered {status})"), line);
        foreach (string kept in new[] { "reason", Token, Account }) Assert.DoesNotContain(kept, line);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Bad gateway</html>")]
    [InlineData("{\"errors\":[]}")]
    public async Task ARefusalWithNoWordsBringsNone(string body)
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.BadGateway, body);
        Assert.Empty((await OldWebsites.DeleteAsync(website, WorkingFolder, Host()))!.CloudflareSaid);
        AssertEveryRecordIsThere();
    }

    /// <summary>Chosen again after it was not deleted: asked again, and a line of its own.</summary>
    [Fact]
    public async Task EachPressIsAskedAndWrittenOnce()
    {
        OldWebsite website = LayAClassWithTwoOldWebsites();
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.InternalServerError);
        Assert.NotNull(await OldWebsites.DeleteAsync(website, WorkingFolder, Host()));
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK);
        Assert.Null(await OldWebsites.DeleteAsync(website, WorkingFolder, Host()));
        Assert.Equal(2, _http.Seen().Count);
        Assert.Equal(2, File.ReadAllLines(TrailFile).Length);
    }

    // MARK: - Undo of the Roll Over afterwards

    /// <summary>
    /// The old website deleted, then Edit ▸ Undo of the Roll Over that left it:
    /// the rest goes back, the website records stay as they are, deployed since
    /// or not, and nothing is asked about a new website.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUndoOfTheRollOverLeavesTheWebsiteRecordsAlone(bool deployedSince)
    {
        const string from = "courses/TST1O/.cloudflare_sites/section1.json";
        const string to = "courses/TST1O/.cloudflare_sites/section1.previous-2026-08-25_101500.json";
        byte[] old = Encoding.UTF8.GetBytes("{\"name\": \"tst1o-s1-2025\"}\n");
        byte[] now = Encoding.UTF8.GetBytes("{\"name\": \"tst1o-s1-2026\"}\n");
        using var scribe = new UndoScribe();
        scribe.WriteFixture("A");
        scribe.WritePage("A", from, old);
        scribe.WritePage("A", UndoKindsForTheCases.Settings, Encoding.UTF8.GetBytes(UndoKindsForTheCases.SettingsBefore));
        if (scribe.Page("A", "courses/TST1O/course_config.json") is null)
            scribe.WritePage("A", "courses/TST1O/course_config.json", "{\"course_code\": \"TST1O\"}"u8.ToArray());
        var ops = new JsonArray(UndoKindsForTheCases.TheYearMovesOn(), UndoKindsForTheCases.MoveOfKind("moveApart", from, to, old));
        Assert.Equal(UndoOutcomeKind.Applied, scribe.Door().Perform(scribe.OpsDraft("A", ops, [])).Kind);
        if (deployedSince) scribe.WritePage("A", from, now);

        string folder = scribe.FullPath("A", "");
        Assert.Null(await OldWebsites.DeleteAsync(Assert.Single(OldWebsites.In(folder)), folder, Host()));
        Assert.Null(scribe.Page("A", to));

        UndoOutcome undone = scribe.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { from }, undone.LeftApart.ToArray());
        Assert.Equal("2025-2026", UndoKindsForTheCases.SchoolYear(scribe));
        Assert.Equal(deployedSince ? now : null, scribe.Page("A", from));
        Assert.Null(scribe.Page("A", to));
        var step = new UndoStep
        {
            Seq = 1, Readable = true, ActionKey = "rollOver", Course = "TST1O", Section = 1,
            Ops = [new UndoOp { Kind = UndoOp.MoveApart, Readable = true, From = from, To = to }],
        };
        Assert.Null(UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(step, folder, new Dictionary<string, string?>()), undone, "TST1O", 1, () => Host()));
    }

    // MARK: - Which failed deploy it is

    [Fact]
    public void OnlyTheRefusalForWantOfRoomIsAFullAccount()
    {
        int full = 0;
        foreach (JsonNode? theCase in ContractLoader.LoadJson("app-rules.json")["failureExplanations"]!["cases"]!.AsArray())
        {
            bool isFull = theCase!["expect"]?.ToString().Contains("has no room for another website.") == true;
            if (isFull) full++;
            Assert.True(isFull == FailureExplainer.CloudflareAccountIsFull(theCase["output"]!.ToString()), theCase["output"]!.ToString());
        }
        Assert.True(full >= 1);
        // What sharing unit plans prints (scripts/share_plan.py) has a message of its own.
        Assert.False(FailureExplainer.CloudflareAccountIsFull("❌ Your Cloudflare account has no room for another website.\n   On Cloudflare, delete a website."));
        Assert.False(FailureExplainer.CloudflareAccountIsFull(""));
    }
}
