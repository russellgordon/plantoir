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
    /// Another program saved the one page published at the same moment, and
    /// the front page is read-only: both are said, first what became of the
    /// page, then, after a blank line, the front page (the mac's
    /// <c>testAnAssistantSaysAnotherProgramsChangeBeforeTheFrontPage</c>).
    /// MUST FAIL with the front page said first.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, "page")]
    [InlineData(AssistSurface.Outside, "page")]
    [InlineData(AssistSurface.LocalWindow, "unit")]
    [InlineData(AssistSurface.LocalWindow, "date")]
    public async Task AnAssistantSaysAnotherProgramsChangeBeforeTheFrontPage(AssistSurface surface, string way)
    {
        Write(2, published: true);   // so that Day 3 is the one page of the unit still to change
        using var door = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0, everythingStaysInUse: false,
            anotherProgramSaves: (_, page) => { if (Path.GetFileName(page) == "Unit 1, Day 3.md") SaveInPlace(page, "Edited in Obsidian as the change went in.\n"); });
        var tools = new PlantoirTools(Open(surface, seams: door.Seams));
        ReadOnly(true);
        CallToolResult result = way switch
        {
            "page" => await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 3"], preview: false),
            "unit" => await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1"], preview: false),
            _ => await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false),
        };

        string both = " Another change reached “Unit 1, Day 3” as it was published. Open it in Obsidian to check it. "
            + "Likely cause: Obsidian, or a sync service such as OneDrive, saved the page at the same moment. "
            + "Also kept: “Unit 1, Day 3 (kept by Undo)”, the page as the other program saved it."
            + "\n\n" + BehindDay1 + " It is read-only. " + Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"];
        AssistToolAnswer answer = Read(result);
        Assert.EndsWith(both, answer.Summary.Replace("\r\n", "\n"));
        Assert.EndsWith(both, result.Detail().Replace("\r\n", "\n"));
        if (way == "page") Assert.Equal("Published 1 page." + both, answer.Summary);
        Assert.Null(answer.AnotherProgramChangedAPage);
        Assert.Null(answer.FrontPageStillShows);
        Assert.Contains("publish: true", File.ReadAllText(Class(3)));
    }

    /// <summary>
    /// The review's H1: a term published ahead with an older class put on the
    /// front page is as the teacher wants it. Asked for a page or a unit
    /// already published, or already hidden, nothing is written, nothing is
    /// said of the front page and the plan is no card. MUST FAIL with the
    /// refusal not asked about, for a publish or for a hide.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public async Task AFrontPageThatWasNeverRefusedIsLeftAlone(AssistSurface surface)
    {
        for (int day = 1; day <= 3; day++) Write(day, published: true);
        foreach (int day in new[] { 1, 2 })
            File.WriteAllText(Path.Combine(CourseFolder, "section1", "All Classes", $"Unit 2, Day {day}.md"),
                $"---\npublish: false\ncreated: 2026-09-{20 + day:00}T07:00:00.000-0400\n---\nBody.\n");
        byte[] before = File.ReadAllBytes(FrontPage);
        var tools = new PlantoirTools(Open(surface));
        var answers = new List<CallToolResult>
        {
            tools.PlanPublishPages(Code, 1, ["Unit 1, Day 2"]), tools.PlanPublishPages(Code, 1, ["Unit 1"]),
            tools.PlanPublishClassOn(Code, 1, "2026-09-10"),
            await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 2"], preview: false),
            await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1"], preview: false),
            await tools.PublishClassOn(Code, 1, "2026-09-10", NoProgress(), default, preview: false),
            tools.PlanUnpublishPages(Code, 1, ["Unit 2, Day 1"]), tools.PlanUnpublishPages(Code, 1, ["Unit 2"]),
            await tools.UnpublishPages(Code, 1, NoProgress(), default, ["Unit 2, Day 1"], preview: false),
            await tools.UnpublishPages(Code, 1, NoProgress(), default, ["Unit 2"], preview: false),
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
    /// Try Again writes from the window, and the menu's server is told, so an
    /// older class put back afterwards is left alone (the review's W2). MUST FAIL with the server not told.
    /// </summary>
    [Fact]
    public async Task OnceTryAgainHasWorkedTheMenusServerForgetsTheRefusal()
    {
        const string Item = "Section ▸ Publish Pages…";
        AssistWorkspace server = Open(AssistSurface.Menu);
        await using var verbs = new SectionVerbs(_folder, _ => Task.FromResult<IToolServer?>(new ServerOfTheMenu(server)),
            (course, section, tools) => new AssistToolRunner(tools, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
        ReadOnly(true);
        AssistToolAnswer answer = await verbs.Perform(SectionVerbs.PublishPages(Code, 1, ["section1/All Classes/Unit 1, Day 3"], plan: false),
                                                      Item, Code, 1, SubjectMenuLayout.Menu.Section);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.Equal("Unit 1, Day 1", server.ClassLeftOnTheFrontPage(Code, 1));

        ReadOnly(false);
        Assert.Null(await verbs.TryTheFrontPageAgain(behind, Item));
        Show(day: 1);   // chosen since, as Show on Front Page does
        AssistToolAnswer plan = await verbs.Perform(SectionVerbs.PublishClassOn(Code, 1, new DateOnly(2026, 9, 12), plan: true),
                                                    "Section ▸ Publish Class for a Date…", Code, 1, SubjectMenuLayout.Menu.Section);
        Assert.False(plan.IsPlan);
        Assert.Null(server.ClassLeftOnTheFrontPage(Code, 1));
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));

        // Anything else under the key is passed over.
        server.HearOfFrontPagesPutRight(null);
        server.HearOfFrontPagesPutRight(JsonNode.Parse("""[null, 3, {"course": 1, "section": "x"}, {"course": "ICS3U"}]"""));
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

    /// <summary>
    /// Not said while the question or the deploy is under way, nor between the
    /// two; then the pages showing the section are told, once. MUST FAIL with it said while the deploy runs.
    /// </summary>
    [Fact]
    public void AtDeployItWaitsForTheEnd()
    {
        SectionDeployRun run = ARunThatLeft("Unit 1, Day 3");
        int told = 0;
        run.PropertyChanged += (_, change) => { if (change.PropertyName == nameof(SectionDeployRun.FrontPageLeftBehind)) told++; };
        run.IsAsking = true;
        run.NoteTheFrontPageMayBeSaid();
        Assert.Null(run.FrontPageToShow());
        run.IsAsking = false;
        Assert.Null(run.FrontPageToShow());   // answered, and its deploy not begun
        run.IsPreparing = true;
        run.NoteTheFrontPageMayBeSaid();      // a second press, turned away
        Assert.Null(run.TakeTheFrontPageLeftBehind());
        run.IsPreparing = false;
        Assert.Null(run.FrontPageToShow());
        Assert.Equal(0, told);
        run.NoteTheFrontPageMayBeSaid();
        Assert.Equal("Unit 1, Day 3", run.FrontPageToShow()?.StillShows);
        Assert.Equal(1, told);
    }

    /// <summary>
    /// The review's W1: with no page of the section up when the deploy ends, it
    /// waits on the section's run for the first that comes, which alone gets
    /// it; one that could not show it leaves it for the next. MUST FAIL with it lost there.
    /// </summary>
    [Fact]
    public void AtDeployItIsKeptUntilAPageOfThatSectionShowsIt()
    {
        SectionDeployRun run = ARunThatLeft("Unit 1, Day 3");
        run.NoteTheFrontPageMayBeSaid();   // nobody is listening
        Assert.NotNull(run.FrontPageToShow());

        FrontPageStillShows taken = Assert.IsType<FrontPageStillShows>(run.TakeTheFrontPageLeftBehind());
        Assert.Null(run.TakeTheFrontPageLeftBehind());   // a second window on the section
        run.KeepTheFrontPageLeftBehind(taken);           // its dialog could not be shown
        Assert.Same(taken, run.TakeTheFrontPageLeftBehind());
        Assert.Null(run.FrontPageToShow());

        // A later deploy's own is not written over by an earlier one given back.
        run.FrontPageLeftBehind = taken with { StillShows = "Unit 1, Day 2" };
        run.KeepTheFrontPageLeftBehind(taken);
        run.NoteTheFrontPageMayBeSaid();
        Assert.Equal("Unit 1, Day 2", run.TakeTheFrontPageLeftBehind()?.StillShows);
    }

    /// <summary>
    /// Kept since a deploy, and the hide undone meanwhile: the message is no
    /// longer so, and is not to be shown. MUST FAIL with the class the front page should show not asked for.
    /// </summary>
    [Fact]
    public async Task AMessageKeptSinceADeployIsLookedAtAgain()
    {
        for (int day = 1; day <= 3; day++) Write(day, published: true);
        Show(day: 3);
        ReadOnly(true);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(
            (await Hide(new PlantoirTools(Open(AssistSurface.Menu)), "Unit 1, Day 3")).FrontPageStillShows);
        Assert.True(await SectionVerbs.TheFrontPageIsStillBehind(_folder, behind));

        Write(3, published: true);   // the hide undone: the front page is right again
        Assert.False(await SectionVerbs.TheFrontPageIsStillBehind(_folder, behind));

        Write(3, published: false);
        ReadOnly(false);
        Show(day: 1);                // another class chosen since
        Assert.False(await SectionVerbs.TheFrontPageIsStillBehind(_folder, behind));
    }

    /// <summary>
    /// A front page that cannot be read at that moment tells nothing: the
    /// message is kept, never dropped as no longer so (the review's N1). MUST
    /// FAIL with a page that could not be read taken for one put right.
    /// </summary>
    [Fact]
    public async Task AMessageIsKeptWhileTheFrontPageCannotBeRead()
    {
        for (int day = 1; day <= 2; day++) Write(day, published: true);
        Show(day: 3);
        var behind = new FrontPageStillShows(new(Hidden: true, IsSeveral: false), "Unit 1, Day 3", false, Code, 1);
        using (new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(await SectionVerbs.TheFrontPageIsStillBehind(_folder, behind));
        Assert.True(await SectionVerbs.TheFrontPageIsStillBehind(_folder, behind));
        Assert.Contains("if (isStillSo is null) return;", Body(SourceOf("Plantoir/Views/SectionDetailView.xaml.cs"), "    private async Task SayAFrontPageLeftBehindAsync("));
    }

    /// <summary>
    /// The section's OWN page says it, as it appears, as the deploy ends and as
    /// the window comes to the front; never the window over whatever section
    /// shows (W1). Read from source: the app cannot be loaded here.
    /// </summary>
    [Fact]
    public void TheSectionsOwnPageSaysIt()
    {
        string view = SourceOf("Plantoir/Views/SectionDetailView.xaml.cs");
        const string Asks = "_ = SayAFrontPageLeftBehindAsync();";
        foreach (string method in new[] { "    private void OnLoaded(", "    private void OnDeployRunChanged(", "    private void OnWindowActivated(" })
            Assert.Contains(Asks, Body(view, method));
        string says = Body(view, "    private async Task SayAFrontPageLeftBehindAsync(");
        int looks = says.IndexOf("await SectionVerbs.TheFrontPageIsStillBehind(folder, waiting)", StringComparison.Ordinal);
        Assert.True(looks > 0 && looks < says.IndexOf("await DialogGate.ShowInTurnAsync(", StringComparison.Ordinal), "shown without being looked at again");
        Assert.Contains("() => !_isTornDown && IsLoaded && (taken ??= _deployRun.TakeTheFrontPageLeftBehind()) is not null", says);
        Assert.Contains("_deployRun.KeepTheFrontPageLeftBehind(said);", says);
        Assert.DoesNotContain("Task.Delay", says);
        Assert.DoesNotContain("FrontPageStillShowsDialog", SourceOf("Plantoir/MainWindow.Verbs.cs"));
    }

    /// <summary>The windows say it. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("Views/SectionVerbDialog.cs", "else if (answer.FrontPageStillShows is { } behind) ShowThatTheFrontPageIsBehind(behind, answer.Summary);")]
    [InlineData("Views/SectionVerbDialog.cs", "if (args.Result != ContentDialogResult.Primary && _stage == Stage.Stopped && _frontPage is { } left)")]
    [InlineData("Views/SectionVerbDialog.cs", "if (stillBehind is null) ShowResult(answer);")]
    [InlineData("Views/SectionDetailView.xaml.cs", "_deployRun.FrontPageLeftBehind = hid?.FrontPageStillShows;")]
    [InlineData("Views/SectionDetailView.xaml.cs", "if (run is { IsPreparing: true }) run.IsPreparing = false;\n            AFrontPageLeftBehindMayBeSaid();")]
    [InlineData("Views/SectionDetailView.xaml.cs", "if (answer != LaterClassesAnswer.GoAhead) AFrontPageLeftBehindMayBeSaid();")]
    [InlineData("Services/McpClient.cs", "meta[Plantoir.Core.Assist.AssistWorkspace.FrontPagesPutRightMetaKey] = putRight;")]
    [InlineData("../Plantoir.Mcp/Program.cs", "workspace.HearOfFrontPagesPutRight(context.Params?.Meta?[AssistWorkspace.FrontPagesPutRightMetaKey]);")]
    public void TheWindowsSayIt(string file, string text)
    {
        Assert.Contains(text, SourceOf("Plantoir/" + file), StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    private static string SourceOf(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", file)).Replace("\r\n", "\n");

    /// <summary>From <paramref name="signature"/> to the member's closing brace at four spaces.</summary>
    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start > 0, "no " + signature);
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    /// <summary>A section's run whose question hid classes that the front page could not follow.</summary>
    private SectionDeployRun ARunThatLeft(string shown) => new(SectionKey.For(_folder, Code, 1), uiContext: null)
    {
        FrontPageLeftBehind = new(new(Hidden: true, IsSeveral: true), shown, true, Code, 1),
    };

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

    /// <summary>Another program saves <paramref name="page"/> in place, as Obsidian does.</summary>
    private static void SaveInPlace(string page, string content)
    {
        using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        inPlace.Write(System.Text.Encoding.UTF8.GetBytes(content));
        inPlace.SetLength(inPlace.Position);
    }

    private AssistWorkspace Open(AssistSurface surface, UndoHistory? history = null, UndoSeams? seams = null) => new(_folder, new FakeLauncher(), undo: history)
    {
        UndoSeams = seams, Surface = surface, Patience = Brief, ProgramsOfATest = new NoneNamed(), UndoList = new UndoForThisProcess(ListFolder, null),
    };

    /// <summary>The window's runner, whose server is never needed for the front page alone.</summary>
    private SectionVerbs Verbs() => new(_folder,
        _ => throw new Xunit.Sdk.XunitException("a server was started for the front page alone"),
        (course, section, server) => new AssistToolRunner(server, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });

    /// <summary>How many steps the Undo list has begun: none while its folder is not there, as an outside assistant's change puts no step on it and so never makes it.</summary>
    private int Steps()
    {
        int begun = 0;
        if (!Directory.Exists(ListFolder)) return begun;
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

    /// <summary>The menu's server, told with the next call as <c>McpClient</c> tells it.</summary>
    private sealed class ServerOfTheMenu : IToolServer, IHearsTheMenu
    {
        private readonly AssistWorkspace _workspace;
        private readonly AssistScenarioTests.RealTools _tools;
        private readonly List<JsonNode?> _putRight = [];

        public ServerOfTheMenu(AssistWorkspace workspace)
        {
            _workspace = workspace;
            _tools = new AssistScenarioTests.RealTools(workspace);
        }

        public string? MenuOfTheNextCalls { get; set; }
        public string? CourseOfTheNextCalls { get; set; }
        public bool TheNextCallsTryAgain { get; set; }
        public void TheFrontPageWasPutRight(string courseCode, int section) => _putRight.Add(AssistWorkspace.FrontPagePutRight(courseCode, section));

        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null, CancellationToken cancellation = default)
        {
            _workspace.HearOfFrontPagesPutRight(new JsonArray(_putRight.ToArray()));
            _putRight.Clear();
            return _tools.CallTool(name, arguments, progress, cancellation);
        }
    }

    /// <summary>Windows names no program.</summary>
    private sealed class NoneNamed : IProgramUsingAFile
    {
        public FileHolders WhoHolds(string fullPath) => FileHolders.NoneOrCannotTell;
    }
}
