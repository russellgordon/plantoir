using Plantoir.Core.Scripting;

namespace Plantoir.Core.Undo;

/// <summary>What a choice of Edit ▸ Undo or Redo did: the outcome and the step it moved (null: nothing moved).</summary>
internal sealed record EditUndoChoice(UndoOutcome Outcome, UndoMenuJudged? Moved, string? WorkingFolder, bool ActedOnTheTextBox = false)
{
    internal bool MovedTheStep => Moved is not null;

    /// <summary>The question asked when Obsidian was still running after the yes: nothing moved (Round 28 number 4); null otherwise.</summary>
    internal UndoObsidianHold.Question? ObsidianDidNotClose { get; init; }

    /// <summary>What the window says because nothing moved: the ruled title and message (#949 E3); null says nothing.</summary>
    internal EditUndoSaid? Said { get; init; }

    /// <summary>#949 E6: the step and its pages as read just before the move (null when nothing moved or nothing was read).</summary>
    internal UndoDeployOffer.Before? ReadBeforeTheMove { get; init; }

    /// <summary>#949 E6: the sections the move left out of step with their websites, for the offer to deploy.</summary>
    internal UndoDeployDecision? DeployOffer { get; init; }

    /// <summary>#949 S7c1: the question about the new website after an Undo of Roll Over (null: none asked).</summary>
    internal UndoNewWebsiteQuestion? NewWebsiteQuestion { get; init; }

    /// <summary>Round 43 number 67: what the move does to a removal's bands (empty: nothing), one for each course of a Remove Group (#827).</summary>
    internal IReadOnlyList<Models.RemovalBannerMove> RemovalBanners { get; init; } = [];

    /// <summary>#949 E5's review (LOW 1): the teacher chose Cancel at the Obsidian question, so nothing moved.</summary>
    internal bool ChoseCancel { get; init; }

    /// <summary>Round 37 number 6: the Obsidian question could not be shown, so nothing moved.</summary>
    internal bool QuestionCouldNotBeShown { get; init; }
}

/// <summary>The answer to the Obsidian question before an Undo or Redo: go ahead, Cancel, or not shown at all (Round 37 number 6: another message open).</summary>
public enum UndoObsidianAnswer
{
    GoAhead,
    Cancel,
    AnotherMessageIsOpen,
}

/// <summary>
/// #949 E1e (Win-35's question): what the Edit menu needs to ask about
/// Obsidian before it moves a step, as the mac's Edit menu does. The check is
/// about the named step only, off the UI thread (null asks nothing); the
/// question is the window's; the calls are the rename's own.
/// </summary>
internal sealed record EditUndoObsidian(
    Func<UndoForThisProcess, long, UndoObsidianHold.Direction, UndoObsidianHold.Request?> Check,
    Func<UndoObsidianHold.Request, UndoObsidianHold.Direction, Task<UndoObsidianAnswer>> Ask,
    UndoObsidianHold.ObsidianCalls Calls)
{
    /// <summary>Every vault open now (none given: none), for the greying of Redo Remove Group (#827).</summary>
    internal Func<IReadOnlyList<string>> OpenVaultPaths { get; init; } = () => [];

    /// <summary>
    /// Redo Remove Group while a course it would take out again is open in
    /// Obsidian (#827, #1002; the mac's <c>ReferenceGroupObsidianHold</c>):
    /// greyed, its title still naming the step, and nothing is asked. Any
    /// other answer as judged. Read at every refresh, and coming back from
    /// Obsidian is one (the window's <c>Activated</c>).
    /// </summary>
    internal static UndoMenuJudged WithTheGroupsCoursesOpen(UndoMenuJudged redo, Func<IReadOnlyList<string>> openVaultPaths)
    {
        if (!redo.IsEnabled || redo.CoursesRemoved.Count == 0 || redo.WorkingFolder is not { } folder) return redo;
        IEnumerable<string> courses = redo.CoursesRemoved.Select(name => Path.Combine(folder, "courses", name));
        return Models.ReferenceGroupActions.AnyIsOpenInObsidian(courses, openVaultPaths()) ? redo with { IsEnabled = false } : redo;
    }

    /// <summary>The real check: the vaults open now, then the named step's answer (<see cref="UndoObsidianHold.AnswerForTheNamedStep"/>).</summary>
    internal static Func<UndoForThisProcess, long, UndoObsidianHold.Direction, UndoObsidianHold.Request?> CheckWith(Func<IReadOnlyList<string>> openVaultPaths) =>
        (list, seq, direction) =>
        {
            IReadOnlyList<string> vaults = openVaultPaths();
            if (vaults.Count == 0) return null;
            return UndoObsidianHold.AnswerForTheNamedStep(list.Journal, seq, direction, vaults);
        };
}

