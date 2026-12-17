using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// A whole-course restore holds the Undo list across its swap and its way
/// back (873-8a, the mac's <c>holdingTheListAcrossTheSwap</c> and the whole
/// course's cases of <c>UndoRestoreSetAsideRestoreTests</c>), over the same
/// working folder and live test list as the section's cases: once the
/// course's files are replaced, every step in flight naming a file in
/// <c>courses/TST1O</c> is set aside in that lock; a way back that put every
/// file back sets nothing aside; a busy list refuses before anything moves.
/// Each was seen to fail with its behaviour taken out
/// (vm-tools/guest/873-8a-mustfail.json).
/// </summary>
public sealed partial class UndoRestoreSetAsideSectionTests
{
    // MARK: - Functions

    private RestoreSwap.Restored RestoreTheWholeCourse(BackupItem backup, RestoreSwap.Hooks? hooks = null) =>
        CourseRestorer.RestoreWholeCourseFrom(backup.FilePath, Code, CoursesDir, hooks ?? RestoreSwap.Hooks.Real, theList: TheList);

    /// <summary>Hooks whose move out or in throws at the given call (1-based), real otherwise; the moves back are real.</summary>
    private static RestoreSwap.Hooks WholeCourseFailingAt(int call, Action? counted = null)
    {
        int count = 0;
        return new RestoreSwap.Hooks((from, to) =>
        {
            count++;
            counted?.Invoke();
            if (count == call) throw new IOException("a test refused move " + count);
            CourseRestorer.MoveEntry(from, to);
        }, CourseRestorer.MoveEntry);
    }

    private string RestoringFolder => Path.Combine(CoursesDir, ".internal", RestoreSwap.RestoringName);

    [Fact]
    public void AWholeCourseRestoreClosesAStepWhollyInsideTheCourse()
    {
        BackupItem backup = BackUpHoldingTheNewPages();
        long seq = StopAStep([DayOne, DayTwo], stopBefore: 1);
        int before = LinesOnDisk;

        RestoreTheWholeCourse(backup);

        JsonObject closing = Assert.Single(LinesAfter(before));
        Assert.Equal("interrupted", (string?)closing["event"]);
        Assert.Equal(UndoRestoreSetAside.Reason, (string?)closing["reason"]);
        UndoFoldedStep step = _scribe.Fold().Steps[seq];
        Assert.Equal(UndoStepState.Interrupted, step.State);
        Assert.False(step.IsOnTheList);
    }

    [Fact]
    public void AWholeCourseRestoreSetsAsideOnlyTheCoursesFilesOfAStepAcrossTwoCourses()
    {
        BackupItem backup = BackUpHoldingTheNewPages();
        long seq = StopAStep([DayOne, OtherOne], stopBefore: 1);
        int before = LinesOnDisk;

        RestoreTheWholeCourse(backup);

        JsonObject line = Assert.Single(LinesAfter(before));
        Assert.Equal("filesReplacedByARestore", (string?)line["event"]);
        Assert.Equal([DayOne], Strings(line["paths"]));
        UndoFoldedStep step = _scribe.Fold().Steps[seq];
        Assert.Equal(UndoStepState.Begun, step.State);
        Assert.Equal([DayOne], step.SetAsidePaths);
    }

    /// <summary>Green before this piece and after it: a way back that put every file back has replaced nothing.</summary>
    [Fact]
    public void AWholeCourseRestoreWhoseWayBackPutEveryFileBackSetsNothingAside()
    {
        BackupItem backup = BackUpHoldingTheNewPages();
        long seq = StopAStep([DayOne, DayTwo], stopBefore: 1);
        int before = LinesOnDisk;

        Assert.Throws<CourseRestorer.RestoreException>(() => RestoreTheWholeCourse(backup, WholeCourseFailingAt(2)));

        Assert.Empty(LinesAfter(before));
        UndoFoldedStep step = _scribe.Fold().Steps[seq];
        Assert.Equal(UndoStepState.Begun, step.State);
        Assert.Empty(step.SetAsidePaths);
    }

    [Fact]
    public void AWholeCourseRestoreNeverTouchesAnotherCoursesStep()
    {
        BackupItem backup = BackUpHoldingTheNewPages();
        long inside = StopAStep([DayOne, DayTwo], stopBefore: 1);
        // Written as its begin line alone, after the door's own recovery has run, so it is still in flight.
        long other = _scribe.Fold().NextSeq;
        _scribe.Append(_scribe.BeginLine(other, _scribe.OpsFor(OtherOne, Old(OtherOne), New(OtherOne)), "A", pid: UndoScribe.AProcessThatIsGone));

        RestoreTheWholeCourse(backup);

        Assert.Equal(UndoStepState.Interrupted, _scribe.Fold().Steps[inside].State);
        UndoFoldedStep step = _scribe.Fold().Steps[other];
        Assert.Equal(UndoStepState.Begun, step.State);
        Assert.Empty(step.SetAsidePaths);
    }

    [Fact]
    public void AWholeCourseRestoreRefusesABusyListBeforeAnythingMoves()
    {
        BackupItem backup = BackUpHoldingTheNewPages();
        var courseBefore = SectionSwapFixture.Snapshot(CourseDir);
        int moves = 0;
        CourseRestorer.RestoreException? refused = null;

        AnotherProcessesList().WithLock(_ =>
        {
            refused = Assert.Throws<CourseRestorer.RestoreException>(
                () => RestoreTheWholeCourse(backup, WholeCourseFailingAt(int.MaxValue, () => moves++)));
        });

        Assert.NotNull(refused);
        // #899 Win-36 (Round 15 rulings 2 and 3): restoreCourse in two paragraphs, and ruling 3's trail line in place of "a file could not be moved".
        Assert.Equal(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse(Code, listIsBusy: true)), refused!.Message);
        Assert.Contains(RefusedForAnotherChange.RestoreCourseTrailLine(Code, listIsBusy: true), File.ReadAllText(_trailPath), StringComparison.Ordinal);
        Assert.Equal(0, moves);
        Assert.Equal(courseBefore, SectionSwapFixture.Snapshot(CourseDir));
        Assert.True(!Directory.Exists(RestoringFolder) || Directory.GetFileSystemEntries(RestoringFolder).Length == 0,
            "the staging folder was left");
    }

    /// <summary>
    /// Review 3b LOW 1 (873-9a): a restore refused for a busy Undo list moved
    /// nothing, so its trail line says "it could not finish" (as 7c notes a
    /// failure before anything moved), never that a file could not be moved.
    /// </summary>
    [Fact]
    public void AWholeCourseRestoreRefusedForABusyListWritesItCouldNotFinish()
    {
        BackupItem backup = BackUpHoldingTheNewPages();

        AnotherProcessesList().WithLock(_ =>
        {
            Assert.Throws<CourseRestorer.RestoreException>(() => RestoreTheWholeCourse(backup));
        });

        var lines = File.Exists(_trailPath) ? File.ReadAllLines(_trailPath) : [];
        Assert.DoesNotContain(lines, line => line.Contains("a file could not be moved", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("did not go ahead, and the course was left as it was", StringComparison.Ordinal)
                                       && line.EndsWith(": it could not finish", StringComparison.Ordinal));
    }
}
