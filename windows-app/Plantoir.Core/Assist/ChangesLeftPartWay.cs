using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// Every change this app left part way and has not yet put right (#1068,
/// drawing 25c; the mac's <c>ChangesLeftPartWay</c>): the banner of each
/// section, and of each course's page for a change of the whole course
/// (ruling 240.1), reads its own here, and until the teacher presses one of its
/// buttons Plantoir goes on trying to put everything back. Its state is
/// guarded by one lock, so any thread may ask; <see cref="Changed"/> is raised
/// outside it, on the thread that made the change.
/// </summary>
public sealed class ChangesLeftPartWay
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The app's. A test makes its own.</summary>
    public static ChangesLeftPartWay Current { get; } = new();

    private readonly object _guard = new();
    private readonly List<ChangeLeftPartWay> _waiting = [];
    /// <summary>The changes one of whose buttons, or Plantoir's own try, is at work.</summary>
    private readonly HashSet<string> _beingSettled = new(StringComparer.Ordinal);
    /// <summary>The changes whose <see cref="ChangeLeftPartWay.NoteOnceFinished"/> has been called: once each, however many windows' Finish finds one done.</summary>
    private readonly HashSet<string> _noted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _tries = new(StringComparer.Ordinal);

    /// <summary>
    /// How long between two tries (<c>banner.keepsTryingEverySeconds</c>): the
    /// pause is the point, the drive or the other program being given time.
    /// </summary>
    public TimeSpan KeepsTryingEvery { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Shows the section as its pages are now, once a change is settled, or
    /// the course's settings after a change of the whole course: a
    /// preview that runs is built again, and one the change stopped
    /// (<see cref="ChangeLeftPartWay.PreviewWasStopped"/>) is started. The app's; null shows nothing.
    /// </summary>
    public Func<ChangeLeftPartWay, Task>? ShowTheSectionAsItIsNow { get; set; }

    /// <summary>Starts the preview a change stopped, at Not Now. The app's.</summary>
    public Action<ChangeLeftPartWay>? StartThePreviewOwed { get; set; }

#if DEBUG
    /// <summary>A UI test's: called as a button is pressed, so that the files it holds open are let go. A Debug build only.</summary>
    public static Action? AButtonIsPressedForTests { get; set; }
#endif

    /// <summary>What waits, or whether its buttons can work, may have changed. A subscriber lets go on close.</summary>
    public event Action? Changed;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The change the banner of this section says, the last one left first; with no section, the banner of the course's own page. Null for none.</summary>
    public ChangeLeftPartWay? ChangeOf(string folder, string courseCode, int? section)
    {
        lock (_guard)
        {
            return _waiting.LastOrDefault(change => change.Left.Section == section
                                                    && string.Equals(change.CourseCode, courseCode, StringComparison.OrdinalIgnoreCase)
                                                    && WorkingFolder.IsTheSame(change.Folder, folder));
        }
    }

    /// <summary>Whether the change still stands.</summary>
    internal bool IsWaiting(ChangeLeftPartWay change)
    {
        lock (_guard) return _waiting.Any(other => other.Id == change.Id);
    }

    /// <summary>
    /// Whether the banner's two buttons can work now: not while the course is
    /// being deployed, and not while one of them is at work.
    /// </summary>
    public bool CanBeSettledNow(ChangeLeftPartWay change)
    {
        lock (_guard)
        {
            if (_beingSettled.Contains(change.Id)) return false;
        }
        return !CourseActivity.IsBeingDeployed(change.Folder, change.CourseCode);
    }

    /// <summary>Not Now: the banner stands, and Plantoir keeps trying.</summary>
    public void NotNow(ChangeLeftPartWay change)
    {
        if (change.PreviewWasStopped) StartThePreviewOwed?.Invoke(change);
        ChangeLeftPartWay kept = change with { PreviewWasStopped = false };
        kept.Left.IsToldToTheTeacher();
        Forget(kept.Id);
        var tries = new CancellationTokenSource();
        lock (_guard)
        {
            _waiting.Add(kept);
            _tries[kept.Id] = tries;
        }
        Changed?.Invoke();
        _ = KeepTrying(kept, tries.Token);
    }

    private async Task KeepTrying(ChangeLeftPartWay change, CancellationToken stopped)
    {
        try
        {
            while (true)
            {
                await Task.Delay(KeepsTryingEvery, stopped).ConfigureAwait(false);   // timed: the pace of tries at a page another program holds
                if (!IsWaiting(change)) return;
                if (CanBeSettledNow(change) && await Settle(change, UndoSettleWish.EverythingBack, silently: true).ConfigureAwait(false) is null) return;
            }
        }
        catch (OperationCanceledException) { }
        // Nothing waits for these tries, so an error would end them unsaid.
        catch (Exception error)
        {
            string next = IsWaiting(change) ? UndoRecovery.ChangeLeftAsItWas : "";
            string words = ActivityTrail.ActionMetAnErrorWords(UndoRecovery.RecordingAChange, UndoRecovery.SettlingAChangeThatStopped, null,
                                                               ActivityTrail.ErrorKind(error), next).TrimEnd();
            if (change.IsOfTheWholeCourse) ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, words);
            else ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, words, change.CourseCode, change.Section);
        }
    }

    /// <summary>
    /// Plantoir's own try, now rather than at the next pause: a new change of
    /// the same course may have put this one back on its way. The caller shows
    /// what the course's settings are.
    /// </summary>
    internal async Task TryNow(ChangeLeftPartWay change)
    {
        if (CanBeSettledNow(change)) await Settle(change, UndoSettleWish.EverythingBack, silently: true, previewFollows: false).ConfigureAwait(false);
    }

    /// <summary>
    /// Null when every page is as it was before the command; otherwise the
    /// change as it stands now, to be said again, unless it carries
    /// <see cref="ChangeLeftPartWay.AnotherProgramsVersion"/>: then it worked, and that is what is said.
    /// </summary>
    public Task<ChangeLeftPartWay?> PutEverythingBack(ChangeLeftPartWay change) => AButtonSettles(change, UndoSettleWish.EverythingBack);

    /// <summary>Null when the change is wholly made; otherwise as <see cref="PutEverythingBack"/>.</summary>
    /// <param name="previewFollows">False at Deploy, which goes on to build the site itself: a preview built at the same moment would be in its way.</param>
    public Task<ChangeLeftPartWay?> Finish(ChangeLeftPartWay change, bool previewFollows = true) =>
        AButtonSettles(change, UndoSettleWish.EverythingMade, previewFollows);

    private Task<ChangeLeftPartWay?> AButtonSettles(ChangeLeftPartWay change, UndoSettleWish wish, bool previewFollows = true)
    {
#if DEBUG
        AButtonIsPressedForTests?.Invoke();
#endif
        return Settle(change, wish, silently: false, previewFollows);
    }

    /// <param name="silently">Plantoir's own try, which tells nobody: it leaves the change, and its banner, while another program's version
    /// of a page is still to be told of (<c>banner.note</c>, ruling 223.9).</param>
    private async Task<ChangeLeftPartWay?> Settle(ChangeLeftPartWay asked, UndoSettleWish wish, bool silently, bool previewFollows = true)
    {
        // As it waits now: a try of Plantoir's own may have added to what is still to be told.
        ChangeLeftPartWay change = AsItWaits(asked);
        if (CourseActivity.IsBeingDeployed(change.Folder, change.CourseCode)) return change;
        lock (_guard)
        {
            if (!_beingSettled.Add(change.Id)) return change;
        }
        bool isSettled = false;
        IReadOnlyList<UndoKeptVersion> versions = [];
        ChangeLeftPartWay now = change;
        try
        {
            Changed?.Invoke();
            (isSettled, versions, now) = await Task.Run(() =>
            {
                using var held = UndoHeldLeases.Take([new UndoStepLease(change.Folder, change.CourseCode.ToUpperInvariant(), change.Left.Section)]);
                IReadOnlyList<UndoKeptVersion>? kept = change.Left.Settle(wish, silently);
                // Closed by this very try, and a version written meanwhile: still to be told, so the banner stays.
                if (silently && kept is { Count: > 0 }) return (false, kept, change.StillToTellOf(kept));
                return (kept is not null, kept ?? [], change.AsItStandsNow());
            }).ConfigureAwait(false);
        }
        finally
        {
            lock (_guard) _beingSettled.Remove(change.Id);
            if (isSettled) Forget(change.Id);
            else if (versions.Count > 0) WaitsAs(now);
            Changed?.Invoke();
        }
        if (!isSettled) return now;
        bool nothingWasMade = false;
        if (wish == UndoSettleWish.EverythingMade)
        {
            // Finish, and not one page made: another program put it all back first.
            UndoStanding standing = await Task.Run(change.Left.StandingNow).ConfigureAwait(false);
            nothingWasMade = standing.Done.Count == 0 && standing.StillToDo.Count > 0;
            if (!nothingWasMade) NoteThatItIsFinished(change);
        }
        if (previewFollows && ShowTheSectionAsItIsNow is { } show) await show(change).ConfigureAwait(false);
        if (versions.Count > 0) return change.SettledWith(versions);
        return nothingWasMade ? change with { WasPutBackElsewhere = true, PreviewWasStopped = false } : null;
    }

    /// <summary>The trail says of a finished change what it says of one that never stopped, also when another program's version was kept.</summary>
    private void NoteThatItIsFinished(ChangeLeftPartWay change)
    {
        if (change.NoteOnceFinished is not { } note) return;
        lock (_guard)
        {
            if (!_noted.Add(change.Id)) return;
        }
        note();
    }

    /// <summary>The change as it waits here now; as it was given when it does not wait.</summary>
    private ChangeLeftPartWay AsItWaits(ChangeLeftPartWay change)
    {
        lock (_guard) return _waiting.LastOrDefault(other => other.Id == change.Id) is { } waiting
            ? waiting with { PreviewWasStopped = change.PreviewWasStopped || waiting.PreviewWasStopped } : change;
    }

    private void WaitsAs(ChangeLeftPartWay now)
    {
        lock (_guard)
        {
            int place = _waiting.FindIndex(other => other.Id == now.Id);
            if (place >= 0) _waiting[place] = now;
        }
    }

    private void Forget(string id)
    {
        CancellationTokenSource? tries;
        lock (_guard)
        {
            _tries.Remove(id, out tries);
            _waiting.RemoveAll(change => change.Id == id);
        }
        tries?.Cancel();
    }

    /// <summary>Between two tests.</summary>
    internal void ForgetAll()
    {
        List<string> ids;
        lock (_guard) ids = _waiting.Select(change => change.Id).ToList();
        foreach (string id in ids) Forget(id);
    }

    // ---- To another Plantoir process -------------------------------------------------

    /// <summary>
    /// The <c>_meta</c> key of a call to one of the window's servers: the
    /// changes still waiting here, so a command that finds a page right
    /// already sets it aside from the change that wrote it, whichever process
    /// made that one (<see cref="UndoLaterChange"/>).
    /// </summary>
    public const string MetaKey = "plantoir.app/changesLeftPartWay";

    /// <summary>What <see cref="MetaKey"/> carries; null when nothing waits.</summary>
    public JsonArray? ToMeta()
    {
        lock (_guard)
        {
            if (_waiting.Count == 0) return null;
            var sent = new JsonArray();
            foreach (ChangeLeftPartWay change in _waiting) sent.Add(change.ToJson());
            return sent;
        }
    }

    /// <summary>In a server: leaves the steps the window knows of to the teacher here too.</summary>
    public static void HearFrom(JsonNode? meta)
    {
        if (meta is not JsonArray sent) return;
        foreach (JsonNode? one in sent) ChangeLeftPartWay.FromJson(one)?.Left.IsToldToTheTeacher();
    }
}