/// <summary>
/// The text box that had focus when the menu opened or the key was pressed
/// (#949 E1b): Edit ▸ Undo and Redo act on it, with its own undo, plain
/// "Undo" and "Redo" enabled by its <c>CanUndo</c> and <c>CanRedo</c>.
/// </summary>
public sealed record EditUndoTextBox(bool CanUndo, bool CanRedo, Action Undo, Action Redo);

/// <summary>
/// #949 E1: Edit ▸ Undo and Edit ▸ Redo for one window, its model in Core so
/// it is tested without a window (the mac's <c>UndoMenuState</c> and
/// <c>EditUndoCommandsModel</c>). The list read is the front window's working
/// folder's (<see cref="FrontWorkingFolder"/>, the app's
/// <c>FrontmostWorkingFolder</c>: with Settings in front, the folder window
/// behind it; with no folder window, the no-folder list), judged off the UI
/// thread at the refresh points; the last answer is shown until the next is
/// ready, so the menu never waits. A choice moves exactly the step it named.
/// </summary>
internal sealed class EditUndoMenu(Func<string?> frontWorkingFolder, Func<string?, UndoForThisProcess> listFor, EditUndoObsidian? obsidian = null,
                                    IProgramUsingAFile? programs = null, Func<IUndoWebsiteHost>? website = null,
                                    UndoDeployFacts? deployFacts = null, bool asksTheHostForRedo = true,
                                    UndoRedoHostAsking? redoAsking = null)
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly object _guard = new();

    private UndoMenuJudgedAnswers _last = UndoMenuJudgedAnswers.BothGreyed;

    /// <summary>The answers as the list alone gave them, before the host's was applied: a newer answer of the host is applied to these.</summary>
    private UndoMenuJudgedAnswers _lastByTheListAlone = UndoMenuJudgedAnswers.BothGreyed;

    private string? _judgedFolder;

    private long _refreshes;

    /// <summary>#1240: why Undo was last said to be greyed, so the support log has it once and not on every look (null: it was enabled).</summary>
    private string? _saidWhyGreyed;

    /// <summary>#1071 D5b: the Redo Deploy the last kept answer offered, as it would be asked about (null: none).</summary>
    private UndoRedoAsked? _judgedRedo;

    /// <summary>#1071 D5b: the host's kept answers and the askings, shared with this menu's <see cref="ForFolder"/> copies.</summary>
    private readonly UndoRedoHostAsking _redoAsking = redoAsking ?? new UndoRedoHostAsking();

    /// <summary>The answers the items were last drawn from: an overtaken choice's trail line names the step's course, section and bare title from it.</summary>
    private UndoMenuJudgedAnswers _drawn = UndoMenuJudgedAnswers.BothGreyed;

    /// <summary>#1240: where the support-log line saying why Undo is greyed goes; null: said nowhere.</summary>
    internal Action<string>? Diagnostic { get; init; }

    // ---- Computed properties ---------------------------------------------------------

    /// <summary>The folder the front window shows now (null: none).</summary>
    internal string? FrontWorkingFolder => frontWorkingFolder();

    /// <summary>The last answer judged, read without waiting.</summary>
    internal UndoMenuJudgedAnswers Last
    {
        get { lock (_guard) return _last; }
    }

    /// <summary>The folder whose list the last answer read (null: the no-folder list).</summary>
    internal string? JudgedFolder
    {
        get { lock (_guard) return _judgedFolder; }
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The app's lists, by the front window's folder.</summary>
    internal static EditUndoMenu ForTheApp(Func<string?> frontWorkingFolder, EditUndoObsidian? obsidian = null) =>
        new(frontWorkingFolder, folder => UndoLists.Current.ForWorkingFolder(folder), obsidian, website: () => UndoWebsiteHostOverHttps.ForTheApp(),
            deployFacts: UndoDeployFacts.Live, asksTheHostForRedo: !UndoDeployFacts.IsTheTestHost)
        {
            Diagnostic = line => UndoReach.Diagnostic?.Invoke(line),   // the app's support log
        };

    /// <summary>
    /// A new host for one move to read and roll websites back through (#1071 D3a2):
    /// the app's is the real one; with none given, no host. Made afresh at every
    /// read, as the mac makes a new <c>UndoWebsiteHostOverHTTPS</c> for every
    /// move, so a token (or a failed read of one) is never kept from one move to
    /// the next (D3a2's review, MEDIUM 1).
    /// </summary>
    internal IUndoWebsiteHost WebsiteHost => website?.Invoke() ?? new UndoNoWebsiteHost();

    /// <summary>#949 E5: the same lists and Obsidian half, judged for one folder (the assistant window's), whatever is in front.</summary>
    internal EditUndoMenu ForFolder(string folder) => new(() => folder, listFor, obsidian, programs, website, deployFacts, asksTheHostForRedo, _redoAsking)
    {
        Diagnostic = Diagnostic,
    };

    /// <summary>#1071 D5b: whether a Redo Deploy's website is asked about: never under the test host with the app's own host, never with no host given.</summary>
    internal bool AsksTheHostForRedo => asksTheHostForRedo && website is not null;

    /// <summary>#1071 D5b: an answer from the host landed and the menu was judged again with it (raised off the UI thread).</summary>
    internal event Action? JudgedAgainByTheHost;

    /// <summary>#1071 D5b: Plantoir came to the front; the next refresh asks the host again.</summary>
    internal void NoteCameToTheFront() => _redoAsking.NoteCameToTheFront();

    /// <summary>#1071 D5b: how many askings of the host have not answered yet.</summary>
    internal int AskingsUnanswered => _redoAsking.Unanswered;

    /// <summary>#1071 D5b: returns once every asking has answered and the menu with it (for a test).</summary>
    internal Task HostAnswered() => _redoAsking.Answered();

    /// <summary>#1071 D5b: the askings not answered yet, oldest first (for a test that awaits one of them).</summary>
    internal IReadOnlyList<Task> AskingsOpen() => _redoAsking.Open();

    /// <summary>#1071 D5b: the Redos an answer of the host is kept for: one at most for each list.</summary>
    internal IReadOnlyList<UndoRedoAsked> RedosAnswered() => _redoAsking.Answers();

    /// <summary>#1071 D5a: the facts a deploy's greying reads (the app's: <see cref="UndoDeployFacts.Live"/>); none given, it knows nothing and never greys.</summary>
    internal UndoDeployFacts DeployFacts => deployFacts ?? UndoDeployFacts.KnowsNothing;

    /// <summary>
    /// A refresh point (a change to the list made here, a window activated or
    /// closed, the Edit menu opening): the front folder's list judged on the
    /// thread pool. A refresh overtaken by a newer one is not kept (false).
    ///
    /// <para>#1240: a look that may have failed (a file another program had
    /// for a moment) is not "nothing to undo", so the list is looked at once
    /// more, at once, and that answer stands: never a loop, never a wait. The
    /// next opening of the menu looks again.</para>
    /// </summary>
    internal async Task<bool> Refresh()
    {
        long number;
        lock (_guard) number = ++_refreshes;
        string? folder = frontWorkingFolder();
        UndoMenuJudgedAnswers answers = await LookAtTheList(folder);
        bool lookedTwice = answers.MayBeAFailedLook;
        if (lookedTwice) answers = await LookAtTheList(folder);
        // #1071 D5b: a Redo Deploy offered: which one, read off this thread,
        // so the host's answer is used only for it. The host is not asked here.
        (UndoRedoAsked Asked, UndoJournal Journal)? redoNow = null;
        if (AsksTheHostForRedo && answers.Redo.IsEnabled && answers.Redo.Seq is { } redoSeq)
            redoNow = await RedoDeployOffered(folder, redoSeq);
        string? toSay = null;
        lock (_guard)
        {
            if (number != _refreshes) return false;
            _lastByTheListAlone = answers;
            _last = _redoAsking.WithTheAnswer(answers, redoNow?.Asked);
            _judgedFolder = folder;
            _judgedRedo = redoNow?.Asked;
            // Inside the lock, so an older refresh never forgets what a newer one keeps.
            _redoAsking.RefreshKept(redoNow?.Asked);
            string? why = answers.Undo.WhyGreyed;
            if (why is not null && why != _saidWhyGreyed) toSay = $"Edit > Undo is greyed: {why}{(lookedTwice ? " (looked at twice)" : "")}";
            _saidWhyGreyed = why;
        }
        if (toSay is not null) Diagnostic?.Invoke(toSay);
        if (redoNow is { } offered) _redoAsking.AskIfNotAsked(offered.Asked, offered.Journal, WebsiteHost, Landed);
        return true;
    }

    /// <summary>
    /// #1240: the list judged for a key pressed while its item is greyed: an
    /// answer overtaken by another refresh still under way is asked for again,
    /// so the press is never decided by the look before it.
    /// </summary>
    internal async Task RefreshForAPress()
    {
        while (!await Refresh()) { }
    }

    /// <summary>One look at a folder's list, both answers, off the calling thread; a look that fails says so and names nothing.</summary>
    private async Task<UndoMenuJudgedAnswers> LookAtTheList(string? folder)
    {
        try
        {
            // The list opened off this thread too: opening it reads the
            // folder's identity file, which a cloud folder may have to fetch
            // (E1a's review, MEDIUM 1).
            UndoMenuJudgedAnswers answers = await UndoMenuReading.JudgeOffTheUiThread(() => listFor(folder).Door(), DeployFacts);
            if (obsidian is { } hold)
                answers = answers with { Redo = await Task.Run(() => EditUndoObsidian.WithTheGroupsCoursesOpen(answers.Redo, hold.OpenVaultPaths)) };
            return answers;
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return UndoMenuJudgedAnswers.TheLookFailed(error);
        }
    }

    /// <summary>The Redo Deploy with a web-host leg the list offers now, when it is step <paramref name="seq"/>; read on the thread pool, without the list's lock.</summary>
    private async Task<(UndoRedoAsked Asked, UndoJournal Journal)?> RedoDeployOffered(string? folder, long seq)
    {
        try
        {
            return await Task.Run<(UndoRedoAsked Asked, UndoJournal Journal)?>(() =>
            {
                UndoJournal journal = listFor(folder).Journal;
                if (UndoRedoChangedSince.Candidate(journal) is not { } found || found.Asked.Seq != seq) return null;
                return (found.Asked, journal);
            });
        }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// An answer kept for <paramref name="asked"/>: when it is the Redo still
    /// offered, it is applied to what was last judged. On the thread pool, so
    /// it never asks which folder is in front: that is the window's to say, on
    /// the interface thread (#1096). A refresh under way applies the kept
    /// answer itself when it lands.
    /// </summary>
    private Task Landed(UndoRedoAsked asked)
    {
        lock (_guard)
        {
            if (asked != _judgedRedo) return Task.CompletedTask;
            _last = _redoAsking.WithTheAnswer(_lastByTheListAlone, asked);
        }
        JudgedAgainByTheHost?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>Both items as the menu shows them as it opens, the course in brackets decided from the front window now.</summary>
    internal (UndoMenuItem Undo, UndoMenuItem Redo) Shown(UndoMenuFront front)
    {
        UndoMenuJudgedAnswers answers = Last;
        lock (_guard) _drawn = answers;
        return (answers.Undo.Shown(front), answers.Redo.Shown(front));
    }

    /// <summary>Both items with a text box in focus: its own undo, plain words; without one, the step's (<see cref="Shown(UndoMenuFront)"/>).</summary>
    internal (UndoMenuItem Undo, UndoMenuItem Redo) Shown(UndoMenuFront front, EditUndoTextBox? focused)
    {
        if (focused is null) return Shown(front);
        return (new UndoMenuItem(UndoMenuTitles.Word(true), focused.CanUndo, null),
                new UndoMenuItem(UndoMenuTitles.Word(false), focused.CanRedo, null));
    }

    /// <summary>
    /// The one line for an item whose step was overtaken: from the answer the
    /// item was drawn from, so it names the course and section and the bare
    /// title, never " (CODE)" (E3's review, LOW 2).
    /// </summary>
    private UndoTrailLine OvertakenTrailLine(bool backward, UndoMenuItem shown)
    {
        UndoMenuJudgedAnswers drawn;
        lock (_guard) drawn = _drawn;
        UndoMenuJudged drawnFrom = backward ? drawn.Undo : drawn.Redo;
        if (drawnFrom.Seq == shown.Seq)
        {
            return EditUndoWording.RefusedTrailLine(drawnFrom, EditUndoWording.ReasonNotTheNamedStep, false);
        }
        return new UndoTrailLine(ActivityTrail.Event.UndoOrRedoRefused, null, null,
            EditUndoWording.RefusedLine(UndoMenuTitles.Word(backward), EditUndoWording.ReasonNotTheNamedStep, false));
    }

    /// <summary>The item chosen with a text box in focus: the box's own undo runs and the list is not touched; without one, <see cref="Choose(bool, UndoMenuItem, Action{UndoTrailLine}?)"/>.</summary>
    internal Task<EditUndoChoice> Choose(bool backward, UndoMenuItem shown, EditUndoTextBox? focused, Action<UndoTrailLine>? trail)
    {
        if (focused is null) return Choose(backward, shown, trail);
        bool can = backward ? focused.CanUndo : focused.CanRedo;
        if (can)
        {
            if (backward) focused.Undo();
            else focused.Redo();
        }
        return Task.FromResult(new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, JudgedFolder, ActedOnTheTextBox: can));
    }

    /// <summary>
    /// The item chosen: the step it named moved, off the UI thread, in the
    /// list the answer was judged from; another step newest now is refused
    /// before anything moves. One trail line "undid or redid a change" on a
    /// move; "undo or redo refused" for a choice that did not move the step it
    /// named, with the ruled words to say where a reason has them (#949 E3,
    /// the mac's u7-25). The menu is judged again either way.
    /// </summary>
    internal async Task<EditUndoChoice> Choose(bool backward, UndoMenuItem shown, Action<UndoTrailLine>? trail)
    {
        UndoMenuJudged judged = backward ? Last.Undo : Last.Redo;
        string? folder = JudgedFolder;
        if (shown.Seq is not { } seq || !shown.IsEnabled || judged.Seq != seq)
        {
            // Overtaken or greyed: nothing moves, and the menu is judged again (E1a's review, LOW 2).
            // An item that named a step now overtaken says nothing (the menu redraws): one trail line (E3).
            if (shown.Seq is not null && shown.IsEnabled)
            {
                trail?.Invoke(OvertakenTrailLine(backward, shown));
            }
            await Refresh();
            return new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, folder);
        }
        MoveResult outcome;
        if (obsidian is null)
        {
            outcome = await Move(backward, folder, seq);
        }
        else
        {
            // Obsidian holding the named step's course folder is asked about
            // first, in either direction (#949 E1e, Win-35's question; the
            // mac's u7-14c). Cancel, a step no longer the named one, or
            // Obsidian still running after the yes: nothing moves.
            UndoObsidianHold.Direction direction = backward ? UndoObsidianHold.Direction.Undo : UndoObsidianHold.Direction.Redo;
            UndoObsidianHold.Request? request = await CheckObsidian(folder, seq, direction);
            if (request is null)
            {
                outcome = await Move(backward, folder, seq);
            }
            else
            {
                UndoObsidianAnswer answer = await obsidian.Ask(request, direction);
                if (answer != UndoObsidianAnswer.GoAhead)
                {
                    await Refresh();
                    return new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, folder)
                    {
                        ChoseCancel = answer == UndoObsidianAnswer.Cancel,
                        QuestionCouldNotBeShown = answer == UndoObsidianAnswer.AnotherMessageIsOpen,
                    };
                }
                // A hold begun while the question was open (an assistant's
                // turn starting) is looked for too, before Obsidian is quit
                // (the review of E2a, LOW 2): nothing is quit for an Undo the
                // hold would refuse.
                bool heldAfterTheYes = false;
                UndoObsidianHold.Held<MoveResult> held = await UndoObsidianHold.ClosingObsidianAsync(
                    request, obsidian.Calls,
                    // Judged off this thread: it takes the journal's lock and
                    // reads its files (E1e's review, MEDIUM 1).
                    () => Task.Run(() =>
                    {
                        if (!StillTheNamedStep(folder, seq, direction)) return false;
                        heldAfterTheYes = UndoLeaseCheck.IsAnyHeld(judged.Leases, UndoHoldsInThisCopy.Now());
                        return !heldAfterTheYes;
                    }),
                    () => Move(backward, folder, seq),
                    result => result.Outcome.Kind is UndoOutcomeKind.Undone or UndoOutcomeKind.Redone);
                if (held.Kind != UndoObsidianHold.HeldKind.ActRan || held.ActOutcome is null)
                {
                    UndoObsidianHold.Question? stillOpen = null;
                    EditUndoSaid? said = null;
                    if (held.Kind == UndoObsidianHold.HeldKind.ObsidianDidNotClose)
                    {
                        // Round 28 number 4: the ruled title and sentence, and one trail line.
                        stillOpen = request.Question;
                        said = new EditUndoSaid(UndoObsidianHold.DidNotCloseTitle, UndoObsidianHold.DidNotCloseText(request.Question));
                        trail?.Invoke(EditUndoWording.RefusedTrailLine(judged, EditUndoWording.ReasonObsidianStillOpen, false));
                    }
                    else if (held.Kind == UndoObsidianHold.HeldKind.NotTheNamedStep && heldAfterTheYes)
                    {
                        // Held elsewhere now: refused as the move would refuse it, with its words.
                        var busy = new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
                        trail?.Invoke(EditUndoWording.RefusedTrailLine(judged, EditUndoWording.Reason(busy)!, false));
                        said = EditUndoWording.WhatToSay(busy, backward, judged);
                    }
                    else if (held.Kind == UndoObsidianHold.HeldKind.NotTheNamedStep)
                    {
                        trail?.Invoke(EditUndoWording.RefusedTrailLine(judged, EditUndoWording.ReasonNotTheNamedStep, false));
                    }
                    await Refresh();
                    return new EditUndoChoice(new UndoOutcome(UndoOutcomeKind.NotAvailable), null, folder) { ObsidianDidNotClose = stillOpen, Said = said };
                }
                outcome = held.ActOutcome;
            }
        }
        UndoDeployOffer.Before? before = outcome.Before;
        bool moved = outcome.Outcome.Kind is UndoOutcomeKind.Undone or UndoOutcomeKind.Redone;
        if (moved)
        {
            trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndidOrRedidAChange, judged.Course, judged.Section,
                EditUndoWording.MovedLine(judged, outcome.Outcome.LeftApart.Count)));
            UndoDeployDecision? offer = before is null ? null : await DecideTheOffer(before, outcome.Outcome.Kind == UndoOutcomeKind.Undone);
            UndoNewWebsiteQuestion? newWebsite = UndoNewWebsiteAfterRollOver.QuestionAfter(before, outcome.Outcome, judged.Course, judged.Section,
                                                                                         () => WebsiteHost);
            await Refresh();
            return new EditUndoChoice(outcome.Outcome, judged, folder) { ReadBeforeTheMove = before, DeployOffer = offer, NewWebsiteQuestion = newWebsite,
                RemovalBanners = Models.RemovalBannerMove.After(before?.Step, outcome.Outcome) };
        }
        // Nothing moved (#949 E3): one trail line for every reason but not
        // available and nothing to undo, and the ruled words where a reason
        // has them; each other reason says nothing. The list and the files are
        // as they were.
        FileHolders? holders = await WhoHolds(outcome.Outcome, folder);
        if (EditUndoWording.Reason(outcome.Outcome) is { } reason)
        {
            if (holders is { OnlyPlantoir: true }) reason += EditUndoWording.OnlyPlantoirHeldIt;
            trail?.Invoke(EditUndoWording.RefusedTrailLine(judged, reason, outcome.Outcome.ClearedTheList));
        }
        // Off the UI thread: it may look at the file refused (ruling 216).
        EditUndoSaid? toSay = await Task.Run(() => EditUndoWording.WhatToSay(outcome.Outcome, backward, judged, holders, folder));
        await Refresh();
        return new EditUndoChoice(outcome.Outcome, null, folder) { Said = toSay };
    }

    /// <summary>
    /// Round 38 number 1: who Windows says holds the file a refusal named,
    /// asked off the UI thread just after the refusal; null when not asked
    /// (no file to ask about, no folder), none when the look-up fails.
    /// </summary>
    private async Task<FileHolders?> WhoHolds(UndoOutcome outcome, string? folder)
    {
        if (EditUndoWording.FileToAskAbout(outcome) is not { } relative || folder is null) return null;
        string fullPath = Path.IsPathRooted(relative) ? relative : Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
        IProgramUsingAFile lookUp = programs ?? ProgramUsingAFileByRestartManager.ForTheApp;
        try
        {
            return await Task.Run(() => lookUp.WhoHolds(fullPath));
        }
        catch (Exception)
        {
            return FileHolders.NoneOrCannotTell;
        }
    }

    /// <summary>A move's outcome, with the step's pages read just before it (#949 E6), returned together (E6's review, LOW 2: no field to race on).</summary>
    private sealed record MoveResult(UndoOutcome Outcome, UndoDeployOffer.Before? Before);

    /// <summary>The step named, moved off the UI thread in the list it was judged from; a list that cannot be read answers ListUnavailable.</summary>
    private async Task<MoveResult> Move(bool backward, string? folder, long seq)
    {
        try
        {
            return await Task.Run(async () =>
            {
                UndoForThisProcess list = listFor(folder);
                // #1071 D3a1: every website the step names read before the
                // list's lock is taken, awaited; no host is asked inside it.
                // The app's menu passes the real host (#1071 D3a2), a new
                // one for this move alone: its tokens are read once here and
                // dropped with it.
                IUndoWebsiteHost host = WebsiteHost;
                var places = new UndoMovePlaces(null, host);
                // The move's own recovery, inside the lock, judges any other
                // website step a stopped process left: read ahead as the
                // settling reads it, with the one page its lines name or its
                // message tells. The named step last, so what is known of it stands.
                List<UndoFoldedStep> cutOff = UndoWebsiteRecovery.CutOffWebsiteRecords(list.Journal);
                foreach (UndoFoldedStep record in cutOff) places.NoteRecorded(record.StoodIn);
                places.NoteRecorded(await UndoWebsiteRecovery.OnePagesLiveByTheirMessageAsync(cutOff, host, places).ConfigureAwait(false));
                foreach (UndoFoldedStep record in cutOff) await places.ReadAheadAsync(record.Step).ConfigureAwait(false);
                if (HeadStep(list, seq, backward) is { } step) await places.ReadAheadAsync(step, standingIn: backward).ConfigureAwait(false);
                // #949 E6 (the mac's readBefore): the step's pages just before
                // it moves, on every path here, inside Obsidian's close too.
                UndoDeployOffer.Before? before = ReadBefore(list, folder, seq, backward);
                // The step's lease held while it moves, and let go however it ends (#949 E2).
                return new MoveResult(UndoLeaseTaking.Move(list, backward, seq, places), before);
            });
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return new MoveResult(new UndoOutcome(UndoOutcomeKind.ListUnavailable), null);
        }
    }

    /// <summary>The step this move names, read outside every lock so its websites can be read ahead (#1071 D3a1); null when the list cannot be read.</summary>
    private static UndoStep? HeadStep(UndoForThisProcess list, long seq, bool backward)
    {
        try
        {
            UndoObsidianHold.Direction direction = backward ? UndoObsidianHold.Direction.Undo : UndoObsidianHold.Direction.Redo;
            return UndoObsidianHold.NewestStep(list.Journal, direction) is { } step && step.Seq == seq ? step : null;
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The step's pages just before it moves (#949 E6); a list or file that cannot be read gives no offer.</summary>
    private static UndoDeployOffer.Before? ReadBefore(UndoForThisProcess list, string? folder, long seq, bool backward)
    {
        try
        {
            return UndoDeployOffer.ReadBefore(list, folder, seq, backward);
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The step's pages read again after the move, off the UI thread, and the offer decided from both reads.</summary>
    private static async Task<UndoDeployDecision?> DecideTheOffer(UndoDeployOffer.Before before, bool backward)
    {
        try
        {
            return await Task.Run(() => UndoDeployOffer.AfterTheMove(before, backward));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The Obsidian answer for the named step, off the UI thread; a list that cannot be read asks nothing (the move refuses on its own).</summary>
    private async Task<UndoObsidianHold.Request?> CheckObsidian(string? folder, long seq, UndoObsidianHold.Direction direction)
    {
        try
        {
            return await Task.Run(() => obsidian!.Check(listFor(folder), seq, direction));
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether Undo (or Redo) would still take the named step: judged again after the yes, before Obsidian is quit.</summary>
    private bool StillTheNamedStep(string? folder, long seq, UndoObsidianHold.Direction direction)
    {
        try
        {
            return UndoObsidianHold.IsStillTheNamedStep(listFor(folder).Journal, seq, direction);
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
