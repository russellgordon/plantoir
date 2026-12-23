using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Undo or Redo is about to put a page or a folder at a place, and another
/// program has just put something there (#1123, Russell's ruling 54: "Changed
/// since", clear the list). Nothing is replaced, the answer is "changed
/// since", never "in use", and the list goes as for every change made behind
/// Plantoir's back: an Undo clears it, a Redo drops what could be redone. A
/// file a program holds open is still "in use", and keeps the list. Real files
/// on disk throughout; the other program writes just before the one rename.
/// (vm-tools/guest/win-54-mustfail.json)
/// </summary>
public sealed class UndoOccupiedPlaceTests : IDisposable
{
    // MARK: - Stored properties

    private const string Section = "courses/TST1O/section1/";
    private const string Page = Section + "Unit 1, Day 1.md";
    private const string Unit = Section + "Unit 2";
    private const string Theirs = "Someone else's.\n";

    private readonly UndoScribe _scribe = new();

    // MARK: - Functions

    public void Dispose() => _scribe.Dispose();

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private string? Text(string place) => _scribe.Page("A", place) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    private void Write(string place, string text) => _scribe.WritePage("A", place, Bytes(text));

    /// <summary>Another program writes <paramref name="file"/> once, just before the rename onto <paramref name="place"/>.</summary>
    private UndoSeams AnotherProgramWrites(string file, string place)
    {
        string full = _scribe.FullPath("A", place);
        bool written = false;
        return new UndoSeams
        {
            EachRename = (_, onto) =>
            {
                if (written || onto != full) return;
                written = true;
                Write(file, Theirs);
            },
        };
    }

    private void AnUndoSaidChangedSince(UndoOutcome outcome, long seq, string named)
    {
        Assert.Equal(new UndoRefusal(UndoRefusalKind.ChangedSince, named), outcome.Refusal);
        Assert.False(outcome.LeftPartWay, "the step was left part way");
        Assert.True(outcome.ClearedTheList, "the list was not cleared");
        Assert.Equal(UndoStepState.Cleared, _scribe.Fold().Steps[seq].State);
        Assert.Null(_scribe.Offer().Head);
    }

    private void ARedoSaidChangedSince(UndoOutcome outcome, long seq, string named)
    {
        Assert.Equal(new UndoRefusal(UndoRefusalKind.ChangedSince, named), outcome.Refusal);
        Assert.False(outcome.LeftPartWay, "the step was left part way");
        Assert.Equal(UndoStepState.Dropped, _scribe.Fold().Steps[seq].State);
        Assert.Null(_scribe.Offer().Redo.Seq);
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    // MARK: - Pages

    [Fact]
    public void AFileAtARemovedPagesPlaceIsChangedSince()
    {
        Write(Page, "One.\n");
        long seq = _scribe.Step("A", [(Page, null)])!.Value;

        UndoOutcome outcome = _scribe.Door(AnotherProgramWrites(Page, Page)).Undo();

        Assert.Equal(Theirs, Text(Page));
        AnUndoSaidChangedSince(outcome, seq, Page);
    }

    [Fact]
    public void AFileAtANewPagesPlaceIsChangedSince()
    {
        long seq = _scribe.Step("A", [(Page, Bytes("One.\n"))])!.Value;
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);

        UndoOutcome outcome = _scribe.Door(AnotherProgramWrites(Page, Page)).Redo();

        Assert.Equal(Theirs, Text(Page));
        ARedoSaidChangedSince(outcome, seq, Page);
    }

    [Fact]
    public void AFolderAtARemovedPagesPlaceIsChangedSince()
    {
        Write(Page, "One.\n");
        long seq = _scribe.Step("A", [(Page, null)])!.Value;

        UndoOutcome outcome = _scribe.Door(AnotherProgramWrites(Page + "/theirs.md", Page)).Undo();

        Assert.Equal(Theirs, Text(Page + "/theirs.md"));
        AnUndoSaidChangedSince(outcome, seq, Page);
    }

    [Fact]
    public void AFileBackFromTheRecycleBinMeetingAnotherIsChangedSince()
    {
        string binned = Path.Combine(_scribe.JournalFolder, "$RTEST.md");
        File.WriteAllText(binned, "One.\n");
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(binned).Identity!;
        UndoOp op = UndoLineOps.Read(new JsonObject
        {
            ["kind"] = UndoOp.Trash, ["path"] = Page, ["resultingPath"] = binned,
            ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
        });
        string place = _scribe.FullPath("A", Page);
        var target = new UndoSwapTarget(place, Page, null, null) { Change = new UndoSwapChange.RenameTrashed(binned, place, op, true) };

        UndoSwapResult result = UndoSwap.Swap([target], "1-undo", _scribe.FolderPath("A"), AnotherProgramWrites(Page, Page));

        Assert.Equal(new UndoRefusal(UndoRefusalKind.ChangedSince, Page), Assert.IsType<UndoSwapResult.Refused>(result).Refusal);
        Assert.Equal(Theirs, Text(Page));
        Assert.Equal("One.\n", File.ReadAllText(binned));
    }

    // MARK: - Folders

