namespace Plantoir.Core.Undo;

/// <summary>
/// #1071 D3b (the mac's <c>UndoWebsiteRecovery</c>, D4b MEDIUM 1 and D6): a
/// step in flight whose process is gone and which sets a website is settled
/// by the ordinary recovery through the website host, in the background,
/// after the launch's recovery of each list and after each action's. One run
/// per list at a time; the step's leases taken, each website read ahead with
/// the list free, and inside the list's lock only a roll-back reaches the
/// host. A host that did not answer is asked again only on the refused-swap
/// schedule (key <c>website settling#&lt;folder&gt;</c>).
/// </summary>
internal static class UndoWebsiteRecovery
{
    // MARK: - Stored properties

    private static readonly object _guard = new();

    /// <summary>Makes the host a settling reads: set by the app at launch, never under a test unless the test sets a fake. A new host for each settling.</summary>
    private static Func<IUndoWebsiteHost>? _makeHost;

    /// <summary>Where a settling that failed says so (the app's startup log).</summary>
    private static Action<string>? _diagnostic;

    /// <summary>The settling running on each list, by its folder: one at a time per list.</summary>
    private static readonly Dictionary<string, Task> _settling = new(StringComparer.OrdinalIgnoreCase);

    // MARK: - Functions

    internal static void UseHost(Func<IUndoWebsiteHost>? make, Action<string>? diagnostic = null)
    {
        lock (_guard)
        {
            _makeHost = make;
            _diagnostic = diagnostic;
        }
    }

    private static IUndoWebsiteHost? Host()
    {
        Func<IUndoWebsiteHost>? make;
        lock (_guard) make = _makeHost;
        return make?.Invoke();
    }

    internal static string ScheduleKey(UndoJournal journal) => "website settling#" + UndoProcessMemory.KeyOf(journal.Folder);

    /// <summary>Each step in flight on <paramref name="journal"/>, whose process is gone, that sets a website; read without the list's lock.</summary>
    internal static List<UndoStep> CutOffWebsiteSteps(UndoJournal journal)
    {
        var steps = new List<UndoStep>();
        foreach (UndoFoldedStep record in CutOffWebsiteRecords(journal)) steps.Add(record.Step);
        return steps;
    }

