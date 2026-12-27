using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// The Coverage tab's store (#811): a press of Make the Map (Again) across the
/// events that drive it (<c>coverageTab.tab.sequenceCases</c>, and every one of
/// the generated <c>sequenceInterleavings</c>), and what a reading keeps. The
/// stop a test hands in does the case's steps itself, which is exactly the time
/// between the press and the start: no window and no delay. It writes trail
/// lines and points the builds root elsewhere, so it is serialised.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class SectionCoverageTests : IDisposable
{
    private const string Code = "MPM2D";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-coverage-store-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _folder;
    private readonly string _builds;
    private readonly string _trail;
    private readonly Func<string, string> _previousRoot;
    private readonly Course _course;
    private readonly SectionKey _key;

    public SectionCoverageTests()
    {
        _folder = Path.Combine(_root, "Work");
        _builds = Path.Combine(_root, "builds");
        _trail = Path.Combine(_root, "state", "activity.txt");
        string course = Path.Combine(_folder, "courses", Code);
        Directory.CreateDirectory(course);
        Directory.CreateDirectory(Path.GetDirectoryName(_trail)!);
        string settings = Path.Combine(course, "course_config.json");
        File.WriteAllText(settings, """
            {"course_code": "MPM2D", "course_name": "Maths", "section_numbers": [1, 2], "num_sections": 2,
             "shared_folders": ["Concepts", "Curriculum"]}
            """);
        _course = new Course(Code, course, CourseConfiguration.Load(settings));
        _key = SectionKey.For(_folder, Code, 1);
        _previousRoot = SectionProblems.BuildsRootFor;
        SectionProblems.BuildsRootFor = _ => _builds;
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        SectionProblems.BuildsRootFor = _previousRoot;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, true); } catch { }
    }

    // ---- What the cases need ---------------------------------------------------

    /// <summary>A build of section 1 starting (<c>.build-id</c>) and, when asked, writing its map and record.</summary>
    private void Build(string id, bool withMap, DateTime? startedUtc = null, string[]? topNames = null, JsonNode? madeWith = null,
                       JsonNode? writtenByTheBuild = null)
    {
        string section = BuildOutputLocation.ForSection(_builds, Code, 1);
        string folder = CoverageTab.FolderFor(_builds, Code, 1);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(section, CoverageTab.BuildIdName), id + "\n");
        if (!withMap) return;
        File.WriteAllText(Path.Combine(folder, $"map-{id}.html"), "<p>map</p>");
        var record = new JsonObject
        {
            ["version"] = 1,
            ["buildId"] = id,
            ["page"] = $"map-{id}.html",
            ["startedNs"] = ((startedUtc ?? DateTime.UtcNow) - DateTime.UnixEpoch).Ticks * 100,
            ["maps"] = new JsonArray(new JsonObject { ["title"] = "Curriculum Coverage", ["folder"] = "Curriculum", ["expectations"] = 3, ["notYetAddressed"] = 1 }),
        };
        if (topNames is not null)
        {
            var names = new JsonArray();
            foreach (string name in topNames) names.Add(JsonValue.Create(name));
            record["topNames"] = names;
        }
        if (madeWith is not null) record["madeWith"] = madeWith.DeepClone();
        if (writtenByTheBuild is not null) record["writtenByTheBuild"] = writtenByTheBuild.DeepClone();
        File.WriteAllText(Path.Combine(folder, CoverageTab.RecordName), record.ToJsonString());
    }

    private void StartFromNothing()
    {
        if (Directory.Exists(_builds)) Directory.Delete(_builds, true);
        if (File.Exists(_trail)) File.Delete(_trail);
        Build("b1", withMap: true);
    }

    private string TrailText() => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    private int LinesSaying(string key) =>
        TrailText().Split('\n').Count(line => line.Contains($"{Code}/1 · {CoverageTabTrail.ByKey[key]}", StringComparison.Ordinal));

    private static readonly Func<Task> Nothing = () => Task.CompletedTask;
    private static readonly Func<Func<bool>, Task<CoverageStart>> ABuildBegins = mayLaunch => Task.FromResult(new CoverageStart(mayLaunch()));

    /// <summary>A press with no preview up, whose build begins.</summary>
    private Task Press(SectionCoverage store, Guid owner) =>
        store.MakeAgainAsync(_folder, _course, 1, owner, previewIsRunning: false, () => false, Nothing, Nothing, ABuildBegins);

    private static CoverageRefresh.Step Step(string written) => Enum.Parse<CoverageRefresh.Step>(written, ignoreCase: true);

    // ---- The press ---------------------------------------------------------------

    public static IEnumerable<object[]> SequenceCaseNames() =>
        CoverageTabTests.Tab()["sequenceCases"]!.AsArray().Select(c => new object[] { c!["name"]!.ToString() });

    [Fact]
    public void ThereAreAtLeastTheFourteenSequenceCases() => Assert.True(SequenceCaseNames().Count() >= 14);

    [Theory]
    [MemberData(nameof(SequenceCaseNames))]
    public async Task APressGoesAsTheContractSays(string name)
    {
        var testCase = CoverageTabTests.Tab()["sequenceCases"]!.AsArray().Single(c => c!["name"]!.ToString() == name)!;
        bool previewRunning = testCase["previewRunning"]!.GetValue<bool>();
        bool startRefused = testCase["startRefused"]?.GetValue<bool>() ?? false;
        var duringTheStop = testCase["duringTheStop"]!.AsArray().Select(step => step!.ToString()).ToList();
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        Guid owner = Guid.NewGuid(), otherWindow = Guid.NewGuid();
        int stops = 0, starts = 0;
        bool teacherPreview = false, oldRunIsRunning = false;
        CoverageRefresh.Step? afterTheStopsSteps = null;

        async Task Do(string step)
        {
            switch (step)
            {
                case "press": await PressWith(new List<string>()); break;
                case "ownRunEnded": store.NoteOwnRunEnded(_folder, Code, 1, owner); break;
                case "reload": await store.ReloadAsync(_folder, _course, 1); break;
                case "reloadThenOwnRunEnded":
                    await store.ReloadAsync(_folder, _course, 1);
                    store.NoteOwnRunEnded(_folder, Code, 1, owner);
                    break;
                case "teacherStartsAPreview": teacherPreview = true; break;
                case "oldRunEndsLate": oldRunIsRunning = true; break;
                case "anotherWindowLeaves": store.AbandonRefresh(_folder, Code, 1, otherWindow); break;
                case "anotherWindowsRunEnded": store.NoteOwnRunEnded(_folder, Code, 1, otherWindow); break;
                case "leave": store.AbandonRefresh(_folder, Code, 1, owner); break;
                case "quit": store.AbandonEveryRefresh(); break;
                default: Assert.Fail($"{name}: no step {step}"); break;
            }
        }

        Task PressWith(List<string> steps) => store.MakeAgainAsync(
            _folder, _course, 1, owner, previewRunning,
            aBuildIsRunning: () => teacherPreview || oldRunIsRunning,
            stop: async () =>
            {
                stops++;
                Assert.Equal(CoverageRefresh.Step.Starting, store.EntryOf(_key).Refresh.At);
                foreach (string step in steps) await Do(step);
                afterTheStopsSteps = store.EntryOf(_key).Refresh.At;
            },
            waitForTheOldRun: () => { oldRunIsRunning = false; return Task.CompletedTask; },
            start: mayLaunch =>
            {
                starts++;
                Assert.Equal(CoverageRefresh.Step.Pending, store.EntryOf(_key).Refresh.At);
                return Task.FromResult(new CoverageStart(!startRefused && mayLaunch()));
            });

        await PressWith(duringTheStop);
        if (previewRunning)
            Assert.Equal(duringTheStop.Contains("leave") || duringTheStop.Contains("quit")
                             ? CoverageRefresh.Step.DidNotFinish : CoverageRefresh.Step.Starting, afterTheStopsSteps);
        foreach (var step in testCase["afterTheStart"]!.AsArray()) await Do(step!.ToString());

        var expect = testCase["expect"]!;
        Assert.Equal(expect["stops"]!.GetValue<int>(), stops);
        Assert.Equal(expect["starts"]!.GetValue<int>(), starts);
        Assert.Equal(Step(expect["refresh"]!.ToString()), store.EntryOf(_key).Refresh.At);
        Assert.Equal(expect["askedLines"]!.GetValue<int>(), LinesSaying("asked"));
    }

    /// <summary>
    /// <c>sequenceInterleavings</c>: one event at each of three points, every
    /// combination, generated from the contract's lists, with the outcome its rule states.
    /// </summary>
    [Fact]
    public async Task EveryInterleavingEndsAsTheRuleSays()
    {
        var lists = CoverageTabTests.Tab()["sequenceInterleavings"]!;
        List<string> At(string point) => lists[point]!.AsArray().Select(e => e!.ToString()).ToList();
        int ran = 0;
        foreach (string during in At("duringTheStop"))
        foreach (string afterTheStart in At("afterTheStart"))
        foreach (string afterTheMap in At("afterTheMap"))
        {
            string name = $"{during} / {afterTheStart} / {afterTheMap}";
            StartFromNothing();
            var store = new SectionCoverage();
            await store.ReloadAsync(_folder, _course, 1);
            Guid owner = Guid.NewGuid();
            bool teacherPreview = false;
            int stops = 0, starts = 0;
            CoverageRefresh.Step? survived = null;
            async Task Happen(string happening)
            {
                switch (happening)
                {
                    case "nothing": break;
                    case "reload": await store.ReloadAsync(_folder, _course, 1); break;
                    case "reloadAfterAMarker": await store.ReloadAsync(_folder, _course, 1, afterAMarker: true); break;
                    case "reloadThenOwnRunEnded":
                        await store.ReloadAsync(_folder, _course, 1);
                        store.NoteOwnRunEnded(_folder, Code, 1, owner);
                        break;
                    case "anotherWindowLeaves": store.AbandonRefresh(_folder, Code, 1, Guid.NewGuid()); break;
                    case "teacherStartsAPreview": teacherPreview = true; break;
                    default: Assert.Fail($"no event {happening}"); break;
                }
            }

            await store.MakeAgainAsync(_folder, _course, 1, owner, previewIsRunning: true, () => teacherPreview,
                stop: async () => { stops++; await Happen(during); survived = store.EntryOf(_key).Refresh.At; },
                waitForTheOldRun: Nothing,
                start: mayLaunch => { starts++; return ABuildBegins(mayLaunch); });
            Assert.True(survived == CoverageRefresh.Step.Starting, $"{name}: {survived} after the stop's event");
            // The build (the press's, or the teacher's) begins.
            Build("b2", withMap: false);
            await Happen(afterTheStart);
            bool endedWithNoMap = afterTheStart is "reloadThenOwnRunEnded" or "reloadAfterAMarker";
            if (!endedWithNoMap) Build("b2", withMap: true);
            await Happen(afterTheMap);
            await Happen("reloadThenOwnRunEnded");

            Assert.True(stops == 1 && starts == (during == "teacherStartsAPreview" ? 0 : 1), $"{name}: {stops} stops, {starts} starts");
            var end = store.EntryOf(_key).Refresh.At;
            Assert.True(end == (endedWithNoMap ? CoverageRefresh.Step.DidNotFinish : CoverageRefresh.Step.None), $"{name}: {end}");
            Assert.True(LinesSaying("asked") == 1, $"{name}: asked {LinesSaying("asked")} times");
            Assert.True(LinesSaying(endedWithNoMap ? "didNotFinish" : "madeAgain") == 1, $"{name}: {TrailText()}");
            ran++;
        }
        Assert.True(ran >= 80, $"only {ran} interleavings ran");
    }

    /// <summary>
    /// The OLD run printing its problems line while it is being stopped is not
    /// the press's build coming to its map, and a map the old run has just
    /// written is not the map made again: the press still starts its build.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOldRunsMarkerWhileItStopsSettlesNothing(bool theOldRunWroteAMap)
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        int starts = 0;
        Task TheOldRunComesToItsMarker()
        {
            if (theOldRunWroteAMap) Build("b2", withMap: true);
            return store.ReloadAsync(_folder, _course, 1, afterAMarker: true);
        }
        await store.MakeAgainAsync(_folder, _course, 1, Guid.NewGuid(), true, () => false,
                                   TheOldRunComesToItsMarker, Nothing,
                                   mayLaunch => { starts++; return ABuildBegins(mayLaunch); });
        Assert.Equal(1, starts);
        Assert.Equal(CoverageRefresh.Step.Pending, store.EntryOf(_key).Refresh.At);
        Assert.Equal(0, LinesSaying("didNotFinish"));
        Assert.Equal(0, LinesSaying("madeAgain"));
    }

    [Fact]
    public async Task ARefusedStartIsKeptWithItsSentence()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        await store.MakeAgainAsync(_folder, _course, 1, Guid.NewGuid(), false, () => false, Nothing, Nothing,
                                   _ => Task.FromResult(new CoverageStart(false, "A reason.")));
        Assert.Equal(CoverageRefresh.RefusedBecause("A reason."), store.EntryOf(_key).Refresh);
        Assert.Equal(1, LinesSaying("refused"));
    }

    /// <summary>
    /// The start waits before it launches here, so the page can leave, or the
    /// app quit, in the middle of it: nothing is launched, and the press is
    /// told as left. An old run that ends meanwhile settles nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APageThatLeavesDuringTheStartLaunchesNothing(bool quits)
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        Guid owner = Guid.NewGuid();
        var waits = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool launched = false;
        Task press = store.MakeAgainAsync(_folder, _course, 1, owner, false, () => false, Nothing, Nothing, async mayLaunch =>
        {
            await waits.Task;
            launched = mayLaunch();
            return new CoverageStart(launched);
        });
        store.NoteOwnRunEnded(_folder, Code, 1, owner);
        await store.ReloadAsync(_folder, _course, 1, afterAMarker: true);
        Assert.Equal(CoverageRefresh.Step.Pending, store.EntryOf(_key).Refresh.At);
        if (quits) store.AbandonEveryRefresh();
        else store.AbandonRefresh(_folder, Code, 1, owner);
        waits.SetResult();
        await press;
        Assert.False(launched);
        Assert.Equal(CoverageRefresh.Step.DidNotFinish, store.EntryOf(_key).Refresh.At);
        Assert.Equal(1, LinesSaying("leftBeforeItsBuild"));
        Assert.Equal(0, LinesSaying("didNotFinish"));
    }

    /// <summary>The quit going ahead in the middle of the start: nothing is launched, though the quit may be taken back.</summary>
    [Fact]
    public async Task AQuitThatGoesAheadDuringTheStartLaunchesNothing()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        var waits = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool launched = false;
        Task press = store.MakeAgainAsync(_folder, _course, 1, Guid.NewGuid(), false, () => false, Nothing, Nothing, async mayLaunch =>
        {
            await waits.Task;
            launched = mayLaunch();
            return new CoverageStart(launched);
        });
        using (var pass = new QuitGoingAhead(new PreviewAgainPresses(), store).BeginPass(() => { })) pass.GoAhead();
        waits.SetResult();
        await press;
        Assert.False(launched);
        Assert.Equal(CoverageRefresh.Step.DidNotFinish, store.EntryOf(_key).Refresh.At);
        Assert.Equal(1, LinesSaying("leftBeforeItsBuild"));
    }

    /// <summary><c>alertsWait</c>: what a page was holding as it went away is handed to the section's next page, once.</summary>
    [Fact]
    public async Task AnAlertHeldOnCoverageIsHandedOutOnce()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        Assert.Null(store.TakeTheHeldLateAlert(_key));
        store.HoldALateAlert("It did not appear.", _key);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Null(store.TakeTheHeldLateAlert(SectionKey.For(_folder, Code, 2)));
        Assert.Equal("It did not appear.", store.TakeTheHeldLateAlert(_key));
        Assert.Null(store.TakeTheHeldLateAlert(_key));
    }

    /// <summary>The page reads again when another program begins or ends a build, and not at every look at the leases.</summary>
    [Fact]
    public async Task AnotherProgramsBuildIsNoticedOnceEachWay()
    {
        StartFromNothing();
        bool building = false;
        var store = new SectionCoverage { AnotherProgramIsBuilding = (_, _, section) => building && section == 1 };
        await store.ReloadAsync(_folder, _course, 1);
        Assert.False(store.AnotherProgramBeganOrEnded(_folder, Code, 1));
        building = true;
        Assert.True(store.AnotherProgramBeganOrEnded(_folder, Code, 1));
        Assert.False(store.AnotherProgramBeganOrEnded(_folder, Code, 2));
        await store.ReloadAsync(_folder, _course, 1);
        Assert.False(store.AnotherProgramBeganOrEnded(_folder, Code, 1));
        building = false;
        Assert.True(store.AnotherProgramBeganOrEnded(_folder, Code, 1));
    }

    /// <summary>Once its build is let start, leaving the page is its run's end's business, never "left before its build started".</summary>
    [Fact]
    public async Task APressWhoseBuildStartedIsNotAbandoned()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        Guid owner = Guid.NewGuid();
        await Press(store, owner);
        store.AbandonRefresh(_folder, Code, 1, owner);
        Assert.Equal(CoverageRefresh.Step.Pending, store.EntryOf(_key).Refresh.At);
        Assert.Equal(0, LinesSaying("leftBeforeItsBuild"));
    }

    /// <summary>A stop that fails leaves no press under way, so the button is not grey for good.</summary>
    [Fact]
    public async Task AStopThatFailsLeavesNoPressUnderWay()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.MakeAgainAsync(
            _folder, _course, 1, Guid.NewGuid(), true, () => false,
            () => Task.FromException(new InvalidOperationException("it would not stop")), Nothing, ABuildBegins));
        Assert.Equal(CoverageRefresh.Step.DidNotFinish, store.EntryOf(_key).Refresh.At);
    }

    /// <summary>
    /// "Could not be made again" stays while the map is still the one there was
    /// at the press, however often it is read, and a later build's map ends it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAbandonedOrFailedPressIsSaidUntilALaterBuildsMap(bool abandoned)
    {
        StartFromNothing();
        var store = new SectionCoverage();
        await store.ReloadAsync(_folder, _course, 1);
        Guid owner = Guid.NewGuid();
        if (abandoned)
            await store.MakeAgainAsync(_folder, _course, 1, owner, true, () => false,
                () => { store.AbandonRefresh(_folder, Code, 1, owner); return Task.CompletedTask; }, Nothing, ABuildBegins);
        else
        {
            await Press(store, owner);
            store.NoteOwnRunEnded(_folder, Code, 1, owner);
        }
        Assert.Equal(1, LinesSaying(abandoned ? "leftBeforeItsBuild" : "didNotFinish"));
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageRefresh.Step.DidNotFinish, store.EntryOf(_key).Refresh.At);
        Build("b2", withMap: true);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageRefresh.None, store.EntryOf(_key).Refresh);
        Assert.Equal(0, LinesSaying("madeAgain"));
    }

    // ---- What a reading keeps --------------------------------------------------------

    /// <summary>Coverage is in the bar for a folder that HOLDS an expectation page, or a record naming a map; an empty Curriculum folder is neither.</summary>
    [Fact]
    public async Task TheCourseHasACurriculumWhenAFolderHoldsAnExpectationPage()
    {
        var store = new SectionCoverage();
        string curriculum = Path.Combine(_course.DirectoryPath, "Curriculum");
        Directory.CreateDirectory(curriculum);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.False(store.EntryOf(_key).HasCurriculum);
        Assert.False(store.EntryOf(_key).RecordHasMaps);
        File.WriteAllText(Path.Combine(curriculum, "A1.1.md"), "An expectation.");
        await store.ReloadAsync(_folder, _course, 1);
        Assert.True(store.EntryOf(_key).HasCurriculum);
        Build("b1", withMap: true);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.True(store.EntryOf(_key).RecordHasMaps);
    }

    [Fact]
    public async Task ChangedSinceIsAskedOfTheMapsOwnStart()
    {
        var store = new SectionCoverage();
        string pages = Path.Combine(_course.DirectoryPath, "Concepts");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "Fractions.md"), "A page.");
        async Task<CoverageChange> AfterABuildStarted(string id, DateTime startedUtc)
        {
            Build(id, withMap: true, startedUtc);
            await store.ReloadAsync(_folder, _course, 1);
            return store.EntryOf(_key).Changed;
        }
        Assert.Equal(CoverageChange.Pages, await AfterABuildStarted("b1", DateTime.UtcNow.AddHours(-1)));
        Assert.Equal(CoverageChange.Clock, await AfterABuildStarted("b2", DateTime.UtcNow.AddHours(1)));
        // Nothing changed: every page is older than the build's start.
        foreach (string path in Directory.EnumerateFileSystemEntries(_course.DirectoryPath, "*", SearchOption.AllDirectories).Append(_course.DirectoryPath))
        {
            if (File.Exists(path)) { File.SetCreationTimeUtc(path, DateTime.UtcNow.AddHours(-2)); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-2)); }
            else { Directory.SetCreationTimeUtc(path, DateTime.UtcNow.AddHours(-2)); Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-2)); }
        }
        Assert.Equal(CoverageChange.None, await AfterABuildStarted("b3", DateTime.UtcNow.AddHours(-1)));

        string record = Path.Combine(CoverageTab.FolderFor(_builds, Code, 1), CoverageTab.RecordName);
        var undated = JsonNode.Parse(File.ReadAllText(record))!;
        undated["startedNs"] = null;
        File.WriteAllText(record, undated.ToJsonString());
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.Unknown, store.EntryOf(_key).Changed);
    }

    /// <summary>Everything in the course, and the course folder, dated two hours ago.</summary>
    private void DateTheCourseTwoHoursAgo()
    {
        DateTime then = DateTime.UtcNow.AddHours(-2);
        foreach (string path in Directory.EnumerateFileSystemEntries(_course.DirectoryPath, "*", SearchOption.AllDirectories).Append(_course.DirectoryPath))
        {
            if (File.Exists(path)) { File.SetCreationTimeUtc(path, then); File.SetLastWriteTimeUtc(path, then); }
            else { Directory.SetCreationTimeUtc(path, then); Directory.SetLastWriteTimeUtc(path, then); }
        }
    }

    /// <summary>
    /// #811: the build that made the map also made the course's first
    /// <c>.publish_state</c>, after its start, which moves the course folder's
    /// own time. No page changed, and the tab says nothing of the kind.
    /// </summary>
    [Fact]
    public async Task WhatPlantoirMakesBesideThePagesIsNoChange()
    {
        File.WriteAllText(Path.Combine(_course.DirectoryPath, "Welcome.md"), "Hello.");
        DateTheCourseTwoHoursAgo();
        DateTime started = DateTime.UtcNow.AddHours(-1);
        string state = Path.Combine(_course.DirectoryPath, ".publish_state");
        Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(state, "section1.links-checklist.json"), "{}");
        Assert.True(Directory.GetLastWriteTimeUtc(_course.DirectoryPath) > started, "the folder's time did not move, so this proves nothing");

        var store = new SectionCoverage();
        Build("b1", withMap: true, started, topNames: ["Welcome.md", "course_config.json"]);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);

        // A record from before the names were kept is asked as it was.
        Build("b2", withMap: true, started);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.Pages, store.EntryOf(_key).Changed);
    }

    /// <summary>
    /// #811: a teacher adds a folder and makes the map again. The build adds
    /// the folder to the course's settings after its start, and keeps a copy
    /// of them beside it. Neither is a page; a page changed as well still is,
    /// and so is a file of the settings' name inside a folder.
    /// </summary>
    [Fact]
    public async Task TheCoursesSettingsWrittenAfterTheMapAreNoChange()
    {
        string concepts = Path.Combine(_course.DirectoryPath, "Concepts");
        Directory.CreateDirectory(concepts);
        File.WriteAllText(Path.Combine(concepts, "Fractions.md"), "A page.");
        File.WriteAllText(Path.Combine(concepts, "course_config.json"), "{}");
        DateTheCourseTwoHoursAgo();
        string settings = Path.Combine(_course.DirectoryPath, "course_config.json");
        File.Copy(settings, Path.Combine(_course.DirectoryPath, "course_config.backup.json"));
        File.WriteAllText(settings, "{}");
        var store = new SectionCoverage();
        DateTime started = DateTime.UtcNow.AddHours(-1);
        async Task<CoverageChange> Asked()
        {
            await store.ReloadAsync(_folder, _course, 1);
            return store.EntryOf(_key).Changed;
        }
        Build("b1", withMap: true, started, topNames: ["Concepts", "course_config.json"]);
        Assert.Equal(CoverageChange.None, await Asked());
        // A list with neither, or with a copy that has gone since, is the same list.
        Build("b2", withMap: true, started, topNames: ["Concepts"]);
        Assert.Equal(CoverageChange.None, await Asked());
        File.Delete(Path.Combine(_course.DirectoryPath, "course_config.backup.json"));
        Build("b3", withMap: true, started, topNames: ["Concepts", "course_config.json", "course_config.backup.json"]);
        Assert.Equal(CoverageChange.None, await Asked());

        File.WriteAllText(Path.Combine(concepts, "course_config.json"), "{ }");
        Assert.Equal(CoverageChange.Pages, await Asked());
        File.SetLastWriteTimeUtc(Path.Combine(concepts, "course_config.json"), DateTime.UtcNow.AddHours(-2));
        Assert.Equal(CoverageChange.None, await Asked());
        File.WriteAllText(Path.Combine(concepts, "Fractions.md"), "A page, changed.");
        Assert.Equal(CoverageChange.Pages, await Asked());
    }

    // ---- The pages the build itself wrote (#811) --------------------------------------

    private static JsonArray WhatTheBuildWroteCases => CoverageTabTests.Tab()["whatTheBuildWrote"]!["cases"]!.AsArray();

    public static IEnumerable<object[]> WhatTheBuildWroteCaseNames() =>
        WhatTheBuildWroteCases.Select(c => new object[] { c!["name"]!.ToString() });

    /// <summary>
    /// Every case of <c>coverageTab.tab.whatTheBuildWrote</c>, as the tab meets
    /// it: everything on the disk is newer than the map, and only what the record
    /// says the build left is no change. A deploy, which is given no record, goes
    /// on asking every page's time.
    /// </summary>
    [Theory]
    [MemberData(nameof(WhatTheBuildWroteCaseNames))]
    public async Task APageTheBuildWroteIsNoChangeWhileItHoldsWhatTheBuildLeft(string name)
    {
        var testCase = WhatTheBuildWroteCases.Single(c => c!["name"]!.ToString() == name)!;
        foreach (var (place, text) in testCase["onDisk"]!.AsObject())
        {
            string page = Path.Combine(_course.DirectoryPath, place.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(page)!);
            File.WriteAllText(page, text!.GetValue<string>());
        }
        string[] topNames = Directory.EnumerateFileSystemEntries(_course.DirectoryPath).Select(path => Path.GetFileName(path)).ToArray();
        DateTime started = DateTime.UtcNow.AddHours(-1);

        var store = new SectionCoverage();
        Build("b1", withMap: true, started, topNames, writtenByTheBuild: testCase["writtenByTheBuild"]);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(testCase["changed"]!.GetValue<bool>() ? "pages" : "none", CoverageTabTests.Written(store.EntryOf(_key).Changed));
        Assert.Equal(BuildFreshness.ReasonPages, BuildFreshness.ChangedSince(_course.DirectoryPath, started, DateTime.UtcNow));
    }

    /// <summary>
    /// A page moved in keeps its old dates on Windows, and the folder's own time,
    /// which would tell it, is not asked: the names tell it.
    /// </summary>
    [Fact]
    public async Task APageMovedIntoAFolderTheBuildWroteInIsAChange()
    {
        string concepts = Path.Combine(_course.DirectoryPath, "Concepts");
        Directory.CreateDirectory(concepts);
        File.WriteAllText(Path.Combine(concepts, "index.md"), "What we use.");
        string outside = Path.Combine(_root, "Decimals.md");
        File.WriteAllText(outside, "A page.");
        File.SetCreationTimeUtc(outside, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(outside, DateTime.UtcNow.AddHours(-2));
        DateTheCourseTwoHoursAgo();
        var written = new JsonObject
        {
            ["pages"] = new JsonObject(),
            ["folders"] = new JsonObject { ["Concepts"] = new JsonArray(JsonValue.Create("index.md")) },
        };
        var store = new SectionCoverage();
        Build("b1", withMap: true, DateTime.UtcNow.AddHours(-1), topNames: ["Concepts", "course_config.json"], writtenByTheBuild: written);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);

        File.Move(outside, Path.Combine(concepts, "Decimals.md"));
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.Pages, store.EntryOf(_key).Changed);
    }

    [Fact]
    public void TheCasesOfWhatTheBuildWroteHaveNotShrunk() =>
        Assert.True(WhatTheBuildWroteCases.Count >= 12, $"whatTheBuildWrote shrank to {WhatTheBuildWroteCases.Count}");

    // ---- The settings the map is made from (#811, ruling 269.6) ---------------------

    private static JsonNode SettingsRule => CoverageTabTests.Tab()["settingsTheMapIsMadeFrom"]!;

    private string SettingsPath => Path.Combine(_course.DirectoryPath, "course_config.json");

    public static IEnumerable<object[]> SettingsCaseNames() =>
        SettingsRule["cases"]!.AsArray().Select(c => new object[] { c!["name"]!.ToString() });

    private static JsonNode SettingsCase(string name) =>
        SettingsRule["cases"]!.AsArray().Single(c => c!["name"]!.ToString() == name)!;

    /// <summary>A setting the contract adds must be compared here, never passed over.</summary>
    [Fact]
    public void TheSettingsComparedAreTheContracts()
    {
        Assert.Equal(new[] { "class_folder", "curriculum_folder", "curriculum_folders", "excluded_items", "graded_folders" },
                     SettingsRule["keys"]!.AsObject().Select(key => key.Key).OrderBy(key => key, StringComparer.Ordinal));
        Assert.True(SettingsCaseNames().Count() >= 33, $"settingsTheMapIsMadeFrom shrank to {SettingsCaseNames().Count()}");
    }

    /// <summary>
    /// Every case of <c>settingsTheMapIsMadeFrom</c>, as the tab meets it: the
    /// record holds what the map was made with, and the file on the disk is the
    /// settings now, written after the map. No page changed.
    /// </summary>
    [Theory]
    [MemberData(nameof(SettingsCaseNames))]
    public async Task ASettingTheMapIsMadeFromIsToldAsTheContractSays(string name)
    {
        var testCase = SettingsCase(name);
        var now = SettingsRule["commonSettings"]!.DeepClone().AsObject();
        foreach (var (key, value) in testCase["settingsNow"]!.AsObject()) now[key] = value?.DeepClone();
        DateTheCourseTwoHoursAgo();
        File.WriteAllText(SettingsPath, now.ToJsonString());

        var store = new SectionCoverage();
        Build("b1", withMap: true, DateTime.UtcNow.AddHours(-1), topNames: ["course_config.json"], madeWith: testCase["madeWith"]);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(testCase["changed"]!.GetValue<bool>() ? "settings" : "none", CoverageTabTests.Written(store.EntryOf(_key).Changed));
    }

    /// <summary>
    /// A setting taken back takes the line with it, and a page changed as well
    /// is said in its place: one line, the one about pages first. So is a map
    /// dated ahead of the clock.
    /// </summary>
    [Fact]
    public async Task APageComesBeforeASettingAndASettingTakenBackIsNoChange()
    {
        string page = Path.Combine(_course.DirectoryPath, "Welcome.md");
        File.WriteAllText(page, "Hello.");
        DateTheCourseTwoHoursAgo();
        var madeWith = SettingsCase("a folder ticked under Marks")["madeWith"]!;
        var store = new SectionCoverage();
        async Task<string> AskedWith(string settings)
        {
            File.WriteAllText(SettingsPath, settings);
            await store.ReloadAsync(_folder, _course, 1);
            return CoverageTabTests.Written(store.EntryOf(_key).Changed);
        }
        const string asItWas = """{"graded_folders": ["Tasks"]}""";
        const string anotherTicked = """{"graded_folders": ["Tasks", "Tests"]}""";
        Build("b1", withMap: true, DateTime.UtcNow.AddHours(-1), topNames: ["Welcome.md", "course_config.json"], madeWith: madeWith);
        Assert.Equal("none", await AskedWith(asItWas));
        Assert.Equal("settings", await AskedWith(anotherTicked));
        Assert.Equal("none", await AskedWith(asItWas));

        File.WriteAllText(page, "Hello, everyone.");
        Assert.Equal("pages", await AskedWith(anotherTicked));
        Build("b2", withMap: true, DateTime.UtcNow.AddHours(1), topNames: ["Welcome.md", "course_config.json"], madeWith: madeWith);
        Assert.Equal("clock", await AskedWith(anotherTicked));
    }

    /// <summary>A record that does not say what it was made with, and settings that cannot be read, bring no line of any kind.</summary>
    [Theory]
    [InlineData("no madeWith")]
    [InlineData("settings that are not JSON")]
    public async Task WithNothingToCompareNothingIsSaid(string how)
    {
        DateTheCourseTwoHoursAgo();
        var testCase = SettingsCase("a folder ticked under Marks");
        bool noRecord = how == "no madeWith";
        File.WriteAllText(SettingsPath, noRecord ? testCase["settingsNow"]!.ToJsonString() : "{\"graded_folders\": [");
        var store = new SectionCoverage();
        Build("b1", withMap: true, DateTime.UtcNow.AddHours(-1), topNames: ["course_config.json"], madeWith: noRecord ? null : testCase["madeWith"]);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);
    }

    /// <summary>What the course folder's own time was asked for is still told, by the names at its top.</summary>
    [Theory]
    [InlineData("deleted")]
    [InlineData("renamed")]
    [InlineData("moved in with its old dates")]
    [InlineData("edited")]
    public async Task APageChangedAtTheTopOfTheCourseIsAChange(string how)
    {
        string page = Path.Combine(_course.DirectoryPath, "Welcome.md");
        File.WriteAllText(page, "Hello.");
        string outside = Path.Combine(_root, "Another page.md");
        File.WriteAllText(outside, "Hello again.");
        File.SetCreationTimeUtc(outside, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(outside, DateTime.UtcNow.AddHours(-2));
        DateTheCourseTwoHoursAgo();
        var store = new SectionCoverage();
        Build("b1", withMap: true, DateTime.UtcNow.AddHours(-1), topNames: ["Welcome.md", "course_config.json"]);
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);

        switch (how)
        {
            case "deleted": File.Delete(page); break;
            case "renamed": File.Move(page, Path.Combine(_course.DirectoryPath, "Start here.md")); break;
            case "edited": File.WriteAllText(page, "Hello, everyone."); break;
            default: File.Move(outside, Path.Combine(_course.DirectoryPath, "Another page.md")); break;
        }
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.Pages, store.EntryOf(_key).Changed);
    }

    /// <summary>A new map says nothing about change until its own walk is back, and is told to the listeners at once.</summary>
    [Fact]
    public async Task ANewMapIsNotCalledCurrentBeforeItsWalk()
    {
        StartFromNothing();
        var store = new SectionCoverage();
        var heard = new List<(CoverageChange Changed, string? Map)>();
        // Added from a worker, which has no thread of its own to be told on, so every notice is heard as it is given.
        await Task.Run(() => store.Changed += key =>
        {
            var entry = store.EntryOf(key);
            lock (heard) heard.Add((entry.Changed, entry.Reading?.Record?.BuildId));
        });
        await store.ReloadAsync(_folder, _course, 1);
        lock (heard) Assert.Equal((CoverageChange.NotKnownYet, "b1"), heard[0]);
        Assert.NotEqual(CoverageChange.NotKnownYet, store.EntryOf(_key).Changed);
        int before = heard.Count;
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(before, heard.Count);
    }

    /// <summary>Two walks of one section: the earlier, slower one lands last and is dropped.</summary>
    [Fact]
    public async Task OnlyTheLatestWalkLands()
    {
        StartFromNothing();
        var (store, slow, letItGo) = AStoreWhoseFirstWalkIsSlow();
        Task first = store.ReloadAsync(_folder, _course, 1);
        await slow;
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);
        letItGo.Set();
        await first;
        Assert.Equal(CoverageChange.None, store.EntryOf(_key).Changed);
    }

    /// <summary>A walk begun for the last map does not say that a map just made is out of date.</summary>
    [Fact]
    public async Task AnOldMapsWalkDoesNotLandOnANewMap()
    {
        StartFromNothing();
        var (store, slow, letItGo) = AStoreWhoseFirstWalkIsSlow();
        Guid owner = Guid.NewGuid();
        Task first = store.ReloadAsync(_folder, _course, 1);
        await slow;
        await Press(store, owner);
        Build("b2", withMap: true);
        store.NoteOwnRunEnded(_folder, Code, 1, owner);
        Assert.Equal("b2", store.EntryOf(_key).Reading!.Record!.BuildId);
        letItGo.Set();
        await first;
        Assert.Equal(CoverageChange.NotKnownYet, store.EntryOf(_key).Changed);
    }

    [Fact]
    public async Task AWalkThatFailsSaysItCannotTell()
    {
        StartFromNothing();
        var store = new SectionCoverage { AskWhatChanged = (_, _) => throw new IOException("no answer") };
        await store.ReloadAsync(_folder, _course, 1);
        Assert.Equal(CoverageChange.Unknown, store.EntryOf(_key).Changed);
    }

    /// <summary>The first walk says Pages, once it is let go; every later one says None at once.</summary>
    private static (SectionCoverage Store, Task FirstWalkBegan, ManualResetEventSlim LetItGo) AStoreWhoseFirstWalkIsSlow()
    {
        int walks = 0;
        var began = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var letItGo = new ManualResetEventSlim(false);
        var store = new SectionCoverage
        {
            AskWhatChanged = (_, _) =>
            {
                if (Interlocked.Increment(ref walks) > 1) return CoverageChange.None;
                began.SetResult();
                letItGo.Wait(TimeSpan.FromSeconds(30));
                return CoverageChange.Pages;
            },
        };
        return (store, began.Task, letItGo);
    }

    [Fact]
    public async Task AnotherProgramsBuildAndAClicksLineAreKeptUntilTheNextReading()
    {
        bool building = true;
        var store = new SectionCoverage { AnotherProgramIsBuilding = (_, _, section) => building && section == 1 };
        await store.ReloadAsync(_folder, _course, 1);
        store.NoteClickLine("A line.", _key);
        Assert.True(store.EntryOf(_key).Elsewhere);
        Assert.Equal("A line.", store.EntryOf(_folder + "\\", Code.ToLowerInvariant(), 1).ClickLine);
        building = false;
        await store.ReloadAsync(_folder, _course, 1);
        Assert.False(store.EntryOf(_key).Elsewhere);
        Assert.Null(store.EntryOf(_key).ClickLine);
    }

    /// <summary>The page's one list of tabs takes Coverage from this store, and a chosen tab that is not in the bar shows Website.</summary>
    [Fact]
    public async Task ThePagesTabsHaveCoverageFromTheStore()
    {
        // The app's one store, under a folder no other test names.
        StartFromNothing();
        Assert.Empty(SectionProblems.TabsShown(_folder, Code, 1));
        SectionProblems.Show(SectionProblems.Tab.Coverage, _folder, Code, 1);
        Assert.Equal(SectionProblems.Tab.Website, SectionProblems.TabFor(_folder, Code, 1));
        await SectionCoverage.Shared.ReloadAsync(_folder, _course, 1);
        Assert.Equal(new[] { SectionProblems.Tab.Website, SectionProblems.Tab.Coverage }, SectionProblems.TabsShown(_folder, Code, 1));
        Assert.Equal(SectionProblems.Tab.Coverage, SectionProblems.TabFor(_folder, Code, 1));
        SectionProblems.Reset();
    }
}
