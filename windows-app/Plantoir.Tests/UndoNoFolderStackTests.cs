using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 W5, the mac's M5 (Round 27 number 4: "When no working folder is
/// opened the undo stack must be maintained and usable. It can then be
/// appended to the next working folder opened."): a change made with no
/// working folder open is a step on <c>undo\no-folder\</c>, undone from that
/// list; when a working folder is next opened in a window, every applied
/// step of it is moved, in order, onto the folder's list, and the no-folder
/// list is cleared, so no step is in both or lost. Edit ▸ Undo does not exist
/// on Windows yet: the mac's row that drives it through the menu is held
/// until it does; here the list's own door undoes.
/// </summary>
public sealed class UndoNoFolderStackTests : IDisposable
{
    // MARK: - Stored properties

    private readonly UndoScribe _scribe = new();
    private readonly string _lists = RunOwnedTempFolders.Create("plantoir-undo-no-folder-stack-");
    private readonly List<UndoTrailLine> _trail = [];
    private readonly Dictionary<string, UndoJournal> _folderLists = new(StringComparer.Ordinal);
    private int _folderListsAskedFor;

    private const string Target = "preference:theme";

    // MARK: - Computed properties

    private UndoJournal NoFolder => _scribe.Journal;

    private string? ValueNow => _scribe.Places.Read(Target).Value is UndoJson.Text text ? text.Value : null;

    // MARK: - Initializer

    public UndoNoFolderStackTests()
    {
        _scribe.Places.Write(Target, new UndoJson.Text("light"));
    }

    // MARK: - Functions

    public void Dispose()
    {
        _scribe.Dispose();
        try { Directory.Delete(_lists, recursive: true); } catch { }
    }

    /// <summary>The folder's own list, as the app's <c>UndoLists</c> gives it: one per folder.</summary>
    private UndoJournal FolderList(string folder)
    {
        if (!_folderLists.TryGetValue(folder, out UndoJournal? list))
        {
            list = new UndoJournal(Path.Combine(_lists, folder), _scribe.Clock, process => process is not null && process.Pid == Environment.ProcessId,
                                   step => UndoJournalChecks.FolderIsReachable(step, _scribe.Clock), readRetry: TimeSpan.Zero,
                                   memory: new UndoProcessMemory());
            _folderLists[folder] = list;
        }
        return list;
    }

    private UndoDoor FolderDoor(string folder) => new(FolderList(folder), places: _scribe.Places);

    private string WorkingFolder(string folder) => _scribe.FullPath(folder, "");

    /// <summary>A Settings change made with no working folder open: the theme set from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private void ChangeTheTheme(string from, string to)
    {
        var list = new UndoForThisProcess(_scribe.JournalFolder, trail: null);
        UndoActionStep step = UndoActionStep.WithNoWorkingFolder(new UndoStepMaker("settings", "setPreference"), undo: list, door: _scribe.Door());
        step.SetExternal(Target, new UndoJson.Text(from), new UndoJson.Text(to));
        step.Make();
    }

    private int HandOver(string folder, Func<bool>? stopsAfterTheAppend = null) =>
        UndoNoFolderHandOver.HandOver(NoFolder, () => { _folderListsAskedFor++; return FolderList(folder); }, WorkingFolder(folder),
                                      _trail.Add, stopsAfterTheAppend);

    private static List<JsonObject> Begins(string listFolder)
    {
        var begins = new List<JsonObject>();
        if (!Directory.Exists(listFolder)) return begins;
        var segments = new List<string>(Directory.EnumerateFiles(listFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") begins.Add(read);
            }
        }
        return begins;
    }

    private static int StepsOnTheList(UndoJournal journal)
    {
        int count = 0;
        foreach (UndoFoldedStep step in journal.Read().Folded.OnTheList) count++;
        return count;
    }

    /// <summary>The mac's row 1, the list half (the menu half held until Windows has Edit ▸ Undo): the no-folder list keeps the step and undoes it.</summary>
    [Fact]
    public void WithNoFolderOpenASettingChangedIsUndoneFromTheNoFolderList()
    {
        ChangeTheTheme("light", "dark");
        Assert.Equal("dark", ValueNow);

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal("light", ValueNow);
    }

    /// <summary>MUST FAIL row 1 (the steps left behind): opened, the folder's newest step is the setting, and its Undo puts it back.</summary>
    [Fact]
    public void AFolderOpenedTakesTheStepAsItsNewestAndItsUndoPutsItBack()
    {
        ChangeTheTheme("light", "dark");

        Assert.Equal(1, HandOver("A"));

        JsonObject begin = Assert.Single(Begins(FolderList("A").Folder));
        JsonObject step = (JsonObject)begin["step"]!;
        Assert.Equal("setPreference", (string?)step["action"]?["key"]);
        Assert.Equal(1, (long?)step["seq"]);
        string folderId = File.ReadAllText(Path.Combine(WorkingFolder("A"), "courses", ".internal", "folder-id")).Trim();
        Assert.Equal(folderId, (string?)step["workingFolder"]?["id"]);
        Assert.Equal(NoFolder.ComputerId() + "/1", (string?)begin["movedFrom"]);

        Assert.Equal(UndoOutcomeKind.Undone, FolderDoor("A").Undo().Kind);
        Assert.Equal("light", ValueNow);
    }

