using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W-U4c-2 (the mac's U4c-2, <c>UndoNoCourseStepTests</c>): a change to
/// a file of the working folder that belongs to no course (today
/// <c>courses/.internal/reference-shelf.json</c>, the Reference Courses
/// shelf's arrangement) is made through the door as ONE step whose begin has
/// no <c>course</c>, no <c>section</c> and no <c>holds</c> at all
/// (<c>undoJournal.stepKeys.holds</c>); it is recorded, read back, undone and
/// redone exactly as a course's step is. The planner is
/// <see cref="UndoActionStep.WithNoCourse"/>: the working folder is the one
/// given, never worked out from a course's folder.
/// </summary>
public sealed class UndoNoCourseStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-no-course-");
    private readonly List<UndoTrailLine> _trail = [];

    private const string ShelfPath = "courses/.internal/reference-shelf.json";
    private const string ShelfText = "{\n  \"groups\" : [],\n  \"placements\" : {},\n  \"version\" : 1\n}\n";
    private const string ShelfTextAfter = "{\n  \"groups\" : [],\n  \"noYearGroupName\" : \"Example courses\",\n  \"placements\" : {},\n  \"version\" : 1\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string OutsideFolder => Path.Combine(_root, "outside");
    private string ShelfFile => UndoDoor.FullPath(Folder, ShelfPath);

    // ---- Initializer ---------------------------------------------------------------

    public UndoNoCourseStepTests()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "courses", ".internal"));
        Directory.CreateDirectory(OutsideFolder);
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "");
        File.WriteAllBytes(ShelfFile, Utf8(ShelfText));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

    private UndoForThisProcess List() => new(ListFolder, _trail.Add);

    /// <summary>A step with no course giving the shelf's group for courses with no school year a name: one member, absent before.</summary>
    private static UndoActionStep ShelfStep(UndoForThisProcess list, string fullPath, string workingFolder)
    {
        UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("sheet", "renameReferenceGroup"), workingFolder, undo: list);
        byte[] read = File.ReadAllBytes(fullPath);
        var member = new UndoMemberChange(["noYearGroupName"], null, new UndoJson.Text("Example courses"));
        step.EditJson(fullPath, read, [member], Utf8(ShelfTextAfter));
        return step;
    }

    private UndoActionStep ShelfStep(UndoForThisProcess list) => ShelfStep(list, ShelfFile, Folder);

    /// <summary>The shelf's <c>noYearGroupName</c> now, or null when absent.</summary>
    private static string? NoYearGroupName(string fullPath)
    {
        JsonObject shelf = JsonNode.Parse(File.ReadAllText(fullPath))!.AsObject();
        return (string?)shelf["noYearGroupName"];
    }

    /// <summary>Every begin line the list holds, in order.</summary>
    private List<JsonObject> Begins()
    {
        var begins = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return begins;
        var segments = new List<string>(Directory.EnumerateFiles(ListFolder, "journal-*.jsonl"));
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

    /// <summary>
    /// The step is made: the file holds the new member, and the begin has no
    /// <c>course</c>, no <c>section</c> and no <c>holds</c> keys at all, and ONE
    /// <c>editJSON</c> op named relative to the working folder given. MUST
    /// FAIL with the begin given <c>holds: "course"</c>, and with the working
    /// folder worked out as the given folder's grandparent.
    /// </summary>
    [Fact]
    public void AShelfChangeIsOneStepWithNoCourseNoSectionAndNoHolds()
    {
        ShelfStep(List()).Make();

        Assert.Equal("Example courses", NoYearGroupName(ShelfFile));
        JsonObject step = Assert.Single(Begins())["step"]!.AsObject();
        Assert.False(step.ContainsKey("course"), "a step with no course carries no course");
        Assert.False(step.ContainsKey("section"), "a step with no course carries no section");
        Assert.False(step.ContainsKey("holds"), "a step with no course takes no course's or section's lease");
        Assert.Equal("renameReferenceGroup", (string?)step["action"]!["key"]);
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal("editJSON", (string?)op["kind"]);
        Assert.Equal(ShelfPath, (string?)op["path"]);
        Assert.Equal("noYearGroupName", (string?)Assert.Single(op["keyPath"]!.AsArray()));
        Assert.False(op.ContainsKey("before"), "the member was absent before");
        Assert.Empty(_trail);
    }

    /// <summary>Undo, then Redo, through the list's own door: the member absent again, then as after.</summary>
    [Fact]
    public void AShelfChangeIsUndoneAndRedoneLikeAnyStep()
    {
        UndoForThisProcess list = List();
        ShelfStep(list).Make();

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Null(NoYearGroupName(ShelfFile));
        Assert.Equal(ShelfText, File.ReadAllText(ShelfFile));

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.Equal("Example courses", NoYearGroupName(ShelfFile));
    }

    /// <summary>
    /// A file planned outside the working folder cannot be named in a step:
    /// the step refuses and the file is unchanged (#949 W0: one mode). MUST
    /// FAIL with the working folder worked out as the given folder's
    /// grandparent (which holds the outside file).
    /// </summary>
    [Fact]
    public void AFileOutsideTheWorkingFolderRefusesTheStep()
    {
        string outsideFile = Path.Combine(OutsideFolder, "reference-shelf.json");
        File.WriteAllBytes(outsideFile, Utf8(ShelfText));

        Assert.Throws<UndoStepRefusedException>(ShelfStep(List(), outsideFile, Folder).Make);
        Assert.Null(NoYearGroupName(outsideFile));
        Assert.Empty(Begins());
    }
}
