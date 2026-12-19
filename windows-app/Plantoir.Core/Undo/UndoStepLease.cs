using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E2 (the mac's u7-12 <c>UndoStepLease</c>, <c>shared-rules.json</c> →
/// <c>undo.holdCases</c>): the work lease an Undo or Redo of a step takes
/// while it runs, as its step's <c>holds</c> names it: <c>section</c>, that
/// section of its course; <c>course</c> (or no section), the whole course;
/// none for a step with no course or a folder that cannot be reached.
/// </summary>
internal sealed record UndoStepLease(string FolderPath, string CourseCode, long? Section)
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>The lease <paramref name="step"/> names, its folder <paramref name="root"/> (null: not reached).</summary>
    internal static UndoStepLease? Of(UndoStep step, string? root)
    {
        if (step.Course is null || root is null) return null;
        string? folder = root.Length > 0 ? root : step.WorkingFolder?.PathAtTheTime;
        if (string.IsNullOrEmpty(folder)) return null;
        long? section = null;
        if (step.Holds == "section" && step.Section is > 0) section = step.Section;
        return new UndoStepLease(folder, step.Course.ToUpperInvariant(), section);
    }

    /// <summary>One piece of this copy's work as the lease it stands in the way of: a section of 0 or less is the course.</summary>
    internal static UndoStepLease ForWork(string folderPath, string courseCode, int section) =>
        new(folderPath, courseCode.ToUpperInvariant(), section > 0 ? section : null);

    /// <summary>True when work on <paramref name="course"/> in <paramref name="folder"/> (of <paramref name="section"/>, or the whole course when null) and this lease cannot both go ahead.</summary>
    internal bool Meets(string folder, string course, long? section)
    {
        if (!string.Equals(course, CourseCode, StringComparison.OrdinalIgnoreCase)) return false;
        if (!WorkingFolder.IsTheSame(folder, FolderPath)) return false;
        if (section is null || Section is null) return true;
        return section == Section;
    }
}

/// <summary>
/// What this copy is doing to courses right now, as leases (the mac's
/// <c>UndoHoldsInThisCopy</c>): read from <see cref="CourseActivity"/> and the
/// in-app assistant's work (<see cref="AssistActivity"/>), off the UI thread.
/// </summary>
internal sealed record UndoHoldsInThisCopy(IReadOnlyList<UndoStepLease> Held)
{
    // ---- Computed properties ---------------------------------------------------------

    internal static UndoHoldsInThisCopy Nothing => new(Array.Empty<UndoStepLease>());

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Every preview build, deploy, whole-course restore, copy into a
    /// backup, rename (Rename Course, Rename folder, Rename Unit Word),
    /// working in-app assistant and Undo or Redo of this copy, now. A
    /// preview only up is not among them (#899 M4, Round 26).
    /// <paramref name="excluding"/> is the lease an Undo has just taken, left
    /// out once, so its look after taking does not find itself.
    /// </summary>
    internal static UndoHoldsInThisCopy Now(UndoStepLease? excluding = null)
    {
        List<UndoStepLease> held = CourseActivity.UndoHoldsNow(excluding);
        foreach (AssistActivity.Session session in AssistActivity.WorkingSessions())
            held.Add(UndoStepLease.ForWork(session.FolderPath, session.CourseCode, session.SectionNumber));
        return new UndoHoldsInThisCopy(held);
    }
}

