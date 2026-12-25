using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Pages published or hidden with a front page that could not follow (#1175,
/// rulings 222.3 and 223.5): the teacher is told which class it still shows
/// and how to put it right, and Try Again changes the front page only. The
/// words and cases are <c>class-planning.json</c> →
/// <c>sectionIndexPointer.whenItCannotFollow</c>. The mac's
/// <c>FrontPageStillShowsTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FrontPageStillShowsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private const string BehindDay1 = "The section’s front page still shows “Unit 1, Day 1”.";
    private const string AlreadyOne = "already been published";

    /// <summary>Tries that do not make a test wait three seconds.</summary>
    private static readonly SavePatience Brief = new(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(10));

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1175").FullName;
    private readonly string _trail;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["sectionIndexPointer"]!["whenItCannotFollow"]!;
    private string CourseFolder => Path.Combine(_folder, "courses", Code);
    private string FrontPage => Path.Combine(CourseFolder, "section1", "index.md");
    private string ListFolder => Path.Combine(_folder, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public FrontPageStillShowsTests()
    {
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        _trail = Path.Combine(_folder, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        Directory.CreateDirectory(Path.GetDirectoryName(Class(1))!);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        for (int day = 1; day <= 3; day++) Write(day, published: day == 1);
        Show(day: 1);
    }

    public void Dispose()
    {
        ReadOnly(false);
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    // ---- Functions: the contract -----------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonNode sentences = Rule["sentences"]!;
        Assert.Equal(Rule["title"]!.ToString(), FrontPageStillShows.TitleTemplate);
        Assert.Equal(sentences["onePublished"]!["readOnly"]!.ToString(), FrontPageStillShows.OnePublishedReadOnly);
        Assert.Equal(sentences["onePublished"]!["anyOther"]!.ToString(), FrontPageStillShows.OnePublishedAnyOther);
        Assert.Equal(sentences["severalPublished"]!["readOnly"]!.ToString(), FrontPageStillShows.SeveralPublishedReadOnly);
        Assert.Equal(sentences["severalPublished"]!["anyOther"]!.ToString(), FrontPageStillShows.SeveralPublishedAnyOther);
        Assert.Equal(sentences["oneHidden"]!["readOnly"]!.ToString(), FrontPageStillShows.OneHiddenReadOnly);
        Assert.Equal(sentences["oneHidden"]!["anyOther"]!.ToString(), FrontPageStillShows.OneHiddenAnyOther);
        Assert.Equal(sentences["severalHidden"]!["readOnly"]!.ToString(), FrontPageStillShows.SeveralHiddenReadOnly);
        Assert.Equal(sentences["severalHidden"]!["anyOther"]!.ToString(), FrontPageStillShows.SeveralHiddenAnyOther);
        Assert.Equal(Rule["steps"]!["readOnly"]!["windows"]!.ToString(), SaveThatStopped.TheFrontPageIsReadOnlySteps);
        Assert.Equal(Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"]!.ToString(), SaveThatStopped.TheFrontPageIsReadOnlyStepsAskAgain);
        Assert.Equal(Rule["itIs"]!["readOnly"]!.ToString(), FrontPageStillShows.ItIsReadOnly);
        Assert.Equal(Rule["doneButton"]!.ToString(), FrontPageStillShows.DoneButton);
        Assert.Equal(Rule["tryAgainButton"]!.ToString(), FrontPageStillShows.TryAgainButton);
        // Primary is drawn first on Windows, and Close last.
        Assert.Equal(["tryAgainButton", "doneButton"], Rule["buttonOrder"]!["windows"]!.AsArray().Select(name => name!.ToString()));
    }

    /// <summary>Every case that is Windows' or both platforms' for a publish or a hide, on the sheet, from an assistant, and whole across to the window. MUST FAIL with a hide said as a publish.</summary>
    [Fact]
    public void EveryCaseOfAPublishOrAHideIsSaidAsTheContractSays()
    {
        int run = 0;
        foreach (JsonNode? each in Rule["cases"]!.AsArray())
        {
            if (each!["platform"]?.ToString() == "mac") continue;
            FrontPageStillShows.After? change = each["change"]!.ToString() switch
            {
                "onePublished" => new(Hidden: false, IsSeveral: false),
                "severalPublished" => new(Hidden: false, IsSeveral: true),
                "oneHidden" => new(Hidden: true, IsSeveral: false),
                "severalHidden" => new(Hidden: true, IsSeveral: true),
                "reDated" or "rolledOver" or "madeReady" => null,   // ruling 223.4, a piece of its own
                string other => throw new Xunit.Sdk.XunitException("a change this test does not know: " + other),
            };
            if (change is not { } after) continue;
            run++;
            var behind = new FrontPageStillShows(after, each["shows"]!.ToString(), each["cause"]!.ToString() == "readOnly", Code, 1);
            var sheet = new List<string> { behind.AsQuestion.Title };
            sheet.AddRange(behind.AsQuestion.Message.Split("\n\n"));
            foreach (FactsQuestionRow row in behind.AsQuestion.Rows) sheet.Add($"{row.DrawnLabel} {row.Value}");
            Assert.Equal(each["sheet"]!.AsArray().Select(line => line!.ToString()), sheet);
            Assert.Equal(each["asAnAssistant"]!.ToString(), behind.AsSentences);
            Assert.Equal(("Try Again", "Done"), (behind.AsQuestion.Action, behind.AsQuestion.Cancel));
            Assert.Equal(behind, FrontPageStillShows.FromJson(JsonNode.Parse(behind.ToJson().ToJsonString())));
        }
        Assert.Equal(5, run);
        Assert.Null(FrontPageStillShows.FromJson(new JsonObject { ["stillShows"] = "Unit 1, Day 1" }));
    }

    // ---- Functions: from the menu ------------------------------------------------------

    /// <summary>
    /// A publish with the front page read-only: the pages are published, the
    /// change's own answer is kept, and Try Again, once the checkbox is
    /// cleared, writes the front page and nothing else, with no second Undo
    /// step. MUST FAIL with the message not carried, with a page written again, or with a step made.
    /// </summary>
    [Fact]
    public async Task APublishKeepsItsPagesAndTryAgainChangesTheFrontPageOnly()
    {
        AssistWorkspace workspace = Open(AssistSurface.Menu);
        ReadOnly(true);
        AssistToolAnswer answer = await Publish(new PlantoirTools(workspace), "Unit 1, Day 2", "Unit 1, Day 3");

        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.Equal(new FrontPageStillShows(new(Hidden: false, IsSeveral: true), "Unit 1, Day 1", true, Code, 1), behind);
        Assert.DoesNotContain("front page", answer.Summary, StringComparison.Ordinal);
        Assert.Null(answer.SaveStopped);
        Assert.Contains("publish: true", File.ReadAllText(Class(2)));
        Assert.Contains("publish: true", File.ReadAllText(Class(3)));
        Assert.Equal(1, Steps());

        // Still read-only: the same message again.
        SectionVerbs verbs = Verbs();
        Assert.Equal(behind, await verbs.TryTheFrontPageAgain(behind, "Section ▸ Publish Pages…"));
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));

        ReadOnly(false);
        var pages = new List<DateTime>();
        for (int day = 1; day <= 3; day++) pages.Add(File.GetLastWriteTimeUtc(Class(day)));
        Assert.Null(await verbs.TryTheFrontPageAgain(behind, "Section ▸ Publish Pages…"));
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
        for (int day = 1; day <= 3; day++) Assert.Equal(pages[day - 1], File.GetLastWriteTimeUtc(Class(day)));
        Assert.Equal(1, Steps());
        string trail = File.ReadAllText(_trail);
        Assert.Contains("changed nothing", trail);
        Assert.Contains("the front page only", trail);
    }

    /// <summary>The class is decided again by the rule at that moment, never remembered from the change.</summary>
    [Fact]
    public async Task TryAgainDecidesTheClassAgain()
    {
        ReadOnly(true);
        AssistToolAnswer answer = await Publish(new PlantoirTools(Open(AssistSurface.Menu)), "Unit 1, Day 2", "Unit 1, Day 3");
        ReadOnly(false);
        Write(3, published: false);
        Assert.Null(await Verbs().TryTheFrontPageAgain(answer.FrontPageStillShows!, "Section ▸ Publish Pages…"));
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage));
    }

    /// <summary>Every way pages are published or hidden says it. MUST FAIL with any one of them silent.</summary>
    [Theory]
    [InlineData("publishOne", false, false)]
    [InlineData("publishUnit", false, true)]
    [InlineData("publishDate", false, false)]
    [InlineData("hideOne", true, false)]
    [InlineData("hideTwo", true, true)]
    public async Task EveryPublishAndHideSaysIt(string way, bool hidden, bool several)
    {
        if (hidden)
        {
            for (int day = 1; day <= 3; day++) Write(day, published: true);
            Show(day: 3);
        }
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        ReadOnly(true);
        AssistToolAnswer answer = way switch
        {
            "publishOne" => await Publish(tools, "Unit 1, Day 3"),
            "publishUnit" => await Publish(tools, "Unit 1"),
            "publishDate" => Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false)),
            "hideOne" => await Hide(tools, "Unit 1, Day 3"),
            _ => await Hide(tools, "Unit 1, Day 2", "Unit 1, Day 3"),
        };
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.Equal(new FrontPageStillShows.After(hidden, several), behind.Change);
        Assert.Equal(hidden ? "Unit 1, Day 3" : "Unit 1, Day 1", behind.StillShows);
        // The day's own answer names the class only when the page does.
        Assert.DoesNotContain("now shows", answer.Summary + answer.Detail, StringComparison.Ordinal);
    }

    /// <summary>The front page followed: nothing said, and the day's answer names its class.</summary>
    [Fact]
    public async Task NothingIsSaidWhenTheFrontPageFollowed()
    {
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        CallToolResult result = await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false);
        Assert.Null(Read(result).FrontPageStillShows);
        Assert.Contains("The section's front page now shows “Unit 1, Day 3”.", result.Detail());
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
    }

    /// <summary>Right already, or with no class named on it, a read-only front page is not mentioned.</summary>
    [Theory]
    [InlineData("![[Unit 1, Day 3]]")]
    [InlineData("Welcome.")]
    public async Task AFrontPageThatShowsNoOtherClassIsNotMentioned(string line)
    {
        File.WriteAllText(FrontPage, $"---\ntitle: Section 1\npublish: true\ncreated: 2026-09-01T07:00:00.000-0400\n---\n{line}\n");
        ReadOnly(true);
        AssistToolAnswer answer = await Publish(new PlantoirTools(Open(AssistSurface.LocalWindow)), "Unit 1, Day 3");
        Assert.Null(answer.FrontPageStillShows);
        Assert.DoesNotContain("still shows", answer.Summary, StringComparison.Ordinal);
    }

    /// <summary>Held by another program and not read-only: the likely cause, never "read-only". MUST FAIL with every cause called read-only.</summary>
    [Fact]
    public async Task AHeldFrontPageIsNotCalledReadOnly()
    {
        AssistToolAnswer answer;
        using (new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.Read))
            answer = await Publish(new PlantoirTools(Open(AssistSurface.Menu)), "Unit 1, Day 3");
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.False(behind.IsReadOnly);
        Assert.Equal("The page was published, but the front page could not be changed.", behind.AsQuestion.Message);
        Assert.Single(behind.AsQuestion.Rows);
    }

    // ---- Functions: an assistant ---------------------------------------------------------

    /// <summary>
    /// Said under the answer, to the model and the teacher alike; asked again
    /// while it is read-only, only that; a plan says the title; and once the
    /// checkbox is cleared, asking again changes the front page alone. MUST
    /// FAIL with "already been published" given while the front page is behind.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public async Task AnAssistantIsToldAndAskingAgainPutsItRight(AssistSurface surface)
    {
        var tools = new PlantoirTools(Open(surface));
        string behind = BehindDay1 + " It is read-only. " + Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"];
        ReadOnly(true);
        CallToolResult result = await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 2", "Unit 1, Day 3"], preview: false);
        Assert.EndsWith("\n\n" + behind, Read(result).Summary.Replace("\r\n", "\n"));
        Assert.EndsWith("\n\n" + behind, result.Detail().Replace("\r\n", "\n"));
        Assert.Null(Read(result).FrontPageStillShows);

        Assert.Equal(behind, (await Publish(tools, "Unit 1, Day 3")).Summary);
        Assert.Equal(behind, (await Publish(tools, "Unit 1")).Summary);
        Assert.Equal(behind, Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false)).Summary);
        foreach (CallToolResult plan in new[]
                 {
                     tools.PlanPublishPages(Code, 1, ["Unit 1, Day 3"]), tools.PlanPublishPages(Code, 1, ["Unit 1"]),
                     tools.PlanPublishClassOn(Code, 1, "2026-09-12"),
                 })
        {
            Assert.True(Read(plan).IsPlan);
            Assert.Equal(BehindDay1, Read(plan).Summary);
        }

        ReadOnly(false);
        int steps = Steps();
        Assert.Contains(AlreadyOne, (await Publish(tools, "Unit 1, Day 3")).Summary);
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
        Assert.Equal(steps, Steps());
        Assert.False(Read(tools.PlanPublishPages(Code, 1, ["Unit 1, Day 3"])).IsPlan);
    }

    /// <summary>
    /// The review's H1: a term published ahead with an older class put on the
    /// front page is as the teacher wants it. Asked for a page already
    /// published, nothing is written, nothing is said of the front page and the
    /// plan is no card. MUST FAIL with the refusal not asked about.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public async Task AFrontPageThatWasNeverRefusedIsLeftAlone(AssistSurface surface)
    {
        for (int day = 1; day <= 3; day++) Write(day, published: true);
        byte[] before = File.ReadAllBytes(FrontPage);
        var tools = new PlantoirTools(Open(surface));
        var answers = new List<CallToolResult>
        {
            tools.PlanPublishPages(Code, 1, ["Unit 1, Day 2"]), tools.PlanPublishPages(Code, 1, ["Unit 1"]),
            tools.PlanPublishClassOn(Code, 1, "2026-09-10"),
            await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 2"], preview: false),
            await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1"], preview: false),
            await tools.PublishClassOn(Code, 1, "2026-09-10", NoProgress(), default, preview: false),
        };
        foreach (CallToolResult answer in answers)
        {
            Assert.False(Read(answer).IsPlan);
            Assert.Null(Read(answer).FrontPageStillShows);
            Assert.Contains("already", Read(answer).Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("front page", Read(answer).Summary, StringComparison.Ordinal);
        }
        Assert.Equal(before, File.ReadAllBytes(FrontPage));
    }

    /// <summary>Refused, and then another class was put there by hand: that is the teacher's, and is left. MUST FAIL with the class not compared.</summary>
    [Fact]
    public async Task AClassChosenSinceTheRefusalIsLeftAlone()
    {
        var tools = new PlantoirTools(Open(AssistSurface.LocalWindow));
        ReadOnly(true);
        await Publish(tools, "Unit 1, Day 2", "Unit 1, Day 3");
        ReadOnly(false);
        Show(day: 2);
        Assert.Contains(AlreadyOne, (await Publish(tools, "Unit 1, Day 3")).Summary);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage));
    }

    /// <summary>Publish Class for a Date in one window: the commands are one conversation, so after a refusal it says the message over its own answer.</summary>
    [Fact]
    public async Task TheMenusCommandsAreOneConversation()
    {
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        ReadOnly(true);
        await Publish(tools, "Unit 1, Day 3");
        AssistToolAnswer again = Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false));
        Assert.Contains("already", again.Summary, StringComparison.Ordinal);
        Assert.Equal("Unit 1, Day 1", again.FrontPageStillShows?.StillShows);
        AssistToolAnswer plan = Read(tools.PlanPublishClassOn(Code, 1, "2026-09-12"));
        Assert.Equal((true, BehindDay1), (plan.IsPlan, plan.Summary));
        Assert.False(Read(tools.PlanPublishPages(Code, 1, ["Unit 1, Day 3"])).IsPlan);
    }

    /// <summary>
    /// An outside assistant's own undo takes back a front page that followed
    /// late, with its pages; one still refused is no part of it. MUST FAIL with the late page not joined.
    /// </summary>
    [Fact]
    public async Task TodaysUndoTakesALateFrontPageBackWithItsPages()
    {
        string before = File.ReadAllText(FrontPage);
        var history = new UndoHistory();
        var tools = new PlantoirTools(Open(AssistSurface.Outside, history));
        ReadOnly(true);
        await Publish(tools, "Unit 1, Day 2", "Unit 1, Day 3");
        Assert.DoesNotContain(FrontPage, Assert.Single(history.Entries).Files.Keys);
        ReadOnly(false);
        await Publish(tools, "Unit 1, Day 3");
        UndoHistory.Entry entry = Assert.Single(history.Entries);
        Assert.Equal(before, entry.Files[FrontPage].Before);
        history.Undo();
        Assert.Equal(before, File.ReadAllText(FrontPage));
        Assert.Contains("publish: false", File.ReadAllText(Class(3)));
    }

    // ---- Functions: at Deploy --------------------------------------------------------------

    /// <summary>Said once, and only when neither the question nor a deploy is under way.</summary>
    [Fact]
    public void AtDeployItWaitsForTheEndAndIsHandedOverOnce()
    {
        var run = new SectionDeployRun(SectionKey.For(_folder, Code, 1), uiContext: null)
        {
            FrontPageLeftBehind = new(new(Hidden: true, IsSeveral: true), "Unit 1, Day 3", true, Code, 1),
        };
        run.IsAsking = true;
        Assert.Null(run.TakeTheFrontPageLeftBehind());
        run.IsAsking = false;
        run.IsPreparing = true;
        Assert.Null(run.TakeTheFrontPageLeftBehind());
        run.IsPreparing = false;
        Assert.NotNull(run.TakeTheFrontPageLeftBehind());
        Assert.Null(run.TakeTheFrontPageLeftBehind());
    }

    /// <summary>The windows say it. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("Views/SectionVerbDialog.cs", "else if (answer.FrontPageStillShows is { } behind) ShowThatTheFrontPageIsBehind(behind, answer.Summary);")]
    [InlineData("Views/SectionVerbDialog.cs", "if (args.Result != ContentDialogResult.Primary && _stage == Stage.Stopped && _frontPage is { } left)")]
    [InlineData("Views/SectionVerbDialog.cs", "if (stillBehind is null) ShowResult(answer);")]
    [InlineData("Views/SectionDetailView.xaml.cs", "_deployRun.FrontPageLeftBehind = hid?.FrontPageStillShows;")]
    [InlineData("Views/SectionDetailView.xaml.cs", "if (run is { IsPreparing: true }) run.IsPreparing = false;\n            SayAFrontPageLeftBehind();")]
    [InlineData("Views/SectionDetailView.xaml.cs", "if (answer != LaterClassesAnswer.GoAhead) SayAFrontPageLeftBehind();")]
    [InlineData("MainWindow.Verbs.cs", "await DialogGate.ShowInTurnAsync(() => FrontPageStillShowsDialog.Make(now),")]
    public void TheWindowsSayIt(string file, string text)
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", file)).Replace("\r\n", "\n");
        Assert.Contains(text, source, StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    private string Class(int day) => Path.Combine(CourseFolder, "section1", "All Classes", $"Unit 1, Day {day}.md");

    private void Write(int day, bool published) => File.WriteAllText(Class(day),
        $"---\npublish: {(published ? "true" : "false")}\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");

    private void Show(int day) => File.WriteAllText(FrontPage,
        $"---\ntitle: Section 1\npublish: true\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\n# Most Recent Class\n![[Unit 1, Day {day}]]\n");

    private void ReadOnly(bool isReadOnly)
    {
        FileAttributes now = File.GetAttributes(FrontPage);
        File.SetAttributes(FrontPage, isReadOnly ? now | FileAttributes.ReadOnly : now & ~FileAttributes.ReadOnly);
    }

    private AssistWorkspace Open(AssistSurface surface, UndoHistory? history = null) => new(_folder, new FakeLauncher(), undo: history)
    {
        Surface = surface, Patience = Brief, ProgramsOfATest = new NoneNamed(), UndoList = new UndoForThisProcess(ListFolder, null),
    };

    /// <summary>The window's runner, whose server is never needed for the front page alone.</summary>
    private SectionVerbs Verbs() => new(_folder,
        _ => throw new Xunit.Sdk.XunitException("a server was started for the front page alone"),
        (course, section, server) => new AssistToolRunner(server, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });

    /// <summary>How many steps the Undo list has begun.</summary>
    private int Steps()
    {
        int begun = 0;
        foreach (string segment in Directory.EnumerateFiles(ListFolder, "journal-*.jsonl"))
        {
            foreach (string line in File.ReadAllLines(segment))
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") begun++;
        }
        return begun;
    }

    private static IProgress<ProgressNotificationValue> NoProgress() => new Progress<ProgressNotificationValue>(_ => { });

    private static async Task<AssistToolAnswer> Publish(PlantoirTools tools, params string[] pages) =>
        Read(await tools.PublishPages(Code, 1, NoProgress(), default, pages, preview: false));

    private static async Task<AssistToolAnswer> Hide(PlantoirTools tools, params string[] pages) =>
        Read(await tools.UnpublishPages(Code, 1, NoProgress(), default, pages, preview: false));

    private static AssistToolAnswer Read(CallToolResult result) => AssistToolAnswer.FromResult(result.Detail(), result.Meta);

    /// <summary>Windows names no program.</summary>
    private sealed class NoneNamed : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) => FileHolders.NoneOrCannotTell;
    }
}
