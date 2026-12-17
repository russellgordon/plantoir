using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 W1 (Round 24, the mac's M1 and M7): each working folder has its own
/// list on disk, at <c>undo\folders\&lt;folder id&gt;\</c> (a step with no
/// working folder at <c>undo\no-folder\</c>), each a whole list with its own
/// lock; a change in one folder never cuts, bars, prunes or waits for
/// another's; launch recovery runs over every list and removes a list long
/// unused; and an outside assistant's change is made all or none but appends
/// no step to any list.
/// </summary>
public sealed class UndoListPerFolderTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-list-per-folder-");
    private readonly List<UndoTrailLine> _trail = [];

    private const string Day1 = "courses/ICS3U/section1/All Classes/Unit 1, Day 1.md";

    // MARK: - Computed properties

    private string StateUndo => Path.Combine(_root, "state", "undo");
    private string FolderA => Path.Combine(_root, "ICS3U Folder");
    private string FolderB => Path.Combine(_root, "Mathématiques 10");

    // MARK: - Functions

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoLists Lists() => new(StateUndo, _trail.Add);

    private static void AWorkingFolder(string folder)
    {
        string page = UndoDoor.FullPath(folder, Day1);
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "---\ntitle: Unit 1, Day 1\ndraft: true\n---\nThe lesson.\n");
        File.WriteAllText(Path.Combine(folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "");
    }

    private static string FolderId(string folder) =>
        File.ReadAllText(Path.Combine(folder, "courses", ".internal", "folder-id")).Trim();

    private static UndoActionStep Step(UndoLists lists, string folder, string madeBy = "menu") =>
        new(new UndoStepMaker(madeBy, "publishPages"), folder, "ICS3U", 1, lists: lists);

    private static void Publish(UndoLists lists, string folder, string text, string madeBy = "menu")
    {
        UndoActionStep step = Step(lists, folder, madeBy);
        step.Write(UndoDoor.FullPath(folder, Day1), text);
        step.Make();
    }

    private static List<JsonObject> Begins(string listFolder)
    {
        var begins = new List<JsonObject>();
        if (!Directory.Exists(listFolder)) return begins;
        foreach (string segment in Directory.EnumerateFiles(listFolder, "journal-*.jsonl"))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") begins.Add(read);
            }
        }
        return begins;
    }

    [Fact]
    public void EachFoldersListIsNamedByItsIdAndTheNoFolderListStandsApart()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();

        Publish(lists, FolderA, "A one\n");
        Publish(lists, FolderB, "B one\n");

        string listA = Path.Combine(StateUndo, "folders", FolderId(FolderA));
        string listB = Path.Combine(StateUndo, "folders", FolderId(FolderB));
        Assert.Single(Begins(listA));
        Assert.Single(Begins(listB));
        Assert.Empty(Begins(StateUndo));
        Assert.Equal(listA, lists.ForWorkingFolder(FolderA).Folder);
        Assert.Equal(Path.Combine(StateUndo, "no-folder"), lists.NoFolder().Folder);
        // Named by the id, never by the folder's own name.
        Assert.False(Directory.Exists(Path.Combine(StateUndo, "folders", "Mathématiques 10")));
        foreach (string listFolder in Directory.EnumerateDirectories(Path.Combine(StateUndo, "folders")))
        {
            Assert.True(Guid.TryParse(Path.GetFileName(listFolder), out _));
        }
    }

    [Fact]
    public void AStepInOneFolderLeavesAnotherFoldersRedo()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        Assert.Equal(UndoOutcomeKind.Undone, lists.ForWorkingFolder(FolderA).Door().Undo().Kind);

        Publish(lists, FolderB, "B one\n");

        Assert.Equal(UndoOutcomeKind.Redone, lists.ForWorkingFolder(FolderA).Door().Redo().Kind);
        Assert.Equal("A one\n", File.ReadAllText(UndoDoor.FullPath(FolderA, Day1)));
    }

    [Fact]
    public void AStepInOneFolderNeverWaitsForAnothersLock()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        Publish(lists, FolderB, "B one\n");
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task holder = Task.Run(() => lists.ForWorkingFolder(FolderA).Journal.WithLock(_ =>
        {
            held.Set();
            release.Wait(TimeSpan.FromSeconds(30));
        }));
        try
        {
            Assert.True(held.Wait(TimeSpan.FromSeconds(30)));
            Publish(lists, FolderB, "B two\n");
            Assert.Equal("B two\n", File.ReadAllText(UndoDoor.FullPath(FolderB, Day1)));
            Assert.Equal(2, Begins(lists.ForWorkingFolder(FolderB).Folder).Count);
        }
        finally
        {
            release.Set();
            holder.Wait(TimeSpan.FromSeconds(30));
        }
    }

    [Fact]
    public void LaunchRecoveryRunsOverEveryList()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        Publish(lists, FolderB, "B one\n");

        IReadOnlyList<string> recovered = lists.RecoverEveryListAtLaunch();

        Assert.Equal(2, recovered.Count);
        Assert.Contains(lists.ForWorkingFolder(FolderA).Folder, recovered);
        Assert.Contains(lists.ForWorkingFolder(FolderB).Folder, recovered);
    }

    [Fact]
    public void AListLongUnusedIsRemovedAndAListInUseStays()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        Publish(lists, FolderB, "B one\n");
        string listA = lists.ForWorkingFolder(FolderA).Folder;
        string listB = lists.ForWorkingFolder(FolderB).Folder;
        DateTime longAgo = DateTime.UtcNow - TimeSpan.FromDays(70);
        foreach (string file in Directory.EnumerateFiles(listA, "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, longAgo);
        }

        Lists().RecoverEveryListAtLaunch();

        Assert.False(Directory.Exists(listA));
        Assert.True(Directory.Exists(listB));
        Assert.Single(Begins(listB));
    }

    [Fact]
    public void AnOutsideAssistantsChangeIsMadeButAppendsNoStep()
    {
        AWorkingFolder(FolderA);
        UndoLists lists = Lists();
        var ofATest = new UndoForThisProcess(Path.Combine(_root, "a-test-list"), _trail.Add);
        UndoActionStep step = new(new UndoStepMaker("outsideAssistant::session-1", "publishPages"), FolderA, "ICS3U", 1,
                                  undo: ofATest, lists: lists);
        step.Write(UndoDoor.FullPath(FolderA, Day1), "Outside\n");

        step.Make();

        Assert.Equal("Outside\n", File.ReadAllText(UndoDoor.FullPath(FolderA, Day1)));
        Assert.Empty(Begins(ofATest.Folder));
        Assert.False(Directory.Exists(Path.Combine(StateUndo, "folders")));
        Assert.False(Directory.Exists(Path.Combine(StateUndo, "no-folder")));
        // The review of W1, LOW 2: its list of its own is gone once it is made.
        Assert.NotNull(step.ListOfItsOwnFolder);
        Assert.False(Directory.Exists(step.ListOfItsOwnFolder));
    }

    /// <summary>
    /// The review of W1, LOW 2 (MUST FAIL row of 949-w5: the catch writes
    /// nothing): an outside change's list of its own that cannot be removed
    /// (a file in it held open) writes one line, never its place.
    /// </summary>
    [Fact]
    public void AnOutsideChangesListThatCannotBeRemovedIsOnTheTrail()
    {
        AWorkingFolder(FolderA);
        UndoLists lists = Lists();
        var ofATest = new UndoForThisProcess(Path.Combine(_root, "a-test-list"), _trail.Add);
        FileStream? holding = null;
        UndoActionStep? step = null;
        var seams = new UndoSeams
        {
            StopsHere = (point, _) =>
            {
                if (point == "beforeApplied" && holding is null)
                {
                    holding = new FileStream(Path.Combine(step!.ListOfItsOwnFolder!, "held"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                }
                return false;
            },
        };
        step = new(new UndoStepMaker("outsideAssistant::session-1", "publishPages"), FolderA, "ICS3U", 1,
                   undo: ofATest, door: new UndoDoor(ofATest.Journal, seams: seams), lists: lists);
        step.Write(UndoDoor.FullPath(FolderA, Day1), "Outside\n");
        try { step.Make(); }
        finally { holding?.Dispose(); }

        Assert.Equal("Outside\n", File.ReadAllText(UndoDoor.FullPath(FolderA, Day1)));
        var said = new List<string>();
        foreach (UndoTrailLine line in _trail)
        {
            if (line.Event == ActivityTrail.Event.ActionMetAnError) said.Add(line.Words);
        }
        string words = Assert.Single(said);
        Assert.Contains("removing an outside change's own list", words, StringComparison.Ordinal);
        Assert.DoesNotContain(_root, words, StringComparison.OrdinalIgnoreCase);
        try { Directory.Delete(step.ListOfItsOwnFolder!, recursive: true); } catch (IOException) { }
    }

    /// <summary>The review of W1, LOW 1 (M1's row): an unreadable line in A's list never bars a step or an Undo in B.</summary>
    [Fact]
    public void AnUnreadableLineInOneFoldersListLeavesAnothersUndo()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        string segmentOfA = Directory.EnumerateFiles(lists.ForWorkingFolder(FolderA).Folder, "journal-*.jsonl").First();
        File.AppendAllText(segmentOfA, "{ not a line of the list\n");

        Publish(lists, FolderB, "B one\n");

        Assert.Equal(UndoOutcomeKind.Undone, lists.ForWorkingFolder(FolderB).Door().Undo().Kind);
        Assert.Equal("---\ntitle: Unit 1, Day 1\ndraft: true\n---\nThe lesson.\n", File.ReadAllText(UndoDoor.FullPath(FolderB, Day1)));
    }

    /// <summary>The review of W1, LOW 1 (M1's row): an Undo in A refused and clearing A's list leaves B's list whole.</summary>
    [Fact]
    public void ARefusedUndoThatClearsOneFoldersListLeavesAnothers()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        Publish(lists, FolderB, "B one\n");
        File.WriteAllText(UndoDoor.FullPath(FolderA, Day1), "Changed by hand\n");

        Assert.Equal(UndoOutcomeKind.Refused, lists.ForWorkingFolder(FolderA).Door().Undo().Kind);

        Assert.Equal(UndoOutcomeKind.Undone, lists.ForWorkingFolder(FolderB).Door().Undo().Kind);
        Assert.Equal("Changed by hand\n", File.ReadAllText(UndoDoor.FullPath(FolderA, Day1)));
    }

    /// <summary>The review of W1, LOW 1 (M1's row): 51 steps in B prune none of A's.</summary>
    [Fact]
    public void FiftyOneStepsInOneFolderPruneNoneOfAnothers()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        Publish(lists, FolderA, "A one\n");
        for (int count = 1; count <= 51; count++)
        {
            Publish(lists, FolderB, "B " + count + "\n");
        }

        Assert.Equal(UndoOutcomeKind.Undone, lists.ForWorkingFolder(FolderA).Door().Undo().Kind);
        Assert.Equal("---\ntitle: Unit 1, Day 1\ndraft: true\n---\nThe lesson.\n", File.ReadAllText(UndoDoor.FullPath(FolderA, Day1)));
    }

    [Fact]
    public void AStepNamingAnotherFoldersPageIsRefusedAndNothingChanges()
    {
        AWorkingFolder(FolderA);
        AWorkingFolder(FolderB);
        UndoLists lists = Lists();
        UndoActionStep step = Step(lists, FolderA);
        step.Write(UndoDoor.FullPath(FolderB, Day1), "Into B\n");

        Assert.ThrowsAny<Exception>(() => step.Make());

        Assert.DoesNotContain("Into B", File.ReadAllText(UndoDoor.FullPath(FolderB, Day1)));
        if (Directory.Exists(StateUndo))
        {
            foreach (string listFolder in Directory.EnumerateDirectories(StateUndo, "*", SearchOption.AllDirectories))
            {
                Assert.Empty(Begins(listFolder));
            }
        }
    }
}
