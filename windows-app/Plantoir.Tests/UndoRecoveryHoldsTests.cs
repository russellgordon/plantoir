using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E2 (the mac's <c>UndoRecoveryLeases.recoverHolding</c>, u7-10c item
/// 3): recovery at launch, and the recovery an Undo runs first, hold the lease
/// of every step they may move for as long as they run, and let it go after.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRecoveryHoldsTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-recovery-holds-");

    public UndoRecoveryHoldsTests()
    {
        CourseActivity.Reset();
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Folder => Path.Combine(_root, "wf");

    private string ListFolder => Path.Combine(_root, "state", "undo");

    private const string First = "courses/TST1O/Section 1/a.md";

    private const string Second = "courses/TST1O/Section 1/b.md";

    private static byte[] Old(string path) => Encoding.UTF8.GetBytes($"---\ntitle: {Path.GetFileNameWithoutExtension(path)}\npublish: false\n---\nThe lesson.\n");

    private static byte[] New(string path) => Encoding.UTF8.GetBytes($"---\ntitle: {Path.GetFileNameWithoutExtension(path)}\npublish: true\n---\nThe lesson.\n");

    [Fact]
    public void RecoveryAtLaunchHoldsTheLeaseOfTheStepItMoves()
    {
        AGoneProcessStopsAStepHalfWay();
        var app = new UndoForThisProcess(ListFolder, null);
        var seen = new List<UndoStepLease>();
        bool fileSeen = false;
        void Look()
        {
            seen.AddRange(UndoHoldsInThisCopy.Now().Held);
            if (File.Exists(OwnLeaseFile())) fileSeen = true;
        }
        CourseActivity.UndoHoldsChanged += Look;
        UndoRecoveryRun? run;
        try { run = app.RecoverAtLaunch(); }
        finally { CourseActivity.UndoHoldsChanged -= Look; }

        Assert.Equal(UndoRecoveryOutcome.RolledBack, Assert.Single(run!.Settled).Outcome);
        Assert.Contains(new UndoStepLease(Folder, "TST1O", 1), seen);
        Assert.True(fileSeen);
        Assert.Empty(UndoHoldsInThisCopy.Now().Held);
        Assert.False(File.Exists(OwnLeaseFile()));
    }

    [Fact]
    public void ASettledStepHoldsNothing()
    {
        AGoneProcessStopsAStepHalfWay();
        var app = new UndoForThisProcess(ListFolder, null);
        app.RecoverAtLaunch();

        Assert.Empty(UndoRecoveryLeases.StepsRecoveryMayMove(app.Journal));
    }

    // ---- Helpers ------------------------------------------------------------------------

    private string OwnLeaseFile() =>
        Path.Combine(Folder, "courses", ".internal", "activity", $"TST1O.{WorkLease.Building}.{Environment.ProcessId}.lease");

    private string Full(string relative) => UndoDoor.FullPath(Folder, relative);

    private void Write(string relative, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllBytes(Full(relative), bytes);
    }

    /// <summary>A process that is never running: Windows process ids are multiples of four.</summary>
    private static JsonObject AGoneProcess() => new()
    {
        ["host"] = Environment.MachineName, ["pid"] = 4_000_002, ["name"] = "Plantoir", ["started"] = "1.000000",
    };

    /// <summary>A gone process's two-page step of section 1, stopped with its first page swapped in.</summary>
    private void AGoneProcessStopsAStepHalfWay()
    {
        Write(First, Old(First));
        Write(Second, Old(Second));
        var journal = new UndoJournal(ListFolder, TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory());
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == 1 };
        UndoOutcome stopped = new UndoDoor(journal, seams: seams, process: AGoneProcess()).Perform(new UndoStepDraft
        {
            ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = Folder, Course = "TST1O", Section = 1, Holds = "section",
            Changes = [new UndoFileChange(First, Old(First), New(First)), new UndoFileChange(Second, Old(Second), New(Second))],
        });
        Assert.Equal(UndoOutcomeKind.StoppedByATest, stopped.Kind);
    }
}
