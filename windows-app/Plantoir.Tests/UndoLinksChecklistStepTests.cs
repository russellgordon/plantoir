using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W7b2-8: a press on the links checklist is ONE step, key
/// <c>answerTheLinksChecklist</c>, made by <c>sheet</c>, as the mac's
/// <c>LinksChecklistPublisher.publish</c> and <c>setAside</c>. Publish holds
/// every page it publishes and dates, then the answered record, then the
/// record of the later classes it published, all or none, and names no
/// recompute (the front page is not repointed, ruling F1, and the mac's
/// step names none). The band's Dismiss holds the answered record alone (#991). Laid out on
/// <c>shared-rules.json</c> → <c>linksChecklist.publishCases</c>' case iv-b
/// (a ticked class with the pages it brings, one of them a ticked row). The
/// record alone, with the mac's values, is the fixture row
/// (<see cref="WindowsActionsOnTheMacFixture.Run"/>); the whole press has
/// no recorded row, so these prove it.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoLinksChecklistStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Key = "answerTheLinksChecklist";
    private const string Course = "ICS3U";
    private const string AnsweredPath = "courses/ICS3U/.publish_state/section1.links-checklist-answered.json";
    private const string KeptPath = "courses/ICS3U/.publish_state/section1.later-classes-kept.json";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-links-checklist-");
    private readonly JsonObject _case;
    private readonly Dictionary<string, string> _pages;
    private readonly Dictionary<string, byte[]> _pagesBefore = new(StringComparer.Ordinal);
    private readonly List<ChangesLeftPartWay> _registries = [];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CourseDirectory => Path.Combine(Folder, "courses", Course);
    private string FrontPage => Path.Combine(CourseDirectory, "section1", "index.md");
    private string Answered => UndoDoor.FullPath(Folder, AnsweredPath);
    private string Kept => UndoDoor.FullPath(Folder, KeptPath);

    // ---- Initializer ---------------------------------------------------------------

    public UndoLinksChecklistStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "trail.txt"));
        Directory.CreateDirectory(CourseDirectory);
        File.WriteAllText(Path.Combine(Folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseDirectory, "course_config.json"), $$"""
            { "course_code": "{{Course}}", "course_name": "A course", "deploy_target": "netlify",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
              "section_numbers": [1] }
            """);
        _case = ContractLoader.LoadJson("shared-rules.json")!["linksChecklist"]!["publishCases"]!.AsArray()
            .First(c => c!["name"]!.ToString().StartsWith("iv-b.", StringComparison.Ordinal))!.AsObject();
        _pages = Lay(_case["pages"]!.AsArray());
        File.WriteAllText(FrontPage, "---\npublish: true\n---\n## Most Recent Class\n\n![[Unit 1, Day 1]]\n");
        foreach (var (title, path) in _pages) _pagesBefore[title] = File.ReadAllBytes(path);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        foreach (ChangesLeftPartWay registry in _registries) registry.ForgetAll();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try
        {
            if (File.Exists(Answered)) File.SetAttributes(Answered, FileAttributes.Normal);
            Directory.Delete(_root, recursive: true);
        }
        catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, null);

    /// <summary>The window's workspace for the sheet, on a test's list; today is before both classes, so a class published for 20 October is one Deploy would ask about.</summary>
    private AssistWorkspace Open(UndoHistory? history = null, UndoSeams? seams = null) =>
        new(Folder, new FakeLauncher(), undo: history)
        {
            Surface = AssistSurface.LocalWindow,
            UndoList = List(),
            UndoSeams = seams,
            Patience = seams is null ? SavePatience.AFewSeconds : EverythingStaysInUse.Brief,
            Today = () => new DateOnly(2026, 9, 1),
        };

    /// <summary>The sheet opened on the case's offer, ticked as the case ticks it, or at <paramref name="ticks"/> alone.</summary>
    private LinksChecklistSheet Sheet(AssistWorkspace workspace, IReadOnlyList<string>? ticks = null)
    {
        var rows = new List<LinksChecklistRow>();
        foreach (JsonNode? row in _case["offer"]!.AsArray())
        {
            var dependsOn = new List<string>();
            foreach (JsonNode? place in row!["dependsOn"] as JsonArray ?? new JsonArray()) dependsOn.Add(place!.ToString());
            rows.Add(new LinksChecklistRow(row["place"]!.ToString(), row["group"]!.ToString(), row["ticked"]!.GetValue<bool>(), dependsOn,
                Path.GetFileName(row["place"]!.ToString()), row["date"]?.ToString(), row["why"]?.ToString(), row["firstUsedIn"]?.ToString()));
        }
        LinksChecklistSheet sheet = workspace.OpenLinksChecklist(new LinksChecklistOffer(Course, 1, "build-1", rows));
        var ticked = new HashSet<string>(StringComparer.Ordinal);
        foreach (string place in ticks ?? [.. _case["tick"]!.AsArray().Select(place => place!.ToString())]) ticked.Add(LinksChecklist.Key(place));
        foreach (LinksChecklistRow row in sheet.Rows) sheet.Ticks[LinksChecklist.Key(row.Place)] = ticked.Contains(LinksChecklist.Key(row.Place));
        return sheet;
    }

    private Dictionary<string, string> Lay(JsonArray pages)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonNode? page in pages)
        {
            string title = page!["title"]!.ToString();
            bool isClass = page["kind"]!.ToString() == "class";
            bool visible = page["visible"]!.GetValue<bool>();
            string date = page["date"]?.ToString() ?? "2026-02-01";
            string links = "";
            foreach (JsonNode? link in page["links"] as JsonArray ?? new JsonArray()) links += $"\nSee [[{link}]].\n";
            string path = isClass
                ? Path.Combine(CourseDirectory, "section1", "All Classes", title + ".md")
                : Path.Combine(CourseDirectory, "Concepts", title + ".md");
            string front = isClass
                ? $"publish: {(visible ? "true" : "false")}\ncreated: {date}T07:00:00.000-0400"
                : $"publishForSection1: {(visible ? "true" : "false")}\ncreatedSection1: {date}T07:00:00.000-0400";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, $"---\n{front}\n---\nA sentence.\n{links}");
            paths[title] = path;
        }
        return paths;
    }

    /// <summary>The newest step's <c>madeBy</c>, the path of each op that names one (in order), and the kind of every op.</summary>
    private (string MadeBy, List<string> Paths, List<string> Kinds) NewestStep()
    {
        JsonObject step = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!["step"]!.AsObject();
        var paths = new List<string>();
        var kinds = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            kinds.Add((string)op!["kind"]!);
            if ((string?)op["path"] is { } path && !paths.Contains(path)) paths.Add(path);
        }
        return ((string)step["madeBy"]!, paths, kinds);
    }

    private string Relative(string full) => Path.GetRelativePath(Folder, full).Replace('\\', '/');

    private void AssertNoPageChanged()
    {
        foreach (var (title, path) in _pages) Assert.True(_pagesBefore[title].AsSpan().SequenceEqual(File.ReadAllBytes(path)), $"“{title}” changed");
    }

    /// <summary>#1222: the Problems tab is worked out again without a build.</summary>
    [Fact]
    public void PublishSaysThePagesChanged()
    {
        AssistWorkspace workspace = Open();
        LinksChecklistSheet sheet = Sheet(workspace);
        var said = new List<(string Folder, string Course)>();
        void Hear(string folder, string course) => said.Add((folder, course));
        SectionProblems.PagesChanged += Hear;
        try { workspace.PublishAndRemember(sheet); }
        finally { SectionProblems.PagesChanged -= Hear; }
        Assert.Equal((Folder, Course), Assert.Single(said));
    }

    [Fact]
    public void PublishIsOneStepOfThePagesThenTheAnsweredRecordThenTheKeptRecord()
    {
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(history);

        LinksChecklistSheet sheet = Sheet(workspace);
        PublishPlan planBefore = Open().PlanPublish(Course, 1, [Relative(_pages["Unit 2, Day 5"])]);
        LinksChecklistPublished published = workspace.PublishAndRemember(sheet);

        Assert.Equal([Key], WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        var (madeBy, paths, kinds) = NewestStep();
        Assert.Equal("sheet", madeBy);
        // Each page's front matter is edited line by line; the two records are written whole, last.
        Assert.DoesNotContain(UndoOp.Recompute, kinds);
        Assert.Equal([UndoOp.WriteFile, UndoOp.WriteFile], kinds.TakeLast(2).ToList());
        Assert.DoesNotContain(UndoOp.WriteFile, kinds.SkipLast(2));
        // The pages the class publishes and dates, in the plan's order (W7b2-8
        // review 1, L4): the order the class's own publish plan names them
        // (the class, then the pages it brings), asked of a second workspace
        // on the folder as it was; then the two records.
        var pagesWritten = new List<string>();
        foreach (var page in planBefore.Changing) pagesWritten.Add(page.RelativePath.Replace('\\', '/'));
        Assert.Equal(new[] { "Unit 2, Day 5", "Class Notes", "Worksheet" }.Select(t => Relative(_pages[t])).Order(StringComparer.Ordinal),
                     pagesWritten.Order(StringComparer.Ordinal));
        Assert.Equal(pagesWritten, paths.Take(3).ToList());
        Assert.Equal([AnsweredPath, KeptPath], paths.Skip(3).ToList());
        Assert.Equal(3, published.Written.Count);
        foreach (string title in new[] { "Unit 2, Day 5", "Class Notes", "Worksheet" })
            Assert.Equal(PageVisibility.Visible, PageFrontmatter.Visibility(File.ReadAllText(_pages[title]), 1));
        // The class it published, dated after the next class, kept at its date.
        Assert.Equal([new LaterClassesKept.Row("section1/All Classes/Unit 2, Day 5", "2026-10-20")], LaterClassesKept.Read(CourseDirectory, 1));
        var (offered, _) = LinksChecklist.ReadAnswered(CourseDirectory, 1);
        Assert.Equal(3, offered.Count);
        // Today's undo keeps the pages, never the records, as before.
        Assert.Single(history.Entries);
    }

    /// <summary>The front page is not repointed (ruling F1): no recompute is named, as the mac's step names none, and the page is as it was.</summary>
    [Fact]
    public void ThePressNamesNoRecomputeAndLeavesTheFrontPage()
    {
        byte[] front = File.ReadAllBytes(FrontPage);
        AssistWorkspace workspace = Open();

        workspace.PublishAndRemember(Sheet(workspace));

        var (_, paths, kinds) = NewestStep();
        Assert.DoesNotContain(UndoOp.Recompute, kinds);
        Assert.DoesNotContain(Relative(FrontPage), paths);
        Assert.Equal(front, File.ReadAllBytes(FrontPage));
    }

    [Fact]
    public void NotNowAnswersNothingAndMakesNoStep()
    {
        AssistWorkspace workspace = Open();

        AssistWorkspace.NotNow(Sheet(workspace));

        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.False(File.Exists(Answered));
        AssertNoPageChanged();
        Assert.Contains("hidden that links lead to", File.ReadAllText(Path.Combine(_root, "trail.txt")));
    }

    /// <summary>The band's Dismiss (#991, ruling 152): one step under its own key, so Edit reads "Undo Dismiss" and a real Publish does not.</summary>
    [Fact]
    public void DismissIsOneStepOfTheAnsweredRecordUnderItsOwnKey()
    {
        AssistWorkspace workspace = Open();
        WriteTheOffer();

        Assert.True(workspace.DismissTheHiddenPagesLine(Course, 1));

        Assert.Equal(["dismissHiddenPagesLine"], WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(_case["offer"]!.AsArray().Select(r => LinksChecklist.Key(r!["place"]!.ToString())).Order(), LinksChecklist.ReadAnswered(CourseDirectory, 1).Offered.Order());
        var (madeBy, paths, kinds) = NewestStep();
        Assert.Equal("sheet", madeBy);
        Assert.Equal([UndoOp.WriteFile], kinds);
        Assert.Equal([AnsweredPath], paths);
        AssertNoPageChanged();
        // Each page's tick as it would have started: the offer's own.
        Assert.Equal(_case["offer"]!.AsArray().Where(r => !r!["ticked"]!.GetValue<bool>()).Select(r => LinksChecklist.Key(r!["place"]!.ToString())).Order(),
                     LinksChecklist.ReadAnswered(CourseDirectory, 1).LeftUnticked.Order());
        Assert.Contains(", Dismiss", File.ReadAllText(Path.Combine(_root, "trail.txt")));
        Assert.Equal(0, LinksChecklistShowing.BandCount(new Plantoir.Core.Models.Course(Course, CourseDirectory, CourseConfiguration.Load(Path.Combine(CourseDirectory, "course_config.json"))), 1));
    }

    /// <summary>
    /// #1037: Dismiss writes back the pages left unticked before, so an answer
    /// another program holds is waited for, and past the bound the line stays
    /// and the answer is as it was, never written over as if there were none.
    /// </summary>
    [Fact]
    public void DismissWaitsForAHeldAnswerAndNeverWritesOverOneItCouldNotRead()
    {
        AssistWorkspace workspace = Open();
        WriteTheOffer();
        string ticked = LinksChecklist.Key(_case["offer"]!.AsArray().First(r => r!["ticked"]!.GetValue<bool>())!["place"]!.ToString());
        Directory.CreateDirectory(Path.GetDirectoryName(Answered)!);
        File.WriteAllText(Answered, new JsonObject { ["version"] = 1, ["offered"] = new JsonArray(ticked), ["leftUnticked"] = new JsonArray(ticked) }.ToJsonString());
        byte[] before = File.ReadAllBytes(Answered);

        using (new FileStream(Answered, FileMode.Open, FileAccess.Read, FileShare.None))
        using (HeldFiles.PausingWith(_ => { }))
            Assert.False(workspace.DismissTheHiddenPagesLine(Course, 1));
        Assert.Equal(before, File.ReadAllBytes(Answered));

        using (var holder = new FileStream(Answered, FileMode.Open, FileAccess.Read, FileShare.None))
        using (HeldFiles.PausingWith(_ => holder.Dispose()))
            Assert.True(workspace.DismissTheHiddenPagesLine(Course, 1));
        Assert.True(LinksChecklist.ReadAnswered(CourseDirectory, 1).LeftUnticked.Contains(ticked), "a page left unticked before came back ticked");
    }

    /// <summary>The offer as the build leaves it, from the contract's case.</summary>
    private void WriteTheOffer()
    {
        string path = LinksChecklistOffer.PathFor(CourseDirectory, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, new JsonObject { ["version"] = 1, ["course"] = Course, ["section"] = 1, ["buildId"] = "build-1", ["pages"] = _case["offer"]!.DeepClone() }.ToJsonString());
    }

    /// <summary>The door refuses the press before anything changes: nothing is written, the records included, and it is said as "Nothing was changed: …".</summary>
    [Fact]
    public void APageThatCannotBeWrittenChangesNothingRecordsIncluded()
    {
        AssistWorkspace workspace = Open(seams: new UndoSeams { StagingWriteFailsAt = index => index == 0 });
        LinksChecklistSheet sheet = Sheet(workspace);

        var refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        Assert.StartsWith("The pages you ticked were not published. Nothing was changed.", refusal.Message, StringComparison.Ordinal);
        AssertNoPageChanged();
        Assert.False(File.Exists(Answered));
        Assert.False(File.Exists(Kept));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    // ---- Functions: only some of the ticked pages published (#1184, ruling 225.G2) -------

    /// <summary>What the trail says of a Publish from the list, without the time.</summary>
    private static List<string> PublishLinesOf(string trail)
    {
        var said = new List<string>();
        if (!File.Exists(trail)) return said;
        foreach (string line in File.ReadAllLines(trail))
        {
            if (!line.Contains("that links led to") && !line.Contains("hidden that links lead to")) continue;
            int from = line.Contains("that links led to") ? line.IndexOf("published ", StringComparison.Ordinal) : line.IndexOf("left ", StringComparison.Ordinal);
            said.Add(line[from..]);
        }
        return said;
    }

    private List<string> PublishLines() => PublishLinesOf(Path.Combine(_root, "trail.txt"));

    /// <summary>The lines of the same press when nothing stops it.</summary>
    private List<string> LinesOfAnUnstoppedPress(IReadOnlyList<string>? ticks = null)
    {
        List<string> lines;
        using (var other = new UndoLinksChecklistStepTests())
        {
            AssistWorkspace workspace = other.Open();
            workspace.PublishAndRemember(other.Sheet(workspace, ticks));
            lines = other.PublishLines();
        }
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "trail.txt"));
        Assert.Equal(2, lines.Count);   // published, and left unticked
        return lines;
    }

    private ChangeLeftPartWay PressAndStopPartWay(EverythingStaysInUse door, IReadOnlyList<string>? ticks = null)
    {
        AssistWorkspace workspace = Open(seams: door.Seams);
        AssistRefusal refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(Sheet(workspace, ticks)));
        return Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
    }

    /// <summary>The first page is in, the second in use, and the first cannot be put back.</summary>
    private static EverythingStaysInUse TheDoor(Action<int, string>? anotherProgramSaves = null) =>
        new(fileInUseAtSwap: 1, putBackFailsAt: 0, anotherProgramSaves: anotherProgramSaves);

    /// <summary>One that never tries by itself while a test runs.</summary>
    private ChangesLeftPartWay Registry()
    {
        var registry = new ChangesLeftPartWay { KeepsTryingEvery = TimeSpan.FromHours(1) };
        _registries.Add(registry);
        return registry;
    }

    private static readonly string[] ThePages = ["Unit 2, Day 5", "Class Notes", "Worksheet"];

    private List<string> PublishedPages() =>
        [.. ThePages.Where(title => PageFrontmatter.Visibility(File.ReadAllText(_pages[title]), 1) == PageVisibility.Visible)];

    /// <summary>Publish Pages' own table: a row for each page, those the ticked class brings among them, and nothing of the records or the front page.</summary>
    [Fact]
    public void SomeOfTheTickedPagesPublishedIsThePublishTable()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = PressAndStopPartWay(door);

        Assert.Equal("Only some of the pages you ticked were published.", left.Title);
        Assert.True(left.IsSaidInATable);
        Assert.Equal(ThePages.Order(StringComparer.Ordinal), left.PageRows.Select(row => row.Page).Order(StringComparer.Ordinal));
        List<string> published = PublishedPages();
        Assert.Single(published);
        foreach (ChangeLeftPartWay.PageRow row in left.PageRows)
            Assert.Equal(published.Contains(row.Page) ? ChangeLeftPartWay.PublishedLabel : ChangeLeftPartWay.HiddenLabel, row.Now);
        Assert.Contains("Published: 1 page. Hidden: 2 pages. ", left.AsSentences);
        Assert.Equal((Course, 1), (left.CourseCode, left.Section));
        Assert.False(File.Exists(Answered));
        Assert.Empty(PublishLines());
    }

    /// <summary>Finish, from the sheet or from the banner after Not Now, publishes every page, keeps the answer, and leaves once what an unstopped Publish leaves. A Finish that did not work leaves nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinishPublishesTheRestAndLeavesTheLinesOfAPublish(bool fromTheBanner)
    {
        List<string> expected = LinesOfAnUnstoppedPress();
        using EverythingStaysInUse door = TheDoor();
        ChangesLeftPartWay registry = Registry();
        ChangeLeftPartWay left = PressAndStopPartWay(door);
        if (fromTheBanner)
        {
            registry.NotNow(left);
            left = Assert.IsType<ChangeLeftPartWay>(registry.ChangeOf(Folder, Course, 1));
        }

        ChangeLeftPartWay still = Assert.IsType<ChangeLeftPartWay>(await registry.Finish(left));
        Assert.Empty(PublishLines());

        door.LetGo();
        Assert.Null(await registry.Finish(still));
        Assert.Equal(ThePages, PublishedPages());
        Assert.True(File.Exists(Answered));
        Assert.Equal(expected, PublishLines());
        // Another window's Finish finds it done, and says nothing more.
        await registry.Finish(still);
        Assert.Equal(expected, PublishLines());
    }

    /// <summary>Another program's version of a page was kept: Finish worked all the same, and the trail says so.</summary>
    [Fact]
    public async Task AFinishThatKeptAnotherProgramsVersionLeavesTheLinesToo()
    {
        List<string> expected = LinesOfAnUnstoppedPress();
        using EverythingStaysInUse door = TheDoor((index, page) =>
        {
            if (index != 0) return;
            using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            inPlace.Write("Saved in Obsidian.\n"u8);
            inPlace.SetLength(inPlace.Position);
        });
        ChangeLeftPartWay left = PressAndStopPartWay(door);
        door.LetGo();
        ChangeLeftPartWay now = Assert.IsType<ChangeLeftPartWay>(await Registry().Finish(left));
        Assert.NotNull(now.AnotherProgramsVersion);
        Assert.Equal(expected, PublishLines());
    }

    [Fact]
    public async Task PutEverythingBackRestoresEveryPageAndLeavesNoLineOfAPublish()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = PressAndStopPartWay(door);
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        AssertNoPageChanged();
        Assert.False(File.Exists(Answered));
        Assert.Empty(PublishLines());
    }

    /// <summary>Put back from another window first: Finish made nothing, so the ordinary stop is said and the trail is silent.</summary>
    [Fact]
    public async Task FinishOnAPressPutBackElsewhereIsTheOrdinaryStop()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = PressAndStopPartWay(door);
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        ChangeLeftPartWay now = Assert.IsType<ChangeLeftPartWay>(await Registry().Finish(left));
        Assert.True(now.WasPutBackElsewhere);
        Assert.Equal("The pages you ticked were not published.", now.NotMade.Title);
        Assert.Empty(PublishLines());
    }

    /// <summary>One page alone is named, with the likely cause and no table (ruling 224.G3); Finish leaves its lines.</summary>
    [Fact]
    public async Task OnePageAloneIsNamedAndHasNoTable()
    {
        string[] one = ["Concepts/Published Once"];
        List<string> expected = LinesOfAnUnstoppedPress(one);
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = PressAndStopPartWay(door, one);
        Assert.Equal("Plantoir could not finish publishing “Published Once”.", left.Title);
        Assert.False(left.IsSaidInATable);
        Assert.Empty(left.PageRows);
        Assert.Equal((ChangeLeftPartWay.LikelyCause, ChangeLeftPartWay.DriveDisconnectedOrPageInUse), Assert.Single(left.Rows.Select(row => (row.Label, row.Value))));
        door.LetGo();
        Assert.Null(await Registry().Finish(left));
        Assert.Equal(expected, PublishLines());
    }

    /// <summary>The step cannot be found again to be put right: the title alone, and never "Nothing was changed".</summary>
    [Fact]
    public void AStepThatCannotBeFoundAgainIsTheTitleAlone()
    {
        AssistWorkspace workspace = Open();
        AssistRefusal refusal = workspace.RefusalForAPressThatStopped(new UndoStepCouldNotFinishException(1, null), Sheet(workspace), planning: false);
        Assert.Null(refusal.LeftPartWay);
        Assert.Equal("Only some of the pages you ticked were published.", refusal.ForTheTeacher);

        // With its pages known, one page alone is named.
        string Said(params string[] places) => workspace.RefusalForAPressThatStopped(new UndoStepCouldNotFinishException(1, null), Sheet(workspace), planning: false,
            publishing: new LinksChecklistPublished(places, [], [], [], 0, 0, 0)).ForTheTeacher;
        Assert.Equal("Plantoir could not finish publishing “Worksheet”.", Said("Concepts/Worksheet"));
        Assert.Equal("Only some of the pages you ticked were published.", Said("Concepts/Worksheet", "Concepts/Class Notes"));
    }

    /// <summary>
    /// The answered record cannot be written over (read-only) after the pages
    /// went in, and the first page cannot be put back: said the same, and
    /// naming no hidden file.
    /// </summary>
    [Fact]
    public void ARecordThatCannotBeWrittenLeavesThePressPartWayToo()
    {
        // The first page stays in use, so Plantoir's own tries cannot put it back either (#1068).
        using var inUse = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0);
        AssistWorkspace workspace = Open(seams: inUse.Seams);
        LinksChecklistSheet sheet = Sheet(workspace);
        Directory.CreateDirectory(Path.GetDirectoryName(Answered)!);
        File.WriteAllText(Answered, "{\"offered\": [], \"leftUnticked\": []}\n");
        File.SetAttributes(Answered, FileAttributes.ReadOnly);

        var refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        Assert.NotNull(refusal.LeftPartWay);
        Assert.StartsWith("Only some of the pages you ticked were published. ", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(UndoSwap.StagedMarker, refusal.Message, StringComparison.Ordinal);
    }

    // ---- Functions: the sheet and the section, read from source --------------------------

    private static string AppSource(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>From a signature to the end of its method.</summary>
    private static string Method(string source, string signature)
    {
        int from = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(from >= 0, $"no {signature}");
        return source[from..source.IndexOf("\n    }\n", from, StringComparison.Ordinal)];
    }

    /// <summary>The table is put in the sheet itself with the three buttons, and the window closing, or Escape, is Not Now.</summary>
    [Fact]
    public void TheSheetSaysItInItselfAndClosingItIsNotNow()
    {
        string sheet = AppSource("LinksChecklistDialog.cs");
        string shows = Method(sheet, "    private void ShowThatItIsLeftPartWay(");
        Assert.Contains("ChangeLeftPartWayDialog.PutTheTableIn(body, left, LeftPartWayIdentifier)", shows);
        Assert.Contains("ChangeLeftPartWayDialog.SetTheButtons(_dialog, left);", shows);
        Assert.Contains("ChangeLeftPartWayDialog.KeepTheButtonsInView(", shows);
        Assert.Contains("_dialog.Content = body;", shows);
        Assert.Matches(@"if \(_windowHasGone\)\s*\{\s*_left = null;\s*ChangesLeftPartWay\.Current\.NotNow\(left\);\s*return;", shows);
        Assert.DoesNotContain("new ContentDialog", shows);
        Assert.Matches(@"_windowHasGone = true;\s*LeaveItForNow\(\);", sheet);
        Assert.Contains("_window.Closed += TheWindowWent;", sheet);
        Assert.Contains("_window.Closed -= TheWindowWent;", sheet);
        Assert.Matches(@"var choice = await show\(ui\._dialog\);\s*ui\.LeaveItForNow\(\);", sheet);
        Assert.Contains("ChangesLeftPartWay.Current.NotNow(left);", Method(sheet, "    private void LeaveItForNow("));
        // The list's own Not Now is never noted for a press that published some of it.
        Assert.True(sheet.IndexOf("if (ui._beforeItStopped is not null) return null;", StringComparison.Ordinal)
                    < sheet.IndexOf("AssistWorkspace.NotNow(sheet);", StringComparison.Ordinal));
    }

    /// <summary>While Finish or Put Everything Back works, nothing closes the sheet and its three buttons are greyed: a state, never a time.</summary>
    [Fact]
    public void NothingClosesTheSheetWhileAButtonWorks()
    {
        string sheet = AppSource("LinksChecklistDialog.cs");
        Assert.Contains("if (_settling) args.Cancel = true;", sheet);
        string shows = Method(sheet, "    private void ShowSettling(");
        Assert.Contains("_settling = settling;", shows);
        Assert.Contains("ChangeLeftPartWayDialog.CanBeSettled(_dialog, !settling);", shows);
        Assert.Contains("DialogButtons.EnableClose(_dialog, !settling);", shows);
        string settles = Method(sheet, "    private async Task SettleWhatIsLeft(");
        Assert.True(settles.IndexOf("ShowSettling(true);", StringComparison.Ordinal) is > 0 and var greyed
                    && greyed < settles.IndexOf("ChangesLeftPartWay.Current.Finish(left)", StringComparison.Ordinal));
        Assert.DoesNotContain("Delay(", settles);
    }

    /// <summary>The section reads its hidden pages' line again when the banner comes and when it goes (<c>offeredWhen.whenItIsRead</c>).</summary>
    [Fact]
    public void TheHiddenPagesLineIsReadAgainWithTheBanner()
    {
        string shows = Method(AppSource("SectionDetailView.LeftPartWay.cs"), "    private void ShowTheChangeLeftPartWay(");
        int read = shows.IndexOf("if (before?.Id != _changeLeftPartWay?.Id) ReadTheHiddenPages();", StringComparison.Ordinal);
        Assert.InRange(read, 1, shows.IndexOf("if (_changeLeftPartWay is not { } change)", StringComparison.Ordinal));
        // And reading it never shows the banner again, which would read it again.
        string view = AppSource("SectionDetailView.xaml.cs");
        Assert.DoesNotContain("ShowTheChangeLeftPartWay", Method(view, "    private void ReadTheHiddenPages("));
        Assert.DoesNotContain("ShowTheChangeLeftPartWay", Method(view, "    private void ShowTheFindingsBand("));
    }

    /// <summary>
    /// Every before is read when the press is planned: a page another
    /// program changes between the plan and the make refuses the step, and
    /// that change is kept, the records unwritten.
    /// </summary>
    [Fact]
    public void EveryBeforeIsReadWhenThePressIsPlanned()
    {
        AssistWorkspace workspace = Open();
        LinksChecklistSheet sheet = Sheet(workspace);
        var step = new UndoActionStep(new UndoStepMaker("sheet", Key), Folder, Course, 1, undo: List());
        workspace.PlanThePress(sheet, step);
        string byHand = File.ReadAllText(_pages["Worksheet"]) + "\nWritten by hand meanwhile.\n";
        File.WriteAllText(_pages["Worksheet"], byHand);

        Assert.Throws<UndoStepRefusedException>(step.Make);

        Assert.Equal(byHand, File.ReadAllText(_pages["Worksheet"]));
        Assert.False(File.Exists(Answered));
        Assert.False(File.Exists(Kept));
    }

    /// <summary>The sheet's name for the Worksheet page, as a refusal names it.</summary>
    private static string WorksheetOnTheSheet(LinksChecklistSheet sheet)
    {
        foreach (LinksChecklistRow row in sheet.Rows)
            if (Path.GetFileName(row.Place) == "Worksheet") return sheet.RowTitles[LinksChecklist.Key(row.Place)];
        throw new InvalidOperationException("the case's offer has no Worksheet row");
    }

    /// <summary>
    /// W7b2-8 review 1, L1: a section page another program changes after the
    /// press was planned (in the last instant before its swap) is refused by the door, and said as the mac says it
    /// (<c>linksChecklist.wording.pageChangedSince</c>, the page named as the
    /// sheet names it), never "Nothing was changed: …" with the door's words.
    /// </summary>
    [Fact]
    public void APageChangedSinceItWasCheckedIsNamedAsTheSheetNamesIt()
    {
        string worksheet = _pages["Worksheet"];
        string byHand = File.ReadAllText(worksheet) + "\nWritten by hand meanwhile.\n";
        AssistWorkspace workspace = Open(seams: new UndoSeams
        {
            BeforeEachSwap = (_, path) =>
            {
                if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(worksheet), StringComparison.OrdinalIgnoreCase)
                    && File.ReadAllText(worksheet) != byHand)
                    File.WriteAllText(worksheet, byHand);
            },
        });
        LinksChecklistSheet sheet = Sheet(workspace);

        var refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet));

        Assert.Equal(LinksChecklistWording.Fill(LinksChecklistWording.PageChangedSince,
            new Dictionary<string, string> { ["name"] = WorksheetOnTheSheet(sheet) }), refusal.Message);
        Assert.Equal(byHand, File.ReadAllText(worksheet));
        Assert.False(File.Exists(Answered));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>
    /// W7b2-8 review 1, L1: a page the plan cannot read, and a file the door
    /// could not read just now that really cannot be read (held by another
    /// program), are the mac's unreadable-page sentence naming the course; a
    /// door refusal of a file that CAN be read is "Nothing was changed: …".
    /// </summary>
    [Fact]
    public void AnUnreadablePageIsSaidAsTheMacSaysIt()
    {
        AssistWorkspace workspace = Open();
        LinksChecklistSheet sheet = Sheet(workspace);
        string unreadable = $"“{Course}” could not be read, so nothing was changed.";
        string worksheet = Relative(_pages["Worksheet"]);
        var cannotTell = new UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.CannotTellNow, worksheet), "could not be read just now");

        Assert.Equal(unreadable, workspace.RefusalForAPressThatStopped(new IOException("held"), sheet, planning: true).Message);
        Assert.StartsWith("The pages you ticked were not published. Nothing was changed.", workspace.RefusalForAPressThatStopped(cannotTell, sheet, planning: false).Message, StringComparison.Ordinal);
        using (new FileStream(_pages["Worksheet"], FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(unreadable, workspace.RefusalForAPressThatStopped(cannotTell, sheet, planning: false).Message);
    }

    /// <summary>
    /// W7b2-3 review 1, L2: a page the press's PLAN cannot read (held by
    /// another program with no sharing while the plan reads it) is said
    /// through the press itself as the mac's unreadable-page sentence naming
    /// the course, and nothing is written. The conversation's copy of the
    /// course is saved first (the Section menu's, a fresh one each press since #1079), and
    /// the page is held only once that copy's zip is whole, so the held page meets the plan,
    /// not the copy.
    /// </summary>
    [Fact]
    public void APageThePlanCannotReadIsSaidThroughThePressAsTheMacSaysIt()
    {
        AssistWorkspace workspace = Open();
        LinksChecklistSheet sheet = Sheet(workspace);
        FileStream? held = null;
        var hooks = new SharedMediaStore.Hooks
        {
            Reached = (SharedMediaStore.WritePoint point) =>
            {
                if (point == SharedMediaStore.WritePoint.ListCopied && held is null)
                    held = new FileStream(_pages["Worksheet"], FileMode.Open, FileAccess.Read, FileShare.None);
            },
        };
        CourseArchiver.StoreForTesting.Value = (string coursesDirectory) => new SharedMediaStore(coursesDirectory, hooks: hooks);

        AssistRefusal refusal;
        try { refusal = Assert.Throws<AssistRefusal>(() => workspace.PublishAndRemember(sheet)); }
        finally
        {
            CourseArchiver.StoreForTesting.Value = null;
            held?.Dispose();
        }
        Assert.NotNull(held);

        Assert.Equal($"“{Course}” could not be read, so nothing was changed.", refusal.Message);
        AssertNoPageChanged();
        Assert.False(File.Exists(Answered));
        Assert.False(File.Exists(Kept));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>
    /// The press's code writes no page itself (W7b2-8's done list: no
    /// <c>Save</c> of the press), and the sheet tells a refused press rather
    /// than dropping it.
    /// </summary>
    [Fact]
    public void NothingInThePressWritesOutsideTheStepAndTheSheetTellsARefusal()
    {
        string press = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Assist", "AssistWorkspace.LinksChecklist.cs"));
        string dialog = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "LinksChecklistDialog.cs"));

        Assert.DoesNotMatch(@"[^\w.]Save\(", press);
        Assert.DoesNotContain("LaterClassesKept.Keep(", press, StringComparison.Ordinal);
        Assert.Contains("bool isSaidInTheSheet = refusal.SaveStopped is not null || refusal.BackupStopped is not null || refusal.LeftPartWay is not null;", dialog, StringComparison.Ordinal);
        Assert.Contains("return (isSaidInTheSheet ? null : new LinksChecklistSaid(refusal.ForTheTeacher), refusal.SaveStopped, refusal.BackupStopped, refusal.LeftPartWay);", dialog, StringComparison.Ordinal);
    }
}
