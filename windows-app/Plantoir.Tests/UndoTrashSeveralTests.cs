using System.Text;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Several files sent to the Recycle Bin as ONE step (#899 W9c, the Windows
/// copy of the door half of the mac's U5b, <c>UndoDeleteBackupStepTests</c>):
/// one <c>trash</c> op per file sent and one <c>storeHeld</c> op for the union
/// of the pictures, held once before the first call; each file judged as one
/// is; a file left out never stops the rest; a step that cannot be recorded
/// puts every file back; in shadow, a list that cannot take the step sends
/// each file with no record and writes one trail line. Every test goes through
/// a stand-in Recycle Bin folder in the test's own root.
/// </summary>
public sealed class UndoTrashSeveralTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string First = "backups/ICS3U 2026-12-01.zip";
    private const string Second = "backups/ICS3U 2026-12-08.zip";
    private const string Third = "backups/ICS3U 2026-12-15.zip";
    private static readonly byte[] FirstBytes = Encoding.UTF8.GetBytes("PK first backup\n");
    private static readonly byte[] SecondBytes = Encoding.UTF8.GetBytes("PK second backup\n");
    private static readonly byte[] ThirdBytes = Encoding.UTF8.GetBytes("PK third backup, a good deal longer than the other two\n");
    private static readonly string OnePicture = new('a', 64);
    private static readonly string AnotherPicture = new('b', 64);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-trash-several-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
    private readonly UndoProcessMemory _memory = new();
    private readonly HashSet<long> _alive = [Environment.ProcessId];
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private string StoreFolder => UndoDoor.FullPath(Folder, SharedMediaNames.StoreRelativePath);

    // ---- Initializer ---------------------------------------------------------------

    public UndoTrashSeveralTests()
    {
        Write(First, FirstBytes);
        Write(Second, SecondBytes);
        Write(Third, ThirdBytes);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private string Full(string relative) => UndoDoor.FullPath(Folder, relative);

    private string InTheBin(string relative) => Path.Combine(BinFolder, Path.GetFileName(relative));

    private void Write(string relative, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllBytes(Full(relative), bytes);
    }

    private static byte[]? BytesAt(string full) => File.Exists(full) ? File.ReadAllBytes(full) : null;

    private UndoJournal Journal(bool isLive = true, UndoProcessMemory? memory = null) =>
        new(Path.Combine(_root, "undo"), _clock, process => process is not null && _alive.Contains(process.Pid),
            step => UndoJournalChecks.FolderIsReachable(step, _clock), isLive: isLive, memory: memory ?? _memory, readRetry: TimeSpan.Zero);

    private UndoDoor Door(UndoJournal journal, UndoMode mode = UndoMode.Live) => new(journal, mode, trail: line => _trail.Add(line));

    private UndoOpsDraft Draft(IReadOnlySet<string>? pictures = null) => new()
    {
        ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = Folder, Course = "ICS3U", Ops = [],
        PicturesToHold = pictures ?? new HashSet<string>(StringComparer.Ordinal),
    };

    private UndoTrashEachOutcome TrashAll(UndoJournal journal, IUndoRecycleBin bin, UndoMode mode = UndoMode.Live,
                                          IReadOnlySet<string>? pictures = null) =>
        Door(journal, mode).PerformTrashingEach([First, Second, Third], Draft(pictures), bin);

    private static List<string> KindsOf(UndoJournal journal, long seq)
    {
        var kinds = new List<string>();
        foreach (UndoOp op in journal.Read().Folded.Steps[seq].Step.Ops) kinds.Add(op.Kind);
        return kinds;
    }

    private static UndoNotSent OnlyNotSent(UndoTrashEachOutcome outcome)
    {
        Assert.Single(outcome.NotSent);
        return outcome.NotSent[0];
    }

    // ---- Functions: the tests ------------------------------------------------------

    /// <summary>(1) Three files go as ONE step, one trash op each, in the order asked.</summary>
    [Fact]
    public void ThreeFilesGoAsOneStep()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([First, Second, Third], outcome.Sent);
        Assert.Empty(outcome.NotSent);
        Assert.Single(journal.Read().Folded.Steps);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash, UndoOp.Trash], KindsOf(journal, outcome.Outcome.Seq!.Value));
        Assert.Equal(FirstBytes, BytesAt(InTheBin(First)));
        Assert.Equal(ThirdBytes, BytesAt(InTheBin(Third)));
        Assert.False(File.Exists(Full(Second)));
    }

    /// <summary>(2) One call fails: that file is left out with the call's error, unchanged, and the other two still go as one step.</summary>
    [Fact]
    public void OneFailedCallLeavesThatFileOutAndTheRestStillGo()
    {
        UndoJournal journal = Journal();
        var denied = new UnauthorizedAccessException("no permission");
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        bin.FailsFor[Path.GetFileName(Second)] = denied;
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([First, Third], outcome.Sent);
        UndoNotSent left = OnlyNotSent(outcome);
        Assert.Equal(Second, left.Path);
        Assert.Equal(UndoNotSentCase.CallFailed, left.Case);
        Assert.Same(denied, left.Error);
        Assert.Equal(SecondBytes, BytesAt(Full(Second)));
        Assert.Equal([UndoOp.Trash, UndoOp.Trash], KindsOf(journal, outcome.Outcome.Seq!.Value));
        Assert.Equal(3, bin.Asked.Count);
    }

    /// <summary>
    /// (3) Round 15 ruling 1, amended: one of three too big for the drive's
    /// Recycle Bin is never handed to the call; the other two go in one step,
    /// the third is left out as <c>NoRecycleBin</c>, nothing of it changed.
    /// </summary>
    [Fact]
    public void OneOfThreeTooBigLeavesTheOtherTwoInOneStep()
    {
        UndoJournal journal = Journal();
        // Room for the first two together (no file of a step pushes another out, W9d), not the third.
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder) { Limit = FirstBytes.Length + SecondBytes.Length });
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([First, Second], outcome.Sent);
        UndoNotSent left = OnlyNotSent(outcome);
        Assert.Equal(Third, left.Path);
        Assert.Equal(UndoNotSentCase.NoRecycleBin, left.Case);
        Assert.Equal(ThirdBytes, BytesAt(Full(Third)));
        Assert.Equal(2, bin.Asked.Count);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash], KindsOf(journal, outcome.Outcome.Seq!.Value));
    }

    /// <summary>(4) No Recycle Bin (the shell offered only a delete for good) is its own case, never taken for a permission error, and never stops the rest.</summary>
    [Fact]
    public void NoRecycleBinIsToldApartFromAPermissionError()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        bin.FailsFor[Path.GetFileName(First)] = new UndoNoRecycleBinException();
        bin.FailsFor[Path.GetFileName(Second)] = new UnauthorizedAccessException("no permission");
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([Third], outcome.Sent);
        Assert.Equal(2, outcome.NotSent.Count);
        Assert.Equal(First, outcome.NotSent[0].Path);
        Assert.Equal(UndoNotSentCase.NoRecycleBin, outcome.NotSent[0].Case);
        Assert.Null(outcome.NotSent[0].Error);
        Assert.Equal(Second, outcome.NotSent[1].Path);
        Assert.Equal(UndoNotSentCase.CallFailed, outcome.NotSent[1].Case);
        Assert.IsType<UnauthorizedAccessException>(outcome.NotSent[1].Error);
    }

    /// <summary>(5) Each file refused as one is: a folder is not a file Undo can bring back, nothing at a path is no longer at its place; the rest go.</summary>
    [Fact]
    public void EachRefusalHasItsOwnCaseAndTheRestGo()
    {
        File.Delete(Full(Second));
        File.Delete(Full(Third));
        Directory.CreateDirectory(Full(Third));
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([First], outcome.Sent);
        Assert.Equal(2, outcome.NotSent.Count);
        Assert.Equal(UndoNotSentCase.NoLongerAtItsPlace, outcome.NotSent[0].Case);
        Assert.Equal(UndoNotSentCase.NotAFileUndoCanBringBack, outcome.NotSent[1].Case);
        Assert.Single(bin.Asked);
    }

    /// <summary>(6) The pictures are held ONCE, for the union, before the first call: one storeHeld op, after the trash ops.</summary>
    [Fact]
    public void TheHoldIsWrittenOnceForTheUnionBeforeTheFirstCall()
    {
        UndoJournal journal = Journal();
        string holdPath = Path.Combine(StoreFolder, "lists", $"undo-{journal.ComputerId()}-1.json");
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder)) { HoldPath = holdPath };
        var pictures = new HashSet<string>([OnePicture, AnotherPicture], StringComparer.Ordinal);
        UndoTrashEachOutcome outcome = TrashAll(journal, bin, pictures: pictures);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([true, true, true], bin.HoldWasThere);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash, UndoOp.Trash, UndoOp.StoreHeld], KindsOf(journal, 1));
        string hold = File.ReadAllText(holdPath);
        Assert.Contains(OnePicture, hold);
        Assert.Contains(AnotherPicture, hold);
        Assert.Single(Directory.GetFiles(Path.Combine(StoreFolder, "lists"), "undo-*.json"));
    }

    /// <summary>(7) Undo brings every one back, byte for byte, and Redo sends them again.</summary>
    [Fact]
    public void UndoBringsEveryOneBack()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashAll(journal, new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder))).Outcome.Kind);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(FirstBytes, BytesAt(Full(First)));
        Assert.Equal(SecondBytes, BytesAt(Full(Second)));
        Assert.Equal(ThirdBytes, BytesAt(Full(Third)));
        Assert.Equal("redone", Door(journal).Redo().Word);
        Assert.Equal(SecondBytes, BytesAt(InTheBin(Second)));
    }

    /// <summary>(8) One emptied from the Recycle Bin: the Undo is refused whole and puts nothing back.</summary>
    [Fact]
    public void OneEmptiedFromTheRecycleBinRefusesTheUndoWhole()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashAll(journal, new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder))).Outcome.Kind);
        File.Delete(InTheBin(Second));
        Assert.Equal("changedSince", Door(journal).Undo().Word);
        Assert.False(File.Exists(Full(First)));
        Assert.False(File.Exists(Full(Third)));
        Assert.Equal(FirstBytes, BytesAt(InTheBin(First)));
        Assert.Equal(ThirdBytes, BytesAt(InTheBin(Third)));
    }

    /// <summary>
    /// (9) A step whose begin cannot be written (the list's segment made
    /// unwritable after the last call) puts every file it sent back where it
    /// was, records nothing and leaves no hold: could not record the step, each
    /// file left out as <c>CouldNotBeRecorded</c>.
    /// </summary>
    [Fact]
    public void AStepThatCannotBeRecordedPutsEveryFileBack()
    {
        UndoJournal journal = Journal();
        const string Earlier = "backups/ICS3U 2026-11-24.zip";
        Write(Earlier, FirstBytes);
        Assert.Equal(UndoOutcomeKind.Applied,
            Door(journal).PerformTrashingEach([Earlier], Draft(), new UndoStandInRecycleBin(BinFolder)).Outcome.Kind);
        string segment = journal.Segments()[^1].Path;
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder))
        {
            AfterCall = count => { if (count == 3) File.SetAttributes(segment, FileAttributes.ReadOnly); },
        };
        UndoTrashEachOutcome outcome;
        try { outcome = TrashAll(journal, bin, pictures: new HashSet<string>([OnePicture], StringComparer.Ordinal)); }
        finally { File.SetAttributes(segment, FileAttributes.Normal); }
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, outcome.Outcome.Kind);
        Assert.Empty(outcome.Sent);
        Assert.Equal(3, outcome.NotSent.Count);
        foreach (UndoNotSent each in outcome.NotSent) Assert.Equal(UndoNotSentCase.CouldNotBeRecorded, each.Case);
        Assert.Equal(FirstBytes, BytesAt(Full(First)));
        Assert.Equal(SecondBytes, BytesAt(Full(Second)));
        Assert.Equal(ThirdBytes, BytesAt(Full(Third)));
        Assert.False(File.Exists(InTheBin(Second)));
        Assert.Single(journal.Read().Folded.Steps);
        Assert.False(File.Exists(Path.Combine(StoreFolder, "lists", $"undo-{journal.ComputerId()}-2.json")));
    }

    /// <summary>
    /// (10) Shadow, the list busy (another process holds its lock past the
    /// shadow wait): each file is sent with no record, and ONE could-not-record
    /// trail line says the change went ahead.
    /// </summary>
    [Fact]
    public void InShadowABusyListSendsEachWithNoRecordAndOneTrailLine()
    {
        UndoJournal journal = Journal(isLive: false);
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        UndoTrashEachOutcome outcome;
        using (new UndoLockHolder(Journal(isLive: false, memory: new UndoProcessMemory())))
        {
            outcome = TrashAll(journal, bin, UndoMode.Shadow);
        }
        Assert.Equal(UndoOutcomeKind.AppliedWithoutARecord, outcome.Outcome.Kind);
        Assert.Equal([First, Second, Third], outcome.Sent);
        Assert.Equal(FirstBytes, BytesAt(InTheBin(First)));
        Assert.Equal(SecondBytes, BytesAt(InTheBin(Second)));
        Assert.Equal(ThirdBytes, BytesAt(InTheBin(Third)));
        Assert.Empty(journal.Read().Folded.Steps);
        UndoTrailLine line = Assert.Single(_trail);
        Assert.Equal(ActivityTrail.Event.UndoCouldNotRecordAStep, line.Event);
        Assert.Equal(UndoTrail.CouldNotRecordWords("deleteBackup", "the list was busy", UndoUnrecordedChange.WentAhead), line.Words);
    }

    /// <summary>(11) Live, the list busy: refused as could not record, every file left at its path, nothing sent.</summary>
    [Fact]
    public void LiveABusyListSendsNothing()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        UndoTrashEachOutcome outcome;
        using (new UndoLockHolder(Journal(memory: new UndoProcessMemory())))
        {
            outcome = TrashAll(journal, bin);
        }
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, outcome.Outcome.Kind);
        Assert.Empty(bin.Asked);
        Assert.Equal(SecondBytes, BytesAt(Full(Second)));
    }

    /// <summary>(12) The one-file door is this door with one path: the same step, the same answer.</summary>
    [Fact]
    public void TheOneFileDoorIsThisDoorWithOnePath()
    {
        UndoJournal journal = Journal();
        UndoOutcome one = Door(journal).PerformTrashing(First, Draft(), new UndoStandInRecycleBin(BinFolder));
        Assert.Equal(UndoOutcomeKind.Applied, one.Kind);
        Assert.Equal([UndoOp.Trash], KindsOf(journal, one.Seq!.Value));
        var tooSmall = new UndoStandInRecycleBin(BinFolder) { Limit = 1 };
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, Door(journal).PerformTrashing(Second, Draft(), tooSmall).Kind);
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, Door(journal).PerformTrashingEach([Second], Draft(), tooSmall).Outcome.Kind);
    }

    /// <summary>
    /// (13) No file of one step may push another of the same step out of the
    /// Recycle Bin (Win-7's step 0: the shell deletes older items for good to
    /// make room, judging each file alone). The door keeps a running total per
    /// drive of what this step sent: a file that would take it over the
    /// drive's limit is answered NoRecycleBin, never handed to the call, and
    /// the rest go on. The first (16 bytes) and second (17) together are over
    /// 30 bytes; the third (55) is over it alone.
    /// </summary>
    [Fact]
    public void AFileThatWouldPushAnotherOfTheStepOutIsNeverHandedToTheCall()
    {
        UndoJournal journal = Journal();
        const string Fourth = "backups/ICS3U 2026-12-22.zip";
        Write(Fourth, Encoding.UTF8.GetBytes("PK 4\n"));
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder) { Limit = 30 });
        UndoTrashEachOutcome outcome = Door(journal).PerformTrashingEach([First, Second, Third, Fourth], Draft(), bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([First, Fourth], outcome.Sent);
        Assert.Equal([Path.GetFileName(First), Path.GetFileName(Fourth)], bin.Asked);
        Assert.Equal(2, outcome.NotSent.Count);
        Assert.Equal(new UndoNotSent(Second, UndoNotSentCase.NoRecycleBin), outcome.NotSent[0]);
        Assert.Equal(new UndoNotSent(Third, UndoNotSentCase.NoRecycleBin), outcome.NotSent[1]);
        Assert.Equal(SecondBytes, BytesAt(Full(Second)));
        Assert.Equal([UndoOp.Trash, UndoOp.Trash], KindsOf(journal, outcome.Outcome.Seq!.Value));
    }

    /// <summary>
    /// (14) Before the step is recorded every file sent is checked once more
    /// to be in the Recycle Bin: one that is gone from it (pushed out after its
    /// own call) is left out of the step and told as no longer at its place;
    /// the others are the step.
    /// </summary>
    [Fact]
    public void ASentFileGoneFromTheRecycleBinBeforeTheStepIsLeftOutOfIt()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder))
        {
            AfterCall = count => { if (count == 2) File.Delete(InTheBin(First)); },
        };
        UndoTrashEachOutcome outcome = TrashAll(journal, bin);
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Outcome.Kind);
        Assert.Equal([Second, Third], outcome.Sent);
        UndoNotSent first = OnlyNotSent(outcome);
        Assert.Equal(First, first.Path);
        Assert.Equal(UndoNotSentCase.NoLongerAtItsPlace, first.Case);
        Assert.Equal([UndoOp.Trash, UndoOp.Trash], KindsOf(journal, outcome.Outcome.Seq!.Value));
    }

    /// <summary>
    /// (15) Shadow, the hold cannot be written (the store is a file): each
    /// file is sent with no record, ONE trail line says the change went ahead,
    /// and nothing is on the list (Win-9 review, LOW 1).
    /// </summary>
    [Fact]
    public void InShadowAnUnwritableHoldSendsEachWithNoRecord()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoreFolder)!);
        File.WriteAllText(StoreFolder, "not a folder\n");
        UndoJournal journal = Journal(isLive: false);
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder));
        UndoTrashEachOutcome outcome = TrashAll(journal, bin, UndoMode.Shadow, new HashSet<string>([OnePicture], StringComparer.Ordinal));
        Assert.Equal(UndoOutcomeKind.AppliedWithoutARecord, outcome.Outcome.Kind);
        Assert.Equal([First, Second, Third], outcome.Sent);
        Assert.Equal(FirstBytes, BytesAt(InTheBin(First)));
        Assert.Equal(ThirdBytes, BytesAt(InTheBin(Third)));
        Assert.Empty(journal.Read().Folded.Steps);
        UndoTrailLine line = Assert.Single(_trail);
        Assert.Equal(ActivityTrail.Event.UndoCouldNotRecordAStep, line.Event);
        Assert.EndsWith("The change went ahead (the list is not in use yet).", line.Words);
    }

    /// <summary>
    /// (16) Shadow, the begin cannot be written after the last call: every
    /// file is put back, then sent again with no record, with ONE trail line
    /// saying the change went ahead, and no new step (Win-9 review, LOW 1).
    /// </summary>
    [Fact]
    public void InShadowAnUnwritableBeginSendsEachWithNoRecord()
    {
        UndoJournal journal = Journal(isLive: false);
        const string Earlier = "backups/ICS3U 2026-11-24.zip";
        Write(Earlier, FirstBytes);
        Assert.Equal(UndoOutcomeKind.Applied,
            Door(journal, UndoMode.Shadow).PerformTrashingEach([Earlier], Draft(), new UndoStandInRecycleBin(BinFolder)).Outcome.Kind);
        _trail.Clear();
        string segment = journal.Segments()[^1].Path;
        var bin = new UndoBinForSeveral(new UndoStandInRecycleBin(BinFolder))
        {
            AfterCall = count => { if (count == 3) File.SetAttributes(segment, FileAttributes.ReadOnly); },
        };
        UndoTrashEachOutcome outcome;
        try { outcome = TrashAll(journal, bin, UndoMode.Shadow); }
        finally { File.SetAttributes(segment, FileAttributes.Normal); }
        Assert.Equal(UndoOutcomeKind.AppliedWithoutARecord, outcome.Outcome.Kind);
        Assert.Equal([First, Second, Third], outcome.Sent);
        Assert.Equal(FirstBytes, BytesAt(InTheBin(First)));
        Assert.Equal(SecondBytes, BytesAt(InTheBin(Second)));
        Assert.Equal(ThirdBytes, BytesAt(InTheBin(Third)));
        Assert.Single(journal.Read().Folded.Steps);
        UndoTrailLine line = Assert.Single(_trail);
        Assert.Equal(ActivityTrail.Event.UndoCouldNotRecordAStep, line.Event);
        Assert.EndsWith("The change went ahead (the list is not in use yet).", line.Words);
    }
}

