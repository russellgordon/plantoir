using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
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

    public void Dispose()
    {
        _scheduler?.Dispose();
        TaskScheduling.ForgetTheList();
        _scribe.Dispose();
    }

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
                                      long? pid = null, UndoHistory? history = null, IUndoExternalPlaces? places = null,
                                      SavePatience? patience = null) =>
        new(Folder, new FakeLauncher(), undo: history)
        {
            Surface = surface,
            Patience = patience ?? SavePatience.AFewSeconds,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(seams, pid, places: places),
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
        // Today's Undo keeps the leftovers with the dates, as the mac's
        // re-date change holds them (#949 S7b1 review, M1).
        Assert.Contains(history.Entries, entry => entry.Files.Keys.Any(path => path == Answered)
                                                  && entry.Files.Keys.Any(path => path == Fragment));
    }

    /// <summary>A rollover changes no page's text, only dates, so the record of pages as they came is left byte for byte (#1194).</summary>
    [Fact]
    public void ARolloverLeavesTheRecordOfPagesAsTheyCame()
    {
        string record = Plantoir.Core.Models.PagesAsTheyCame.RecordPath(Course);
        byte[] before = Plantoir.Core.Models.PagesAsTheyCame.Adding([Plantoir.Core.Models.PagesAsTheyCame.DigestOf(File.ReadAllBytes(Day2))!], null)!;
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllBytes(record, before);

        RollOver(Workspace());

        Assert.Contains("2026-09-10", File.ReadAllText(Day2));
        Assert.Equal(before, File.ReadAllBytes(record));
        Assert.True(Plantoir.Core.Models.PagesAsTheyCame.IsAsItCame(File.ReadAllBytes(Day2), Plantoir.Core.Models.PagesAsTheyCame.DigestsIn(before)));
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
        Assert.Contains(Assert.Single(history.Entries).Files.Keys, path => path == Answered);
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
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void ARolloverStoppedWhileBeingMadeIsSettledWhole(int stopBefore)
    {
        LastYearsLeftovers();
        var before = Contents();
        var after = AfterACleanRolloverUndone("same");
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        try { RollOver(Workspace(seams: seams, pid: UndoScribe.AProcessThatIsGone)); } catch (Exception) { }

        _scribe.Door().Recover();

        // All made is every file as a clean rollover leaves it: the dates and
        // the leftovers both (the S7b1 review's L1).
        var settled = Contents();
        Assert.True(settled.SequenceEqual(before) || settled.SequenceEqual(after), "the rollover split");
    }

    /// <summary>
    /// What a clean rollover leaves in the course, then undone, so a test can
    /// compare a stopped one against it. The emptied kept folder an Undo
    /// leaves (parked in the S7b1 notes) is taken away, so the next kept name
    /// is the same.
    /// </summary>
    private SortedDictionary<string, string> AfterACleanRolloverUndone(string website)
    {
        RollOver(Workspace(), website);
        var after = Contents();
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        if (Directory.Exists(Kept) && Directory.GetFileSystemEntries(Kept).Length == 0) Directory.Delete(Kept);
        return after;
    }

    /// <summary>An Undo stopped part way is settled all or none at the next start.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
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
        // Today's Undo keeps the record with the dates, as the mac's (#949 S7b1 review, M1).
        Assert.Contains(history.Entries, entry => entry.Files.Keys.Any(path => path == Netlify));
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

    private const string ThisYear = """{"site_id": "this-year"}""";

    /// <summary>
    /// #959 with the deploy as the step it is today (#1071): a change, a
    /// rollover onto a new website, then that website's first deploy. Edit ▸
    /// Undo takes the deploy back, Undo again the rollover (its record left
    /// apart, since the deploy wrote a new one), and the change before the
    /// rollover is the next one offered and undone (the mac's
    /// <c>testAfterADeployUndoTwiceReachesTheChangeBeforeTheRollover</c>).
    /// MUST FAIL with the records judged with the rest of the step.
    /// </summary>
    [Fact]
    public async Task AfterADeployUndoTwiceReachesTheChangeBeforeTheRollover()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        string notes = Path.Combine(Course, "notes.md");
        UndoActionStep earlier = StepOfItsOwn("publishPages");
        earlier.Write(notes, "An earlier change.\n");
        earlier.Make();
        string day2Before = File.ReadAllText(Day2);
        string fragmentBefore = File.ReadAllText(Fragment);
        RollOver(Workspace(AssistSurface.Menu), website: "new");
        Assert.NotEqual(day2Before, File.ReadAllText(Day2));

        // The first deploy to the new website: its record, its fragment and
        // its own step, recorded as the deploy's runner records it.
        File.WriteAllText(Netlify, ThisYear);
        Directory.CreateDirectory(Record);
        IReadOnlySet<string> fragmentsBefore = UndoDeployRecord.FragmentNames(Course, 1);
        string newFragment = Path.Combine(Record, "20260910T120000Z-netlify.json");
        File.WriteAllText(newFragment, """{"places": []}""");
        const string line = "PLANTOIR_DEPLOY_REPLACED: {\"destination\":\"netlify\",\"site\":\"this-year\",\"before\":null,\"after\":\"first\"}";
        var errors = new List<string>();
        Assert.Equal(UndoDeployStepAnswer.Made, UndoDeployRecord.RecordTheDeploysStep(
            StepOfItsOwn(UndoDeployOffer.DeployActionKey), "ICS3U", Course, 1, [new UndoDeployLeg("netlify", "Netlify", true, line)],
            fragmentsBefore, "fp-1", errors.Add));
        Assert.Empty(errors);
        var host = new FakeWebsiteHost { StandInVersion = "one-page" };
        host.Show("netlify", "this-year", new UndoWebsiteLive.Version("first"));

        UndoOutcome first = await UndoFromTheEditMenu(host, seq: 3);
        Assert.Equal((UndoOutcomeKind.Undone, 3L), (first.Kind, first.Seq));
        Assert.False(File.Exists(newFragment), "the deploy is the first thing taken back");
        Assert.NotEqual(day2Before, File.ReadAllText(Day2));

        UndoOutcome second = await UndoFromTheEditMenu(host, seq: 2);
        Assert.Equal((UndoOutcomeKind.Undone, 2L), (second.Kind, second.Seq));
        Assert.Equal(["courses/ICS3U/.netlify_sites/section1.json"], second.LeftApart);
        Assert.Equal(day2Before, File.ReadAllText(Day2));
        Assert.Equal(fragmentBefore, File.ReadAllText(Fragment));
        Assert.Equal(ThisYear, File.ReadAllText(Netlify));
        Assert.Contains("last-year", File.ReadAllText(KeptNetlify));
        Assert.Equal(1L, _scribe.Offer().Head?.Step.Seq);

        UndoOutcome third = await UndoFromTheEditMenu(host, seq: 1);
        Assert.Equal((UndoOutcomeKind.Undone, 1L), (third.Kind, third.Seq));
        Assert.False(File.Exists(notes));
    }

    private UndoActionStep StepOfItsOwn(string actionKey) =>
        new(new UndoStepMaker("sheet", actionKey), Folder, "ICS3U", 1,
            undo: new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock), door: _scribe.Door());

    /// <summary>The move as the Edit menu makes it: the step's websites read ahead, then the door.</summary>
    private async Task<UndoOutcome> UndoFromTheEditMenu(FakeWebsiteHost host, long seq)
    {
        string builds = Path.Combine(Path.GetDirectoryName(_scribe.JournalFolder)!, "builds");
        var places = new UndoMovePlaces(_scribe.Places, host, folder => builds);
        await places.ReadAheadAsync(_scribe.Fold().Steps[seq].Step, standingIn: true);
        return _scribe.Door(places: places).Undo();
    }

    // ---- An outside assistant's "undo that" (#959, Round 42 number 13) ----------

    private static string UndoThat(AssistWorkspace workspace)
    {
        CallToolResult answered = new PlantoirTools(workspace).UndoLastChange();
        return string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    /// <summary>
    /// A rollover onto a new website and its first deploy, then "undo that"
    /// twice: the first gives up on the website, says so and deletes neither
    /// record; the second puts the dates back (the mac's
    /// <c>testAnOutsideAssistantsUndoAfterADeployNeverDeletesTheKeptMarker</c>).
    /// MUST FAIL with last year's kept record in the entry (the first undo
    /// deletes it) or the record holding its change on the list.
    /// </summary>
    [Fact]
    public void AnOutsideAssistantsUndoAfterADeployGivesUpOnTheWebsiteAndGoesOnToTheDates()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        string day2Before = File.ReadAllText(Day2);
        string recordBefore = File.ReadAllText(Netlify);
        var history = new UndoHistory();
        AssistWorkspace workspace = Workspace(AssistSurface.Outside, history: history);
        RollOver(workspace, website: "new");
        Assert.NotEqual(day2Before, File.ReadAllText(Day2));
        Assert.Equal(recordBefore, File.ReadAllText(KeptNetlify));
        Assert.Equal(2, history.Entries.Count);
        File.WriteAllText(Netlify, ThisYear);

        string first = UndoThat(workspace);
        Assert.True(File.Exists(KeptNetlify), "last year's kept record is never deleted");
        Assert.Equal(recordBefore, File.ReadAllText(KeptNetlify));
        Assert.Equal(ThisYear, File.ReadAllText(Netlify));
        Assert.Equal("The new website you deployed is still online, and this section still uses it. The old website was not changed.", first);
        Assert.Single(history.Entries);
        Assert.NotEqual(day2Before, File.ReadAllText(Day2));

        UndoThat(workspace);
        Assert.Equal(day2Before, File.ReadAllText(Day2));
        Assert.Empty(history.Entries);
        Assert.Equal(ThisYear, File.ReadAllText(Netlify));
        Assert.Equal(recordBefore, File.ReadAllText(KeptNetlify));
    }

    /// <summary>With no deploy between, the first "undo that" puts last year's record back where a deploy reads it, with the ordinary sentence; the kept copy stays.</summary>
    [Fact]
    public void AnOutsideAssistantsUndoWithNoDeployPutsTheRecordBack()
    {
        LastYearsRecords();
        string recordBefore = File.ReadAllText(Netlify);
        var history = new UndoHistory();
        AssistWorkspace workspace = Workspace(AssistSurface.Outside, history: history);
        RollOver(workspace, website: "new");
        Assert.False(File.Exists(Netlify));

        Assert.StartsWith(AssistWording.Undid("started a new website for Section 1"), UndoThat(workspace));
        Assert.Equal(recordBefore, File.ReadAllText(Netlify));
        Assert.True(File.Exists(KeptNetlify));
        Assert.Single(history.Entries);
    }

    /// <summary>
    /// An old record no deploy reads, rewritten since: left as it is, never
    /// held against the change, and nothing is said of a new website or of the
    /// change still being on the list. MUST FAIL with it held as an edited page.
    /// </summary>
    [Fact]
    public void AnOldRecordRewrittenSinceNeverHoldsTheChange()
    {
        LastYearsRecords();
        File.WriteAllText(Leftover, LeftoverText);
        string recordBefore = File.ReadAllText(Netlify);
        var history = new UndoHistory();
        AssistWorkspace workspace = Workspace(AssistSurface.Outside, history: history);
        RollOver(workspace, website: "new");
        File.WriteAllText(Leftover, "theirs");

        string said = UndoThat(workspace);
        Assert.StartsWith(AssistWording.UndidPartly("started a new website for Section 1", 1), said);
        Assert.DoesNotContain(AssistWording.UndoIsStillAvailable, said);
        Assert.Equal("theirs", File.ReadAllText(Leftover));
        Assert.Equal(recordBefore, File.ReadAllText(Netlify));
        Assert.Single(history.Entries);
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

    /// <summary>Stopped at every swap of the step, the record's own included (the S7b2a review's L1).</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void ARolloverOntoANewWebsiteStoppedWhileBeingMadeIsSettledWhole(int stopBefore)
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var before = Contents();
        var after = AfterACleanRolloverUndone("new");
        Assert.Equal(before, Contents());
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == stopBefore };
        try { RollOver(Workspace(seams: seams, pid: UndoScribe.AProcessThatIsGone), website: "new"); } catch (Exception) { }

        _scribe.Door().Recover();

        var settled = Contents();
        Assert.True(settled.SequenceEqual(before) || settled.SequenceEqual(after), "the rollover split");
    }

    /// <summary>
    /// The dates already right (the window's second turn answering "a new
    /// one", or the menu): today's in-memory undo keeps the mac's TWO entries,
    /// in the mac's order (<c>AssistToolRunner.swift</c> 5354 then 5998; the
    /// mac's <c>testARolloverFromTheWindowIsOneStepAndTodaysUndoKeepsItsTwoEntries</c>).
    /// MUST FAIL with one entry, or the two swapped.
    /// </summary>
    [Fact]
    public void TheDatesAlreadyRightRolloverOntoANewWebsiteKeepsTheMacsTwoEntriesForToday()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var history = new UndoHistory();
        var workspace = Workspace(history: history);
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1, new AssistWorkspace.WebsiteRelease());

        Assert.Single(Steps());
        Assert.Equal(2, history.Entries.Count);
        UndoHistory.Entry pageRecord = history.Entries[0];
        UndoHistory.Entry website = history.Entries[1];
        Assert.Equal("set aside the old record of published pages", pageRecord.Description);
        Assert.Equal("started a new website for Section 1", website.Description);
        Assert.Contains(Answered, pageRecord.Files.Keys);
        Assert.DoesNotContain(Netlify, pageRecord.Files.Keys);
        // Only the half that left the record's place, never the kept copy's (#959).
        Assert.Equal([Netlify], website.Files.Keys);
    }

    private string Leftover => Path.Combine(Course, ".netlify_sites", "section1.from-built-output.json");
    private string KeptLeftover => Path.Combine(Course, ".netlify_sites", $"section1.from-built-output.previous-{Stamp}.json");
    private const string LeftoverText = """{"site_id": "an-earlier-leftover"}""";

    /// <summary>
    /// The dates already right, onto a new website, with a stale leftover set
    /// aside: the place it left, never its kept copy's (#959), is in the
    /// "started a new website" entry with the record's, as the mac's
    /// <c>onlyTheHalvesMovedAway</c> leaves them, never in the page record's;
    /// undoing that one entry puts the leftover back byte for byte and leaves
    /// the kept copy beside it. The mac has no test of its own for this. MUST
    /// FAIL with the leftover's place left out of the website's entry.
    /// </summary>
    [Fact]
    public void ALeftoverSetAsideIsInTheNewWebsitesEntryForTodayAndComesBackWithIt()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        File.WriteAllText(Leftover, LeftoverText);
        byte[] leftoverBytes = File.ReadAllBytes(Leftover);
        var history = new UndoHistory();
        var workspace = Workspace(history: history);
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1, new AssistWorkspace.WebsiteRelease());

        Assert.Equal(2, history.Entries.Count);
        UndoHistory.Entry pageRecord = history.Entries[0];
        UndoHistory.Entry website = history.Entries[1];
        Assert.Equal("started a new website for Section 1", website.Description);
        Assert.DoesNotContain(Leftover, pageRecord.Files.Keys);
        Assert.DoesNotContain(KeptLeftover, pageRecord.Files.Keys);
        Assert.Equal(2, website.Files.Count);
        Assert.Contains(Leftover, website.Files.Keys);
        Assert.Contains(Netlify, website.Files.Keys);

        history.Undo();
        Assert.Equal(leftoverBytes, File.ReadAllBytes(Leftover));
        // The kept copy stays beside it, where nothing reads it (#959).
        Assert.True(File.Exists(KeptLeftover));
        // The page record's entry is left alone: still set aside, still there.
        Assert.False(File.Exists(Answered));
        Assert.Equal("set aside the old record of published pages", Assert.Single(history.Entries).Description);
    }

    /// <summary>
    /// The dates already right, onto a new website, and only a leftover moved
    /// (no record a deploy reads): an entry of its own, the mac's literal
    /// "set aside old website records no deploy reads for Section {N}"
    /// (<c>AssistToolRunner.swift</c> 5985-5993), holding exactly the
    /// leftover's place (#959). The mac has no test of its own for this. MUST
    /// FAIL with the leftover left in the page record's entry or the entry
    /// named otherwise.
    /// </summary>
    [Fact]
    public void OnlyALeftoverMovedIsAnEntryOfItsOwnForToday()
    {
        LastYearsLeftovers();
        Directory.CreateDirectory(Path.GetDirectoryName(Leftover)!);
        File.WriteAllText(Leftover, LeftoverText);
        var history = new UndoHistory();
        var workspace = Workspace(history: history);
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1, new AssistWorkspace.WebsiteRelease());

        Assert.Equal(2, history.Entries.Count);
        UndoHistory.Entry pageRecord = history.Entries[0];
        UndoHistory.Entry leftovers = history.Entries[1];
        Assert.Equal("set aside the old record of published pages", pageRecord.Description);
        Assert.DoesNotContain(Leftover, pageRecord.Files.Keys);
        Assert.Equal("set aside old website records no deploy reads for Section 1", leftovers.Description);
        Assert.Equal([Leftover], leftovers.Files.Keys);
    }

    // ---- A re-dating rollover onto a new website: the mac's two entries (#949 S7b fix) ----

    /// <summary>
    /// A rollover that RE-DATES the section and goes onto a new website, from
    /// the window: one step on disk, while today's undo keeps the mac's two
    /// entries in its order, the re-date's (<c>AssistToolRunner.swift</c>
    /// 5516) then "started a new website" (<c>finishTheWebsite</c>, 5998)
    /// holding the records; the mac's
    /// <c>testARolloverFromTheWindowIsOneStepAndTodaysUndoKeepsItsTwoEntries</c>.
    /// MUST FAIL with one entry, the records left in the re-date's, or the two swapped.
    /// </summary>
    [Fact]
    public void ARedatingRolloverOntoANewWebsiteKeepsTheMacsTwoEntriesForToday()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var history = new UndoHistory();
        RollOver(Workspace(history: history), website: "new");

        Assert.Single(Steps());
        Assert.Equal(2, history.Entries.Count);
        UndoHistory.Entry reDate = history.Entries[0];
        UndoHistory.Entry website = history.Entries[1];
        Assert.Equal("re-dated 1 class and what they use", reDate.Description);
        Assert.Equal("started a new website for Section 1", website.Description);
        Assert.Contains(Day2, reDate.Files.Keys);
        Assert.Contains(Answered, reDate.Files.Keys);
        Assert.DoesNotContain(Netlify, reDate.Files.Keys);
        Assert.DoesNotContain(KeptNetlify, reDate.Files.Keys);
        Assert.Equal([Netlify], website.Files.Keys);
    }

    /// <summary>
    /// The same with a stale leftover set aside: its place is in the
    /// website's entry with the records, never in the re-date's (the mac's
    /// release.savedFiles, 5998-6006). The mac has no test of its own for
    /// this. MUST FAIL with the leftover left in the re-date's entry.
    /// </summary>
    [Fact]
    public void ALeftoverSetAsideInARedatingRolloverIsInTheNewWebsitesEntryForToday()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        File.WriteAllText(Leftover, LeftoverText);
        var history = new UndoHistory();
        RollOver(Workspace(history: history), website: "new");

        Assert.Equal(2, history.Entries.Count);
        UndoHistory.Entry reDate = history.Entries[0];
        UndoHistory.Entry website = history.Entries[1];
        Assert.DoesNotContain(Leftover, reDate.Files.Keys);
        Assert.DoesNotContain(KeptLeftover, reDate.Files.Keys);
        Assert.Equal("started a new website for Section 1", website.Description);
        Assert.Equal(2, website.Files.Count);
        Assert.Contains(Leftover, website.Files.Keys);
        Assert.Contains(Netlify, website.Files.Keys);
    }

    /// <summary>
    /// Undoing only the newest entry of a re-dating rollover onto a new
    /// website puts the records and the leftover back byte for byte and
    /// leaves the re-date as it is; undoing the other too puts every file
    /// back. The mac has no test of its own for this. MUST FAIL with the
    /// records undone with the re-date, or the re-date undone first.
    /// </summary>
    [Fact]
    public void UndoingTheWebsitesEntryOfARedatingRolloverLeavesTheReDate_AndBothPutAllBack()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        File.WriteAllText(Leftover, LeftoverText);
        var before = Contents();
        byte[] recordBytes = File.ReadAllBytes(Netlify);
        byte[] leftoverBytes = File.ReadAllBytes(Leftover);
        var history = new UndoHistory();
        RollOver(Workspace(history: history), website: "new");
        string reDatedDay2 = File.ReadAllText(Day2);

        history.Undo();
        Assert.Equal(recordBytes, File.ReadAllBytes(Netlify));
        Assert.Equal(leftoverBytes, File.ReadAllBytes(Leftover));
        // The kept copies stay beside them, where nothing reads them (#959).
        Assert.True(File.Exists(KeptNetlify));
        Assert.True(File.Exists(KeptLeftover));
        Assert.Equal(reDatedDay2, File.ReadAllText(Day2));
        Assert.False(File.Exists(Answered));
        Assert.Equal("re-dated 1 class and what they use", Assert.Single(history.Entries).Description);

        history.Undo();
        Assert.Empty(history.Entries);
        var undone = Contents();
        Assert.True(undone.Remove(Path.GetRelativePath(Course, KeptNetlify)));
        Assert.True(undone.Remove(Path.GetRelativePath(Course, KeptLeftover)));
        Assert.Equal(string.Join(" | ", before.Keys), string.Join(" | ", undone.Keys));
        // The timetable file is left out by rule: today's undo never holds a
        // timetable, on either platform (TimetableMemory.PlanInto tells it
        // nothing; the mac's remember_timetable records no entry), so the file
        // still holds the new meetings. Edit > Undo puts it back byte for byte
        // (OneUndoPutsAllBackByteForByte_AndRedoMakesItAgain).
        string timetable = Path.Combine(".internal", "timetable", "section1.json");
        Assert.NotEqual(before[timetable], undone[timetable]);
        foreach (var (path, bytes) in before)
            if (path != timetable) Assert.True(undone[path] == bytes, path + " is not as it was");
    }

    /// <summary>
    /// From the menu the mac keeps ONE entry for the same rollover, the
    /// website's files in it (5488-5510, recordsItsOwnChange false): not split,
    /// named "rolled the section over" (5240), and of the
    /// website's files only the halves moved away, never the kept copies'
    /// (<c>onlyTheHalvesMovedAway</c>, 6060). MUST FAIL with the re-date's
    /// name, or a kept copy in the entry.
    /// </summary>
    [Fact]
    public void FromTheMenuARedatingRolloverOntoANewWebsiteIsOneEntryForToday()
    {
        LastYearsLeftovers();
        LastYearsRecords();
        var history = new UndoHistory();
        RollOver(Workspace(AssistSurface.Menu, history: history), website: "new");

        UndoHistory.Entry only = Assert.Single(history.Entries);
        Assert.Equal("rolled the section over", only.Description);
        Assert.Contains(Netlify, only.Files.Keys);
        Assert.Contains(Day2, only.Files.Keys);
        Assert.DoesNotContain(KeptNetlify, only.Files.Keys);
        Assert.True(File.Exists(KeptNetlify));
    }

    /// <summary>
    /// From the menu, keeping the website: the same one name (the mac's
    /// 5488-5510 ask only whether it is a rollover from the menu). MUST FAIL
    /// with the re-date's name.
    /// </summary>
    [Fact]
    public void FromTheMenuARedatingRolloverKeepingTheWebsiteHasTheRolloversNameForToday()
    {
        LastYearsLeftovers();
        var history = new UndoHistory();
        RollOver(Workspace(AssistSurface.Menu, history: history));

        UndoHistory.Entry only = Assert.Single(history.Entries);
        Assert.Equal("rolled the section over", only.Description);
        Assert.Contains(Day2, only.Files.Keys);
        Assert.Contains(Answered, only.Files.Keys);
    }

    /// <summary>
    /// From the menu with the dates already right the mac keeps ONE entry
    /// (<c>menuRolloverWithTheDatesAlreadyRight</c>, 5247-5290): last year's
    /// page record with both its halves, the website's records and leftovers
    /// with only the halves moved away. MUST FAIL with two entries, the page
    /// record's own name, or a kept copy of a website record in the entry.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FromTheMenuADatesAlreadyRightRolloverIsOneEntryForToday(bool ontoANewWebsite)
    {
        LastYearsLeftovers();
        LastYearsRecords();
        File.WriteAllText(Leftover, LeftoverText);
        var history = new UndoHistory();
        var workspace = Workspace(AssistSurface.Menu, history: history);
        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U")!, 1,
                                                    ontoANewWebsite ? new AssistWorkspace.WebsiteRelease() : null);

        Assert.Single(Steps());
        UndoHistory.Entry only = Assert.Single(history.Entries);
        Assert.Equal("rolled the section over", only.Description);
        Assert.Contains(Answered, only.Files.Keys);
        Assert.Contains(Fragment, only.Files.Keys);
        Assert.Contains(Path.Combine(Kept, Path.GetFileName(Fragment)), only.Files.Keys);
        Assert.Equal(ontoANewWebsite, only.Files.ContainsKey(Netlify));
        Assert.Equal(ontoANewWebsite, only.Files.ContainsKey(Leftover));
        Assert.DoesNotContain(KeptNetlify, only.Files.Keys);
        Assert.DoesNotContain(KeptLeftover, only.Files.Keys);
    }

    /// <summary>
    /// An ordinary re-date's entry is named as the mac's
    /// (<c>SectionReDatePlanner.swift</c> 355-361), from either surface: only
    /// a ROLLOVER from the menu has the rollover's name. MUST FAIL with the
    /// block named, or the menu's name on every re-date.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Menu)]
    public void AnOrdinaryReDatesEntryForTodayIsNamedAsTheMacs(AssistSurface surface)
    {
        var history = new UndoHistory();
        new PlantoirTools(Workspace(surface, history: history))
            .ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                           firstDay: "", startYear: 0, website: "", rollover: "")
            .GetAwaiter().GetResult();

        Assert.Equal("re-dated 1 class and what they use", Assert.Single(history.Entries).Description);
    }

    public static IEnumerable<object[]> ReportedCountsCases() =>
        ContractLoader.LoadJson("class-planning.json")["reDatingASection"]!["reportedCounts"]!["cases"]!
            .AsArray().Select(each => new object[] { (string)each!["name"]! });

    /// <summary>
    /// The cases of <c>class-planning.json</c>, <c>reDatingASection.reportedCounts</c>,
    /// every one RUN through the tool, so the PLAN is judged and not only the
    /// count (#1118): classes by unit and day, and a page a class brings on
    /// that class's day. The reply counts the dates written, so a class whose
    /// date was already right and was only hidden is not said to be re-dated
    /// (the mac's <c>testReDatingReportsWhatMovedAsTheContractSays</c>).
    /// The section has a front page, as every real one does, on the day of the
    /// last class (or the case's own <c>frontPage</c>): it is in neither count.
    /// MUST FAIL with every changed class counted, or the front page counted.
    /// </summary>
    [Theory]
    [MemberData(nameof(ReportedCountsCases))]
    public void AReDatesReplyCountsTheDatesWrittenAsTheContractsCasesSay(string name)
    {
        JsonArray cases = ContractLoader.LoadJson("class-planning.json")["reDatingASection"]!["reportedCounts"]!["cases"]!.AsArray();
        JsonNode one = Assert.Single(cases, each => (string)each!["name"]! == name)!;
        string classFolder = Path.Combine(Course, "section1", "All Classes");
        string sharedFolder = Path.Combine(Course, "Concepts");
        Directory.Delete(classFolder, recursive: true);
        Directory.CreateDirectory(classFolder);
        Directory.CreateDirectory(sharedFolder);
        foreach (JsonNode? page in one["classes"]!.AsArray())
            File.WriteAllText(Path.Combine(classFolder, (string)page!["title"]! + ".md"),
                $"---\npublish: true\ncreated: {(string)page["date"]!}T07:00:00.000-0400\n---\nBody.\n{LinksOf(page)}");
        foreach (JsonNode? page in one["pages"]!.AsArray())
        {
            string folder = (string?)page!["folder"] is { } named ? Path.Combine(Course, named) : sharedFolder;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, (string)page["title"]! + ".md"),
                $"---\npublishForSection1: {((bool?)page["visible"] == true ? "true" : "false")}\n" +
                $"createdSection1: {(string)page["date"]!}T07:00:00.000-0400\n---\nBody.\n{LinksOf(page)}");
        }
        string frontPageDate = (string?)one["frontPage"]?["date"] ?? (string)one["classes"]!.AsArray()[^1]!["date"]!;
        File.WriteAllText(Path.Combine(Course, "section1", "index.md"),
            $"---\npublish: true\ncreated: {frontPageDate}T07:00:00.000-0400\n---\n# Most Recent Class\n");
        var meetings = new List<DateOnly>();
        foreach (JsonNode? day in one["timetable"]!.AsArray()) meetings.Add(DateOnly.Parse((string)day!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(TimetableMemory.Write(Folder, "ICS3U", 1, meetings.ToArray(), "typed in by hand", new DateOnly(2026, 9, 8)));

        CallToolResult answered = new PlantoirTools(Workspace())
            .ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                           firstDay: "", startYear: 0, website: "", rollover: "")
            .GetAwaiter().GetResult();
        string said = string.Join("\n", answered.Content.OfType<TextContentBlock>().Select(block => block.Text));

        JsonNode expect = one["expect"]!;
        int classes = (int)expect["classesReDated"]!, pages = (int)expect["pagesTheyUseReDated"]!;
        string wanted = (string)expect["sentence"]! switch
        {
            "reDated" => AssistWording.ReDated(classes, pages),
            "reDatedOnlyPagesTheyUse" => AssistWording.ReDatedOnlyPagesTheyUse(pages),
            "everyPageIsAlreadyOnItsDay" => AssistWording.EveryPageIsAlreadyOnItsDay("ICS3U", "1"),
            string other => throw new InvalidOperationException($"no sentence “{other}”"),
        };
        Assert.True(said.StartsWith(wanted, StringComparison.Ordinal), $"expected “{wanted}”, got: {said}");
        // The plan is not empty in this case: the class was hidden, so the reply is ApplyReDate's.
        if (name.Contains("only hidden"))
            Assert.Contains("publish: false", File.ReadAllText(Path.Combine(classFolder, "Unit 1, Day 2.md")));

        static string LinksOf(JsonNode page)
        {
            string links = "";
            if (page["links"] is JsonArray titles)
                foreach (JsonNode? title in titles) links += $"[[{(string)title!}]]\n";
            return links;
        }
    }

    /// <summary>
    /// The list of recent changes names a re-date's course and section after
    /// its clause, as the mac's <c>AssistChange.description</c> does for a
    /// place that has not named them (<c>AssistChangeHistory.swift</c>
    /// 102-107); "undo that" keeps the bare clause. MUST FAIL with the bare
    /// clause in the list.
    /// </summary>
    [Fact]
    public void TheListOfRecentChangesNamesAReDatesCourseAndSection()
    {
        var history = new UndoHistory();
        var tools = new PlantoirTools(Workspace(history: history));
        tools.ReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                            firstDay: "", startYear: 0, website: "", rollover: "").GetAwaiter().GetResult();

        Assert.Contains(" — re-dated 1 class and what they use in ICS3U Section 1 (", tools.ListRecentChanges());
        Assert.Equal("re-dated 1 class and what they use", history.Undo().Description);
    }

    /// <summary>The mac's three forms, by how many classes' dates were written (<c>SectionReDatePlanner.swift</c> 355-361).</summary>
    [Theory]
    [InlineData(0, "re-dated what the classes use")]
    [InlineData(1, "re-dated 1 class and what they use")]
    [InlineData(14, "re-dated 14 classes and what they use")]
    public void AReDatesNameForTodayCountsTheClassesReDated(int classes, string name) =>
        Assert.Equal(name, AssistWorkspace.WhatAReDateDid(classes, ClassNoun.Class));

    /// <summary>
    /// The dates already right and last year's record open in another program
    /// that lets others read it: the rollover is refused whole with the door's
    /// "Nothing was changed: …", from the window and from the menu, and every
    /// course file is as it was (the mac catches it there,
    /// <c>AssistToolRunner.swift</c> 5347-5353). MUST FAIL with the refusal
    /// left for no one to catch.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Menu)]
    public void ADatesAlreadyRightRolloverWhoseRecordCannotBeMovedSaysNothingWasChanged(AssistSurface surface)
    {
        LastYearsRecords();
        RollOver(Workspace(surface), website: "same");
        var before = Contents();

        string said;
        using (new FileStream(Netlify, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            said = RollOver(Workspace(surface), website: "new");
        }

        Assert.Contains(AssistWorkspace.NothingWasChanged("“section1.json” is in use by another program."), said);
        Assert.Equal(before, Contents());
    }

    /// <summary>
    /// The dates already right and the step left PART WAY: said with
    /// <c>wording.publishStoppedPartWay</c> and the mac's own literal for it
    /// (<c>AssistToolRunner.swift</c> 5351), never as the tool's general
    /// failure. The file stays in use: one that can be put back a moment later
    /// is, with nothing said (<c>whenPuttingBackFails</c>, #1068). MUST FAIL
    /// with the part-way exception left for no one to say.
    /// </summary>
    [Fact]
    public void ADatesAlreadyRightStepLeftPartWayIsSaidAsPartWay()
    {
        LastYearsRecords();
        RollOver(Workspace(), website: "same");
        // Leftovers again, so the step writes a file whose put-back can fail
        // before the deploy set for later is refused (as the re-date's own test).
        LastYearsLeftovers();
        string kept = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        Scheduler.RefusesToDelete.Add(kept);
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);

        string said = RollOver(Workspace(seams: inUse.Seams, places: TaskSchedulerPlaces, patience: EverythingStaysInUse.Brief), website: "new");

        Assert.Contains(AssistWording.PublishStoppedPartWay("the section's record and website", ""), said);
        Assert.DoesNotContain("Nothing was changed", said);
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

    // ---- The deploy set for later, turned off in the same step (#949 S7b2b) -----------

    private FakeScheduler? _scheduler;

    private FakeScheduler Scheduler => _scheduler ??= new FakeScheduler(Folder);

    /// <summary>Task Scheduler as the app reaches it, through the fake scheduler: never the real one.</summary>
    private static IUndoExternalPlaces TaskSchedulerPlaces => new UndoAppExternalPlaces();

    private string ScheduledDeploy(DateTimeOffset when)
    {
        string name = Scheduler.AddNew(Folder, "ICS3U", 1, when);
        Scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + Path.Combine(Folder, "deploy.ps1") + "</Command></Exec></Actions></Task>";
        return name;
    }

    private static List<JsonObject> ExternalOps(JsonObject step)
    {
        var externals = new List<JsonObject>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
            if ((string?)op!["kind"] == "external") externals.Add(op.AsObject());
        return externals;
    }

    /// <summary>
    /// The last step's Scheduled deploy row (#957) is there when the rollover
    /// turns the deploy off, and only then: with no website's record to leave
    /// nothing does. MUST FAIL with the row left out, or read from the
    /// schedule alone.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLastStepSaysADeployIsTurnedOffWhenItIs(bool hasAWebsitesRecord)
    {
        if (hasAWebsitesRecord) LastYearsRecords();
        string name = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        CallToolResult planned = new PlantoirTools(Workspace(AssistSurface.Menu, places: TaskSchedulerPlaces))
            .PlanReDateClasses("ICS3U", 1, timetable: "", block: "", cancellation: default, pages: null, meetings: null,
                               firstDay: "", startYear: 0, website: "new", rollover: "yes").GetAwaiter().GetResult();
        var rows = AssistToolAnswer.FromResult("", planned.Meta).OtherChanges;
        Assert.Equal(hasAWebsitesRecord, rows.Contains(
            new RollOverLastStep.Row(AssistWording.MenuRollOverScheduledDeployLabel, AssistWording.MenuRollOverTurnedOff)));
        Assert.True(Scheduler.Tasks.ContainsKey(name), "a plan changes nothing");

        string said = RollOver(Workspace(AssistSurface.Menu, places: TaskSchedulerPlaces), website: "new");
        Assert.Equal(hasAWebsitesRecord, said.Contains(AssistWording.RolloverTurnedOffTheScheduledPublish));
        Assert.Equal(!hasAWebsitesRecord, Scheduler.Tasks.ContainsKey(name));
    }

    /// <summary>The mac's testUndoSetsTheDeployForLaterAgainWhileItsMomentIsAhead; MUST FAIL with the task cancelled outside the step.</summary>
    [Fact]
    public void TheScheduleIsTurnedOffInTheStepAndUndoSetsItAgainWhileItsMomentIsAhead()
    {
        LastYearsRecords();
        string name = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));

        string said = RollOver(Workspace(places: TaskSchedulerPlaces), website: "new");

        Assert.Contains(AssistWording.RolloverTurnedOffTheScheduledPublish, said);
        JsonObject op = Assert.Single(ExternalOps(Assert.Single(Steps())));
        Assert.Equal(UndoScheduledDeployPlaces.Family + name, (string?)op["target"]);
        Assert.NotNull(op["before"]);
        Assert.Null(op["after"]);
        Assert.False(Scheduler.Tasks.ContainsKey(name));
        Assert.False(File.Exists(Netlify));

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: TaskSchedulerPlaces).Undo().Kind);
        Assert.True(Scheduler.Tasks.ContainsKey(name), "set again while its moment is ahead");
        Assert.True(File.Exists(Netlify));
    }

    /// <summary>
    /// Keeping the website sets aside the record of a host no longer used
    /// (#960) and nothing else of the website's: the record in use stays, and
    /// so does the deploy set for later, which has a website to go to. MUST
    /// FAIL with the schedule turned off whenever a record is set aside.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeepingTheWebsiteLeavesTheScheduleOnWhenAnOldHostsRecordGoes(bool datesAlreadyRight)
    {
        LastYearsRecords(onTwoHosts: true);   // the course deploys to Netlify only
        string name = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        if (datesAlreadyRight) new PlantoirTools(Workspace(places: TaskSchedulerPlaces)).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();

        string said = RollOver(Workspace(places: TaskSchedulerPlaces), website: "same");

        Assert.Contains(AssistWording.RolloverKeptTheSameWebsite, said);
        Assert.DoesNotContain(AssistWording.RolloverTurnedOffTheScheduledPublish, said);
        JsonObject step = Steps()[^1];
        Assert.Equal("rollOver", (string?)step["action"]!["key"]);
        Assert.Empty(ExternalOps(step));
        Assert.StartsWith("moveApart courses/ICS3U/.cloudflare_sites/section1.json",
                          Assert.Single(OpsOf(step), op => op.StartsWith(UndoOp.MoveApart + " ")));
        Assert.True(Scheduler.Tasks.ContainsKey(name));
        Assert.True(File.Exists(Netlify) && !File.Exists(Cloudflare) && File.Exists(KeptCloudflare));
    }

    /// <summary>The mac's testADeployForLaterWhoseMomentHasGoneByStaysOffAndIsNamed; MUST FAIL with Undo refused for it.</summary>
    [Fact]
    public void AScheduleWhoseMomentHasGoneByStaysOffAndIsNamed()
    {
        LastYearsRecords();
        string name = ScheduledDeploy(DateTimeOffset.Now.AddMinutes(-30));
        RollOver(Workspace(places: TaskSchedulerPlaces), website: "new");
        Assert.Single(ExternalOps(Assert.Single(Steps())));

        UndoOutcome undone = _scribe.Door(places: TaskSchedulerPlaces).Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { UndoScheduledDeployPlaces.Family + name }, undone.LeftApart);
        Assert.False(Scheduler.Tasks.ContainsKey(name));
        Assert.True(File.Exists(Netlify), "the rest is taken back");
    }

    /// <summary>The mac's testADeployForLaterThatCannotBeRemovedIsLeftOutAndSaidSo; MUST FAIL with the rollover refused whole, or every external forgotten.</summary>
    [Fact]
    public void AScheduleThatCannotBeRemovedIsLeftOutAndSaidSo()
    {
        LastYearsRecords();
        string kept = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        Scheduler.RefusesToDelete.Add(kept);

        string said = RollOver(Workspace(places: TaskSchedulerPlaces), website: "new");

        Assert.Contains(AssistWording.RolloverCouldNotTurnOffTheScheduledPublish, said);
        Assert.DoesNotContain(AssistWording.RolloverTurnedOffTheScheduledPublish, said);
        // The refused try is begun and taken back; the one made holds no schedule.
        JsonObject step = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(_scribe.JournalFolder))["step"]!.AsObject();
        Assert.Empty(ExternalOps(step));
        Assert.False(File.Exists(Netlify), "the rest is made");
        Assert.True(Scheduler.Tasks.ContainsKey(kept));
    }

    /// <summary>The mac's testUndoLeavesADeployForLaterThatLaunchdRefusesApartAndTakesBackTheRest.</summary>
    [Fact]
    public void UndoLeavesAScheduleTaskSchedulerRefusesApartAndTakesBackTheRest()
    {
        LastYearsRecords();
        string day2Before = File.ReadAllText(Day2);
        string name = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        RollOver(Workspace(places: TaskSchedulerPlaces), website: "new");
        Scheduler.CreatingFails = true;

        UndoOutcome undone = _scribe.Door(places: TaskSchedulerPlaces).Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { UndoScheduledDeployPlaces.Family + name }, undone.LeftApart);
        Assert.Equal(day2Before, File.ReadAllText(Day2));
        Assert.True(File.Exists(Netlify));
    }

    /// <summary>
    /// The mac's testAStepLeftPartWayIsNeverTriedAgainAndIsSaidAsPartWay; MUST
    /// FAIL with the step retried. The page stays in use: one that can be put
    /// back a moment later is, and the step is then a refused one, made again
    /// without the schedule (<c>whenPuttingBackFails</c>, #1068).
    /// </summary>
    [Fact]
    public void AStepLeftPartWayIsNeverTriedAgainAndIsSaidAsPartWay()
    {
        LastYearsRecords();
        string kept = ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
        Scheduler.RefusesToDelete.Add(kept);
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);

        string said = RollOver(Workspace(seams: inUse.Seams, places: TaskSchedulerPlaces, patience: EverythingStaysInUse.Brief), website: "new");

        Assert.Contains(AssistWording.PublishStoppedPartWay(AssistWording.PartWay(PartWayWhat.TheSectionsClassDates, ClassNoun.Class), ""), said);
        Assert.DoesNotContain("Nothing was changed", said);
        Assert.Single(Steps());
    }

    /// <summary>The trail says a schedule was turned off only once the step is made; MUST FAIL with the line written before.</summary>
    [Fact]
    public void NoTrailLineForAScheduleWhenTheStepIsNotMade()
    {
        string trail = Path.Combine(_scribe.JournalFolder, "..", "trail.txt");
        Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            LastYearsRecords();
            ScheduledDeploy(DateTimeOffset.Now.AddDays(7));
            var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == 1 };
            try { RollOver(Workspace(seams: seams, pid: UndoScribe.AProcessThatIsGone, places: TaskSchedulerPlaces), website: "new"); }
            catch (Exception) { }
            string written = File.Exists(trail) ? File.ReadAllText(trail) : "";
            Assert.DoesNotContain("turned off: the section was rolled over onto a new website", written);
        }
        finally { Plantoir.Core.Scripting.ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
    }
}
