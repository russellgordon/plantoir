using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// A file sent to the Recycle Bin as ONE op (#899 W9a, the Windows copy of the
/// mac's U5a; <c>file-formats.json</c> → <c>undoJournal.opKinds.trash</c>):
/// Undo renames that very file back, Redo renames it back to the same place,
/// anything else at either end is changed since, a folder is refused, a call
/// that fails records nothing, and a file the drive's Recycle Bin cannot take
/// is never handed to the shell (<c>NoRecycleBin</c>). Every test goes through
/// a stand-in Recycle Bin folder in the test's own root: no test reaches the
/// real Recycle Bin.
/// </summary>
public sealed class UndoTrashOpTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-trash-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly UndoProcessMemory _memory = new();
    private readonly HashSet<long> _alive = [Environment.ProcessId];

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    internal const string BackupPath = "backups/ICS3U 2026-12-01.zip";
    internal static readonly byte[] BackupBytes = Encoding.UTF8.GetBytes("PK backup bytes\n");

    private string Folder => Path.Combine(_root, "wf");
    private string BinFolder => Path.Combine(_root, "Recycle Bin");
    private string Backup => UndoDoor.FullPath(Folder, BackupPath);
    private string Trashed => Path.Combine(BinFolder, Path.GetFileName(Backup));

    private UndoJournal Journal() =>
        new(Path.Combine(_root, "undo"), _clock, process => process is not null && _alive.Contains(process.Pid),
            step => UndoJournalChecks.FolderIsReachable(step, _clock), isLive: true, memory: _memory, readRetry: TimeSpan.Zero);

    private UndoDoor Door(UndoJournal journal) => new(journal, UndoMode.Live);

    private void MakeTheBackup()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Backup)!);
        File.WriteAllBytes(Backup, BackupBytes);
    }

    private static UndoOpsDraft Draft(string folder) => new()
    {
        ActionKey = "deleteBackup", MadeBy = "menu", WorkingFolder = folder, Course = "ICS3U", Ops = [],
    };

    private UndoOutcome TrashTheBackup(UndoJournal journal, IUndoRecycleBin? bin = null) =>
        Door(journal).PerformTrashing(BackupPath, Draft(Folder), bin ?? new UndoStandInRecycleBin(BinFolder));

    private static byte[]? BytesAt(string full) => File.Exists(full) ? File.ReadAllBytes(full) : null;

    private static byte[] SameSizeOther()
    {
        byte[] other = (byte[])BackupBytes.Clone();
        other[0] = (byte)'Q';
        return other;
    }

    /// <summary>(1) Undo puts the very file back, byte for byte, and the Recycle Bin no longer holds it. RED before: the kind was unknown.</summary>
    [Fact]
    public void UndoPutsTheFileBackByteForByte()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        Assert.False(File.Exists(Backup));
        Assert.True(File.Exists(Trashed));
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.False(File.Exists(Trashed));
    }

    /// <summary>(2) The Recycle Bin emptied: changed since, nothing moved.</summary>
    [Fact]
    public void TheRecycleBinEmptiedIsChangedSince()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        File.Delete(Trashed);
        Assert.Equal("changedSince", Door(journal).Undo().Word);
        Assert.False(File.Exists(Backup));
    }

    /// <summary>(3) Something else now at the path: changed since, both left as they are.</summary>
    [Fact]
    public void ThePathTakenIsChangedSinceAndBothAreLeft()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        File.WriteAllText(Backup, "a new backup\n");
        Assert.Equal("changedSince", Door(journal).Undo().Word);
        Assert.Equal("a new backup\n", File.ReadAllText(Backup));
        Assert.Equal(BackupBytes, BytesAt(Trashed));
    }

    /// <summary>(4) The same name in the Recycle Bin, another file of the same size: the identity differs, so changed since.</summary>
    [Fact]
    public void AnotherFileUnderTheSameNameInTheRecycleBinIsChangedSince()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        File.Delete(Trashed);
        File.WriteAllBytes(Trashed, SameSizeOther());
        Assert.Equal("changedSince", Door(journal).Undo().Word);
        Assert.False(File.Exists(Backup));
        Assert.Equal(SameSizeOther(), BytesAt(Trashed));
    }

    /// <summary>(5) Redo returns it to the same place in the Recycle Bin by a rename, never by a second Recycle Bin call.</summary>
    [Fact]
    public void RedoReturnsItToTheSameRecycleBinPlace()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var counting = new UndoStandInRecycleBin(BinFolder);
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal, counting).Kind);
        Assert.Equal("undone", Door(journal).Undo().Word);
        Assert.Equal("redone", Door(journal).Redo().Word);
        Assert.Equal(1, counting.Calls);
        Assert.Equal(BackupBytes, BytesAt(Trashed));
        Assert.False(File.Exists(Backup));
    }

    /// <summary>(5b) Redo with the Recycle Bin place taken: changed since, nothing moved.</summary>
    [Fact]
    public void RedoWithTheRecycleBinPlaceTakenIsChangedSince()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        Assert.Equal("undone", Door(journal).Undo().Word);
        File.WriteAllText(Trashed, "another\n");
        Assert.Equal("changedSince", Door(journal).Redo().Word);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.Equal("another\n", File.ReadAllText(Trashed));
    }

    /// <summary>(5c) A file that comes to the path just before Undo's rename is never replaced: the rename never replaces, both files are left.</summary>
    [Fact]
    public void AFileThatComesToThePathJustBeforeTheRenameIsNeverReplaced()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal).Kind);
        var racing = new UndoSeams
        {
            EachRename = (from, onto) =>
            {
                if (string.Equals(onto, Backup, StringComparison.OrdinalIgnoreCase) && !File.Exists(Backup)) File.WriteAllText(Backup, "a new backup\n");
            },
        };
        Assert.Equal(UndoOutcomeKind.Refused, new UndoDoor(journal, UndoMode.Live, seams: racing).Undo().Kind);
        Assert.Equal("a new backup\n", File.ReadAllText(Backup));
        Assert.Equal(BackupBytes, BytesAt(Trashed));
    }

    /// <summary>(6) A Recycle Bin call that fails records no step and leaves the file; its error comes back unchanged.</summary>
    [Fact]
    public void AFailedRecycleBinCallRecordsNothing()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var failing = new UndoStandInRecycleBin(BinFolder) { Fails = new UnauthorizedAccessException("no permission") };
        UnauthorizedAccessException thrown = Assert.Throws<UnauthorizedAccessException>(() => TrashTheBackup(journal, failing));
        Assert.Same(failing.Fails, thrown);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.Empty(journal.Read().Folded.Steps);
        Assert.Equal("nothingToUndo", Door(journal).Undo().Word);
    }

    /// <summary>(7) A folder at the path is refused by the door: nothing changed, nothing recorded, no call made.</summary>
    [Fact]
    public void AFolderIsRefused()
    {
        Directory.CreateDirectory(Backup);
        File.WriteAllText(Path.Combine(Backup, "a.txt"), "inside\n");
        UndoJournal journal = Journal();
        var counting = new UndoStandInRecycleBin(BinFolder);
        Assert.Equal("notReadable", TrashTheBackup(journal, counting).Word);
        Assert.Equal(0, counting.Calls);
        Assert.True(File.Exists(Path.Combine(Backup, "a.txt")));
        Assert.Equal("nothingToUndo", Door(journal).Undo().Word);
    }

    /// <summary>(7b) Nothing at the path is refused the same way: nothing changed, nothing recorded, no call made.</summary>
    [Fact]
    public void NothingAtThePathIsRefused()
    {
        UndoJournal journal = Journal();
        var counting = new UndoStandInRecycleBin(BinFolder);
        Assert.Equal(UndoOutcomeKind.Refused, TrashTheBackup(journal, counting).Kind);
        Assert.Equal(0, counting.Calls);
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>
    /// (6a) A call that gives back a place the op cannot hold (here inside the
    /// working folder, where a Recycle Bin place never is): the file is put
    /// back where it was and nothing is recorded.
    /// </summary>
    [Fact]
    public void ACallGivingBackAPlaceTheOpCannotHoldPutsTheFileBack()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var inside = new UndoStandInRecycleBin(Path.Combine(Folder, "not a bin"));
        Assert.Equal("notReadable", TrashTheBackup(journal, inside).Word);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.Empty(Directory.GetFiles(Path.Combine(Folder, "not a bin")));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>
    /// (6b) The call moved the file, the step cannot be recorded, and the file
    /// cannot be put back (another file came to the path at that moment): the
    /// caller hears that the file is in the Recycle Bin with no step for it,
    /// never "nothing changed". Both files are left as they are.
    /// </summary>
    [Fact]
    public void AFileThatCannotBePutBackIsSaidToBeInTheRecycleBin()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var racing = new UndoStandInRecycleBin(BinFolder) { AfterTheMove = full => File.WriteAllText(full, "a new backup\n") };
        UndoOutcome outcome = TrashTheBackup(journal, racing);
        Assert.Equal(UndoOutcomeKind.InTheRecycleBinWithoutAStep, outcome.Kind);
        Assert.Equal(Trashed, outcome.ResultingPath);
        Assert.Equal(BackupBytes, BytesAt(Trashed));
        Assert.Equal("a new backup\n", File.ReadAllText(Backup));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(12) A file larger than its drive's Recycle Bin limit is never handed to the call: <c>NoRecycleBin</c>, the file at its path, nothing recorded.</summary>
    [Fact]
    public void AFileLargerThanTheLimitIsNeverHandedToTheCall()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var small = new UndoStandInRecycleBin(BinFolder) { Limit = BackupBytes.Length - 1 };
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, TrashTheBackup(journal, small).Kind);
        Assert.Equal(0, small.Calls);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(13) A drive whose Recycle Bin is off (or whose limit cannot be read): the same outcome, no call made.</summary>
    [Fact]
    public void ADriveWithItsRecycleBinOffIsNeverHandedToTheCall()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var off = new UndoStandInRecycleBin(BinFolder) { Limit = null };
        Assert.Equal(UndoOutcomeKind.NoRecycleBin, TrashTheBackup(journal, off).Kind);
        Assert.Equal(0, off.Calls);
        Assert.Equal(BackupBytes, BytesAt(Backup));
        Assert.Empty(journal.Read().Folded.Steps);
    }

    /// <summary>(14) A file of exactly the limit goes to the Recycle Bin (step 0: the shell deletes for good only a file LONGER than the limit).</summary>
    [Fact]
    public void AFileOfExactlyTheLimitGoesToTheRecycleBin()
    {
        MakeTheBackup();
        UndoJournal journal = Journal();
        var exact = new UndoStandInRecycleBin(BinFolder) { Limit = BackupBytes.Length };
        Assert.Equal(UndoOutcomeKind.Applied, TrashTheBackup(journal, exact).Kind);
        Assert.Equal(1, exact.Calls);
        Assert.Equal(BackupBytes, BytesAt(Trashed));
    }

    /// <summary>The format: <c>trash</c> is a kind this version knows, a whole op, with an absolute <c>resultingPath</c> and an identity; without either it is unreadable.</summary>
    [Fact]
    public void TrashIsAKnownKind()
    {
        const string identity = "\"identity\":{\"size\":3,\"fileNumber\":42,\"modified\":134416692261614885}";
        UndoOp known = ReadOp("{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"C:\\\\$Recycle.Bin\\\\S-1\\\\$R1.zip\"," + identity + "}");
        Assert.True(known.Readable);
        Assert.Equal("trash", known.Kind);
        Assert.True(known.IsWhole);
        Assert.Equal(42UL, known.Identity!.FileNumber);
        Assert.False(ReadOp("{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"a.zip\"," + identity + "}").Readable);
        Assert.False(ReadOp("{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"C:\\\\T\\\\a.zip\"}").Readable);
        Assert.False(ReadOp("{\"kind\":\"trash\",\"path\":\"backups/a.zip\",\"resultingPath\":\"C:\\\\T\\\\a.zip\",\"from\":\"x\"," + identity + "}").Readable);
    }

    private static UndoOp ReadOp(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return UndoFormat.ReadOp(document.RootElement);
    }

    // ---- The contract's rows (shared-rules.json → undo.trashCases) ------------------

    /// <summary>One <c>undo.trashCases</c> row, replayed in a root of its own (called by <c>UndoOpKindsContractTests</c>).</summary>
    internal static void Replay(JsonElement row)
    {
        string name = row.GetProperty("name").GetString()!;
        using var test = new UndoTrashOpTests();
        test.ReplayHere(row, name);
    }

    private void ReplayHere(JsonElement row, string name)
    {
        bool folder = Text(row, "item") == "folder";
        if (folder)
        {
            Directory.CreateDirectory(Backup);
            File.WriteAllText(Path.Combine(Backup, "a.txt"), "inside\n");
        }
        else MakeTheBackup();
        UndoJournal journal = Journal();
        var bin = new UndoStandInRecycleBin(BinFolder);
        if (Text(row, "trashCall") == "fails") bin = bin with { Fails = new UnauthorizedAccessException("no permission") };
        string made;
        try
        {
            UndoOutcome outcome = TrashTheBackup(journal, bin);
            made = outcome.Kind switch
            {
                UndoOutcomeKind.Applied => "recorded",
                UndoOutcomeKind.Refused => "refused",
                _ => "other",
            };
        }
        catch (UnauthorizedAccessException) { made = "failed"; }
        Assert.True(made == Text(row, "made"), name + ": made " + made);
        Happen(Text(row, "beforeUndo"));
        if (Text(row, "undo") is { } undo) Assert.True(undo == Door(journal).Undo().Word, name + ": undo");
        Happen(Text(row, "beforeRedo"));
        if (Text(row, "redo") is { } redo) Assert.True(redo == Door(journal).Redo().Word, name + ": redo");
        string endsAt = "nowhere";
        if (folder) endsAt = File.Exists(Path.Combine(Backup, "a.txt")) ? "thePath" : "nowhere";
        else if (BytesAt(Backup) is { } atThePath && atThePath.AsSpan().SequenceEqual(BackupBytes)) endsAt = "thePath";
        else if (BytesAt(Trashed) is { } inTheBin && inTheBin.AsSpan().SequenceEqual(BackupBytes)) endsAt = "theTrash";
        Assert.True(endsAt == Text(row, "fileEndsAt"), name + ": ends at " + endsAt);
    }

    private static string? Text(JsonElement row, string key) =>
        row.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>What a row says happens between two calls.</summary>
    private void Happen(string? what)
    {
        switch (what)
        {
            case "theTrashEmptied":
                File.Delete(Trashed);
                break;
            case "anotherFileAtThePath":
                File.WriteAllText(Backup, "a new backup\n");
                break;
            case "anotherFileInTheTrashPlace":
                if (File.Exists(Trashed)) File.Delete(Trashed);
                File.WriteAllBytes(Trashed, SameSizeOther());
                break;
        }
    }
}

