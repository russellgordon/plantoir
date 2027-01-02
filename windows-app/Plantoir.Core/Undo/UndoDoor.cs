using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Core.Undo;

/// <summary>One file before and after a change, as the action that made it saw it (null: no file).</summary>
internal sealed record UndoFileChange(string RelativePath, byte[]? Before, byte[]? After);

/// <summary>What an action hands the door: everything about the step but its number (the mac's <c>UndoStepDraft</c>).</summary>
internal sealed record UndoStepDraft
{
    internal required string ActionKey { get; init; }
    internal IReadOnlyDictionary<string, string> ActionArguments { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    internal required string MadeBy { get; init; }

    /// <summary>The working folder's root: the folder holding <c>courses\</c>, as its canonical path.</summary>
    internal required string WorkingFolder { get; init; }

    internal string? Course { get; init; }
    internal long? Section { get; init; }
    internal string? Class { get; init; }
    internal string? Holds { get; init; }

    /// <summary>The files the action changes, each with what it held before and holds after.</summary>
    internal IReadOnlyList<UndoFileChange> Changes { get; init; } = [];

    /// <summary>Files kept true by a rule (<c>recompute</c> ops), re-derived after the others.</summary>
    internal IReadOnlyList<JsonObject> Recomputes { get; init; } = [];

    /// <summary>
    /// The caller says what became of another program's change to the step's
    /// one file, so such a race is settled before the door answers
    /// (<see cref="UndoRaceOnOneFile"/>, #1068).
    /// </summary>
    internal bool SettlesARace { get; init; }

    /// <summary>Pages asked for and right already (<see cref="UndoStep.FoundRight"/>, #1068), as an op would name them.</summary>
    internal IReadOnlyList<string> FoundRight { get; init; } = [];
}

/// <summary>A step given as its ops (the mac's <c>UndoOpsDraft</c>): the one entry for every kind, with every blob its ops need.</summary>
internal sealed record UndoOpsDraft
{
    internal required string ActionKey { get; init; }
    internal IReadOnlyDictionary<string, string> ActionArguments { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    internal required string MadeBy { get; init; }

    /// <summary>The working folder's root, or null for a step none of whose ops names a path (a preference, U4).</summary>
    internal string? WorkingFolder { get; init; }

    internal string? Course { get; init; }
    internal long? Section { get; init; }
    internal string? Class { get; init; }
    internal string? Holds { get; init; }
    internal required JsonArray Ops { get; init; }

    /// <summary>
    /// Ops whose change the action made before its step, outside the door
    /// (#1071 D2a, the mac's <c>UndoOpsDraft.opsAlreadyMade</c>: a deploy's
    /// website versions and the fragments deploy.py wrote): written in the
    /// begin BEFORE <see cref="Ops"/>, vetted as they are, never planned
    /// forward, since what they name is already as their <c>after</c> says.
    /// Empty: none.
    /// </summary>
    internal JsonArray OpsAlreadyMade { get; init; } = [];

    /// <summary>
    /// The deploy set for later this step is the run of (#1071 D6a, the mac's
    /// <c>scheduledDeployThatRan</c>): the task's name, as the Schedule Deploy
    /// step's <c>scheduledDeploy:&lt;job&gt;</c> op names it. In the hold that
    /// writes the step's <c>applied</c>, one <c>scheduleRan</c> line is written
    /// for every done step on the list that set that job
    /// (<c>undo.deployStep.scheduledRun</c>). Null: none.
    /// </summary>
    internal string? ScheduledDeployThatRan { get; init; }

    /// <summary>Pages asked for and right already (<see cref="UndoStep.FoundRight"/>, #1068), as an op would name them.</summary>
    internal IReadOnlyList<string> FoundRight { get; init; } = [];

    /// <summary>Every op the step's begin holds: those already made, then <see cref="Ops"/>.</summary>
    internal JsonArray AllOps
    {
        get
        {
            var all = new JsonArray();
            foreach (JsonNode? op in OpsAlreadyMade) all.Add(op?.DeepClone());
            foreach (JsonNode? op in Ops) all.Add(op?.DeepClone());
            return all;
        }
    }

    /// <summary>The content every blob the ops name holds, stored in the same hold as the begin.</summary>
    internal IReadOnlyList<byte[]> Blobs { get; init; } = [];

    /// <summary>
    /// Every blob the ops name that is read from a file on the disk as the
    /// begin is written (#899 W-U4c-1: the files of a folder taken in), one at
    /// a time and never held whole in memory.
    /// </summary>
    internal IReadOnlyList<UndoBlobFile> BlobFiles { get; init; } = [];

    /// <summary>
    /// Each <c>createTree</c> path made going forward by renaming a folder
    /// already on the disk (its staged place, a full path) onto it, rather
    /// than by building it from the blobs (#899 W-U4c-1). Undo and Redo never read it.
    /// </summary>
    internal IReadOnlyDictionary<string, string> TakenIn { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// The checksums of the 785 store's pictures the step holds (#899 W9b; the
    /// mac's <c>UndoOpsDraft.picturesToHold</c>): when any, a <c>storeHeld</c>
    /// op is recorded after the draft's own ops and its hold written inside
    /// the begin, before anything changes. Pictures need a working folder.
    /// </summary>
    internal IReadOnlySet<string> PicturesToHold { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>
/// A blob stored from a file on the disk (#899 W-U4c-1; the mac's
/// <c>UndoBlobFile</c>): the SHA-256 its bytes had when the step was planned,
/// the file, and the place of the op it belongs to, which a refusal names.
/// </summary>
internal sealed record UndoBlobFile(string Sha, string FullPath, string Place);

/// <summary>
/// A file read into the content store no longer hashes to what it held when
/// the step was planned, or is gone (#899 W-U4c-1; the mac's
/// <c>UndoBlobFileChanged</c>, and U4c-5's LOW 1): the step is refused
/// <c>changedSince</c> before its begin, and nothing changes. Judged by
/// content, never by times.
/// </summary>
internal sealed class UndoBlobFileChangedException(string place) : Exception("A file of the step changed since it was planned.")
{
    internal string Place { get; } = place;
}

internal enum UndoOutcomeKind
{
    Applied, CouldNotRecordTheStep, ChangedNothing,
    Undone, Redone, NothingToUndo, NothingToRedo, AnotherChangeIsUnderWay, NotAvailable,
    Refused, ListUnavailable, StoppedByATest,
    /// <summary>A one-file settings step stopped part way and judged at once closed without the change, the file holding neither value: never retried, nothing offered (#899 W8c-1a).</summary>
    NotMade,
    /// <summary>A one-file settings step stopped part way that could not be judged now (its file unreadable, the lock not had): left in flight, its number in <see cref="UndoOutcome.Seq"/> for Put It Back (#899 W8c-1a).</summary>
    CouldNotFinish,
    /// <summary>A file the drive's Recycle Bin cannot take (off, no limit to read, or longer than the limit): never handed to the shell, nothing changed, nothing recorded (#899 W9a, Round 15 ruling 1).</summary>
    NoRecycleBin,
    /// <summary>A file sent to the Recycle Bin whose step could not be recorded and that could not be put back: it is at <see cref="UndoOutcome.ResultingPath"/> with no step for it (#899 W9a; the mac's <c>inTheTrashWithoutAStep</c>), never "nothing changed".</summary>
    InTheRecycleBinWithoutAStep,
}

/// <summary>How the door went: a step made, an undo, a redo.</summary>
internal sealed record UndoOutcome(UndoOutcomeKind Kind, long? Seq = null, UndoRefusal? Refusal = null, bool ClearedTheList = false)
{
    /// <summary>
    /// A refused step whose swap could not be reversed (W7a; the mac's
    /// <c>leftPartWay</c>): a file holds the new content while what it held
    /// before is kept beside it. Never said as "Nothing was changed".
    /// </summary>
    internal bool LeftPartWay { get; init; }

    /// <summary>
    /// A step made (<see cref="UndoOutcomeKind.Applied"/>) while another
    /// program saved its one file in the same instant (#1068): what became of
    /// that program's version. Null when there was no such race.
    /// </summary>
    internal UndoRaceLanding? RaceLanding { get; init; }

    /// <summary>
    /// An Undo's or a Redo's places left as they are (#899 Win-28; the mac's
    /// <c>undone(seq:leftApart:)</c>): each <c>scheduledDeploy:</c> op found
    /// changed since, whose moment has gone by, or that Task Scheduler refused,
    /// by its target, in the order judged. Empty otherwise.
    /// </summary>
    internal IReadOnlyList<string> LeftApart { get; init; } = [];

    /// <summary>What there is to say of the materials of the courses an Undo or a Redo brought back (#1257); null for nothing.</summary>
    internal Models.MaterialsAfterUndo? Materials { get; init; }

    /// <summary>
    /// <see cref="UndoOutcomeKind.CouldNotRecordTheStep"/> because the disk is
    /// full (#595): the list keeps every file of a folder a step takes in.
    /// </summary>
    internal bool NoRoomInTheList { get; init; }

    /// <summary>
    /// <see cref="UndoOutcomeKind.AnotherChangeIsUnderWay"/> because the list's
    /// lock was held (#899 Win-36): it covers every course, so the refusal names
    /// none. False for a step of the same course left part way.
    /// </summary>
    internal bool ListIsBusy { get; init; }

    /// <summary>
    /// <see cref="UndoOutcomeKind.AnotherChangeIsUnderWay"/> because the step
    /// Edit ▸ Undo or Redo named is no longer the newest (#949 E3, the mac's
    /// u7-14c item 4): said nothing, the menu redraws, one trail line.
    /// </summary>
    internal bool NotTheNamedStep { get; init; }

    /// <summary><see cref="UndoOutcomeKind.InTheRecycleBinWithoutAStep"/>: where the file is now.</summary>
    internal string? ResultingPath { get; init; }

    /// <summary>The word the contract spells it with: a refusal's own word, otherwise the outcome's.</summary>
    internal string Word => Kind == UndoOutcomeKind.Refused
        ? Refusal!.Word
        : char.ToLowerInvariant(Kind.ToString()[0]) + Kind.ToString()[1..];
}

/// <summary>
/// The runners of the maintainers a <c>recompute</c> names
/// (<c>opKinds.recompute</c>). The app's is <see cref="UndoSectionFrontPage"/>; until a step's
/// maintainer has a runner, its step is not available (never undone or redone
/// with its re-derivation skipped).
/// </summary>
internal interface IUndoMaintainers
{
    bool CanRun(string maintainer);

    /// <summary>Re-derives the file a recompute op keeps true, after the step's other ops.</summary>
    void Rederive(UndoOp op, string root);
}

/// <summary>
/// The ONE door every change to a working folder goes through once the switch
/// is on (#899 W2b; the mac's <c>JournaledWrite</c> and <c>UndoJournal.move</c>):
/// it records the step, then makes the change; and it undoes and redoes the
/// newest step, linearly.
///
/// <para><b>Write-ahead, three holds</b> (<c>rule.writeAhead</c>). Phase one,
/// under the lock: the next number from the fresh fold, the step's blobs
/// (<see cref="UndoJournalWriter.WriteBlobs"/>, four at a time: W2a measured a
/// 233-page step's 466 blobs holding the lock 1.3 to 1.5 s one at a time, 0.41
/// s four at a time), the <c>begin</c> line naming every op, made durable.
/// Phase two, OUTSIDE the lock: the staged swap (<see cref="UndoSwap"/>).
/// Phase three, under the lock: <c>applied</c> with the redo branch dropped at
/// that moment, then pruning; or <c>failed</c> (phase begin, reason refused).
/// A closing the lock refuses for ten seconds is kept by the process and
/// written first at its next hold.</para>
///
/// <para><b>A step's blobs and its begin are ONE hold, and nothing is deleted
/// in it before the begin is on the list</b> (W2a's review, LOW 2). A blob already on the disk is used as it
/// is; if a pruning could run between storing (or finding) it and writing the
/// begin that names it, it could delete what the begin then names. So
/// <see cref="Begin"/> is the only place blobs are stored, it writes the begin
/// in the same body, and pruning runs only in the closing hold, after the
/// begin is on the list and keeps them. The one deletion a begin hold makes is
/// when it FAILS (#595): content no step on the list needs goes at once, so a
/// full disk gets its room back. That is safe because no begin follows in that
/// hold: nothing will name what is deleted, and a begin line that did go in
/// (only making it durable failed) is on the list and keeps its own.</para>
///
/// <para><b>Undo and Redo</b> (<c>rule.linear</c>, <c>rule.stagedThenSwapped</c>).
/// Inside the lock, what is offered; outside it, EVERY op checked with nothing
/// written (<see cref="UndoCheck.Plan"/>); inside it again, still the one to
/// move, <c>undoing</c> or <c>redoing</c> made durable; the swap; <c>undone</c>
/// or <c>redone</c>. A refusal because the page was changed by hand, or content
/// is missing, clears the list (an Undo: rulings 13 and 22) or drops the redo
/// branch from that step up (a Redo: ruling 20); a file in use, a page that
/// cannot be written, or one that cannot be read now changes nothing on the
/// list, to be tried again.</para>
///
/// <para><b>Recovery</b> (W3, <see cref="UndoRecovery"/>) runs inside phase
/// one (on the ordinary path's schedule), in the hold that finds what Undo or
/// Redo acts on (at once, re-deriving what it settles), before every prune,
/// and when the app asks (<see cref="Recover"/>). A swap that could not be
/// reversed, or a closing that could not be written or kept, leaves the step
/// IN FLIGHT and noted as abandoned by this process, so recovery settles it
/// by content: never <c>failed</c> for a half-applied step (W2b's review,
/// LOW 1). The app calls <see cref="Recover"/> at launch, through
/// <see cref="UndoForThisProcess"/> (W4); Delete Backup and Delete Archive
/// come through the door (W9d, W9e).</para>
/// </summary>
internal sealed partial class UndoDoor
{
    /// <summary>How long a closing event waits for the lock before it is kept (the mac's <c>UndoSwitch.finishWaitSeconds</c>, 10 s; the plan review's L6).</summary>
    internal static readonly TimeSpan FinishWait = TimeSpan.FromSeconds(10);

    /// <summary>A step's blobs are written this many at a time (W2a's measurement).</summary>
    internal const int BlobParallelism = 4;

    private readonly UndoJournal _journal;
    private readonly UndoSeams? _seams;

    /// <summary>A test's seams (a put-back that fails, a kill point), carried onto an outside assistant's list of its own (#949 W1).</summary>
    internal UndoSeams? Seams => _seams;

    /// <summary>The list this door writes (#949 S4b: the step id a restore record names).</summary>
    internal UndoJournal Journal => _journal;
    private readonly IUndoMaintainers? _maintainers;
    private readonly JsonObject _process;
    private readonly TimeSpan _finishWait;
    private readonly Action<UndoTrailLine>? _trail;
    private readonly IUndoExternalPlaces _places;

    /// <param name="process">This process as the journal names it (host, pid, name, started); the real process by default.</param>
    /// <param name="finishWait">How long a closing waits for the lock live (<see cref="FinishWait"/>; a test's seam).</param>
    /// <param name="trail">Where recovery's trail lines go (<c>undo rolled back</c>): the app's start-up (W4) passes
    /// <see cref="UndoTrail.ToTheActivityTrail"/>; none by default, so a test never writes the real trail.</param>
    /// <param name="places">Where an external op's target is read and set (W6): the app's own settings and Task Scheduler by default (Win-25), a test's own in a test.</param>
    internal UndoDoor(UndoJournal journal, IUndoMaintainers? maintainers = null, UndoSeams? seams = null,
                      JsonObject? process = null, TimeSpan? finishWait = null, Action<UndoTrailLine>? trail = null,
                      IUndoExternalPlaces? places = null)
    {
        _places = places ?? new UndoAppExternalPlaces();
        _finishWait = finishWait ?? FinishWait;
        _trail = trail;
        _journal = journal;
        _maintainers = maintainers;
        _seams = seams;
        _process = process ?? ThisProcess();
    }

    /// <summary>This process as a journal line names it: host, pid, name and start moment (<c>WorkLease</c>'s liveness rule reads them back).</summary>
    internal static JsonObject ThisProcess()
    {
        using Process me = Process.GetCurrentProcess();
        return new JsonObject
        {
            ["host"] = Environment.MachineName,
            ["pid"] = Environment.ProcessId,
            ["name"] = me.ProcessName,
            ["started"] = WorkLease.StartMoment(me.StartTime),
        };
    }

    private bool Stops(string point, int index = -1) => _seams?.Stops(point, index) == true;

    // ---- A step given as files before and after ---------------------------------

    /// <summary>
    /// Records the step, makes the change, and marks it made. Each file's ops
    /// are worked out from its before and after (<see cref="UndoLineOps.ForAFile"/>);
    /// the swap goes from the draft's own before and after, and each file is
    /// re-read just before its rename, so a page changed since the action read
    /// it refuses the step before anything is written.
    /// </summary>
    internal UndoOutcome Perform(UndoStepDraft draft)
    {
        var ops = new JsonArray();
        var blobs = new List<byte[]>();
        var targets = new List<UndoSwapTarget>();
        // In the order the action planned them, as the mac's JournaledWrite
        // takes draft.changes: an Undo checks the ops newest first, so this
        // order decides which page a refusal names first (action-047).
        foreach (UndoFileChange change in draft.Changes)
        {
            if (SameBytes(change.Before, change.After)) continue;
            foreach (JsonNode? op in UndoLineOps.ForAFile(change.RelativePath, change.Before, change.After))
            {
                ops.Add(op!.DeepClone());
                if ((string?)op["kind"] == UndoOp.WriteFile)
                {
                    if (change.Before is { } before) blobs.Add(before);
                    if (change.After is { } after) blobs.Add(after);
                }
            }
            targets.Add(new UndoSwapTarget(FullPath(draft.WorkingFolder, change.RelativePath), change.RelativePath, change.Before, change.After));
        }
        if (ops.Count == 0) return new UndoOutcome(UndoOutcomeKind.ChangedNothing);
        foreach (JsonObject recompute in draft.Recomputes)
        {
            // Refused alike by both entries (the final sweep of W2a/W2b): a step
            // whose rule this process cannot run is never recorded and made with
            // its re-derivation skipped, which would leave it not available to
            // every Undo after it and block the list.
            if ((string?)recompute["maintainer"] is not { } maintainer || _maintainers?.CanRun(maintainer) != true)
                return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
            ops.Add(recompute.DeepClone());
        }

        JsonObject header = Header(draft.ActionKey, draft.ActionArguments, draft.MadeBy, draft.Course, draft.Section, draft.Class, draft.Holds);
        long seq;
        try
        {
            seq = Begin(header, draft.WorkingFolder, ops, blobs, draft.Course, foundRight: draft.FoundRight);
        }
        catch (AnotherChangeIsUnderWayException)
        {
            return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        }
        catch (UndoJournalException busy) when (busy.Failure == UndoJournalFailure.LockBusy)
        {
            // The list's lock is held by another change (#899 Win-36, the mac's
            // u7-22): another change, not a step that could not be recorded.
            return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay) { ListIsBusy = true };
        }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            string why = WordFor(error);
            CouldNotRecord(draft, why, UndoUnrecordedChange.NothingWasChanged);
            return new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep) { NoRoomInTheList = Models.ReferenceImport.TheDiskIsFull(error) };
        }
        return MakeTheStep(seq, targets, draft.WorkingFolder, ops, settlingARaceOf: draft.SettlesARace ? draft : null);
    }

    // ---- A step given as its ops (the one entry for every kind) -----------------

    /// <summary>
    /// Records a step given as its ops, then makes it, planned FORWARD from what
    /// is on the disk exactly as a Redo plans it, so a step is made by the same
    /// check and the same swap that later undoes and redoes it. Nothing changes
    /// until the step is one every reader of this version can undo: it reads
    /// back readable (an op of a kind this version does not read is refused <c>notReadable</c> here), every path stays
    /// inside the working folder through its links, and every blob it names is
    /// given or already held (the mac's <c>vet</c>, the hard review of U2b, HIGH 1).
    /// </summary>
    internal UndoOutcome Perform(UndoOpsDraft draft)
    {
        UndoOutcome begun = BeginOps(draft, out UndoStep? step, out string root);
        if (begun.Kind != UndoOutcomeKind.Applied) return begun;
        long seq = begun.Seq!.Value;
        if (Stops("afterBegin")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        UndoCheck.PlanResult plan;
        try
        {
            // Only the ops to be made: those already made are not planned
            // forward (#1071 D2a, the mac's opsAlreadyMade).
            var forward = new List<UndoOp>();
            for (int index = draft.OpsAlreadyMade.Count; index < step!.Ops.Count; index++) forward.Add(step.Ops[index]);
            plan = UndoCheck.Plan(forward, backward: false, relative => UndoCurrent.Read(FullPath(root, relative)), _journal.Blob,
                                  whole: new UndoWholeReads(root, _places), takingIn: draft.TakenIn,
                                  blobIsHeld: name => File.Exists(_journal.BlobPath(name)));
        }
        catch (UndoListUnreadableException)
        {
            Finish(seq, "failed", "begin", "refused");
            return new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep);
        }
        if (plan is not UndoCheck.PlanResult.Ready ready)
        {
            Finish(seq, "failed", "begin", "refused");
            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: RefusalOf(plan));
        }
        return MakeTheStep(seq, TargetsOf(ready, root), root, step.Ops, alreadyAskedAfterBegin: true,
                           scheduledDeployThatRan: draft.ScheduledDeployThatRan);
    }

