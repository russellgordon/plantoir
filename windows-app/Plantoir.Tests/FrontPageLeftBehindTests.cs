using System.Text.Json.Nodes;
using ModelContextProtocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// A front page left refused, by Done or by an assistant, is changed at the
/// section's next preview or deploy, a scheduled one included, with nothing
/// said, and only while it still shows the class it was refused with (#1175,
/// rulings 227.5, 230.1 and 230.2). The cases are <c>class-planning.json</c> →
/// <c>sectionIndexPointer.whenItCannotFollow.afterDone</c>, the record
/// <c>file-formats.json</c> → <c>frontPageLeftBehind</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FrontPageLeftBehindTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private const string Day1 = "Unit 3, Day 1";
    private const string Day2 = "Unit 3, Day 2";
    private const string Day3 = "Unit 3, Day 3";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1175f").FullName;
    private readonly FakeScheduler _scheduler;
    private readonly string _folder;
    private readonly string _trail;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("class-planning.json")["sectionIndexPointer"]!["whenItCannotFollow"]!["afterDone"]!;
    private string CourseFolder => Path.Combine(_folder, "courses", Code);
    private string FrontPage => Path.Combine(CourseFolder, "section1", "index.md");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string? Remembered => FrontPageLeftBehind.RefusedWith(CourseFolder, 1);

    // ---- Initializer ---------------------------------------------------------------

    public FrontPageLeftBehindTests()
    {
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        ToolchainReadiness.Reset();
        _scheduler = new FakeScheduler(_root);
        _trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(_trail);
        _folder = FakeScheduler.WorkingFolderWith(_root, "wf", Code, Configuration(isForReference: false));
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        Directory.CreateDirectory(Path.Combine(CourseFolder, ".netlify_sites"));
        File.WriteAllText(Path.Combine(CourseFolder, ".netlify_sites", "section1.json"), "{}");
        LayOut();
    }

    public void Dispose()
    {
        ReadOnly(false);
        ToolchainReadiness.Reset();
        CourseActivity.Reset();
        SectionMenuActivity.Reset();
        _scheduler.Dispose();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // ---- Functions: the record --------------------------------------------------------

    /// <summary>The file is the contract's, to the letter, since the Mac reads it too. MUST FAIL with another key or place.</summary>
    [Fact]
    public void TheRecordIsTheContracts()
    {
        JsonNode format = ContractLoader.LoadJson("file-formats.json")["frontPageLeftBehind"]!;
        string path = format["path"]!.ToString().Replace("<CODE>", Code, StringComparison.Ordinal).Replace("<N>", "1", StringComparison.Ordinal);
        Assert.Equal(Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar)), FrontPageLeftBehind.PathFor(CourseFolder, 1));

        Assert.True(FrontPageLeftBehind.Remember(CourseFolder, 1, Day2));
        Assert.True(FrontPageLeftBehind.Remember(CourseFolder, 1, Day1));   // a later refusal replaces it
        JsonObject record = JsonNode.Parse(File.ReadAllText(FrontPageLeftBehind.PathFor(CourseFolder, 1)))!.AsObject();
        Assert.Equal(format["keys"]!.AsObject().Select(key => key.Key), record.Select(key => key.Key));
        Assert.Equal(format["keys"]!["version"]!.ToString(), record["version"]!.GetValue<int>().ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(Day1, record["refusedWith"]!.GetValue<string>());
        Assert.Null(FrontPageLeftBehind.RefusedWith(CourseFolder, 2));

        FrontPageLeftBehind.Forget(CourseFolder, 1);
        Assert.False(FrontPageLeftBehind.IsRemembered(CourseFolder, 1));
        File.WriteAllText(FrontPageLeftBehind.PathFor(CourseFolder, 1), "{ not json");
        Assert.Null(Remembered);
        // Read, and no such record: removed, or an assistant would go on trusting it.
        Assert.False(FrontPageLeftBehind.IsRemembered(CourseFolder, 1));
    }

    /// <summary>A course that was moved is never made anew, empty. MUST FAIL with the folder made for the record.</summary>
    [Fact]
    public void ACourseThatIsNotThereIsNotMade()
    {
        string gone = Path.Combine(_folder, "courses", "MOVED");
        Assert.False(FrontPageLeftBehind.Remember(gone, 1, Day1));
        Assert.False(Directory.Exists(gone));
    }

    // ---- Functions: the contract's cases -------------------------------------------------

    /// <summary>
    /// Every case: left by Done or by an assistant, then a preview, a deploy or
    /// a scheduled deploy, each of which goes on. What is changed is on the
    /// trail, and nothing else is. MUST FAIL with the class not compared, with
    /// an assistant's refusal not remembered, or with a scheduled deploy that does not look.
    /// </summary>
    [Fact]
    public async Task EveryCaseEndsAsTheContractSays()
    {
        string line = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(each => each!["event"]!.ToString() == "changed a front page left behind")!["line"]!.ToString();
        int run = 0;
        foreach (JsonNode? each in Rule["cases"]!.AsArray())
        {
            run++;
            string why = each!["why"]!.ToString(), refusedWith = each["refusedWith"]!.ToString(), right = each["class"]!.ToString();
            Assert.Equal((Day1, Day3), (refusedWith, right));
            ReadOnly(false);
            LayOut();
            FrontPageLeftBehind.Forget(CourseFolder, 1);
            await IsRefused(byAnAssistant: each["leftBy"]!.ToString() switch
            {
                "done" => false,
                "assistant" => true,
                string other => throw new Xunit.Sdk.XunitException("left by one this test does not know: " + other),
            });
            Assert.True(refusedWith == Remembered, why);

            ReadOnly(false);
            string atTheNext = each["showsAtTheNext"]!.ToString();
            if (atTheNext != refusedWith) Show(atTheNext);
            string before = File.ReadAllText(FrontPage);
            ReadOnly(!each["canBeWritten"]!.GetValue<bool>());
            File.WriteAllText(_trail, "");
            string shownWhenBuilt = Next(each["next"]!.ToString());

            string after = each["showsAfter"]!.ToString();
            Assert.True(Shows(after, shownWhenBuilt), $"{why} It was built with: {shownWhenBuilt}");
            Assert.True(each["remembered"]!.GetValue<bool>() == FrontPageLeftBehind.IsRemembered(CourseFolder, 1), why);
            string[] told = File.ReadAllLines(_trail).Where(said => said.Contains("front page", StringComparison.Ordinal)).ToArray();
            if (after == atTheNext)
            {
                Assert.Equal(before, File.ReadAllText(FrontPage));
                Assert.Empty(told);
            }
            else
            {
                string expected = line.Replace("{course}", Code, StringComparison.Ordinal).Replace("{section}", "1", StringComparison.Ordinal)
                    .Replace("{class}", after, StringComparison.Ordinal).Replace("{shown}", refusedWith, StringComparison.Ordinal);
                Assert.EndsWith(expected, Assert.Single(told));
            }
        }
        Assert.Equal(9, run);
    }

    /// <summary>A scheduled run that stands down changes nothing: only one that is going to deploy looks. MUST FAIL with the front page changed before the run is sure to deploy.</summary>
    [Fact]
    public async Task AScheduledRunThatStandsDownLeavesTheFrontPage()
    {
        await IsRefused(byAnAssistant: false);
        ReadOnly(false);
        File.Delete(Path.Combine(CourseFolder, ".netlify_sites", "section1.json"));   // never deployed there: it stands down
        string task = _scheduler.AddNew(_folder, Code, 1, DateTimeOffset.Now, "Netlify");
        Assert.Equal(ScheduledRun.Ending.StoodDown, ScheduledRun.Execute(TaskScheduling.JobPath(task), World(() => throw new Xunit.Sdk.XunitException("it deployed"))));
        Assert.True(Shows(Day1, File.ReadAllText(FrontPage)));
        Assert.Equal(Day1, Remembered);
    }

    // ---- Functions: who remembers, and when ------------------------------------------------

    /// <summary>
    /// From the menu, and in Get Ready's sheet, it is remembered at Done and not
    /// before; an assistant's refusal as it is said, whose words do not change.
    /// MUST FAIL with a sheet's refusal written at once.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu, false, false)]
    [InlineData(AssistSurface.LocalWindow, true, false)]
    [InlineData(AssistSurface.LocalWindow, false, true)]
    [InlineData(AssistSurface.Outside, false, true)]
    public async Task OnlyAnAssistantsRefusalIsRememberedAsItIsSaid(AssistSurface surface, bool answersASheet, bool isRemembered)
    {
        ReadOnly(true);
        await PublishDay3(Open(surface, answersASheet: answersASheet));
        Assert.Equal(isRemembered, FrontPageLeftBehind.IsRemembered(CourseFolder, 1));
    }

    /// <summary>A change the front page followed forgets what an earlier one left. MUST FAIL with it kept: a class chosen later would be written over.</summary>
    [Fact]
    public async Task ALaterChangeThatIsFollowedForgetsIt()
    {
        await IsRefused(byAnAssistant: false);
        ReadOnly(false);
        await new PlantoirTools(Open(AssistSurface.Menu)).UnpublishPages(Code, 1, NoProgress(), default, [Day2], preview: false);
        Assert.True(Shows(Day3, File.ReadAllText(FrontPage)));
        Assert.Null(Remembered);
    }

    /// <summary>
    /// What an assistant was refused is forgotten once the app has changed the
    /// front page: the older class put back later is the teacher's own choice,
    /// asked again or not. MUST FAIL with this conversation's own memory not asking the course.
    /// </summary>
    [Fact]
    public async Task AnAssistantForgetsWhatTheAppHasPutRight()
    {
        AssistWorkspace assistant = Open(AssistSurface.Outside);
        ReadOnly(true);
        await PublishDay3(assistant);
        Assert.Equal(Day1, assistant.ClassLeftOnTheFrontPage(Code, 1));
        ReadOnly(false);
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.True(Shows(Day3, File.ReadAllText(FrontPage)));
        Show(Day1);
        Assert.Null(assistant.ClassLeftOnTheFrontPage(Code, 1));
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.True(Shows(Day1, File.ReadAllText(FrontPage)));
    }

    /// <summary>An assistant's own preview changes it before the build. MUST FAIL with the build started first, or with the front page not looked at.</summary>
    [Fact]
    public async Task AnAssistantsPreviewChangesItBeforeItIsBuilt()
    {
        await IsRefused(byAnAssistant: true);
        ReadOnly(false);
        string? built = null;
        var launcher = new FakeLauncher { WhileRunning = _ => built ??= File.ReadAllText(FrontPage) };
        AssistWorkspace assistant = Open(AssistSurface.LocalWindow, launcher: launcher);
        AssistResult rebuilt = await assistant.RebuildPreview(Code, 1);
        Assert.True(rebuilt.Succeeded, rebuilt.Message);
        Assert.True(Shows(Day3, Assert.IsType<string>(built)));
        Assert.Null(Remembered);
        // The front page was written, so nothing is said of nothing changed; the next one changes none, and says it.
        Assert.DoesNotContain("No content was changed.", rebuilt.Message, StringComparison.Ordinal);
        Assert.Contains("No content was changed.", (await assistant.RebuildPreview(Code, 1)).Message, StringComparison.Ordinal);
    }

    /// <summary>And its own deploy, whose site is built from the front page as changed. MUST FAIL with the front page not looked at.</summary>
    [Fact]
    public async Task AnAssistantsDeployChangesItBeforeItIsBuilt()
    {
        await IsRefused(byAnAssistant: true);
        ReadOnly(false);
        string? built = null;
        var launcher = new FakeLauncher { WhileRunning = _ => built ??= File.ReadAllText(FrontPage) };
        AssistResult deployed = await Open(AssistSurface.LocalWindow, launcher: launcher).Deploy(Code, 1);
        Assert.True(deployed.Succeeded, deployed.Message);
        Assert.Equal(["preview", "deploy"], launcher.Runs.Select(ran => ran.Launcher));
        Assert.True(Shows(Day3, Assert.IsType<string>(built)));
        Assert.Null(Remembered);
    }

    /// <summary>
    /// The window's own menu forgets it as an assistant does, whoever put the
    /// front page right: from Done on, the course's record decides. MUST FAIL
    /// with the menu's server not told of Done: it would go on offering to
    /// change a class the teacher chose since.
    /// </summary>
    [Fact]
    public async Task TheMenuForgetsWhatWasPutRightAfterDone()
    {
        const string Item = "Section ▸ Publish Pages…";
        AssistWorkspace menu = Open(AssistSurface.Menu);
        await using var verbs = new SectionVerbs(_folder, _ => Task.FromResult<IToolServer?>(new TheMenusServer(menu)),
            (course, section, tools) => new AssistToolRunner(tools, course, section, AssistSurface.Menu) { CourseNoun = ClassNoun.Class });
        Task<AssistToolAnswer> PlanDay3() => verbs.Perform(SectionVerbs.PublishClassOn(Code, 1, new DateOnly(2026, 9, 7), plan: true),
                                                           "Section ▸ Publish Class for a Date…", Code, 1, SubjectMenuLayout.Menu.Section);
        ReadOnly(true);
        AssistToolAnswer answer = await verbs.Perform(SectionVerbs.PublishPages(Code, 1, [$"section1/All Classes/{Day3}"], plan: false),
                                                      Item, Code, 1, SubjectMenuLayout.Menu.Section);
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.True(FrontPageLeftBehind.Remember(CourseFolder, 1, behind.StillShows));
        verbs.TheFrontPageWasLeftAtDone(behind);
        await PlanDay3();
        Assert.Equal(Day1, menu.ClassLeftOnTheFrontPage(Code, 1));   // still so

        ReadOnly(false);
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Show(Day1);   // chosen since, as today's class
        Assert.False((await PlanDay3()).IsPlan);
        Assert.Null(menu.ClassLeftOnTheFrontPage(Code, 1));
        Assert.True(Shows(Day1, File.ReadAllText(FrontPage)));
    }

    /// <summary>Nothing that goes wrong here stops the preview or the deploy it comes before. Read from source: no ordinary cause is known.</summary>
    [Theory]
    [InlineData("Plantoir.Core/Assist/AssistWorkspace.FrontPage.cs", "public bool ChangeTheFrontPageLeftBehind(", "\n        catch { return false; }")]
    [InlineData("Plantoir.Core/Assist/SectionVerbs.cs", "public static void ChangeTheFrontPageLeftBehind(", "\n        catch { }")]
    public void NothingHereStopsTheDeploy(string file, string member, string caught)
    {
        string source = SourceOf(file);
        int start = source.IndexOf(member, StringComparison.Ordinal);
        Assert.True(start > 0, "no " + member);
        Assert.Contains(caught, source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    /// <summary>A course kept for reference is never written, whatever its folder holds. MUST FAIL with the course not asked.</summary>
    [Fact]
    public async Task ACourseKeptForReferenceIsNeverWritten()
    {
        await IsRefused(byAnAssistant: false);
        ReadOnly(false);
        File.WriteAllText(Path.Combine(CourseFolder, "course_config.json"), Configuration(isForReference: true));
        string before = File.ReadAllText(FrontPage);
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.Equal(before, File.ReadAllText(FrontPage));
        Assert.Equal(Day1, Remembered);
    }

    // ---- Functions: Undo -------------------------------------------------------------------

    /// <summary>
    /// Undo of the change forgets what it left. MUST FAIL with the record kept:
    /// the class published again elsewhere, and the older one chosen for the
    /// front page, would be written over at the next preview.
    /// </summary>
    [Fact]
    public async Task UndoOfTheChangeForgetsIt()
    {
        await IsRefused(byAnAssistant: false);
        ReadOnly(false);
        Assert.Equal(UndoOutcomeKind.Undone, new UndoForThisProcess(ListFolder, null).Door().Undo().Kind);
        Assert.Null(Remembered);
        // Undo's own rule showed the newest class again; both of these by hand, in Obsidian.
        Write(Day3, day: 7, published: true);
        Show(Day1);
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.True(Shows(Day1, File.ReadAllText(FrontPage)));
    }

    /// <summary>Changed later without a word, it still goes back with its pages (Try Again's own rule).</summary>
    [Fact]
    public async Task UndoPutsAFrontPageChangedLaterBack()
    {
        await IsRefused(byAnAssistant: false);
        ReadOnly(false);
        SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.True(Shows(Day3, File.ReadAllText(FrontPage)));
        Assert.Equal(UndoOutcomeKind.Undone, new UndoForThisProcess(ListFolder, null).Door().Undo().Kind);
        // The rule's own answer once Day 3 is hidden: the newest class still published.
        Assert.True(Shows(Day2, File.ReadAllText(FrontPage)));
        Assert.Contains("publish: false", File.ReadAllText(Class(Day3)));
    }

    /// <summary>
    /// The classes hidden for a deploy and taken back at Cancel had no Done:
    /// what an earlier change left is still remembered. MUST FAIL with every step taken back forgetting it.
    /// </summary>
    [Fact]
    public async Task CancelOverADeployKeepsWhatAnEarlierChangeLeft()
    {
        await IsRefused(byAnAssistant: false);
        AssistToolAnswer hidden = Read(await new PlantoirTools(Open(AssistSurface.Menu)).UnpublishPages(Code, 1, NoProgress(), default, [Day2], preview: false));
        long step = Assert.IsType<long>(hidden.StepMade);
        UndoOutcome outcome = UndoTakenBack.TakeBack(new UndoForThisProcess(ListFolder, null), _folder, Code, 1, step);
        Assert.Equal(UndoOutcomeKind.Undone, outcome.Kind);
        Assert.Contains("publish: true", File.ReadAllText(Class(Day2)));
        Assert.Equal(Day1, Remembered);
    }

    /// <summary>
    /// An outside assistant's "undo that" forgets it too, and takes back a front
    /// page the window changed since, which its own list does not know. MUST
    /// FAIL with the hidden class left on the front page.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAssistantsOwnUndoForgetsItAndPutsItBack(bool isChangedLater)
    {
        var tools = new PlantoirTools(Open(AssistSurface.Outside, new UndoHistory()));
        ReadOnly(true);
        await tools.PublishPages(Code, 1, NoProgress(), default, [Day3], preview: false);
        Assert.Equal(Day1, Remembered);
        ReadOnly(false);
        if (isChangedLater) SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);
        Assert.True(Shows(isChangedLater ? Day3 : Day1, File.ReadAllText(FrontPage)));
        tools.UndoLastChange();
        Assert.Contains("publish: false", File.ReadAllText(Class(Day3)));
        Assert.Null(Remembered);
        Assert.True(Shows(isChangedLater ? Day2 : Day1, File.ReadAllText(FrontPage)));
    }

    // ---- Functions: the windows ---------------------------------------------------------------

    /// <summary>
    /// Rebuild Preview, which somebody asked for, goes by the way that looks at
    /// the front page; the rebuild Plantoir makes after a change by the other.
    /// MUST FAIL with one way for both.
    /// </summary>
    [Fact]
    public async Task OnlyAPreviewSomebodyAskedForLooks()
    {
        var ways = new List<string>();
        AssistToolRunner runner = new(new NoServerIsNeeded(), Code, 1, AssistSurface.Menu)
        {
            CourseNoun = ClassNoun.Class,
            PreviewIsShowing = () => true,
            ShowPreviewInApp = () => ways.Add("by itself"),
            RebuildPreviewInApp = () => { ways.Add("by itself"); return Task.FromResult<string?>(null); },
            RebuildPreviewAskedForInApp = () => { ways.Add("asked for"); return Task.FromResult<string?>(null); },
        };
        await runner.Run(SectionVerbs.RebuildPreview(Code, 1), default);
        Assert.Equal(["asked for"], ways);
        await runner.BringThePreviewUpToDate();
        Assert.Equal(["asked for", "by itself"], ways);
    }

    /// <summary>The windows do it, each at its moment. Read from source: the app cannot be loaded here.</summary>
    [Theory]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task PressPreviewAsync(",
                "await AFrontPageLeftBehindIsChangedAsync(workspacePath)", "await OfferTodaysClassAsync(workspacePath)")]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "private async void RunTheAutomatedStart(",
                "if (isAskedFor && await AFrontPageLeftBehindIsChangedAsync(workspacePath))", "PreviewStarts.Begin(")]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task<string?> DeployAsync(",
                "await AskAboutClassesDatedLaterAsync(\"Deploy\")", "await AFrontPageLeftBehindIsChangedAsync(workspacePath);")]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "private async Task<string?> DeployAsync(",
                "await AFrontPageLeftBehindIsChangedAsync(workspacePath);", "BuildFreshness.WhyRebuild(")]
    [InlineData("Plantoir.Core/Assist/AssistWorkspace.cs", "public async Task<AssistResult> Deploy(",
                "ChangeTheFrontPageLeftBehind(course.Code, section);", "BuildFreshness.WhyRebuild(")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "public static async Task<string?> OfferAsync(",
                "await show(dialog);", "else LeaveTheFrontPage();")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "public static async Task<string?> OfferAsync(",
                "window.Closed += TheWindowWent;", "await show(dialog);")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "public static async Task<string?> OfferAsync(",
                "else if (behind is not null && windowHasGone) LeaveTheFrontPage();", "await show(dialog);")]
    [InlineData("Plantoir/Views/SectionVerbDialog.cs", "private void LeaveItForNow(",
                "LeaveTheFrontPage();", "if (_left is not { } left) return;")]
    [InlineData("Plantoir/Views/SectionVerbDialog.cs", "private void ShowThatTheFrontPageIsBehind(",
                "if (_windowHasGone)", "FactsQuestionDialog.Body(")]
    public void TheWindowsDoItInThisOrder(string file, string member, string first, string then)
    {
        string source = SourceOf(file);
        int start = source.IndexOf(member, StringComparison.Ordinal);
        Assert.True(start > 0, "no " + member);
        string body = source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
        int one = body.IndexOf(first, StringComparison.Ordinal), other = body.IndexOf(then, StringComparison.Ordinal);
        Assert.True(one >= 0 && other > one, $"{member} {first} is not before {then}");
    }

    /// <summary>Done writes it down, and Get Ready's workspace leaves that to its Done.</summary>
    [Theory]
    [InlineData("Plantoir/Views/SectionVerbDialog.cs", "_frontPage is { } left)\n            {\n                args.Cancel = true;\n                LeaveTheFrontPage();")]
    [InlineData("Plantoir/Views/SectionVerbDialog.cs", "if (FrontPageLeftBehind.Remember(_course.DirectoryPath, _section, left.Behind.StillShows))\n            _verbs.TheFrontPageWasLeftAtDone(left.Behind);")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "if (FrontPageLeftBehind.Remember(course.DirectoryPath, section, stillRefused.StillShows)) theFrontPageWasLeft?.Invoke(stillRefused);")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "if (!goIsRunning) LeaveTheFrontPage();")]
    [InlineData("Plantoir/Views/SidebarPane.xaml.cs", "theFrontPageWasLeft: behind => _window.TheFrontPageWasLeftAfterGetReady(folder, behind));")]
    [InlineData("Plantoir/Views/CourseSettingsView.xaml.cs", "main.ShowPreviewFor(lease.CourseCode, lease.SectionNumber, isAskedFor: true);")]
    [InlineData("Plantoir/Views/SectionDetailView.xaml.cs", "        _ = StartAutomatedPreview(isAskedFor: true);")]
    [InlineData("Plantoir/Views/StartOfYearDialog.cs", "AnswersASheet = true,")]
    [InlineData("Plantoir/MainWindow.Verbs.cs", "RebuildPreviewAnsweredInApp = () => RebuildPreviewAnsweredFor(code, section, isAskedFor: true),")]
    [InlineData("Plantoir/Views/AssistWindow.xaml.cs", "ShowPreviewFor(_course.Code, _section, isAskedFor: true)")]
    [InlineData("Plantoir/Views/AssistWindow.xaml.cs", "RebuildPreviewFor(_course.Code, _section, isAskedFor: true)")]
    public void TheWindowsSayWhoAsked(string file, string text) => Assert.Contains(text, SourceOf(file), StringComparison.Ordinal);

    // ---- Helpers ---------------------------------------------------------------------------

    private static string Configuration(bool isForReference) => $$"""
        {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
         "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",{{(isForReference ? " \"kept_for_reference\": true," : "")}}
         "deploy_target": "netlify", "deploy_folder_path": ""}
        """;

    /// <summary>Days 1 and 2 published, Day 3 not yet, and Day 1 on the front page: the teacher's choice until Day 3 goes out.</summary>
    private void LayOut()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Class(Day1))!);
        Write(Day1, day: 3, published: true);
        Write(Day2, day: 5, published: true);
        Write(Day3, day: 7, published: false);
        Show(Day1);
    }

    private string Class(string title) => Path.Combine(CourseFolder, "section1", "All Classes", title + ".md");

    private void Write(string title, int day, bool published) => File.WriteAllText(Class(title),
        $"---\npublish: {(published ? "true" : "false")}\ncreated: 2026-09-{day:00}T07:00:00.000-0400\n---\nBody.\n");

    private void Show(string title) => File.WriteAllText(FrontPage,
        $"---\ntitle: Section 1\npublish: true\ncreated: 2026-09-03T07:00:00.000-0400\n---\n# Most Recent Class\n![[{title}]]\n");

    private static bool Shows(string title, string frontPage) => frontPage.Contains($"![[{title}]]", StringComparison.Ordinal);

    private void ReadOnly(bool isReadOnly)
    {
        FileAttributes now = File.GetAttributes(FrontPage);
        File.SetAttributes(FrontPage, isReadOnly ? now | FileAttributes.ReadOnly : now & ~FileAttributes.ReadOnly);
    }

    /// <summary>Day 3 is published with the front page read-only, and it is left so: by an assistant, or from the menu and then Done, as the dialog writes it.</summary>
    private async Task IsRefused(bool byAnAssistant)
    {
        ReadOnly(true);
        AssistToolAnswer answer = await PublishDay3(Open(byAnAssistant ? AssistSurface.Outside : AssistSurface.Menu));
        if (byAnAssistant) return;
        FrontPageStillShows behind = Assert.IsType<FrontPageStillShows>(answer.FrontPageStillShows);
        Assert.False(FrontPageLeftBehind.IsRemembered(CourseFolder, 1));
        Assert.True(FrontPageLeftBehind.Remember(CourseFolder, 1, behind.StillShows));
    }

    private static async Task<AssistToolAnswer> PublishDay3(AssistWorkspace workspace) =>
        Read(await new PlantoirTools(workspace).PublishPages(Code, 1, NoProgress(), default, [Day3], preview: false));

    /// <summary>What Plantoir does with the section next; the front page as the site is then built from it.</summary>
    private string Next(string next)
    {
        switch (next)
        {
            case "preview" or "deploy":
                SectionVerbs.ChangeTheFrontPageLeftBehind(_folder, Code, 1);   // both windows' ways, held by TheWindowsDoItInThisOrder
                return File.ReadAllText(FrontPage);
            case "scheduledDeploy":
                string? built = null;
                string task = _scheduler.AddNew(_folder, Code, 1, DateTimeOffset.Now, "Netlify");
                Assert.Equal(ScheduledRun.Ending.Deployed,
                             ScheduledRun.Execute(TaskScheduling.JobPath(task), World(() => built = File.ReadAllText(FrontPage))));
                return Assert.IsType<string>(built);
            default:
                throw new Xunit.Sdk.XunitException("a next this test does not know: " + next);
        }
    }

    private ScheduledRun.World World(Action whenItDeploys) => new()
    {
        Sleep = _ => throw new Xunit.Sdk.XunitException("the run waited"),
        CloudflareAccountID = () => "",
        RunWrapper = _ => { whenItDeploys(); return 0; },
        OutcomeDirectory = Path.Combine(_root, "outcomes"),
        Installing = () => null,
    };

    private AssistWorkspace Open(AssistSurface surface, UndoHistory? history = null, bool answersASheet = false, FakeLauncher? launcher = null) =>
        new(_folder, launcher ?? new FakeLauncher(), undo: history)
        {
            Surface = surface, AnswersASheet = answersASheet, UndoList = new UndoForThisProcess(ListFolder, null),
        };

    private static IProgress<ProgressNotificationValue> NoProgress() => new Progress<ProgressNotificationValue>(_ => { });

    private static AssistToolAnswer Read(ModelContextProtocol.Protocol.CallToolResult result) => AssistToolAnswer.FromResult(result.Detail(), result.Meta);

    private static string SourceOf(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", file)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The menus' own server: each call is told first what the window told it, as <c>McpClient</c> sends it.</summary>
    private sealed class TheMenusServer(AssistWorkspace workspace) : IToolServer, IHearsTheMenu
    {
        private readonly AssistScenarioTests.RealTools _tools = new(workspace);
        private readonly List<JsonNode?> _told = [];

        public string? MenuOfTheNextCalls { get; set; }
        public string? CourseOfTheNextCalls { get; set; }
        public string? TheNextCallsTryAgain { get; set; }
        public bool TheNextCallsHideWhatWasUnticked { get; set; }
        public void TheFrontPageWasPutRight(string courseCode, int section) => _told.Add(AssistWorkspace.FrontPagePutRight(courseCode, section));
        public void TheFrontPageWasRefused(string courseCode, int section, string stillShows, bool isWrittenDown) =>
            _told.Add(AssistWorkspace.FrontPageRefused(courseCode, section, stillShows, isWrittenDown));

        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null, CancellationToken cancellation = default)
        {
            workspace.HearOfFrontPagesPutRight(new JsonArray(_told.ToArray()));
            _told.Clear();
            return _tools.CallTool(name, arguments, progress, cancellation);
        }
    }

    private sealed class NoServerIsNeeded : IToolServer
    {
        public Task<AssistToolAnswer> CallTool(string name, JsonObject arguments, Action<string>? progress = null, CancellationToken cancellation = default) =>
            throw new Xunit.Sdk.XunitException("the server was asked for " + name);
    }
}
