using System.Text.Json.Nodes;
using ModelContextProtocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7a: a whole unit published or hidden, and Publish Class for a Date,
/// are each ONE step through the door (the mac's <c>publishPagesAWholeUnit</c>
/// and <c>publishClassForADate</c>, U3a): every class planned into the step
/// seeing the classes planned before it, the front page named once as a
/// <c>recompute</c>, and the kept record (<c>later-classes-kept.json</c>)
/// written only inside the publish's own step.
/// </summary>
public sealed class UndoWholeUnitAndByDateStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly DateOnly Today = new(2026, 10, 8);
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-unit-step-");
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CourseDirectory => Path.Combine(Folder, "courses", "ICS3U");
    private string IndexPath => Path.Combine(CourseDirectory, "section1", "index.md");
    private string KeptPath => LaterClassesKept.PathFor(CourseDirectory, 1);

    // ---- Initializer ---------------------------------------------------------------

    public UndoWholeUnitAndByDateStepTests()
    {
        Directory.CreateDirectory(Path.Combine(CourseDirectory, "section1"));
        File.WriteAllText(Path.Combine(Folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        File.WriteAllText(IndexPath, "---\ntitle: Section 1\ncreated: 2026-10-01T07:00:00.000-0400\npublish: true\n---\n# Most Recent Class\n![[Unit 1, Day 1]]\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Functions -----------------------------------------------------------------

    private string PagePath(string title) => Path.Combine(CourseDirectory, "section1", "All Classes", title + ".md");

    private void Class(string title, DateOnly day, bool published, string body = "Body.")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PagePath(title))!);
        File.WriteAllText(PagePath(title),
            $"---\npublish: {(published ? "true" : "false")}\ncreated: {DateText.Iso(day)}T07:00:00.000-0400\n---\n{body}\n");
    }

    private AssistWorkspace Open(UndoHistory history, UndoSeams? seams = null, AssistSurface surface = AssistSurface.Menu) =>
        new(Folder, new FakeLauncher(), undo: history)
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(ListFolder, _trail.Add),
            UndoSeams = seams,
            Today = () => Today,
        };

    /// <summary>Every begin line the list holds, in order.</summary>
    private List<JsonObject> Begins()
    {
        var begins = new List<JsonObject>();
        if (!Directory.Exists(ListFolder)) return begins;
        foreach (string segment in Directory.EnumerateFiles(ListFolder, "journal-*.jsonl").Order(StringComparer.Ordinal))
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") begins.Add(read);
            }
        }
        return begins;
    }

    private static List<string> OpsOf(JsonObject begin, string field)
    {
        var found = new List<string>();
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray()) found.Add((string)op![field]!);
        return found;
    }

    /// <summary>
    /// Part three, review 1, MEDIUM 1 (switch off): a unit whose every class is
    /// already published, with a front page pointed by hand at an older class,
    /// answers "already published" and touches nothing: the front page as it
    /// was, no step, no entry in today's undo.
    /// </summary>
    [Fact]
    public async Task AUnitThatChangesNoPageIsAlreadyPublishedAndTouchesNothing()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: true);
        Class("Unit 2, Day 1", Today.AddDays(-2), published: true);
        Class("Unit 2, Day 2", Today.AddDays(-1), published: true);
        string indexBefore = File.ReadAllText(IndexPath);
        var history = new UndoHistory();
        var workspace = Open(history);

        var result = await workspace.ApplyWholeUnit("ICS3U", 1, 2, publishing: true, preview: false);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(AssistWording.UnitAlreadyPublished("Unit", 2), result.Message);
        Assert.Equal(indexBefore, File.ReadAllText(IndexPath));
        Assert.Empty(Begins());
        Assert.Empty(history.Entries);
    }

    /// <summary>A unit published is ONE step: every class, then the front page once, as a recompute; today's undo puts it all back.</summary>
    [Fact]
    public async Task AWholeUnitIsOneStepWithTheFrontPageNamedOnce()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: true);
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        Class("Unit 2, Day 2", Today.AddDays(-1), published: false);
        string indexBefore = File.ReadAllText(IndexPath);
        var history = new UndoHistory();
        var workspace = Open(history);

        var result = await workspace.ApplyWholeUnit("ICS3U", 1, 2, publishing: true, preview: false);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("publish: true", File.ReadAllText(PagePath("Unit 2, Day 1")));
        Assert.Contains("publish: true", File.ReadAllText(PagePath("Unit 2, Day 2")));
        Assert.Contains("![[Unit 2, Day 2]]", File.ReadAllText(IndexPath));
        JsonObject begin = Assert.Single(Begins());
        Assert.Equal("publishPages", (string?)begin["step"]!["action"]!["key"]);
        Assert.Equal(["editLine", "editLine", "recompute"], OpsOf(begin, "kind"));
        Assert.Equal("courses/ICS3U/section1/index.md", OpsOf(begin, "path")[2]);
        Assert.Empty(_trail);

        UndoHistory.Entry entry = Assert.Single(history.Entries);
        Assert.Equal(indexBefore, entry.Files[IndexPath].Before);
        history.Undo();
        Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 1")));
        Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 2")));
        Assert.Equal(indexBefore, File.ReadAllText(IndexPath));
    }

    /// <summary>
    /// Each class of a unit is planned SEEING the classes before it in the
    /// step (the mac's <c>testAWholeUnitReadsWhatItsEarlierClassesPlanned</c>):
    /// hiding Day 2 first, then Day 1, the page both use comes down with
    /// Day 1, because Day 2 already reads as hidden. A planner that read the
    /// disk would see Day 2 still published and leave the page up.
    /// </summary>
    [Fact]
    public async Task AWholeUnitHiddenPlansEachClassSeeingTheOnesBefore()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: true);
        Class("Unit 2, Day 1", Today.AddDays(-2), published: true, body: "[[Shared]]");
        Class("Unit 2, Day 2", Today.AddDays(-1), published: true, body: "[[Shared]]");
        string shared = Path.Combine(CourseDirectory, "Concepts", "Shared.md");
        Directory.CreateDirectory(Path.GetDirectoryName(shared)!);
        File.WriteAllText(shared, "---\npublishForSection1: true\n---\nShared.\n");

        var result = await Open(new UndoHistory()).ApplyWholeUnit("ICS3U", 1, 2, publishing: false, preview: false);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("publishForSection1: false", File.ReadAllText(shared));
        JsonObject begin = Assert.Single(Begins());
        Assert.Equal("hidePages", (string?)begin["step"]!["action"]!["key"]);
    }

    /// <summary>A unit that cannot be written whole is not written at all, and says "Nothing was changed" (all or none).</summary>
    [Fact]
    public async Task AWholeUnitThatCannotBeWrittenWholeChangesNothing()
    {
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        Class("Unit 2, Day 2", Today.AddDays(-1), published: false);
        File.SetAttributes(PagePath("Unit 2, Day 2"), FileAttributes.ReadOnly);
        try
        {
            var refused = await Assert.ThrowsAsync<AssistRefusal>(() =>
                Open(new UndoHistory()).ApplyWholeUnit("ICS3U", 1, 2, publishing: true, preview: false));

            Assert.Equal("Unit 2 was not published. Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenReadOnly("Unit 2, Day 2"), refused.Message);
            Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 1")));
        }
        finally { File.SetAttributes(PagePath("Unit 2, Day 2"), FileAttributes.Normal); }
    }

    /// <summary>
    /// #1037 (the review of 3n-3, M1): a front page another program holds past
    /// the bound is not one that is not there. The publish is refused, with
    /// nothing written or recorded. MUST FAIL when a refused read is taken for
    /// absent: the holder lets go as the first page is swapped, the front page
    /// is recorded as new, and "undo that" deletes it. The first publish makes
    /// the conversation's copy, which reads the front page too.
    /// </summary>
    [Fact]
    public async Task AFrontPageThatCannotBeReadRefusesThePublishAndUndoNeverDeletesIt()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: true);
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        Class("Unit 2, Day 2", Today.AddDays(-1), published: false);
        FileStream? holder = null;
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history, new UndoSeams { BeforeEachSwap = (_, _) => holder?.Dispose() }, AssistSurface.LocalWindow);
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 1" }, publishes: false), preview: false);
        string indexBefore = File.ReadAllText(IndexPath);
        Assert.Contains("![[Unit 2, Day 1]]", indexBefore);
        PublishPlan plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 2" }, publishes: false);

        AssistRefusal? refused = null;
        var pauses = new List<int>();
        holder = new FileStream(IndexPath, FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            using (HeldFiles.PausingWith(pauses.Add)) await workspace.Apply(plan, preview: false);
        }
        catch (AssistRefusal error) { refused = error; }
        finally { holder.Dispose(); }
        // What a teacher would ask for next, had the publish gone ahead.
        if (refused is null) history.Undo();

        Assert.True(File.Exists(IndexPath), "undo deleted the section's front page");
        Assert.Equal(indexBefore, File.ReadAllText(IndexPath));
        // The contract's sentence, the front page by its own name (#1068, rulings 127, 129 and 132).
        JsonNode wording = ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!["wording"]!;
        string said = wording["asSentences"]!.ToString()
            .Replace("{title}", wording["onePublished"]!.ToString().Replace("{what}", "Unit 2, Day 2"))
            .Replace("{nothingChanged}", wording["nothingChanged"]!.ToString())
            .Replace("{label}", wording["couldNotBeSaved"]!.ToString())
            .Replace("{value}", wording["frontPage"]!.ToString());
        Assert.Equal(said, refused?.Message);
        Assert.Equal(HeldFiles.Pauses, pauses);
        Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 2")));
        Assert.Single(history.Entries);
    }

    /// <summary>#1037: a front page held for a moment is waited for, and the publish and its undo are as they always were.</summary>
    [Fact]
    public async Task AFrontPageHeldForAMomentIsWaitedForAndUndoPutsItBack()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: true);
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        Class("Unit 2, Day 2", Today.AddDays(-1), published: false);
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history, surface: AssistSurface.LocalWindow);
        await workspace.Apply(workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 1" }, publishes: false), preview: false);
        string indexBefore = File.ReadAllText(IndexPath);
        PublishPlan plan = workspace.PlanPublish("ICS3U", 1, new[] { "Unit 2, Day 2" }, publishes: false);

        var pauses = new List<int>();
        using (var holder = new FileStream(IndexPath, FileMode.Open, FileAccess.Read, FileShare.None))
        using (HeldFiles.PausingWith(milliseconds => { pauses.Add(milliseconds); holder.Dispose(); }))
            await workspace.Apply(plan, preview: false);

        Assert.Equal(new[] { HeldFiles.Pauses[0] }, pauses);
        Assert.Contains("![[Unit 2, Day 2]]", File.ReadAllText(IndexPath));
        history.Undo();
        Assert.Equal(indexBefore, File.ReadAllText(IndexPath));
        Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 2")));
    }

    /// <summary>
    /// #1037: a front page that cannot be read once the step is made is left
    /// out of what is recorded, never recorded as gone. MUST FAIL when it is:
    /// "undo that" then finds it changed since, and the change never comes off
    /// the list.
    /// </summary>
    [Fact]
    public void AFrontPageThatCannotBeReadAfterTheStepIsNotRecordedAsGone()
    {
        Class("Unit 1, Day 1", Today.AddDays(-7), published: false);
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history);
        var list = new UndoForThisProcess(ListFolder, _trail.Add);
        using var holding = new AMaintainerThatLeavesThePageHeld();
        var step = new UndoActionStep(new UndoStepMaker("menu", "publishPages"), Folder, "ICS3U", 1, undo: list,
                                      door: new UndoDoor(list.Journal, holding, trail: list.Trail));
        string page = PagePath("Unit 1, Day 1");
        string pageBefore = File.ReadAllText(page);
        step.Write(page, pageBefore.Replace("publish: false", "publish: true"));
        step.KeepsTheFrontPageTrue(1, IndexPath);

        using (var recording = UndoHistory.Record(history, "published “Unit 1, Day 1”"))
        using (HeldFiles.PausingWith(_ => { }))
        {
            Assert.True(workspace.MakeTheUndoStep(step));
            recording.Done();
        }
        Assert.True(holding.HasIt, "the front page was not held, so this proves nothing");
        holding.Dispose();

        Assert.False(Assert.Single(history.Entries).Files.ContainsKey(IndexPath), "the front page was recorded as gone");
        UndoResult undone = history.Undo();
        Assert.Empty(undone.Skipped);
        Assert.Equal(pageBefore, File.ReadAllText(page));
        Assert.Equal("re-derived", File.ReadAllText(IndexPath));
    }

    /// <summary>Re-derives the front page, then holds it as another program would.</summary>
    private sealed class AMaintainerThatLeavesThePageHeld : IUndoMaintainers, IDisposable
    {
        private FileStream? _holder;

        public bool HasIt => _holder is not null;

        public bool CanRun(string maintainer) => maintainer == UndoOp.SectionFrontPage;

        public void Rederive(UndoOp op, string root)
        {
            string page = UndoDoor.FullPath(root, op.Path!);
            File.WriteAllText(page, "re-derived");
            _holder = new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.None);
        }

        public void Dispose() => _holder?.Dispose();
    }

    private static async Task<string> PublishOn(AssistWorkspace workspace, DateOnly day) =>
        (await new PlantoirTools(workspace).PublishClassOn("ICS3U", 1, DateText.Iso(day),
            new Progress<ProgressNotificationValue>(_ => { }), default, preview: false)).Summary();

    /// <summary>
    /// Publish Class for a Date: the page and the kept record are ONE step
    /// (<c>publishClassForADate</c>); the record is not part of today's
    /// change, so Undo Last Change leaves it, as it did (the mac's U3 LOW 10).
    /// </summary>
    [Fact]
    public async Task PublishClassForADateKeepsTheClassItPublishesInTheSameStep()
    {
        Class("Unit 2, Day 3", Today, published: true);
        Class("Unit 2, Day 4", Today.AddDays(1), published: true);
        Class("Unit 2, Day 5", Today.AddDays(3), published: false);
        var history = new UndoHistory();

        await PublishOn(Open(history), Today.AddDays(3));

        Assert.Contains("publish: true", File.ReadAllText(PagePath("Unit 2, Day 5")));
        Assert.Equal(new[] { new LaterClassesKept.Row("section1/All Classes/Unit 2, Day 5", DateText.Iso(Today.AddDays(3))) },
                     LaterClassesKept.Read(CourseDirectory, 1));
        JsonObject begin = Assert.Single(Begins());
        Assert.Equal("publishClassForADate", (string?)begin["step"]!["action"]!["key"]);
        Assert.Contains("courses/ICS3U/.publish_state/section1.later-classes-kept.json", OpsOf(begin, "path"));
        UndoHistory.Entry entry = Assert.Single(history.Entries);
        Assert.False(entry.Files.ContainsKey(KeptPath), "today's undo was told of the kept record");
        string record = File.ReadAllText(KeptPath);
        history.Undo();
        Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 5")));
        Assert.Equal(record, File.ReadAllText(KeptPath));
    }

    /// <summary>
    /// Part three, review 1, MEDIUM 2 (switch off): a kept record that cannot
    /// be read when the publish is planned (held by another program) costs
    /// only the record: the class is published, and the record is as it was.
    /// The record is held after the conversation's backup is made (the
    /// assistant's window backs a course up once a conversation; an earlier
    /// publish in it, tomorrow's class, which keeps nothing): held before
    /// it, the backup itself cannot read the record, and "couldn't be backed
    /// up, so nothing was changed" is the true answer, as it was before this
    /// piece (the Section menu backs up before every change, so it always
    /// meets that refusal first).
    /// </summary>
    [Fact]
    public async Task APublishClassForADateWhoseRecordCannotBeReadStillPublishes()
    {
        Class("Unit 2, Day 3", Today, published: true);
        Class("Unit 2, Day 4", Today.AddDays(1), published: false);
        Class("Unit 2, Day 5", Today.AddDays(3), published: false);
        Directory.CreateDirectory(Path.GetDirectoryName(KeptPath)!);
        File.WriteAllText(KeptPath, "{\"kept\": []}\n");
        AssistWorkspace workspace = Open(new UndoHistory(), surface: AssistSurface.LocalWindow);
        string first = await PublishOn(workspace, Today.AddDays(1));
        Assert.True(File.ReadAllText(PagePath("Unit 2, Day 4")).Contains("publish: true"), first);
        byte[] recordBefore = File.ReadAllBytes(KeptPath);

        string said;
        using (new FileStream(KeptPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            said = await PublishOn(workspace, Today.AddDays(3));
        }

        Assert.True(File.ReadAllText(PagePath("Unit 2, Day 5")).Contains("publish: true"), said);
        Assert.Equal(recordBefore, File.ReadAllBytes(KeptPath));
    }

    /// <summary>
    /// Part three, review 1, LOW 3: the step an action plans through is its
    /// own flow's. A plan another caller runs on the same workspace at that
    /// moment (a flow started before the action's) reads the page from the
    /// disk, never the action's half-planned step.
    /// </summary>
    [Fact]
    public async Task AnotherCallersPlanNeverReadsThroughThisActionsStep()
    {
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        string onDisk = File.ReadAllText(PagePath("Unit 2, Day 1"));
        var workspace = Open(new UndoHistory());
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var planningThrough = typeof(AssistWorkspace).GetProperty("PlanningThrough", flags)!;
        var readPlanned = typeof(AssistWorkspace).GetMethod("ReadPlanned", flags)!;
        using var planning = new SemaphoreSlim(0);
        using var read = new SemaphoreSlim(0);

        Task<string> otherCaller = Task.Run(async () =>
        {
            await planning.WaitAsync();
            string text = (string)readPlanned.Invoke(workspace, [PagePath("Unit 2, Day 1")])!;
            read.Release();
            return text;
        });
        await Task.Run(async () =>
        {
            UndoActionStep step = workspace.NewUndoStep("publishPages", "ICS3U", 1);
            step.Write(PagePath("Unit 2, Day 1"), "half planned");
            planningThrough.SetValue(workspace, step);
            Assert.Equal("half planned", (string)readPlanned.Invoke(workspace, [PagePath("Unit 2, Day 1")])!);
            planning.Release();
            await read.WaitAsync();
            planningThrough.SetValue(workspace, null);
        });

        Assert.Equal(onDisk, await otherCaller);
    }

    /// <summary>A publish by date that is refused keeps nothing: the record goes in only with the pages (the mac's <c>testAPublishClassForADateThatIsRefusedKeepsNothing</c>).</summary>
    [Fact]
    public async Task APublishClassForADateThatIsRefusedKeepsNothing()
    {
        Class("Unit 2, Day 3", Today, published: true);
        Class("Unit 2, Day 4", Today.AddDays(1), published: true);
        Class("Unit 2, Day 5", Today.AddDays(3), published: false);
        File.SetAttributes(PagePath("Unit 2, Day 5"), FileAttributes.ReadOnly);
        try
        {
            string said = await PublishOn(Open(new UndoHistory()), Today.AddDays(3));

            Assert.Equal("Unit 2, Day 5 was not published. Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenReadOnly("Unit 2, Day 5"), said);
            Assert.False(File.Exists(KeptPath), "a refused publish kept its class");
            Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 5")));
        }
        finally { File.SetAttributes(PagePath("Unit 2, Day 5"), FileAttributes.Normal); }
    }

    /// <summary>
    /// The W7a final review's LOW 1: a kept record that is read when the
    /// publish is planned and then cannot be written at the swap (marked
    /// read-only, so its rename is refused) refuses the WHOLE Publish Class
    /// for a Date, all or none, as <c>LaterClassesKept</c>'s remarks now say:
    /// the class stays unpublished and the record as it was.
    /// </summary>
    [Fact]
    public async Task APublishClassForADateWhoseRecordCannotBeWrittenAtTheSwapChangesNothing()
    {
        Class("Unit 2, Day 3", Today, published: true);
        Class("Unit 2, Day 4", Today.AddDays(1), published: true);
        Class("Unit 2, Day 5", Today.AddDays(3), published: false);
        Directory.CreateDirectory(Path.GetDirectoryName(KeptPath)!);
        File.WriteAllText(KeptPath, "{\"kept\": []}\n");
        byte[] recordBefore = File.ReadAllBytes(KeptPath);
        File.SetAttributes(KeptPath, FileAttributes.ReadOnly);
        try
        {
            string said = await PublishOn(Open(new UndoHistory()), Today.AddDays(3));

            Assert.Equal("Unit 2, Day 5 was not published. Nothing was changed.", said);
            Assert.Contains("publish: false", File.ReadAllText(PagePath("Unit 2, Day 5")));
            Assert.Equal(recordBefore, File.ReadAllBytes(KeptPath));
        }
        finally { File.SetAttributes(KeptPath, FileAttributes.Normal); }
    }

    /// <summary>A class already published, named by its date: its pages need no change, and the record is a step of its own.</summary>
    [Fact]
    public async Task AClassAlreadyPublishedByItsDateIsKeptOnAStepOfItsOwn()
    {
        Class("Unit 2, Day 3", Today, published: true);
        Class("Unit 2, Day 4", Today.AddDays(1), published: true);
        Class("Unit 2, Day 5", Today.AddDays(3), published: true);
        var history = new UndoHistory();

        await PublishOn(Open(history), Today.AddDays(3));

        Assert.Equal(new[] { new LaterClassesKept.Row("section1/All Classes/Unit 2, Day 5", DateText.Iso(Today.AddDays(3))) },
                     LaterClassesKept.Read(CourseDirectory, 1));
        JsonObject begin = Assert.Single(Begins());
        Assert.Equal("publishClassForADate", (string?)begin["step"]!["action"]!["key"]);
        Assert.Equal(["writeFile"], OpsOf(begin, "kind"));
        Assert.Empty(history.Entries);
    }

    /// <summary>
    /// Review 1, LOW: the could-not-write sentence, said when nothing could be
    /// staged beside a page that is not read-only because the disk is full, says
    /// so (#1068, ruling 221.7), and nothing changed.
    /// </summary>
    [Fact]
    public async Task AFullDiskIsSaidAndChangesNothing()
    {
        Class("Unit 2, Day 1", Today.AddDays(-2), published: false);
        string before = File.ReadAllText(PagePath("Unit 2, Day 1"));
        var workspace = Open(new UndoHistory(), new UndoSeams { StagingWriteFailsAt = index => index == 0 });

        var refused = await Assert.ThrowsAsync<AssistRefusal>(() =>
            workspace.Apply(workspace.PlanPublish("ICS3U", 1, ["Unit 2, Day 1"], draft: false, publishes: true), preview: false));

        Assert.Equal("Unit 2, Day 1 was not published. Nothing was changed. " + SaveThatStoppedTests.AskAgainWhenTheDiskIsFull, refused.Message);
        Assert.Equal(before, File.ReadAllText(PagePath("Unit 2, Day 1")));
    }
}
