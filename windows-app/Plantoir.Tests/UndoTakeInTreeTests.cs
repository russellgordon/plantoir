using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W-U4c-1 (the Windows copy of the mac's U4c-1,
/// <c>UndoTakeInTreeTests.swift</c>): a folder already made on disk under a
/// staged name (a course setup.ps1 has just built, a copy, an unpacked
/// import) is taken in as ONE <c>createTree</c> at its place.
///
/// <para>The listing and every file's bytes go into the list's content
/// store one file at a time, read from the disk; the step never holds a
/// file's bytes in memory. The change itself is one rename of the staged
/// folder onto its place, which never replaces anything there; the place
/// is re-checked first and the placed folder read once after. A file in the
/// staged folder changed (or gone) after planning refuses the step;
/// refused, the staged folder is left exactly where and as it was. Undo and
/// Redo are <c>createTree</c>'s own.</para>
///
/// <para>Every test runs the door LIVE unless it says otherwise, as W11 will.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoTakeInTreeTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-take-in-");
    private readonly List<UndoTrailLine> _trail = [];
    private const string PlacePath = "courses/ICS3U";
    private static readonly DateTime StagedMadeAt = new(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CoursesFolder => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(CoursesFolder, "ICS3U");
    private string Staged => Path.Combine(CoursesFolder, ".ICS3U.setup-staging");

    // ---- Initializer ---------------------------------------------------------------

    public UndoTakeInTreeTests()
    {
        Directory.CreateDirectory(CoursesFolder);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    private UndoActionStep NewStep(UndoForThisProcess list) =>
        new(new UndoStepMaker("sheet", "newCourse"), Folder, "ICS3U", null, holds: "course", undo: list);

    /// <summary>Three files in two folders, built where setup.ps1 would build them.</summary>
    private Dictionary<string, byte[]> BuildTheStagedFolder()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["course_config.json"] = Encoding.UTF8.GetBytes("{\"course_code\": \"ICS3U\"}\n"),
            ["section1/index.md"] = Encoding.UTF8.GetBytes("# Section 1\n"),
            ["Concepts/Loops.md"] = Encoding.UTF8.GetBytes("Loops repeat.\n"),
        };
        foreach ((string path, byte[] bytes) in files)
        {
            string full = UndoTreeReading.Under(Staged, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
        Directory.SetCreationTimeUtc(Staged, StagedMadeAt);
        return files;
    }

    /// <summary>Every file under a folder and its bytes, by its path inside (<c>/</c>-separated).</summary>
    private static Dictionary<string, byte[]> FilesInside(string folder)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return found;
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            found[Path.GetRelativePath(folder, file).Replace('\\', '/')] = File.ReadAllBytes(file);
        return found;
    }

    private static void SameFiles(Dictionary<string, byte[]> expected, Dictionary<string, byte[]> actual)
    {
        var expectedNames = new List<string>(expected.Keys);
        var actualNames = new List<string>(actual.Keys);
        expectedNames.Sort(StringComparer.Ordinal);
        actualNames.Sort(StringComparer.Ordinal);
        Assert.Equal(expectedNames, actualNames);
        foreach ((string path, byte[] bytes) in expected) Assert.Equal(bytes, actual[path]);
    }

    /// <summary>Anything under the working folder carrying a staged name of the door's, or the staged folder itself.</summary>
    private List<string> StagedNamesLeft()
    {
        var found = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(entry);
            if (name.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal) || name.EndsWith(".setup-staging", StringComparison.Ordinal))
                found.Add(entry);
        }
        return found;
    }

    private List<JsonObject> AppliedSteps()
    {
        var steps = new List<JsonObject>();
        foreach (JsonObject begin in WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder)) steps.Add(begin["step"]!.AsObject());
        return steps;
    }

    /// <summary>Every begin line on the list, applied or not.</summary>
    private int BeginLines()
    {
        int count = 0;
        if (!Directory.Exists(ListFolder)) return count;
        foreach (string segment in Directory.EnumerateFiles(ListFolder, "journal-*.jsonl"))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") count++;
            }
        }
        return count;
    }

    private UndoSwapTarget TakeInTarget(string listingSha) =>
        new(Place, PlacePath, null, null) { Change = new UndoSwapChange.TakeInTree(Staged, listingSha) };

    // ---- Taken in whole ----------------------------------------------------------------

    /// <summary>
    /// 1. The staged folder is at its place with identical bytes, nothing is
    /// left at the staged place, and the list holds ONE step of ONE
    /// <c>createTree</c> whose listing is the folder's, with every listed
    /// file's content in the store.
    /// </summary>
    [Fact]
    public void AStagedFolderIsTakenInAsOneCreateTree()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        UndoForThisProcess list = List();
        UndoActionStep step = NewStep(list);

        step.TakeInTree(Staged, Place);
        step.Make();

        SameFiles(files, FilesInside(Place));
        Assert.False(Directory.Exists(Staged), "the staged folder was left");
        JsonObject applied = Assert.Single(AppliedSteps());
        JsonObject op = Assert.Single(applied["ops"]!.AsArray())!.AsObject();
        Assert.Equal(UndoOp.CreateTree, (string)op["kind"]!);
        Assert.Equal(PlacePath, (string)op["path"]!);
        string listingSha = UndoTreeReading.Read(Place, UndoListingRule.EveryItem).ListingSha!;
        Assert.Equal(listingSha, (string)op["listingSha"]!);
        byte[] listingBytes = list.Journal.Blob(listingSha)!;
        UndoTreeListing listing = UndoTreeListing.Parse(listingBytes)!;
        Assert.Equal(3, listing.Files.Count);
        foreach ((string path, string sha) in listing.Files)
            Assert.Equal(files[path], list.Journal.Blob(sha));
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 2. Forward is ONE rename: the folder at its place is the staged folder
    /// itself (its creation time kept), never a copy or a rebuild from the
    /// blobs, which would be made now.
    /// </summary>
    [Fact]
    public void ForwardIsARenameOfTheStagedFolder()
    {
        BuildTheStagedFolder();
        UndoActionStep step = NewStep(List());

        step.TakeInTree(Staged, Place);
        step.Make();

        Assert.Equal(StagedMadeAt, Directory.GetCreationTimeUtc(Place));
    }

    /// <summary>
    /// 3. Memory: the step holds no file's bytes for a taken-in tree; its
    /// planned tree names the staged place and keeps no contents, and its
    /// listing was read (hashed) from the disk at planning.
    /// </summary>
    [Fact]
    public void APlannedTakeInHoldsNoFilesBytes()
    {
        BuildTheStagedFolder();
        UndoActionStep step = NewStep(List());

        step.TakeInTree(Staged, Place);

        var tree = Assert.Single(step.PlannedTrees);
        Assert.Empty(tree.Contents);
        Assert.Equal(Path.GetFullPath(Staged), tree.TakenInFrom);
        Assert.Equal(UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha, tree.Listing.Sha);
    }

    // ---- Refused, the staged folder untouched ------------------------------------------

    /// <summary>
    /// 4. Something at the place by the time the step is made: refused as a
    /// change since, the staged folder and what is at the place untouched,
    /// and nothing on the list to undo.
    /// </summary>
    [Fact]
    public void SomethingAtThePlaceRefusesAndLeavesTheStagedFolder()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        UndoActionStep step = NewStep(List());
        step.TakeInTree(Staged, Place);
        Directory.CreateDirectory(Place);
        File.WriteAllText(Path.Combine(Place, "theirs.md"), "theirs\n");

        UndoStepRefusedException refused = Assert.Throws<UndoStepRefusedException>(step.Make);

        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.Equal(PlacePath, refused.Refusal.Path);
        SameFiles(files, FilesInside(Staged));
        SameFiles(new Dictionary<string, byte[]> { ["theirs.md"] = Encoding.UTF8.GetBytes("theirs\n") }, FilesInside(Place));
        Assert.Empty(AppliedSteps());
    }

    /// <summary>
    /// 4b. The place re-checked at the rename itself: a place taken after the
    /// check is refused as a change since, and the staged folder stays where
    /// it is.
    /// </summary>
    [Fact]
    public void TheSwapRechecksThatThePlaceIsFree()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        string listingSha = UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha!;
        Directory.CreateDirectory(Place);

        UndoSwapResult result = UndoSwap.Swap([TakeInTarget(listingSha)], "1-apply", Folder);

        UndoSwapResult.Refused refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.Equal(PlacePath, refused.Refusal.Path);
        SameFiles(files, FilesInside(Staged));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Place));
    }

    /// <summary>
    /// 5. A file in the staged folder changed after planning and before the
    /// make: refused as a change since, the place still free, the staged
    /// folder holding what it holds now. Judged by content, never times.
    /// </summary>
    [Fact]
    public void AStagedFileChangedAfterPlanningRefusesTheStep()
    {
        BuildTheStagedFolder();
        UndoActionStep step = NewStep(List());
        step.TakeInTree(Staged, Place);
        File.WriteAllText(Path.Combine(Staged, "section1", "index.md"), "# Section 1, changed\n");
        Dictionary<string, byte[]> stagedNow = FilesInside(Staged);

        UndoStepRefusedException refused = Assert.Throws<UndoStepRefusedException>(step.Make);

        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.Equal(PlacePath, refused.Refusal.Path);
        Assert.False(Directory.Exists(Place), "the place was taken");
        SameFiles(stagedNow, FilesInside(Staged));
        Assert.Empty(AppliedSteps());
        Assert.Equal(0, BeginLines());
    }

    /// <summary>
    /// 5a. A file of the staged folder gone by the time its bytes are copied
    /// into the store is a change since too (the mac's U4c-5, LOW 1), never
    /// "the list could not take the step": the place stays free.
    /// </summary>
    [Fact]
    public void AStagedFileGoneAtTheCopyRefusesTheStepAsAChangeSince()
    {
        BuildTheStagedFolder();
        UndoActionStep step = NewStep(List());
        step.TakeInTree(Staged, Place);
        File.Delete(Path.Combine(Staged, "Concepts", "Loops.md"));

        UndoStepRefusedException refused = Assert.Throws<UndoStepRefusedException>(step.Make);

        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.Equal(PlacePath, refused.Refusal.Path);
        Assert.False(Directory.Exists(Place), "the place was taken");
        Assert.True(Directory.Exists(Staged));
        Assert.Empty(AppliedSteps());
    }

    /// <summary>
    /// 5b. The swap judges the staged folder by its listing once it is at the
    /// place: one that no longer hashes to the planned listing goes back to
    /// its staged name, as it is, and is refused.
    /// </summary>
    [Fact]
    public void TheSwapRefusesAStagedFolderWhoseListingChanged()
    {
        BuildTheStagedFolder();
        string listingSha = UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha!;
        File.WriteAllText(Path.Combine(Staged, "extra.md"), "extra\n");

        UndoSwapResult result = UndoSwap.Swap([TakeInTarget(listingSha)], "1-apply", Folder);

        UndoSwapResult.Refused refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal.Kind);
        Assert.False(Directory.Exists(Place));
        Assert.True(File.Exists(Path.Combine(Staged, "extra.md")));
    }

    /// <summary>
    /// 4d. The folder the staged folder goes into cannot be made: refused with
    /// the staged folder left as it was, and a full disk is told apart from
    /// any other cause (#1068, ruling 222.1). MUST FAIL with the disk not told.
    /// </summary>
    [Theory]
    [InlineData(0x80070070, true)]    // the disk is full
    [InlineData(0x80070005, false)]   // access is denied
    public void AFolderTakenInWhoseParentCannotBeMadeSaysWhetherTheDiskIsFull(uint windowsSays, bool theDiskIsFull)
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        string listingSha = UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha!;
        var seams = new UndoSeams { AsTheFolderOfAMoveIsMade = () => throw new IOException("what Windows says", unchecked((int)windowsSays)) };

        UndoSwapResult result = UndoSwap.Swap([TakeInTarget(listingSha)], "1-apply", Folder, seams: seams);

        UndoSwapResult.Refused refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.Equal(UndoRefusalKind.CouldNotWrite, refused.Refusal.Kind);
        Assert.Equal(theDiskIsFull, refused.Refusal.DiskIsFull);
        SameFiles(files, FilesInside(Staged));
        Assert.False(Directory.Exists(Place));
    }

    /// <summary>
    /// 4c. Something put at the place in the instant between the re-check and
    /// the rename: the one rename never replaces it. Refused, what is at the
    /// place is as it was and the staged folder stays where it is.
    /// </summary>
    [Fact]
    public void APlaceTakenJustBeforeTheRenameIsNeverReplaced()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        string listingSha = UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha!;
        var seams = new UndoSeams
        {
            EachRename = (from, onto) =>
            {
                if (string.Equals(onto, Place, StringComparison.OrdinalIgnoreCase) && !File.Exists(Place)) File.WriteAllText(Place, "theirs\n");
            },
        };

        UndoSwapResult result = UndoSwap.Swap([TakeInTarget(listingSha)], "1-apply", Folder, seams);

        Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.True(File.Exists(Place), "what was put at the place was replaced");
        Assert.Equal("theirs\n", File.ReadAllText(Place));
        SameFiles(files, FilesInside(Staged));
    }

    /// <summary>
    /// 5c. A placed folder that cannot be read just after the rename (the
    /// mac's U4c-5, LOW 2): renamed back to its staged name and refused
    /// cannot tell now, which never clears the list.
    /// </summary>
    [Fact]
    public void APlacedFolderThatCannotBeReadGoesBackAndCannotTell()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        string listingSha = UndoTreeReading.Read(Staged, UndoListingRule.EveryItem).ListingSha!;
        var seams = new UndoSeams { CannotReadOnceTakenIn = path => true };

        UndoSwapResult result = UndoSwap.Swap([TakeInTarget(listingSha)], "1-apply", Folder, seams);

        UndoSwapResult.Refused refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.Equal(UndoRefusalKind.CannotTellNow, refused.Refusal.Kind);
        Assert.Equal(PlacePath, refused.Refusal.Path);
        Assert.False(Directory.Exists(Place));
        SameFiles(files, FilesInside(Staged));
    }

    // ---- Undo and Redo -------------------------------------------------------------------

    /// <summary>
    /// 6. Undo leaves nothing at the place and nothing staged; Redo makes the
    /// folder again from the list's content, byte for byte.
    /// </summary>
    [Fact]
    public void UndoTakesItOutAndRedoMakesItAgainFromTheList()
    {
        Dictionary<string, byte[]> files = BuildTheStagedFolder();
        UndoForThisProcess list = List();
        UndoActionStep step = NewStep(list);
        step.TakeInTree(Staged, Place);
        step.Make();

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place), "Undo left the folder");
        Assert.False(Directory.Exists(Staged), "Undo put it back staged");
        Assert.Empty(StagedNamesLeft());

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        SameFiles(files, FilesInside(Place));
        Assert.Empty(StagedNamesLeft());
    }

}