    /// <summary>A step that makes a folder, undone: its Redo makes the folder again.</summary>
    private long AMadeFolderUndone()
    {
        byte[] page = Bytes("# Unit\n");
        var listing = new UndoTreeListing([], [("index.md", UndoCheck.Sha(page))]);
        (JsonObject op, List<byte[]> blobs) = UndoKindsForTheCases.Tree("createTree", Unit, listing, [page]);
        UndoOutcome made = _scribe.Door().Perform(_scribe.OpsDraft("A", new JsonArray(op), blobs));
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        return made.Seq!.Value;
    }

    [Fact]
    public void AFolderAtANewFoldersPlaceIsChangedSince()
    {
        long seq = AMadeFolderUndone();

        UndoOutcome outcome = _scribe.Door(AnotherProgramWrites(Unit + "/theirs.md", Unit)).Redo();

        Assert.Equal(Theirs, Text(Unit + "/theirs.md"));
        Assert.Single(Directory.GetFileSystemEntries(_scribe.FullPath("A", Unit)));
        ARedoSaidChangedSince(outcome, seq, Unit);
    }

    [Fact]
    public void AFolderAtTheOldPlaceOfAMovedFolderIsChangedSince()
    {
        UndoKindsForTheCases.LayTheMediaFolder(_scribe);
        UndoOutcome moved = _scribe.Door().Perform(_scribe.OpsDraft("A", new JsonArray(UndoKindsForTheCases.MoveTheMediaFolder(_scribe)), []));
        Assert.Equal(UndoOutcomeKind.Applied, moved.Kind);
        const string Media = UndoKindsForTheCases.MediaFolder;

        UndoOutcome outcome = _scribe.Door(AnotherProgramWrites(Media + "/theirs.md", Media)).Undo();

        Assert.Equal(Theirs, Text(Media + "/theirs.md"));
        Assert.Equal("B\n", Text(UndoKindsForTheCases.RenamedFolder + "/b.md"));
        // Named where the teacher finds the folder now, as every move's refusal is.
        AnUndoSaidChangedSince(outcome, moved.Seq!.Value, UndoKindsForTheCases.RenamedFolder);
    }

    [Fact]
    public void AFolderAtThePlaceOfOneTakenInIsChangedSince()
    {
        const string Staging = "courses/TST1O/staging/Unit 2";
        Write(Staging + "/index.md", "# Unit\n");
        string staged = _scribe.FullPath("A", Staging);
        string sha = UndoTreeReading.Read(staged, UndoListingRule.EveryItem).ListingSha!;
        var target = new UndoSwapTarget(_scribe.FullPath("A", Unit), Unit, null, null) { Change = new UndoSwapChange.TakeInTree(staged, sha) };

        UndoSwapResult result = UndoSwap.Swap([target], "1-redo", _scribe.FolderPath("A"), AnotherProgramWrites(Unit + "/theirs.md", Unit));

        Assert.Equal(new UndoRefusal(UndoRefusalKind.ChangedSince, Unit), Assert.IsType<UndoSwapResult.Refused>(result).Refusal);
        Assert.Equal(Theirs, Text(Unit + "/theirs.md"));
        Assert.Single(Directory.GetFileSystemEntries(_scribe.FullPath("A", Unit)));
        Assert.Equal("# Unit\n", Text(Staging + "/index.md"));
    }

    // MARK: - Held open

    [Fact]
    public void APageHeldOpenIsStillInUseAndTheListIsKept()
    {
        Write(Page, "One.\n");
        long seq = _scribe.Step("A", [(Page, Bytes("One, edited.\n"))])!.Value;
        FileStream? holder = null;
        try
        {
            var seams = new UndoSeams { BeforeEachSwap = (_, path) => holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None) };
            UndoOutcome outcome = _scribe.Door(seams).Undo();

            Assert.Equal(new UndoRefusal(UndoRefusalKind.FileIsInUse, Page) { SharingViolation = true }, outcome.Refusal);
            Assert.False(outcome.ClearedTheList);
            Assert.Equal(seq, _scribe.Offer().Head?.Seq);
        }
        finally
        {
            holder?.Dispose();
        }
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("One.\n", Text(Page));
    }

    /// <summary>Nothing at the new folder's place, but a program holds a file inside the folder about to go there.</summary>
    [Fact]
    public void ANewFolderWithAFileHeldOpenIsStillInUseAndTheRedoIsKept()
    {
        long seq = AMadeFolderUndone();
        string place = _scribe.FullPath("A", Unit);
        FileStream? holder = null;
        try
        {
            var seams = new UndoSeams
            {
                EachRename = (from, onto) =>
                {
                    if (onto == place) holder = new FileStream(Path.Combine(from, "index.md"), FileMode.Open, FileAccess.Read, FileShare.None);
                },
            };
            UndoOutcome outcome = _scribe.Door(seams).Redo();

            Assert.Equal(UndoRefusalKind.FileIsInUse, outcome.Refusal?.Kind);
            Assert.Equal(seq, _scribe.Offer().Redo.Seq);
            Assert.False(Directory.Exists(place));
        }
        finally
        {
            holder?.Dispose();
        }
    }
}
