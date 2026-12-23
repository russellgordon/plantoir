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

    // ---- D3b's lows (#949, the D line) ------------------------------------------------

    private bool ASettlingIsDue() => _scribe.Journal.Memory.RefusedSwapIsDue(UndoWebsiteRecovery.ScheduleKey(_scribe.Journal), _scribe.Journal.Now);

    /// <summary>Low 5: a deploy made since, or the site gone, is changed by hand: the step closed, the list cleared, nothing rolled back.</summary>
    [Theory]
    [InlineData("d-third")]
    [InlineData(null)]
    public async Task AThirdDeployOrASiteGoneClosesTheCutOffStep(string? live)
    {
        CutOff("undoing");
        _host.Show("netlify", "s-1", live is null ? new UndoWebsiteLive.Nothing() : new UndoWebsiteLive.Version(live));
        UndoWebsiteRecovery.UseHost(() => _host);
        await Settle();
        Assert.NotNull(_scribe.Fold().LastClearing);
        Assert.Empty(_host.RollBacks());
    }

    /// <summary>Low 4: a failure nothing foresaw waits on the schedule, so it is not met again at every action.</summary>
    [Fact]
    public async Task AnUnforeseenFailureOfTheSettlingWaitsItsTurn()
    {
        CutOff("undoing");
        _host.LockIsFree = () => throw new InvalidOperationException("unforeseen");
        UndoWebsiteRecovery.UseHost(() => _host);
        await Settle();
        Assert.True(_scribe.Fold().Steps[1].IsInFlight);
        Assert.False(ASettlingIsDue());
    }

    /// <summary>Low 2: the host answered, but a page of the step is in use: the next settling waits its turn too.</summary>
    [Fact]
    public async Task AStepLeftForAFileInUseWaitsItsTurnThoughTheHostAnswered()
    {
        const string page = "courses/TST1O/Section 1/Classes/first.md";
        byte[] before = "old\n"u8.ToArray();
        byte[] after = "new\n"u8.ToArray();
        _scribe.WritePage("A", page, after);
        var ops = new JsonArray { new JsonObject { ["kind"] = "external", ["target"] = Netlify, ["before"] = Version("d-old"), ["after"] = Version("d-new") } };
        foreach (JsonNode? op in _scribe.OpsFor(page, before, after)) ops.Add(op!.DeepClone());
        _scribe.Append(_scribe.BeginLine(1, ops, "A", pid: UndoScribe.AProcessThatIsGone));
        _scribe.Event(1, "applied");
        _scribe.Event(1, "undoing", new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) });
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        UndoWebsiteRecovery.UseHost(() => _host);
        string full = Path.Combine((string)_scribe.WorkingFolder("A")["pathAtTheTime"]!, page.Replace('/', Path.DirectorySeparatorChar));
        using (new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.None)) await Settle();
        Assert.True(_scribe.Fold().Steps[1].IsInFlight);
        Assert.False(ASettlingIsDue());
    }

    /// <summary>Low 1: an Undo from the menu reads every cut-off website step before the list's lock, not only the step it names.</summary>
    [Fact]
    public async Task TheMenusMoveReadsACutOffWebsiteStepBeforeTheLock()
    {
        // The app's own list judges by the real clock, so both steps are made now.
        void MadeNow(JsonObject line)
        {
            line["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
            _scribe.Append(line);
        }
        var website = new JsonArray { new JsonObject { ["kind"] = "external", ["target"] = Netlify, ["before"] = Version("d-old"), ["after"] = Version("d-new") } };
        MadeNow(_scribe.BeginLine(1, website, "A", pid: UndoScribe.AProcessThatIsGone));
        _scribe.Event(1, "applied");
        _scribe.Event(1, "undoing", new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) });
        const string page = "courses/TST1O/Section 1/Classes/first.md";
        byte[] before = "old\n"u8.ToArray();
        byte[] after = "new\n"u8.ToArray();
        _scribe.WritePage("A", page, after);
        var ops = new JsonArray();
        foreach (JsonNode? op in _scribe.OpsFor(page, before, after)) ops.Add(op!.DeepClone());
        MadeNow(_scribe.BeginLine(2, ops, "A"));
        _scribe.Event(2, "applied");
        _host.Show("netlify", "s-1", new UndoWebsiteLive.Version("d-old"));
        _host.LockIsFree = TheLockIsFree;
        UndoWebsiteRecovery.UseHost(null);
        string folder = (string)_scribe.WorkingFolder("A")["pathAtTheTime"]!;
        var list = new UndoForThisProcess(_scribe.JournalFolder, null);
        var menu = new EditUndoMenu(() => folder, _ => list, website: () => _host);
        await menu.Refresh();
        UndoMenuItem undo = menu.Shown(new UndoMenuFront(folder, UndoScribe.ThisCourse)).Undo;
        Assert.True(undo.IsEnabled);
        await menu.Choose(true, undo, _ => { });
        Assert.Contains("liveAhead netlify s-1", _host.Calls());
        Assert.Equal(0, _host.CallsWhileTheLockWasHeld);
    }

    /// <summary>
    /// The menu's move knows a cut-off first deploy's one page, by its lines
    /// (Netlify) or by its message (Cloudflare), so an Undo of a later change
    /// settles it as undone, never "changed by hand" with the list cleared.
    /// The step chosen is read last.
    /// </summary>
    [Theory]
    [InlineData("netlify", "site", "s-1", true)]
    [InlineData("cloudflare_pages", "project", "p-1", false)]
    public async Task TheMenusMoveKnowsACutOffFirstDeploysOnePage(string destination, string key, string site, bool named)
    {
        string target = "website:TST1O/section1/" + destination;
        JsonObject Showing(string version) => new() { [key] = site, ["version"] = version };
        void MadeNow(long seq, JsonObject op, long? pid)
        {
            JsonObject line = pid is { } gone ? _scribe.BeginLine(seq, new JsonArray { op }, "A", pid: gone) : _scribe.BeginLine(seq, new JsonArray { op }, "A");
            line["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
            _scribe.Append(line);
            _scribe.Event(seq, "applied");
        }
        MadeNow(1, new JsonObject { ["kind"] = "external", ["target"] = target, ["before"] = null, ["after"] = Showing("v-new") }, UndoScribe.AProcessThatIsGone);
        var undoing = new JsonObject { ["process"] = _scribe.Process(UndoScribe.AProcessThatIsGone) };
        if (named) undoing["stoodIn"] = new JsonObject { [target] = Showing("one-page-7") };
        _scribe.Event(1, "undoing", undoing);
        MadeNow(2, new JsonObject
        {
            ["kind"] = "external", ["target"] = "website:TST1O/section2/netlify",
            ["before"] = new JsonObject { ["site"] = "s-2", ["version"] = "d-a" }, ["after"] = new JsonObject { ["site"] = "s-2", ["version"] = "d-b" },
        }, null);
        _host.Show(destination, site, new UndoWebsiteLive.Version("one-page-7"));
        _host.Mark("one-page-7");
        _host.Show("netlify", "s-2", new UndoWebsiteLive.Version("d-b"));
        _host.LockIsFree = TheLockIsFree;
        UndoWebsiteRecovery.UseHost(null);
        string folder = (string)_scribe.WorkingFolder("A")["pathAtTheTime"]!;
        var list = new UndoForThisProcess(_scribe.JournalFolder, null);
        var menu = new EditUndoMenu(() => folder, _ => list, website: () => _host);
        await menu.Refresh();
        UndoMenuItem undo = menu.Shown(new UndoMenuFront(folder, UndoScribe.ThisCourse)).Undo;
        Assert.Equal(2, undo.Seq);
        await menu.Choose(true, undo, _ => { });
        Assert.Null(_scribe.Fold().LastClearing);
        Assert.Equal(UndoStepState.Undone, _scribe.Fold().Steps[1].State);
        Assert.Equal(UndoStepState.Undone, _scribe.Fold().Steps[2].State);
        List<string> calls = _host.Calls();
        Assert.EndsWith(" " + site, calls[0]);
        Assert.Equal(0, _host.CallsWhileTheLockWasHeld);
    }

    /// <summary>The settling's watcher notes a read-back that failed, awaited or not, and nothing for one that answered.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheWatcherNotesAFailedReadBack(bool awaited)
    {
        _host.Show("cloudflare_pages", "p-1", new UndoWebsiteLive.Version("one-page-7"));
        var watcher = new UndoWebsiteAnswerWatcher(_host);
        async Task<UndoWebsiteReadBack> Read() =>
            awaited ? await watcher.ReadBackAsync("cloudflare_pages", "p-1") : watcher.ReadBack("cloudflare_pages", "p-1");
        await Read();
        Assert.False(watcher.MetAHostThatDidNotAnswer);
        _host.ReadBacksNotAnswered = 1;
        await Read();
        Assert.True(watcher.MetAHostThatDidNotAnswer);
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