    /// <summary>MUST FAIL row 2 (copied, not moved): the no-folder list holds nothing afterwards.</summary>
    [Fact]
    public void TheNoFolderListIsEmptyAfterTheHandOver()
    {
        ChangeTheTheme("light", "dark");
        ChangeTheTheme("dark", "blue");

        Assert.Equal(2, HandOver("A"));

        Assert.Equal(0, StepsOnTheList(NoFolder));
        Assert.Equal(2, StepsOnTheList(FolderList("A")));
        Assert.Equal(UndoOutcomeKind.NothingToUndo, _scribe.Door().Undo().Kind);
    }

    /// <summary>MUST FAIL row 3 (no <c>movedFrom</c> check): a hand-over killed between the append and the clearing, then done again, moves the step once.</summary>
    [Fact]
    public void AHandOverKilledBeforeTheClearingMovesTheStepOnce()
    {
        ChangeTheTheme("light", "dark");

        Assert.ThrowsAny<Exception>(() => HandOver("A", stopsAfterTheAppend: () => true));
        Assert.Single(Begins(FolderList("A").Folder));

        Assert.Equal(0, HandOver("A"));
        Assert.Single(Begins(FolderList("A").Folder));
        Assert.Equal(0, StepsOnTheList(NoFolder));
        Assert.Equal(1, StepsOnTheList(FolderList("A")));
    }

    /// <summary>MUST FAIL row 4 (the clearing left out): two windows opening one after the other give the steps to one folder only.</summary>
    [Fact]
    public void TwoWindowsOpeningGiveTheStepsToOneFolderOnly()
    {
        ChangeTheTheme("light", "dark");

        Assert.Equal(1, HandOver("A"));
        Assert.Equal(0, HandOver("B"));

        Assert.Single(Begins(FolderList("A").Folder));
        Assert.Empty(Begins(FolderList("B").Folder));
    }

    /// <summary>
    /// MUST FAIL row 5 (an empty list taken as holding a step): with nothing on the no-folder
    /// list a folder opening touches nothing: its list is never asked for, so
    /// no identifier is made in it.
    /// </summary>
    [Fact]
    public void WithNothingOnTheNoFolderListAFolderOpeningTouchesNothing()
    {
        Assert.Equal(0, HandOver("A"));

        Assert.Equal(0, _folderListsAskedFor);
        Assert.Empty(_trail);
        Assert.Empty(Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"));
    }

    /// <summary>The mac's set aside, as built there: an undone (Redo-only) no-folder step is dropped by the clearing, never moved.</summary>
    [Fact]
    public void AnUndoneNoFolderStepIsNotMoved()
    {
        ChangeTheTheme("light", "dark");
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);

        Assert.Equal(0, HandOver("A"));

        Assert.Empty(Begins(FolderList("A").Folder));
        Assert.Equal(0, StepsOnTheList(NoFolder));
    }

    /// <summary>
    /// MUST FAIL row 6 (the line left out; the mac's M6, Round 30): a
    /// hand-over that moved steps writes one line, how many and their action
    /// keys in order, never page text.
    /// </summary>
    [Fact]
    public void AHandOverThatMovedStepsWritesOneTrailLine()
    {
        ChangeTheTheme("light", "dark");
        ChangeTheTheme("dark", "blue");

        HandOver("A");

        UndoTrailLine line = Assert.Single(_trail);
        Assert.Equal(ActivityTrail.Event.UndoMovedChangesMadeWithNoFolderOpen, line.Event);
        Assert.Equal("the undo list moved 2 changes made with no working folder open onto the list of the folder just opened (setPreference, setPreference)",
                     line.Words);
        Assert.Null(line.Course);
    }

    /// <summary>
    /// MUST FAIL row 7 (the call left out): the window's opening of a folder,
    /// <c>WorkspaceViewModel.PointAtFolder</c> (the picker, Open Recent, a
    /// restored window and a new window), starts the hand-over, and the
    /// reload that runs on every read does not.
    /// </summary>
    [Fact]
    public void AWindowOpeningAFolderStartsTheHandOver()
    {
        string file = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "ViewModels", "WorkspaceViewModel.cs");
        string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), "Plantoir/ViewModels/WorkspaceViewModel.cs");
        Assert.Contains("UndoFolderOpening.Start(", BodyOf(code, "private string? PointAtFolder(string path)"));
        Assert.DoesNotContain("UndoFolderOpening.Start(", BodyOf(code, "public void Reload()"));
    }

    private static string BodyOf(string code, string signature)
    {
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " not found");
        int open = code.IndexOf('{', start);
        int depth = 0;
        for (int place = open; place < code.Length; place++)
        {
            if (code[place] == '{') depth++;
            if (code[place] == '}' && --depth == 0) return code[open..(place + 1)];
        }
        return code[open..];
    }
}
