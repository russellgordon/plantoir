using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// #949 E2 (the mac's u7-12 <c>UndoStepLease</c>, <c>shared-rules.json</c> →
/// <c>undo.holdCases</c>): a work lease an Undo or Redo of a step takes
/// while it runs, as its step's <c>holds</c> names it: <c>section</c>, that
/// section of its course; <c>course</c> (or no section), the whole course;
/// for a Rename Course, the whole course under its old code and its new one
/// (#1193); for a step with no course, the whole of each course folder it removes
/// (#1127) or brings back (#1002); none for a folder that cannot be reached.
/// </summary>
internal sealed record UndoStepLease(string FolderPath, string CourseCode, long? Section)
{
    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The leases <paramref name="step"/> names, taken all or none, its
    /// folder <paramref name="root"/> (null: not reached): one for a step with
    /// a course, two for a Rename Course (its old code and its new, #1193);
    /// for a step with no course, one for each course it moves; no doubles.
    /// </summary>
    internal static IReadOnlyList<UndoStepLease> Of(UndoStep step, string? root)
    {
        var leases = new List<UndoStepLease>();
        if (root is null) return leases;
        string? folder = root.Length > 0 ? root : step.WorkingFolder?.PathAtTheTime;
        if (string.IsNullOrEmpty(folder)) return leases;
        if (step.Course is { } course)
        {
            long? section = null;
            if (step.Holds == "section" && step.Section is > 0) section = step.Section;
            leases.Add(new UndoStepLease(folder, course.ToUpperInvariant(), section));
            // Its course is the new code alone, and the course is under the
            // old one whenever the rename is undone.
            if (BuildOutputLocation.CodesOfARename(step.Ops) is { } codes)
            {
                foreach (string code in new[] { codes.Old, codes.New })
                {
                    var lease = new UndoStepLease(folder, code.ToUpperInvariant(), null);
                    if (!leases.Contains(lease)) leases.Add(lease);
                }
            }
            return leases;
        }
        foreach (string moved in CoursesNamed(step, UndoOp.RemoveTree, UndoOp.CreateTree))
        {
            var lease = new UndoStepLease(folder, moved.ToUpperInvariant(), null);
            if (!leases.Contains(lease)) leases.Add(lease);
        }
        return leases;
    }

    /// <summary>
    /// The course folders (<c>courses/&lt;name&gt;</c>) a step with no course
    /// names in its <c>removeTree</c> ops, in the step's order: what its Redo
    /// takes out and its Undo brings back (#1127). None for a step with a
    /// course, whose own <c>holds</c> says what it takes.
    /// </summary>
    internal static IReadOnlyList<string> CoursesRemoved(UndoStep step) => CoursesNamed(step, UndoOp.RemoveTree);

