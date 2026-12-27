using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E1d (the mac's u7-11, <c>UndoMainActorNeverWaitsTests</c>): a
/// Settings change never waits on the interface's thread. The step is made
/// off the window's thread, so the window goes on while another change holds
/// the list's lock; two changes begun one after the other are made in that
/// order; and what leaving Settings and quitting wait for ends only when the
/// change in hand is made.
///
/// <para>Each test drives the change from one thread with its own context,
/// as the window's thread is, with a settings file and a list of its own.</para>
/// </summary>
public sealed class SettingsChangeOffTheWindowTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoScribe _scribe = new();
    private readonly string _storeFolder = RunOwnedTempFolders.Create("plantoir-settings-off-the-window-");
    private readonly AppSettings _settings = new();
    private readonly OneThreadContext _window = new();

    // ---- Computed properties -------------------------------------------------------

    private string StoreFile => Path.Combine(_storeFolder, "settings.json");

    /// <summary>Long enough for any machine; a limit, never a wait to let something settle.</summary>
    private static TimeSpan Limit => TimeSpan.FromSeconds(60);

    // ---- Initializer ---------------------------------------------------------------

    public SettingsChangeOffTheWindowTests()
    {
        _settings.Save(StoreFile);
        _settings.StepList = new UndoForThisProcess(_scribe.JournalFolder, trail: null);
        _settings.StepDoor = () => _scribe.Door(places: new UndoAppSettingsPlaces(StoreFile, () => _settings));
        Directory.CreateDirectory(Path.GetDirectoryName(_scribe.Journal.LockPath)!);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _window.Dispose();
        _scribe.Dispose();
        try { Directory.Delete(_storeFolder, recursive: true); } catch { }
    }

    /// <summary>The list's lock, held as another change holds it.</summary>
    private IDisposable HoldTheList() => UndoLock.Take(_scribe.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory());

    /// <summary>Every step's one op, oldest first, as "before→after" spelled in JSON.</summary>
    private List<string> StepsMade()
    {
        var made = new List<string>();
        var segments = new List<string>(Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is not JsonObject read || (string?)read["event"] != "begin") continue;
                JsonObject op = read["step"]!["ops"]!.AsArray()[0]!.AsObject();
                made.Add(op["before"]!.ToJsonString() + "→" + op["after"]!.ToJsonString());
            }
        }
        return made;
    }

    private static T Finished<T>(Task<T> task, string what)
    {
        Assert.True(((IAsyncResult)task).AsyncWaitHandle.WaitOne(Limit), what + " never ended");
        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// While another change holds the list's lock, the window's thread runs
    /// what comes next (the probe) before the change is made, and the change
    /// is then made once the lock is free. MUST FAIL with the step made on the
    /// caller's thread: the window is held for the whole wait, the step gives
    /// up, and the probe comes after ("refused", "probe").
    /// </summary>
    [Fact]
    public void TheWindowGoesOnWhileTheListIsHeld()
    {
        var order = new List<string>();
        Task<bool> changed;
        using (HoldTheList())
        {
            changed = _window.Start(async () =>
            {
                bool made = await _settings.ChangeAssistantAsksBeforeChangingAsync(false);
                lock (order) order.Add(made ? "made" : "refused");
                return made;
            });
            Task<bool> probe = _window.Start(() =>
            {
                lock (order) order.Add("probe");
                return Task.FromResult(true);
            });
            Finished(probe, "the probe");
        }

        Assert.True(Finished(changed, "the change"), "the change was made once the list was free");
        lock (order) Assert.Equal(new[] { "probe", "made" }, order);
        Assert.False(AppSettings.Load(StoreFile).AssistantAsksBeforeChanging);
        Assert.Single(StepsMade());
    }

    /// <summary>
    /// Two changes begun one after the other, the second while the first is
    /// still in hand, are made in that order: the second's before is the
    /// first's after, and the store holds the second. MUST FAIL with the
    /// changes made as each comes, out of turn.
    /// </summary>
    [Fact]
    public void TwoChangesAreMadeInTheOrderBegun()
    {
        Task<bool> first;
        Task<bool> second;
        using (HoldTheList())
        {
            first = _window.Start(() => _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.LastViewed));
            second = _window.Start(() => _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.FrontPage));
            Task<bool> bothBegun = _window.Start(() => Task.FromResult(true));
            Finished(bothBegun, "the window");
        }

        Assert.True(Finished(first, "the first change"));
        Assert.True(Finished(second, "the second change"));
        Assert.Equal(new[] { "\"frontPage\"→\"lastViewed\"", "\"lastViewed\"→\"frontPage\"" }, StepsMade());
        Assert.Equal("frontPage", AppSettings.Load(StoreFile).PreviewOpensAt);
        Assert.Equal("frontPage", _settings.PreviewOpensAt);
    }

    /// <summary>
    /// What leaving Settings and quitting wait for: while a change is in
    /// hand it has not ended, and it ends when the change is made. MUST FAIL
    /// with the change already over (made or refused) by the time the window
    /// looks.
    /// </summary>
    [Fact]
    public void LeavingWaitsForTheChangeInHand()
    {
        Task<bool> changed;
        Task waitedFor;
        bool inHand;
        using (HoldTheList())
        {
            changed = _window.Start(() => _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
            Task<(bool InHand, Task WaitedFor)> look = _window.Start(() => Task.FromResult((_settings.AChangeIsInHand, _settings.WhenTheChangesInHandEnd())));
            (inHand, waitedFor) = Finished(look, "the look");
            Assert.False(waitedFor.IsCompleted, "the wait ended while the change was in hand");
        }

        Assert.True(inHand, "a change in hand is seen as one");
        Assert.True(waitedFor.Wait(Limit), "the wait never ended");
        Assert.True(Finished(changed, "the change"));
        Assert.False(_settings.AChangeIsInHand);
        Assert.False(AppSettings.Load(StoreFile).AsksBeforeStoppingADeploy);
    }

    // ---- #949 E1d2: a control's put-back is never a teacher's choice -----------------

    /// <summary>A box as WinUI's is: setting it to a new value raises its change.</summary>
    private sealed class Box
    {
        public bool Shown;
        public Action<bool>? Changed;

        public void Set(bool value)
        {
            if (Shown == value) return;
            Shown = value;
            Changed?.Invoke(value);
        }
    }

    /// <summary>The Stopping box for a deploy, wired as the Deploying pane wires it.</summary>
    private (Box Box, SettingsControlPutBack<bool> PutBack, List<Task<bool>> Begun) DeployBox(Func<bool, Task<bool>> change)
    {
        var box = new Box { Shown = _settings.AsksBeforeStoppingADeploy };
        var putBack = new SettingsControlPutBack<bool>(_settings, () => box.Shown, () => _settings.AsksBeforeStoppingADeploy, stored => box.Set(stored));
        var begun = new List<Task<bool>>();
        box.Changed = asked => begun.Add(putBack.ChooseAsync(asked, change));
        return (box, putBack, begun);
    }

    private Task<bool> ChangeDeployAsked(bool asked) =>
        StopQuestionWording.SetAskedAsync(StopQuestion.Deploy, asked, _settings, StopQuestionChangedFrom.Settings, note: _ => { });

    /// <summary>Waits for every change begun on the box, then for the list's turn to be free.</summary>
    private void AllEnded(List<Task<bool>> begun)
    {
        int seen = 0;
        while (true)
        {
            Task<Task<bool>[]> look = _window.Start(() => Task.FromResult(begun.ToArray()));
            Task<bool>[] now = Finished(look, "the look");
            if (now.Length == seen && !_settings.AChangeIsInHand) return;
            Assert.True(now.Length <= 10, "the box kept changing on its own");
            foreach (Task<bool> one in now) Finished(one, "a change");
            seen = now.Length;
        }
    }

    /// <summary>
    /// Two quick clicks on one Stopping box while the list is held: each is
    /// one step, the store holds the second, and the box shows it; the box
    /// never flips on its own (the review's HIGH 1).
    /// </summary>
    [Fact]
    public void TwoClicksWhileTheListIsHeldEndWithTheLastShownAndStored()
    {
        var (box, _, begun) = DeployBox(ChangeDeployAsked);
        using (HoldTheList())
        {
            Finished(_window.Start(() => { box.Set(false); box.Set(true); return Task.FromResult(true); }), "the clicks");
        }
        AllEnded(begun);

        Assert.Equal(2, begun.Count);
        Assert.Equal(new[] { "true→false", "false→true" }, StepsMade());
        Assert.True(AppSettings.Load(StoreFile).AsksBeforeStoppingADeploy);
        Assert.True(Finished(_window.Start(() => Task.FromResult(box.Shown)), "the look"));
    }

    /// <summary>
    /// Three quick clicks, the first of which changes nothing (refused): it
    /// never puts the box back while the later clicks are in hand, so the
    /// last choice is shown and stored. MUST FAIL with the put-back made while
    /// a change is in hand: the box shows on, the store says off.
    /// </summary>
    [Fact]
    public void AChoiceThatChangesNothingNeverOverridesALaterOne()
    {
        int calls = 0;
        Task<bool> Change(bool asked)
        {
            calls += 1;
            // The first change goes in turn but changes nothing, as a refused one does.
            return calls == 1 ? _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, true) : ChangeDeployAsked(asked);
        }
        var (box, _, begun) = DeployBox(Change);
        using (HoldTheList())
        {
            Finished(_window.Start(() => { box.Set(false); box.Set(true); box.Set(false); return Task.FromResult(true); }), "the clicks");
        }
        AllEnded(begun);

        Assert.Equal(new[] { "true→false" }, StepsMade());
        Assert.False(AppSettings.Load(StoreFile).AsksBeforeStoppingADeploy);
        Assert.False(Finished(_window.Start(() => Task.FromResult(box.Shown)), "the look"));
    }

    /// <summary>
    /// A choice that changes nothing puts the box back, and that put-back
    /// begins no change of its own. MUST FAIL with the put-back taken for a
    /// choice: a second change is begun.
    /// </summary>
    [Fact]
    public void ThePutBackIsNeverAChoice()
    {
        int calls = 0;
        Task<bool> Change(bool asked)
        {
            calls += 1;
            return _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, true);
        }
        var (box, _, begun) = DeployBox(Change);
        Finished(_window.Start(() => { box.Set(false); return Task.FromResult(true); }), "the click");
        AllEnded(begun);

        Assert.Equal(1, calls);
        Assert.Empty(StepsMade());
        Assert.True(Finished(_window.Start(() => Task.FromResult(box.Shown)), "the look"));
    }

    /// <summary>
    /// A choice that changes nothing on one box while a change on ANOTHER
    /// control is in hand: the box is put back once that change ends (the
    /// review of E1d2, LOW 6). MUST FAIL with the put-back skipped while any
    /// change is in hand: the box keeps the choice the store never took.
    /// </summary>
    [Fact]
    public void ARefusedChoicePutsItsBoxBackAfterAnotherControlsChange()
    {
        // E3c: the refusal must arrive while the other control's change is in
        // hand. The box's change is refused when the test says so (on the
        // window's thread), after the other change has begun and while the
        // list is held, so it cannot end first. Begun the old way, the refused
        // choice ended at once, with nothing in hand, and the test could not fail.
        var refusal = new TaskCompletionSource<bool>();
        var (box, _, begun) = DeployBox(asked => refusal.Task);
        bool share = _settings.AsksBeforeStoppingAShare;
        Task<bool> other;
        using (HoldTheList())
        {
            Finished(_window.Start(() => { box.Set(false); return Task.FromResult(true); }), "the click");
            other = _window.Start(() => _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Share, !share));
            Finished(_window.Start(() =>
            {
                Assert.True(_settings.AChangeIsInHand);
                refusal.SetResult(false);
                return Task.FromResult(true);
            }), "the refusal");
        }
        Assert.True(Finished(other, "the other control's change"));
        AllEnded(begun);

        Assert.True(AppSettings.Load(StoreFile).AsksBeforeStoppingADeploy);
        Assert.Equal(!share, AppSettings.Load(StoreFile).AsksBeforeStoppingAShare);
        Assert.True(Finished(_window.Start(() => Task.FromResult(box.Shown)), "the look"));
    }

    /// <summary>
    /// Preview: "Last viewed" then "Front page" at once, both begun before the
    /// first is made, end with the front page stored and shown, two steps (the
    /// review's MEDIUM 2). MUST FAIL with the pane comparing the choice with
    /// the store before its turn (the source check below).
    /// </summary>
    [Fact]
    public void TwoPreviewChoicesEndWithTheSecondStoredAndShown()
    {
        var shown = PreviewStartPage.Setting.FrontPage;
        var putBack = new SettingsControlPutBack<PreviewStartPage.Setting>(
            _settings, () => shown, () => PreviewStartPage.Read(_settings.PreviewOpensAt), stored => shown = stored);
        var begun = new List<Task<bool>>();
        using (HoldTheList())
        {
            Finished(_window.Start(() =>
            {
                shown = PreviewStartPage.Setting.LastViewed;
                begun.Add(putBack.ChooseAsync(shown, _settings.ChangePreviewOpensAtAsync));
                shown = PreviewStartPage.Setting.FrontPage;
                begun.Add(putBack.ChooseAsync(shown, _settings.ChangePreviewOpensAtAsync));
                return Task.FromResult(true);
            }), "the choices");
        }
        AllEnded(begun);

        Assert.Equal(new[] { "\"frontPage\"→\"lastViewed\"", "\"lastViewed\"→\"frontPage\"" }, StepsMade());
        Assert.Equal("frontPage", AppSettings.Load(StoreFile).PreviewOpensAt);
        Assert.Equal(PreviewStartPage.Setting.FrontPage, Finished(_window.Start(() => Task.FromResult(shown)), "the look"));
    }

    /// <summary>
    /// Every Settings control that puts its stored value back goes through
    /// <see cref="SettingsControlPutBack{T}"/>, and Preview never compares a
    /// choice with the store before its turn.
    /// </summary>
    [Fact]
    public void EverySettingsControlPutsBackThroughTheOneGuard()
    {
        foreach (string pane in new[] { "GeneralSettingsPane.cs", "DeployingSettingsPane.cs", "PreviewSettingsPane.cs", "AssistantSettingsPane.cs", "ObsidianSettingsPane.cs" })
        {
            string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", pane));
            Assert.Contains("SettingsControlPutBack<", source);
            Assert.Contains(".ChooseAsync(", source);
        }
        string preview = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PreviewSettingsPane.cs"));
        Assert.DoesNotContain("_settings.PreviewOpensAt) == choice", preview);
    }

    /// <summary>
    /// A change that throws does not stop the changes begun after it (the
    /// review's LOW 4). MUST FAIL with the turn handed on only when a change
    /// ends without throwing.
    /// </summary>
    [Fact]
    public void AChangeThatThrowsDoesNotStopTheNextOne()
    {
        Func<UndoDoor> door = _settings.StepDoor!;
        int doors = 0;
        _settings.StepDoor = () =>
        {
            doors += 1;
            if (doors == 1) throw new InvalidOperationException("a door that throws once");
            return door();
        };
        Task<bool> first;
        Task<bool> second;
        using (HoldTheList())
        {
            first = _window.Start(() => _settings.ChangeAssistantAsksBeforeChangingAsync(false));
            second = _window.Start(() => _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.LastViewed));
            Finished(_window.Start(() => Task.FromResult(true)), "the window");
        }

        Assert.True(((IAsyncResult)first).AsyncWaitHandle.WaitOne(Limit), "the first change never ended");
        Assert.True(first.IsFaulted);
        Assert.True(Finished(second, "the second change"));
        Assert.Equal(new[] { "\"frontPage\"→\"lastViewed\"" }, StepsMade());
        Assert.Equal("lastViewed", AppSettings.Load(StoreFile).PreviewOpensAt);
    }
}