/// <summary>
/// A Recycle Bin that is a folder in the test's own root (the mac's
/// <c>UndoFixtureTrash</c>): the file is renamed into it under its own name
/// and that place is given back, as the shell's call does. It counts its
/// calls, answers a limit as the drive's Recycle Bin would (null: the
/// drive keeps none), and can fail or race as a test asks.
/// </summary>
internal sealed record UndoStandInRecycleBin(string Folder) : IUndoRecycleBin
{
    /// <summary>The largest file this drive's Recycle Bin takes, in bytes; null when it keeps none.</summary>
    internal long? Limit { get; init; } = long.MaxValue;

    /// <summary>Thrown by the call, having moved nothing.</summary>
    internal Exception? Fails { get; init; }

    /// <summary>Run with the path the file left, once it is in the Recycle Bin.</summary>
    internal Action<string>? AfterTheMove { get; init; }

    internal int Calls { get; private set; }

    public long? LimitFor(string fullPath) => Limit;

    public string Recycle(string fullPath)
    {
        Calls++;
        if (Fails is not null) throw Fails;
        Directory.CreateDirectory(Folder);
        string resulting = Path.Combine(Folder, Path.GetFileName(fullPath));
        File.Move(fullPath, resulting);
        AfterTheMove?.Invoke(fullPath);
        return resulting;
    }
}
