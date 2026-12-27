using System.Globalization;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models.SetUp;

/// <summary>One line for the activity trail: the contract's event (<c>activityTrail.mustRecord</c>) and what it says.</summary>
public sealed record SetUpTrailLine(string Event, string Text);

/// <summary>
/// What the pane shows and does (#903; the mac's <c>AssistantSetUpCentre</c>):
/// what is true of each assistant now, and the set-up, the sign-in, the
/// signed-in question and Remove. It draws nothing, and nothing in it starts
/// unasked. Safe from any thread; <see cref="Changed"/> comes on whichever
/// thread made the change, never under the lock.
/// </summary>
public sealed class AssistantSetUpCentre : IAssistantSetUps
{
    /// <summary>The signed-in question gets this, not a set-up's half hour.</summary>
    private static readonly TimeSpan LongestQuestion = TimeSpan.FromSeconds(30);

    /// <summary>What is kept of one assistant between looks.</summary>
    private sealed class Kept
    {
        public AssistantSetUpFacts Facts = new();
        public SetUpRunner? Runner;
        public bool RemoveLeftSomething;
        public bool IsBeingRemoved;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Kept> _kept = new(StringComparer.Ordinal);
    private readonly SetUpPlaces _places;
    private readonly ISetUpWorld _world;
    private readonly SetUpRecord _record;
    private readonly Func<string, bool> _doorFinds;
    private readonly Func<string, bool> _openWindow;
    private readonly Action<SetUpTrailLine> _trail;
    private bool _settleIsPending;

    /// <param name="doorFinds">Whether the door finds an assistant, by key (<see cref="AssistantSetUp.DoorFindsIt"/>).</param>
    /// <param name="openWindow">Opens a sign-in file in a window of its own (<see cref="OpenSignInWindow"/>); false when it did not open.</param>
    /// <param name="trail">Writes one line on the activity trail.</param>
    /// <param name="settleIsPending">True in the app: nothing is set up before <see cref="SettleAsync"/> has run at launch.</param>
    public AssistantSetUpCentre(SetUpPlaces places, ISetUpWorld world, Func<string, bool> doorFinds,
                                Func<string, bool> openWindow, Action<SetUpTrailLine> trail, bool settleIsPending)
    {
        _places = places;
        _world = world;
        _record = new SetUpRecord(places, world);
        _doorFinds = doorFinds;
        _openWindow = openWindow;
        _trail = trail;
        _settleIsPending = settleIsPending;
        foreach (AssistantSetUpAgent agent in AssistantSetUp.Agents)
            _kept[agent.Key] = new Kept { Facts = new AssistantSetUpFacts { HasSignedInCheck = agent.SignedInCheckArguments is not null } };
    }

    /// <summary>Something a row shows is different.</summary>
    public event Action? Changed;

    // ---- What a row shows -------------------------------------------------------

    public AssistantSetUpState StateOf(AssistantSetUpAgent agent)
    {
        lock (_gate) return AssistantSetUpStates.Decide(_kept[agent.Key].Facts);
    }

    /// <summary>The row's sentence.</summary>
    public string LineFor(AssistantSetUpAgent agent)
    {
        lock (_gate)
        {
            Kept kept = _kept[agent.Key];
            return AssistantSetUpWording.Filled(
                kept.RemoveLeftSomething ? AssistantSetUpWording.RemoveIncomplete
                    : AssistantSetUpWording.LineFor(AssistantSetUpStates.Decide(kept.Facts)),
                agent);
        }
    }

    /// <summary>The line under the row's own while another assistant is being set up, or null.</summary>
    public string? WaitingLineFor(AssistantSetUpAgent agent)
    {
        lock (_gate)
        {
            if (!AssistantSetUpStates.OffersSetUp(AssistantSetUpStates.Decide(_kept[agent.Key].Facts))) return null;
            AssistantSetUpAgent? other = AssistantSetUp.Agents.FirstOrDefault(one => one.Key != agent.Key && _kept[one.Key].Facts.UnderWay is not null);
            return other is null ? null : AssistantSetUpWording.OneAtATime.Replace("{other}", other.DisplayName, StringComparison.Ordinal);
        }
    }

    /// <summary>Whether Set Up and Try Again can be pressed: one set-up at a time, never over the teacher's own copy.</summary>
    public bool CanSetUp(AssistantSetUpAgent agent)
    {
        lock (_gate) return CanSetUpHeld(agent);
    }

    private bool CanSetUpHeld(AssistantSetUpAgent agent) =>
        agent.Recipe is not null && !_settleIsPending && NothingIsUnderWayHeld()
        && AssistantSetUpStates.OffersSetUp(AssistantSetUpStates.Decide(_kept[agent.Key].Facts));

