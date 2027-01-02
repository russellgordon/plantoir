using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #669: Undo Deploy and Redo of a GitHub Pages leg, and the new website of an
/// undone Roll Over (<c>shared-rules.json</c> → <c>githubPages.undoDeploy</c>).
/// GitHub keeps no earlier version, so the one kept on this PC is sent again.
/// No test reaches GitHub or runs a deploy: the host is
/// <see cref="FakeWebsiteHost"/> or <see cref="StandInHttpHost"/>.
/// </summary>
public sealed class UndoGitHubPagesTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string GitHub = "website:TST1O/section1/github_pages";
    private const string Repository = "Quill/ics3u-s1-2026-quillfeather";
    private const string KeptIn = "courses/_backups/.plantoir-undo-held/deploy-1-kept";
    private const string Token = "tok-GITHUB-5d1f70";
    private static readonly string Old = new('a', 40);
    private static readonly string New = new('b', 40);

    private readonly UndoScribe _scribe = new();
    private readonly FakeWebsiteHost _host = new() { StandInVersion = new string('c', 40) };
    private readonly string _builds = Path.Combine(Path.GetTempPath(), "plantoir-669-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _scribe.Dispose();
        if (Directory.Exists(_builds)) Directory.Delete(_builds, recursive: true);
    }

    // ---- Helpers ---------------------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json")["githubPages"]!["undoDeploy"]!;

    private string KeptFolder => _scribe.FullPath("A", KeptIn);

    private static JsonObject Version(string version) => new() { ["repository"] = Repository, ["version"] = version };

    private static JsonObject Op(bool first = false) => new()
    {
        ["kind"] = "external", ["target"] = GitHub, ["before"] = first ? null : Version(Old), ["after"] = Version(New), ["keptIn"] = KeptIn,
    };

    /// <summary>The deploy as made: its step on the list, the kept folder as deploy.py leaves it, the website showing the deploy.</summary>
    private void Deployed(bool first = false)
    {
        // The working folder is there, as a deploy's always is.
        _scribe.WritePage("A", "courses/TST1O/Section 1/Classes/first.md", "---\ntitle: first\n---\nnew\n"u8.ToArray());
        Directory.CreateDirectory(Path.Combine(KeptFolder, "files"));
        if (!first)
        {
            WriteList(Old, ("index.html", "1111"), ("same.html", "3333"));
            WriteList(New, ("index.html", "2222"), ("same.html", "3333"));
            // Only what the other version does not have is kept.
            File.WriteAllText(Path.Combine(KeptFolder, "files", "1111"), "old");
            File.WriteAllText(Path.Combine(KeptFolder, "files", "2222"), "new");
        }
        _scribe.Append(_scribe.BeginLine(1, [Op(first)], "A"));
        _scribe.Event(1, "applied");
        _host.Show("github_pages", Repository, new UndoWebsiteLive.Version(New));
    }

    private void WriteList(string version, params (string Path, string Id)[] files)
    {
        var listed = new JsonObject();
        foreach ((string path, string id) in files) listed[path] = id;
        File.WriteAllText(Path.Combine(KeptFolder, version + ".json"), new JsonObject { ["files"] = listed }.ToJsonString());
    }

    /// <summary>The move as the Edit menu makes it: the website read ahead, awaited, then the door.</summary>
    private async Task<UndoOutcome> Choose(bool backward)
    {
        var places = new UndoMovePlaces(_scribe.Places, _host, folder => _builds);
        await places.ReadAheadAsync(_scribe.Fold().Steps[1].Step, standingIn: backward);
        var door = new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: places);
        return backward ? door.Undo() : door.Redo();
    }

    private static UndoOp Read(JsonObject op)
    {
        using JsonDocument document = JsonDocument.Parse(op.ToJsonString());
        return UndoFormat.ReadOp(document.RootElement.Clone());
    }

    // ---- The record --------------------------------------------------------------------

    private static string Line(string before) =>
        UndoDeployRecord.MarkerPrefix + " {\"destination\":\"github_pages\",\"repository\":\"" + Repository + "\",\"before\":" + before + ",\"after\":\"" + New + "\"}";

    [Fact]
    public void ADeploysOpNamesTheRepositoryAndWhereTheOldWebsiteIsKept()
    {
        string keptPlace = Path.Combine("C:\\", "Work", KeptIn.Replace('/', Path.DirectorySeparatorChar));
        JsonObject op = UndoDeployRecord.WebsiteOpOf("TST1O", 1, Line("\"" + Old + "\""), keptPlace)!;
        UndoOp read = Read(op);
        Assert.True(read.Readable);
        Assert.Equal(GitHub, read.Target);
        Assert.Equal(KeptIn, read.KeptIn);
        Assert.Equal((Repository, Old), UndoWebsitePlace.PartsOf(read.ValueBefore, "github_pages"));
        Assert.Equal((Repository, New), UndoWebsitePlace.PartsOf(read.ValueAfter, "github_pages"));
    }

    [Fact]
    public void ADeployThatKeptNothingHasNoOp()
    {
        Assert.Null(UndoDeployRecord.WebsiteOpOf("TST1O", 1, Line("\"" + Old + "\"")));
        Assert.True(UndoDeployRecord.KeepsWhatItReplaces("github_pages"));
        Assert.False(UndoDeployRecord.KeepsWhatItReplaces("cloudflare_pages"));
    }

    [Fact]
    public void AKeptFolderBelongsToAGitHubPagesOpAlone()
    {
        Assert.True(Read(Op()).Readable);
        JsonObject without = Op();
        without.Remove("keptIn");
        Assert.False(Read(without).Readable);
        JsonObject elsewhere = Op();
        elsewhere["keptIn"] = "courses/elsewhere";
        Assert.False(Read(elsewhere).Readable);
        JsonObject netlify = new()
        {
            ["kind"] = "external", ["target"] = "website:TST1O/section1/netlify", ["before"] = null,
            ["after"] = new JsonObject { ["site"] = "s", ["version"] = "d" }, ["keptIn"] = KeptIn,
        };
        Assert.False(Read(netlify).Readable);
    }

    // ---- Undo and Redo ------------------------------------------------------------------

    [Fact]
    public async Task UndoSendsTheKeptWebsiteAgain()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoPutBackRequest asked = Assert.Single(_host.PutBacks);
        Assert.Equal(("TST1O", 1, Repository, Old, New), (asked.CourseCode, asked.Section, asked.Repository, asked.Version, asked.Replacing));
        Assert.Equal(Path.GetFullPath(KeptFolder), Path.GetFullPath(asked.KeptIn));
        Assert.Equal(new UndoWebsiteLive.Version(Old), _host.Shown("github_pages", Repository));
        Assert.Empty(_host.RollBacks());
    }

    [Fact]
    public async Task RedoSendsTheDeploysWebsiteAgain()
    {
        Deployed();
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(UndoOutcomeKind.Redone, (await Choose(backward: false)).Kind);
        Assert.Equal([(Old, New), (New, Old)], _host.PutBacks.Select(request => (request.Version, request.Replacing)).ToArray());
        Assert.Equal(new UndoWebsiteLive.Version(New), _host.Shown("github_pages", Repository));
    }

    [Fact]
    public async Task AFirstDeploysUndoStandsTheOnePageInAndKeepsTheWebsite()
    {
        Deployed(first: true);
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Contains("standIn github_pages " + Repository, _host.Calls());
        Assert.Empty(_host.PutBacks);
        Assert.Equal(new UndoWebsiteLive.Version(_host.StandInVersion!), _host.Shown("github_pages", Repository));
    }

    [Fact]
    public async Task AWebsiteGitHubDidNotTakeKeepsTheList()
    {
        Deployed();
        _host.RefusesPutBacks = true;
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.CouldNotWrite, outcome.Refusal?.Kind);
        Assert.False(outcome.ClearedTheList);
        Assert.Equal(new UndoWebsiteLive.Version(New), _host.Shown("github_pages", Repository));
        (string Title, string Message) words = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: false, GitHub)!.Value;
        Assert.Contains("GitHub", words.Message, StringComparison.Ordinal);
    }

    /// <summary>deploy.ps1's exit 4: the website shows neither version, so it was changed since.</summary>
    [Fact]
    public async Task AWebsiteChangedJustBeforeItIsSentIsChangedSince()
    {
        Deployed();
        _host.RefusesPutBacks = true;
        _host.AtEveryPutBack = () => _host.Show("github_pages", Repository, new UndoWebsiteLive.Version(new string('d', 40)));
        Assert.Equal(UndoRefusalKind.ChangedSince, (await Choose(backward: true)).Refusal?.Kind);
    }

    // ---- Greyed when the kept website is gone ----------------------------------------------

    [Fact]
    public void BothWaysAreGreyedWhenWhatWasKeptIsGone()
    {
        Deployed();
        UndoStep step = _scribe.Fold().Steps[1].Step;
        string root = _scribe.FullPath("A", ".");
        Assert.False(UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward: true, root));
        Assert.False(UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward: false, root));

        File.Delete(Path.Combine(KeptFolder, "files", "1111"));
        Assert.True(UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward: true, root));
        Assert.False(UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward: false, root));

        File.Delete(Path.Combine(KeptFolder, New + ".json"));
        Assert.True(UndoKeptWebsiteCheck.AKeptWebsiteIsGone(step, backward: false, root));
    }

    // ---- The launcher's arguments -----------------------------------------------------------

    [Fact]
    public void TheLauncherIsAskedAsTheContractWritesIt()
    {
        var request = new UndoPutBackRequest(@"C:\Work", "TST1O", 1, Repository, Old, New, @"C:\Work\kept\");
        List<string> arguments = UndoOnePageLauncher.LauncherArguments(request);
        Assert.Equal(["TST1O", "1", "--non-interactive", "--target", "github", "--put-back-version", Old, "--replacing", New,
                      "--keep-replaced-in", @"C:\Work\kept"], arguments);
        string contract = (string)Rules["undo"]!;
        foreach (string flag in arguments.Where(argument => argument.StartsWith("--", StringComparison.Ordinal) && argument != "--non-interactive"))
            Assert.Contains(flag, contract, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOnePageIsSentWithWhereTheWebsiteIsKept()
    {
        UndoOnePage page = UndoOnePage.For(GitHub, _scribe.FullPath("A", "."), folder => _builds)!;
        page.KeptIn = @"C:\Work\kept\";
        Assert.Equal(["TST1O", "1", "--non-interactive", "--target", "github", "--keep-replaced-in", @"C:\Work\kept", "--one-page", page.Folder],
                     UndoOnePageLauncher.LauncherArguments(page, "github_pages", "acct-1"));
    }

    // ---- The real host, over a stand-in for the network ----------------------------------------

    private static UndoWebsiteHostOverHttps Host(StandInHttpHost http) =>
        new(() => "",
            new UndoWebsiteSecrets(target => target == UndoWebsiteSecrets.GitHubTokenTarget ? Token : null),
            new HttpClient(http) { Timeout = Timeout.InfiniteTimeSpan },
            null);

    [Fact]
    public async Task TheLiveVersionIsTheWebsitesLastCommit()
    {
        var http = new StandInHttpHost { Answer = StandInHttpHost.Gives(HttpStatusCode.OK, "{\"object\":{\"sha\":\"" + New + "\"}}") };
        Assert.Equal(new UndoWebsiteLive.Version(New), await Host(http).LiveAheadAsync("github_pages", Repository));
        string address = ((string)Rules["liveVersion"]!).Split(' ')[1].Replace("<owner>/<name>", Repository);
        Assert.Equal(("GET", address, "Bearer " + Token), (http.Seen()[0].Method, http.Seen()[0].Address, http.Seen()[0].Authorization));
    }

    /// <summary>GitHub turns down a request that names no program, whatever its token.</summary>
    [Fact]
    public async Task EveryRequestToGitHubNamesPlantoir()
    {
        var names = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var http = new StandInHttpHost
        {
            Answer = (request, cancel) =>
            {
                string name = request.Headers.UserAgent.ToString();
                names.Enqueue(name);
                return name.Length == 0
                    ? StandInHttpHost.Gives(HttpStatusCode.Forbidden, "Request forbidden by administrative rules.")(request, cancel)
                    : StandInHttpHost.Gives(HttpStatusCode.OK, "{\"object\":{\"sha\":\"" + New + "\"}}")(request, cancel);
            },
        };
        Assert.Equal(new UndoWebsiteLive.Version(New), await Host(http).LiveAheadAsync("github_pages", Repository));
        Assert.NotNull(await Host(http).WhyTheRepositoryWasNotDeletedAsync(Repository, 1));
        Assert.Equal(3, names.Count);
        Assert.All(names, name => Assert.Equal("Plantoir", name));
    }

    [Fact]
    public void TheOnePageIsKnownByItsWholeMessage()
    {
        string Commit(string message) => new JsonObject { ["sha"] = New, ["commit"] = new JsonObject { ["message"] = message } }.ToJsonString();
        Assert.Equal(New, UndoWebsiteHostOverHttps.LastCommitIn(Commit("Plantoir one page")).OnePage);
        Assert.Null(UndoWebsiteHostOverHttps.LastCommitIn(Commit("Class website")).OnePage);
        Assert.IsType<UndoWebsiteLive.NotAnswered>(UndoWebsiteHostOverHttps.LastCommitIn("not json").Live);
    }

    // ---- The new website of an undone Roll Over ---------------------------------------------------

    /// <summary>Each case of the contract, from the two records to what is asked of GitHub.</summary>
    [Fact]
    public async Task TheNewWebsiteIsDeletedOnlyWhenTheContractSays()
    {
        JsonArray cases = Rules["removingTheWebsiteCases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        const string record = "ICS3U/.github_sites/section1.json";
        const string kept = "ICS3U/.github_sites/section1 (before Roll Over).json";
        foreach (JsonNode? c in cases)
        {
            string name = (string)c!["name"]!;
            string expect = (string)c["expect"]!;
            string root = Path.Combine(_builds, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "ICS3U", ".github_sites"));
            File.WriteAllText(Path.Combine(root, record), c["newRecord"]!.ToJsonString());
            if (c["keptRecord"] is { } last) File.WriteAllText(Path.Combine(root, kept), last.ToJsonString());

            var http = new StandInHttpHost
            {
                Answer = (request, cancel) =>
                {
                    bool asksWho = request.RequestUri!.AbsolutePath == "/user";
                    HttpStatusCode status = asksWho ? HttpStatusCode.OK
                                          : request.Method == HttpMethod.Delete ? HttpStatusCode.NoContent
                                          : (HttpStatusCode)(int)c["github"]!["status"]!;
                    string body = asksWho ? new JsonObject { ["login"] = (string)c["tokenIsFor"]! }.ToJsonString()
                                : c["github"]!["id"] is { } id ? "{\"id\":" + id.ToJsonString() + "}" : "{}";
                    return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
                },
            };
            var step = new UndoStep
            {
                Seq = 7, Readable = true, ActionKey = "rollOver", Course = "ICS3U", Section = 1,
                Ops = [new UndoOp { Kind = UndoOp.MoveApart, Readable = true, From = record, To = kept }],
            };
            UndoNewWebsiteQuestion? question = UndoNewWebsiteAfterRollOver.QuestionAfter(
                new UndoDeployOffer.Before(step, root, new Dictionary<string, string?>()),
                new UndoOutcome(UndoOutcomeKind.Undone, 7) { LeftApart = [record] }, "ICS3U", 1, () => Host(http));
            Assert.True((expect == "notOffered") == question is null, $"{name}: asked or not");
            if (question is null) continue;

            Assert.Equal("github_pages", question.Website.Destination);
            string? whyNot = await Host(http).WhyTheRepositoryWasNotDeletedAsync(question.Website.Site, question.Website.RepositoryNumber!.Value);
            Assert.True((expect == "notDeleted") == whyNot is not null, $"{name}: {whyNot ?? "deleted"}");
            Assert.True((expect == "delete") == http.Seen().Any(seen => seen.Method == "DELETE"), $"{name}: a deletion asked for or not");
            Assert.Equal("https://api.github.com/user", http.Seen()[0].Address);
            Assert.DoesNotContain(Token, whyNot ?? "", StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ARepositoryIsNeverDeletedWithoutItsNumber()
    {
        Assert.Equal("GitHub", UndoNewWebsiteAfterRollOver.HostName("github_pages"));
        var http = new StandInHttpHost();
        Assert.NotNull(Host(http).WhyTheSiteWasNotDeletedAsync("github_pages", Repository).GetAwaiter().GetResult());
        Assert.DoesNotContain(http.Seen(), seen => seen.Method == "DELETE");
    }
}
