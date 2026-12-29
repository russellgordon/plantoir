using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// A web host the tests answer for (#1071 D3a1): what each site shows, the
/// roll-backs asked of it in order, and whether the list's lock was free at
/// every call. Never a real host. Shared with the move's thread: one lock.
/// </summary>
internal sealed class FakeWebsiteHost : IUndoWebsiteHost
{
    private readonly object _guard = new();
    private readonly Dictionary<string, UndoWebsiteLive> _shows = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refuses = new(StringComparer.Ordinal);
    private readonly List<string> _calls = [];

    internal Func<bool>? LockIsFree { get; set; }
    internal Action? AtEveryRollBack { get; set; }
    /// <summary>Readings (never a roll-back) asked while the list's lock was held.</summary>
    internal int CallsWhileTheLockWasHeld { get; private set; }

    internal void Show(string destination, string site, UndoWebsiteLive live) { lock (_guard) _shows[destination + "/" + site] = live; }
    internal void RefuseRollBacks(string destination) { lock (_guard) _refuses.Add(destination); }
    internal UndoWebsiteLive? Shown(string destination, string site) { lock (_guard) return _shows.GetValueOrDefault(destination + "/" + site); }
    internal List<string> RollBacks() { lock (_guard) return _calls.Where(call => call.StartsWith("makeLive", StringComparison.Ordinal)).ToList(); }
    internal List<string> Calls() { lock (_guard) return [.. _calls]; }

    private void Note(string call)
    {
        bool free = LockIsFree?.Invoke() ?? true;
        lock (_guard)
        {
            _calls.Add(call);
            if (!free && !call.StartsWith("makeLive", StringComparison.Ordinal)) CallsWhileTheLockWasHeld++;
        }
    }

    public UndoWebsiteLive Live(string destination, string site)
    {
        Note("live " + destination + " " + site);
        return Shown(destination, site) ?? new UndoWebsiteLive.Nothing();
    }

    public bool MakeLive(string destination, string site, string version)
    {
        AtEveryRollBack?.Invoke();
        Note("makeLive " + destination + " " + site + " " + version);
        lock (_guard)
        {
            if (_refuses.Contains(destination)) return false;
            _shows[destination + "/" + site] = new UndoWebsiteLive.Version(version);
            return true;
        }
    }

    // ---- #669: a kept website sent to GitHub Pages again ------------------------------

    /// <summary>Every kept version asked to be sent again, in order.</summary>
    internal List<UndoPutBackRequest> PutBacks { get; } = [];
    /// <summary>GitHub does not take a kept version.</summary>
    internal bool RefusesPutBacks { get; set; }
    /// <summary>Called at every put-back, before it answers (a test changes the website there).</summary>
    internal Action? AtEveryPutBack { get; set; }

    public bool PutBack(UndoPutBackRequest request)
    {
        AtEveryPutBack?.Invoke();
        lock (_guard)
        {
            PutBacks.Add(request);
            if (RefusesPutBacks) return false;
            _shows["github_pages/" + request.Repository] = new UndoWebsiteLive.Version(request.Version);
            return true;
        }
    }

