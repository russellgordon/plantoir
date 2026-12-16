using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// A step that holds pictures of the 785 store (#899 W9b, the Windows copy of
/// the mac's U5d, ruling 1 of 2026-12-11; <c>file-formats.json</c> →
/// <c>undoJournal.opKinds.storeHeld</c>): the hold is written inside the
/// step's begin, before the step changes anything, and released only when the
/// prune deletes the step's own content; a hold that cannot be written refuses
/// the step with nothing changed; every path that records no step removes the
/// hold it wrote. The mac's <c>UndoStoreHoldTests</c>, test for test. Every
/// test uses a scratch working folder of its own and a stand-in Recycle Bin.
/// </summary>
public sealed class UndoStoreHoldTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    internal const string PagePath = "courses/TST1O/section1/Day 1.md";
    internal const string MovedPath = "courses/TST1O/section1/Archive/Day 1.md";
    internal static readonly string HeldChecksum = new('a', 64);
    private static readonly byte[] PageBytes = Encoding.UTF8.GetBytes("page\n");

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-hold-");
    private readonly UndoTestClock _clock = new(DateTimeOffset.UtcNow);
    private readonly UndoProcessMemory _memory = new();
    private readonly HashSet<long> _alive = [Environment.ProcessId];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private string Page => UndoDoor.FullPath(Folder, PagePath);
    private string Moved => UndoDoor.FullPath(Folder, MovedPath);
    private string Trashed => Path.Combine(BinFolder, Path.GetFileName(Page));
    private string StoreFolder => UndoDoor.FullPath(Folder, SharedMediaNames.StoreRelativePath);
    private bool PageIsInTheBin => File.Exists(Trashed);

    // ---- Initializer ---------------------------------------------------------------

    public UndoStoreHoldTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Page)!);
        File.WriteAllBytes(Page, PageBytes);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private UndoJournal Journal(bool isLive = true) =>
        new(Path.Combine(_root, "undo"), _clock, process => process is not null && _alive.Contains(process.Pid),
            step => UndoJournalChecks.FolderIsReachable(step, _clock), isLive: isLive, memory: _memory, readRetry: TimeSpan.Zero);

    private static UndoDoor Door(UndoJournal journal, bool stopAfterTheBegin = false) =>
        stopAfterTheBegin
            ? new UndoDoor(journal, UndoMode.Live, seams: new UndoSeams { StopsHere = (point, _) => point == "afterBegin" })
            : new UndoDoor(journal, UndoMode.Live);

    private UndoOpsDraft Draft(JsonArray ops, IReadOnlySet<string> pictures) => new()
    {
        ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = Folder, Course = "TST1O", Ops = ops,
        PicturesToHold = pictures,
    };

    private static HashSet<string> Holding(params string[] checksums) => new(checksums, StringComparer.Ordinal);

    /// <summary>One step moving the page between its two places, holding <paramref name="pictures"/>.</summary>
    private UndoOutcome MoveThePage(UndoJournal journal, IReadOnlySet<string> pictures, bool stopAfterTheBegin = false)
    {
        string from = PagePath;
        string to = MovedPath;
        if (!File.Exists(Page))
        {
            from = MovedPath;
            to = PagePath;
        }
        var op = new JsonObject { ["kind"] = UndoOp.Move, ["from"] = from, ["to"] = to, ["sha"] = UndoCheck.Sha(PageBytes) };
        return Door(journal, stopAfterTheBegin).Perform(Draft(new JsonArray(op), pictures));
    }

    /// <summary>One step sending the page to the stand-in Recycle Bin through the trash door (W9a), holding <paramref name="pictures"/>.</summary>
    private UndoOutcome TrashThePage(UndoJournal journal, IReadOnlySet<string> pictures, IUndoRecycleBin? bin = null) =>
        Door(journal).PerformTrashing(PagePath, Draft([], pictures), bin ?? new UndoStandInRecycleBin(BinFolder));

    /// <summary>The hold's list for step <paramref name="seq"/> of this list's computer.</summary>
    private string HoldPath(UndoJournal journal, long seq) =>
        Path.Combine(StoreFolder, "lists", $"undo-{journal.ComputerId()}-{seq}.json");

    /// <summary>A file where the store's folder would be: the store cannot be written.</summary>
    private void MakeTheStoreUnwritable()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoreFolder)!);
        File.WriteAllText(StoreFolder, "not a folder\n");
    }

    /// <summary>The <c>storeHeld</c> ops step <paramref name="seq"/> carries.</summary>
    private static List<UndoOp> StoreHeldOps(UndoJournal journal, long seq)
    {
        var result = new List<UndoOp>();
        if (!journal.Read().Folded.Steps.TryGetValue(seq, out UndoFoldedStep? step)) return result;
        foreach (UndoOp op in step.Step.Ops)
        {
            if (op.Kind == UndoOp.StoreHeld) result.Add(op);
        }
        return result;
    }

    private static bool NothingToUndo(UndoJournal journal) => Door(journal).Undo().Kind == UndoOutcomeKind.NothingToUndo;

    // ---- Functions: the tests ------------------------------------------------------

    /// <summary>(1) The hold names the pictures and is on the disk before the first change; the step records one storeHeld op naming it.</summary>
    [Fact]
    public void TheHoldIsWrittenBeforeTheFirstSwap()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.StoppedByATest, MoveThePage(journal, Holding(HeldChecksum), stopAfterTheBegin: true).Kind);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.Contains(HeldChecksum, File.ReadAllText(HoldPath(journal, 1)));
        List<UndoOp> ops = StoreHeldOps(journal, 1);
        Assert.Single(ops);
        Assert.True(ops[0].Readable);
        Assert.Equal("courses/_backups/.shared-media", ops[0].Store);
        Assert.Equal(Path.GetFileName(HoldPath(journal, 1)), ops[0].ListName);
    }

    /// <summary>(2) A store that cannot be written refuses the step: nothing changed, no list file, nothing on the list.</summary>
    [Fact]
    public void AHoldThatCannotBeWrittenRefusesTheStep()
    {
        MakeTheStoreUnwritable();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.False(File.Exists(HoldPath(journal, 1)));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(2b) The hold is written BEFORE the begin: a hold that cannot be written leaves no begin line at all, through either door.</summary>
    [Fact]
    public void AHoldThatCannotBeWrittenLeavesNoBeginLine()
    {
        MakeTheStoreUnwritable();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.Empty(journal.Read().Folded.Steps);
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, TrashThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(3) Undo and Redo leave the hold; the step is undone and redone.</summary>
    [Fact]
    public void UndoAndRedoLeaveTheHold()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.True(File.Exists(HoldPath(journal, 1)), "an undone step is still on the list");
        Assert.Equal("redone", Door(journal).Redo().Word);
        Assert.Equal(PageBytes, File.ReadAllBytes(Moved));
        Assert.True(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(4) Pruned past fifty: the hold goes with the step's content.</summary>
    [Fact]
    public void PruningTheStepReleasesItsHold()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        for (int seq = 2; seq <= UndoLimits.StepsKept + 1; seq++)
            Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding()).Kind);
        Assert.False(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(5) A cleared step's hold goes when its content goes.</summary>
    [Fact]
    public void AClearedStepsHoldGoesWithItsContent()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.True(Door(journal).ClearTheListAsTheSwitchGoesLive());
        Assert.False(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(6) A step still on the list keeps its hold through every prune.</summary>
    [Fact]
    public void AStepStillOnTheListKeepsItsHold()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        for (int seq = 2; seq <= UndoLimits.StepsKept; seq++)
            Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding()).Kind);
        Assert.True(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(6c) In shadow the prune writes nothing into a working folder: a cleared step's hold is kept (it ends by its own 61 days).</summary>
    [Fact]
    public void InShadowThePruneReleasesNoHold()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        UndoJournal inShadow = Journal(isLive: false);
        Assert.True(new UndoDoor(inShadow, UndoMode.Shadow).ClearTheListAsTheSwitchGoesLive());
        Assert.True(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(6b) An undone step whose redo a new step cut off: its hold goes with its content.</summary>
    [Fact]
    public void ACutOffRedosHoldGoes()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding(HeldChecksum)).Kind);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, Holding()).Kind);
        Assert.False(File.Exists(HoldPath(journal, 1)));
    }

    /// <summary>(7) Guard (the store already honours Undo's lists, #912 W7b): the sweep after a step's hold keeps the held picture though no backup lists it.</summary>
    [Fact]
    public void TheSweepKeepsAHeldPictureNoBackupLists()
    {
        string courses = Path.Combine(Folder, "courses");
        string course = Path.Combine(courses, "TST1O");
        SharedMediaWriterTests.Write(Path.Combine(course, "course_config.json"), "{}");
        SharedMediaWriterTests.Write(Path.Combine(course, "Media", "a.png"), RandomNumberGenerator.GetBytes(500));
        DateTimeOffset start = _clock.GetUtcNow();
        DateTimeOffset now = start;
        var sweeping = new SharedMediaStore(courses, () => now, "THIS-PC", processIsRunning: (int pid) => false);
        SharedMediaStore.Written written = sweeping.WriteSmallBackup(course, "TST1O", "TST1O_backup_2026-12-12_190000_assistant-section1_shared-media.zip");
        var checksums = new HashSet<string>(StringComparer.Ordinal);
        foreach (SharedMediaList.MediaFile file in written.List.Media) checksums.Add(file.Sha256);
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, MoveThePage(journal, checksums).Kind);
        File.Delete(written.ZipPath);
        now = start.AddDays(2);
        sweeping.Sweep();
        now = start.AddDays(3).AddHours(1);
        sweeping.Sweep();
        foreach (string checksum in checksums)
            Assert.True(File.Exists(Path.Combine(sweeping.FilesFolder, checksum[..2], checksum)), "the step's hold keeps its pictures");
    }

    /// <summary>(9) The trash door holds the pictures too: one storeHeld op on the step (after the trash op), the hold on the disk before the Recycle Bin call.</summary>
    [Fact]
    public void ATrashStepHoldsItsPictures()
    {
        UndoJournal journal = Journal();
        string holdPath = HoldPath(journal, 1);
        var bin = new UndoBinSeeingTheHold(new UndoStandInRecycleBin(BinFolder), holdPath);
        Assert.Equal(UndoOutcomeKind.Applied, TrashThePage(journal, Holding(HeldChecksum), bin).Kind);
        Assert.Equal([true], bin.HoldWasThere);
        Assert.True(PageIsInTheBin);
        Assert.Contains(HeldChecksum, File.ReadAllText(holdPath));
        UndoStep step = journal.Read().Folded.Steps[1].Step;
        Assert.Equal(2, step.Ops.Count);
        Assert.Equal(UndoOp.Trash, step.Ops[0].Kind);
        Assert.Equal(UndoOp.StoreHeld, step.Ops[1].Kind);
        Assert.Equal(Path.GetFileName(holdPath), step.Ops[1].ListName);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.True(File.Exists(holdPath), "Undo leaves the hold");
    }

    /// <summary>(10) A trash step whose hold cannot be written is refused with nothing trashed and nothing on the list.</summary>
    [Fact]
    public void ATrashStepWhoseHoldCannotBeWrittenTrashesNothing()
    {
        MakeTheStoreUnwritable();
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder);
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, TrashThePage(journal, Holding(HeldChecksum), bin).Kind);
        Assert.Equal(0, bin.Calls);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(11) A Recycle Bin call that fails records nothing and leaves no hold.</summary>
    [Fact]
    public void AFailedTrashCallLeavesNoHold()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Fails = new UnauthorizedAccessException("no permission") };
        Assert.Throws<UnauthorizedAccessException>(() => TrashThePage(journal, Holding(HeldChecksum), bin));
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.False(File.Exists(HoldPath(journal, 1)));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(12) A file sent whose step the op cannot hold goes back, and its hold goes with it.</summary>
    [Fact]
    public void ATrashStepThatCannotBeRecordedLeavesNoHold()
    {
        UndoJournal journal = Journal();
        var bin = new UndoBinThatTouchesTheFile(new UndoStandInRecycleBin(BinFolder));
        UndoOutcome outcome = TrashThePage(journal, Holding(HeldChecksum), bin);
        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(UndoRefusalKind.NotReadable, outcome.Refusal!.Kind);
        Assert.True(File.Exists(Page));
        Assert.False(File.Exists(HoldPath(journal, 1)));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(12c) A file too big for the Recycle Bin (Round 15 ruling 1): no step, and no hold left.</summary>
    [Fact]
    public void AFileTooBigForTheRecycleBinLeavesNoStepAndNoHold()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Limit = 1 };
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, TrashThePage(journal, Holding(HeldChecksum), bin).Kind);
        Assert.Equal(0, bin.Calls);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.False(File.Exists(HoldPath(journal, 1)));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(12e) A delete for good the shell offered and the call refused (W9a's review): NoRecycleBin, no step, no hold left.</summary>
    [Fact]
    public void ARefusedDeleteForGoodLeavesNoStepAndNoHold()
    {
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder) { Fails = new UndoNoRecycleBinException() };
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, TrashThePage(journal, Holding(HeldChecksum), bin).Kind);
        Assert.Equal(PageBytes, File.ReadAllBytes(Page));
        Assert.False(File.Exists(HoldPath(journal, 1)));
        Assert.True(NothingToUndo(journal));
    }

    /// <summary>(12d) Pictures with no working folder: refused before anything, not readable.</summary>
    [Fact]
    public void PicturesWithNoWorkingFolderAreRefused()
    {
        UndoJournal journal = Journal();
        var op = new JsonObject { ["kind"] = UndoOp.External, ["target"] = "preference:a", ["before"] = 1, ["after"] = 2 };
        UndoOpsDraft draft = Draft(new JsonArray(op), Holding(HeldChecksum)) with { WorkingFolder = null };
        UndoOutcome outcome = Door(journal).Perform(draft);
        Assert.Equal(UndoOutcomeKind.Refused, outcome.Kind);
        Assert.Equal(UndoRefusalKind.NotReadable, outcome.Refusal!.Kind);
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>The shape: <c>{kind, store, listName}</c> and nothing else; the store exactly, a usable list name.</summary>
    [Theory]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-abc-1.json"}""", true)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media/","listName":"undo-abc-1.json"}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"backup-abc-1.json"}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-.x-1.json"}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-a b.json"}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-abc-1.json","path":"a.md"}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-abc-1.json","blobs":[]}""", false)]
    [InlineData("""{"kind":"storeHeld","store":"courses/_backups/.shared-media","listName":"undo-abc-1.json","note":"x"}""", false)]
    [InlineData("""{"kind":"storeHeld","listName":"undo-abc-1.json"}""", false)]
    public void TheShapeIsReadExactly(string json, bool readable)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Assert.Equal(readable, UndoFormat.ReadOp(document.RootElement).Readable);
    }

    // ---- Functions: the contract's rows (shared-rules.json → undo.storeHeldCases) --

    public static IEnumerable<object[]> StoreHeldCases()
    {
        var names = new List<object[]>();
        foreach (JsonElement row in UndoContract.Undo.GetProperty("storeHeldCases").EnumerateArray())
            names.Add([row.GetProperty("name").GetString()!]);
        return names;
    }

    /// <summary>Every <c>undo.storeHeldCases</c> row held open by name is a row the contract still has (none is held since W9b).</summary>
    [Fact]
    public void EveryHeldStoreHeldCaseIsStillInTheContract()
    {
        var names = new List<string>();
        foreach (object[] row in StoreHeldCases()) names.Add((string)row[0]);
        Assert.True(names.Count >= 9);
        NamedGapLedger.StillNamed(NamedGapLedger.UndoStoreHeldCases, names);
    }

    /// <summary>(8) Every <c>shared-rules.json</c> → <c>undo.storeHeldCases</c> row, replayed in a root of its own.</summary>
    [Theory]
    [MemberData(nameof(StoreHeldCases))]
    public void EveryStoreHeldCase(string name)
    {
        JsonElement row = default;
        foreach (JsonElement candidate in UndoContract.Undo.GetProperty("storeHeldCases").EnumerateArray())
        {
            if (candidate.GetProperty("name").GetString() == name) row = candidate;
        }
        foreach (JsonProperty key in row.EnumerateObject())
        {
            bool known = key.Name is "name" or "door" or "storeWritable" or "stopsAfterTheBegin" or "made" or "then" or "hold" or "pageEndsAt";
            Assert.True(known, "a key this replay does not check: " + key.Name);
        }
        if (NamedGapLedger.Holding(NamedGapLedger.UndoStoreHeldCases, name) is { } held)
        {
            NamedGapLedger.HeldCaseStillStopsAtItsGap(held, () => Replay(row, name), "made", "hold");
            return;
        }
        Replay(row, name);
    }

    private static void Replay(JsonElement row, string name)
    {
        using var test = new UndoStoreHoldTests();
        test.ReplayHere(row, name);
    }

    private void ReplayHere(JsonElement row, string name)
    {
        if (!row.GetProperty("storeWritable").GetBoolean()) MakeTheStoreUnwritable();
        bool stops = row.GetProperty("stopsAfterTheBegin").GetBoolean();
        UndoJournal journal = Journal();
        UndoOutcome outcome = row.GetProperty("door").GetString() == "trash"
            ? TrashThePage(journal, Holding(HeldChecksum))
            : MoveThePage(journal, Holding(HeldChecksum), stops);
        string made = outcome.Kind switch
        {
            UndoOutcomeKind.Applied => "recorded",
            UndoOutcomeKind.StoppedByATest => "stopped",
            UndoOutcomeKind.CouldNotRecordTheStep => "couldNotRecord",
            _ => "other",
        };
        Assert.True(made == row.GetProperty("made").GetString(), name + ": made " + made);
        bool wasWritten = File.Exists(HoldPath(journal, 1));
        foreach (JsonElement callElement in row.GetProperty("then").EnumerateArray())
        {
            string call = callElement.GetString()!;
            if (call == "undo") Assert.True(Door(journal).Undo().Word == "undone", name + ": undo");
            else if (call == "redo") Assert.True(Door(journal).Redo().Word == "redone", name + ": redo");
            else if (call == "clearTheList") Assert.True(Door(journal).ClearTheListAsTheSwitchGoesLive(), name + ": clear");
            else if (call.StartsWith("stepsAfter:", StringComparison.Ordinal))
            {
                int count = int.Parse(call["stepsAfter:".Length..], System.Globalization.CultureInfo.InvariantCulture);
                for (int index = 0; index < count; index++)
                    Assert.True(MoveThePage(journal, Holding()).Kind == UndoOutcomeKind.Applied, name + ": a step after it");
            }
            else Assert.Fail(name + ": a call this replay does not know: " + call);
        }
        string hold = "neverWritten";
        if (File.Exists(HoldPath(journal, 1))) hold = "kept";
        else if (wasWritten) hold = "released";
        Assert.True(hold == row.GetProperty("hold").GetString(), name + ": hold " + hold);
        string endsAt = "nowhere";
        if (File.Exists(Page)) endsAt = "before";
        else if (File.Exists(Moved)) endsAt = "after";
        else if (PageIsInTheBin) endsAt = "inTheTrash";   // the stand-in Recycle Bin (W9a)
        Assert.True(endsAt == row.GetProperty("pageEndsAt").GetString(), name + ": ends at " + endsAt);
    }
}

