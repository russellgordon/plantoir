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
}
