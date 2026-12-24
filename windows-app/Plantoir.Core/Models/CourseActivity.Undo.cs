using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// #949 E2 (the mac's u7-12 <c>beginUndoMove</c> and u7-12b): what this copy
/// is doing that holds a step's section for an Undo, and the Undo's own hold.
/// </summary>
public static partial class CourseActivity
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>An Undo or Redo of this copy under way: its step's lease, and the build lease file other programs read.</summary>
    private sealed class UndoMoveRecord(UndoStepLease lease, Assist.WorkLease.Held? file)
    {
        internal UndoStepLease Lease { get; } = lease;
        internal Assist.WorkLease.Held? File { get; } = file;
    }

    private static readonly List<UndoMoveRecord> _undoMoves = new();

    /// <summary>A copy of a course being zipped into a backup by this copy (the mac's <c>activeCopies</c>).</summary>
    private static readonly List<PublishRecord> _copies = new();

    /// <summary>A Rename Unit Word of a course under way in this copy (the mac's <c>activeUnitWordRenames</c>, M2).</summary>
    private static readonly List<PublishRecord> _unitWordRenames = new();

    /// <summary>
    /// Raised, outside every gate, when something that holds a step for an
    /// Undo begins or ends and no other event of this class says so: a
    /// preview build, a copy into a backup, a Rename Unit Word, an Undo or
    /// Redo of this copy. The Edit menu is judged again on it, never on a
    /// timer. Static: a subscriber lets go on close.
    /// </summary>
    public static event Action? UndoHoldsChanged;

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// An Undo or Redo begins holding its step's lease (the mac's
    /// <c>beginUndoMove</c>): recorded here for this copy's own questions,
    /// and written as a build lease for other programs, naming the step's
    /// section when it has one (#868). End it with
    /// <see cref="EndUndoMove"/> on every exit. One that throws holds nothing.
    /// </summary>
    internal static void BeginUndoMove(UndoStepLease lease)
    {
        Assist.WorkLease.Held? file = null;
        try
        {
            file = Assist.WorkLease.Take(lease.FolderPath, lease.CourseCode, Assist.WorkLease.Building, (int?)lease.Section);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Another program is not told; this copy still holds it.
            file = null;
        }
        var record = new UndoMoveRecord(lease, file);
        lock (_gate) _undoMoves.Add(record);
        try
        {
            UndoHoldsChanged?.Invoke();
        }
        catch
        {
            lock (_gate) _undoMoves.Remove(record);
            file?.Dispose();
            throw;
        }
    }

    /// <summary>The Undo's lease let go (one record of it; a second end of one begin finds nothing).</summary>
    internal static void EndUndoMove(UndoStepLease lease)
    {
        UndoMoveRecord? ended = null;
        lock (_gate)
        {
            foreach (UndoMoveRecord record in _undoMoves)
            {
                if (record.Lease == lease)
                {
                    ended = record;
                    break;
                }
            }
            if (ended is not null) _undoMoves.Remove(ended);
        }
        if (ended is null) return;
        ended.File?.Dispose();
        UndoHoldsChanged?.Invoke();
    }

    /// <summary>A copy of the course into a backup, for as long as the zip is written; dispose on every exit.</summary>
    public static IDisposable BeginCopy(string folderPath, string courseCode)
    {
        var record = new PublishRecord(folderPath, courseCode, 0);
        // The one lock of every removal of a backup is outside: a course being
        // copied holds its backups (#1145, BackupHolds).
        lock (BackupHolds.Gate)
        {
            lock (_gate) _copies.Add(record);
        }
        UndoHoldsChanged?.Invoke();
        return new Token(() =>
        {
            bool ended;
            lock (_gate) ended = _copies.Remove(record);
            if (ended) UndoHoldsChanged?.Invoke();
        });
    }

    /// <summary>
    /// A Rename Unit Word of the course, for its whole run; dispose on every
    /// exit. It is a LONG change of the course (#949 E7, the mac's u7-19b and
    /// u7-19c): every window greys what a Rename folder greys, told by
    /// <see cref="FolderRenameChanged"/>, and the claim writes this copy's
    /// build lease for the course, so another program on this computer (an
    /// outside assistant's server, another copy) holds back as for a build.
    /// </summary>
    public static IDisposable BeginUnitWordRename(string folderPath, string courseCode)
    {
        var record = new PublishRecord(folderPath, courseCode, 0);
        Assist.WorkLease.Held lease = Assist.WorkLease.Take(folderPath, courseCode, Assist.WorkLease.Building);
        lock (_gate) _unitWordRenames.Add(record);
        UndoHoldsChanged?.Invoke();
        FolderRenameChanged?.Invoke();
        return new Token(() =>
        {
            bool ended;
            lock (_gate) ended = _unitWordRenames.Remove(record);
            lease.Dispose();
            if (!ended) return;
            UndoHoldsChanged?.Invoke();
            FolderRenameChanged?.Invoke();
        });
    }

    /// <summary>True while a Rename Unit Word of the course is under way, in any window (the mac's <c>courseIsRenamingItsUnitWord</c>).</summary>
    public static bool CourseIsRenamingItsUnitWord(string folderPath, string courseCode)
    {
        lock (_gate)
        {
            foreach (PublishRecord rename in _unitWordRenames)
            {
                if (rename.CourseCode == courseCode && WorkingFolder.IsTheSame(rename.FolderPath, folderPath)) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Every piece of this copy's work that holds a step for an Undo now, as
    /// the lease it stands in the way of (the mac's <c>UndoHoldsInThisCopy.now</c>):
    /// a preview being built, a deploy, a whole-course restore, a copy into a
    /// backup, a Rename Course or Rename folder, a Rename Unit Word, and each
    /// Undo or Redo (but each of <paramref name="excluding"/>, once). A preview only
    /// up holds nothing (#899 M4, Round 26). The in-app assistant at work is
    /// <see cref="Assist.AssistActivity"/>'s, added by the caller.
    /// </summary>
    internal static List<UndoStepLease> UndoHoldsNow(IReadOnlyList<UndoStepLease>? excluding)
    {
        var held = new List<UndoStepLease>();
        lock (_gate)
        {
            foreach (PublishRecord build in _previewBuilds) held.Add(UndoStepLease.ForWork(build.FolderPath, build.CourseCode, build.SectionNumber));
            foreach (PublishRecord publish in _publishes) held.Add(UndoStepLease.ForWork(publish.FolderPath, publish.CourseCode, publish.SectionNumber));
            foreach (PublishRecord restore in _restores) held.Add(UndoStepLease.ForWork(restore.FolderPath, restore.CourseCode, 0));
            foreach (PublishRecord copy in _copies) held.Add(UndoStepLease.ForWork(copy.FolderPath, copy.CourseCode, 0));
            // A Rename Course holds a claim under each code, old and new; a Rename folder one for its course.
            foreach (FolderRenameClaim rename in _folderRenames) held.Add(UndoStepLease.ForWork(rename.FolderPath, rename.CourseCode, 0));
            foreach (PublishRecord rename in _unitWordRenames) held.Add(UndoStepLease.ForWork(rename.FolderPath, rename.CourseCode, 0));
            var toLeaveOut = new List<UndoStepLease>();
            if (excluding is not null) toLeaveOut.AddRange(excluding);
            foreach (UndoMoveRecord move in _undoMoves)
            {
                if (toLeaveOut.Remove(move.Lease)) continue;
                held.Add(move.Lease);
            }
        }
        return held;
    }

    /// <summary>
    /// #949 E2b (the mac's u7-12b <c>sectionIsBeingUndone</c>): true while an
    /// Undo or Redo of this copy is moving <paramref name="section"/> of the
    /// course (null or 0: any part of it; a course-wide move meets every
    /// section). Every window on the folder asks it; what asks it is greyed
    /// with no sentence, and redrawn on <see cref="UndoHoldsChanged"/>.
    /// </summary>
    public static bool SectionIsBeingUndone(string folderPath, string courseCode, int? section)
    {
        long? asked = null;
        if (section is > 0) asked = section;
        lock (_gate)
        {
            foreach (UndoMoveRecord move in _undoMoves)
            {
                if (move.Lease.Meets(folderPath, courseCode, asked)) return true;
            }
        }
        return false;
    }

    /// <summary>True while an Undo or Redo of this copy is moving any part of the course (the mac's <c>courseIsBeingUndone</c>).</summary>
    public static bool CourseIsBeingUndone(string folderPath, string courseCode) =>
        SectionIsBeingUndone(folderPath, courseCode, null);

    /// <summary>
    /// Null when no rename, restore or Undo is changing the course; else a
    /// task that ends when none is (#986, the mac's
    /// <c>settingsWaitForAnotherAction</c>: a finished change in Course
    /// Settings waits for it). It follows the two notices those raise, never
    /// a timed look, and lets go of them when it ends.
    /// </summary>
    public static Task? UntilNothingElseChangesTheCourse(string folderPath, string courseCode)
    {
        bool isBeingChanged() => LongChangeIsUnderWay(folderPath, courseCode) || CourseIsBeingUndone(folderPath, courseCode);
        if (!isBeingChanged()) return null;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void look()
        {
            if (isBeingChanged()) return;
            ended.TrySetResult();
            FolderRenameChanged -= look;
            UndoHoldsChanged -= look;
        }
        FolderRenameChanged += look;
        UndoHoldsChanged += look;
        look();   // it may have ended before the notices were followed
        return ended.Task;
    }

    /// <summary>Every Undo hold forgotten and its lease file let go, for tests.</summary>
    private static void ResetTheUndoHolds()
    {
        var files = new List<Assist.WorkLease.Held>();
        lock (_gate)
        {
            foreach (UndoMoveRecord move in _undoMoves)
            {
                if (move.File is not null) files.Add(move.File);
            }
            _undoMoves.Clear();
            _copies.Clear();
            _unitWordRenames.Clear();
        }
        foreach (Assist.WorkLease.Held file in files) file.Dispose();
    }
}