    /// <summary>Whether Remove is offered: only for a set-up the record holds, and not while anything runs.</summary>
    public bool CanRemove(AssistantSetUpAgent agent)
    {
        lock (_gate) return CanRemoveHeld(agent);
    }

    private bool CanRemoveHeld(AssistantSetUpAgent agent) =>
        agent.Recipe is not null && _kept[agent.Key].Facts.Recorded is not null && !_settleIsPending && NothingIsUnderWayHeld();

    private bool NothingIsUnderWayHeld() => _kept.Values.All(kept => kept.Facts.UnderWay is null && !kept.IsBeingRemoved);

    /// <summary>The assistants being set up now, by the name a teacher reads, for the quit question.</summary>
    public IReadOnlyList<string> NamesBeingSetUp
    {
        get
        {
            lock (_gate)
                return AssistantSetUp.Agents.Where(agent => _kept[agent.Key].Facts.UnderWay is not null).Select(agent => agent.DisplayName).ToList();
        }
    }

    private void Change(AssistantSetUpAgent agent, Action<Kept> change)
    {
        lock (_gate) change(_kept[agent.Key]);
        Changed?.Invoke();
    }

    // ---- Looking ----------------------------------------------------------------

    /// <summary>Looks again at what the doors find and what the record says. Reads the disk: not on the interface's thread.</summary>
    public void Refresh()
    {
        string? aside = _record.SetAsideUnreadable();
        Dictionary<string, bool> found = AssistantSetUp.Agents.ToDictionary(agent => agent.Key, agent => _doorFinds(agent.Key));
        if (aside is not null)
        {
            _record.NoteFoundWhenSetAside(found.Where(one => one.Value).Select(one => one.Key));
            _trail(new SetUpTrailLine("outside assistant set-up record set aside",
                $"could not read Plantoir’s record of the assistants it set up, so it was kept aside as {aside}"));
        }
        IReadOnlyList<string> foundThen = _record.FoundWhenSetAside();
        IReadOnlyList<SetUpRecordEntry> entries = _record.Read() ?? [];
        lock (_gate)
        {
            foreach (var (key, kept) in _kept)
                kept.Facts = kept.Facts with
                {
                    Found = found[key],
                    Recorded = entries.FirstOrDefault(entry => entry.Key == key && entry.Kind == AssistantSetUp.RecordKind)?.State,
                    RecordSetAside = foundThen.Contains(key),
                };
        }
        Changed?.Invoke();
    }

    /// <summary>At launch: settles any set-up a quit, a crash or a power cut cut short, then looks.</summary>
    public Task SettleAsync() => Task.Run(() =>
    {
        try
        {
            foreach (AssistantSetUpAgent agent in AssistantSetUp.Agents) SettleOne(agent);
        }
        finally
        {
            lock (_gate) _settleIsPending = false;
            Refresh();
        }
    });

    private void SettleOne(AssistantSetUpAgent agent)
    {
        if (agent.Recipe is null || _record.EntryFor(agent.Key) is not { State: SetUpRecordState.Installing } cutShort) return;
        bool finished;
        try { finished = SetUpRunner.Settle(cutShort, agent.Recipe, _places, _world); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }   // still to be settled
        _trail(new SetUpTrailLine("outside assistant set-up settled",
            $"finished a set-up of {agent.DisplayName} that was cut short: " + (finished
                ? $"it was in place and made by {agent.Maker}"
                : "it was not complete, and what it had added was taken away")));
    }

    // ---- The set-up -------------------------------------------------------------

