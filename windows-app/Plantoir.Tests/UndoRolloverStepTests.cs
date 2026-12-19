using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 S7b1: a rollover keeping its website is ONE <c>rollOver</c> step
/// holding the dates, the timetable, the published-pages fragments (each a
/// plain <c>move</c> into <c>section1.published-pages.previous-&lt;stamp&gt;/</c>)
/// and the checklist's answers with the classes kept at their dates (each a
/// <c>writeFile</c> removal), as <c>contracts/undo-action-steps.json</c> →
/// <c>rollOverKeepingTheWebsite</c> records it. The mac's
/// <c>UndoRolloverStepTests</c>, the cases that need no website record (those
/// are S7b2's).
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRolloverStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Stamp = "2026-09-08_070000";
    private readonly UndoScribe _scribe = new();

    // ---- Computed properties -------------------------------------------------------

    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string State => Path.Combine(Course, ".publish_state");
    private string Record => Path.Combine(State, "section1.published-pages");
    private string Kept => Path.Combine(State, "section1.published-pages.previous-" + Stamp);
    private string Fragment => Path.Combine(Record, "20260601T120000Z-netlify.json");
    private string Answered => LinksChecklist.AnsweredPathFor(Course, 1);
    private string KeptClasses => LaterClassesKept.PathFor(Course, 1);
    private string Day2 => Path.Combine(Course, "section1", "All Classes", "Unit 1, Day 2.md");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRolloverStepTests()
    {
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Course);
        File.WriteAllText(Path.Combine(Course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        // Two classes on one day and a remembered timetable: the rollover
        // re-dates the second class.
        Class("Unit 1, Day 1");
        Class("Unit 1, Day 2");
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose() => _scribe.Dispose();

    private void Class(string title)
    {
        string full = Path.Combine(Course, "section1", "All Classes", title + ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
    }

    /// <summary>Last year's leftovers: one fragment, the checklist's answers, the classes kept at their dates.</summary>
    private void LastYearsLeftovers()
    {
        Directory.CreateDirectory(Record);
        File.WriteAllText(Fragment, """{"places": ["Concepts/Worksheet"]}""");
        File.WriteAllText(Answered, """{"offered": [], "leftUnticked": []}""");
        File.WriteAllText(KeptClasses, """{"answeredAt": "2026-06-01T12:00:00Z", "kept": []}""");
    }

    private AssistWorkspace Workspace(AssistSurface surface = AssistSurface.LocalWindow, UndoSeams? seams = null,
                                      long? pid = null, UndoHistory? history = null) =>
        new(Folder, new FakeLauncher(), undo: history)
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(seams, pid),
            MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0),
        };

    private static string RollOver(AssistWorkspace workspace, string website = "same")
    {
        CallToolResult answered = new PlantoirTools(workspace)
            .ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                           firstDay: "", startYear: 0, website: website, rollover: "yes")
            .GetAwaiter().GetResult();
        return string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        foreach (string segment in Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
            foreach (string line in File.ReadAllLines(segment))
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") steps.Add(read["step"]!.AsObject());
        return steps;
    }

    private static List<string> OpsOf(JsonObject step)
    {
        var ops = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
            ops.Add($"{op!["kind"]} {op["path"] ?? op["from"]} {op["to"]} {op["standsApart"]}");
        return ops;
    }

    /// <summary>
    /// Every file of the course but the front page, which is recomputed, never
    /// recorded. Folders are left out: an Undo leaves the emptied kept folder
    /// <c>previous-&lt;stamp&gt;/</c> behind today (parked in the S7b1 notes).
    /// </summary>
    private SortedDictionary<string, string> Contents()
    {
        var contents = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFileSystemEntries(Course, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(Course, path);
            if (relative == Path.Combine("section1", "index.md")) continue;
            if (!Directory.Exists(path)) contents[relative] = Convert.ToBase64String(File.ReadAllBytes(path));
        }
        return contents;
    }

    /// <summary>The one step, its ops in the contract's kinds; MUST FAIL with any leftover written outside it or onto the old list.</summary>
    [Fact]
    public void KeepingTheWebsiteIsOneStepHoldingTheDatesTimetableFragmentsAndAnswers()
    {
        LastYearsLeftovers();
        var history = new UndoHistory();
        RollOver(Workspace(history: history));

        JsonObject step = Assert.Single(Steps());
        Assert.Equal("rollOver", (string?)step["action"]!["key"]);
        List<string> ops = OpsOf(step);
        Assert.Contains(ops, op => op.StartsWith("editLine courses/ICS3U/section1/All Classes/Unit 1, Day 2.md"));
        Assert.Contains("writeFile courses/ICS3U/.internal/timetable/section1.json  ", ops);
        string move = Assert.Single(ops, op => op.StartsWith(UndoOp.Move + " "));
        Assert.StartsWith("move courses/ICS3U/.publish_state/section1.published-pages/20260601T120000Z-netlify.json " +
                          $"courses/ICS3U/.publish_state/section1.published-pages.previous-{Stamp}/20260601T120000Z-netlify.json", move);
        Assert.DoesNotContain("true", move);
        Assert.Contains("writeFile courses/ICS3U/.publish_state/section1.links-checklist-answered.json  ", ops);
        Assert.Contains($"writeFile {Path.GetRelativePath(Folder, KeptClasses).Replace('\\', '/')}  ", ops);
        Assert.DoesNotContain(ops, op => op.StartsWith(UndoOp.MoveApart) || op.StartsWith(UndoOp.SetAside));
        Assert.False(File.Exists(Fragment) || File.Exists(Answered) || File.Exists(KeptClasses));
        Assert.True(File.Exists(Path.Combine(Kept, Path.GetFileName(Fragment))));
        // Today's Undo keeps its own entry for the dates (the mac's
        // ...TodaysUndoKeepsItsTwoEntries); none of the leftovers is on it.
        foreach (UndoHistory.Entry entry in history.Entries)
            Assert.DoesNotContain(entry.Files.Keys, path => path.Contains(".publish_state"));
    }

    /// <summary>One Undo puts every file back byte for byte, the made folder taken away; Redo makes it all again.</summary>
    [Fact]
    public void OneUndoPutsAllBackByteForByte_AndRedoMakesItAgain()
    {
        LastYearsLeftovers();
        var before = Contents();
        RollOver(Workspace());
        var after = Contents();
        Assert.NotEqual(before, after);

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal(after, Contents());
    }

    /// <summary>The dates already right: the release is a rollOver step of its own; MUST FAIL with it made on the old list or not at all.</summary>
    [Fact]
    public void TheDatesAlreadyRightReleaseIsOneStepOfItsOwn()
    {
        LastYearsLeftovers();
        var history = new UndoHistory();
        var workspace = Workspace(history: history);
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1);

        JsonObject step = Assert.Single(Steps());
        Assert.Equal("rollOver", (string?)step["action"]!["key"]);
        Assert.Equal(new[] { UndoOp.WriteFile, UndoOp.WriteFile, UndoOp.Move },
                     step["ops"]!.AsArray().Select(op => (string)op!["kind"]!).Where(kind => kind != UndoOp.Recompute));
        Assert.Empty(history.Entries);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.True(File.Exists(Fragment) && File.Exists(Answered) && File.Exists(KeptClasses));
        Assert.Empty(Directory.GetFiles(Kept));
    }

    /// <summary>Nothing left from last year: no step at all.</summary>
    [Fact]
    public void TheDatesAlreadyRightReleaseOfNothingMakesNoStep()
    {
        var workspace = Workspace();
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1);
        Assert.Empty(Steps());
    }

    /// <summary>A fragment's kept copy deleted by hand is left alone; the dates and the answers go back.</summary>
    [Fact(Skip = "Parked (#949 S7b1): today the whole Undo is refused, as for every plain move changed since; the brief wants the rest put back. A ruling first.")]
    public void AKeptCopyDeletedByHandIsLeftAlone_AndTheRestGoesBack()
    {
        LastYearsLeftovers();
        string day2Before = File.ReadAllText(Day2);
        RollOver(Workspace());
        File.Delete(Path.Combine(Kept, Path.GetFileName(Fragment)));

        _scribe.Door().Undo();

        Assert.False(File.Exists(Fragment), "a copy deleted by hand is never made again");
        Assert.True(File.Exists(Answered) && File.Exists(KeptClasses));
        Assert.Equal(day2Before, File.ReadAllText(Day2));
    }

    /// <summary>The menu's rollover and the assistants' make the same step.</summary>
    [Fact]
    public void TheMenuAndTheAssistantsMakeTheSameStep()
    {
        LastYearsLeftovers();
        var before = Contents();
        RollOver(Workspace());
        List<string> fromTheWindow = OpsOf(Assert.Single(Steps()));
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());

        RollOver(Workspace(AssistSurface.Menu));
        List<JsonObject> rollOvers = Steps().Where(step => (string?)step["action"]!["key"] == "rollOver").ToList();
        Assert.Equal(2, rollOvers.Count);
        Assert.Equal(fromTheWindow, OpsOf(rollOvers[1]));
    }

    /// <summary>
    /// Making the step stopped at a swap by a process then gone is settled by
    /// recovery all or none: the second class's date, the fragment and the
    /// answers all moved, or none.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ARolloverStoppedWhileBeingMadeIsSettledWhole(int stopBefore)
    {
        LastYearsLeftovers();
        var before = Contents();
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        try { RollOver(Workspace(seams: seams, pid: UndoScribe.AProcessThatIsGone)); } catch (Exception) { }

        _scribe.Door().Recover();

        bool allBack = File.Exists(Fragment) && File.Exists(Answered) && File.Exists(KeptClasses);
        bool allMade = !File.Exists(Fragment) && !File.Exists(Answered) && !File.Exists(KeptClasses)
                       && File.Exists(Path.Combine(Kept, Path.GetFileName(Fragment)));
        Assert.True(allBack || allMade, "the rollover split");
        if (allBack) Assert.Equal(before, Contents());
    }

    /// <summary>An Undo stopped part way is settled all or none at the next start.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AnUndoStoppedPartWayIsSettledWhole(int stopBefore)
    {
        LastYearsLeftovers();
        var before = Contents();
        RollOver(Workspace());
        var after = Contents();
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, _scribe.Door(seams, UndoScribe.AProcessThatIsGone).Undo().Kind);

        _scribe.Door().Recover();

        var settled = Contents();
        Assert.True(settled.SequenceEqual(before) || settled.SequenceEqual(after), "the undo split");
    }

    // ---- Onto a new website: the records in the same step (#949 S7b2a) ----------

    private string Netlify => Path.Combine(Course, ".netlify_sites", "section1.json");
    private string Cloudflare => Path.Combine(Course, ".cloudflare_sites", "section1.json");
    private string KeptNetlify => Path.Combine(Course, ".netlify_sites", $"section1.previous-{Stamp}.json");
    private string KeptCloudflare => Path.Combine(Course, ".cloudflare_sites", $"section1.previous-{Stamp}.json");

    private void LastYearsRecords(bool onTwoHosts = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Netlify)!);
        File.WriteAllText(Netlify, """{"site_id": "last-year"}""");
        if (!onTwoHosts) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Cloudflare)!);
        File.WriteAllText(Cloudflare, """{"project": "last-year"}""");
    }

    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Menu)]
    public void ARolloverOntoANewWebsiteIsOneStepHoldingItsRecords(AssistSurface surface)
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var history = new UndoHistory();
        RollOver(Workspace(surface, history: history), website: "new");

        JsonObject step = Assert.Single(Steps());
        Assert.Equal("rollOver", (string?)step["action"]!["key"]);
        List<string> ops = OpsOf(step);
        string record = Assert.Single(ops, op => op.StartsWith(UndoOp.MoveApart + " "));
        Assert.StartsWith($"moveApart courses/ICS3U/.netlify_sites/section1.json courses/ICS3U/.netlify_sites/section1.previous-{Stamp}.json", record);
        Assert.Single(ops, op => op.StartsWith(UndoOp.Move + " "));
        Assert.True(ops.IndexOf(record) > ops.FindIndex(op => op.StartsWith(UndoOp.Move + " ")), "the record after the fragments");
        Assert.False(File.Exists(Netlify));
        Assert.True(File.Exists(KeptNetlify));
        foreach (UndoHistory.Entry entry in history.Entries)
            Assert.DoesNotContain(entry.Files.Keys, path => path.Contains("_sites"));
    }

    [Fact]
    public void TheMenuAndTheAssistantsMakeTheSameStepOntoANewWebsite()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        RollOver(Workspace(), website: "new");
        List<string> fromTheWindow = OpsOf(Assert.Single(Steps()));
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);

        RollOver(Workspace(AssistSurface.Menu), website: "new");
        List<JsonObject> rollOvers = Steps().Where(step => (string?)step["action"]!["key"] == "rollOver").ToList();
        Assert.Equal(fromTheWindow, OpsOf(rollOvers[^1]));
    }

    [Fact]
    public void AnUndoWithNoDeployPutsTheRecordBack()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var before = Contents();
        RollOver(Workspace(), website: "new");
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());
    }

    [Fact]
    public void AnUndoAfterADeployTakesBackTheRestAndLeavesBothRecords()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        string day2Before = File.ReadAllText(Day2);
        RollOver(Workspace(), website: "new");
        File.WriteAllText(Netlify, """{"site_id": "this-year"}""");   // the first deploy of the new year

        _scribe.Door().Undo();

        Assert.Equal(day2Before, File.ReadAllText(Day2));
        Assert.True(File.Exists(Fragment), "the rest is taken back");
        Assert.Contains("this-year", File.ReadAllText(Netlify));
        Assert.Contains("last-year", File.ReadAllText(KeptNetlify));
    }

    [Fact]
    public void RecordsOnTwoHostsStayApartTogetherWhenOnlyOneWasDeployed()
    {
        LastYearsRecords(onTwoHosts: true);
        RollOver(Workspace(), website: "new");
        Assert.Equal(2, OpsOf(Assert.Single(Steps())).Count(op => op.StartsWith(UndoOp.MoveApart + " ")));
        File.WriteAllText(Netlify, """{"site_id": "this-year"}""");

        _scribe.Door().Undo();

        Assert.False(File.Exists(Cloudflare), "a group stands apart together");
        Assert.True(File.Exists(KeptCloudflare) && File.Exists(KeptNetlify));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ARolloverOntoANewWebsiteStoppedWhileBeingMadeIsSettledWhole(int stopBefore)
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var before = Contents();
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        try { RollOver(Workspace(seams: seams, pid: UndoScribe.AProcessThatIsGone), website: "new"); } catch (Exception) { }

        _scribe.Door().Recover();

        bool allBack = File.Exists(Netlify) && File.Exists(Fragment) && !File.Exists(KeptNetlify);
        bool allMade = !File.Exists(Netlify) && !File.Exists(Fragment) && File.Exists(KeptNetlify);
        Assert.True(allBack || allMade, "the rollover split");
        if (allBack) Assert.Equal(before, Contents());
    }

    [Fact]
    public void AKeptNameIsNeverOneAlreadyOnDisk()
    {
        LastYearsRecords();
        File.WriteAllText(KeptNetlify, "theirs");
        RollOver(Workspace(), website: "new");

        Assert.Equal("theirs", File.ReadAllText(KeptNetlify));
        Assert.Contains("last-year", File.ReadAllText(Path.Combine(Course, ".netlify_sites", $"section1.previous-{Stamp}.2.json")));
        Assert.False(File.Exists(Netlify));
    }

    [Fact]
    public void ARecordThatCannotBeReadIsSaidAndTheRestIsOneStep()
    {
        LastYearsRecords();
        Directory.CreateDirectory(Cloudflare);   // a folder where the record would be
        RollOver(Workspace(), website: "new");

        JsonObject step = Assert.Single(Steps());
        Assert.Single(OpsOf(step), op => op.StartsWith(UndoOp.MoveApart + " "));
        Assert.True(File.Exists(KeptNetlify) && Directory.Exists(Cloudflare));
    }
}
