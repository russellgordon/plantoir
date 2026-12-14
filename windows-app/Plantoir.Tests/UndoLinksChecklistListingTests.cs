using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-23 (the Windows copy of the mac's U4d-5b3,
/// <c>UndoLinksChecklistListingTests.swift</c>; Russell, Q-P: "The links
/// checklist is left out of a course's tree like the built site"): a reading
/// of a course's own folder (<c>courses/&lt;name&gt;</c>) leaves out, inside
/// <c>.publish_state</c> at the course's top only, the links checklist a build
/// writes (<c>section&lt;N&gt;.links-checklist.json</c>) and its temporary
/// (<c>.section&lt;N&gt;.links-checklist.json.&lt;pid&gt;.tmp</c>), and lists that
/// <c>.publish_state</c> only when something inside it is listed. Every other
/// place and every other name is listed as before.
///
/// <para>Every test runs the door LIVE.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoLinksChecklistListingTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-links-checklist-");
    private readonly List<UndoTrailLine> _trail = [];
    private const string PublishState = ".publish_state";
    private const string Checklist = ".publish_state/section1.links-checklist.json";
    private const string ChecklistTemporary = ".publish_state/.section1.links-checklist.json.4242.tmp";

    private static readonly Dictionary<string, byte[]> CourseFiles = new(StringComparer.Ordinal)
    {
        ["course_config.json"] = Encoding.UTF8.GetBytes("{\"course_code\": \"ICS3U\"}\n"),
        ["section1/index.md"] = Encoding.UTF8.GetBytes("# Section 1\n"),
    };

    private static readonly Dictionary<string, byte[]> TheBuildsChecklist = new(StringComparer.Ordinal)
    {
        [Checklist] = Encoding.UTF8.GetBytes("{\"version\": 1, \"pages\": [\"section1/lesson\"]}\n"),
        [ChecklistTemporary] = Encoding.UTF8.GetBytes("{\"version\": 1}\n"),
    };

    // ---- Computed properties -------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string CoursesFolder => Path.Combine(Folder, "courses");
    private string Place => Path.Combine(CoursesFolder, "ICS3U");
    private string Staged => Path.Combine(CoursesFolder, ".ICS3U.setup-staging");

    // ---- Initializer ---------------------------------------------------------------

    public UndoLinksChecklistListingTests()
    {
        Directory.CreateDirectory(CoursesFolder);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    private static void Write(Dictionary<string, byte[]> files, string folder)
    {
        foreach ((string path, byte[] bytes) in files)
        {
            string full = UndoTreeReading.Under(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
        }
    }

    /// <summary>The course, with <paramref name="extra"/> beside its files, taken in from its staged folder as one step.</summary>
    private UndoForThisProcess TakeInTheCourse(Dictionary<string, byte[]>? extra = null, bool anEmptyPublishState = false)
    {
        Write(CourseFiles, Staged);
        if (extra is not null) Write(extra, Staged);
        if (anEmptyPublishState) Directory.CreateDirectory(Path.Combine(Staged, PublishState));
        UndoForThisProcess list = List();
        UndoActionStep step = new(new UndoStepMaker("sheet", "newCourse"), Folder, "ICS3U", null, holds: "course", undo: list);
        step.TakeInTree(Staged, Place);
        step.Make();
        return list;
    }

    /// <summary>Every path the only step's only <c>createTree</c> recorded, folders and files.</summary>
    private static List<string> RecordedPaths(UndoForThisProcess list, string listFolder)
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(listFolder));
        JsonObject op = Assert.Single(begin["step"]!["ops"]!.AsArray())!.AsObject();
        UndoTreeListing listing = UndoTreeListing.Parse(list.Journal.Blob((string)op["listingSha"]!)!)!;
        var paths = new List<string>();
        foreach (string folder in listing.Folders) paths.Add(folder);
        foreach ((string path, string _) in listing.Files) paths.Add(path);
        return paths;
    }

    /// <summary>
    /// 1. The checklist a build writes and its temporary, in <c>.publish_state</c>
    /// at the course's top: neither is listed, nor the folder that holds only
    /// them; the course's own files are. MUST FAIL before Win-23.
    /// </summary>
    [Fact]
    public void TheChecklistAndItsTemporaryAtTheTopAreNotListed()
    {
        UndoForThisProcess list = TakeInTheCourse(TheBuildsChecklist);

        List<string> paths = RecordedPaths(list, ListFolder);

        Assert.DoesNotContain(Checklist, paths);
        Assert.DoesNotContain(ChecklistTemporary, paths);
        Assert.DoesNotContain(PublishState, paths);
        foreach (string path in CourseFiles.Keys) Assert.Contains(path, paths);
        Assert.True(File.Exists(UndoTreeReading.Under(Place, Checklist)), "the checklist did not go in with the course");
    }

    /// <summary>2. An otherwise-empty <c>.publish_state</c> at the course's top is not listed. MUST FAIL before Win-23.</summary>
    [Fact]
    public void AnEmptyPublishStateAtTheTopIsNotListed()
    {
        UndoForThisProcess list = TakeInTheCourse(anEmptyPublishState: true);

        Assert.DoesNotContain(PublishState, RecordedPaths(list, ListFolder));
    }

    /// <summary>
    /// 3. The answered checklist beside the build's is the teacher's answer: it
    /// is listed, with its folder; the build's checklist is not. MUST FAIL
    /// before Win-23.
    /// </summary>
    [Fact]
    public void TheAnsweredChecklistIsListedWithItsFolder()
    {
        var extra = new Dictionary<string, byte[]>(TheBuildsChecklist, StringComparer.Ordinal)
        {
            [".publish_state/section1.links-checklist-answered.json"] = Encoding.UTF8.GetBytes("{\"version\": 1, \"answered\": []}\n"),
        };
        UndoForThisProcess list = TakeInTheCourse(extra);

        List<string> paths = RecordedPaths(list, ListFolder);

        Assert.Contains(PublishState, paths);
        Assert.Contains(".publish_state/section1.links-checklist-answered.json", paths);
        Assert.DoesNotContain(Checklist, paths);
        Assert.DoesNotContain(ChecklistTemporary, paths);
    }

    /// <summary>4. A <c>.publish_state</c> deeper down in a course lists everything in it.</summary>
    [Fact]
    public void APublishStateDeeperDownListsEverything()
    {
        var deeper = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["section1/.publish_state/section1.links-checklist.json"] = Encoding.UTF8.GetBytes("{\"version\": 1}\n"),
            ["section1/.publish_state/.section1.links-checklist.json.4242.tmp"] = Encoding.UTF8.GetBytes("{\"version\": 1}\n"),
        };
        UndoForThisProcess list = TakeInTheCourse(deeper);

        List<string> paths = RecordedPaths(list, ListFolder);

        Assert.Contains("section1/.publish_state", paths);
        foreach (string path in deeper.Keys) Assert.Contains(path, paths);
    }

    /// <summary>
    /// 5. Only the build's own names are left out: a temporary whose middle is
    /// not digits, and a checklist whose section is not a number, are listed.
    /// </summary>
    [Fact]
    public void NamesThatOnlyLookLikeTheChecklistAreListed()
    {
        var lookalikes = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [".publish_state/.section1.links-checklist.json.mine.tmp"] = Encoding.UTF8.GetBytes("a teacher's\n"),
            [".publish_state/sectionA.links-checklist.json"] = Encoding.UTF8.GetBytes("a teacher's\n"),
        };
        UndoForThisProcess list = TakeInTheCourse(lookalikes);

        List<string> paths = RecordedPaths(list, ListFolder);

        Assert.Contains(PublishState, paths);
        foreach (string path in lookalikes.Keys) Assert.Contains(path, paths);
    }

    /// <summary>
    /// 6. A course taken in, then built (the checklist written inside it): Undo
    /// takes the course out with the checklist, and Redo puts the course back
    /// without it. MUST FAIL before Win-23 (changed since).
    /// </summary>
    [Fact]
    public void UndoTakesTheChecklistOutAndRedoDoesNotPutItBack()
    {
        UndoForThisProcess list = TakeInTheCourse();
        Write(TheBuildsChecklist, Place);

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Place), "Undo left the course");

        Assert.Equal(UndoOutcomeKind.Redone, list.Door().Redo().Kind);
        Assert.True(File.Exists(UndoTreeReading.Under(Place, "section1/index.md")), "Redo did not put the course back");
        Assert.False(Directory.Exists(Path.Combine(Place, PublishState)), "Redo put the checklist's folder back");
    }
}
