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
/// A section's pages changed with a front page that could not follow (#1175,
/// rulings 222.3, 223.4 and 223.5): the teacher is told which class it still shows
/// and how to put it right, and Try Again changes the front page only. Asked
/// again, what it would show, or shows now, is all that is said (rulings 227.3
/// and 227.4). The
/// words and cases are <c>class-planning.json</c> →
/// <c>sectionIndexPointer.whenItCannotFollow</c>. The mac's
/// <c>FrontPageStillShowsTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FrontPageStillShowsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";

    /// <summary>Tries that do not make a test wait three seconds.</summary>
    private static readonly SavePatience Brief = new(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(10));

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-1175").FullName;
    private readonly string _trail;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["sectionIndexPointer"]!["whenItCannotFollow"]!;
    private static string BehindDay1 => Rule["title"]!.ToString().Replace("{class}", "Unit 1, Day 1", StringComparison.Ordinal);
    private static string AlreadyOne => AssistWording.AlreadyPublishedOne;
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

    /// <summary>
    /// The line <c>activityTrail.mustRecord</c> has for the message, ruling
    /// 222.3's own sentence: once to an assistant; from the menu by the window
    /// that shows it, each time, and never by the server. MUST FAIL with no line.
    /// </summary>
    [Fact]
    public async Task TheMessageIsOnTheTrailEachTimeItIsSaid()
    {
        string line = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(each => each!["event"]!.ToString() == "front page still shows another class")!["line"]!.ToString()
            .Replace("{course}/{section}", Code + "/1", StringComparison.Ordinal).Replace("{shown}", "Unit 1, Day 1", StringComparison.Ordinal);
        int Lines() => File.Exists(_trail) ? File.ReadAllText(_trail).Split(line).Length - 1 : 0;
        ReadOnly(true);

        await Publish(new PlantoirTools(Open(AssistSurface.Outside)), "Unit 1, Day 2");
        Assert.Equal(1, Lines());
        AssistToolAnswer answer = await Publish(new PlantoirTools(Open(AssistSurface.Menu)), "Unit 1, Day 3");
        Assert.Equal(1, Lines());
        Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows).NoteThatItIsSaid();
        Assert.Equal(2, Lines());

        string Source(params string[] parts) => File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", .. parts]));
        Assert.Contains("behind.NoteThatItIsSaid();", Source("SectionVerbDialog.cs"));
        Assert.Contains("behind.NoteThatItIsSaid();", Source("StartOfYearDialog.cs"));
        Assert.Contains("behind.NoteThatItIsSaid();", Source("FrontPageStillShowsDialog.cs"));
    }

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
        Assert.Equal(sentences["reDated"]!["readOnly"]!.ToString(), FrontPageStillShows.ReDatedReadOnly);
        Assert.Equal(sentences["reDated"]!["anyOther"]!.ToString(), FrontPageStillShows.ReDatedAnyOther);
        Assert.Equal(sentences["rolledOver"]!["readOnly"]!.ToString(), FrontPageStillShows.RolledOverReadOnly);
        Assert.Equal(sentences["rolledOver"]!["anyOther"]!.ToString(), FrontPageStillShows.RolledOverAnyOther);
        Assert.Equal(sentences["madeReady"]!["readOnly"]!.ToString(), FrontPageStillShows.MadeReadyReadOnly);
        Assert.Equal(sentences["madeReady"]!["anyOther"]!.ToString(), FrontPageStillShows.MadeReadyAnyOther);
        Assert.Equal(Rule["steps"]!["readOnly"]!["windows"]!.ToString(), SaveThatStopped.TheFrontPageIsReadOnlySteps);
        Assert.Equal(Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"]!.ToString(), SaveThatStopped.TheFrontPageIsReadOnlyStepsAskAgain);
        Assert.Equal(Rule["itIs"]!["readOnly"]!.ToString(), FrontPageStillShows.ItIsReadOnly);
        Assert.Equal(Rule["askedAgain"]!["nowShows"]!.ToString(), FrontPageStillShows.NowShowsTemplate);
        Assert.Equal(Rule["askedAgain"]!["wouldShow"]!.ToString(), FrontPageStillShows.WouldShowTemplate);
        Assert.Equal(Rule["doneButton"]!.ToString(), FrontPageStillShows.DoneButton);
        Assert.Equal(Rule["tryAgainButton"]!.ToString(), FrontPageStillShows.TryAgainButton);
        // Primary is drawn first on Windows, and Close last.
        Assert.Equal(["tryAgainButton", "doneButton"], Rule["buttonOrder"]!["windows"]!.AsArray().Select(name => name!.ToString()));
    }

    /// <summary>Every case that is Windows' or both platforms', the three changes of ruling 223.4 among them, on the sheet, from an assistant, and whole across to the window. MUST FAIL with a hide said as a publish, or with the one page published not named.</summary>
    [Fact]
    public void EveryCaseOfAPublishOrAHideIsSaidAsTheContractSays()
    {
        int run = 0;
        foreach (JsonNode? each in Rule["cases"]!.AsArray())
        {
            if (each!["platform"]?.ToString() == "mac") continue;
            FrontPageStillShows.After after = each["change"]!.ToString() switch
            {
                "onePublished" => Published(each["page"]!.ToString()),
                "severalPublished" => Published("one page", "another"),
                "oneHidden" => Hid("one page"),
                "severalHidden" => Hid("one page", "another"),
                "reDated" => FrontPageStillShows.After.ReDated(each["nouns"]!.ToString() == "meetings" ? ClassNoun.Meeting : ClassNoun.Class),
                "rolledOver" => FrontPageStillShows.After.RolledOver(each["course"]!.ToString()),
                "madeReady" => FrontPageStillShows.After.MadeReady(each["course"]!.ToString()),
                string other => throw new Xunit.Sdk.XunitException("a change this test does not know: " + other),
            };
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
        Assert.Equal(8, run);
        Assert.Null(FrontPageStillShows.FromJson(new JsonObject { ["stillShows"] = "Unit 1, Day 1" }));
    }

    /// <summary>
    /// Every <c>askedAgain</c> case, from an assistant and from Publish Class
    /// for a Date: the change refused the front page, then the plan, then the
    /// same change again. MUST FAIL with the title said as the plan, or with
    /// "already" said once the front page has gone in.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, false)]
    [InlineData(AssistSurface.Outside, false)]
    [InlineData(AssistSurface.LocalWindow, true)]
    [InlineData(AssistSurface.Outside, true)]
    [InlineData(AssistSurface.Menu, true)]
    public async Task EveryCaseOfAskingAgainIsSaidAsTheContractSays(AssistSurface surface, bool byItsDate)
    {
        int run = 0;
        foreach (JsonNode? each in Rule["askedAgain"]!["cases"]!.AsArray())
        {
            bool hides = each!["change"]!.ToString() switch
            {
                "onePublished" => false,
                "oneHidden" => true,
                string other => throw new Xunit.Sdk.XunitException("a change this test does not know: " + other),
            };
            if (hides && byItsDate) continue;   // no command hides by a date
            run++;
            string shown = each["shown"]!.ToString(), right = each["class"]!.ToString(), page = hides ? shown : right;
            LayOut(shown, "2026-10-05", published: true);
            LayOut(right, hides ? "2026-10-01" : "2026-10-09", published: hides);
            ReadOnly(false);
            File.WriteAllText(FrontPage, $"---\ntitle: Section 1\npublish: true\ncreated: 2026-10-05T07:00:00.000-0400\n---\n# Most Recent Class\n![[{shown}]]\n");
            ReadOnly(true);
            var tools = new PlantoirTools(Open(surface));
            async Task<CallToolResult> Change() => byItsDate
                ? await tools.PublishClassOn(Code, 1, "2026-10-09", NoProgress(), default, preview: false)
                : hides ? await tools.UnpublishPages(Code, 1, NoProgress(), default, [page], preview: false)
                        : await tools.PublishPages(Code, 1, NoProgress(), default, [page], preview: false);
            await Change();

            AssistToolAnswer plan = Read(byItsDate ? tools.PlanPublishClassOn(Code, 1, "2026-10-09")
                : hides ? tools.PlanUnpublishPages(Code, 1, [page]) : tools.PlanPublishPages(Code, 1, [page]));
            Assert.Equal((true, each["plan"]!.ToString()), (plan.IsPlan, plan.Summary));
            Assert.Null(plan.PlanTable);

            ReadOnly(!each["canBeWritten"]!.GetValue<bool>());
            CallToolResult result = await Change();
            AssistToolAnswer answer = Read(result);
            if (each["answer"]?.ToString() is { } whole)
            {
                Assert.Equal((whole, whole), (answer.Summary, result.Detail()));
                Assert.Null(answer.FrontPageStillShows);
                Assert.Contains($"![[{right}]]", File.ReadAllText(FrontPage));
            }
            else
            {
                string title = Rule["title"]!.ToString().Replace("{class}", shown, StringComparison.Ordinal);
                if (surface == AssistSurface.Menu) Assert.Equal(title, answer.FrontPageStillShows?.Title);
                else Assert.StartsWith(title, answer.Summary, StringComparison.Ordinal);
                Assert.Contains($"![[{shown}]]", File.ReadAllText(FrontPage));
            }
        }
        Assert.Equal(byItsDate ? 2 : 3, run);
    }

    /// <summary>
    /// Publish Class for a Date asked again and refused again, then the
    /// checkbox cleared: Try Again ends on the class the front page now shows,
    /// however often it was refused, while a first publish's Try Again, and one
    /// that finds the page put right by hand, end on the answer they had. MUST
    /// FAIL with "already" kept.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task TryAgainEndsOnWhatHasJustChanged(bool isAskedAgain, bool isPutRightByHand)
    {
        const string Item = "Section ▸ Publish Class for a Date…";
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        async Task<AssistToolAnswer> Ask() => Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false));
        ReadOnly(true);
        AssistToolAnswer answer = await Ask();
        if (isAskedAgain) answer = await Ask();
        Assert.Equal(isAskedAgain, answer.Summary == AlreadyOne);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        SectionVerbs verbs = Verbs();
        behind = Assert.IsType<FrontPageStillShows>((await verbs.TryTheFrontPageAgain(behind, Item)).StillBehind);

        ReadOnly(false);
        if (isPutRightByHand) Show(day: 3);
        FrontPageTry tried = await verbs.TryTheFrontPageAgain(behind, Item);
        Assert.Null(tried.StillBehind);
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
        Assert.Equal(isAskedAgain && !isPutRightByHand ? NowShows("Unit 1, Day 3") : answer.Summary, behind.AnswerAfter(tried, answer.Summary));
    }

    /// <summary>The one page is named by its file, as Plantoir's other messages name it, never by a title of its own (the mac's <c>testTheOnePageIsNamedByItsFile</c>). MUST FAIL with the title said.</summary>
    [Theory]
    [InlineData("page")]
    [InlineData("unit")]
    [InlineData("date")]
    public async Task TheOnePageIsNamedByItsFile(string way)
    {
        Write(2, published: true);   // so that Day 3 is the one page of the unit still to change
        File.WriteAllText(Class(3), "---\ntitle: Loops and lists\npublish: false\ncreated: 2026-09-12T07:00:00.000-0400\n---\nBody.\n");
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        async Task<AssistToolAnswer> OnItsDate() => Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false));
        ReadOnly(true);
        AssistToolAnswer first = way switch
        {
            "page" => await Publish(tools, "Unit 1, Day 3"),
            "unit" => await Publish(tools, "Unit 1"),
            _ => await OnItsDate(),
        };
        Assert.Equal("Unit 1, Day 3", first.FrontPageStillShows?.Change.Named);
        Assert.Equal("Unit 1, Day 3", (await OnItsDate()).FrontPageStillShows?.Change.Named);
    }

    /// <summary>
    /// Refused, and the right class put there by hand meanwhile, before the plan
    /// or after it: nothing was left to change, so the ordinary answer is the
    /// whole answer. MUST FAIL with the front page said to show it "now".
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, false)]
    [InlineData(AssistSurface.LocalWindow, true)]
    [InlineData(AssistSurface.Menu, false)]
    [InlineData(AssistSurface.Menu, true)]
    public async Task PutRightByHandMeanwhileTheOrdinaryAnswerIsTheAnswer(AssistSurface surface, bool planIsReadFirst)
    {
        var tools = new PlantoirTools(Open(surface));
        ReadOnly(true);
        await Publish(tools, "Unit 1, Day 3");
        if (planIsReadFirst) Assert.True(Read(tools.PlanPublishClassOn(Code, 1, "2026-09-12")).IsPlan);
        ReadOnly(false);
        Show(day: 3);
        AssistToolAnswer plan = Read(tools.PlanPublishClassOn(Code, 1, "2026-09-12"));
        Assert.Equal((false, AlreadyOne), (plan.IsPlan, plan.Summary));
        Assert.Equal(AlreadyOne, Read(await tools.PublishClassOn(Code, 1, "2026-09-12", NoProgress(), default, preview: false)).Summary);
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
        Assert.Equal(new FrontPageStillShows(Published("Unit 1, Day 2", "Unit 1, Day 3"), "Unit 1, Day 1", true, Code, 1), behind);
        Assert.DoesNotContain("front page", answer.Summary, StringComparison.Ordinal);
        Assert.Null(answer.SaveStopped);
        Assert.Contains("publish: true", File.ReadAllText(Class(2)));
        Assert.Contains("publish: true", File.ReadAllText(Class(3)));
        Assert.Equal(1, Steps());

        // Still read-only: the same message again.
        SectionVerbs verbs = Verbs();
        Assert.Equal(behind, (await verbs.TryTheFrontPageAgain(behind, "Section ▸ Publish Pages…")).StillBehind);
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));

        ReadOnly(false);
        var pages = new List<DateTime>();
        for (int day = 1; day <= 3; day++) pages.Add(File.GetLastWriteTimeUtc(Class(day)));
        Assert.Null((await verbs.TryTheFrontPageAgain(behind, "Section ▸ Publish Pages…")).StillBehind);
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
        Assert.Null((await Verbs().TryTheFrontPageAgain(answer.FrontPageStillShows!, "Section ▸ Publish Pages…")).StillBehind);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage));
    }

    /// <summary>Every way pages are published or hidden says it, naming one page published alone. MUST FAIL with any one of them silent.</summary>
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
        string[] moved = several ? ["Unit 1, Day 2", "Unit 1, Day 3"] : ["Unit 1, Day 3"];
        Assert.Equal(hidden ? Hid(moved) : Published(moved), behind.Change);
        Assert.Equal(hidden || several ? null : "Unit 1, Day 3", behind.Change.Named);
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
        Assert.Equal(Rule["sentences"]!["onePublished"]!["anyOther"]!.ToString().Replace("{page}", "Unit 1, Day 3", StringComparison.Ordinal),
                     behind.AsQuestion.Message);
        Assert.Single(behind.AsQuestion.Rows);
    }

    // ---- Functions: an assistant ---------------------------------------------------------

    /// <summary>
    /// Said under the answer, to the model and the teacher alike; asked again
    /// while it is read-only, only that; a plan says what the front page would
    /// show; and once the checkbox is cleared, asking again changes the front
    /// page alone and says only that. MUST FAIL with "already been published"
    /// given while the front page is behind.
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
            Assert.Equal(WouldShow("Unit 1, Day 3", "Unit 1, Day 1"), Read(plan).Summary);
        }

        ReadOnly(false);
        int steps = Steps();
        Assert.Equal(NowShows("Unit 1, Day 3"), (await Publish(tools, "Unit 1, Day 3")).Summary);
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
        Assert.Equal(steps, Steps());
        Assert.Equal(AlreadyOne, (await Publish(tools, "Unit 1, Day 3")).Summary);   // nothing has just changed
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
        if (way == "page") Assert.Equal("Published “Unit 1, Day 3”." + both, answer.Summary);
        Assert.Null(answer.AnotherProgramChangedAPage);
        Assert.Null(answer.FrontPageStillShows);
        Assert.Contains("publish: true", File.ReadAllText(Class(3)));
    }

    /// <summary>
    /// The same from the menu, a publish and a hide: the window is told of
    /// both, each on its own, and the answer says neither (#1175). MUST FAIL
    /// with one of the two not carried.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheMenusWindowIsToldOfBoth(bool hides)
    {
        if (hides)
        {
            Write(3, published: true);
            Show(day: 3);
        }
        using var door = new EverythingStaysInUse(fileInUseAtSwap: null, putBackFailsAt: 0, everythingStaysInUse: false,
            anotherProgramSaves: (_, page) => { if (Path.GetFileName(page) == "Unit 1, Day 3.md") SaveInPlace(page, "Edited in Obsidian as the change went in.\n"); });
        var tools = new PlantoirTools(Open(AssistSurface.Menu, seams: door.Seams));
        ReadOnly(true);
        AssistToolAnswer answer = Read(hides
            ? await tools.UnpublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 3"], preview: false)
            : await tools.PublishPages(Code, 1, NoProgress(), default, ["Unit 1, Day 3"], preview: false));
        Assert.Equal(hides ? "Unit 1, Day 3" : "Unit 1, Day 1", answer.FrontPageStillShows?.StillShows);
        Assert.Equal($"Another change reached “Unit 1, Day 3” as it was {(hides ? "hidden" : "published")}.", answer.AnotherProgramChangedAPage?.Title);
        Assert.DoesNotContain("Another change", answer.Summary);
        Assert.DoesNotContain("front page", answer.Summary);
    }

    /// <summary>
    /// The dialog says both, one after the other: the front page first, and
    /// after its Done, or a Try Again that worked, what another program did,
    /// whose OK shows the answer. Read from source. MUST FAIL with the second dropped.
    /// </summary>
    [Fact]
    public void TheDialogSaysTheOtherProgramOnceTheFrontPageIsOver()
    {
        string dialog = SourceOf("Plantoir/Views/SectionVerbDialog.cs");
        string next = Body(dialog, "    private void ShowWhatFollowsTheFrontPage(string answer)");
        Assert.Matches(@"if \(_toldNext is \{ \} raced\)\s*\{\s*_toldNext = null;\s*ShowWhatAnotherProgramChanged\(raced, answer\);\s*\}\s*else ShowResult\(answer\);", next);
        string tried = Body(dialog, "    private async Task TryTheFrontPageAgain(FrontPageStillShows behind, string answer)");
        Assert.Contains("ShowWhatFollowsTheFrontPage(behind.AnswerAfter(tried, answer));", tried);
        Assert.DoesNotContain("_toldNext", tried);   // still refused: it waits on
        Assert.Matches(@"LeaveTheFrontPage\(\);\s*OnceItStaysOpen\(\(\) => ShowWhatFollowsTheFrontPage\(left\.Answer\)\);", dialog);
        Assert.Matches(@"_toldNext = answer\.AnotherProgramChangedAPage;[^\n]*\n\s*ShowThatTheFrontPageIsBehind\(behind, answer\.Summary\);", dialog);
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
        Assert.Equal((true, WouldShow("Unit 1, Day 3", "Unit 1, Day 1")), (plan.IsPlan, plan.Summary));
        Assert.Null(plan.PlanTable);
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
        Assert.Null((await verbs.TryTheFrontPageAgain(behind, Item)).StillBehind);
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

    // ---- Functions: Re-date Classes, Roll Over and Get Ready (ruling 223.4) ------------------

    /// <summary>
    /// Each of the three says it, over its own answer, with the cause as it
    /// is, and Try Again then changes the front page alone: no page written
    /// again, no second Undo step. MUST FAIL with any one of them silent, or a rollover said as a re-date.
    /// </summary>
    [Theory]
    [InlineData("reDated", true)]
    [InlineData("reDated", false)]
    [InlineData("rolledOver", true)]
    [InlineData("rolledOver", false)]
    [InlineData("madeReady", true)]
    [InlineData("madeReady", false)]
    public async Task EachOfTheThreeSaysItAndTryAgainChangesTheFrontPageOnly(string way, bool isReadOnly)
    {
        using var scheduler = new FakeScheduler(_folder);
        string shown = ReadyFor(way), right = way == "madeReady" ? "Unit 1, Day 1" : "Unit 1, Day 3";
        AssistWorkspace workspace = Open(AssistSurface.Menu);
        FrontPageStillShows? said;
        string answer;
        using (isReadOnly ? null : new FileStream(FrontPage, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            ReadOnly(isReadOnly);
            (said, answer) = await Do(way, workspace);
        }
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(said);
        Assert.Equal((shown, isReadOnly), (behind.StillShows, behind.IsReadOnly));
        string sentence = way switch
        {
            "reDated" => "The classes were re-dated",
            "rolledOver" => "ICS3U Section 1 was rolled over",
            _ => "ICS3U Section 1 is ready for the start of the year",
        } + (isReadOnly ? ", but the front page is read-only." : ", but the front page could not be changed.");
        Assert.StartsWith(sentence, behind.AsQuestion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Finder", behind.AsQuestion.Message + behind.AsSentences, StringComparison.Ordinal);
        Assert.DoesNotContain("still shows", answer, StringComparison.Ordinal);
        if (way == "rolledOver") Assert.Contains(AssistWording.RolloverKeptTheSameWebsite, answer, StringComparison.Ordinal);
        Assert.Equal(1, Steps());

        // As the window has it: whole, across from the server.
        behind = Assert.IsType<FrontPageStillShows>(FrontPageStillShows.FromJson(JsonNode.Parse(behind.ToJson().ToJsonString())));
        SectionVerbs verbs = Verbs();
        if (isReadOnly) Assert.Equal(behind, (await verbs.TryTheFrontPageAgain(behind, "the item")).StillBehind);
        Assert.Contains($"![[{shown}]]", File.ReadAllText(FrontPage));

        ReadOnly(false);
        string[] before = [File.ReadAllText(Class(1)), File.ReadAllText(Class(2)), File.ReadAllText(Class(3))];
        Assert.Null((await verbs.TryTheFrontPageAgain(behind, "the item")).StillBehind);
        Assert.Contains($"![[{right}]]", File.ReadAllText(FrontPage));
        Assert.Equal(before, new[] { File.ReadAllText(Class(1)), File.ReadAllText(Class(2)), File.ReadAllText(Class(3)) });
        Assert.Equal(1, Steps());
    }

    /// <summary>A club's are meetings. MUST FAIL with the class word said of one.</summary>
    [Fact]
    public async Task AClubsMeetingsWereReDated()
    {
        string config = Path.Combine(CourseFolder, "course_config.json");
        File.WriteAllText(config, File.ReadAllText(config).Replace("\"unit_word\"", "\"class_noun\": \"meeting\", \"unit_word\"", StringComparison.Ordinal));
        ReadyFor("reDated");
        ReadOnly(true);
        (FrontPageStillShows? behind, _) = await Do("reDated", Open(AssistSurface.Menu));
        Assert.StartsWith("The meetings were re-dated, but the front page is read-only.", behind!.AsQuestion.Message, StringComparison.Ordinal);
    }

    /// <summary>With no class named on the front page, none of the three mentions it.</summary>
    [Theory]
    [InlineData("reDated")]
    [InlineData("rolledOver")]
    [InlineData("madeReady")]
    public async Task AFrontPageWithNoClassOnItIsNotMentionedByTheThree(string way)
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor(way);
        File.WriteAllText(FrontPage, "---\ntitle: Section 1\npublish: true\n---\nWelcome.\n");
        ReadOnly(true);
        (FrontPageStillShows? behind, _) = await Do(way, Open(AssistSurface.Menu));
        Assert.Null(behind);
    }

    /// <summary>Undo of the change puts the front page back too, when it followed late.</summary>
    [Fact]
    public async Task UndoOfGetReadyPutsALateFrontPageBack()
    {
        ReadyFor("madeReady");
        ReadOnly(true);
        (FrontPageStillShows? behind, _) = await Do("madeReady", Open(AssistSurface.Menu));
        ReadOnly(false);
        Assert.Null((await Verbs().TryTheFrontPageAgain(behind!, "the item")).StillBehind);
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
        Assert.Equal(UndoOutcomeKind.Undone, new UndoForThisProcess(ListFolder, null).Door().Undo().Kind);
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
        Assert.Contains("publish: true", File.ReadAllText(Class(3)));
    }

    /// <summary>
    /// An assistant is told under the whole answer, the website's part
    /// included; asked again while it is behind, a re-date says only that and a
    /// rollover the website and then that, neither "already"; the plan says
    /// what the front page would show, first; and once the checkbox is cleared
    /// the front page follows, said last. MUST FAIL with "already" said while
    /// it is behind, or once it has just followed.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, false)]
    [InlineData(AssistSurface.LocalWindow, true)]
    [InlineData(AssistSurface.Outside, false)]
    [InlineData(AssistSurface.Outside, true)]
    public async Task AnAssistantReDatesOrRollsOverAndAskingAgainPutsItRight(AssistSurface surface, bool rollsOver)
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor("reDated");
        string behind = BehindDay1 + " It is read-only. " + Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"];
        string already = AssistWording.EveryPageIsAlreadyOnItsDay(Code, "1");
        (string website, string rollover) = rollsOver ? ("same", "yes") : ("", "");
        var tools = new PlantoirTools(Open(surface));
        ReadOnly(true);
        CallToolResult first = await tools.ReDateClasses(Code, 1, website: website, rollover: rollover);
        Assert.EndsWith("\n\n" + behind, Read(first).Summary.Replace("\r\n", "\n"));
        Assert.EndsWith("\n\n" + behind, first.Detail().Replace("\r\n", "\n"));
        Assert.Equal(rollsOver, SaysTheWebsite(Read(first).Summary));

        AssistToolAnswer again = Read(await tools.ReDateClasses(Code, 1, website: website, rollover: rollover));
        Assert.DoesNotContain(already, again.Summary + again.Detail, StringComparison.Ordinal);
        if (rollsOver)
        {
            Assert.True(SaysTheWebsite(again.Summary), again.Summary);
            Assert.EndsWith("\n\n" + behind, again.Summary.Replace("\r\n", "\n"));
        }
        else Assert.Equal(behind, again.Summary);
        AssistToolAnswer plan = Read(await tools.PlanReDateClasses(Code, 1, website: website, rollover: rollover));
        Assert.True(plan.IsPlan);
        string wouldShow = WouldShow("Unit 1, Day 3", "Unit 1, Day 1");
        // A rollover's plan goes on to what it would do about the website.
        if (rollsOver) Assert.StartsWith(wouldShow + "\n\n", plan.Summary.Replace("\r\n", "\n"), StringComparison.Ordinal);
        else Assert.Equal(wouldShow, plan.Summary);
        Assert.DoesNotContain(already, plan.Summary + plan.Detail, StringComparison.Ordinal);

        ReadOnly(false);
        CallToolResult last = await tools.ReDateClasses(Code, 1, website: website, rollover: rollover);
        string nowShows = NowShows("Unit 1, Day 3");
        foreach (string said in new[] { Read(last).Summary, last.Detail() })
        {
            Assert.DoesNotContain(already, said, StringComparison.Ordinal);
            if (rollsOver)
            {
                Assert.True(SaysTheWebsite(said), said);
                Assert.EndsWith("\n\n" + nowShows, said.Replace("\r\n", "\n"));
            }
            else Assert.Equal(nowShows, said);
        }
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
    }

    /// <summary>The rollover command says it last, asked once or again, and so what the front page shows once it has followed. MUST FAIL with it silent there.</summary>
    [Fact]
    public async Task RollOverSectionSaysItLast()
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor("rolledOver");
        string behind = BehindDay1 + " It is read-only. " + Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"];
        string timetable = Path.Combine(_folder, "timetable.csv");
        File.WriteAllText(timetable, "F,\nSep-15,1,\nSep-17,2,\nSep-21,3,\n");
        var tools = new PlantoirTools(Open(AssistSurface.Outside));
        ReadOnly(true);
        string first = await tools.RollOverSection(Code, 1, timetable, "F", default, startYear: 2026);
        Assert.EndsWith("\n\n" + behind, first.Replace("\r\n", "\n"));
        string again = await tools.RollOverSection(Code, 1, timetable, "F", default, startYear: 2026);
        Assert.EndsWith("\n\n" + behind, again.Replace("\r\n", "\n"));
        Assert.True(SaysTheWebsite(first) && SaysTheWebsite(again), again);
        Assert.DoesNotContain(AssistWording.EveryPageIsAlreadyOnItsDay(Code, "1"), again, StringComparison.Ordinal);

        ReadOnly(false);
        string last = await tools.RollOverSection(Code, 1, timetable, "F", default, startYear: 2026);
        Assert.EndsWith("\n\n" + NowShows("Unit 1, Day 3"), last.Replace("\r\n", "\n"));
        Assert.True(SaysTheWebsite(last), last);
        Assert.DoesNotContain(AssistWording.EveryPageIsAlreadyOnItsDay(Code, "1"), last, StringComparison.Ordinal);
    }

    /// <summary>
    /// Get Ready through an assistant: said under the answer; its plan asked
    /// for again is what the front page would show and the code the change asks
    /// for; and once it has followed, that is the whole answer. MUST FAIL with
    /// the plan saying that there is nothing to do.
    /// </summary>
    [Fact]
    public void AnAssistantGetsReadyAndItsPlanAskedAgainCarriesTheCode()
    {
        string shown = ReadyFor("madeReady");
        string title = FrontPageStillShows.TitleFor(shown);
        string behind = title + " It is read-only. " + Rule["steps"]!["asAnAssistant"]!["readOnly"]!["windows"];
        AssistWorkspace workspace = Open(AssistSurface.Outside);
        var tools = new PlantoirTools(workspace);
        ReadOnly(true);
        CallToolResult first = tools.PrepareForStartOfYear(Code, 1, workspace.PlanStartOfYear(Code, 1).Code);
        Assert.EndsWith("\n\n" + behind, first.Detail().Replace("\r\n", "\n"));

        CallToolResult plan = tools.PlanPrepareForStartOfYear(Code, 1);
        string code = workspace.PlanStartOfYear(Code, 1).Code;
        Assert.True(Read(plan).IsPlan);
        string wouldShow = WouldShow("Unit 1, Day 1", shown);
        Assert.Equal(wouldShow, Read(plan).Summary);
        // Every plan's copy for the model ends by asking it to ask the teacher.
        Assert.Equal(wouldShow + "\n\nPlan code: " + code + "\n\n" + PlantoirTools.AskBeforeGoingAhead, plan.Detail());
        Assert.Equal(behind, tools.PrepareForStartOfYear(Code, 1, code).Detail());

        ReadOnly(false);
        Assert.Equal(NowShows("Unit 1, Day 1"), tools.PrepareForStartOfYear(Code, 1, code).Detail());
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
        Assert.False(Read(tools.PlanPrepareForStartOfYear(Code, 1)).IsPlan);
    }

    /// <summary>
    /// Roll Over from the menu with the dates right already, after an earlier
    /// command of the window left the front page behind (the mac's review,
    /// M1): it is tried, and while it is still refused it is said over an
    /// answer that keeps the website. MUST FAIL with the front page not tried there.
    /// </summary>
    [Fact]
    public async Task ARolloverWithTheDatesRightTriesAFrontPageLeftBehind()
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor("reDated");
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        ReadOnly(true);
        await tools.ReDateClasses(Code, 1);
        AssistToolAnswer refused = Read(await tools.ReDateClasses(Code, 1, website: "same", rollover: "yes"));
        Assert.Equal(FrontPageStillShows.After.RolledOver(Code), Assert.IsType<FrontPageStillShows>(refused.FrontPageStillShows).Change);
        Assert.Contains(AssistWording.EveryPageIsAlreadyOnItsDay(Code, "1"), refused.Summary, StringComparison.Ordinal);
        Assert.Contains(AssistWording.RolloverKeptTheSameWebsite, refused.Summary, StringComparison.Ordinal);

        ReadOnly(false);
        Assert.Null(Read(await tools.ReDateClasses(Code, 1, website: "same", rollover: "yes")).FrontPageStillShows);
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// That rollover's own step refused: the front page is not written before
    /// it, so nothing was changed is true (the mac's review, L1). MUST FAIL with the front page tried first.
    /// </summary>
    [Fact]
    public async Task ARefusedRolloverLeavesTheFrontPageAlone()
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor("reDated");
        var tools = new PlantoirTools(Open(AssistSurface.Menu));
        ReadOnly(true);
        await tools.ReDateClasses(Code, 1);
        ReadOnly(false);
        string answered = LinksChecklist.AnsweredPathFor(CourseFolder, 1);
        Directory.CreateDirectory(Path.GetDirectoryName(answered)!);
        File.WriteAllText(answered, """{"offered": [], "leftUnticked": []}""");
        using (new FileStream(answered, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            AssistToolAnswer refused = Read(await tools.ReDateClasses(Code, 1, website: "same", rollover: "yes"));
            Assert.DoesNotContain(AssistWording.RolloverKeptTheSameWebsite, refused.Summary, StringComparison.Ordinal);
            Assert.True(File.Exists(answered));
            Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
        }
        await tools.ReDateClasses(Code, 1, website: "same", rollover: "yes");
        Assert.False(File.Exists(answered));
        Assert.Contains("![[Unit 1, Day 3]]", File.ReadAllText(FrontPage));
    }

    /// <summary>
    /// Try Again after Get Ready writes the front page during a folder's rename
    /// and a deploy too, and leaves a running preview alone, since it could not
    /// start again (the mac's review, L2). MUST FAIL with neither looked for.
    /// </summary>
    [Theory]
    [InlineData("rename", 0)]
    [InlineData("deploy", 0)]
    [InlineData("nothing", 1)]
    public async Task TryAgainAfterGetReadyWaitsForARenameAndADeploy(string work, int timesStartedAgain)
    {
        ReadyFor("madeReady");
        ReadOnly(true);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>((await Do("madeReady", Open(AssistSurface.Menu))).Behind);
        ReadOnly(false);
        int stopped = 0, started = 0;
        await using var verbs = new SectionVerbs(_folder,
            _ => throw new Xunit.Sdk.XunitException("a server was started for the front page alone"),
            (course, section, server) => new AssistToolRunner(server, course, section, AssistSurface.Menu)
            {
                CourseNoun = ClassNoun.Class, PreviewIsShowing = () => true,
                StopPreviewInAppAsync = () => { stopped++; return Task.CompletedTask; }, ShowPreviewInApp = () => started++,
            });
        CourseActivity.FolderRenameClaim? rename = null;
        IDisposable? deploy = null;
        if (work == "rename") rename = CourseActivity.BeginFolderRename(_folder, Code);
        else if (work == "deploy") deploy = CourseActivity.BeginPublish(_folder, Code, 1);
        try
        {
            Assert.Null((await verbs.TryTheFrontPageAgain(behind, "the item")).StillBehind);
            Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
            Assert.Equal((timesStartedAgain, timesStartedAgain), (stopped, started));
        }
        finally
        {
            if (rename is not null) CourseActivity.EndFolderRename(rename);
            deploy?.Dispose();
        }
    }

    /// <summary>A copy of the course being saved: the preview is not stopped, since it could not start again (L2). MUST FAIL with it stopped.</summary>
    [Fact]
    public async Task ThePreviewIsLeftWhileTheCourseIsCopied()
    {
        bool isCopying = true;
        int stopped = 0, started = 0;
        var runner = new AssistToolRunner(new ServerOfTheMenu(Open(AssistSurface.Menu)), Code, 1, AssistSurface.Menu)
        {
            CourseNoun = ClassNoun.Class, PreviewIsShowing = () => true, CourseIsBeingCopied = () => isCopying,
            StopPreviewInAppAsync = () => { stopped++; return Task.CompletedTask; }, ShowPreviewInApp = () => started++,
        };
        await runner.BringThePreviewUpToDate();
        Assert.Equal((0, 0), (stopped, started));
        isCopying = false;
        await runner.BringThePreviewUpToDate();
        Assert.Equal((1, 1), (stopped, started));
    }

    /// <summary>
    /// Get Ready writes from the window, before or after its server has
    /// started: the refusal is that conversation's too (the mac's review, L3),
    /// until Try Again, or Get Ready itself, puts it right. MUST FAIL with the
    /// server not told.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task TheMenusServerKnowsOfAFrontPageGetReadyWasRefused(bool theServerIsRunning, bool getReadyPutsItRight)
    {
        const string Item = "Section ▸ Publish Class for a Date…";
        string shown = ReadyFor("madeReady");
        AssistWorkspace server = Open(AssistSurface.Menu);
        await using var verbs = new SectionVerbs(_folder, _ => Task.FromResult<IToolServer?>(new ServerOfTheMenu(server)),
            (course, section, tools) => new AssistToolRunner(tools, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
        Task<AssistToolAnswer> Plan() => verbs.Perform(SectionVerbs.PublishClassOn(Code, 1, new DateOnly(2026, 9, 8), plan: true),
                                                       Item, Code, 1, SubjectMenuLayout.Menu.Section);
        if (theServerIsRunning) Assert.False((await Plan()).IsPlan);
        ReadOnly(true);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>((await Do("madeReady", Open(AssistSurface.Menu))).Behind);
        await verbs.TheFrontPageWasRefused(behind);
        AssistToolAnswer plan = await Plan();
        Assert.Equal((true, WouldShow("Unit 1, Day 1", shown)), (plan.IsPlan, plan.Summary));

        ReadOnly(false);
        if (getReadyPutsItRight)
        {
            ReadyFor("madeReady");   // published again since
            Assert.Null((await Do("madeReady", Open(AssistSurface.Menu))).Behind);
            await verbs.TheFrontPageWasPutRight(Code, 1);
        }
        else Assert.Null((await verbs.TryTheFrontPageAgain(behind, Item)).StillBehind);
        Show(day: 3);   // chosen since
        Assert.False((await Plan()).IsPlan);
        Assert.Null(server.ClassLeftOnTheFrontPage(Code, 1));
    }

    /// <summary>Put right before any server was started: there is nothing to tell it.</summary>
    [Fact]
    public async Task AFrontPagePutRightBeforeTheServerStartsIsNotTold()
    {
        ReadyFor("madeReady");
        AssistWorkspace server = Open(AssistSurface.Menu);
        await using var verbs = new SectionVerbs(_folder, _ => Task.FromResult<IToolServer?>(new ServerOfTheMenu(server)),
            (course, section, tools) => new AssistToolRunner(tools, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
        ReadOnly(true);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>((await Do("madeReady", Open(AssistSurface.Menu))).Behind);
        await verbs.TheFrontPageWasRefused(behind);
        ReadOnly(false);
        Assert.Null((await verbs.TryTheFrontPageAgain(behind, "the item")).StillBehind);
        Show(day: 3);
        await verbs.Perform(SectionVerbs.PublishClassOn(Code, 1, new DateOnly(2026, 9, 8), plan: true), "the item", Code, 1, SubjectMenuLayout.Menu.Section);
        Assert.Null(server.ClassLeftOnTheFrontPage(Code, 1));
    }

    /// <summary>
    /// An outside assistant's own undo takes back a front page that followed
    /// late with the change it belongs to, a re-date or a rollover. MUST FAIL with the late page not joined.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TodaysUndoTakesALateFrontPageBackWithAReDate(bool rollsOver)
    {
        using var scheduler = new FakeScheduler(_folder);
        ReadyFor("reDated");
        string before = File.ReadAllText(FrontPage);
        (string website, string rollover) = rollsOver ? ("same", "yes") : ("", "");
        if (rollsOver)   // a record to release, so that today's undo keeps two entries
        {
            string answered = LinksChecklist.AnsweredPathFor(CourseFolder, 1);
            Directory.CreateDirectory(Path.GetDirectoryName(answered)!);
            File.WriteAllText(answered, """{"offered": [], "leftUnticked": []}""");
        }
        var history = new UndoHistory();
        var tools = new PlantoirTools(Open(AssistSurface.Outside, history));
        ReadOnly(true);
        await tools.ReDateClasses(Code, 1, website: website, rollover: rollover);
        int entries = history.Entries.Count;
        Assert.True(entries > 0);
        ReadOnly(false);
        await tools.ReDateClasses(Code, 1, website: website, rollover: rollover);
        Assert.Equal(entries, history.Entries.Count);
        Assert.Equal(before, history.Entries[^1].Files[FrontPage].Before);
    }

    /// <summary>The same for Get Ready. MUST FAIL with the late page not joined.</summary>
    [Fact]
    public void TodaysUndoTakesALateFrontPageBackWithGetReady()
    {
        ReadyFor("madeReady");
        string before = File.ReadAllText(FrontPage);
        var history = new UndoHistory();
        AssistWorkspace workspace = Open(AssistSurface.Outside, history);
        ReadOnly(true);
        for (int time = 1; time <= 2; time++)
        {
            workspace.PrepareForStartOfYear(Code, 1, workspace.PlanStartOfYear(Code, 1).Code, StartOfYearAskedFrom.AnOutsideAssistant);
            ReadOnly(false);
        }
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage));
        Assert.Equal(before, Assert.Single(history.Entries).Files[FrontPage].Before);
    }

    /// <summary>What crossed from the server naming a change this window does not know, or no course, is nothing: never a publish.</summary>
    [Fact]
    public void AnUnknownChangeIsNotReadAsAPublish()
    {
        JsonObject sent = new FrontPageStillShows(FrontPageStillShows.After.RolledOver(Code), "Unit 1, Day 1", true, Code, 1).ToJson();
        Assert.NotNull(FrontPageStillShows.FromJson(sent));
        sent["act"] = "Archived";
        Assert.Null(FrontPageStillShows.FromJson(sent));
        sent["act"] = "RolledOver";
        sent["named"] = null;
        Assert.Null(FrontPageStillShows.FromJson(sent));

        // One page published that is not named is nothing too (ruling 227.1).
        sent = new FrontPageStillShows(Published("Unit 1, Day 3"), "Unit 1, Day 1", true, Code, 1).ToJson();
        Assert.Equal("Unit 1, Day 3", FrontPageStillShows.FromJson(sent)?.Change.Named);
        sent["named"] = null;
        Assert.Null(FrontPageStillShows.FromJson(sent));
    }

    // ---- Functions: at Deploy --------------------------------------------------------------

    /// <summary>
    /// <c>atDeploy</c> (ruling 227.2): the same message, before the deploy, with
    /// Try Again and Cancel in Windows' order, never Done. MUST FAIL with Done
    /// kept there.
    /// </summary>
    [Fact]
    public void AtDeployItIsTheContractsWithCancel()
    {
        JsonNode rule = Rule["atDeploy"]!;
        Assert.Equal(rule["cancelButton"]!.ToString(), FrontPageStillShows.CancelButton);
        Assert.Equal("tryAgainButton", rule["defaultButton"]!.ToString());
        Assert.Equal(["tryAgainButton", "cancelButton"], rule["buttonOrder"]!["windows"]!.AsArray().Select(name => name!.ToString()));
        int run = 0;
        foreach (JsonNode? each in rule["cases"]!.AsArray())
        {
            if (each!["platform"]?.ToString() == "mac") continue;
            run++;
            FrontPageStillShows.After after = each["change"]!.ToString() switch
            {
                "oneHidden" => Hid("one page"),
                "severalHidden" => Hid("one page", "another"),
                string other => throw new Xunit.Sdk.XunitException("a change this test does not know: " + other),
            };
            FactsQuestion asked = new FrontPageStillShows(after, each["shows"]!.ToString(), each["cause"]!.ToString() == "readOnly", Code, 1).AsQuestionAtDeploy;
            var sheet = new List<string> { asked.Title };
            sheet.AddRange(asked.Message.Split("\n\n"));
            foreach (FactsQuestionRow row in asked.Rows) sheet.Add($"{row.DrawnLabel} {row.Value}");
            Assert.Equal(each["sheet"]!.AsArray().Select(line => line!.ToString()), sheet);
            Assert.Equal([asked.Action, asked.Cancel], each["buttons"]!.AsArray().Select(name => name!.ToString()));
        }
        Assert.Equal(1, run);
        string dialog = SourceOf("Plantoir/Views/FrontPageStillShowsDialog.cs");
        Assert.Contains("FactsQuestion asked = behind.AsQuestionAtDeploy;", dialog);
        Assert.Contains("PrimaryButtonText = asked.Action,", dialog);
        Assert.Contains("CloseButtonText = asked.Cancel,", dialog);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", dialog);
    }

    /// <summary>The windows say it. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("Views/SectionVerbDialog.cs", "else if (answer.FrontPageStillShows is { } behind)\n        {\n            _toldNext = answer.AnotherProgramChangedAPage;")]
    [InlineData("Views/SectionVerbDialog.cs", "if (args.Result != ContentDialogResult.Primary && _stage == Stage.Stopped && _frontPage is { } left)")]
    [InlineData("Views/SectionVerbDialog.cs", "else ShowWhatFollowsTheFrontPage(behind.AnswerAfter(tried, answer));")]
    [InlineData("Views/SectionDetailView.xaml.cs", "still => FrontPageStillShowsDialog.AskInTurn(_window, ShowsThisSection, still),")]
    [InlineData("Views/SectionDetailView.xaml.cs", "still => _window.TryTheFrontPageAgainAtDeploy(folder, still));")]
    [InlineData("Views/StartOfYearDialog.cs", "ShowThatTheFrontPageIsBehind(dialog, behind);\n                await rememberTheFrontPage(behind);")]
    [InlineData("Views/StartOfYearDialog.cs", "args.Cancel = true;\n                await TryAgainOnTheFrontPage(leftBehind);")]
    [InlineData("Views/SidebarPane.xaml.cs", "behind => _window.TryTheFrontPageAgainAfterGetReady(folder, behind),")]
    [InlineData("Views/SidebarPane.xaml.cs", "behind => _window.RememberTheFrontPageAfterGetReady(folder, course.Code, section, behind),")]
    [InlineData("Views/StartOfYearDialog.cs", "dialog.Hide();\n                if (isMade) await rememberTheFrontPage(null);")]
    [InlineData("Views/StartOfYearDialog.cs", "isMade = true;\n        behind = outcome.FrontPageStillShows;")]
    [InlineData("MainWindow.Verbs.cs", "if (behind is null) await verbs.TheFrontPageWasPutRight(courseCode, section);")]
    [InlineData("Services/McpClient.cs", "meta[Plantoir.Core.Assist.AssistWorkspace.FrontPagesPutRightMetaKey] = putRight;")]
    [InlineData("../Plantoir.Mcp/Program.cs", "workspace.HearOfFrontPagesPutRight(context.Params?.Meta?[AssistWorkspace.FrontPagesPutRightMetaKey]);")]
    public void TheWindowsSayIt(string file, string text)
    {
        Assert.Contains(text, SourceOf("Plantoir/" + file), StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------

    private static FrontPageStillShows.After Published(params string[] pages) => FrontPageStillShows.After.PublishedOrHid(hidden: false, pages);

    private static FrontPageStillShows.After Hid(params string[] pages) => FrontPageStillShows.After.PublishedOrHid(hidden: true, pages);

    private static string NowShows(string shown) =>
        Rule["askedAgain"]!["nowShows"]!.ToString().Replace("{class}", shown, StringComparison.Ordinal);

    private static string WouldShow(string newest, string shown) => Rule["askedAgain"]!["wouldShow"]!.ToString()
        .Replace("{shown}", shown, StringComparison.Ordinal).Replace("{class}", newest, StringComparison.Ordinal);

    /// <summary>A class of the section by its title, dated <paramref name="date"/>.</summary>
    private void LayOut(string title, string date, bool published) =>
        File.WriteAllText(Path.Combine(CourseFolder, "section1", "All Classes", title + ".md"),
            $"---\npublish: {(published ? "true" : "false")}\ncreated: {date}T07:00:00.000-0400\n---\nBody.\n");

    /// <summary>
    /// The section as each of the three finds it, every class published: with
    /// dates of a new year on file and an older class on the front page, or,
    /// for Get Ready, the last class on it. The class it shows.
    /// </summary>
    private string ReadyFor(string way)
    {
        for (int day = 1; day <= 3; day++) Write(day, published: true);
        Show(day: way == "madeReady" ? 3 : 1);
        if (way == "madeReady") return "Unit 1, Day 3";
        Assert.True(TimetableMemory.Write(_folder, Code, 1, [new(2026, 9, 15), new(2026, 9, 17), new(2026, 9, 21)], "test", new DateOnly(2026, 9, 1)));
        return "Unit 1, Day 1";
    }

    /// <summary>One of the three, as the window makes it: the front page it left behind, and its own answer.</summary>
    private static async Task<(FrontPageStillShows? Behind, string Answer)> Do(string way, AssistWorkspace workspace)
    {
        if (way == "madeReady")
        {
            StartOfYearOutcome outcome = workspace.PrepareForStartOfYear(Code, 1, workspace.PlanStartOfYear(Code, 1).Code,
                                                                         StartOfYearAskedFrom.TheApp, new BackupOccasion.BeforeAnAction());
            Assert.True(outcome.Changed, outcome.Message);
            return (outcome.FrontPageStillShows, outcome.Message);
        }
        var tools = new PlantoirTools(workspace);
        AssistToolAnswer answer = Read(way == "rolledOver" ? await tools.ReDateClasses(Code, 1, website: "same", rollover: "yes")
                                                            : await tools.ReDateClasses(Code, 1));
        return (answer.FrontPageStillShows, answer.Summary);
    }

    /// <summary>One of the sentences on what became of a website that no deploy has reached yet.</summary>
    private static bool SaysTheWebsite(string answer) =>
        answer.Contains(AssistWording.RolloverKeptTheSameWebsite, StringComparison.Ordinal)
        || answer.Contains(AssistWording.MenuRollOverNotDeployedYet, StringComparison.Ordinal)
        || answer.Contains(AssistWording.RolloverHadNoWebsiteYet, StringComparison.Ordinal);

    private static string SourceOf(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", file)).Replace("\r\n", "\n");

    /// <summary>From <paramref name="signature"/> to the member's closing brace at four spaces.</summary>
    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start > 0, "no " + signature);
        return source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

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
        public string? TheNextCallsTryAgain { get; set; }
        public bool TheNextCallsHideWhatWasUnticked { get; set; }
        public void TheFrontPageWasPutRight(string courseCode, int section) => _putRight.Add(AssistWorkspace.FrontPagePutRight(courseCode, section));

        public void TheFrontPageWasRefused(string courseCode, int section, string stillShows, bool isWrittenDown) => _putRight.Add(AssistWorkspace.FrontPageRefused(courseCode, section, stillShows, isWrittenDown));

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
