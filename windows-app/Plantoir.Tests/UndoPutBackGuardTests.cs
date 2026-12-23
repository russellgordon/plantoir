using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// A put-back never replaces or deletes another program's change (#1123, the
/// Windows half of the mac's #1049, Russell's ruling "Guard it"). A swap that
/// is refused part way reverses what it already made; between the two another
/// program (a syncing service, Obsidian) may have written at one of those
/// places. Real files on disk throughout.
/// (vm-tools/guest/win-1123-mustfail.json)
/// </summary>
public sealed class UndoPutBackGuardTests : IDisposable
{
    // MARK: - Stored properties

    private const string Section = "courses/TST1O/section1/";
    private const string Gate = Section + "Unit 1, Day 1.md";
    private const string Edited = Section + "Unit 1, Day 2.md";
    private const string Removed = Section + "Unit 1, Day 3.md";
    private const string Made = Section + "Unit 1, Day 4.md";
    private const string UnitTwo = Section + "Unit 2";
    private const string UnitThree = Section + "Unit 3";
    private const string TheirsInUnitTwo = UnitTwo + "/theirs.md";
    private const string TheUnitPage = "# Unit\n";

    private readonly UndoScribe _scribe = new();

    // MARK: - Functions

    public void Dispose() => _scribe.Dispose();

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private string? Text(string place) => _scribe.Page("A", place) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    private void Write(string place, string text) => _scribe.WritePage("A", place, Bytes(text));

    private UndoSwapTarget Page(string place, string? before, string? after) =>
        new(_scribe.FullPath("A", place), place, before is null ? null : Bytes(before), after is null ? null : Bytes(after));

    /// <summary>The swap of these changes, another program doing <paramref name="meanwhile"/> just before the last, which is refused because the page is open elsewhere.</summary>
    private UndoSwapResult.Refused RefuseTheLast(IReadOnlyList<UndoSwapTarget> changes, Action meanwhile, UndoSeams? alsoRename = null)
    {
        Write(Gate, "One.\n");
        var targets = new List<UndoSwapTarget>(changes) { Page(Gate, "One.\n", "One, edited.\n") };
        FileStream? holder = null;
        try
        {
            var seams = new UndoSeams
            {
                BeforeEachSwap = (index, path) =>
                {
                    if (index != targets.Count - 1) return;
                    meanwhile();
                    holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                },
                EachRename = alsoRename?.EachRename,
            };
            UndoSwapResult result = UndoSwap.Swap(targets, "1-apply", _scribe.FolderPath("A"), seams);
            return Assert.IsType<UndoSwapResult.Refused>(result);
        }
        finally
        {
            holder?.Dispose();
        }
    }

    /// <summary>Whether any file in the working folder, hidden or not, still holds this text: nothing was lost.</summary>
    private bool HeldSomewhere(string text)
    {
        foreach (string file in Directory.EnumerateFiles(_scribe.FolderPath("A"), "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
        {
            if (File.ReadAllBytes(file).AsSpan().SequenceEqual(Bytes(text))) return true;
        }
        return false;
    }

    private static (UndoTreeListing Listing, Dictionary<string, byte[]> Contents) AUnit()
    {
        byte[] page = Bytes(TheUnitPage);
        string sha = UndoCheck.Sha(page);
        return (new UndoTreeListing([], [("index.md", sha)]), new Dictionary<string, byte[]>(StringComparer.Ordinal) { [sha] = page });
    }

    private UndoSwapTarget MakeUnitTwo()
    {
        (UndoTreeListing listing, Dictionary<string, byte[]> contents) = AUnit();
        return new UndoSwapTarget(_scribe.FullPath("A", UnitTwo), UnitTwo, null, null) { Change = new UndoSwapChange.MakeTree(listing, contents) };
    }

    // MARK: - Pages

    [Fact]
    public void AnEditIsNotPutBackOverAnotherProgramsChange()
    {
        Write(Edited, "Two.\n");
        UndoSwapResult.Refused refused = RefuseTheLast([Page(Edited, "Two.\n", "Two, edited.\n")], () => Write(Edited, "Someone else's.\n"));

        Assert.Equal("Someone else's.\n", Text(Edited));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
        string kept = Assert.Single(_scribe.StagedLeftovers("A"));
        Assert.Equal("Two.\n", File.ReadAllText(kept));
        Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.Hidden), "the page as it was is no longer hidden");
    }

    [Fact]
    public void ARemovedPageIsNotPutBackOverAFileAnotherProgramWrote()
    {
        Write(Removed, "Three.\n");
        UndoSwapResult.Refused refused = RefuseTheLast([Page(Removed, "Three.\n", null)], () => Write(Removed, "Someone else's.\n"));

        Assert.Equal("Someone else's.\n", Text(Removed));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
        Assert.Equal("Three.\n", File.ReadAllText(Assert.Single(_scribe.StagedLeftovers("A"))));
    }

