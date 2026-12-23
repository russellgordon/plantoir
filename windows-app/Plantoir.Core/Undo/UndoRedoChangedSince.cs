namespace Plantoir.Core.Undo;

/// <summary>
/// Which Redo Deploy the host was asked about (#1071 D5b, the mac's
/// <c>UndoRedoAsked</c>): the list, the step, and the list's state when it was
/// asked. Windows' fold has no newest position, so the state is the highest
/// seq in any line and the count of lines (<see cref="UndoFolded.Highest"/>,
/// <see cref="UndoFolded.Lines"/>): any line written changes the count. An
/// answer is used only while all of it is still so.
/// </summary>
internal sealed record UndoRedoAsked(string ListFolder, long Seq, long ListHighest, long ListLines);

/// <summary>The host's answer for one Redo Deploy: the line under the greyed item when the website was changed after the Undo, null when it was not or cannot be told (offered).</summary>
internal sealed record UndoRedoHostAnswer(UndoRedoAsked Asked, string? Reason);

/// <summary>
/// #1071 D5b (the mac's D7, Round 12 R1: "Redo shouldn't be offered if the
/// website was changed after an undo"): when the Redo offered is a deploy with
/// a Netlify or Cloudflare leg, the host is asked which version is live, off
/// the UI thread and holding no lock, by the move's own reading
/// (<see cref="UndoMovePlaces.ReadAheadAsync"/>) and Redo verdict
/// (<see cref="UndoDeployStep.RedoVerdictOf"/>), so menu and move judge alike.
/// </summary>
internal static class UndoRedoChangedSince
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>Whether <paramref name="step"/> is a deploy with a web-host leg: only then is a host asked.</summary>
    internal static bool HasAWebHostLeg(UndoStep step)
    {
        if (step.ActionKey != UndoDeployOffer.DeployActionKey) return false;
        foreach (UndoOp op in step.Ops)
            if (WebHostOf(op) is not null) return true;
        return false;
    }

    /// <summary>
    /// The Redo Deploy <paramref name="journal"/> offers now, as it would be
    /// asked about, with its step; null when the next Redo is not one. Reads
    /// the list without its lock. Offered by the menu's own rule: a Redo this
    /// process left part way (#1071 D4a2 fix C) is offered, so it is asked
    /// about too (the sweep of int/49). The app's doors are this process's own
    /// id, so that is the id the rule is asked with.
    /// </summary>
    internal static (UndoRedoAsked Asked, UndoFoldedStep Record)? Candidate(UndoJournal journal)
    {
        UndoReading reading = journal.Read();
        long ownPid = Environment.ProcessId;
        UndoOffered offered = journal.Offer(reading, record => UndoDoor.GivenUpOnBy(journal, record, ownPid));
        if (offered.Redo.Kind != UndoAnswerKind.Step || offered.Redo.Step is not { } record) return null;
        UndoStep step = record.Step;
        if (!HasAWebHostLeg(step)) return null;
        return (new UndoRedoAsked(journal.Folder, step.Seq, reading.Folded.Highest, reading.Folded.Lines), record);
    }

    /// <summary>The host asked about the Redo Deploy offered now, when it is still the one <paramref name="expected"/> names; null when there is none to ask about.</summary>
    internal static async Task<UndoRedoHostAnswer?> AskAsync(UndoRedoAsked expected, UndoJournal journal, IUndoWebsiteHost host)
    {
        if (Candidate(journal) is not { } found || found.Asked != expected) return null;
        string? reason = await ReasonFromTheHostAsync(found.Record, host).ConfigureAwait(false);
        return new UndoRedoHostAnswer(found.Asked, reason);
    }

    /// <summary>
    /// <c>redoGreyedChangedSince</c> for the first web-host leg the move would
    /// find changed since the Undo, or null (offered). A leg the host did not
    /// answer for cannot be told, and is offered. A first deploy's leg is
    /// judged against the one page the step's lines name (#1071 D4c2), as the
    /// move judges it.
    /// </summary>
    internal static async Task<string?> ReasonFromTheHostAsync(UndoFoldedStep record, IUndoWebsiteHost host)
    {
        UndoStep step = record.Step;
        var places = new UndoMovePlaces(null, host);
        places.NoteRecorded(record.StoodIn);
        await places.ReadAheadAsync(step).ConfigureAwait(false);
        foreach (UndoOp op in step.Ops)
        {
            if (WebHostOf(op) is not { } destination) continue;
            UndoExternalReading found = places.ReadWebsite(op.Target!, op.ValueAfter);
            if (found.CannotTell) continue;
            if (UndoDeployStep.RedoVerdictOf(op, found.NotSet ? null : found.Value, places.StoodIn(op.Target!)) != UndoDeployVerdict.ChangedSince) continue;
            int section = UndoDeployStep.SectionNumberOf(op.Target!) ?? (step.Section is { } number ? (int)number : 1);
            var situation = new UndoDeploySituation(Connected: true, TokenInSettings: true, BeforeCreated: null,
                                                    ChangedAfterTheUndo: true, Now: DateTimeOffset.UtcNow);
            if (UndoDeployStep.GreyedReason(destination, redo: true, section, situation) is { } line) return line;
        }
        return null;
    }

    /// <summary><paramref name="answers"/> with Redo greyed by <paramref name="kept"/> when it is the answer for the Redo offered now and says the website was changed; an item already greyed keeps its own line.</summary>
    internal static UndoMenuJudgedAnswers Applied(UndoRedoHostAnswer? kept, UndoRedoAsked? now, UndoMenuJudgedAnswers answers)
    {
        if (kept is null || now is null || kept.Asked != now || kept.Reason is not { } reason) return answers;
        if (!answers.Redo.IsEnabled || answers.Redo.Seq != now.Seq) return answers;
        return answers with { Redo = answers.Redo with { IsEnabled = false, Reason = reason } };
    }

    private static string? WebHostOf(UndoOp op)
    {
        if (op.Kind != UndoOp.External || op.Target is not { } target || !UndoDeployStep.IsWebsiteTarget(target)) return null;
        if (UndoDeployStep.DestinationOf(target) is not { } destination || !UndoDeployStep.WebHosts.Contains(destination)) return null;
        return destination;
    }
}

