using System.Reflection;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/shared-rules.json</c> → <c>websiteCheck</c> (#1233): every
/// rule, every case of it and every sentence, as the mac's
/// <c>WebsiteCheckRulesTests</c> runs them. Nothing here opens a page.
/// </summary>
public class WebsiteCheckContractTests
{
    internal static JsonNode Section => ContractLoader.LoadJson("shared-rules.json")["websiteCheck"]!;

    private static List<JsonNode> Cases(JsonNode part, string key = "cases")
    {
        var cases = part[key]!.AsArray().Select(one => one!).ToList();
        Assert.NotEmpty(cases);
        return cases;
    }

    private static string? Text(JsonNode one, string key) => one[key]?.ToString();

    private static string Named(WebsiteCheckOutcome outcome) => outcome.ToString().ToLowerInvariant();

    internal static WebsiteCheckPageResult Page(string place, params WebsiteCheckItem[] items) => new(place, WasReached: true, items);

    // ---- When, and what ---------------------------------------------------------------

    [Fact]
    public void ADeployIsOwedACheckAsTheContractSays()
    {
        foreach (var one in Cases(Section["when"]!["owed"]!))
            Assert.True(one["owed"]!.GetValue<bool>() == WebsiteCheckRules.IsOwed(Text(one, "newestDeploy"), Text(one, "lastChecked")), Text(one, "name"));
    }

    [Fact]
    public void TheWebsitesAddressIsTheContracts()
    {
        foreach (var one in Cases(Section["website"]!))
        {
            var address = WebsiteCheckRules.Address(Text(one, "destination")!, Text(one, "ownDomain")!, one["record"]!.AsObject());
            Assert.True(Text(one, "address") == address?.AbsoluteUri, $"{Text(one, "name")}: {address}");
        }
    }

    [Fact]
    public void OnlyPagesThatHoldSomethingAreOpened()
    {
        Assert.Equal(Section["pages"]!["holds"]!.AsArray().Select(sign => sign!.ToString()), WebsiteCheckRules.Holds);
        foreach (var one in Cases(Section["pages"]!))
            Assert.True(one["opened"]!.GetValue<bool>() == WebsiteCheckRules.IsOpened(Text(one, "html")!), Text(one, "name"));
    }

    [Fact]
    public void TheLimitsAreTheContracts()
    {
        var theirs = Section["limits"]!.AsObject().Where(pair => pair.Value!.GetValueKind() == System.Text.Json.JsonValueKind.Number)
            .ToDictionary(pair => char.ToUpperInvariant(pair.Key[0]) + pair.Key[1..], pair => pair.Value!.GetValue<int>());
        var ours = typeof(WebsiteCheckRules).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(int)).ToDictionary(field => field.Name, field => (int)field.GetValue(null)!);
        Assert.Equal(theirs.OrderBy(pair => pair.Key), ours.OrderBy(pair => pair.Key));
    }

    [Fact]
    public void APagesAddressIsItsPlaceOnTheWebsite()
    {
        var website = new Uri("https://ics3u-s1.netlify.app/");
        Assert.Equal(website.AbsoluteUri, WebsiteCheckRules.PageAddress("index", website).AbsoluteUri);
        Assert.Equal("https://ics3u-s1.netlify.app/Unit-1/", WebsiteCheckRules.PageAddress("Unit-1/index", website).AbsoluteUri);
        Assert.Equal("https://ics3u-s1.netlify.app/Unit-1/%C3%89t%C3%A9", WebsiteCheckRules.PageAddress("Unit-1/Été", website).AbsoluteUri);
    }

    /// <summary>The page the website serves is the one just deployed, whatever the deploy did to its links and the host to what is round the article.</summary>
    [Fact]
    public void TheVersionJustDeployedIsKnownByItsArticle()
    {
        foreach (var one in Cases(Section["newVersion"]!))
        {
            string folder = WebsiteCheckRules.FolderOf(new Uri(Text(one, "website") ?? "https://ics3u-s1.netlify.app/"));
            Assert.True(one["same"]!.GetValue<bool>() == WebsiteCheckRules.IsTheSameVersion(Text(one, "built")!, Text(one, "served")!, folder), Text(one, "name"));
        }
    }

    /// <summary>GitHub may show a page's old version for ten minutes (ruling 318.5), so a check within that time compares each page, whatever began it.</summary>
    [Fact]
    public void APageIsComparedWhileTheOldVersionMayBeShown()
    {
        foreach (var one in Cases(Section["newVersion"]!["asks"]!))
        {
            var now = DateTimeOffset.ParseExact(Text(one, "now")!, "yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture,
                                                System.Globalization.DateTimeStyles.AssumeUniversal);
            var why = Enum.Parse<WebsiteCheckReason>(Text(one, "why")!, ignoreCase: true);
            Assert.True(one["asks"]!.GetValue<bool>() == WebsiteCheckRules.AsksForTheNewVersion(why, Text(one, "deploy")!, Text(one, "servedAt"), now), Text(one, "name"));
        }
    }

    // ---- What an answer means -----------------------------------------------------------

    [Fact]
    public void OutcomesOfTriesAreTheContracts()
    {
        foreach (var one in Cases(Section["outcomes"]!))
        {
            var tries = one["tries"]!.AsArray().Select(state => state!.ToString()).ToList();
            IReadOnlyList<WebsiteCheckItem> items = new[] { new WebsiteCheckItem("sketch", 1, tries[0]) };
            if (tries.Count > 1)
            {
                Assert.True(WebsiteCheckRules.IsTriedAgain(items, tries: 1), Text(one, "name"));
                items = WebsiteCheckRules.Joining(items, new[] { new WebsiteCheckItem("sketch", 1, tries[1]) });
            }
            Assert.True(Text(one, "outcome") == Named(WebsiteCheckRules.OutcomeOf(items[0].State)), Text(one, "name"));
        }
        Assert.False(WebsiteCheckRules.IsTriedAgain(new[] { new WebsiteCheckItem("sketch", 1, "wait") }, tries: 1));
        Assert.False(WebsiteCheckRules.IsTriedAgain(new[] { new WebsiteCheckItem("sketch", 1, "broken") }, tries: 2));
    }

    /// <summary>Running out of time is never a problem: the page could not be checked.</summary>
    [Fact]
    public void TimeRunningOutReadsCouldNotBeChecked()
    {
        var late = Page("Unit 1/Loops", new WebsiteCheckItem("code", 1, "wait", Language: "python"));
        Assert.True(late.CouldNotBeChecked);
        Assert.Empty(WebsiteCheckRules.Rows(new[] { late }, "ICS3U", 1, "now", Array.Empty<JsonObject>()));
        Assert.True(new WebsiteCheckPageResult("a", WasReached: false, Array.Empty<WebsiteCheckItem>()).CouldNotBeChecked);
        Assert.False(new WebsiteCheckPageResult("a", WasReached: true, Array.Empty<WebsiteCheckItem>(), LeftOut: 1).CouldNotBeChecked);
    }

    [Fact]
    public void VideosAreJudgedAsTheContractSays()
    {
        var videos = Section["videos"]!;
        foreach (var number in Cases(videos, "byNumber"))
            foreach (string host in new[] { "youtube", "vimeo" }.Where(host => (Text(number, "host") ?? host) == host))
            {
                var outcome = WebsiteCheckRules.VideoOutcome(number["status"]?.GetValue<int>(), host);
                Assert.True(Text(number, "means") == (outcome is { } said ? Named(said) : "askThePlayer"), number.ToJsonString() + " " + host);
            }
        foreach (var one in Cases(videos, "playerCases"))
            Assert.True(Text(one, "outcome") == WebsiteCheckRules.VideoState(Text(one, "host")!, one["publicAnswered"]?.GetValue<int>(), one["answered"]!.GetValue<int>(), Text(one, "status"),
                                                                             one["video"]!.GetValue<bool>()), Text(one, "name"));
        foreach (var one in Cases(videos, "addressCases"))
            Assert.Equal(Text(one, "video"), WebsiteCheckRules.VideoAddress(Text(one, "player")!, Text(one, "host")!));
        Assert.Equal("https://vimeo.com/api/oembed.json?url=https%3A%2F%2Fvimeo.com%2F76979871",
                     WebsiteCheckRules.PublicAddress("https://vimeo.com/76979871", "vimeo").AbsoluteUri);
        Assert.Equal("https://www.youtube.com/oembed?format=json&url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3DWUvTyaaNkzM",
                     WebsiteCheckRules.PublicAddress("https://www.youtube.com/watch?v=WUvTyaaNkzM", "youtube").AbsoluteUri);
    }

    /// <summary>What <c>ExecuteScriptAsync</c> gives: a JSON text inside a JSON text; anything else is no answer yet.</summary>
    [Fact]
    public void APagesAnswerIsReadThroughWebView2sOwnQuoting()
    {
        string answered = System.Text.Json.JsonSerializer.Serialize("""{"ready":true,"leftOut":1,"items":[{"kind":"sketchLine","number":1,"state":"broken","line":2,"text":"“x”"}]}""");
        var answer = WebsiteCheckAnswer.Read(answered)!;
        Assert.True(answer is { Ready: true, LeftOut: 1 });
        Assert.Equal(new WebsiteCheckItem("sketchLine", 1, "broken", Line: 2, Text: "“x”"), Assert.Single(answer.Items!));
        foreach (string? nothing in new[] { null, "", "null", "0", "\"not json\"" }) Assert.Null(WebsiteCheckAnswer.Read(nothing));
    }

    // ---- The record -------------------------------------------------------------------------

    /// <summary>Beside something broken, what could not be judged keeps the row it had.</summary>
    [Fact]
    public void WhatIsNotKnownKeepsItsRowBesideSomethingBroken()
    {
        var one = new WebsiteCheckItem("sketch", 1, "broken");
        var two = new WebsiteCheckItem("sketch", 2, "broken");
        var line = new WebsiteCheckItem("sketchLine", 2, "broken", Line: 4, Text: "x");
        var before = WebsiteCheckRules.Rows(new[] { Page("a", two, line) }, "MPM2D", 1, "T1", Array.Empty<JsonObject>());
        var after = WebsiteCheckRules.Rows(new[] { Page("a", one, two with { State = "wait" }) }, "MPM2D", 1, "T2", before);
        Assert.Equal(new[] { "sketchLineNotUnderstood|a|2|4", "sketchNotOpenOnTheWebsite|a|1", "sketchNotOpenOnTheWebsite|a|2" },
                     after.Select(row => row["id"]!.ToString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void APageThatCouldNotBeCheckedKeepsItsRows()
    {
        var broken = new WebsiteCheckItem("sketch", 2, "broken");
        var first = WebsiteCheckRules.Rows(new[] { Page("a", broken), Page("b", broken), Page("c", broken) }, "MPM2D", 1, "T1", Array.Empty<JsonObject>());
        Assert.Equal(3, first.Count);
        var second = WebsiteCheckRules.Rows(new[] { Page("a", broken), Page("b", broken with { State = "wait" }), Page("c", broken with { State = "ok" }) },
                                            "MPM2D", 1, "T2", first);
        Assert.Equal(new[] { "a", "b" }, second.Select(row => row["page"]!.ToString()));   // c works now, so its row goes
        Assert.Equal(("T1", "T2", false), (second[0]["firstSeen"]!.ToString(), second[0]["lastSeen"]!.ToString(), second[0]["carried"]!.GetValue<bool>()));
        Assert.True(second[1]["carried"]!.GetValue<bool>());
    }

    [Fact]
    public void AnIdentityIsTheContracts()
    {
        Assert.Contains("kind|page|number|line", Section["record"]!["identity"]!.ToString());
        Assert.Equal("k|p|3", WebsiteCheckRules.Identity("k", "p", new WebsiteCheckItem("graph", 3, "broken")));
        Assert.Equal("k|p|3|7", WebsiteCheckRules.Identity("k", "p", new WebsiteCheckItem("sketchLine", 3, "broken", Line: 7)));
        Assert.Equal("k|p|swift", WebsiteCheckRules.Identity("k", "p", new WebsiteCheckItem("code", 1, "broken", Language: "swift")));
        Assert.Equal("k|p", WebsiteCheckRules.Identity("k", "p", new WebsiteCheckItem("mathematics", 1, "broken")));
    }

    [Fact]
    public void TheChecksRowsJoinTheBuilds()
    {
        foreach (var one in Cases(Section["record"]!, "joinCases"))
        {
            string name = Text(one, "name")!;
            static IReadOnlyList<SectionProblemRow> Rows(JsonNode ids, string kind) => ids.AsArray()
                .Select(id => new SectionProblemRow { Id = id!.ToString(), Kind = kind, Page = "p" }).ToList();
            var build = new SectionProblemsRecord
            {
                Course = "MPM2D", Section = 1, BuildId = "B", Rows = Rows(one["build"]!["rows"]!, "figuresCouldNotBeDrawn"),
                NewIds = one["build"]!["new"]!.AsArray().Select(id => id!.ToString()).ToList(), AlertKey = one["build"]!["alertKey"]!.ToString(),
            };
            var check = one["check"] is { } ids ? new WebsiteCheckRecord("MPM2D", 1, "D", Rows(ids, "sketchNotOpenOnTheWebsite")) : null;
            var joined = WebsiteCheckRules.Joined(build, check, one["buildAnswered"]!.GetValue<bool>())!;
            var expect = one["expect"]!;
            Assert.True(expect["alertKey"]!.ToString() == joined.AlertKey, $"{name}: {joined.AlertKey}");
            Assert.Equal(expect["rows"]!.AsArray().Select(id => id!.ToString()), joined.Rows.Select(row => row.Id));
            Assert.Equal(expect["new"]!.AsArray().Select(id => id!.ToString()), joined.NewIds);
        }
        Assert.Equal("B1", WebsiteCheckRules.BuildKeyOfJoined("B1+check-2d711642"));
        Assert.Null(WebsiteCheckRules.BuildKeyOfJoined("B1"));
    }

    // ---- The words ---------------------------------------------------------------------------

    /// <summary>Every word, key by key, one constant each, its name the key with a capital.</summary>
    [Fact]
    public void EverySentenceIsTheContracts()
    {
        var words = Section["words"]!.AsObject();
        var theirs = words.Where(pair => pair.Value!.GetValueKind() == System.Text.Json.JsonValueKind.String
                                         && pair.Key is not ("note" or "howTheyJoin" or "websiteNotReachedMark" or "confirmed" or "where"))
            .ToDictionary(pair => pair.Key, pair => pair.Value!.ToString());
        var ours = typeof(WebsiteCheckWording).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .ToDictionary(field => char.ToLowerInvariant(field.Name[0]) + field.Name[1..], field => (string)field.GetValue(null)!);
        foreach (var (key, name) in WebsiteCheckWording.LanguageNames.Concat(WebsiteCheckWording.HostNames)) ours[key] = name;
        Assert.Equal(theirs.OrderBy(pair => pair.Key), ours.OrderBy(pair => pair.Key));

        foreach (var one in Cases(words, "summaryCases"))
            Assert.Equal(one["lines"]!.AsArray().Select(line => line!.ToString()),
                         WebsiteCheckWording.Summary(one["checked"]!.GetValue<int>(), one["problems"]!.GetValue<int>(), one["notChecked"]!.GetValue<int>()));
        Assert.Equal(theirs["title"].Replace("{course}", "MPM2D").Replace("{section}", "2"), WebsiteCheckWording.TitleFor("MPM2D", 2));
        Assert.Equal(theirs["progress"].Replace("{page}", "3").Replace("{count}", "12"), WebsiteCheckWording.ProgressFor(3, 12));
    }

    [Fact]
    public void EveryRowIsTheContracts()
    {
        var theirs = Section["rows"]!.AsObject().Where(pair => pair.Value is JsonObject)
            .ToDictionary(pair => pair.Value!["judged"]!.ToString(), pair => new WebsiteCheckWording.RowTemplate(
                pair.Key, pair.Value!["item"]!.ToString(), pair.Value["sentence"]!.ToString(), pair.Value["detail"]!.ToString(),
                pair.Value["name"]!.ToString(), pair.Value["place"]!.ToString(), pair.Value["whatWentWrong"]!.ToString(),
                pair.Value["likelyCause"]?.ToString(), pair.Value["whatToDo"]!.ToString(), pair.Value["prompt"]?.ToString()));
        Assert.Equal(theirs.OrderBy(pair => pair.Key), WebsiteCheckWording.Rows.OrderBy(pair => pair.Key));

        var kinds = theirs.Values.Select(row => row.Kind).ToHashSet();
        Assert.True(kinds.SetEquals(FixWithAssistant.WebsiteCheckKinds));
        Assert.True(kinds.SetEquals(ContractLoader.LoadJson("shared-rules.json")["sectionProblems"]!["kinds"]!.AsArray()
            .Where(kind => kind!["from"]!.ToString() == "check").Select(kind => kind!["kind"]!.ToString())));
    }

    [Fact]
    public void ARowNamesWhatIsWrongAndTheFrontPageByItsName()
    {
        var line = new WebsiteCheckItem("sketchLine", 1, "broken", Line: 2, Text: "Cirle(A, {page})");
        // What the teacher typed is never filled in, whatever its braces say.
        Assert.Equal("“Unit 1/Circles”, sketch 1, line 2: GeoGebra did not understand “Cirle(A, {page})”.",
                     WebsiteCheckWording.RowFor(line, "Unit 1/Circles", "MPM2D", 1)!.Item);
        var front = WebsiteCheckWording.RowFor(line, "section1/index", "MPM2D", 1)!;
        Assert.StartsWith(SaveThatStopped.FrontPage + ", sketch 1", front.Item);
        Assert.Contains("section1/index", front.HandedOn);
        Assert.Null(WebsiteCheckWording.RowFor(new WebsiteCheckItem("somethingNew", 1, "broken"), "a", "MPM2D", 1));
    }

    /// <summary>
    /// A 3D model's and a tune's row (ruling 318.6): the ruled few words in the
    /// list, the ruled sentences below, and which one it is, for the teacher
    /// and for an assistant alike.
    /// </summary>
    [Fact]
    public void AModelsAndATunesRowsAreTheRuledWords()
    {
        var tune = WebsiteCheckWording.RowFor(new WebsiteCheckItem("tune", 1, "broken"), "Unit 3/Folk songs", "AMU2O", 1)!;
        Assert.Equal("Did not play on the website", tune.Item);
        Assert.Equal("A tune did not play on the website.", tune.Sentence);
        Assert.Equal("Unit 3/Folk songs, tune 1\n\n"
                     + "Part of the page may not have arrived. Until it is fixed, students may not be able to play the tune.\n\n"
                     + "Open the page on the website. If the tune does not play there either, deploy the section again.", tune.Detail);
        Assert.Equal("Unit 3/Folk songs, tune 1: A tune did not play on the website.", tune.HandedOn);
        Assert.Equal("Music", SectionProblemsWording.KindLabels[tune.Kind]);

        var model = WebsiteCheckWording.RowFor(new WebsiteCheckItem("model", 2, "broken"), "section1/index", "AMU2O", 1)!;
        Assert.Equal("Did not open on the website", model.Item);
        Assert.Equal("A 3D model did not open on the website.", model.Sentence);
        Assert.Equal(SaveThatStopped.FrontPage + ", model 2\n\n"
                     + "Part of the page may not have arrived. Until it is fixed, students may not be able to open the model.\n\n"
                     + "Open the page on the website. If the model does not open there either, deploy the section again.", model.Detail);
        Assert.Equal("section1/index, model 2: A 3D model did not open on the website.", model.HandedOn);
        Assert.Equal("3D model", SectionProblemsWording.KindLabels[model.Kind]);
    }

    /// <summary>
    /// The check writes each row's parts into its own record (#1235), and the
    /// record reads them back: the front page by its name, a sketch's line on
    /// the name, and no likely cause where there is none.
    /// </summary>
    [Fact]
    public void TheChecksRowsCarryTheirParts()
    {
        static SectionProblemRow Written(WebsiteCheckItem item, string page)
        {
            var row = WebsiteCheckRules.Rows(new[] { new WebsiteCheckPageResult(page, WasReached: true, new[] { item }) }, "MPM2D", 1, "2026-12-28T20:14:00Z",
                                             Array.Empty<JsonObject>()).Single();
            Assert.Equal(item.Kind != "sketchLine", row.ContainsKey("likelyCause"));
            return SectionProblemsRecord.Parse(new JsonObject { ["version"] = 1, ["rows"] = new JsonArray(row) }.ToJsonString())!.Rows.Single();
        }
        var line = Written(new WebsiteCheckItem("sketchLine", 1, "broken", Line: 2, Text: "Cirle(A, {page})"), "section1/index");
        Assert.Equal("Command not understood, line 2", line.Name);
        Assert.Equal(SaveThatStopped.FrontPage + ", sketch 1, line 2", line.Place);
        Assert.Equal("GeoGebra did not understand “Cirle(A, {page})”.", line.WhatWentWrong);
        Assert.Equal("", line.LikelyCause);
        Assert.Equal("Correct the line in your notes, then deploy the section again.", line.WhatToDo);

        var picture = Written(new WebsiteCheckItem("picture", 2, "broken"), "Unit 1/Welcome");
        Assert.Equal("Missing from the website", picture.Name);
        Assert.Equal("Unit 1/Welcome, picture 2", picture.Place);
        Assert.Equal("A picture is missing from the website.", picture.WhatWentWrong);
        Assert.Equal("The picture may have been moved or renamed.", picture.LikelyCause);

        Assert.Equal("Python did not start on the website", Written(new WebsiteCheckItem("code", 1, "broken", Language: "python"), "a").Name);

        // Two videos on one page are told apart by their number (#1271).
        var video = Written(new WebsiteCheckItem("video", 2, "broken", Host: "youtube"), "Unit 1/Welcome");
        Assert.Equal("A YouTube video did not load.", video.WhatWentWrong);
        Assert.Equal("Unit 1/Welcome, video 2", video.Place);
    }

    // ---- What the rows are handed on with -------------------------------------------------------

    [Fact]
    public void AnAssistantIsToldToDeployAgain()
    {
        var fixWith = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["fixWith"]!;
        static SectionProblemRow Row(string kind) => new() { Id = kind, Kind = kind, Page = "p" };
        foreach (var one in Cases(fixWith, "closingCases"))
            Assert.Equal(fixWith["fixGreeting"]![one["closing"]!.ToString()]!.ToString(),
                         FixWithAssistant.ClosingFor(one["kinds"]!.AsArray().Select(kind => Row(kind!.ToString()))));
        var sketch = Row("sketchLineNotUnderstood");
        Assert.Equal("check", FixWithAssistant.OccasionNamed(new[] { sketch }, "deploy"));
        Assert.Equal("deploy", FixWithAssistant.OccasionNamed(new[] { sketch, Row("figuresCouldNotBeDrawn") }, "deploy"));
        Assert.Equal("preview", FixWithAssistant.OccasionNamed(new[] { Row("figuresCouldNotBeDrawn") }, "preview"));
    }

    /// <summary><c>activityTrail.mustRecord</c> → "website checked": every ending and every start, and never a page.</summary>
    [Fact]
    public void TheTrailsLineIsTheContractsAndNamesNoPage()
    {
        var entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(one => one!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.WebsiteChecked))!;
        string counts = entry["line"]!.ToString().Replace("{course}/{section} · {how}", "");
        var reasons = new (WebsiteCheckReason Why, string Key)[]
            { (WebsiteCheckReason.Deploy, "deploy"), (WebsiteCheckReason.Owed, "owed"), (WebsiteCheckReason.Command, "command") };
        foreach (var (why, key) in reasons)
        {
            string How(string ending) => entry["how"]![ending]!.ToString().Replace("{why}", entry["whyStarted"]![key]!.ToString());
            var found = new WebsiteCheckEnding.Finished(4, 1, new[] { "graphNotDrawnOnTheWebsite|Unit 1/Secret|1", "graphNotDrawnOnTheWebsite|b|2" });
            Assert.Equal(How("finished") + counts.Replace("{checked}", "4").Replace("{notChecked}", "1").Replace("{problems}", "2").Replace("{kinds}", "graphNotDrawnOnTheWebsite"),
                         WebsiteCheckRules.TrailLine(found, why));
            Assert.Equal(How("cancelled"), WebsiteCheckRules.TrailLine(new WebsiteCheckEnding.Cancelled(), why));
            Assert.Equal(How("notReached"), WebsiteCheckRules.TrailLine(new WebsiteCheckEnding.NotReached(), why));
        }
    }
}
