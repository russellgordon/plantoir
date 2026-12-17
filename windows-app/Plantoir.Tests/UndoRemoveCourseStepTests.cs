using System.IO.Compression;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S2 (the mac's u7-3, <c>UndoRemoveCourseStepTests.swift</c>): Remove
/// Course makes its archive first, then ONE step: the folder taken out as a
/// <c>removeTree</c> held by that archive, what the archive leaves out held
/// beside it (<c>leftOut</c>), and each deploy set for later as an
/// <c>external</c> op, all or none. The mac's shelf assertions are dropped
/// (Windows has no reference shelf). Remove Section's rows are S2's second
/// half.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoRemoveCourseStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-s2-");
    private readonly List<UndoTrailLine> _undoTrail = [];
    private readonly FakeScheduler _scheduler;

    private const string Settings = "{\n  \"course_code\" : \"ICS3U\",\n  \"section_numbers\" : [1, 2],\n  \"deploy_target\" : \"netlify\"\n}\n";
    private static readonly byte[] GitObject = [0x78, 0x9c, 0x01, 0x02, 0x03, 0xff];

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string Courses => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(Courses, "ICS3U");
    private string HeldPlace => Path.Combine(Courses, "_backups", ".plantoir-undo-held");
    private string ListFolder => Path.Combine(_root, "state", "undo");

    // ---- Initializer ---------------------------------------------------------------

    public UndoRemoveCourseStepTests()
    {
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));
        _scheduler = new FakeScheduler(_root);
        TaskScheduling.ForgetTheList();
        Directory.CreateDirectory(Path.Combine(Place, "section1"));
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Place, "course_config.json"), Settings);
        File.WriteAllText(Path.Combine(Place, "section1", "index.md"), "# Section 1\n");
        Directory.CreateDirectory(Path.Combine(Place, ".git", "objects"));
        File.WriteAllBytes(Path.Combine(Place, ".git", "objects", "ab"), GitObject);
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

    private UndoForThisProcess List() => new(ListFolder, _undoTrail.Add);

    private Course TheCourse() => ScheduledRun.ReadCourse(Folder, "ICS3U")!;

    private string Remove(UndoForThisProcess list) => CourseArchiver.ArchiveAndRemoveCourse(TheCourse(), Courses, list);

    private string Scheduled(int section, DateTimeOffset? when = null)
    {
        string name = _scheduler.AddNew(Folder, "ICS3U", section, when ?? DateTimeOffset.Now.AddDays(3));
        string program = Path.Combine(Folder, "deploy.ps1");
        _scheduler.Definitions[name] = "<Task><Actions><Exec><Command>" + program + "</Command></Exec></Actions></Task>";
        return name;
    }

    private JsonObject TheStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!.AsObject();
    }

    private static JsonObject TheRemoval(JsonObject step)
    {
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "removeTree") return op.AsObject();
        }
        throw new Xunit.Sdk.XunitException("no removeTree op in the step");
    }

    private List<string> HeldZips() =>
        Directory.Exists(HeldPlace) ? new List<string>(Directory.EnumerateFiles(HeldPlace, "*.zip")) : [];

    private bool CourseIsBackExactly() =>
        File.Exists(Path.Combine(Place, "section1", "index.md"))
        && File.ReadAllText(Path.Combine(Place, "course_config.json")) == Settings
        && File.Exists(Path.Combine(Place, ".git", "objects", "ab"))
        && File.ReadAllBytes(Path.Combine(Place, ".git", "objects", "ab")).AsSpan().SequenceEqual(GitObject);

    /// <summary>1. One step: the folder taken out held by its archive, .git held beside it, the deploy as an external op.</summary>
    [Fact]
    public void RemoveCourseIsOneStepHeldByItsArchive()
    {
        string one = Scheduled(1);

        string archive = Remove(List());

        Assert.True(File.Exists(archive), "the archive is made first and stays");
        Assert.False(Directory.Exists(Place));
        JsonObject step = TheStep();
        Assert.Equal("removeCourse", (string?)step["action"]!["key"]);
        Assert.Equal("menu", (string?)step["madeBy"]);
        Assert.Equal("course", (string?)step["holds"]);
        Assert.Equal("ICS3U", (string?)step["course"]);
        JsonObject removal = TheRemoval(step);
        Assert.Equal("courses/ICS3U", (string?)removal["path"]);
        Assert.Single(removal["blobs"]!.AsArray());
        JsonObject heldBy = removal["heldBy"]!.AsObject();
        Assert.Equal("courses/_backups/ICS3U/" + Path.GetFileName(archive), (string?)heldBy["zip"]);
        Assert.Equal("ICS3U", (string?)heldBy["inZip"]);
        Assert.StartsWith("courses/_backups/.plantoir-undo-held/", (string?)heldBy["leftOut"]!["zip"]);
        Assert.Single(HeldZips());
        var externals = new List<string>();
        foreach (JsonNode? op in step["ops"]!.AsArray())
        {
            if ((string?)op!["kind"] == "external") externals.Add((string)op["target"]!);
        }
        Assert.Equal(new[] { "scheduledDeploy:" + one }, externals);
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>2. Undo brings the course back exactly, .git included, and sets the deploy again; Redo removes it again.</summary>
    [Fact]
    public void UndoBringsTheCourseBackExactlyAndRedoRemovesItAgain()
    {
        string one = Scheduled(1);
        UndoForThisProcess list = List();
        string archive = Remove(list);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.True(CourseIsBackExactly(), "Undo did not bring the course back exactly");
        Assert.True(_scheduler.Tasks.ContainsKey(one), "Undo did not set the deploy again");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.False(Directory.Exists(Place));
        Assert.False(_scheduler.Tasks.ContainsKey(one));
        Assert.True(File.Exists(archive), "the archive stays in Archived");
    }

    /// <summary>3. The deploy is read before the zip and turned off only inside the step: one the scheduler will not let go refuses everything.</summary>
    [Fact]
    public void ADeployTheSchedulerWillNotLetGoRefusesTheWholeStep()
    {
        string one = Scheduled(1);
        _scheduler.RefusesToDelete.Add(one);

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => Remove(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [1]), refused.Message);
        Assert.True(CourseIsBackExactly(), "nothing is removed");
        Assert.True(_scheduler.Tasks.ContainsKey(one));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        Assert.Empty(HeldZips());
        Assert.Single(Directory.EnumerateFiles(Path.Combine(Courses, "_backups", "ICS3U"), "*.zip"));
    }

    /// <summary>4. A course with nothing left out holds no leftOut zip, and nothing is put in the held place.</summary>
    [Fact]
    public void ACourseWithNothingLeftOutHoldsOnlyItsArchive()
    {
        Directory.Delete(Path.Combine(Place, ".git"), recursive: true);

        Remove(List());

        Assert.Null(TheRemoval(TheStep())["heldBy"]!["leftOut"]);
        Assert.Empty(HeldZips());
    }

    /// <summary>5. Undo is greyed (not available) once the archive is gone; the list keeps the step.</summary>
    [Fact]
    public void UndoIsNotAvailableOnceTheArchiveIsGone()
    {
        UndoForThisProcess list = List();
        string archive = Remove(list);
        File.Delete(archive);

        Assert.Equal(UndoOutcomeKind.NotAvailable, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place));
    }

    /// <summary>6. The held zip goes when its step leaves the list (a new change after the Undo drops the Redo).</summary>
    [Fact]
    public void TheHeldZipIsPrunedWhenTheStepLeavesTheList()
    {
        UndoForThisProcess list = List();
        Remove(list);
        string first = Assert.Single(HeldZips());
        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Remove(list);

        Assert.False(File.Exists(first), "the held zip of a step no longer on the list was kept");
        Assert.Single(HeldZips());
    }

    /// <summary>7. A deploy whose moment passed while the course was out is left apart; the course still comes back.</summary>
    [Fact]
    public void ADeployWhoseMomentPassedIsLeftApart()
    {
        string one = Scheduled(1, DateTimeOffset.Now.AddSeconds(1));
        UndoForThisProcess list = List();
        Remove(list);
        Thread.Sleep(1500);

        UndoOutcome undone = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        Assert.True(CourseIsBackExactly());
        Assert.False(_scheduler.Tasks.ContainsKey(one));
    }

    /// <summary>8. A deploy that cannot be read refuses before the zip: nothing zipped, nothing removed.</summary>
    [Fact]
    public void ADeployThatCannotBeReadRefusesBeforeTheZip()
    {
        string bare = _scheduler.AddNew(Folder, "ICS3U", 2, DateTimeOffset.Now.AddDays(3));

        var refused = Assert.Throws<ScheduledDeployRemoval.StillScheduledException>(() => Remove(List()));

        Assert.Equal(ScheduledDeployRemoval.CouldNotTurnItOff("ICS3U", [2]), refused.Message);
        Assert.True(CourseIsBackExactly());
        Assert.True(_scheduler.Tasks.ContainsKey(bare));
        Assert.False(Directory.Exists(Path.Combine(Courses, "_backups", "ICS3U")), "a zip was made before the deploy was read");
    }
}