/// <summary>The stand-in Recycle Bin, noting at each call whether the step's hold is already on the disk (the mac's <c>UndoTrashSeeingTheHold</c>).</summary>
internal sealed class UndoBinSeeingTheHold(UndoStandInRecycleBin bin, string holdPath) : IUndoRecycleBin
{
    // ---- Stored properties ---------------------------------------------------------

    internal List<bool> HoldWasThere { get; } = [];

    // ---- Functions -----------------------------------------------------------------

    public long? LimitFor(string fullPath) => bin.LimitFor(fullPath);

    public string Recycle(string fullPath)
    {
        HoldWasThere.Add(File.Exists(holdPath));
        return bin.Recycle(fullPath);
    }
}

/// <summary>The stand-in Recycle Bin, after which the file there has another last-write time: the op cannot hold what the call left, so the file goes back and no step is recorded (the mac's <c>UndoTrashThatTouchesTheFile</c>).</summary>
internal sealed class UndoBinThatTouchesTheFile(UndoStandInRecycleBin bin) : IUndoRecycleBin
{
    // ---- Functions -----------------------------------------------------------------

    public long? LimitFor(string fullPath) => bin.LimitFor(fullPath);

    public string Recycle(string fullPath)
    {
        string resulting = bin.Recycle(fullPath);
        File.SetLastWriteTimeUtc(resulting, new DateTime(2001, 9, 9, 1, 46, 40, DateTimeKind.Utc));
        return resulting;
    }
}
