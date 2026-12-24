using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D5b (Windows' copy of the mac's D7, <c>UndoRedoGreyedChangedSinceTests.swift</c>):
/// Redo Deploy is greyed with <c>redoGreyedChangedSince</c> when the website
/// was changed after the Undo, the host asked once per Redo offered, off the
/// UI thread and with no lock held. Only the fake host is ever asked.
/// </summary>
public sealed class UndoRedoGreyedChangedSinceTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";

    private readonly UndoScribe _scribe = new();
    private readonly HeldHost _host = new();

    public void Dispose() => _scribe.Dispose();

    // ---- The host --------------------------------------------------------------------

    /// <summary>The fake host, each reading of a version kept back until the test lets it go when <see cref="Holds"/> is set; every thread asked on is kept.</summary>
    private sealed class HeldHost : IUndoWebsiteHost
    {
        private readonly object _guard = new();
        private readonly List<TaskCompletionSource> _held = [];
        private readonly List<int> _threads = [];

        internal FakeWebsiteHost Inner { get; } = new();
        internal bool Holds { get; set; }

        internal List<int> Threads() { lock (_guard) return [.. _threads]; }
        internal int Readings() => Inner.Calls().Count(call => call.StartsWith("liveAhead", StringComparison.Ordinal));
        private readonly Dictionary<int, TaskCompletionSource> _reached = [];

        internal void LetGo(int index) { TaskCompletionSource gate; lock (_guard) gate = _held[index]; gate.TrySetResult(); }

        /// <summary>Completes once reading number <paramref name="index"/> (from 0) is being held.</summary>
        internal Task Reached(int index) { lock (_guard) return ReachedLocked(index).Task; }

        private TaskCompletionSource ReachedLocked(int index)
        {
            if (!_reached.TryGetValue(index, out TaskCompletionSource? reached))
            {
                reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _reached[index] = reached;
            }
            return reached;
        }

        public UndoWebsiteLive Live(string destination, string site) => Inner.Live(destination, site);
        public bool MakeLive(string destination, string site, string version) => Inner.MakeLive(destination, site, version);

        public async Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site)
        {
            UndoWebsiteLive live = await Inner.LiveAheadAsync(destination, site);
            TaskCompletionSource? gate = null;
            lock (_guard)
            {
                _threads.Add(Environment.CurrentManagedThreadId);
                if (Holds)
                {
                    gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    _held.Add(gate);
                    ReachedLocked(_held.Count - 1).TrySetResult();
                }
            }
            if (gate is not null) await gate.Task;
            return live;
        }
    }

    // ---- The steps and the menu ------------------------------------------------------

    private string FolderA => (string)_scribe.WorkingFolder("A")["pathAtTheTime"]!;

    private static JsonObject NetlifyOp() => new()
    {
        ["kind"] = "external", ["target"] = Netlify,
        ["before"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-old" },
        ["after"] = new JsonObject { ["site"] = "s-1", ["version"] = "d-new" },
    };

    private void Made(long seq, params JsonObject[] ops)
    {
        var array = new JsonArray();
        foreach (JsonObject op in ops) array.Add(op);
        JsonObject line = _scribe.BeginLine(seq, array, "A");
        line["step"]!["action"] = new JsonObject { ["key"] = UndoDeployOffer.DeployActionKey, ["arguments"] = new JsonObject() };
        line["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
        _scribe.Append(line);
        _scribe.Event(seq, "applied");
    }

    /// <summary>A deploy made and undone: the host shows what the Undo left unless told otherwise.</summary>
    private void DeployedAndUndone(string liveNow = "d-old")
    {
        Made(1, NetlifyOp());
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        Show(liveNow);
    }

    private void Show(string version) => _host.Inner.Show("netlify", "s-1", new UndoWebsiteLive.Version(version));

    private UndoForThisProcess _list = null!;

    private EditUndoMenu Menu(bool asks = true)
    {
        _list = new UndoForThisProcess(_scribe.JournalFolder, null);
        return new EditUndoMenu(() => FolderA, _ => _list, website: () => _host, asksTheHostForRedo: asks);
    }

    private UndoMenuItem RedoOf(EditUndoMenu menu) => menu.Shown(new UndoMenuFront(FolderA, UndoScribe.ThisCourse)).Redo;

    private static string ChangedSinceLine =>
        UndoContract.Undo.GetProperty("deployStep").GetProperty("words").GetProperty("redoGreyedChangedSince").GetString()!
            .Replace("{number}", "1").Replace("{host}", "Netlify");

    private async Task Judged(EditUndoMenu menu)
    {
        await menu.Refresh();
        await menu.HostAnswered();
    }

    // ---- D7-1 to D7-3 ----------------------------------------------------------------

    [Fact]
    public async Task RedoIsGreyedWhenTheWebsiteChangedAfterTheUndo()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        await Judged(menu);
        UndoMenuItem redo = RedoOf(menu);
        Assert.False(redo.IsEnabled);
        Assert.StartsWith("Redo Deploy", redo.Title, StringComparison.Ordinal);
        Assert.Equal(ChangedSinceLine, redo.Reason);
        Assert.Equal("Section 1\u2019s website was changed after you undid this deploy.", redo.Reason);
    }

    [Fact]
    public async Task RedoIsOfferedWhenTheWebsiteShowsWhatTheUndoLeft()
    {
        DeployedAndUndone();
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.True(RedoOf(menu).IsEnabled);
        Assert.Null(RedoOf(menu).Reason);
        Assert.Equal(1, _host.Readings());
    }

    [Fact]
    public async Task NoAnswerFromTheHostIsOffered()
    {
        DeployedAndUndone();
        _host.Inner.Show("netlify", "s-1", new UndoWebsiteLive.NotAnswered());
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.True(RedoOf(menu).IsEnabled);
        Assert.Null(RedoOf(menu).Reason);
        Assert.Equal(1, _host.Readings());
    }

    // ---- D7-4, D7-11 -----------------------------------------------------------------

    [Fact]
    public async Task AskedOnceAndAgainWhenPlantoirComesToTheFront()
    {
        DeployedAndUndone();
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.Equal(1, _host.Readings());
        await Judged(menu);
        RedoOf(menu);
        Assert.Equal(1, _host.Readings());
        Show("d-later");
        await Judged(menu);
        Assert.True(RedoOf(menu).IsEnabled);
        menu.NoteCameToTheFront();
        await Judged(menu);
        Assert.Equal(2, _host.Readings());
        Assert.False(RedoOf(menu).IsEnabled);
        Assert.Equal(ChangedSinceLine, RedoOf(menu).Reason);
    }

    [Fact]
    public async Task ComingToTheFrontIsKeptUntilTheRedoIsInFront()
    {
        DeployedAndUndone();
        string? front = FolderA;
        _list = new UndoForThisProcess(_scribe.JournalFolder, null);
        using var otherScribe = new UndoScribe();
        var nothingOnIt = new UndoForThisProcess(otherScribe.JournalFolder, null);
        var menu = new EditUndoMenu(() => front, folder => folder is null ? nothingOnIt : _list, website: () => _host);
        await Judged(menu);
        Assert.Equal(1, _host.Readings());
        Show("d-later");
        front = null;
        menu.NoteCameToTheFront();
        await Judged(menu);
        Assert.Equal(1, _host.Readings());
        front = FolderA;
        await Judged(menu);
        Assert.Equal(2, _host.Readings());
        Assert.Equal(ChangedSinceLine, RedoOf(menu).Reason);
    }

    // ---- D7-5, D7-12, D7-13 ----------------------------------------------------------

    [Fact]
    public async Task ALateAnswerForAnotherStateChangesNothing()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Holds = true;
        await menu.Refresh();
        Assert.Equal(1, menu.AskingsUnanswered);
        await _host.Reached(0);
        // The list moves on while the host is asked: a Redo and a second Undo.
        _scribe.Event(1, "redoing");
        _scribe.Event(1, "redone");
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        Show("d-old");
        await menu.Refresh();
        Assert.Equal(2, menu.AskingsUnanswered);
        await _host.Reached(1);
        _host.LetGo(0);
        _host.LetGo(1);
        await menu.HostAnswered();
        await menu.Refresh();
        Assert.True(RedoOf(menu).IsEnabled, "the late answer was for the list as it was");
        Assert.Null(RedoOf(menu).Reason);
    }

    [Fact]
    public async Task AFinishedAskingIsNotKept()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Holds = true;
        await menu.Refresh();
        Assert.Equal(1, menu.AskingsUnanswered);
        await _host.Reached(0);
        _host.LetGo(0);
        await menu.HostAnswered();
        Assert.Equal(0, menu.AskingsUnanswered);
    }

    [Fact]
    public async Task AnOlderAskingLandingLastIsDropped()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Holds = true;
        await menu.Refresh();
        Assert.Equal(1, menu.AskingsUnanswered);
        await _host.Reached(0);
        Show("d-old");
        menu.NoteCameToTheFront();
        await menu.Refresh();
        Assert.Equal(2, menu.AskingsUnanswered);
        await _host.Reached(1);
        // The newer asking answers first: the menu is judged again with it.
        var newerLanded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        menu.JudgedAgainByTheHost += () => newerLanded.TrySetResult();
        _host.LetGo(1);
        await newerLanded.Task;
        Assert.Equal(1, menu.AskingsUnanswered);
        _host.LetGo(0);
        await menu.HostAnswered();
        await menu.Refresh();
        Assert.True(RedoOf(menu).IsEnabled, "the older answer landed last and was dropped");
    }

    // ---- D7-6, D7-7, D7-8, D7-9 ------------------------------------------------------

    [Fact]
    public async Task ASiblingDeployDropsTheRedoAndAsksNothing()
    {
        DeployedAndUndone("d-later");
        Made(2, NetlifyOp());
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.False(RedoOf(menu).IsEnabled);
        Assert.Null(RedoOf(menu).Reason);
        Assert.Equal(0, _host.Readings());
    }

    [Fact]
    public async Task ARedoChosenBeforeTheAnswerWritesItsTrailLine()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Holds = true;
        await menu.Refresh();
        UndoMenuItem redo = RedoOf(menu);
        Assert.True(redo.IsEnabled, "offered until the answer comes");
        Assert.Equal(1, menu.AskingsUnanswered);
        await _host.Reached(0);
        _host.Holds = false;
        var trail = new List<UndoTrailLine>();
        EditUndoChoice choice = await menu.Choose(false, redo, line => trail.Add(line));
        Assert.False(choice.MovedTheStep);
        Assert.Null(choice.Said);
        Assert.Contains(trail, line => line.Event == Plantoir.Core.Scripting.ActivityTrail.Event.UndoOrRedoRefused);
        _host.LetGo(0);
        await menu.HostAnswered();
    }

    [Fact]
    public void UnderTheTestHostTheAppAsksNoHost()
    {
        Assert.False(EditUndoMenu.ForTheApp(() => null).AsksTheHostForRedo);
        Assert.False(new EditUndoMenu(() => null, _ => null!).AsksTheHostForRedo);
    }

    [Fact]
    public async Task AnUndoDeployIsNeverAsked()
    {
        Made(1, NetlifyOp());
        Show("d-later");
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.Empty(_host.Inner.Calls());
    }

    // ---- D7-10 -----------------------------------------------------------------------

    [Fact]
    public async Task TheAssistantWindowsRedoIsGreyedToo()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        await Judged(menu);
        int readings = _host.Readings();
        var door = new EditMenuUndo(menu, null);
        EditMenuChoice choice = await door.ChooseFromTheAssistantWindow(false, FolderA, UndoScribe.ThisCourse);
        Assert.True(choice.WasGreyed);
        Assert.False(choice.MovedTheStep);
        Assert.Empty(_host.Inner.RollBacks());
        Assert.Equal(readings, _host.Readings());
    }

    // ---- What is kept, and an answer that cannot be used (#1071 D5b's lows) -----------

    /// <summary>LOW 2: whatever the asking throws, inside the judging it starts included, is one diagnostic line, and the asking ends.</summary>
    [Fact]
    public async Task AnUnforeseenFailureInTheAskingWritesOneLineAndEnds()
    {
        DeployedAndUndone("d-later");
        var said = new List<string>();
        var asking = new UndoRedoHostAsking(said.Add);
        UndoJournal journal = new UndoForThisProcess(_scribe.JournalFolder, null).Journal;
        UndoRedoAsked redo = UndoRedoChangedSince.Candidate(journal)!.Value.Asked;
        asking.AskIfNotAsked(redo, journal, _host, _ => throw new InvalidOperationException("the judging failed"));
        await asking.Answered();
        Assert.Equal(0, asking.Unanswered);
        Assert.Equal("undo could not use the host's answer about a Redo Deploy: InvalidOperationException", Assert.Single(said));
    }

    /// <summary>LOW 3: once the list has moved on, what was kept for its earlier state goes; another list's answer stays.</summary>
    [Fact]
    public async Task AnEarlierStateOfTheSameListIsForgottenAndAnotherListsIsNot()
    {
        DeployedAndUndone("d-later");
        string? front = FolderA;
        _list = new UndoForThisProcess(_scribe.JournalFolder, null);
        using var otherScribe = new UndoScribe();
        var other = new UndoForThisProcess(otherScribe.JournalFolder, null);
        var menu = new EditUndoMenu(() => front, folder => folder is null ? other : _list, website: () => _host, asksTheHostForRedo: true);
        await Judged(menu);
        UndoRedoAsked first = Assert.Single(menu.RedosAnswered());
        _scribe.Event(1, "redoing");
        _scribe.Event(1, "redone");
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        front = null;
        await Judged(menu);
        Assert.Equal(first, Assert.Single(menu.RedosAnswered()));
        front = FolderA;
        await Judged(menu);
        Assert.NotEqual(first, Assert.Single(menu.RedosAnswered()));
        Assert.Equal(ChangedSinceLine, RedoOf(menu).Reason);
        Assert.Equal(2, _host.Readings());
    }

    /// <summary>
    /// LOW 3, the hang the first attempt met: an answer for an earlier state
    /// landing while the state offered now is still being asked about must not
    /// forget that asking, or each judging asks the host again.
    /// </summary>
    [Fact]
    public async Task ALateAnswerForAnEarlierStateDoesNotAskAboutTheOneOfferedAgain()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Holds = true;
        await menu.Refresh();
        await _host.Reached(0);
        Task earlier = Assert.Single(menu.AskingsOpen());
        _scribe.Event(1, "redoing");
        _scribe.Event(1, "redone");
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        await menu.Refresh();
        await _host.Reached(1);
        _host.Holds = false;
        _host.LetGo(0);
        await earlier;
        await menu.Refresh();
        Assert.Equal(1, menu.AskingsUnanswered);
        Assert.Equal(2, _host.Readings());
        _host.LetGo(1);
        await menu.HostAnswered();
        Assert.Equal(2, _host.Readings());
        Assert.Equal(ChangedSinceLine, RedoOf(menu).Reason);
    }

    // ---- No lock, no UI thread -------------------------------------------------------

    [Fact]
    public async Task NoLockIsHeldWhileTheHostIsAsked()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        _host.Inner.LockIsFree = () =>
        {
            try
            {
                new UndoJournal(_scribe.JournalFolder, _scribe.Clock, process => true, step => true, memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero)
                    .WithLock(_ => { }, wait: TimeSpan.Zero);
                return true;
            }
            catch (UndoJournalException error) when (error.Failure == UndoJournalFailure.LockBusy)
            {
                return false;
            }
        };
        await Judged(menu);
        Assert.Equal(1, _host.Readings());
        Assert.Equal(0, _host.Inner.CallsWhileTheLockWasHeld);
        Assert.False(RedoOf(menu).IsEnabled);
    }

    [Fact]
    public async Task TheHostIsAskedOffTheUiThread()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        // A stand-in window thread the test owns, no pool thread: a reading on
        // it can only mean the host was asked on the window's thread.
        using var window = new OneThreadContext();
        await window.Start(async () =>
        {
            await menu.Refresh();
            return true;
        });
        await menu.HostAnswered();
        Assert.NotEmpty(_host.Threads());
        Assert.DoesNotContain(window.ThreadId, _host.Threads());
    }

    // ---- #1096: the host answers on another thread ------------------------------------

    /// <summary>Which folder is in front is the window's to say, on the interface thread: the host's answer never asks it.</summary>
    [Fact]
    public async Task TheHostsAnswerNeverAsksWhichFolderIsInFront()
    {
        DeployedAndUndone("d-later");
        _list = new UndoForThisProcess(_scribe.JournalFolder, null);
        int asked = 0;
        var menu = new EditUndoMenu(() => { Interlocked.Increment(ref asked); return FolderA; }, _ => _list,
                                    website: () => _host, asksTheHostForRedo: true);
        _host.Holds = true;
        await menu.Refresh();
        await _host.Reached(0);
        int askedByTheWindow = Volatile.Read(ref asked);
        _host.LetGo(0);
        await menu.HostAnswered();
        Assert.Equal(askedByTheWindow, Volatile.Read(ref asked));
        Assert.False(RedoOf(menu).IsEnabled, "the answer was applied all the same");
    }

    /// <summary>A newer answer is applied to what the list alone said, never on top of the older answer.</summary>
    [Fact]
    public async Task ANewerAnswerTakesAnOlderOnesGreyingAway()
    {
        DeployedAndUndone("d-later");
        EditUndoMenu menu = Menu();
        await Judged(menu);
        Assert.False(RedoOf(menu).IsEnabled);
        Show("d-old");
        menu.NoteCameToTheFront();
        await Judged(menu);
        Assert.True(RedoOf(menu).IsEnabled);
    }
}
