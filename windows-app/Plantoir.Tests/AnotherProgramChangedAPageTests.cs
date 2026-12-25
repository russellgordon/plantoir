using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// Another program saved a page at the moment Plantoir did (#1068; rulings
/// 223.7, 223.9, 224.G1 to 224.G3; the mac's
/// <c>AnotherProgramChangedAPageTests</c>): its version is never left in a
/// hidden file, whatever closes the step, and the teacher is told once.
/// <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenAnotherProgramChangedAPage</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AnotherProgramChangedAPageTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private const string Theirs = "Edited in Obsidian as the change went in.\n";
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1068d").FullName;
    private readonly List<ChangesLeftPartWay> _registries = [];
    private string _folder = "";
    private UndoForThisProcess _list = null!;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Saves => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!;
    private static JsonNode Rule => Saves["whenAnotherProgramChangedAPage"]!;
    private string ClassFolder => Path.Combine(_folder, "courses", Code, "section1", "All Classes");
    private static SaveThatStopped.Change TheUnit => new SaveThatStopped.Change.Published(new("Unit 1", false) { IsAWholeUnit = true });

    // ---- Initializer ---------------------------------------------------------------

    public AnotherProgramChangedAPageTests()
    {
        CourseActivity.Reset();
        LayOut();
    }

    public void Dispose()
    {
        foreach (ChangesLeftPartWay registry in _registries) registry.ForgetAll();
        CourseActivity.Reset();
        try { Directory.Delete(_root, recursive: true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- Helpers ---------------------------------------------------------------------

    /// <summary>A fresh working folder: unit 1 has three pages, Day 1 to Day 3.</summary>
    private void LayOut(bool published = false, int days = 3)
    {
        _folder = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ClassFolder);
        File.WriteAllText(Path.Combine(_folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "courses", Code, "course_config.json"), """
            {"course_code": "ICS3U", "course_name": "A course", "num_sections": 1, "section_numbers": [1],
             "per_section_folders": ["All Classes"], "per_section_files": [], "unit_word": "Unit",
             "deploy_target": "netlify", "deploy_folder_path": ""}
            """);
        for (int day = 1; day <= days; day++)
            File.WriteAllText(PageOf(day), $"---\npublish: {(published ? "true" : "false")}\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");
        _list = AProcess(Path.Combine(_root, "undo-" + Guid.NewGuid().ToString("N")));
    }

    /// <summary>One process's own memory of the list in <paramref name="folder"/>: two of them share its files and nothing else, as the window and its server do.</summary>
    private static UndoForThisProcess AProcess(string folder) => new(folder, null);

    private string PageOf(int day) => Path.Combine(ClassFolder, $"Unit 1, Day {day}.md");
    private string KeptOf(int day) => Path.Combine(ClassFolder, $"Unit 1, Day {day} (kept by Undo).md");
    private List<int> PublishedDays() => [.. Enumerable.Range(1, 3).Where(day => File.Exists(PageOf(day)) && !PageFrontmatter.IsDraft(File.ReadAllText(PageOf(day)), 1))];
    private List<string> StillHidden() => [.. Directory.GetFiles(ClassFolder).Where(file => file.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal))];

    private AssistWorkspace TheWorkspace(EverythingStaysInUse? door = null, AssistSurface surface = AssistSurface.Menu, UndoForThisProcess? list = null) =>
        new(_folder, new FakeLauncher()) { Surface = surface, Patience = EverythingStaysInUse.Brief, UndoList = list ?? _list, UndoSeams = door?.Seams };

    private PlantoirTools TheTools(EverythingStaysInUse? door = null, AssistSurface surface = AssistSurface.Menu, UndoForThisProcess? list = null) =>
        new(TheWorkspace(door, surface, list));

    private static Progress<ProgressNotificationValue> NoProgress => new(_ => { });

    private static AssistToolAnswer Read(CallToolResult result) => AssistToolAnswer.FromResult(result.Summary(), result.Meta);

    private ChangesLeftPartWay Registry(TimeSpan? every = null)
    {
        var registry = every is { } pause ? new ChangesLeftPartWay { KeepsTryingEvery = pause } : new ChangesLeftPartWay();
        _registries.Add(registry);
        return registry;
    }

    /// <summary>Another program saves <paramref name="page"/> in place, as Obsidian does.</summary>
    private static void SaveInPlace(string page, string content)
    {
        using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        inPlace.Write(Encoding.UTF8.GetBytes(content));
        inPlace.SetLength(inPlace.Position);
    }

    /// <summary>Another program saves the page at <paramref name="racedAt"/> as it goes in, and it cannot be put back at that moment. No page stays in use.</summary>
    private static EverythingStaysInUse ARaceAt(int racedAt, string? content = null) =>
        new(fileInUseAtSwap: null, putBackFailsAt: racedAt, everythingStaysInUse: false,
            anotherProgramSaves: (index, page) => { if (index == racedAt) SaveInPlace(page, content ?? Theirs); });

    /// <summary>The unit with Day 1 alone published, another program's version of it kept beside it, and Day 2 in use.</summary>
    private static EverythingStaysInUse ARaceOnTheFirstOfAUnit() =>
        new(fileInUseAtSwap: 1, putBackFailsAt: 0, anotherProgramSaves: (index, page) => { if (index == 0) SaveInPlace(page, Theirs); });

    private async Task<ChangeLeftPartWay> TheUnitHalfDone(EverythingStaysInUse door)
    {
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(door).ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false));
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        Assert.Equal([1], PublishedDays());
        Assert.NotEmpty(StillHidden());
        return left;
    }

    /// <summary>The change as the window reads it from its server, with the window's own memory of the list.</summary>
    private static ChangeLeftPartWay InTheWindow(ChangeLeftPartWay sent, UndoForThisProcess window)
    {
        ChangeLeftPartWay read = Assert.IsType<ChangeLeftPartWay>(ChangeLeftPartWay.FromJson(JsonNode.Parse(sent.ToJson().ToJsonString())));
        return ChangeLeftPartWay.Of(TheUnit, ClassNoun.Class, read.Left with { GivenDoor = window.Door() }, read.Left.StandingAtTheStop);
    }

    private static async Task Until(Func<bool> isSo, string otherwise)
    {
        // The look that finds it so is the answer: looked at again, a try may have begun.
        for (int look = 0; look < 500; look++)
        {
            if (isSo()) return;
            await Task.Delay(20);
        }
        Assert.Fail(otherwise);
    }

    /// <summary>A button has told of the version of Day 1, and it is where the teacher can see it.</summary>
    private void IsToldOfDayOne(ChangeLeftPartWay? answer)
    {
        AnotherProgramChangedAPage told = Assert.IsType<AnotherProgramChangedAPage>(Assert.IsType<ChangeLeftPartWay>(answer).AnotherProgramsVersion);
        Assert.Equal("Another program changed “Unit 1, Day 1” at the same moment.", told.Title);
        Assert.Equal([KeptOf(1)], told.FilesToShow);
        IsInSight();
    }

    private void IsInSight()
    {
        Assert.True(File.Exists(KeptOf(1)), string.Join(", ", Directory.GetFiles(ClassFolder)));
        Assert.Equal(Theirs, File.ReadAllText(KeptOf(1)));
        Assert.False(File.GetAttributes(KeptOf(1)).HasFlag(FileAttributes.Hidden), "File Explorer would not show the kept page");
        Assert.Empty(StillHidden());
    }

    private static string AppSource(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", file)).Replace("\r\n", "\n");

    // ---- Functions: the words ----------------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        var mine = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["reachedAsPublished"] = AnotherProgramChangedAPage.ReachedAsPublished, ["reachedAsHidden"] = AnotherProgramChangedAPage.ReachedAsHidden,
            ["openItInObsidian"] = AnotherProgramChangedAPage.OpenItInObsidian,
            ["changedAtTheSameMoment"] = AnotherProgramChangedAPage.ChangedAtTheSameMoment, ["okButton"] = AnotherProgramChangedAPage.OkButton,
        };
        var words = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, JsonNode? said) in Rule["wording"]!.AsObject()) words[key] = said!.ToString();
        Assert.True(words.Remove("showButton"), "the Mac's own button is gone from the contract");
        Assert.Equal(words, mine);
        Assert.Equal(Rule["onWindows"]!["showButton"]!.ToString(), AnotherProgramChangedAPage.ShowButton);
        JsonNode several = Rule["severalVersionsKept"]!;
        Assert.Equal(several["title"]!.ToString(), AnotherProgramChangedAPage.SeveralChanged);
        Assert.Equal(several["sentence"]!.ToString(), AnotherProgramChangedAPage.KeptBesideYours);
        Assert.Equal(several["column"]!.ToString(), AnotherProgramChangedAPage.AlsoKeptColumn);
    }

    /// <summary>One page published or hidden: the title by the act, the sentence, the likely cause, and Also kept only when a version was kept.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void OnePageAloneIsSaidWithItsFacts(bool publishes, bool isKept)
    {
        var race = new UndoRaceOnOnePage("courses/ICS3U/section1/All Classes/Unit 1, Day 1.md", PageOf(1), isKept ? [KeptOf(1)] : []);
        AnotherProgramChangedAPage said = AnotherProgramChangedAPage.AsItWasMade(race, publishes);
        Assert.Equal(publishes ? "Another change reached “Unit 1, Day 1” as it was published." : "Another change reached “Unit 1, Day 1” as it was hidden.", said.Title);
        var rows = new List<FactsQuestionRow> { new("Likely cause", "Obsidian, or a sync service such as OneDrive, saved the page at the same moment") };
        if (isKept) rows.Add(new("Also kept", "“Unit 1, Day 1 (kept by Undo)”, the page as the other program saved it"));
        Assert.Equal(rows, said.Rows);
        Assert.Equal("Open it in Obsidian to check it.", said.Message);
        Assert.Equal(isKept ? new[] { PageOf(1), KeptOf(1) } : new[] { PageOf(1) }, said.FilesToShow);
        Assert.Equal(("Show in File Explorer", "OK"), (said.AsQuestion.Action, said.AsQuestion.Cancel));
        Assert.Equal(string.Join(" ", rows.Select(row => $"{row.Label}: {row.Value}.").Prepend(said.Title + " " + said.Message)), said.AsSentences);
        AnotherProgramChangedAPage read = Assert.IsType<AnotherProgramChangedAPage>(AnotherProgramChangedAPage.FromJson(JsonNode.Parse(said.ToJson().ToJsonString())));
        Assert.Equal((said.AsSentences, string.Join("|", said.FilesToShow)), (read.AsSentences, string.Join("|", read.FilesToShow)));
    }

    /// <summary>Versions of several pages: how many in the title, and a row for each by its own name, in File Explorer's order (<c>severalVersionsKept</c>).</summary>
    [Fact]
    public void SeveralVersionsAreATable()
    {
        foreach (JsonNode? each in Rule["severalVersionsKept"]!["cases"]!.AsArray())
        {
            List<UndoKeptVersion> kept = [.. each!["kept"]!.AsArray().Select((name, place) =>
                new UndoKeptVersion($"courses/ICS3U/{place}.md", Path.Combine(ClassFolder, $"{place}.md"), Path.Combine(ClassFolder, name + ".md")))];
            AnotherProgramChangedAPage said = Assert.IsType<AnotherProgramChangedAPage>(AnotherProgramChangedAPage.AfterAButton(kept));
            Assert.True(said.IsSaidInATable);
            Assert.Equal(each["expectTitle"]!.ToString(), said.Title);
            Assert.Equal(each["expectRows"]!.AsArray().Select(row => row!.ToString()), said.TableRows);
            Assert.Equal(AnotherProgramChangedAPage.KeptBesideYours, said.Message);
            Assert.Empty(said.Rows);
            Assert.Equal(kept.Select(version => version.KeptFile), said.FilesToShow);
        }
        Assert.Null(AnotherProgramChangedAPage.AfterAButton([]));
    }

    /// <summary>A file gone at the press: one page's is said and nothing opens, as the sentence says; of several, those still there are shown.</summary>
    [Fact]
    public void AFileThatHasGoneIsNotShown()
    {
        UndoKeptVersion Kept(int day) => new($"courses/ICS3U/section1/All Classes/Unit 1, Day {day}.md", PageOf(day), KeptOf(day));
        AnotherProgramChangedAPage one = AnotherProgramChangedAPage.AfterAButton([Kept(1)])!;
        Assert.Equal("“Unit 1, Day 1 (kept by Undo)” is no longer there, so the folder was not opened.", one.WhatToShowNow().Gone);
        Assert.Empty(one.WhatToShowNow().Files);
        File.WriteAllText(KeptOf(1), Theirs);
        Assert.Null(one.WhatToShowNow().Gone);
        Assert.Equal([KeptOf(1)], one.WhatToShowNow().Files);
        AnotherProgramChangedAPage two = AnotherProgramChangedAPage.AfterAButton([Kept(1), Kept(2)])!;
        Assert.Null(two.WhatToShowNow().Gone);
        Assert.Equal([KeptOf(1)], two.WhatToShowNow().Files);
    }

    // ---- Functions: one page alone (rulings 223.7 and 224.G2) ------------------------------

    /// <summary>Whether another program wrote is read from what is kept beside the page (<c>onePageCases</c>).</summary>
    [Fact]
    public async Task WhatIsKeptBesideThePageDecides()
    {
        await TheTools().PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1"], preview: false);
        string asPublished = File.ReadAllText(PageOf(1));
        JsonArray cases = Rule["onePageCases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        int raced = 0;
        foreach (JsonNode? each in cases)
        {
            string beside = each!["keptBesideThePage"]!.ToString();
            LayOut();
            string before = File.ReadAllText(PageOf(1));
            // Nothing written, or the same again: no other program changed the page.
            string? saved = beside switch
            {
                "nothing" => null, "whatThePageHeldBefore" => before, "theSameAsThePublishedPage" => asPublished, "somethingElse" => Theirs,
                _ => throw new Xunit.Sdk.XunitException($"no case called {beside}"),
            };
            using EverythingStaysInUse? door = saved is null ? null : ARaceAt(0, saved);
            AssistToolAnswer answer = Read(await TheTools(door).PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1"], preview: false));
            Assert.Equal([1], PublishedDays());
            Assert.True(each["says"]!.GetValue<bool>() == answer.AnotherProgramChangedAPage is not null, $"{beside}: {answer.Summary}");
            Assert.True(each["alsoKept"]!.GetValue<bool>() == File.Exists(KeptOf(1)), beside);
            Assert.Equal(File.Exists(KeptOf(1)) ? 1 : 0, answer.AnotherProgramChangedAPage?.VersionsKept.Count ?? 0);
            Assert.Empty(StillHidden());
            if (answer.AnotherProgramChangedAPage is not null) raced++;
        }
        Assert.Equal(2, raced);
    }

    /// <summary>The page is published, as one step whose Undo gives back what Plantoir read; the menu gets its answer and the facts, never the change left part way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnePageAloneIsMadeAndSaid(bool hiding)
    {
        LayOut(published: hiding);
        string before = File.ReadAllText(PageOf(1));
        using EverythingStaysInUse door = ARaceAt(0);
        PlantoirTools tools = TheTools(door);
        AssistToolAnswer answer = Read(hiding ? await tools.UnpublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1"])
                                              : await tools.PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1"], preview: false));
        Assert.Null(answer.LeftPartWay);
        Assert.Null(answer.SaveStopped);
        Assert.Equal(hiding ? AssistWording.PagesAreNowHidden(1) : "Published 1 page.", answer.Summary);
        AnotherProgramChangedAPage said = Assert.IsType<AnotherProgramChangedAPage>(answer.AnotherProgramChangedAPage);
        Assert.Equal(hiding ? AnotherProgramChangedAPage.Moment.AsItWasHidden : AnotherProgramChangedAPage.Moment.AsItWasPublished, said.When);
        Assert.Equal([PageOf(1), KeptOf(1)], said.FilesToShow);
        Assert.Equal(hiding ? new List<int> { 2, 3 } : new List<int> { 1 }, PublishedDays());
        IsInSight();
        Assert.Single(_list.Journal.Read().Folded.Steps.Values, step => step.IsOnTheList);
        Assert.Equal(UndoOutcomeKind.Undone, _list.Door().Undo().Kind);
        Assert.Equal(before, File.ReadAllText(PageOf(1)));
    }

    /// <summary>The whole unit asked for, and only one page of it was not published yet: one page alone.</summary>
    [Fact]
    public async Task AUnitWithOnePageToChangeIsOnePageAlone()
    {
        await TheTools().PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        using EverythingStaysInUse door = ARaceAt(0);
        AssistToolAnswer answer = Read(await TheTools(door).PublishPages(Code, 1, NoProgress, default, ["Unit 1"], preview: false));
        Assert.Equal("Another change reached “Unit 1, Day 3” as it was published.", answer.AnotherProgramChangedAPage?.Title);
        Assert.Equal([1, 2, 3], PublishedDays());
    }

    /// <summary>An assistant has no message: the same facts as sentences, after its own answer, and nothing beside it.</summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public async Task AnAssistantSaysTheSameFactsAsSentences(AssistSurface surface)
    {
        using EverythingStaysInUse door = ARaceAt(0);
        CallToolResult result = await TheTools(door, surface).PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1"], preview: false);
        AssistToolAnswer answer = Read(result);
        const string Facts = "Another change reached “Unit 1, Day 1” as it was published. Open it in Obsidian to check it. "
            + "Likely cause: Obsidian, or a sync service such as OneDrive, saved the page at the same moment. "
            + "Also kept: “Unit 1, Day 1 (kept by Undo)”, the page as the other program saved it.";
        Assert.Null(answer.AnotherProgramChangedAPage);
        Assert.Equal("Published 1 page. " + Facts, answer.Summary);
        Assert.EndsWith(" " + Facts, answer.Detail);
        IsInSight();
    }

    /// <summary>Two pages are never one page alone, whichever of them another program saved.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task TwoPagesAreLeftPartWayWhicheverWasSaved(int racedAt)
    {
        using EverythingStaysInUse door = ARaceAt(racedAt);
        AssistToolAnswer answer = Read(await TheTools(door).PublishPages(Code, 1, NoProgress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false));
        Assert.Null(answer.AnotherProgramChangedAPage);
        Assert.Equal("Only some of the pages you ticked were published.", answer.LeftPartWay?.Title);
        Assert.True(answer.LeftPartWay!.IsSaidInATable);
        Assert.Equal("The drive was disconnected, or another program changed a page", answer.LeftPartWay.Rows[^1].Value);
    }

    /// <summary>
    /// One page alone with nothing of another program's beside it, its other
    /// file in use: its own title, both causes of Windows and no other row, and
    /// never "Another change reached" (rulings 224.G3 and 225.6).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnePageLeftPartWayHasItsOwnWords(bool publishing)
    {
        // The other file is let go at once, so only what is beside the page keeps the step from being finished here.
        EverythingStaysInUse? holding = null;
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0, asThePutBackFails: () => holding?.LetGo());
        holding = door;
        File.WriteAllText(Path.Combine(ClassFolder, "zz.json"), "[]\n");
        var step = new UndoActionStep(new UndoStepMaker("menu", "publishPages"), _folder, Code, 1, door: new UndoDoor(_list.Journal, seams: door.Seams))
        {
            SettlesARaceOnItsOnePage = true,
        };
        step.Write(PageOf(1), "changed\n");
        step.Write(Path.Combine(ClassFolder, "zz.json"), "{}\n");
        UndoStepLeftPartWayException error = Assert.Throws<UndoStepLeftPartWayException>(step.Make);
        Assert.Null(step.RaceOnItsOnePage);
        // A whole unit was asked for, and the rest of it was right already.
        var asked = new SaveThatStopped.WhatWasAsked("Unit 1", false) { IsAWholeUnit = true };
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(ChangeLeftPartWay.For(
            error, publishing ? new SaveThatStopped.Change.Published(asked) : new SaveThatStopped.Change.Hidden(asked), ClassNoun.Class));
        Assert.Equal(publishing ? "Plantoir could not finish publishing “Unit 1, Day 1”." : "Plantoir could not finish hiding “Unit 1, Day 1”.", left.Title);
        Assert.False(left.IsSaidInATable);
        Assert.Equal(new FactsQuestionRow("Likely cause", "The drive was disconnected, or another program was using the page"), Assert.Single(left.AsQuestion.Rows));
        Assert.Equal(ChangeLeftPartWay.CanPutBackOrFinish, left.AsQuestion.Message);
        Assert.Equal(left.Title, ChangeLeftPartWay.FromJson(left.ToJson())?.Title);
    }

    // ---- Functions: never left hidden, and told once (ruling 223.9) ------------------------

    /// <summary>Either button: the version is named, its answer carries it, and the change no longer waits.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AButtonTellsOnce(bool finishing)
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(left);
        door.LetGo();
        IsToldOfDayOne(finishing ? await registry.Finish(left) : await registry.PutEverythingBack(left));
        Assert.Equal(finishing ? new List<int> { 1, 2, 3 } : new List<int>(), PublishedDays());
        Assert.Null(registry.ChangeOf(_folder, Code, 1));
    }

    /// <summary>Plantoir's own tries leave the change, its banner and the hidden version for a button: nothing is named unsaid.</summary>
    [Fact]
    public async Task PlantoirsOwnTriesLeaveItForAButton()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
        int looked = 0;
        registry.Changed += () => Interlocked.Increment(ref looked);
        registry.NotNow(left);
        await Until(() => Volatile.Read(ref looked) > 8, "Plantoir does not try");
        ChangeLeftPartWay waiting = Assert.IsType<ChangeLeftPartWay>(registry.ChangeOf(_folder, Code, 1));
        Assert.Equal([1], PublishedDays());
        Assert.False(File.Exists(KeptOf(1)));
        ChangeLeftPartWay? answer = null;
        // A try may be at work at the moment of the press.
        await Until(() => registry.CanBeSettledNow(waiting), "a try never ends");
        for (int press = 0; press < 50 && answer?.AnotherProgramsVersion is null; press++) answer = await registry.PutEverythingBack(waiting);
        IsToldOfDayOne(answer);
    }

    /// <summary>The same pages published again by the same process: the step is closed there, the version named, and the banner waits for its button.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // by another process: the window's memory of the list and its server's have nothing in common
    public async Task PublishedAgainTheBannerStaysAndItsButtonTells(bool inAnotherProcess)
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay sent = await TheUnitHalfDone(door);
        door.LetGo();
        ChangeLeftPartWay left = sent;
        UndoForThisProcess server = _list;
        if (inAnotherProcess)
        {
            left = InTheWindow(sent, AProcess(_list.Folder));
            server = AProcess(_list.Folder);
            server.Door().TheTeacherIsTold(left.Left.Seq, left.Left.Process, left.Left.PlantoirsOwn);
        }
        ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
        int looked = 0;
        await TheTools(list: server).PublishPages(Code, 1, NoProgress, default, ["Unit 1"], preview: false);
        Assert.Equal([1, 2, 3], PublishedDays());
        registry.Changed += () => Interlocked.Increment(ref looked);
        registry.NotNow(left);
        await Until(() => Volatile.Read(ref looked) > 8, "Plantoir does not try");
        Assert.NotNull(registry.ChangeOf(_folder, Code, 1));
        IsInSight();
        ChangeLeftPartWay? answer = null;
        for (int press = 0; press < 50 && answer?.AnotherProgramsVersion is null; press++) answer = await registry.PutEverythingBack(left);
        IsToldOfDayOne(answer);
        Assert.Null(registry.ChangeOf(_folder, Code, 1));
        Assert.Equal([1, 2, 3], PublishedDays());
    }

    /// <summary>The program that made the change is gone and another window opens the folder: recovery names the version, and the banner's button tells of it.</summary>
    [Fact]
    public async Task ARecoveryNamesItAndTheButtonTells()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay sent = await TheUnitHalfDone(door);
        door.LetGo();
        foreach (string segment in Directory.GetFiles(_list.Folder, "journal-*.jsonl"))
        {
            string made = File.ReadAllText(segment);
            Assert.Contains($"\"pid\":{Environment.ProcessId}", made);
            File.WriteAllText(segment, made.Replace($"\"pid\":{Environment.ProcessId}", $"\"pid\":{UndoScribe.AProcessThatIsGone}"));
        }
        AProcess(_list.Folder).RecoverAtLaunch();
        Assert.Empty(PublishedDays());
        IsInSight();
        ChangeLeftPartWay left = InTheWindow(sent, AProcess(_list.Folder));
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(left);
        IsToldOfDayOne(await registry.PutEverythingBack(left));
    }

    /// <summary>A page changed by hand stops the put-back of that page: the version of the other one is named and told, and the teacher's own page is as it was.</summary>
    [Fact]
    public async Task APageChangedByHandDoesNotLeaveTheOthersVersionHidden()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        File.WriteAllText(PageOf(2), "Written by hand.\n");
        IsToldOfDayOne(await Registry().PutEverythingBack(left));
        Assert.Equal("Written by hand.\n", File.ReadAllText(PageOf(2)));
        Assert.DoesNotContain(PublishedDays(), day => day == 1);
    }

    /// <summary>The list no longer has what the page held before, so nothing can be put back: the button closes the change, and the version is named and told all the same.</summary>
    [Fact]
    public async Task AChangeThatCanNeverBePutBackTellsOfTheVersion()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        var step = new UndoActionStep(new UndoStepMaker("menu", "publishPages"), _folder, Code, 1, door: new UndoDoor(_list.Journal, seams: door.Seams));
        // Written whole, so what each page held is kept as content and not as a line.
        step.Write(PageOf(1), "Another page.\nOf other lines.\n");
        step.Write(PageOf(2), "Another page still.\nOf other lines.\n");
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(ChangeLeftPartWay.For(Assert.Throws<UndoStepLeftPartWayException>(step.Make), TheUnit, ClassNoun.Class));
        door.LetGo();
        Directory.Delete(Path.Combine(_list.Folder, "content"), recursive: true);
        IsToldOfDayOne(await Registry().PutEverythingBack(left));
        Assert.Equal(UndoStepState.Interrupted, _list.Journal.Read().Folded.Steps[left.Left.Seq].State);
    }

    /// <summary>The version is held open as Finish closes the change: the change stands, and the next press names it and tells of it.</summary>
    [Fact]
    public async Task AVersionHeldOpenIsToldByTheNextPress()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(left);
        door.LetGo();
        string hidden = Assert.Single(StillHidden(), file => File.ReadAllText(file) == Theirs);
        using (new FileStream(hidden, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.Null(Assert.IsType<ChangeLeftPartWay>(await registry.Finish(left)).AnotherProgramsVersion);
            Assert.True(File.Exists(hidden));
            Assert.NotNull(registry.ChangeOf(_folder, Code, 1));
        }
        Assert.Equal([1, 2, 3], PublishedDays());
        IsToldOfDayOne(await registry.Finish(left));
        Assert.Null(registry.ChangeOf(_folder, Code, 1));
    }

    /// <summary>Two versions of ONE page are not two pages: its name in the title, and a row for each version.</summary>
    [Fact]
    public void TwoVersionsOfOnePageAreOnePage()
    {
        string second = Path.Combine(ClassFolder, "Unit 1, Day 1 (kept by Undo) 2.md");
        const string Page = "courses/ICS3U/section1/All Classes/Unit 1, Day 1.md";
        AnotherProgramChangedAPage said = AnotherProgramChangedAPage.AfterAButton([new(Page, PageOf(1), KeptOf(1)), new(Page, PageOf(1), second)])!;
        Assert.Equal("Another program changed “Unit 1, Day 1” at the same moment.", said.Title);
        Assert.False(said.IsSaidInATable);
        Assert.Equal(["Also kept", "Also kept"], said.Rows.Select(row => row.Label));
        Assert.Equal([KeptOf(1), second], said.FilesToShow);
    }

    /// <summary>Two pages of the unit each have another program's version beside them: one table, and both are shown.</summary>
    [Fact]
    public async Task VersionsOfTwoPagesAreToldTogether()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        File.WriteAllText(UndoSwap.BesidePath(PageOf(2), $"{left.Left.Seq}-apply", "orig"), "Theirs too.\n");
        AnotherProgramChangedAPage told = Assert.IsType<AnotherProgramChangedAPage>((await Registry().Finish(left))?.AnotherProgramsVersion);
        Assert.Equal("Another program changed 2 pages at the same moment.", told.Title);
        Assert.Equal(["Unit 1, Day 1 (kept by Undo)", "Unit 1, Day 2 (kept by Undo)"], told.TableRows);
        Assert.Equal([KeptOf(1), KeptOf(2)], told.FilesToShow.Order(StringComparer.Ordinal));
        Assert.Equal([1, 2, 3], PublishedDays());
        Assert.Empty(StillHidden());
    }

    /// <summary>A version one of Plantoir's own tries named is still to be told: a try leaves it, a button tells it, and once it is thrown away nothing waits.</summary>
    [Fact]
    public async Task AVersionNamedMeanwhileIsStillToBeTold()
    {
        using EverythingStaysInUse door = ARaceOnTheFirstOfAUnit();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        IReadOnlyList<UndoKeptVersion> versions = Assert.IsAssignableFrom<IReadOnlyList<UndoKeptVersion>>(left.Left.Settle(UndoSettleWish.EverythingBack));
        Assert.Single(versions);
        UndoLeftPartWay closed = (left.Left with { VersionsSeen = [] }).ToTellOf(versions);
        Assert.Null(closed.Settle(UndoSettleWish.EverythingBack, silently: true));
        Assert.Equal(versions, closed.Settle(UndoSettleWish.EverythingBack));
        File.Delete(KeptOf(1));
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<UndoKeptVersion>>(closed.Settle(UndoSettleWish.EverythingBack, silently: true)));
    }

    /// <summary>
    /// A copy Plantoir itself read is never said to be another program's, though its page was changed by hand since.
    /// The step is made without the menu's own tries, which take that copy away: the list holds what is in it.
    /// </summary>
    [Fact]
    public async Task PlantoirsOwnCopyIsNotAnotherProgramsVersion()
    {
        string before = File.ReadAllText(PageOf(1));
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0);
        var step = new UndoActionStep(new UndoStepMaker("menu", "publishPages"), _folder, Code, 1, door: new UndoDoor(_list.Journal, seams: door.Seams));
        step.Write(PageOf(1), "Published by Plantoir.\n");
        step.Write(PageOf(2), "Published by Plantoir too.\n");
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(
            ChangeLeftPartWay.For(Assert.Throws<UndoStepLeftPartWayException>(step.Make), TheUnit, ClassNoun.Class));
        Assert.Equal(before, File.ReadAllText(Assert.Single(StillHidden())));
        Assert.True(left.Left.MayBePutBackSilently);
        Assert.Empty(left.Left.VersionsSeen);
        door.LetGo();
        File.WriteAllText(PageOf(1), "Written by hand.\n");
        Assert.Null(await Registry().PutEverythingBack(left));
        Assert.Equal("Written by hand.\n", File.ReadAllText(PageOf(1)));
        // Kept where the teacher can see it, since her page was changed, and not said to be another program's.
        Assert.Equal(before, File.ReadAllText(KeptOf(1)));
        Assert.Empty(StillHidden());
    }

    // ---- Functions: the dialogs, read from source --------------------------------------------

    /// <summary>
    /// A button that worked never shows the table again, and never leaves the
    /// dialog at "Working…": the version is asked for first, in all three
    /// dialogs. Links to Hidden Pages forgets the change before it asks.
    /// </summary>
    [Theory]
    [InlineData("Views/SectionVerbDialog.cs", "ShowThatItIsLeftPartWay(now, change!)", "_left", false)]
    [InlineData("Views/StartOfYearDialog.cs", "SayWhatIsLeft(now)", "left", false)]
    [InlineData("Views/LinksChecklistDialog.cs", "ShowThatItIsLeftPartWay(now)", "_left", true)]
    public void TheVersionIsAskedForFirst(string file, string again, string left, bool isForgottenBefore)
    {
        string dialog = AppSource(file);
        Assert.Contains($"if (now is {{ WasPutBackElsewhere: false, AnotherProgramsVersion: null }}) {again};", dialog);
        int version = dialog.IndexOf("if (now is { AnotherProgramsVersion: { } kept })", StringComparison.Ordinal);
        int elsewhere = dialog.IndexOf("else if (now is { WasPutBackElsewhere: true })", StringComparison.Ordinal);
        Assert.True(version >= 0 && elsewhere > version, "the version is not asked for first");
        if (isForgottenBefore) Assert.Matches($@"{Regex.Escape(again)};\s*else {left} = null;", dialog[..version]);
        else Assert.Contains($"{left} = null;", dialog[version..elsewhere]);
        Assert.Contains("ShowWhatAnotherProgramChanged(", dialog[version..elsewhere]);
    }

    /// <summary>Show in File Explorer first and OK last, the default; the banner and Deploy wait their turn for the window's one dialog.</summary>
    [Fact]
    public void TheButtonsAndTheirTurnAreRight()
    {
        string source = AppSource("Views/AnotherProgramChangedAPageDialog.cs");
        Assert.Contains("dialog.PrimaryButtonText = AnotherProgramChangedAPage.ShowButton;", source);
        Assert.Contains("dialog.CloseButtonText = AnotherProgramChangedAPage.OkButton;", source);
        Assert.Contains("dialog.DefaultButton = ContentDialogButton.Close;", source);
        Assert.Contains("DialogGate.ShowInTurnAsync(() => Make(said),", source);
        string banner = AppSource("Views/SectionDetailView.LeftPartWay.cs");
        Assert.Contains("await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.Finish(change));", banner);
        Assert.Contains("await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.PutEverythingBack(change));", banner);
        string view = AppSource("Views/SectionDetailView.xaml.cs");
        Assert.Contains("if (hid?.AnotherProgramChangedAPage is { } raced) await AnotherProgramChangedAPageDialog.SayInTurn(_window, raced);", view);
    }
}
