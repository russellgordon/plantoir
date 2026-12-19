using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The HTTP layer the tests answer for (#1071 D3a2): no request leaves the
/// test. Every request is noted (method, address, the Authorization header)
/// and answered by <see cref="Answer"/>.
/// </summary>
internal sealed class StandInHttpHost : HttpMessageHandler
{
    private readonly object _guard = new();
    private readonly List<(string Method, string Address, string? Authorization, string? Body)> _seen = [];

    internal Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } =
        (request, cancel) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });

    internal List<(string Method, string Address, string? Authorization, string? Body)> Seen()
    {
        lock (_guard) return [.. _seen];
    }

    internal static Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Gives(HttpStatusCode status, string body = "{}") =>
        (request, cancel) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (_guard) _seen.Add((request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), body));
        return await Answer(request, cancellationToken);
    }
}

/// <summary>
/// #1071 D3a2 (the mac's <c>UndoWebsiteHostOverHTTPS</c> and
/// <c>UndoWebsiteSecrets</c>): the real host reads the live version and rolls
/// back through each host's own API with the deploy's own token, every request
/// limited, any failure no answer (never thrown), and the token in no line.
/// </summary>
public sealed class UndoWebsiteHostOverHttpsTests
{
    private const string NetlifyToken = "tok-NETLIFY-7f3a9c";
    private const string CloudflareToken = "tok-CLOUDFLARE-2b8e41";
    private const string AccountFromTheCredential = "acct-from-credential";

    private readonly StandInHttpHost _http = new();
    private readonly Dictionary<string, string> _credentials = new(StringComparer.Ordinal)
    {
        [UndoWebsiteSecrets.NetlifyTokenTarget] = NetlifyToken,
        [UndoWebsiteSecrets.CloudflareTokenTarget] = CloudflareToken,
        [UndoWebsiteSecrets.CloudflareAccountTarget] = AccountFromTheCredential,
    };

    private UndoWebsiteHostOverHttps Host(string accountSetting = "acct-1", TimeSpan? limit = null) =>
        new(() => accountSetting,
            new UndoWebsiteSecrets(target => _credentials.TryGetValue(target, out string? secret) ? secret : null),
            new HttpClient(_http) { Timeout = Timeout.InfiniteTimeSpan },
            limit);

    // ---- 1. The four calls --------------------------------------------------------