    /// <summary>
    /// The course folders a step with no course names in its ops of these
    /// <paramref name="kinds"/>, in the step's order. Restore on a group in
    /// Archived names its own in <c>createTree</c> ops (#1002): its Undo takes
    /// them out and its Redo brings them back.
    /// </summary>
    private static List<string> CoursesNamed(UndoStep step, params string[] kinds)
    {
        var courses = new List<string>();
        if (step.Course is not null) return courses;
        foreach (UndoOp op in step.Ops)
        {
            if (!kinds.Contains(op.Kind) || op.Path is not { } path) continue;
            string[] parts = path.Split('/');
            if (parts.Length == 2 && parts[0] == "courses" && parts[1].Length > 0) courses.Add(parts[1]);
        }
        return courses;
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
    /// <paramref name="excluding"/> is every lease an Undo has just taken,
    /// each left out once, so its look after taking does not find itself.
    /// </summary>
    internal static UndoHoldsInThisCopy Now(IReadOnlyList<UndoStepLease>? excluding = null)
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

    /// <summary>True when any of <paramref name="leases"/> is held: a step takes all of its leases or none (#1127).</summary>
    internal static bool IsAnyHeld(IReadOnlyList<UndoStepLease> leases, UndoHoldsInThisCopy inThisCopy)
    {
        foreach (UndoStepLease lease in leases)
        {
            if (IsHeld(lease, inThisCopy)) return true;
        }
        return false;
    }

    /// <summary>
    /// True when <paramref name="lease"/> is held by this copy's own work, or
    /// by another live program's lease of any kind but a preview (a build, a
    /// deploy, an assistant's session, a copy) that holds its section; one that
    /// names no section holds every one. A preview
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
            if (!other.Holds((int?)lease.Section)) continue;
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
/// Leases held together (#1127): taken in one fixed order, whatever order a
/// step names them in, and each let go exactly once, whatever is thrown on
/// the way. Taking never waits for anyone: who takes looks again after, and
/// lets every one go when another holds any of them.
/// </summary>
internal sealed class UndoHeldLeases : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly List<UndoStepLease> _held = new();

    // ---- Functions -------------------------------------------------------------------

    /// <summary>Every one of <paramref name="leases"/> held, or, when taking one throws, none.</summary>
    internal static UndoHeldLeases Take(IReadOnlyList<UndoStepLease> leases)
    {
        var inOrder = new List<UndoStepLease>(leases);
        inOrder.Sort(InTheFixedOrder);
        var taken = new UndoHeldLeases();
        try
        {
            foreach (UndoStepLease lease in inOrder)
            {
                CourseActivity.BeginUndoMove(lease);
                taken._held.Add(lease);
            }
        }
        catch
        {
            taken.Dispose();
            throw;
        }
        return taken;
    }

    public void Dispose()
    {
        if (_held.Count == 0) return;
        UndoStepLease last = _held[^1];
        _held.RemoveAt(_held.Count - 1);
        try { CourseActivity.EndUndoMove(last); }
        finally { Dispose(); }
    }

    private static int InTheFixedOrder(UndoStepLease one, UndoStepLease other)
    {
        int byFolder = string.Compare(one.FolderPath, other.FolderPath, StringComparison.OrdinalIgnoreCase);
        if (byFolder != 0) return byFolder;
        int byCourse = string.CompareOrdinal(one.CourseCode, other.CourseCode);
        if (byCourse != 0) return byCourse;
        return (one.Section ?? 0).CompareTo(other.Section ?? 0);
    }
}

/// <summary>
/// #949 E2: an Undo or Redo as the app runs it (the mac's
/// <c>UndoLeaseTaking.move</c>): recovery first, holding what it may move;
/// then judged, the step's leases taken all or none (#1127), looked at
/// again, the named step moved, and every lease let go however it ends.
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
        IReadOnlyList<UndoStepLease> leases = judged.Seq == namedSeq ? judged.Leases : Array.Empty<UndoStepLease>();
        if (leases.Count == 0) return backward ? door.Undo(namedSeq) : door.Redo(namedSeq);
        // 2. Take, then look again; 3. move; every lease let go however it ends.
        using UndoHeldLeases held = UndoHeldLeases.Take(leases);
        AfterTheTake?.Invoke();
        if (UndoLeaseCheck.IsAnyHeld(leases, UndoHoldsInThisCopy.Now(excluding: leases)))
            return new UndoOutcome(UndoOutcomeKind.AnotherChangeIsUnderWay);
        UndoOutcome outcome = backward ? door.Undo(namedSeq) : door.Redo(namedSeq);
        // The materials of a course brought back, when their folder is gone
        // (#1257): while the course is held, and before it is locked.
        if (outcome.Kind is UndoOutcomeKind.Undone or UndoOutcomeKind.Redone)
            outcome = outcome with { Materials = PutTheMaterialsBack(list, namedSeq, backward) };
        // 4. A reference course brought back is locked while it is still
        // held, before anything else can reach it (#1127).
        if (outcome.Kind == UndoOutcomeKind.Undone)
            ReferenceCourseUpkeep.LockCoursesBroughtBack(leases[0].FolderPath, judged.CoursesRemoved, list.Trail);
        // The one course of any other step, after an Undo and a Redo alike: a
        // folder made again from its zip or from the list has no lock (#826,
        // the mac's lockAfterAnUndoOrRedo). So are the courses a Redo of a
        // group's Restore from Archive brings back (#1002).
        if (outcome.Kind is UndoOutcomeKind.Undone or UndoOutcomeKind.Redone && judged.CoursesRemoved.Count == 0)
            ReferenceCourseUpkeep.LockCoursesBroughtBack(leases[0].FolderPath, TheCoursesOf(leases), list.Trail);
        return outcome;
    }

    /// <summary>The materials of the courses the step brought back, and what there is to say of them; null for nothing. The caller holds the courses.</summary>
    private static MaterialsAfterUndo? PutTheMaterialsBack(UndoForThisProcess list, long seq, bool backward)
    {
        try
        {
            if (!list.Journal.Read().Folded.Steps.TryGetValue(seq, out UndoFoldedStep? moved) || !moved.Readable) return null;
            return UndoRecovery.RootOf(moved.Step, list.Journal) is { Length: > 0 } root ? MaterialsAfterUndo.PutBack(moved.Step, backward, root) : null;
        }
        catch (Exception error) when (error is UndoJournalException or UndoListUnreadableException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The courses these leases are on, each once.</summary>
    private static List<string> TheCoursesOf(IReadOnlyList<UndoStepLease> leases)
    {
        var courses = new List<string>();
        foreach (UndoStepLease lease in leases)
        {
            if (!courses.Contains(lease.CourseCode)) courses.Add(lease.CourseCode);
        }
        return courses;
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
        using UndoHeldLeases held = UndoHeldLeases.Take(StepsRecoveryMayMove(list.Journal));
        return list.Door(places).Recover();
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
        using UndoHeldLeases held = UndoHeldLeases.Take(StepsRecoveryMayMove(journal));
        foreach (UndoStep step in readFirst) await places.ReadAheadAsync(step).ConfigureAwait(false);
        return doorWith(places).Recover();
    }

    /// <summary>Every lease of each step recovery may move now, no doubles: read without the list's lock; a list that cannot be read holds nothing.</summary>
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
            foreach (UndoStepLease lease in UndoStepLease.Of(record.Step, UndoRecovery.RootOf(record.Step, journal)))
            {
                if (!leases.Contains(lease)) leases.Add(lease);
            }
        }
        return leases;
    }
}
