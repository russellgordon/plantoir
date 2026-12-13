using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W-U4c-4 (the Windows copy of the mac's U4c-4,
/// <c>UndoLockedTreeTests.swift</c>): a folder of locked files (a reference
/// course, locked by <see cref="ReferenceLock"/>'s deny entries) is taken out
/// whole.
///
/// <para>The lock is lifted only inside the folder already renamed to its
/// <c>-gone</c> name, once every change of the step has gone in, then the
/// folder is deleted: nothing of it is left behind. A step that is refused
/// or set back leaves every lock as it was. Recovery finishing a delete that
/// was cut short lifts the lock the same way, and so does the delete of an
/// earlier <c>-gone</c> leftover.</para>
///
/// <para>Every test unlocks everything under its root in <see cref="Dispose"/>,
/// whatever happened, so a failing run never leaves locked files behind.</para>
/// </summary>
[Collection(ReferenceDiskCollection.Name)]
public sealed class UndoLockedTreeTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-locked-tree-");
    private const string PlacePath = "courses/ICS3U";
    private static readonly string[] LockedPaths = ["section1/index.md", "Concepts/Loops.md"];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CoursesFolder => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(CoursesFolder, "ICS3U");

    // ---- Initializer ---------------------------------------------------------------

    public UndoLockedTreeTests()
    {
        Directory.CreateDirectory(CoursesFolder);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        // Every lock this test set, on every path, before anything is removed.
        ReferenceLock.Unlock(_root);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static Dictionary<string, byte[]> TheFiles() => new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Encoding.UTF8.GetBytes("{\"course_code\": \"ICS3U\"}\n"),
        ["section1/index.md"] = Encoding.UTF8.GetBytes("# Section 1\n"),
        ["Concepts/Loops.md"] = Encoding.UTF8.GetBytes("Loops repeat.\n"),
    };

    /// <summary>Three files in two folders.</summary>
    private static Dictionary<string, byte[]> BuildFiles(string folder)
    {
        Dictionary<string, byte[]> files = TheFiles();
        foreach ((string path, byte[] bytes) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
        return files;
    }

    /// <summary>Locks the folder as a reference course is locked: every page, never <c>course_config.json</c>.</summary>
    private static void Lock(string folder)
    {
        ReferenceLock.Lock(folder);
        foreach (string path in LockedPaths)
            Assert.True(ReferenceLock.IsLocked(UndoTreeReading.Under(folder, path)), $"{path} did not lock");
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, null);

    /// <summary>A folder made as one <c>createTree</c>, then its pages locked.</summary>
    private Dictionary<string, byte[]> MakeALockedTree(UndoForThisProcess list)
    {
        Dictionary<string, byte[]> files = TheFiles();
        var step = new UndoActionStep(new UndoStepMaker("sheet", "newCourse"), Folder, "ICS3U", null, holds: "course", undo: list);
        step.MakeTree(Place, ["Concepts", "section1"], files);
        step.Make();
        Lock(Place);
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

    /// <summary>Anything under the working folder carrying a staged name of the door's.</summary>
    private List<string> StagedNamesLeft()
    {
        var found = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(entry).Contains(UndoSwap.StagedMarker, StringComparison.Ordinal)) found.Add(entry);
        }
        return found;
    }

    /// <summary>The <c>-gone</c> name a folder taken out under this label is deleted from.</summary>
    private string GonePath(string label) => UndoSwap.GonePath(UndoSwap.BesidePath(Place, label, "orig"));

    /// <summary>A take-out of the folder at its place, as an Undo of its <c>createTree</c> makes it.</summary>
    private UndoSwapTarget TakeOutTarget() =>
        new(Place, PlacePath, null, null) { Change = new UndoSwapChange.TakeTree(UndoTreeReading.Read(Place, UndoListingRule.EveryItem).ListingSha!) };

    // ---- Taken out whole ---------------------------------------------------------------

    /// <summary>
    /// 1. Undo of a made tree with two locked pages leaves nothing at the
    /// place, and no <c>-orig</c> or <c>-gone</c> folder anywhere.
    /// </summary>
    [Fact]
    public void UndoTakesOutALockedTreeWhole()
    {
        UndoForThisProcess list = List();
        MakeALockedTree(list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.False(Directory.Exists(Place), "Undo left the folder");
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 2. A step that also changes a second file, whose swap is refused: the
    /// take-out is set back, the folder is back at its place, and both pages
    /// still carry the lock. Green before W-U4c-4 too: a guard against a lift
    /// anywhere but inside the <c>-gone</c> folder.
    /// </summary>
    [Fact]
    public void ARefusedStepLeavesEveryLockAsItWas()
    {
        Dictionary<string, byte[]> files = BuildFiles(Place);
        Lock(Place);
        string other = Path.Combine(CoursesFolder, "notes.md");
        File.WriteAllText(other, "before\n");
        var targets = new List<UndoSwapTarget>
        {
            TakeOutTarget(),
            new(other, "courses/notes.md", Encoding.UTF8.GetBytes("before\n"), Encoding.UTF8.GetBytes("after\n")),
        };
        var seams = new UndoSeams
        {
            BeforeEachSwap = (index, path) =>
            {
                if (index == 1) File.WriteAllText(path, "changed by another program\n");
            },
        };

        UndoSwapResult result = UndoSwap.Swap(targets, "4-undo", Folder, seams);

        UndoSwapResult.Refused refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.False(refused.LeftPartWay);
        SameFiles(files, FilesInside(Place));
        foreach (string path in LockedPaths)
            Assert.True(ReferenceLock.IsLocked(UndoTreeReading.Under(Place, path)), $"{path} lost its lock");
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 3. Stopped between the rename to <c>-gone</c> and the end of the
    /// delete, with locked pages inside: recovery's tidy finishes the delete,
    /// and nothing is left.
    /// </summary>
    [Fact]
    public void RecoveryFinishesTheDeleteOfALockedTree()
    {
        BuildFiles(Place);
        Lock(Place);
        UndoSwapTarget target = TakeOutTarget();
        var seams = new UndoSeams { StopsHere = (point, index) => point == "whileDeletingAFolder" };

        Assert.IsType<UndoSwapResult.StoppedByATest>(UndoSwap.Swap([target], "4-undo", Folder, seams));
        string gone = GonePath("4-undo");
        Assert.True(ReferenceLock.IsLocked(UndoTreeReading.Under(gone, LockedPaths[0])));

        Assert.True(UndoSwap.TidyLeftovers(4, [PlacePath], Folder));

        Assert.False(Directory.Exists(Place));
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 4. An earlier <c>-gone</c> leftover of locked pages under the same
    /// label is deleted before the new rename, and the new folder goes too.
    /// </summary>
    [Fact]
    public void AnEarlierLockedLeftoverIsDeletedFirst()
    {
        BuildFiles(Place);
        Lock(Place);
        string leftover = GonePath("4-undo");
        BuildFiles(leftover);
        Lock(leftover);
        UndoSwapTarget target = TakeOutTarget();

        Assert.IsType<UndoSwapResult.Swapped>(UndoSwap.Swap([target], "4-undo", Folder));

        Assert.False(Directory.Exists(Place));
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 5. Redo after test 1 makes the folder again from the list, byte for
    /// byte and unlocked, with nothing left beside it.
    /// </summary>
    [Fact]
    public void RedoMakesTheFolderAgainUnlocked()
    {
        UndoForThisProcess list = List();
        Dictionary<string, byte[]> files = MakeALockedTree(list);
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);

        SameFiles(files, FilesInside(Place));
        foreach (string path in LockedPaths)
            Assert.False(ReferenceLock.IsLocked(UndoTreeReading.Under(Place, path)), $"{path} came back locked");
        Assert.Empty(StagedNamesLeft());
    }
}