    /// <summary>
    /// #949 S4b (the mac's <c>JournaledWrite.beginOps</c>): a step whose
    /// change its action makes itself (Restore from Backup's swap), read back,
    /// checked and begun exactly as <see cref="Perform(UndoOpsDraft)"/> begins
    /// one, nothing changed. <see cref="UndoOutcomeKind.Applied"/> with the
    /// step's number when begun; any other outcome is a refusal with nothing
    /// written. The action closes it with <see cref="CloseBegun"/>.
    /// </summary>
    internal UndoOutcome BeginOnly(UndoOpsDraft draft) => BeginOps(draft, out _, out _);

    /// <summary>
    /// The close of a step begun by <see cref="BeginOnly"/>: <c>applied</c>;
    /// <c>failed</c>/<c>begin</c>/<c>actionStopped</c> when the action left
    /// everything as it was; <c>interrupted</c>/<c>begin</c>/<paramref name="reason"/>
    /// naming <paramref name="paths"/> when it stopped part way.
    /// </summary>
    internal void CloseBegun(long seq, string name, string? phase = null, string? reason = null, IReadOnlyList<string>? paths = null)
    {
        if (paths is null)
        {
            Finish(seq, name, phase, reason);
            return;
        }
        JsonObject line = UndoRecovery.Interrupted(seq, phase ?? "begin", reason ?? "", paths);
        try { _journal.WriteClosingOrKeep(line, _finishWait, thenInTheSameHold: RecoverThenPrune); }
        catch (Exception error) when (IsAFailureOfTheList(error)) { Abandon(seq, WorkingStateOf(name, phase)); }
    }

