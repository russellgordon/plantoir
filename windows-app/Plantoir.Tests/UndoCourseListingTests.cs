using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 W-U4c-5 (the Windows copy of the mac's U4c-5,
/// <c>UndoCourseListingTests.swift</c>): a course's own folder (a
/// <c>createTree</c> whose path is exactly <c>courses/&lt;name&gt;</c>) is
/// listed without <c>.merged_output</c> at its top, the site a preview or
/// deploy build makes there. It is never walked, never hashed, holds no blob,
/// and goes with the folder when the folder is taken out. Every reader of the
/// listing uses the same rule, read from the op's path alone; anything else in
/// the course is listed as before.
///
/// <para>Every test runs the door LIVE, as W11 will.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoCourseListingTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-course-listing-");
    private readonly List<UndoTrailLine> _trail = [];
    private const string BuiltSiteName = ".merged_output";

    private static readonly Dictionary<string, byte[]> CourseFiles = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Encoding.UTF8.GetBytes("{\"course_code\": \"ICS3U\"}\n"),
        ["section1/index.md"] = Encoding.UTF8.GetBytes("# Section 1\n"),
        ["Concepts/Loops.md"] = Encoding.UTF8.GetBytes("Loops repeat.\n"),
    };

    private static readonly Dictionary<string, byte[]> BuiltSite = new(StringComparer.Ordinal)
    {
        [".merged_output/index.html"] = Encoding.UTF8.GetBytes("<html>built site</html>\n"),
        [".merged_output/section1/page.html"] = Encoding.UTF8.GetBytes("<html>built page</html>\n"),
    };

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CoursesFolder => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(CoursesFolder, "ICS3U");
    private string Staged => Path.Combine(CoursesFolder, ".ICS3U.setup-staging");

    // ---- Initializer ---------------------------------------------------------------

    public UndoCourseListingTests()
    {
        Directory.CreateDirectory(CoursesFolder);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private UndoActionStep NewStep(UndoForThisProcess list) =>
        new(new UndoStepMaker("sheet", "newCourse"), Folder, "ICS3U", null, holds: "course", undo: list);

    private static void Write(Dictionary<string, byte[]> files, string folder)
    {
        foreach ((string path, byte[] bytes) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
    }

    /// <summary>The course taken in from its staged folder as one step.</summary>
    private UndoForThisProcess TakeInTheCourse(Dictionary<string, byte[]>? extra = null)
    {
        Write(CourseFiles, Staged);
        if (extra is not null) Write(extra, Staged);
        UndoForThisProcess list = List();
        UndoActionStep step = NewStep(list);
        step.TakeInTree(Staged, Place);
        step.Make();
        return list;
    }

    /// <summary>The listing the only step's only <c>createTree</c> recorded.</summary>
    private static UndoTreeListing RecordedListing(UndoForThisProcess list, string listFolder)
    {
        List<JsonObject> begins = WindowsActionsOnTheMacFixture.AppliedBegins(listFolder);
        JsonObject begin = Assert.Single(begins);
        JsonObject op = Assert.Single(begin["step"]!["ops"]!.AsArray())!.AsObject();
        string listingSha = (string)op["listingSha"]!;
        return UndoTreeListing.Parse(list.Journal.Blob(listingSha)!)!;
    }

    private static List<string> ListedPaths(UndoTreeListing listing)
    {
        var paths = new List<string>();
        foreach (string folder in listing.Folders) paths.Add(folder);
        foreach ((string path, string _) in listing.Files) paths.Add(path);
        return paths;
    }

    /// <summary>Anything under the working folder carrying a staged name of the door's.</summary>
    private List<string> StagedNamesLeft()
    {
        var found = new List<string>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Folder, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(entry).Contains(UndoSwap.StagedMarker, StringComparison.Ordinal)) found.Add(entry);
        }
        return found;
    }

    private int FoldersFoundSetAside()
    {
        int count = 0;
        foreach (UndoTrailLine line in _trail)
        {
            if (line.Event == Plantoir.Core.Scripting.ActivityTrail.Event.UndoFoundAFolderSetAside) count++;
        }
        return count;
    }

    private static JsonObject AProcessThatIsGone() => new()
    {
        ["host"] = "test-host",
        ["pid"] = UndoScribe.AProcessThatIsGone,
        ["name"] = "plantoir-mcp",
        ["started"] = "1.000000",
    };

    // ---- The built site is left out ---------------------------------------------------

    /// <summary>
    /// 1. A staged course with a <c>.merged_output</c> of two files at its top
    /// is taken in: the recorded listing names neither the folder nor its
    /// files, and neither file's bytes are in the content store. The built
    /// site goes in with the folder by the rename.
    /// </summary>
    [Fact]
    public void TheBuiltSiteAtACoursesTopIsNotListedOrStored()
    {
        UndoForThisProcess list = TakeInTheCourse(BuiltSite);

        UndoTreeListing listing = RecordedListing(list, ListFolder);
        foreach (string path in ListedPaths(listing))
            Assert.False(path.StartsWith(BuiltSiteName, StringComparison.Ordinal), path + " is listed");
        Assert.Equal(CourseFiles.Count, listing.Files.Count);
        foreach ((string path, byte[] bytes) in BuiltSite)
        {
            Assert.Null(list.Journal.Blob(UndoCheck.Sha(bytes)));
            Assert.Equal(bytes, File.ReadAllBytes(UndoTreeReading.Under(Place, path)));
        }
    }

    /// <summary>
    /// 2. A course taken in, then previewed (a <c>.merged_output</c> made
    /// inside it): Undo is not refused as changed since, and leaves nothing at
    /// the place and nothing aside.
    /// </summary>
    [Fact]
    public void ABuiltSiteMadeSinceDoesNotStopTheUndo()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Write(BuiltSite, Place);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);

        Assert.False(Directory.Exists(Place), "Undo left the course");
        Assert.Empty(StagedNamesLeft());
    }

    /// <summary>
    /// 3. A course taken in, then a page added beside its built site: changed
    /// since, as before, and the course is left as it is.
    /// </summary>
    [Fact]
    public void APageAddedBesideTheBuiltSiteIsStillAChange()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Write(BuiltSite, Place);
        string lesson = UndoTreeReading.Under(Place, "section1/lesson.md");
        File.WriteAllBytes(lesson, Encoding.UTF8.GetBytes("A lesson.\n"));

        UndoOutcome result = list.Door().Undo();

        Assert.Equal(UndoOutcomeKind.Refused, result.Kind);
        Assert.Equal(UndoRefusalKind.ChangedSince, result.Refusal!.Kind);
        Assert.True(File.Exists(lesson), "the lesson was taken out");
    }

    /// <summary>4. <c>.merged_output</c> deeper down in a course is listed like any folder.</summary>
    [Fact]
    public void TheSameNameDeeperDownIsListed()
    {
        var deeper = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["section1/.merged_output/page.html"] = Encoding.UTF8.GetBytes("<html>a teacher's</html>\n"),
        };
        UndoForThisProcess list = TakeInTheCourse(deeper);

        List<string> paths = ListedPaths(RecordedListing(list, ListFolder));
        Assert.Contains("section1/.merged_output", paths);
        Assert.Contains("section1/.merged_output/page.html", paths);
    }

    /// <summary>
    /// 5. A tree that is not a course's own folder (Add folder's, at
    /// <c>courses/ICS3U/Some Folder</c>) with <c>.merged_output</c> at its top: listed.
    /// </summary>
    [Fact]
    public void ATreeThatIsNotACoursesFolderListsTheName()
    {
        Write(CourseFiles, Place);
        string someFolder = Path.Combine(Place, "Some Folder");
        string stagedFolder = Path.Combine(Place, ".Some Folder.staging");
        Write(new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["notes.md"] = Encoding.UTF8.GetBytes("Notes.\n") }, stagedFolder);
        Write(BuiltSite, stagedFolder);
        UndoForThisProcess list = List();
        UndoActionStep step = NewStep(list);

        step.TakeInTree(stagedFolder, someFolder);
        step.Make();

        List<string> paths = ListedPaths(RecordedListing(list, ListFolder));
        Assert.Contains(BuiltSiteName, paths);
        foreach (string path in BuiltSite.Keys) Assert.Contains(path, paths);
    }

    // ---- Recovery reads by the same rule ------------------------------------------------

    /// <summary>
    /// 6. An Undo of a step that took in two courses, each holding a built site
    /// since, by a process that is then gone, stopped before its second swap
    /// with the first course set aside: recovery judges the folder set aside
    /// by the same listing, as the step's own, puts it back in its place and
    /// says nothing of a folder found set aside.
    /// </summary>
    [Fact]
    public void RecoveryJudgesACourseSetAsideByTheSameListing()
    {
        string secondPlace = Path.Combine(CoursesFolder, "ICS4U");
        string secondStaged = Path.Combine(CoursesFolder, ".ICS4U.setup-staging");
        Write(CourseFiles, Staged);
        Write(CourseFiles, secondStaged);
        UndoForThisProcess list = List();
        UndoActionStep step = NewStep(list);
        step.TakeInTree(Staged, Place);
        step.TakeInTree(secondStaged, secondPlace);
        step.Make();
        Write(BuiltSite, Place);
        Write(BuiltSite, secondPlace);
        var stop = new UndoSeams { StopsHere = (point, index) => point == "beforeSwap" && index == 1 };
        var door = new UndoDoor(list.Journal, UndoMode.Live, list.Maintainers, stop, AProcessThatIsGone(), trail: _trail.Add);

        Assert.Equal(UndoOutcomeKind.StoppedByATest, door.Undo().Kind);
        Assert.NotEmpty(StagedNamesLeft());

        var afterwards = new UndoJournal(ListFolder, TimeProvider.System, _ => false, _ => true, isLive: true, memory: new UndoProcessMemory());
        new UndoDoor(afterwards, UndoMode.Live, list.Maintainers, trail: _trail.Add).Recover();

        Assert.Equal(0, FoldersFoundSetAside());
    }
}
