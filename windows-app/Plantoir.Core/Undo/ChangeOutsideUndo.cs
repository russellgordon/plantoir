using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// An earlier whole-course change of the course stopped part way and still
/// cannot be put back (#1070, piece K): a page another program holds, a folder
/// that cannot be reached. Never "another change is under way", which would
/// tell the teacher to wait for something that is not running. Its message is
/// never shown: the caller says it, naming <see cref="WhatIsInTheWay"/>.
/// </summary>
internal sealed class ChangeOutsideUndoNotPutBackException(UndoRefusal? refusal, string workingFolder, string courseCode)
    : IOException("an earlier change of the course could not be put back")
{
    /// <summary>Why the putting back was refused, when a page refused it.</summary>
    internal UndoRefusal? Refusal { get; } = refusal;

    /// <summary>The page or folder that stopped it, by its full path, or the course's folder when that is not known.</summary>
    internal string WhatIsInTheWay { get; } = refusal?.Path is { Length: > 0 } path
        ? Path.Combine(workingFolder, path.Replace('/', Path.DirectorySeparatorChar))
        : Path.Combine(workingFolder, "courses", courseCode);
}

/// <summary>
/// A change of a whole course made outside Undo (#1070, ruling 231; the mac's
/// <c>ChangeOutsideUndo</c>): every file of it is written or none is, also when
/// Plantoir is killed midway, and no other change of the course runs beside
/// it. It is on no Undo list; its own list is <see cref="OutsideUndoLists"/>'s.
/// </summary>
internal static class ChangeOutsideUndo
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>Another program's work that refuses the change. An assistant's session only open does not.</summary>
    private static readonly string[] KindsThatRefuse = [WorkLease.Building, WorkLease.Publishing, WorkLease.Previewing, WorkLease.Copying];

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// Plans the change with <paramref name="planning"/> and makes it, holding
    /// the course throughout. Never on the UI thread: it reads and writes the
    /// whole course and waits for locks. <paramref name="planning"/> may not
    /// wait for anything that waits for an Undo of the course (a Course
    /// Settings save): it would wait for itself.
    /// </summary>
    /// <param name="lists">This process's lists by default; a test's own in a test.</param>
    /// <exception cref="UndoStepAnotherChangeException">Something else is changing or using the course: no page was read.</exception>
    /// <exception cref="ChangeOutsideUndoNotPutBackException">An earlier change stopped part way and still cannot be put back: no page was read.</exception>
    internal static T Make<T>(string courseCode, string workingFolder, string action, Func<UndoActionStep, T> planning, UndoLists? lists = null)
    {
        lists ??= UndoLists.Current;
        // 1. The claim first, then the questions, then the first page: of two that meet, one sees the other.
        using IDisposable claim = CourseActivity.BeginChangeOutsideUndo(workingFolder, courseCode) ?? throw new UndoStepAnotherChangeException(false);
        if (CourseActivity.SomethingStopsAChangeOutsideUndo(workingFolder, courseCode)
            || AnotherProgramIsAtWork(workingFolder, courseCode)
            || AStepIsInFlight(lists, workingFolder, courseCode))
            throw new UndoStepAnotherChangeException(false);
        // 2. What a killed Plantoir left of an earlier one.
        lists.OutsideUndo.SettleBeforeTheNextChange(workingFolder, courseCode);
        // 3. The plan, and the change.
        var step = new UndoActionStep(UndoStepMaker.OutsideUndo(action), workingFolder, courseCode, section: null, holds: "course", lists: lists);
        T planned = planning(step);
        step.Make();
        return planned;
    }

    /// <summary>
    /// Whether a change would be refused now, as far as is known without
    /// reading the Undo list: what greys the control that asks for one.
    /// Asked again at the press, by <see cref="Make"/>.
    /// </summary>
    internal static bool SomethingElseHasTheCourse(string workingFolder, string courseCode) =>
        CourseActivity.CourseIsChangingOutsideUndo(workingFolder, courseCode)
        || CourseActivity.SomethingStopsAChangeOutsideUndo(workingFolder, courseCode)
        || AnotherProgramIsAtWork(workingFolder, courseCode);

    private static bool AnotherProgramIsAtWork(string workingFolder, string courseCode) =>
        WorkLease.HeldBy(workingFolder, courseCode).Any(kind => KindsThatRefuse.Contains(kind, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a step of the course is part way on the folder's own list; a list that cannot be read now may hold one.</summary>
    private static bool AStepIsInFlight(UndoLists lists, string workingFolder, string courseCode)
    {
        try
        {
            if (lists.ExistingJournalFor(workingFolder) is not { } journal) return false;
            UndoReading reading = journal.Read();
            return !reading.IsFresh || reading.Folded.Steps.Values.Any(
                step => step.IsInFlight && string.Equals(step.Step.Course, courseCode, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }
}