    public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site)
    {
        Note("liveAhead " + destination + " " + site);
        return Task.FromResult(Shown(destination, site) ?? new UndoWebsiteLive.Nothing());
    }

    // ---- #1071 D4c1: the one page stood in ----------------------------------------

    /// <summary>The version each stand-in makes (null: the default, nothing made); Netlify's is a draft, Cloudflare's live at once.</summary>
    internal string? StandInVersion { get; set; }
    /// <summary>Each page's files as they were at its upload, by file name.</summary>
    internal List<Dictionary<string, string>> PagesUploaded { get; } = [];
    /// <summary>Stand-ins asked while the list's lock was held.</summary>
    internal int StandInsWhileTheLockWasHeld { get; private set; }

    /// <summary>Called at every stand-in, before it answers (a test reads the step's state there).</summary>
    internal Action? AtEveryStandIn { get; set; }

    public string? StandIn(string destination, string site, UndoOnePage page)
    {
        AtEveryStandIn?.Invoke();
        bool free = LockIsFree?.Invoke() ?? true;
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.Exists(page.Folder) ? Directory.GetFiles(page.Folder) : [])
            files[Path.GetFileName(file)] = File.ReadAllText(file);
        lock (_guard)
        {
            _calls.Add("standIn " + destination + " " + site);
            if (!free) StandInsWhileTheLockWasHeld++;
            PagesUploaded.Add(files);
            if (StandInVersion is not { } version) return null;
            if (LoseTheAnswer && !TheLostUploadLands) return null;
            if (destination != "netlify") _shows[destination + "/" + site] = new UndoWebsiteLive.Version(version);
            // The real upload carries the one page's message.
            _onePages.Add(version);
            return LoseTheAnswer ? null : version;
        }
    }

    // ---- #1071 D4c3: the one page known by its message -------------------------------

    private readonly HashSet<string> _onePages = new(StringComparer.Ordinal);

    /// <summary>The upload's answer never comes back (the launcher says nothing usable).</summary>
    internal bool LoseTheAnswer { get; set; }
    /// <summary>With <see cref="LoseTheAnswer"/>: whether the upload still went live (false: it never landed).</summary>
    internal bool TheLostUploadLands { get; set; } = true;

    /// <summary>A version that carries the one page's message.</summary>
    internal void Mark(string version) { lock (_guard) _onePages.Add(version); }

    /// <summary>How many read-backs in a row, from the next one, meet a host that does not answer (it answers after them).</summary>
    internal int ReadBacksNotAnswered { get; set; }

    public UndoWebsiteReadBack ReadBack(string destination, string site)
    {
        Note("readBack " + destination + " " + site);
        lock (_guard)
        {
            if (ReadBacksNotAnswered > 0)
            {
                ReadBacksNotAnswered--;
                return new(new UndoWebsiteLive.NotAnswered(), false);
            }
            UndoWebsiteLive live = _shows.GetValueOrDefault(destination + "/" + site) ?? new UndoWebsiteLive.Nothing();
            return new(live, destination != "netlify" && live is UndoWebsiteLive.Version version && _onePages.Contains(version.Id));
        }
    }

    public Task<UndoWebsiteReadBack> ReadBackAsync(string destination, string site) => Task.FromResult(ReadBack(destination, site));
}

