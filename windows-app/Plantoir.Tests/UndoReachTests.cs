using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E8 (the mac's u7-18): a step's working folder is found at its own
/// path, or else at the ONE folder in File ▸ Open Recent carrying its id,
/// never in a Recycle Bin or on a drive not connected; the menu, recovery and
/// the lease all read the folder so reached.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoReachTests : IDisposable
{
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-reach-");
    private readonly List<string> _said = [];

    public UndoReachTests()
    {
        UndoReach.Diagnostic = _said.Add;
    }

    public void Dispose()
    {
        UndoReach.Recents = () => [];
        UndoReach.Diagnostic = null;
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>A folder carrying the step's id: a copy of the step's folder-id file.</summary>
    private string CopyOfTheId(EditUndoFolder from, string at)
    {
        Directory.CreateDirectory(Path.Combine(at, "courses", ".internal"));
        File.Copy(Path.Combine(from.Folder, "courses", ".internal", "folder-id"), Path.Combine(at, "courses", ".internal", "folder-id"));
        return at;
    }

    private static UndoStep NewestStep(EditUndoFolder folder)
    {
        UndoJournal journal = folder.List.Journal;
        UndoFolded folded = journal.Read().Folded;
        return folded.Steps[folded.Steps.Keys.Max()].Step;
    }

    /// <summary>
    /// The window's own folder, moved and reopened (so in Open Recent): Undo
    /// is offered there, judged with the new place, and moves the page there.
    /// MUST FAIL with the menu reading the step's own path.
    /// </summary>
    [Fact]
    public async Task TheWindowsOwnFolderMovedAndReopenedIsReached()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        string moved = Path.Combine(_root, "A moved");
        Directory.Move(folder.Folder, moved);
        UndoReach.Recents = () => [moved];
        var menu = new EditUndoMenu(() => moved, candidate => folder.List);

        await menu.Refresh();
        UndoMenuJudged undo = menu.Last.Undo;

        Assert.True(undo.IsEnabled);
        Assert.Equal(moved, undo.WorkingFolder);
        EditUndoChoice choice = await menu.Choose(true, menu.Shown(new UndoMenuFront(moved, "TST1O")).Undo, null);
        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(Path.Combine(moved, "courses", "TST1O", "section1", "One.md")));
    }

    /// <summary>Recovery and the lease read the folder so reached. MUST FAIL with recovery reading the step's own path.</summary>
    [Fact]
    public void RecoveryAndTheLeaseReachTheSameFolder()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        string moved = Path.Combine(_root, "A moved");
        Directory.Move(folder.Folder, moved);
        UndoReach.Recents = () => [moved];
        UndoStep step = NewestStep(folder);

        string? root = UndoRecovery.RootOf(step, folder.List.Journal);

        Assert.Equal(moved, root);
        Assert.Equal(moved, Assert.Single(UndoStepLease.Of(step, root)).FolderPath);
    }

    /// <summary>The step's own path wins over a recent carrying the id. MUST FAIL with the recents looked at first.</summary>
    [Fact]
    public void TheStepsOwnPathIsPreferred()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        string copy = CopyOfTheId(folder, Path.Combine(_root, "Copy"));

        Assert.Equal(folder.Folder, UndoReach.Root(NewestStep(folder).WorkingFolder!, [copy], TimeProvider.System));
    }

    /// <summary>Two recents carrying the id: not reached, and the support-log line says two, once. MUST FAIL with the first taken.</summary>
    [Fact]
    public void TwoRecentsWithTheIdAreNotReached()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        UndoWorkingFolder working = NewestStep(folder).WorkingFolder!;
        string one = CopyOfTheId(folder, Path.Combine(_root, "One"));
        string two = CopyOfTheId(folder, Path.Combine(_root, "Two"));
        Directory.Delete(folder.Folder, recursive: true);

        Assert.Null(UndoReach.Root(working, [one, two], TimeProvider.System));
        Assert.Null(UndoReach.Root(working, [one, two], TimeProvider.System));
        Assert.Equal(["undo could not reach the working folder of a step: not at its own path; 2 recent folders carry its id"], _said);
    }

    /// <summary>A recent inside a Recycle Bin is never reached. MUST FAIL with a Recycle Bin entry taken.</summary>
    [Fact]
    public void ARecycleBinPathIsNotReached()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        UndoWorkingFolder working = NewestStep(folder).WorkingFolder!;
        string binned = CopyOfTheId(folder, Path.Combine(_root, "$Recycle.Bin", "S-1-5-21", "$R0A1B2C"));
        Directory.Delete(folder.Folder, recursive: true);

        Assert.Null(UndoReach.Root(working, [binned], TimeProvider.System));
    }

    /// <summary>
    /// A recent on a drive letter not present is passed over, and the one
    /// recent that is there is reached. Holds by construction: a folder on a
    /// drive not connected does not exist, so it carries no id (E8 review LOW 3).
    /// </summary>
    [Fact]
    public void ADriveLetterNotPresentIsPassedOver()
    {
        var folder = new EditUndoFolder(_root, "A");
        folder.Make("addSection", "TST1O", "One");
        UndoWorkingFolder working = NewestStep(folder).WorkingFolder!;
        string moved = Path.Combine(_root, "A moved");
        Directory.Move(folder.Folder, moved);
        var present = new HashSet<char>();
        foreach (DriveInfo drive in DriveInfo.GetDrives()) present.Add(char.ToUpperInvariant(drive.Name[0]));
        char absent = 'Z';
        while (present.Contains(absent)) absent--;

        Assert.Equal(moved, UndoReach.Root(working, [absent + @":\Courses\A moved", moved], TimeProvider.System));
    }
}