    /// <summary><see cref="CutOffWebsiteSteps"/> as folded, with the one pages each step's lines name (#1071 D4c2).</summary>
    internal static List<UndoFoldedStep> CutOffWebsiteRecords(UndoJournal journal)
    {
        var steps = new List<UndoFoldedStep>();
        UndoReading reading;
        try { reading = journal.Read(); }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return steps;
        }
        foreach (UndoFoldedStep record in reading.Folded.Steps.Values)
        {
            if (!record.IsInFlight || !record.Readable || !UndoRecovery.MaySettle(record, journal)) continue;
            bool setsAWebsite = false;
            foreach (UndoOp op in record.Step.Ops)
            {
                if (op.Kind == UndoOp.External && op.Target is { } target && UndoDeployStep.IsWebsiteTarget(target)) setsAWebsite = true;
            }
            if (setsAWebsite) steps.Add(record);
        }
        return steps;
    }

    /// <summary>
    /// Settles each such step through the host, holding its lease as any
    /// recovery does; returns how many steps the recovery settled. The host is
    /// read before the list's lock is taken; inside it only a roll-back is sent.
    /// </summary>
    internal static async Task<int> SettleAsync(UndoJournal journal, Func<IUndoExternalPlaces, UndoDoor> doorWith, IUndoExternalPlaces? basePlaces)
    {
        if (Host() is not { } host) return 0;
        List<UndoFoldedStep> records = CutOffWebsiteRecords(journal);
        if (records.Count == 0) return 0;
        string key = ScheduleKey(journal);
        if (!journal.Memory.RefusedSwapIsDue(key, journal.Now)) return 0;
        var watching = new UndoWebsiteAnswerWatcher(host);
        var places = new UndoMovePlaces(basePlaces, watching);
        // A cut-off Undo of a first deploy is judged against the one page its
        // lines name (#1071 D4c2): live, the Undo took effect.
        var steps = new List<UndoStep>();
        foreach (UndoFoldedStep record in records)
        {
            places.NoteRecorded(record.StoodIn);
            steps.Add(record.Step);
        }
        // Plantoir stopped mid-upload: a Cloudflare one page no line names is
        // known by its message (#1071 D4c3, the mac's onePagesLiveByTheirMessage).
        places.NoteRecorded(await OnePagesLiveByTheirMessageAsync(records, watching, places).ConfigureAwait(false));
        UndoRecoveryRun run = await UndoRecoveryLeases.RecoverHoldingAsync(journal, places, steps, doorWith).ConfigureAwait(false);
        // A step the host answered for, left for another reason (a file of it in
        // use), waits its turn on the same schedule: never read again at every action.
        bool leftForLater = run.Left is { } left && steps.Any(step => left.ContainsKey(step.Seq));
        if (watching.MetAHostThatDidNotAnswer || leftForLater) journal.Memory.NoteARefusedSwap(key, journal.Now);
        else journal.Memory.ForgetTheRefusedSwap(key);
        return run.Settled.Count;
    }

    /// <summary>
    /// The one pages live on Cloudflare Pages for cut-off Undos of a first
    /// deploy whose lines name none, known by their message, by target (the
    /// mac's <c>onePagesLiveByTheirMessage</c>). Netlify's draft is always named
    /// before its swap, so Netlify is never asked. Read before the list's lock,
    /// once: what the site shows is kept in <paramref name="places"/>, so a host
    /// that did not answer leaves the step for the next try, never judged by a
    /// second read that knows no message.
    /// </summary>
    internal static async Task<Dictionary<string, UndoJson>> OnePagesLiveByTheirMessageAsync(List<UndoFoldedStep> records, IUndoWebsiteHost host, UndoMovePlaces places)
    {
        var known = new Dictionary<string, UndoJson>(StringComparer.Ordinal);
        foreach (UndoFoldedStep record in records)
        {
            foreach ((string target, UndoJson version) in record.StoodIn) known[target] = version;
        }
        var found = new Dictionary<string, UndoJson>(StringComparer.Ordinal);
        foreach (UndoFoldedStep record in records)
        {
            foreach (UndoOp op in record.Step.Ops)
            {
                if (op.Kind != UndoOp.External || op.ValueBefore is not UndoJson.Null || op.Target is not { } target || !UndoDeployStep.IsWebsiteTarget(target)) continue;
                if (known.ContainsKey(target) || UndoDeployStep.DestinationOf(target) is not { } destination || destination == "netlify") continue;
                if (UndoWebsitePlace.PartsOf(op.ValueAfter, destination) is not { } named) continue;
                UndoWebsiteReadBack read = await host.ReadBackAsync(destination, named.Site).ConfigureAwait(false);
                places.NoteTheReadBack(destination, named.Site, read.Live);
                if (read.OnePage is { } version)
                    found[target] = UndoWebsitePlace.VersionOf(version, named.Site, destination);
            }
        }
        return found;
    }

    /// <summary>
    /// <see cref="SettleAsync"/> on a thread of its own, awaited by no caller;
    /// one at a time per list. Returns the run (a test awaits it), or null when
    /// there is no host or one is already running on this list. Never throws:
    /// a failure goes to the diagnostic and leaves the step for the next try.
    /// </summary>
    internal static Task? StartSettling(UndoJournal journal, Func<IUndoExternalPlaces, UndoDoor> doorWith, IUndoExternalPlaces? basePlaces = null)
    {
        string key = UndoProcessMemory.KeyOf(journal.Folder);
        Action<string>? diagnostic;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task running;
        lock (_guard)
        {
            if (_makeHost is null || _settling.ContainsKey(key)) return null;
            diagnostic = _diagnostic;
            running = Settle(start.Task, journal, doorWith, basePlaces, key, diagnostic);
            _settling[key] = running;
        }
        start.SetResult();
        return running;
    }

    private static async Task Settle(Task started, UndoJournal journal, Func<IUndoExternalPlaces, UndoDoor> doorWith,
                                     IUndoExternalPlaces? basePlaces, string key, Action<string>? diagnostic)
    {
        await started.ConfigureAwait(false);
        try
        {
            // Off the caller's thread: the caller (a launch, an action) goes on at once.
            await Task.Run(() => SettleAsync(journal, doorWith, basePlaces)).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // On the schedule too, so a fault that stays is not met, and said, at every action.
            journal.Memory.NoteARefusedSwap(ScheduleKey(journal), journal.Now);
            diagnostic?.Invoke($"undo website settling did not finish: {error.GetType().Name}");
        }
        finally
        {
            lock (_guard) _settling.Remove(key);
        }
    }

    /// <summary>Every settling running now, finished (a test's wait; the app awaits none).</summary>
    internal static Task EverySettlingNow()
    {
        Task[] running;
        lock (_guard) running = [.. _settling.Values];
        return Task.WhenAll(running);
    }
}

/// <summary>
/// A host that notes whether any reading or roll-back met a host that did not
/// answer (the mac's <c>UndoWebsiteAnswerWatcher</c>): the background settling
/// then waits its turn on the refused-swap schedule before asking again.
/// </summary>
internal sealed class UndoWebsiteAnswerWatcher(IUndoWebsiteHost host) : IUndoWebsiteHost
{
    // MARK: - Stored properties

    private readonly object _guard = new();
    private bool _didNotAnswer;

    // MARK: - Computed properties

    internal bool MetAHostThatDidNotAnswer
    {
        get { lock (_guard) return _didNotAnswer; }
    }

    // MARK: - Functions

    public UndoWebsiteLive Live(string destination, string site) => Noted(host.Live(destination, site));

    public async Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) =>
        Noted(await host.LiveAheadAsync(destination, site).ConfigureAwait(false));

    public UndoWebsiteReadBack ReadBack(string destination, string site) => Noted(host.ReadBack(destination, site));

    public async Task<UndoWebsiteReadBack> ReadBackAsync(string destination, string site) =>
        Noted(await host.ReadBackAsync(destination, site).ConfigureAwait(false));

    public bool MakeLive(string destination, string site, string version)
    {
        bool made = host.MakeLive(destination, site, version);
        if (!made) NoteItDidNotAnswer();
        return made;
    }

    public bool PutBack(UndoPutBackRequest request)
    {
        bool made = host.PutBack(request);
        if (!made) NoteItDidNotAnswer();
        return made;
    }

    private UndoWebsiteReadBack Noted(UndoWebsiteReadBack read)
    {
        Noted(read.Live);
        return read;
    }

    private UndoWebsiteLive Noted(UndoWebsiteLive live)
    {
        if (live is UndoWebsiteLive.NotAnswered) NoteItDidNotAnswer();
        return live;
    }

    private void NoteItDidNotAnswer()
    {
        lock (_guard) _didNotAnswer = true;
    }
}