/// <summary>Whether a step's lease is held by anything else (the mac's <c>UndoLeaseCheck</c>).</summary>
internal static class UndoLeaseCheck
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// True when <paramref name="lease"/> is held by this copy's own work, or
    /// by another live program's lease of any kind but a preview (a build, a
    /// deploy, an assistant's session, a copy). A Windows lease file names no
    /// sections (#868), so it holds every section of its course. A preview
    /// only up holds nothing, there as here (#899 M4); its build is a build lease.
    /// </summary>
    internal static bool IsHeld(UndoStepLease lease, UndoHoldsInThisCopy inThisCopy)
    {
        foreach (UndoStepLease work in inThisCopy.Held)
        {
            if (lease.Meets(work.FolderPath, work.CourseCode, work.Section)) return true;
        }
        IReadOnlyList<WorkLease.Other> others;
        try { others = WorkLease.LiveLeasesOfOthers(lease.FolderPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        foreach (WorkLease.Other other in others)
        {
            if (!string.Equals(other.Course, lease.CourseCode, StringComparison.OrdinalIgnoreCase)) continue;
            if (other.Kind == WorkLease.Previewing) continue;
            // Plantoir's own assistant window holds its server's assist lease
            // for as long as it is open (WindowServers): idle, it holds nothing
            // (Round 22 number 3); its work counts through AssistActivity,
            // section-precise, above. Its build and copy leases still hold.
            if (other.Kind == WorkLease.Assisting && WindowServers.Find(other.Pid) is not null) continue;
            return true;
        }
        return false;
    }
}

/// <summary>
/// #949 E2: an Undo or Redo as the app runs it (the mac's
/// <c>UndoLeaseTaking.move</c>): recovery first, holding what it may move;
/// then judged, the step's lease taken, looked at again, the named step
/// moved, and the lease let go however it ends.
/// </summary>
internal static class UndoLeaseTaking
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>A test's seam between the judging and the take (the mac's u7-12b <c>afterTheJudging</c>).</summary>
    internal static Action? AfterTheJudging { get; set; }

    /// <summary>A test's seam inside the hold, after the take: what it throws is an exception of the move's.</summary>
    internal static Action? AfterTheTake { get; set; }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>The step <paramref name="namedSeq"/> moved in <paramref name="list"/>, on the calling thread (never the UI's).</summary>
    internal static UndoOutcome Move(UndoForThisProcess list, bool backward, long namedSeq, IUndoExternalPlaces? places = null)
    {
        // 0. Recovery first, holding what it moves (the mac's u7-10c, LOW 1):
        // the step judged is then the step the move finds.
        UndoRecoveryLeases.RecoverHolding(list);
        UndoDoor door = list.Door(places);
        // 1. What the menu would answer now, holds included.
        UndoMenuJudged judged = UndoMenuReading.WithHolds(door.JudgeForTheMenu(backward), UndoHoldsInThisCopy.Now());
        AfterTheJudging?.Invoke();
        // Another step newest now: nothing moves (u7-14c item 4).
        if (judged.Seq is { } seq && seq != namedSeq) return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay) { NotTheNamedStep = true };
        // Taken between the menu and the choice: the backstop.
        if (judged.IsHeldElsewhere) return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        UndoStepLease? lease = judged.Seq == namedSeq ? judged.Lease : null;
        if (lease is null) return backward ? door.Undo(namedSeq) : door.Redo(namedSeq);
        // 2. Take, then look again; 3. move; the lease let go however it ends.
        CourseActivity.BeginUndoMove(lease);
        try
        {
            AfterTheTake?.Invoke();
            if (UndoLeaseCheck.IsHeld(lease, UndoHoldsInThisCopy.Now(excluding: lease)))
                return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
            return backward ? door.Undo(namedSeq) : door.Redo(namedSeq);
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
        }
    }
}

/// <summary>
/// #949 E2 (the mac's <c>UndoRecoveryLeases.recoverHolding</c>, u7-10c item 3):
/// a recovery takes the lease of every step it may move (in flight, its
/// process gone or given up on) for as long as it runs, at launch and before
/// an Undo alike.
/// </summary>
internal static class UndoRecoveryLeases
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>The list's recovery, each step it may move held; every lease let go however it ends.</summary>
    internal static UndoRecoveryRun RecoverHolding(UndoForThisProcess list, IUndoExternalPlaces? places = null)
    {
        List<UndoStepLease> leases = StepsRecoveryMayMove(list.Journal);
        foreach (UndoStepLease lease in leases) CourseActivity.BeginUndoMove(lease);
        try
        {
            return list.Door(places).Recover();
        }
        finally
        {
            foreach (UndoStepLease lease in leases) CourseActivity.EndUndoMove(lease);
        }
    }

    /// <summary>
    /// The recovery through <paramref name="places"/> (#1071 D3b), each step it
    /// may move held: each website <paramref name="readFirst"/> names read ahead
    /// under the leases with the list free, then the door's recovery takes the
    /// lock. Every lease let go however it ends.
    /// </summary>
    internal static async Task<UndoRecoveryRun> RecoverHoldingAsync(UndoJournal journal, UndoMovePlaces places, IReadOnlyList<UndoStep> readFirst,
                                                                    Func<IUndoExternalPlaces, UndoDoor> doorWith)
    {
        List<UndoStepLease> leases = StepsRecoveryMayMove(journal);
        foreach (UndoStepLease lease in leases) CourseActivity.BeginUndoMove(lease);
        try
        {
            foreach (UndoStep step in readFirst) await places.ReadAheadAsync(step).ConfigureAwait(false);
            return doorWith(places).Recover();
        }
        finally
        {
            foreach (UndoStepLease lease in leases) CourseActivity.EndUndoMove(lease);
        }
    }

    /// <summary>The lease of each step recovery may move now: read without the list's lock; a list that cannot be read holds nothing.</summary>
    internal static List<UndoStepLease> StepsRecoveryMayMove(UndoJournal journal)
    {
        var leases = new List<UndoStepLease>();
        UndoReading reading;
        try { reading = journal.Read(); }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return leases;
        }
        foreach (UndoFoldedStep record in reading.Folded.Steps.Values)
        {
            if (!record.IsInFlight || !record.Readable) continue;
            if (!UndoRecovery.MaySettle(record, journal)) continue;
            if (UndoStepLease.Of(record.Step, UndoRecovery.RootOf(record.Step, journal)) is { } lease) leases.Add(lease);
        }
        return leases;
    }
}
