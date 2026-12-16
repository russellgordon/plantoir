using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-28 (the Windows copy of the mac's stand-apart rule for
/// <c>external</c> ops; Round 16 ruling 2): at Undo and at Redo a
/// <c>scheduledDeploy:</c> op found changed since, whose moment has gone by,
/// or that Task Scheduler refuses when the swap sets it, is LEFT where it is
/// and named in the outcome's <c>LeftApart</c>; every other op of the step is
/// taken back (or forward), and the Undo or Redo is never refused for it.
/// Through the real door and the fake scheduler: nothing is scheduled for real.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoLeftApartTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-w28-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly FakeScheduler _scheduler;

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2],\n  \"deploy_target\" : \"netlify\"\n}\n";

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string TrailFile => Path.Combine(_root, "activity.txt");

    // ---- Initializer ---------------------------------------------------------------

    public UndoLeftApartTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(TrailFile);
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        Directory.CreateDirectory(Path.Combine(Courses, "ICS3U", "section1"));
        File.WriteAllText(Path.Combine(Courses, "ICS3U", "course_config.json"), Settings);
        File.WriteAllText(Path.Combine(Courses, "ICS3U", "section1", "index.md"), "# Section 1\n");
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# stub");
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scheduler.Dispose();
        TaskScheduling.ForgetTheList();
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Shadow, _undoTrail.Add);

    private void Rename(UndoForThisProcess list)
    {
        Course course = ScheduledRun.ReadCourse(Folder, "ICS3U")!;
        CourseRenamer.Rename(course, "ICS3X", Courses, new[] { "ICS3U" }, list);
    }

    private string Config(string code) => Path.Combine(Courses, code, "course_config.json");

    private static string Target(string task) => UndoScheduledDeployPlaces.Family + task;

    /// <summary>
    /// A task set as the fake scheduler's, with a definition whose program is
    /// there, so it is read (Win-25's fix round 2: a definition whose program
    /// is not there is cannot tell). Set again on a task added back by hand.
    /// </summary>
    private string Scheduled(DateTimeOffset? when = null)
    {
        string name = _scheduler.AddNew(Folder, "ICS3U", 1, when);
        string program = Path.Combine(Folder, "deploy.ps1");
        _scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
        return name;
    }

    private void AssertTheCourseIsBackAsICS3U()
    {
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.Equal(Settings, File.ReadAllText(Config("ICS3U")));
    }

    /// <summary>(1) The task changed by hand since: the folder and the code go back, the task stays as it is, named.</summary>
    [Fact]
    public void ATaskChangedByHandSinceIsLeftApartAndTheRestGoesBack()
    {
        string one = Scheduled();
        UndoForThisProcess list = List();
        Rename(list);
        Scheduled(DateTimeOffset.Now.AddDays(3));
        byte[] byHand = File.ReadAllBytes(TaskScheduling.JobPath(one));
        int createsBefore = _scheduler.Created.Count;

        UndoOutcome undone = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { Target(one) }, undone.LeftApart);
        AssertTheCourseIsBackAsICS3U();
        Assert.Equal(byHand, File.ReadAllBytes(TaskScheduling.JobPath(one)));
        Assert.Equal(createsBefore, _scheduler.Created.Count);
        Assert.Equal(UndoOutcomeKind.NothingToUndo, list.Door().Undo().Kind);
    }

    /// <summary>(2) The task's moment has gone by: never registered again, left apart, the rest back.</summary>
    [Fact]
    public void ATaskWhoseMomentHasGoneByIsLeftApartAndTheRestGoesBack()
    {
        string one = Scheduled(DateTimeOffset.Now.AddMinutes(-5));
        UndoForThisProcess list = List();
        Rename(list);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        int createsBefore = _scheduler.Created.Count;

        UndoOutcome undone = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { Target(one) }, undone.LeftApart);
        AssertTheCourseIsBackAsICS3U();
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        Assert.Equal(createsBefore, _scheduler.Created.Count);
    }

    /// <summary>(3) Task Scheduler refuses at the swap: left apart, the rest back, never refused.</summary>
    [Fact]
    public void ATaskSchedulerRefusalAtTheSwapIsLeftApartNeverRefused()
    {
        string one = Scheduled();
        UndoForThisProcess list = List();
        Rename(list);
        _scheduler.CreatingFails = true;

        UndoOutcome undone = list.Door().Undo();

        Assert.NotEqual(UndoOutcomeKind.Refused, undone.Kind);
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Equal(new[] { Target(one) }, undone.LeftApart);
        AssertTheCourseIsBackAsICS3U();
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        Assert.False(File.Exists(TaskScheduling.JobPath(one)), "a refused task's job file was left behind");
    }

    /// <summary>(4) Redo after (1): the rest goes forward, the task is named again and left as it is.</summary>
    [Fact]
    public void ARedoAfterALeftApartTaskTakesTheRestForwardAndNamesItAgain()
    {
        string one = Scheduled();
        UndoForThisProcess list = List();
        Rename(list);
        Scheduled(DateTimeOffset.Now.AddDays(3));
        byte[] byHand = File.ReadAllBytes(TaskScheduling.JobPath(one));
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        UndoOutcome redone = list.Door().Redo();

        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Equal(new[] { Target(one) }, redone.LeftApart);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.False(Directory.Exists(Path.Combine(Courses, "ICS3U")));
        Assert.True(_scheduler.Tasks.ContainsKey(one), "Redo took away a task left apart");
        Assert.Equal(byHand, File.ReadAllBytes(TaskScheduling.JobPath(one)));
    }

    /// <summary>(5) Nothing changed between: the task goes back with the rest, nothing left apart.</summary>
    [Fact]
    public void NothingChangedBetweenLeavesNothingApart()
    {
        string one = Scheduled();
        UndoForThisProcess list = List();
        Rename(list);

        UndoOutcome undone = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.Empty(undone.LeftApart);
        AssertTheCourseIsBackAsICS3U();
        Assert.True(_scheduler.Tasks.ContainsKey(one));

        UndoOutcome redone = list.Door().Redo();
        Assert.Equal(UndoOutcomeKind.Redone, redone.Kind);
        Assert.Empty(redone.LeftApart);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>(6) A page changed since in the same step still refuses the whole Undo: left apart is for the scheduled-publish family only.</summary>
    [Fact]
    public void APageChangedSinceStillRefusesTheWholeUndo()
    {
        string one = Scheduled();
        UndoForThisProcess list = List();
        Rename(list);
        string byHand = File.ReadAllText(Config("ICS3X")).Replace("\"ICS3X\"", "\"ICS3Y\"");
        File.WriteAllText(Config("ICS3X"), byHand);

        UndoOutcome refused = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal?.Kind);
        Assert.Empty(refused.LeftApart);
        Assert.True(Directory.Exists(Path.Combine(Courses, "ICS3X")));
        Assert.Equal(byHand, File.ReadAllText(Config("ICS3X")));
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>
    /// (6b) The same with no folder move (the scribe shape of (7)): a page op
    /// and a scheduled op in one step, the page edited by hand since. Undo is
    /// refused as changed since, nothing is left apart, and neither the page
    /// nor the task is touched.
    /// </summary>
    [Fact]
    public void APageChangedSinceBesideATaskRefusesTheWholeUndoWithNoFolderMove()
    {
        using var scribe = new UndoScribe();
        const string page = "courses/TST1O/Section 1/Classes/first.md";
        byte[] before = "---\ntitle: first\npublish: false\n---\n"u8.ToArray();
        byte[] after = "---\ntitle: first\npublish: true\n---\n"u8.ToArray();
        // The line the step changed, changed again by hand: a line-level Undo cannot place it.
        byte[] byHand = "---\ntitle: first\npublish: by hand\n---\n"u8.ToArray();
        scribe.WritePage("A", page, before);
        string target = Target(TaskScheduling.NamePrefix + "TST1O 1");
        var held = new JsonObject
        {
            ["xml"] = Convert.ToBase64String(Encoding.Unicode.GetBytes("<Task/>")),
        };
        UndoJson heldValue = UndoJson.From(JsonDocument.Parse(held.ToJsonString()).RootElement)!;
        scribe.Places.Write(target, heldValue);
        JsonArray ops = scribe.OpsFor(page, before, after);
        JsonObject turnedOff = UndoKindsForTheCases.External(target, held, null);
        turnedOff.Remove("after");   // no after: not set, the task removed
        ops.Add(turnedOff);
        Assert.Equal(UndoOutcomeKind.Applied, scribe.Door().Perform(scribe.OpsDraft("A", ops, [])).Kind);
        Assert.True(scribe.Places.Read(target).Matches(null));
        scribe.WritePage("A", page, byHand);

        UndoOutcome refused = scribe.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Refused, refused.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, refused.Refusal?.Kind);
        Assert.Empty(refused.LeftApart);
        Assert.Equal(byHand, scribe.Page("A", page));
        Assert.True(scribe.Places.Read(target).Matches(null), "a refused Undo set the task again");
    }

    /// <summary>
    /// (7) A kill after the swap of an Undo that left a task apart (its moment
    /// gone by): recovery settles the step whole, as it settles any other
    /// (never leaving apart itself): the page and the task on one side, the
    /// step no longer in flight, the task never written.
    /// </summary>
    [Fact]
    public void AKillAfterTheSwapWithALeftApartTaskIsSettledWholeByRecovery()
    {
        using var scribe = new UndoScribe();
        const string page = "courses/TST1O/Section 1/Classes/first.md";
        byte[] before = "---\ntitle: first\npublish: false\n---\n"u8.ToArray();
        byte[] after = "---\ntitle: first\npublish: true\n---\n"u8.ToArray();
        scribe.WritePage("A", page, before);
        string target = Target(TaskScheduling.NamePrefix + "TST1O 1");
        string pastJob = "{\"scheduledFor\":\"" + DateTimeOffset.UtcNow.AddMinutes(-5).ToString("O") + "\"}";
        var held = new JsonObject
        {
            ["xml"] = Convert.ToBase64String(Encoding.Unicode.GetBytes("<Task/>")),
            ["job"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(pastJob)),
        };
        UndoJson heldValue = UndoJson.From(JsonDocument.Parse(held.ToJsonString()).RootElement)!;
        scribe.Places.Write(target, heldValue);
        JsonArray ops = scribe.OpsFor(page, before, after);
        JsonObject turnedOff = UndoKindsForTheCases.External(target, held, null);
        turnedOff.Remove("after");   // no after: not set, the task removed
        ops.Add(turnedOff);
        Assert.Equal(UndoOutcomeKind.Applied, scribe.Door().Perform(scribe.OpsDraft("A", ops, [])).Kind);
        Assert.True(scribe.Places.Read(target).Matches(null));

        var stopAfterTheSwap = new UndoSeams { StopsHere = (at, _) => at == "beforeUndone" };
        Assert.Equal(UndoOutcomeKind.StoppedByATest, scribe.Door(stopAfterTheSwap, UndoScribe.AProcessThatIsGone).Undo().Kind);
        Assert.Equal(before, scribe.Page("A", page));
        Assert.True(scribe.Places.Read(target).Matches(null), "a task whose moment has gone by was set again");

        scribe.Door().Recover();

        UndoFoldedStep step = scribe.Fold().Steps[scribe.Fold().Steps.Keys.Max()];
        Assert.NotEqual(UndoStepState.Undoing, step.State);
        Assert.Equal(after, scribe.Page("A", page));
        Assert.True(scribe.Places.Read(target).Matches(null));
    }
}