    /// <summary>
    /// Runs the maker's set-up: called only from the confirmation's Download and
    /// Set Up. The task ends when the set-up has, however it ended; false when it
    /// was not started, because <see cref="CanSetUp"/> is.
    /// </summary>
    public async Task<bool> SetUpAsync(AssistantSetUpAgent agent)
    {
        SetUpRunner runner;
        lock (_gate)
        {
            if (!CanSetUpHeld(agent)) return false;
            runner = new SetUpRunner(agent.Recipe!, AssistantSetUp.RecordKind, _places, _world);
            Kept kept = _kept[agent.Key];
            kept.Runner = runner;
            kept.RemoveLeftSomething = false;
            kept.Facts = Forgetting(kept.Facts) with { UnderWay = SetUpPhase.Downloading };
        }
        Changed?.Invoke();
        _trail(new SetUpTrailLine("outside assistant set-up started", $"started setting up {agent.DisplayName}"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var outcome = new SetUpOutcome(SetUpEnding.CouldNotStart);
        try
        {
            outcome = await Task.Run(() =>
            {
                // One cut short is settled first, so that this run does not take what it left for the teacher's.
                SettleOne(agent);
                return runner.PerformAsync(phase => Change(agent, kept => kept.Facts = kept.Facts with { UnderWay = phase }));
            }).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                Kept kept = _kept[agent.Key];
                kept.Runner = null;
                kept.Facts = kept.Facts with { UnderWay = null, LastEnding = outcome.Ending };
            }
            long seconds = (long)Math.Round(clock.Elapsed.TotalSeconds);
            _trail(outcome.Ending == SetUpEnding.Finished
                ? new SetUpTrailLine("outside assistant set up", $"set up {agent.DisplayName}: in place and made by {agent.Maker}, in {seconds} s")
                : new SetUpTrailLine("outside assistant could not be set up", $"could not set up {agent.DisplayName}: {outcome.TrailWords}, in {seconds} s"));
            Refresh();
        }
        // A returning teacher may be signed in already: asked once, from the set-up itself.
        if (outcome.Ending == SetUpEnding.Finished && agent.SignedInCheckArguments is not null)
            await AskWhetherSignedInAsync(agent).ConfigureAwait(false);
        return true;
    }

    private static AssistantSetUpFacts Forgetting(AssistantSetUpFacts facts) => facts with
    {
        LastEnding = null, SignIn = SignInProgress.NotAsked, SignInCode = 0, Answer = SignedInAnswer.NotAsked,
    };

    public void Stop(AssistantSetUpAgent agent)
    {
        SetUpRunner? runner;
        lock (_gate) runner = _kept[agent.Key].Runner;
        runner?.Stop();
    }

    /// <summary>For Quit Anyway: ends every set-up before the app goes. The next launch settles each.</summary>
    public void StopEverySetUp()
    {
        List<SetUpRunner> runners;
        lock (_gate) runners = _kept.Values.Select(kept => kept.Runner).OfType<SetUpRunner>().ToList();
        foreach (SetUpRunner runner in runners) runner.StopNow();
    }

    // ---- Signing in -------------------------------------------------------------

    /// <summary>Opens the maker's own sign-in in a window of its own.</summary>
    public void SignIn(AssistantSetUpAgent agent)
    {
        if (agent.Recipe is null) return;
        bool opened;
        try
        {
            string file = Path.Combine(_places.State, $"sign-in-{agent.Key}.cmd");
            Directory.CreateDirectory(_places.State);
            File.Delete(SignInResult(agent));
            AgentGuidance.WriteAtomically(file, SignInFile(agent));
            opened = _openWindow(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Change(agent, kept => kept.Facts = kept.Facts with { SignIn = SignInProgress.Finished, SignInCode = -1, Answer = SignedInAnswer.NotAsked });
            return;
        }
        Change(agent, kept => kept.Facts = kept.Facts with
        {
            SignIn = opened ? SignInProgress.WindowOpen : kept.Facts.SignIn,
            Answer = SignedInAnswer.NotAsked,
        });
        if (opened) _trail(new SetUpTrailLine("outside assistant sign-in opened", $"opened {agent.DisplayName}’s sign-in window"));
    }

    private string SignInResult(AssistantSetUpAgent agent) => Path.Combine(_places.State, $"sign-in-{agent.Key}.result");

    /// <summary>
    /// The window's own lines around the maker's sign-in, and its exit code,
    /// which is all that is kept. It names no folder of the teacher's: cmd reads
    /// a file in the PC's older character set, which a name may not be in.
    /// </summary>
    internal static string SignInFile(AssistantSetUpAgent agent) => string.Join("\r\n",
        "@echo off",
        "echo " + AssistantSetUpWording.Filled(AssistantSetUpWording.SignInWindowIntro, agent),
        "echo.",
        $"\"%USERPROFILE%\\{agent.Recipe!.Programs[0].Path.Replace('/', '\\')}\" {string.Join(' ', agent.SignInArguments)}",
        "set \"ended=%errorlevel%\"",
        $">\"%~dp0sign-in-{agent.Key}.result\" echo %ended%",
        "echo.",
        "echo " + AssistantSetUpWording.SignInWindowDone,
        "");

    /// <summary>The app's own <c>openWindow</c>: a console window that stays open, as the doors' do.</summary>
    public static bool OpenSignInWindow(string file) =>
        OutsideDoor.Start(OutsideDoor.StartInfo(file, [], Path.GetDirectoryName(file)!));

    /// <summary>Check Again: what the sign-in window reported, then the maker's own signed-in question where there is one.</summary>
    public Task CheckAgainAsync(AssistantSetUpAgent agent) => Task.Run(async () =>
    {
        Refresh();
        if (ReadSignInCode(agent) is { } code)
            Change(agent, kept => kept.Facts = kept.Facts with { SignIn = SignInProgress.Finished, SignInCode = code });
        AssistantSetUpFacts facts;
        lock (_gate) facts = _kept[agent.Key].Facts;
        bool finished = facts.SignIn == SignInProgress.Finished;
        if (agent.SignedInCheckArguments is not null && !(finished && facts.SignInCode != 0))
            await AskWhetherSignedInAsync(agent).ConfigureAwait(false);
        else if (finished)
            _trail(CheckedLine(agent, facts.SignInCode == 0
                ? "the sign-in finished" : $"not confirmed (the sign-in ended with {facts.SignInCode})"));
    });

    private int? ReadSignInCode(AssistantSetUpAgent agent)
    {
        try
        {
            return int.TryParse(File.ReadAllText(SignInResult(agent)).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int code)
                ? code : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SetUpTrailLine CheckedLine(AssistantSetUpAgent agent, string found) =>
        new("outside assistant sign-in checked", $"checked {agent.DisplayName}’s sign-in: {found}");

    /// <summary>Keeps the question's exit code only: what it says names the account.</summary>
    private async Task AskWhetherSignedInAsync(AssistantSetUpAgent agent)
    {
        if (agent.Recipe is null || agent.SignedInCheckArguments is null) return;
        var exit = new SetUpExit(SetUpRunEnding.CouldNotStart);
        string folder = Path.Combine(_places.Temporary, $"plantoir-sign-in-check-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            exit = await _world.RunAsync(
                new SetUpCommand(_places.InHome(agent.Recipe.Programs[0].Path), agent.SignedInCheckArguments,
                                 SetUpRunner.ChildEnvironment(_places, folder, new Dictionary<string, string>()), folder),
                LongestQuestion, CancellationToken.None).ConfigureAwait(false);
            HeldFiles.RemoveAskingAgain(() => Directory.Delete(folder, recursive: true));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The question's answer stands; a folder left in the temporary one is Windows' to clear.
        }
        int code = exit.Ending == SetUpRunEnding.Exited ? exit.Code : -1;
        bool signedIn = code == agent.SignedInExitCode;
        Change(agent, kept => kept.Facts = kept.Facts with { Answer = signedIn ? SignedInAnswer.SignedIn : SignedInAnswer.NotSignedIn });
        _trail(CheckedLine(agent, signedIn ? "signed in" : $"not confirmed (the check answered {code})"));
    }

    // ---- Remove -----------------------------------------------------------------

    /// <summary>
    /// Takes away what the record says Plantoir's set-up added, and nothing else,
    /// then forgets it. False when it was not started, because
    /// <see cref="CanRemove"/> is.
    /// </summary>
    public async Task<bool> RemoveAsync(AssistantSetUpAgent agent)
    {
        lock (_gate)
        {
            if (!CanRemoveHeld(agent)) return false;
            _kept[agent.Key].IsBeingRemoved = true;
        }
        Changed?.Invoke();
        bool everything = false;
        try
        {
            await Task.Run(() =>
            {
                if (_record.EntryFor(agent.Key) is not { } entry) return;
                SetUpRemoval removal = _record.TakeAway(entry, agent.Recipe!);
                try
                {
                    if (removal.FinishedCleanly) _record.Forget(agent.Key);
                    everything = removal.FinishedCleanly;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                _trail(new SetUpTrailLine("outside assistant removed", RemovedLine(agent, removal)));
            }).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                Kept kept = _kept[agent.Key];
                kept.IsBeingRemoved = false;
                kept.RemoveLeftSomething = !everything;
                kept.Facts = Forgetting(kept.Facts);
            }
            Refresh();
        }
        return true;
    }

    private static string RemovedLine(AssistantSetUpAgent agent, SetUpRemoval removal) =>
        $"removed the copy of {agent.DisplayName} Plantoir set up ({removal.RemovedPaths + removal.RemovedFolders} items, {removal.StartUpLinesRemoved} start-up blocks"
        + (removal.StartUpLinesShared > 0 ? $", {removal.StartUpLinesShared} left because another set-up also added them" : "")
        + (removal.StartUpLinesNotFound > 0 ? $", {removal.StartUpLinesNotFound} left because the teacher had changed them" : "")
        + (removal.FinishedCleanly ? "" : ", not everything could be taken away") + ")";
}