    [Fact]
    public async Task NetlifyLiveIsThePublishedDeploy()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK,
            "{\"id\":\"s-1\",\"deploy_id\":\"d-latest\",\"published_deploy\":{\"id\":\"d-9\",\"site_id\":\"s-1\"}}");
        Assert.Equal(new UndoWebsiteLive.Version("d-9"), await Host().LiveAheadAsync("netlify", "s-1"));
        Assert.Equal(new UndoWebsiteLive.Version("d-9"), Host().Live("netlify", "s-1"));
        var seen = _http.Seen();
        Assert.Equal(("GET", "https://api.netlify.com/api/v1/sites/s-1", "Bearer " + NetlifyToken), (seen[0].Method, seen[0].Address, seen[0].Authorization));
    }

    [Fact]
    public async Task CloudflareLiveIsTheCanonicalDeployment()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK,
            "{\"result\":{\"id\":\"proj\",\"latest_deployment\":{\"id\":\"cf-latest\"},\"canonical_deployment\":{\"id\":\"cf-9\"}}}");
        Assert.Equal(new UndoWebsiteLive.Version("cf-9"), await Host().LiveAheadAsync("cloudflare_pages", "p-1"));
        var seen = _http.Seen();
        Assert.Equal(("GET", "https://api.cloudflare.com/client/v4/accounts/acct-1/pages/projects/p-1", "Bearer " + CloudflareToken),
                     (seen[0].Method, seen[0].Address, seen[0].Authorization));
    }

    [Fact]
    public async Task TheAccountComesFromTheCredentialWhenSettingsHasNone()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK, "{\"result\":{\"canonical_deployment\":{\"id\":\"cf-9\"}}}");
        await Host(accountSetting: "  ").LiveAheadAsync("cloudflare_pages", "p-1");
        Assert.Equal("https://api.cloudflare.com/client/v4/accounts/" + AccountFromTheCredential + "/pages/projects/p-1", _http.Seen()[0].Address);
    }

    [Fact]
    public void NetlifyRollBackPostsToTheRestorePath()
    {
        Assert.True(Host().MakeLive("netlify", "s-1", "d-old"));
        var seen = _http.Seen();
        Assert.Equal(("POST", "https://api.netlify.com/api/v1/sites/s-1/deploys/d-old/restore", "Bearer " + NetlifyToken),
                     (seen[0].Method, seen[0].Address, seen[0].Authorization));
    }

    [Fact]
    public void CloudflareRollBackPostsToTheRollbackPath()
    {
        Assert.True(Host().MakeLive("cloudflare_pages", "p-1", "cf-old"));
        var seen = _http.Seen();
        Assert.Equal(("POST", "https://api.cloudflare.com/client/v4/accounts/acct-1/pages/projects/p-1/deployments/cf-old/rollback", "Bearer " + CloudflareToken),
                     (seen[0].Method, seen[0].Address, seen[0].Authorization));
    }

    [Fact]
    public void ASiteOrVersionIsEscapedInTheAddress()
    {
        Host().MakeLive("netlify", "s/1", "d 2");
        Assert.Equal("https://api.netlify.com/api/v1/sites/s%2F1/deploys/d%202/restore", _http.Seen()[0].Address);
    }

    // ---- 2. What a failure answers ------------------------------------------------

    [Fact]
    public async Task ASiteTheHostDoesNotKnowIsNothing()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.NotFound);
        Assert.IsType<UndoWebsiteLive.Nothing>(await Host().LiveAheadAsync("netlify", "s-1"));
    }

    [Fact]
    public async Task ASiteWithNothingPublishedIsNothing()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK, "{\"id\":\"s-1\",\"published_deploy\":null}");
        Assert.IsType<UndoWebsiteLive.Nothing>(await Host().LiveAheadAsync("netlify", "s-1"));
    }

    [Fact]
    public async Task AServerErrorOrAnUnreadableAnswerIsNotAnswered()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.InternalServerError);
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host().LiveAheadAsync("netlify", "s-1"));
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK, "not json");
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host().LiveAheadAsync("cloudflare_pages", "p-1"));
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK, "{\"success\":false}");
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host().LiveAheadAsync("cloudflare_pages", "p-1"));
    }

    [Fact]
    public async Task NoInternetIsNotAnsweredNeverThrown()
    {
        _http.Answer = (request, cancel) => throw new HttpRequestException("no route to host");
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host().LiveAheadAsync("netlify", "s-1"));
        Assert.IsType<UndoWebsiteLive.NotAnswered>(Host().Live("netlify", "s-1"));
        Assert.False(Host().MakeLive("netlify", "s-1", "d-old"));
    }

    [Fact]
    public void ARefusedRollBackIsFalse()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.UnprocessableEntity);
        Assert.False(Host().MakeLive("netlify", "s-1", "d-old"));
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.Forbidden);
        Assert.False(Host().MakeLive("cloudflare_pages", "p-1", "cf-old"));
    }

    [Fact]
    public async Task EveryRequestHasALimitAndAHostThatNeverAnswersIsNotAnswered()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), UndoWebsiteHostOverHttps.RequestLimit);
        _http.Answer = async (request, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        UndoWebsiteHostOverHttps host = Host(limit: TimeSpan.FromMilliseconds(200));
        UndoWebsiteLive ahead = await host.LiveAheadAsync("netlify", "s-1").WaitAsync(TimeSpan.FromSeconds(20));
        Assert.IsType<UndoWebsiteLive.NotAnswered>(ahead);
        UndoWebsiteLive inside = await Task.Run(() => host.Live("netlify", "s-1")).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.IsType<UndoWebsiteLive.NotAnswered>(inside);
        bool made = await Task.Run(() => host.MakeLive("netlify", "s-1", "d-old")).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.False(made);
    }

    [Fact]
    public async Task NoTokenIsNotAnsweredAndNoRequestIsMade()
    {
        _credentials.Clear();
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host().LiveAheadAsync("netlify", "s-1"));
        Assert.IsType<UndoWebsiteLive.NotAnswered>(Host().Live("cloudflare_pages", "p-1"));
        Assert.False(Host().MakeLive("netlify", "s-1", "d-old"));
        _credentials[UndoWebsiteSecrets.CloudflareTokenTarget] = CloudflareToken;
        Assert.IsType<UndoWebsiteLive.NotAnswered>(await Host(accountSetting: "").LiveAheadAsync("cloudflare_pages", "p-1"));
        Assert.False(Host(accountSetting: "").MakeLive("cloudflare_pages", "p-1", "cf-old"));
        Assert.Empty(_http.Seen());
    }

    [Fact]
    public void EachCredentialIsReadOncePerMove()
    {
        int reads = 0;
        var secrets = new UndoWebsiteSecrets(target => { Interlocked.Increment(ref reads); return target == UndoWebsiteSecrets.NetlifyTokenTarget ? NetlifyToken : null; });
        var host = new UndoWebsiteHostOverHttps(() => "", secrets, new HttpClient(_http), null);
        host.MakeLive("netlify", "s-1", "a");
        host.MakeLive("netlify", "s-1", "b");
        host.MakeLive("cloudflare_pages", "p-1", "c");
        host.MakeLive("cloudflare_pages", "p-1", "d");
        Assert.Equal(2, reads);
    }

    // ---- 3. The token in no line --------------------------------------------------

    [Fact]
    public async Task ARefusedUndoLeavesTheTokenInNoTrailLine()
    {
        using var scribe = new UndoScribe();
        var ops = new JsonArray
        {
            new JsonObject
            {
                ["kind"] = "external", ["target"] = "website:TST1O/section1/netlify",
                ["before"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-old" },
                ["after"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-new" },
            },
        };
        scribe.Append(scribe.BeginLine(1, ops, "A"));
        scribe.Event(1, "applied");
        _http.Answer = (request, cancel) => throw new HttpRequestException("refused for " + request.Headers.Authorization);
        var lines = new List<UndoTrailLine>();
        var places = new UndoMovePlaces(scribe.Places, Host());
        await places.ReadAheadAsync(scribe.Fold().Steps[1].Step);
        UndoOutcome outcome = new UndoDoor(scribe.Journal, scribe.Maintainers, trail: line => { lock (lines) lines.Add(line); }, places: places).Undo();

        Assert.Equal(UndoRefusalKind.CannotTellNow, outcome.Refusal?.Kind);
        Assert.NotEmpty(_http.Seen());
        // The menu's own "undo or redo refused" line for this outcome, and the alert it shows.
        var judged = new UndoMenuJudged { Backward = true, IsEnabled = true, Name = "Deploy", Seq = 1, Course = "TST1O", Section = 1 };
        lines.Add(EditUndoWording.RefusedTrailLine(judged, EditUndoWording.Reason(outcome) ?? "", outcome.ClearedTheList));
        EditUndoSaid? said = EditUndoWording.WhatToSay(outcome, true, judged);
        Assert.NotNull(said);
        foreach (UndoTrailLine line in lines)
        {
            string all = line.Words + " " + string.Join(" ", line.Kept ?? []) + " " + string.Join(" ", line.NoLongerInTheList ?? []);
            Assert.DoesNotContain(NetlifyToken, all, StringComparison.Ordinal);
        }
        Assert.DoesNotContain(NetlifyToken, said!.Title + " " + said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(NetlifyToken, outcome.Refusal?.Path ?? "", StringComparison.Ordinal);
    }

    // ---- 4. The app passes the real host ------------------------------------------

    [Fact]
    public void TheAppsEditMenuAndTheAssistantWindowPassTheRealHost()
    {
        EditUndoMenu menu = EditUndoMenu.ForTheApp(() => null);
        Assert.IsType<UndoWebsiteHostOverHttps>(menu.WebsiteHost);
        Assert.IsType<UndoWebsiteHostOverHttps>(menu.ForFolder("C:\\folder").WebsiteHost);
        Assert.IsType<UndoNoWebsiteHost>(new EditUndoMenu(() => null, folder => throw new InvalidOperationException()).WebsiteHost);
    }

    /// <summary>
    /// #1071 D3a2 fix (the mac's <c>EditUndoCommands.swift</c> near 409: a new
    /// <c>UndoWebsiteHostOverHTTPS</c> for every move): the app's menu, and the
    /// assistant window's, give each move a host of its own, so no token, and
    /// no failed read of one, is kept from one move to the next.
    /// </summary>
    [Fact]
    public void EveryMoveOfTheAppsMenuGetsAHostOfItsOwn()
    {
        EditUndoMenu menu = EditUndoMenu.ForTheApp(() => null);
        Assert.NotSame(menu.WebsiteHost, menu.WebsiteHost);
        EditUndoMenu assistant = menu.ForFolder("C:\\folder");
        Assert.NotSame(assistant.WebsiteHost, assistant.WebsiteHost);
    }

    /// <summary>
    /// #1071 D3a2's re-review (D5a's rider): through the move itself, one Undo
    /// Deploy makes exactly one host, and its read-ahead and its roll-back are
    /// asked of that same one (the tests above read the host directly, so they
    /// prove a new host per read, not one per move).
    /// </summary>
    [Fact]
    public async Task OneUndoDeployMakesExactlyOneHostAndUsesItForTheReadAndTheSwap()
    {
        using var scribe = new UndoScribe();
        var ops = new JsonArray
        {
            new JsonObject
            {
                ["kind"] = "external", ["target"] = "website:TST1O/section1/netlify",
                ["before"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-old" },
                ["after"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-new" },
            },
        };
        JsonObject begin = scribe.BeginLine(1, ops, "A");
        begin["step"]!["action"] = new JsonObject { ["key"] = UndoDeployOffer.DeployActionKey, ["arguments"] = new JsonObject() };
        begin["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
        scribe.Append(begin);
        scribe.Event(1, "applied");
        string folder = (string)scribe.WorkingFolder("A")["pathAtTheTime"]!;

        var made = new List<FakeWebsiteHost>();
        IUndoWebsiteHost MakeOne()
        {
            var host = new FakeWebsiteHost();
            host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
            lock (made) made.Add(host);
            return host;
        }
        var menu = new EditUndoMenu(() => folder, _ => new UndoForThisProcess(scribe.JournalFolder, null), website: MakeOne);
        await menu.Refresh();
        UndoMenuItem undo = menu.Shown(new UndoMenuFront(folder, "TST1O")).Undo;
        Assert.True(undo.IsEnabled);
        EditUndoChoice choice = await menu.Choose(true, undo, null);

        Assert.True(choice.MovedTheStep);
        // D5b asks the host about the Redo this Undo leaves on offer, with a host of its own, so
        // more than one host can be made here. The move's host is the one that rolled back: only
        // one host did, and that same host took the move's read.
        var hostsMade = new List<FakeWebsiteHost>();
        lock (made) hostsMade.AddRange(made);
        var hostsThatRolledBack = new List<FakeWebsiteHost>();
        foreach (FakeWebsiteHost host in hostsMade)
        {
            if (host.RollBacks().Count > 0) hostsThatRolledBack.Add(host);
        }
        FakeWebsiteHost only = Assert.Single(hostsThatRolledBack);
        List<string> calls = only.Calls();
        Assert.Contains("liveAhead netlify s-1", calls);
        Assert.Equal(["makeLive netlify s-1 d-old"], only.RollBacks());
    }

    /// <summary>
    /// #1071 D3a2 fix: the next move asks Credential Manager again. A token
    /// replaced between two moves (deploy.ps1 does that) is the one the second
    /// move sends, and a read that failed at the first move is read again at
    /// the next. No mac test checks this; the mac's new host per move is
    /// <c>EditUndoCommands.swift</c> near 409.
    /// </summary>
    [Fact]
    public void TheNextMoveReadsTheCredentialAgain()
    {
        const string replaced = "tok-NETLIFY-replaced-2b1e";
        int reads = 0;
        string? answer = null;
        bool failing = true;
        string? Read(string target)
        {
            Interlocked.Increment(ref reads);
            if (failing) throw new InvalidOperationException("cannot read");
            return target == UndoWebsiteSecrets.NetlifyTokenTarget ? answer : null;
        }
        var menu = new EditUndoMenu(() => null, folder => throw new InvalidOperationException(),
                                    website: () => new UndoWebsiteHostOverHttps(() => "", new UndoWebsiteSecrets(Read), new HttpClient(_http), null));

        Assert.False(menu.WebsiteHost.MakeLive("netlify", "s-1", "a"));
        Assert.Empty(_http.Seen());
        failing = false;
        answer = NetlifyToken;
        menu.WebsiteHost.MakeLive("netlify", "s-1", "b");
        answer = replaced;
        menu.WebsiteHost.MakeLive("netlify", "s-1", "c");

        List<(string Method, string Address, string? Authorization, string? Body)> seen = _http.Seen();
        Assert.Equal(2, seen.Count);
        Assert.Equal("Bearer " + NetlifyToken, seen[0].Authorization);
        Assert.Equal("Bearer " + replaced, seen[1].Authorization);
        Assert.Equal(3, reads);
    }

    // ---- #949 S7c1: deleting the new website after an Undo of Roll Over -------------

    /// <summary>The DELETE through the seam, as the question calls it.</summary>
    private Task<string?> Deleted(string destination, string site, string accountSetting = "acct-1") =>
        ((IUndoWebsiteHost)Host(accountSetting)).WhyTheSiteWasNotDeletedAsync(destination, site);

    [Fact]
    public async Task NetlifyDeleteGoesToTheSiteWithNoBody()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.OK);
        Assert.Null(await Deleted("netlify", "s-1"));
        var seen = Assert.Single(_http.Seen());
        Assert.Equal(("DELETE", "https://api.netlify.com/api/v1/sites/s-1", "Bearer " + NetlifyToken, (string?)null),
                     (seen.Method, seen.Address, seen.Authorization, seen.Body));
    }

    [Fact]
    public async Task CloudflareDeleteGoesToTheProject()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.NoContent);
        Assert.Null(await Deleted("cloudflare_pages", "p-1"));
        var seen = Assert.Single(_http.Seen());
        Assert.Equal(("DELETE", "https://api.cloudflare.com/client/v4/accounts/acct-1/pages/projects/p-1", "Bearer " + CloudflareToken),
                     (seen.Method, seen.Address, seen.Authorization));
    }

    [Fact]
    public async Task ASiteAlreadyGoneIsDeleted()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.NotFound);
        Assert.Null(await Deleted("netlify", "s-1"));
    }

    [Fact]
    public async Task NotDeletedSaysWhyAndNeverTheToken()
    {
        _http.Answer = StandInHttpHost.Gives(HttpStatusCode.Forbidden, "{\"message\":\"" + NetlifyToken + "\"}");
        string? refused = await Deleted("netlify", "s-1");
        Assert.Equal("the host answered 403", refused);

        _http.Answer = (request, cancel) => throw new HttpRequestException("no route for " + NetlifyToken);
        string? noAnswer = await Deleted("netlify", "s-1");
        Assert.Equal("did not answer", noAnswer);

        _credentials.Remove(UndoWebsiteSecrets.CloudflareAccountTarget);
        int before = _http.Seen().Count;
        Assert.Equal("no account", await Deleted("cloudflare_pages", "p-1", accountSetting: ""));

        _credentials.Remove(UndoWebsiteSecrets.NetlifyTokenTarget);
        Assert.Equal("no token", await Deleted("netlify", "s-1"));
        Assert.Equal(before, _http.Seen().Count);

        foreach (string? why in new[] { refused, noAnswer })
        {
            Assert.DoesNotContain(NetlifyToken, why!);
            Assert.DoesNotContain("s-1", why!);
        }
    }
}
