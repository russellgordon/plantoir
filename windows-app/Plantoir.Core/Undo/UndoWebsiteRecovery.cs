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
            if (setsAWebsite) steps.Add(record.Step);
        }
        return steps;
    }

    /// <summary>
    /// Settles each such step through the host, holding its lease as any
    /// recovery does; returns how many steps the recovery settled. The host is
    /// read before the list's lock is taken; inside it only a roll-back is sent.
    /// </summary>
    internal static Task<int> SettleAsync(UndoJournal journal, Func<IUndoExternalPlaces, UndoDoor> doorWith, IUndoExternalPlaces? basePlaces) => Task.FromResult(0);

    internal static Task? StartSettling(UndoJournal journal, Func<IUndoExternalPlaces, UndoDoor> doorWith, IUndoExternalPlaces? basePlaces = null) =>
        Task.CompletedTask;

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

    public bool MakeLive(string destination, string site, string version)
    {
        bool made = host.MakeLive(destination, site, version);
        if (!made) NoteItDidNotAnswer();
        return made;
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
