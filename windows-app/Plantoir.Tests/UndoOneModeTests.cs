using System.Text;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 W0 (the mac's M0, Round 25 number 2): there is one mode, and it is
/// live. Every step the app makes is recorded, and a change whose step the
/// list cannot record is refused before anything changes, with the sentence
/// it already shows. Each test fails the list in one way, through the door
/// made the way the app makes it, and checks the page is exactly as it was.
/// </summary>
public sealed class UndoOneModeTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-one-mode-");
    private readonly UndoTestClock _clock = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly UndoProcessMemory _memory = new();

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Folder => Path.Combine(_root, "wf");
    private string JournalFolder => Path.Combine(_root, "undo");

    private UndoJournal Journal(Func<string, Stream>? open = null, UndoProcessMemory? memory = null) =>
        new(JournalFolder, _clock, process => process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, _clock), memory: memory ?? _memory,
            readRetry: TimeSpan.Zero, open: open);

    /// <summary>The door as the app makes it: in the one mode there is.</summary>
    private static UndoDoor Door(UndoJournal journal, UndoSeams? seams = null) =>
        new(journal, seams: seams, finishWait: TimeSpan.FromMilliseconds(200));

    private const string APage = "courses/TST1O/Section 1/a.md";
    private const string AnotherPage = "courses/TST1O/Section 1/b.md";
    private static readonly byte[] Old = Encoding.UTF8.GetBytes("---\ntitle: A\npublish: false\n---\nBody.\n");
    private static readonly byte[] New = Encoding.UTF8.GetBytes("---\ntitle: A\npublish: true\n---\nBody.\n");

    /// <summary>A change the line model cannot describe: a whole-file step, whose content goes into the list's blobs.</summary>
    private static readonly byte[] Rewritten = Encoding.UTF8.GetBytes("---\ntitle: A\npublish: true\n---\nA new body, written whole.\nAnd a second line.\n");

    private string Full(string relative) => UndoDoor.FullPath(Folder, relative);

    private void Write(string relative, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
        File.WriteAllBytes(Full(relative), bytes);
    }

    private UndoStepDraft Draft(params (string Path, byte[]? Before, byte[]? After)[] changes) => new()
    {
        ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = Folder, Course = "TST1O", Section = 1, Holds = "section",
        Changes = changes.Select(change => new UndoFileChange(change.Path, change.Before, change.After)).ToList(),
    };

    /// <summary>The page is exactly as it was, and nothing staged is left in the course.</summary>
    private void NothingChanged(UndoOutcome outcome, byte[] was)
    {
        Assert.Equal(UndoOutcomeKind.CouldNotRecordTheStep, outcome.Kind);
        Assert.Equal(was, File.ReadAllBytes(Full(APage)));
        var staged = Directory.EnumerateFiles(Path.Combine(Folder, "courses"), "*", SearchOption.AllDirectories)
                              .Where(name => Path.GetFileName(name).Contains(UndoSwap.StagedMarker, StringComparison.Ordinal)).ToList();
        Assert.Empty(staged);
    }

    /// <summary>Holds the list's lock from another process's journal (its own memory) until disposed.</summary>
    private sealed class AnotherHolder : IDisposable
    {
        private readonly ManualResetEventSlim _taken = new();
        private readonly ManualResetEventSlim _release = new();
        private readonly Thread _thread;

        internal AnotherHolder(UndoJournal journal)
        {
            _thread = new Thread(() => journal.WithLock(_ => { _taken.Set(); _release.Wait(); })) { IsBackground = true };
            _thread.Start();
            Assert.True(_taken.Wait(TimeSpan.FromSeconds(30)), "the other holder never got the lock");
        }

        public void Dispose()
        {
            _release.Set();
            _thread.Join();
        }
    }

    /// <summary>
    /// MUST FAIL row 1 (the plain write restored in the door's begin failure):
    /// every way the list can fail at the begin refuses the change, and the
    /// page is left exactly as it was.
    /// </summary>
    [Theory]
    [InlineData("folderUnmakeable")]
    [InlineData("listUnreadable")]
    [InlineData("identifierUnmakeable")]
    [InlineData("contentUnstorable")]
    public void AListThatCannotRecordTheStepRefusesTheChangeAndChangesNothing(string failure)
    {
        Write(APage, Old);
        UndoJournal journal = Journal();
        switch (failure)
        {
            case "folderUnmakeable": Directory.CreateDirectory(_root); File.WriteAllText(JournalFolder, "not a folder"); break;
            case "listUnreadable":
                Door(Journal()).Perform(Draft((AnotherPage, null, Old)));
                journal = Journal(open: path => path.EndsWith(".jsonl", StringComparison.Ordinal)
                    ? throw new IOException("The device is not ready.")
                    : File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                break;
            case "identifierUnmakeable": Directory.CreateDirectory(Path.Combine(Folder, "courses")); File.WriteAllText(Path.Combine(Folder, "courses", ".internal"), "not a folder"); break;
            case "contentUnstorable": Directory.CreateDirectory(JournalFolder); File.WriteAllText(Path.Combine(JournalFolder, "content"), "not a folder"); break;
        }
        byte[] after = failure == "contentUnstorable" ? Rewritten : New;
        NothingChanged(Door(journal).Perform(Draft((APage, Old, after))), Old);
    }

    /// <summary>Another process holds the list's lock past the live wait: another change is under way, and the page is as it was.</summary>
    [Fact]
    public void ALockHeldByAnotherProcessRefusesTheChangeAsAnotherChange()
    {
        Write(APage, Old);
        UndoOutcome outcome;
        using (new AnotherHolder(Journal(memory: new UndoProcessMemory())))
        {
            outcome = Door(Journal()).Perform(Draft((APage, Old, New)));
        }
        Assert.Equal(UndoOutcomeKind.AnotherChangeIsUnderWay, outcome.Kind);
        Assert.True(outcome.ListIsBusy);
        Assert.Equal(Old, File.ReadAllBytes(Full(APage)));
    }

    /// <summary>The closing finds the lock busy after the pages are in: the change stands, its closing kept for the next hold.</summary>
    [Fact]
    public void AClosingThatFindsTheLockBusyLeavesTheChangeAsItIs()
    {
        Write(APage, Old);
        AnotherHolder? holder = null;
        UndoDoor door = Door(Journal(), new UndoSeams
        {
            StopsHere = (point, _) =>
            {
                if (point == "beforeApplied") holder = new AnotherHolder(Journal(memory: new UndoProcessMemory()));
                return false;
            },
        });
        UndoOutcome outcome;
        try { outcome = door.Perform(Draft((APage, Old, New))); }
        finally { holder?.Dispose(); }
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Kind);
        Assert.Equal(New, File.ReadAllBytes(Full(APage)));
        Assert.Equal(1, _memory.PendingClosingsFor(JournalFolder));
    }

    /// <summary>
    /// The review of W0, MEDIUM 1 (MUST FAIL row of 949-w5: the ops entry's
    /// catch lets the step through): a step given as its ops, the entry every
    /// editJSON, trash, store-held and Settings step takes (Save Course
    /// Settings among them), is refused before anything changes when the list
    /// cannot be written, in both shapes, as the files entry above.
    /// </summary>
    [Theory]
    [InlineData("lines", "folderUnmakeable")]
    [InlineData("whole", "folderUnmakeable")]
    [InlineData("lines", "listUnreadable")]
    [InlineData("whole", "listUnreadable")]
    public void AStepGivenAsItsOpsIsRefusedBeforeAnythingChangesWhenTheListCannotBeWritten(string shape, string failure)
    {
        byte[] after = shape == "lines" ? New : Rewritten;
        Write(APage, Old);
        UndoJournal journal = Journal();
        if (failure == "folderUnmakeable")
        {
            Directory.CreateDirectory(_root);
            File.WriteAllText(JournalFolder, "not a folder");
        }
        else
        {
            Door(Journal()).Perform(Draft((AnotherPage, null, Old)));
            journal = Journal(open: path => path.EndsWith(".jsonl", StringComparison.Ordinal)
                ? throw new IOException("The device is not ready.")
                : File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        }
        var draft = new UndoOpsDraft
        {
            ActionKey = "publishPages", MadeBy = "menu", WorkingFolder = Folder, Course = "TST1O", Section = 1, Holds = "section",
            Ops = UndoLineOps.ForAFile(APage, Old, after), Blobs = [Old, after],
        };
        NothingChanged(Door(journal).Perform(draft), Old);
    }

    /// <summary>
    /// The review of W0, MEDIUM 2: the closing cannot read the list after the
    /// pages are in. The change stands, the action reports it applied, and the
    /// step is given up by this process for recovery to settle by content.
    /// </summary>
    [Fact]
    public void AClosingThatCannotReadTheListLeavesTheChangeAsItIs()
    {
        Write(APage, Old);
        bool failing = false;
        UndoJournal journal = Journal(open: path =>
        {
            if (failing) throw new IOException("The device is not ready.");
            return File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        });
        UndoDoor door = Door(journal, new UndoSeams
        {
            StopsHere = (point, _) =>
            {
                if (point == "beforeApplied") failing = true;
                return false;
            },
        });
        UndoOutcome outcome = door.Perform(Draft((APage, Old, New)));
        Assert.Equal(UndoOutcomeKind.Applied, outcome.Kind);
        Assert.Equal(New, File.ReadAllBytes(Full(APage)));
        Assert.True(_memory.IsAbandoned(UndoRecovery.AbandonedKeyOf(journal, 1, UndoStepState.Begun, Environment.ProcessId)),
                    "the step was not given up for recovery");
    }

    /// <summary>
    /// MUST FAIL row 4 (a shadow case put back): no code of Undo names the
    /// record-only mode, its switch or its waits.
    /// </summary>
    [Fact]
    public void NoCodeOfUndoNamesTheRecordOnlyMode()
    {
        string undoFolder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo");
        var named = new List<string>();
        foreach (string file in Directory.EnumerateFiles(undoFolder, "*.cs"))
        {
            string source = File.ReadAllText(file);
            foreach (string word in new[] { "Shadow", "UndoJournalIsLive", "UndoMode", "CurrentMode", "inShadow", "IsLive" })
            {
                if (source.Contains(word, StringComparison.Ordinal)) named.Add(Path.GetFileName(file) + ": " + word);
            }
        }
        Assert.Empty(named);
    }
}