/// <summary>
/// #1071 D5b (the mac's keeping in <c>UndoMenuState</c>): the host's answers
/// kept per Redo asked about, which have been asked, and the askings not yet
/// answered, which this object owns until each answers. Shared by a window's
/// menu and the assistant window's judging of it (<see cref="EditUndoMenu.ForFolder"/>),
/// so both grey alike. Everything behind one lock, never held across an await.
/// </summary>
/// <param name="diagnostic">Where an unforeseen failure of an asking is said (none given: <see cref="UndoReach.Diagnostic"/>, the app's support log).</param>
internal sealed class UndoRedoHostAsking(Action<string>? diagnostic = null)
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly object _guard = new();
    private readonly Dictionary<UndoRedoAsked, UndoRedoHostAnswer> _kept = [];
    private readonly HashSet<UndoRedoAsked> _asked = [];
    private readonly Dictionary<int, Task> _askings = [];
    private readonly HashSet<int> _finishedBeforeKept = [];
    private readonly Dictionary<UndoRedoAsked, int> _newestAskingFor = [];
    private int _newestAsking;
    private bool _cameToTheFront;

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>How many askings of the host have not answered yet.</summary>
    internal int Unanswered
    {
        get { lock (_guard) return _askings.Count; }
    }

    /// <summary>The askings not answered yet, oldest first.</summary>
    internal IReadOnlyList<Task> Open()
    {
        lock (_guard) return [.. _askings.OrderBy(asking => asking.Key).Select(asking => asking.Value)];
    }

    /// <summary>The Redos an answer is kept for.</summary>
    internal IReadOnlyList<UndoRedoAsked> Answers()
    {
        lock (_guard) return [.. _kept.Keys];
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Plantoir came to the front: the next refresh forgets every asking, of every folder, so each Redo is asked again.</summary>
    internal void NoteCameToTheFront()
    {
        lock (_guard) _cameToTheFront = true;
    }

    /// <summary>
    /// The refresh that is kept: lowers "came to the front" and forgets what
    /// was asked if it was raised. What belongs to an earlier state of
    /// <paramref name="now"/>'s own list is forgotten too, so one Redo a list
    /// is kept, not one for each state it was ever in. Only the Redo offered
    /// NOW decides what is earlier, never an answer landing: a late answer for
    /// an earlier state must not forget the asking about this one, or every
    /// judging asks the host again without end (#949, the D line's lows).
    /// </summary>
    internal void RefreshKept(UndoRedoAsked? now)
    {
        lock (_guard)
        {
            if (_cameToTheFront)
            {
                _cameToTheFront = false;
                _asked.Clear();
            }
            if (now is null) return;
            bool IsEarlier(UndoRedoAsked state) => state.ListFolder == now.ListFolder && state != now;
            _asked.RemoveWhere(IsEarlier);
            foreach (UndoRedoAsked state in _kept.Keys.Where(IsEarlier).ToList()) _kept.Remove(state);
            foreach (UndoRedoAsked state in _newestAskingFor.Keys.Where(IsEarlier).ToList()) _newestAskingFor.Remove(state);
        }
    }

    /// <summary><paramref name="answers"/> with the kept answer for <paramref name="now"/> applied.</summary>
    internal UndoMenuJudgedAnswers WithTheAnswer(UndoMenuJudgedAnswers answers, UndoRedoAsked? now)
    {
        if (now is null) return answers;
        UndoRedoHostAnswer? kept;
        lock (_guard) kept = _kept.GetValueOrDefault(now);
        return UndoRedoChangedSince.Applied(kept, now, answers);
    }

    /// <summary>
    /// Asks <paramref name="host"/> about <paramref name="redo"/> on the thread
    /// pool unless it has been asked; until it answers the Redo stays offered.
    /// A new answer is kept and handed to <paramref name="landed"/>; the same
    /// answer again, or an older asking answering after a newer one, changes
    /// nothing. Every failure the asking can meet is no answer (offered).
    /// </summary>
    internal void AskIfNotAsked(UndoRedoAsked redo, UndoJournal journal, IUndoWebsiteHost host, Func<UndoRedoAsked, Task> landed)
    {
        int number;
        lock (_guard)
        {
            if (!_asked.Add(redo)) return;
            number = ++_newestAsking;
            _newestAskingFor[redo] = number;
        }
        Task asking = Task.Run(() => Ask(number, redo, journal, host, landed));
        lock (_guard)
        {
            if (!_finishedBeforeKept.Remove(number)) _askings[number] = asking;
        }
    }

    /// <summary>Returns once every asking has answered, and the menu with it (for a test, which never waits on a clock).</summary>
    internal async Task Answered()
    {
        while (true)
        {
            Task[] open;
            lock (_guard) open = [.. _askings.Values];
            if (open.Length == 0) return;
            await Task.WhenAll(open).ConfigureAwait(false);
        }
    }

    private async Task Ask(int number, UndoRedoAsked redo, UndoJournal journal, IUndoWebsiteHost host, Func<UndoRedoAsked, Task> landed)
    {
        try
        {
            UndoRedoHostAnswer? answer;
            try
            {
                answer = await UndoRedoChangedSince.AskAsync(redo, journal, host).ConfigureAwait(false);
            }
            catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException
                                              or UnauthorizedAccessException or HttpRequestException or TaskCanceledException)
            {
                answer = null;
            }
            if (answer is null) return;
            lock (_guard)
            {
                if (_newestAskingFor.GetValueOrDefault(redo) != number) return;
                // The same answer again changes nothing: no refresh, so asking can never feed itself.
                if (_kept.GetValueOrDefault(answer.Asked) == answer) return;
                _kept[answer.Asked] = answer;
            }
            await landed(answer.Asked).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // Nothing awaits an asking, so this is the last place its failure can be seen. The kind only: no address, no token.
            (diagnostic ?? UndoReach.Diagnostic)?.Invoke($"undo could not use the host's answer about a Redo Deploy: {error.GetType().Name}");
        }
        finally
        {
            lock (_guard)
            {
                if (!_askings.Remove(number)) _finishedBeforeKept.Add(number);
            }
        }
    }
}