    /// <summary>The checks and the begin of <see cref="Perform(UndoOpsDraft)"/>; Applied carries the step's number.</summary>
    private UndoOutcome BeginOps(UndoOpsDraft draft, out UndoStep? begunStep, out string root)
    {
        begunStep = null;
        root = draft.WorkingFolder ?? "";
        JsonObject header = Header(draft.ActionKey, draft.ActionArguments, draft.MadeBy, draft.Course, draft.Section, draft.Class, draft.Holds);
        bool hasAContentOp = false;
        JsonArray allOps = draft.AllOps;
        foreach (JsonNode? op in allOps)
        {
            if ((string?)op?["kind"] != UndoOp.Recompute) hasAContentOp = true;
        }
        if (!hasAContentOp) return new UndoOutcome(UndoOutcomeKind.ChangedNothing);
        // Pictures are held in the store of a working folder: a step with
        // none cannot hold any (#899 W9b; the mac's U5d).
        if (draft.PicturesToHold.Count > 0 && draft.WorkingFolder is null)
            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
        // 1. Read back as a reader of this version reads it. A step with no
        // working folder is readable only when none of its ops names a path
        // (an external op alone, opKinds.wholeOps); otherwise it is refused,
        // never an exception (W2b's review, LOW 6).
        JsonObject? trialFolder = draft.WorkingFolder is null ? null : new JsonObject
        {
            ["id"] = "00000000-0000-0000-0000-000000000000", ["pathAtTheTime"] = draft.WorkingFolder,
        };
        JsonObject trial = BeginLine(1, header, trialFolder, (JsonArray)allOps.DeepClone(), _journal.Now);
        UndoLine readBack = UndoFormat.Parse(UndoJournalWriter.Encode(Stamped(trial)));
        if (!readBack.Readable || readBack.Step is not { Readable: true } step)
            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
        foreach (UndoOp op in step.Ops)
        {
            if (!op.Readable) return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
            if (op.Kind == UndoOp.Recompute && !CanRederive(op))
                return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
        }
        // 2. Every path inside the working folder, its links resolved.
        foreach (UndoOp op in step.Ops)
        {
            if (op.PathsNamed.Any() && (draft.WorkingFolder is null || UndoPlaces.FirstPlaceLeadingOut(draft.WorkingFolder, op) is not null))
                return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
        }
        // 3. Every blob it names, given or already held, hashing to its name.
        // Asked here to refuse early, and again INSIDE the begin hold, since
        // another process may prune a held blob before the begin names it
        // (W2b's review, LOW 5).
        var given = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (byte[] blob in draft.Blobs) given[UndoCheck.Sha(blob)] = blob;
        // Read from the disk at the begin, and checked against these names
        // there (W-U4c-1).
        var givenFromFiles = new HashSet<string>(StringComparer.Ordinal);
        foreach (UndoBlobFile blobFile in draft.BlobFiles) givenFromFiles.Add(blobFile.Sha);
        var held = new List<string>();
        try
        {
            foreach (UndoOp op in step.Ops)
            {
                foreach (string name in op.Blobs)
                {
                    if (given.ContainsKey(name) || givenFromFiles.Contains(name)) continue;
                    if (_journal.Blob(name) is null)
                        return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
                    held.Add(name);
                }
                // A tree's listing must read back, and every file it lists be
                // one of the op's blobs, so the folder can always be made again.
                if (op.Kind is UndoOp.CreateTree or UndoOp.RemoveTree)
                {
                    byte[]? listingBytes = given.TryGetValue(op.ListingSha!, out byte[]? givenListing) ? givenListing : _journal.Blob(op.ListingSha!);
                    if (listingBytes is null || UndoTreeListing.Parse(listingBytes) is not { } listing)
                        return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
                    // A folder held by a zip keeps only its listing (#949 S1).
                    if (op.HeldBy is not null) continue;
                    foreach ((_, string sha) in listing.Files)
                    {
                        if (!op.Blobs.Contains(sha, StringComparer.Ordinal))
                            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
                    }
                }
            }
        }
        catch (UndoListUnreadableException) { return new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep); }

