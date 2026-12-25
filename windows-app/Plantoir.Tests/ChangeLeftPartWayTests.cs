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
/// Only some of a change was made (#1068; page four, drawings 25b and 25c; the
/// mac's <c>ChangeLeftPartWayTests</c>): what the teacher reads, the banner
/// that stays, the tries Plantoir goes on making, and a later change of the
/// same pages. <c>shared-rules.json</c> →
/// <c>undo.savesOfSeveralPages.whenPuttingBackFails</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class ChangeLeftPartWayTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "ICS3U";
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-1068c").FullName;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _trail = new();
    private readonly List<ChangesLeftPartWay> _registries = [];
    private string _folder = "";
    private UndoForThisProcess _list = null!;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["undo"]!["savesOfSeveralPages"]!["whenPuttingBackFails"]!;
    private string ClassFolder => Path.Combine(_folder, "courses", Code, "section1", "All Classes");
    private static SaveThatStopped.WhatWasAsked TheUnit => new("Unit 3", false) { IsAWholeUnit = true };

    // ---- Initializer ---------------------------------------------------------------

    public ChangeLeftPartWayTests()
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

    /// <summary>A fresh working folder: unit 1 has three hidden pages, Day 1 to Day 3 (<c>aLaterChange.howToRun</c>).</summary>
    private void LayOut()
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
        for (int day = 1; day <= 3; day++)
            File.WriteAllText(PageOf(day), $"---\npublish: false\ncreated: 2026-09-{6 + day * 2:00}T07:00:00.000-0400\n---\nBody of day {day}.\n");
        _list = new UndoForThisProcess(Path.Combine(_root, "undo-" + Guid.NewGuid().ToString("N")), line => _trail.Enqueue(line.Words));
    }

    private string PageOf(int day) => Path.Combine(ClassFolder, $"Unit 1, Day {day}.md");

    private List<int> PublishedDays() => [.. Enumerable.Range(1, 3).Where(day => !PageFrontmatter.IsDraft(File.ReadAllText(PageOf(day)), 1))];

    private AssistWorkspace TheWorkspace(EverythingStaysInUse? door = null, AssistSurface surface = AssistSurface.Menu, UndoForThisProcess? list = null) =>
        new(_folder, new FakeLauncher()) { Surface = surface, Patience = EverythingStaysInUse.Brief, UndoList = list ?? _list, UndoSeams = door?.Seams };

    private ChangesLeftPartWay Registry(TimeSpan? every = null)
    {
        var registry = every is { } pause ? new ChangesLeftPartWay { KeepsTryingEvery = pause } : new ChangesLeftPartWay();
        _registries.Add(registry);
        return registry;
    }

    /// <summary>The unit published with the door of <c>startOfYear.leftPartWayCases</c>, so Day 1 alone is published.</summary>
    private async Task<ChangeLeftPartWay> TheUnitHalfDone(EverythingStaysInUse door)
    {
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(door).ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false));
        Assert.Equal([1], PublishedDays());
        return Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
    }

    /// <summary>Waits for something another thread does, and fails when it never does.</summary>
    private static async Task Until(Func<bool> isSo, string otherwise)
    {
        for (int look = 0; look < 500 && !isSo(); look++) await Task.Delay(20);
        Assert.True(isSo(), otherwise);
    }

    private static EverythingStaysInUse TheDoor() => new(fileInUseAtSwap: 1, putBackFailsAt: 0);

    // ---- Functions: the words ----------------------------------------------------------

    [Fact]
    public void TheWordsAreTheContracts()
    {
        JsonObject words = Rule["wording"]!.AsObject();
        Assert.Equal(words.Count, ChangeLeftPartWay.ByKey.Count);
        foreach ((string key, JsonNode? said) in words) Assert.Equal(said!.ToString(), ChangeLeftPartWay.ByKey[key]);
        Assert.Equal(TimeSpan.FromSeconds(Rule["banner"]!["keepsTryingEverySeconds"]!.GetValue<int>()), ChangesLeftPartWay.Current.KeepsTryingEvery);
    }

    [Fact]
    public void TheRowsAndTheirPagesAreTheContracts()
    {
        JsonArray cases = Rule["pageListCases"]!.AsArray();
        Assert.True(cases.Count >= 4, $"only {cases.Count} pageListCases");
        foreach (JsonNode? each in cases)
            Assert.Equal(each!["expect"]!.ToString(), ChangeLeftPartWay.ListOf([.. each["pages"]!.AsArray().Select(page => page!.ToString())]));

        var changes = new Dictionary<string, SaveThatStopped.Change>
        {
            ["published"] = new SaveThatStopped.Change.Published(TheUnit), ["hidden"] = new SaveThatStopped.Change.Hidden(TheUnit),
            ["madeReady"] = new SaveThatStopped.Change.MadeReady(Code, 1),
        };
        Assert.Equal(changes.Keys.Order(), Rule["saidFor"]!.AsObject().Select(pair => pair.Key).Order());
        foreach ((string key, SaveThatStopped.Change change) in changes)
        {
            Assert.NotNull(ChangeLeftPartWay.TitleOf(change));
            var expected = Rule["rows"]![key]!.AsArray().Select(word => ChangeLeftPartWay.ByKey[word!.ToString()]);
            Assert.Equal(expected, ChangeLeftPartWay.RowsOf(change, new UndoStanding(["a/One.md"], ["a/Two.md"])).Select(row => row.Label));
            // A row with no page is left out.
            Assert.Equal(2, ChangeLeftPartWay.RowsOf(change, new UndoStanding(["a/One.md"], [])).Count);
        }
    }

    /// <summary>The changes with no title drawn keep the sentence they had.</summary>
    [Fact]
    public void OnlyWhatIsDrawnIsSaid()
    {
        foreach (SaveThatStopped.Change change in new SaveThatStopped.Change[]
                 {
                     new SaveThatStopped.Change.Published(new("Unit 3, Day 1", false)), new SaveThatStopped.Change.Hidden(new(SaveThatStopped.PagesYouTicked, true)),
                     new SaveThatStopped.Change.Duplicated(), new SaveThatStopped.Change.MadeRoom(), new SaveThatStopped.Change.ReDated(), new SaveThatStopped.Change.Added(1),
                 })
            Assert.Null(ChangeLeftPartWay.TitleOf(change));
    }

    [Fact]
    public void AsSentencesIsTheContracts()
    {
        JsonArray cases = Rule["asSentences"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 2);
        foreach (JsonNode? each in cases)
        {
            Assert.Equal("madeReady", each!["change"]!.ToString());
            IReadOnlyList<string> Pages(string key) => [.. Enumerable.Range(1, each![key]!.GetValue<int>()).Select(number => $"courses/ICS3U/{key} {number}.md")];
            var left = new UndoLeftPartWay(1, 1, _folder, Code, 1) { IsOnAListOfItsOwn = each["outside"]!.GetValue<bool>() };
            Assert.Equal(each["expect"]!.ToString(), ChangeLeftPartWay.Of(new SaveThatStopped.Change.MadeReady(Code, 1), left,
                                                                          new UndoStanding(Pages("done"), Pages("toDo")))!.AsSentences);
        }
    }

    /// <summary>What may be put back with nothing said: never when another program's version is beside a page.</summary>
    [Fact]
    public void MayPutBackSilentlyIsTheContracts()
    {
        JsonArray cases = Rule["mayPutBackSilently"]!.AsArray();
        Assert.True(cases.Count >= 3);
        string page = PageOf(1), kept = Path.Combine(ClassFolder, "." + Path.GetFileName(page) + UndoSwap.StagedMarker + "7-apply-orig");
        byte[] before = "before"u8.ToArray(), after = "after"u8.ToArray();
        var changed = new Dictionary<string, (byte[]?, byte[]?)>(StringComparer.OrdinalIgnoreCase) { [page] = (before, after) };
        foreach (JsonNode? each in cases)
        {
            string beside = each!["keptBesideAPage"]!.ToString();
            File.WriteAllBytes(kept, beside == "somethingElse" ? "theirs"u8.ToArray() : before);
            Assert.Contains(beside, new[] { "nothing", "whatThePageHeldBefore", "somethingElse" });
            Assert.Equal(each["expect"]!.GetValue<bool>(), UndoLeftPartWay.HoldsNothingElse(beside == "nothing" ? [] : [kept], changed));
        }
        File.Delete(kept);
    }

    // ---- Functions: the change, the banner and the tries ---------------------------------

    /// <summary>The stop says what is so, and nothing of it is "Nothing was changed."; Finish makes the rest, as one step Undo takes back.</summary>
    [Fact]
    public async Task AUnitHalfPublishedIsFinishedAsOneStep()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Assert.Equal("Only some of Unit 1 was published.", left.Title);
        Assert.Equal(new FactsQuestionRow(ChangeLeftPartWay.PublishedLabel, "Unit 1, Day 1"), left.Rows[0]);
        Assert.Equal(new FactsQuestionRow(ChangeLeftPartWay.HiddenLabel, "Unit 1, Day 2 and Day 3"), left.Rows[1]);
        ChangesLeftPartWay registry = Registry();

        // While the pages are still in use, the same message again.
        ChangeLeftPartWay? still = await registry.Finish(left);
        Assert.Equal(left.Title, Assert.IsType<ChangeLeftPartWay>(still).Title);
        Assert.Equal([1], PublishedDays());

        door.LetGo();
        Assert.Null(await registry.Finish(left));
        Assert.Equal([1, 2, 3], PublishedDays());
        Assert.Equal(UndoOutcomeKind.Undone, _list.Door().Undo().Kind);
        Assert.Empty(PublishedDays());
    }

    /// <summary>Not Now leaves the banner, and Plantoir puts everything back by itself once it can, never before.</summary>
    [Fact]
    public async Task TheBannerStaysUntilPlantoirHasPutEverythingBack()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
        int tries = 0;
        registry.Changed += () => Interlocked.Increment(ref tries);
        registry.NotNow(left);
        await Until(() => Volatile.Read(ref tries) > 6, "Plantoir does not try");
        Assert.NotNull(registry.ChangeOf(_folder, "ics3u", 1));
        Assert.Null(registry.ChangeOf(_folder, Code, 2));
        Assert.Equal([1], PublishedDays());

        door.LetGo();
        await Until(() => registry.ChangeOf(_folder, Code, 1) is null, "Plantoir stopped trying");
        Assert.Empty(PublishedDays());
        Assert.DoesNotContain(_list.Journal.Read().Folded.Steps.Values, step => step.IsOnTheList);
    }

    /// <summary>Nothing is tried, and the buttons are grey, while the course is being deployed.</summary>
    [Fact]
    public async Task NothingIsPutBackDuringADeploy()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        ChangesLeftPartWay registry = Registry();
        Assert.True(registry.CanBeSettledNow(left));
        using (CourseActivity.BeginPublish(_folder, Code, 1))
        {
            Assert.False(registry.CanBeSettledNow(left));
            Assert.NotNull(await registry.PutEverythingBack(left));
            Assert.Equal([1], PublishedDays());
        }
        Assert.Null(await registry.PutEverythingBack(left));
        Assert.Empty(PublishedDays());
    }

    /// <summary>The preview the change stopped is started at Not Now, once; a settled section is shown as it is.</summary>
    [Fact]
    public async Task ThePreviewOwedIsStartedOnce()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door) with { PreviewWasStopped = true };
        door.LetGo();
        ChangesLeftPartWay registry = Registry();
        int started = 0;
        bool? shownAsOwed = null;
        registry.StartThePreviewOwed = _ => started++;
        registry.ShowTheSectionAsItIsNow = change => { shownAsOwed = change.PreviewWasStopped; return Task.CompletedTask; };
        registry.NotNow(left);
        Assert.Equal(1, started);
        ChangeLeftPartWay waiting = registry.ChangeOf(_folder, Code, 1)!;
        Assert.Null(await registry.PutEverythingBack(waiting));
        Assert.Equal(1, started);
        Assert.False(shownAsOwed);
    }

    /// <summary>Finish on a step another window put back makes nothing, and says so as the ordinary stop.</summary>
    [Fact]
    public async Task FinishOnAStepPutBackElsewhereIsTheOrdinaryStop()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        ChangeLeftPartWay after = Assert.IsType<ChangeLeftPartWay>(await Registry().Finish(left));
        Assert.True(after.WasPutBackElsewhere);
        Assert.Equal("Unit 1 was not published.", after.NotMade.Title);
    }

    /// <summary>An outside assistant's change is told as facts alone; the window's servers send it to the banner.</summary>
    [Theory]
    [InlineData(AssistSurface.Outside)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Menu)]
    public async Task TheAnswerCarriesItOnlyToPlantoirsOwnWindow(AssistSurface surface)
    {
        using EverythingStaysInUse door = TheDoor();
        CallToolResult result = await new PlantoirTools(TheWorkspace(door, surface)).PublishPages(
            Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default, ["Unit 1"], preview: false);
        AssistToolAnswer answer = AssistToolAnswer.FromResult(result.Summary(), result.Meta);
        Assert.StartsWith("Only some of Unit 1 was published. ", answer.Summary);
        Assert.Equal(surface != AssistSurface.Outside, answer.Summary.Contains(ChangeLeftPartWay.CanPutBackOrFinish));
        Assert.Equal(surface != AssistSurface.Outside, answer.LeftPartWay is not null);
        if (answer.LeftPartWay is not { } sent) return;
        Assert.Equal(answer.Summary, sent.AsSentences);
        Assert.Equal((Code, 1), (sent.CourseCode, sent.Section));
        Assert.Null(ChangeLeftPartWay.FromJson(new JsonObject { ["seq"] = 1 }));
    }

    /// <summary>Another program saved a page at the moment of the stop: nothing is put back unsaid, and its version is kept where the teacher can see it.</summary>
    [Fact]
    public async Task AnotherProgramsVersionIsKeptUnderANameToSee()
    {
        const string Theirs = "Edited in Obsidian as the change went in.\n";
        using var door = new EverythingStaysInUse(fileInUseAtSwap: 1, putBackFailsAt: 0, anotherProgramSaves: (index, page) =>
        {
            if (index != 0) return;
            using var inPlace = new FileStream(page, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            inPlace.Write(System.Text.Encoding.UTF8.GetBytes(Theirs));
            inPlace.SetLength(inPlace.Position);
        });
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Assert.False(left.Left.MayBePutBackSilently);
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        Assert.Empty(PublishedDays());
        string kept = Path.Combine(ClassFolder, "Unit 1, Day 1 (kept by Undo).md");
        Assert.Equal(Theirs, File.ReadAllText(kept));
        Assert.False(File.GetAttributes(kept).HasFlag(FileAttributes.Hidden), "File Explorer would not show the kept page");
        Assert.DoesNotContain(Directory.GetFiles(ClassFolder), file => file.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal));
    }

    /// <summary>An error nothing expected ends the tries: the activity record says so, by its kind alone.</summary>
    [Fact]
    public async Task AnErrorThatEndsTheTriesIsWrittenDown()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        door.LetGo();
        string trail = Path.Combine(_root, "trail.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            ChangesLeftPartWay registry = Registry(TimeSpan.FromMilliseconds(20));
            registry.ShowTheSectionAsItIsNow = _ => throw new InvalidOperationException("the system's own words");
            registry.NotNow(left);
            string Written()
            {
                if (!File.Exists(trail)) return "";
                // Shared, so a line can be written while the file is read.
                using var reader = new StreamReader(new FileStream(trail, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return reader.ReadToEnd();
            }
            await Until(() => Written().Contains("recording a change met an error settling a change that stopped: InvalidOperationException 0x", StringComparison.Ordinal),
                        "nothing is written down");
            Assert.DoesNotContain("the system's own words", Written());
        }
        finally { ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath); }
    }

    // ---- Functions: a later change of the same pages -------------------------------------

    /// <summary>Hiding is the same: only some of the unit was hidden, and some of its pages, the one already hidden among them, are hidden again.</summary>
    [Fact]
    public async Task HidingSomeOfThePagesAgainKeepsTheOneHiddenFirst()
    {
        await TheWorkspace().ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false);
        Assert.Equal([1, 2, 3], PublishedDays());
        using EverythingStaysInUse door = TheDoor();
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(door).ApplyWholeUnit(Code, 1, unit: 1, publishing: false, preview: false));
        ChangeLeftPartWay left = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        List<int> stillPublished = PublishedDays();
        Assert.Equal(2, stillPublished.Count);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(left);
        door.LetGo();

        // The page already hidden, and one that is not.
        int alreadyHidden = Enumerable.Range(1, 3).Single(day => !stillPublished.Contains(day));
        await new PlantoirTools(TheWorkspace()).UnpublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                                              [$"Unit 1, Day {alreadyHidden}", $"Unit 1, Day {stillPublished[0]}"]);
        Assert.Null(await registry.PutEverythingBack(left));
        Assert.Equal([stillPublished[1]], PublishedDays());
    }

    /// <summary>A try put Day 1 back while the later command was saving its copy of the course: Day 1 was asked for, so it is written with the others.</summary>
    [Fact]
    public async Task APageHiddenSinceItWasFoundRightIsWritten()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        AssistWorkspace workspace = TheWorkspace();
        PublishPlan plan = workspace.PlanPublish(Code, 1, ["Unit 1, Day 1", "Unit 1, Day 2"]);
        Assert.Contains(plan.PagesFoundRight, page => page.Title == "Unit 1, Day 1");
        door.LetGo();
        Assert.Null(await Registry().PutEverythingBack(left));
        Assert.Empty(PublishedDays());
        await workspace.Apply(plan, preview: false);
        Assert.Equal([1, 2], PublishedDays());
    }

    /// <summary>Published again, and stopped part way again: the later one is settled first, and then nothing of either is left.</summary>
    [Fact]
    public async Task TwoChangesLeftPartWayAreSettledTheLaterFirst()
    {
        using EverythingStaysInUse firstDoor = TheDoor();
        ChangeLeftPartWay first = await TheUnitHalfDone(firstDoor);
        ChangesLeftPartWay registry = Registry();
        registry.NotNow(first);
        firstDoor.LetGo();
        using EverythingStaysInUse secondDoor = TheDoor();
        AssistRefusal refusal = await Assert.ThrowsAsync<AssistRefusal>(
            () => TheWorkspace(secondDoor).ApplyWholeUnit(Code, 1, unit: 1, publishing: true, preview: false));
        ChangeLeftPartWay second = Assert.IsType<ChangeLeftPartWay>(refusal.LeftPartWay);
        registry.NotNow(second);
        Assert.Equal([1, 2], PublishedDays());
        secondDoor.LetGo();

        Assert.NotNull(await registry.PutEverythingBack(first));
        Assert.Equal([1, 2], PublishedDays());
        Assert.Null(await registry.PutEverythingBack(second));
        Assert.Equal([1], PublishedDays());
        Assert.NotNull(registry.ChangeOf(_folder, Code, 1));
        Assert.Null(await registry.PutEverythingBack(first));
        Assert.Empty(PublishedDays());
        Assert.Null(registry.ChangeOf(_folder, Code, 1));
    }

    /// <summary>What the teacher does after Not Now is the newer wish, and is never taken back: the contract's own cases.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the later change made by another Plantoir process, which the window told of the banner
    public async Task ALaterChangeIsNeverTakenBack(bool inAnotherProcess)
    {
        JsonArray cases = Rule["aLaterChange"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} cases");
        foreach (JsonNode? each in cases)
        {
            string name = each!["name"]!.ToString();
            LayOut();
            using EverythingStaysInUse door = TheDoor();
            ChangeLeftPartWay left = await TheUnitHalfDone(door);
            ChangesLeftPartWay registry = Registry();
            registry.NotNow(left);
            door.LetGo();

            UndoForThisProcess list = _list;
            if (inAnotherProcess)
            {
                list = new UndoForThisProcess(_list.Folder, line => _trail.Enqueue(line.Words));
                list.Door().TheTeacherIsTold(left.Left.Seq, left.Left.Process);
            }
            var tools = new PlantoirTools(TheWorkspace(list: list));
            var progress = new Progress<ProgressNotificationValue>(_ => { });
            foreach ((string what, JsonNode? days) in each["then"]!.AsObject())
            {
                string[] pages = [.. days!.AsArray().Select(day => $"Unit 1, Day {day}")];
                CallToolResult result = what == "publish"
                    ? await tools.PublishPages(Code, 1, progress, default, pages, preview: false)
                    : await tools.UnpublishPages(Code, 1, progress, default, pages);
                AssistToolAnswer later = AssistToolAnswer.FromResult(result.Summary(), result.Meta);
                Assert.True(later.LeftPartWay is null && later.SaveStopped is null, $"{name}: {later.Summary}");
            }
            switch (each["press"]!.ToString())
            {
                case "aTry":
                    registry = Registry(TimeSpan.FromMilliseconds(20));
                    registry.NotNow(left);
                    break;
                case "putEverythingBack": await registry.PutEverythingBack(left); break;
                case "finish": await registry.Finish(left); break;
                default: Assert.Fail($"{name}: nothing pressed"); break;
            }
            await Until(() => registry.ChangeOf(_folder, Code, 1) is null, $"{name}: the banner stays");
            Assert.True(each["expectPublished"]!.AsArray().Select(day => day!.GetValue<int>()).SequenceEqual(PublishedDays()),
                        $"{name}: published {string.Join(", ", PublishedDays())}");
            var steps = _list.Journal.Read().Folded.Steps.Values.ToList();
            Assert.False(steps.Any(step => step.IsInFlight), $"{name}: a step is still in flight");
            Assert.True(each["steps"]!.GetValue<int>() == steps.Count(step => step.State == UndoStepState.Done), $"{name}: the steps on the list");
            foreach (string file in Directory.GetFiles(ClassFolder))
                Assert.False(file.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal), $"{name}: left hidden: {file}");
        }
        Assert.Contains(_trail, line => line.Contains("because a later change took its place; it is not judged again", StringComparison.Ordinal));
    }

    /// <summary>
    /// The next launch settles the step the last one left, and never takes a
    /// later change back either: Day 1 was found right by the later one.
    /// </summary>
    [Fact]
    public async Task ARelaunchKeepsTheLaterChange()
    {
        using EverythingStaysInUse door = TheDoor();
        ChangeLeftPartWay left = await TheUnitHalfDone(door);
        Registry().NotNow(left);
        door.LetGo();
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, new Progress<ProgressNotificationValue>(_ => { }), default,
                                                          ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        // The program that made them is gone.
        foreach (string segment in Directory.GetFiles(_list.Folder, "journal-*.jsonl"))
        {
            string made = File.ReadAllText(segment);
            Assert.Contains($"\"pid\":{Environment.ProcessId}", made);
            File.WriteAllText(segment, made.Replace($"\"pid\":{Environment.ProcessId}", $"\"pid\":{UndoScribe.AProcessThatIsGone}"));
        }
        var relaunched = new UndoForThisProcess(_list.Folder, null);
        relaunched.RecoverAtLaunch();
        Assert.Equal([1, 2], PublishedDays());
        Assert.DoesNotContain(relaunched.Journal.Read().Folded.Steps.Values, step => step.IsInFlight);
    }

    /// <summary>
    /// The pages found right are in a step's begin only while an earlier step
    /// is in flight, and a value that cannot be read never makes the step
    /// unreadable (<c>file-formats.json</c> → <c>undoJournal.stepKeys.foundRight</c>).
    /// </summary>
    [Fact]
    public async Task FoundRightIsWrittenWhenItMattersAndReadLeniently()
    {
        Assert.NotNull(ContractLoader.LoadJson("file-formats.json")["undoJournal"]!["stepKeys"]!["foundRight"]);
        var progress = new Progress<ProgressNotificationValue>(_ => { });
        string Lines() => string.Concat(Directory.GetFiles(_list.Folder, "journal-*.jsonl").Select(File.ReadAllText));

        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1"], preview: false);
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        Assert.Equal([1, 2], PublishedDays());
        Assert.DoesNotContain("foundRight", Lines());

        LayOut();
        using EverythingStaysInUse door = TheDoor();
        Registry().NotNow(await TheUnitHalfDone(door));
        door.LetGo();
        await new PlantoirTools(TheWorkspace()).PublishPages(Code, 1, progress, default, ["Unit 1, Day 1", "Unit 1, Day 2"], preview: false);
        string begin = Assert.Single(Lines().Split('\n'), line => line.Contains("\"foundRight\""));
        UndoStep step = Assert.IsType<UndoStep>(UndoFormat.Parse(begin).Step);
        Assert.Equal(["courses/ICS3U/section1/All Classes/Unit 1, Day 1.md"], step.FoundRight);

        JsonObject odd = JsonNode.Parse(begin)!.AsObject();
        JsonObject oddStep = odd["foundRight"] is null ? odd["step"]!.AsObject() : odd;
        oddStep["foundRight"] = 7;
        UndoStep oddlyRead = Assert.IsType<UndoStep>(UndoFormat.Parse(odd.ToJsonString()).Step);
        Assert.True(oddlyRead.Readable);
        Assert.Empty(oddlyRead.FoundRight);
    }
}