/// <summary>
/// The stand-in Recycle Bin for several files: it fails for the file names a
/// test gives, notes whether the hold is on the disk at each call, and runs a
/// test's step after each call (counted from 1).
/// </summary>
internal sealed class UndoBinForSeveral(UndoStandInRecycleBin bin) : IUndoRecycleBin
{
    // ---- Stored properties ---------------------------------------------------------

    internal Dictionary<string, Exception> FailsFor { get; } = new(StringComparer.Ordinal);

    internal string? HoldPath { get; init; }

    internal Action<int>? AfterCall { get; init; }

    internal List<string> Asked { get; } = [];

    internal List<bool> HoldWasThere { get; } = [];

    // ---- Functions -----------------------------------------------------------------

    public long? LimitFor(string fullPath) => bin.LimitFor(fullPath);

    public string Recycle(string fullPath)
    {
        string name = Path.GetFileName(fullPath);
        Asked.Add(name);
        if (HoldPath is not null) HoldWasThere.Add(File.Exists(HoldPath));
        if (FailsFor.TryGetValue(name, out Exception? failure)) throw failure;
        string resulting = bin.Recycle(fullPath);
        AfterCall?.Invoke(Asked.Count);
        return resulting;
    }
}

/// <summary>Holds the list's lock from another process's journal (its own memory) until disposed.</summary>
internal sealed class UndoLockHolder : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly ManualResetEventSlim _taken = new();
    private readonly ManualResetEventSlim _release = new();
    private readonly Thread _thread;

    // ---- Initializer ---------------------------------------------------------------

    internal UndoLockHolder(UndoJournal journal)
    {
        _thread = new Thread(() => journal.WithLock(_ => { _taken.Set(); _release.Wait(); })) { IsBackground = true };
        _thread.Start();
        Assert.True(_taken.Wait(TimeSpan.FromSeconds(30)), "the other holder never got the lock");
    }

    // ---- Functions -----------------------------------------------------------------

    public void Dispose()
    {
        _release.Set();
        _thread.Join();
    }
}