        // #949 S1: a folder held by a zip is taken out only while that very zip
        // can put it back (identity, never opened); a step that puts one in
        // place takes in a folder its maker unzipped (TakenIn, S3 and S4b).
        if (root.Length > 0 && UndoHeldByZip.AnswerFor(step, root, backward: false) != UndoHeldByAnswer.Available)
            return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        // A step that died part way and keeps a file true by a rule is settled
        // AND re-derived first: the recovery inside the begin below leaves such
        // a step for this one (the mac's performAndRederive; the second hard
        // review of U2b, MEDIUM 1).
        Recover();
        _seams?.BeforeTheBegin?.Invoke();
        long seq;
        try { seq = Begin(header, draft.WorkingFolder, (JsonArray)allOps.DeepClone(), draft.Blobs, draft.Course, held, draft.BlobFiles, draft.PicturesToHold, draft.FoundRight); }
        catch (AnotherChangeIsUnderWayException)
        {
            return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        }
        catch (UndoJournalException busy) when (busy.Failure == UndoJournalFailure.LockBusy)
        {
            return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay) { ListIsBusy = true };
        }
        catch (UndoBlobFileChangedException changed)
        {
            // No begin was written and nothing changed.
            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.ChangedSince, changed.Place));
        }
        catch (BlobGoneException)
        {
            return new UndoOutcome(UndoOutcomeKind.Refused, Refusal: new UndoRefusal(UndoRefusalKind.NotReadable));
        }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            // As the mac's JournaledWrite.perform(ops:): a step given as its
            // ops is refused before anything changes when the list cannot be
            // written.
            return new UndoOutcome(UndoOutcomeKind.CouldNotRecordTheStep) { NoRoomInTheList = Models.ReferenceImport.TheDiskIsFull(error) };
        }
        begunStep = step;
        return new UndoOutcome(UndoOutcomeKind.Applied, Seq: seq);
    }

    /// <summary>
    /// A word for why the list could not take a step, never the error's own
    /// description, which can carry a path (the mac's <c>UndoTrailHook.word</c>).
    /// </summary>
    internal static string WordFor(Exception error) => error switch
    {
        UndoJournalException { Failure: UndoJournalFailure.LockBusy } => "the list was busy",
        UndoJournalException { Failure: UndoJournalFailure.ListNotReadable } or UndoListUnreadableException => "the list could not be read",
        _ => "the list could not be written",
    };

    /// <summary>The "undo could not record a step" line for a step given as files (W7a).</summary>
    private void CouldNotRecord(UndoStepDraft draft, string why, UndoUnrecordedChange change) =>
        _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoCouldNotRecordAStep, draft.Course, draft.Section,
                                         UndoTrail.CouldNotRecordWords(draft.ActionKey, why, change)));

    /// <summary>
    /// A failure of the list's own files: a disk or permission error.
    /// </summary>
    private static bool IsAFailureOfTheList(Exception error) =>
        error is UndoJournalException or IOException or UnauthorizedAccessException;

    // ---- Undo and Redo ------------------------------------------------------------

    /// <summary>Undoes the newest step: the only one that can be (ruling 9).</summary>
    internal UndoOutcome Undo() => Move(backward: true);

    /// <summary>Redoes the most recently undone step.</summary>
    internal UndoOutcome Redo() => Move(backward: false);

    /// <summary>
    /// Undoes the step <paramref name="namedSeq"/> of an answer its teacher has
    /// not finished giving (Cancel at Deploy, #1068), under later steps too when
    /// none of them writes a file of its own (<see cref="UndoTakenBack.Answer"/>).
    /// A refusal never clears the list: nobody pressed Undo, and nothing says it.
    /// </summary>
    internal UndoOutcome TakeBack(long namedSeq) => Move(backward: true, namedSeq, takesBack: true);

    private UndoOutcome Move(bool backward, long? namedSeq = null, bool takesBack = false)
    {
        UndoAnswer AnswerNow(UndoOffered offered, UndoJournalWriter writer) =>
            takesBack && namedSeq is { } step ? UndoTakenBack.Answer(step, offered, writer) : backward ? offered.Undo : offered.Redo;
        bool AnswersARefusal(UndoRefusal refusal, long step) => !takesBack && AnswerARefusal(refusal, step, backward);

        // 1. Find the step, inside the lock, with recovery run first: at once,
        // since the teacher is waiting (a put-back refused earlier is tried
        // now), re-deriving what it settles once the lock is released.
        UndoAnswer found;
        bool waitsForARederivingRecovery = false;
        UndoRecoveryRun recovered;
        UndoRefusal? leftNewest = null;
        long? newestSeq = null;
        UndoStep? newestStep = null;
        try
        {
            (found, waitsForARederivingRecovery, recovered) = _journal.WithLock(writer =>
            {
                UndoRecoveryRun run = UndoRecovery.Run(writer, _journal, trySwapsNow: true, leavingStepsThatRederive: false,
                                                       _maintainers, _trail, _seams, _places);
                UndoOffered offered = _journal.Offer(writer.Folded);
                UndoAnswer answer = AnswerNow(offered, writer);
                // Nothing is under way: a gone process's step that keeps a file
                // true by a rule, which recovery could not settle, waits for
                // one that can (a runner, a file let go). Not available, never
                // "under way" for ever (the mac's third hard review of U2b, LOW 2).
                UndoFoldedStep? newest = offered.Offered.LastOrDefault(step => step.State != UndoStepState.Undone);
                bool waits = answer.Kind == UndoAnswerKind.AnotherChangeIsUnderWay && newest is { IsInFlight: true }
                             && UndoRecovery.KeepsAFileTrue(newest.Step) && UndoRecovery.MaySettle(newest, _journal);
                if (newest is { IsInFlight: true } && run.Left is { } left && left.TryGetValue(newest.Seq, out UndoRefusal? why))
                {
                    leftNewest = why;
                    newestSeq = newest.Seq;
                    newestStep = newest.Step;
                }
                return (answer, waits, run);
            });
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return new UndoOutcome(UndoOutcomeKind.ListUnavailable);
        }
        if (recovered.StoppedByATest) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        RederiveWhatRecoverySettled(recovered);
        if (waitsForARederivingRecovery) return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        // The newest step is a gone process's, and recovery has just tried it
        // and left it for a file in use or a page it cannot read now: nothing is
        // under way, so the answer is that refusal, naming the file, with the
        // list unchanged and tried again at the next Undo (rule.recovery;
        // W3's review, LOW 4), never "another change is under way" until the
        // step ages out.
        if (found.Kind == UndoAnswerKind.AnotherChangeIsUnderWay && leftNewest is { } why)
        {
            // One trail line, "undo refused for a change left part way" (the mac's U3c, leftNewestLine).
            _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoRefusedForAChangeLeftPartWay, newestStep?.Course, newestStep?.Section,
                                             UndoTrail.LeftNewestWords(backward, why)));
            return new UndoOutcome(UndoOutcomeKind.Refused, newestSeq, why);
        }
        switch (found.Kind)
        {
            case UndoAnswerKind.Nothing: return new UndoOutcome(backward ? UndoOutcomeKind.NothingToUndo : UndoOutcomeKind.NothingToRedo);
            case UndoAnswerKind.NotAvailable: return new UndoOutcome(UndoOutcomeKind.NotAvailable);
            case UndoAnswerKind.AnotherChangeIsUnderWay: return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        }
        UndoFoldedStep record = found.Step!;
        long seq = record.Seq;
        // The Edit menu moves only the step it named (the mac's u7-14c item 4):
        // a newer step judged since is another change, and nothing moves.
        if (namedSeq is { } named && named != seq) return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay) { NotTheNamedStep = true };
        if (RootOf(record.Step) is not { } root) return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        // Never undone or redone with its re-derivation skipped.
        foreach (UndoOp op in record.Step.Ops)
        {
            if (op.Kind == UndoOp.Recompute && !CanRederive(op)) return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        }

        // 2. Check every op, writing nothing. Content the list no longer holds
        // is taken from a kept original of the step's own whose hash matches,
        // as recovery does (the mac's U3c, rule.recovery). One that cannot be
        // read just now may be the one: then the answer is cannot tell now,
        // the list kept, never content missing, which clears it (LOW 5).
        // #949 S1: a folder held by a zip is unzipped beside its place, its
        // listing checked; a zip gone, changed or holding another folder (in
        // either direction) is not available, nothing written, the list kept.
        // The unzip folders go when this Undo or Redo ends, whatever the outcome.
        // 1c. A course's contents replaced in place (#949 S4a): judged by the
        // course's listing and its zips' identity, never opened here; anything
        // else greys the step, nothing written and the list kept.
        if (!UndoReplaceContents.IsAvailable(record.Step, root, backward)) return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        using UndoHeldByZip.Unpacked unpacked = UndoHeldByZip.Unpack(record.Step, backward, root, _process);
        if (unpacked.Answer != UndoHeldByAnswer.Available) return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        if (Stops("afterTheUnzip"))
        {
            unpacked.LeaveForRecovery();
            return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        }
        // The one pages the step's lines name (#1071 D4c2): a Redo of a
        // first deploy is judged against them, as the menu's asking is.
        UndoMovePlaces? moving = _places as UndoMovePlaces;
        moving?.NoteRecorded(record.StoodIn);
        UndoCheck.PlanResult plan;
        string? keptOriginalNotRead = null;
        var uses = new List<UndoKeptOriginalUse>();
        try
        {
            plan = UndoCheck.Plan(record.Step.Ops, backward, relative => UndoCurrent.Read(FullPath(root, relative)),
                                  _journal.Blob, () => _journal.CanReach(record.Step), new UndoWholeReads(root, _places),
                                  keptOriginal: UndoRecovery.KeptOriginal(record.Step, root, path => keptOriginalNotRead ??= path),
                                  keptOriginalUsed: uses.Add, ownSeq: record.Step.Seq, leavesApart: true, takingIn: unpacked.TakingIn);
        }
        catch (UndoListUnreadableException) { return new UndoOutcome(UndoOutcomeKind.ListUnavailable); }
        _seams?.AfterTheCheck?.Invoke();
        if (Stops("afterTheCheck")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        if (plan is UndoCheck.PlanResult.NotReadable or UndoCheck.PlanResult.FolderCannotBeReached)
            return new UndoOutcome(UndoOutcomeKind.NotAvailable);
        if (plan is UndoCheck.PlanResult.ContentMissing && keptOriginalNotRead is { } notRead)
            return new UndoOutcome(UndoOutcomeKind.Refused, seq, new UndoRefusal(UndoRefusalKind.CannotTellNow, notRead));
        if (plan is not UndoCheck.PlanResult.Ready ready)
        {
            UndoRefusal refusal = RefusalOf(plan);
            return new UndoOutcome(UndoOutcomeKind.Refused, seq, refusal, AnswersARefusal(refusal, seq));
        }
        // Every place inside the working folder, links resolved, at the plan.
        foreach ((string path, _, _) in ready.InOrder)
        {
            if (root.Length > 0 && !UndoPlaces.StaysInside(root, path))
            {
                var outside = new UndoRefusal(UndoRefusalKind.ChangedSince, path);
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, outside, AnswersARefusal(outside, seq));
            }
        }

        // 3. Say it is under way, as long as it is still the one to move.
        string starting = backward ? "undoing" : "redoing";
        UndoWhatTheListCouldNotTake notTaken = UndoWhatTheListCouldNotTake.Nothing;
        try
        {
            bool stillTheOne = _journal.WithLock(writer =>
            {
                UndoOffered offered = _journal.Offer(writer.Folded);
                UndoAnswer now = AnswerNow(offered, writer);
                if (now.Kind != UndoAnswerKind.Step || now.Step!.Seq != seq) return false;
                // What the kept originals give, and what the swap sets aside
                // for the other direction, into the list first, inside the lock
                // and before the swap (the first review of U3c, MEDIUM).
                if (uses.Count > 0) notTaken = UndoRecovery.StoreWhatKeptOriginalsGive(uses, writer, _journal);
                // A page put back from the list whose outgoing bytes the other
                // direction needs and the list lacks (item 4 of the lows fixed
                // with U4a): stored now, or kept beside the page by the swap.
                HashSet<string> notStored = UndoRecovery.StoreWhatTheOtherDirectionNeeds(ready.InOrder, record.Step, backward, root, writer, _journal);
                if (notStored.Count > 0)
                {
                    notStored.UnionWith(notTaken.OutgoingOf);
                    notTaken = new UndoWhatTheListCouldNotTake(notStored, notTaken.KeptOriginalsHolding);
                }
                var startingLine = new JsonObject { ["seq"] = seq, ["event"] = starting, ["process"] = _process.DeepClone() };
                // Netlify's one page, known before the swap (#1071 D4d).
                if (backward && moving is not null && StoodInObject(moving.Drafts()) is { } drafts) startingLine["stoodIn"] = drafts;
                writer.Append(startingLine);
                writer.Sync();
                return true;
            });
            if (!stillTheOne) return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return new UndoOutcome(UndoOutcomeKind.ListUnavailable);
        }
        if (Stops(backward ? "afterUndoing" : "afterRedoing")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);

        // 3b. A course's contents first (#949 S4a, the mac's u7-5a), each by
        // the restore's one staged swap, its record naming this step, so a stop
        // part way is settled by RestoreSettle before recovery judges the step.
        // Anything else the restore throws leaves that course as it was; what
        // moved before it is put back the other way and the attempt closes
        // failed, greyed; anything not put back leaves the step in flight.
        var contentsMoved = new List<UndoOp>();
        string stepId = "";
        if (UndoReplaceContents.HoldsOne(record.Step))
        {
            try { stepId = $"{_journal.ComputerId()}-{seq}"; }
            catch (Exception)
            {
                Finish(seq, "failed", starting, "refused");
                return new UndoOutcome(UndoOutcomeKind.NotAvailable);
            }
        }
        foreach (UndoOp op in record.Step.Ops)
        {
            if (op.Kind != UndoOp.ReplaceContents) continue;
            try
            {
                UndoReplaceContents.Perform(op, backward, root, stepId, step: record.Step);
                contentsMoved.Add(op);
            }
            catch (Plantoir.Core.Models.RestoreSwap.Failure.StoppedPartWay)
            {
                Abandon(seq, backward ? UndoStepState.Undoing : UndoStepState.Redoing);
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, new UndoRefusal(UndoRefusalKind.CannotTellNow, op.Path));
            }
            catch (Exception)
            {
                if (!UndoReplaceContents.PutBack(contentsMoved, backward, root, stepId, record.Step))
                {
                    Abandon(seq, backward ? UndoStepState.Undoing : UndoStepState.Redoing);
                    return new UndoOutcome(UndoOutcomeKind.Refused, seq, new UndoRefusal(UndoRefusalKind.CannotTellNow, op.Path));
                }
                Finish(seq, "failed", starting, "refused");
                return new UndoOutcome(UndoOutcomeKind.NotAvailable);
            }
        }

        // 4. Swap. A Cloudflare one page uploaded in it is named at once on a
        // second undoing line, which moves nothing (#1071 D4d).
        if (backward) moving?.WriteAtTheUpload(stoodIn => NameAtTheUpload(seq, stoodIn));
        string label = $"{seq}-" + (backward ? "undo" : "redo");
        // Each place left apart, the plan's then the swap's (#899 Win-28).
        var everyPlaceLeftApart = new List<string>(ready.LeftApart);
        switch (UndoSwap.Swap(TargetsOf(ready, root, NoteFor(record.Step, _trail)), label, RootOrNull(root), _seams, _places, notTaken.OutgoingOf,
                              leaveApart: everyPlaceLeftApart.Add, unlocksPlantoirsOwn: true, note: NoteFor(record.Step, _trail)))
        {
            case UndoSwapResult.StoppedByATest:
                return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
            case UndoSwapResult.Refused { LeftPartWay: true } partWay:
                // A swap made could not be reversed: half moved, left in flight
                // for recovery, and nothing else said to the list.
                Abandon(seq, backward ? UndoStepState.Undoing : UndoStepState.Redoing);
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, partWay.Refusal);
            case UndoSwapResult.Refused refused:
                // Caught at the swap rather than the check: the same hand edit,
                // so the same answer (rulings 13 and 20). A course's contents
                // already moved are put back first; not put back: left in flight.
                if (!UndoReplaceContents.PutBack(contentsMoved, backward, root, stepId, record.Step))
                {
                    Abandon(seq, backward ? UndoStepState.Undoing : UndoStepState.Redoing);
                    return new UndoOutcome(UndoOutcomeKind.Refused, seq, refused.Refusal);
                }
                Finish(seq, "failed", starting, "refused");
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, refused.Refusal, AnswersARefusal(refused.Refusal, seq));
        }
        if (Stops(backward ? "beforeUndone" : "beforeRedone")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        if (uses.Count > 0 && root.Length > 0)
        {
            // The kept original it was put back from is now a copy of its page,
            // and its bytes are in the list: nothing of the step's is left
            // beside it but what the list could not take (a kept original
            // whose own bytes the list would not take stays, though its page
            // holds the same: the second review of U3c, MEDIUM).
            try
            {
                UndoSwap.TidyLeftovers(seq, record.Step.PathsToTidy, root, UndoRecovery.AsideListings(record.Step, root), null,
                                       keepingOnlyCopies: true, keepingCopiesHolding: notTaken.KeptOriginalsHolding);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        moving?.WriteAtTheUpload(null);
        // The built site of a renamed course goes with its folder, before the step is closed (#1156).
        Plantoir.Core.Models.BuildOutputLocation.FollowRenamedCourse(record.Step.Ops, backward, root);
        if (Stops("afterTheBuiltSiteMoved")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        Finish(seq, backward ? "undone" : "redone", null, null,
               stoodIn: backward && moving is not null ? StoodInObject(moving.EveryStoodIn()) : null);
        // One kept copy per content per page, never a pile (the mac's U3c
        // review 3, LOW 1, called in its door only, so here only).
        if (notTaken.OutgoingOf.Count > 0 && root.Length > 0)
            UndoRecovery.RemoveSupersededKeptCopies(record.Step, root, notTaken.OutgoingOf, label);
        if (!notTaken.IsEmpty && root.Length > 0) SayWhatItKept(record.Step, root, label, notTaken, backward, uses);
        Rederive(record.Step.Ops, root);
        // Not at Cancel over a deploy: that hide had no Done, so what is remembered is an earlier change's (#1175).
        if (backward && !takesBack) UndoSectionFrontPage.ForgetWhatWasLeftBehind(record.Step.Ops, root);
        return new UndoOutcome(backward ? UndoOutcomeKind.Undone : UndoOutcomeKind.Redone, seq) { LeftApart = everyPlaceLeftApart };
    }

    /// <summary>
    /// The list could not take all the step needs: the step stays on the list
    /// with the other direction offered, resting on what is kept beside its
    /// pages, as recovery's does (Russell's ruling of 2026-11-20, night). If
    /// that file is gone or changed by then, that Undo or Redo is refused then,
    /// with its true sentence. One line, "undo kept what it replaced", naming
    /// each kept file as it is on the disk now.
    /// </summary>
    private void SayWhatItKept(UndoStep step, string root, string label, UndoWhatTheListCouldNotTake notTaken, bool backward,
                               IReadOnlyList<UndoKeptOriginalUse> uses)
    {
        // Each kept file by its path in the working folder (the page's folder,
        // as the op's path spells it, plus the hidden name), so two pages with
        // one name in two folders stay two (the mac's U4b2-4). The trail
        // line's list stays the kept files' bare names, for a reader of the
        // trail.
        var keptOfWhatItHeld = new List<string>();
        var keptOfWhatItHoldsNow = new List<string>();
        var namesOfTheKept = new List<string>();
        var pathsOfTheStep = new List<string>();
        foreach (UndoOp op in step.Ops)
        {
            if (op.Path is { } path && !pathsOfTheStep.Contains(path)) pathsOfTheStep.Add(path);
        }
        foreach (string path in pathsOfTheStep)
        {
            if (!UndoPlaces.StaysInside(root, path)) continue;
            int slash = path.LastIndexOf('/');
            foreach (string full in UndoRecovery.KeptOriginalFiles(step, FullPath(root, path)))
            {
                string name = Path.GetFileName(full);
                string kept = slash < 0 ? name : path[..(slash + 1)] + name;
                if (AlreadyListed(keptOfWhatItHeld, kept) || AlreadyListed(keptOfWhatItHoldsNow, kept)) continue;
                if (notTaken.OutgoingOf.Contains(path) && UndoSwap.IsStaged(name, label)) keptOfWhatItHeld.Add(kept);
                else if (UndoSwap.HoldsAnyOf(notTaken.KeptOriginalsHolding, full)) keptOfWhatItHoldsNow.Add(kept);
                else continue;
                namesOfTheKept.Add(name);
                UndoSwap.HideAKeptFileLeft(full);
            }
        }
        // Page by page: "from what was kept beside it" only of a page a use
        // names, by its path in the working folder (the mac's U4b2-4).
        var putBackFromAKeptOriginal = new List<string>();
        foreach (UndoKeptOriginalUse use in uses)
        {
            if (!putBackFromAKeptOriginal.Contains(use.Path)) putBackFromAKeptOriginal.Add(use.Path);
        }
        _trail?.Invoke(new UndoTrailLine(ActivityTrail.Event.UndoKeptWhatItReplaced, step.Course, step.Section,
                                         UndoTrail.KeptWhatItReplacedWords(backward, keptOfWhatItHeld, keptOfWhatItHoldsNow,
                                                                           step.Course, putBackFromAKeptOriginal, pathsOfTheStep),
                                         namesOfTheKept));
    }

    /// <summary>A kept file is skipped only when its whole path is listed already, compared as the line compares (<see cref="UndoTrail.SameSpelling"/>).</summary>
    private static bool AlreadyListed(List<string> listed, string kept)
    {
        foreach (string other in listed)
        {
            if (UndoTrail.SameSpelling(other, kept)) return true;
        }
        return false;
    }

    /// <summary>
    /// Recovery as the app asks for it (at every launch since W4, through
    /// <see cref="UndoAtLaunch.Recover"/>, the switch on or off; the mac's
    /// <c>recoverAndRederive</c>): under the lock, every put-back tried at
    /// once, then, with the lock released, every file the settled steps keep
    /// true by a rule re-derived. Never fails the caller.
    /// </summary>
    internal UndoRecoveryRun Recover()
    {
        UndoRecoveryRun run;
        try
        {
            run = _journal.WithLock(writer => UndoRecovery.Run(writer, _journal, trySwapsNow: true, leavingStepsThatRederive: false,
                                                                _maintainers, _trail, _seams, _places));
        }
        catch (UndoJournalException gone) when (gone.Failure == UndoJournalFailure.ListIsGone)
        {
            // The change has ended and its list with it (#1070): nothing to settle, and no error.
            return new UndoRecoveryRun([], StoppedByATest: false);
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            // Never fails the caller, and says why it did not run, so the
            // window's startup log can (W4's review, LOW 2); and the trail,
            // once a launch, which the problem report carries (#1083).
            UndoRecovery.SayAnError(_trail, _journal.Memory, UndoProcessMemory.KeyOf(_journal.Folder) + "#" + UndoRecovery.LockingTheUndoList,
                                    null, null, UndoRecovery.LockingTheUndoList, null, error, UndoRecovery.TriesAgain);
            return new UndoRecoveryRun([], StoppedByATest: false, NotRun: $"{error.GetType().Name}: {error.Message}");
        }
        if (!run.StoppedByATest) RederiveWhatRecoverySettled(run);
        // A change outside Undo sets no website, and its list may go as soon as this returns.
        if (!_journal.IsMadeOnce) SettleCutOffWebsitesInTheBackground();
        return run;
    }

    /// <summary>
    /// After this recovery, with the list free: a cut-off step that sets a
    /// website is settled through the host in the background (#1071 D3b),
    /// awaited by nothing here.
    /// </summary>
    private void SettleCutOffWebsitesInTheBackground() =>
        UndoWebsiteRecovery.StartSettling(_journal, places => new UndoDoor(_journal, _maintainers, _seams, trail: _trail, places: places),
                                          _places is UndoMovePlaces moving ? moving.Base : _places);

    /// <summary>
    /// The only way the door prunes: recovery on the ordinary path's
    /// schedule, then pruning, in the caller's hold (W2b's review, LOW 7;
    /// <see cref="UndoJournal.Prune"/> refuses a hold where recovery has not
    /// run). It leaves a step that keeps a file true for a recovery that
    /// re-derives, as every hold without a re-derivation after it must.
    /// </summary>
    internal void RecoverThenPrune(UndoJournalWriter writer) => RecoverThenPrune(writer, null);

    /// <param name="seen">What <see cref="UndoJournal.LookAtTheMaterialsHeld"/> saw before this hold; without it, no archive of a course with materials is deleted (#1257).</param>
    private void RecoverThenPrune(UndoJournalWriter writer, IReadOnlyDictionary<string, Plantoir.Core.Models.MaterialsSeen>? seen)
    {
        UndoRecovery.Run(writer, _journal, trySwapsNow: false, leavingStepsThatRederive: true, _maintainers, _trail, _seams, _places);
        _journal.Prune(writer, _trail, seen);
    }

    /// <summary>The files every step recovery settled keeps true by a rule, re-derived (outside the lock), whichever way it settled.</summary>
    private void RederiveWhatRecoverySettled(UndoRecoveryRun run)
    {
        if (_maintainers is null) return;
        foreach (UndoRecoveryResult result in run.Settled)
        {
            Rederive(result.Step.Ops, result.Root);
        }
    }

    /// <summary>
    /// A step this process leaves in flight and will not finish (a reversal
    /// that did not go in, a closing that could not be written or kept):
    /// noted in the process's memory, so recovery settles it by content at
    /// the next lock although this process is alive. Keyed by what the door
    /// itself knows (the list, the number, where its work stands, this
    /// process), never by a reading of the list: a reading taken outside the
    /// lock may be stale and not hold the step at all (W3's review, LOW 3),
    /// and the moments this is called are the ones the list could not be read.
    /// </summary>
    private void Abandon(long seq, UndoStepState working) =>
        _journal.Memory.NoteAbandoned(UndoRecovery.AbandonedKeyOf(_journal, seq, working, OwnPid));

    /// <summary>This process's id as its lines name it.</summary>
    private long OwnPid => _process["pid"] is JsonValue value && long.TryParse(value.ToJsonString(), out long pid) ? pid : Environment.ProcessId;

    /// <summary>Where a step's work stands while this door is doing it, from the closing it would write.</summary>
    private static UndoStepState WorkingStateOf(string closing, string? phase) => (closing, phase) switch
    {
        ("undone", _) or ("failed", "undoing") => UndoStepState.Undoing,
        ("redone", _) or ("failed", "redoing") => UndoStepState.Redoing,
        _ => UndoStepState.Begun,
    };

    /// <summary>A write the plain door must refuse: a gone process's step that keeps a file true waits for a recovery that re-derives.</summary>
    private sealed class AnotherChangeIsUnderWayException() : Exception("Another change is under way.");

    /// <summary>A blob the step names as held was pruned before its begin.</summary>
    private sealed class BlobGoneException() : Exception("A blob the step names is no longer held.");

    // ---- The phases -----------------------------------------------------------------

    /// <summary>
    /// Phase one, ONE hold: the folder's identifier, the blobs, the next number,
    /// the begin line, made durable. Never prunes (W2a's review, LOW 2), but a
    /// begin that fails deletes the content no step needs, its own with it
    /// (#595): see the class's remarks.
    /// </summary>
    /// <param name="blobFiles">Blobs copied from files on the disk, one at a time (W-U4c-1): one that no longer hashes
    /// to its name, or is gone, throws <see cref="UndoBlobFileChangedException"/> before the begin is written.</param>
    /// <param name="picturesToHold">The 785 store's pictures the step holds (#899 W9b): the hold is written whole once the
    /// number is known and BEFORE the begin, and its <c>storeHeld</c> op recorded after the given ops; a hold that cannot be
    /// written throws before the begin, and a begin that cannot be written removes the hold.</param>
    private long Begin(JsonObject header, string? workingFolder, JsonArray ops, IReadOnlyList<byte[]> blobs, string? course,
                       IReadOnlyList<string>? mustBeHeld = null, IReadOnlyList<UndoBlobFile>? blobFiles = null,
                       IReadOnlySet<string>? picturesToHold = null, IReadOnlyList<string>? foundRight = null)
    {
        // A step none of whose ops names a path (an external op alone) has no
        // working folder, and names none.
        JsonObject? folder = null;
        if (workingFolder is not null)
        {
            string identity = new FolderIdentityFile(Path.Combine(workingFolder, "courses", ".internal", "folder-id"), _journal.Clock).ReadOrMake()
                ?? throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The working folder's identifier could not be read or made.");
            folder = new JsonObject { ["id"] = identity, ["pathAtTheTime"] = workingFolder };
        }
        long begun = _journal.WithLock(writer =>
        {
            // Recovery first, before the number is taken, on the ordinary
            // path's schedule; a plain write never lands over a page a gone
            // process's front-page step left part way.
            UndoRecovery.Run(writer, _journal, trySwapsNow: false, leavingStepsThatRederive: true, _maintainers, _trail, _seams, _places);
            if (UndoRecovery.DeadStepThatKeepsAFileTrue(writer, _journal, course) is not null)
                throw new AnotherChangeIsUnderWayException();
            if (mustBeHeld is not null)
            {
                foreach (string name in mustBeHeld)
                {
                    if (_journal.Blob(name) is null) throw new BlobGoneException();
                }
            }
            try
            {
                if (blobs.Count > 0) writer.WriteBlobs(blobs, BlobParallelism);
                if (blobFiles is not null)
                {
                    foreach (UndoBlobFile blobFile in blobFiles) writer.WriteBlob(blobFile);
                }
                _seams?.OnceTheContentIsKept?.Invoke();
                return NumberAndRecord(writer);
            }
            catch
            {
                // No step: none of the content stored for it is left behind,
                // which on a full disk would hold the room the teacher is told
                // to make (#595). A line that did go in keeps its own.
                _journal.DeleteUnneededContent(writer);
                throw;
            }
        });
        SettleCutOffWebsitesInTheBackground();
        return begun;

        // The number, the hold on the store's pictures, and the begin line.
        long NumberAndRecord(UndoJournalWriter writer)
        {
            long seq = writer.Folded.NextSeq;
            // One clock read: the hold's writtenAt is the step's madeAt (opKinds.storeHeld).
            DateTimeOffset madeAt = _journal.Now;
            string? heldStepId = picturesToHold is { Count: > 0 } && workingFolder is not null
                ? HoldThePictures(workingFolder, seq, picturesToHold, ops, madeAt)
                : null;
            try
            {
                _seams?.AsTheBeginIsWritten?.Invoke();
                writer.Append(BeginLine(seq, header, folder, ops, madeAt, UndoLaterChange.WorthRecording(foundRight, writer)));
                writer.Sync();
            }
            catch
            {
                // No step: no hold of its own left behind.
                if (heldStepId is not null) ReleaseTheHold(workingFolder!, heldStepId);
                throw;
            }
            return seq;
        }
    }

    // ---- A step's hold on the 785 store (opKinds.storeHeld, #899 W9b) ---------------

    /// <summary>
    /// Writes the hold of step <paramref name="seq"/> whole (the store's
    /// <c>KeepForUndo</c>, written at the step's <c>madeAt</c>) and adds its
    /// <c>storeHeld</c> op to <paramref name="ops"/>, after the ops already
    /// there; called inside the list's lock, once the number is known and
    /// before the begin (the mac's <c>beginOps</c>). Gives the hold's step id.
    /// A hold that cannot be written throws <see cref="UndoJournalException"/>
    /// (could not record the step), nothing written.
    /// </summary>
    private string HoldThePictures(string workingFolder, long seq, IReadOnlySet<string> pictures, JsonArray ops, DateTimeOffset madeAt)
    {
        string stepId = $"{_journal.ComputerId()}-{seq}";
        try
        {
            new SharedMediaStore(Path.Combine(workingFolder, "courses")).KeepForUndo(stepId, pictures, madeAt);
        }
        catch (SharedMediaProblem problem)
        {
            throw new UndoJournalException(UndoJournalFailure.CouldNotWrite, "The step's pictures could not be held: " + (problem.ProgramWords ?? problem.Message));
        }
        ops.Add(new JsonObject
        {
            ["kind"] = UndoOp.StoreHeld, ["store"] = SharedMediaNames.StoreRelativePath, ["listName"] = $"undo-{stepId}.json",
        });
        return stepId;
    }

    /// <summary>Removes a hold this door wrote for a step it did not record.</summary>
    private static void ReleaseTheHold(string workingFolder, string stepId) =>
        new SharedMediaStore(Path.Combine(workingFolder, "courses")).ReleaseForUndo(stepId);

    /// <summary>Phases two and three of making a step: the swap outside the lock, then <c>applied</c> or <c>failed</c>.</summary>
    private UndoOutcome MakeTheStep(long seq, IReadOnlyList<UndoSwapTarget> targets, string root, IEnumerable<JsonNode?> opsJson,
                                    bool alreadyAskedAfterBegin = false, UndoStepDraft? settlingARaceOf = null) =>
        MakeTheStep(seq, targets, root, OpsOf(opsJson), alreadyAskedAfterBegin, settlingARaceOf: settlingARaceOf);

    /// <summary>The ops of a step as this version reads them.</summary>
    private static List<UndoOp> OpsOf(IEnumerable<JsonNode?> opsJson)
    {
        var ops = new List<UndoOp>();
        foreach (JsonNode? node in opsJson)
        {
            if (node is JsonObject op) ops.Add(UndoLineOps.Read(op));
        }
        return ops;
    }

    private UndoOutcome MakeTheStep(long seq, IReadOnlyList<UndoSwapTarget> targets, string root, IReadOnlyList<UndoOp> ops,
                                    bool alreadyAskedAfterBegin, string? scheduledDeployThatRan = null, UndoStepDraft? settlingARaceOf = null)
    {
        if (!alreadyAskedAfterBegin && Stops("afterBegin")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        switch (UndoSwap.Swap(targets, $"{seq}-apply", RootOrNull(root), _seams, _places))
        {
            case UndoSwapResult.StoppedByATest:
                return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
            case UndoSwapResult.Refused { LeftPartWay: true } partWay:
                // Another program saved the step's one file in the same
                // instant, and the caller can say so: settled now, and the
                // step is made like any other (undo.rule.aRaceOnOneFile, #1068).
                if (settlingARaceOf is { } draft
                    && UndoRaceOnOneFile.Settle(targets, partWay.KeptOriginals, draft.Course, draft.Section, _trail) is { } landing)
                {
                    Finish(seq, "applied", null, null);
                    Rederive(ops, root);
                    return new UndoOutcome(UndoOutcomeKind.Applied, seq) { RaceLanding = landing };
                }
                // Half applied: left in flight for recovery, never failed (LOW 1).
                Abandon(seq, UndoStepState.Begun);
                // A one-file settings step (all editJSON on one file) is judged
                // at once by recovery's own settle while the app is open, live
                // only (#899 W8c-1a; the mac's closedAtOnce, Russell's ruling
                // of 2026-11-26).
                if (UndoStoppedStep.IsOneFileJsonStep(ops)) return ClosedAtOnce(seq, partWay.Refusal, ops, root);
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, partWay.Refusal) { LeftPartWay = true };
            case UndoSwapResult.Refused refused:
                Finish(seq, "failed", "begin", "refused");
                return new UndoOutcome(UndoOutcomeKind.Refused, seq, refused.Refusal);
        }
        if (Stops("beforeApplied")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        // The built site of a renamed course goes with its folder, before the step is closed (#1156).
        Plantoir.Core.Models.BuildOutputLocation.FollowRenamedCourse(ops, backward: false, root);
        if (Stops("afterTheBuiltSiteMoved")) return new UndoOutcome(UndoOutcomeKind.StoppedByATest);
        Finish(seq, "applied", null, null, scheduledDeployThatRan);
        Rederive(ops, root);
        return new UndoOutcome(UndoOutcomeKind.Applied, seq);
    }

    /// <summary>
    /// Phase three: the closing event, then pruning, in one hold (an <c>applied</c>
    /// drops the redo branch at that moment). When the lock cannot be had in ten
    /// seconds the closing is kept by the process and written first at its next
    /// hold, so the step is not left in flight for the life of the process.
    /// </summary>
    private void Finish(long seq, string name, string? phase, string? reason, string? scheduledDeployThatRan = null, JsonObject? stoodIn = null)
    {
        var line = new JsonObject { ["seq"] = seq, ["event"] = name };
        if (phase is not null) line["phase"] = phase;
        if (reason is not null) line["reason"] = reason;
        if (stoodIn is not null) line["stoodIn"] = stoodIn;
        // Before the lock: an applied takes the undone steps off the list, and their archives with them.
        var seen = _journal.LookAtTheMaterialsHeld(undoneStepsLeave: name == "applied");
        Action<UndoJournalWriter> inTheSameHold = writer => RecoverThenPrune(writer, seen);
        if (scheduledDeployThatRan is { } job)
        {
            inTheSameHold = writer =>
            {
                TakeOffTheScheduleOf(job, seq, writer);
                RecoverThenPrune(writer, seen);
            };
        }
        try { _journal.WriteClosingOrKeep(line, _finishWait, thenInTheSameHold: inTheSameHold); }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            // Not written and not kept (the list could not be read inside the
            // lock): the step stays in flight, given up by this process, so
            // recovery settles it by content at a later lock.
            Abandon(seq, WorkingStateOf(name, phase));
        }
    }

    /// <summary>The contract's <c>stoodIn</c> (#1071 D4d): each target's one-page version, shaped as the op's values; null when there is none.</summary>
    private static JsonObject? StoodInObject(IReadOnlyDictionary<string, UndoJson> stoodIn)
    {
        if (stoodIn.Count == 0) return null;
        var named = new JsonObject();
        foreach ((string target, UndoJson version) in stoodIn) named[target] = JsonNode.Parse(version.Spelled()!);
        return named;
    }

    /// <summary>
    /// A second <c>undoing</c> line naming the one page a Cloudflare upload
    /// made live, written at the upload (#1071 D4d); it moves nothing. One
    /// not written is noted in the support log, never swallowed: the
    /// <c>undone</c> line still names it (Round 30, D4d's review LOW 2).
    /// </summary>
    private void NameAtTheUpload(long seq, IReadOnlyDictionary<string, UndoJson> stoodIn)
    {
        if (StoodInObject(stoodIn) is not { } named) return;
        try
        {
            _journal.WithLock(writer =>
            {
                writer.Append(new JsonObject { ["seq"] = seq, ["event"] = "undoing", ["process"] = _process.DeepClone(), ["stoodIn"] = named });
                writer.Sync();
            }, _finishWait);
        }
        catch (Exception error) when (IsAFailureOfTheList(error))
        {
            ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError, NamingAtTheUploadFailedWords(ActivityTrail.ErrorKind(error)));
        }
    }

    /// <summary>The support log's line for a second <c>undoing</c> line not written (the mac's, letter for letter).</summary>
    internal static string NamingAtTheUploadFailedWords(string? errorKind) =>
        ActivityTrail.ActionMetAnErrorWords("Undo", "naming the one page at its upload", null, errorKind, "The undone line names it instead.");

    /// <summary>
    /// One <c>scheduleRan</c> line for every done step on the list that set
    /// the deploy for later <paramref name="job"/> (the first setting and each
    /// change of its time), inside the hold the caller holds: each leaves the
    /// list with nothing shown (#1071 D6a; Round 9 Q4). Only steps below the
    /// deploy's own step <paramref name="deploySeq"/>, as the mac's
    /// <c>takeOffTheScheduleThatRan(_:above:_:)</c>: a time set again while
    /// the run ran is a new setting, not the one that ran.
    /// </summary>
    private void TakeOffTheScheduleOf(string job, long deploySeq, UndoJournalWriter writer)
    {
        var settingSteps = new List<long>();
        foreach ((long seq, UndoFoldedStep folded) in writer.Folded.Steps)
        {
            if (seq < deploySeq && folded.State == UndoStepState.Done && UndoDeployStep.SetsTheScheduledDeploy(folded.Step, job))
                settingSteps.Add(seq);
        }
        foreach (long seq in settingSteps) writer.Append(UndoDeployStep.ScheduleRanLine(seq, job, _journal.Now));
    }

    /// <summary>
    /// What a refusal that can never succeed does to the list: the page was
    /// changed by hand, or content the step needs is missing. An Undo clears it
    /// (rulings 13 and 22), a Redo drops only the redo branch (ruling 20). True
    /// when it cleared.
    /// </summary>
    private bool AnswerARefusal(UndoRefusal refusal, long seq, bool backward)
    {
        string reason;
        switch (refusal.Kind)
        {
            case UndoRefusalKind.ChangedSince: reason = "changedSince"; break;
            case UndoRefusalKind.ContentMissing:
                // Ruling 22, behind its one field: an Undo clears; a Redo drops its branch either way.
                if (backward && !UndoSwitch.UndoRefusedForMissingContentClearsTheList) return false;
                reason = "contentMissing";
                break;
            default: return false;
        }
        try
        {
            if (backward)
            {
                var seen = _journal.LookAtTheMaterialsHeld(undoneStepsLeave: true);
                return _journal.WithLock(writer =>
                {
                    if (_journal.Offer(writer.Folded).Head?.Seq != seq) return false;
                    writer.Append(new JsonObject { ["seq"] = writer.Folded.Highest, ["event"] = "cleared", ["reason"] = reason });
                    RecoverThenPrune(writer, seen);
                    return true;
                });
            }
            _journal.WithLock(writer =>
            {
                if (_journal.Offer(writer.Folded).Redo.Seq != seq) return;
                var undone = writer.Folded.Steps.Values.Where(step => step.State == UndoStepState.Undone && step.Seq >= seq)
                                                       .Select(step => step.Seq).ToList();
                foreach (long number in undone)
                    writer.Append(new JsonObject { ["seq"] = number, ["event"] = "dropped", ["reason"] = "redoRefused" });
            });
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException) { }
        return false;
    }

    // ---- Helpers ----------------------------------------------------------------------

    private bool CanRederive(UndoOp op) => op.Maintainer is { } maintainer && _maintainers?.CanRun(maintainer) == true;

    /// <remarks>
    /// Runs AFTER the swap, so whatever it throws must never reach a caller
    /// as a failure before the swap: the step's pages are in, and a caller
    /// that read it as "nothing was changed" would say so of a disk where
    /// every page was written (W7a review 1, MEDIUM 4). A re-derivation that
    /// throws leaves its file as it was, as one that returns false does.
    /// </remarks>
    private void Rederive(IEnumerable<UndoOp> ops, string root)
    {
        foreach (UndoOp op in ops)
        {
            if (op.Kind != UndoOp.Recompute || _maintainers is null) continue;
            try { _maintainers.Rederive(op, root); }
            catch (Exception) { }
        }
    }

    /// <summary>The step's working folder where it can be reached (its folder there with the step's identifier), else null: greyed (ruling 10).</summary>
    private string? RootOf(UndoStep step) => UndoRecovery.RootOf(step, _journal);

    /// <summary>The root a swap checks containment against: none for a step with no working folder (an external op alone).</summary>
    private static string? RootOrNull(string root) => root.Length == 0 ? null : root;

    /// <summary>
    /// The swap's targets in the plan's order: a move that carries edits first
    /// going forward (<see cref="UndoCheck.PlanResult.Ready.Leading"/>), then
    /// every file in the order the check met it, a carried one staged only at
    /// its turn, then the other whole ops (#899 W8-2).
    /// </summary>
    /// <param name="noteAFolderMove">Where a folder deploy's move writes its one trail line, the words only (#1071 D4a2).</param>
    internal static List<UndoSwapTarget> TargetsOf(UndoCheck.PlanResult.Ready ready, string root, Action<string>? noteAFolderMove = null)
    {
        // Every web host's leg first (#1071 D3a1; undo.deployStep.order).
        var targets = new List<UndoSwapTarget>(ready.Websites);
        // Then every folder deploy's move (#1071 D4a1).
        foreach (UndoSwapTarget folder in ready.Folders)
        {
            targets.Add(folder.Change is UndoSwapChange.FolderMove move && noteAFolderMove is not null
                ? folder with { Change = move with { Note = noteAFolderMove } }
                : folder);
        }
        targets.AddRange(ready.Leading);
        foreach ((string path, byte[]? expected, byte[]? replacement) in ready.InOrder)
            targets.Add(new UndoSwapTarget(FullPath(root, path), path, expected, replacement) { StagesAtItsTurn = ready.StagedAtItsTurn.Contains(path) });
        targets.AddRange(ready.Whole);
        return targets;
    }

    /// <summary>A folder deploy's trail words as the step's line (<c>action met an error</c>), or null with no trail.</summary>
    internal static Action<string>? NoteFor(UndoStep step, Action<UndoTrailLine>? trail) =>
        trail is null ? null : words => trail(new UndoTrailLine(ActivityTrail.Event.ActionMetAnError, step.Course, step.Section, words));

    internal static UndoRefusal RefusalOf(UndoCheck.PlanResult plan) => plan switch
    {
        UndoCheck.PlanResult.ChangedSince changed => new UndoRefusal(UndoRefusalKind.ChangedSince, changed.First, changed.Others),
        UndoCheck.PlanResult.ContentMissing missing => new UndoRefusal(UndoRefusalKind.ContentMissing, missing.Path),
        // The check says in use only for a sharing or lock violation (UndoCheck.StateOf).
        UndoCheck.PlanResult.FileIsInUse inUse => new UndoRefusal(UndoRefusalKind.FileIsInUse, inUse.Path) { SharingViolation = true },
        UndoCheck.PlanResult.DeployFolderFileInUse folderInUse => new UndoRefusal(UndoRefusalKind.FileIsInUse, folderInUse.File) { SharingViolation = true, DeployFolder = folderInUse.DeployFolder },
        UndoCheck.PlanResult.CannotTellNow cannotTell => new UndoRefusal(UndoRefusalKind.CannotTellNow, cannotTell.Path) { DeployFolder = cannotTell.DeployFolder },
        UndoCheck.PlanResult.WebsiteBeforeUnknown unknown => new UndoRefusal(UndoRefusalKind.ChangedSince, unknown.Target) { WebsiteBeforeUnknown = true },
        UndoCheck.PlanResult.FolderCannotBeReached gone => new UndoRefusal(UndoRefusalKind.CannotTellNow, gone.Path),
        _ => new UndoRefusal(UndoRefusalKind.NotReadable),
    };

    internal static string FullPath(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static bool SameBytes(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);

    private JsonObject Header(string actionKey, IReadOnlyDictionary<string, string> arguments, string madeBy,
                              string? course, long? section, string? @class, string? holds)
    {
        var argumentsJson = new JsonObject();
        foreach ((string key, string value) in arguments.OrderBy(pair => pair.Key, StringComparer.Ordinal)) argumentsJson[key] = value;
        var header = new JsonObject
        {
            ["madeBy"] = madeBy,
            ["action"] = new JsonObject { ["key"] = actionKey, ["arguments"] = argumentsJson },
        };
        if (course is not null) header["course"] = course;
        if (section is not null) header["section"] = section;
        if (@class is not null) header["class"] = @class;
        if (holds is not null) header["holds"] = holds;
        return header;
    }

    private JsonObject BeginLine(long seq, JsonObject header, JsonObject? workingFolder, JsonArray ops, DateTimeOffset madeAt,
                                 IReadOnlyList<string>? foundRight = null)
    {
        var step = (JsonObject)header.DeepClone();
        step["seq"] = seq;
        step["madeAt"] = UndoMoment.Format(madeAt);
        if (workingFolder is not null) step["workingFolder"] = workingFolder.DeepClone();
        step["ops"] = ops.DeepClone();
        if (foundRight is { Count: > 0 })
        {
            var right = new JsonArray();
            foreach (string path in foundRight) right.Add(path);
            step["foundRight"] = right;
        }
        return new JsonObject { ["seq"] = seq, ["event"] = "begin", ["step"] = step, ["process"] = _process.DeepClone() };
    }

    private JsonObject Stamped(JsonObject line)
    {
        var stamped = (JsonObject)line.DeepClone();
        stamped["v"] = 1;
        stamped["at"] = UndoMoment.Format(_journal.Now);
        return stamped;
    }
}