/// <summary>
/// #1071 D3a1 (Windows' copy of the mac's D4a, with D4b's MEDIUM 2 built in):
/// Undo Deploy and Redo Deploy make a website's versions live through one
/// seam, website legs first in op order, each read again just before it is
/// set, a leg turned down setting the legs already rolled back the other way,
/// and no host asked while the list's lock is held.
/// </summary>
public sealed class UndoDeployWebHostTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";
    private const string Cloudflare = "website:TST1O/section1/cloudflare_pages";
    private const string Page = "courses/TST1O/Section 1/Classes/first.md";
    private static readonly byte[] PageBefore = "---\ntitle: first\n---\nold\n"u8.ToArray();
    private static readonly byte[] PageAfter = "---\ntitle: first\n---\nnew\n"u8.ToArray();

    private readonly UndoScribe _scribe = new();
    private readonly FakeWebsiteHost _host = new();

    public void Dispose() => _scribe.Dispose();

    // ---- The step and the move ------------------------------------------------------

    private static JsonObject Version(string key, string site, string version) => new() { [key] = site, ["version"] = version };

    private static JsonObject WebsiteOp(string target, JsonNode? before, JsonObject after) => new()
    {
        ["kind"] = "external", ["target"] = target, ["before"] = before, ["after"] = after,
    };

    private static JsonObject NetlifyOp(string before = "d-old") => WebsiteOp(Netlify, Version("site", "s-1", before), Version("site", "s-1", "d-new"));

    private static JsonObject CloudflareOp() => WebsiteOp(Cloudflare, Version("project", "p-1", "cf-old"), Version("project", "p-1", "cf-new"));

    /// <summary>A deploy step as made: the page as the deploy left it, the host showing the deploy.</summary>
    private void Deployed(bool withThePage, params JsonObject[] websiteOps)
    {
        var ops = new JsonArray();
        if (withThePage)
        {
            _scribe.WritePage("A", Page, PageAfter);
            foreach (JsonNode? op in _scribe.OpsFor(Page, PageBefore, PageAfter)) ops.Add(op!.DeepClone());
        }
        foreach (JsonObject op in websiteOps) ops.Add(op);
        _scribe.Append(_scribe.BeginLine(1, ops, "A"));
        _scribe.Event(1, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.Version("cf-new"));
    }

    private UndoJournal AnotherProcessesList() =>
        new(_scribe.JournalFolder, _scribe.Clock, process => true, step => true, memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    private bool TheLockIsFree()
    {
        try
        {
            AnotherProcessesList().WithLock(_ => { }, wait: TimeSpan.Zero);
            return true;
        }
        catch (UndoJournalException error) when (error.Failure == UndoJournalFailure.LockBusy)
        {
            return false;
        }
    }

    /// <summary>The move as the Edit menu makes it: the websites read ahead, awaited, then the door.</summary>
    private async Task<UndoOutcome> Choose(bool backward, long seq = 1)
    {
        var places = new UndoMovePlaces(_scribe.Places, _host);
        await places.ReadAheadAsync(_scribe.Fold().Steps[seq].Step);
        var door = new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: places);
        return backward ? door.Undo() : door.Redo();
    }

    private static EditUndoSaid? Said(UndoOutcome outcome, bool backward) =>
        EditUndoWording.WhatToSay(outcome, backward, new UndoMenuJudged { Backward = backward, IsEnabled = true, Name = "Deploy", Seq = 1, Course = "TST1O", Section = 1 });

    private bool StepIsOnTheList() => _scribe.Fold().Steps.TryGetValue(1, out UndoFoldedStep? step) && step.IsOnTheList;

    // ---- 1. Undo and Redo put the versions live ------------------------------------

    [Fact]
    public async Task UndoDeployMakesTheEarlierNetlifyVersionLive()
    {
        Deployed(false, NetlifyOp());
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoOutcomeKind.Undone, outcome.Kind);
        Assert.Equal(["makeLive netlify s-1 d-old"], _host.RollBacks());
        Assert.Null(Said(outcome, backward: true));
    }

    [Fact]
    public async Task UndoDeployRollsCloudflareBack()
    {
        Deployed(false, CloudflareOp());
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(["makeLive cloudflare_pages p-1 cf-old"], _host.RollBacks());
    }

    [Fact]
    public async Task RedoDeployMakesTheDeploysVersionLiveAgain()
    {
        Deployed(false, NetlifyOp());
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        UndoOutcome redone = await Choose(backward: false);
        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Equal(["makeLive netlify s-1 d-old", "makeLive netlify s-1 d-new"], _host.RollBacks());
        Assert.Null(Said(redone, backward: false));
    }

    [Fact]
    public async Task TwoDestinationsAreBothPutBackInOpOrderBeforeThePage()
    {
        Deployed(true, NetlifyOp(), CloudflareOp());
        var pageAtEachRollBack = new List<string?>();
        _host.AtEveryRollBack = () => pageAtEachRollBack.Add(UndoTestSupportText(_scribe.Page("A", Page)));
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        Assert.Equal(["makeLive netlify s-1 d-old", "makeLive cloudflare_pages p-1 cf-old"], _host.RollBacks());
        Assert.Equal([UndoTestSupportText(PageAfter), UndoTestSupportText(PageAfter)], pageAtEachRollBack);
        Assert.Equal(PageBefore, _scribe.Page("A", Page));
    }

    /// <summary>
    /// The mac's <c>testAfterUndoDeployTheRecordOffersNoDeploy</c> (D3a1's
    /// review, LOW 2): after Undo Deploy the deploy's fragment is set aside,
    /// so the website record no longer holds the deploy, and an Undo of a
    /// change the deploy carried offers no deploy.
    /// </summary>
    [Fact]
    public async Task AfterUndoDeployTheRecordOffersNoDeploy()
    {
        const string Fragment = "courses/TST1O/.publish_state/section1.published-pages/20261218T190000Z-netlify.json";
        byte[] fragmentBytes = "{\"version\":\"1\",\"course\":\"TST1O\",\"section\":1,\"buildId\":\"b\",\"places\":[\"index\"]}"u8.ToArray();
        _scribe.WritePage("A", Fragment, fragmentBytes);
        var ops = new JsonArray();
        foreach (JsonNode? op in _scribe.OpsFor(Fragment, null, fragmentBytes)) ops.Add(op!.DeepClone());
        ops.Add(NetlifyOp());
        _scribe.Append(_scribe.BeginLine(1, ops, "A"));
        _scribe.Event(1, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        string recordFolder = UndoWebsite.RecordFolder(_scribe.FullPath("A", "courses/TST1O"), 1);
        UndoWebsiteMove move = new("courses/TST1O/index.md", VisibleBefore: true, VisibleAfter: false);
        Assert.Equal(UndoWebsiteAnswer.OfferToDeploy, OfferFor(recordFolder, move));

        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);

        Assert.Empty(RecordIn(recordFolder));
        Assert.Equal(UndoWebsiteAnswer.NoOffer, OfferFor(recordFolder, move));
    }

    private static List<UndoWebsiteFragment> RecordIn(string recordFolder)
    {
        var record = new List<UndoWebsiteFragment>();
        if (!Directory.Exists(recordFolder)) return record;
        foreach (string file in Directory.EnumerateFiles(recordFolder))
            record.Add(new UndoWebsiteFragment(Path.GetFileName(file), UndoWebsite.ReadPlaces(file)));
        return record;
    }

    private static UndoWebsiteAnswer OfferFor(string recordFolder, UndoWebsiteMove move) =>
        UndoWebsite.Answer([move], changesMoreThanVisibility: false, RecordIn(recordFolder), ["netlify"], []);

    private static string? UndoTestSupportText(byte[]? bytes) => bytes is null ? null : System.Text.Encoding.UTF8.GetString(bytes);

    // ---- 2. The three refusals ------------------------------------------------------

    [Fact]
    public async Task AWebsiteChangedSinceIsRefusedWithTheFirstAlertAndClearsTheList()
    {
        Deployed(true, NetlifyOp());
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-later"));
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal?.Kind);
        Assert.Equal(UndoDeployStep.AlertClearsTheList(UndoDeployAlert.ChangedSince), outcome.ClearedTheList);
        Assert.False(StepIsOnTheList());
        Assert.Equal(UndoDeployStep.AlertWords(UndoDeployAlert.ChangedSince, redo: false, Netlify), (Said(outcome, true)!.Title, Said(outcome, true)!.Message));
        Assert.Empty(_host.RollBacks());
        Assert.Equal(PageAfter, _scribe.Page("A", Page));
    }

    [Fact]
    public async Task ASiteGoneIsChangedSince()
    {
        Deployed(false, NetlifyOp());
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Nothing());
        Assert.Equal(UndoRefusalKind.ChangedSince, (await Choose(backward: true)).Refusal?.Kind);
    }

    [Fact]
    public async Task AHostNotAnsweringGivesTheSecondAlertKeepsTheListAndChangesNothing()
    {
        Deployed(true, CloudflareOp());
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.NotAnswered());
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.CannotTellNow, outcome.Refusal?.Kind);
        Assert.False(outcome.ClearedTheList);
        Assert.True(StepIsOnTheList());
        (string Title, string Message) words = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: false, Cloudflare)!.Value;
        Assert.Equal(new EditUndoSaid(words.Title, words.Message), Said(outcome, true));
        Assert.Contains("Cloudflare did not answer", words.Message, StringComparison.Ordinal);
        Assert.Equal(PageAfter, _scribe.Page("A", Page));
    }

    [Fact]
    public async Task AnUnknownBeforeSaysItCouldNotTellAndClearsTheList()
    {
        Deployed(false, WebsiteOp(Netlify, JsonValue.Create(UndoDeployStep.UnknownBefore), Version("site", "s-1", "d-new")));
        UndoOutcome outcome = await Choose(backward: true);
        Assert.True(outcome.Refusal?.WebsiteBeforeUnknown);
        Assert.True(outcome.ClearedTheList);
        Assert.Equal(UndoDeployStep.AlertWords(UndoDeployAlert.BeforeUnknown, redo: false, Netlify), (Said(outcome, true)!.Title, Said(outcome, true)!.Message));
        Assert.Empty(_host.RollBacks());
    }

    [Fact]
    public async Task AnUnknownBeforeWithALaterDeployLiveIsChangedSince()
    {
        Deployed(false, WebsiteOp(Netlify, JsonValue.Create(UndoDeployStep.UnknownBefore), Version("site", "s-1", "d-new")));
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-later"));
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal?.Kind);
        Assert.False(outcome.Refusal?.WebsiteBeforeUnknown);
    }

    // A first deploy's Undo stands its one page in: UndoFirstDeployStandInTests (#1071 D4c1).

    [Fact]
    public async Task ARedoChangedSinceShowsNoAlert()
    {
        Deployed(false, NetlifyOp());
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-later"));
        UndoOutcome outcome = await Choose(backward: false);
        Assert.Equal(UndoRefusalKind.ChangedSince, outcome.Refusal?.Kind);
        Assert.Null(Said(outcome, backward: false));
    }

    [Fact]
    public async Task ARedoNotAnsweredGivesRedosWords()
    {
        Deployed(false, NetlifyOp());
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.NotAnswered());
        UndoOutcome outcome = await Choose(backward: false);
        (string Title, string Message) words = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: true, Netlify)!.Value;
        Assert.Equal(new EditUndoSaid(words.Title, words.Message), Said(outcome, backward: false));
    }

    // ---- 3. A leg turned down -------------------------------------------------------

    [Fact]
    public async Task TheSecondLegTurnedDownSetsTheFirstBackAndKeepsTheList()
    {
        Deployed(true, NetlifyOp(), CloudflareOp());
        _host.RefuseRollBacks("cloudflare_pages");
        UndoOutcome outcome = await Choose(backward: true);
        Assert.Equal(UndoRefusalKind.CouldNotWrite, outcome.Refusal?.Kind);
        Assert.Equal(Cloudflare, outcome.Refusal?.Path);
        Assert.False(outcome.ClearedTheList);
        Assert.True(StepIsOnTheList());
        Assert.Equal(["makeLive netlify s-1 d-old", "makeLive cloudflare_pages p-1 cf-old", "makeLive netlify s-1 d-new"], _host.RollBacks());
        Assert.Equal(new UndoWebsiteLive.Version("d-new"), _host.Shown("netlify", "s-1"));
        Assert.Equal(PageAfter, _scribe.Page("A", Page));
        (string Title, string Message) words = UndoDeployStep.AlertWords(UndoDeployAlert.HostDidNotAnswer, redo: false, Cloudflare)!.Value;
        Assert.Equal(new EditUndoSaid(words.Title, words.Message), Said(outcome, true));
    }

    // ---- 4. No host while the lock is held ------------------------------------------

    [Fact]
    public async Task NoHostIsReadWhileTheListsLockIsHeld()
    {
        Deployed(true, NetlifyOp(), CloudflareOp());
        // The probe sees the lock when it is held.
        _scribe.Journal.WithLock(_ => Assert.False(TheLockIsFree()));
        Assert.True(TheLockIsFree());
        _host.LockIsFree = TheLockIsFree;
        Assert.Equal(UndoOutcomeKind.Undone, (await Choose(backward: true)).Kind);
        int readings = 0;
        foreach (string call in _host.Calls())
        {
            Assert.False(call.StartsWith("live ", StringComparison.Ordinal), "read inside the lock: " + call);
            if (call.StartsWith("liveAhead", StringComparison.Ordinal)) readings++;
        }
        Assert.Equal(2, readings);
        Assert.Equal(0, _host.CallsWhileTheLockWasHeld);
    }

    // ---- 5. The seam's default ------------------------------------------------------

    [Fact]
    public async Task NoHostAnswersNothingSoTheUndoIsRefusedAndTheListKept()
    {
        Deployed(false, NetlifyOp());
        var places = new UndoMovePlaces(_scribe.Places, new UndoNoWebsiteHost());
        await places.ReadAheadAsync(_scribe.Fold().Steps[1].Step);
        UndoOutcome outcome = new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: places).Undo();
        Assert.Equal(UndoRefusalKind.CannotTellNow, outcome.Refusal?.Kind);
        Assert.True(StepIsOnTheList());
    }
}