    [Fact]
    public void ANewPageAnotherProgramChangedIsNotRemoved()
    {
        UndoSwapResult.Refused refused = RefuseTheLast([Page(Made, null, "Four.\n")], () => Write(Made, "Someone else's.\n"));

        Assert.Equal("Someone else's.\n", Text(Made));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
    }

    /// <summary>An edited page another program has deleted goes back: there is nothing there to replace.</summary>
    [Fact]
    public void AnEditedPageThatIsGoneIsPutBack()
    {
        Write(Edited, "Two.\n");
        UndoSwapResult.Refused refused = RefuseTheLast([Page(Edited, "Two.\n", "Two, edited.\n")], () => _scribe.WritePage("A", Edited, null));

        Assert.False(refused.LeftPartWay);
        Assert.Equal("Two.\n", Text(Edited));
        Assert.False(File.GetAttributes(_scribe.FullPath("A", Edited)).HasFlag(FileAttributes.Hidden), "the page came back hidden");
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    [Fact]
    public void AnUndisturbedStepIsStillPutBackWhole()
    {
        Write(Edited, "Two.\n");
        Write(Removed, "Three.\n");
        UndoSwapResult.Refused refused = RefuseTheLast(
            [Page(Edited, "Two.\n", "Two, edited.\n"), Page(Removed, "Three.\n", null), Page(Made, null, "Four.\n"), MakeUnitTwo()], () => { });

        Assert.False(refused.LeftPartWay);
        Assert.Equal("Two.\n", Text(Edited));
        Assert.Equal("Three.\n", Text(Removed));
        Assert.Null(Text(Made));
        Assert.False(Directory.Exists(_scribe.FullPath("A", UnitTwo)));
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    // MARK: - Folders

    [Fact]
    public void ANewFolderAnotherProgramWroteInIsNotRemoved()
    {
        UndoSwapResult.Refused refused = RefuseTheLast([MakeUnitTwo()], () => Write(TheirsInUnitTwo, "Someone else's.\n"));

        Assert.Equal("Someone else's.\n", Text(TheirsInUnitTwo));
        Assert.Equal(TheUnitPage, Text(UnitTwo + "/index.md"));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    /// <summary>A file written in the folder just as it is renamed away to be removed: looked at again where it now is, it goes back to its place.</summary>
    [Fact]
    public void AFileWrittenInANewFolderAsItIsTakenBackIsKept()
    {
        string place = _scribe.FullPath("A", UnitTwo);
        bool swapped = false;
        bool written = false;
        var seams = new UndoSeams
        {
            EachRename = (from, _) =>
            {
                if (!swapped || written || from != place) return;
                written = true;
                Write(TheirsInUnitTwo, "Someone else's.\n");
            },
        };
        UndoSwapResult.Refused refused = RefuseTheLast([MakeUnitTwo()], () => swapped = true, seams);

        Assert.True(written, "the folder was never renamed away");
        Assert.Equal("Someone else's.\n", Text(TheirsInUnitTwo));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    /// <summary>A folder taken in whole never goes back to the staging folder, which its caller removes, once another program wrote in it.</summary>
    [Fact]
    public void AFolderTakenInThatAnotherProgramWroteInStaysAtItsPlace()
    {
        const string Staging = "courses/TST1O/staging/Unit 2";
        Write(Staging + "/index.md", TheUnitPage);
        string staged = _scribe.FullPath("A", Staging);
        string sha = UndoTreeReading.Read(staged, UndoListingRule.EveryItem).ListingSha!;
        var takenIn = new UndoSwapTarget(_scribe.FullPath("A", UnitTwo), UnitTwo, null, null) { Change = new UndoSwapChange.TakeInTree(staged, sha) };

        UndoSwapResult.Refused refused = RefuseTheLast([takenIn], () => Write(TheirsInUnitTwo, "Someone else's.\n"));

        Assert.Equal("Someone else's.\n", Text(TheirsInUnitTwo));
        Assert.True(refused.LeftPartWay, "the step was called wholly put back");
        Assert.False(Directory.Exists(staged), "it went back to the staging folder");
    }

    [Fact]
    public void AnUndisturbedFolderTakenInGoesBackToItsStagingFolder()
    {
        const string Staging = "courses/TST1O/staging/Unit 2";
        Write(Staging + "/index.md", TheUnitPage);
        string staged = _scribe.FullPath("A", Staging);
        string sha = UndoTreeReading.Read(staged, UndoListingRule.EveryItem).ListingSha!;
        var takenIn = new UndoSwapTarget(_scribe.FullPath("A", UnitTwo), UnitTwo, null, null) { Change = new UndoSwapChange.TakeInTree(staged, sha) };

        UndoSwapResult.Refused refused = RefuseTheLast([takenIn], () => { });

        Assert.False(refused.LeftPartWay);
        Assert.True(File.Exists(Path.Combine(staged, "index.md")));
        Assert.False(Directory.Exists(_scribe.FullPath("A", UnitTwo)));
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    /// <summary>A folder the step itself made inside its new folder, for a page it moved there, is not another program's change.</summary>
    [Fact]
    public void AFolderTheStepMadeInsideItsNewFolderIsNotAnotherProgramsChange()
    {
        Write(Edited, "Two.\n");
        (UndoTreeListing listing, Dictionary<string, byte[]> contents) = AUnit();
        var ops = new JsonArray();
        var blobs = new List<byte[]>();
        (JsonObject first, List<byte[]> firstBlobs) = UndoKindsForTheCases.Tree("createTree", UnitTwo, listing, contents.Values);
        (JsonObject last, _) = UndoKindsForTheCases.Tree("createTree", UnitThree, listing, contents.Values);
        ops.Add(first);
        ops.Add(UndoKindsForTheCases.MoveFile(Edited, UnitTwo + "/Lessons/Day 2.md", Bytes("Two.\n")));
        ops.Add(last);
        blobs.AddRange(firstBlobs);
        string unitThree = _scribe.FullPath("A", UnitThree);
        bool moved = false;
        var seams = new UndoSeams
        {
            BeforeEachSwap = (_, path) =>
            {
                if (path != unitThree) return;
                moved = Text(UnitTwo + "/Lessons/Day 2.md") == "Two.\n";
                Write(UnitThree + "/theirs.md", "Someone else's.\n");
            },
        };

        UndoOutcome outcome = _scribe.Door(seams).Perform(_scribe.OpsDraft("A", ops, blobs));

        Assert.Equal("changedSince", outcome.Word);
        Assert.True(moved, "the page had not been moved into the new folder");
        Assert.False(outcome.LeftPartWay, "the step was not wholly put back");
        Assert.Equal("Two.\n", Text(Edited));
        Assert.False(Directory.Exists(_scribe.FullPath("A", UnitTwo)));
        Assert.Equal("Someone else's.\n", Text(UnitThree + "/theirs.md"));
        Assert.Empty(_scribe.StagedLeftovers("A"));
    }

    // MARK: - Undo, Redo and recovery

    /// <summary>A step that edits, removes and makes a page, with one more edit that the Undo reaches last.</summary>
    private long AStepOfEveryPageKind()
    {
        Write(Gate, "One.\n");
        Write(Edited, "Two.\n");
        Write(Removed, "Three.\n");
        return _scribe.Step("A", [(Gate, Bytes("One, edited.\n")), (Edited, Bytes("Two, edited.\n")), (Removed, null), (Made, Bytes("Four.\n"))])!.Value;
    }

    /// <summary>Another program writes at each of the three pages, then the last page is open elsewhere.</summary>
    private UndoOutcome AnUndoLeftPartWay(long pid)
    {
        FileStream? holder = null;
        string lastPath = "";
        try
        {
            var seams = new UndoSeams
            {
                BeforeEachSwap = (index, path) =>
                {
                    if (index != 3) return;
                    lastPath = path;
                    foreach (string place in new[] { Gate, Edited, Removed, Made })
                    {
                        if (_scribe.FullPath("A", place) != path) Write(place, "Someone else's, at " + place + "\n");
                    }
                    holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                },
            };
            return _scribe.Door(seams, pid).Undo();
        }
        finally
        {
            holder?.Dispose();
            Assert.Contains(lastPath, new[] { _scribe.FullPath("A", Gate), _scribe.FullPath("A", Made) });
        }
    }

    /// <summary>Every page another program wrote still holds what it wrote.</summary>
    private void TheirPagesAreAllThere(string when)
    {
        int theirs = 0;
        foreach (string place in new[] { Gate, Edited, Removed, Made })
        {
            if (Text(place) == "Someone else's, at " + place + "\n") theirs++;
        }
        Assert.True(theirs == 3, $"{when}: {theirs} of the 3 pages another program wrote are left");
    }

    /// <summary>
    /// An Undo left part way, then Undo and Redo pressed again: the step is
    /// settled and nothing another program wrote, and nothing the pages held
    /// before the put-back, is lost.
    /// </summary>
    [Fact]
    public void AnUndoLeftPartWayThenUndoAndRedoAgainLoseNothing()
    {
        long seq = AStepOfEveryPageKind();
        Assert.Equal("fileIsInUse", AnUndoLeftPartWay(Environment.ProcessId).Word);
        TheirPagesAreAllThere("after the Undo");
        Assert.Equal(UndoStepState.Undoing, _scribe.Fold().Steps[seq].State);

        _scribe.Door().Undo();
        TheirPagesAreAllThere("after a second Undo");
        _scribe.Door().Redo();
        TheirPagesAreAllThere("after a Redo");
        Assert.True(HeldSomewhere("Two, edited.\n"), "the edited page as it was is lost");
        Assert.NotEqual(UndoStepState.Undoing, _scribe.Fold().Steps[seq].State);
    }

    /// <summary>The same left by a process that then died, the list read again from the disk and recovered by another.</summary>
    [Fact]
    public void RecoverySettlesAnUndoLeftPartWayAndKeepsTheirPages()
    {
        long seq = AStepOfEveryPageKind();
        Assert.Equal("fileIsInUse", AnUndoLeftPartWay(UndoScribe.AProcessThatIsGone).Word);

        _scribe.Door().Recover();

        TheirPagesAreAllThere("after recovery");
        Assert.True(HeldSomewhere("Two, edited.\n"), "the edited page as it was is lost");
        Assert.Equal(UndoStepState.Interrupted, _scribe.Fold().Steps[seq].State);
        Assert.Contains(_scribe.TrailLines, line => line.Event == Plantoir.Core.Scripting.ActivityTrail.Event.UndoRolledBack);
    }

    /// <summary>A step's process killed with its pages swapped in, another program writing at each before the next start: recovery overwrites and deletes nothing of theirs.</summary>
    [Fact]
    public void AStepKilledPartWayThenChangedByAnotherProgramIsSettledWithoutLosingIt()
    {
        Write(Gate, "One.\n");
        Write(Edited, "Two.\n");
        Write(Removed, "Three.\n");
        var seams = new UndoSeams { StopsHere = (point, index) => point == "beforeSwap" && index == 3 };
        UndoStepDraft draft = _scribe.Draft("A", [(Edited, Bytes("Two, edited.\n")), (Removed, null), (Made, Bytes("Four.\n")), (Gate, Bytes("One, edited.\n"))]);
        UndoOutcome stopped = _scribe.Door(seams, UndoScribe.AProcessThatIsGone).Perform(draft);
        Assert.Equal(UndoOutcomeKind.StoppedByATest, stopped.Kind);
        long seq = _scribe.Fold().Steps.Keys.Max();
        foreach (string place in new[] { Edited, Removed, Made }) Write(place, "Someone else's, at " + place + "\n");

        _scribe.Door().Recover();

        TheirPagesAreAllThere("after recovery");
        Assert.Equal("One.\n", Text(Gate));
        Assert.True(HeldSomewhere("Two.\n"), "the edited page as it was is lost");
        Assert.True(HeldSomewhere("Three.\n"), "the removed page is lost");
        Assert.Equal(UndoStepState.Interrupted, _scribe.Fold().Steps[seq].State);
    }

    /// <summary>A new folder another program wrote in, left by a process that then died: recovery keeps the folder and the file.</summary>
    [Fact]
    public void RecoveryKeepsANewFolderAnotherProgramWroteIn()
    {
        (UndoTreeListing listing, Dictionary<string, byte[]> contents) = AUnit();
        (JsonObject first, List<byte[]> blobs) = UndoKindsForTheCases.Tree("createTree", UnitTwo, listing, contents.Values);
        (JsonObject last, _) = UndoKindsForTheCases.Tree("createTree", UnitThree, listing, contents.Values);
        string unitThree = _scribe.FullPath("A", UnitThree);
        var seams = new UndoSeams
        {
            BeforeEachSwap = (_, path) =>
            {
                if (path != unitThree) return;
                Write(TheirsInUnitTwo, "Someone else's.\n");
                Write(UnitThree + "/theirs.md", "Someone else's.\n");
            },
        };
        UndoOutcome outcome = _scribe.Door(seams, UndoScribe.AProcessThatIsGone).Perform(_scribe.OpsDraft("A", new JsonArray(first, last), blobs));
        Assert.True(outcome.LeftPartWay, "the step was called wholly put back");

        _scribe.Door().Recover();

        Assert.Equal("Someone else's.\n", Text(TheirsInUnitTwo));
        Assert.Equal(TheUnitPage, Text(UnitTwo + "/index.md"));
        Assert.Equal("Someone else's.\n", Text(UnitThree + "/theirs.md"));
        Assert.Empty(_scribe.StagedLeftovers("A"));
        Assert.Equal(UndoStepState.Interrupted, _scribe.Fold().Steps[outcome.Seq!.Value].State);
    }
}
