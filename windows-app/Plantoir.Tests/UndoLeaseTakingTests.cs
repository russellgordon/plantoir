using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E2 (the mac's <c>UndoLeaseTaking.move</c>): an Undo or Redo takes its
/// step's lease for as long as it runs, and lets it go however it ends: a
/// move, a refusal, an exception, a lease taken between the menu and the
/// choice or between the judging and the take. The Edit menu is judged again
/// on an event when a hold ends, never on a timer.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoLeaseTakingTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-lease-");

    private readonly List<Process> _children = new();

    public UndoLeaseTakingTests()
    {
        CourseActivity.Reset();
        AssistActivity.Reset();
        WindowServers.Reset();
    }

    public void Dispose()
    {
        UndoLeaseTaking.AfterTheJudging = null;
        UndoLeaseTaking.AfterTheTake = null;
        CourseActivity.Reset();
        AssistActivity.Reset();
        foreach (Process child in _children)
        {
            try { child.Kill(); child.WaitForExit(5000); } catch { }
            child.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public async Task AnUndoHoldsItsSectionWhileItRunsAndLetsItGo()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        var seen = new List<UndoStepLease>();
        void Look() => seen.AddRange(UndoHoldsInThisCopy.Now().Held);
        CourseActivity.UndoHoldsChanged += Look;
        EditUndoChoice choice;
        try { choice = await menu.Choose(true, Shown(menu, folder), trail: null); }
        finally { CourseActivity.UndoHoldsChanged -= Look; }

        Assert.Equal(UndoOutcomeKind.Undone, choice.Outcome.Kind);
        Assert.Contains(new UndoStepLease(folder.Folder, "TST1O", 1), seen);
        AssertFree(folder);
    }

    [Fact]
    public async Task ARefusedMoveLetsItsLeaseGo()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        long seq = menu.Last.Undo.Seq!.Value;
        File.WriteAllText(page, "# Changed by hand\n");

        UndoOutcome outcome = await Task.Run(() => UndoLeaseTaking.Move(folder.List, backward: true, seq));

        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        AssertFree(folder);
    }

    [Fact]
    public async Task AnExceptionInTheMoveLetsItsLeaseGo()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        long seq = menu.Last.Undo.Seq!.Value;
        bool heldWhenItThrew = false;
        UndoLeaseTaking.AfterTheTake = () =>
        {
            heldWhenItThrew = UndoHoldsInThisCopy.Now().Held.Count == 1;
            throw new InvalidOperationException("a test's exception inside the move");
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => UndoLeaseTaking.Move(folder.List, backward: true, seq)));

        Assert.True(heldWhenItThrew);
        AssertFree(folder);
    }

    [Fact]
    public async Task ALeaseTakenBetweenTheMenuAndTheChoiceIsRefusedAndLetGo()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        UndoMenuItem shown = Shown(menu, folder);
        Assert.True(shown.IsEnabled);
        AnotherProgramsLease(folder.Folder, WorkLease.Building);

        EditUndoChoice choice = await menu.Choose(true, shown, trail: null);

        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, choice.Outcome.Kind);
        Assert.True(File.Exists(page));
        AssertFree(folder);
        // Greyed now, the title still naming the step.
        UndoMenuItem after = Shown(menu, folder);
        Assert.False(after.IsEnabled);
        Assert.Equal("Undo Add Section", after.Title);
    }

    [Fact]
    public async Task ALeaseTakenBetweenTheJudgingAndTheTakeIsRefusedAndLetGo()
    {
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();
        long seq = menu.Last.Undo.Seq!.Value;
        IDisposable? deploy = null;
        UndoLeaseTaking.AfterTheJudging = () => deploy = CourseActivity.BeginPublish(folder.Folder, "TST1O", 1);

        UndoOutcome outcome = await Task.Run(() => UndoLeaseTaking.Move(folder.List, backward: true, seq));
        deploy?.Dispose();

        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, outcome.Kind);
        Assert.True(File.Exists(page));
        AssertFree(folder);
    }

    [Fact]
    public async Task ASiblingSectionsDeployLeavesASectionStepFree()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        using IDisposable deploy = CourseActivity.BeginPublish(folder.Folder, "TST1O", 2);
        EditUndoMenu menu = Menu(folder);
        await menu.Refresh();

        EditUndoChoice choice = await menu.Choose(true, Shown(menu, folder), trail: null);

        Assert.Equal(UndoOutcomeKind.Undone, choice.Outcome.Kind);
    }

    [Fact]
    public void TheMenuIsJudgedAgainWhenAPreviewBuildEnds()
    {
        int raised = 0;
        void Count() => Interlocked.Increment(ref raised);
        IDisposable build = CourseActivity.BeginPreviewBuild(Path.Combine(_root, "A"), "TST1O", 1);
        EditMenuUndo.ListGivenBack += Count;
        try { build.Dispose(); }
        finally { EditMenuUndo.ListGivenBack -= Count; }

        Assert.True(raised >= 1);
    }

    [Fact]
    public async Task PlantoirsOwnAssistantWindowHoldsNothingWhileIdle()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        Process server = AnotherProgramsLease(folder.Folder, WorkLease.Assisting);
        using IDisposable registered = WindowServers.Register(server.Id, "TST1O", 1);
        EditUndoMenu menu = Menu(folder);

        await menu.Refresh();
        Assert.True(Shown(menu, folder).IsEnabled);

        AssistActivity.ReportWork(folder.Folder, "TST1O", 1, working: true);
        try
        {
            await menu.Refresh();
            Assert.False(Shown(menu, folder).IsEnabled);
        }
        finally
        {
            AssistActivity.ReportWork(folder.Folder, "TST1O", 1, working: false);
        }

        await menu.Refresh();
        Assert.True(Shown(menu, folder).IsEnabled);
    }

    [Fact]
    public async Task AnOutsideAssistantsLeaseStillGreysTheStep()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        AnotherProgramsLease(folder.Folder, WorkLease.Assisting);
        EditUndoMenu menu = Menu(folder);

        await menu.Refresh();

        Assert.False(Shown(menu, folder).IsEnabled);
    }

    // ---- Helpers ------------------------------------------------------------------------

    private static EditUndoMenu Menu(EditUndoFolder folder) => new(() => folder.Folder, _ => folder.List);

    private static UndoMenuItem Shown(EditUndoMenu menu, EditUndoFolder folder) =>
        menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;

    private static void AssertFree(EditUndoFolder folder)
    {
        Assert.Empty(UndoHoldsInThisCopy.Now().Held);
        string activity = Path.Combine(folder.Folder, "courses", ".internal", "activity");
        Assert.False(File.Exists(Path.Combine(activity, $"TST1O.{WorkLease.Building}.{Environment.ProcessId}.lease")));
    }

    private Process AnotherProgramsLease(string folder, string kind)
    {
        var child = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true })!;
        _children.Add(child);
        string activity = Path.Combine(folder, "courses", ".internal", "activity");
        Directory.CreateDirectory(activity);
        File.WriteAllText(Path.Combine(activity, $"TST1O.{kind}.{child.Id}.lease"), $"{child.Id}\n{child.ProcessName}\n2026-12-17T00:00:00Z\n");
        return child;
    }
}
