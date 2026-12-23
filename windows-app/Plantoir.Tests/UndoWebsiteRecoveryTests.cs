using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D3b (the mac's <c>UndoDeployWebHostTests</c> 613-757): a step in
/// flight whose process is gone and which sets a website is settled through
/// the host, in the background, one run per list, the host read with the list
/// free, a host that did not answer asked again only on the schedule.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoWebsiteRecoveryTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";

    private readonly UndoScribe _scribe = new();
    private readonly FakeWebsiteHost _host = new();

    public void Dispose()
    {
        UndoWebsiteRecovery.UseHost(null);
        _scribe.Dispose();
    }

    // ---- The step cut off -----------------------------------------------------------

    private static JsonObject Version(string version) => new() { ["site"] = "s-1", ["version"] = version };

    /// <summary>A deploy step (d-old to d-new), then an Undo or a Redo of it by a process now gone, cut off in flight.</summary>
    private void CutOff(string moving)
    {
        var ops = new JsonArray { new JsonObject { ["kind"] = "external", ["target"] = Netlify, ["before"] = Version("d-old"), ["after"] = Version("d-new") } };
        _scribe.Append(_scribe.BeginLine(1, ops, "A", pid: UndoScribe.AProcessThatIsGone));
        _scribe.Event(1, "applied");
        if (moving == "redoing")
        {
            _scribe.Event(1, "undoing", new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) });
            _scribe.Event(1, "undone");
        }
        _scribe.Event(1, moving, new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) });
    }

    private UndoDoor DoorWith(IUndoExternalPlaces places) => new(_scribe.Journal, _scribe.Maintainers, places: places);

    private Task? Start() => UndoWebsiteRecovery.StartSettling(_scribe.Journal, DoorWith, _scribe.Places);

    private async Task Settle()
    {
        Task? running = Start();
        Assert.NotNull(running);
        await running!;
    }

    private UndoStepState State() => _scribe.Fold().Steps[1].State;

    private bool TheLockIsFree()
    {
        var another = new UndoJournal(_scribe.JournalFolder, _scribe.Clock, process => true, step => true, memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
        try
        {
            another.WithLock(_ => { }, wait: TimeSpan.Zero);
            return true;
        }
        catch (UndoJournalException error) when (error.Failure == UndoJournalFailure.LockBusy)
        {
            return false;
        }
    }

    // ---- 1. Settled by the next launch ----------------------------------------------

    [Fact]
    public async Task AnUndoCutOffAfterTheWebsiteIsSettledByTheNextLaunch()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        UndoWebsiteRecovery.UseHost(() => _host);

        await Settle();

        Assert.Equal(UndoStepState.Undone, State());
        Assert.Equal(1, _scribe.Offer().Redo.Seq);
    }

    [Fact]
    public async Task AnUndoCutOffBeforeTheWebsiteFailsBackToDone()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        UndoWebsiteRecovery.UseHost(() => _host);

        await Settle();

        Assert.Equal(UndoStepState.Done, State());
        Assert.Equal(1, _scribe.Offer().Undo.Seq);
        Assert.Equal(new UndoWebsiteLive.Version("d-new"), _host.Shown("netlify", "s-1"));
    }

    [Fact]
    public async Task ARedoCutOffAfterTheHostMadeTheDeployLiveAgainIsSettledForward()
    {
        CutOff("redoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        UndoWebsiteRecovery.UseHost(() => _host);

        await Settle();

        Assert.Equal(UndoStepState.Done, State());
        Assert.Empty(_host.RollBacks());
    }

    // ---- 2. No host -------------------------------------------------------------------

    [Fact]
    public async Task NoHostLeavesTheCutOffUndoForTheNextTry()
    {
        CutOff("undoing");
        UndoWebsiteRecovery.UseHost(null);
        Assert.Null(Start());
        Assert.Equal(UndoStepState.Undoing, State());

        var notAnswering = new FakeWebsiteHost();
        notAnswering.Show("netlify", "s-1", new UndoWebsiteLive.NotAnswered());
        UndoWebsiteRecovery.UseHost(() => notAnswering);
        await Settle();

        Assert.Equal(UndoStepState.Undoing, State());
        Assert.Single(UndoWebsiteRecovery.CutOffWebsiteSteps(_scribe.Journal));
    }

    [Fact]
    public async Task TheDoorsRecoveryStartsTheSettlingWithTheRealPlacesNotTheDefault()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        UndoWebsiteRecovery.UseHost(() => _host);

        new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: _scribe.Places).Recover();
        await UndoWebsiteRecovery.EverySettlingNow();

        Assert.Equal(UndoStepState.Undone, State());
    }

    // ---- 3. The host read with the list free ------------------------------------------

    [Fact]
    public async Task TheBackgroundSettlingReadsTheHostWithTheListFree()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        _host.LockIsFree = TheLockIsFree;
        UndoWebsiteRecovery.UseHost(() => _host);

        await Settle();

        Assert.Equal(UndoStepState.Undone, State());
        Assert.NotEmpty(_host.Calls());
        Assert.Equal(0, _host.CallsWhileTheLockWasHeld);
    }

    // ---- 4. The schedule --------------------------------------------------------------

    [Fact]
    public async Task AHostThatDidNotAnswerIsAskedAgainOnlyOnTheSchedule()
    {
        CutOff("undoing");
        var notAnswering = new FakeWebsiteHost();
        notAnswering.Show("netlify", "s-1", new UndoWebsiteLive.NotAnswered());
        UndoWebsiteRecovery.UseHost(() => notAnswering);

        await Settle();
        int callsAfterTheFirstTry = notAnswering.Calls().Count;
        Assert.True(callsAfterTheFirstTry > 0);
        await Settle();

        Assert.Equal(callsAfterTheFirstTry, notAnswering.Calls().Count);
        Assert.Equal(UndoStepState.Undoing, State());

        _scribe.Clock.Advance(UndoProcessMemory.FirstRetry);
        await Settle();
        Assert.True(notAnswering.Calls().Count > callsAfterTheFirstTry);
    }

    [Fact]
    public async Task AHostThatAnsweredClearsTheSchedule()
    {
        CutOff("undoing");
        string key = UndoWebsiteRecovery.ScheduleKey(_scribe.Journal);
        var notAnswering = new FakeWebsiteHost();
        notAnswering.Show("netlify", "s-1", new UndoWebsiteLive.NotAnswered());
        UndoWebsiteRecovery.UseHost(() => notAnswering);
        await Settle();
        Assert.False(_scribe.Journal.Memory.RefusedSwapIsDue(key, _scribe.Clock.GetUtcNow()));

        _scribe.Clock.Advance(UndoProcessMemory.FirstRetry);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        UndoWebsiteRecovery.UseHost(() => _host);
        await Settle();
        Assert.Equal(UndoStepState.Undone, State());

        // Forgotten: one refusal now waits one minute again, not two.
        DateTimeOffset now = _scribe.Clock.GetUtcNow();
        _scribe.Journal.Memory.NoteARefusedSwap(key, now);
        Assert.True(_scribe.Journal.Memory.RefusedSwapIsDue(key, now + UndoProcessMemory.FirstRetry));
    }

    // ---- One run per list; nothing awaits it --------------------------------------------

    [Fact]
    public async Task TwoSettlingsOfOneFolderAtOnceRunOnce()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        var inTheHost = new ManualResetEventSlim(false);
        var letGo = new ManualResetEventSlim(false);
        var blocking = new BlockingWebsiteHost(_host, inTheHost, letGo);
        UndoWebsiteRecovery.UseHost(() => blocking);

        Task? first = Start();
        Assert.NotNull(first);
        Assert.True(inTheHost.Wait(TimeSpan.FromSeconds(30)));
        Assert.Null(Start());
        letGo.Set();
        await first!;

        Assert.Equal(1, blocking.ReadsAhead);
        Assert.Equal(UndoStepState.Undone, State());
        Assert.NotNull(Start());
        await UndoWebsiteRecovery.EverySettlingNow();
    }

    [Fact]
    public async Task TheCallerGoesOnWithoutAwaitingTheSettling()
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        var inTheHost = new ManualResetEventSlim(false);
        var letGo = new ManualResetEventSlim(false);
        UndoWebsiteRecovery.UseHost(() => new BlockingWebsiteHost(_host, inTheHost, letGo));

        // The door's recovery returns while the host is still being read.
        new UndoDoor(_scribe.Journal, _scribe.Maintainers, places: _scribe.Places).Recover();
        Assert.True(inTheHost.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(UndoStepState.Undoing, State());
        letGo.Set();
        await UndoWebsiteRecovery.EverySettlingNow();
        Assert.Equal(UndoStepState.Undone, State());
    }

    private sealed class BlockingWebsiteHost(IUndoWebsiteHost host, ManualResetEventSlim inTheHost, ManualResetEventSlim letGo) : IUndoWebsiteHost
    {
        private int _readsAhead;

        internal int ReadsAhead => Volatile.Read(ref _readsAhead);

        public UndoWebsiteLive Live(string destination, string site) => host.Live(destination, site);

        public bool MakeLive(string destination, string site, string version) => host.MakeLive(destination, site, version);

        public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site)
        {
            Interlocked.Increment(ref _readsAhead);
            inTheHost.Set();
            letGo.Wait(TimeSpan.FromSeconds(30));
            return host.LiveAheadAsync(destination, site);
        }
    }

    // ---- #1071 D4c2: a cut-off Undo of a first deploy is judged by its one page ------

    /// <summary>A section's first deploy, then an Undo by a process now gone, cut off after its one page went live; <paramref name="named"/> on the undoing line.</summary>
    private void FirstDeployUndoCutOff(bool named)
    {
        _scribe.WritePage("A", "courses/TST1O/Section 1/Classes/first.md", "---\ntitle: first\n---\nnew\n"u8.ToArray());
        var ops = new JsonArray { new JsonObject { ["kind"] = "external", ["target"] = Netlify, ["before"] = null, ["after"] = Version("d-new") } };
        _scribe.Append(_scribe.BeginLine(1, ops, "A", pid: UndoScribe.AProcessThatIsGone));
        _scribe.Event(1, "applied");
        var undoing = new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) };
        if (named) undoing["stoodIn"] = new JsonObject { [Netlify] = Version("one-page-1") };
        _scribe.Event(1, "undoing", undoing);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("one-page-1"));
        UndoWebsiteRecovery.UseHost(() => _host);
    }

    [Fact]
    public async Task ACutOffUndoIsJudgedByTheStoodInItsLinesName()
    {
        FirstDeployUndoCutOff(named: true);
        await Settle();
        Assert.Equal(UndoStepState.Undone, State());
        Assert.Equal(1, _scribe.Offer().Redo.Seq);
        Assert.Empty(_host.RollBacks());
    }

    [Fact]
    public async Task ACutOffUndoWhoseLinesNameNoOnePageIsNotGuessed()
    {
        FirstDeployUndoCutOff(named: false);
        await Settle();
        Assert.NotEqual(UndoStepState.Undone, State());
        Assert.Empty(_host.RollBacks());
        // Netlify's draft is always named before its swap: its message is never asked.
        Assert.DoesNotContain(_host.Calls(), call => call.StartsWith("readBack", StringComparison.Ordinal));
    }

    // ---- #1071 D4c3: a cut-off Cloudflare Undo known by the one page's message ------

    private const string Cloudflare = "website:TST1O/section1/cloudflare_pages";

    /// <summary>A Cloudflare first deploy, then an Undo by a process now gone, cut off mid-upload: no line names its page; <paramref name="live"/> is live.</summary>
    private void CloudflareFirstDeployUndoCutOff(string live)
    {
        _scribe.WritePage("A", "courses/TST1O/Section 1/Classes/first.md", "---\ntitle: first\n---\nnew\n"u8.ToArray());
        var after = new JsonObject { ["project"] = "p-1", ["version"] = "cf-new" };
        var ops = new JsonArray { new JsonObject { ["kind"] = "external", ["target"] = Cloudflare, ["before"] = null, ["after"] = after } };
        _scribe.Append(_scribe.BeginLine(1, ops, "A", pid: UndoScribe.AProcessThatIsGone));
        _scribe.Event(1, "applied");
        _scribe.Event(1, "undoing", new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) });
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.Version(live));
        UndoWebsiteRecovery.UseHost(() => _host);
    }

    [Fact]
    public async Task ACutOffCloudflareUndoIsKnownByTheOnePagesMessage()
    {
        CloudflareFirstDeployUndoCutOff("one-page-7");
        _host.Mark("one-page-7");
        await Settle();
        Assert.Equal(UndoStepState.Undone, State());
        Assert.Equal(1, _scribe.Offer().Redo.Seq);
        Assert.Empty(_host.RollBacks());
        Assert.Contains("readBack cloudflare_pages p-1", _host.Calls());
    }

    /// <summary>D4c3's LOW 1: a message read that fails is noted and is the only read, so the step waits its turn instead of being called changed by hand.</summary>
    [Fact]
    public async Task ACutOffCloudflareUndoWhoseReadBackFailsOnceIsLeftForTheNextTry()
    {
        CloudflareFirstDeployUndoCutOff("one-page-7");
        _host.Mark("one-page-7");
        _host.ReadBacksNotAnswered = 1;
        await Settle();
        Assert.True(_scribe.Fold().Steps[1].IsInFlight);
        Assert.False(_scribe.Journal.Memory.RefusedSwapIsDue(UndoWebsiteRecovery.ScheduleKey(_scribe.Journal), _scribe.Journal.Now));
        Assert.Equal(["readBack cloudflare_pages p-1"], _host.Calls());
    }

    [Fact]
    public async Task ACutOffCloudflareUndoWithoutTheMessageIsNotTakenForTheOnePage()
    {
        CloudflareFirstDeployUndoCutOff("one-page-7");
        await Settle();
        Assert.NotEqual(UndoStepState.Undone, State());
        Assert.Empty(_host.RollBacks());
    }

    [Fact]
    public async Task ANetlifyDraftNamedButNeverMadeLiveIsSettledAsNotUndone()
    {
        // D4c2's review, LOW 2 (b): the draft named, the deploy still live.
        FirstDeployUndoCutOff(named: true);
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-new"));
        await Settle();
        UndoFoldedStep step = _scribe.Fold().Steps[1];
        Assert.Equal(UndoStepState.Done, step.State);
        Assert.True(step.IsOnTheList);
        Assert.Empty(_host.RollBacks());
    }
}
