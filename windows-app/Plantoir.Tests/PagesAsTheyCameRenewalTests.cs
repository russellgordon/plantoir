using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1194: when Plantoir itself changes a page that is as it came, the page is
/// still as it came after, in the same step; one the teacher changed is left
/// (<c>contracts/file-formats.json</c> → <c>pagesAsTheyCame.whoWritesIt</c>).
/// And the record goes wherever its course goes.
///
/// <para>Every test runs on its own list, in folders under the temporary folder only.</para>
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class PagesAsTheyCameRenewalTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Settings = "{\"course_code\":\"ICS3U\",\"course_name\":\"Computer Science\",\"section_numbers\":[1,2],\"num_sections\":2,"
        + "\"per_section_folders\":[\"All Classes\",\"Tasks\"],\"per_section_files\":[\"Notes.md\"],\"shared_folders\":[\"Concepts\"]}";

    private const string Ready = "---\ntitle: Loops\nprintable: true\n---\nFirst met in [[Unit 1, Day 1]]. Then try [[Tasks/Quiz 1]].\n";
    private const string DayOne = "---\ntitle: Unit 1, Day 1\npublish: true\n---\nSee [[Unit 1, Day 1]].\n";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-1194-renewal-");

    // ---- Computed properties ---------------------------------------------------------

    private string Folder => Path.Combine(_root, "wf");
    private string ListFolder => Path.Combine(_root, "state", "undo");
    private string Courses => Path.Combine(Folder, "courses");
    private string CourseFolder => Path.Combine(Courses, "ICS3U");
    private string Loops => Path.Combine(CourseFolder, "Concepts", "Loops.md");
    private string Record => PagesAsTheyCame.RecordPath(CourseFolder);

    // ---- Initializer -----------------------------------------------------------------

    public PagesAsTheyCameRenewalTests() =>
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Bytes(text));
    }

    /// <summary>The record of a course that came with <paramref name="pages"/>.</summary>
    private static byte[] RecordOf(params string[] pages) =>
        PagesAsTheyCame.Adding(pages.Select(page => PagesAsTheyCame.DigestOf(Bytes(page))!).ToList(), null)!;

    private static void WriteRecord(string courseFolder, params string[] pages)
    {
        string record = PagesAsTheyCame.RecordPath(courseFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllBytes(record, RecordOf(pages));
    }

    private static bool IsAsItCame(string courseFolder, string page) =>
        PagesAsTheyCame.IsAsItCame(File.ReadAllBytes(page), PagesAsTheyCame.DigestsIn(File.ReadAllBytes(PagesAsTheyCame.RecordPath(courseFolder))));

    private UndoForThisProcess List() => new(ListFolder, null);

    private Course MakeCourse(string loops = Ready, string dayOne = DayOne, string settings = Settings)
    {
        Directory.CreateDirectory(Path.Combine(Folder, "Plantoir"));
        Write(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        Course course = SectionAdderTests.MakeCourse(Folder, "ICS3U", settings);
        Write(Loops, loops);
        Write(Path.Combine(CourseFolder, "section1", "All Classes", "Unit 1, Day 1.md"), dayOne);
        Write(Path.Combine(CourseFolder, "section1", "Tasks", "Quiz 1.md"), "Quiz.\n");
        Write(Path.Combine(CourseFolder, "section2", "Tasks", "Quiz 2.md"), "Quiz two.\n");
        Write(Path.Combine(CourseFolder, "section2", "index.md"), "---\ntitle: Section 2\n---\n");
        WriteRecord(CourseFolder, Ready, DayOne);
        return course;
    }

    private static void RenameTheUnitWord(Course course, string courses, UndoForThisProcess list) =>
        UnitWordRenamer.Rename(UnitWordRenamer.Plan("Unit", "Module", UnitWordRenamer.Facts(course)), course, courses, list, list.Door());

    /// <summary>The steps in the list, newest last, by the files each holds.</summary>
    private List<string> PathsInTheOneStep()
    {
        JsonObject begin = Assert.Single(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
        return begin["step"]!["ops"]!.AsArray().Select(op => (string?)op!["path"] ?? "").ToList();
    }

    // ---- The word for a unit -----------------------------------------------------------

    /// <summary>MUST FAIL without the renewal: the page and the class both read as changed by the teacher. One Undo puts the record back too.</summary>
    [Fact]
    public void RenamingTheWordForAUnitLeavesPagesAsTheyCame()
    {
        Course course = MakeCourse();
        byte[] before = File.ReadAllBytes(Record);
        UndoForThisProcess list = List();

        RenameTheUnitWord(course, Courses, list);

        Assert.Contains("[[Module 1, Day 1]]", File.ReadAllText(Loops));
        Assert.True(IsAsItCame(CourseFolder, Loops), "the page with a link");
        Assert.True(IsAsItCame(CourseFolder, Path.Combine(CourseFolder, "section1", "All Classes", "Module 1, Day 1.md")), "the class renamed");
        Assert.Contains("courses/ICS3U/.internal/pages-as-they-came.json", PathsInTheOneStep());

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Equal(before, File.ReadAllBytes(Record));
        Assert.True(IsAsItCame(CourseFolder, Loops), "after Undo");
    }

    /// <summary>MUST FAIL with every page added whether it was as it came or not. With nothing to add, the record is not in the step.</summary>
    [Fact]
    public void APageTheTeacherChangedStaysChanged()
    {
        Course course = MakeCourse(loops: Ready.Replace("Then try", "Now try"), dayOne: DayOne.Replace("See", "Read"));
        byte[] before = File.ReadAllBytes(Record);

        RenameTheUnitWord(course, Courses, List());

        Assert.Contains("[[Module 1, Day 1]]", File.ReadAllText(Loops));
        Assert.False(IsAsItCame(CourseFolder, Loops));
        Assert.Equal(before, File.ReadAllBytes(Record));
        Assert.DoesNotContain("courses/ICS3U/.internal/pages-as-they-came.json", PathsInTheOneStep());
    }

    /// <summary>A course with no record gets none: none of its pages is known to be as it came.</summary>
    [Fact]
    public void ACourseWithNoRecordIsGivenNoneByARename()
    {
        Course course = MakeCourse();
        File.Delete(Record);
        RenameTheUnitWord(course, Courses, List());
        Assert.False(File.Exists(Record));
    }

    /// <summary>A record that cannot be written stops nothing: the rename is made and the record is as it was.</summary>
    [Fact]
    public void ARecordThatCannotBeWrittenStopsNothing()
    {
        Course course = MakeCourse();
        byte[] before = File.ReadAllBytes(Record);
        File.SetAttributes(Record, FileAttributes.ReadOnly);
        try
        {
            RenameTheUnitWord(course, Courses, List());
            Assert.Contains("[[Module 1, Day 1]]", File.ReadAllText(Loops));
            Assert.Equal(before, File.ReadAllBytes(Record));
        }
        finally { File.SetAttributes(Record, FileAttributes.Normal); }
    }

    // ---- A folder -----------------------------------------------------------------------

    /// <summary>MUST FAIL without the renewal.</summary>
    [Fact]
    public void RenamingAFolderLeavesPagesAsTheyCame()
    {
        MakeCourse();
        string settingsPath = Path.Combine(CourseFolder, "course_config.json");
        UndoForThisProcess list = List();
        var settings = SpecialFolderRenamer.RenamingTheSettings(CourseConfiguration.Load(settingsPath), settingsPath,
                                                                "Tasks", "Assessments", FolderScope.PerSection, CourseFolder);

        SpecialFolderRenamer.Rename("Tasks", "Assessments", FolderScope.PerSection, CourseFolder, new[] { 1, 2 }, settings, false, list, list.Door());

        Assert.Contains("[[Assessments/Quiz 1]]", File.ReadAllText(Loops));
        Assert.True(IsAsItCame(CourseFolder, Loops));
        Assert.Contains("courses/ICS3U/.internal/pages-as-they-came.json", PathsInTheOneStep());
    }

    // ---- Make Room ----------------------------------------------------------------------

    /// <summary>
    /// A class whose link follows a renamed class is still as it came, and one
    /// the teacher wrote is not made so. The blank class Make Room puts where a
    /// renamed one stood is a new page, never that one changed. MUST FAIL
    /// without the renewal.
    /// </summary>
    [Fact]
    public void MakingRoomLeavesPagesAsTheyCame()
    {
        const string step = "makeRoomForClasses";
        JsonElement recorded = WindowsActionsOnTheMacFixture.Recorded(step);
        WindowsActionsOnTheMacFixture.Lay(Folder, recorded);
        string Class(string title) => Path.Combine(CourseFolder, "section1", "All Classes", title + ".md");
        WriteRecord(CourseFolder, File.ReadAllText(Class("Unit 2, Day 1")), File.ReadAllText(Class("Unit 1, Day 2")));

        WindowsActionsOnTheMacFixture.Run(step, new AssistWorkspace(Folder, new FakeLauncher())
        {
            Surface = AssistSurface.LocalWindow, UndoList = List(),
        });

        Assert.Contains("[[Unit 1, Day 3]]", File.ReadAllText(Class("Unit 2, Day 1")));
        Assert.True(IsAsItCame(CourseFolder, Class("Unit 2, Day 1")), "the class with a link");
        Assert.True(IsAsItCame(CourseFolder, Class("Unit 1, Day 3")), "the class renamed");
        Assert.False(IsAsItCame(CourseFolder, Class("Unit 1, Day 4")), "a class the teacher wrote");
        Assert.False(IsAsItCame(CourseFolder, Class("Unit 1, Day 2")), "the new class");
        Assert.Contains("courses/ICS3U/.internal/pages-as-they-came.json", PathsInTheOneStep());
    }

    // ---- Add Section --------------------------------------------------------------------

    /// <summary>
    /// The pages a new section is given from Plantoir's templates are added,
    /// also where the course had no record. MUST FAIL with nothing added.
    /// </summary>
    [Fact]
    public void AddingASectionAddsThePagesItIsGiven()
    {
        Course course = MakeCourse();
        File.Delete(Record);
        UndoForThisProcess list = List();

        SectionAdder.AddSection(3, course, "2026-09-08T07:00:00.000-0400", list, list.Door());

        string section = Path.Combine(CourseFolder, "section3");
        Assert.True(IsAsItCame(CourseFolder, Path.Combine(section, "index.md")), "the landing page");
        Assert.True(IsAsItCame(CourseFolder, Path.Combine(section, "Tasks", "index.md")), "a folder's page");
        Assert.True(IsAsItCame(CourseFolder, Path.Combine(section, "Notes.md")), "a file of the section's own");

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(File.Exists(Record), "Undo leaves no record where there was none");
    }

    // ---- Copy a Page --------------------------------------------------------------------

    /// <summary>
    /// A page as it came in the course it is copied from is as it came in the
    /// one it is copied to; one the teacher wrote is not. MUST FAIL with the
    /// source's record not asked.
    /// </summary>
    [Fact]
    public void ACopiedPageIsAsItCameWhenItWasWhereItCameFrom()
    {
        const string ready = "---\ntitle: Sorting\nprintable: true\n---\nSort these.\n\n![[Mine]]\n";
        const string mine = "---\ntitle: Mine\n---\nI wrote this.\n";
        var side = new JsonObject
        {
            ["folder"] = "ICS4U-2025", ["sharedFolders"] = new JsonArray("Concepts"),
            ["pages"] = new JsonArray(new JsonObject { ["path"] = "Concepts/Sorting.md", ["text"] = ready },
                                      new JsonObject { ["path"] = "Concepts/Mine.md", ["text"] = mine }),
        };
        Course source = CopyAPageTests.Build(Folder, side);
        Course destination = CopyAPageTests.Build(Folder, new JsonObject
        {
            ["folder"] = "ICS4U", ["sharedFolders"] = new JsonArray("Concepts"), ["pages"] = new JsonArray(),
        });
        WriteRecord(source.DirectoryPath, ready);
        UndoForThisProcess list = List();
        var request = new CoursePageCopy.Request(source, destination, "Concepts/Sorting.md", "Concepts", true);

        CoursePageCopy.Outcome outcome = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request,
            new CoursePageCopy.Session(_ => "B.zip"), null, list, list.Door());

        Assert.Equal(2, outcome.PagesCreated.Count);
        Assert.True(IsAsItCame(destination.DirectoryPath, Path.Combine(destination.DirectoryPath, "Concepts", "Sorting.md")));
        Assert.False(IsAsItCame(destination.DirectoryPath, Path.Combine(destination.DirectoryPath, "Concepts", "Mine.md")));
        Assert.Equal(RecordOf(ready), File.ReadAllBytes(PagesAsTheyCame.RecordPath(source.DirectoryPath)));
    }

    // ---- The form of the curriculum connections ------------------------------------------

    /// <summary>
    /// Folding a whole course's connections leaves its pages as they came and
    /// writes nothing in the record, so a step made before it can still be
    /// undone: the change is outside Undo, and nothing would put the record
    /// back. MUST FAIL with the other form not read.
    /// </summary>
    [Fact]
    public async Task ChangingTheFormLeavesPagesAsTheyCameAndTheStepBeforeItUndoable()
    {
        const string connected = Ready + "\n## Curriculum connection\n\n![[A1.1]]\n";
        Course course = MakeCourse(loops: connected);
        WriteRecord(CourseFolder, connected);
        var lists = new UndoLists(ListFolder, _ => { });
        lists.IdentityMadeFor(Folder);
        UndoForThisProcess list = lists.ForWorkingFolder(Folder);
        SectionAdder.AddSection(3, course, "2026-09-08T07:00:00.000-0400", list, list.Door());
        byte[] before = File.ReadAllBytes(Record);

        Assert.Null(await CurriculumConnectionChange.MakeAsync(course, CurriculumConnectionForm.Folded, lists: lists));
        Assert.Contains("> [!INFO]- Curriculum connection", File.ReadAllText(Loops));
        Assert.True(IsAsItCame(CourseFolder, Loops));
        Assert.Equal(before, File.ReadAllBytes(Record));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.False(Directory.Exists(Path.Combine(CourseFolder, "section3")));
    }

    /// <summary>
    /// A new course starts folded. A ready-made page with a <c>%%</c> note
    /// under its box is as it came once the course is listed in full, and once
    /// it is folded again, which takes the note into the box. One the teacher
    /// changed is not, in either form. MUST FAIL with the hidden note not left out.
    /// </summary>
    [Fact]
    public async Task ACourseThatStartsFoldedHasItsPagesAsTheyCameOnceListedInFull()
    {
        const string came = "---\ntitle: Loops\nprintable: true\n---\nWords.\n\n"
            + "> [!INFO]- Curriculum connection\n>\n> ![[A1.1]]\n\n%%\nCollect these on Friday.\n%%\n";
        Course course = MakeCourse(loops: came, settings: Settings.Replace("{\"course_code\"", "{\"curriculum_connections\":\"folded\",\"course_code\""));
        Assert.Equal(CurriculumConnectionForm.Folded, course.Configuration.CurriculumConnections);
        string mine = Path.Combine(CourseFolder, "Concepts", "Mine.md");
        Write(mine, came.Replace("Words.", "My words."));
        WriteRecord(CourseFolder, came);
        byte[] before = File.ReadAllBytes(Record);
        var lists = new UndoLists(ListFolder, _ => { });
        lists.IdentityMadeFor(Folder);
        Assert.True(IsAsItCame(CourseFolder, Loops));
        Assert.False(IsAsItCame(CourseFolder, mine));

        Assert.Null(await CurriculumConnectionChange.MakeAsync(course, CurriculumConnectionForm.Listed, lists: lists));
        Assert.Contains("## Curriculum connection\n\n![[A1.1]]\n\n%%\n", File.ReadAllText(Loops));
        Assert.True(IsAsItCame(CourseFolder, Loops), "listed in full");
        Assert.False(IsAsItCame(CourseFolder, mine), "the teacher's, listed in full");

        Assert.Null(await CurriculumConnectionChange.MakeAsync(course, CurriculumConnectionForm.Folded, lists: lists));
        Assert.Contains("> ![[A1.1]]\n>\n> %%\n", File.ReadAllText(Loops));
        Assert.True(IsAsItCame(CourseFolder, Loops), "folded again");
        Assert.False(IsAsItCame(CourseFolder, mine), "the teacher's, folded again");
        Assert.Equal(before, File.ReadAllBytes(Record));
    }

    /// <summary><c>changedByPlantoirCases</c>. MUST FAIL with every page added whether it was as it came or not.</summary>
    [Fact]
    public void EveryPagePlantoirChangesIsAsTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("file-formats.json")["pagesAsTheyCame"]!["changedByPlantoirCases"]!.AsArray();
        Assert.True(cases.Count >= 6, $"{cases.Count} cases");
        for (int index = 0; index < cases.Count; index++)
        {
            JsonNode one = cases[index]!;
            string course = Path.Combine(_root, $"case {index}");
            string[] written = one["written"]!.AsArray().Select(page => (string)page!).ToArray();
            if (written.Length > 0) WriteRecord(course, written);
            byte[]? held = written.Length > 0 ? File.ReadAllBytes(PagesAsTheyCame.RecordPath(course)) : null;
            byte[] after = Bytes((string)one["after"]!);
            bool expected = (bool)one["expect"]!;

            var asTheyCame = new PagesAsTheyCameInAStep(course);
            asTheyCame.Changed(Bytes((string)one["before"]!), after);
            byte[]? record = asTheyCame.RecordAfter;
            Assert.True(expected == PagesAsTheyCame.IsAsItCame(after, PagesAsTheyCame.DigestsIn(record)), (string?)one["name"]);
            bool isTheSame = held is null ? record is null : record is not null && held.AsSpan().SequenceEqual(record);
            Assert.True(expected != isTheSame, (string?)one["name"]);
        }
    }

    // ---- The record goes with its course ------------------------------------------------

    [Fact]
    public void RenamingTheCourseTakesTheRecordAlong()
    {
        Course course = MakeCourse();
        byte[] before = File.ReadAllBytes(Record);
        CourseRenamer.Rename(course, "ICS4U", Courses, new[] { "ICS3U" });
        Assert.Equal(before, File.ReadAllBytes(PagesAsTheyCame.RecordPath(Path.Combine(Courses, "ICS4U"))));
    }

    /// <summary>A backup and an archive hold the record, and a whole course restored has the one the backup held.</summary>
    [Fact]
    public void ABackupHoldsTheRecordAndAWholeRestorePutsItBack()
    {
        Course course = MakeCourse();
        byte[] before = File.ReadAllBytes(Record);
        string backup = CourseArchiver.BackUpCourse(course, Courses, new BackupOccasion.Assistant(1));
        foreach (string zip in new[] { backup, CourseArchiver.ArchiveCourseWithoutRemoving(course, Courses) })
        {
            using ZipArchive archive = ZipFile.OpenRead(zip);
            Assert.Contains(archive.Entries, entry => entry.FullName.Replace('\\', '/').EndsWith(".internal/pages-as-they-came.json", StringComparison.Ordinal));
        }
        File.WriteAllBytes(Record, RecordOf("Another page.\n"));

        CourseRestorer.RestoreBackup(BackupItem.From(backup, "ICS3U")!, Courses);

        Assert.Equal(before, File.ReadAllBytes(Record));
    }

    /// <summary>One section restored leaves the course's record: a digest too many costs nothing, one lost would make a ready-made page count.</summary>
    [Fact]
    public void RestoringOneSectionLeavesTheRecord()
    {
        Course course = MakeCourse();
        string backup = CourseArchiver.BackUpCourse(course, Courses, new BackupOccasion.Assistant(1));
        byte[] since = RecordOf(Ready, DayOne, "A page added since.\n");
        File.WriteAllBytes(Record, since);

        CourseRestorer.RestoreSection(1, BackupItem.From(backup, "ICS3U")!, Courses);

        Assert.Equal(since, File.ReadAllBytes(Record));
    }

    /// <summary>
    /// A new course, its word for a unit renamed, both taken back: the record
    /// is as the course came with it, so Undo New Course finds nothing changed.
    /// MUST FAIL with the record written outside the rename's step.
    /// </summary>
    [Fact]
    public void ANewCourseCanBeUndoneAfterItsUnitWordRenameIs()
    {
        MakeCourse();
        string staged = Path.Combine(Courses, ReferenceStaging.StagingName("ICS3U"));
        Directory.Move(CourseFolder, staged);
        UndoForThisProcess list = List();
        NewCourseCreator.Land(staged, "ICS3U", Courses, "newCourse", list, list.Door());
        Course course = Workspace.DiscoverCourses(Folder).Single();
        RenameTheUnitWord(course, Courses, list);

        UndoOutcome rename = list.Door().Undo();
        Assert.True(rename.Kind == UndoOutcomeKind.Undone, "the rename: " + rename.Kind);
        UndoOutcome made = list.Door().Undo();
        Assert.True(made.Kind == UndoOutcomeKind.Undone, "the course: " + made.Kind);
        Assert.False(Directory.Exists(CourseFolder));
    }
}
