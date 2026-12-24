using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 u7-7a, built on Windows for #826: <c>shared-rules.json</c> →
/// <c>undo.replacementPairCases</c>, a <c>removeTree</c> then a
/// <c>createTree</c> at one path, read, judged and recovered as one place.
/// Every row is replayed; a stop at each point of the swap is then settled by
/// recovery, which leaves ONE whole folder and nothing staged.
/// </summary>
public sealed class UndoReplacementPairCasesTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string PlacePath = "courses/TST1O";
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-pair-");

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(Courses, "TST1O");
    private string Staged => Path.Combine(Courses, ".plantoir-importing-TST1O");
    private string ListFolder => Path.Combine(_root, "undo");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonArray Cases() => ContractLoader.LoadJson("shared-rules.json")["undo"]!["replacementPairCases"]!.AsArray();

    private static void WriteCourse(string folder, string page)
    {
        Directory.CreateDirectory(Path.Combine(folder, "section1"));
        File.WriteAllText(Path.Combine(folder, "section1", "index.md"), page);
    }

    private static UndoTreeListing ListingOf(string folder) =>
        Assert.IsType<UndoTreeReading.Tree>(UndoTreeReading.Read(folder, UndoListingRules.ForPlace(PlacePath))).Listing;

    /// <summary>One op as a row spells it: a kind, then a path when it is not the course.</summary>
    private static UndoOp OpOf(string spelled)
    {
        int space = spelled.IndexOf(' ');
        string kind = space < 0 ? spelled : spelled[..space];
        string path = space < 0 ? PlacePath : spelled[(space + 1)..];
        string sha = new('a', 64);
        JsonObject op = kind == "writeFile"
            ? new JsonObject { ["kind"] = kind, ["path"] = path, ["beforeSha"] = null, ["afterSha"] = sha }
            : new JsonObject { ["kind"] = kind, ["path"] = path, ["listingSha"] = sha, ["blobs"] = new JsonArray(sha) };
        return UndoLineOps.Read(op);
    }

    private static UndoOp TreeOp(string kind, UndoTreeListing listing)
    {
        var names = new JsonArray(listing.Sha);
        foreach ((_, string sha) in listing.Files) names.Add(sha);
        return UndoLineOps.Read(new JsonObject { ["kind"] = kind, ["path"] = PlacePath, ["listingSha"] = listing.Sha, ["blobs"] = names });
    }

    /// <summary>Which steps are readable: the pair, and nothing that only looks like one.</summary>
    [Fact]
    public void EveryReadableRowIsReadAsTheContractSays()
    {
        int replayed = 0;
        foreach (JsonNode? row in Cases())
        {
            if (row!["ops"] is not JsonArray spelled) continue;
            var ops = new List<UndoOp>();
            foreach (JsonNode? op in spelled) ops.Add(OpOf(op!.ToString()));
            Assert.True(row["readable"]!.GetValue<bool>() == UndoStep.WholeOpsStandAlone(ops), row["name"]!.ToString());
            replayed++;
        }
        Assert.Equal(9, replayed);
    }

    /// <summary>What Undo and Redo may do for each thing the place can hold.</summary>
    [Fact]
    public void EveryPlaceRowIsJudgedAsTheContractSays()
    {
        string before = Path.Combine(_root, "before"), after = Path.Combine(_root, "after");
        WriteCourse(before, "# Old\n");
        WriteCourse(after, "# New\n");
        UndoOp removal = TreeOp(UndoOp.RemoveTree, ListingOf(before)), creation = TreeOp(UndoOp.CreateTree, ListingOf(after));
        int replayed = 0;
        foreach (JsonNode? row in Cases())
        {
            if (row!["placeHolds"] is not { } holds) continue;
            string root = Path.Combine(_root, "row" + replayed);
            string place = Path.Combine(root, "courses", "TST1O");
            Directory.CreateDirectory(Path.Combine(root, "courses"));
            switch (holds.ToString())
            {
                case "theNewFolder": WriteCourse(place, "# New\n"); break;
                case "theOldFolder": WriteCourse(place, "# Old\n"); break;
                case "theNewFolderChanged": WriteCourse(place, "# New, and changed by hand\n"); break;
                case "anEmptyFolder": Directory.CreateDirectory(place); break;
                case "nothing": break;
                default: Assert.Fail("a row this test does not know: " + holds); break;
            }
            UndoOpState state = UndoReplacementPair.StateOf(removal, creation, root, new UndoAppExternalPlaces());
            string name = row["name"]!.ToString();
            Assert.True(row["undo"]!.ToString() == Spelled(UndoCheck.UndoVerdictOf(state)), $"{name}: undo is {state}");
            Assert.True(row["redo"]!.ToString() == Spelled(UndoCheck.RedoVerdictOf(state)), $"{name}: redo is {state}");
            replayed++;
        }
        Assert.Equal(5, replayed);
    }

    private static string Spelled(UndoVerdict verdict)
    {
        string name = verdict.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    // ---- Functions: the swap and recovery ------------------------------------------

    private UndoJournal Journal(bool everyProcessIsGone = false) =>
        new(ListFolder, TimeProvider.System, process => !everyProcessIsGone && process is not null && process.Pid == Environment.ProcessId,
            step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);

    /// <summary>The old course at the place and the new one staged; one pair, both held by the list.</summary>
    private UndoOutcome Replace(UndoJournal journal, UndoSeams? seams = null)
    {
        WriteCourse(Place, "# Old\n");
        WriteCourse(Staged, "# New\n");
        UndoTreeListing old = ListingOf(Place), made = ListingOf(Staged);
        var draft = new UndoOpsDraft
        {
            ActionKey = "replaceReferenceCourse", MadeBy = "sheet", WorkingFolder = Folder, Course = "TST1O",
            Ops = [OpJson(UndoOp.RemoveTree, old), OpJson(UndoOp.CreateTree, made)],
            Blobs = [old.Bytes, Encoding.UTF8.GetBytes("# Old\n"), made.Bytes, Encoding.UTF8.GetBytes("# New\n")],
            TakenIn = new Dictionary<string, string>(StringComparer.Ordinal) { [PlacePath] = Staged },
        };
        return new UndoDoor(journal, seams: seams).Perform(draft);
    }

    private static JsonObject OpJson(string kind, UndoTreeListing listing)
    {
        var names = new JsonArray(listing.Sha);
        foreach ((_, string sha) in listing.Files) names.Add(sha);
        return new JsonObject { ["kind"] = kind, ["path"] = PlacePath, ["listingSha"] = listing.Sha, ["blobs"] = names };
    }

    private string PageAtThePlace() => File.ReadAllText(Path.Combine(Place, "section1", "index.md"));

    private List<string> LeftBesideThePlace()
    {
        var left = new List<string>();
        foreach (string item in Directory.EnumerateFileSystemEntries(Courses))
        {
            // Anything but the course and the caller's own staged folder: a
            // folder kept under a visible name is a leftover too.
            if (item != Place && item != Staged && Path.GetFileName(item) != ".internal") left.Add(Path.GetFileName(item));
        }
        return left;
    }

    private void ADeadProcessIsRecoveredFrom()
    {
        UndoJournal afterTheKill = Journal(everyProcessIsGone: true);
        afterTheKill.WithLock(writer => { UndoRecovery.Run(writer, afterTheKill, true, false, null, null, null); });
    }

    [Fact]
    public void APairIsMadeUndoneAndRedoneAsOneStep()
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, Replace(journal).Kind);
        Assert.Equal("# New\n", PageAtThePlace());
        Assert.False(Directory.Exists(Staged));
        Assert.Equal(UndoOutcomeKind.Undone, new UndoDoor(journal).Undo().Kind);
        Assert.Equal("# Old\n", PageAtThePlace());
        Assert.Equal(UndoOutcomeKind.Redone, new UndoDoor(journal).Redo().Kind);
        Assert.Equal("# New\n", PageAtThePlace());
        Assert.Empty(LeftBesideThePlace());
    }

    /// <summary>A stop at each point of the making: one whole folder at the place, nothing staged left beside it.</summary>
    [Theory]
    [InlineData("beforeSwap", 0, "# Old\n")]
    [InlineData("beforeSwap", 1, "# Old\n")]
    [InlineData("afterTheLastSwap", -1, "# New\n")]
    [InlineData("whileDeletingAFolder", -1, "# New\n")]
    public void AStopWhileReplacingIsSettledToOneWholeFolder(string point, int index, string page)
    {
        var seams = new UndoSeams { StopsHere = (at, which) => at == point && (index < 0 || which == index) };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, Replace(Journal(), seams).Kind);
        ADeadProcessIsRecoveredFrom();
        Assert.Equal(page, PageAtThePlace());
        Assert.Empty(LeftBesideThePlace());
    }

    /// <summary>The same for the Undo, whose new course is the folder taken out.</summary>
    [Theory]
    [InlineData("afterTheLastSwap")]
    [InlineData("whileDeletingAFolder")]
    public void AStopWhileUndoingIsSettledToTheOldFolder(string point)
    {
        UndoJournal journal = Journal();
        Assert.Equal(UndoOutcomeKind.Applied, Replace(journal).Kind);
        var seams = new UndoSeams { StopsHere = (at, _) => at == point };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, new UndoDoor(journal, seams: seams).Undo().Kind);
        ADeadProcessIsRecoveredFrom();
        Assert.Equal("# Old\n", PageAtThePlace());
        Assert.Empty(LeftBesideThePlace());
    }
}
