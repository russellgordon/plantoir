using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1127: a step with no course that takes out several courses holds every one
/// of them, all or none, while it is undone, redone or recovered, and an Undo
/// of it locks again every reference course it brings back before it lets them
/// go. Real folders on disk, the step made through the door.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoStepHoldsEveryCourseTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "TST3O";

    private const string Second = "TST4O";

    /// <summary>A course the step has nothing to do with.</summary>
    private const string Kept = "TST5O";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-every-course-");

    private readonly List<UndoTrailLine> _trail = new();

    private readonly Func<System.Security.Principal.SecurityIdentifier> _account = ReferenceLock.Account;

    // ---- Computed properties ---------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");

    private string ListFolder => Path.Combine(_root, "state", "undo");

    private static bool NothingIsHeld => CourseActivity.UndoHoldsNow(null).Count == 0;

    // ---- Initializer ---------------------------------------------------------------

    public UndoStepHoldsEveryCourseTests()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        Directory.CreateDirectory(Path.Combine(Folder, "courses"));
    }

    public void Dispose()
    {
        UndoLeaseTaking.AfterTheJudging = null;
        UndoLeaseTaking.AfterTheTake = null;
        ReferenceLock.Account = _account;
        CourseActivity.Reset();
        AssistActivity.Reset();
        try { ReferenceLock.Unlock(Path.Combine(Folder, "courses")); } catch { }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- The tests -------------------------------------------------------------------

    [Fact]
    public void OneUndoAndOneRedoMoveBothCoursesHoldingBoth()
    {
        long seq = RemoveBoth();
        Assert.Null(ScheduledRun.ReadCourse(Folder, First));
        Assert.Null(ScheduledRun.ReadCourse(Folder, Second));

        (UndoOutcome undone, bool heldForTheUndo) = Watching(() => UndoLeaseTaking.Move(List(), backward: true, seq));
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.True(heldForTheUndo, "both courses were not held at once while the Undo ran");
        // Read again from the disk, as a window reading the folder does.
        Assert.Equal(First, ScheduledRun.ReadCourse(Folder, First)!.Code);
        Assert.Equal(Second, ScheduledRun.ReadCourse(Folder, Second)!.Code);
        AssertBothAreBack();
        AssertBothAreFree();

        (UndoOutcome redone, bool heldForTheRedo) = Watching(() => UndoLeaseTaking.Move(List(), backward: false, seq));
        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.True(heldForTheRedo, "both courses were not held at once while the Redo ran");
        AssertBothAreGone();
        AssertBothAreFree();
        Assert.True(UndoRemovalOfCourses.IsWhole(Folder, Kept));
    }

    [Theory]
    [InlineData(First)]
    [InlineData(Second)]
    public void OneCourseHeldLetsNeitherMoveAndNeitherIsKept(string held)
    {
        long seq = RemoveBoth();
        Assert.Equal(UndoOutcomeKind.Undone, UndoLeaseTaking.Move(List(), backward: true, seq).Kind);
        IDisposable? deploy = null;
        UndoLeaseTaking.AfterTheJudging = () => deploy = CourseActivity.BeginPublish(Folder, held, 1);
        UndoOutcome outcome;
        try
        {
            outcome = UndoLeaseTaking.Move(List(), backward: false, seq);
            Assert.False(CourseActivity.CourseIsBeingUndone(Folder, First));
            Assert.False(CourseActivity.CourseIsBeingUndone(Folder, Second));
        }
        finally
        {
            deploy?.Dispose();
        }

        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, outcome.Kind);
        AssertBothAreBack();
        AssertBothAreFree();
    }

    [Fact]
    public void AnExceptionWhileBothAreHeldLetsBothGo()
    {
        long seq = RemoveBoth();
        UndoLeaseTaking.AfterTheTake = () => throw new InvalidOperationException("inside the hold");

        Assert.Throws<InvalidOperationException>(() => UndoLeaseTaking.Move(List(), backward: true, seq));

        AssertBothAreFree();
        AssertBothAreGone();
    }

    /// <summary>What hears that a course is held throws at the first one, or at the second with the first already held.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnExceptionPartWayThroughTheTakingLetsGoWhatWasTaken(int at)
    {
        long seq = RemoveBoth();
        int heard = 0;
        void Throwing()
        {
            heard++;
            if (heard == at) throw new InvalidOperationException("part way through the taking");
        }
        CourseActivity.UndoHoldsChanged += Throwing;
        try { Assert.Throws<InvalidOperationException>(() => UndoLeaseTaking.Move(List(), backward: true, seq)); }
        finally { CourseActivity.UndoHoldsChanged -= Throwing; }

        AssertBothAreFree();
        AssertBothAreGone();
    }

    [Fact]
    public void KilledBetweenTheTwoCoursesTheNextLaunchPutsBothBackHoldingBoth()
    {
        WriteTheCourses();
        Assert.Equal(UndoOutcomeKind.StoppedByATest, ADoorKilledBetweenTheTwo().Perform(UndoRemovalOfCourses.Draft(Folder, First, Second)).Kind);
        Assert.True(UndoRemovalOfCourses.IsGone(Folder, First));
        Assert.True(UndoRemovalOfCourses.IsWhole(Folder, Second));

        UndoForThisProcess app = List();
        (UndoRecoveryRun? run, bool held) = Watching(() => app.RecoverAtLaunch());

        Assert.Equal(UndoRecoveryOutcome.NothingTookEffect, Assert.Single(run!.Settled).Outcome);
        Assert.True(held, "both courses were not held at once while the recovery ran");
        AssertBothAreBack();
        AssertBothAreFree();
        Assert.Null(app.Journal.Offer(app.Journal.Read().Folded).Head);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUndoOrRedoKilledBetweenTheTwoCoursesIsPutBackWholeHoldingBoth(bool backward)
    {
        long seq = RemoveBoth();
        if (!backward) Assert.Equal(UndoOutcomeKind.Undone, List().Door().Undo().Kind);
        UndoDoor killed = ADoorKilledBetweenTheTwo();
        Assert.Equal(UndoOutcomeKind.StoppedByATest, (backward ? killed.Undo() : killed.Redo()).Kind);

        UndoForThisProcess app = List();
        (_, bool held) = Watching(() => app.RecoverAtLaunch());

        Assert.True(held, "both courses were not held at once while the recovery ran");
        if (backward) AssertBothAreGone();
        else AssertBothAreBack();
        AssertBothAreFree();
        // The same step is offered again, the same way.
        UndoOutcome again = UndoLeaseTaking.Move(app, backward, seq);
        Assert.Equal(backward ? UndoOutcomeKind.Undone : UndoOutcomeKind.Redone, again.Kind);
    }

    [Fact]
    public void AnUndoLocksEveryReferenceCourseItBringsBackBeforeLettingThemGo()
    {
        long seq = RemoveBoth(keptForReference: true);
        bool unlockedOnceFree = false;
        void Look()
        {
            if (NothingIsHeld && !(IsLocked(First) && IsLocked(Second))) unlockedOnceFree = true;
        }
        CourseActivity.UndoHoldsChanged += Look;
        try { Assert.Equal(UndoOutcomeKind.Undone, UndoLeaseTaking.Move(List(), backward: true, seq).Kind); }
        finally { CourseActivity.UndoHoldsChanged -= Look; }

        Assert.True(IsLocked(First), First + " came back unlocked");
        Assert.True(IsLocked(Second), Second + " came back unlocked");
        Assert.False(unlockedOnceFree, "a course was let go before it was locked");
        Assert.Equal(2, _trail.Count(line => line.Event == ActivityTrail.Event.ReferenceCoursePagesLockedAgain));
        AssertBothAreBack(keptForReference: true);

        // Locked, both still go again.
        Assert.Equal(UndoOutcomeKind.Redone, UndoLeaseTaking.Move(List(), backward: false, seq).Kind);
        AssertBothAreGone();
    }

    [Fact]
    public void ACourseNotKeptForReferenceComesBackUnlocked()
    {
        long seq = RemoveBoth();

        Assert.Equal(UndoOutcomeKind.Undone, UndoLeaseTaking.Move(List(), backward: true, seq).Kind);

        Assert.False(IsLocked(First));
        Assert.False(IsLocked(Second));
        Assert.DoesNotContain(_trail, line => line.Event == ActivityTrail.Event.ReferenceCoursePagesLockedAgain);
    }

    [Fact]
    public void ALockThatFailsIsATrailLineAndTheUndoStands()
    {
        long seq = RemoveBoth(keptForReference: true);
        UndoLeaseTaking.AfterTheTake = () => ReferenceLock.Account = () => throw new IOException("no account just now");

        UndoOutcome outcome = UndoLeaseTaking.Move(List(), backward: true, seq);

        ReferenceLock.Account = _account;
        Assert.Equal(UndoOutcomeKind.Undone, outcome.Kind);
        AssertBothAreBack(keptForReference: true);
        AssertBothAreFree();
        Assert.Equal(2, _trail.Count(line => line.Event == ActivityTrail.Event.ReferenceCoursePagesLockedAgain));
    }

    // ---- Helpers ------------------------------------------------------------------------

    /// <summary>The app opened again on the same list.</summary>
    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    private void WriteTheCourses(bool keptForReference = false)
    {
        UndoRemovalOfCourses.WriteCourse(Folder, First, keptForReference);
        UndoRemovalOfCourses.WriteCourse(Folder, Second, keptForReference);
        UndoRemovalOfCourses.WriteCourse(Folder, Kept);
    }

    /// <summary>Both courses taken out by one step, whose number is answered.</summary>
    private long RemoveBoth(bool keptForReference = false)
    {
        WriteTheCourses(keptForReference);
        UndoForThisProcess list = List();
        Assert.Equal(UndoOutcomeKind.Applied, list.Door().Perform(UndoRemovalOfCourses.Draft(Folder, First, Second)).Kind);
        AssertBothAreGone();
        return list.Journal.Offer(list.Journal.Read().Folded).Head!.Seq;
    }

    /// <summary>What <paramref name="work"/> answered, and whether both courses were seen held at once, here and in their lease files.</summary>
    private (T Answer, bool BothWereHeld) Watching<T>(Func<T> work)
    {
        bool both = false;
        void Look()
        {
            if (CourseActivity.CourseIsBeingUndone(Folder, First) && CourseActivity.CourseIsBeingUndone(Folder, Second)
                && File.Exists(LeaseFile(First)) && File.Exists(LeaseFile(Second))) both = true;
        }
        CourseActivity.UndoHoldsChanged += Look;
        try { return (work(), both); }
        finally { CourseActivity.UndoHoldsChanged -= Look; }
    }

    private string LeaseFile(string code) =>
        Path.Combine(Folder, "courses", ".internal", "activity", $"{code}.{WorkLease.Building}.{Environment.ProcessId}.lease");

    private bool IsLocked(string code)
    {
        string page = UndoRemovalOfCourses.Page(Folder, code);
        return File.Exists(page) && ReferenceLock.IsLocked(page);
    }

    private void AssertBothAreBack(bool keptForReference = false)
    {
        Assert.True(UndoRemovalOfCourses.IsWhole(Folder, First, keptForReference), First + " is not back as it was");
        Assert.True(UndoRemovalOfCourses.IsWhole(Folder, Second, keptForReference), Second + " is not back as it was");
    }

    private void AssertBothAreGone()
    {
        Assert.True(UndoRemovalOfCourses.IsGone(Folder, First), First + " is still there");
        Assert.True(UndoRemovalOfCourses.IsGone(Folder, Second), Second + " is still there");
    }

    private void AssertBothAreFree()
    {
        Assert.True(NothingIsHeld, "a course is still held");
        Assert.False(File.Exists(LeaseFile(First)), "the lease file of " + First + " was left");
        Assert.False(File.Exists(LeaseFile(Second)), "the lease file of " + Second + " was left");
    }

    /// <summary>A door of a process that is gone, which stops before the second course is moved.</summary>
    private UndoDoor ADoorKilledBetweenTheTwo()
    {
        var journal = new UndoJournal(ListFolder, TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory());
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == 1 };
        return new UndoDoor(journal, seams: seams, process: AGoneProcess());
    }

    private static JsonObject AGoneProcess() => new()
    {
        ["host"] = Environment.MachineName, ["pid"] = 4_000_002, ["name"] = "Plantoir", ["started"] = "1.000000",
    };
}
